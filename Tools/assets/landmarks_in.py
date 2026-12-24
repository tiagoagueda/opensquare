#!/usr/bin/env python3
"""Generates the base game's landmarks of India.

    python3 Tools/assets/landmarks_in.py [--list]

core.landmarks-in: unique landmarks that stand for real structures in India, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 190 to 194 and 196).
One pack for the country, one generator, built as landmarks_north_europe.py is; the models are original and stylised, true to the
scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (Wikidata through its query service and OpenStreetMap through its API, read on 8 December 2026;
everything "stylised" or "estimated" is in no source). Geometry (lengths, outlines, positions) is OpenStreetMap's and heights are
Wikidata's; where Wikidata has no height, OSM's is kept and said to be. Approaches are not built: they are to be made in the game by
snapping ordinary viaducts to the deck ends (#925).

- Taj Mahal, Agra (1653; Wikidata Q9141: 73 m high). OSM way 375257537 (historic=tomb) is the marble plinth with the bases of the four
  minarets: 105.0 by 105.2 m, its sides north-south and east-west; the centre of that rectangle is the origin. The Yamuna is behind it to
  the north and the gardens before it to the south (OSM), so the front faces south: heading 180. OSM's building parts give the rest: the
  plinth 5 m high (way 695684926, "floor"), the main building a chamfered square 56.4 m across, 30 m high (way 375377794), the drum
  32.6 m across to 41 m (way 383059880), the dome 29.8 m across from 41 to 60 m (way 383059882, roof:shape dome, roof:height 19), the
  finial on it to 68 m (way 383059866); four chhatris on the roof about 16.5 m from the axes (relations 5699257 to 5699260: a base 12.3 m
  across to 31 m, eight pillars to 35 m, a slab 10.8 m across to 35.5 m, a dome to 40 m); four minarets 6.4 m across on the plinth's
  corners, 47.6 m from the axes (relations 5585052 to 5586851: balconies at 13-14, 20-21 and 31-32 m, eight pillars from 32.3 to 36 m,
  a roof at 36.5 m and a dome from 36.6 to 41 m). OSM's finial stops at 68 m and Wikidata gives 73 m: the model's finial reaches 73 m.
  Stylised: the minarets are octagons that narrow a little (3.2 to 2.9 m radius), the onion domes are stacks of rings, the iwans are
  shallow recesses, the chamfer of the main building (7.3 m) is the OSM outline's; the small offsets of OSM's parts from the plinth's
  centre (1 to 3 m) are taken as drawing error and the model is four-fold symmetric. The mosque and the jawab either side
  (ways 376367510 and 376367511) are not part of this asset. Estimated: the attraction's hours, ticket, capacity and jobs.
- Howrah Bridge (Rabindra Setu), Kolkata (1943; Wikidata Q739641: 85 m high, and 655.7 m long, which is not used: the length is
  OSM's). OSM way 325369042 (man_made=bridge, bridge=cantilever) is the outline, 663 by 27.4 m, its long axis bearing 284.8 degrees; its centre is the origin and the road (way
  204283631, highway=primary, two-way, maxspeed 40, lanes not tagged) bears 284.87 degrees from the Kolkata bank to the Howrah bank,
  the heading, +Z towards Howrah. The Hooghly's water (OSM relation 18133767) crosses the axis 209 m east and 182 m west of the
  centre: the two towers are set at the river's edges, 391 m apart and symmetric about the centre (the real towers are not
  measured here). The model is 663 m from end to end, the OSM outline's length. Estimated: the road's level (9 m above the
  river, which is taken as sea level: datum = "sea"), the trusses 22 m apart, the top chord's profile (from the ends at 30 m up to the
  towers at 82 m, down to 42 m at the ends of the cantilever arms and a suspended span between them), the panels (about 16 m), the
  piers, the footways outside the trusses, four aviation lights on the towers and the street lamps; the road deck's lanes (OSM does not
  tag them): core.avenue with two lanes each way, an ESTIMATE to be checked. Symmetric about its axis.
- Gateway of India, Mumbai (1924; Wikidata Q864862: 26 m high). OSM way 28845634 (historic=monument) is 43.6 by 19.8 m, the long side
  bearing 52 degrees; the sea (the coastline, way 206817494) wraps the platform about 20 m out towards 142 degrees, so the arch faces
  142 degrees, the heading, and the centre of the outline is the origin. OSM's building parts: the central block 19.8 by 19.7 m, 22 m
  high (way 434893308), four corner turrets to 25 m with onion tops at 26 m (ways 434893309 to 434893336), parapets to 24.5 m between
  them, the two wings 12.6 by 13.8 m, 20 m high with parapets to 21.5 m (ways 434893338 to 434894536), a low dome 11 m across on each
  (ways 434893310 and 434893329). Stylised: the central arch's opening (8.5 m wide, 16.5 m high to its point: estimated, Wikidata's
  "width 15 m" is not taken as the opening), the wings' arches as recesses, the colour (OSM building:colour #d4ab88). Free and
  always open (an estimate).
- Chenab Bridge (arch), Reasi (2025; Wikidata Q4855911: 1 315 m long with its approach; rights: no designer recorded, recent). OSM way
  973116007 (bridge:structure=arch, ref B44) is the arch bridge, 493.0 m on a straight line bearing 304.57 degrees from its south-east
  end to its north-west end, the heading; its middle is the origin and the Chenab's water (OSM way 27780999) lies under it from 173 to
  318 m along it, about its middle. Its description tag: "359m from river bed to deck", the running surface's height above the model's
  base (the river bed: the default ground datum). The railway on it and on the viaducts either side (ways 973116006, ref B45, 649 m,
  and 1370424940, ref B43, 1 092 m) is one track, 1676 mm, 25 kV 50 Hz overhead (electrified=contact_line, voltage=25000,
  frequency=50, gauge=1676) along their whole length. Only the arch bridge is built: the approach viaducts B43 and B45 are left
  to be snapped to its ends in the game (#925). Wikidata's 1 315 m includes the north-western viaduct (B44 and B45 are 1 142 m in
  OSM); the model's 493 m is OSM's. Wikidata gives no height: the 359 m is OSM's. Estimated: the arch's span (453 m between springings 20 m in from the ends), the springings' level (105 m above the river bed),
  the ribs' depth (18 m at the springings, 10 m at the crown) and their spread (from 40 m apart at the springings to 14 m at the
  crown), the deck girder (13 m wide, 5.5 m deep), the spandrel columns every 37.75 m, the end piers, and the overhead line's masts
  every 50 m. The foundations under the springings and the end piers are drawn down to the river bed so that the model stands on
  its base; on a real map they are inside the gorge's slopes. Asymmetric (the masts stand on one side): drawn in real axes and
  mirrored for the game. RIGHTS: a recent bridge whose designer is not recorded; the model is two plain grey ribs, a girder and
  columns within the published overall dimensions, not a replica; the owner must do the rights check before release.
- Qutb Minar, Delhi (begun about 1199; Wikidata Q187635: 72.5 m high, 14 m wide). OSM way 369140381 (height 72.5, the same) is a
  circle 14.1 m across, its middle the origin. UNESCO's World Heritage listing (whc.unesco.org/en/list/233): 14.32 m across at the
  foot, 2.75 m at the top, alternating angular and rounded flutings; the foot is OSM's, the top UNESCO's. Five storeys: the first
  with twelve angular and twelve rounded flutes in turn, the second with rounded ones, the third with angular ones, the fourth and
  the fifth plain, marble with bands of sandstone. Estimated: the storeys' floors (29, 44.5, 57 and 64.5 m), the even taper from
  the foot to the top, the balconies' depth, the bands' places, the doorway's size. Stylised: the brackets as rings with dark
  niches, the inscriptions as plain bands, the colours. The doorway is drawn on the north (+Z, heading 0). The mosque and
  the ruins round it (OSM relation of the complex, way 818709474) are not drawn. Its capacity and jobs are estimates.
- India Gate, New Delhi (12 February 1931; Wikidata Q245347: 42 m high; architect Edwin Lutyens, died 1944). OSM way 361709652
  (historic=monument, material=sandstone) and its building parts: four piers 9.2 by 5.9 m leaving a passage 8.6 m wide through the
  middle and one 5.6 m wide across it (ways 1078065896 to 1078065899), the main block 27.3 by 17.6 m over them (way 1078065895,
  from 26 to 38 m), the cornice 29.9 by 19.3 m (way 1078065894, to 40 m) and the two steps on it, 23.3 by 15 m (way 1078065893,
  to 42 m) and 18.4 by 11.9 m (way 1078065892, to 45 m). OSM's parts stop at 45 m and Wikidata gives 42 m: the model keeps
  OSM's plan and scales its levels by 42/45. The long sides bear 2.2 degrees: the heading is 272.2, +Z west down Kartavya Path;
  the origin is the main block's middle. Estimated: the great arch as a half circle on the passage's width with its crown at
  OSM's 26 m (24.3 m scaled), the side arches' crown (15 m), the mouldings, the two steps at the foot, the bowl on the top. Stylised:
  INDIA, MCMXIV and MCMXIX in plain raised strokes, the suns of the cornice as discs, the colours; the names on the walls are
  not drawn, nor the canopy to the east and the fence (way 1282142852). Its capacity and jobs are estimates.
- Not built here: Bandra-Worli Sea Link, Pamban Bridge and the Lotus Temple (entries 195, 197 and 198), whose rights are open.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import Kit, coord, lerp_table, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "Tools/assets/landmarks_in.py"

PACK_ID = "core.landmarks-in"
PACK = dict(
    name="Landmarks of India",
    description="Unique landmarks of India at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of India, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Colours of this pack (stylised: OSM gives only material=sandstone for the India Gate).
lowpoly.MATERIALS.update({
    "in_sandstone_red": (0.68, 0.36, 0.25, 0.0, 0.9),     # the red sandstone of Delhi
    "in_sandstone_carved": (0.55, 0.28, 0.20, 0.0, 0.9),  # its carved bands and brackets, darker by their shadows
    "in_sandstone_buff": (0.84, 0.70, 0.52, 0.0, 0.9),    # pale sandstone
    "in_sandstone_trim": (0.76, 0.60, 0.43, 0.0, 0.9),    # mouldings of the same
    "in_marble": (0.92, 0.89, 0.83, 0.0, 0.7),
    "in_letters": (0.40, 0.28, 0.19, 0.0, 0.9),
    "in_shadow": (0.17, 0.12, 0.10, 0.0, 0.9),            # the dark of a doorway or a niche
})

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=0, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, structure=structure))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def attraction(capacity, open_h, close_h, ticket, stay, outdoor, days="daily"):
    return "\n".join([
        "[attraction]", 'kind = "landmark"', 'points = "auto"', f"capacity = {capacity}", f"open = {open_h}",
        f"close = {close_h}", f'days = "{days}"', f"ticket = {ticket}", f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}", "",
    ])


def sight(capacity, stay):
    """The [attraction] of a sight in the open whose hours and ticket no source gives: free, always open."""
    return "\n".join([
        "[attraction]", 'kind = "landmark"', 'points = "auto"', f"capacity = {capacity}", f"stay = {stay}", "outdoor = true", ""])


# ---- places on the globe ------------------------------------------------------------------------------------------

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

def game_xz(light_id, x, z):
    """A point drawn in real axes (x, z) in the finished model's axes: mirrored and shifted."""
    sx, sz = SHIFTS[light_id]
    return (-x - sx + 0.0, z - sz)


