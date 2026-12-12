#!/usr/bin/env python3
"""Generates the base game's landmarks of South-East Asia.

    python3 Tools/assets/landmarks_south_east_asia.py [--list]

core.landmarks-south-east-asia: unique landmarks that stand for real structures in Malaysia, Myanmar, Thailand, Vietnam, Laos,
Indonesia and Timor-Leste, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so
a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entries 177, 181, 183, 185, 186, 283, 285, 287 and 293). One pack for the region, one
generator, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below,
never traced from drawings or photographs.

Figures and where they come from: Wikidata (read through its SPARQL endpoint on 8 December 2026) and OpenStreetMap (the objects
named below, read through the OSM API on 8 December 2026; "building:part" heights are the mappers' 3D tagging). Geometry (lengths,
outlines, positions) is OSM's and heights are Wikidata's; where Wikidata has no height, OSM's is kept and said to be. A figure
marked "estimated" is in neither and is a guess; everything "stylised" is shape, not measure. Names are the usual English ones
(OSM's name:en or Wikidata's English label); the native-script names wait for the assets' translations (#821).

- Petronas Towers, Kuala Lumpur (1999; rights: see below). Wikidata Q83063: 1 483 ft (452 m). OSM: way 279944536 (the towers'
  outline at the ground, "Menara Berkembar Petronas") and the building:part ways of each tower (Tower 1, ways 137396348 to
  137396383; Tower 2, ways 137331252 to 137331265): a 58 m plan to 240 m, then set-backs to 53.9 m (295 m), 48.3 m (325 m, the
  83rd level), 38.4 m (355 m), 25.7 m (370 m), 16 m (380 m), 11.7 m (390 m), 7.3 m (400 m), 5.2 m (410 m) and the pinnacle, 1.9 m,
  to 452 m. The towers' centres are 107.1 m apart on a line bearing 49.33 degrees; each has a round annex on its north-west side
  (parts 22.8 m across to 185 m and 21 m to 175 m, 43 m and 30 m off the line) and the skybridge between them is the part from 170
  to 180 m (ways 137396365). The origin is the middle between the two towers' centres; +Z faces bearing 139.33 (away from the
  annexes). Symmetric about the plane between the towers, so the mirror changes nothing. Stylised: the eight-pointed plans (two
  squares turned 45 degrees, the notches filled to 0.8 of the points' radius) up to the 38.4 m tier, round tiers above, the
  annexes' crowns, the skybridge's section (6 m wide, 5 m deep) and its two-legged support, the pinnacle's rings. RIGHTS: César
  Pelli's design (he died in 2019); the model is a stylised mass from the published overall dimensions and the OSM tiers, plain
  steel and glass, not a replica; the owner must do the rights check before release.
- Shwedagon Pagoda, Yangon (Wikidata Q464535: 112 m). OSM: way 117379705 (the stupa, "square plinth" part 779515064, 115.3 by
  113.3 m, 20.11 ft = 6.13 m high, its centre the origin) and its building:part ways: the terraces (539300472, 66.2 m, to 62.4 ft
  = 19.02 m), the octagonal dais (539300473, 46 m, to 88.2 ft = 26.88 m), the circular bands (539300474, 42.5 m, from 26.88 m
  tapering to 51 m), the bell (539300475, 31.8 m, from 32 m tapering to 70 m), an ornamental band (782742026, 23 m, 42 to 47 m)
  and the double lotus (539300479, 7.4 m, 60 to 70 m). Laid out on the cardinal axes (its four stairways, OSM ways 117455415 and
  1554351426 to 1554351428, run north, east, south and west): heading 0, symmetric. Estimated: everything above 70 m (the
  banana bud to 100 m, the hti umbrella to 109.5 m, the vane and the orb to the 112 m), the bell's curve inside the tagged
  envelope, the small stupas round the terrace (eight, after OSM's ways 444470092 to 444470111, 34.55 ft = 10.5 m, drawn at
  the terrace's corners and mid-sides, not at their mapped places).
- Wat Arun, Bangkok (Wikidata Q724970, 1656; no height). OSM: way 23481741 (the temple's grounds, opening_hours Mo-Su
  08:30-18:00), the central prang's base (building:part 1020893594, a square 66.9 m a side, its sides facing bearings 71.3,
  161.3, 251.3 and 341.3; its centre is the origin) and the four satellite prangs (ways 1148151954 to 1148151957, 9.3 m square,
  29.5 to 29.9 m from the centre on the diagonals). Heading 71.3: the front towards the Chao Phraya, east. Symmetric four ways,
  no mirror. Estimated: the central prang's height (72 m: no source here gives it; docs/LANDMARKS_WORLD.md has "?"), the
  satellite prangs' height (30 m), the base's two terraces (6 m and 14 m), the prangs' profiles (stylised: a square stepped body,
  a corncob tower of rings, a spire).
- Long Biên Bridge, Hanoi (1902). Wikidata Q2670019: 1 680 m long (not used: the length is OSM's), height 13.5 m (Wikidata does not say what it measures: taken
  as the rails' level above the river, which is an interpretation). OSM: way 874082896 (the bridge's outline, man_made=bridge,
  bridge:structure=truss), and every way on it, read end to end: the railway (ways 28366870, 1 690.5 m, and 702874832, 40.1 m
  at the west end: railway=rail, gauge 1000, electrified=no, one track, maxspeed 80 and 60 on the short way), two roads
  (highway=residential, lanes=1, oneway=yes, motorcar=no, hgv=no, motorcycle=yes, maxheight 3.2, lit=yes, surface concrete):
  way 452316545 eastbound, 3.4 m north of the rails, from 0 to 1 690.5 m, and ways 163049860 and 1576542464 westbound, 3.2 m
  south of them, from 1 690.5 m to -40 m; and two footways (footway=sidewalk), way 1525696394 north (0.9 to 1 691 m) and way
  1529278940 south (-39.5 to 1 691.5 m). Chainage is measured from the start of way 28366870 (21.0402192, 105.8506891) along
  the railway's line, bearing 67.23 degrees; the outline runs from -40.1 to 1 690.6 m (1 730.7 m, against Wikidata's 1 680 m)
  and is 12 m wide, except its westernmost 40 m, which carry only the railway, the westbound road and the south footway (the
  outline there is 7.5 m wide, from 1.5 m north of the rails): the eastbound road and the north footway come onto the bridge
  at chainage 0. So the decks: the railway (one metre-gauge track, not electrified, 80 km/h) in the middle from end to end, a
  one-lane one-way road each side of it (eastbound on the north side from chainage 0, westbound on the south side over the whole
  length: traffic keeps left on the bridge) and a footway outside each road. The outline widens at five places (chainage 279 to
  314, 440 to 478, 642 to 677, 839 to 877 and 1 019 to 1 032 m, to 7.0 to 8.7 m from the rails): drawn as platforms beside the
  deck over piers; what they are is not in the sources. Straight; drawn in real-world axes (+X a right angle clockwise from +Z,
  the bearing 67.23) and mirrored for the game, the north side being on the model's left. Estimated or stylised: the 20 spans
  (piers at the five widenings and evenly between them: spans of 81 to 100 m), the trusses (two planes 2.3 m either side of the
  track, the top chord 5 m above the rails at the piers rising to 9 m at mid-span), the roads' and footways' widths (2.5 m and
  0.95 m, inside the outline's 12 m) and their level (that of the rails), the piers (7 by 4 m), the lamps every 50 m (OSM: lit).
  The two roads are for motorcycles, bicycles and people on foot only (OSM: motorcar=no, hgv=no, motorcycle=yes): one-lane
  one-way streets whose lane is for motorcycles and bicycles (lane_users, #926).
- Monas (Monumen Nasional), Jakarta (1975; rights: see below). Wikidata Q145151: 137 m. OSM: way 1159084257 (the monument's
  outline with its four stairs, 91.8 m square, axis-aligned: heading 0) and its building:part ways, all about one centre (the
  origin): the base platform (1158719601, 63.5 m, to 6 m), the four stairs (1158462164, 1158713744 to 1158713746, 6 m), the cup
  (the parts 24 m from 6.6 to 14 m, 27.2 m to 15 m, 29.6 m to 16 m, 35.8 m to 17 m, 40.5 m from 17 to 21 m, 18.8 m from 21 to
  23 m), the obelisk (1158742900, 13.1 m at 23 m tapering towards 108 m; its core 1158893328, 7.2 m), the viewing platform
  (1158713753, 13.1 m, 108 to 115 m) and the flame (1174760263, 7.8 m from 115 m; OSM tags its top at 132 m, the OSM outline's
  description gives 132 m too, Wikidata 137 m: the model takes Wikidata's 137 m and draws the flame from 115 to 137 m). Symmetric.
  Stylised: the flame (a gold cone and four tongues). RIGHTS: designer not recorded, finished 1975; the model is a stylised mass
  from the published overall dimensions and the OSM tiers, not a replica; the owner must do the rights check before release.
- Japanese Covered Bridge (Chùa Cầu), Hội An (Wikidata Q1091054: 18 m long; no height, no date). OSM: way 39268284 (highway=
  footway, bridge, covered, surface wood, vehicle=no, layer 1), 18.2 m from its west end to its east end on a bearing of 94.45
  degrees: the heading, its middle the origin; the model is OSM's 18.2 m long (Wikidata's 18 m is not used). Way 631074476
  (building=bridge) is the roof's outline: 6.6 m wide over the bridge (from 4.2 m north of the footway to 2.6 m south of it)
  and, on the north side, the temple, 7.3 by 8.5 m, from 4.2 to 11.5 m north of the footway. The deck: the footway, a path deck
  (core.footpath) from end to end. Ground datum, as the Long Biên. Estimated: the walking level (0.6 m), the eaves (3.4 m) and
  ridge (5.8 m) of the bridge's roof, the temple's hipped roof (to 6.4 m), the two piers in the stream and the abutments (to
  2.5 m below the banks), the posts and the benches. Asymmetric: drawn in real axes and mirrored for the game.
- Pha That Luang, Vientiane (Wikidata Q1059720, 1566; no height in Wikidata or OSM). OSM relation 273288 (amenity=
  place_of_worship, building=yes, opening_hours Mo-Su 8:00-17:00, charge 10 000 LAK): its outer way 41502990 is the cloister,
  100.4 by 95.6 m, its sides square to bearings 76.4 and 166.4 (the heading 76.4; the middle of that rectangle is the origin);
  its inner way 41502991 the courtyard, 83.9 by 79.9 m; its other outer way 41502992 the stupa's base, 57.8 by 59.2 m. The gates
  (OSM barrier=gate nodes 670442298, 670446130, 670446132 and 1133619155) stand in the middle of the four sides. Four-fold
  symmetric. Estimated: the stupa's height (45 m) and every level in it (the base to 3 m, the second terrace to 7 m with 28
  small spires round it, the lotus terrace, the bulb and the four-sided spire), the cloister's walls (4.5 m) and roof (7 m),
  the gates (8 m, gilded roofs to 12 m). Stylised: the shapes.
- Wat Phra Kaew, Bangkok (Wikidata Q1045876, 1785; no height in Wikidata or OSM). OSM: way 230010054 (the grounds, 150 by 148 m
  on its axis, bearing 84.3: the heading; opening_hours 08:30-16:30 daily, the rule that applies to every day); the painted
  gallery (relation 10124, building=roof, artwork_type=mural) round the courtyard of its inner ways 23756301 and 782453394, drawn
  6 m wide outside that courtyard (about the width between the relation's inner and outer ways); the buildings, at their mapped
  centres and turned to their mapped axes: the ordination hall of the Emerald Buddha (way 23482983, 60.3 by 27.6 m), Phra Si
  Rattana Chedi (23482988, 15.8 m across), the Phra Mondop (23482989, 13.5 by 14.3 m), Prasat Phra Thep Bidon (23482990, 32.2
  by 31.7 m), the two golden chedis (229771456 and 229771457, 9 m), the eight prangs east of the gallery (23482991 to
  23482998, 9 m), Ho Phra Nak (23482985), Ho Monthian Tham (23482986) and the Wihan Yot (23482987). The origin is the middle of
  the grounds' outline, moved by the recentring. Estimated: every height (the pantheon's prang 42 m, the chedi 40 m, the
  mondop's spire 30 m, the ordination hall's roofs 24 m, the prangs 22 m, the golden chedis 16 m, the halls 12 to 16 m, the
  gallery 4.5 m to its eaves and 7 m to its ridge). Stylised: the roofs (stacked gables), the spires, the prangs (as Wat
  Arun's). The other buildings of the Grand Palace are not part of this asset. Drawn in real axes and mirrored for the game.
- Cristo Rei of Dili, Timor-Leste (1996; rights: see below). Wikidata Q680813 has no height; OSM node 503791961 (tourism=
  artwork, artwork_type=statue, material=copper, height 27, start_date 1996-10-15) gives 27 m: the model is 27 m high, and the
  node is the origin. The round summit platform round it is OSM way 253623227 (36.4 m across, its centre 9.8 m north-east of
  the node), drawn where it is mapped. The heading (221.72) is an estimate of where the statue faces: towards Dili, the bearing
  to its OSM place node 262310617. Estimated: the plinth (to 2.4 m), the globe (7.2 m across) and the figure's proportions,
  the arms' span (14 m). Drawn in real axes and mirrored for the game. RIGHTS: a 1996 statue; Wikidata records no sculptor
  (OSM's architect tag names Mochamad Syailillah); the model is a plain copper mass from the published overall height, a robed
  figure with its arms out on a globe, with no face or detail, not a replica; the owner must do the rights check before
  release.
- Attractions: the hours of Wat Arun, Monas, Pha That Luang and Wat Phra Kaew are OSM's (opening_hours); OSM's capacity:persons
  (50-100) gives the Cristo Rei's 100; all other hours, every ticket price (in euros, as the game counts) and the other
  capacities are estimates.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_south_east_asia.py"

lowpoly.MATERIALS.update({
    "gold": (0.82, 0.66, 0.22, 0.6, 0.4),
    "stone_cream": (0.80, 0.75, 0.64, 0.0, 0.95),
    "porcelain": (0.86, 0.84, 0.78, 0.1, 0.5),       # Wat Arun's prangs, clad in shells of porcelain
    "marble_white": (0.88, 0.87, 0.84, 0.0, 0.6),
    "bridge_grey": (0.36, 0.38, 0.40, 0.5, 0.6),     # the Long Bien's steel trusses
    "roof_orange": (0.78, 0.36, 0.12, 0.1, 0.5),     # Wat Phra Kaew's glazed roof tiles
    "roof_green": (0.16, 0.42, 0.26, 0.1, 0.5),
    "copper": (0.62, 0.40, 0.26, 0.7, 0.45),         # the Cristo Rei of Dili
})

PACK_ID = "core.landmarks-south-east-asia"
PACK = dict(
    name="Landmarks of South-East Asia",
    description="Unique landmarks of Malaysia, Myanmar, Thailand, Vietnam, Laos, Indonesia and Timor-Leste at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South-East Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R
REPLICA = " The model is a stylised mass from the published overall dimensions, not a replica."


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def attraction(asset_id, kind, capacity, open_h, close_h, days, ticket, stay, outdoor):
    EXTRA[asset_id] = EXTRA.get(asset_id, "") + "\n".join([
        "[attraction]",
        f'kind = "{kind}"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {num(open_h)}",
        f"close = {num(close_h)}",
        f'days = "{days}"',
        f"ticket = {num(ticket)}",
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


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
    return math.hypot(*offset(a, b))


def along(a, b, s):
    """The point s metres from a towards b."""
    e, n = offset(a, b)
    d = math.hypot(e, n)
    return move(a[0], a[1], e / d * s, n / d * s)


def local(origin, heading, p):
    """Real-world model axes (x to the right of the heading, z along it) of the point p about origin."""
    e, n = offset(origin, p)
    h = math.radians(heading)
    return (e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h))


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
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about,
    moved by the shift finish() took off (the real x is the mirror of the model's)."""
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


