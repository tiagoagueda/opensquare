#!/usr/bin/env python3
"""Generates the base game's landmarks of East Asia (China and South Korea).

    python3 Tools/assets/landmarks_east_asia.py [--list]

core.landmarks-east-asia: unique landmarks that stand for real structures in East Asia outside Japan (which has its own pack,
core.landmarks-jp), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a map
made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entries 162, 165 and 171). Built as landmarks_north_europe.py is; the models are original
and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026: Wikidata (through the query service) for heights, lengths, spans and dates; OpenStreetMap (the
API) for positions, outlines, the heights its objects are tagged with, and the roads and railways on the bridge. A figure marked
"Estimated" is in neither; structural detail (spans, piers, bands) is stylised.

- Oriental Pearl Tower, Lujiazui, Shanghai (East China Architectural Design & Research Institute, 1994; rights: a firm's design,
  see LANDMARKS_WORLD.md "Rights"). Wikidata: 468 m. OSM: way 40778038 (the tower's base, 88.8 by 101.8 m, a triangle with rounded
  corners; it tags television and radio, communication:television and communication:radio, and the opening hours 08:00 to
  21:30), and its 3D parts, whose heights OSM marks "estimated" (note:height): three columns 9.4 m across, 9.2 m from the axis, to
  275 m (ways 520990194 to 520990196); three inclined legs 7 by 6.1 m from feet 54.5 m out, bearing 22, 138 and 262 degrees, to
  the axis at 80 to 92 m (ways 524195839, 524195845, 524195878 and those above them); the lower sphere 48.7 m across, 72 to 120.9 m,
  its red glass band 89.9 to 103 m (ways 524195888, 524195899); six small spheres 20.7 by 24.1 m between 118.6 and 238.7 m (ways
  524195879 to 524195884); the middle sphere, 39.5 m across, 252.9 to 297.1 m (ways 525617218 to 524195914); the top sphere 340.4
  to 355 m (way 524270644); the mast 9.4 m across from 275 m, 5.3 m from 347.7 m and 3.2 m from 406.2 m to the 468 m (ways
  524270641 to 524270643). The origin is the parts' common centre; the heading is the first leg's bearing, 22 degrees. The legs'
  real bearings are not 120 degrees apart, so the model is drawn in real axes and mirrored. Estimated: the base's height (8 m),
  the antenna's height for broadcasting (450 m), the ranges (game-design values), the ticket and the visitors. RIGHTS: a firm's
  design of 1994; the model is the spheres, columns and legs of the published overall dimensions, plain, not a replica; the owner
  must do the rights check before release.
- Nanjing Yangtze River Bridge, Nanjing (1968). Wikidata: 6 772 m, longest span 160 m, opened 30 September 1968. A steel truss
  over the Yangtze carries a road on top and a railway inside. OSM: way 756599299 (the river bridge's outline, 1 672 m along its
  middle line, 23 to 24.5 m wide); the railway, the Beijing-Shanghai line (Jinghu, 京沪线), two tracks drawn as one way each,
  railway=rail, usage=main, gauge 1435, electrified=contact_line, 25 000 V 50 Hz, maxspeed 140, passenger_lines 2: ways
  385362711 and 385362712 (the north approach, 3 234 m, bridge=yes), 385361535 and 385361536 (the river bridge, 2 128 and 2 145 m)
  and 385361532 and 385361533 (the south approach, 1 439 and 1 422 m), every one tagged the same from end to end; the bridge's
  rail is 6 802 m along their middle line, the sources' 6 772 m. The road, highway=trunk, motorroad=yes, foot=yes, two lanes
  each way, oneway: ways 313911853 (1 956 m) and 313911856 (1 915 m) over the rail from 1 011 m north-west of the outline's middle
  to 945 m south-east of it; there they leave the railway on curved approach viaducts of their own (ways 313911854, 153998211,
  27797260 and 60211595 at the north end, 313911855, 81370525, 158968776 and 81354419 at the south end: two lanes each way where
  tagged; 153998211 and 60211595 carry no lane count). The alignment is the middle line between the two tracks (points every 50
  to 200 m along them); the chainage runs from the north (Pukou) end to the south (Nanjing) end, bearing 121 degrees. Four pieces
  join end to end: the north approach in two (1 617 and 1 789 m), the double-deck stretch (1 956 m, the road on top, the railway
  under it), the south approach (1 440 m). Built here: the railway's whole length and the road where it rides on the railway; the
  road's own approach viaducts are not (a map made from the place draws them from OSM). Estimated: the truss's spans (ten of 160 m,
  the Wikidata span, centred on the outline), its depth (16 m from the road to the lower chord) and its width (14 m between the
  trusses), the road's width (the outline's, 23.7 m, with footways 3 m wide inside the parapets), the levels (the rail 30 m above
  the sea on the double-deck stretch and 10 m at the approaches' ends, the road 15 m above the rail), the approach viaducts (a
  concrete girder 12 m wide and 2.5 m deep on piers every 40 m), the river piers, the lamps and the lane width (3.5 m). The two
  bridgehead towers at each end of the river bridge are not drawn.
- N Seoul Tower, Namsan, Seoul (1980; rights: no designer recorded, see LANDMARKS_WORLD.md "Rights"). Wikidata: 236.83 m, opened
  1980. OSM: relation 16474080 (the base building, 63.1 by 68.9 m, and the opening hours, 10:00 to 23:00) and its 3D parts: the
  shaft 5.6 m across (way 370286010, to 236.7 m with a pyramidal top from 112 m), the observatory's glass drum 23.5 m across from 88
  to 100 m (way 1214950323) and the drum 16.9 m across from 100 to 112 m (way 1214950322). The origin is the shaft's centre, heading 0
  (north). OSM tags no broadcast service, so none is declared. Estimated: the base building's height (10 m, as its hull), the shape
  above 112 m (a concrete top to 150 m, then the banded mast), the ticket and the visitors. RIGHTS: the designer is not recorded
  and the tower is from 1980; the model is a plain shaft, drums and mast from the published overall dimensions, not a replica; the
  owner must do the rights check before release.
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
SCRIPT = "landmarks_east_asia.py"

PACK_ID = "core.landmarks-east-asia"
PACK = dict(
    name="Landmarks of East Asia",
    description="Unique landmarks of China and South Korea at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of East Asia, placed once per map, at their real place on real maps.",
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


def attraction(capacity, open_h, close_h, ticket, stay, outdoor=False):
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {num(open_h) if open_h != int(open_h) else int(open_h)}",
        f"close = {num(close_h) if close_h != int(close_h) else int(close_h)}",
        'days = "daily"',
        f"ticket = {ticket}",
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
    e, n = offset(a, b)
    return math.hypot(e, n)


def real_xz(east, north, heading):
    """East and north metres to the real-axes model's (x, z): +Z along the heading, +X a right angle clockwise from it."""
    h = math.radians(heading)
    return (east * math.cos(h) - north * math.sin(h), east * math.sin(h) + north * math.cos(h))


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
    moved by the shift finish() took off, forward along the heading and to its right (the real x,
    the mirror of the model's)."""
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


# ---- shapes -------------------------------------------------------------------------------------------------------

def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def lerp_table(table, t):
    """Piecewise linear value of a [(t, v), ...] table at t."""
    if t <= table[0][0]:
        return table[0][1]
    for (t0, v0), (t1, v1) in zip(table, table[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * (t - t0) / (t1 - t0)
    return table[-1][1]


def banded(m, y0, y1, r0, r1, bands, seg=12):
    """A mast in alternate aviation red and white bands, red at both ends, tapering from r0 to r1."""
    for k in range(bands):
        ya = y0 + (y1 - y0) * k / bands
        yb = y0 + (y1 - y0) * (k + 1) / bands
        ra = r0 + (r1 - r0) * k / bands
        rb = r0 + (r1 - r0) * (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "trim_white", 0, 0, ra, rb, ya, yb, seg=seg)


# =============================================================================
# Oriental Pearl Tower, Shanghai (rights: model stylised from published overall dimensions only)
# =============================================================================

PEARL_ID = "oriental-pearl-tower"
PEARL_H = 468.0
PEARL_LAT, PEARL_LON = 31.2418923, 121.4952609      # the 3D parts' common centre (way 40778038's area)
PEARL_HEADING = 22.0                                # the first leg's bearing
# East and north metres from the centre (OSM ways named in the docstring): the legs' feet and tops, the columns.
PEARL_FEET = [(20.4, 50.6), (36.5, -40.5), (-54.1, -7.7)]
PEARL_LEG_TOPS = [(2.6, 6.7), (4.8, -5.3), (-7.3, -0.8)]
PEARL_COLUMNS = [(-5.6, 7.3), (9.0, 1.7), (-3.4, -8.5)]
# The base (way 40778038): the convex hull of its outline, east and north metres from the centre.
PEARL_BASE = [(-57.8, -8.4), (-57.5, -9.3), (-56.8, -10.1), (-56.0, -10.7), (36.2, -43.9), (37.2, -44.0), (38.2, -43.8),
              (39.1, -43.2), (39.7, -42.4), (40.0, -41.4), (40.0, -40.4), (23.7, 51.3), (23.5, 52.3), (22.9, 53.2), (22.2, 53.8),
              (21.2, 54.2), (20.2, 54.2), (19.3, 53.9), (18.4, 53.3), (-56.8, -5.6), (-57.5, -6.4), (-57.8, -7.4)]
PEARL_BASE_H = 8.0


def pearl_real(m):
    h = PEARL_HEADING
    base = [real_xz(e, n, h) for e, n in PEARL_BASE]
    poly_prism(m, "concrete_light", base, 0.0, PEARL_BASE_H - 1.0)
    poly_prism(m, "glass", [(x * 0.97, z * 0.97) for x, z in base], PEARL_BASE_H - 1.0, PEARL_BASE_H)
    # The three columns to the middle sphere and the three inclined legs to the lower sphere.
    for e, n in PEARL_COLUMNS:
        x, z = real_xz(e, n, h)
        m.frustum("concrete_light", x, z, 4.7, 4.7, 0.0, 275.0, seg=12)
    for (fe, fn), (te, tn) in zip(PEARL_FEET, PEARL_LEG_TOPS):
        fx, fz = real_xz(fe, fn, h)
        tx, tz = real_xz(te, tn, h)
        m.cbox("concrete", fx, fz, 8.0, 8.0, 0.0, 9.2)
        m.tube("concrete_light", (fx, 4.6, fz), (tx, 85.7, tz), 3.3, 3.3, seg=10)
    # The lower sphere (48.7 m across, 72 to 120.9 m) and its red glass band (89.9 to 103 m).
    m.ellipsoid("paint_silver", 0.0, 96.45, 0.0, 24.35, 24.45, 24.35, seg=20, rings=10)
    m.frustum("bridge_red", 0, 0, 24.5, 24.5, 89.9, 103.0, seg=20)
    # The six small spheres between the lower and the middle one.
    for y in (122.55, 144.95, 167.35, 189.85, 212.25, 234.75):
        m.ellipsoid("bridge_red", 0.0, y, 0.0, 11.2, 3.95, 11.2, seg=16, rings=5)
    # The middle sphere (39.5 m across, 252.9 to 297.1 m) and its band.
    m.ellipsoid("paint_silver", 0.0, 275.0, 0.0, 19.75, 22.1, 19.75, seg=20, rings=10)
    m.frustum("bridge_red", 0, 0, 19.9, 19.9, 263.5, 286.5, seg=20)
    # The mast: 9.4 m, 5.3 m and 3.2 m across, the top sphere on it.
    m.frustum("concrete_light", 0, 0, 4.7, 4.7, 275.0, 347.7, seg=12)
    m.frustum("paint_silver", 0, 0, 2.65, 2.65, 347.7, 406.2, seg=10)
    m.frustum("steel", 0, 0, 1.6, 0.6, 406.2, PEARL_H, seg=8)
    m.ellipsoid("paint_silver", 0.0, 347.7, 0.0, 7.3, 7.3, 7.3, seg=14, rings=7)
    m.frustum("bridge_red", 0, 0, 7.4, 7.4, 344.7, 350.8, seg=14)
    beacon(PEARL_ID, m, 0.0, PEARL_H - 1.0, 0.0)
    for y in (297.0, 406.0):
        for s in (-1, 1):
            beacon(PEARL_ID, m, s * (2.7 if y > 300 else 5.0), y, 0.0)


def pearl_build(m):
    pearl_real(m)
    finish(m, PEARL_ID)


PEARL_LAT2, PEARL_LON2 = origin_at(pearl_build, PEARL_ID, PEARL_LAT, PEARL_LON, PEARL_HEADING)


@landmark(
    PEARL_ID, "Oriental Pearl Tower",
    "Shanghai's television tower in Lujiazui on the Huangpu, 1994, 468 m: three columns and three inclined legs carry a sphere nearly 50 m "
    "across near the foot and another 40 m across at 275 m, with six small spheres between them and a small one high on the "
    "mast, all silver with bands of red glass; it broadcasts television and radio. Open to visitors. The model is a stylised mass "
    "from the published overall dimensions, not a replica.",
    "东方明珠广播电视塔",
    dict(latitude=PEARL_LAT2, longitude=PEARL_LON2, heading_deg=PEARL_HEADING, osm="way/40778038"),
    broadcast=dict(antenna_height_m=450.0, tv_range_km=70.0, radio_range_km=70.0),
    storeys=6, jobs=300, basement_levels=1, depth_m=8.0)
def oriental_pearl_tower(m):
    pearl_build(m)


EXTRA[PEARL_ID] = attraction(capacity=12000, open_h=8, close_h=21.5, ticket=25, stay=120)    # OSM's hours; ticket and visitors estimated


# =============================================================================
# N Seoul Tower, Namsan (rights: model stylised from published overall dimensions only)
# =============================================================================

SEOUL_ID = "n-seoul-tower"
SEOUL_H = 236.83
SEOUL_LAT, SEOUL_LON = 37.5511984, 126.9882223      # the shaft's centre (way 370286010)
SEOUL_HEADING = 0.0
# The base building (way 1214950317, relation 16474080's outline): its convex hull, east and north metres from the shaft.
SEOUL_BASE = [(-36.1, -0.5), (-27.0, -30.9), (31.3, -14.8), (35.7, -9.1), (32.1, 11.2), (11.6, 44.7), (5.5, 43.1), (-27.2, 34.4)]
SEOUL_BASE_H = 10.0


def seoul_real(m):
    base = [real_xz(e, n, SEOUL_HEADING) for e, n in SEOUL_BASE]
    poly_prism(m, "concrete_light", base, 0.0, 4.0)
    poly_prism(m, "glass", base, 4.0, SEOUL_BASE_H - 1.0)
    poly_prism(m, "concrete_light", base, SEOUL_BASE_H - 1.0, SEOUL_BASE_H)
    m.frustum("concrete_light", 0, 0, 2.8, 2.8, 0.0, 88.0, seg=16)                       # the shaft, 5.6 m across
    for k in range(4):                                                                   # four ribs up the shaft (stylised)
        a = math.pi / 2 * k
        m.box("concrete", 2.6 * math.cos(a) - 0.5, 2.6 * math.cos(a) + 0.5, SEOUL_BASE_H, 86.0, 2.6 * math.sin(a) - 0.5, 2.6 * math.sin(a) + 0.5)
    m.frustum("concrete", 0, 0, 2.8, 11.75, 82.0, 88.0, seg=16)
    m.frustum("glass", 0, 0, 11.75, 11.75, 88.0, 99.4, seg=16)                         # the observatory, 23.5 m across
    m.frustum("concrete_light", 0, 0, 12.0, 12.0, 99.4, 100.0, seg=16)
    m.frustum("glass", 0, 0, 8.45, 8.45, 100.0, 111.4, seg=16)                         # the drum above, 16.9 m across
    m.frustum("concrete_light", 0, 0, 8.7, 8.7, 111.4, 112.0, seg=16)
    m.frustum("concrete_light", 0, 0, 2.8, 1.9, 112.0, 150.0, seg=12)
    banded(m, 150.0, SEOUL_H - 1.0, 1.4, 0.35, 7)
    m.frustum("steel", 0, 0, 0.1, 0.0, SEOUL_H - 1.0, SEOUL_H, seg=6)
    beacon(SEOUL_ID, m, 0.0, SEOUL_H - 2.0, 0.0)
    for s in (-1, 1):
        beacon(SEOUL_ID, m, s * 2.0, 149.0, 0.0)


def seoul_build(m):
    seoul_real(m)
    finish(m, SEOUL_ID)


SEOUL_LAT2, SEOUL_LON2 = origin_at(seoul_build, SEOUL_ID, SEOUL_LAT, SEOUL_LON, SEOUL_HEADING)


@landmark(
    SEOUL_ID, "N Seoul Tower",
    "Seoul's communication and observation tower on the summit of Namsan, opened to the public in 1980, 236.83 m: a slender "
    "concrete shaft with the observatory's glass drums 88 to 112 m up and a mast above, over a plaza building at its foot. "
    "Open to visitors. The model is a stylised mass from the published overall dimensions, not a replica.",
    "남산서울타워",
    dict(latitude=SEOUL_LAT2, longitude=SEOUL_LON2, heading_deg=SEOUL_HEADING, osm="relation/16474080"),
    storeys=4, jobs=150, basement_levels=1, depth_m=8.0)
def n_seoul_tower(m):
    seoul_build(m)


EXTRA[SEOUL_ID] = attraction(capacity=8000, open_h=10, close_h=23, ticket=15, stay=90)     # OSM's hours; ticket and visitors estimated


# =============================================================================
# Bridges in pieces (as landmarks_north_europe.py): the Nanjing Yangtze River Bridge
# =============================================================================
#
# The bridge is long and bends at its north end. It is cut into pieces that join end to end, each on its own tangent plane. The
# alignment is the middle line between the railway's two tracks, a polyline with a chainage s in metres. A piece is the stretch
# [s0, s1]: its [location] is the middle of the chord between the stretch's ends (moved by the recentring shift), its heading the
# chord's bearing, +Z along the chord in the order of the chainage. Where the line bends inside the piece the model is drawn
# straight and then sheared sideways, x -> x + f(z), f being the line's distance from the chord; so a piece is asymmetric: drawn in
# real-world axes and mirrored for the game by finish().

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

    def frame(self, s0, s1):
        """The chord of the stretch: its middle (lat, lon), its bearing, its length, and the line's lateral offset
        from it as a [(z, x)] table, z from the chord's middle, x to the right."""
        p0, p1 = self.at(s0), self.at(s1)
        heading = bearing(p0, p1)
        h = math.radians(heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        length = distance(p0, p1)
        pts = [p0] + [p for p, c in zip(self.pts, self.cum) if s0 < c < s1] + [p1]
        table = []
        for p in pts:
            e, n = offset(p0, p)
            table.append((e * fw[0] + n * fw[1] - length / 2, e * rt[0] + n * rt[1]))
        table[0], table[-1] = (table[0][0], 0.0), (table[-1][0], 0.0)
        return ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2), heading, length, table


def bend(m, f, light_id):
    """Shears a model sideways: x -> x + f(z), its lights with it."""
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x + f(z), 4), y, z) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x + f(z), 2) + 0.0, y, z) for k, x, y, z in pts]


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, depth_m=10.0):
    """One piece of a bridge: drawn about the chord's middle by build_real(m), bent, mirrored and recentred."""
    mid, heading, length, table = align.frame(s0, s1)
    f = lambda z: lerp_table(table, z)

    def full(m):
        build_real(m)
        bend(m, f, pid)
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-(x + f(z)) - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=depth_m, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck: (z, underside);
    decks: [(name, header lines, [(x, y, z) ...])]."""
    out = ["[clearance]"]
    out.append(f"solids = {rows([at(x, z) + (hx, hz, top) for x, z, hx, hz, top in solids])}")
    out.append(f"deck = {rows([at(0.0, z) + (y,) for z, y in deck])}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        out.append("line = " + rows([(at(x, z)[0], y, at(x, z)[1]) for x, y, z in pts]))
        out.append("")
    return "\n".join(out)


# ---- Nanjing Yangtze River Bridge (1968): Pukou (north) to Nanjing (south) -------------------------------------------

NJ_ID = "nanjing-yangtze-river-bridge"
# The middle line between the two tracks (OSM ways 385362711/385362712, 385361535/385361536 and 385361532/385361533), from the
# north approach's end to the south approach's: every 50 m along the north end's curve, then every 200 m.
NJ_PTS = [(32.1365512, 118.6987982), (32.1361552, 118.6992246), (32.1358080, 118.6995977), (32.1354670, 118.6999751),
          (32.1351471, 118.7003675), (32.1348343, 118.7007650), (32.1345441, 118.7011785), (32.1342672, 118.7016014),
          (32.1340126, 118.7020402), (32.1337603, 118.7024806), (32.1330628, 118.7038438), (32.1321441, 118.7056695),
          (32.1312271, 118.7074965), (32.1303123, 118.7093250), (32.1293924, 118.7111499), (32.1284671, 118.7129709),
          (32.1275574, 118.7148030), (32.1266324, 118.7166242), (32.1257136, 118.7184499), (32.1248001, 118.7202793),
          (32.1238825, 118.7221059), (32.1229640, 118.7239317), (32.1220430, 118.7257558), (32.1211173, 118.7275766),
          (32.1202471, 118.7293004),       # index 24: where the road ways 313911853/313911856 come onto the railway (north)
          (32.1201965, 118.7294008), (32.1192761, 118.7312253), (32.1183557, 118.7330498), (32.1174353, 118.7348743),
          (32.1165149, 118.7366988),
          (32.1155945, 118.7385233),       # index 30: the middle of the river bridge's outline (way 756599299)
          (32.1146741, 118.7403479), (32.1137537, 118.7421724), (32.1128333, 118.7439969), (32.1119128, 118.7458214),
          (32.1112456, 118.7471442),       # index 35: where the road leaves the railway (south)
          (32.1109900, 118.7476442), (32.1100875, 118.7494814), (32.1091655, 118.7513048), (32.1082438, 118.7531284),
          (32.1073292, 118.7549570), (32.1064063, 118.7567797), (32.1054793, 118.7585996), (32.1046246, 118.7602812)]
NJ_LINE = Alignment(NJ_PTS)
NJ_END = NJ_LINE.length                           # 6 802 m
NJ_CUT = NJ_LINE.cum[15]                          # the north approach's two pieces meet here
NJ_D0, NJ_D1 = NJ_LINE.cum[24], NJ_LINE.cum[35]   # the double-deck stretch
NJ_C = NJ_LINE.cum[30]
NJ_SPAN = 160.0                                   # Wikidata's longest span; ten of them (stylised)
NJ_SPANS = [NJ_C - 5 * NJ_SPAN + NJ_SPAN * k for k in range(11)]
NJ_RAIL_MAIN, NJ_RAIL_END = 30.0, 10.0            # the rail above the sea (estimates)
NJ_ROAD_OVER_RAIL = 15.0                          # (estimate)
NJ_DEPTH = 16.0                                   # the road to the truss's lower chord (estimate)
NJ_TRUSS_X = 7.0                                  # the trusses' planes either side of the axis (estimate)
NJ_HALF = 11.85                                   # the road deck 23.7 m wide (the outline)
NJ_APP_HALF = 6.0                                 # the approach viaducts' girder (estimate)
NJ_APP_DEPTH = 2.5
NJ_APP_SPAN = 40.0
NJ_LANE = 3.5
NJ_PROFILE = [(0.0, NJ_RAIL_END), (NJ_D0, NJ_RAIL_MAIN), (NJ_D1, NJ_RAIL_MAIN), (NJ_END, NJ_RAIL_END)]
JINGHU = ['network = "rail"', 'rail = "heavy"', "tracks = 2", 'electrification = "overhead"', 'power = "25kV 50Hz"', "gauge_mm = 1435"]
NJ_ROAD = ['network = "road"', 'preset = "core.expressway"', "lanes = [2, 2]", f"lane_width_m = {num(NJ_LANE)}"]
NJ_PATH = ['network = "path"', 'preset = "core.footpath"']


def nj_rail(t):
    return lerp_table(NJ_PROFILE, t)


def nj_road(t):
    return nj_rail(t) + NJ_ROAD_OVER_RAIL


def nj_steps(t0, t1, step):
    n = max(1, int(round((t1 - t0) / step)))
    return [t0 + (t1 - t0) * k / n for k in range(n + 1)]


def nj_tracks(m, a, b, tm, y_of, half):
    """The two tracks' bed on a floor from a to b: ballast, sleepers drawn as a dark band, and the catenary masts every 50 m."""
    ya, yb = y_of(a), y_of(b)
    deckbox(m, "gravel", -half, half, a - tm, ya - 0.5, ya - 0.2, b - tm, yb - 0.5, yb - 0.2)
    for x in (-2.25, 2.25):
        deckbox(m, "concrete_dark", x - 1.3, x + 1.3, a - tm, ya - 0.2, ya - 0.05, b - tm, yb - 0.2, yb - 0.05)


