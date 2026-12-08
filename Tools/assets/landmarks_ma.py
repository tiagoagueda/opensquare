#!/usr/bin/env python3
"""Generates the base game's landmarks of Morocco.

    python3 Tools/assets/landmarks_ma.py [--list]

core.landmarks-ma: unique landmarks that stand for real structures in Morocco, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries
228, 229 and 295, issue #918). One pack for the country (it has three entries; the first two were in
core.landmarks-north-africa before, under the same asset ids), built as landmarks_north_europe.py is; the models are
original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026; "estimated" is chosen here for the model and is in neither source; "stylised" is the model's
simplification):

- Hassan II Mosque, Casablanca (1993; rights: see below). Wikidata Q41346 gives no height or size. OSM relation 6002963
  (type building) and its parts: the outline (relation 12679400) 267.8 m east to west by 180.9 m, with a courtyard;
  the prayer hall (way 416471474) 204 by 103 m, height 27; the courtyard's ring of buildings to the south (way
  57853969) and the rounded block to the east (way 118173667), both height 15; the minaret (way 416251743) a square of
  24.8 m set at 45 degrees to the hall, height 172, and its lantern (way 416251746), a square of 17 m from 172 to 190.
  The model draws those outlines (the hall as a rectangle, the ring as four blocks, the east block as a box and a drum)
  to those heights, so the minaret's top is at 190 m (OSM; the height usually quoted for the minaret is more, see the
  open questions of issue #918). The outlines' axes run 2.5 degrees east of north: that is the heading, +Z north
  towards the ocean; the origin is the middle of the model's bounds. The plan is not symmetric, so the model is drawn in
  real axes and mirrored for the game. Stylised or estimated: the hall's walls (23 m) under a green tiled roof to the
  27 m (its colour is stylised), the bands of the minaret, the cornices; the open courtyard and the esplanade are not
  drawn. OSM's opening_hours (10:00 to 22:00 every day) are the attraction's hours; its ticket (13 euros) and capacity
  are estimates.
  RIGHTS: designed by Michel Pinseau, who died in 1999 (Wikidata), so the design may still be protected; the model is a
  few plain white masses, a green roof and a square tower within the published overall dimensions (the OSM outlines and
  heights), not a replica; the owner must do the rights check before release.
- Koutoubia Mosque, Marrakesh (1147). Wikidata Q1137533: height 68 m, width 12.5 m (the minaret). OSM relation 12255861
  (the outline, 94.5 by 65.7 m, its long side running 68 degrees, with the courtyard and a small court as inner rings)
  and its building parts mapped in detail: 17 naves running towards the qibla wall, 10 m high under hipped roofs (the
  central nave 11 m), the transept along the qibla wall at 13 m with five cupolas at 14.5 m, an arcade 9 m high on
  the courtyard's far side, an annex 9 m high outside the qibla wall; the minaret (way 364034893) 62 m with the parapet,
  its lantern (way 364034894) from 62 to 69 m and the lantern's dome (way 364041064) to 71 m. Heights come from
  Wikidata (issue #918): the model's top is Wikidata's 68 m, not OSM's 71 m, so the minaret's OSM heights (parapet,
  lantern, dome) are drawn scaled by 68/71 (the parapet at 59.4 m, the lantern 59.4 to 66.1 m, the dome to 68 m); the
  prayer hall keeps OSM's heights, which Wikidata does not give. The model draws the OSM parts; the minaret is
  Wikidata's 12.5 m square on the lantern's centre (OSM's outline of the shaft, 13 by 14.7 m, takes in the wall it stands
  against). The naves run towards the qibla wall, bearing 158 degrees: that is the heading, +Z towards the qibla wall;
  the origin is the middle of the model's bounds. Not symmetric (the minaret stands at a corner): drawn in real axes and
  mirrored. Colours from OSM's building:colour and roof:colour (#C0A699 walls, #D9BEA3 roofs). Stylised: the minaret's
  panels of windows and its merlons, the roofs' pitch (OSM's roof:height), the arcade's slanted plan; the finial on the
  dome and the gardens are not drawn. The attraction (free, outdoor, its hours and capacity) is estimated.
- Hassan Tower, Rabat (begun 1190, never finished). Wikidata Q579331 (inception 1190) gives no height or size, so the
  height is OSM's: way 253426261 (building, man_made=tower, tower:type=minaret, height 44, building:material limestone,
  building:colour #8b4513, tourism=attraction), a square of 15.6 m whose sides run at bearings 66 and 156 degrees. The
  model is that square to 44 m, the unfinished flat top with a low parapet; +Z faces bearing 156 (one face), the origin
  is the square's middle; symmetric, so the mirror changes nothing. Stylised: the faces' blind arcades and their small
  windows, the plinth. The esplanade with the unfinished mosque's column stumps round it is not drawn (it is not mapped
  in OSM as a structure). The attraction (free, outdoor, always open, its capacity) is estimated.

Not built here: none of this pack's entries (Bab Mansour, 296, is not starred).

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); all three are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-ma/ the same
way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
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
SCRIPT = "landmarks_ma.py"

PACK_ID = "core.landmarks-ma"
PACK = dict(
    name="Landmarks of Morocco",
    description="Unique landmarks of Morocco at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Morocco, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R
RIGHTS_NOTE = " The model is a stylised mass from the published overall dimensions, not a replica."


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


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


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


def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def grown(pts, k):
    """A convex polygon scaled by k about the middle of its corners."""
    cx = sum(p[0] for p in pts) / len(pts)
    cz = sum(p[1] for p in pts) / len(pts)
    return [(cx + (x - cx) * k, cz + (z - cz) * k) for x, z in pts]


# =============================================================================
# Hassan II Mosque, Casablanca (rights: model stylised from published overall dimensions only)
# =============================================================================

HASSAN_ID = "hassan-ii-mosque"
HASSAN_H = 190.0               # OSM way 416251746: the minaret's lantern, 172 to 190 m
HASSAN_HEADING = 2.5           # the outlines' axes
HAS_LAT, HAS_LON = 33.6082268, -7.6323991     # relation 12679400 outline: bounding box middle; the plan is drawn about it
# Metres right (real x, east-ish) and forward (z, north-ish) of that point, in the outlines' axes (OSM).
HAS_HALL = (-134.4, 69.5, -18.6, 84.2)        # way 416471474, height 27
HAS_RING = [                                  # way 57853969, height 15: the four sides round the courtyard
    [(-99.6, -61.8), (-86.5, -49.0), (-88.3, -17.6), (-96.7, -17.6)],
    [(-99.6, -61.8), (-36.8, -92.8), (-36.6, -77.0), (-86.5, -49.0)],
    [(-36.8, -92.8), (25.6, -56.5), (14.5, -48.3), (-36.6, -77.0)],
    [(14.5, -48.3), (25.6, -56.5), (24.0, -19.2), (15.0, -19.1)],
]
HAS_EAST = (68.7, 90.5, -11.1, 75.1)          # way 118173667, height 15: a box and the drum of its rounded east end
HAS_DRUM = (90.5, 32.0, 42.8, 43.1)
HAS_MINARET = [(-36.1, -44.4), (-17.6, -26.3), (-34.3, -9.3), (-52.8, -27.3)]    # way 416251743, to 172 m
HAS_LANTERN = [(-36.2, -38.3), (-23.6, -26.3), (-35.0, -14.3), (-47.6, -26.3)]   # way 416251746, 172 to 190 m


def hassan_real(m):
    x0, x1, z0, z1 = HAS_HALL
    # The prayer hall: white walls to 23 m, a band of green tiles, a hipped green roof to the 27 m.
    m.box("whitewash", x0, x1, 0.0, 23.0, z0, z1)
    m.box("glass", x0 - 0.1, x1 + 0.1, 4.0, 14.0, z1 - 60.0, z1 + 0.1)          # the arched windows, as a band
    m.box("copper_green", x0 - 0.4, x1 + 0.4, 21.5, 23.0, z0 - 0.4, z1 + 0.4)
    m.mansard("copper_green", x0, x1, z0, z1, 23.0, 4.0, 14.0)
    # The courtyard's ring and the east block, 15 m.
    for quad in HAS_RING:
        poly_prism(m, "whitewash", quad, 0.0, 14.0)
        poly_prism(m, "copper_green", quad, 14.0, 15.0)
    ex0, ex1, ez0, ez1 = HAS_EAST
    m.box("whitewash", ex0, ex1, 0.0, 14.0, ez0, ez1)
    m.box("copper_green", ex0, ex1, 14.0, 15.0, ez0, ez1)
    cx, cz, rx, rz = HAS_DRUM
    m.frustum("whitewash", cx, cz, rx, rx, 0.0, 14.0, seg=18, rz0=rz, rz1=rz)
    m.frustum("copper_green", cx, cz, rx, rx, 14.0, 15.0, seg=18, rz0=rz, rz1=rz)
    # The minaret, a square at 45 degrees to the hall: bands of green tiles, a cornice, then the lantern.
    poly_prism(m, "render_cream", HAS_MINARET, 0.0, 170.0)
    for y in (30.0, 60.0, 90.0, 120.0, 150.0):
        poly_prism(m, "copper_green", grown(HAS_MINARET, 1.02), y, y + 8.0)
    poly_prism(m, "copper_green", grown(HAS_MINARET, 1.06), 170.0, 172.0)
    poly_prism(m, "render_cream", HAS_LANTERN, 172.0, 186.0)
    poly_prism(m, "copper_green", grown(HAS_LANTERN, 1.02), 178.0, 184.0)
    poly_prism(m, "copper_green", grown(HAS_LANTERN, 1.05), 186.0, HASSAN_H)
    nx, nz = HAS_LANTERN[2]
    beacon(HASSAN_ID, m, nx, 184.5, nz + 0.6)


def hassan_build(m):
    hassan_real(m)
    finish(m, HASSAN_ID)


HAS_LAT2, HAS_LON2 = origin_at(hassan_build, HASSAN_ID, HAS_LAT, HAS_LON, HASSAN_HEADING)


@landmark(
    HASSAN_ID, "Hassan II Mosque",
    "Casablanca's great mosque by the Atlantic, finished in 1993: a prayer hall about 200 by 100 m under a green roof, "
    "a ring of buildings round its courtyard, and a square minaret rising to a lantern 190 m above the ground."
    + RIGHTS_NOTE,
    "Hassan II Mosque",
    dict(latitude=HAS_LAT2, longitude=HAS_LON2, heading_deg=HASSAN_HEADING, osm="relation/6002963"),
    storeys=2, jobs=80, basement_levels=1, depth_m=6.0)
def hassan_ii(m):
    hassan_build(m)


EXTRA[HASSAN_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 4000", "open = 10", "close = 22", 'days = "daily"',
    "ticket = 13", "stay = 75", "outdoor = false"])


# =============================================================================
# Koutoubia Mosque, Marrakesh
# =============================================================================

KOUTOUBIA_ID = "koutoubia-mosque"
KOUTOUBIA_H = 68.0             # Wikidata (OSM way 364041064 puts the lantern's dome at 69 to 71 m)
KOU_K = KOUTOUBIA_H / 71.0      # the minaret's OSM heights scaled so its top is Wikidata's
KOUTOUBIA_HEADING = 158.0      # towards the qibla wall, along the naves
KOU_LAT, KOU_LON = 31.6237420, -7.9935583     # relation 12255861 outline: bounding box middle; the plan is drawn about it
KOU_WIDTH = 12.5               # Wikidata: the minaret's width
KOU_MINARET = (-38.9, -25.75)  # the lantern's centre (OSM way 364034894)
# Metres right (real x) and forward (z, towards the qibla wall) of that point (OSM building parts): x0, x1, z0, z1,
# height and roof height.
KOU_NAVES = [
    (-44.5, -37.6, -18.7, 25.9, 10.0, 1.0), (-37.6, -31.9, -18.9, 25.9, 10.0, 1.0),
    (-31.9, -27.4, -25.2, 25.8, 10.0, 1.0), (-27.4, -21.8, -25.4, 25.8, 10.0, 1.0),
    (-21.8, -16.9, -4.2, 25.7, 10.0, 1.0), (-16.9, -11.8, -4.2, 25.7, 10.0, 1.0),
    (-11.8, -6.7, -4.1, 25.6, 10.0, 1.0), (-6.7, -1.6, -4.1, 25.6, 10.0, 1.0),
    (-1.6, 4.6, -4.0, 25.5, 11.0, 2.0),
    (4.6, 9.9, -4.0, 25.5, 10.0, 1.0), (9.9, 15.3, -4.0, 25.5, 10.0, 1.0),
    (15.3, 20.45, -3.9, 25.4, 10.0, 1.0), (20.45, 25.35, -3.9, 25.4, 10.0, 1.0),
    (25.35, 30.7, -26.8, 25.3, 10.0, 1.0), (30.7, 36.0, -26.2, 25.3, 10.0, 1.0),
    (36.0, 41.1, -25.7, 25.2, 10.0, 1.0), (41.1, 46.8, -25.2, 25.2, 10.0, 1.0),
]
KOU_TRANSEPT = [(-36.5, -22.5), (-16.8, -1.6), (4.6, 19.8), (26.1, 40.6)]          # 13 m, roof 2 m; z 25.4 to 32.4
KOU_CUPOLAS = [(-43.1, -36.5), (-22.5, -16.8), (-1.6, 4.6), (19.8, 26.1), (40.6, 46.8)]   # 14.5 m, roof 1.5 m
KOU_ARCADE = [(-23.5, -32.1), (25.35, -26.8), (25.35, -23.6), (-23.5, -23.6)]      # 9 m, flat (way 902371323)
KOU_ANNEX = (46.8, 49.3, -14.3, 27.4)                                                # 9 m (ways 902371318 to 902371322)


def koutoubia_real(m):
    wall, roof, trim = "render_pink", "render_cream", "brick_red"
    for x0, x1, z0, z1, h, rise in KOU_NAVES:
        m.box(wall, x0, x1, 0.0, h - rise, z0, z1)
        m.gable_roof(roof, x0, x1, z0, z1, h - rise, rise, along="z", hip=min(rise, (x1 - x0) / 2))
    for x0, x1 in KOU_TRANSEPT:
        m.box(wall, x0, x1, 0.0, 11.0, 25.4, 32.4)
        m.gable_roof(roof, x0, x1, 25.4, 32.4, 11.0, 2.0, along="x", hip=2.0)
    for x0, x1 in KOU_CUPOLAS:
        m.box(wall, x0, x1, 0.0, 13.0, 25.4, 32.4)
        m.pyramid_roof(roof, x0, x1, 25.4, 32.4, 13.0, 1.5)
    poly_prism(m, wall, KOU_ARCADE, 0.0, 9.0)
    x0, x1, z0, z1 = KOU_ANNEX
    m.box(wall, x0, x1, 0.0, 9.0, z0, z1)
    # The minaret: Wikidata's 12.5 m square to the parapet (OSM's 62 m, scaled), panels of windows on each face, merlons.
    k = KOU_K
    cx, cz = KOU_MINARET
    h = KOU_WIDTH / 2
    m.box(wall, cx - h, cx + h, 0.0, 60.5 * k, cz - h, cz + h)
    m.box(trim, cx - h - 0.15, cx + h + 0.15, 58.5 * k, 60.5 * k, cz - h - 0.15, cz + h + 0.15)
    for y in (14.0, 26.0, 38.0, 48.0):
        for s in (-1, 1):
            m.box("window", cx - 2.0, cx + 2.0, y * k, (y + 6.0) * k, cz + s * h - 0.1, cz + s * h + 0.1)
            m.box("window", cx + s * h - 0.1, cx + s * h + 0.1, y * k, (y + 6.0) * k, cz - 2.0, cz + 2.0)
    step = KOU_WIDTH / 6
    for i in range(6):
        a = cx - h + step * (i + 0.5)
        b = cz - h + step * (i + 0.5)
        for s in (-1, 1):
            m.cbox(wall, a, cz + s * (h - 0.4), 1.2, 0.8, 60.5 * k, 62.0 * k)
            m.cbox(wall, cx + s * (h - 0.4), b, 0.8, 1.2, 60.5 * k, 62.0 * k)
    # The lantern (OSM: 62 to 69 m) and its dome (to 71 m), scaled so the top is Wikidata's 68 m.
    m.box(wall, cx - 3.8, cx + 3.8, 62.0 * k, 69.0 * k, cz - 3.9, cz + 3.9)
    m.box(trim, cx - 3.95, cx + 3.95, 67.5 * k, 69.0 * k, cz - 4.05, cz + 4.05)
    m.frustum(roof, cx, cz, 2.8, 2.2, 69.0 * k, 70.0 * k, seg=12)
    m.frustum(roof, cx, cz, 2.2, 0.0, 70.0 * k, KOUTOUBIA_H, seg=12)


def koutoubia_build(m):
    koutoubia_real(m)
    finish(m, KOUTOUBIA_ID)


KOU_LAT2, KOU_LON2 = origin_at(koutoubia_build, KOUTOUBIA_ID, KOU_LAT, KOU_LON, KOUTOUBIA_HEADING)


@landmark(
    KOUTOUBIA_ID, "Koutoubia Mosque",
    "Marrakesh's great mosque, begun in 1147: a prayer hall of 17 naves under low hipped roofs running to the qibla "
    "wall, a courtyard, and the square minaret, 12.5 m wide, whose lantern and dome rise to 68 m over the gardens "
    "beside it.",
    "Koutoubia Mosque",
    dict(latitude=KOU_LAT2, longitude=KOU_LON2, heading_deg=KOUTOUBIA_HEADING, osm="relation/12255861"),
    storeys=1, jobs=15, basement_levels=0, depth_m=3.0)
def koutoubia(m):
    koutoubia_build(m)


EXTRA[KOUTOUBIA_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 3000", "stay = 30", "outdoor = true"])


# =============================================================================
# Hassan Tower, Rabat
# =============================================================================

HT_ID = "hassan-tower"
HT_H = 44.0                    # OSM way 253426261 (Wikidata gives no height)
HT_HALF = 7.8                  # the OSM square, 15.6 m
HT_HEADING = 156.0             # one face; the sides run at 66 and 156 degrees
HT_LAT, HT_LON = 34.0241355, -6.8227884      # the square's middle


def hassan_tower_real(m):
    stone, panel = "brick_brown", "render_ochre"
    h = HT_HALF
    # A low plinth, the square shaft to the unfinished top, a low parapet round it.
    m.box(panel, -h - 0.6, h + 0.6, 0.0, 0.8, -h - 0.6, h + 0.6)
    m.box(stone, -h, h, 0.8, HT_H - 1.0, -h, h)
    for x0, x1, z0, z1 in ((-h, h, -h, -h + 0.6), (-h, h, h - 0.6, h), (-h, -h + 0.6, -h, h), (h - 0.6, h, -h, h)):
        m.box(stone, x0, x1, HT_H - 1.0, HT_H, z0, z1)
    m.box(panel, -h + 0.6, h - 0.6, HT_H - 1.2, HT_H - 1.0, -h + 0.6, h - 0.6)
    # Each face: two tiers of blind arcades (stylised panels a little proud of the wall), a band, small windows.
    for s in (-1, 1):
        proud, glass, band = sorted((s * h, s * (h + 0.15))), sorted((s * h, s * (h + 0.05))), sorted((s * h, s * (h + 0.2)))
        for y0, y1, w in ((18.0, 26.0, 9.0), (30.0, 40.0, 11.0)):
            m.box(panel, -w / 2, w / 2, y0, y1, *proud)
            m.box(panel, *proud, y0, y1, -w / 2, w / 2)
        for y in (6.0, 12.0):
            m.box("window", -0.6, 0.6, y, y + 2.0, *glass)
            m.box("window", *glass, y, y + 2.0, -0.6, 0.6)
        m.box(panel, -h - 0.2, h + 0.2, 28.0, 28.8, *band)
        m.box(panel, *band, 28.0, 28.8, -h, h)


def hassan_tower_build(m):
    hassan_tower_real(m)
    finish(m, HT_ID)


HT_LAT2, HT_LON2 = origin_at(hassan_tower_build, HT_ID, HT_LAT, HT_LON, HT_HEADING)


@landmark(
    HT_ID, "Hassan Tower",
    "The minaret of a great mosque begun in Rabat in 1190 and never finished: a square tower of red-brown stone, 15.6 m "
    "a side, left at 44 m, its faces carved with blind arcades.",
    "Hassan Tower",
    dict(latitude=HT_LAT2, longitude=HT_LON2, heading_deg=HT_HEADING, osm="way/253426261"),
    storeys=1, jobs=5, basement_levels=0, depth_m=3.0)
def hassan_tower(m):
    hassan_tower_build(m)


EXTRA[HT_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1500", "open = 0", "close = 24", 'days = "daily"',
    "stay = 30", "outdoor = true"])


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
