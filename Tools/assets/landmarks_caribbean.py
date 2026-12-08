#!/usr/bin/env python3
"""Generates the base game's landmarks of the Caribbean.

    python3 Tools/assets/landmarks_caribbean.py [--list]

core.landmarks-caribbean: unique landmarks that stand for real structures in the Caribbean, each placeable once per map
([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it where it
stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the
backlog (entries 270, 273, 275 and 277). One pack for the region, one generator, built as landmarks_north_europe.py is;
the models are original and stylised, true to the scale of the figures below, never traced from drawings or
photographs. Names: the English name, the real name as the place writes it in the Latin script.

Figures and where they come from: Wikidata (read through the query service on 8 December 2026) and OpenStreetMap (the
objects named below, read with the OpenStreetMap API on 8 December 2026). Nothing here is from memory. A figure marked
"estimated" is in no source; structural detail (how many tiers, sentry boxes, pontoons, openings) is stylised. Heights
are Wikidata's where it has one; none of these four has one in Wikidata or OSM, so every height here is an estimate.

- Castillo San Felipe del Morro, San Juan, Puerto Rico (begun 1539; Wikidata Q550502). OSM: way 561634537
  (historic=castle, castle_type=fortress, building:levels 2, tourism=attraction), the fortress's outline, 199.9 by
  176.0 m with its long axis on 103.2 degrees (the heading, towards the landward main entrance, node 741560515); the
  lighthouse inside it, node 4124264489 (Faro Castillo del Morro, a major light, its focal plane 169 ft, 51.5 m,
  above the sea: the headland under the fort is not modelled, the model stands on the ground at its origin). The
  National Historic Site's gate shuts at 5 pm (node 10958225226's description): the attraction closes at 17.
  Estimated: the walls' height (two levels, 12 m) and the parapet, the sentry boxes (six, at salient corners), the
  lighthouse tower's size and height (to 26 m above the fort's foot), the colours, the opening hour (9), the ticket (10),
  the capacity and the stay. The operator is the National Park Service (the protected area, relation 9489434): the
  owner is "state". Not symmetric: drawn in real-world axes and mirrored for the game.
- Citadelle Laferrière, Milot, Haiti (1820; Wikidata Q206194). OSM: way 220820148 (historic=fort, tourism=attraction,
  "Citadelle Laferrière"), the fortress's outline, 193.0 by 102.0 m with its long axis on 28.09 degrees (the heading,
  an interpretation: the plan has no single front); the site relation 2899135 (Wikidata's object) holds two outlying
  ruins south of it (ways 183741406 and 183741402, the Batterie de Ramiers' site), which are not drawn. Estimated: the
  walls' height (30 m) and the parapet, the gun ports (rows at 10, 16 and 22 m), the colours, the attraction's hours,
  ticket (10), capacity and stay; the owner is taken as the state. Not symmetric: drawn in real-world axes and
  mirrored for the game.
- Queen Emma Bridge, Willemstad, Curaçao (1888; Wikidata Q182945, "pontoon swing bridge over St. Anna Bay"). OSM: way
  894738774 (man_made=bridge, bridge:movable=swing, material=wood, tourism=attraction), its outline 152.6 by 10.9 m on
  132.17 degrees; the way on it, 30410363 (highway=pedestrian, bicycle=yes, segregated=no, surface=wood, lit=yes),
  152.6 m from end to end on 132.13 degrees (the heading, its node order): one path deck core.shared-path, walking and
  cycling sharing it. The 12 m fixed span at its north-west end (way 711130267, bridge=yes) is an approach and is not
  built: it will be built in the game by snapping an ordinary bridge to the deck's end (#925). The swing that opens
  it to ships is not modelled. Estimated: the deck's level (1.5 m above the sea), the pontoons (sixteen, 2 m deep
  from 1.2 m under the water), the railings, the lamps (every 10 m each side, from lit=yes), the attraction's capacity
  and stay (free, open all day). Symmetric about its axis.
- Havana Cathedral (1777; Wikidata Q15043487: 34 m long, 36 m wide). OSM: way 23870813 ("Catedral de San Cristobal de
  La Habana", building=cathedral, 3 levels, roof colour red, opening_hours Mo-Fr 09:00-16:30; Sa, Su 09:00-12:00), its
  outline 33.3 m across the front by 53.1 m deep (OSM's plan is used; Wikidata's 34 m long and 36 m wide disagree
  with it); the two bell towers (ways
  393306146 and 393306147, 9.0 by 5.2 m and 6.5 by 4.8 m, 5 levels) and the dome (way 393306148, 14.8 m across, 5
  levels). The front faces the Plaza de la Catedral (way 36978157) to the south: the heading, 156.4, is square to the
  line between the towers. Estimated: every height (the eaves 15 m, the front's crest 21 m, the towers 28 m with their
  caps to 31 m, the dome 25 m with its lantern to 28 m), the doorways, the colours, the capacity and the stay; entry is
  taken as free. OSM's weekend hours (to 12:00) are not drawn: the attraction keeps the weekday hours daily. Not
  symmetric (the towers differ): drawn in real-world axes and mirrored for the game.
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

PACK_ID = "core.landmarks-caribbean"
PACK = dict(
    name="Landmarks of the Caribbean",
    description="Unique landmarks of the Caribbean at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the Caribbean islands, placed once per map, at their real place on real maps.",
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


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
        return fn
    return wrap


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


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


# ---- outlines (as in landmarks_north_europe.py) -------------------------------------------------------------------

def en_xz(pts, heading):
    """East and north metres to the model's real axes: +Z the heading, +X a right angle clockwise from it."""
    h = math.radians(heading)
    return [(round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)) for e, n in pts]