def nj_approach(m, t0, t1):
    """A stretch of the railway's approach viaduct: a concrete girder on piers every 40 m (stylised), the tracks on it."""
    tm = (t0 + t1) / 2
    for a, b in zip(nj_steps(t0, t1, 80.0), nj_steps(t0, t1, 80.0)[1:]):
        ya, yb = nj_rail(a), nj_rail(b)
        deckbox(m, "concrete", -NJ_APP_HALF + 1.5, NJ_APP_HALF - 1.5, a - tm, ya - NJ_APP_DEPTH, ya - 0.5, b - tm, yb - NJ_APP_DEPTH, yb - 0.5)
        deckbox(m, "concrete_light", -NJ_APP_HALF, NJ_APP_HALF, a - tm, ya - 1.0, ya - 0.5, b - tm, yb - 1.0, yb - 0.5)
        for s in (-1, 1):
            x0, x1 = sorted((s * (NJ_APP_HALF - 0.3), s * NJ_APP_HALF))
            deckbox(m, "concrete_light", x0, x1, a - tm, ya - 0.5, ya + 0.9, b - tm, yb - 0.5, yb + 0.9)
        nj_tracks(m, a, b, tm, nj_rail, 4.5)
    for t in nj_steps(t0, t1, NJ_APP_SPAN)[1:-1] if t1 - t0 > NJ_APP_SPAN else []:
        z = t - tm
        y1 = nj_rail(t) - NJ_APP_DEPTH
        m.box("concrete", -2.5, 2.5, -4.0, y1, z - 1.2, z + 1.2)
        m.box("concrete", -NJ_APP_HALF + 1.0, NJ_APP_HALF - 1.0, y1 - 1.2, y1, z - 1.5, z + 1.5)
    nj_masts(m, t0, t1, tm, nj_rail, NJ_APP_HALF - 0.6, NJ_APP_HALF - 0.6)


