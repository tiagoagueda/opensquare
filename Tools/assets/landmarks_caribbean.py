#!/usr/bin/env python3
"""Generates the base game's landmarks of the Caribbean.

    python3 Tools/assets/landmarks_caribbean.py [--list]

core.landmarks-caribbean: unique landmarks that stand for real structures in the Caribbean, each placeable once per map
([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it where it
stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the
backlog (entries 132, 270, 271, 273 to 275 and 277 to 280). One pack for the region, one generator, built as
landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never traced from drawings or
photographs. Names: the English name, the real name as the place writes it in the Latin script.

Figures and where they come from: Wikidata (read through the query service) and OpenStreetMap (the objects named below,
read with the OpenStreetMap API): the first four on 8 December 2026, the six after them on 23 December 2026. No figure
here is from memory. A figure marked "estimated" is in no source; structural detail (how many tiers, sentry boxes,
pontoons, openings, cannons) is stylised. Heights are Wikidata's where it has one (Santo Domingo's cathedral, the Red
House), else OSM's (Morro Castle in Havana); neither has one for the other seven, whose heights are all estimates.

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
- Morro Castle, Havana (Castillo de los Tres Reyes del Morro; Wikidata Q635199). OSM: way 23918434 (historic=castle,
  castle_type=fortress, height=15, building:colour=#ded8cf, opening_hours Mo-Su 10:00-18:00), the fortress's outline,
  159.3 by 155.6 m; the building inside it, way 23918435 (height=25 m, 6 levels, roof:colour=red), a square of 46 m with
  a platform on its west side; the lighthouse, way 242669481 (Faro Castillo del Morro, Wikidata Q5436069, start_date
  1845, height=25, 5.2 m across). The lighthouse stands on the 15 m wall, so the model is 40 m high; its light is 45 m
  above the sea (seamark:light:height), the rock under the fort is not modelled and the model stands on the ground at its
  origin. The heading, 202, is square to the sea wall on the harbour mouth: an interpretation, the plan has no single
  front. The Bateria de los Doce Apostoles below the fort (way 509365612) is not drawn. Estimated: the walk behind the
  parapet (13.4 m), the gate's place on the landward curtain and its bridge, the sentry boxes, the cannons, the ranges
  round the inner court, the colours other than the walls' and the red roof's, the capacity and the stay.
- Cathedral of Santo Domingo, the Catedral Primada de America (begun 1514; Wikidata Q4868419, 16 m high; OSM's object
  names Q2391099). OSM: way 41565898 (building=cathedral), its outline 74.0 by 40.3 m; the nave, way 1596023038
  (building:part, 4 levels, roof:shape=gabled), 51.2 by 12.4 m. The west front is the heading, 259.0; the block that
  stands 13.6 m before its south end is drawn as the stump of the unfinished tower. Estimated: the heights under the
  16 m crest (chapels 9.6 m, aisles 12 m, eaves 13.6 m), the seven bays, the vaults that show on the roofs, the bell wall
  on the tower, the doorways, the colours, the capacity and the stay.
- Brimstone Hill Fortress, Saint Kitts (Wikidata Q200521, the national park): the citadel, Fort George. OSM: relation
  9330515 (its outline, way 670829571, 64.0 m east to west and 54.0 m north to south, with the bastions and spurs at its
  corners; its parade, way 670829572), the outwork round its west side (way 670829574) and the wall to the east (way
  805400237). The heading, 172.6, is square to the south wall. The park's other works stand well below on the hillside,
  each on its own level, and are pieces of their own: the Prince of Wales Bastion 100 m south-west (way 670829576, without a
  name in OSM: known by its shape in photographs; restored first and reopened in 1973), a long work below it (way 670829577; no source found names it), the
  western walls beside the road's bends (way 683564480), the barracks' ruins (way 1377080660, "Barracks") and the three
  houses at the head of the road (ways 670829573, 1426224242 and 670829575). OSM does not map the Magazine Bastion, the
  road's gates or the lime kiln under those names, so none is drawn; the terrace walls of way 805400236 and the earthworks
  are left out. No height in Wikidata or OSM. Estimated: all heights (the ramparts 9 m, the parapet 10.4 m, the parade
  3.6 m, the outworks 4.4 and 2.9 m; the bastion's platform 5 m, the lower work 6 m, the west walls 3.6 m), the steps and
  the gate, the casemates' arches, the lower work's vaults, which of the barracks' arches still stand, the pavilions' looks,
  the cannons, the flag, the colours, the jobs, the capacity and the stay.
- Gran Teatro de La Habana (opened 1915; Wikidata Q1461939). OSM: relation 19355360 (amenity=theatre, 6 levels), its
  outline (way 23905470) and light court (way 1414923031); three round corner towers, 5.5 m across (5 levels) and 3.7 m
  across above (6 levels), ways 936188237 to 936188242, at the south-east, north-east and south-west corners (OSM maps
  none at the north-west, so none is drawn); the dome (ways 1414523318 and 1414923030, concrete and glass, 18 and 13.2 m
  across); the gabled roof over the hall (way 936188243, 34.6 m wide) and the flat one behind the front (way 1414923032).
  The heading, 81.0, is square to the front on the Paseo del Prado. No height in Wikidata or OSM. Estimated: all heights
  (the cornice 18.4 m, the figures' tips 38.8 m), the bays, the entrance canopy, the colours, the jobs, the capacity and
  the stay. The winged figures and the four marble groups of the front are simple shapes, not copies.
- Parliament Buildings, Bridgetown (1874; Wikidata Q7138905). OSM: the west building, way 385175773 (62.9 by 21.3 m,
  long axis 177.1, the heading, towards the square on the south), and the east building, way 385175774 (72.0 by 28.0 m,
  long axis 157.9; it carries the name and the Wikidata id): two pieces, the
  main one the west building, which has the clock tower. The west building was finished in 1872 and the east one, with both
  chambers, in 1873; Parliament has met there since June 1874 (barbadosparliament.com). The tower first stood on the east
  building; the soft ground had it taken down in 1884, and the west one has had it since 1886 (barbadosparliament.com; Wikipedia), from when today's state
  is dated. The clock's dials are 7 ft across (barbadosparliament.com, the building's history). No height in Wikidata or OSM.
  Estimated: all heights (the walls 11 m, the tower 25 m to its battlements and 29.4 m to its pinnacles, the flagpole
  34 m), the tower's place at the south end of the west building's bay and its size (5.8 m), the turret, the arcades' bays, the roofs' shape and colour,
  the railing between the buildings, the capacity and the stay.
- The Red House, Port of Spain (1907; Wikidata Q7759880: 34 m high, 152 m long). OSM: way 138155533, its outline 142.0
  by 44.8 m on 89.5 degrees, the heading, towards Woodford Square (OSM's plan is used; Wikidata's 152 m disagrees with
  it). The footbridge to the building across the street (way 1052277117) is not drawn. Estimated: the heights under the
  34 m of the weather vane (the cornice 11.6 m, the rotunda's walls 22.4 m, its dome 28.6 m), the rotunda's place and
  size (19 m square), the roofs, the bays, the steps, the colours (the dome is drawn in weathered copper), the jobs, the
  capacity and the stay.

The six of 23 December 2026 are not symmetric: all are drawn in real-world axes and mirrored for the game.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, move, rows  # noqa: E402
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
    sites={},
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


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


def attraction(lines, points='"auto"'):
    """points: a number for the pieces of a site, whose piece with the most speaks for the whole."""
    return "\n".join(["[attraction]", 'kind = "landmark"', f"points = {points}"] + lines + [""])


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
    "Queen Emma Bridge",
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
    "Havana Cathedral",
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


# ---- walls: helpers of the six landmarks added on 23 December 2026 ------------------------------------------------

def area2(pts):
    """Twice the signed area of a polygon, the same on every Python (math.fsum)."""
    n = len(pts)
    return math.fsum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))


def ccw(pts):
    """The polygon counter-clockwise (x, z), so that wall() faces outward."""
    return list(pts) if area2(pts) > 0 else list(reversed(pts))


def wall(p, q):
    """The wall from p to q, an edge of a counter-clockwise outline: start, unit along, unit outward, length."""
    dx, dz = q[0] - p[0], q[1] - p[1]
    length = math.hypot(dx, dz)
    ux, uz = dx / length, dz / length
    return p, (ux, uz), (uz, -ux), length


def walls(pts, shortest=0.5):
    return [w for w in (wall(pts[i], pts[(i + 1) % len(pts)]) for i in range(len(pts))) if w[3] >= shortest]


def on_wall(w, t, out):
    """The point t metres along the wall and out metres proud of it (x, z)."""
    p, u, o, _ = w
    return p[0] + u[0] * t + o[0] * out, p[1] + u[1] * t + o[1] * out


def wall_box(m, mat, w, t0, t1, y0, y1, o0, o1):
    """A box on a wall: t0..t1 along it, y0..y1 up, o0..o1 proud of it (negative: behind its face)."""
    c = [on_wall(w, t0, o0), on_wall(w, t1, o0), on_wall(w, t1, o1), on_wall(w, t0, o1)]
    p = [(x, y0, z) for x, z in c] + [(x, y1, z) for x, z in c]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


SHADE = "rubber"                                    # the matt dark of a deep arch or a gallery in shade
ROUND = [(1.0, 0.0), (0.866, 0.5), (0.5, 0.866), (0.0, 1.0), (-0.5, 0.866), (-0.866, 0.5), (-1.0, 0.0)]
POINTED = [(1.0, 0.0), (0.86, 0.72), (0.52, 1.35), (0.0, 1.8), (-0.52, 1.35), (-0.86, 0.72), (-1.0, 0.0)]


def panel(m, mat, w, t, width, y0, y1, head=None, proud=0.06):
    """An opening drawn on a wall, its middle at t: flat, or with a round or pointed head whose crown is at y1."""
    h = width / 2
    if head:
        spring = y1 - head[3][1] * h
        shape = [(-h, y0), (h, y0)] + [(a * h, spring + b * h) for a, b in head]
    else:
        shape = [(-h, y0), (h, y0), (h, y1), (-h, y1)]
    pts = []
    for a, y in shape:
        x, z = on_wall(w, t + a, proud)
        pts.append((x, y, z))
    cx, cz = on_wall(w, t, proud - 1.0)
    m.face(mat, pts, (cx, (y0 + y1) / 2, cz))


def bays(w, step, margin=1.0):
    """The middles of the bays of about `step` metres that fill a wall between its margins, and their width."""
    room = w[3] - 2 * margin
    count = max(1, int(round(room / step)))
    return [margin + room * (k + 0.5) / count for k in range(count)], room / count


def offset(pts, d):
    """A counter-clockwise outline pushed out by d metres (in, when negative), its corners mitred."""
    n = len(pts)
    ring = []
    for i in range(n):
        a, b = wall(pts[i - 1], pts[i])[2], wall(pts[i], pts[(i + 1) % n])[2]
        k = max(0.35, 1.0 + a[0] * b[0] + a[1] * b[1])
        ring.append((pts[i][0] + d * (a[0] + b[0]) / k, pts[i][1] + d * (a[1] + b[1]) / k))
    return ring


def band(m, mat, pts, y0, y1, out=0.0, thick=0.5):
    """A course round an outline, from `out` metres proud of the wall to `thick` metres behind that: a cornice (its
    back in the wall), or a parapet when it stands above the wall's top."""
    a, b = offset(pts, out) if out else list(pts), offset(pts, out - thick)
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        mx = (a[i][0] + a[j][0] + b[i][0] + b[j][0]) / 4
        mz = (a[i][1] + a[j][1] + b[i][1] + b[j][1]) / 4
        c = (mx, (y0 + y1) / 2, mz)
        m.face(mat, [(a[i][0], y0, a[i][1]), (a[j][0], y0, a[j][1]), (a[j][0], y1, a[j][1]), (a[i][0], y1, a[i][1])], c)
        m.face(mat, [(b[i][0], y0, b[i][1]), (b[j][0], y0, b[j][1]), (b[j][0], y1, b[j][1]), (b[i][0], y1, b[i][1])], c)
        for y in (y0, y1):
            m.face(mat, [(a[i][0], y, a[i][1]), (a[j][0], y, a[j][1]), (b[j][0], y, b[j][1]), (b[i][0], y, b[i][1])], c)


def merlons(m, mat, pts, y0, y1, step, width, thick=0.5, out=0.0, shortest=2.0):
    """Battlements: boxes along every edge of an outline."""
    for w in walls(pts, shortest):
        for t in bays(w, step, 0.0)[0]:
            wall_box(m, mat, w, t - width / 2, t + width / 2, y0, y1, out - thick, out)


def gable_block(m, mat, roof, w, t0, t1, o0, o1, y0, y1, ridge, hip=0.0, across=False):
    """A block on a wall's axes with a pitched roof: the ridge runs along the wall, or square to it (across)."""
    if y1 > y0:
        wall_box(m, mat, w, t0, t1, y0, y1, o0, o1)
    c = [on_wall(w, t0, o0), on_wall(w, t1, o0), on_wall(w, t1, o1), on_wall(w, t0, o1)]
    if across:
        r = [on_wall(w, (t0 + t1) / 2, o0 + hip), on_wall(w, (t0 + t1) / 2, o1 - hip)]
        slopes, ends = [(0, 3, 5, 4), (1, 2, 5, 4)], [(0, 1, 4), (3, 2, 5)]
    else:
        r = [on_wall(w, t0 + hip, (o0 + o1) / 2), on_wall(w, t1 - hip, (o0 + o1) / 2)]
        slopes, ends = [(0, 1, 5, 4), (3, 2, 5, 4)], [(0, 3, 4), (1, 2, 5)]
    p = [(x, y1, z) for x, z in c] + [(x, ridge, z) for x, z in r]
    cx, cz = on_wall(w, (t0 + t1) / 2, (o0 + o1) / 2)
    centre = (cx, y1 + (ridge - y1) / 4, cz)
    for f in slopes:
        m.face(roof, [p[i] for i in f], centre)
    for f in ends:
        m.face(roof if hip else mat, [p[i] for i in f], centre)


