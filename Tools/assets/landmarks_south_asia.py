#!/usr/bin/env python3
"""Generates the base game's landmarks of South Asia outside India.

    python3 Tools/assets/landmarks_south_asia.py [--list]

core.landmarks-south-asia: unique landmarks that stand for real structures in South Asia (India has a pack of its own,
core.landmarks-in), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a map
made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entry 203). One pack for the region, one generator, built as landmarks_north_europe.py
is; the models are original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (Wikidata through its query service and OpenStreetMap through its API, read on 8 December 2026;
everything "stylised" or "estimated" is in no source). Geometry (lengths, positions) is OpenStreetMap's and heights Wikidata's.

- Padma Bridge, Munshiganj to Shariatpur (2022; Wikidata Q7123825: 6 150 m long, 18.18 m wide, no height). OSM: the railway is one way,
  821981466 (railway=rail, gauge=1676, electrified=no, maxspeed 120, layer 1, tagged with the bridge's Wikidata id), continued by
  the Padma Bridge Rail Link's viaducts (ways 1070253411, 1070253414 to 1070253416, alike); the road above it is two one-way
  carriageways of the Mawa-Bhanga Expressway (highway=motorway, lanes=2 each, layer 2), the northbound ways 550513468,
  1067519232 and 995047310 and the southbound ways 995047311, 1067519237 and 995047314. Along the whole bridge the railway runs
  between the two carriageways, 4.5 to 8.9 m from each, the carriageways 12 to 15 m apart: the road on the upper deck, two lanes
  each way, and the railway on the lower deck, one track, 1676 mm, not electrified, at every point checked from end to end. The
  main bridge is the stretch of the two carriageways' main ways, 1067519232 (5 985 m) and 1067519237 (5 977 m), between their
  ends 14.8 and 12.4 m apart; the ways either side (550513468, 995047310, 995047311, 995047314) and the Padma Bridge Rail Link's
  viaducts, where the railway leaves the road, are the approaches: they are not built, and are left to be snapped to the deck
  ends in the game (#925). The length is OSM's, not Wikidata's 6 150 m: the alignment is the middle line between the two main ways,
  sampled at 25 points from their southern ends to their northern (5 979.9 m along it, 5 966 m on the chord, a line that bends
  about 100 m off its chord); it is built in three pieces of 14, 13 and 14 spans from the southern end, each drawn along the line in its own
  frame (see "Pieces along a line" below), sea datum ([structure] datum = "sea", the river's water taken as sea level, an estimate).
  The railway's speed is OSM's maxspeed (120 km/h); the road has none in OSM and keeps the motorway preset's. Estimated: the number
  of spans (41, equal, 145.9 m), the road's level (26 m above the water, flat), the steel truss (12 m deep, its planes 12.4 m apart,
  panels of 15 m), the rails' level (11 m under the road), the piers (two columns on a pile cap) and the road deck's edges at the
  18.18 m of Wikidata. Symmetric about its axis except for the bend: drawn in real axes and mirrored for the game.

Pieces along a line. A long bridge is cut into pieces of at most 5 km (the game's largest landmark) that join end to end. A piece is
the stretch [s0, s1] of the line: its [location] is the middle of the chord between its two ends (moved by the recentring shift),
its heading the chord's bearing, +Z running along the chord from s0 to s1. Its deck, truss and piers are drawn along the line itself
(each cross-section square to the line where it is), so a piece that bends stays true to it; the decks' lines and [clearance] follow it.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "Tools/assets/landmarks_south_asia.py"

PACK_ID = "core.landmarks-south-asia"
PACK = dict(
    name="Landmarks of South Asia",
    description="Unique landmarks of South Asia beyond India at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


# ---- places on the globe ------------------------------------------------------------------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    e, n = offset(a, b)
    return math.hypot(e, n)


# ---- real axes and the game's -------------------------------------------------------------------------------------

def to_game_axes(m, light_id):
    """Models drawn in real-world axes (+X a right angle clockwise from +Z) are mirrored for the game,
    which negates glTF's X: positions, normals, winding and the model's lights."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]


def finish(m, light_id):
    """Real axes to the game's, then the middle of the bounds on the origin; records the shift."""
    to_game_axes(m, light_id)
    lo, hi = m.bounds()
    sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
    SHIFTS[light_id] = (sx, sz)