def nj_masts(m, t0, t1, tm, y_of, x_mast, reach):
    """Catenary masts every 50 m on both sides, with their cantilevers (the line is electrified, 25 kV)."""
    t = t0 + 25.0
    while t < t1:
        y = y_of(t)
        for s in (-1, 1):
            m.box("steel", s * x_mast - 0.15, s * x_mast + 0.15, y, y + 7.5, t - tm - 0.15, t - tm + 0.15)
            m.beam("steel", (s * x_mast, y + 7.0, t - tm), (s * (x_mast - reach + 2.25), y + 6.8, t - tm), 0.12)
        t += 50.0


def nj_trusses(m, x, ta, tb, tm, panels):
    """One side's truss over the span ta..tb: chords, verticals and diagonals (the real trusses are rhombic: stylised)."""
    top = lambda t: nj_road(t) - 1.0
    bot = lambda t: nj_road(t) - NJ_DEPTH
    za, zb = ta - tm, tb - tm
    m.beam("paint_grey", (x, top(ta), za), (x, top(tb), zb), 1.4)
    m.beam("paint_grey", (x, bot(ta), za), (x, bot(tb), zb), 1.4)
    ts = nj_steps(ta, tb, (tb - ta) / panels)
    for k, (a, b) in enumerate(zip(ts, ts[1:])):
        m.beam("paint_grey", (x, bot(a), a - tm), (x, top(a), a - tm), 0.9)
        if k % 2 == 0:
            m.beam("paint_grey", (x, bot(a), a - tm), (x, top(b), b - tm), 0.9)
        else:
            m.beam("paint_grey", (x, top(a), a - tm), (x, bot(b), b - tm), 0.9)
    m.beam("paint_grey", (x, bot(tb), zb), (x, top(tb), zb), 0.9)