def game_point(light_id, x, y, z):
    """A point drawn in real axes, in the finished model's axes (mirrored and recentred)."""
    sx, sz = SHIFTS[light_id]
    return (round(-x - sx, 3) + 0.0, round(y, 3), round(z - sz, 3) + 0.0)


# ---- shapes ---------------------------------------------------------------------------------------------------------

def ring_prism(m, mat, cx, cz, pts, y0, y1):
    """A prism over a polygon that is star-shaped about (cx, cz): points [(x, z)] in order round it."""
    n = len(pts)
    centre = (cx, (y0 + y1) / 2, cz)
    for i in range(n):
        (xa, za), (xb, zb) = pts[i], pts[(i + 1) % n]
        m.face(mat, [(xa, y0, za), (xb, y0, zb), (xb, y1, zb), (xa, y1, za)], centre)
        m.face(mat, [(cx, y1, cz), (xa, y1, za), (xb, y1, zb)], centre)
        m.face(mat, [(cx, y0, cz), (xa, y0, za), (xb, y0, zb)], centre)


def star(cx, cz, r, rot=0.0, inner=0.8):
    """The eight-pointed plan: 16 corners, the points at r, the notches at inner * r."""
    out = []
    for k in range(16):
        a = math.radians(rot + 22.5 * k)
        rr = r if k % 2 == 0 else r * inner
        out.append((cx + rr * math.sin(a), cz + rr * math.cos(a)))
    return out


def square(cx, cz, half, deg=0.0):
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    return [(cx + u * c + v * s, cz - u * s + v * c) for u, v in ((-half, -half), (half, -half), (half, half), (-half, half))]


def sq_frustum(m, mat, cx, cz, h0, h1, y0, y1, deg=0.0):
    """A square frustum: half sides h0 at y0 and h1 at y1."""
    b, t = square(cx, cz, h0, deg), square(cx, cz, h1, deg)
    p = [(x, y0, z) for x, z in b] + [(x, y1, z) for x, z in t]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def octagon(cx, cz, r):
    return [(cx + r * math.sin(math.radians(22.5 + 45 * k)), cz + r * math.cos(math.radians(22.5 + 45 * k))) for k in range(8)]


# =============================================================================
# Petronas Towers, Kuala Lumpur (rights: model stylised from published overall dimensions only)
# =============================================================================

PETRONAS_ID = "petronas-towers"
PT_T1 = (3.1576055, 101.7114258)            # OSM building:part centres of Tower 1 and Tower 2
PT_T2 = (3.1582332, 101.7121574)
PT_MID = ((PT_T1[0] + PT_T2[0]) / 2, (PT_T1[1] + PT_T2[1]) / 2)
PT_HEADING = round((bearing(PT_T1, PT_T2) + 90.0) % 360.0, 2)     # 139.33: +Z away from the annexes
PT_H = 452.0
# The tiers (OSM building:part): the plan's width and the top of each tier.
PT_TIERS = [(58.2, 240.0), (53.9, 295.0), (48.3, 325.0), (38.4, 355.0), (25.7, 370.0), (16.0, 380.0), (11.7, 390.0),
            (7.3, 400.0), (5.2, 410.0)]