def origin_at(build, light_id, lat, lon, heading):
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about, moved by the shift
    finish() took off, forward along the heading and to its right (the real x, the mirror of the model's)."""
    saved = LIGHTS.pop(light_id, None)
    build(Mesh())
    LIGHTS.pop(light_id, None)
    if saved is not None:
        LIGHTS[light_id] = saved
    sx, sz = SHIFTS[light_id]
    h = math.radians(heading)
    forward = (math.sin(h), math.cos(h))
    right = (math.cos(h), -math.sin(h))
    east = forward[0] * sz + right[0] * (-sx)
    north = forward[1] * sz + right[1] * (-sx)
    return move(lat, lon, east, north)


def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees clockwise seen from above (+Z towards +X) about Y."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    pts = []
    for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)):
        pts.append((cx + u * c + v * s, cz - u * s + v * c))
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# ---- pieces along a line ------------------------------------------------------------------------------------------

class Alignment:
    """A line of latitude and longitude points with the distance s along it."""

    def __init__(self, pts):
        self.pts = list(pts)
        self.cum = [0.0]
        for a, b in zip(self.pts, self.pts[1:]):
            self.cum.append(self.cum[-1] + distance(a, b))

    @property
    def length(self):
        return self.cum[-1]

    def at(self, s):
        s = min(max(s, 0.0), self.length)
        for i in range(len(self.pts) - 1):
            if s <= self.cum[i + 1]:
                f = (s - self.cum[i]) / (self.cum[i + 1] - self.cum[i])
                a, b = self.pts[i], self.pts[i + 1]
                return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
        return self.pts[-1]


class Curve:
    """The stretch [s0, s1] of an Alignment in its chord's frame (real axes: +Z along the chord from s0 to s1, +X to its
    right), z from the chord's middle; t is the distance along the line from s0."""

    def __init__(self, align, s0, s1):
        p0, p1 = align.at(s0), align.at(s1)
        self.heading = bearing(p0, p1)
        h = math.radians(self.heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        self.chord = distance(p0, p1)
        self.mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2)
        self.span = s1 - s0
        pts = [(s0, p0)] + [(c, p) for p, c in zip(align.pts, align.cum) if s0 < c < s1] + [(s1, p1)]
        self.ts, self.xz = [], []
        for c, p in pts:
            e, n = offset(p0, p)
            self.ts.append(c - s0)
            self.xz.append((e * rt[0] + n * rt[1], e * fw[0] + n * fw[1] - self.chord / 2))
        self.xz[0], self.xz[-1] = (0.0, -self.chord / 2), (0.0, self.chord / 2)

    def point(self, t):
        t = min(max(t, 0.0), self.span)
        for i in range(len(self.ts) - 1):
            if t <= self.ts[i + 1]:
                f = (t - self.ts[i]) / (self.ts[i + 1] - self.ts[i])
                (xa, za), (xb, zb) = self.xz[i], self.xz[i + 1]
                return (xa + (xb - xa) * f, za + (zb - za) * f)
        return self.xz[-1]

    def tangent(self, t):
        (xa, za), (xb, zb) = self.point(t - 5.0), self.point(t + 5.0)
        d = math.hypot(xb - xa, zb - za)
        return ((xb - xa) / d, (zb - za) / d)

    def at(self, t, u, y):
        """The point u metres to the right of the line at t, y up."""
        (x, z), (dx, dz) = self.point(t), self.tangent(t)
        return (x + u * dz, y, z - u * dx)

    def deg(self, t):
        dx, dz = self.tangent(t)
        return math.degrees(math.atan2(dx, dz))


def ribbon(m, mat, c, ta, tb, u0, u1, y0, y1):
    """A slab along the line from ta to tb, u0 to u1 across it, y0 to y1 high."""
    p = [c.at(ta, u0, y0), c.at(ta, u1, y0), c.at(tb, u1, y0), c.at(tb, u0, y0),
         c.at(ta, u0, y1), c.at(ta, u1, y1), c.at(tb, u1, y1), c.at(tb, u0, y1)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def register_piece(pid, name, description, real_name, osm, curve, build_real, tables, structure):
    """One piece of a bridge: drawn along its curve by build_real(m, curve), mirrored and recentred."""
    def full(m):
        build_real(m, curve)
        finish(m, pid)

    lat, lon = origin_at(full, pid, curve.mid[0], curve.mid[1], curve.heading)
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-x - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at, curve)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(curve.heading, 2), osm=osm),
        structure=structure))