def nj_road_deck(m, a, b, tm):
    ya, yb = nj_road(a), nj_road(b)
    deckbox(m, "asphalt", -NJ_HALF, NJ_HALF, a - tm, ya - 0.9, ya, b - tm, yb - 0.9, yb)
    deckbox(m, "concrete_light", -0.5, 0.5, a - tm, ya, ya + 0.5, b - tm, yb, yb + 0.5)                       # the median
    for s in (-1, 1):
        x0, x1 = sorted((s * (NJ_HALF - 3.0), s * NJ_HALF))
        deckbox(m, "paving", x0, x1, a - tm, ya, ya + 0.25, b - tm, yb, yb + 0.25)                            # the footways
        x0, x1 = sorted((s * (NJ_HALF - 0.4), s * NJ_HALF))
        deckbox(m, "concrete_light", x0, x1, a - tm, ya + 0.25, ya + 1.3, b - tm, yb + 0.25, yb + 1.3)         # the parapets


def nj_lamps(m, t0, t1, tm, pid):
    t = t0 + 20.0
    while t < t1 - 5.0:
        y = nj_road(t) + 0.25
        for x in (-(NJ_HALF - 0.8), NJ_HALF - 0.8):
            m.box("steel", x - 0.12, x + 0.12, y, y + 7.0, t - tm - 0.12, t - tm + 0.12)
            m.box("light_warm", x - 0.35, x + 0.35, y + 7.0, y + 7.5, t - tm - 0.35, t - tm + 0.35)
            lamp_light(pid, x, y + 7.25, t - tm)
        t += 40.0


