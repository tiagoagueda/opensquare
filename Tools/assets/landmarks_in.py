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
Wikidata's; where Wikidata has no height, OSM's is kept and said to be. The Howrah Bridge's approaches are not built: they are to be
made in the game by snapping ordinary viaducts to the deck ends (#925).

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
  centre (1 to 3 m) are taken as drawing error and the model is four-fold symmetric. Estimated: the attraction's hours, ticket, capacity and jobs.
  The complex round it (#1682), four pieces more. OSM: the mosque (way 376367510, 55.8 by 23.1 m) and the jawab or guest house (376367511), 137.9 m
  west and 139.9 m east of the tomb, with their domes (ways 915319745 to 915319756: 17.9 m and twice 13.8 m across, 17.1 m apart); the great
  gate, Darwaza-i Rauza (59156688, 40.7 by 31.5 m, 369.8 m south); the garden's pools (59220397, 1128521747, 242854370, 242854373),
  its raised tank (242854381, 23.2 m) and lawns; the riverfront terrace (435831216, 308.6 by 120.6 m) with its two tanks; the towers
  (435831218 to 435831221, 59267923, 59267925, 14.8 m octagons) and the pavilions in the side walls (346806298, 435831217). OSM has the pools and the
  gate 8 to 10 m east of the tomb's axis and the walls, towers and mosques 1 to 5 m: the complex is symmetrical, so all of it is drawn on the
  tomb's axis. Heights: Ebba Koch's survey as quoted in Wikipedia's drafts (User:Joopercoopers, "Origins and architecture of the Taj
  Mahal", Statistics): the gate 23.07 m, taken as its walls, the mosque 20.3 m, taken as its great iwan. Estimated: the domes of the mosque
  (28.6 and 24.2 m), the gate's fronts (26.5 m), the kiosks, the walls (6 m), the towers and pavilions. Stylised: the arches as flat
  pointed bays in white frames, the inlay and the writing as bands, the trees. The terrace, 1 to 2 m above the garden in reality, lies level with
  it, as the tomb's model stands on the same ground. Not drawn: the forecourt (jilaukhana) and its gates.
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
- Chenab Bridge, Reasi (opened 6 June 2025; Wikidata Q4855911: 1 315 m long; rights: no designer recorded, recent), in three pieces. OSM
  way 973116007 (bridge:structure=arch, ref B44) is the arch, 493.0 m on a straight line bearing 304.57 degrees from its south-east
  end to its north-west end, the heading; its middle is the origin and the Chenab's water (OSM way 27780999) lies under it. Its
  description tag: "359m from river bed to deck", the running surface's height above the river bed. The railway on it and on the
  viaducts either side (ways 973116006, ref B45, 649 m, and 1370424940, ref B43, 1 092 m) is one track, 1676 mm, 25 kV 50 Hz
  overhead (electrified=contact_line, voltage=25000, frequency=50, gauge=1676) along their whole length.
  The spans are published (Konkan Railway, "Brief description", 2026; Wikipedia, "Chenab Rail Bridge"): from the Bakkal side, south-east,
  55, 65 and 65 m, the arch's 467 m, 65 and 55 m, then the viaduct of 530 m: 40, nine of 50, and 40 m. Laid out from the middle of OSM's arch
  they end 172 m before B44 and 12 m short of the end of B45, 1 315 m apart: so the bridge is the piece at Bakkal (172 m), the arch and
  the piece at Kauri (649 m, with the abutment). The rest of B43 is another bridge and is not built: the railway's own viaduct
  snaps on there (#925). The Kauri viaduct bends to the right on a radius of 636 m from 446.2 m along B45 (OSM).
  Heights are above the sea, so that the three pieces meet whatever the ground does: the track at 860 m, level, an ESTIMATE from the ground at the two
  abutments (Copernicus GLO-30: about 850 m at both, 513 m at the water), which puts the river bed at 501 m. The arch's feet lie 131 m below
  the girder: the tallest steel pier, which stands on them, is 131 m (Konkan Railway; Wikipedia: 133.7 m). Deck 13.5 m wide
  (Wikipedia). Until #1682 the arch was drawn 453 m wide on feet 105 m above the river, twice as high as the real one. Estimated: the ribs'
  depth (18 m at the feet, 10 m at the crown) and their spread (from 40 m apart to 14 m), the girders' depth (5.5 m, 3.4 m on the
  viaduct), the piers on the arch every 38.9 m, the concrete piers' section, their feet and the foundations (from the same ground
  heights, some 15 to 25 m below it), the overhead line's masts every 50 m. Asymmetric: drawn in real axes and mirrored for the
  game. RIGHTS: a recent bridge whose designer is not recorded; the model is plain grey ribs, a girder and columns within the
  published overall dimensions, not a replica; the owner must do the rights check before release.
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
from landmark_kit import GAME_SCALE, Kit, coord, game_origin, lerp_table, move, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers  # noqa: E402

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
SITES = {}                    # the places of several pieces, for landmark_blueprints.py
PACK["sites"] = SITES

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
    storeys=2, jobs=100)
def taj_mahal(m):
    taj_build(m)


# Open to visitors; the hours, the ticket, the capacity and the stay are estimates. The one ticket is for the whole complex.
EXTRA[TAJ_ID] = attraction(capacity=4000, open_h=6, close_h=18, ticket=12, stay=120, outdoor=True)


# ---- the rest of the complex: the mosque, the guest house, the great gate and the garden ----------------------------

RED, RED_CARVED, BUFF, MARBLE, SHADOW = "in_sandstone_red", "in_sandstone_carved", "in_sandstone_buff", "trim_white", "in_shadow"
TJ_MOSQUE_X = 138.9                          # the mosque and its answer: OSM's 137.9 m west and 139.9 m east of the tomb
TJ_MOSQUE_L, TJ_MOSQUE_D = 55.8, 23.1        # OSM (Koch: 56.6 by 23.38 m)
TJ_GATE_Z = 369.8                            # the great gate's middle, south of the tomb's (OSM)
TJ_GATE_W, TJ_GATE_D = 40.7, 31.5            # OSM (Koch: 41.2 by 34 m)
TJ_TERRACE = (-59.1, 61.5)                   # the riverfront terrace, north and south edges (OSM way 435831216)
TJ_HALF = 152.0                              # the enclosure's half width
TJ_CROSS = 205.7                             # the garden's middle: the raised marble tank
TJ_WALL_Z = 366.0                            # the garden's south wall


def tj_frame(cx, cz, deg=0.0):
    """(u across, y, v out) in a frame turned deg degrees clockwise about (cx, cz) to the model's (x, y, z)."""
    a = math.radians(deg)
    s, c = round(math.sin(a), 9), round(math.cos(a), 9)
    return lambda u, y, v: (cx + u * c + v * s, y, cz - u * s + v * c)