# =============================================================================
# Padma Bridge, Bangladesh
# =============================================================================

PADMA_ID = "padma-bridge"
# The middle line between the two main carriageways (OSM ways 1067519232 and 1067519237, see above), from the southern end to
# the northern, in 24 equal steps along the northbound way.
PADMA_LINE = Alignment([
    (23.4167564, 90.2595236), (23.4188926, 90.2600905), (23.4211062, 90.2605031), (23.4233440, 90.2607168),
    (23.4255887, 90.2607830), (23.4278309, 90.2608314), (23.4300727, 90.2608775), (23.4323147, 90.2609351),
    (23.4345578, 90.2609828), (23.4368001, 90.2610292), (23.4390424, 90.2610756), (23.4412843, 90.2611242),
    (23.4435267, 90.2611741), (23.4457673, 90.2612328), (23.4480077, 90.2613349), (23.4502453, 90.2614751),
    (23.4524815, 90.2616476), (23.4547141, 90.2618630), (23.4569451, 90.2621123), (23.4591709, 90.2623969),
    (23.4613914, 90.2627287), (23.4636071, 90.2631034), (23.4658167, 90.2635158), (23.4680229, 90.2639513),
    (23.4702210, 90.2644316)])
PD_SPANS = 41                                  # equal spans (estimate)
PD_SPAN = PADMA_LINE.length / PD_SPANS
PD_ROAD = 26.0                                 # the road above the water (estimate)
PD_TOP = PD_ROAD - 1.0                         # the truss's top chord, under the road slab
PD_BOT = PD_ROAD - 13.0                        # its bottom chord: 12 m deep (estimate)
PD_RAIL = PD_ROAD - 11.0                       # the top of the rails (estimate)
PD_HALF = 9.09                                 # Wikidata: 18.18 m wide
PD_TRUSS = 6.2                                 # the truss planes either side of the axis (estimate)
PD_PANELS = 10                                 # panels of a span
PD_PIECES = [(0, 14, "padma-bridge-south", "southern stretch"), (14, 27, PADMA_ID, "middle stretch"),
             (27, PD_SPANS, "padma-bridge-north", "northern stretch")]


def padma_build(m, c):
    n_spans = int(round(c.span / PD_SPAN))
    step = c.span / (n_spans * PD_PANELS)
    ts = [k * step for k in range(n_spans * PD_PANELS + 1)]
    for k, (ta, tb) in enumerate(zip(ts, ts[1:])):
        # the road slab with its edge barriers and the median, the railway's floor and ballast inside the truss
        ribbon(m, "concrete", c, ta, tb, -PD_HALF, PD_HALF, PD_ROAD - 0.9, PD_ROAD - 0.15)
        ribbon(m, "asphalt", c, ta, tb, -PD_HALF + 0.4, PD_HALF - 0.4, PD_ROAD - 0.15, PD_ROAD)
        for u0, u1 in ((-PD_HALF, -PD_HALF + 0.4), (PD_HALF - 0.4, PD_HALF), (-0.3, 0.3)):
            ribbon(m, "concrete_light", c, ta, tb, u0, u1, PD_ROAD - 0.15, PD_ROAD + 0.9)
        ribbon(m, "concrete_dark", c, ta, tb, -PD_TRUSS + 0.6, PD_TRUSS - 0.6, PD_BOT + 0.2, PD_RAIL - 0.8)
        ribbon(m, "gravel", c, ta, tb, -2.2, 2.2, PD_RAIL - 0.8, PD_RAIL - 0.2)
        for u in (-0.878, 0.878):                                     # the 1676 mm rails (#988)
            ribbon(m, "steel", c, ta, tb, u - 0.04, u + 0.04, PD_RAIL - 0.18, PD_RAIL)
        for u in (-PD_TRUSS, PD_TRUSS):
            m.beam("paint_grey", c.at(ta, u, PD_TOP), c.at(tb, u, PD_TOP), 1.2)
            m.beam("paint_grey", c.at(ta, u, PD_BOT), c.at(tb, u, PD_BOT), 1.2)
            if k % 2 == 0:
                m.beam("paint_grey", c.at(ta, u, PD_BOT), c.at(tb, u, PD_TOP), 0.9)
            else:
                m.beam("paint_grey", c.at(ta, u, PD_TOP), c.at(tb, u, PD_BOT), 0.9)
    sleepers(m, lambda t, a: c.at(t, a, PD_RAIL - 0.18), 0.0, c.span)    # and their sleepers
    for t in ts:
        for u in (-PD_TRUSS, PD_TRUSS):
            m.beam("paint_grey", c.at(t, u, PD_BOT), c.at(t, u, PD_TOP), 0.7)
        m.beam("paint_grey", c.at(t, -PD_TRUSS, PD_BOT), c.at(t, PD_TRUSS, PD_BOT), 0.8)
    # the piers: a pile cap at the water, two columns and a crosshead under the truss
    for j in range(n_spans + 1):
        t = j * c.span / n_spans
        x, _, z = c.at(t, 0.0, 0.0)
        deg = c.deg(t)
        obox(m, "concrete_dark", x, z, 9.0, 5.0, deg, -3.0, 2.5)
        for u in (-4.2, 4.2):
            cx, _, cz = c.at(t, u, 0.0)
            obox(m, "concrete", cx, cz, 1.8, 1.8, deg, 2.5, PD_BOT - 1.6)
        obox(m, "concrete", x, z, 7.6, 2.2, deg, PD_BOT - 1.6, PD_BOT - 0.6)