def nj_double_deck(m):
    """The double-deck stretch: the river trusses (ten spans of 160 m) and the two-level concrete viaducts at either end to where
    the road leaves the railway."""
    t0, t1 = NJ_D0, NJ_D1
    tm = (t0 + t1) / 2
    for ta, tb in zip(NJ_SPANS, NJ_SPANS[1:]):
        for s in (-1, 1):
            nj_trusses(m, s * NJ_TRUSS_X, ta, tb, tm, 10)
        for a, b in zip(nj_steps(ta, tb, 40.0), nj_steps(ta, tb, 40.0)[1:]):
            nj_road_deck(m, a, b, tm)
            ya, yb = nj_rail(a), nj_rail(b)
            deckbox(m, "concrete_dark", -NJ_TRUSS_X + 0.7, NJ_TRUSS_X - 0.7, a - tm, ya - 1.0, ya - 0.5, b - tm, yb - 1.0, yb - 0.5)
            nj_tracks(m, a, b, tm, nj_rail, 4.5)
        for t in nj_steps(ta, tb, 20.0)[:-1]:                     # the brackets under the road's cantilevers
            for s in (-1, 1):
                m.beam("paint_grey", (s * NJ_TRUSS_X, nj_road(t) - 4.0, t - tm), (s * (NJ_HALF - 0.5), nj_road(t) - 0.9, t - tm), 0.5)
    for t in NJ_SPANS:                                            # the river piers
        z = t - tm
        y1 = nj_road(t) - NJ_DEPTH
        m.box("concrete", -9.0, 9.0, -12.0, y1, z - 5.0, z + 5.0)
        m.box("concrete_light", -10.0, 10.0, y1 - 1.5, y1, z - 5.5, z + 5.5)
        m.box("concrete_dark", -12.0, 12.0, -12.0, 2.0, z - 8.0, z + 8.0)
    # The two-level viaducts at the ends: the railway's floor, the road's slab over it on portal frames every 20 m.
    for ta, tb in ((t0, NJ_SPANS[0]), (NJ_SPANS[-1], t1)):
        for a, b in zip(nj_steps(ta, tb, 40.0), nj_steps(ta, tb, 40.0)[1:]):
            nj_road_deck(m, a, b, tm)
            ya, yb = nj_road(a), nj_road(b)
            deckbox(m, "concrete", -NJ_HALF + 1.0, NJ_HALF - 1.0, a - tm, ya - 2.2, ya - 0.9, b - tm, yb - 2.2, yb - 0.9)
            ya, yb = nj_rail(a), nj_rail(b)
            deckbox(m, "concrete", -NJ_TRUSS_X, NJ_TRUSS_X, a - tm, ya - 2.5, ya - 0.5, b - tm, yb - 2.5, yb - 0.5)
            nj_tracks(m, a, b, tm, nj_rail, 4.5)
        for t in nj_steps(ta, tb, 20.0):
            z = t - tm
            for s in (-1, 1):
                m.box("concrete", s * NJ_TRUSS_X - 0.8, s * NJ_TRUSS_X + 0.8, -4.0, nj_road(t) - 2.2, z - 0.8, z + 0.8)
    nj_lamps(m, t0, t1, tm, NJ_ID)
    nj_masts(m, t0, t1, tm, nj_rail, NJ_TRUSS_X - 1.2, NJ_TRUSS_X - 1.2)


