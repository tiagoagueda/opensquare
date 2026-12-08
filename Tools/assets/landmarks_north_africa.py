#!/usr/bin/env python3
"""Generates the base game's landmarks of North Africa (Egypt and Morocco have their own packs).

    python3 Tools/assets/landmarks_north_africa.py [--list]

core.landmarks-north-africa: unique landmarks that stand for real structures in North Africa outside Egypt
(core.landmarks-eg) and Morocco (core.landmarks-ma), so far in Sudan, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entry
305, issue #918). One pack for the region, built as landmarks_north_europe.py is; the models are original and
stylised, true to the scale of the figures below, never traced from drawings or photographs. The Hassan II and
Koutoubia mosques were in this pack before; they moved, under the same asset ids, to core.landmarks-ma when Morocco
reached three entries.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026; "estimated" is chosen here for the model and is in neither source; "stylised" is the model's
simplification):

- Pyramids of Meroë, Begrawiya, Sudan. Wikidata Q456939 gives no height, size or date (nor does OSM: the date is left
  out). OSM way 313649889 (historic=archaeological_site, tourism=attraction, UNESCO site 1336) is the
  site's outline, about 683 by 463 m; inside it OSM maps 40 small square buildings, ten of them tagged
  historic=tomb, tomb=pyramid, the others building=yes of the same shape among them: the model draws all 40 from their
  OSM footprints (4.8 to 18.3 m a side, each set at its own angle), in their places. Heights: no pyramid's own height
  is sourced. No footprint carries a ruins, ruins:* or height tag (all 40 read with the OSM
  API); Wikidata has items for two of them (Q71990802, Pyramid XI, and Q71990805, Pyramid XIX) without a height, and
  OSM does not say which footprint is which (only way 391101936 carries a name, name:pl "Król Natakamani", no number).
  Surveys sought on 8 December 2026, none with a height per pyramid that could be read: F. W. Hinkel, "The Royal
  Pyramids of Meroe. Architecture, Construction and Reconstruction of a Sacred Landscape", Sudan & Nubia 4 (2000),
  gives proportions and building method but no table of heights; A. Riedel et al., "The Qatari Mission for the
  Pyramids of Sudan ... 2015/2016", Sudan & Nubia 20 (2016), describes 3D surveys of single pyramids but gives no
  heights; D. Dunham, The Royal Cemeteries of Kush IV (1957) and V (1963), are not freely available; Hinkel's plans in
  the DAI archive are by appointment. Two figures for the whole group are sourced, from Sudan's documents on the World
  Heritage site (whc.unesco.org/en/list/1336/documents): the nomination text (document 168998) says that most of the
  pyramids stand to half their original height, their summits demolished; the State Party's state of conservation
  report of 2019 (document 219108) says their inclinations are about 70 degrees and that they measured up to 30 m
  high. So per pyramid: OSM ways 193240932 to 193240939, 391101936, 391101937 and 477145568 to 477145595 (40),
  Begrawiya numbers not matched; each is drawn as the whole pyramid its footprint would carry at 70 degrees, cut at
  half that height (the group's sourced figures; each pyramid's own height is derived from them, not surveyed): the
  largest, 18.3 m a side, stands 12.5 m. The origin is the middle of the drawn pyramids' bounds, +Z north (heading 0); the
  layout is not symmetric, so the model is drawn in real axes and mirrored. Stylised: smooth faces, the same cut for
  every pyramid, no offering chapels on their east sides, no ground; one footprint just outside the site's outline
  (way 477145565) is left out. The attraction (outdoor, its ticket, hours and capacity) is estimated.

Not built here: the region's other entries in docs/LANDMARKS_WORLD.md (296 to 302, 306) are not starred.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); the model is drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-north-africa/
the same way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_north_africa.py"

PACK_ID = "core.landmarks-north-africa"
PACK = dict(
    name="Landmarks of North Africa",
    description="Unique landmarks of North Africa (Sudan so far; Egypt and Morocco have their own packs) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of North Africa, placed once per map, at their real place on real maps.",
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


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0, recentre=False):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=recentre, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def attraction(lines):
    return "\n".join(["[attraction]"] + lines + [""])


# ---- places on the globe, real axes and the game's (as landmarks_north_europe.py) ----------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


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


# =============================================================================
# Pyramids of Meroë, Sudan
# =============================================================================

MEROE_ID = "pyramids-of-meroe"
MEROE_SLOPE = 70.0             # degrees: the faces' slope (Sudan's 2019 state of conservation report, about 70)
MEROE_LEFT = 0.5               # the share still standing (the nomination text: most stand to half their height)
MEROE_LAT, MEROE_LON = 16.9367965, 33.7498899   # the site's outline (way 313649889): bounding box middle
# The pyramids' footprints inside the site, metres east (real x) and north (z) of that point (OSM ways 193240932 to
# 193240939, 391101936, 391101937 and 477145568 to 477145595).
MEROE_PYRAMIDS = [
    [(-50.4, 257.8), (-36.9, 252.6), (-41.9, 239.7), (-55.4, 244.9)],
    [(-134.2, 134.9), (-118.3, 130.3), (-122.6, 115.3), (-138.5, 119.8)],
    [(-91.1, 258.6), (-75.7, 252.6), (-81.3, 238.1), (-96.7, 244.0)],
    [(-128.0, 159.1), (-110.2, 156.1), (-113.3, 138.1), (-131.1, 141.0)],
    [(-97.7, 240.8), (-82.3, 234.9), (-87.9, 220.3), (-103.4, 226.3)],
    [(-105.4, 216.1), (-90.0, 210.2), (-95.7, 195.6), (-111.1, 201.6)],
    [(-137.0, 83.3), (-123.7, 85.2), (-121.7, 71.7), (-135.0, 69.8)],
    [(-108.4, 269.4), (-100.5, 271.6), (-98.4, 264.2), (-106.3, 262.0)],
    [(136.8, 292.6), (143.2, 286.8), (137.6, 280.6), (131.2, 286.5)],
    [(37.3, 258.2), (50.8, 253.0), (45.8, 240.1), (32.3, 245.3)],
    [(-88.8, 93.7), (-82.2, 91.1), (-84.8, 84.6), (-91.3, 87.2)],
    [(-148.3, 95.4), (-138.9, 93.9), (-140.2, 85.3), (-149.6, 86.7)],
    [(-142.1, 116.0), (-126.9, 111.3), (-131.3, 97.0), (-146.6, 101.7)],
    [(-96.3, 79.7), (-90.7, 79.3), (-91.2, 73.3), (-96.7, 73.6)],
    [(-85.8, 62.4), (-78.1, 62.2), (-78.3, 54.8), (-85.9, 54.9)],
    [(-71.4, 74.6), (-64.1, 72.4), (-66.2, 65.3), (-73.5, 67.4)],
    [(-62.8, 72.1), (-57.3, 70.1), (-59.4, 64.4), (-64.9, 66.4)],
    [(-64.2, 84.1), (-57.0, 80.8), (-60.2, 74.0), (-67.3, 77.3)],
    [(-66.2, 96.1), (-59.8, 92.8), (-62.9, 86.6), (-69.3, 89.9)],
    [(-60.5, 105.4), (-52.4, 102.7), (-54.9, 95.3), (-63.0, 98.0)],
    [(-32.3, 116.6), (-26.8, 113.7), (-30.0, 107.8), (-35.4, 110.8)],
    [(-45.9, 125.2), (-39.2, 122.0), (-42.9, 114.2), (-49.6, 117.3)],
    [(-51.0, 139.4), (-44.7, 136.7), (-47.6, 130.1), (-53.8, 132.8)],
    [(-42.9, 156.3), (-36.1, 153.4), (-39.3, 146.0), (-46.0, 148.9)],
    [(-61.5, 174.0), (-53.3, 168.6), (-58.1, 161.2), (-66.4, 166.6)],
    [(-65.1, 163.1), (-59.5, 159.7), (-62.7, 154.7), (-68.2, 158.1)],
    [(-62.1, 155.0), (-55.5, 150.7), (-60.1, 143.5), (-66.8, 147.9)],
    [(-82.9, 156.4), (-75.2, 154.3), (-77.5, 146.0), (-85.2, 148.2)],
    [(-78.8, 196.4), (-73.6, 194.1), (-75.6, 189.7), (-80.7, 192.0)],
    [(-82.0, 187.2), (-77.2, 185.0), (-80.2, 178.5), (-85.1, 180.8)],
    [(-95.0, 175.5), (-87.5, 172.4), (-90.4, 165.2), (-98.0, 168.4)],
    [(-110.0, 194.3), (-99.4, 189.9), (-103.9, 179.4), (-114.4, 183.8)],
    [(-118.3, 182.3), (-107.8, 177.7), (-112.7, 166.7), (-123.1, 171.4)],
    [(-109.5, 44.1), (-100.4, 42.2), (-102.4, 33.1), (-111.5, 35.1)],
    [(-131.2, 51.9), (-121.0, 54.4), (-118.1, 43.1), (-128.4, 40.5)],
    [(-124.4, 65.8), (-115.8, 68.1), (-113.6, 59.8), (-122.2, 57.5)],
    [(145.0, 290.9), (149.0, 295.2), (153.3, 291.2), (149.2, 286.9)],
    [(-108.9, 282.3), (-101.9, 283.8), (-100.5, 277.6), (-107.5, 276.0)],
]


def meroe_height(quad):
    """The apex's height a whole pyramid on this footprint would reach: half its mean side at the faces' slope."""
    side = sum(math.dist(quad[i], quad[(i + 1) % 4]) for i in range(4)) / 4
    return side / 2 * math.tan(math.radians(MEROE_SLOPE))


def meroe_real(m):
    for k, quad in enumerate(MEROE_PYRAMIDS):
        cx = sum(p[0] for p in quad) / 4
        cz = sum(p[1] for p in quad) / 4
        mat = "brick_brown" if k % 3 else "render_ochre"
        top = round(meroe_height(quad) * MEROE_LEFT, 2)
        cut = [(cx + (x - cx) * (1 - MEROE_LEFT), cz + (z - cz) * (1 - MEROE_LEFT)) for x, z in quad]
        pts = [(x, 0.0, z) for x, z in quad] + [(x, top, z) for x, z in cut]
        m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def meroe_build(m):
    meroe_real(m)
    finish(m, MEROE_ID)


MEROE_LAT2, MEROE_LON2 = origin_at(meroe_build, MEROE_ID, MEROE_LAT, MEROE_LON, 0.0)


@landmark(
    MEROE_ID, "Pyramids of Meroë",
    "The royal pyramids of Meroë in Sudan, part of the World Heritage site of the Island of Meroë: some forty small, "
    "steep pyramids in the desert, the largest about 18 m a side.",
    "Pyramids of Meroë",
    dict(latitude=MEROE_LAT2, longitude=MEROE_LON2, heading_deg=0.0, osm="way/313649889"),
    storeys=1, jobs=10, basement_levels=0, depth_m=3.0)
def pyramids_of_meroe(m):
    meroe_build(m)


EXTRA[MEROE_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1000", "open = 7", "close = 18", 'days = "daily"',
    "ticket = 10", "stay = 90", "outdoor = true"])


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/" + SCRIPT)
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
    ]
    if "heading_deg" in loc:
        lines.append(f"heading_deg = {num(loc['heading_deg'])}")
    if "osm" in loc:
        lines.append(f"osm = {quote(loc['osm'])}")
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
    # Lights are collected while the models are built: start afresh for each run.
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", SCRIPT)
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