def padma_tables(at, c):
    n_spans = int(round(c.span / PD_SPAN))
    solids = []
    for j in range(n_spans + 1):
        x, _, z = c.at(j * c.span / n_spans, 0.0, 0.0)
        gx, gz = at(x, z)
        solids.append((gx, gz, 9.0, 9.0, PD_BOT - 0.6))
    deck, road, rail = [], [], []
    for j in range(n_spans + 1):
        t = j * c.span / n_spans
        x, _, z = c.at(t, 0.0, 0.0)
        gx, gz = at(x, z)
        deck.append((gx, gz, PD_BOT - 0.6))
        road.append((gx, PD_ROAD, gz))
        rail.append((gx, PD_RAIL, gz))
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(PD_HALF)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(PD_ROAD + 1.0 - (PD_BOT - 0.6))}",
        "",
        # OSM, from end to end: the expressway, two lanes each way (lanes=2 on each one-way carriageway) ...
        "[deck-road]",
        'network = "road"',
        'preset = "core.motorway"',
        "lanes = [2, 2]",
        f"line = {rows(road)}",
        "",
        # ... and below it the railway, one track of 1676 mm, not electrified.
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "none"',
        "gauge_mm = 1676",
        f"line = {rows(rail)}",
        "",
    ])


def padma_register():
    for j0, j1, pid, what in PD_PIECES:
        s0, s1 = j0 * PD_SPAN, j1 * PD_SPAN
        name = "Padma Bridge" if pid == PADMA_ID else f"Padma Bridge, {what}"
        register_piece(
            pid, name,
            f"The {what} of the Padma Bridge over the Padma in Bangladesh, opened in 2022 (about 6 km in all; this piece runs "
            f"{s0:.0f} to {s1:.0f} m from the southern end): a steel truss on piers in the river carries the Mawa to Bhanga "
            "expressway (N8) on top, two lanes each way, and a railway of 1676 mm gauge inside it, one track. Joins its neighbours end to end.",
            "Padma Bridge", "way/821981466", Curve(PADMA_LINE, s0, s1), padma_build, padma_tables,
            dict(rail_speed_kmh=120, datum="sea"))


padma_register()


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, SCRIPT)
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
        f"heading_deg = {num(loc['heading_deg'])}",
        f"osm = {quote(loc['osm'])}",
        "",
    ]
    st = a.get("structure")
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "road_advisory_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        if "datum" in st:
            lines.append(f"datum = {quote(st['datum'])}")
        lines.append("")
    pts = LIGHTS.get(a["id"])
    if pts:
        lines.append("[lights]")
        for kind in ("warm", "beacon"):
            of = [p for p in pts if p[0] == kind]
            if of:
                lines.append(f"{kind} = [" + ", ".join(f"[{num(x)}, {num(y)}, {num(z)}]" for _, x, y, z in of) + "]")
        lines.append("")
    return text + "\n" + "\n".join(lines) + "\n" + EXTRA.get(a["id"], "")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_south_asia.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