def ring_top(m, mat, outer, inner, y):
    """The flat top between an outline and a court in it (both x, z), cut open along the shortest bridge between them."""
    outer, inner = ccw(outer), list(reversed(ccw(inner)))
    _, i, j = min((math.hypot(a[0] - b[0], a[1] - b[1]), i, j) for i, a in enumerate(outer) for j, b in enumerate(inner))
    pts = outer[:i + 1] + inner[j:] + inner[:j + 1] + outer[i:]
    order = list(range(len(pts)))

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    while len(order) > 2:
        for k in range(len(order)):
            a, b, c = pts[order[k - 1]], pts[order[k]], pts[order[(k + 1) % len(order)]]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(p not in (a, b, c) and cross(a, b, p) >= 0 and cross(b, c, p) >= 0 and cross(c, a, p) >= 0
                   for p in (pts[n] for n in order)):
                continue
            m.face(mat, [(a[0], y, a[1]), (b[0], y, b[1]), (c[0], y, c[1])], ((a[0] + b[0] + c[0]) / 3, y - 1.0, (a[1] + b[1] + c[1]) / 3))
            order.pop(k)
            break
        else:
            raise ValueError("ring_top: no ear left")


def court_walls(m, mat, inner, y0, y1):
    """The walls round a court, facing into it."""
    for w in walls(ccw(inner), 0.05):
        a, b = on_wall(w, 0.0, 0.0), on_wall(w, w[3], 0.0)
        cx, cz = on_wall(w, w[3] / 2, 1.0)
        m.face(mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], (cx, (y0 + y1) / 2, cz))


def floor(m, mat, pts, y):
    pts = ccw(pts)
    for t in triangulate(pts):
        m.face(mat, [(pts[k][0], y, pts[k][1]) for k in t], (pts[t[0]][0], y - 1.0, pts[t[0]][1]))


def cannon(m, x, z, y, dx, dz):
    """A cannon on its carriage behind a parapet, pointing along (dx, dz)."""
    m.tube("iron", (x - dx * 1.2, y + 0.75, z - dz * 1.2), (x + dx * 1.5, y + 0.95, z + dz * 1.5), 0.3, 0.2, seg=6)
    m.cbox("timber_dark", x - dx * 0.3, z - dz * 0.3, 0.9, 0.9, y, y + 0.7)


def flag(m, x, z, y0, y1, colours, width=2.4):
    """A flagpole with a flag of upright stripes at its top."""
    m.frustum("trim_white", x, z, 0.09, 0.06, y0, y1, seg=5)
    step = width / len(colours)
    for k, mat in enumerate(colours):
        m.box(mat, x + 0.06 + k * step, x + 0.06 + (k + 1) * step, y1 - 1.6, y1 - 0.1, z - 0.03, z + 0.03)


# =============================================================================
# Morro Castle, Havana (1589; the lighthouse 1845)
# =============================================================================

HMOR_ID = "morro-castle-havana"
HMOR_LAT, HMOR_LON = 23.1505, -82.3566              # the point the metres below are counted from
HMOR_HEADING = 202.0                                # square to the sea wall between the outline's nodes 7 and 14, to the harbour mouth
HMOR_WALL = 15.0                                    # OSM height=15, to the parapet's top
HMOR_TERRACE = 13.4                                 # estimated: the walk behind the parapet
HMOR_KEEP = 25.0                                    # OSM height=25 m of the inner building (way 23918435)
HMOR_LIGHT_TALL = 25.0                              # OSM height=25 of the lighthouse (way 242669481), standing on the wall
# The outline (OSM way 23918434), east and north metres.
HMOR_PLAN = [(-48.71, -37.92), (-44.53, -43.41), (-34.38, -50.93), (-29.84, -53.8), (-24.0, -56.19), (-20.65, -57.61),
             (-19.11, -60.36), (-13.37, -55.46), (-6.93, -54.87), (2.26, -56.54), (13.39, -60.13), (13.68, -55.16),
             (13.34, -50.05), (23.29, -45.93), (33.84, -42.83), (68.23, -40.8), (92.37, -39.22), (83.79, -31.23),
             (50.36, -2.52), (42.5, -4.29), (43.08, -16.09), (40.53, -13.93), (35.22, -15.9), (5.14, 48.4),
             (13.99, 51.94), (20.48, 43.88), (28.34, 47.41), (21.81, 88.17), (-22.15, 79.17), (-23.55, 77.07),
             (-21.49, 63.18), (-8.24, 63.43), (-6.45, 53.87), (-16.48, 49.34), (-17.79, 52.44), (-54.68, 35.62),
             (-53.96, 25.94), (-67.57, 18.07), (-67.45, 0.28), (-75.44, -9.63), (-69.95, -24.67), (-75.21, -28.01),
             (-80.58, -22.88), (-85.6, -30.21), (-87.14, -35.65), (-73.3, -36.13), (-64.46, -37.56), (-56.7, -39.71),
             (-55.27, -37.44)]
# The inner building (OSM way 23918435): its square of ranges, and the platform on its west side.
HMOR_SQUARE = [(-9.31, 31.87), (-50.96, 10.76), (-29.79, -30.13), (11.5, -9.21)]
HMOR_PLATFORM = [(-36.1, -17.69), (-51.19, -25.34), (-58.81, -10.32), (-50.61, -6.16), (-53.49, -0.47), (-46.95, 2.85)]
HMOR_LIGHT = (-61.59, -30.13)                       # the lighthouse's middle; 5.2 m across at its foot (OSM)
HMOR_GARITAS = (10, 16, 27, 28, 35, 44)             # outline nodes with a sentry box (stylised)
HMOR_GATE = (22, 23)                                # the landward curtain, with the gate (its place on it is stylised)


def hmor_real(m):
    raw = en_xz(HMOR_PLAN, HMOR_HEADING)
    plan = ccw(raw)
    # The rock's course at the foot, the pale walls, a cordon under the parapet, and the parapet with its embrasures.
    outline_prism(m, "stone_masonry", plan, 0.0, 4.0)
    outline_prism(m, "concrete_light", plan, 4.0, HMOR_TERRACE, roof="paving")
    band(m, "render_cream", plan, HMOR_TERRACE - 1.2, HMOR_TERRACE - 0.8, out=0.25, thick=0.4)
    band(m, "concrete_light", plan, HMOR_TERRACE, HMOR_WALL - 0.8, thick=1.2)
    merlons(m, "concrete_light", plan, HMOR_WALL - 0.8, HMOR_WALL, 4.2, 2.9, thick=1.2, shortest=4.0)
    for i in HMOR_GARITAS:
        x, z = raw[i]
        sentry_box(m, x, z, HMOR_WALL - 0.8)
    for w in walls(plan, 20.0):
        for t in bays(w, 12.6, 4.0)[0]:
            x, z = on_wall(w, t, -3.2)
            cannon(m, x, z, HMOR_TERRACE, w[2][0], w[2][1])
    # The gate in the landward curtain: a stone surround, the dark arch and the bridge over the dry ditch.
    a, b = raw[HMOR_GATE[0]], raw[HMOR_GATE[1]]
    w = next(k for k in walls(plan, 20.0) if k[0] in (a, b) and abs(k[3] - math.hypot(a[0] - b[0], a[1] - b[1])) < 1e-6)
    t = w[3] / 2
    wall_box(m, "render_cream", w, t - 3.2, t + 3.2, 0.0, 8.6, -0.2, 0.5)
    panel(m, "door", w, t, 3.4, 0.8, 6.0, ROUND, proud=0.56)
    wall_box(m, "timber", w, t - 2.0, t + 2.0, 0.0, 0.8, 0.5, 9.0)
    # The inner building: four ranges of red-tiled roofs round a court, and the platform beside them.
    square = ccw(en_xz(HMOR_SQUARE, HMOR_HEADING))
    sides = walls(square)
    eaves = HMOR_KEEP - 3.6
    for k, w in enumerate(sides):
        if k % 2 == 0:
            gable_block(m, "render_cream", "terracotta", w, 0.0, w[3], -11.0, 0.0, HMOR_TERRACE, eaves, HMOR_KEEP, hip=5.0)
        else:
            wall_box(m, "render_cream", w, 11.0, w[3] - 11.0, HMOR_TERRACE, eaves, -11.0, 0.0)
            gable_block(m, "render_cream", "terracotta", w, 5.6, w[3] - 5.6, -11.0, 0.0, eaves, eaves, HMOR_KEEP)
        for t in bays(w, 4.4, 2.0)[0]:
            panel(m, "window", w, t, 1.3, HMOR_TERRACE + 3.4, HMOR_TERRACE + 5.8)
    platform = ccw(en_xz(HMOR_PLATFORM, HMOR_HEADING))
    outline_prism(m, "render_cream", platform, HMOR_TERRACE, HMOR_TERRACE + 4.6, roof="paving")
    band(m, "render_cream", platform, HMOR_TERRACE + 4.6, HMOR_TERRACE + 5.6, thick=0.6)
    # The lighthouse on the seaward bastion: a tapering round tower, its gallery, lantern and cap.
    (lx, lz), = en_xz([HMOR_LIGHT], HMOR_HEADING)
    y0, top = HMOR_WALL, HMOR_WALL + HMOR_LIGHT_TALL
    m.frustum("render_cream", lx, lz, 3.4, 3.4, HMOR_TERRACE, y0 + 1.2, seg=16)
    m.frustum("render_cream", lx, lz, 2.6, 2.15, y0 + 1.2, top - 6.4, seg=16)
    m.frustum("concrete_light", lx, lz, 2.2, 3.0, top - 6.4, top - 5.6, seg=16)
    m.frustum("concrete_light", lx, lz, 3.0, 3.0, top - 5.6, top - 5.2, seg=16)
    for k in range(12):
        a = 2 * math.pi * k / 12
        m.cbox("iron", lx + 2.85 * math.cos(a), lz + 2.85 * math.sin(a), 0.1, 0.1, top - 5.2, top - 4.2)
    m.frustum("render_cream", lx, lz, 1.7, 1.7, top - 5.2, top - 4.0, seg=12)
    m.frustum("glass", lx, lz, 1.55, 1.55, top - 4.0, top - 1.8, seg=12)
    m.frustum("iron", lx, lz, 1.8, 0.9, top - 1.8, top - 0.8, seg=12)
    m.frustum("iron", lx, lz, 0.9, 0.1, top - 0.8, top, seg=12)
    for y in (y0 + 6.0, y0 + 11.0, y0 + 15.5):
        r = 2.6 - 0.45 * (y - y0 - 1.2) / 17.4
        m.cbox("window", lx, lz + r - 0.1, 0.8, 0.3, y, y + 1.4)
    lamp_light(HMOR_ID, lx, top - 2.9, lz)
    for i in (12, 18, 25):
        x, z = raw[i]
        lamp_light(HMOR_ID, x, 3.0, z)


def hmor_build(m):
    hmor_real(m)
    finish(m, HMOR_ID)


HMOR_LAT2, HMOR_LON2 = origin_at(hmor_build, HMOR_ID, HMOR_LAT, HMOR_LON, HMOR_HEADING)


@landmark(
    HMOR_ID, "Morro Castle",
    "The fortress on the rock at the mouth of Havana's harbour, Castillo de los Tres Reyes del Morro: pale walls some "
    "180 m across, the red-roofed barracks inside them, and the round lighthouse of 1845 on its seaward bastion. Open to "
    "visitors.",
    "Castillo de los Tres Reyes del Morro",
    dict(latitude=HMOR_LAT2, longitude=HMOR_LON2, heading_deg=HMOR_HEADING, osm="way/23918434"),
    storeys=3, jobs=40, basement_levels=1, depth_m=6.0)
def morro_castle_havana(m):
    hmor_build(m)


EXTRA[HMOR_ID] = attraction([
    # OSM opening_hours Mo-Su 10:00-18:00; the capacity and the stay are estimates; no source gives a ticket.
    "capacity = 2500",
    "open = 10",
    "close = 18",
    'days = "daily"',
    "stay = 90",
    "outdoor = true",
])


# =============================================================================
# Catedral Primada de America, Santo Domingo (begun 1514)
# =============================================================================

SDQ_ID = "santo-domingo-cathedral"
SDQ_LAT, SDQ_LON = 18.473, -69.884                  # the point the metres below are counted from
SDQ_HEADING = 259.0                                 # square to the west front (OSM way 41565898)
SDQ_PLAN = [(-29.71, -27.25), (-32.18, -15.18), (-18.77, -12.4), (-21.14, -0.19), (-24.33, 14.56), (30.04, 25.11),
            (32.87, 11.04), (37.78, 12.03), (39.28, 4.56), (42.87, -13.44)]
SDQ_NAVE = [(-21.14, -0.19), (-18.77, -12.4), (31.46, -2.69), (29.11, 9.51)]     # OSM way 1596023038, roof:shape=gabled
SDQ_TOP = 16.0                                      # Wikidata: the crest of the front and the nave's ridge
SDQ_CHAPELS = 9.6                                   # estimated, as the heights below
SDQ_AISLE = 12.0
SDQ_EAVES = 13.6