def nj_tables_double(at):
    t0, t1 = NJ_D0, NJ_D1
    tm = (t0 + t1) / 2
    solids = [(0.0, t - tm, 10.0, 5.5, nj_road(t) - NJ_DEPTH) for t in NJ_SPANS]
    for ta, tb in ((t0, NJ_SPANS[0]), (NJ_SPANS[-1], t1)):
        for t in nj_steps(ta, tb, 20.0):
            if all(abs(t - s) > 6.0 for s in NJ_SPANS):
                for s in (-1, 1):
                    solids.append((s * NJ_TRUSS_X, t - tm, 0.8, 0.8, nj_rail(t) - 2.5))
    ts = sorted(set([t0, t1] + NJ_SPANS))
    deck = [(t - tm, nj_rail(t) - 2.5) for t in ts]
    road = [(0.0, nj_road(t), t - tm) for t in ts]
    rail = [(0.0, nj_rail(t), t - tm) for t in ts]
    decks = [("road", NJ_ROAD, road), ("rail", JINGHU, rail)]
    for name, x in (("path-northeast", -(NJ_HALF - 1.5)), ("path-southwest", NJ_HALF - 1.5)):
        decks.append((name, NJ_PATH, [(x, y + 0.25, z) for _, y, z in road]))
    return bridge_tables(at, solids, deck, NJ_HALF, NJ_ROAD_OVER_RAIL + 3.0, decks)