# ---- shapes -------------------------------------------------------------------------------------------------------

def chamfered(half, cut):
    """The corners of a square 2*half across with its corners cut cut metres along each side, in order."""
    h, c = half, half - cut
    return [(-c, -h), (c, -h), (h, -c), (h, c), (c, h), (-c, h), (-h, c), (-h, -c)]


def lathe(m, mat, cx, cz, profile, seg=16):
    """A round shape from a [(y, r), ...] profile, bottom to top: a stack of frustums."""
    for (y0, r0), (y1, r1) in zip(profile, profile[1:]):
        m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)


def onion(base_y, top_y, r):
    """The profile of an onion dome r wide at its widest, from base_y to its point at top_y."""
    h = top_y - base_y
    return [(base_y, r * 0.86), (base_y + h * 0.12, r * 0.98), (base_y + h * 0.28, r), (base_y + h * 0.48, r * 0.93),
            (base_y + h * 0.64, r * 0.76), (base_y + h * 0.78, r * 0.52), (base_y + h * 0.9, r * 0.26), (top_y, 0.0)]


def wedge_x(m, mat, pts_xy, z0, z1):
    """A convex polygon in the x-y plane (x, y corners in order) from z0 to z1."""
    n = len(pts_xy)
    p = [(x, y, z0) for x, y in pts_xy] + [(x, y, z1) for x, y in pts_xy]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# =============================================================================
# Taj Mahal, Agra
# =============================================================================

TAJ_ID = "taj-mahal"
TAJ_LAT, TAJ_LON = 27.175009, 78.0420899      # the middle of the OSM outline (way 375257537)
TAJ_HEADING = 180.0                          # the front faces the gardens to the south
TAJ_PLINTH_HALF = 48.5                       # the plinth's sides; the minarets' bases reach 52.5 (the outline's 105 m)
TAJ_PLINTH_H = 5.0
TAJ_BODY_HALF = 28.2                         # the main building, 56.4 m across
TAJ_BODY_CUT = 7.3                           # its chamfers, from the OSM outline
TAJ_BODY_H = 30.0
TAJ_DRUM_R, TAJ_DRUM_H = 16.3, 41.0
TAJ_DOME_R, TAJ_DOME_TOP = 14.9, 60.0
TAJ_H = 73.0                                 # Wikidata
TAJ_MINARET = 47.6                           # the minarets' axes from the centre lines
TAJ_CHHATRI = 16.5


def taj_minaret(m, cx, cz):
    m.frustum("trim_white", cx, cz, 5.3, 5.3, 0.0, TAJ_PLINTH_H, seg=8)      # its base on the plinth's corner, to the outline's 52.5 m
    m.frustum("trim_white", cx, cz, 3.2, 2.9, TAJ_PLINTH_H, 32.0, seg=8)
    for y0, y1, r in ((13.0, 14.0, 3.65), (20.0, 21.0, 3.5), (31.0, 32.0, 3.35)):
        m.frustum("paint_white", cx, cz, r, r, y0, y1, seg=8)
    m.frustum("paint_white", cx, cz, 2.85, 2.85, 32.0, 32.3, seg=8)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.cbox("trim_white", cx + 2.4 * math.cos(a), cz + 2.4 * math.sin(a), 0.5, 0.5, 32.3, 36.0)
    m.frustum("paint_white", cx, cz, 3.0, 3.0, 36.0, 36.5, seg=8)
    lathe(m, "trim_white", cx, cz, onion(36.6, 41.0, 2.8), seg=8)


def taj_chhatri(m, cx, cz):
    m.cbox("trim_white", cx, cz, 12.3, 12.3, TAJ_BODY_H, 31.0)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.cbox("trim_white", cx + 4.6 * math.cos(a), cz + 4.6 * math.sin(a), 1.0, 1.0, 31.0, 35.0)
    m.frustum("paint_white", cx, cz, 5.6, 5.6, 35.0, 35.5, seg=8)
    lathe(m, "trim_white", cx, cz, onion(35.5, 40.0, 5.0), seg=10)