def sdq_real(m):
    plan = ccw(en_xz(SDQ_PLAN, SDQ_HEADING))
    nave = ccw(en_xz(SDQ_NAVE, SDQ_HEADING))
    nx0, nx1 = min(p[0] for p in nave), max(p[0] for p in nave)
    nz0, nz1 = min(p[1] for p in nave), max(p[1] for p in nave)
    x0, x1 = min(p[0] for p in plan), max(p[0] for p in plan)
    z0 = min(p[1] for p in plan)
    z1 = max(p[1] for p in plan)                    # the front of the unfinished tower, 13.6 m before the church's
    # The chapels all round, with their battlements.
    outline_prism(m, "brick_yellow", plan, 0.0, SDQ_CHAPELS, roof="paving")
    band(m, "stone_masonry", plan, 0.0, 0.9, out=0.2, thick=0.3)
    band(m, "render_cream", plan, SDQ_CHAPELS - 0.5, SDQ_CHAPELS, out=0.2, thick=0.6)
    band(m, "brick_yellow", plan, SDQ_CHAPELS, SDQ_CHAPELS + 0.5, thick=0.5)
    merlons(m, "brick_yellow", plan, SDQ_CHAPELS + 0.5, SDQ_CHAPELS + 1.3, 1.9, 1.0, thick=0.5)
    # The aisles each side of the nave, and the nave's walls and low tiled roof.
    m.box("brick_yellow", nx0 - 6.4, nx1 + 6.4, SDQ_CHAPELS, SDQ_AISLE, nz0 + 1.0, nz1 - 1.0)
    m.box("paving", nx0 - 6.5, nx1 + 6.5, SDQ_AISLE, SDQ_AISLE + 0.3, nz0 + 0.9, nz1 - 1.0)
    m.box("brick_yellow", nx0 + 0.3, nx1 - 0.3, SDQ_AISLE, SDQ_EAVES, nz0, nz1 - 1.0)
    m.gable_roof("terracotta", nx0, nx1, nz0 - 0.2, nz1 - 1.0, SDQ_EAVES, SDQ_TOP - 0.6 - SDQ_EAVES, along="z")
    m.solid("brick_yellow", [(nx0 + 0.3, SDQ_EAVES - 0.1, nz0 - 0.3), (nx1 - 0.3, SDQ_EAVES - 0.1, nz0 - 0.3),
                             ((nx0 + nx1) / 2, SDQ_TOP - 0.8, nz0 - 0.3), (nx0 + 0.3, SDQ_EAVES - 0.1, nz0 + 0.3),
                             (nx1 - 0.3, SDQ_EAVES - 0.1, nz0 + 0.3), ((nx0 + nx1) / 2, SDQ_TOP - 0.8, nz0 + 0.3)],
            [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The vaults show as low domes on the aisles and the chapels, a bay each; clerestory windows between.
    pitch = (nz1 - nz0 - 2.0) / 7
    for k in range(7):
        z = nz0 + 1.0 + pitch * (k + 0.5)
        for x in (nx0 - 3.2, nx1 + 3.2):
            m.frustum("concrete_light", x, z, 2.9, 1.5, SDQ_AISLE + 0.3, SDQ_AISLE + 1.1, seg=10)
            m.frustum("concrete_light", x, z, 1.5, 0.2, SDQ_AISLE + 1.1, SDQ_AISLE + 1.4, seg=10)
        for x in (nx0 - 9.4, nx1 + 10.4):
            m.frustum("concrete_light", x, z, 2.4, 0.4, SDQ_CHAPELS, SDQ_CHAPELS + 1.0, seg=10)
        for s, x in ((-1, nx0 + 0.3), (1, nx1 - 0.3)):
            a, b = sorted((x - s * 0.1, x + s * 0.07))
            m.box("window", a, b, SDQ_AISLE + 0.45, SDQ_EAVES - 0.25, z - 0.6, z + 0.6)
    # The flanks: buttresses and pointed windows, and the Gothic north door towards the Parque Colon.
    for w in walls(plan, 20.0):
        middles, pitch = bays(w, 7.6, 1.0)
        north = w[2][0] > 0.9
        for k, t in enumerate(middles):
            if north and k == 3:
                wall_box(m, "render_cream", w, t - 2.2, t + 2.2, 0.0, 7.2, -0.2, 0.45)
                panel(m, "door", w, t, 2.6, 0.0, 5.6, POINTED, proud=0.52)
            else:
                panel(m, "render_cream", w, t, 1.9, 3.0, 7.7, POINTED, proud=0.06)
                panel(m, "window", w, t, 1.2, 3.4, 7.2, POINTED, proud=0.13)
            if k:
                wall_box(m, "brick_yellow", w, t - pitch / 2 - 0.6, t - pitch / 2 + 0.6, 0.0, 6.6, -0.2, 0.9)
                wall_box(m, "render_cream", w, t - pitch / 2 - 0.5, t - pitch / 2 + 0.5, 6.6, 7.6, -0.2, 0.5)
    # The west front: a tall screen between two piers, its twin round doorways deep in their arches, a frieze over
    # them, two blind windows, the battlements.
    front = wall((nx0, nz1), (nx1, nz1))
    front = wall((nx1, nz1), (nx0, nz1)) if front[2][1] < 0 else front
    width = front[3]
    wall_box(m, "brick_yellow", front, 0.0, width, 0.0, SDQ_TOP - 1.4, -1.2, 0.03)
    for t in (0.0, width):
        wall_box(m, "render_cream", front, max(0.0, t - 1.5), min(width, t + 1.5), 0.0, SDQ_TOP - 3.2, -0.2, 0.7)
        wall_box(m, "brick_yellow", front, max(0.0, t - 1.0), min(width, t + 1.0), SDQ_TOP - 3.2, SDQ_TOP - 1.4, -0.2, 0.5)
        for y in (2.4, 6.6):
            panel(m, SHADE, front, 0.75 if t == 0.0 else width - 0.75, 0.7, y, y + 2.2, ROUND, proud=0.76)
    for s in (-1, 1):
        t = width / 2 + s * 2.3
        for size, proud, mat in ((4.4, 0.10, "render_cream"), (3.7, 0.17, "brick_yellow"), (3.0, 0.24, "render_cream"), (2.4, 0.31, "door")):
            panel(m, mat, front, t, size, 0.0, 4.4 + size / 2, ROUND, proud=proud)
        panel(m, "render_cream", front, t, 2.0, 9.2, 12.4, ROUND, proud=0.10)
        panel(m, SHADE, front, t, 1.3, 9.7, 12.0, ROUND, proud=0.17)
    wall_box(m, "render_cream", front, width / 2 - 0.35, width / 2 + 0.35, 0.0, 5.0, -0.1, 0.55)
    wall_box(m, "render_cream", front, 1.5, width - 1.5, 7.3, 8.3, -0.1, 0.5)
    wall_box(m, "render_cream", front, 0.0, width, SDQ_TOP - 1.4, SDQ_TOP - 1.0, -1.3, 0.3)
    for t in bays(front, 1.6, 0.0)[0]:
        wall_box(m, "brick_yellow", front, t - 0.45, t + 0.45, SDQ_TOP - 1.0, SDQ_TOP, -0.5, 0.0)
    # The north-west corner's window and turret.
    side = wall((nx1, nz1 + 0.35), (x1, nz1 + 0.35))
    side = wall((x1, nz1 + 0.35), (nx1, nz1 + 0.35)) if side[2][1] < 0 else side
    panel(m, "render_cream", side, side[3] / 2, 2.6, 3.0, 7.4, ROUND)
    panel(m, "window", side, side[3] / 2, 1.8, 3.4, 7.0, ROUND, proud=0.13)
    m.frustum("render_cream", x1 - 0.2, nz1 + 0.1, 1.2, 1.2, 0.0, SDQ_CHAPELS + 2.0, seg=10)
    m.frustum("render_cream", x1 - 0.2, nz1 + 0.1, 1.3, 0.1, SDQ_CHAPELS + 2.0, SDQ_CHAPELS + 3.6, seg=10)
    # The unfinished tower before the south aisle: a plain square stump, and the bell wall on it.
    tx0, tx1 = x0 + 0.1, nx0 - 0.1
    m.box("brick_yellow", tx0 - 0.15, tx1 + 0.25, SDQ_CHAPELS, SDQ_AISLE - 0.4, nz1 + 0.6, z1 + 0.15)
    m.box("render_cream", tx0 - 0.3, tx1 + 0.4, SDQ_AISLE - 0.4, SDQ_AISLE, nz1 + 0.4, z1 + 0.3)
    bell = wall((tx0 + 1.6, z1 - 1.2), (tx1 - 1.6, z1 - 1.2))
    bell = wall((tx1 - 1.6, z1 - 1.2), (tx0 + 1.6, z1 - 1.2)) if bell[2][1] < 0 else bell
    wall_box(m, "render_cream", bell, 0.0, bell[3], SDQ_AISLE, SDQ_TOP - 0.7, -1.0, 0.0)
    back = wall(on_wall(bell, bell[3], -1.0), on_wall(bell, 0.0, -1.0))
    for t in bays(bell, 2.8, 0.3)[0]:
        for w in (bell, back):
            panel(m, SHADE, w, t, 1.5, SDQ_AISLE + 0.5, SDQ_TOP - 1.0, ROUND)
            x, z = on_wall(w, t, 0.12)
            m.cbox("copper_green", x, z, 0.7, 0.2, SDQ_AISLE + 1.2, SDQ_AISLE + 2.0)
    wall_box(m, "render_cream", bell, -0.2, bell[3] + 0.2, SDQ_TOP - 0.7, SDQ_TOP - 0.3, -1.2, 0.2)
    tower = wall((tx0, z1), (tx1, z1))
    tower = wall((tx1, z1), (tx0, z1)) if tower[2][1] < 0 else tower
    panel(m, "render_cream", tower, tower[3] / 2, 2.0, 5.0, 8.4, ROUND, proud=0.2)
    panel(m, "window", tower, tower[3] / 2, 1.3, 5.4, 8.0, ROUND, proud=0.27)
    # The apse's window at the east end, and the lamps.
    east = wall((nx1 + 0.6, z0), (nx0, z0))
    east = wall((nx0, z0), (nx1 + 0.6, z0)) if east[2][1] > 0 else east
    for t in bays(east, 4.0, 1.0)[0]:
        panel(m, "window", east, t, 1.3, 3.4, 7.4, POINTED, proud=0.2)
    for x in (nx0 - 0.6, nx1 + 0.6):
        lamp_light(SDQ_ID, x, 4.0, nz1 + 3.0)


def sdq_build(m):
    sdq_real(m)
    finish(m, SDQ_ID)


SDQ_LAT2, SDQ_LON2 = origin_at(sdq_build, SDQ_ID, SDQ_LAT, SDQ_LON, SDQ_HEADING)


@landmark(
    SDQ_ID, "Cathedral of Santo Domingo",
    "The Catedral Primada de America in Santo Domingo's colonial city, begun in 1514, the oldest cathedral of the "
    "Americas: golden coral stone, a battlemented front with twin round doorways, and the stump of a tower that was "
    "never finished. Open to visitors.",
    "Catedral Primada de America",
    dict(latitude=SDQ_LAT2, longitude=SDQ_LON2, heading_deg=SDQ_HEADING, osm="way/41565898"),
    storeys=2, jobs=12, basement_levels=0, depth_m=3.0)
def santo_domingo_cathedral(m):
    sdq_build(m)


EXTRA[SDQ_ID] = attraction([
    # The capacity and the stay are estimates; OSM gives no hours.
    "capacity = 2000",
    "stay = 40",
    "outdoor = false",
])


# =============================================================================
# Brimstone Hill Fortress, Saint Kitts: the citadel, Fort George
# =============================================================================

BRIM_ID = "brimstone-hill-fortress"
BRIM_LAT, BRIM_LON = 17.347, -62.836                # the point the metres below are counted from
BRIM_HEADING = 172.6                                # square to the citadel's south wall (OSM way 670829571, nodes 5 and 11)
BRIM_COURT = 3.6                                    # estimated, as all the heights here: the parade in the citadel
BRIM_WALK = 9.0
BRIM_TOP = 10.4
# The citadel (OSM relation 9330515): its outline (way 670829571) and its court (way 670829572), east and north metres.
BRIM_PLAN = [(-40.69, 86.88), (-32.15, 71.94), (-38.07, 69.05), (-34.63, 63.06), (-29.19, 66.17), (-20.97, 54.76),
             (-5.86, 56.73), (-5.55, 51.82), (-5.22, 48.24), (-0.59, 52.29), (-1.04, 57.35), (9.27, 58.7), (13.59, 64.53),
             (18.47, 60.02), (20.72, 63.77), (16.78, 67.53), (22.6, 76.55), (16.03, 88.76), (23.35, 93.45), (21.85, 96.27),
             (13.59, 92.33), (10.58, 99.27), (-5.57, 95.52), (-7.64, 102.28), (-11.96, 101.34), (-11.02, 94.2)]
BRIM_INNER = [(-27.33, 81.45), (-17.54, 64.97), (-16.19, 64.97), (-15.56, 66.45), (-14.32, 66.71), (-13.2, 65.34),
              (1.78, 67.32), (9.47, 76.74), (3.64, 88.39)]
# The outwork round its west side (OSM way 670829574) and the wall of the place of arms to the east (way 805400237).
BRIM_WEST = [(-50.07, 90.42), (-53.5, 86.01), (-56.11, 53.31), (-41.08, 47.26), (-24.07, 48.89), (-27.67, 54.94),
             (-38.79, 53.63), (-48.93, 58.04), (-47.29, 85.52)]
BRIM_EAST = [(32.56, 82.03), (55.48, 96.68), (55.85, 105.32), (26.93, 121.47), (13.03, 109.83)]


def brim_real(m):
    raw = en_xz(BRIM_PLAN, BRIM_HEADING)
    plan, court = ccw(raw), en_xz(BRIM_INNER, BRIM_HEADING)
    # The black volcanic stone walls with their pale limestone foot, cordon and corners.
    for w in walls(plan, 0.05):
        for y0, y1, mat in ((0.0, 1.0, "stone_masonry"), (1.0, BRIM_WALK, "concrete_dark")):
            a, b = on_wall(w, 0.0, 0.0), on_wall(w, w[3], 0.0)
            cx, cz = on_wall(w, w[3] / 2, -1.0)
            m.face(mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], (cx, (y0 + y1) / 2, cz))
    ring_top(m, "stone_masonry", plan, court, BRIM_WALK)
    band(m, "render_cream", plan, BRIM_WALK - 0.9, BRIM_WALK - 0.5, out=0.2, thick=0.3)
    for w in walls(plan, 4.0):
        for t0, t1 in ((0.0, 0.8), (w[3] - 0.8, w[3])):
            for k in range(4):
                wall_box(m, "render_cream", w, t0 if k % 2 or t0 == 0.0 else t0 - 0.5, t1 if k % 2 or t0 else t1 + 0.5,
                         1.2 + k * 1.8, 2.4 + k * 1.8, -0.1, 0.07)
    band(m, "concrete_dark", plan, BRIM_WALK, BRIM_TOP - 0.5, thick=0.9)
    merlons(m, "concrete_dark", plan, BRIM_TOP - 0.5, BRIM_TOP, 3.4, 2.4, thick=0.9, shortest=3.4)
    # The parade: its paving, and the arcades of the casemates round it.
    floor(m, "concrete_dark", court, BRIM_COURT)
    court_walls(m, "stone_masonry", court, BRIM_COURT, BRIM_WALK)
    inside = ccw(court)
    for w in walls(inside, 4.0):
        facing = wall(on_wall(w, w[3], 0.0), on_wall(w, 0.0, 0.0))
        for t in bays(facing, 3.1, 0.8)[0]:
            panel(m, "render_cream", facing, t, 2.4, BRIM_COURT, BRIM_COURT + 3.5, ROUND)
            panel(m, "window", facing, t, 1.8, BRIM_COURT, BRIM_COURT + 3.1, ROUND, proud=0.13)
        wall_box(m, "render_cream", facing, 0.2, facing[3] - 0.2, BRIM_WALK - 1.3, BRIM_WALK - 0.9, -0.1, 0.3)
    # Cannons on the ramparts, a stone sentry box, the raised platform with the flag.
    for w in walls(plan, 10.0):
        for t in bays(w, 4.6, 2.0)[0]:
            x, z = on_wall(w, t, -2.7)
            cannon(m, x, z, BRIM_WALK, w[2][0], w[2][1])
    for i in (0, 16, 19):
        a, b, c = raw[i], raw[i - 1], raw[(i + 1) % len(raw)]
        x, z = (a[0] * 6 + b[0] + c[0]) / 8, (a[1] * 6 + b[1] + c[1]) / 8
        m.frustum("concrete_dark", x, z, 1.0, 1.0, BRIM_WALK, BRIM_WALK + 2.8, seg=8)
        m.frustum("stone_masonry", x, z, 1.2, 0.2, BRIM_WALK + 2.8, BRIM_WALK + 3.9, seg=8)
    (px, pz), (qx, qz) = en_xz([(-2.0, 93.0), (-5.5, 92.2)], BRIM_HEADING)
    m.cbox("concrete_dark", px, pz, 5.6, 4.0, BRIM_WALK, BRIM_WALK + 2.2)
    m.cbox("concrete_dark", qx, qz, 2.4, 3.0, BRIM_WALK + 2.2, BRIM_WALK + 3.8)
    flag(m, px - 1.6, pz, BRIM_WALK + 2.2, BRIM_WALK + 10.0, ("green_paint", "sign_black", "red_paint"))
    # The way in: a flight of steps up the south wall to the gate.
    w = max((k for k in walls(plan, 12.0) if k[2][1] > 0.9), key=lambda k: k[3])
    t = w[3] / 2
    for k in range(9):
        wall_box(m, "stone_masonry", w, t - 2.0, t + 2.0, 0.0, BRIM_COURT * (9 - k) / 9, 1.2 + k * 0.62, 1.2 + (k + 1) * 0.62)
    wall_box(m, "stone_masonry", w, t - 2.0, t + 2.0, 0.0, BRIM_COURT, 0.0, 1.2)
    for s in (-1, 1):
        a, b = sorted((t + s * 2.0, t + s * 2.5))
        wall_box(m, "concrete_dark", w, a, b, 0.0, BRIM_COURT + 1.0, 0.0, 1.8)
        wall_box(m, "concrete_dark", w, a, b, 0.0, BRIM_COURT * 0.5, 1.8, 7.0)
    wall_box(m, "render_cream", w, t - 2.0, t + 2.0, BRIM_COURT, BRIM_COURT + 4.4, -0.2, 0.3)
    panel(m, "door", w, t, 2.4, BRIM_COURT, BRIM_COURT + 3.6, ROUND, proud=0.37)
    # The outworks: the walled platform round the west side, and the wall of the place of arms to the east.
    west = ccw(en_xz(BRIM_WEST, BRIM_HEADING))
    outline_prism(m, "concrete_dark", west, 0.0, 3.4, roof="stone_masonry")
    band(m, "render_cream", west, 2.7, 3.0, out=0.15, thick=0.3)
    band(m, "concrete_dark", west, 3.4, 4.4, thick=0.7)
    east = en_xz(BRIM_EAST, BRIM_HEADING)
    turn = 1.0 if area2(east) > 0 else -1.0
    for k in range(4):
        w = wall(east[k], east[k + 1]) if turn > 0 else wall(east[k + 1], east[k])
        wall_box(m, "concrete_dark", w, -0.4, w[3] + 0.4, 0.0, 2.6, -1.0, 0.0)
        wall_box(m, "stone_masonry", w, -0.5, w[3] + 0.5, 2.6, 2.9, -1.1, 0.1)
    for x, z in (on_wall(w, 0.0, 9.0) for w in walls(plan, 14.0)):
        lamp_light(BRIM_ID, x, 3.0, z)


def brim_build(m):
    brim_real(m)
    finish(m, BRIM_ID)


BRIM_LAT2, BRIM_LON2 = origin_at(brim_build, BRIM_ID, BRIM_LAT, BRIM_LON, BRIM_HEADING)


@landmark(
    BRIM_ID, "Brimstone Hill Fortress",
    "Fort George, the citadel of the British hilltop fortress on Saint Kitts, a World Heritage Site: walls of black "
    "volcanic stone with pale limestone corners, cannons on the ramparts, and arcaded casemates round the parade inside. "
    "Open to visitors.",
    "Brimstone Hill Fortress",
    dict(latitude=BRIM_LAT2, longitude=BRIM_LON2, heading_deg=BRIM_HEADING, osm="relation/9330515"),
    storeys=2, jobs=12, basement_levels=0, depth_m=4.0)
def brimstone_hill_fortress(m):
    brim_build(m)


EXTRA[BRIM_ID] = attraction([
    # The capacity and the stay are estimates, the fortress's 800 shared with the bastion and the pavilions; OSM gives no hours.
    "capacity = 500",
    "stay = 90",
    "outdoor = true",
], 96)


# The works below the citadel, each a model of its own on the hillside's own ground: OSM's outlines, east and north metres from
# BRIM_LAT, BRIM_LON as above. Their walls go well down into the slope. The heights of the ground are 30 m elevation data's.

def site_piece(id, name, description, real_name, osm, at, heading, real, storeys=1, jobs=0, visited=None, depth=4.0):
    """One building of a site: real(m) draws it in real axes about `at` (latitude, longitude), +Z its heading."""
    def build(m):
        real(m)
        finish(m, id)

    lat, lon = origin_at(build, id, at[0], at[1], heading)
    PACK["assets"].append(dict(
        id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys, households=0, jobs=jobs, visitors=0,
        basement_levels=0, depth_m=depth, footing=None, icon="landmark", centred=False, recentre=False, build=build,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), broadcast=None, structure=None))
    EXTRA[id] = attraction(visited[1], visited[0]) if visited else "[attraction]\nnone = true\n"