def tj_box(m, mat, P, u0, u1, y0, y1, v0, v1):
    p = [P(u, y, v) for y in (y0, y1) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def tj_arch(m, mat, P, u, hw, y0, y1, v):
    """A flat pointed Mughal arch facing out of a wall at v: half width hw, from y0 to its point at y1."""
    rise = min(hw * 1.15, (y1 - y0) * 0.6)
    s = y1 - rise
    pts = [(-hw, y0), (hw, y0), (hw, s), (hw * 0.86, s + rise * 0.45), (hw * 0.5, s + rise * 0.8), (0.0, y1),
           (-hw * 0.5, s + rise * 0.8), (-hw * 0.86, s + rise * 0.45), (-hw, s)]
    m.face(mat, [P(u + a, y, v) for a, y in pts], P(u, (y0 + y1) / 2, v - 1.0))


def tj_bay(m, P, u, hw, y0, y1, v, frame=0.35, deep=SHADOW):
    """An arched bay in a white frame: the frame, the spandrels in carved stone and the dark of the arch."""
    tj_box(m, MARBLE, P, u - hw - frame, u + hw + frame, y0, y1 + 0.9 + frame, v - 0.1, v + 0.06)
    tj_box(m, RED_CARVED, P, u - hw, u + hw, y0, y1 + 0.9, v, v + 0.1)
    tj_arch(m, MARBLE, P, u, hw - 0.05, y0, y1 + 0.25, v + 0.13)
    tj_arch(m, deep, P, u, hw - 0.4, y0, y1, v + 0.16)


def tj_merlons(m, P, u0, u1, y, v, step=1.3, h=0.9):
    """A parapet of small pointed merlons along a wall."""
    n = max(1, int(round((u1 - u0) / step)))
    w = (u1 - u0) / n
    tj_box(m, RED, P, u0, u1, y, y + 0.35, v - 0.45, v)
    for k in range(n):
        a = u0 + w * (k + 0.12)
        b = u0 + w * (k + 0.88)
        p = [P(q, yy, d) for d in (v - 0.4, v - 0.08) for q, yy in ((a, y + 0.3), (b, y + 0.3), (b, y + h * 0.7), ((a + b) / 2, y + h + 0.2), (a, y + h * 0.7))]
        m.solid(RED, p, [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(1, 5)])


def tj_kiosk(m, cx, cz, y0, r, posts, dome, seg=8, base=MARBLE, post=MARBLE):
    """A domed kiosk (chhatri): its posts, its broad eaves, a white onion dome and a gilt finial."""
    m.frustum(base, cx, cz, r, r, y0, y0 + 0.4, seg=8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        m.cbox(post, cx + r * 0.84 * math.cos(a), cz + r * 0.84 * math.sin(a), r * 0.17, r * 0.17, y0 + 0.4, y0 + posts)
    m.frustum(MARBLE, cx, cz, r * 1.28, r * 1.02, y0 + posts, y0 + posts + 0.4, seg=8)
    m.frustum(MARBLE, cx, cz, r * 0.86, r * 0.86, y0 + posts + 0.4, y0 + posts + 0.9, seg=seg)
    top = y0 + posts + 0.9 + dome
    lathe(m, MARBLE, cx, cz, onion(y0 + posts + 0.9, top, r * 0.92), seg=seg)
    m.frustum("brick_yellow", cx, cz, r * 0.07, 0.0, top - dome * 0.06, top + r * 0.5, seg=4)


def tj_tower(m, cx, cz, r, y1, bands, kiosk_r, posts, dome):
    """An octagonal tower of red sandstone with white bands and a kiosk on its top."""
    m.frustum(RED, cx, cz, r, r, 0.0, y1, seg=8)
    for y in bands:
        m.frustum(MARBLE, cx, cz, r + 0.18, r + 0.18, y, y + 0.35, seg=8)
    m.frustum(RED_CARVED, cx, cz, r + 0.1, r + 0.55, y1 - 0.9, y1, seg=8)
    m.frustum(RED, cx, cz, r + 0.55, r + 0.55, y1, y1 + 0.7, seg=8)
    tj_kiosk(m, cx, cz, y1 + 0.6, kiosk_r, posts, dome)


def tj_dome(m, x, z, y0, y1, y2, r, seg=20):
    """A white marble dome: its drum from y0 to y1, the onion up to y2, and the finial on it."""
    m.frustum(RED, x, z, r * 0.95, r * 0.95, y0, y1 - 1.0, seg=seg)
    m.frustum(MARBLE, x, z, r * 0.98, r * 0.98, y1 - 1.0, y1, seg=seg)
    lathe(m, MARBLE, x, z, onion(y1, y2, r), seg=seg)
    lathe(m, "brick_yellow", x, z, [(y2 - 0.6, r * 0.1), (y2 + 0.5, r * 0.1), (y2 + 0.9, r * 0.04), (y2 + 1.4, r * 0.08), (y2 + 3.0, 0.0)], seg=6)


def taj_mosque_real(m, mihrab):
    """The mosque, or the guest house that answers it: one building with its front to +Z. mihrab: the mosque's prayer niche, which
    shows on its back wall as a shallow bay."""
    w, d = TJ_MOSQUE_L / 2, TJ_MOSQUE_D / 2
    wall, top = 13.0, 20.3
    F = tj_frame(0.0, 0.0)
    tj_box(m, BUFF, F, -w + 1.2, w - 1.2, 0.0, 0.9, -d + 1.0, d + 3.4)                       # the platform and its step
    tj_box(m, BUFF, F, -w + 1.2, w - 1.2, 0.0, 0.45, d + 3.3, d + 4.0)
    tj_box(m, RED, F, -w + 1.6, w - 1.6, 0.9, wall, -d + 1.6, d - 1.6)
    for y in (0.9, wall - 1.5):
        tj_box(m, MARBLE, F, -w + 1.45, w - 1.45, y, y + 0.3, -d + 1.45, d - 1.45)
    # the front: the great iwan in the middle and two arched bays on either side
    tj_box(m, RED, F, -9.6, 9.6, 0.9, top, d - 7.0, d - 0.4)
    tj_bay(m, F, 0.0, 6.9, 0.9, 17.0, d - 0.4, 0.6)
    tj_arch(m, RED_CARVED, F, 0.0, 3.6, 0.9, 10.5, d - 0.2)                                  # the inner arch in the depth of the iwan
    tj_arch(m, SHADOW, F, 0.0, 2.9, 0.9, 9.8, d - 0.17)
    for s in (-1, 1):
        tj_box(m, MARBLE, F, s * 9.0 - 0.18, s * 9.0 + 0.18, 0.9, top - 0.4, d - 0.5, d - 0.3)
        for u in (13.4, 20.6):
            tj_bay(m, F, s * u, 2.9, 0.9, 9.4, d - 1.6)
        m.frustum(MARBLE, s * 9.6, d - 0.6, 0.42, 0.34, 0.9, top + 2.6, seg=8)               # the slim shafts at the iwan's corners
        lathe(m, MARBLE, s * 9.6, d - 0.6, onion(top + 2.6, top + 4.4, 0.7), seg=6)
    tj_merlons(m, F, -9.2, 9.2, top, d - 0.4)
    for deg, half, out in ((180.0, w - 3.4, d - 1.6), (90.0, d - 3.4, w - 1.6), (270.0, d - 3.4, w - 1.6)):
        B = tj_frame(0.0, 0.0, deg)
        n = 7 if half > 15 else 3
        for k in range(n):
            tj_bay(m, B, (k - (n - 1) / 2) * 2 * half / n, half / n - 0.9, 0.9, 8.6, out, 0.25, RED_CARVED)
        tj_merlons(m, B, -half, half, wall, out)
    if mihrab:
        tj_box(m, RED, tj_frame(0.0, 0.0, 180.0), -4.2, 4.2, 0.9, wall + 1.6, d - 1.7, d - 0.7)
        tj_bay(m, tj_frame(0.0, 0.0, 180.0), 0.0, 2.8, 0.9, 10.6, d - 0.7)
    for s in (-1, 1):
        tj_merlons(m, F, *sorted((s * 10.0, s * (w - 4.6))), wall, d - 1.6)
        for e in (-1, 1):
            tj_tower(m, s * (w - 2.45), e * (d - 2.45), 2.45, 15.6, (4.6, 9.2, wall), 2.2, 2.9, 2.9)
    # the three domes, OSM's 17.9 m and 13.8 m across, 17.1 m apart
    tj_dome(m, 0.0, -1.2, wall - 0.3, 17.6, 28.6, 8.9)
    for s in (-1, 1):
        tj_dome(m, s * 17.1, -1.2, wall - 0.3, 15.8, 24.2, 6.9)


def taj_gate_real(m):
    """The great gate, alike to the garden and to the forecourt: +Z looks out of the garden, to the south."""
    w, d = TJ_GATE_W / 2, TJ_GATE_D / 2
    wall, top = 23.07, 26.5
    F = tj_frame(0.0, 0.0)
    tj_box(m, BUFF, F, -w, w, 0.0, 0.8, -d, d)
    tj_box(m, RED, F, -w + 1.6, w - 1.6, 0.8, wall, -d + 2.0, d - 2.0)
    for deg in (0.0, 180.0):
        B = tj_frame(0.0, 0.0, deg)
        tj_box(m, RED, B, -9.5, 9.5, 0.8, top, d - 9.0, d - 0.6)
        tj_box(m, MARBLE, B, -9.2, 9.2, 0.8, top - 1.0, d - 0.7, d - 0.5)                      # the band of black writing on white marble
        tj_box(m, "render_grey", B, -8.7, 8.7, 0.8, top - 1.5, d - 0.6, d - 0.45)
        tj_box(m, MARBLE, B, -7.9, 7.9, 0.8, top - 2.4, d - 0.6, d - 0.4)
        tj_box(m, RED, B, -7.5, 7.5, 0.8, top - 2.8, d - 0.6, d - 0.35)
        tj_arch(m, MARBLE, B, 0.0, 6.9, 0.8, 21.4, d - 0.3)
        tj_arch(m, RED_CARVED, B, 0.0, 6.3, 0.8, 20.7, d - 0.25)
        tj_arch(m, MARBLE, B, 0.0, 3.1, 0.8, 10.6, d - 0.2)
        tj_arch(m, SHADOW, B, 0.0, 2.6, 0.8, 9.9, d - 0.15)
        tj_merlons(m, B, -9.5, 9.5, top, d - 0.6)
        for k in range(11):                                                                    # the eleven small kiosks over each front
            x, _, z = B((k - 5) * 1.72, 0.0, d - 2.2)
            m.cbox(MARBLE, x, z, 1.1, 1.1, top, top + 1.6)
            m.cbox(MARBLE, x, z, 1.55, 1.55, top + 1.6, top + 1.8)
            lathe(m, MARBLE, x, z, onion(top + 1.8, top + 3.5, 0.68), seg=6)
        for s in (-1, 1):
            m.frustum(MARBLE, *B(s * 9.5, 0.0, d - 0.8)[::2], 0.45, 0.36, 0.8, top + 3.6, seg=8)
            lathe(m, MARBLE, *B(s * 9.5, 0.0, d - 0.8)[::2], onion(top + 3.6, top + 5.4, 0.75), seg=6)
            for y0, y1 in ((0.8, 9.4), (12.0, 19.6)):                                          # the two storeys of niches beside it
                tj_bay(m, B, s * 12.6, 2.2, y0, y1, d - 2.0, 0.3)
            tj_merlons(m, B, *sorted((s * 9.8, s * (w - 5.0))), wall, d - 2.0)
    for deg in (90.0, 270.0):
        B = tj_frame(0.0, 0.0, deg)
        for u in (-6.6, 0.0, 6.6):
            for y0, y1 in ((0.8, 9.4), (12.0, 19.6)):
                tj_bay(m, B, u, 2.3, y0, y1, w - 1.6, 0.3, RED_CARVED)
        tj_merlons(m, B, -d + 5.0, d - 5.0, wall, w - 1.6)
    for s in (-1, 1):
        for e in (-1, 1):
            tj_tower(m, s * (w - 2.95), e * (d - 2.95), 2.95, wall + 1.2, (5.8, 11.0, 16.6, 22.0), 2.7, 3.4, 3.4)


def tj_cypress(m, x, z, h):
    m.frustum("bark", x, z, 0.14, 0.14, 0.0, 0.7, seg=4)
    m.frustum("leaf_dark", x, z, 0.75, 0.6, 0.6, h * 0.45, seg=5)
    m.frustum("leaf_dark", x, z, 0.6, 0.0, h * 0.45, h, seg=5)


def tj_tree(m, x, z, r, h, mat):
    m.frustum("bark", x, z, 0.3, 0.22, 0.0, h - r, seg=5)
    m.ellipsoid(mat, x, h - r * 0.8, z, r, r * 0.95, r, seg=6, rings=4)


def tj_corner_tower(m, x, z):
    """An octagonal tower of the enclosure, 14.8 m across (OSM): two storeys, a gallery and a domed kiosk of white marble."""
    r = 14.8 / 2 / math.cos(math.pi / 8)
    m.frustum(RED, x, z, r, r, 0.0, 12.4, seg=8)
    for y in (5.7, 11.4):
        m.frustum(MARBLE, x, z, r + 0.15, r + 0.15, y, y + 0.35, seg=8)
    for k in range(8):
        P = tj_frame(x, z, 45.0 * k)
        for y0, y1 in ((0.5, 4.6), (6.6, 10.4)):
            tj_bay(m, P, 0.0, 1.7, y0, y1, 7.4, 0.2, SHADOW)
    m.frustum(RED, x, z, r + 0.5, r + 0.5, 12.4, 13.4, seg=8)
    m.frustum(RED, x, z, 5.0, 5.0, 13.4, 14.4, seg=8)
    tj_kiosk(m, x, z, 14.4, 4.2, 4.2, 4.6, seg=12, post=RED)


def tj_side_pavilion(m, s):
    """The pavilion in the middle of the garden's side wall (OSM: 28.5 m long), where the musicians played."""
    P = tj_frame(s * 147.4, TJ_CROSS, 270.0 if s > 0 else 90.0)      # its front to the garden
    tj_box(m, RED, P, -14.2, 14.2, 0.0, 11.0, -5.6, 5.6)
    tj_box(m, MARBLE, P, -14.35, 14.35, 5.3, 5.6, -5.75, 5.75)
    tj_box(m, BUFF, P, -14.9, 14.9, 11.0, 11.35, -6.3, 6.3)
    for y0, y1 in ((0.4, 4.0), (6.3, 9.2)):
        tj_bay(m, P, 0.0, 2.6, y0, y1, 5.6, 0.25)
        for e in (-1, 1):
            for u in (6.2, 11.0):
                tj_bay(m, P, e * u, 1.6, y0, y1 - 0.3, 5.6, 0.2)
    tj_merlons(m, P, -14.2, 14.2, 11.35, 5.6)
    for e in (-1, 1):
        x, _, z = P(e * 11.4, 0.0, 0.0)
        tj_kiosk(m, x, z, 11.35, 2.3, 2.6, 2.7)


def taj_garden_real(m):
    """The riverfront terrace, the garden in four quarters about its pools, and the wall round it with its towers."""
    F = tj_frame(0.0, 0.0)
    z0, z1 = TJ_TERRACE
    flat = lambda mat, x0, x1, za, zb, y: m.box(mat, x0, x1, -0.3, y, za, zb)
    # the terrace: red sandstone with bands of buff stone, a parapet and, towards the river, its retaining wall
    flat(RED, -TJ_HALF, TJ_HALF, z0, z1, 0.30)
    for x in (56.0, 98.0, 116.5):
        for s in (-1, 1):
            flat(BUFF, *sorted((s * x, s * (x + 1.6))), z0 + 1.0, z1 - 1.0, 0.36)
    for z in (-56.6, 55.0):
        flat(BUFF, -114.0, 114.0, z, z + 1.6, 0.36)
    for s in (-1, 1):                                                          # the tanks before the mosque and the guest house (OSM)
        x = s * 78.2
        m.box(MARBLE, x - 5.2, x + 5.2, -0.3, 0.7, -6.3, 6.3)
        m.box("water", x - 4.35, x + 4.35, 0.6, 0.75, -5.35, 5.35)
    m.box(RED_CARVED, -TJ_HALF, TJ_HALF, -7.0, 0.35, z0 - 0.8, z0)
    m.box(RED, -TJ_HALF, TJ_HALF, 0.3, 1.3, z0 - 0.3, z0 + 0.3)
    for s in (-1, 1):
        m.box(RED, *sorted((s * 9.0, s * 130.0)), 0.3, 1.0, z1 - 0.35, z1)
    # the garden: sandstone walks, sixteen lawns, the long pools in line with the tomb and across it
    flat("in_sandstone_trim", -TJ_HALF, TJ_HALF, z1, TJ_WALL_Z, 0.12)
    c = TJ_CROSS
    lawns = ((16.0, 76.0), (84.0, 143.0))
    for sx in (-1, 1):
        for sz in (-1, 1):
            for a, b in lawns:
                for u, v in ((17.5, 75.0), (83.0, 141.0)):
                    x0, x1 = sorted((sx * a, sx * b))
                    za, zb = sorted((c + sz * u, c + sz * v))
                    flat("grass", x0, x1, max(za, z1 + 2.5), min(zb, 347.0), 0.24)
            za, zb = sorted((c + sz * 21.0, c + sz * 128.0))
            for s in (sx,):
                flat("grass", *sorted((s * 3.6, s * 8.2)), max(za, z1 + 4.0), zb, 0.22)
                x0, x1 = sorted((s * 21.0, s * 128.0))
                flat("grass", x0, x1, *sorted((c + sz * 4.2, c + sz * 8.8)), 0.22)
    for sz in (-1, 1):
        za, zb = sorted((c + sz * 18.0, c + sz * 128.0))
        za = max(za, z1 + 4.0)
        m.box(MARBLE, -2.7, 2.7, -0.3, 0.42, za - 0.5, zb + 0.5)
        m.box("water", -2.2, 2.2, 0.3, 0.46, za, zb)
        n = 12
        for k in range(n):                                                     # the fountains' jets, as marble spouts
            m.cbox(MARBLE, 0.0, za + (zb - za) * (k + 0.5) / n, 0.3, 0.3, 0.4, 0.95)
    for sx in (-1, 1):
        x0, x1 = sorted((sx * 18.0, sx * 128.0))
        m.box(MARBLE, x0 - 0.5, x1 + 0.5, -0.3, 0.42, c - 3.0, c + 3.0)
        m.box("water", x0, x1, 0.3, 0.46, c - 2.5, c + 2.5)
    # the raised tank of white marble where they meet, with steps on its four sides
    m.box(MARBLE, -11.6, 11.6, -0.3, 1.5, c - 11.6, c + 11.6)
    m.box("in_marble", -6.7, 6.7, 1.4, 1.85, c - 6.7, c + 6.7)
    m.box("water", -6.1, 6.1, 1.6, 1.9, c - 6.1, c + 6.1)
    for deg in (0.0, 90.0, 180.0, 270.0):
        P = tj_frame(0.0, c, deg)
        for k in range(3):
            tj_box(m, MARBLE, P, -2.6, 2.6, -0.3, 1.5 - 0.4 * (k + 1), 11.5, 12.3 + 0.7 * k)
    # the cypresses along the long pool and the taller trees of the lawns
    for sz in (-1, 1):
        for k in range(17):
            z = c + sz * (25.0 + 6.3 * k)
            if z > z1 + 5.0:
                for s in (-1, 1):
                    tj_cypress(m, s * 5.9, z, 4.2 + 0.5 * (k % 2))
        for k in range(10):
            for s in (-1, 1):
                tj_cypress(m, s * (30.0 + 10.4 * k), c + sz * 6.5, 4.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            for i, (u, v) in enumerate(((68.0, 30.0), (69.0, 48.0), (67.0, 92.0), (68.0, 118.0), (92.0, 26.0), (95.0, 64.0), (112.0, 44.0), (134.0, 30.0),
                                        (133.0, 62.0), (92.0, 90.0), (110.0, 108.0), (96.0, 126.0), (134.0, 92.0), (132.0, 118.0), (115.0, 128.0), (118.0, 72.0))):
                r = 3.2 + 0.4 * ((i * 5) % 4)
                tj_tree(m, sx * u, c + sz * v, r, 8.0 + 0.9 * ((i * 3) % 5), ("leaf_green", "leaf_dark", "leaf_olive")[i % 3])
    # the wall: its sides, and the south side with an arcade towards the garden on either hand of the great gate
    for s in (-1, 1):
        for za, zb in ((z1 - 1.0, c - 14.0), (c + 14.0, 351.0)):
            x0, x1 = sorted((s * (TJ_HALF - 0.6), s * (TJ_HALF + 0.6)))
            m.box(RED, x0, x1, -0.3, 6.0, za, zb)
            m.box(BUFF, x0 - 0.15, x1 + 0.15, 6.0, 6.35, za, zb)
            P = tj_frame(s * (TJ_HALF - 0.6), (za + zb) / 2, 270.0 if s > 0 else 90.0)
            n = int((zb - za) // 7.0)
            for k in range(n):
                u = (k - (n - 1) / 2) * (zb - za) / n
                tj_arch(m, RED_CARVED, P, u, 2.2, 0.5, 4.9, 0.05)
        x0, x1 = sorted((s * (TJ_GATE_W / 2 - 0.4), s * 141.5))
        m.box(RED, x0, x1, -0.3, 6.4, TJ_WALL_Z - 8.6, TJ_WALL_Z)
        m.box(BUFF, x0, x1, 6.4, 6.75, TJ_WALL_Z - 9.6, TJ_WALL_Z + 0.2)
        P = tj_frame((x0 + x1) / 2, TJ_WALL_Z - 8.6, 180.0)
        n = 23
        for k in range(n):
            u = (k - (n - 1) / 2) * (x1 - x0) / n
            tj_arch(m, BUFF, P, u, 2.15, 0.2, 5.4, 0.05)
            tj_arch(m, SHADOW, P, u, 1.9, 0.2, 5.1, 0.1)
        for z in (-51.0, 53.4):
            tj_corner_tower(m, s * 146.2, z)
        tj_corner_tower(m, s * 147.5, 358.5)
        tj_side_pavilion(m, s)


def tj_piece(pid, name, description, real_name, x, z, heading, osm, real, jobs, storeys=1):
    """A piece of the complex: drawn about its own middle, x to the west and z to the south of the tomb's."""
    lat, lon = move(TAJ_LAT, TAJ_LON, -x, -z)

    def full(m):
        real(m)
        finish(m, pid)

    lat2, lon2 = origin_at(full, pid, lat, lon, heading)
    landmark(pid, name, description, real_name, dict(latitude=lat2, longitude=lon2, heading_deg=heading, osm=osm), storeys=storeys, jobs=jobs)(full)


tj_piece("taj-mahal-mosque", "Taj Mahal Mosque",
         "The mosque on the west side of the Taj Mahal, of red sandstone and white marble, with a tall arched iwan before its prayer "
         "hall and three marble domes. It faces the tomb across the terrace by the river.",
         "Taj Mahal Masjid", TJ_MOSQUE_X, -1.0, 90.0, "way/376367510", lambda m: taj_mosque_real(m, True), 10)
tj_piece("taj-mahal-guest-house", "Taj Mahal Guest House",
         "The jawab, the \"answer\" to the mosque of the Taj Mahal: the same building of red sandstone and white marble on the east side "
         "of the tomb, built so that the whole is symmetrical, and used as a guest house.",
         "Mihman Khana", -TJ_MOSQUE_X, -1.0, 270.0, "way/376367511", lambda m: taj_mosque_real(m, False), 5)
tj_piece("taj-mahal-great-gate", "Great Gate of the Taj Mahal",
         "The Darwaza-i Rauza, the gate to the Taj Mahal's garden: red sandstone inlaid with white marble, a great arch framed in "
         "writing on each front under a row of eleven little domes, and a domed kiosk on each corner.",
         "Darwaza-i Rauza", 0.0, TJ_GATE_Z, 180.0, "way/59156688", taj_gate_real, 15, storeys=2)
tj_piece("taj-mahal-garden", "Gardens of the Taj Mahal",
         "The Mughal garden of the Taj Mahal, 300 m square: four quarters parted by long pools that mirror the tomb, a raised marble tank "
         "where they cross, rows of cypresses, and the red sandstone wall with its towers and pavilions round it all.",
         "Taj Mahal Mughal Garden", 0.0, 0.0, 180.0, "way/27044943", taj_garden_real, 30)

EXTRA["taj-mahal-mosque"] = sight(300, 20).replace("outdoor = true", "outdoor = false")
EXTRA["taj-mahal-guest-house"] = sight(300, 15).replace("outdoor = true", "outdoor = false")
EXTRA["taj-mahal-great-gate"] = sight(400, 15)
EXTRA["taj-mahal-garden"] = sight(1500, 60)

SITES[TAJ_ID] = {
    "name": "Taj Mahal", "real_name": "Taj Mahal", "main": TAJ_ID,
    "description": "The mausoleum Shah Jahan built for Mumtaz Mahal at Agra with everything that belongs to it: the mosque and the guest "
                   "house either side of it on the terrace by the Yamuna, the garden with its long pools, and the great gate.",
    "pieces": ["taj-mahal-garden", TAJ_ID, "taj-mahal-mosque", "taj-mahal-guest-house", "taj-mahal-great-gate"], "ground": "pad"}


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
CH_BED = 501.0                        # the river bed above the sea (estimate, from the ground at the bridge's two ends)
CH_RAIL = CH_BED + 359.0              # OSM: "359m from river bed to deck"
CH_GIRDER_TOP = CH_RAIL - 0.7
CH_GIRDER_BOT = CH_GIRDER_TOP - 5.5   # the deck girder (estimate)
CH_HALF = 6.75                        # 13.5 m wide (Wikipedia)
CH_SPRING_Z = 467.0 / 2               # the arch's published span
CH_SPRING_Y = CH_GIRDER_BOT - 131.0   # its feet: the tallest steel pier, which stands on them, is 131 m high (Konkan Railway)
CH_CROWN_TOP = CH_GIRDER_BOT - 0.8
CH_CROWN_DEPTH, CH_SPRING_DEPTH = 10.0, 18.0
CH_FOOT_X = 20.0                      # the ribs' distance from the axis at their feet (estimate)
# The whole bridge, in metres along the track from the arch's middle, positive to the north-west: 55 + 65 + 65 + 467 + 65 + 55 m and the
# viaduct of 40 + 9 x 50 + 40 m (Konkan Railway). OSM's viaduct (B45) ends at 895.5 m, 12 m past the last span: its abutment.
CH_START, CH_END = -418.5, CH_LEN / 2 + 649.0
CH_ENDS = CH_LEN / 2                  # where the arch's model meets its approaches (OSM's B44)
CH_PIERS_SE = [(-363.5, 778.0), (-298.5, 730.0)]                     # the piers: chainage and foot, set some 20 m into the slope
CH_PIERS_NW = [(298.5, 770.0), (353.5, 800.0), (393.5, 812.0), (443.5, 810.0), (493.5, 804.0), (543.5, 802.0), (593.5, 798.0),
               (643.5, 800.0), (693.5, 790.0), (743.5, 786.0), (793.5, 788.0), (843.5, 794.0)]
CH_VIADUCT = 353.5                    # from here on the viaduct's shallower girder
CH_BEND, CH_RADIUS = CH_LEN / 2 + 446.2, 636.0                       # OSM: the curve to the right begins here; its radius


def ch_f(z):
    """0 at the springings, 1 at the crown."""
    return max(0.0, 1.0 - (z / CH_SPRING_Z) ** 2)


def ch_top(z):
    return CH_SPRING_Y + CH_SPRING_DEPTH + (CH_CROWN_TOP - CH_SPRING_Y - CH_SPRING_DEPTH) * ch_f(z)


def ch_bot(z):
    return CH_SPRING_Y + (CH_CROWN_TOP - CH_CROWN_DEPTH - CH_SPRING_Y) * ch_f(z)


def ch_rib_x(z):
    """The ribs' distance from the axis: 7 m at the crown, 20 m at the springings."""
    return 7.0 + (CH_FOOT_X - 7.0) * (z / CH_SPRING_Z) ** 2


def ch_line(s):
    """The track's place at the chainage s, in metres to the right and ahead of the arch's middle, and its bend to the right (radians)."""
    if s <= CH_BEND:
        return 0.0, s, 0.0
    a = (s - CH_BEND) / CH_RADIUS
    return CH_RADIUS * (1.0 - math.cos(a)), CH_BEND + CH_RADIUS * math.sin(a), a


def ch_frame(s0, s1):
    """The chord of a stretch: its middle (latitude, longitude), its bearing, and (s, x) to its real axes, in the game's metres."""
    (ax, az, _), (bx, bz, _) = ch_line(s0), ch_line(s1)
    turn = round(math.degrees(math.atan2(bx - ax, bz - az)), 2)
    mx, mz = (ax + bx) / 2, (az + bz) / 2
    h, t = math.radians(CH_HEADING), math.radians(turn)
    mid = move(CH_LAT, CH_LON, mx * math.cos(h) + mz * math.sin(h), mz * math.cos(h) - mx * math.sin(h))

    def place(s, x):
        px, pz, a = ch_line(s)
        u, v = (px - mx) * GAME_SCALE + x * math.cos(a), (pz - mz) * GAME_SCALE - x * math.sin(a)
        return u * math.cos(t) - v * math.sin(t), u * math.sin(t) + v * math.cos(t)
    return mid, round((CH_HEADING + turn) % 360.0, 2), place


def ch_bar(m, mat, place, stations, x0, x1, y0, y1):
    """A bar along the track from x0 to x1 and y0 to y1, closed at its two ends only."""
    rings = [[(*place(s, x0), y0), (*place(s, x1), y0), (*place(s, x1), y1), (*place(s, x0), y1)] for s in stations]
    rings = [[(x, y, z) for x, z, y in r] for r in rings]
    for a, b in zip(rings, rings[1:]):
        c = tuple(math.fsum(p[i] for p in a + b) / 8 for i in range(3))
        for i in range(4):
            j = (i + 1) % 4
            m.face(mat, [a[i], a[j], b[j], b[i]], c)
    for ring, other in ((rings[0], rings[1]), (rings[-1], rings[-2])):
        m.face(mat, ring, tuple(math.fsum(p[i] for p in other) / 4 for i in range(3)))


def ch_block(m, mat, place, s, x0, x1, along, y0, y1, x2=None, x3=None, along1=None):
    """A block across the track at s, x0 to x1 and `along` metres long; x2, x3 and along1: its top's, when it tapers."""
    p = []
    for a, b, w, y in ((x0, x1, along, y0), (x0 if x2 is None else x2, x1 if x3 is None else x3, along if along1 is None else along1, y1)):
        for x, d in ((a, -w / 2), (b, -w / 2), (b, w / 2), (a, w / 2)):
            (qx, qz), (rx, rz) = place(s, x), place(s, x + 1.0)
            p.append((qx - (rz - qz) * d, y, qz + (rx - qx) * d))
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def ch_deck(m, place, s0, s1, stations):
    """The girder's concrete deck, the ballast, the track, the parapets with their railings, and the overhead line."""
    ch_bar(m, "concrete_light", place, stations, -CH_HALF, CH_HALF, CH_GIRDER_TOP - 0.6, CH_GIRDER_TOP)
    ch_bar(m, "gravel", place, stations, -2.6, 2.6, CH_GIRDER_TOP, CH_GIRDER_TOP + 0.5)
    sleepers(m, lambda s, x: (place(s, x)[0], CH_RAIL - 0.18, place(s, x)[1]), s0, s1)          # sleepers and 1676 mm rails (#988)
    for r in (-0.878, 0.878):
        ch_bar(m, "steel", place, stations, r - 0.04, r + 0.04, CH_RAIL - 0.18, CH_RAIL)
    for s in (-1, 1):
        x0, x1 = sorted((s * (CH_HALF - 0.3), s * CH_HALF))
        ch_bar(m, "paint_grey", place, stations, x0, x1, CH_GIRDER_TOP, CH_GIRDER_TOP + 1.2)
    # the overhead line's masts on the right-hand side, every 50 m from one piece to the next, and the contact wire
    for k in range(-8, 18):
        s = -25.0 + k * 50.0
        if s0 + 2.0 < s < s1 - 2.0:
            ch_block(m, "steel", place, s, 4.8, 5.3, 0.5, CH_GIRDER_TOP, CH_RAIL + 7.5)
            ch_block(m, "steel", place, s, 0.0, 5.3, 0.2, CH_RAIL + 6.6, CH_RAIL + 6.9)
    ch_bar(m, "iron", place, stations, -0.05, 0.05, CH_RAIL + 5.4, CH_RAIL + 5.5)


def ch_trestle(m, place, s, x0, y0, thick):
    """Two steel legs from (x0, y0) either side leaning in to the girder at x = 5, with ties and crossed bracing between them."""
    y1 = CH_GIRDER_BOT
    n = max(1, int(round((y1 - y0) / 24.0)))
    at = lambda k, e: (*place(s, e * (x0 + (5.0 - x0) * k / n)), y0 + (y1 - y0) * k / n)
    P = lambda k, e: (lambda q: (q[0], q[2], q[1]))(at(k, e))
    for e in (-1, 1):
        m.beam("paint_grey", P(0, e), P(n, e), thick)
    for k in range(1, n + 1):
        if k < n:
            m.beam("paint_grey", P(k, -1), P(k, 1), thick * 0.55)
        if n > 1:
            m.beam("paint_grey", P(k - 1, -1), P(k, 1), thick * 0.35)
            m.beam("paint_grey", P(k - 1, 1), P(k, -1), thick * 0.35)
    ch_block(m, "paint_grey", place, s, -5.0 - thick / 2, 5.0 + thick / 2, thick, y1 - 1.6, y1)


def chenab_real(m):
    mid, heading, place = ch_frame(-CH_ENDS, CH_ENDS)
    zz = lambda z: z * GAME_SCALE
    n = 24
    zs = [-CH_SPRING_Z + 2 * CH_SPRING_Z * k / n for k in range(n + 1)]
    for s in (-1, 1):
        for k, (za, zb) in enumerate(zip(zs, zs[1:])):
            xa, xb = s * ch_rib_x(za), s * ch_rib_x(zb)
            m.beam("paint_grey", (xa, ch_top(za), zz(za)), (xb, ch_top(zb), zz(zb)), 2.6)
            m.beam("paint_grey", (xa, ch_bot(za), zz(za)), (xb, ch_bot(zb), zz(zb)), 2.6)
            if (k % 2 == 0) == (k < n // 2):
                m.beam("paint_grey", (xa, ch_bot(za), zz(za)), (xb, ch_top(zb), zz(zb)), 1.3)
            else:
                m.beam("paint_grey", (xa, ch_top(za), zz(za)), (xb, ch_bot(zb), zz(zb)), 1.3)
        for z in zs[1:-1]:
            x = s * ch_rib_x(z)
            m.beam("paint_grey", (x, ch_bot(z), zz(z)), (x, ch_top(z), zz(z)), 1.0)
    for k, z in enumerate(zs[1:-1]):              # the bracing between the ribs
        x, w = ch_rib_x(z), ch_rib_x(zs[k + 2])
        m.beam("paint_grey", (-x, ch_top(z), zz(z)), (x, ch_top(z), zz(z)), 1.0)
        m.beam("paint_grey", (-x, ch_bot(z), zz(z)), (x, ch_bot(z), zz(z)), 1.0)
        if k < n - 2:
            for e in (-1, 1):
                m.beam("paint_grey", (-e * x, ch_top(z), zz(z)), (e * w, ch_top(zs[k + 2]), zz(zs[k + 2])), 0.6)
    # the foundations on the gorge's sides: a block under each rib's foot and the tallest pier between them, well into the rock
    for s in (-1, 1):
        ch_block(m, "concrete", place, s * (CH_SPRING_Z + 3.0), -26.0, 26.0, 20.0, CH_SPRING_Y - 62.0, CH_SPRING_Y)
        for e in (-1, 1):
            x0, x1 = sorted((e * (CH_FOOT_X - 4.5), e * (CH_FOOT_X + 4.5)))
            ch_block(m, "concrete", place, s * (CH_SPRING_Z + 5.0), x0, x1, 15.0, CH_SPRING_Y, CH_SPRING_Y + CH_SPRING_DEPTH + 2.0)
        ch_trestle(m, place, s * CH_SPRING_Z, 12.0, CH_SPRING_Y, 2.8)
    # the piers on the ribs, six to a side
    for k in range(-5, 6):
        z = k * CH_SPRING_Z / 6
        if CH_GIRDER_BOT - ch_top(z) < 4.0:
            continue
        ch_trestle(m, place, z, ch_rib_x(z), ch_top(z), 2.2)
    stations = [-CH_ENDS, CH_ENDS]
    ch_bar(m, "paint_grey", place, stations, -CH_HALF + 0.75, CH_HALF - 0.75, CH_GIRDER_BOT, CH_GIRDER_TOP - 0.6)
    ch_deck(m, place, -CH_ENDS, CH_ENDS, stations)


def ch_stations(s0, s1):
    """The cuts of a piece: its ends, its girders' change and, round the bend, every 12.5 m."""
    out = [s0] + [CH_VIADUCT] * (s0 < CH_VIADUCT < s1)
    if s1 > CH_BEND:
        n = 16
        out += [CH_BEND + (s1 - CH_BEND) * k / n for k in range(n)]
    return out + [s1]


def ch_approach_real(m, s0, s1, piers):
    """The approach on one side: its girder on tapering concrete piers, and the abutment at the bridge's end."""
    mid, heading, place = ch_frame(s0, s1)
    stations = ch_stations(s0, s1)
    deep = [s for s in stations if s <= CH_VIADUCT]
    ch_bar(m, "paint_grey", place, deep, -CH_HALF + 0.75, CH_HALF - 0.75, CH_GIRDER_BOT, CH_GIRDER_TOP - 0.6)
    if s1 > CH_VIADUCT:                            # the viaduct's two plate girders and their cross frames
        rest = [s for s in stations if s >= CH_VIADUCT]
        for e in (-1, 1):
            x0, x1 = sorted((e * 2.6, e * 4.0))
            ch_bar(m, "paint_grey", place, rest, x0, x1, ch_under(s1), CH_GIRDER_TOP - 0.6)
        n = int((s1 - CH_VIADUCT) // 10.0)
        for k in range(1, n):
            ch_block(m, "paint_grey", place, CH_VIADUCT + (s1 - CH_VIADUCT) * k / n, -2.6, 2.6, 0.4, ch_under(s1) + 0.8, CH_GIRDER_TOP - 1.4)
    ch_deck(m, place, s0, s1, stations)
    for s, foot in piers:
        top = ch_under(s) if s != CH_VIADUCT else CH_GIRDER_BOT
        w = 3.4 + (top - foot) * 0.02
        ch_block(m, "concrete", place, s, -w, w, 3.2 + (top - foot) * 0.035, foot, top - 1.8, -3.4, 3.4, 3.2)
        ch_block(m, "concrete", place, s, -5.2, 5.2, 3.8, top - 1.8, top)
        if s == CH_VIADUCT:                        # the shallower girder's seat
            ch_block(m, "concrete", place, s + 1.1, -4.4, 4.4, 1.6, top, ch_under(s + 1.0))
    a, inward = (s1, -1) if s0 > 0 else (s0, 1)     # the abutment, a block in the hillside
    under = ch_under(a)
    ch_block(m, "concrete", place, a + inward * 5.0, -CH_HALF, CH_HALF, 10.0, under - 24.0, under)
    for e in (-1, 1):
        x0, x1 = sorted((e * (CH_HALF - 0.6), e * (CH_HALF - 0.05)))
        ch_block(m, "concrete", place, a + inward * 4.0, x0, x1, 8.0, under, CH_GIRDER_TOP - 0.6)
    ch_block(m, "concrete", place, a + inward * 0.4, -CH_HALF + 0.6, CH_HALF - 0.6, 0.6, under, CH_GIRDER_TOP - 0.6)


def ch_under(s):
    """The girder's underside: 5.5 m deep to the end of the arch's part, 3.4 m on the viaduct."""
    return CH_GIRDER_BOT if s <= CH_VIADUCT else CH_GIRDER_TOP - 4.0


def chenab_build(m):
    chenab_real(m)
    finish(m, CHENAB_ID)


CH_LAT2, CH_LON2 = game_origin((CH_LAT, CH_LON), origin_at(chenab_build, CHENAB_ID, CH_LAT, CH_LON, CH_HEADING))


@landmark(
    CHENAB_ID, "Chenab Bridge",
    "The steel arch that carries the Katra to Banihal railway over the Chenab gorge near Reasi, opened in 2025: the track runs "
    "359 m above the river bed, the highest railway arch in the world, on a girder held by columns standing on the two ribs of "
    "the arch, which spans 467 m. One track of 1676 mm gauge, electrified at 25 kV. The model is a stylised mass from the published overall "
    "dimensions, not a replica.",
    "Chenab Bridge",
    dict(latitude=CH_LAT2, longitude=CH_LON2, heading_deg=CH_HEADING, osm="way/973116007"),
    structure=dict(datum="sea"))
def chenab_bridge(m):
    chenab_build(m)


def ch_tables(light_id, s0, s1, solids):
    """The clearance and the track of a piece. solids: (chainage, x, half across, half along, top)."""
    place = ch_frame(s0, s1)[2]
    at = lambda s, x: game_xz(light_id, *place(s, x))
    boxes = []
    for s, x, hw, hd, top in solids:
        gx, gz = at(s, x)
        boxes.append((gx, gz, hw, hd, top))
    stations = ch_stations(s0, s1)
    deck = [(*at(s, 0.0), CH_GIRDER_BOT) for s in stations]
    rail = [(at(s, 0.0)[0], CH_RAIL, at(s, 0.0)[1]) for s in stations]
    straight = s1 <= CH_BEND
    return "\n".join([
        "[clearance]",
        f"solids = {rows(boxes)}",
        f"deck = {rows([(z, y) for _, z, y in deck] if straight else deck)}",
        f"deck_half_width_m = {num(CH_HALF)}",
        f"deck_x = {num(at(0.0, 0.0)[0]) if straight else '0.0'}",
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


def chenab_solids():
    solids = []
    for s in (-1, 1):
        solids.append((s * CH_SPRING_Z, 0.0, 13.5, 2.0, CH_GIRDER_BOT))
        solids.append((s * (CH_SPRING_Z + 3.0), 0.0, 26.0, 10.0, CH_SPRING_Y + CH_SPRING_DEPTH))
    for k in range(12):                           # the arch, in twelve boxes
        za = -CH_SPRING_Z + 2 * CH_SPRING_Z * k / 12
        zb = za + 2 * CH_SPRING_Z / 12
        solids.append(((za + zb) / 2, 0.0, max(ch_rib_x(za), ch_rib_x(zb)) + 1.5, (zb - za) / 2, max(ch_top(za), ch_top(zb))))
    return solids


EXTRA[CHENAB_ID] = ch_tables(CHENAB_ID, -CH_ENDS, CH_ENDS, chenab_solids())


def ch_approach(pid, name, description, s0, s1, piers, osm):
    mid, heading, _ = ch_frame(s0, s1)

    def full(m):
        ch_approach_real(m, s0, s1, piers)
        finish(m, pid)

    lat, lon = game_origin(mid, origin_at(full, pid, mid[0], mid[1], heading))
    end = s1 - 5.0 if s0 > 0 else s0 + 5.0
    EXTRA[pid] = ch_tables(pid, s0, s1, [(s, 0.0, 5.2, 3.0, ch_under(s)) for s, _ in piers] + [(end, 0.0, CH_HALF, 5.0, ch_under(end))])
    landmark(pid, name, description + " The model is a stylised mass from the published overall dimensions, not a replica.",
             "Chenab Bridge", dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), structure=dict(datum="sea"))(full)


ch_approach(f"{CHENAB_ID}-bakkal", "Chenab Bridge, Bakkal side",
            "The south-eastern end of the Chenab Bridge near Reasi (2025): the last three spans before the arch, of 55, 65 and 65 m, "
            "from the hillside at Bakkal out over the gorge.", CH_START, -CH_ENDS, CH_PIERS_SE, "way/1370424940")
ch_approach(f"{CHENAB_ID}-kauri", "Chenab Bridge, Kauri side",
            "The north-western end of the Chenab Bridge near Reasi (2025): two spans of 65 and 55 m beside the arch and the viaduct of "
            "530 m after them, eleven spans on concrete piers that bend to the right on their way to Kauri.",
            CH_ENDS, CH_END, CH_PIERS_NW, "way/973116006")

SITES[CHENAB_ID] = {
    "name": "Chenab Bridge", "real_name": "Chenab Bridge", "main": CHENAB_ID,
    "description": "The highest railway arch in the world, over the Chenab gorge in Jammu and Kashmir, as one landmark: the steel arch "
                   "and the viaducts that bring the track to it, 1,315 m from end to end.",
    "pieces": [f"{CHENAB_ID}-bakkal", CHENAB_ID, f"{CHENAB_ID}-kauri"], "ground": None}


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