def taj_mahal_real(m):
    h = TAJ_PLINTH_HALF
    m.box("trim_white", -h, h, 0.0, TAJ_PLINTH_H, -h, h)
    m.box("paint_white", -h - 0.3, h + 0.3, TAJ_PLINTH_H - 0.4, TAJ_PLINTH_H, -h - 0.3, h + 0.3)     # its coping
    # the main building: a chamfered square, a great iwan on each side and a smaller one on each chamfer
    poly_prism(m, "trim_white", chamfered(TAJ_BODY_HALF, TAJ_BODY_CUT), TAJ_PLINTH_H, TAJ_BODY_H)
    poly_prism(m, "paint_white", chamfered(TAJ_BODY_HALF + 0.2, TAJ_BODY_CUT), TAJ_BODY_H - 1.0, TAJ_BODY_H)
    b = TAJ_BODY_HALF
    for rot in range(4):
        a = math.radians(90 * rot)
        c, s = math.cos(a), math.sin(a)

        def rx(u, v):
            return (u * c + v * s, -u * s + v * c)
        # the great iwan: a recess panel 17 m wide up to 26 m, its pointed head
        x0, z0 = rx(-8.5, b + 0.05)
        x1, z1 = rx(8.5, b + 0.15)
        m.box("render_grey", min(x0, x1), max(x0, x1), TAJ_PLINTH_H + 0.5, 22.0, min(z0, z1), max(z0, z1))
        head = []
        for v in (b + 0.05, b + 0.15):
            for u, y in ((-8.5, 22.0), (8.5, 22.0), (0.0, 26.0)):
                x, z = rx(u, v)
                head.append((x, y, z))
        m.solid("render_grey", head, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        # the two storeys of small iwans either side of the great one
        for u in (-15.5, 15.5):
            for y0, y1 in ((TAJ_PLINTH_H + 1.0, 15.5), (17.0, 27.0)):
                xa, za = rx(u - 3.0, b + 0.05)
                xb, zb = rx(u + 3.0, b + 0.15)
                m.box("render_grey", min(xa, xb), max(xa, xb), y0, y1, min(za, zb), max(za, zb))
    # the drum, the onion dome and the finial (to Wikidata's 73 m)
    m.frustum("trim_white", 0.0, 0.0, TAJ_DRUM_R, TAJ_DRUM_R, TAJ_BODY_H, TAJ_DRUM_H, seg=16)
    m.frustum("paint_white", 0.0, 0.0, TAJ_DRUM_R + 0.3, TAJ_DRUM_R + 0.3, TAJ_DRUM_H - 0.8, TAJ_DRUM_H, seg=16)
    lathe(m, "trim_white", 0.0, 0.0, [(TAJ_DRUM_H, 13.0), (43.0, 14.6), (46.0, TAJ_DOME_R), (50.0, 14.2), (53.0, 12.0),
                                     (56.0, 8.5), (58.5, 4.5), (TAJ_DOME_TOP, 1.8)], seg=16)
    lathe(m, "brick_yellow", 0.0, 0.0, [(TAJ_DOME_TOP, 1.8), (61.5, 1.2), (62.5, 1.0), (63.5, 0.7), (64.0, 0.9),
                                       (65.5, 0.4), (66.0, 0.6), (67.5, 0.25), (TAJ_H, 0.05)], seg=8)
    for sx in (-1, 1):
        for sz in (-1, 1):
            taj_chhatri(m, sx * TAJ_CHHATRI, sz * TAJ_CHHATRI)
            taj_minaret(m, sx * TAJ_MINARET, sz * TAJ_MINARET)


def taj_build(m):
    taj_mahal_real(m)
    finish(m, TAJ_ID)


TAJ_LAT2, TAJ_LON2 = origin_at(taj_build, TAJ_ID, TAJ_LAT, TAJ_LON, TAJ_HEADING)


@landmark(
    TAJ_ID, "Taj Mahal",
    "The white marble mausoleum on the Yamuna at Agra, finished in 1653: a chamfered square building with a great arched iwan on "
    "each side, a double dome 73 m to the top of its finial, four domed kiosks on its roof and a minaret on each corner of its "
    "plinth, 105 m across. A World Heritage Site and one of the most visited buildings in India.",
    "Taj Mahal",
    dict(latitude=TAJ_LAT2, longitude=TAJ_LON2, heading_deg=TAJ_HEADING, osm="way/375257537"),
    storeys=2, jobs=150)
def taj_mahal(m):
    taj_build(m)


# Open to visitors; the hours, the ticket, the capacity and the stay are estimates.
EXTRA[TAJ_ID] = attraction(capacity=6000, open_h=6, close_h=18, ticket=12, stay=120, outdoor=True)


# =============================================================================
# Howrah Bridge (Rabindra Setu), Kolkata
# =============================================================================

HOWRAH_ID = "howrah-bridge"
HW_LAT, HW_LON = 22.5851031, 88.3468033       # the middle of the OSM outline (way 325369042)
HW_HEADING = 284.87                          # the road (way 204283631), Kolkata to Howrah
HW_LEN = 663.0                               # the OSM outline's length (Wikidata: 655.7)
HW_Z0, HW_Z1 = -HW_LEN / 2, HW_LEN / 2
HW_TOWER = 195.6                             # the towers at the river's edges in OSM (391 m apart), set symmetric
HW_H = 85.0                                  # Wikidata: the towers' tops above the river
HW_DECK = 9.0                                # the road's level above the river (estimate)
HW_TRUSS = 11.0                              # the trusses' planes, each side of the axis (estimate)
HW_HALF = 13.7                               # half the outline's 27.4 m
HW_CHORD_B = HW_DECK - 1.2                   # the bottom chord, at the deck
HW_TOP = [(0.0, 46.0), (60.0, 42.0), (HW_TOWER, 82.0), (HW_LEN / 2, 30.0)]   # the top chord's profile, |z| (estimate)


def hw_top(z):
    return lerp_table(HW_TOP, abs(z))


def hw_truss(m, x):
    """One side's truss: the chords, verticals and diagonals in panels, the tower legs."""
    stations = sorted({round(HW_Z0 + k * (HW_LEN / 40), 4) for k in range(41)} | {-HW_TOWER, HW_TOWER, -60.0, 60.0, 0.0})
    for za, zb in zip(stations, stations[1:]):
        m.beam("paint_silver", (x, HW_CHORD_B, za), (x, HW_CHORD_B, zb), 1.4)
        m.beam("paint_silver", (x, hw_top(za), za), (x, hw_top(zb), zb), 1.4)
        # a diagonal across each panel, leaning towards the nearer tower (to the middle in the suspended span)
        if abs(za + zb) / 2 < 60.0:
            down = (za, zb) if (za + zb) < 0 else (zb, za)
        else:
            near = HW_TOWER if (za + zb) > 0 else -HW_TOWER
            down = (za, zb) if abs(za - near) > abs(zb - near) else (zb, za)
        m.beam("paint_silver", (x, HW_CHORD_B, down[0]), (x, hw_top(down[1]), down[1]), 0.8)
    for z in stations:
        if abs(abs(z) - HW_TOWER) > 0.1:
            m.beam("paint_silver", (x, HW_CHORD_B, z), (x, hw_top(z), z), 0.7)
    for zt in (-HW_TOWER, HW_TOWER):
        m.box("paint_silver", x - 1.6, x + 1.6, 0.0, HW_H, zt - 2.6, zt + 2.6)                      # the tower's leg


def howrah_real(m):
    for x in (-HW_TRUSS, HW_TRUSS):
        hw_truss(m, x)
    # the roadway between the trusses and a footway outside each
    m.box("asphalt", -HW_TRUSS + 0.8, HW_TRUSS - 0.8, HW_DECK - 0.6, HW_DECK, HW_Z0, HW_Z1)
    m.box("paint_grey", -HW_TRUSS - 0.7, HW_TRUSS + 0.7, HW_DECK - 1.6, HW_DECK - 0.6, HW_Z0, HW_Z1)
    for s in (-1, 1):
        x0, x1 = sorted((s * (HW_TRUSS + 0.8), s * HW_HALF))
        m.box("paving", x0, x1, HW_DECK - 0.4, HW_DECK + 0.15, HW_Z0, HW_Z1)
        x0, x1 = sorted((s * (HW_HALF - 0.2), s * HW_HALF))
        m.box("paint_silver", x0, x1, HW_DECK + 0.15, HW_DECK + 1.2, HW_Z0, HW_Z1)                 # the railing
    # the portals and the top bracing between the trusses
    for zt in (-HW_TOWER, HW_TOWER):
        for y in (60.0, 72.0, HW_H - 2.0):
            m.box("paint_silver", -HW_TRUSS, HW_TRUSS, y, y + 2.0, zt - 1.5, zt + 1.5)
        for s in (-1, 1):
            m.beam("paint_silver", (s * HW_TRUSS, 60.0, zt), (-s * HW_TRUSS, 72.0, zt), 1.0)
        m.box("concrete", -HW_HALF, HW_HALF, -3.0, 0.5, zt - 7.0, zt + 7.0)                          # the pier in the river
        for s in (-1, 1):
            beacon(HOWRAH_ID, m, s * HW_TRUSS, HW_H - 1.0, zt)
    for k in range(-9, 10):
        z = k * 32.0
        if abs(abs(z) - HW_TOWER) > 6.0:
            m.beam("paint_silver", (-HW_TRUSS, hw_top(z), z), (HW_TRUSS, hw_top(z), z), 0.6)
    for z in (HW_Z0 + 4.0, HW_Z1 - 4.0):                                                         # the anchor piers on the banks
        m.box("concrete", -HW_HALF, HW_HALF, -1.0, HW_CHORD_B, z - 4.0, z + 4.0)
    # street lamps on the trusses' inner sides
    for k in range(16):
        z = HW_Z0 + 20.0 + k * (HW_LEN - 40.0) / 15
        for s in (-1, 1):
            x = s * (HW_TRUSS - 1.2)
            m.box("steel", x - 0.1, x + 0.1, HW_DECK, HW_DECK + 7.0, z - 0.1, z + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, HW_DECK + 7.0, HW_DECK + 7.4, z - 0.3, z + 0.3)
            lamp_light(HOWRAH_ID, x, HW_DECK + 7.2, z)


def howrah_build(m):
    howrah_real(m)
    finish(m, HOWRAH_ID)


HW_LAT2, HW_LON2 = origin_at(howrah_build, HOWRAH_ID, HW_LAT, HW_LON, HW_HEADING)


@landmark(
    HOWRAH_ID, "Howrah Bridge",
    "The steel cantilever bridge over the Hooghly between Kolkata and Howrah, opened in 1943 and renamed Rabindra Setu in 1965: "
    "about 660 m long, its two towers 85 m high, the road carried between two riveted trusses with a footway outside each. One of the "
    "busiest bridges in the world, for road traffic and people on foot.",
    "Howrah Bridge",
    dict(latitude=HW_LAT2, longitude=HW_LON2, heading_deg=HW_HEADING, osm="way/325369042"),
    structure=dict(road_speed_kmh=40, datum="sea"))
def howrah_bridge(m):
    howrah_build(m)


def howrah_tables():
    at = lambda x, z: game_xz(HOWRAH_ID, x, z)
    solids = []
    for zt in (-HW_TOWER, HW_TOWER):
        gx, gz = at(0.0, zt)
        solids.append((gx, gz, HW_HALF, 7.0, HW_H))
    for z in (HW_Z0 + 4.0, HW_Z1 - 4.0):
        gx, gz = at(0.0, z)
        solids.append((gx, gz, HW_HALF, 4.0, HW_CHORD_B))
    under = HW_DECK - 1.6
    deck = [(at(0.0, z)[1], under) for z in (HW_Z0, HW_Z1)]
    road = [(at(0.0, z)[0], HW_DECK, at(0.0, z)[1]) for z in (HW_Z0, HW_Z1)]
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(HW_HALF)}",
        f"deck_x = {num(at(0.0, 0.0)[0])}",
        f"deck_depth_m = {num(46.0 - under)}",
        "",
        # The road: two-way, lanes not tagged in OSM; two each way is an estimate.
        "[deck-road]",
        'network = "road"',
        'preset = "core.avenue"',
        "lanes = [2, 2]",
        f"line = {rows(road)}",
        "",
        # A sight people walk across: free and always open (an estimate).
        attraction(capacity=2000, open_h=0, close_h=24, ticket=0, stay=20, outdoor=True),
    ])