PT_ANNEX = [((3.1579243, 101.7112046), (3.1584902, 101.7118666), 22.8, 185.0),     # the annexes' parts: centres, width, top
            ((3.1578245, 101.7112715), (3.1584092, 101.7119554), 21.0, 175.0)]
PT_BRIDGE = (170.0, 180.0)


def petronas_tower(m, cx, cz):
    y0 = 0.0
    for k, (w, top) in enumerate(PT_TIERS):
        r = w / 2
        if w >= 38.0:
            ring_prism(m, "steel", cx, cz, star(cx, cz, r), y0, top - 1.2)
            ring_prism(m, "glass", cx, cz, star(cx, cz, r * 0.97), top - 1.2, top)
        else:
            m.frustum("steel", cx, cz, r, r * 0.96, y0, top - 0.8, seg=16)
            m.frustum("glass", cx, cz, r * 0.96, r * 0.9, top - 0.8, top, seg=16)
        y0 = top
    # glazed bands on the main shaft, every 4 levels (stylised)
    for y in range(12, 236, 16):
        ring_prism(m, "glass", cx, cz, star(cx, cz, 29.4), float(y), float(y) + 4.0)
    # the pinnacle, with its rings and a ball
    m.frustum("steel", cx, cz, 0.95, 0.3, 410.0, PT_H - 1.0, seg=8)
    for y in (418.0, 428.0, 438.0):
        m.frustum("steel", cx, cz, 1.6, 1.6, y, y + 1.2, seg=8)
    m.ellipsoid("steel", cx, 422.0, cz, 2.0, 2.0, 2.0, seg=8, rings=4)
    beacon(PETRONAS_ID, m, cx, PT_H - 1.0, cz)
    for dx in (-2.8, 2.8):
        beacon(PETRONAS_ID, m, cx + dx, 409.0, cz)


def petronas_real(m):
    c1 = local(PT_MID, PT_HEADING, PT_T1)
    c2 = local(PT_MID, PT_HEADING, PT_T2)
    for c in (c1, c2):
        petronas_tower(m, c[0], c[1])
    for (p1, p2, w, top) in PT_ANNEX:
        for p in (p1, p2):
            x, z = local(PT_MID, PT_HEADING, p)
            m.frustum("steel", x, z, w / 2, w / 2 * 0.95, 0.0, top - 6.0, seg=16)
            m.frustum("glass", x, z, w / 2 * 0.95, w / 2 * 0.7, top - 6.0, top, seg=16)
    # the skybridge between the towers' faces, and its two legs to the towers lower down (stylised)
    y0, y1 = PT_BRIDGE
    za = (c1[1] + c2[1]) / 2
    xa, xb = sorted((c1[0], c2[0]))
    m.box("steel", xa + 20.0, xb - 20.0, y0, y1 - 5.0, za - 3.0, za + 3.0)
    m.box("glass", xa + 20.0, xb - 20.0, y1 - 5.0, y1, za - 3.0, za + 3.0)
    xm = (xa + xb) / 2
    for s in (-1, 1):
        m.beam("steel", (xm + s * 4.0, y0, za), (xm + s * 28.0, 120.0, za), 1.6)


def petronas_build(m):
    petronas_real(m)
    finish(m, PETRONAS_ID)


PT_LAT, PT_LON = origin_at(petronas_build, PETRONAS_ID, PT_MID[0], PT_MID[1], PT_HEADING)


@landmark(
    PETRONAS_ID, "Petronas Towers",
    "Kuala Lumpur's twin office towers, finished in 1999, 452 m to the tops of their pinnacles: two steel and glass towers on "
    "eight-pointed plans that step in as they rise, each with a round annex, joined by a skybridge between 170 and 180 m." + REPLICA,
    "Petronas Towers",
    dict(latitude=PT_LAT, longitude=PT_LON, heading_deg=PT_HEADING, osm="way/279944536"),
    storeys=83, jobs=10000, basement_levels=5, depth_m=20.0)
def petronas(m):
    petronas_build(m)


# The skybridge and the observation deck: hours, ticket (in euros) and capacity are estimates.
attraction(PETRONAS_ID, "landmark", 1500, 9, 21, "tue-sun", 20, 60, False)


# =============================================================================
# Shwedagon Pagoda, Yangon
# =============================================================================

SHWE_ID = "shwedagon-pagoda"
SH_LAT, SH_LON = 16.7983376, 96.1496009      # the centre of the square plinth (OSM 779515064)
SH_H = 112.0                                 # Wikidata
FT = 0.3048
SH_PLINTH = (115.3 / 2, 113.3 / 2, 20.11 * FT)
SH_TERRACE = (66.2 / 2, 62.4 * FT)
SH_DAIS = (46.0 / 2, 88.2 * FT)


def shwedagon_real(m):
    hx, hz, y1 = SH_PLINTH
    m.box("concrete_light", -hx, hx, 0.0, y1, -hz, hz)
    m.box("paving", -hx + 1.0, hx - 1.0, y1, y1 + 0.1, -hz + 1.0, hz - 1.0)
    # the terraces: three square steps, gold, from the plinth to 19 m
    ht, top = SH_TERRACE
    for k in range(3):
        a, b = y1 + (top - y1) * k / 3, y1 + (top - y1) * (k + 1) / 3
        h = ht - 3.0 * k
        sq_frustum(m, "gold", 0.0, 0.0, h, h - 0.8, a, b)
    # the octagonal dais
    ring_prism(m, "gold", 0.0, 0.0, octagon(0.0, 0.0, SH_DAIS[0] / math.cos(math.radians(22.5))), top, SH_DAIS[1])
    # the circular bands (kyi-wun): rings stepping in from 42.5 m to the bell's foot
    y = SH_DAIS[1]
    for k, r in enumerate((21.25, 20.2, 19.1, 18.0, 17.0)):
        m.frustum("gold", 0.0, 0.0, r, r - 0.6, y, y + 1.0, seg=24)
        y += 1.0
    # the bell: a convex curve inside the tagged envelope (31.8 m at 32 m, a point at 70 m), from the bands
    prof = [(y, 16.5), (34.0, 15.9), (40.0, 15.0), (46.0, 13.2), (52.0, 10.6), (57.0, 7.6), (60.0, 5.2)]
    for (ya, ra), (yb, rb) in zip(prof, prof[1:]):
        m.frustum("gold", 0.0, 0.0, ra, rb, ya, yb, seg=24)
    m.frustum("gold", 0.0, 0.0, 11.6, 11.6, 42.0, 47.0, seg=24)        # the ornamental band (OSM: 23 m, 42 to 47 m)
    # the double lotus, 7.4 m, to 70 m
    m.frustum("gold", 0.0, 0.0, 3.7, 4.4, 60.0, 64.0, seg=16)
    m.frustum("gold", 0.0, 0.0, 3.0, 3.7, 64.0, 66.0, seg=16)
    m.frustum("gold", 0.0, 0.0, 3.0, 3.7, 66.0, 70.0, seg=16)
    # the banana bud, the hti umbrella, the vane and the orb (estimated)
    m.frustum("gold", 0.0, 0.0, 3.2, 0.7, 70.0, 100.0, seg=16)
    for k, (a, b, r) in enumerate(((100.0, 102.0, 1.8), (102.0, 104.0, 1.5), (104.0, 106.0, 1.2), (106.0, 108.0, 0.9),
                                    (108.0, 109.5, 0.6))):
        m.frustum("gold", 0.0, 0.0, r, r * 0.6, a, b, seg=12)
    m.box("gold", -0.08, 0.08, 109.5, 110.6, -0.9, 0.9)               # the vane
    m.ellipsoid("gold", 0.0, 111.3, 0.0, 0.7, 0.7, 0.7, seg=8, rings=4)
    m.frustum("gold", 0.0, 0.0, 0.08, 0.0, 111.8, SH_H, seg=4)
    beacon(SHWE_ID, m, 0.0, 104.0, 1.6)
    # eight small stupas on the plinth round the terraces (stylised: OSM maps many, 10.5 m high)
    for k in range(8):
        a = math.radians(45.0 * k)
        r = 40.0 if k % 2 else 44.0
        x, z = r * math.sin(a), r * math.cos(a)
        sq_frustum(m, "gold", x, z, 2.2, 2.0, y1, y1 + 2.5)
        m.frustum("gold", x, z, 1.8, 0.1, y1 + 2.5, 10.5 + y1, seg=8)
    # the four stairways' roofs, cardinal, at the plinth's edge
    for k in range(4):
        a = math.radians(90.0 * k)
        x, z = (hx + 4.0) * math.sin(a), (hz + 4.0) * math.cos(a)
        w, d = (8.0, 10.0) if k % 2 == 0 else (10.0, 8.0)
        m.cbox("roof_red", x, z, w, d, 0.0, y1)


def shwedagon_build(m):
    shwedagon_real(m)
    finish(m, SHWE_ID)


SH_LAT2, SH_LON2 = origin_at(shwedagon_build, SHWE_ID, SH_LAT, SH_LON, 0.0)


@landmark(
    SHWE_ID, "Shwedagon Pagoda",
    "Yangon's great Buddhist stupa on its hill, 112 m high: a gilded bell rising from a square plinth 115 m across, "
    "terraces and an octagonal dais, crowned by a double lotus, a slender banana bud and a jewelled umbrella, the hti, with small "
    "stupas and shrines round it. Covered stairways climb to it from the four points of the compass.",
    "Shwedagon Pagoda",
    dict(latitude=SH_LAT2, longitude=SH_LON2, heading_deg=0.0, osm="way/117379705"),
    storeys=1, jobs=150, basement_levels=0, depth_m=4.0)