def brim_about(e, n):
    return move(BRIM_LAT, BRIM_LON, e, n)


def brim_xz(pts, middle, heading):
    return en_xz([(e - middle[0], n - middle[1]) for e, n in pts], heading)


def broken_bay(m, mat, w, t0, t1, y0, spring, rise, top, thick):
    """A bay of a wall with a round-arched opening through it, 0.7 m of pier on each side."""
    a, b = t0 + 0.7, t1 - 0.7
    wall_box(m, mat, w, t0, a, y0, top, -thick, 0.0)
    wall_box(m, mat, w, b, t1, y0, top, -thick, 0.0)
    mid, half = (a + b) / 2, (b - a) / 2
    pts = [(mid - half * math.cos(math.pi * k / 6), spring + rise * math.sin(math.pi * k / 6)) for k in range(7)]
    for (ta, ya), (tb, yb) in zip(pts, pts[1:]):
        c = [on_wall(w, ta, -thick), on_wall(w, tb, -thick), on_wall(w, tb, 0.0), on_wall(w, ta, 0.0)]
        p = [(x, y, z) for (x, z), y in zip(c, (ya, yb, yb, ya))] + [(x, top, z) for x, z in c]
        m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# The Prince of Wales Bastion (OSM way 670829576): two arms and a blunt point towards the sea, a gun platform round a lawn.
PWB_AT, PWB_HEADING = (-110.0, -11.0), 240.9
PWB_PLAN = [(-89.3, 12.2), (-133.2, -12.3), (-136.7, -30.5), (-114.1, -34.9), (-81.7, -14.9), (-84.3, -10.7), (-93.1, -16.1), (-93.9, -14.9),
            (-114.4, -27.6), (-126.9, -23.6), (-125.0, -17.7), (-97.1, -0.8), (-97.9, 0.0), (-86.1, 6.6)]
PWB_LAWN = [(-86.1, 6.6), (-97.9, 0.0), (-97.1, -0.8), (-125.0, -17.7), (-126.9, -23.6), (-114.4, -27.6), (-93.9, -14.9), (-93.1, -16.1), (-84.3, -10.7)]
PWB_LEVEL = 5.0                                     # the platform over the ground in its middle: level with the ground behind it


def pwb_real(m):
    y, deep = PWB_LEVEL, -14.0
    outer = brim_xz(PWB_PLAN, PWB_AT, PWB_HEADING)
    plan = ccw(outer)
    outline_prism(m, "concrete_dark", plan, deep, y, roof="stone_masonry")
    outline_prism(m, "concrete_dark", ccw(brim_xz(PWB_LAWN, PWB_AT, PWB_HEADING)), deep, y - 0.3, roof="grass")
    turn = area2(outer) > 0
    for k in range(4):                              # the parapet along the four outer walls, a gun in each embrasure
        w = wall(outer[k], outer[k + 1]) if turn else wall(outer[k + 1], outer[k])
        wall_box(m, "render_cream", w, 0.0, w[3], y - 0.9, y - 0.6, -0.1, 0.2)
        for t0, t1 in ((0.0, 0.9), (w[3] - 0.9, w[3])):
            for i in range(5):
                wall_box(m, "render_cream", w, t0, t1, deep + 9.0 + 1.8 * i, deep + 10.0 + 1.8 * i, -0.1, 0.07)
        middles, pitch = bays(w, 7.4, 0.0)
        wall_box(m, "concrete_dark", w, 0.0, w[3], y, y + 0.7, -1.3, 0.0)
        for t in middles:
            wall_box(m, "concrete_dark", w, t - pitch / 2, t - 0.6, y + 0.7, y + 1.7, -1.3, 0.0)
            wall_box(m, "concrete_dark", w, t + 0.6, t + pitch / 2, y + 0.7, y + 1.7, -1.3, 0.0)
            x, z = on_wall(w, t, -2.6)
            cannon(m, x, z, y, w[2][0], w[2][1])
    # The two stone houses at the back, on the ends of the arms.
    for p, q, r in ((13, 0, 1), (5, 4, 3)):
        a, b = outer[p], outer[q]
        c = outer[r]
        side = wall(b, c)
        s = 1.0 if (a[0] - b[0]) * side[2][0] + (a[1] - b[1]) * side[2][1] > 0 else -1.0
        o = sorted((s * 1.4, s * 5.6))
        gable_block(m, "concrete_dark", "stone_masonry", side, 0.6, 8.6, o[0], o[1], y, y + 2.8, y + 4.3)
        inner = wall(on_wall(side, 8.6, s * 5.6), on_wall(side, 0.6, s * 5.6)) if s > 0 else wall(on_wall(side, 0.6, s * 5.6), on_wall(side, 8.6, s * 5.6))
        for t in (2.0, 6.0):
            panel(m, "render_cream", inner, t, 1.3, y + 1.0, y + 2.3)
            panel(m, "window", inner, t, 0.8, y + 1.2, y + 2.1, proud=0.12)
        panel(m, "render_cream", inner, 4.0, 1.5, y, y + 2.4, ROUND)
        panel(m, "door", inner, 4.0, 1.0, y, y + 2.1, ROUND, proud=0.12)
    x, z = brim_xz([(-96.0, 4.6)], PWB_AT, PWB_HEADING)[0]
    m.frustum("trim_white", x, z, 0.1, 0.07, y, y + 9.0, seg=6)


# The long work on the ledge below it (OSM way 670829577): what it was is in no source; drawn as a vaulted gun platform.
LWK_AT, LWK_HEADING = (-171.1, -112.0), 287.8
LWK_PLAN = [(-168.4, -87.4), (-183.2, -133.6), (-173.9, -136.6), (-159.1, -90.3)]


def lwk_real(m):
    plan = ccw(brim_xz(LWK_PLAN, LWK_AT, LWK_HEADING))
    outline_prism(m, "concrete_dark", plan, -7.0, 5.0, roof="stone_masonry")
    band(m, "render_cream", plan, 4.1, 4.4, out=0.15, thick=0.3)
    band(m, "concrete_dark", plan, 5.0, 6.1, thick=0.9)
    front = max(walls(plan), key=lambda w: (round(w[3]), w[2][1]))
    for t in bays(front, 5.2, 1.5)[0]:
        panel(m, "render_cream", front, t, 3.4, 0.4, 3.8, ROUND)
        panel(m, SHADE, front, t, 2.6, 0.4, 3.4, ROUND, proud=0.12)
    for w in walls(plan, 5.0):
        for t0, t1 in ((0.0, 0.8), (w[3] - 0.8, w[3])):
            for i in range(3):
                wall_box(m, "render_cream", w, t0, t1, 0.4 + 1.5 * i, 1.2 + 1.5 * i, -0.1, 0.07)