EXTRA[HOWRAH_ID] = howrah_tables()


# =============================================================================
# Gateway of India, Mumbai
# =============================================================================

GATEWAY_ID = "gateway-of-india"
GW_LAT, GW_LON = 18.9219628, 72.8345609       # the middle of the OSM outline (way 28845634)
GW_HEADING = 142.0                           # the arch faces the sea
GW_BLOCK_X, GW_BLOCK_Z = 9.85, 9.9           # the central block, 19.7 by 19.8 m
GW_WING_X, GW_WING_Z = 21.8, 6.9             # the wings reach 21.8 m from the axis, 13.8 m deep
GW_BLOCK_H, GW_WING_H = 22.0, 20.0
GW_ARCH_HALF, GW_ARCH_SPRING, GW_ARCH_TOP = 4.25, 12.0, 16.5


def gateway_real(m):
    mat = "render_ochre"
    # the central block: two piers either side of the arch, the arch's pointed head, the attic over it
    for s in (-1, 1):
        x0, x1 = sorted((s * GW_ARCH_HALF, s * GW_BLOCK_X))
        m.box(mat, x0, x1, 0.0, GW_BLOCK_H, -GW_BLOCK_Z, GW_BLOCK_Z)
        wedge_x(m, mat, [(s * GW_ARCH_HALF, GW_ARCH_SPRING), (0.0, GW_ARCH_TOP), (s * GW_ARCH_HALF, GW_ARCH_TOP)], -GW_BLOCK_Z, GW_BLOCK_Z)
    m.box(mat, -GW_ARCH_HALF, GW_ARCH_HALF, GW_ARCH_TOP, GW_BLOCK_H, -GW_BLOCK_Z, GW_BLOCK_Z)
    m.box("paint_white", -GW_ARCH_HALF - 0.2, GW_ARCH_HALF + 0.2, GW_ARCH_TOP + 0.5, GW_ARCH_TOP + 1.0, -GW_BLOCK_Z - 0.1, GW_BLOCK_Z + 0.1)
    # the parapets between the corner turrets, the turrets and their onion tops (to 26 m)
    for s in (-1, 1):
        m.box(mat, -7.0, 7.0, GW_BLOCK_H, 24.5, s * 7.8 - 0.3, s * 7.8 + 0.3)
        m.box(mat, s * 7.7 - 0.3, s * 7.7 + 0.3, GW_BLOCK_H, 24.5, -7.0, 7.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            cx, cz = sx * 7.5, sz * 7.8
            m.cbox(mat, cx, cz, 2.5, 2.5, GW_BLOCK_H, 25.0)
            m.cbox(mat, cx, cz, 2.0, 2.0, 25.0, 25.2)
            m.cbox(mat, cx, cz, 1.4, 1.4, 25.2, 25.4)
            lathe(m, mat, cx, cz, onion(25.4, 26.0, 0.4), seg=6)
    # the wings, their parapets, their low domes and the recessed arches front and back
    for s in (-1, 1):
        x0, x1 = sorted((s * GW_BLOCK_X, s * (GW_WING_X - 0.1)))
        m.box(mat, x0, x1, 0.0, GW_WING_H, -GW_WING_Z, GW_WING_Z)
        x0, x1 = sorted((s * GW_BLOCK_X, s * GW_WING_X))
        m.box(mat, x0, x1, GW_WING_H, 21.5, -GW_WING_Z, -GW_WING_Z + 0.5)
        m.box(mat, x0, x1, GW_WING_H, 21.5, GW_WING_Z - 0.5, GW_WING_Z)
        xe0, xe1 = sorted((s * (GW_WING_X - 0.5), s * GW_WING_X))
        m.box(mat, xe0, xe1, GW_WING_H, 21.5, -GW_WING_Z, GW_WING_Z)
        cx = s * 15.6
        m.ellipsoid(mat, cx, GW_WING_H, 0.0, 5.5, 2.5, 5.5, seg=12, rings=6)
        for zf in (-1, 1):
            z0, z1 = sorted((zf * GW_WING_Z, zf * (GW_WING_Z + 0.1)))
            m.box("window", cx - 3.2, cx + 3.2, 1.0, 13.5, z0, z1)
        xa, xb = sorted((s * (GW_WING_X - 0.1), s * GW_WING_X))
        m.box("window", xa, xb, 1.0, 12.0, -GW_WING_Z + 1.5, GW_WING_Z - 1.5)        # the arch at the wing's end


def gateway_build(m):
    gateway_real(m)
    finish(m, GATEWAY_ID)


GW_LAT2, GW_LON2 = origin_at(gateway_build, GATEWAY_ID, GW_LAT, GW_LON, GW_HEADING)


@landmark(
    GATEWAY_ID, "Gateway of India",
    "The basalt triumphal arch on the waterfront at Apollo Bunder in Mumbai, finished in 1924: a central arch 26 m high under four "
    "corner turrets, between two lower wings with domed halls. It looks out over the harbour, and ferries leave from the steps "
    "beside it.",
    "Gateway of India",
    dict(latitude=GW_LAT2, longitude=GW_LON2, heading_deg=GW_HEADING, osm="way/28845634"))
def gateway_of_india(m):
    gateway_build(m)


# Free and always open: an estimate.
EXTRA[GATEWAY_ID] = attraction(capacity=3000, open_h=0, close_h=24, ticket=0, stay=30, outdoor=True)


# =============================================================================
# Chenab Bridge (rights: model stylised from published overall dimensions only)
# =============================================================================

CHENAB_ID = "chenab-bridge"
CH_SE, CH_NW = (33.1497188, 74.8848521), (33.1522345, 74.8804914)   # the ends of OSM way 973116007 (B44)
CH_LEN = distance(CH_SE, CH_NW)                                     # 493.0 m
CH_HEADING = round(bearing(CH_SE, CH_NW), 2)                       # 304.57: south-east to north-west
CH_LAT, CH_LON = (CH_SE[0] + CH_NW[0]) / 2, (CH_SE[1] + CH_NW[1]) / 2
CH_RAIL = 359.0                       # OSM: "359m from river bed to deck"
CH_GIRDER_TOP = CH_RAIL - 0.7
CH_GIRDER_BOT = CH_GIRDER_TOP - 5.5   # the deck girder (estimate)
CH_HALF = 6.5                         # 13 m wide (estimate)
CH_SPRING_Z = CH_LEN / 2 - 20.0       # the springings, 20 m in from the ends (estimate)
CH_SPRING_Y = 105.0                   # their level above the river bed (estimate)
CH_CROWN_TOP = CH_GIRDER_BOT - 0.8
CH_CROWN_DEPTH, CH_SPRING_DEPTH = 10.0, 18.0
CH_PIER_Z = CH_LEN / 2 - 7.0          # the end piers


def ch_f(z):
    """0 at the springings, 1 at the crown."""
    return max(0.0, 1.0 - (z / CH_SPRING_Z) ** 2)


def ch_top(z):
    return CH_SPRING_Y + CH_SPRING_DEPTH + (CH_CROWN_TOP - CH_SPRING_Y - CH_SPRING_DEPTH) * ch_f(z)


def ch_bot(z):
    return CH_SPRING_Y + (CH_CROWN_TOP - CH_CROWN_DEPTH - CH_SPRING_Y) * ch_f(z)


def ch_rib_x(z):
    """The ribs' distance from the axis: 7 m at the crown, 20 m at the springings."""
    return 7.0 + 13.0 * (z / CH_SPRING_Z) ** 2


def chenab_real(m):
    n = 24
    zs = [-CH_SPRING_Z + 2 * CH_SPRING_Z * k / n for k in range(n + 1)]
    for s in (-1, 1):
        for k, (za, zb) in enumerate(zip(zs, zs[1:])):
            xa, xb = s * ch_rib_x(za), s * ch_rib_x(zb)
            m.beam("paint_grey", (xa, ch_top(za), za), (xb, ch_top(zb), zb), 2.2)
            m.beam("paint_grey", (xa, ch_bot(za), za), (xb, ch_bot(zb), zb), 2.2)
            if k % 2 == 0:
                m.beam("paint_grey", (xa, ch_bot(za), za), (xb, ch_top(zb), zb), 1.2)
            else:
                m.beam("paint_grey", (xa, ch_top(za), za), (xb, ch_bot(zb), zb), 1.2)
        for z in zs:
            x = s * ch_rib_x(z)
            m.beam("paint_grey", (x, ch_bot(z), z), (x, ch_top(z), z), 1.0)
    for k, z in enumerate(zs):                    # the bracing between the ribs
        if k % 2 == 0:
            x = ch_rib_x(z)
            m.beam("paint_grey", (-x, ch_top(z), z), (x, ch_top(z), z), 1.2)
            m.beam("paint_grey", (-x, ch_bot(z), z), (x, ch_top(z), z), 0.8)
    # the foundations under the springings, drawn down to the river bed
    for s in (-1, 1):
        z = s * CH_SPRING_Z
        m.box("concrete", -24.0, 24.0, 0.0, CH_SPRING_Y, z - 8.0, z + 8.0)
    # the spandrel columns from the ribs to the girder, every 37.75 m
    for k in range(-6, 7):
        z = k * CH_SPRING_Z / 6
        if CH_GIRDER_BOT - ch_top(z) < 4.0:
            continue
        x = ch_rib_x(z)
        m.box("paint_grey", -x, x, ch_top(z) - 1.0, ch_top(z) + 0.6, z - 1.0, z + 1.0)      # the crossbeam it stands on
        for s in (-1, 1):
            x = s * 5.0
            m.box("paint_grey", x - 1.25, x + 1.25, ch_top(z) - 1.0, CH_GIRDER_BOT, z - 1.25, z + 1.25)
        m.box("paint_grey", -5.0, 5.0, CH_GIRDER_BOT - 2.0, CH_GIRDER_BOT, z - 0.8, z + 0.8)
    # the end piers, from the river bed to the girder
    for s in (-1, 1):
        z = s * CH_PIER_Z
        m.taper("concrete", 12.0, 8.0, 0.0, CH_GIRDER_BOT, z - 5.0, z + 5.0, z - 3.0, z + 3.0)
    # the girder, the track bed and the parapets
    z0, z1 = -CH_LEN / 2, CH_LEN / 2
    m.box("paint_grey", -CH_HALF + 0.5, CH_HALF - 0.5, CH_GIRDER_BOT, CH_GIRDER_TOP - 0.6, z0, z1)
    m.box("concrete_light", -CH_HALF, CH_HALF, CH_GIRDER_TOP - 0.6, CH_GIRDER_TOP, z0, z1)
    m.box("gravel", -2.6, 2.6, CH_GIRDER_TOP, CH_GIRDER_TOP + 0.5, z0, z1)
    sleepers_z(m, 0.0, CH_RAIL - 0.18, z0, z1)                               # the track: sleepers and 1676 mm rails (#988)
    for r in (-0.878, 0.878):
        m.box("steel", r - 0.04, r + 0.04, CH_RAIL - 0.18, CH_RAIL, z0, z1)
    for s in (-1, 1):
        x0, x1 = sorted((s * (CH_HALF - 0.3), s * CH_HALF))
        m.box("paint_grey", x0, x1, CH_GIRDER_TOP, CH_GIRDER_TOP + 1.2, z0, z1)
    # the overhead line's masts on the right-hand side, every 50 m, and the contact wire
    for k in range(10):
        z = z0 + 21.5 + k * 50.0
        m.box("steel", 4.8, 5.3, CH_GIRDER_TOP, CH_RAIL + 7.5, z - 0.25, z + 0.25)
        m.box("steel", 0.0, 5.3, CH_RAIL + 6.6, CH_RAIL + 6.9, z - 0.1, z + 0.1)
    m.box("iron", -0.05, 0.05, CH_RAIL + 5.4, CH_RAIL + 5.5, z0, z1)


def chenab_build(m):
    chenab_real(m)
    finish(m, CHENAB_ID)


CH_LAT2, CH_LON2 = origin_at(chenab_build, CHENAB_ID, CH_LAT, CH_LON, CH_HEADING)


@landmark(
    CHENAB_ID, "Chenab Bridge",
    "The steel arch that carries the Katra to Banihal railway over the Chenab gorge near Reasi, opened in 2025: the track runs "
    "359 m above the river bed, the highest railway arch in the world, on a girder held by columns standing on the two ribs of "
    "the arch. One track of 1676 mm gauge, electrified at 25 kV. The model is a stylised mass from the published overall "
    "dimensions, not a replica.",
    "Chenab Bridge",
    dict(latitude=CH_LAT2, longitude=CH_LON2, heading_deg=CH_HEADING, osm="way/973116007"))
def chenab_bridge(m):
    chenab_build(m)


def chenab_tables():
    at = lambda x, z: game_xz(CHENAB_ID, x, z)
    solids = []
    for s in (-1, 1):
        gx, gz = at(0.0, s * CH_PIER_Z)
        solids.append((gx, gz, 6.0, 5.0, CH_GIRDER_BOT))
        gx, gz = at(0.0, s * CH_SPRING_Z)
        solids.append((gx, gz, 24.0, 8.0, CH_SPRING_Y + CH_SPRING_DEPTH))
    for k in range(12):                           # the arch, in twelve boxes
        za = -CH_SPRING_Z + 2 * CH_SPRING_Z * k / 12
        zb = za + 2 * CH_SPRING_Z / 12
        zm = (za + zb) / 2
        gx, gz = at(0.0, zm)
        solids.append((gx, gz, max(ch_rib_x(za), ch_rib_x(zb)) + 1.5, (zb - za) / 2, max(ch_top(za), ch_top(zb))))
    deck = [(at(0.0, z)[1], CH_GIRDER_BOT) for z in (-CH_LEN / 2, CH_LEN / 2)]
    rail = [(at(0.0, z)[0], CH_RAIL, at(0.0, z)[1]) for z in (-CH_LEN / 2, CH_LEN / 2)]
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(CH_HALF)}",
        f"deck_x = {num(at(0.0, 0.0)[0])}",
        f"deck_depth_m = {num(CH_RAIL + 7.5 - CH_GIRDER_BOT)}",
        "",
        # OSM, along B43, B44 and B45: one track, 1676 mm, 25 kV 50 Hz overhead.
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "overhead"',
        'power = "25kV 50Hz"',
        "gauge_mm = 1676",
        f"line = {rows(rail)}",
        "",
    ])