def shwedagon(m):
    shwedagon_build(m)


# Open to visitors from early morning till late (hours, ticket in euros and capacity are estimates).
attraction(SHWE_ID, "landmark", 10000, 4, 22, "daily", 8, 90, True)


# =============================================================================
# Wat Arun, Bangkok
# =============================================================================

ARUN_ID = "wat-arun"
WA_LAT, WA_LON = 13.7436944, 100.4889019     # the centre of the central prang's base (OSM 1020893594)
WA_HEADING = 71.3                            # its sides face 71.3, 161.3, 251.3 and 341.3; the front to the river (east)
WA_BASE = 66.9 / 2
WA_H = 72.0                                  # estimated
WA_SAT_H = 30.0                              # estimated
WA_SATS = [(13.7438142, 100.4886540), (13.7439317, 100.4890234), (13.7435761, 100.4891471), (13.7434553, 100.4887817)]


def prang(m, cx, cz, half, h, mat="porcelain"):
    """A Khmer-style prang: a square stepped body, a tower of rings narrowing to a rounded top, and a spire (stylised)."""
    y = 0.0
    body = h * 0.32
    for k in range(4):                                  # the stepped body
        a, b = body * k / 4, body * (k + 1) / 4
        hh = half * (1.0 - 0.12 * k)
        sq_frustum(m, mat, cx, cz, hh, hh * 0.95, a, b)
        m.box("concrete_light", cx - hh * 0.98, cx + hh * 0.98, b - 0.15 * h / 40, b, cz - hh * 0.98, cz + hh * 0.98)
    y = body
    r = half * 0.62
    tower = h * 0.5
    n = 7
    for k in range(n):                                  # the corncob tower: rings narrowing, each with a waist
        a = y + tower * k / n
        b = y + tower * (k + 1) / n
        rk = r * (1.0 - 0.5 * (k / n) ** 1.6)
        rn = r * (1.0 - 0.5 * ((k + 1) / n) ** 1.6)
        m.frustum(mat, cx, cz, rk, rn * 1.04, a, a + (b - a) * 0.7, seg=12)
        m.frustum("concrete_light", cx, cz, rn * 1.04, rn * 0.9, a + (b - a) * 0.7, b, seg=12)
    y += tower
    m.frustum(mat, cx, cz, r * 0.5, r * 0.25, y, y + h * 0.06, seg=12)
    m.frustum("gold", cx, cz, r * 0.12, 0.0, y + h * 0.06, h, seg=8)


def wat_arun_real(m):
    # the base: two terraces with stairs up the middle of each side (estimated levels)
    sq_frustum(m, "concrete_light", 0.0, 0.0, WA_BASE, WA_BASE - 1.0, 0.0, 6.0)
    sq_frustum(m, "porcelain", 0.0, 0.0, 16.0, 15.0, 6.0, 14.0)          # inside the satellite prangs
    for k in range(4):
        a = math.radians(90.0 * k)
        ux, uz = math.sin(a), math.cos(a)
        for (r0, r1, y0, y1) in ((WA_BASE + 4.0, WA_BASE - 1.0, 0.0, 6.0), (23.0, 15.5, 6.0, 14.0)):
            p = []
            wx, wz = uz * 2.5, -ux * 2.5
            for rr, yy in ((r0, y0), (r1, y1)):
                p += [(ux * rr - wx, yy, uz * rr - wz), (ux * rr + wx, yy, uz * rr + wz)]
            q = p + [(ux * r1 - wx, y0, uz * r1 - wz), (ux * r1 + wx, y0, uz * r1 + wz)]
            m.solid("concrete", q, [(0, 1, 3, 2), (0, 1, 5, 4), (2, 3, 5, 4), (0, 2, 4), (1, 3, 5)])
    # the central prang on the upper terrace
    prang(m, 0.0, 0.0, 15.0, WA_H)
    # the four satellite prangs at their mapped places, on the lower terrace
    for p in WA_SATS:
        x, z = local((WA_LAT, WA_LON), WA_HEADING, p)
        prang(m, x, z, 4.65, WA_SAT_H)


def wat_arun_build(m):
    wat_arun_real(m)
    finish(m, ARUN_ID)


WA_LAT2, WA_LON2 = origin_at(wat_arun_build, ARUN_ID, WA_LAT, WA_LON, WA_HEADING)


@landmark(
    ARUN_ID, "Wat Arun",
    "The Temple of Dawn on the west bank of the Chao Phraya in Bangkok, founded in the 17th century: a central prang, a "
    "steep terraced tower in the Khmer style, on a square base 67 m across with four smaller prangs at its corners.",
    "Wat Arun",
    dict(latitude=WA_LAT2, longitude=WA_LON2, heading_deg=WA_HEADING, osm="way/1020893594"),
    storeys=1, jobs=60, basement_levels=0, depth_m=4.0)
def wat_arun(m):
    wat_arun_build(m)


# OSM opening_hours Mo-Su 08:30-18:00; ticket (in euros) and capacity are estimates.
attraction(ARUN_ID, "landmark", 6000, 8.5, 18, "daily", 3, 60, True)


# =============================================================================
# Long Biên Bridge, Hanoi
# =============================================================================

LB_ID = "long-bien-bridge"
LB_A = (21.0402192, 105.8506891)             # the start of the railway's way 28366870: chainage 0
LB_B = (21.0461032, 105.8657089)             # its end, chainage 1 690.5
LB_HEADING = round(bearing(LB_A, LB_B), 2)   # 67.23, west (Hoan Kiem) to east (Gia Lam)
LB_T0, LB_T1 = -40.1, 1690.6                 # the outline's ends on the line
LB_TM = (LB_T0 + LB_T1) / 2
LB_SOUTH0 = 0.0                              # the eastbound road and the north footway start here
LB_RAIL = 13.5                               # top of the rails above the river: Wikidata's height (interpretation)
LB_FLOOR = LB_RAIL - 1.5                     # underside of the floor and the trusses' bottom chord
LB_TRUSS_X = 2.3
LB_ROAD = (2.55, 5.05)                       # each road's inner and outer edge from the rails
LB_EDGE = 6.0                                # the outline's half-width
LB_ROAD_X = (LB_ROAD[0] + LB_ROAD[1]) / 2
LB_PATH_X = (LB_ROAD[1] + LB_EDGE) / 2
# Piers: at the five widenings of the outline, and evenly between them and the abutments.
LB_WIDE = [(279.1, 314.3, 7.3), (439.7, 477.9, 8.6), (642.0, 677.2, 7.3), (838.8, 877.0, 8.6), (1019.1, 1032.1, 7.0)]


def lb_piers():
    fixed = [LB_T0] + [(a + b) / 2 for a, b, _ in LB_WIDE] + [LB_T1]
    counts = [4, 2, 2, 2, 2, 8]
    out = [LB_T0]
    for (a, b), n in zip(zip(fixed, fixed[1:]), counts):
        out += [a + (b - a) * k / n for k in range(1, n + 1)]
    return out


LB_PIERS = lb_piers()


def lb_top(t, ta, tb):
    """The trusses' top chord over a span: 5 m above the rails at the piers, 9 m at mid-span (stylised)."""
    return LB_RAIL + 5.0 + 4.0 * math.sin(math.pi * (t - ta) / (tb - ta))