def nj_tables_approach(t0, t1, at):
    tm = (t0 + t1) / 2
    piers = nj_steps(t0, t1, NJ_APP_SPAN)[1:-1] if t1 - t0 > NJ_APP_SPAN else []
    solids = [(0.0, t - tm, 2.5, 1.2, nj_rail(t) - NJ_APP_DEPTH) for t in piers]
    ts = nj_steps(t0, t1, 100.0)
    deck = [(t - tm, nj_rail(t) - NJ_APP_DEPTH) for t in ts]
    rail = [(0.0, nj_rail(t), t - tm) for t in ts]
    return bridge_tables(at, solids, deck, NJ_APP_HALF, NJ_APP_DEPTH + 1.0, [("rail", JINGHU, rail)])


def nj_register():
    structure = dict(rail_speed_kmh=140, datum="sea")
    common = ("the Beijing-Shanghai railway's two standard-gauge tracks, electrified at 25 kV 50 Hz, cross the Yangtze on it; "
              "the bridge's railway is 6.8 km long with its approaches. Joins its neighbours end to end.")
    approaches = [
        ("nanjing-yangtze-river-bridge-north-1", "Nanjing Yangtze River Bridge, north approach 1", 0.0, NJ_CUT, "way/385362711"),
        ("nanjing-yangtze-river-bridge-north-2", "Nanjing Yangtze River Bridge, north approach 2", NJ_CUT, NJ_D0, "way/385362711"),
        ("nanjing-yangtze-river-bridge-south", "Nanjing Yangtze River Bridge, south approach", NJ_D1, NJ_END, "way/385361532"),
    ]
    for pid, name, t0, t1, osm in approaches[:2]:
        register_piece(
            pid, name,
            f"A stretch of the Nanjing Yangtze River Bridge's railway approach viaduct on the Pukou bank (chainage {t0:.0f} to {t1:.0f} m "
            f"from the north end): {common}",
            "南京长江大桥", osm, NJ_LINE, t0, t1, lambda m, t0=t0, t1=t1: nj_approach(m, t0, t1),
            lambda at, t0=t0, t1=t1: nj_tables_approach(t0, t1, at), structure)
    register_piece(
        NJ_ID, "Nanjing Yangtze River Bridge, double deck",
        "The double-deck heart of the Nanjing Yangtze River Bridge, 1968, the first bridge over the lower Yangtze built by China "
        f"itself (chainage {NJ_D0:.0f} to {NJ_D1:.0f} m from the north end): a steel truss of ten spans of 160 m over the river carries "
        "a road, two lanes each way with footways and lamps, on top and the railway inside it. "
        "The road leaves the railway at both ends on curved approaches of its own. " + common,
        "南京长江大桥", "way/756599299", NJ_LINE, NJ_D0, NJ_D1, nj_double_deck, nj_tables_double, structure,
        depth_m=14.0)  # the river piers' footings go 12 m below the ground
    pid, name, t0, t1, osm = approaches[2]
    register_piece(
        pid, name,
        f"A stretch of the Nanjing Yangtze River Bridge's railway approach viaduct on the Nanjing bank (chainage {t0:.0f} to {t1:.0f} m "
        f"from the north end): {common}",
        "南京长江大桥", osm, NJ_LINE, t0, t1, lambda m: nj_approach(m, t0, t1),
        lambda at: nj_tables_approach(t0, t1, at), structure)


nj_register()


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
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
    b = a["broadcast"]
    if b:
        lines.append("[broadcast]")
        for key in ("antenna_height_m", "tv_range_km", "tv_channels", "radio_range_km", "radio_stations", "mobile_range_km",
                    "mobile_operators"):
            if key in b:
                v = b[key]
                lines.append(f"{key} = {v if isinstance(v, int) else num(v)}")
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
