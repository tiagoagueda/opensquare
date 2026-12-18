#!/usr/bin/env python3
"""OSM QA for motorway and trunk data, after checkautopista2 (issue #1241).

Finds faults in the OpenStreetMap data itself, so a failed import route can be labelled "OSM data" or "import".
Local files only (.osm.pbf or .osm); it never downloads anything.

    uv run -q --no-project --python 3.11 --with osmium python Tools/osm/motorway_check.py extract.osm.pbf \\
        --bbox 38.67 -9.20 38.77 -9.08 --centre 38.72 -9.14 --out osm_defects.tsv

--bbox is south west north east in degrees: only defects inside it are written (ways that reach into it are read whole).
--centre is the map centre (latitude longitude) the game's map metres are measured from; it defaults to the middle of the box.
Rules and columns: Tools/osm/README.md.
"""

from __future__ import annotations

import argparse
import math
import re
import sys
from collections import Counter, defaultdict
from dataclasses import dataclass, field

MAIN = ("motorway", "trunk")
LINK = ("motorway_link", "trunk_link")
# The game's projection (Core/Roads/Osm/OsmStreetNetwork.Project): metres per degree of latitude, longitude scaled by cos(latitude).
METRES_PER_DEGREE = 111_320.0
LANE_WIDTH = 3.5  # metres, to read a placement as a sideways offset
PLACEMENT_JUMP = LANE_WIDTH / 2  # a half lane between joined pieces
LANE_TAG = re.compile(r"^(turn|change|width|destination)(:[a-z_]+)*:lanes(?::(forward|backward))?$")
PLACEMENT = re.compile(r"^(left_of|right_of|middle_of):(\d+)$")
COLUMNS = ("kind", "osm_ids", "x", "z", "lat", "lon", "note")


def project(lat: float, lon: float, centre: tuple[float, float]) -> tuple[float, float]:
    """Map metres (x east, z north) of a point, as the importer projects water and land use."""
    z = (lat - centre[0]) * METRES_PER_DEGREE
    x = (lon - centre[1]) * METRES_PER_DEGREE * math.cos(lat * math.pi / 180.0)
    return x, z


@dataclass
class Way:
    id: int
    tags: dict
    nodes: list

    @property
    def highway(self) -> str:
        return self.tags.get("highway", "")

    @property
    def is_link(self) -> bool:
        return self.highway in LINK

    @property
    def direction(self) -> int:
        """+1 one-way along the nodes, -1 one-way against them, 0 two-way (the tag, else the road's own default)."""
        v = self.tags.get("oneway")
        if v in ("yes", "true", "1"):
            return 1
        if v in ("-1", "reverse"):
            return -1
        if v is not None:
            return 0
        if self.highway in ("motorway", "motorway_link") or self.tags.get("junction") in ("roundabout", "circular"):
            return 1
        return 0

    @property
    def ordered(self) -> list:
        """The nodes in travel order (reversed for oneway=-1)."""
        return self.nodes[::-1] if self.direction < 0 else self.nodes


@dataclass
class Data:
    ways: dict = field(default_factory=dict)  # id -> Way, motorway, trunk and their links
    coords: dict = field(default_factory=dict)  # node id -> (lat, lon)
    junctions: dict = field(default_factory=dict)  # node id -> tags, highway=motorway_junction
    other_nodes: set = field(default_factory=set)  # link end nodes that other kinds of highway also use


@dataclass(order=True)
class Defect:
    kind: str
    ids: str
    lat: float
    lon: float
    note: str


# ------------------------------------------------------------------ reading