def lb_real(m):
    z = lambda t: t - LB_TM
    # the floor under the whole: narrower west of chainage 0, where the north side is not on the bridge
    for ta, tb, x0 in ((LB_T0, LB_SOUTH0, -1.6), (LB_SOUTH0, LB_T1, -LB_EDGE)):
        m.box("bridge_grey", x0, LB_EDGE, LB_FLOOR, LB_FLOOR + 0.6, z(ta), z(tb))
        # the track: ballast and two rails a metre apart
        m.box("gravel", -1.6, 1.6, LB_FLOOR + 0.6, LB_RAIL - 0.2, z(ta), z(tb))
        for r in (-0.5, 0.5):
            m.box("steel", r - 0.04, r + 0.04, LB_RAIL - 0.2, LB_RAIL, z(ta), z(tb))
    sleepers_z(m, 0.0, LB_RAIL - 0.18, z(LB_T0), z(LB_T1), length=2.0)    # metre-gauge sleepers under the rails (#988)
    sides = [(1, LB_T0), (-1, LB_SOUTH0)]                  # (+x is south: the westbound road, over the whole length)
    for s, ta in sides:
        a, b = sorted((s * LB_ROAD[0], s * LB_ROAD[1]))
        m.box("concrete", a, b, LB_FLOOR + 0.6, LB_RAIL, z(ta), z(LB_T1))
        a, b = sorted((s * LB_ROAD[1], s * LB_EDGE))
        m.box("paving", a, b, LB_FLOOR + 0.6, LB_RAIL + 0.15, z(ta), z(LB_T1))
        a, b = sorted((s * (LB_EDGE - 0.08), s * LB_EDGE))
        m.box("iron", a, b, LB_RAIL + 0.15, LB_RAIL + 1.2, z(ta), z(LB_T1))
        # lamps every 50 m on the outer railing (OSM: lit)
        t = ta + 25.0
        while t < LB_T1 - 10.0:
            x = s * (LB_EDGE - 0.2)
            m.box("iron", x - 0.08, x + 0.08, LB_RAIL + 0.15, LB_RAIL + 6.0, z(t) - 0.08, z(t) + 0.08)
            m.box("light_warm", x - 0.3, x + 0.3, LB_RAIL + 6.0, LB_RAIL + 6.4, z(t) - 0.3, z(t) + 0.3)
            lamp_light(LB_ID, x, LB_RAIL + 6.2, z(t))
            t += 50.0
    # the widenings of the outline: platforms beside the deck, on both sides
    for ta, tb, w in LB_WIDE:
        for s in (-1, 1):
            a, b = sorted((s * LB_EDGE, s * w))
            m.box("paving", a, b, LB_FLOOR + 0.6, LB_RAIL + 0.15, z(ta), z(tb))
            a, b = sorted((s * (w - 0.08), s * w))
            m.box("iron", a, b, LB_RAIL + 0.15, LB_RAIL + 1.2, z(ta), z(tb))
    # the trusses: two planes either side of the track, a camelback over each span, with cross ties at the top
    for ta, tb in zip(LB_PIERS, LB_PIERS[1:]):
        panels = max(4, int(round((tb - ta) / 10.0)))
        ts = [ta + (tb - ta) * k / panels for k in range(panels + 1)]
        for s in (-1, 1):
            x = s * LB_TRUSS_X
            for i, (t0, t1) in enumerate(zip(ts, ts[1:])):
                m.beam("bridge_grey", (x, LB_FLOOR + 0.3, z(t0)), (x, LB_FLOOR + 0.3, z(t1)), 0.6)
                m.beam("bridge_grey", (x, lb_top(t0, ta, tb), z(t0)), (x, lb_top(t1, ta, tb), z(t1)), 0.6)
                if i < panels // 2:
                    m.beam("bridge_grey", (x, LB_FLOOR + 0.3, z(t0)), (x, lb_top(t1, ta, tb), z(t1)), 0.35)
                else:
                    m.beam("bridge_grey", (x, lb_top(t0, ta, tb), z(t0)), (x, LB_FLOOR + 0.3, z(t1)), 0.35)
            for t in ts:
                m.beam("bridge_grey", (x, LB_FLOOR + 0.3, z(t)), (x, lb_top(t, ta, tb), z(t)), 0.4)
        for t in ts[1:-1:2]:
            y = lb_top(t, ta, tb)
            m.beam("bridge_grey", (-LB_TRUSS_X, y, z(t)), (LB_TRUSS_X, y, z(t)), 0.35)
    # the piers: stone, with a cap, down into the river; the abutments at the ends
    for t in LB_PIERS:
        if t in (LB_T0, LB_T1):
            x0 = -1.6 if t == LB_T0 else -LB_EDGE
            m.box("concrete_dark", x0, LB_EDGE, -2.0, LB_FLOOR, z(t) + (0.0 if t == LB_T0 else -6.0), z(t) + (6.0 if t == LB_T0 else 0.0))
        else:
            m.box("stone_cream", -3.5, 3.5, -6.0, LB_FLOOR - 0.6, z(t) - 2.0, z(t) + 2.0)
            m.box("concrete_dark", -4.0, 4.0, LB_FLOOR - 0.6, LB_FLOOR, z(t) - 2.4, z(t) + 2.4)


def lb_build(m):
    lb_real(m)
    finish(m, LB_ID)


LB_MID = along(LB_A, LB_B, LB_TM)
LB_LAT, LB_LON = origin_at(lb_build, LB_ID, LB_MID[0], LB_MID[1], LB_HEADING)


@landmark(
    LB_ID, "Long Biên Bridge",
    "Hanoi's steel cantilever truss bridge over the Red River, opened in 1902, about 1.7 km long: a metre-gauge railway runs "
    "through the middle of its trusses, with a one-lane road each side of it, for motorcycles, bicycles and pedestrians, where "
    "traffic keeps to the left, and a footway on the outside of each road.",
    "Long Biên Bridge",
    dict(latitude=LB_LAT, longitude=LB_LON, heading_deg=LB_HEADING, osm="way/874082896"),
    structure=dict(rail_speed_kmh=80),
    jobs=0, basement_levels=0, depth_m=10.0)
def long_bien(m):
    lb_build(m)


def lb_tables():
    g = lambda x, y, t: game_point(LB_ID, x, y, t - LB_TM)
    solids = []
    for t in LB_PIERS[1:-1]:
        gx, _, gz = g(0.0, 0.0, t)
        solids.append((gx, gz, 4.0, 2.4, LB_FLOOR))
    deck = []
    for t in (LB_T0, LB_TM, LB_T1):
        _, _, gz = g(0.0, 0.0, t)
        deck.append((g(0.0, 0.0, t)[0], gz, LB_FLOOR))

    def line(x, y, ta, tb):
        return rows([g(x, y, ta), g(x, y, (ta + tb) / 2), g(x, y, tb)])

    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(LB_EDGE)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(LB_RAIL + 9.5 - LB_FLOOR)}",
        "",
        # The railway: OSM ways 702874832 and 28366870, railway=rail, gauge 1000, electrified=no, one track, end to end.
        "[deck-rail]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "none"',
        "gauge_mm = 1000",
        f"line = {line(0.0, LB_RAIL, LB_T0, LB_T1)}",
        "",
        # Westbound, south of the rails, the whole length (ways 163049860 and 1576542464): one lane, one way, east to west.
        "[deck-road-westbound]",
        'network = "road"',
        'preset = "core.one-way-street"',
        "lanes = [1, 0]",
        "lane_width_m = 2.5",
        'lane_users = ["driving motorcycle+bike"]',
        f"line = {line(LB_ROAD_X, LB_RAIL, LB_T1, LB_T0)}",
        "",
        # Eastbound, north of the rails, from chainage 0 (way 452316545): one lane, one way, west to east.
        "[deck-road-eastbound]",
        'network = "road"',
        'preset = "core.one-way-street"',
        "lanes = [1, 0]",
        "lane_width_m = 2.5",
        'lane_users = ["driving motorcycle+bike"]',
        f"line = {line(-LB_ROAD_X, LB_RAIL, LB_SOUTH0, LB_T1)}",
        "",
        # The footways outside the roads: south (way 1529278940) the whole length, north (way 1525696394) from chainage 0.
        "[deck-path-south]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line(LB_PATH_X, LB_RAIL + 0.15, LB_T0, LB_T1)}",
        "",
        "[deck-path-north]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line(-LB_PATH_X, LB_RAIL + 0.15, LB_SOUTH0, LB_T1)}",
        "",
    ])


EXTRA[LB_ID] = lb_tables()


# =============================================================================
# Monas (Monumen Nasional), Jakarta (rights: model stylised from published overall dimensions only)
# =============================================================================

MONAS_ID = "monas"
MO_LAT, MO_LON = -6.1754049, 106.8271669     # the centre of its parts (OSM)
MO_H = 137.0                                 # Wikidata (OSM: 132)


def monas_real(m):
    # the base platform (63.5 m, 6 m high) and the four stairs out to the outline's 91.8 m
    m.box("marble_white", -31.75, 31.75, 0.0, 6.0, -31.75, 31.75)
    for k in range(4):
        a = math.radians(90.0 * k)
        ux, uz = math.sin(a), math.cos(a)
        wx, wz = uz * 35.0, -ux * 35.0
        p = [(ux * 31.75 - wx, 0.0, uz * 31.75 - wz), (ux * 31.75 + wx, 0.0, uz * 31.75 + wz),
             (ux * 45.9 - wx, 0.0, uz * 45.9 - wz), (ux * 45.9 + wx, 0.0, uz * 45.9 + wz),
             (ux * 31.75 - wx, 6.0, uz * 31.75 - wz), (ux * 31.75 + wx, 6.0, uz * 31.75 + wz)]
        m.solid("marble_white", p, [(0, 1, 3, 2), (0, 1, 5, 4), (2, 3, 5, 4), (0, 2, 4), (1, 3, 5)])
    # the cup: square tiers flaring out from 24 m to 40.5 m between 6.6 and 21 m, then the 18.8 m neck to 23 m
    m.box("marble_white", -12.0, 12.0, 6.0, 14.0, -12.0, 12.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 12.0, 14.8, 14.0, 16.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 14.8, 17.9, 16.0, 17.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 17.9, 20.25, 17.0, 21.0)
    m.box("marble_white", -9.4, 9.4, 21.0, 23.0, -9.4, 9.4)
    # the obelisk: 13.1 m at 23 m, tapering to 108 m
    sq_frustum(m, "marble_white", 0.0, 0.0, 6.55, 4.0, 23.0, 108.0)
    # the viewing platform, 108 to 115 m
    sq_frustum(m, "marble_white", 0.0, 0.0, 4.0, 6.55, 108.0, 113.5)
    m.box("glass", -6.3, 6.3, 110.0, 113.0, -6.3, 6.3)
    sq_frustum(m, "marble_white", 0.0, 0.0, 6.55, 4.75, 113.5, 115.0)
    # the flame: gold, a cone and four tongues to the 137 m
    m.frustum("gold", 0.0, 0.0, 3.9, 2.4, 115.0, 121.0, seg=12)
    m.frustum("gold", 0.0, 0.0, 2.4, 0.0, 121.0, MO_H, seg=12)
    for k in range(4):
        a = math.radians(45.0 + 90.0 * k)
        x, zz = 1.8 * math.sin(a), 1.8 * math.cos(a)
        m.frustum("gold", x, zz, 1.4, 0.0, 119.0, 129.0, seg=6)
    beacon(MONAS_ID, m, 0.0, 113.0, 6.6)
    beacon(MONAS_ID, m, 0.0, 113.0, -6.6)


def monas_build(m):
    monas_real(m)
    finish(m, MONAS_ID)