EXTRA[CHENAB_ID] = chenab_tables()


# =============================================================================
# Qutb Minar, Delhi
# =============================================================================

QUTB_ID = "qutb-minar"
QM_LAT, QM_LON = 28.5244171, 77.1854504      # the middle of the OSM outline (way 369140381), a circle
QM_H = 72.5                                  # Wikidata and OSM
QM_R0, QM_R1 = 6.95, 1.375                   # OSM: 14.1 m across at the foot (with the kerb); UNESCO: 2.75 m at the top
QM_STOREYS = [0.0, 29.0, 44.5, 57.0, 64.5, QM_H]    # the storeys' floors (estimate)


def qm_r(y):
    return QM_R0 + (QM_R1 - QM_R0) * y / QM_H


def flutes(kind, n=24):
    """The plan of a fluted shaft: (angle, share of the radius) round the circle. kind "wedge" (angular flutes), "round"
    (rounded ones), "both" (one of each in turn) or "plain" (a circle)."""
    out = []
    for k in range(n):
        a, step = 2 * math.pi * k / n, 2 * math.pi / n
        if kind == "plain":
            out.append((a, 1.0))
        elif kind == "wedge" or (kind == "both" and k % 2 == 0):
            out += [(a, 0.89), (a + step * 0.5, 1.0)]
        else:
            out += [(a, 0.89), (a + step * 0.2, 0.965), (a + step * 0.5, 1.0), (a + step * 0.8, 0.965)]
    return out


