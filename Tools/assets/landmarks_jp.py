#!/usr/bin/env python3
"""Generates the base game's landmarks of Japan.

    python3 Tools/assets/landmarks_jp.py [--list]

core.landmarks-jp: unique landmarks that stand for real structures in Japan, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 154, 155 and 158). Built
as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never traced from
drawings or photographs.

Sources, read on 8 December 2026: Wikidata (through the query service) for heights and dates; OpenStreetMap (the API) for the
geometry (positions, outlines, lengths and spans) and the roads on the bridge; where Wikidata gives no height, OSM's tagged height.
A figure marked "Estimated" is in neither; structural detail (bays, storeys, spans, colours' bands) is stylised. Names are the
usual English (romanised) ones; the Japanese ones come later as the assets' own translations (#821).

- Tokyo Tower, Shiba Park, Tokyo (Tachu Naito, 1958; rights: Naito died in 1970, see LANDMARKS_WORLD.md "Rights"). Wikidata: 332.6 m,
  opened 23 December 1958. OSM: relation 4247312 (the tower and the Foot Town building under it, its outline way 30526374, 21 m high);
  the four leg foundations (ways 1244967004 to 1244967007, 6.8 m square, 7 m high), whose centres are 57.5 to 60 m (58.3 on average)
  from their middle, the tower's centre and the origin, on the square's diagonals: the faces look 33.7 degrees east of north (the
  heading). The 3D parts tagged on OSM give the main deck (way 313815246, 120 to 130 m, 29.5 m across), the lattice 19.5 m square
  up to 150 m (way 315657519) and 8.3 m square from 217 to 241 m (way 1244966979), the top deck's drum 12.4 m across (224 to 227 m,
  241 to 251 m: ways 1244966986, 313815247, 1244966985) and the antenna 3 m square from 251 to 311 m, 0.5 m to the 332.6 m (ways
  1244966987 to 1244966990); OSM tags FM radio (communication:radio=fm) and the opening hours (09:00 to 23:00). OSM's top
  (way 1244966990, 332.6 m) agrees with Wikidata.
  Broadcasting now: the six Tokyo television broadcasters (NHK General and Educational, NTV, TBS, Fuji TV, TV Asahi, TV Tokyo)
  moved their digital transmitters to Tokyo Skytree on 31 May 2013, and Tokyo Tower has since been their standby (backup) site,
  with NHK-FM's; two FM stations broadcast from it as their main transmitter: TOKYO FM (JOAU-FM, 80.0 MHz, 10 kW, ERP 125 kW,
  from the top of the tower since 11 February 2013) and InterFM897 (JODW-FM, 89.7 MHz, 13 kW; the frequency since June 2015).
  Sources: the Ministry of Internal Affairs and Communications' licence register (無線局免許状情報, as cited by ja.wikipedia
  "東京タワー", read 8 December 2026: the station table, retrieved by it 16 December 2015); the MIC Kanto Bureau's press release
  of 24 June 2015 (soumu.go.jp/soutsu/kanto/press/27/0624ho.html: InterFM from 76.1 to 89.7 MHz). So [broadcast] declares the
  two FM stations (radio_stations = 2, radio_erp_kw = 125, TOKYO FM's; InterFM's ERP is not given) and no television: standby
  transmitters carry nothing while Skytree is on air. Estimated: the FM antennas' height (300 m, in the antenna section from
  251 to 311 m on OSM) and the radio range (70 km, about the radio horizon from 300 m: no service area in kilometres is
  published). Also estimated: the lattice's width at 40, 80 and 120 m (28, 18.5 and 13 m half sides, a curve between the legs'
  41.2 m and the 9.75 m at 150 m), the bands of orange and white, the bays, the ticket and the visitors. The model's Foot Town is the convex hull of its outline. RIGHTS: Tachu Naito's design (he died in
  1970); the model is a stylised lattice from the published overall dimensions, not a replica; the owner must do the rights check
  before release.
- Akashi Kaikyō Bridge, Kobe to Awaji Island (1998). Wikidata: towers 282.8 m (the height used), 3 911 m, longest span 1 991 m
  (and 1 990 m), opened 5 April 1998. OSM (the geometry used): relation 6011284 (the bridge, tagged length 3911m), its outline way
  400448368 (3 953 m along its middle line, 35 to 37 m wide), the two main towers (ways 400448366 and 400448367, 52 m across the
  deck and 12.5 to 18.6 m along it, tagged height 298.3 m; their centres 1 990 m apart: the main span), the Awaji anchorage (way
  400448369, from 12.7 m beyond the outline's south end to 50 m inside it, 63.9 m wide; its centre, 18.7 m from the end, is where
  the model's cables end). The Awaji side span is so 943 m from the anchorage's centre to the south tower; the Kobe anchorage is
  not on OSM, so the model's is the Awaji one's mirror, 943 m past the north tower. The alignment is the outline's middle line,
  straight, bearing 35.3 degrees from Awaji to Kobe.
  The roads: OSM ways 26809186 and 506522782, the Kobe-Awaji-Naruto Expressway (E28), highway=motorway, three lanes each way,
  oneway, maxspeed 80, foot=no, each a single way from 4 364 and 4 398 m long that covers the bridge from end to end, so the
  deck carries three lanes each way along its whole length (read from end to end; past the Kobe end they go on as viaducts,
  ways 506522781 and 18576866, to the Maiko tunnel). The bridge is cut into three pieces under 2.1 km (a model is flat: see
  landmarks_north_europe.py, "Bridges in pieces"): the Awaji side span, the main span with both towers, the Kobe side span. The
  approaches are not built: the Kobe viaducts and the Awaji end's roads are left to ordinary viaducts snapped to the deck's ends
  in the game (#925).
  Estimated: the road's level (a vertical curve from 50 m above the sea at the ends to 82 m at mid-span; 74 m at the towers),
  the stiffening truss (14 m deep, 35.5 m wide: the outline's width; panels about 30 m), the cables' sag (to 10 m above the road
  at mid-span), the towers' legs (12 m across, 14 m along, 20 m from the axis), cross beams and their bracing, the anchorages'
  height and the Kobe one's place and size (the Awaji one's mirror), the lane width (3.5 m) and the lamps.
- Himeji Castle, Himeji (the main keep, built 1609; Wikidata gives the castle's founding, 1347, and no height). OSM way 23707900:
  the keep, 30.2 m east to west by 25.6 m north to south (its long side bears 95.4 degrees), 46.4 m high (OSM's height, used as
  Wikidata has none), six levels (building:levels),
  a charge of 1000 JPY and the opening hours (09:00 to 17:00 from late April to August, 16:00 the rest of the year). The keep faces
  south, down the castle's approach: heading 185.4, +Z to the south, symmetric about its axis. Estimated: the stone base's height
  (15 m) and batter (3 m each side), the five tiers' sizes and heights, the roofs' overhangs, the gables, the ticket in euros (6,
  the 1000 JPY at an estimated rate). Only the main keep is built; the three smaller keeps and the corridors joining them are not.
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
SCRIPT = "landmarks_jp.py"

PACK_ID = "core.landmarks-jp"
PACK = dict(
    name="Landmarks of Japan",
    description="Unique landmarks of Japan at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Japan, placed once per map, at their real place on real maps.",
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


def rect_frustum(m, mat, hx0, hz0, hx1, hz1, y0, y1):
    """A rectangular frustum centred on the axis: half sizes hx0, hz0 at y0 and hx1, hz1 at y1 (a battered base, a roof skirt)."""
    p = [(-hx0, y0, -hz0), (hx0, y0, -hz0), (hx0, y0, hz0), (-hx0, y0, hz0),
         (-hx1, y1, -hz1), (hx1, y1, -hz1), (hx1, y1, hz1), (-hx1, y1, hz1)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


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


def lattice(m, mats, sides, y0, y1, r0, r1, bays, leg=0.35, brace=0.14, start=0.0):
    """A steel lattice from y0 to y1 (as landmarks_portugal.py's): `sides` legs on a circle of radius r0 at the bottom and r1 at
    the top, a ring and one diagonal per face in each bay. mats: (legs, braces)."""
    def corner(i, y):
        t = (y - y0) / (y1 - y0)
        r = r0 + (r1 - r0) * t
        a = start + 2 * math.pi * i / sides
        return (r * math.cos(a), y, r * math.sin(a))

    for i in range(sides):
        m.beam(mats[0], corner(i, y0), corner(i, y1), leg)
    for b in range(bays + 1):
        y = y0 + (y1 - y0) * b / bays
        for i in range(sides):
            m.beam(mats[1], corner(i, y), corner(i + 1, y), brace)
    for b in range(bays):
        ya = y0 + (y1 - y0) * b / bays
        yb = y0 + (y1 - y0) * (b + 1) / bays
        for i in range(sides):
            if b % 2 == 0:
                m.beam(mats[1], corner(i, ya), corner(i + 1, yb), brace)
            else:
                m.beam(mats[1], corner(i + 1, ya), corner(i, yb), brace)


# =============================================================================
# Tokyo Tower (rights: model stylised from published overall dimensions only)
# =============================================================================

TOKYO_ID = "tokyo-tower"
TOKYO_H = 332.6
# The relation's reference point and the four leg foundations' centres from it (east, north metres; OSM ways 1244967004-7).
TOKYO_REF = (35.6585639, 139.74544)
TOKYO_LEGS = [(60.1, 15.1), (-11.2, 59.3), (-55.4, -7.8), (11.7, -53.8)]
TOKYO_C = (sum(p[0] for p in TOKYO_LEGS) / 4, sum(p[1] for p in TOKYO_LEGS) / 4)
TOKYO_HEADING = round(sum(((math.degrees(math.atan2(e - TOKYO_C[0], n - TOKYO_C[1])) - 45.0) % 90.0) for e, n in TOKYO_LEGS) / 4, 1)
TOKYO_DIAG = sum(math.hypot(e - TOKYO_C[0], n - TOKYO_C[1]) for e, n in TOKYO_LEGS) / 4      # 58.3 m
TOKYO_LAT, TOKYO_LON = move(TOKYO_REF[0], TOKYO_REF[1], TOKYO_C[0], TOKYO_C[1])
# The Foot Town building's outline (way 30526374), east and north metres from the tower's centre: its convex hull.
FOOT_TOWN = [(-45.9, 1.9), (-1.0, -36.3), (14.1, -46.1), (43.3, -2.8), (-20.0, 39.7)]
FOOT_TOWN_H = 21.0
# The lattice's half side (centre to face) by height: the legs at the foot, estimated at 40, 80 and 120 m, OSM at 150, 217 and 251.
TOKYO_PROFILE = [(0.0, TOKYO_DIAG / math.sqrt(2)), (40.0, 28.0), (80.0, 18.5), (120.0, 13.0), (150.0, 9.75), (217.0, 4.15),
                 (251.0, 2.2)]


def tokyo_real(m):
    # The leg foundations (6.8 m square, 7 m high) and Foot Town under the tower, its roof railing to 24 m.
    for e, n in TOKYO_LEGS:
        x, z = real_xz(e - TOKYO_C[0], n - TOKYO_C[1], TOKYO_HEADING)
        m.cbox("concrete", x, z, 6.8, 6.8, 0.0, 7.0)
    hull = [real_xz(e, n, TOKYO_HEADING) for e, n in FOOT_TOWN]
    poly_prism(m, "concrete_light", hull, 0.0, 3.0)
    poly_prism(m, "glass", hull, 3.0, FOOT_TOWN_H - 4.0)
    poly_prism(m, "concrete_light", hull, FOOT_TOWN_H - 4.0, FOOT_TOWN_H)
    # The lattice: four legs on the diagonals, curving in; orange and white bands of sections.
    start = math.pi / 4
    k = 0
    for (y0, h0), (y1, h1) in zip(TOKYO_PROFILE, TOKYO_PROFILE[1:]):
        mats = ("paint_orange", "paint_orange") if k % 2 == 0 else ("trim_white", "trim_white")
        legt = 3.0 - 2.2 * y0 / 251.0
        bays = max(2, int(round((y1 - y0) / max(6.0, h0 * 0.45))))
        lattice(m, mats, 4, y0, y1, h0 * math.sqrt(2), h1 * math.sqrt(2), bays, leg=legt, brace=max(0.3, legt * 0.4), start=start)
        k += 1
    # The arches between the legs at the foot (stylised): a beam across each face, 30 m up.
    hb = lerp_table(TOKYO_PROFILE, 30.0)
    for i in range(4):
        a, b = start + math.pi / 2 * i, start + math.pi / 2 * (i + 1)
        r = hb * math.sqrt(2)
        m.beam("paint_orange", (r * math.cos(a), 30.0, r * math.sin(a)), (r * math.cos(b), 30.0, r * math.sin(b)), 1.6)
    # The main deck, 120 to 130 m, 29.5 m across (an octagon), its roof and floor plates.
    r8 = 14.75 / math.cos(math.pi / 8)
    m.frustum("concrete_light", 0, 0, r8 * 0.92, r8, 117.5, 120.0, seg=8)
    m.frustum("glass", 0, 0, r8, r8, 120.0, 129.0, seg=8)
    m.frustum("trim_white", 0, 0, r8, r8 * 0.9, 129.0, 130.0, seg=8)
    m.frustum("concrete_light", 0, 0, r8 * 0.98, r8 * 0.98, 124.4, 124.8, seg=8)
    # The top deck: the drum 12.4 m across, white at 224 to 227 m and 241 to 246 m, the red one to 251 m.
    m.frustum("trim_white", 0, 0, 6.2, 6.2, 224.0, 227.0, seg=16)
    m.frustum("glass", 0, 0, 6.0, 6.0, 227.0, 241.0, seg=16)
    m.frustum("trim_white", 0, 0, 6.2, 6.2, 241.0, 246.0, seg=16)
    m.frustum("paint_orange", 0, 0, 6.2, 4.0, 246.0, 251.0, seg=16)
    # The antenna: 3 m square, red, white, red from 251 to 311 m, then the 0.5 m mast to the top.
    for y0, y1, mat in ((251.0, 274.0, "paint_orange"), (274.0, 301.0, "trim_white"), (301.0, 311.0, "paint_orange")):
        m.box(mat, -1.5, 1.5, y0, y1, -1.5, 1.5)
    m.box("paint_orange", -0.25, 0.25, 311.0, TOKYO_H, -0.25, 0.25)
    beacon(TOKYO_ID, m, 0.0, TOKYO_H - 1.0, 0.0)
    for x, z in ((-1.5, -1.5), (1.5, 1.5)):
        beacon(TOKYO_ID, m, x, 300.0, z)
    for i in range(4):
        a = start + math.pi / 2 * i
        beacon(TOKYO_ID, m, r8 * 0.95 * math.cos(a), 130.0, r8 * 0.95 * math.sin(a))


def tokyo_build(m):
    tokyo_real(m)
    finish(m, TOKYO_ID)


TOKYO_LAT2, TOKYO_LON2 = origin_at(tokyo_build, TOKYO_ID, TOKYO_LAT, TOKYO_LON, TOKYO_HEADING)


@landmark(
    TOKYO_ID, "Tokyo Tower",
    "Tokyo's lattice tower in Shiba Park, 1958, 332.6 m: four legs 82 m apart at the foot rise in orange and white bands to "
    "the main deck 120 m up and the top deck at 250 m, under its antennas. Two FM stations, TOKYO FM and InterFM897, broadcast "
    "from it, and it stands by for Tokyo's television, which moved to Tokyo Skytree in 2013. Foot Town, a building of "
    "shops and attractions, stands between its legs. Open to visitors. The model is a stylised mass from the published overall "
    "dimensions, not a replica.",
    "Tokyo Tower",
    dict(latitude=TOKYO_LAT2, longitude=TOKYO_LON2, heading_deg=TOKYO_HEADING, osm="relation/4247312"),
    broadcast=dict(antenna_height_m=300.0, radio_range_km=70.0, radio_erp_kw=125.0, radio_stations=2),
    storeys=5, jobs=200, basement_levels=1, depth_m=8.0)
def tokyo_tower(m):
    tokyo_build(m)


EXTRA[TOKYO_ID] = attraction(capacity=8000, open_h=9, close_h=23, ticket=7, stay=90)      # OSM's hours; ticket and visitors estimated


# =============================================================================
# Akashi Kaikyō Bridge (1998): Awaji Island to Kobe, 3 953 m on OSM, in three pieces
# =============================================================================

AK_ID = "akashi-kaikyo-bridge"
# The outline's middle line (way 400448368): the middle of its south (Awaji) end and of its north (Kobe) end.
AK_S = ((34.6024517 + 34.6022435) / 2, (135.00844 + 135.008764) / 2)
AK_N = ((34.6312897 + 34.6314505) / 2, (135.0336744 + 135.0333974) / 2)
AK_TOWERS_LL = ((34.60940565, 135.0146798), (34.6240172, 135.02724245))      # ways 400448366 and 400448367's centres
AK_LEN = distance(AK_S, AK_N)                                                    # 3 953 m


def ak_chainage(p):
    e, n = offset(AK_S, p)
    h = math.radians(bearing(AK_S, AK_N))
    return e * math.sin(h) + n * math.cos(h)


AK_P0, AK_P1 = (ak_chainage(p) for p in AK_TOWERS_LL)                            # the towers: 962 and 2 952 m from the Awaji end
AK_ANCH = (-12.7, 50.0)                # the Awaji anchorage along the axis (way 400448369), from the outline's south end
AK_ANCH_HALF = 31.95                   # and its half width (63.9 m)
AK_A0 = (AK_ANCH[0] + AK_ANCH[1]) / 2                                             # the cables end at its centre
AK_SIDE = AK_P0 - AK_A0                                                           # 943 m side spans (OSM)
AK_A1 = AK_P1 + AK_SIDE                                                           # the Kobe anchorage: the Awaji one's mirror
AK_ANCH_HALF_LEN = (AK_ANCH[1] - AK_ANCH[0]) / 2
AK_TOWER_H = 282.8
AK_HALF = 17.75                       # the deck 35.5 m wide (the outline)
AK_DEPTH = 14.0                       # the stiffening truss (estimate)
AK_LEG_X = 20.0                       # the towers' legs and the cables' planes, either side of the axis (estimate)
AK_END_Y, AK_MID_Y = 50.0, 82.0       # the road above the sea at the ends and at mid-span (estimates)
AK_MID = (AK_P0 + AK_P1) / 2
AK_LANE = 3.5


def ak_road(t):
    """The road's level: a vertical curve (a parabola) from the ends to mid-span."""
    u = (t - AK_MID) / (AK_LEN / 2)
    return AK_MID_Y - (AK_MID_Y - AK_END_Y) * u * u


def ak_cable(t):
    """The main cables: a parabola over the main span to 10 m above the road at mid-span, straight to the anchorages."""
    saddle = AK_TOWER_H - 3.0
    if AK_P0 <= t <= AK_P1:
        u = (t - AK_MID) / ((AK_P1 - AK_P0) / 2)
        low = ak_road(AK_MID) + 10.0
        return low + (saddle - low) * u * u
    end = ak_road(0.0) + 6.0
    if t < AK_P0:
        return end + (saddle - end) * (t - AK_A0) / (AK_P0 - AK_A0)
    return end + (saddle - end) * (AK_A1 - t) / (AK_A1 - AK_P1)


def ak_truss_side(m, x, ta, tb, tm):
    """One side's Warren truss from ta to tb, depth AK_DEPTH under the road."""
    n = max(1, int(round((tb - ta) / 30.0)))
    top = lambda t: ak_road(t) - 0.9
    bot = lambda t: ak_road(t) - AK_DEPTH
    ts = [ta + (tb - ta) * k / n for k in range(n + 1)]
    for a, b in zip(ts, ts[1:]):
        m.beam("paint_grey", (x, top(a), a - tm), (x, top(b), b - tm), 1.2)
        m.beam("paint_grey", (x, bot(a), a - tm), (x, bot(b), b - tm), 1.2)
        c = (a + b) / 2
        m.beam("paint_grey", (x, bot(a), a - tm), (x, top(c), c - tm), 0.8)
        m.beam("paint_grey", (x, top(c), c - tm), (x, bot(b), b - tm), 0.8)


def ak_deck(m, t0, t1, tm):
    """The deck from t0 to t1: the road slab, the parapets and median, the two trusses, the floor beams under."""
    n = max(1, int(round((t1 - t0) / 60.0)))
    ts = [t0 + (t1 - t0) * k / n for k in range(n + 1)]
    for a, b in zip(ts, ts[1:]):
        ya, yb = ak_road(a), ak_road(b)
        deckbox(m, "asphalt", -AK_HALF, AK_HALF, a - tm, ya - 0.9, ya, b - tm, yb - 0.9, yb)
        deckbox(m, "concrete_light", -0.4, 0.4, a - tm, ya, ya + 0.9, b - tm, yb, yb + 0.9)
        for s in (-1, 1):
            x0, x1 = sorted((s * (AK_HALF - 0.4), s * AK_HALF))
            deckbox(m, "paint_grey", x0, x1, a - tm, ya, ya + 1.2, b - tm, yb, yb + 1.2)
        deckbox(m, "paint_grey", -AK_HALF + 0.6, AK_HALF - 0.6, a - tm, ya - AK_DEPTH, ya - AK_DEPTH + 0.8,
                b - tm, yb - AK_DEPTH, yb - AK_DEPTH + 0.8)
    for s in (-1, 1):
        ak_truss_side(m, s * (AK_HALF - 0.6), t0, t1, tm)


def ak_cables(m, t0, t1, tm):
    """The two main cables over t0..t1 and their hangers every 24 m down to the deck's edges."""
    ts = sorted(set([t0, t1] + [t for t in (AK_P0, AK_P1) if t0 < t < t1]
                    + [AK_A0 + 40.0 * k for k in range(int((AK_A1 - AK_A0) / 40.0) + 1) if t0 < AK_A0 + 40.0 * k < t1]))
    ts = [t for t in ts if AK_A0 <= t <= AK_A1] or [t0, t1]
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("steel", (s * AK_LEG_X, ak_cable(a), a - tm), (s * AK_LEG_X, ak_cable(b), b - tm), 0.6, 0.6, seg=6)
        t = AK_A0 + 24.0
        while t < AK_A1 - 20.0:
            if t0 <= t <= t1 and abs(t - AK_P0) > 15.0 and abs(t - AK_P1) > 15.0 and ak_cable(t) - ak_road(t) > 2.0:
                m.beam("steel", (s * AK_LEG_X, ak_cable(t), t - tm), (s * (AK_HALF - 0.6), ak_road(t) + 1.2, t - tm), 0.25)
            t += 24.0


def ak_tower(m, tp, tm):
    z = tp - tm
    for s in (-1, 1):
        m.taper("paint_grey", 12.0, 8.0, -10.0, AK_TOWER_H, z - 7.0, z + 7.0, z - 5.0, z + 5.0, cx=s * AK_LEG_X)
        m.box("concrete", s * AK_LEG_X - 12.0, s * AK_LEG_X + 12.0, -10.0, 2.0, z - 11.0, z + 11.0)      # the caisson at the water
    for yb, h in ((ak_road(tp) - AK_DEPTH - 6.0, 5.0), (150.0, 5.0), (215.0, 5.0), (AK_TOWER_H - 6.0, 6.0)):
        m.box("paint_grey", -AK_LEG_X, AK_LEG_X, yb, yb + h, z - 3.0, z + 3.0)
    for ya, yb in ((ak_road(tp) + 4.0, 150.0), (155.0, 215.0)):     # the X bracing between the legs (stylised)
        m.beam("paint_grey", (-AK_LEG_X, ya, z), (AK_LEG_X, yb, z), 1.8)
        m.beam("paint_grey", (AK_LEG_X, ya, z), (-AK_LEG_X, yb, z), 1.8)
    for s in (-1, 1):
        beacon(AK_ID, m, s * AK_LEG_X, AK_TOWER_H - 1.0, z)


def ak_anchorage_span(ta):
    """The anchorage block centred on the cables' end ta, cut to the outline (the Awaji one's OSM length)."""
    return max(ta - AK_ANCH_HALF_LEN, 0.0), min(ta + AK_ANCH_HALF_LEN, AK_LEN)


def ak_anchorage(m, ta, tm):
    """An anchorage block (the Awaji one 63.9 m wide on OSM), the cables tied into it."""
    a, b = ak_anchorage_span(ta)
    top = ak_road(ta) + 6.0
    m.box("concrete", -AK_ANCH_HALF, AK_ANCH_HALF, -6.0, top - 1.0, a - tm, b - tm)
    m.box("concrete_dark", -AK_ANCH_HALF, AK_ANCH_HALF, top - 1.0, top, a - tm, b - tm)


def ak_lamps(m, t0, t1, tm, pid):
    t = 50.0
    while t < AK_LEN:
        if t0 <= t < t1:
            y = ak_road(t)
            for x in (-(AK_HALF - 0.8), AK_HALF - 0.8):
                m.box("steel", x - 0.1, x + 0.1, y + 1.2, y + 9.0, t - tm - 0.1, t - tm + 0.1)
                m.box("light_warm", x - 0.3, x + 0.3, y + 9.0, y + 9.4, t - tm - 0.3, t - tm + 0.3)
                lamp_light(pid, x, y + 9.2, t - tm)
        t += 100.0


def ak_tables(t0, t1, at):
    tm = (t0 + t1) / 2
    solids = []
    for tp in (AK_P0, AK_P1):
        if t0 <= tp <= t1:
            for s in (-1, 1):
                solids.append((s * AK_LEG_X, tp - tm, 6.0, 7.0, AK_TOWER_H))
    for ta in (AK_A0, AK_A1):
        if t0 <= ta <= t1:
            a, b = ak_anchorage_span(ta)
            solids.append((0.0, (a + b) / 2 - tm, AK_ANCH_HALF, (b - a) / 2, ak_road(ta) + 6.0))
    n = max(2, int(round((t1 - t0) / 100.0)))
    ts = [t0 + (t1 - t0) * k / n for k in range(n + 1)]
    out = ["[clearance]", f"solids = {rows([(at(x, z)[0], at(x, z)[1], hx, hz, top) for x, z, hx, hz, top in solids])}"]
    out.append(f"deck = {rows([(at(0.0, t - tm)[0], at(0.0, t - tm)[1], ak_road(t) - AK_DEPTH) for t in ts])}")
    out += [f"deck_half_width_m = {num(AK_HALF)}", "deck_x = 0.0", f"deck_depth_m = {num(AK_DEPTH + 2.0)}", "",
            "[deck-road]", 'network = "road"', 'preset = "core.motorway"', "lanes = [3, 3]", f"lane_width_m = {num(AK_LANE)}",
            "line = " + rows([(at(0.0, t - tm)[0], ak_road(t), at(0.0, t - tm)[1]) for t in ts]), ""]
    return "\n".join(out)


def ak_piece(t0, t1):
    tm = (t0 + t1) / 2

    def build(m, pid):
        ak_deck(m, t0, t1, tm)
        ak_cables(m, t0, t1, tm)
        for tp in (AK_P0, AK_P1):
            if t0 <= tp <= t1:
                ak_tower(m, tp, tm)
        for ta in (AK_A0, AK_A1):
            if t0 <= ta <= t1:
                ak_anchorage(m, ta, tm)
        ak_lamps(m, t0, t1, tm, pid)
    return build


def ak_register():
    cut0, cut1 = AK_P0 - 12.0, AK_P1 + 12.0
    pieces = [
        ("akashi-kaikyo-bridge-awaji", "Akashi Kaikyō Bridge, Awaji side span", 0.0, cut0),
        (AK_ID, "Akashi Kaikyō Bridge, main span", cut0, cut1),
        ("akashi-kaikyo-bridge-kobe", "Akashi Kaikyō Bridge, Kobe side span", cut1, AK_LEN),
    ]
    heading = round(bearing(AK_S, AK_N), 2)
    for pid, name, t0, t1 in pieces:
        main = pid == AK_ID
        span = f"{AK_P1 - AK_P0:,.0f}".replace(",", " ")
        what = (f"the main span of {span} m between its two towers, 282.8 m high"
                if main else f"a side span of {AK_SIDE:.0f} m from its {'Awaji' if t0 < 1.0 else 'Kobe'} anchorage to a tower")
        build = ak_piece(t0, t1)
        mid = move(AK_S[0], AK_S[1], *[v * (t0 + t1) / 2 / AK_LEN for v in offset(AK_S, AK_N)])

        def full(m, build=build, pid=pid):
            build(m, pid)
            finish(m, pid)

        lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
        sx, sz = SHIFTS[pid]
        EXTRA[pid] = ak_tables(t0, t1, lambda x, z, sx=sx, sz=sz: (-x - sx + 0.0, z - sz))
        PACK["assets"].append(dict(
            id=pid, name=name,
            description=(f"A stretch of the Akashi Kaikyō Bridge over the Akashi Strait between Kobe and Awaji Island, opened 1998, 3.9 km "
                         f"long (chainage {t0:.0f} to {t1:.0f} m from the Awaji end): {what}. A steel stiffening truss 35.5 m wide hangs "
                         "from two main cables and carries the Kobe-Awaji-Naruto Expressway, three lanes each way. Joins its neighbours end to end."),
            type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0, basement_levels=0, depth_m=10.0, footing=None,
            icon="landmark", centred=False, recentre=False, build=full, real_name="Akashi Kaikyō Bridge",
            location=dict(latitude=lat, longitude=lon, heading_deg=heading, osm="way/400448368"),
            broadcast=None, structure=dict(road_speed_kmh=80, datum="sea")))


ak_register()


# =============================================================================
# Himeji Castle, the main keep (1609)
# =============================================================================

HIMEJI_ID = "himeji-castle"
HIMEJI_H = 46.4
HIMEJI_LAT, HIMEJI_LON = 34.8393314, 134.69402     # the middle of the keep's outline (way 23707900)
HIMEJI_HEADING = 185.4
HIMEJI_BASE = 15.0                                  # the stone base (estimate)
# The tiers above the base: (wall bottom, wall top, half x, half z), each with its roof skirt over it.
HIMEJI_TIERS = [(15.0, 21.0, 13.1, 10.8), (23.0, 27.5, 11.4, 9.2), (29.5, 33.5, 9.6, 7.8), (35.5, 38.8, 7.6, 6.2), (40.6, 43.0, 6.0, 4.8)]


@landmark(
    HIMEJI_ID, "Himeji Castle",
    "The main keep of Himeji Castle, completed in 1609, the best preserved of Japan's castles and a World Heritage Site: a timber "
    "keep of six floors under five tiers of grey tiled roofs with white plastered walls, \"the white heron\", on a battered stone "
    "base, 46.4 m to the top of its roof on the castle hill. Open to visitors.",
    "Himeji Castle",
    dict(latitude=HIMEJI_LAT, longitude=HIMEJI_LON, heading_deg=HIMEJI_HEADING, osm="way/23707900"),
    storeys=6, jobs=40, basement_levels=0, depth_m=4.0)
def himeji_castle(m):
    """Symmetric about its axis (+Z is the front, to the south; X runs east to west, the outline's long side), no mirror.
    The stone base's foot is the outline, 30.2 by 25.6 m; the top of the roof is 46.4 m (OSM)."""
    hx, hz = 15.1, 12.8
    rect_frustum(m, "concrete", hx, hz, hx - 2.0, hz - 2.0, 0.0, HIMEJI_BASE)
    prev = None
    for k, (y0, y1, ax, az) in enumerate(HIMEJI_TIERS):
        m.box("whitewash", -ax, ax, y0 if k == 0 else prev, y1, -az, az)
        for side in ("front", "back", "left", "right"):
            m.windows("concrete_dark", side, ax, az, [y0 + (y1 - y0) * 0.45], 0.9, 1.2, 2.6, margin=1.5)
        nx, nz = (HIMEJI_TIERS[k + 1][2], HIMEJI_TIERS[k + 1][3]) if k + 1 < len(HIMEJI_TIERS) else (ax * 0.5, az * 0.15)
        top = HIMEJI_TIERS[k + 1][0] if k + 1 < len(HIMEJI_TIERS) else HIMEJI_H - 1.6
        over = 2.2 - 0.2 * k
        rect_frustum(m, "slate", ax + over, az + over, nx, nz, y1, top)
        m.box("trim_white", -(ax + over), ax + over, y1 - 0.3, y1, -(az + over), az + over)
        prev = top
        # The gables (chidori-hafu) on the roofs: a triangular gable on the front and back of the lower three, the sides of the second.
        if k < 3:
            w = ax * (0.55 if k == 0 else 0.45)
            for s in (-1, 1):
                z0, z1 = sorted((s * (az + over * 0.6), s * (az - 1.0)))
                m.gable_roof("slate", -w, w, z0, z1, y1 + 0.4, (top - y1) * 0.9, along="z")
        if k == 1:
            for s in (-1, 1):
                x0, x1 = sorted((s * (ax + over * 0.6), s * (ax - 1.0)))
                m.gable_roof("slate", x0, x1, -az * 0.5, az * 0.5, y1 + 0.4, (top - y1) * 0.9, along="x")
    # The ridge of the top roof and its two ornaments (shachihoko) to the 46.4 m.
    ridge = HIMEJI_H - 1.6
    m.box("slate", -6.0 * 0.5, 6.0 * 0.5, ridge, ridge + 0.6, -0.5, 0.5)
    for s in (-1, 1):
        m.box("aluminium", s * 3.0 - 0.4, s * 3.0 + 0.4, ridge + 0.6, HIMEJI_H, -0.3, 0.3)


EXTRA[HIMEJI_ID] = attraction(capacity=6000, open_h=9, close_h=17, ticket=6, stay=120)       # OSM's summer hours; 1000 JPY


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
        for key in ("antenna_height_m", "tv_range_km", "tv_erp_kw", "tv_channels", "radio_range_km", "radio_erp_kw",
                    "radio_stations", "mobile_range_km", "mobile_erp_kw", "mobile_operators"):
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