# The walls across the road up, on the west side (OSM way 683564480), and the ground under each of their corners, metres above the
# sea as the game's own map has it, WWK_SEA in their middle, where the game stands them. The point without a pier is where the
# slope steepens on a straight wall.
WWK_AT, WWK_HEADING, WWK_SEA = (-255.0, 42.0), 270.0, 147.9
WWK_PLAN = [(-205.0, 57.4, 150.5), (-240.6, 46.4, 147.4), (-244.5, 62.4, 146.8), (-265.7, 62.4, 147.2), (-305.1, 62.3, 127.7), (-270.2, 23.5, 144.6),
            (-237.7, 20.9, 150.7)]
WWK_NO_PIER = 3
WWK_FOOT = 5.0                                      # how far the walls go into the ground


def wwk_real(m):
    pts = brim_xz([p[:2] for p in WWK_PLAN], WWK_AT, WWK_HEADING)
    closed = area2(pts) > 0
    for k in range(len(pts) - 1):
        a, b, ya, yb = pts[k], pts[k + 1], WWK_PLAN[k][2] - WWK_SEA, WWK_PLAN[k + 1][2] - WWK_SEA
        w = wall(a, b) if closed else wall(b, a)
        if not closed:
            ya, yb = yb, ya
        n = max(1, int(round(w[3] / 6.0)))
        for i in range(n):                          # stepping down the slope
            t0, t1 = w[3] * i / n, w[3] * (i + 1) / n
            y = ya + (yb - ya) * (i + 0.5) / n
            wall_box(m, "concrete_dark", w, t0, t1, y - WWK_FOOT, y + 3.6, -1.4, 0.0)
            wall_box(m, "stone_masonry", w, t0, t1, y + 3.6, y + 3.9, -1.5, 0.1)
            if i % 2 == 0:
                panel(m, SHADE, w, (t0 + t1) / 2, 0.5, y + 1.7, y + 2.7)
    for k, ((x, z), p) in enumerate(zip(pts, WWK_PLAN)):   # the corners' piers, their stones pale
        if k == WWK_NO_PIER:
            continue
        y = p[2] - WWK_SEA
        m.cbox("concrete_dark", x, z, 2.4, 2.4, y - WWK_FOOT, y + 4.6)
        m.cbox("render_cream", x, z, 2.7, 2.7, y + 4.6, y + 5.0)


# The barracks' ruins (OSM way 1377080660, building=ruins): broken walls of arches without a roof.
BRK_AT, BRK_HEADING = (117.5, 104.2), 62.7
BRK_PLAN = [(105.1, 113.7), (117.0, 119.8), (129.9, 94.8), (118.0, 88.7)]


def brk_real(m):
    plan = ccw(brim_xz(BRK_PLAN, BRK_AT, BRK_HEADING))
    outline_prism(m, "concrete_dark", offset(plan, 0.5), -5.0, 0.25, roof="grass")
    dark, pale = "concrete_dark", "stone_masonry"
    for j, w in enumerate(walls(plan)):
        n = int(round(w[3] / 4.0))
        step = w[3] / n
        for k in range(n):
            t0, t1 = k * step, (k + 1) * step
            state = (k * 5 + j * 3) % 7              # which bays still stand
            if state in (0, 2, 4, 5):
                broken_bay(m, pale if state == 2 else dark, w, t0, t1, 0.2, 2.4, 1.2, 4.3 + 0.35 * (state % 3), 0.8)
            elif state == 3:
                wall_box(m, dark, w, t0, t1, 0.2, 1.5, -0.8, 0.0)
                wall_box(m, dark, w, t0, t0 + 1.3, 1.5, 3.1, -0.8, 0.0)
        for t, top in ((0.0, 7.6), (w[3] - 1.7, 6.2 + 0.6 * j)):   # the corners and chimneys stand highest
            wall_box(m, dark, w, t, t + 1.7, 0.2, top, -1.0, 0.05)
            wall_box(m, dark, w, t + 0.4, t + 1.2, top, top + 0.7, -0.8, -0.1)
            for i in range(4):
                wall_box(m, "render_cream", w, t, t + 0.6, 0.6 + 1.4 * i, 1.2 + 1.4 * i, -0.2, 0.1)
    long = max(walls(plan), key=lambda w: w[3])
    for f in (0.34, 0.67):                           # the cross walls, broken down towards the middle
        t = long[3] * f
        wall_box(m, dark, long, t - 0.4, t + 0.4, 0.2, 5.4, -5.0, -0.8)
        wall_box(m, dark, long, t - 0.4, t + 0.4, 0.2, 2.2, -8.2, -5.0)


# The buildings at the head of the road, today for the visitors (OSM ways 670829573, 1426224242 and 670829575).
PAV_AT, PAV_HEADING = (9.0, 12.0), 173.3
# Each with its floor's height over the ground in the middle of the three: the first stands on the foot of the citadel's hill.
PAV_PLANS = [([(-5.6, 25.8), (-4.6, 17.0), (16.8, 19.4), (15.8, 28.3)], 7.5),
             ([(-12.2, 7.6), (-8.2, -2.4), (4.8, 2.8), (0.8, 12.8)], 0.0),
             ([(14.6, 5.5), (19.8, -3.8), (31.5, 2.6), (26.3, 11.9)], 0.4)]