def fluted(m, plan, profile):
    """A shaft of that plan about the origin through a [(y, r, material up to the next row), ...] profile, each face turned
    out by the profile's own slope; its foot and its top are left open for what covers them."""
    n = len(plan)
    for (y0, r0, mat), (y1, r1, _) in zip(profile, profile[1:]):
        slope = math.hypot(y1 - y0, r1 - r0)
        if slope < 1e-9:
            continue
        out, up = (y1 - y0) / slope, (r0 - r1) / slope
        for i in range(n):
            (a, fa), (b, fb) = plan[i], plan[(i + 1) % n]
            mid = a + (((b - a) % (2 * math.pi)) / 2)
            pts = [(r * f * math.cos(t), y, r * f * math.sin(t)) for y, r, f, t in
                   ((y0, r0, fa, a), (y0, r0, fb, b), (y1, r1, fb, b), (y1, r1, fa, a))]
            c = [math.fsum(p[j] for p in pts) / 4 for j in range(3)]
            m.face(mat, pts, (c[0] - out * math.cos(mid), c[1] - up, c[2] - out * math.sin(mid)))


def qm_storey(m, plan, y0, y1, mat, bands):
    """One storey's shaft with its bands [(from, to, material), ...], each standing 12 cm proud of it."""
    prof = [(y0, qm_r(y0), mat)]
    for b0, b1, bmat in bands:
        prof += [(b0, qm_r(b0), bmat), (b0, qm_r(b0) + 0.12, bmat), (b1, qm_r(b1) + 0.12, bmat), (b1, qm_r(b1), mat)]
    prof.append((y1, qm_r(y1), mat))
    fluted(m, plan, prof)


def qm_balcony(m, y, mat, rail):
    """A balcony whose floor is at y: tiers of stalactite brackets under it, the slab and its parapet."""
    r = qm_r(y)
    circle = flutes("plain", 32)
    d = 0.55 + 0.11 * r                      # how far it stands out
    fluted(m, circle, [(y - 2.1, r * 0.9, mat), (y - 1.9, r + d * 0.25, mat), (y - 1.4, r + d * 0.3, mat), (y - 1.3, r + d * 0.55, mat),
                       (y - 0.9, r + d * 0.6, mat), (y - 0.8, r + d * 0.88, mat), (y - 0.3, r + d * 0.9, mat), (y - 0.3, r + d, rail),
                       (y, r + d, rail), (y, r * 0.8, rail)])
    for k in range(32):                      # the niches between the brackets
        a = 2 * math.pi * (k + 0.5) / 32
        rr = r + d * 0.6
        m.beam("in_shadow", (rr * math.cos(a), y - 1.35, rr * math.sin(a)), (rr * math.cos(a), y - 0.95, rr * math.sin(a)), min(0.3, r * 0.08))
    if y < QM_H - 1.0:
        qm_parapet(m, y, r + d - 0.12, rail)