def read(path: str, bbox=None) -> Data:
    """Read the roads of one file in three light passes, so a country extract needs no node index."""
    import osmium
    from osmium.filter import KeyFilter

    data = Data()
    for w in osmium.FileProcessor(path, osmium.osm.WAY).with_filter(KeyFilter("highway")):
        hw = w.tags.get("highway")
        if hw in MAIN or hw in LINK:
            data.ways[w.id] = Way(w.id, {t.k: t.v for t in w.tags}, [n.ref for n in w.nodes])
    wanted = {n for w in data.ways.values() for n in w.nodes}
    all_coords = {}
    for n in osmium.FileProcessor(path, osmium.osm.NODE):
        if n.id in wanted and n.location.valid():
            all_coords[n.id] = (n.location.lat, n.location.lon)
        if n.tags.get("highway") == "motorway_junction" and n.location.valid():
            data.junctions[n.id] = {t.k: t.v for t in n.tags}
            all_coords[n.id] = (n.location.lat, n.location.lon)
    if bbox is not None:
        keep = {i for i, w in data.ways.items() if any(n in all_coords and inside(all_coords[n], bbox) for n in w.nodes)}
        data.ways = {i: w for i, w in data.ways.items() if i in keep}
        needed = {n for w in data.ways.values() for n in w.nodes}
        data.junctions = {i: t for i, t in data.junctions.items() if inside(all_coords[i], bbox)}
        needed |= set(data.junctions)
        data.coords = {n: all_coords[n] for n in needed if n in all_coords}
    else:
        data.coords = all_coords
    ends = {n for w in data.ways.values() if w.is_link for n in (w.nodes[0], w.nodes[-1])}
    if ends:
        for w in osmium.FileProcessor(path, osmium.osm.WAY).with_filter(KeyFilter("highway")):
            if w.id in data.ways or w.tags.get("highway") in ("proposed", "construction", "abandoned", "razed"):
                continue
            data.other_nodes.update(n.ref for n in w.nodes if n.ref in ends)
    return data


def inside(point, bbox) -> bool:
    return bbox is None or (bbox[0] <= point[0] <= bbox[2] and bbox[1] <= point[1] <= bbox[3])


# ------------------------------------------------------------------ the rules