MO_LAT2, MO_LON2 = origin_at(monas_build, MONAS_ID, MO_LAT, MO_LON, 0.0)


@landmark(
    MONAS_ID, "National Monument (Monas)",
    "Jakarta's National Monument, finished in 1975, 137 m high: a marble obelisk rising from a square cup on a raised platform "
    "with stairs on its four sides, a viewing platform near the top and a gilded flame crowning it." + REPLICA,
    "National Monument",
    dict(latitude=MO_LAT2, longitude=MO_LON2, heading_deg=0.0, osm="way/1159084257"),
    storeys=2, jobs=80, basement_levels=1, depth_m=8.0)
def monas(m):
    monas_build(m)


# OSM opening_hours Tu-Su 08:00-16:00; ticket (in euros) and capacity are estimates.
attraction(MONAS_ID, "landmark", 5000, 8, 16, "tue-sun", 1, 90, True)


# =============================================================================
# Shapes for the temples, the covered bridge and the statue
# =============================================================================

def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (across) and hd (along), turned deg degrees clockwise seen from above (+Z towards +X) about Y."""
    sq_frustum_rect(m, mat, cx, cz, hw, hd, hw, hd, deg, y0, y1)


def placer(cx, cz, deg):
    """(u across, y, v along) in a frame turned deg degrees clockwise about (cx, cz) to the model's (x, y, z)."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    return lambda u, y, v: (cx + u * c + v * s, y, cz - u * s + v * c)