def signed_area(pts):
    n = len(pts)
    return sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2


def triangulate(pts):
    """Ear clipping of a simple polygon (x, z points): triples of indices, counter-clockwise."""
    n = len(pts)
    order = list(range(n))
    if signed_area(pts) < 0:
        order.reverse()

    def cross(a, b, c):
        return (pts[b][0] - pts[a][0]) * (pts[c][1] - pts[a][1]) - (pts[b][1] - pts[a][1]) * (pts[c][0] - pts[a][0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = order[k - 1], order[k], order[(k + 1) % len(order)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(i not in (a, b, c) and cross(a, b, i) >= 0 and cross(b, c, i) >= 0 and cross(c, a, i) >= 0 for i in order):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            break
    if len(order) == 3:
        tris.append(tuple(order))
    return tris


def outward(pts, i):
    """The outward unit normal (x, z) of the edge from point i to the next."""
    p, q = pts[i], pts[(i + 1) % len(pts)]
    dx, dz = q[0] - p[0], q[1] - p[1]
    length = math.hypot(dx, dz)
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    return sign * dz / length, sign * -dx / length


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top (the roof material, else mat)."""
    n = len(pts)
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        if math.hypot(q[0] - p[0], q[1] - p[1]) < 1e-6:
            continue
        ox, oz = outward(pts, i)
        centre = ((p[0] + q[0]) / 2 - ox, (y0 + y1) / 2, (p[1] + q[1]) / 2 - oz)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)
    for a, b, c in triangulate(pts):
        cx = (pts[a][0] + pts[b][0] + pts[c][0]) / 3
        cz = (pts[a][1] + pts[b][1] + pts[c][1]) / 3
        m.face(roof or mat, [(pts[k][0], y1, pts[k][1]) for k in (a, b, c)], (cx, y1 - 1.0, cz))


def openings(m, mat, pts, y0, y1, step, width, min_edge=8.0):
    """Dark openings (gun ports, windows) on the walls of an outline: one every `step` metres along each edge longer
    than min_edge, `width` wide, from y0 to y1, just proud of the wall."""
    for i in range(len(pts)):
        p, q = pts[i], pts[(i + 1) % len(pts)]
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        if length < min_edge:
            continue
        ox, oz = outward(pts, i)
        ux, uz = (q[0] - p[0]) / length, (q[1] - p[1]) / length
        count = max(1, int((length - 2.0) // step))
        for k in range(count):
            t = length * (k + 0.5) / count
            cx, cz = p[0] + ux * t + ox * 0.05, p[1] + uz * t + oz * 0.05
            a = (cx - ux * width / 2, cz - uz * width / 2)
            b = (cx + ux * width / 2, cz + uz * width / 2)
            m.face(mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])],
                   (cx - ox, (y0 + y1) / 2, cz - oz))


def sentry_box(m, x, z, y):
    """A round stone sentry box (garita) on a wall's corner: its drum and domed cap."""
    m.frustum("render_cream", x, z, 1.1, 1.1, y, y + 2.4, seg=8)
    m.frustum("concrete_dark", x, z, 1.12, 1.12, y + 0.9, y + 1.6, seg=8)
    m.frustum("render_cream", x, z, 1.3, 0.2, y + 2.4, y + 3.6, seg=8)


def attraction(lines):
    return "\n".join(["[attraction]", 'kind = "landmark"', 'points = "auto"'] + lines + [""])


# =============================================================================
# Castillo San Felipe del Morro, San Juan (begun 1539)
# =============================================================================

MORRO_ID = "castillo-san-felipe-del-morro"
MORRO_LAT, MORRO_LON = 18.4707691, -66.1241714     # the middle of the outline's bounding rectangle (OSM way 561634537)
MORRO_HEADING = 103.2                              # the outline's long axis, towards the landward entrance
MORRO_WALL = 12.0                                  # estimated: two levels (OSM building:levels)
# The outline (OSM way 561634537), east and north metres from the middle.
MORRO_PLAN = [(-26.40, -83.92), (-9.44, -77.91), (14.41, -90.86), (29.48, -47.54), (9.90, -32.47), (27.14, -12.20),
              (28.36, -10.10), (30.22, -8.05), (31.88, -5.99), (30.94, -5.32), (45.62, 10.86), (65.41, -6.59),
              (105.91, 13.92), (80.23, 36.12), (80.95, 57.74), (83.99, 63.03), (87.70, 69.80), (77.08, 72.29),
              (70.65, 72.64), (70.39, 64.13), (54.53, 62.66), (23.54, 64.99), (14.49, 79.70), (-10.02, 72.75),
              (-57.44, 100.39), (-60.71, 99.84), (-69.01, 106.30), (-74.47, 102.48), (-78.31, 97.61), (-80.70, 92.37),
              (-82.18, 87.23), (-82.65, 81.67), (-82.78, 77.06), (-80.88, 77.26), (-74.99, 74.19), (-76.01, 68.31),
              (-60.14, 57.72), (-56.74, 42.27), (-50.01, 26.44), (-52.72, 15.81), (-55.86, 5.49), (-48.92, 3.65),
              (-53.44, -11.14), (-60.63, -17.49), (-53.85, -25.41), (-46.65, -30.61), (-39.98, -36.96), (-34.67, -45.85),
              (-36.59, -48.71), (-41.33, -49.10), (-40.98, -49.66), (-37.20, -50.07), (-40.34, -51.81), (-39.61, -53.93),
              (-36.08, -53.65), (-33.29, -70.06), (-32.26, -69.77), (-31.63, -72.89), (-28.09, -83.79)]
MORRO_LIGHT = (59.3, 28.8)                         # the lighthouse (OSM node 4124264489), east and north
MORRO_LIGHT_TOP = 26.0                             # estimated
MORRO_GARITAS = (2, 12, 16, 24, 28, 42)            # outline corners with a sentry box (stylised)


def morro_real(m):
    plan = en_xz(MORRO_PLAN, MORRO_HEADING)
    outline_prism(m, "render_ochre", plan, 0.0, MORRO_WALL - 1.0)
    outline_prism(m, "render_cream", plan, MORRO_WALL - 1.0, MORRO_WALL, roof="paving")
    openings(m, "concrete_dark", plan, 4.0, 6.0, 9.0, 1.4)
    for i in MORRO_GARITAS:
        x, z = plan[i]
        sentry_box(m, x, z, MORRO_WALL)
    # The lighthouse: a square tower on the fort, its lantern and gallery.
    (lx, lz), = en_xz([MORRO_LIGHT], MORRO_HEADING)
    top = MORRO_LIGHT_TOP
    m.box("render_cream", lx - 3.0, lx + 3.0, MORRO_WALL, top - 5.0, lz - 3.0, lz + 3.0)
    m.box("concrete_light", lx - 3.6, lx + 3.6, top - 5.0, top - 4.4, lz - 3.6, lz + 3.6)
    m.frustum("glass", lx, lz, 1.6, 1.6, top - 4.4, top - 1.4, seg=8)
    m.frustum("iron", lx, lz, 1.8, 0.3, top - 1.4, top, seg=8)
    lamp_light(MORRO_ID, lx, top - 2.9, lz)
    for i in (5, 22, 40):
        x, z = plan[i]
        lamp_light(MORRO_ID, x, 3.0, z)


def morro_build(m):
    morro_real(m)
    finish(m, MORRO_ID)


MORRO_LAT2, MORRO_LON2 = origin_at(morro_build, MORRO_ID, MORRO_LAT, MORRO_LON, MORRO_HEADING)


@landmark(
    MORRO_ID, "Castillo San Felipe del Morro",
    "The fortress at the north-west tip of Old San Juan, Puerto Rico, begun in 1539: stone walls and bastions some "
    "200 m across, sentry boxes on their corners, and a lighthouse that still shows a light. Open to "
    "visitors as a National Historic Site.",
    "Castillo San Felipe del Morro",
    dict(latitude=MORRO_LAT2, longitude=MORRO_LON2, heading_deg=MORRO_HEADING, osm="way/561634537"),
    storeys=2, jobs=40, basement_levels=1, depth_m=6.0)
def castillo_san_felipe_del_morro(m):
    morro_build(m)


EXTRA[MORRO_ID] = attraction([
    # The gate shuts at 5 pm (OSM); the opening hour, the ticket, the capacity and the stay are estimates.
    "capacity = 3000",
    "open = 9",
    "close = 17",
    'days = "daily"',
    "ticket = 10",
    "stay = 120",
    "outdoor = true",
    'owner = "state"',
])


# =============================================================================
# Citadelle Laferrière, Milot (1820)
# =============================================================================

CIT_ID = "citadelle-laferriere"
CIT_LAT, CIT_LON = 19.5736988, -72.2431995          # the middle of the outline's bounding rectangle (OSM way 220820148)
CIT_HEADING = 28.09                                 # the outline's long axis
CIT_WALL = 30.0                                     # estimated
# The outline (OSM way 220820148), east and north metres from the middle.
CIT_PLAN = [(14.30, -58.11), (16.58, -60.67), (10.89, -87.90), (-8.00, -86.31), (-7.07, -75.95), (-31.07, -73.31),
            (-30.92, -77.21), (-30.76, -81.83), (-48.74, -83.34), (-47.74, -60.39), (-45.90, -59.44), (-42.74, -59.56),
            (-42.52, -51.34), (-32.97, -5.87), (-44.78, -1.38), (-49.84, 14.92), (-40.28, 24.47), (-25.10, 24.47),
            (-18.37, 33.47), (-5.99, 24.47), (38.98, 31.62), (48.90, 50.19), (88.44, 62.16), (64.66, 19.81),
            (61.28, 19.55), (51.41, 19.45), (44.13, 19.45), (41.34, 16.89), (39.24, 15.67), (34.89, 16.67),
            (31.11, 18.11), (28.21, 20.79), (-14.07, 16.56), (-35.76, -54.94), (-11.77, -58.90), (-2.39, -58.50),
            (3.29, -55.39), (7.51, -55.39)]


def citadelle_real(m):
    plan = en_xz(CIT_PLAN, CIT_HEADING)
    outline_prism(m, "render_grey", plan, 0.0, CIT_WALL - 1.5)
    outline_prism(m, "concrete_light", plan, CIT_WALL - 1.5, CIT_WALL, roof="paving")
    for y in (10.0, 16.0, 22.0):
        openings(m, "concrete_dark", plan, y, y + 1.6, 5.0, 1.2)
    for i in (2, 8, 15, 22):
        x, z = plan[i]
        lamp_light(CIT_ID, x, 2.0, z)


def citadelle_build(m):
    citadelle_real(m)
    finish(m, CIT_ID)


CIT_LAT2, CIT_LON2 = origin_at(citadelle_build, CIT_ID, CIT_LAT, CIT_LON, CIT_HEADING)


@landmark(
    CIT_ID, "Citadelle Laferrière",
    "The mountaintop fortress above Milot in northern Haiti, completed in 1820: massive stone walls some 190 m long, "
    "pierced by rows of gun ports, their prow towards the north-east. Open to visitors.",
    "Citadelle Laferrière",
    dict(latitude=CIT_LAT2, longitude=CIT_LON2, heading_deg=CIT_HEADING, osm="way/220820148"),
    storeys=3, jobs=30, basement_levels=0, depth_m=2.0)
def citadelle_laferriere(m):
    citadelle_build(m)


EXTRA[CIT_ID] = attraction([
    # The hours, the ticket, the capacity and the stay are estimates (none on the OSM objects or Wikidata).
    "capacity = 1500",
    "open = 8",
    "close = 17",
    'days = "daily"',
    "ticket = 10",
    "stay = 120",
    "outdoor = true",
    'owner = "state"',
])


# =============================================================================
# Queen Emma Bridge, Willemstad (1888)
# =============================================================================

EMMA_ID = "queen-emma-bridge"
EMMA_LAT, EMMA_LON = 12.1061043, -68.9353839        # the middle of the outline (OSM way 894738774)
# The path's ends (OSM way 30410363), east and north metres from there: north-west to south-east.
EMMA_ENDS = ((-56.63, 51.16), (56.58, -51.23))
EMMA_HEADING = 132.13
EMMA_LEN = 152.64                                   # OSM, end to end
EMMA_HALF = 5.45                                    # the outline, 10.9 m wide (OSM)
EMMA_DECK = 1.5                                     # estimated: the walk above the sea
EMMA_PONTOONS = 16                                  # stylised
EMMA_MID_E = (EMMA_ENDS[0][0] + EMMA_ENDS[1][0]) / 2
EMMA_MID_N = (EMMA_ENDS[0][1] + EMMA_ENDS[1][1]) / 2


def emma_real(m):
    h = EMMA_LEN / 2
    w = EMMA_HALF
    # The pontoons, sixteen boats under the deck, in the water.
    step = EMMA_LEN / EMMA_PONTOONS
    for k in range(EMMA_PONTOONS):
        z = -h + step * (k + 0.5)
        m.box("hull_navy", -w + 0.3, w - 0.3, -1.2, 0.8, z - step * 0.36, z + step * 0.36)
    # The deck: girders, the timber walk, the railings and their posts.
    m.box("timber_dark", -w, w, 0.8, EMMA_DECK - 0.15, -h, h)
    m.box("timber", -w + 0.2, w - 0.2, EMMA_DECK - 0.15, EMMA_DECK, -h, h)
    for s in (-1, 1):
        x0, x1 = sorted((s * (w - 0.2), s * w))
        m.box("paint_white", x0, x1, EMMA_DECK, EMMA_DECK + 1.1, -h, h)
    # Lamps along both railings, staggered, every 10 m.
    for s in (-1, 1):
        z = -h + (5.0 if s < 0 else 10.0)
        while z < h - 2.0:
            x = s * (w - 0.1)
            m.box("iron", x - 0.08, x + 0.08, EMMA_DECK, EMMA_DECK + 3.4, z - 0.08, z + 0.08)
            m.box("light_warm", x - 0.25, x + 0.25, EMMA_DECK + 3.4, EMMA_DECK + 3.8, z - 0.25, z + 0.25)
            lamp_light(EMMA_ID, x, EMMA_DECK + 3.6, z)
            z += 10.0


def emma_build(m):
    emma_real(m)
    finish(m, EMMA_ID)


EMMA_LAT2, EMMA_LON2 = move(EMMA_LAT, EMMA_LON, EMMA_MID_E, EMMA_MID_N)
EMMA_LAT3, EMMA_LON3 = origin_at(emma_build, EMMA_ID, EMMA_LAT2, EMMA_LON2, EMMA_HEADING)


@landmark(
    EMMA_ID, "Queen Emma Bridge",
    "Willemstad's pontoon bridge over St. Anna Bay, Curaçao, opened in 1888: a timber walk 153 m long on sixteen "
    "pontoons, lit along both sides, that swings aside to let ships through. People on foot and on bicycles share it.",
    "Koningin Emmabrug",
    dict(latitude=EMMA_LAT3, longitude=EMMA_LON3, heading_deg=EMMA_HEADING, osm="way/894738774"),
    structure=dict(datum="sea"), storeys=1, jobs=6, basement_levels=0, depth_m=2.0)
def queen_emma_bridge(m):
    emma_build(m)


def emma_tables():
    sx, sz = SHIFTS[EMMA_ID]
    h = EMMA_LEN / 2
    zs = [-h + EMMA_LEN * k / 8 for k in range(9)]
    return "\n".join([
        "[clearance]",
        f"deck = {rows([(round(z - sz, 2) + 0.0, 0.0) for z in zs])}",
        f"deck_half_width_m = {num(EMMA_HALF)}",
        f"deck_x = {num(round(-sx, 2) + 0.0)}",
        f"deck_depth_m = {num(EMMA_DECK + 1.1)}",
        "",
        # OSM way 30410363: highway=pedestrian, bicycle=yes, segregated=no, from end to end: walking and cycling share it.
        "[deck-path]",
        'network = "path"',
        'preset = "core.shared-path"',
        f"line = {rows([(round(-sx, 2) + 0.0, EMMA_DECK, round(z - sz, 2) + 0.0) for z in (-h, 0.0, h)])}",
        "",
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        "capacity = 2000",
        "stay = 15",
        "outdoor = true",
        "",
    ])


# =============================================================================
# Havana Cathedral (1777)
# =============================================================================

HAV_ID = "havana-cathedral"
HAV_LAT, HAV_LON = 23.1413538, -82.3518492          # the middle of the outline's bounding rectangle (OSM way 23870813)
HAV_HEADING = 156.4                                 # square to the towers' line, to the Plaza de la Catedral
HAV_PLAN = [(-4.84, -27.75), (1.18, -25.29), (1.99, -27.29), (17.48, -21.32), (16.35, -18.78), (24.67, -15.43),
            (22.70, -10.85), (16.74, 2.97), (9.47, 19.84), (0.51, 15.78), (-4.56, 26.99), (-25.92, 17.60), (-6.66, -23.30)]
HAV_TOWER_E = [(16.35, -18.78), (14.39, -13.95), (22.70, -10.85), (24.67, -15.43)]   # OSM way 393306146
HAV_TOWER_W = [(-6.66, -23.30), (-0.65, -20.83), (1.18, -25.29), (-4.84, -27.75)]    # OSM way 393306147
HAV_FRONT = ((1.99, -27.29), (17.48, -21.32))      # the front between the towers (outline nodes)
HAV_DOME = (-4.9, 4.4, 7.4)                         # the dome's middle and radius (OSM way 393306148)
HAV_EAVES = 15.0                                    # estimated, as all the heights here
HAV_CREST = 21.0
HAV_TOWER = 28.0
HAV_TOP = 31.0
HAV_DOME_TOP = 28.0


def hav_real(m):
    plan = en_xz(HAV_PLAN, HAV_HEADING)
    outline_prism(m, "render_cream", plan, 0.0, HAV_EAVES - 0.8)
    outline_prism(m, "concrete_light", plan, HAV_EAVES - 0.8, HAV_EAVES, roof="terracotta")
    openings(m, "concrete_dark", plan, 6.0, 9.5, 6.0, 1.4, min_edge=10.0)
    # The front: its crest between the towers, the three doorways.
    (ax, az), (bx, bz) = en_xz(HAV_FRONT, HAV_HEADING)
    ux, uz = bx - ax, bz - az
    length = math.hypot(ux, uz)
    ux, uz = ux / length, uz / length
    nx, nz = -uz, ux                                 # into the building (the front faces +Z)
    if nz > 0:
        nx, nz = -nx, -nz
    front = [(ax, az), (bx, bz), (bx + nx * 2.5, bz + nz * 2.5), (ax + nx * 2.5, az + nz * 2.5)]
    outline_prism(m, "render_cream", front, HAV_EAVES, HAV_CREST - 1.5)
    mid = ((ax + bx) / 2 + nx * 1.25, (az + bz) / 2 + nz * 1.25)
    m.box("render_cream", mid[0] - 3.0, mid[0] + 3.0, HAV_CREST - 1.5, HAV_CREST, mid[1] - 1.0, mid[1] + 1.0)
    for k in (-1, 0, 1):
        cx, cz = (ax + bx) / 2 + ux * k * 4.5 - nx * 0.05, (az + bz) / 2 + uz * k * 4.5 - nz * 0.05
        wd = 1.3 if k == 0 else 0.9
        m.face("door", [(cx - ux * wd, 0.0, cz - uz * wd), (cx + ux * wd, 0.0, cz + uz * wd),
                        (cx + ux * wd, 4.5 if k == 0 else 3.6, cz + uz * wd), (cx - ux * wd, 4.5 if k == 0 else 3.6, cz - uz * wd)],
               (cx + nx, 2.0, cz + nz))
    # The two bell towers, their belfries and caps.
    for tower in (HAV_TOWER_E, HAV_TOWER_W):
        t = en_xz(tower, HAV_HEADING)
        outline_prism(m, "render_cream", t, 0.0, HAV_TOWER - 6.0)
        outline_prism(m, "concrete_light", t, HAV_TOWER - 6.0, HAV_TOWER - 5.4)
        outline_prism(m, "render_cream", t, HAV_TOWER - 5.4, HAV_TOWER - 0.6)
        openings(m, "concrete_dark", t, HAV_TOWER - 4.6, HAV_TOWER - 1.4, 3.0, 1.2, min_edge=3.0)
        outline_prism(m, "concrete_light", t, HAV_TOWER - 0.6, HAV_TOWER)
        cx = sum(p[0] for p in t) / 4
        cz = sum(p[1] for p in t) / 4
        m.frustum("render_cream", cx, cz, 2.0, 0.3, HAV_TOWER, HAV_TOP - 0.6, seg=8)
        m.frustum("iron", cx, cz, 0.12, 0.12, HAV_TOP - 0.6, HAV_TOP, seg=4)
    # The dome over the crossing: drum, dome and lantern.
    (dx, dz), = en_xz([HAV_DOME[:2]], HAV_HEADING)
    r = HAV_DOME[2]
    m.frustum("render_cream", dx, dz, r, r, HAV_EAVES, HAV_EAVES + 3.5, seg=12)
    m.frustum("terracotta", dx, dz, r, r * 0.55, HAV_EAVES + 3.5, HAV_DOME_TOP - 5.0, seg=12)
    m.frustum("terracotta", dx, dz, r * 0.55, 1.4, HAV_DOME_TOP - 5.0, HAV_DOME_TOP - 3.0, seg=12)
    m.frustum("render_cream", dx, dz, 1.2, 1.2, HAV_DOME_TOP - 3.0, HAV_DOME_TOP - 1.0, seg=8)
    m.frustum("render_cream", dx, dz, 1.3, 0.0, HAV_DOME_TOP - 1.0, HAV_DOME_TOP, seg=8)
    for k in (-1, 0, 1):
        cx, cz = (ax + bx) / 2 + ux * k * 6.0 - nx * 6.0, (az + bz) / 2 + uz * k * 6.0 - nz * 6.0
        lamp_light(HAV_ID, cx, 4.0, cz)


def hav_build(m):
    hav_real(m)
    finish(m, HAV_ID)


HAV_LAT2, HAV_LON2 = origin_at(hav_build, HAV_ID, HAV_LAT, HAV_LON, HAV_HEADING)


@landmark(
    HAV_ID, "Havana Cathedral",
    "The cathedral of San Cristobal on the Plaza de la Catedral in Havana, completed in 1777: its front between two "
    "unequal bell towers, and a dome over the crossing. Open to visitors.",
    "Catedral de San Cristobal de La Habana",
    dict(latitude=HAV_LAT2, longitude=HAV_LON2, heading_deg=HAV_HEADING, osm="way/23870813"),
    storeys=3, jobs=15, basement_levels=0, depth_m=3.0)
def havana_cathedral(m):
    hav_build(m)


EXTRA[HAV_ID] = attraction([
    # OSM opening_hours Mo-Fr 09:00-16:30 (the weekend's 09:00-12:00 is not drawn); entry is taken as free; the
    # capacity and the stay are estimates.
    "capacity = 1500",
    "open = 9",
    "close = 16.5",
    'days = "daily"',
    "stay = 30",
    "outdoor = false",
])


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_caribbean.py")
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
    extra = emma_tables() if a["id"] == EMMA_ID else EXTRA.get(a["id"], "")
    return text + "\n" + "\n".join(lines) + "\n" + extra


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
        text = f.read().replace("europe_city.py", "landmarks_caribbean.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