def qm_parapet(m, y, r, mat, h=1.0):
    circle = flutes("plain", 32)
    fluted(m, circle, [(y, r + 0.1, mat), (y + h, r + 0.1, mat), (y + h, r - 0.1, mat)])
    for i in range(32):                      # its inner face
        a, b = circle[i][0], circle[(i + 1) % 32][0]
        q = r - 0.1
        pts = [(q * math.cos(a), y, q * math.sin(a)), (q * math.cos(b), y, q * math.sin(b)),
               (q * math.cos(b), y + h, q * math.sin(b)), (q * math.cos(a), y + h, q * math.sin(a))]
        t = a + math.pi / 32
        m.face(mat, pts, ((q + 1.0) * math.cos(t), y + h / 2, (q + 1.0) * math.sin(t)))


def qutb_real(m):
    red, dark, pale, marble = "in_sandstone_red", "in_sandstone_carved", "in_sandstone_buff", "in_marble"
    m.frustum("in_sandstone_carved", 0.0, 0.0, 7.05, 7.05, 0.0, 0.5, seg=32)            # the kerb, OSM's 14.1 m
    s = QM_STOREYS
    # the first storey: twelve angular flutes and twelve rounded ones in turn, five bands of carved inscriptions
    qm_storey(m, flutes("both"), 0.4, s[1] - 1.0, red,
              [(2.6, 3.8, dark), (8.4, 9.8, pale), (14.0, 15.4, dark), (19.4, 20.8, pale), (24.4, 25.6, dark)])
    qm_storey(m, flutes("round"), s[1], s[2] - 1.0, red, [(33.6, 34.6, pale), (39.0, 40.0, dark)])        # rounded flutes
    qm_storey(m, flutes("wedge"), s[2], s[3] - 1.0, red, [(48.4, 49.2, pale), (52.8, 53.6, dark)])        # angular flutes
    qm_storey(m, flutes("plain", 32), s[3], s[4] - 1.0, marble, [(58.8, 59.9, red), (61.6, 62.2, red)])   # marble
    qm_storey(m, flutes("plain", 32), s[4], QM_H - 1.4, marble, [(65.9, 67.6, red), (68.9, 70.2, red)])
    for y in s[1:3]:
        qm_balcony(m, y, dark, red)
    qm_balcony(m, s[3], dark, red)
    qm_balcony(m, s[4], red, red)
    # the top: a cornice, the floor and its parapet to 72.5 m
    fluted(m, flutes("plain", 32), [(QM_H - 1.4, qm_r(QM_H), marble), (QM_H - 1.1, 1.62, marble), (QM_H - 0.9, 1.62, marble), (QM_H - 0.9, 0.0, marble)])
    qm_parapet(m, QM_H - 0.9, 1.5, marble, h=0.9)
    # the doorway at the foot, in its projecting frame, and a door on to each balcony above it
    m.box(red, -1.9, 1.9, 0.0, 5.4, 5.6, 7.05)
    m.box(pale, -1.5, 1.5, 0.5, 5.0, 7.05, 7.1)
    m.box("in_shadow", -0.8, 0.8, 0.5, 3.3, 7.1, 7.14)
    wedge_x(m, "in_shadow", [(-0.8, 3.3), (0.8, 3.3), (0.0, 4.2)], 7.1, 7.14)
    for y in s[1:5]:
        r = qm_r(y)
        w = min(0.55, r * 0.22)
        m.box(pale, -w - 0.2, w + 0.2, y, y + 2.7, r * 0.8, r + 0.14)
        m.box("in_shadow", -w, w, y, y + 2.3, r + 0.14, r + 0.18)
    for y in (6.6, 12.2, 17.6, 22.8, 37.0, 51.0):                              # the slits that light the stair
        r = qm_r(y)
        for turn in range(3):
            a = 2 * math.pi * turn / 3 + y * 0.35
            m.beam("in_shadow", (r * 0.99 * math.cos(a), y, r * 0.99 * math.sin(a)), (r * 0.985 * math.cos(a), y + 1.1, r * 0.985 * math.sin(a)), 0.34)


def qutb_build(m):
    qutb_real(m)
    finish(m, QUTB_ID)


QM_LAT2, QM_LON2 = origin_at(qutb_build, QUTB_ID, QM_LAT, QM_LON, 0.0)


@landmark(
    QUTB_ID, "Qutb Minar",
    "The great minaret of the first sultans of Delhi, begun about 1199: five tapering storeys divided by balconies on "
    "stalactite brackets, the lower three of fluted red sandstone banded with carved inscriptions, the upper two faced "
    "with white marble; 72.5 m high. A World Heritage Site.",
    "Qutb Minar",
    dict(latitude=QM_LAT2, longitude=QM_LON2, heading_deg=0.0, osm="way/369140381"),
    jobs=20)
def qutb_minar(m):
    qutb_build(m)


# Seen from outside (its stair is closed to visitors); no source here gives hours or a ticket, the capacity is an estimate.
EXTRA[QUTB_ID] = sight(capacity=3000, stay=45)


# =============================================================================
# India Gate, New Delhi
# =============================================================================

INDIA_GATE_ID = "india-gate"
IG_LAT, IG_LON = 28.6129327, 77.2294920      # the middle of the main block (OSM way 1078065895)
IG_HEADING = 272.2                           # OSM: its long sides bear 2.2 degrees; the front looks west down Kartavya Path
IG_H = 42.0                                  # Wikidata; OSM's parts reach 45 m
IG_K = IG_H / 45.0                           # OSM's levels are scaled by this
IG_X, IG_Z = 13.65, 8.8                      # the main block, 27.3 by 17.6 m (OSM way 1078065895)
IG_ARCH, IG_CROWN = 4.3, 26.0 * IG_K         # the great arch: half its width between the piers, OSM's 26 m scaled
IG_SIDE, IG_SIDE_CROWN = 2.8, 15.0           # the side arches: half the gap between the piers (OSM), their crown (estimate)
IG_BODY = 38.0 * IG_K                        # under the cornice
IG_TIERS = [(14.95, 9.65, 38.0, 40.0), (11.65, 7.5, 40.0, 42.0), (9.2, 5.95, 42.0, 45.0)]   # half sizes, OSM's levels
LETTERS = {                                  # strokes in a cell 0.7 wide and 1 high
    "I": [((0.35, 0), (0.35, 1))], "N": [((0, 0), (0, 1)), ((0, 1), (0.7, 0)), ((0.7, 0), (0.7, 1))],
    "D": [((0, 0), (0, 1)), ((0, 1), (0.45, 1)), ((0.45, 1), (0.7, 0.7)), ((0.7, 0.7), (0.7, 0.3)), ((0.7, 0.3), (0.45, 0)), ((0.45, 0), (0, 0))],
    "A": [((0, 0), (0.35, 1)), ((0.35, 1), (0.7, 0)), ((0.15, 0.38), (0.55, 0.38))],
    "M": [((0, 0), (0, 1)), ((0, 1), (0.35, 0.35)), ((0.35, 0.35), (0.7, 1)), ((0.7, 1), (0.7, 0))],
    "C": [((0.7, 1), (0.2, 1)), ((0.2, 1), (0, 0.75)), ((0, 0.75), (0, 0.25)), ((0, 0.25), (0.2, 0)), ((0.2, 0), (0.7, 0))],
    "X": [((0, 0), (0.7, 1)), ((0, 1), (0.7, 0))], "V": [((0, 1), (0.35, 0)), ((0.35, 0), (0.7, 1))],
}