def pav_real(m):
    for pts, y in PAV_PLANS:
        plan = ccw(brim_xz(pts, PAV_AT, PAV_HEADING))
        outline_prism(m, "stone_masonry", plan, -6.0, y + 0.5, roof="paving")
        y += 0.5
        inner = offset(plan, -1.9)
        outline_prism(m, "stone_masonry", inner, y - 0.1, y + 3.0)
        for w in walls(inner, 3.0):
            middles = bays(w, 3.2, 0.5)[0]
            for k, t in enumerate(middles):
                if k == len(middles) // 2:
                    panel(m, "falu_red", w, t, 1.7, y, y + 2.6)
                    panel(m, "trim_white", w, t, 1.0, y, y + 2.2, proud=0.12)
                else:
                    panel(m, "trim_white", w, t, 1.4, y + 0.8, y + 2.4)
                    panel(m, "window", w, t, 1.0, y + 1.0, y + 2.2, proud=0.12)
        for w in walls(offset(plan, -0.25), 3.0):    # the white verandas
            middles, pitch = bays(w, 2.6, 0.0)
            for t in [middles[0] - pitch / 2 + pitch * k for k in range(len(middles))]:
                wall_box(m, "trim_white", w, t, t + 0.16, y, y + 2.6, -0.16, 0.0)
            wall_box(m, "trim_white", w, 0.0, w[3], y + 2.4, y + 2.65, -0.18, 0.02)
            for t in [t for k, t in enumerate(middles) if k != len(middles) // 2]:
                wall_box(m, "trim_white", w, t - pitch / 2, t + pitch / 2, y + 0.85, y + 0.95, -0.12, -0.04)
        w = max(walls(plan), key=lambda k: round(k[3], 1))
        depth = max(k[3] for k in walls(plan) if abs(k[1][0] * w[1][0] + k[1][1] * w[1][1]) < 0.5)
        gable_block(m, "zinc", "slate", w, -0.4, w[3] + 0.4, -depth - 0.4, 0.4, y + 2.6, y + 2.75, y + 5.6, hip=depth / 2)


_PARK = "Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts"
site_piece(
    "brimstone-hill-prince-of-wales-bastion", "Prince of Wales Bastion",
    f"A bastion of {_PARK}: a gun platform round a lawn on high walls of black volcanic stone, its cannons pointing out to sea, with two small stone "
    "houses at the back. The first part to be restored, reopened in 1973.",
    "Prince of Wales Bastion", "way/670829576", brim_about(*PWB_AT), PWB_HEADING, pwb_real, depth=14.0, jobs=4, visited=(40, ["capacity = 200", "stay = 30", "outdoor = true"]))
site_piece(
    "brimstone-hill-lower-work", "Lower Work of Brimstone Hill",
    f"A long vaulted work of black volcanic stone on a ledge below the bastions of {_PARK}, facing the sea.",
    "Brimstone Hill lower work", "way/670829577", brim_about(*LWK_AT), LWK_HEADING, lwk_real, depth=7.0)
site_piece(
    "brimstone-hill-west-walls", "West Walls of Brimstone Hill",
    f"The walls across the road that climbs to {_PARK}: black volcanic stone with loopholes, stepping down the slope beside the hairpin bends.",
    "Brimstone Hill west walls", "way/683564480", brim_about(*WWK_AT), WWK_HEADING, wwk_real, depth=26.0)
site_piece(
    "brimstone-hill-barracks", "Barracks of Brimstone Hill",
    f"The ruins of a barracks of {_PARK}: broken walls of dark stone with round arches, open to the sky and the sea.",
    "Brimstone Hill barracks", "way/1377080660", brim_about(*BRK_AT), BRK_HEADING, brk_real, storeys=2, depth=5.0)
site_piece(
    "brimstone-hill-pavilions", "Pavilions of Brimstone Hill",
    f"The three houses at the head of the road below the citadel of {_PARK}, for its visitors: stone walls, white verandas and grey hipped roofs.",
    "Brimstone Hill pavilions", "way/670829573", brim_about(*PAV_AT), PAV_HEADING, pav_real, depth=6.0, jobs=9, visited=(20, ["capacity = 100", "stay = 30", "outdoor = false"]))
BRIM_LOWER = ["brimstone-hill-prince-of-wales-bastion", "brimstone-hill-lower-work", "brimstone-hill-west-walls", "brimstone-hill-barracks",
              "brimstone-hill-pavilions"]
# The hill of the blueprint is the citadel's own; the other parts stand 15 to 95 m lower and take the slope as it is
# (landmark_blueprints.NO_PAD).
PACK["sites"][BRIM_ID] = {
    "name": "Brimstone Hill Fortress", "real_name": "Brimstone Hill Fortress", "main": BRIM_ID,
    "description": "The British hilltop fortress on Saint Kitts, a World Heritage Site: the citadel, Fort George, on the top, and on the slopes below it the "
                   "Prince of Wales Bastion, the walls across the road, the ruins of the barracks and the visitors' pavilions.",
    "pieces": [BRIM_ID] + BRIM_LOWER, "ground": "hill"}


# =============================================================================
# Gran Teatro de La Habana (1915)
# =============================================================================

GTH_ID = "gran-teatro-de-la-habana"
GTH_LAT, GTH_LON = 23.136828, -82.359604            # Wikidata's place, the point the metres below are counted from
GTH_HEADING = 81.0                                  # square to the front on the Paseo del Prado
# The outline (OSM relation 19355360, outer way 23905470) and its light court (inner way 1414923031).
GTH_PLAN = [(30.09, 44.73), (32.43, 43.93), (34.03, 41.94), (36.34, 27.37), (38.43, 14.29), (40.79, -0.61), (43.17, -15.61),
            (42.96, -17.34), (41.83, -18.34), (-25.61, -30.38), (-27.39, -30.06), (-28.53, -28.93), (-34.42, -1.99),
            (-41.21, 31.86), (2.6, 39.86)]
GTH_COURT = [(-14.69, 1.63), (-13.18, -6.24), (-1.17, -3.93), (-2.68, 3.95)]
# The three corner towers OSM maps: two round storeys, 5.5 m and 3.7 m across (ways 936188237 to 936188242).
GTH_TOWERS = [(29.2, 39.9), (39.2, -14.7), (-24.6, -25.8)]
GTH_DOME = (7.1, 5.5, 9.0, 6.6)                     # the dome's middle, its radius and its glass's (ways 1414523318, 1414923030)
GTH_STAGE = ((-34.4, -2.0), (-41.2, 31.9))          # the west end of the hall's gabled roof (way 936188243, 34.6 m wide)
# The flat roof behind the front (way 1414923032), its round ends simplified.
GTH_ATTIC = [(19.7, 30.3), (26.3, -6.5), (29.0, -10.2), (33.5, -10.0), (36.0, -4.7), (29.4, 32.2), (26.2, 35.8), (21.4, 34.9)]
GTH_GROUND = 6.6                                    # estimated, as all the heights here
GTH_CORNICE = 18.4
GTH_ROOF = 19.4


def gth_angel(m, x, z, y, turn):
    """A winged bronze figure, about 4 m tall, in a few simple solids; turn: the way it faces."""
    f = (math.sin(turn), math.cos(turn))
    r = (f[1], -f[0])
    m.frustum("iron", x, z, 0.55, 0.22, y, y + 2.2, seg=6)
    m.ellipsoid("iron", x, y + 2.6, z, 0.26, 0.34, 0.26, seg=6, rings=4)
    m.beam("iron", (x, y + 1.9, z), (x + f[0] * 1.3 + r[0] * 0.3, y + 2.5, z + f[1] * 1.3 + r[1] * 0.3), 0.2)
    for s in (-1, 1):
        root = (x - f[0] * 0.2, y + 1.2, z - f[1] * 0.2)
        low = (x - f[0] * 0.7 + s * r[0] * 1.0, y + 1.5, z - f[1] * 0.7 + s * r[1] * 1.0)
        tip = (x - f[0] * 0.9 + s * r[0] * 1.5, y + 4.0, z - f[1] * 0.9 + s * r[1] * 1.5)
        high = (x - f[0] * 0.2, y + 2.2, z - f[1] * 0.2)
        b = (-f[0] * 0.14, 0.0, -f[1] * 0.14)
        front = [root, low, tip, high]
        m.solid("iron", front + [(p[0] + b[0], p[1], p[2] + b[2]) for p in front],
                [(0, 1, 2), (0, 2, 3), (4, 5, 6), (4, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def gth_tower(m, x, z, turn):
    y = GTH_ROOF
    m.frustum("render_cream", x, z, 3.5, 3.5, y - 1.0, y + 2.6, seg=8)
    m.frustum("whitewash", x, z, 3.8, 3.8, y + 2.6, y + 3.1, seg=8)
    y += 3.1
    for r, tall, posts in ((2.2, 5.4, 2.75), (1.45, 4.2, 1.85)):
        m.frustum("whitewash", x, z, r, r, y, y + tall, seg=8)
        m.frustum("whitewash", x, z, posts, posts, y, y + 0.8, seg=8)
        for k in range(8):
            a = 2 * math.pi * k / 8
            m.cbox("whitewash", x + (posts - 0.3) * math.cos(a), z + (posts - 0.3) * math.sin(a), 0.45, 0.45, y + 0.8, y + tall - 0.6)
        for k in range(8):
            a, b = 2 * math.pi * (k - 0.5) / 8, 2 * math.pi * (k + 0.5) / 8
            w = wall((x + r * math.cos(b), z + r * math.sin(b)), (x + r * math.cos(a), z + r * math.sin(a)))
            w = w if w[2][0] * math.cos((a + b) / 2) + w[2][1] * math.sin((a + b) / 2) > 0 else wall(
                (x + r * math.cos(a), z + r * math.sin(a)), (x + r * math.cos(b), z + r * math.sin(b)))
            panel(m, "window", w, w[3] / 2, w[3] * 0.62, y + 1.1, y + tall - 1.0, ROUND)
        m.frustum("whitewash", x, z, posts, posts + 0.35, y + tall - 0.6, y + tall, seg=8)
        y += tall
        for k in range(8):
            a = 2 * math.pi * k / 8
            m.frustum("whitewash", x + posts * math.cos(a), z + posts * math.sin(a), 0.22, 0.05, y, y + 0.9, seg=5)
    m.frustum("copper_green", x, z, 1.7, 1.35, y, y + 0.9, seg=8)
    m.frustum("copper_green", x, z, 1.35, 0.5, y + 0.9, y + 1.8, seg=8)
    m.frustum("copper_green", x, z, 0.5, 0.35, y + 1.8, y + 2.7, seg=8)
    gth_angel(m, x, z, y + 2.7, turn)
    return y + 2.7


def gth_real(m):
    raw = en_xz(GTH_PLAN, GTH_HEADING)
    plan, court = ccw(raw), en_xz(GTH_COURT, GTH_HEADING)
    for w in walls(plan, 0.05):
        a, b = on_wall(w, 0.0, 0.0), on_wall(w, w[3], 0.0)
        cx, cz = on_wall(w, w[3] / 2, -1.0)
        m.face("render_cream", [(a[0], 0.0, a[1]), (b[0], 0.0, b[1]), (b[0], GTH_CORNICE, b[1]), (a[0], GTH_CORNICE, a[1])],
               (cx, GTH_CORNICE / 2, cz))
    ring_top(m, "paving", plan, court, GTH_CORNICE)
    court_walls(m, "render_cream", court, 7.0, GTH_CORNICE)
    floor(m, "paving", court, 7.0)
    band(m, "concrete_light", plan, 0.0, 0.7, out=0.25, thick=0.4)
    band(m, "concrete_light", plan, GTH_GROUND, GTH_GROUND + 0.5, out=0.9, thick=1.2)
    band(m, "whitewash", plan, GTH_CORNICE - 1.5, GTH_CORNICE - 1.0, out=0.3, thick=0.5)
    band(m, "whitewash", plan, GTH_CORNICE - 0.5, GTH_CORNICE, out=0.9, thick=1.2)
    band(m, "render_cream", plan, GTH_CORNICE, GTH_ROOF, out=0.2, thick=0.6)
    # The street fronts, bay by bay: the arcade at the pavement, two tiers of tall windows between giant pilasters,
    # balconies, and urns along the roof.
    for w in walls(plan, 6.0):
        middles, pitch = bays(w, 4.9, 0.7)
        east = w[2][1] > 0.95
        for k, t in enumerate(middles):
            panel(m, "whitewash", w, t, pitch * 0.74, 0.7, GTH_GROUND - 0.4, ROUND)
            panel(m, SHADE, w, t, pitch * 0.62, 0.0, GTH_GROUND - 0.7, ROUND, proud=0.27)
            panel(m, "whitewash", w, t, 2.5, 7.5, 11.2)
            panel(m, "window", w, t, 1.8, 7.5, 10.8, proud=0.13)
            wall_box(m, "whitewash", w, t - 1.4, t + 1.4, 11.7, 12.0, -0.1, 0.75)
            wall_box(m, "whitewash", w, t - 1.4, t + 1.4, 12.0, 12.8, 0.62, 0.75)
            panel(m, "whitewash", w, t, 2.7, 12.0, 16.4, ROUND)
            panel(m, "window", w, t, 2.0, 12.0, 15.9, ROUND, proud=0.13)
            wall_box(m, "iron", w, t - 1.5, t + 1.5, 7.1, 8.0, 0.75, 0.85)
        for k in range(len(middles) + 1):
            t = 0.7 + pitch * k
            wall_box(m, "render_cream", w, t - 0.45, t + 0.45, 0.7, GTH_GROUND, -0.1, 0.45)
            wall_box(m, "whitewash", w, t - 0.38, t + 0.38, GTH_GROUND + 0.5, GTH_CORNICE - 1.5, -0.1, 0.5)
            x, z = on_wall(w, t, -0.1)
            m.cbox("whitewash", x, z, 0.8, 0.8, GTH_ROOF, GTH_ROOF + 0.7)
            m.frustum("whitewash", x, z, 0.2, 0.42, GTH_ROOF + 0.7, GTH_ROOF + 1.2, seg=6)
            m.frustum("whitewash", x, z, 0.42, 0.04, GTH_ROOF + 1.2, GTH_ROOF + 2.0, seg=6)
        if east:
            # A curved gable over the middle of each part of the front, a white marble group before it.
            t = w[3] / 2
            wall_box(m, "whitewash", w, t - 2.9, t + 2.9, GTH_CORNICE, GTH_ROOF + 0.4, -0.5, 0.35)
            for size, proud, mat in ((5.8, 0.35, "whitewash"), (4.4, 0.42, "render_cream")):
                panel(m, mat, w, t, size, GTH_ROOF + 0.4, GTH_ROOF + 0.4 + size / 2, ROUND, proud=proud)
            back = wall(on_wall(w, w[3], -0.5), on_wall(w, 0.0, -0.5))
            panel(m, "whitewash", back, t, 5.8, GTH_ROOF + 0.4, GTH_ROOF + 3.3, ROUND, proud=0.0)
            rim = [(a * 2.9, GTH_ROOF + 0.4 + b * 2.9) for a, b in ROUND]
            for (a0, y0), (a1, y1) in zip(rim, rim[1:]):
                q = [on_wall(w, t + a0, 0.35), on_wall(w, t + a1, 0.35), on_wall(w, t + a1, -0.5), on_wall(w, t + a0, -0.5)]
                cx, cz = on_wall(w, t, 0.0)
                m.face("whitewash", [(q[0][0], y0, q[0][1]), (q[1][0], y1, q[1][1]), (q[2][0], y1, q[2][1]), (q[3][0], y0, q[3][1])],
                       (cx, GTH_ROOF, cz))
            for s, tall in ((-0.8, 1.9), (0.0, 2.6), (0.8, 1.9)):
                x, z = on_wall(w, t + s, 0.8)
                m.frustum("trim_white", x, z, 0.42, 0.2, GTH_CORNICE, GTH_CORNICE + tall, seg=6)
                m.ellipsoid("trim_white", x, GTH_CORNICE + tall + 0.2, z, 0.22, 0.28, 0.22, seg=6, rings=4)
            lamp_light(GTH_ID, *_lamp(w, t - 4.5, 2.0, 4.2))
            lamp_light(GTH_ID, *_lamp(w, t + 4.5, 2.0, 4.2))
    # A window a storey on the rounded corners.
    for w in (k for k in walls(plan, 1.4) if k[3] < 6.0):
        t = w[3] / 2
        for y0, y1, head in ((1.2, 5.6, ROUND), (7.5, 10.8, None), (12.0, 15.9, ROUND)):
            panel(m, "whitewash", w, t, 1.25, y0 - 0.2, y1 + 0.3, head)
            panel(m, "window", w, t, 0.8, y0, y1, head, proud=0.13)
    # The entrance canopy in the middle of the front.
    fronts = [w for w in walls(plan, 6.0) if w[2][1] > 0.95]
    ends = [on_wall(w, t, 0.0) for w in fronts for t in (0.0, w[3])]
    mid = ((min(p[0] for p in ends) + max(p[0] for p in ends)) / 2, max(p[1] for p in ends))
    m.box("iron", mid[0] - 5.0, mid[0] + 5.0, 5.0, 5.3, mid[1] - 1.0, mid[1] + 3.0)
    for s in (-1, 1):
        m.cbox("iron", mid[0] + s * 4.7, mid[1] + 2.7, 0.2, 0.2, 0.0, 5.0)
    # The hall's gabled roof, the low roof behind the front, the glazed dome over the stairs.
    s0, s1 = en_xz(GTH_STAGE, GTH_HEADING)
    w = wall(s0, s1)
    w = w if w[2][1] < 0 else wall(s1, s0)
    gable_block(m, "render_grey", "zinc", w, 1.0, w[3] - 1.0, -31.0, -1.2, GTH_CORNICE, GTH_CORNICE + 1.6, GTH_CORNICE + 5.6, across=True)
    attic = ccw(en_xz(GTH_ATTIC, GTH_HEADING))
    outline_prism(m, "render_cream", attic, GTH_CORNICE, GTH_CORNICE + 2.4, roof="concrete_light")
    band(m, "whitewash", attic, GTH_CORNICE + 2.0, GTH_CORNICE + 2.7, out=0.25, thick=0.6)
    (dx, dz), = en_xz([GTH_DOME[:2]], GTH_HEADING)
    r, g = GTH_DOME[2], GTH_DOME[3]
    m.frustum("concrete_light", dx, dz, r, r, GTH_CORNICE, GTH_ROOF + 1.4, seg=16)
    m.frustum("concrete_light", dx, dz, r, g, GTH_ROOF + 1.4, GTH_ROOF + 3.6, seg=16)
    m.frustum("glass", dx, dz, g, g * 0.72, GTH_ROOF + 3.6, GTH_ROOF + 5.2, seg=16)
    m.frustum("glass", dx, dz, g * 0.72, 0.4, GTH_ROOF + 5.2, GTH_ROOF + 6.4, seg=16)
    for x, z in en_xz(GTH_TOWERS, GTH_HEADING):
        gth_tower(m, x, z, math.atan2(x, z))


def _lamp(w, t, out, y):
    x, z = on_wall(w, t, out)
    return x, y, z


def gth_build(m):
    gth_real(m)
    finish(m, GTH_ID)


GTH_LAT2, GTH_LON2 = origin_at(gth_build, GTH_ID, GTH_LAT, GTH_LON, GTH_HEADING)


@landmark(
    GTH_ID, "Gran Teatro de La Habana",
    "Havana's great theatre on the Paseo del Prado, opened in 1915 as the palace of the Galician Centre and home of the "
    "national ballet: a neo-baroque front of balconies and arches over an arcade, and white corner towers, each with "
    "a winged bronze figure. Open to visitors.",
    "Gran Teatro de La Habana",
    dict(latitude=GTH_LAT2, longitude=GTH_LON2, heading_deg=GTH_HEADING, osm="relation/19355360"),
    storeys=4, jobs=150, basement_levels=1, depth_m=5.0)
def gran_teatro_de_la_habana(m):
    gth_build(m)


EXTRA[GTH_ID] = attraction([
    # The capacity and the stay are estimates; OSM gives no hours.
    "capacity = 1500",
    "stay = 120",
    "outdoor = false",
])


# =============================================================================
# Parliament Buildings, Bridgetown (1874)
# =============================================================================

BGI_ID = "barbados-parliament-buildings"
BGI_LAT, BGI_LON = 13.0972, -59.6140                # the point the metres below are counted from
BGI_HEADING = 177.1                                 # the west building's long axis, to the square on the south
# The two buildings' outlines (OSM ways 385175773 and 385175774), east and north metres.
BGI_WEST = [(-31.68, -26.24), (-35.4, -26.31), (-36.17, -28.65), (-37.51, -30.19), (-39.27, -31.15), (-41.73, -31.41),
            (-44.0, -30.66), (-45.29, -29.62), (-46.15, -28.42), (-46.82, -26.0), (-49.49, 26.98), (-44.18, 31.4),
            (-37.09, 31.4), (-31.34, 27.42), (-30.23, 11.13), (-27.97, 11.13), (-26.63, -4.29), (-33.0, -5.2)]
BGI_EAST = [(5.68, 47.88), (28.74, -8.88), (26.87, -14.08), (23.53, -15.66), (19.97, -16.25), (14.08, -14.11), (4.34, 8.03),
            (-2.3, 6.26), (-8.06, 8.03), (-11.6, 16.0), (-9.82, 20.43), (-2.74, 24.41), (-10.27, 40.35), (-8.06, 49.2),
            (-1.42, 51.42)]
BGI_WEST_AT, BGI_EAST_AT = (-38.1, 0.0), (8.6, 17.6)  # their middles
BGI_EAST_ID = "barbados-parliament-east-building"
BGI_EAST_HEADING = 157.9                            # the east building's long axis
BGI_ARCADES = ((-33.0, -5.2), (4.34, 8.03))         # an end of each building's two-storey arcade on the court
BGI_BAY = ((-27.97, 11.13), (-26.63, -4.29))        # the west building's bay with the clock tower at its south end
BGI_EAVES = 9.8                                     # estimated, as all the heights here
BGI_WALL = 11.0
BGI_TOWER = 25.0
BGI_DIAL = 2.13                                     # the dials' 7 ft (the Parliament's own history)


def bgi_edge(plan, point):
    """The longer of the two walls of an outline that meet at one of its points."""
    return max((w for w in walls(plan) if math.hypot(w[0][0] - point[0], w[0][1] - point[1]) < 1e-6
                or math.hypot(w[0][0] + w[1][0] * w[3] - point[0], w[0][1] + w[1][1] * w[3] - point[1]) < 1e-6), key=lambda w: w[3])


def pinnacle(m, mat, x, z, size, y0, y1):
    m.cbox(mat, x, z, size, size, y0, y0 + (y1 - y0) * 0.45)
    m.frustum(mat, x, z, size * 0.62, 0.0, y0 + (y1 - y0) * 0.45, y1, seg=4)


def bgi_wing(m, raw, arcade_at, bay=None):
    plan = ccw(raw)
    outline_prism(m, "render_cream", plan, 0.0, BGI_EAVES, roof="zinc")
    band(m, "concrete_light", plan, 0.0, 0.8, out=0.25, thick=0.4)
    band(m, "whitewash", plan, 5.0, 5.35, out=0.2, thick=0.4)
    # The corbel table under the parapet.
    band(m, "whitewash", plan, BGI_EAVES - 0.3, BGI_EAVES + 0.1, out=0.35, thick=0.6)
    merlons(m, "whitewash", plan, BGI_EAVES - 0.8, BGI_EAVES - 0.3, 1.2, 0.5, thick=0.35, out=0.3, shortest=2.4)
    band(m, "render_cream", plan, BGI_EAVES + 0.1, BGI_WALL, thick=0.6)
    arcade = bgi_edge(plan, arcade_at)
    for w in walls(plan, 2.0):
        if w == arcade:
            # Two storeys of pointed arches in shade, green railings, piers and buttress foot.
            middles, pitch = bays(w, 3.5, 0.6)
            for t in middles:
                panel(m, SHADE, w, t, pitch * 0.74, 0.8, 4.7, ROUND)
                panel(m, SHADE, w, t, pitch * 0.8, 5.35, 9.3, POINTED)
                wall_box(m, "shutter_green", w, t - pitch * 0.4, t + pitch * 0.4, 5.35, 6.3, -0.1, 0.14)
            for k in range(len(middles) + 1):
                t = 0.6 + pitch * k
                wall_box(m, "render_cream", w, t - 0.4, t + 0.4, 0.8, 5.0, -0.1, 0.55)
                wall_box(m, "whitewash", w, t - 0.22, t + 0.22, 5.35, 7.4, -0.1, 0.35)
                wall_box(m, "whitewash", w, t - 0.34, t + 0.34, 7.4, 7.7, -0.1, 0.45)
            continue
        if bay and (w == bay or math.dist(on_wall(w, w[3], 0.0), bay[0]) < 0.01 or math.dist(w[0], on_wall(bay, bay[3], 0.0)) < 0.01):
            continue                                 # the tower and the entrance front stand before these
        for t in bays(w, 3.4, 0.5)[0]:
            if w[3] < 3.5:
                # The rounded end's oriels, with their red blinds.
                wall_box(m, "render_grey", w, t - 0.9, t + 0.9, 5.7, 8.2, -0.1, 0.6)
                panel(m, "window", w, t, 1.5, 6.0, 8.0, proud=0.66)
                wall_box(m, "awning_red", w, t - 1.0, t + 1.0, 8.2, 8.6, -0.1, 0.75)
                panel(m, "window", w, t, 1.3, 1.6, 4.2)
            else:
                for y0, y1, head in ((1.5, 4.4, None), (5.9, 8.9, POINTED)):
                    panel(m, "whitewash", w, t, 1.6, y0 - 0.25, y1 + 0.3, head)
                    panel(m, "window", w, t, 1.05, y0, y1, head, proud=0.13)
    return plan


def bgi_xz(pts, middle, heading):
    return en_xz([(e - middle[0], n - middle[1]) for e, n in pts], heading)


def bgi_east(m):
    """The east building, about its own middle and along its own axis."""
    here = lambda pts: bgi_xz(pts, BGI_EAST_AT, BGI_EAST_HEADING)
    plan_e = bgi_wing(m, here(BGI_EAST), here(BGI_ARCADES)[1])
    # The low hipped roof behind the parapet.
    long_e = max(walls(plan_e), key=lambda w: w[3])
    gable_block(m, "zinc", "roof_red", long_e, 4.0, long_e[3] - 6.0, -13.2, -1.2, BGI_EAVES, BGI_EAVES + 0.2, BGI_EAVES + 3.4, hip=5.0)
    # The east building's hall towards the court, its gable and pinnacles.
    face = wall(on_wall(long_e, long_e[3], -30.0), on_wall(long_e, 0.0, -30.0))
    e8, e9, e10, e11 = (here([p])[0] for p in ((-8.06, 8.03), (-11.6, 16.0), (-9.82, 20.43), (-2.74, 24.41)))
    centre = ((e8[0] + e11[0]) / 2, (e8[1] + e11[1]) / 2)
    along = (centre[0] - face[0][0]) * face[1][0] + (centre[1] - face[0][1]) * face[1][1]
    deep = (centre[0] - face[0][0]) * face[2][0] + (centre[1] - face[0][1]) * face[2][1]
    gable_block(m, "render_cream", "roof_red", face, along - 5.2, along + 5.2, deep - 14.0, deep + 1.0, BGI_EAVES, BGI_WALL + 0.2, BGI_WALL + 4.4, across=True)
    for p in (e8, e9, e10, e11):
        pinnacle(m, "whitewash", p[0], p[1], 0.8, BGI_WALL, BGI_WALL + 3.4)


def bgi_west(m):
    """The west building, with the clock tower and the railing across the court."""
    here = lambda pts: bgi_xz(pts, BGI_WEST_AT, BGI_HEADING)
    west, arcade_w = here(BGI_WEST), here(BGI_ARCADES)[0]
    plan_w = ccw(west)
    bay = bgi_edge(plan_w, here(BGI_BAY)[0])
    bgi_wing(m, west, arcade_w, bay)
    long_w = max(walls(plan_w), key=lambda w: w[3])
    gable_block(m, "zinc", "roof_red", long_w, 1.2, long_w[3] - 1.2, -12.6, -1.2, BGI_EAVES, BGI_EAVES + 0.2, BGI_EAVES + 3.4, hip=5.0)
    # The bay: the clock tower at its south end, the gabled entrance with its green doors, the turret.
    south_first = bay[1][1] < 0                      # +Z is the south: does the wall run away from it?
    size = 5.8
    t0 = 0.0 if south_first else bay[3] - size
    g0, g1 = (size + 0.2, bay[3]) if south_first else (0.0, bay[3] - size - 0.2)
    wall_box(m, "render_cream", bay, g0, g1, 0.0, BGI_WALL, -0.6, 0.2)
    gable_block(m, "render_cream", "roof_red", bay, g0, g1, -14.0, 0.2, BGI_WALL, BGI_WALL, BGI_WALL + 4.8, across=True)
    gm = (g0 + g1) / 2
    for s in (-1, 1):
        panel(m, "whitewash", bay, gm + s * 2.1, 3.2, 0.8, 7.2, POINTED, proud=0.26)
        panel(m, "shutter_green", bay, gm + s * 2.1, 2.4, 0.0, 6.4, POINTED, proud=0.33)
        panel(m, "whitewash", bay, gm + s * 1.1, 1.6, 8.0, 11.6, POINTED, proud=0.26)
        panel(m, "window", bay, gm + s * 1.1, 1.0, 8.4, 11.1, POINTED, proud=0.33)
    x, z = on_wall(bay, g0 + 0.2 if not south_first else g1 - 0.2, -0.3)
    m.frustum("render_cream", x, z, 1.5, 1.5, 0.0, 17.0, seg=10)
    m.frustum("whitewash", x, z, 1.5, 1.9, 16.2, 17.0, seg=10)
    m.frustum("render_cream", x, z, 1.8, 0.0, 17.0, 21.0, seg=10)
    ta, tb = (t0 - 0.35, t0 + size) if south_first else (t0, t0 + size + 0.35)
    corner = [on_wall(bay, ta, -size + 0.35), on_wall(bay, tb, -size + 0.35), on_wall(bay, tb, 0.35), on_wall(bay, ta, 0.35)]
    tower = ccw(corner)
    outline_prism(m, "render_cream", tower, 0.0, BGI_TOWER)
    for y in (BGI_WALL + 0.4, 16.2, 19.6):
        band(m, "whitewash", tower, y, y + 0.35, out=0.2, thick=0.4)
    band(m, "whitewash", tower, 0.0, 1.4, out=0.35, thick=0.6)
    for w in walls(tower):
        for s in (-1, 1):
            t = w[3] / 2 + s * 0.85
            for y0, y1 in ((2.6, 4.6), (6.6, 8.8), (12.6, 15.4), (17.0, 19.2)):
                panel(m, "whitewash", w, t, 1.1, y0 - 0.2, y1 + 0.3, POINTED)
                panel(m, "window", w, t, 0.7, y0, y1, POINTED, proud=0.13)
        # The clock's face: a dark dial in a pale ring, its hands at ten past ten.
        y = 21.9
        x, z = on_wall(w, w[3] / 2, 0.0)
        o = w[2]
        for r, mat, d in ((BGI_DIAL / 2 + 0.3, "whitewash", 0.12), (BGI_DIAL / 2, "sign_black", 0.2)):
            m.tube(mat, (x - o[0] * 0.1, y, z - o[1] * 0.1), (x + o[0] * d, y, z + o[1] * d), r, r, seg=16)
        for da, dy in ((-0.62, 0.36), (0.5, 0.3)):
            a, b = on_wall(w, w[3] / 2, 0.24), on_wall(w, w[3] / 2 + da, 0.24)
            m.beam("yellow_paint", (a[0], y, a[1]), (b[0], y + dy, b[1]), 0.09)
        for k in range(4):
            q = math.pi * k / 2
            a, b = on_wall(w, w[3] / 2 + 0.72 * math.cos(q), 0.24), on_wall(w, w[3] / 2 + 0.95 * math.cos(q), 0.24)
            m.beam("yellow_paint", (a[0], y + 0.72 * math.sin(q), a[1]), (b[0], y + 0.95 * math.sin(q), b[1]), 0.09)
    band(m, "whitewash", tower, BGI_TOWER - 0.9, BGI_TOWER, out=0.4, thick=0.8)
    band(m, "render_cream", tower, BGI_TOWER, BGI_TOWER + 0.7, out=0.4, thick=0.6)
    merlons(m, "render_cream", offset(tower, 0.4), BGI_TOWER + 0.7, BGI_TOWER + 1.6, 1.6, 0.9, thick=0.6)
    for x, z in tower:
        pinnacle(m, "render_cream", x, z, 1.0, BGI_TOWER, BGI_TOWER + 4.4)
    fx, fz = (tower[0][0] + tower[2][0]) / 2, (tower[0][1] + tower[2][1]) / 2
    flag(m, fx, fz, BGI_TOWER, BGI_TOWER + 9.0, ("blue_paint", "yellow_paint", "blue_paint"))
    # The green cast-iron railing between the two buildings, to the square.
    a, b = here([(-31.9, -25.6), (14.2, -13.9)])
    w = wall(a, b)
    w = w if w[2][1] > 0 else wall(b, a)
    wall_box(m, "concrete_light", w, 0.0, w[3], 0.0, 0.4, -0.2, 0.2)
    for y in (0.55, 1.75):
        wall_box(m, "green_paint", w, 0.0, w[3], y, y + 0.08, -0.05, 0.05)
    count = 60
    for k in range(count + 1):
        t = w[3] * k / count
        post = k % 5 == 0
        r = 0.12 if post else 0.04
        wall_box(m, "green_paint", w, t - r, t + r, 0.4, 2.2 if post else 1.95, -r, r)
    for t in (w[3] * 0.25, w[3] * 0.5, w[3] * 0.75):
        lamp_light(BGI_ID, *_lamp(w, t, -1.0, 3.5))
    lamp_light(BGI_ID, *_lamp(bay, bay[3] / 2, 2.0, 4.0))


def bgi_place(at):
    return move(BGI_LAT, BGI_LON, at[0], at[1])


# The jobs, the capacity (120 and 500 for both), the stay and the points are estimates; OSM gives no hours.
site_piece(
    BGI_ID, "Parliament Buildings, Bridgetown",
    "The west building of the Parliament of Barbados, finished in 1872: coral stone walls with a rounded end, a pointed arcade on the "
    "court, and the clock tower, moved here from the east building in 1886.",
    "Parliament Buildings", "way/385175773", bgi_place(BGI_WEST_AT), BGI_HEADING, bgi_west, storeys=2, depth=3.0, jobs=60,
    visited=(100, ["capacity = 300", "stay = 45", "outdoor = false"]))
site_piece(
    BGI_EAST_ID, "Parliament Buildings, east building",
    "The east building of the Parliament of Barbados in Bridgetown, finished in 1873, where both its chambers sit: coral stone walls with "
    "a rounded end, a pointed arcade on the court and a gabled hall between pinnacles.",
    "Parliament Buildings, east building", "way/385175774", bgi_place(BGI_EAST_AT), BGI_EAST_HEADING, bgi_east, storeys=2, depth=3.0, jobs=60,
    visited=(60, ["capacity = 200", "stay = 45", "outdoor = false"]))
PACK["sites"][BGI_ID] = {
    "name": "Parliament Buildings, Bridgetown", "real_name": "Parliament Buildings", "main": BGI_ID,
    "description": "The two neo-Gothic buildings of the Parliament of Barbados round their court, finished in 1874: coral stone walls, pointed arcades and the "
                   "clock tower of the west building.",
    "pieces": [BGI_ID, BGI_EAST_ID], "ground": "pad"}


# =============================================================================
# The Red House, Port of Spain (1907)
# =============================================================================

RED_ID = "red-house-port-of-spain"
RED_LAT, RED_LON = 10.6532, -61.5117                # the point the metres below are counted from
RED_HEADING = 89.5                                  # the front towards Woodford Square, square to the outline's long axis
# The outline (OSM way 138155533), east and north metres, without the nodes on straight walls and the south porch.
RED_PLAN = [(-24.12, 66.43), (-23.91, 49.69), (-15.03, 49.8), (-14.88, 38.26), (-17.19, 38.23), (-17.08, 27.22),
            (-13.9, 27.25), (-13.8, 15.97), (-20.83, 15.9), (-20.51, -18.24), (-13.73, -18.17), (-13.62, -29.44),
            (-15.95, -29.47), (-15.85, -41.13), (-13.12, -41.11), (-13.03, -51.17), (-23.21, -51.26), (-23.05, -67.88),
            (18.41, -67.26), (18.38, -63.95), (21.74, -63.9), (21.65, -56.28), (18.5, -56.31), (18.46, -52.52),
            (9.7, -52.63), (9.3, -17.99), (21.2, -17.86), (21.12, -11.38), (13.89, -11.46), (13.66, 7.97), (20.22, 8.05),
            (20.15, 13.67), (14.13, 13.59), (14.1, 16.4), (8.9, 16.33), (8.49, 50.18), (15.67, 50.27), (15.63, 53.8),
            (20.69, 53.85), (20.58, 62.8), (14.65, 62.73), (14.61, 66.91)]
RED_PORCH = ((-1.29, -67.68), (3.87, -75.16))       # the south porch's corners
RED_PAVILIONS = (((-24.0, 66.6), (14.65, 50.0)), ((-23.1, -51.2), (18.4, -67.5)))    # the end pavilions' roofs
RED_WINGS = (((-14.9, 50.0), (8.6, 16.4)), ((-13.6, -18.1), (9.4, -52.0)))           # the long wings' roofs
RED_CORNICE = 11.6                                  # estimated, as the heights below
RED_PARAPET = 12.8
RED_TOWER = 22.4
RED_TOWER_MID = (-2.6, -1.1)                        # the rotunda's middle and half width: estimated
RED_TOWER_HALF = 9.5
RED_TOP = 34.0                                      # Wikidata


def red_rect(pair):
    (ax, az), (bx, bz) = en_xz(pair, RED_HEADING)
    return min(ax, bx), max(ax, bx), min(az, bz), max(az, bz)


def red_pediment(m, w, t0, t1, y, rise):
    """A pediment on a bay of the front: the red triangle in its moulding."""
    for grow, o1, mat in ((0.0, 0.25, "falu_red"), (0.35, 0.05, "roof_red")):
        a, b, c = on_wall(w, t0 - grow, o1), on_wall(w, t1 + grow, o1), on_wall(w, (t0 + t1) / 2, o1)
        d, e, f = on_wall(w, t0 - grow, -1.4), on_wall(w, t1 + grow, -1.4), on_wall(w, (t0 + t1) / 2, -1.4)
        p = [(a[0], y, a[1]), (b[0], y, b[1]), (c[0], y + rise + grow, c[1]), (d[0], y, d[1]), (e[0], y, e[1]), (f[0], y + rise + grow, f[1])]
        m.solid(mat, p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])


def red_real(m):
    plan = ccw(en_xz(RED_PLAN, RED_HEADING))
    outline_prism(m, "falu_red", plan, 0.0, RED_CORNICE, roof="slate")
    band(m, "roof_red", plan, 0.0, 1.1, out=0.25, thick=0.4)
    band(m, "roof_red", plan, 5.7, 6.1, out=0.25, thick=0.4)
    band(m, "roof_red", plan, RED_CORNICE - 0.6, RED_CORNICE, out=0.7, thick=1.0)
    band(m, "falu_red", plan, RED_CORNICE, RED_PARAPET, out=0.1, thick=0.5)
    for w in walls(plan, 2.5):
        middles, pitch = bays(w, 2.9, 0.5)
        loggia = w[3] > 24.0 and abs(w[2][1]) > 0.9 and w[2][1] > 0 or 9.0 < w[3] < 13.0 and w[2][1] < -0.9
        for t in middles:
            if loggia:
                # The wings' galleries: open arches upstairs behind a pale balustrade, tall openings below.
                panel(m, SHADE, w, t, pitch * 0.68, 1.1, 5.0)
                panel(m, "roof_red", w, t, pitch * 0.86, 6.1, 10.7, ROUND)
                panel(m, SHADE, w, t, pitch * 0.68, 6.1, 10.3, ROUND, proud=0.13)
                wall_box(m, "render_cream", w, t - pitch * 0.36, t + pitch * 0.36, 6.1, 7.0, -0.1, 0.22)
            else:
                panel(m, "trim_white", w, t, 1.7, 1.7, 4.7)
                panel(m, "window", w, t, 1.2, 1.9, 4.5, proud=0.13)
                panel(m, "trim_white", w, t, 1.7, 6.9, 10.3, ROUND)
                panel(m, "window", w, t, 1.2, 7.1, 10.05, ROUND, proud=0.13)
        for k in range(len(middles) + 1):
            t = 0.5 + pitch * k
            wall_box(m, "roof_red", w, t - 0.28, t + 0.28, 6.1, RED_CORNICE - 0.6, -0.1, 0.24)
        # Pediments over the bays that stand forward of the middle block and of the pavilions.
        if 5.0 < w[3] < 10.0 and w[2][1] > 0.9:
            red_pediment(m, w, 0.2, w[3] - 0.2, RED_PARAPET, 2.0)
    # The back of the middle block: a pediment at each end.
    back = min((w for w in walls(plan, 30.0) if w[2][1] < -0.9), key=lambda w: abs(on_wall(w, w[3] / 2, 0.0)[0]))
    for t in (0.4, back[3] - 7.4):
        red_pediment(m, back, t, t + 7.0, RED_PARAPET, 2.0)
    # Steps to the front door.
    x0, x1, zf = -7.0 + 1.9, 7.0 + 1.9, 13.6
    for k in range(6):
        m.box("concrete_light", x0, x1, 0.0, 1.1 * (6 - k) / 6, zf + 0.5 + k * 0.45, zf + 0.5 + (k + 1) * 0.45)
    m.box("concrete_light", x0, x1, 0.0, 1.1, zf - 0.4, zf + 0.5)
    m.box("trim_white", (x0 + x1) / 2 - 1.4, (x0 + x1) / 2 + 1.4, 1.1, 5.2, zf - 0.4, zf + 0.45)
    m.box("door", (x0 + x1) / 2 - 1.05, (x0 + x1) / 2 + 1.05, 1.1, 4.8, zf - 0.4, zf + 0.52)
    # The end pavilions' slate mansards with white dormers and ridge.
    for pair in RED_PAVILIONS:
        ax, bx, az, bz = red_rect(pair)
        m.mansard("slate", ax + 0.7, bx - 0.7, az + 0.7, bz - 0.7, RED_CORNICE + 0.3, 5.0, 2.6)
        m.box("trim_white", (ax + bx) / 2 - 0.2, (ax + bx) / 2 + 0.2, RED_CORNICE + 5.3, RED_CORNICE + 5.7, az + 5.0, bz - 5.0)
        y0, y1 = RED_CORNICE + 1.3, RED_CORNICE + 4.1
        for z in (az + 1.4, bz - 1.4):
            m.cbox("trim_white", (ax + bx) / 2, z, 2.0, 1.6, y0, y1)
            m.frustum("trim_white", (ax + bx) / 2, z, 1.2, 0.5, y1, y1 + 0.7, seg=8, rz0=0.8, rz1=0.4)
            s = 1 if z > (az + bz) / 2 else -1
            m.cbox("window", (ax + bx) / 2, z + s * 0.76, 1.1, 0.2, y0 + 0.4, y1 - 0.4)
        for x in (ax + 1.4, bx - 1.4):
            s = 1 if x > (ax + bx) / 2 else -1
            for z in (az + (bz - az) * 0.25, (az + bz) / 2, az + (bz - az) * 0.75):
                m.cbox("trim_white", x, z, 1.6, 1.6, y0, y1 - 0.6)
                m.cbox("window", x + s * 0.76, z, 0.2, 0.9, y0 + 0.3, y1 - 1.0)
    # The long wings' slate roofs.
    for pair in RED_WINGS:
        ax, bx, az, bz = red_rect(pair)
        m.gable_roof("slate", ax, bx, az + 0.9, bz - 0.9, RED_CORNICE + 0.3, 4.6, along="x")
        m.box("trim_white", ax + 0.2, bx - 0.2, RED_CORNICE + 4.7, RED_CORNICE + 5.05, (az + bz) / 2 - 0.2, (az + bz) / 2 + 0.2)
    # The south porch, one storey.
    ax, bx, az, bz = red_rect(RED_PORCH)
    m.box("falu_red", ax - 0.3, bx, 0.0, 5.4, az, bz)
    m.box("roof_red", ax - 0.3, bx + 0.3, 5.4, 6.0, az - 0.3, bz + 0.3)
    m.box("trim_white", bx - 0.1, bx + 0.06, 0.0, 4.4, (az + bz) / 2 - 1.5, (az + bz) / 2 + 1.5)
    m.box("door", bx - 0.1, bx + 0.12, 0.0, 4.1, (az + bz) / 2 - 1.2, (az + bz) / 2 + 1.2)
    for z in (az, bz):
        for k in (-1, 1):
            m.box("window", (ax + bx) / 2 + k * 1.9 - 0.6, (ax + bx) / 2 + k * 1.9 + 0.6, 1.6, 4.2, z - 0.06, z + 0.06)
    # The rotunda: a square red tower with a row of tall arched windows, the copper dome on a square plan, its four
    # white dormers and the white lantern.
    (cx, cz), = en_xz([RED_TOWER_MID], RED_HEADING)
    h = RED_TOWER_HALF
    y0 = RED_CORNICE
    m.box("falu_red", cx - h, cx + h, y0, RED_TOWER - 0.9, cz - h, cz + h)
    square = ccw([(cx - h, cz - h), (cx + h, cz - h), (cx + h, cz + h), (cx - h, cz + h)])
    band(m, "roof_red", square, 15.6, 16.0, out=0.3, thick=0.5)
    m.box("roof_red", cx - h - 0.8, cx + h + 0.8, RED_TOWER - 0.9, RED_TOWER, cz - h - 0.8, cz + h + 0.8)
    for w in walls(square):
        middles, pitch = bays(w, 3.0, 0.7)
        for t in middles:
            panel(m, "trim_white", w, t, 1.6, 13.0, 15.0)
            panel(m, "window", w, t, 1.1, 13.2, 14.8, proud=0.13)
            panel(m, "trim_white", w, t, 2.3, 16.3, 20.9, ROUND)
            panel(m, "window", w, t, 1.8, 16.5, 20.65, ROUND, proud=0.13)
        for k in range(len(middles) + 1):
            t = 0.7 + pitch * k
            wall_box(m, "roof_red", w, t - 0.26, t + 0.26, 16.0, RED_TOWER - 0.9, -0.1, 0.3)
    rise, top = 6.2, 1.9
    steps = 6
    profile = []
    for k in range(steps + 1):
        a = math.pi / 2 * k / steps
        profile.append((top + (h - 0.3 - top) * math.cos(a), RED_TOWER + rise * math.sin(a)))
    for (w0, ya), (w1, yb) in zip(profile, profile[1:]):
        m.taper("copper_green", 2 * w0, 2 * w1, ya, yb, cz - w0, cz + w0, cz - w1, cz + w1, cx=cx)
    for dx, dz in ((0, 1), (1, 0), (0, -1), (-1, 0)):
        x, z = cx + dx * (h - 1.1), cz + dz * (h - 1.1)
        wx, wz = (1.4, 3.2) if dx else (3.2, 1.4)
        m.cbox("trim_white", x, z, wx, wz, RED_TOWER, RED_TOWER + 2.6)
        m.frustum("trim_white", x, z, wx * 0.6, wx * 0.25, RED_TOWER + 2.6, RED_TOWER + 3.6, seg=8, rz0=wz * 0.6, rz1=wz * 0.25)
        for s in (-0.8, 0.0, 0.8):
            m.cbox("window", x + dx * 0.68 + (s if dz else 0.0), z + dz * 0.68 + (s if dx else 0.0),
                   0.16 if dx else 0.55, 0.16 if dz else 0.55, RED_TOWER + 0.5, RED_TOWER + 2.2)
    y = RED_TOWER + rise - 0.1
    m.frustum("trim_white", cx, cz, 1.9, 1.8, y, y + 0.5, seg=8)
    m.frustum("window", cx, cz, 0.9, 0.9, y + 0.5, y + 2.4, seg=8)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.cbox("trim_white", cx + 1.3 * math.cos(a), cz + 1.3 * math.sin(a), 0.32, 0.32, y + 0.5, y + 2.4)
    m.frustum("trim_white", cx, cz, 1.8, 1.8, y + 2.4, y + 2.75, seg=8)
    m.frustum("trim_white", cx, cz, 1.5, 1.05, y + 2.75, y + 3.5, seg=8)
    m.frustum("trim_white", cx, cz, 1.05, 0.15, y + 3.5, y + 4.1, seg=8)
    m.frustum("iron", cx, cz, 0.09, 0.05, y + 4.1, RED_TOP - 0.3, seg=5)
    # The dove of the weather vane, a simple shape.
    m.beam("trim_white", (cx - 0.45, RED_TOP - 0.35, cz), (cx + 0.45, RED_TOP - 0.25, cz), 0.2)
    m.beam("trim_white", (cx, RED_TOP - 0.25, cz - 0.5), (cx, RED_TOP - 0.25, cz + 0.5), 0.1)
    m.cbox("trim_white", cx, cz, 0.1, 0.1, RED_TOP - 0.3, RED_TOP)
    for x in (-52.0, -30.0, -6.0, 10.0, 34.0, 56.0):
        lamp_light(RED_ID, x, 3.5, 24.0 if abs(x) > 45 or abs(x - 2.0) < 20 else 12.0)


def red_build(m):
    red_real(m)
    finish(m, RED_ID)


RED_LAT2, RED_LON2 = origin_at(red_build, RED_ID, RED_LAT, RED_LON, RED_HEADING)


@landmark(
    RED_ID, "The Red House",
    "The seat of the Parliament of Trinidad and Tobago on Woodford Square in Port of Spain, rebuilt in 1907: rust red "
    "walls some 140 m long, arcaded galleries between slate-roofed pavilions, and a square rotunda under a copper dome.",
    "The Red House",
    dict(latitude=RED_LAT2, longitude=RED_LON2, heading_deg=RED_HEADING, osm="way/138155533"),
    storeys=2, jobs=300, basement_levels=0, depth_m=4.0)
def red_house_port_of_spain(m):
    red_build(m)


EXTRA[RED_ID] = attraction([
    # The capacity and the stay are estimates; OSM gives no hours.
    "capacity = 500",
    "stay = 45",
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