def sq_frustum_rect(m, mat, cx, cz, hw0, hd0, hw1, hd1, deg, y0, y1):
    """A rectangular frustum: half sizes hw0, hd0 at y0 and hw1, hd1 at y1, turned deg degrees."""
    P = placer(cx, cz, deg)
    p = [P(u * hw0, y0, v * hd0) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    p += [P(u * hw1, y1, v * hd1) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def ogable(m, mat, cx, cz, hw, hd, deg, y, rise, hip=0.0):
    """A pitched roof over a turned rectangle (half sizes hw across, hd along), its ridge along hd; hip > 0 slopes its ends."""
    P = placer(cx, cz, deg)
    p = [P(-hw, y, -hd), P(hw, y, -hd), P(hw, y, hd), P(-hw, y, hd), P(0.0, y + rise, -hd + hip), P(0.0, y + rise, hd - hip)]
    m.solid(mat, p, [(0, 1, 2, 3), (0, 3, 5, 4), (1, 2, 5, 4), (0, 1, 4), (3, 2, 5)])


def lathe(m, mat, cx, cz, profile, seg=16):
    """A round shape from a [(y, r), ...] profile, bottom to top: a stack of frustums."""
    for (y0, r0), (y1, r1) in zip(profile, profile[1:]):
        m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)


def prang_at(m, cx, cz, half, h, y0, mat="porcelain"):
    """A prang (see prang()) standing at the level y0."""
    sub = Mesh()
    prang(sub, cx, cz, half, h, mat)
    for key, (pos, nor, idx) in sub.parts.items():
        dpos, dnor, didx = m._part(key)
        base = len(dpos)
        dpos.extend((x, round(y + y0, 4), z) for x, y, z in pos)
        dnor.extend(nor)
        didx.extend(i + base for i in idx)


def gallery(m, pts, width, wall, ridge, outward):
    """A roofed gallery along a closed polygon of (x, z) points, width metres to one side of it (outward or inward)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2
    side = (1.0 if area > 0 else -1.0) * (1.0 if outward else -1.0)
    for i in range(n):
        (ax, az), (bx, bz), (cx, cz) = pts[i], pts[(i + 1) % n], pts[(i + 2) % n]
        length = math.hypot(bx - ax, bz - az)
        if length < 0.5:
            continue
        dx, dz = (bx - ax) / length, (bz - az) / length
        nx, nz = side * dz, -side * dx                       # to the gallery's side of the line
        # at a corner that turns away from the gallery's side, run on by its width to close the corner
        ex, ez = cx - bx, cz - bz
        turn = (dx * ez - dz * ex) * (1.0 if area > 0 else -1.0)
        run = width if (turn > 0) == outward else 0.0
        bx2, bz2 = bx + dx * run, bz + dz * run
        a_in, b_in = (ax, az), (bx2, bz2)
        a_out, b_out = (ax + nx * width, az + nz * width), (bx2 + nx * width, bz2 + nz * width)
        quad = [a_in, b_in, b_out, a_out]
        p = [(x, 0.0, z) for x, z in quad] + [(x, wall, z) for x, z in quad]
        m.solid("whitewash", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        ra = (ax + nx * width / 2, ridge, az + nz * width / 2)
        rb = (bx2 + nx * width / 2, ridge, bz2 + nz * width / 2)
        o = 0.4
        p = [(ax - nx * o, wall, az - nz * o), (bx2 - nx * o, wall, bz2 - nz * o),
             (bx2 + nx * (width + o), wall, bz2 + nz * (width + o)), (ax + nx * (width + o), wall, az + nz * (width + o)), ra, rb]
        m.solid("roof_orange", p, [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])


# =============================================================================
# Japanese Covered Bridge (Chùa Cầu), Hội An
# =============================================================================

CC_ID = "japanese-covered-bridge"
CC_W, CC_E = (15.8771236, 108.3259381), (15.8771109, 108.3261079)   # the ends of the footway (OSM way 39268284)
CC_HEADING = round(bearing(CC_W, CC_E), 2)                         # west to east
CC_MID = ((CC_W[0] + CC_E[0]) / 2, (CC_W[1] + CC_E[1]) / 2)
CC_LEN = round(distance(CC_W, CC_E), 2)                            # 18.2 m (Wikidata: 18 m)
CC_HALF = CC_LEN / 2
# The building's outline (OSM way 631074476): the covered bridge and, on its north side, the temple.
CC_OUTLINE = [(15.8771610, 108.3259409), (15.8771574, 108.3259867), (15.8772229, 108.3259923), (15.8772166, 108.3260718),
              (15.8771508, 108.3260662), (15.8771472, 108.3261110), (15.8771109, 108.3261079), (15.8770881, 108.3261059),
              (15.8771017, 108.3259358), (15.8771236, 108.3259381)]
CC_FLOOR = 0.6                         # the walking level above the banks (estimate)
CC_EAVES, CC_RIDGE = 3.4, 5.8          # the bridge's roof (estimate)
CC_TEMPLE_RIDGE = 6.4                  # the temple's roof (estimate)
CC_PIERS = (-3.0, 3.0)                 # two piers in the stream (stylised)


def cc_outline_local():
    pts = [local(CC_MID, CC_HEADING, p) for p in CC_OUTLINE]
    xs = [x for x, _ in pts]
    north = min(xs)                                      # the temple's far side (north is the model's -x)
    bridge = [p for p in pts if abs(p[1]) > CC_HALF - 0.5]
    south = max(x for x, _ in bridge)
    north_eave = min(x for x, _ in bridge)
    temple = [p for p in pts if p[0] < north_eave - 1.0]
    return north_eave, south, north, min(z for _, z in temple), max(z for _, z in temple)


CC_N_EAVE, CC_S_EAVE, CC_T_N, CC_T_Z0, CC_T_Z1 = cc_outline_local()


def chua_cau_real(m):
    z0, z1 = -CC_HALF, CC_HALF
    xn, xs = CC_N_EAVE + 0.7, CC_S_EAVE - 0.7               # the floor and the walls inside the eaves
    # the stone abutments and the two piers in the stream, below the banks' level
    for z in (z0 + 1.0, z1 - 1.0):
        m.box("stone_cream", xn, xs, -2.5, CC_FLOOR - 0.4, z - 1.0, z + 1.0)
    for z in CC_PIERS:
        m.box("stone_cream", xn + 0.3, xs - 0.3, -2.5, CC_FLOOR - 0.4, z - 0.5, z + 0.5)
    m.box("timber_dark", xn, xs, CC_FLOOR - 0.4, CC_FLOOR, z0, z1)
    # posts, a low wall with benches each side, the roof on its eaves
    k = 0
    while True:
        z = z0 + 0.3 + k * (CC_LEN - 0.6) / 7
        if z > z1:
            break
        for x in (xn + 0.15, xs - 0.15):
            m.box("timber_dark", x - 0.13, x + 0.13, CC_FLOOR, CC_EAVES, z - 0.13, z + 0.13)
        k += 1
    for x in (xn, xs - 0.3):
        m.box("timber", x, x + 0.3, CC_FLOOR, CC_FLOOR + 0.5, z0, z1)
    m.gable_roof("terracotta", CC_N_EAVE, CC_S_EAVE, z0, z1, CC_EAVES, CC_RIDGE - CC_EAVES, along="z")
    # the temple on the north side, over the stream on its own piers, its hipped roof
    m.box("stone_cream", CC_T_N + 0.5, xn, -2.5, CC_FLOOR, CC_T_Z0 + 0.5, CC_T_Z1 - 0.5)
    m.box("timber", CC_T_N + 0.5, xn, CC_FLOOR, CC_EAVES + 0.2, CC_T_Z0 + 0.5, CC_T_Z1 - 0.5)
    m.gable_roof("terracotta", CC_T_N, CC_N_EAVE + 1.0, CC_T_Z0, CC_T_Z1, CC_EAVES + 0.2, CC_TEMPLE_RIDGE - CC_EAVES - 0.2,
                 along="x", hip=1.6)


def chua_cau_build(m):
    chua_cau_real(m)
    finish(m, CC_ID)


CC_LAT, CC_LON = origin_at(chua_cau_build, CC_ID, CC_MID[0], CC_MID[1], CC_HEADING)


@landmark(
    CC_ID, "Japanese Covered Bridge",
    "The covered footbridge over a stream in the old town of Hội An, known as the Japanese Bridge: 18 m long, its wooden floor "
    "under a tiled roof, with a small temple built onto its north side. People cross it on foot.",
    "Japanese Covered Bridge",
    dict(latitude=CC_LAT, longitude=CC_LON, heading_deg=CC_HEADING, osm="way/39268284"),
    jobs=0, basement_levels=0, depth_m=3.0)
def chua_cau(m):
    chua_cau_build(m)


def cc_tables():
    g = lambda x, y, z: game_point(CC_ID, x, y, z)
    xn, xs = CC_N_EAVE + 0.7, CC_S_EAVE - 0.7
    solids = []
    for z in CC_PIERS:
        gx, _, gz = g((xn + xs) / 2, 0.0, z)
        solids.append((gx, gz, (xs - xn) / 2 - 0.3, 0.5, CC_FLOOR - 0.4))
    deck = []
    for z in (-CC_HALF, CC_HALF):
        _, _, gz = g(0.0, 0.0, z)
        deck.append((gz, CC_FLOOR - 0.4))
    line = rows([g(0.0, CC_FLOOR, -CC_HALF), g(0.0, CC_FLOOR, 0.0), g(0.0, CC_FLOOR, CC_HALF)])
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num((xs - xn) / 2)}",
        f"deck_x = {num(g((xn + xs) / 2, 0.0, 0.0)[0])}",
        f"deck_depth_m = {num(CC_RIDGE - (CC_FLOOR - 0.4))}",
        "",
        # The footway (OSM way 39268284: highway=footway, covered, vehicle=no), from end to end.
        "[deck-path]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line}",
        "",
    ])


EXTRA[CC_ID] = cc_tables()
# A sight people walk across: free and always open (an estimate; OSM has no fee or hours).
attraction(CC_ID, "landmark", 300, 0, 24, "daily", 0, 15, True)


# =============================================================================
# Pha That Luang, Vientiane
# =============================================================================

TL_ID = "pha-that-luang"
TL_LAT, TL_LON = 17.9766611, 102.6364964     # the middle of the cloister's outer outline (OSM relation 273288)
TL_HEADING = 76.4                            # the cloister's and the stupa's axes; four-fold symmetric
TL_OUT = (50.2, 47.8)                        # the cloister's outer half sizes (x, z): 100.4 by 95.6 m (OSM)
TL_IN = (41.95, 39.95)                       # the courtyard's: 83.9 by 79.9 m (OSM)
TL_BASE = (28.9, 29.6)                       # the stupa's base: 57.8 by 59.2 m (OSM)
TL_WALL, TL_RIDGE = 4.5, 7.0                 # the cloister (estimate)
TL_H = 45.0                                  # the stupa's top (estimate: no height in Wikidata or OSM)


def that_luang_real(m):
    (ox, oz), (ix, iz) = TL_OUT, TL_IN
    m.box("paving", -ix, ix, 0.0, 0.1, -iz, iz)
    # the cloister: four ranges round the courtyard, with a gate in the middle of each
    for s in (-1, 1):
        a, b = sorted((s * iz, s * oz))
        m.box("whitewash", -ox, ox, 0.0, TL_WALL, a, b)
        m.gable_roof("roof_red", -ox - 0.4, ox + 0.4, a - 0.4, b + 0.4, TL_WALL, TL_RIDGE - TL_WALL, along="x")
        a, b = sorted((s * ix, s * ox))
        m.box("whitewash", a, b, 0.0, TL_WALL, -iz, iz)
        m.gable_roof("roof_red", a - 0.4, b + 0.4, -oz, oz, TL_WALL, TL_RIDGE - TL_WALL, along="z")
        m.box("whitewash", -5.0, 5.0, 0.0, 8.0, min(s * (iz - 1.0), s * (oz + 1.0)), max(s * (iz - 1.0), s * (oz + 1.0)))
        m.pyramid_roof("gold", -5.0, 5.0, min(s * (iz - 1.0), s * (oz + 1.0)), max(s * (iz - 1.0), s * (oz + 1.0)), 8.0, 4.0)
        m.box("whitewash", min(s * (ix - 1.0), s * (ox + 1.0)), max(s * (ix - 1.0), s * (ox + 1.0)), 0.0, 8.0, -5.0, 5.0)
        m.pyramid_roof("gold", min(s * (ix - 1.0), s * (ox + 1.0)), max(s * (ix - 1.0), s * (ox + 1.0)), -5.0, 5.0, 8.0, 4.0)
    # the stupa: the base, the second terrace with its ring of small spires, the lotus terrace, the bulb and the spire
    bx, bz = TL_BASE
    m.box("stone_cream", -bx, bx, 0.0, 3.0, -bz, bz)
    m.box("gold", -bx - 0.2, bx + 0.2, 3.0, 3.4, -bz - 0.2, bz + 0.2)
    sq_frustum(m, "stone_cream", 0.0, 0.0, 23.0, 22.5, 3.4, 7.0)
    for side in range(4):
        for k in range(7):
            t = -19.5 + k * 6.5
            x, z = [(t, -21.5), (21.5, t), (-t, 21.5), (-21.5, -t)][side]
            m.frustum("gold", x, z, 1.0, 0.0, 7.0, 12.0, seg=6)
    sq_frustum(m, "gold", 0.0, 0.0, 15.0, 17.0, 7.0, 11.0)
    sq_frustum(m, "gold", 0.0, 0.0, 11.0, 12.5, 11.0, 14.5)
    sq_frustum(m, "gold", 0.0, 0.0, 12.5, 9.0, 14.5, 19.0)
    sq_frustum(m, "gold", 0.0, 0.0, 9.0, 7.5, 19.0, 21.0)
    sq_frustum(m, "gold", 0.0, 0.0, 7.5, 4.0, 21.0, 30.0)
    sq_frustum(m, "gold", 0.0, 0.0, 4.0, 1.8, 30.0, 38.0)
    sq_frustum(m, "gold", 0.0, 0.0, 1.8, 0.6, 38.0, 43.0)
    m.frustum("gold", 0.0, 0.0, 0.6, 0.0, 43.0, TL_H, seg=6)


def that_luang_build(m):
    that_luang_real(m)
    finish(m, TL_ID)


TL_LAT2, TL_LON2 = origin_at(that_luang_build, TL_ID, TL_LAT, TL_LON, TL_HEADING)


@landmark(
    TL_ID, "Pha That Luang",
    "The great gilded stupa of Vientiane, from 1566: a tall tapering spire over a "
    "bulb and a lotus terrace, on two square terraces ringed with small spires, inside a cloister about 100 m square with a "
    "gate in each side.",
    "Pha That Luang",
    dict(latitude=TL_LAT2, longitude=TL_LON2, heading_deg=TL_HEADING, osm="relation/273288"),
    storeys=1, jobs=40, basement_levels=0, depth_m=4.0)
def that_luang(m):
    that_luang_build(m)


# OSM opening_hours Mo-Su 8:00-17:00 and charge 10 000 LAK; the ticket in euros and the capacity are estimates.
attraction(TL_ID, "landmark", 3000, 8, 17, "daily", 1, 60, True)


# =============================================================================
# Wat Phra Kaew, Bangkok
# =============================================================================

PK_ID = "wat-phra-kaew"
PK_LAT, PK_LON = 13.7515249, 100.4926709     # the middle of the temple's grounds (OSM way 230010054)
PK_HEADING = 84.3                            # the grounds' axis, the ordination hall's front to the east
# The courtyard inside the gallery (OSM relation 10124: its inner ways 23756301 and 782453394).
PK_COURT = [
    (13.7519151, 100.4920717), (13.7517803, 100.4920784), (13.7517501, 100.4920799), (13.7517493, 100.4920115),
    (13.7514518, 100.4920379), (13.7514521, 100.4921123), (13.7514107, 100.4921131), (13.7511458, 100.4921354),
    (13.7510143, 100.4921477), (13.7510168, 100.4921895), (13.7508696, 100.4921997), (13.7508730, 100.4922512),
    (13.7509549, 100.4931175), (13.7511966, 100.4930804), (13.7515276, 100.4930298), (13.7515559, 100.4932015),
    (13.7516851, 100.4931811), (13.7518204, 100.4931577), (13.7517955, 100.4929778), (13.7521387, 100.4929338),
    (13.7521132, 100.4924713), (13.7520908, 100.4920630)]
PK_GALLERY = 6.0                             # the gallery's width outside the courtyard (about 6 m in OSM's rings)
# The buildings (OSM ways): centre, width across and length along their axis, the axis's bearing.
PK_UBOSOT = ((13.7511775, 100.4926060), 27.6, 60.3, 87.0)       # 23482983, the ordination hall of the Emerald Buddha
PK_CHEDI = (13.7516185, 100.4922870)                            # 23482988, Phra Si Rattana Chedi, 15.8 m across
PK_MONDOP = ((13.7516168, 100.4924831), 14.3, 13.5, 87.2)       # 23482989, the Phra Mondop (library)
PK_PRASAT = ((13.7516426, 100.4927279), 31.7, 32.2, 87.4)       # 23482990, Prasat Phra Thep Bidon (the royal pantheon)
PK_GOLDEN = [(13.7515175, 100.4929337), (13.7518134, 100.4929051)]   # 229771456 and 229771457, the two golden chedis, 9 m
PK_PRANGS = [(13.7521041, 100.4930582), (13.7519278, 100.4930843), (13.7517653, 100.4930921), (13.7515919, 100.4931216),
             (13.7514386, 100.4931577), (13.7512766, 100.4931825), (13.7511499, 100.4932129), (13.7509832, 100.4932391)]
PK_HALLS = [((13.7520143, 100.4922114), 11.3, 24.8, 86.1, 13.0),   # 23482985, Ho Phra Nak
            ((13.7520189, 100.4927758), 17.5, 33.0, 84.5, 16.0),   # 23482986, Ho Monthian Tham
            ((13.7519707, 100.4924905), 20.0, 12.5, 85.8, 12.0)]   # 23482987, Wihan Yot
PK_H = 42.0                                  # the pantheon's prang (estimate)


def pk_at(p):
    return local((PK_LAT, PK_LON), PK_HEADING, p)


def wat_phra_kaew_real(m):
    gallery(m, [pk_at(p) for p in PK_COURT], PK_GALLERY, 4.5, 7.0, outward=True)
    # the ordination hall: a marble base, white walls and three tiers of orange and green roofs, to 24 m (estimate)
    (p, w, l, b) = PK_UBOSOT
    x, z = pk_at(p)
    d = b - PK_HEADING
    obox(m, "marble_white", x, z, w / 2, l / 2, d, 0.0, 1.5)
    obox(m, "whitewash", x, z, w / 2 - 2.0, l / 2 - 2.0, d, 1.5, 11.0)
    ogable(m, "roof_orange", x, z, w / 2 - 0.5, l / 2 - 0.5, d, 11.0, 7.0)
    ogable(m, "roof_green", x, z, w / 2 - 3.0, l / 2 - 6.0, d, 14.0, 7.5)
    ogable(m, "roof_orange", x, z, w / 2 - 5.5, l / 2 - 12.0, d, 17.5, 6.5)
    # Phra Si Rattana Chedi: a gold bell on round steps, to 40 m (estimate)
    x, z = pk_at(PK_CHEDI)
    lathe(m, "gold", x, z, [(0.0, 7.9), (1.5, 7.9), (1.5, 7.0), (3.0, 7.0), (3.0, 6.2), (4.5, 6.2), (8.0, 6.3), (12.0, 5.8),
                            (15.0, 4.8), (17.0, 3.2), (18.0, 2.0)], seg=20)
    m.cbox("gold", x, z, 4.4, 4.4, 18.0, 21.0)
    lathe(m, "gold", x, z, [(21.0, 1.6), (32.0, 0.5), (40.0, 0.0)], seg=12)
    # the Phra Mondop: a square hall under a stepped gold spire, to 30 m (estimate)
    (p, w, l, b) = PK_MONDOP
    x, z = pk_at(p)
    d = b - PK_HEADING
    obox(m, "concrete_light", x, z, w / 2, l / 2, d, 0.0, 2.5)
    obox(m, "roof_green", x, z, w / 2 - 1.2, l / 2 - 1.2, d, 2.5, 11.0)
    for k, (y0, y1) in enumerate(((11.0, 13.0), (13.0, 15.0), (15.0, 17.0), (17.0, 19.0))):
        h = 6.0 - k
        sq_frustum(m, "gold", x, z, h, h * 0.9, y0, y1, d)
    m.frustum("gold", x, z, 2.0, 0.0, 19.0, 30.0, seg=8)
    # Prasat Phra Thep Bidon: a cross of two roofed halls and a prang over the crossing, to 42 m (estimate)
    (p, w, l, b) = PK_PRASAT
    x, z = pk_at(p)
    d = b - PK_HEADING
    for dd, hw, hd in ((d, 6.5, l / 2), (d + 90.0, 6.5, w / 2)):
        obox(m, "marble_white", x, z, hw + 0.5, hd, dd, 0.0, 2.0)
        obox(m, "whitewash", x, z, hw, hd - 1.0, dd, 2.0, 12.0)
        ogable(m, "roof_orange", x, z, hw + 1.0, hd - 0.5, dd, 12.0, 7.0)
    prang_at(m, x, z, 4.0, PK_H - 19.0, 19.0)
    # the two golden chedis before it, to 16 m (estimate)
    for q in PK_GOLDEN:
        x, z = pk_at(q)
        sq_frustum(m, "gold", x, z, 4.45, 4.2, 0.0, 3.0)
        sq_frustum(m, "gold", x, z, 3.6, 3.4, 3.0, 5.0)
        lathe(m, "gold", x, z, [(5.0, 3.2), (8.0, 3.0), (10.0, 1.6), (16.0, 0.0)], seg=12)
    # the eight prangs east of the gallery, to 22 m (estimate)
    for q in PK_PRANGS:
        x, z = pk_at(q)
        prang(m, x, z, 4.45, 22.0)
    # the halls to the north, under orange roofs; the Wihan Yot with a spire (estimates)
    for k, (q, w, l, b, top) in enumerate(PK_HALLS):
        x, z = pk_at(q)
        d = b - PK_HEADING
        obox(m, "whitewash", x, z, w / 2, l / 2, d, 0.0, top - 6.0)
        ogable(m, "roof_orange", x, z, w / 2 + 0.5, l / 2 + 0.5, d, top - 6.0, 6.0)
        if k == 2:
            m.frustum("gold", x, z, 1.5, 0.0, top, 20.0, seg=8)


def wat_phra_kaew_build(m):
    wat_phra_kaew_real(m)
    finish(m, PK_ID)


PK_LAT2, PK_LON2 = origin_at(wat_phra_kaew_build, PK_ID, PK_LAT, PK_LON, PK_HEADING)


@landmark(
    PK_ID, "Wat Phra Kaew",
    "The Temple of the Emerald Buddha in the grounds of the Grand Palace in Bangkok, from 1785: the ordination hall of "
    "the Emerald Buddha under tiers of orange and green roofs, the golden Phra Si Rattana Chedi, the library's stepped spire, "
    "the royal pantheon and a row of eight prangs, within a painted gallery.",
    "Wat Phra Kaew",
    dict(latitude=PK_LAT2, longitude=PK_LON2, heading_deg=PK_HEADING, osm="way/230010054"),
    storeys=1, jobs=200, basement_levels=0, depth_m=4.0)
def wat_phra_kaew(m):
    wat_phra_kaew_build(m)


# OSM opening_hours 08:30-16:30 daily; the ticket (in euros) and the capacity are estimates.
attraction(PK_ID, "landmark", 8000, 8.5, 16.5, "daily", 15, 120, True)


# =============================================================================
# Cristo Rei of Dili (rights: model stylised from published overall dimensions only)
# =============================================================================

CRD_ID = "cristo-rei-of-dili"
CRD_LAT, CRD_LON = -8.5207017, 125.608143    # the statue (OSM node 503791961)
CRD_DILI = (-8.5536809, 125.5784093)         # Dili (OSM node 262310617, place=city)
CRD_HEADING = round(bearing((CRD_LAT, CRD_LON), CRD_DILI), 2)   # it faces the city (estimate)
CRD_PLATFORM = ((-8.5206264, 125.6081884), 18.2)                # the round summit platform (OSM way 253623227)
CRD_H = 27.0                                 # OSM height (Wikidata has none)


def cristo_dili_real(m):
    (p, r) = CRD_PLATFORM
    px, pz = local((CRD_LAT, CRD_LON), CRD_HEADING, p)
    m.frustum("paving", px, pz, r, r, 0.0, 0.4, seg=24)
    # the plinth and the globe (estimates)
    m.frustum("concrete_light", 0.0, 0.0, 3.0, 3.0, 0.4, 2.4, seg=12)
    m.ellipsoid("copper", 0.0, 5.6, 0.0, 3.6, 3.6, 3.6, seg=12, rings=6)
    # the robed figure, its arms held out, to the 27 m
    m.frustum("copper", 0.0, 0.0, 1.9, 1.5, 9.0, 19.5, seg=10, rz0=1.6, rz1=1.2)
    m.frustum("copper", 0.0, 0.0, 1.5, 1.7, 19.5, 22.5, seg=10, rz0=1.2, rz1=1.2)
    m.frustum("copper", 0.0, 0.0, 1.7, 1.1, 22.5, 23.5, seg=10, rz0=1.2, rz1=0.9)
    m.frustum("copper", 0.0, 0.0, 0.5, 0.5, 23.5, 24.4, seg=8)
    m.ellipsoid("copper", 0.0, CRD_H - 1.4, 0.1, 1.0, 1.4, 1.1, seg=10, rings=5)
    for s in (-1, 1):
        m.beam("copper", (s * 1.4, 22.8, 0.0), (s * 7.0, 24.2, 0.6), 0.9)


def cristo_dili_build(m):
    cristo_dili_real(m)
    finish(m, CRD_ID)


CRD_LAT2, CRD_LON2 = origin_at(cristo_dili_build, CRD_ID, CRD_LAT, CRD_LON, CRD_HEADING)


@landmark(
    CRD_ID, "Cristo Rei of Dili",
    "The copper statue of Christ standing on a globe on a headland north-east of Dili, finished in 1996: 27 m high, its arms "
    "held out towards the city, reached by a stairway up the headland." + REPLICA,
    "Cristo Rei of Dili",
    dict(latitude=CRD_LAT2, longitude=CRD_LON2, heading_deg=CRD_HEADING, osm="node/503791961"),
    storeys=1, jobs=0, basement_levels=0, depth_m=2.0)
def cristo_dili(m):
    cristo_dili_build(m)


# Free and always open (an estimate); OSM capacity:persons 50-100.
attraction(CRD_ID, "landmark", 100, 0, 24, "daily", 0, 45, True)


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