class Checker:
    def __init__(self, data: Data, centre: tuple[float, float], bbox=None):
        self.d = data
        self.centre = centre
        self.bbox = bbox
        self.out: list[Defect] = []
        self.at = defaultdict(list)  # node id -> ways through it
        for w in data.ways.values():
            for n in set(w.nodes):
                self.at[n].append(w)

    # --- helpers
    def xz(self, n):
        lat, lon = self.d.coords[n]
        return project(lat, lon, self.centre)

    def has(self, w: Way) -> bool:
        return all(n in self.d.coords for n in w.nodes)

    def add(self, kind, ids, place, note):
        """place is a node id or a way (the middle node is the place)."""
        n = place
        if isinstance(place, Way):
            n = place.nodes[len(place.nodes) // 2]
        if n not in self.d.coords:
            return
        lat, lon = self.d.coords[n]
        if inside((lat, lon), self.bbox):
            self.out.append(Defect(kind, ";".join(ids), lat, lon, note))

    def bearing(self, w: Way, node, leaving: bool):
        """Travel vector of an ordered one-way at a node of it (next segment, or the last one at its end)."""
        o = w.ordered
        i = o.index(node)
        a, b = (o[i], o[i + 1]) if i + 1 < len(o) else (o[i - 1], o[i])
        if leaving and i + 1 >= len(o):
            return None
        (ax, az), (bx, bz) = self.xz(a), self.xz(b)
        return bx - ax, bz - az

    def run(self) -> list[Defect]:
        ways = sorted((w for w in self.d.ways.values() if self.has(w)), key=lambda w: w.id)
        self.exits()
        for w in ways:
            self.tags(w)
            self.lane_arithmetic(w)
            self.link_rules(w)
        self.lane_balance()
        self.placement(ways)
        self.carriageways(ways)
        return sorted(self.out)

    # --- checkautopista2's rules
    def exits(self):
        for n, t in sorted(self.d.junctions.items()):
            nid = ["node/%d" % n]
            if "ref" not in t and t.get("noref") != "yes":
                self.add("exit-no-ref", nid, n, "motorway_junction with neither ref nor noref=yes")
            if not any(k in t for k in ("destination", "exit_to", "name")):
                self.add("exit-no-name", nid, n, "motorway_junction with no destination, exit_to or name")
            if not any(w.highway in MAIN or w.is_link for w in self.at.get(n, [])):
                self.add("exit-off-road", nid, n, "motorway_junction not on any motorway, trunk or link way")

    def tags(self, w: Way):
        if w.highway not in MAIN:
            return
        t = w.tags
        if not any(k in t for k in ("lanes", "lanes:forward", "lanes:backward")):
            self.add("lanes-missing", ["way/%d" % w.id], w, "%s without lanes" % w.highway)
        if not any(k in t for k in ("maxspeed", "maxspeed:forward", "maxspeed:backward")):
            self.add("maxspeed-missing", ["way/%d" % w.id], w, "%s without maxspeed" % w.highway)

    def lane_arithmetic(self, w: Way):
        for key, value in sorted(w.tags.items()):
            m = LANE_TAG.match(key)
            if not m:
                continue
            side = m.group(3)
            expected_key = "lanes:%s" % side if side else "lanes"
            expected = w.tags.get(expected_key, "")
            if not expected.isdigit():
                continue
            entries = value.count("|") + 1
            if entries != int(expected):
                self.add("lane-tag-count", ["way/%d" % w.id], w, "%s has %d entries but %s=%s" % (key, entries, expected_key, expected))

    def link_rules(self, w: Way):
        if not w.is_link:
            return
        wid = ["way/%d" % w.id]
        if w.highway == "trunk_link" and w.tags.get("oneway") in (None, "no"):
            self.add("trunk-link-no-oneway", wid, w, "trunk_link without oneway=yes")
        for end, node in (("start", w.nodes[0]), ("end", w.nodes[-1])):
            joined = node in self.d.other_nodes or any(o.id != w.id for o in self.at[node])
            if not joined:
                self.add("link-open-end", wid + ["node/%d" % node], node, "%s of the link joins no other road" % end)
        if w.direction == 0 or len(w.nodes) < 2:
            return
        o = w.ordered
        for end, node, vec in (
            ("start", o[0], self.bearing(w, o[0], True)),
            ("end", o[-1], self.bearing(w, o[-1], False)),
        ):
            for main in self.at[node]:
                if main.highway not in MAIN or main.direction == 0:
                    continue
                mv = self.bearing(main, node, False)
                if vec and mv and vec[0] * mv[0] + vec[1] * mv[1] < 0:
                    verb = "leaves" if end == "start" else "joins"
                    self.add("link-direction", wid + ["way/%d" % main.id, "node/%d" % node], node,
                             "the link %s way/%d against its direction of travel" % (verb, main.id))

    # --- more checks
    def lane_balance(self):
        for n in sorted(self.at):
            ws = self.at[n]
            if len(ws) < 3 or not any(w.is_link for w in ws) or any(w.direction == 0 for w in ws):
                continue
            lanes_in = lanes_out = arms = 0
            ok = True
            for w in ws:
                lanes = w.tags.get("lanes", "")
                if not lanes.isdigit():
                    ok = False
                    break
                o = w.ordered
                i = o.index(n)
                if i > 0:
                    lanes_in += int(lanes)
                    arms += 1
                if i < len(o) - 1:
                    lanes_out += int(lanes)
                    arms += 1
            if ok and arms >= 3 and lanes_in and lanes_out and abs(lanes_in - lanes_out) > 1:
                self.add("lane-balance", ["node/%d" % n] + ["way/%d" % w.id for w in ws], n,
                         "%d lanes in, %d out" % (lanes_in, lanes_out))

    def offset(self, w: Way):
        """Metres the way's line lies left of its carriageway's centre, in the direction of travel (None if unknown)."""
        v = w.tags.get("placement")
        if v is None or w.direction == 0:
            return 0.0 if w.direction else None
        m = PLACEMENT.match(v)
        lanes = w.tags.get("lanes", "")
        if not m or not lanes.isdigit():
            return None
        n = int(m.group(2))
        return ({"middle_of": n - 0.5, "right_of": n - 1.0, "left_of": float(n)}[m.group(1)] - int(lanes) / 2) * LANE_WIDTH

    def placement(self, ways):
        for w in ways:
            v = w.tags.get("placement")
            if v is None or v == "transition":
                continue
            m = PLACEMENT.match(v)
            lanes = w.tags.get("lanes", "")
            if not m:
                self.add("placement-invalid", ["way/%d" % w.id], w, "placement=%s is not left_of, right_of or middle_of:N" % v)
            elif lanes.isdigit() and not 1 <= int(m.group(2)) <= int(lanes):
                self.add("placement-invalid", ["way/%d" % w.id], w, "placement=%s with lanes=%s" % (v, lanes))
        for n in sorted(self.at):
            ws = self.at[n]
            if len(ws) != 2 or any(w.direction == 0 for w in ws):
                continue
            a, b = ws
            if a.highway != b.highway or a.ordered[-1] != n or b.ordered[0] != n:
                a, b = b, a
                if a.ordered[-1] != n or b.ordered[0] != n:
                    continue
            if "placement" not in a.tags and "placement" not in b.tags:
                continue
            if "transition" in (a.tags.get("placement"), b.tags.get("placement")):
                continue
            oa, ob = self.offset(a), self.offset(b)
            if oa is not None and ob is not None and abs(oa - ob) > PLACEMENT_JUMP:
                self.add("placement-jump", ["way/%d" % a.id, "way/%d" % b.id, "node/%d" % n], n,
                         "line moves %.1f m sideways between the pieces (%.1f m to %.1f m left of centre)" % (abs(oa - ob), oa, ob))

    def carriageways(self, ways):
        by_ref = defaultdict(list)
        for w in ways:
            if w.highway in MAIN and w.direction != 0 and w.tags.get("ref"):
                by_ref[w.tags["ref"]].append(w)
        for ref in sorted(by_ref):
            group = by_ref[ref]
            for i, a in enumerate(group):
                for b in group[i + 1:]:
                    if a.tags.get("layer") != b.tags.get("layer") or any(x.tags.get(k) for x in (a, b) for k in ("bridge", "tunnel")):
                        continue
                    self.pair(a, b)

    def pair(self, a: Way, b: Way):
        ids = ["way/%d" % a.id, "way/%d" % b.id]
        for n in sorted(set(a.nodes) & set(b.nodes)):
            va, vb = self.bearing(a, n, False), self.bearing(b, n, False)
            if va and vb and va[0] * vb[0] + va[1] * vb[1] < 0:
                self.add("carriageways-touch", ids + ["node/%d" % n], n, "one-way ways of %s meet head on at a shared node" % a.tags["ref"])
        pa = [self.xz(n) for n in a.nodes]
        pb = [self.xz(n) for n in b.nodes]
        for i in range(len(pa) - 1):
            lo_x, hi_x = sorted((pa[i][0], pa[i + 1][0]))
            lo_z, hi_z = sorted((pa[i][1], pa[i + 1][1]))
            for j in range(len(pb) - 1):
                if max(pb[j][0], pb[j + 1][0]) < lo_x or min(pb[j][0], pb[j + 1][0]) > hi_x:
                    continue
                if max(pb[j][1], pb[j + 1][1]) < lo_z or min(pb[j][1], pb[j + 1][1]) > hi_z:
                    continue
                if a.nodes[i] in (b.nodes[j], b.nodes[j + 1]) or a.nodes[i + 1] in (b.nodes[j], b.nodes[j + 1]):
                    continue
                if crosses(pa[i], pa[i + 1], pb[j], pb[j + 1]):
                    self.add("carriageways-cross", ids, a.nodes[i], "one-way ways of %s cross without a shared node" % a.tags["ref"])
                    return


def crosses(p, q, r, s) -> bool:
    """True when segments pq and rs cross at a point inside both."""
    d1 = (q[0] - p[0], q[1] - p[1])
    d2 = (s[0] - r[0], s[1] - r[1])
    den = d1[0] * d2[1] - d1[1] * d2[0]
    if abs(den) < 1e-12:
        return False
    t = ((r[0] - p[0]) * d2[1] - (r[1] - p[1]) * d2[0]) / den
    u = ((r[0] - p[0]) * d1[1] - (r[1] - p[1]) * d1[0]) / den
    return 1e-9 < t < 1 - 1e-9 and 1e-9 < u < 1 - 1e-9


# ------------------------------------------------------------------ output

def check(path: str, bbox=None, centre=None) -> tuple[list[Defect], tuple[float, float]]:
    if centre is None:
        if bbox is None:
            raise ValueError("--centre is needed without --bbox")
        centre = ((bbox[0] + bbox[2]) / 2, (bbox[1] + bbox[3]) / 2)
    return Checker(read(path, bbox), centre, bbox).run(), centre


def write(defects, centre, out: str):
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(COLUMNS) + "\n")
        for d in defects:
            x, z = project(d.lat, d.lon, centre)
            f.write("\t".join((d.kind, d.ids, "%.1f" % x, "%.1f" % z, "%.6f" % d.lat, "%.6f" % d.lon, d.note)) + "\n")


def main(argv=None) -> int:
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("input", help="a local .osm.pbf or .osm file")
    p.add_argument("--bbox", nargs=4, type=float, metavar=("SOUTH", "WEST", "NORTH", "EAST"))
    p.add_argument("--centre", nargs=2, type=float, metavar=("LAT", "LON"), help="the map centre; default the middle of the box")
    p.add_argument("--out", default="osm_defects.tsv")
    a = p.parse_args(argv)
    defects, centre = check(a.input, tuple(a.bbox) if a.bbox else None, tuple(a.centre) if a.centre else None)
    write(defects, centre, a.out)
    counts = Counter(d.kind for d in defects)
    for kind in sorted(counts):
        print("%-24s %d" % (kind, counts[kind]))
    print("%d defects written to %s" % (len(defects), a.out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