def lettering(m, mat, text, cx, y, h, z, t, gap=0.45):
    """Raised letters centred on cx, h high, on the face at z: read from outside it, on the front (z > 0) or the back."""
    side = -1.0 if z > 0 else 1.0            # the viewer's right, in real axes
    pitch = (0.7 + gap) * h
    start = -(len(text) * pitch - gap * h) / 2
    for i, ch in enumerate(text):
        for (u0, v0), (u1, v1) in LETTERS[ch]:
            x0, x1 = (cx + side * (start + i * pitch + u * h) for u in (u0, u1))
            m.beam(mat, (x0, y + v0 * h, z), (x1, y + v1 * h, z), t)


def arch_head(half, spring, crown, n):
    """The points of a round arch from one springing to the other, over an opening 2*half wide."""
    return [(-half * math.cos(math.pi * k / n), spring + (crown - spring) * math.sin(math.pi * k / n)) for k in range(n + 1)]


def wedge_z(m, mat, pts_zy, x0, x1):
    """A convex polygon in the z-y plane (z, y corners in order) from x0 to x1."""
    n = len(pts_zy)
    p = [(x0, y, z) for z, y in pts_zy] + [(x1, y, z) for z, y in pts_zy]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def india_gate_real(m):
    buff, red, trim = "in_sandstone_buff", "in_sandstone_red", "in_sandstone_trim"
    # two low steps of red stone round it, within the cornice's outline
    m.box(red, -14.95, 14.95, 0.0, 0.3, -9.65, 9.65)
    m.box(red, -14.4, 14.4, 0.3, 0.6, -9.3, 9.3)
    # four piers, and what is over the arches between them
    for sx in (-1, 1):
        x0, x1 = sorted((sx * IG_ARCH, sx * IG_X))
        for sz in (-1, 1):
            z0, z1 = sorted((sz * IG_SIDE, sz * IG_Z))
            m.box(buff, x0, x1, 0.6, IG_BODY, z0, z1)
            m.box(trim, x0 - 0.2, x1 + 0.2, 0.6, 2.2, z0 - 0.2, z1 + 0.2)               # the pier's foot
        side = arch_head(IG_SIDE, IG_SIDE_CROWN - IG_SIDE, IG_SIDE_CROWN, 8)
        for (za, ya), (zb, yb) in zip(side, side[1:]):
            wedge_z(m, buff, [(za, ya), (zb, yb), (zb, IG_BODY), (za, IG_BODY)], x0, x1)
        for (za, ya), (zb, yb) in zip(side, side[1:]):                                   # its arch stones
            m.beam(trim, (sx * IG_X, ya * 1.015, za * 1.12), (sx * IG_X, yb * 1.015, zb * 1.12), 0.5)
    great = arch_head(IG_ARCH, IG_CROWN - IG_ARCH, IG_CROWN, 14)
    for (xa, ya), (xb, yb) in zip(great, great[1:]):
        wedge_x(m, buff, [(xa, ya), (xb, yb), (xb, IG_BODY), (xa, IG_BODY)], -IG_Z, IG_Z)
    spring = IG_CROWN - IG_ARCH
    big = arch_head(IG_ARCH + 0.45, spring, IG_CROWN + 0.45, 14)
    for s in (-1, 1):
        for (xa, ya), (xb, yb) in zip(big, big[1:]):                                     # the great arch's stones
            m.beam(trim, (xa, ya, s * IG_Z), (xb, yb, s * IG_Z), 0.7)
        m.box(trim, -0.7, 0.7, IG_CROWN - 0.1, IG_CROWN + 1.6, s * IG_Z - 0.45, s * IG_Z + 0.45)             # the keystone
    # the moulding at the springing, round each pier pair, and the string course over the arch
    for sx in (-1, 1):
        x0, x1 = sorted((sx * (IG_ARCH - 0.2), sx * (IG_X + 0.25)))
        m.box(trim, x0, x1, spring - 0.9, spring, -IG_Z - 0.25, IG_Z + 0.25)
        x0, x1 = sorted((sx * (IG_ARCH - 0.15), sx * (IG_X + 0.15)))
        for sz in (-1, 1):                                                               # ... and at the side arches'
            z0, z1 = sorted((sz * (IG_SIDE - 0.15), sz * (IG_Z + 0.15)))
            m.box(trim, x0, x1, IG_SIDE_CROWN - IG_SIDE - 0.6, IG_SIDE_CROWN - IG_SIDE, z0, z1)
        # the tall sunk panel over each side arch
        m.box(trim, min(sx * IG_X, sx * (IG_X + 0.12)), max(sx * IG_X, sx * (IG_X + 0.12)), 16.6, 18.6, -4.6, 4.6)
    m.box(trim, -IG_X - 0.45, IG_X + 0.45, 27.0, 27.9, -IG_Z - 0.45, IG_Z + 0.45)
    # the attic's lettering, on the front and the back: INDIA between the war's dates
    for s in (-1, 1):
        z = s * (IG_Z + 0.02)
        lettering(m, "in_letters", "INDIA", 0.0, 30.0, 2.2, z, 0.32)
        left = 1.0 if s > 0 else -1.0                                                    # the viewer's left
        lettering(m, "in_letters", "MCMXIV", left * 10.1, 30.5, 0.95, z, 0.2, gap=0.3)
        lettering(m, "in_letters", "MCMXIX", -left * 10.1, 30.5, 0.95, z, 0.2, gap=0.3)
    # the brackets and the suns of the cornice, the stepped top and its shallow bowl
    (cx, cz, c0, c1) = IG_TIERS[0]
    for hx, hz, y0, y1 in IG_TIERS[:2]:
        m.box(buff, -hx, hx, y0 * IG_K, y1 * IG_K, -hz, hz)
        m.box(trim, -hx - 0.05 if hx < 14 else -hx, hx + 0.05 if hx < 14 else hx, y1 * IG_K, y1 * IG_K + 0.2, -hz, hz)
    m.box(trim, -cx + 0.5, cx - 0.5, IG_BODY - 0.7, IG_BODY, -cz + 0.4, cz - 0.4)
    y = (c0 + c1) / 2 * IG_K
    for k in range(-5, 6):
        for s in (-1, 1):
            m.tube(trim, (k * 2.6, y, s * (cz - 0.05)), (k * 2.6, y, s * cz), 0.62, 0.62, seg=10)
    for k in range(-3, 4):
        for s in (-1, 1):
            m.tube(trim, (s * (cx - 0.05), y, k * 2.5), (s * cx, y, k * 2.5), 0.62, 0.62, seg=10)
    hx, hz, y0, _ = IG_TIERS[2]
    m.box(buff, -hx, hx, y0 * IG_K, 41.0, -hz, hz)
    m.frustum(trim, 0.0, 0.0, 3.6, 4.4, 41.0, IG_H, seg=20)


def india_gate_build(m):
    india_gate_real(m)
    finish(m, INDIA_GATE_ID)


IG_LAT2, IG_LON2 = origin_at(india_gate_build, INDIA_GATE_ID, IG_LAT, IG_LON, IG_HEADING)


@landmark(
    INDIA_GATE_ID, "India Gate",
    "The war memorial at the eastern end of Kartavya Path in New Delhi, by Edwin Lutyens, unveiled in 1931: a sandstone arch "
    "42 m high for the soldiers of the Indian Army who died in the First World War and after it, INDIA and the war's dates "
    "carved over the great arch and a stepped top above the cornice.",
    "India Gate",
    dict(latitude=IG_LAT2, longitude=IG_LON2, heading_deg=IG_HEADING, osm="way/361709652"),
    jobs=5)
def india_gate(m):
    india_gate_build(m)


# In the open; no source here gives hours or a ticket, the capacity is an estimate.
EXTRA[INDIA_GATE_ID] = sight(capacity=6000, stay=30)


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
    # Lights are collected while the models are built: start afresh for each run.
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_in.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
