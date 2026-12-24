#!/usr/bin/env python3
"""Generates the base game's landmarks of South America beyond Brazil.

    python3 Tools/assets/landmarks_south_america.py [--list]

core.landmarks-south-america: unique landmarks that stand for real structures in the countries of South America with fewer than
three entries in docs/LANDMARKS_WORLD.md (Brazil has its own pack, core.landmarks-br), each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]). See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS_WORLD.md (entries 143, 145, 149, 151 and 152). Built as landmarks_north_europe.py is (its helpers are copied
here, not imported); the models are original and stylised, true to the scale of the figures below, never traced from drawings
or photographs.

Sources: OpenStreetMap (the OSM API, read on 8 December 2026; entries 145, 151 and 152 on 23 December) for positions, headings and outlines, Wikidata (its SPARQL
endpoint, the same day) for heights. Everything marked "estimated" or "stylised" is in neither. Names: the English name is the
asset's name ("Obelisk of Buenos Aires", "Las Lajas Sanctuary"), the local one its real name.

- Obelisco de Buenos Aires (Alberto Prebisch, 1936; rights: Prebisch died in 1970). Wikidata (Q831389) and OSM (way 1332861812,
  obelisk:height 67.5): 67.5 m high, 170 t. The OSM outline is a square 6.9 by 7.3 m (taken as 7.0 m a side), its sides on the
  meridian and the parallel (bearing 359.6 degrees): heading 0, its middle the origin. Square and symmetric, no mirror.
  Estimated: the side at the foot of the pyramidion (3.5 m), the pyramidion's height (4.5 m), the door and the four windows near
  the top. RIGHTS: Prebisch's monument; the model is a plain white tapering square shaft with a pyramid on top from the
  published height and the OSM outline, not a replica; the owner must do the rights check before release.
- Santuario de Las Lajas, Ipiales (Potosí), Colombia (Lucindo Espinosa, built 1916-1949). OSM: the church (way 531600820,
  "Santuario de Las Lajas", official_name "Parroquia de Nuestra Señora de las Lajas") stands on an arch bridge over the
  Guáitara (way 672326348, man_made=bridge, bridge:structure=arch), which carries the square in front of it. The church's
  outline is 34.6 m long on an axis bearing 40.3 degrees, its main entrance (node 9842768580) on the south-west side, so its front
  faces bearing 220.3: the heading. The nave is about 16.5 m wide on the south-east side of the outline, chapels on its
  north-west side widen it to 32.2 m at the back; the bridge runs 37 m south-west of the front and is 15.3 m wide. The origin
  is the middle of the model's box (drawn from the outline's south corner, OSM node at 0.8053833, -77.5860737). Wikidata
  (Q2227269) gives no size and OSM no height. Estimated: every height (the square and the church floor 45 m above the river, the
  nave's walls 18 m and its ridge 24 m above the floor, the tower 55 m to the top of its spire, 100 m above the river, the two
  front turrets 34 m), the arches (two, stylised) and the masonry under the church's back against the cliff, the river's level under them. Heights are above the river at the origin, as
  the Pont du Gard's are. Drawn in real axes and mirrored (the chapels make it asymmetric).
- Teatro Colón, Buenos Aires (Wikidata Q827401, opened 25 May 1908, no height; OSM way 23633911, height 18.5 m, open Monday to
  Saturday 09:00-20:00, Sunday 09:00-17:00). The outline is 57.2 m wide (47.4 m over its last 30 m) and 115 m long on an axis bearing
  87.2 degrees; the narrow end with the porch (15 m wide, 7.5 m deep) is on the Calle Libertad to the west: heading 267.2. The high
  part over the hall and the stage (way 265165230) is 40.8 by 65.9 m, 37 m high with a gabled roof of 9 m; it is drawn on the axis,
  3.4 m from where OSM has it, taken as the tilt of the aerial picture. Stylised: the storeys, bays, columns, the pavilion in the
  middle of the front and its attic (23.4 m), the porch, the skylight.
- Basílica del Voto Nacional, Quito (Wikidata Q4868435: 83 m high, 1988; OSM way 107938444 and its parts, ways 673325410 to
  673325419 and 673473133). OSM: the church is 36 m wide and 133 m long with the chapel behind it, on an axis bearing 38 degrees, its two
  front towers (13 m a side) at the south-west end: heading 218. Heights: Wikidata's 83 m is used for the front towers. OSM has them
  115 m (spires 34 m) and the crossing tower 74 m (spire 34 m), as much of the Spanish-language press does; the model keeps OSM's
  proportions at Wikidata's scale, so the crossing tower is 53.4 m and the towers' shafts 58.5 m. The nave's and transept's 30 m are
  OSM's. Estimated: the walls (23 m) under those roofs, the aisles (13 m), the chapel (15.6 m), the platform (1.8 m). Stylised: windows,
  clocks, buttresses, pinnacles.
- Catedral de Lima (Wikidata Q2446793, no height; OSM relation 8531715 and its parts). The front between the towers is on the
  north-west side, on the Plaza Mayor: heading 303.5. OSM: the towers (relations 8531716 and 8531717) 13 m a side, their middles
  47.7 m apart; the church 42 m wide and 99 m deep, 15 m high (relation 8531714); the south range 10 m (8531718), the north wing
  (8531740) and the Sagrario (8531762) 14 m; the 25 domes' places and diameters. The towers are 45 m high: Rossi, Grande
  and others, "Seismic Assessment of the Lima Cathedral Bell Towers via Kinematic and Nonlinear Static Pushover Analyses" (International
  Journal of Architectural Heritage 14, 2020) and its companion paper, as a web search quotes their abstracts. OSM's 25 and 27 m
  for the twin towers are not used: they disagree with each other and with the study. Estimated: the front's 20.6 m middle, the
  steps, the domes' rise. Stylised: the doorpieces, windows, belfries and spires; the patios inside the plan are roofed over.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "Tools/assets/landmarks_south_america.py"

PACK_ID = "core.landmarks-south-america"
PACK = dict(
    name="Landmarks of South America",
    description="Unique landmarks of South America beyond Brazil at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South America beyond Brazil, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes


def landmark(id, name, description, real_name, location, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=None))
        return fn
    return wrap


def attraction(capacity, open_h, close_h, ticket, stay, outdoor, kind="landmark"):
    """The [attraction] table; hours or a ticket of None are left out (not known)."""
    hours = [] if open_h is None else [f"open = {open_h}", f"close = {close_h}", 'days = "daily"']
    return "\n".join([
        "[attraction]",
        f'kind = "{kind}"',
        'points = "auto"',
        f"capacity = {capacity}",
    ] + hours + ([] if ticket is None else [f"ticket = {ticket}"]) + [
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# Obelisco de Buenos Aires (rights: stylised from published overall dimensions only)
# =============================================================================

OBELISCO_ID = "obelisco-de-buenos-aires"
OB_H = 67.5                    # Wikidata and OSM
OB_SIDE = 7.0                  # the OSM outline, 6.9 by 7.3 m
OB_TOP_SIDE = 3.5              # estimated
OB_PYRAMID = 4.5               # estimated
OB_LAT, OB_LON = -34.6037093, -58.3816296


@landmark(
    OBELISCO_ID, "Obelisk of Buenos Aires",
    "The white obelisk on the Plaza de la República, where the Avenida 9 de Julio meets Corrientes, raised in 1936 for the "
    "fourth centenary of the city's first founding: 67.5 m high on a square base 7 m a side, with a door at its foot and four "
    "small windows near the top. The model is a stylised mass from the published overall dimensions, not a replica.",
    "Obelisk of Buenos Aires",
    dict(latitude=OB_LAT, longitude=OB_LON, heading_deg=0.0, osm="way/1332861812"),
    storeys=1, jobs=2, basement_levels=0, depth_m=4.0)
def obelisco(m):
    """Square and symmetric (+Z the front, north; no mirror). The height is Wikidata's and OSM's, the base the OSM outline's;
    the taper, the pyramidion and the openings are estimates."""
    shaft = OB_H - OB_PYRAMID
    m.cbox("concrete_light", 0.0, 0.0, OB_SIDE + 0.6, OB_SIDE + 0.6, 0.0, 0.4)
    a, b = OB_SIDE / 2, OB_TOP_SIDE / 2
    p = [(-a, 0.4, -a), (a, 0.4, -a), (a, 0.4, a), (-a, 0.4, a), (-b, shaft, -b), (b, shaft, -b), (b, shaft, b), (-b, shaft, b)]
    m.solid("paint_white", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.solid("paint_white", [(-b, shaft, -b), (b, shaft, -b), (b, shaft, b), (-b, shaft, b), (0.0, OB_H, 0.0)],
            [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])
    # the door on the front, and a small window on each face near the top
    m.box("door", -0.9, 0.9, 0.4, 3.4, a - 0.02, a + 0.05)
    yw = shaft - 3.0
    w = b + (a - b) * (3.0 / (shaft - 0.4))
    for s in (-1, 1):
        m.box("window", -0.5, 0.5, yw - 0.6, yw + 0.6, s * w - 0.08, s * w + 0.08)
        m.box("window", s * w - 0.08, s * w + 0.08, yw - 0.6, yw + 0.6, -0.5, 0.5)


# =============================================================================
# Santuario de Las Lajas, Ipiales
# =============================================================================

LAJAS_ID = "santuario-de-las-lajas"
LJ_HEADING = 220.3                   # the front, the south-west side of the OSM outline
LJ_CORNER = (0.8053833, -77.5860737) # the outline's south corner: the front's south-east end
LJ_FLOOR = 45.0                      # estimated: the square and the church floor above the river
LJ_LEN, LJ_NAVE_W, LJ_BACK_W = 34.6, 16.5, 32.2     # the OSM outline
LJ_BRIDGE = 37.0                     # the bridge's run south-west of the front (OSM), 15.3 m wide
LJ_TOWER_TOP = 100.0                 # estimated


def lajas_real(m):
    """Drawn in real axes from the outline's south corner: z along the axis towards the front (south-west, so the nave runs
    from z = 0 back to z = -34.6), x to the right of the front, i.e. to the north-west across the nave (0 to 16.5)."""
    f = LJ_FLOOR
    # The bridge: the square's deck from the far bank to the church, on two arches and three piers rising from the river.
    x0, x1 = -2.0, 15.3
    zs = (LJ_BRIDGE, 12.0, -14.0)
    for z in zs:
        m.box("render_grey", x0, x1, 0.0, f - 4.0, z - 3.0, z + 3.0)
    for za, zb in zip(zs, zs[1:]):
        # each arch: its crown 6 m under the deck, a half circle to the piers; the spandrel from the curve up to the deck
        n = 8
        span = za - zb
        rise = span / 2
        spring = f - 6.0 - rise
        for k in range(n):
            t0, t1 = k / n, (k + 1) / n
            ya = spring + rise * math.sin(math.pi * t0)
            yb = spring + rise * math.sin(math.pi * t1)
            deckbox(m, "render_grey", x0, x1, za - span * t0, ya, f - 1.0, za - span * t1, yb, f - 1.0)
    # Behind the last pier the church stands on masonry against the cliff, down to the river (stylised).
    m.box("concrete_dark", x0, LJ_BACK_W, 0.0, f - 1.0, -LJ_LEN, -14.0)
    deckbox(m, "paving", x0, x1, LJ_BRIDGE + 3.0, f - 1.0, f, -LJ_LEN, f - 1.0, f)
    for x in (x0, x1):                                   # the parapets of the square
        m.box("render_grey", x - 0.3, x + 0.3, f, f + 1.1, 0.5, LJ_BRIDGE + 3.0)
    # The nave, its walls and its pitched roof.
    wall = f + 18.0
    m.box("render_grey", 0.0, LJ_NAVE_W, f, wall, -LJ_LEN, -6.0)
    m.solid("slate", [(0.0, wall, -LJ_LEN), (LJ_NAVE_W, wall, -LJ_LEN), (LJ_NAVE_W, wall, -6.0), (0.0, wall, -6.0),
                      (LJ_NAVE_W / 2, f + 24.0, -LJ_LEN), (LJ_NAVE_W / 2, f + 24.0, -6.0)],
            [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
    for k in range(6):                                   # the buttresses and pinnacles of the south-east side
        z = -9.0 - 4.6 * k
        m.box("concrete_light", -1.2, 0.0, f, wall + 1.0, z - 0.5, z + 0.5)
        m.frustum("concrete_light", -0.6, z, 0.6, 0.0, wall + 1.0, wall + 4.0, seg=4)
        m.box("window", -0.05, 0.02, f + 6.0, f + 15.0, z - 2.8, z - 1.6)
    # The chapels on the north-west side, lower, widening the church to 32.2 m at the back (the OSM outline).
    m.box("render_grey", LJ_NAVE_W, 22.6, f, f + 12.0, -LJ_LEN, -12.4)
    m.box("render_grey", 22.6, LJ_BACK_W, f, f + 12.0, -LJ_LEN, -26.9)
    m.box("slate", LJ_NAVE_W, 22.6, f + 12.0, f + 12.6, -LJ_LEN, -12.4)
    m.box("slate", 22.6, LJ_BACK_W, f + 12.0, f + 12.6, -LJ_LEN, -26.9)
    # The front: a gabled facade, the central tower with its spire, two turrets at the corners.
    m.box("concrete_light", 0.0, LJ_NAVE_W, f, wall + 2.0, -6.0, 0.0)
    m.box("door", LJ_NAVE_W / 2 - 1.6, LJ_NAVE_W / 2 + 1.6, f, f + 6.0, 0.0, 0.08)
    m.box("window", LJ_NAVE_W / 2 - 2.2, LJ_NAVE_W / 2 + 2.2, f + 7.5, f + 11.9, 0.0, 0.08)            # the rose window
    cx, cz = LJ_NAVE_W / 2, -3.2
    m.cbox("concrete_light", cx, cz, 7.0, 6.4, wall + 2.0, f + 38.0)
    m.cbox("window", cx, cz, 7.1, 6.5, f + 30.0, f + 35.0)
    m.cbox("concrete_light", cx, cz, 7.6, 7.0, f + 38.0, f + 39.0)
    m.frustum("slate", cx, cz, 3.6, 0.15, f + 39.0, LJ_TOWER_TOP - 2.0, seg=8)
    m.box("steel", cx - 0.1, cx + 0.1, LJ_TOWER_TOP - 2.0, LJ_TOWER_TOP, cz - 0.1, cz + 0.1)
    m.box("steel", cx - 0.6, cx + 0.6, LJ_TOWER_TOP - 1.2, LJ_TOWER_TOP - 1.0, cz - 0.1, cz + 0.1)
    for x in (1.4, LJ_NAVE_W - 1.4):
        m.cbox("concrete_light", x, -1.6, 2.8, 2.8, f, f + 28.0)
        m.frustum("slate", x, -1.6, 1.6, 0.1, f + 28.0, f + 34.0, seg=6)


def lajas_build(m):
    lajas_real(m)
    finish(m, LAJAS_ID)


LJ_LAT, LJ_LON = origin_at(lajas_build, LAJAS_ID, LJ_CORNER[0], LJ_CORNER[1], LJ_HEADING)


@landmark(
    LAJAS_ID, "Las Lajas Sanctuary",
    "The Gothic Revival basilica of Our Lady of Las Lajas near Ipiales, built from 1916 to 1949 on a stone arch bridge across "
    "the gorge of the Guáitara, where the image of the Virgin is held to have appeared on the rock in 1754: a grey and white "
    "stone church with a tall central tower and pinnacled walls, its back against the cliff, and a square on the bridge before "
    "its front. A place of pilgrimage and a national monument of Colombia.",
    "Las Lajas Sanctuary",
    dict(latitude=LJ_LAT, longitude=LJ_LON, heading_deg=LJ_HEADING, osm="way/531600820"),
    storeys=1, jobs=25, basement_levels=0, depth_m=4.0)
def las_lajas(m):
    lajas_build(m)


EXTRA[LAJAS_ID] = attraction(2500, 6, 18, 0, 60, True)       # hours, capacity and stay estimated; entry to the church is free (estimate)


# ---- walls and openings --------------------------------------------------------------------------------------------

def plate(m, mat, side, at, pts, proud=0.12, back=0.02):
    """A convex outline of (u, y) points standing on a wall that faces `side` ('+z', '-z', '+x' or '-x') in the plane `at`;
    u runs along x on the z walls and along z on the x walls."""
    s = 1.0 if side[0] == "+" else -1.0
    a, b = at - s * back, at + s * proud
    if side[1] == "z":
        p = [(u, y, a) for u, y in pts] + [(u, y, b) for u, y in pts]
    else:
        p = [(a, y, u) for u, y in pts] + [(b, y, u) for u, y in pts]
    n = len(pts)
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def slab(m, mat, side, at, u0, u1, y0, y1, proud=0.12):
    """A rectangle on a wall (see plate)."""
    plate(m, mat, side, at, [(u0, y0), (u1, y0), (u1, y1), (u0, y1)], proud)


def arch(c, w, y0, y1, pointed=False, n=6):
    """The outline of an arched opening w wide about c, its sill at y0 and its crown at y1: a round or a pointed head."""
    if pointed:
        ys = y1 - w * math.sqrt(3) / 2
        right = [(c - w / 2 + w * math.cos(math.pi / 3 * k / 3), ys + w * math.sin(math.pi / 3 * k / 3)) for k in range(4)]
        head = right + [(2 * c - x, y) for x, y in reversed(right[:-1])]
    else:
        ys = y1 - w / 2
        head = [(c + w / 2 * math.cos(math.pi * k / n), ys + w / 2 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    return [(c - w / 2, y0), (c + w / 2, y0)] + head


def opening(m, side, at, c, w, y0, y1, pointed=False, mat="window", trim=None, edge=0.35):
    """An arched window or door, on a wider surround of `trim`."""
    if trim:
        plate(m, trim, side, at, arch(c, w + 2 * edge, y0 - 0.02, y1 + edge, pointed), 0.12)
    plate(m, mat, side, at, arch(c, w, y0, y1, pointed), 0.2 if trim else 0.12)


def middles(u0, u1, n):
    """The middles of n equal bays between u0 and u1."""
    return [u0 + (u1 - u0) * (k + 0.5) / n for k in range(n)]


def square_spire(m, mat, x, z, half0, half1, y0, y1):
    """A pyramid or a tapering square stage with its sides on the axes."""
    m.frustum(mat, x, z, half0 * math.sqrt(2), half1 * math.sqrt(2), y0, y1, seg=4)


def round_pts(c, y, r, n=12):
    """A circle on a wall: a rose window, a clock's face."""
    return [(c + r * math.cos(2 * math.pi * k / n), y + r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def prism(m, mat, pts, y0, y1):
    """A convex plan of (x, z) corners from y0 to y1."""
    n = len(pts)
    m.solid(mat, [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts],
            [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# =============================================================================
# Teatro Colón, Buenos Aires (1908)
# =============================================================================

TC_ID = "teatro-colon"
TC_LAT, TC_LON, TC_HEADING = -34.6010833, -58.3830833, 267.2   # a point on the outline's axis; the front to the Calle Libertad (OSM)
TC_FRONT, TC_PORCH, TC_BACK = 59.3, 66.8, -47.9                # the OSM outline along the axis
TC_FRONT_HALF, TC_HALF, TC_PORCH_HALF = 23.7, 28.6, 7.5        # and across it
TC_JOIN = 29.1                                                 # where the outline widens (OSM)
TC_BODY = 18.5                                                 # OSM
TC_HIGH = (20.4, -41.8, 24.1, 28.0, 37.0)                      # OSM: the high part's half width, back, front, eaves and ridge


def tc_front_bays(m, side, at, cs, w):
    """The two storeys of a street wall: rusticated arches below, tall pedimented windows above with pilasters between."""
    foot = at + (0.15 if side[0] == "+" else -0.15)                # the face of the rusticated foot
    for c in cs:
        opening(m, side, foot, c, w * 0.5, 0.6, 5.2, mat="door", trim="concrete_light")
        slab(m, "concrete_light", side, at, c - w * 0.29, c + w * 0.29, 7.6, 13.2, 0.1)
        slab(m, "window", side, at, c - w * 0.21, c + w * 0.21, 8.0, 12.4, 0.18)
        plate(m, "concrete_light", side, at, [(c - w * 0.34, 13.2), (c + w * 0.34, 13.2), (c, 14.3)], 0.4)
        slab(m, "window", side, at, c - w * 0.16, c + w * 0.16, 16.4, 17.5, 0.12)
    for c in [cs[0] - w / 2] + [c + w / 2 for c in cs]:
        slab(m, "concrete_light", side, at, c - 0.45, c + 0.45, 6.8, 14.8, 0.3)


def tc_real(m):
    fh, h, jo = TC_FRONT_HALF, TC_HALF, TC_JOIN
    blocks = ((fh, jo, TC_FRONT), (h, TC_BACK, jo))
    for half, z0, z1 in blocks:
        m.box("render_cream", -half, half, -0.8, TC_BODY - 0.6, z0, z1)
        m.box("render_ochre", -half - 0.15, half + 0.15, -0.8, 6.2, z0 - (0.15 if z0 < 0 else 0.0), z1 + 0.15)   # the rusticated foot
        for y0, y1, out in ((6.2, 6.8, 0.4), (14.8, 15.8, 0.7), (TC_BODY - 0.6, TC_BODY, 0.45)):
            m.box("concrete_light", -half - out, half + out, y0, y1, z0 - (out if z0 < 0 else 0.0), z1 + out)
        for k in range(1, 6):                                      # the courses of the rustication
            m.box("concrete_light", -half - 0.2, half + 0.2, k, k + 0.08, z0 - (0.2 if z0 < 0 else 0.0), z1 + 0.2)
    for s in (-1, 1):
        side = "+x" if s > 0 else "-x"
        tc_front_bays(m, side, s * fh, middles(jo + 1.5, TC_FRONT - 1.5, 6), (TC_FRONT - jo - 3.0) / 6)
        tc_front_bays(m, side, s * h, middles(TC_BACK + 1.5, jo - 1.5, 15), (jo - TC_BACK - 3.0) / 15)
        tc_front_bays(m, "+z", TC_FRONT, middles(min(s * 11.4, s * (fh - 0.6)), max(s * 11.4, s * (fh - 0.6)), 3), (fh - 12.0) / 3)
    tc_front_bays(m, "-z", TC_BACK, middles(-h + 1.5, h - 1.5, 11), (2 * h - 3.0) / 11)
    # The middle of the front: a pavilion with columns, three great arches and an attic over it.
    f, p = TC_FRONT, 1.4
    m.box("render_ochre", -11.0, 11.0, -0.8, 6.2, f - 0.5, f + p)
    m.box("render_cream", -10.8, 10.8, 6.2, 21.0, f - 6.0, f + p - 0.6)
    m.box("concrete_light", -11.4, 11.4, 6.2, 6.8, f - 0.5, f + p + 0.3)
    m.box("concrete_light", -11.5, 11.5, 14.8, 15.8, f - 0.5, f + p + 0.4)
    m.box("concrete_light", -11.3, 11.3, 20.2, 21.0, f - 6.4, f + p)
    for c in (-6.4, 0.0, 6.4):
        opening(m, "+z", f + p - 0.6, c, 3.6, 7.2, 14.0, trim="concrete_light")
        slab(m, "window", "+z", f + p - 0.6, c - 1.6, c + 1.6, 16.6, 19.4)
    for c in (-10.0, -8.9, -3.75, -2.65, 2.65, 3.75, 8.9, 10.0):
        m.frustum("concrete_light", c, f + p - 0.25, 0.42, 0.36, 7.2, 14.4, seg=8)
        m.cbox("concrete_light", c, f + p - 0.2, 1.0, 1.0, 6.8, 7.2)
        m.cbox("concrete_light", c, f + p - 0.2, 1.0, 1.0, 14.4, 14.8)
        slab(m, "concrete_light", "+z", f + p - 0.6, c - 0.35, c + 0.35, 15.8, 20.2, 0.25)
    plate(m, "render_cream", "+z", f + p - 1.6, [(-7.0, 21.0), (7.0, 21.0), (0.0, 23.4)], 0.8)
    for c in (-9.4, 9.4):                                          # the figures at the attic's ends, plain
        m.cbox("concrete_light", c, f + p - 1.4, 1.4, 1.4, 21.0, 22.0)
        m.frustum("concrete_light", c, f + p - 1.4, 0.55, 0.2, 22.0, 24.2, seg=6)
    # The carriage porch over the entrance.
    q, z1 = TC_PORCH_HALF, TC_PORCH
    for x in (-q + 0.8, -2.6, 2.6, q - 0.8):
        for z in (f + p + 1.6, z1 - 0.8):
            m.cbox("concrete_light", x, z, 1.1, 1.1, -0.8, 4.8)
    m.box("concrete_light", -q, q, 4.8, 5.8, f + p, z1)
    m.box("concrete_light", -q, q, 5.8, 6.7, z1 - 0.3, z1)
    for s in (-1, 1):
        x0, x1 = sorted((s * (q - 0.3), s * q))
        m.box("concrete_light", x0, x1, 5.8, 6.7, f + p, z1 - 0.3)
    m.box("paving", -q, q, -0.8, 0.25, f + p, z1)
    for c in (-4.7, 0.0, 4.7):
        opening(m, "+z", f + p, c, 2.6, 0.25, 4.6, mat="door")
    # The balustrade round the flat roof.
    for half, z0, z1 in blocks:
        for s in (-1, 1):
            x0, x1 = sorted((s * (half - 0.3), s * half))
            m.box("concrete_light", x0, x1, TC_BODY, TC_BODY + 1.0, z0, z1)
    m.box("concrete_light", -fh, -10.8, TC_BODY, TC_BODY + 1.0, f - 0.3, f)
    m.box("concrete_light", 10.8, fh, TC_BODY, TC_BODY + 1.0, f - 0.3, f)
    m.box("concrete_light", -h, h, TC_BODY, TC_BODY + 1.0, TC_BACK, TC_BACK + 0.3)
    for s in (-1, 1):
        x0, x1 = sorted((s * fh, s * h))
        m.box("concrete_light", x0, x1, TC_BODY, TC_BODY + 1.0, jo - 0.3, jo)
    m.box("glass", -7.0, 7.0, TC_BODY, TC_BODY + 0.8, 31.0, 48.0)      # the skylight over the great staircase's hall
    m.gable_roof("glass", -7.0, 7.0, 31.0, 48.0, TC_BODY + 0.8, 2.0, along="z", hip=3.0)
    # The high part over the hall and the stage: arched windows, a cornice, a gabled roof with a pediment to the street.
    hw, z0, z1, eaves, ridge = TC_HIGH
    m.box("render_cream", -hw, hw, TC_BODY - 0.6, eaves, z0, z1)
    for side, at, cs in (("+z", z1, middles(-hw + 2, hw - 2, 7)), ("-z", z0, middles(-hw + 2, hw - 2, 7)),
                         ("+x", hw, middles(z0 + 2, z1 - 2, 12)), ("-x", -hw, middles(z0 + 2, z1 - 2, 12))):
        w = cs[1] - cs[0]
        for c in cs:
            opening(m, side, at, c, 2.2, 20.6, 25.4, trim="concrete_light")
        for c in [cs[0] - w / 2] + [c + w / 2 for c in cs]:
            slab(m, "concrete_light", side, at, c - 0.4, c + 0.4, TC_BODY, eaves - 1.0, 0.3)
    m.box("concrete_light", -hw - 0.7, hw + 0.7, eaves - 1.0, eaves, z0 - 0.7, z1 + 0.7)
    m.gable_roof("zinc", -hw - 0.7, hw + 0.7, z0 - 0.1, z1 + 0.1, eaves, ridge - eaves, along="z")
    slope = (ridge - eaves) / (hw + 0.7)
    for s, at in (("+z", z1 + 0.1), ("-z", z0 - 0.1)):
        plate(m, "render_cream", s, at, [(-hw + 1.6, eaves), (hw - 1.6, eaves), (0.0, eaves + slope * (hw - 1.6))], 0.2)
        for e in (-1, 1):                                          # the pediment's raking cornice
            a, b = (e * (hw + 0.7), eaves), (0.0, ridge)
            plate(m, "concrete_light", s, at, [a, b, (0.0, ridge - 1.0), (e * (hw - 1.6), eaves)], 0.6)
        plate(m, "window", s, at, round_pts(0.0, eaves + 3.2, 1.5), 0.3)


def tc_build(m):
    tc_real(m)
    finish(m, TC_ID)


TC_LAT2, TC_LON2 = origin_at(tc_build, TC_ID, TC_LAT, TC_LON, TC_HEADING)


@landmark(
    TC_ID, "Colón Theatre",
    "The opera house of Buenos Aires, opened in 1908 after some twenty years of building and counted among the "
    "best halls in the world for its sound: an Italianate block 115 m long between the Calle Libertad, where its porch and its "
    "columned front stand, and the Avenida 9 de Julio, with the gabled roof of the hall and the stage 37 m high over it.",
    "Colon Theatre",
    dict(latitude=TC_LAT2, longitude=TC_LON2, heading_deg=TC_HEADING, osm="way/23633911"),
    storeys=4, jobs=500, basement_levels=2, depth_m=8.0)
def teatro_colon(m):
    tc_build(m)


# OSM: Monday to Saturday 09:00-20:00, Sunday 09:00-17:00 (the longer days taken). Capacity and stay are estimates.
EXTRA[TC_ID] = attraction(3000, 9, 20, None, 90, False)


# =============================================================================
# Basílica del Voto Nacional, Quito (1988)
# =============================================================================

VN_ID = "basilica-del-voto-nacional"
VN_LAT, VN_LON, VN_HEADING = -0.2149297, -78.5074789, 218.0    # a point on the outline's axis; the towers' side (OSM)
VN_TOP = 83.0                                                  # Wikidata: the front towers
VN_SCALE = VN_TOP / 115.0                                      # OSM has the towers 115 m and the crossing 74 m: its proportions kept
VN_SHAFT = 81.0 * VN_SCALE                                     # the front towers below their spires: 58.5 m
VN_CROSSING = 74.0 * VN_SCALE                                  # 53.4 m
VN_RIDGE, VN_WALL, VN_AISLE = 30.0, 23.0, 13.0                 # OSM: the nave's and transept's 30 m; the walls' and aisles' estimates
VN_NAVE, VN_HALF = 5.35, 18.1                                  # OSM: half the nave's and the whole church's width
VN_TOWER_X, VN_TOWER_Z, VN_TOWER_H = 11.85, 25.1, 6.4          # OSM: the towers' middles and half their side
VN_CROSS_Z = -28.4                                             # OSM: the transept's middle, 14 m wide
VN_BASE = 1.8                                                  # estimate: the platform


def pinnacle(m, mat, x, z, half, y0, y1, y2):
    """A square shaft from y0 to y1 under a small pyramid to y2."""
    m.cbox(mat, x, z, 2 * half, 2 * half, y0, y1)
    square_spire(m, mat, x, z, half * 1.25, 0.05, y1, y2)


def chapel_window(m, at, along, w):
    """A pointed window at the point `at` of a wall that runs along the unit vector `along`, the church on its left."""
    ux, uz = along
    for mat, ww, y0, y1, e in (("concrete_light", w + 0.7, 4.3, 11.6, 0.12), ("window", w, 4.4, 11.2, 0.2)):
        pts = arch(0.0, ww, y0, y1, True)
        n = len(pts)
        p = [(at[0] + ux * u - uz * t, y, at[1] + uz * u + ux * t) for t in (-e, e) for u, y in pts]
        m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def vn_tower(m, s):
    x, z, h = s * VN_TOWER_X, VN_TOWER_Z, VN_TOWER_H
    m.cbox("render_grey", x, z, 2 * h - 0.6, 2 * h - 0.6, 0.0, 44.0)
    m.cbox("render_grey", x, z, 2 * h - 1.6, 2 * h - 1.6, 44.0, VN_SHAFT)
    for y, out in ((14.6, 0.2), (29.6, 0.2), (43.4, 0.2), (VN_SHAFT - 1.0, 0.0)):
        m.cbox("concrete_light", x, z, 2 * h + 2 * out, 2 * h + 2 * out, y, y + 0.9)
    for sx in (-1, 1):                                             # the corner buttresses, stepping in, each under a pinnacle
        for sz in (-1, 1):
            cx, cz = x + sx * (h - 0.7), z + sz * (h - 0.7)
            m.cbox("concrete", cx, cz, 2.0, 2.0, 0.0, 29.6)
            m.cbox("concrete", cx, cz, 1.7, 1.7, 29.6, 45.0)
            pinnacle(m, "concrete", x + sx * (h - 1.0), z + sz * (h - 1.0), 0.65, 45.0, VN_SHAFT + 1.0, VN_SHAFT + 7.0)
    for side, at, c in (("+z", z + h - 0.3, x), ("-z", z - h + 0.3, x), ("+x", x + h - 0.3, z), ("-x", x - h + 0.3, z)):
        inner = (side == "+x" and s < 0) or (side == "-x" and s > 0)
        if side == "+z":
            opening(m, side, at, c, 4.0, VN_BASE, 10.0, True, "door", "concrete_light", 0.7)
            plate(m, "concrete_light", side, at, [(c - 3.6, 9.4), (c, 14.2), (c + 3.6, 9.4), (c, 11.4)][:3], 0.1)
        if not inner:
            for d in (-1.7, 1.7):
                opening(m, side, at, c + d, 2.0, 17.0, 27.6, True, trim="concrete_light")
        for d in (-1.8, 1.8):
            opening(m, side, at, c + d, 1.7, 36.6, 42.4, True, trim="concrete_light", edge=0.3)
        plate(m, "concrete_light", side, at, round_pts(c, 33.4, 2.0), 0.2)
        plate(m, "sign_white", side, at, round_pts(c, 33.4, 1.6), 0.3)
        slab(m, "sign_black", side, at, c - 0.1, c + 0.1, 33.4, 34.8, 0.36)
        slab(m, "sign_black", side, at, c, c + 0.9, 33.3, 33.5, 0.36)
        at2 = at - (0.5 if side[0] == "+" else -0.5)
        for d in (-1.75, 1.75):                                    # the belfry's tall openings
            opening(m, side, at2, c + d, 2.2, 46.0, 56.2, True, trim="concrete_light", edge=0.35)
        plate(m, "concrete_light", side, at2, [(c - 3.4, VN_SHAFT - 0.1), (c + 3.4, VN_SHAFT - 0.1), (c, VN_SHAFT + 5.0)], 0.3, 0.6)
    m.frustum("render_grey", x, z, 5.4, 0.25, VN_SHAFT - 0.1, VN_TOP - 2.6, seg=8)
    for f in (0.3, 0.55, 0.78):                                    # the spire's bands
        r = 5.4 + (0.25 - 5.4) * f
        y = VN_SHAFT + (VN_TOP - 2.6 - VN_SHAFT) * f
        m.frustum("concrete_light", x, z, r + 0.25, r + 0.1, y, y + 0.5, seg=8)
    m.cbox("iron", x, z, 0.2, 0.2, VN_TOP - 2.8, VN_TOP)
    m.box("iron", x - 0.8, x + 0.8, VN_TOP - 1.0, VN_TOP - 0.8, z - 0.1, z + 0.1)


def vn_real(m):
    n, w, a = VN_NAVE, VN_HALF, VN_AISLE
    tz0, tz1 = VN_CROSS_Z - 7.0, VN_CROSS_Z + 7.0
    front = VN_TOWER_Z + VN_TOWER_H
    m.box("concrete", -w - 0.3, w + 0.3, -1.0, VN_BASE, -56.0, front + 0.4)
    for k in range(5):                                             # the steps up to the three doors
        m.box("paving", -w, w, -1.0, VN_BASE * (5 - k) / 5 - 0.02, front + 0.4 + 0.8 * k - 0.05, front + 0.4 + 0.8 * (k + 1))
    # The nave, its aisles, the buttresses that fly over them.
    m.box("render_grey", -n, n, 0.0, VN_WALL, tz1 - 1.0, 19.0)
    m.gable_roof("slate", -n - 0.5, n + 0.5, tz1 - 7.0, 19.0, VN_WALL, VN_RIDGE - VN_WALL, along="z")
    for s in (-1, 1):
        side = "+x" if s > 0 else "-x"
        x0, x1 = sorted((s * n, s * (w - 0.6)))
        m.box("render_grey", x0, x1, 0.0, a, tz1 - 0.5, 19.0)
        x0, x1 = sorted((s * n, s * (w - 0.3)))
        m.box("concrete_light", x0, x1, a, a + 0.8, tz1, 19.0)
        bays = middles(tz1 + 0.5, 18.4, 7)
        step = bays[1] - bays[0]
        for zc in bays:
            opening(m, side, s * (w - 0.6), zc, 2.6, 4.4, 11.2, True, trim="concrete_light")
            opening(m, side, s * n, zc, 2.4, 15.2, 21.8, True, trim="concrete_light", edge=0.3)
        for k in range(8):
            zc = bays[0] - step / 2 + step * k
            if k in (0, 7):
                continue
            x0, x1 = sorted((s * (w - 1.4), s * (w + 0.4)))
            m.box("concrete", x0, x1, 0.0, a + 3.0, zc - 0.5, zc + 0.5)
            square_spire(m, "concrete", s * (w - 0.5), zc, 0.8, 0.05, a + 3.0, a + 7.0)
            m.beam("concrete", (s * (w - 1.0), a + 2.4, zc), (s * (n - 0.1), VN_WALL - 2.0, zc), 0.8)
            m.beam("concrete", (s * (w - 1.0), a + 0.6, zc), (s * (n - 0.1), VN_WALL - 4.6, zc), 0.5)
    # The transept across the church, its gables with rose windows.
    m.box("render_grey", -w + 0.2, w - 0.2, 0.0, VN_WALL, tz0, tz1)
    m.gable_roof("slate", -w + 0.3, w - 0.3, tz0 - 0.4, tz1 + 0.4, VN_WALL, VN_RIDGE - VN_WALL, along="x")
    for s in (-1, 1):
        side, at = ("+x" if s > 0 else "-x"), s * (w - 0.3)
        plate(m, "render_grey", side, at, [(tz0 - 0.2, VN_WALL - 0.1), (tz1 + 0.2, VN_WALL - 0.1), (VN_CROSS_Z, VN_RIDGE + 1.2)], 0.4, 0.5)
        at = s * (w + 0.1)
        plate(m, "concrete_light", side, at, round_pts(VN_CROSS_Z, 18.6, 3.7, 16), 0.12)
        plate(m, "window", side, at, round_pts(VN_CROSS_Z, 18.6, 3.1, 16), 0.2)
        for k in range(4):
            c, d = 3.1 * math.cos(math.pi * k / 4), 3.1 * math.sin(math.pi * k / 4)
            x = at + s * 0.22
            m.beam("concrete_light", (x, 18.6 - d, VN_CROSS_Z - c), (x, 18.6 + d, VN_CROSS_Z + c), 0.25)
        slab(m, "render_grey", side, s * (w - 0.3), tz0 + 0.01, tz1 - 0.01, 0.0, VN_WALL - 0.1, 0.4)
        opening(m, side, at, VN_CROSS_Z, 3.6, VN_BASE, 9.6, True, "door", "concrete_light", 0.7)
        for zz in (tz0, tz1):
            pinnacle(m, "concrete", s * (w - 0.6), zz, 0.9, 0.0, VN_WALL + 2.0, VN_WALL + 8.0)
    # The crossing's eight-sided tower and spire.
    cz, r = VN_CROSS_Z, 5.75                                       # OSM: 11.5 m across
    m.frustum("render_grey", 0.0, cz, r, r, VN_WALL, 37.0, seg=8)
    m.frustum("concrete_light", 0.0, cz, r + 0.4, r + 0.4, 37.0, 37.8, seg=8)
    m.frustum("slate", 0.0, cz, r, 0.2, 37.8, VN_CROSSING - 1.8, seg=8)
    m.cbox("iron", 0.0, cz, 0.2, 0.2, VN_CROSSING - 2.0, VN_CROSSING)
    m.box("iron", -0.6, 0.6, VN_CROSSING - 0.9, VN_CROSSING - 0.7, cz - 0.1, cz + 0.1)
    for k in range(8):
        ang = 2 * math.pi * (k + 0.5) / 8
        x, z = r * math.cos(ang), cz + r * math.sin(ang)
        pinnacle(m, "concrete", x, z, 0.4, VN_WALL + 4.0, 38.4, 42.0)
        b = 2 * math.pi * k / 8
        d = r * math.cos(math.pi / 8)
        u, v = (math.cos(b), math.sin(b)), (-math.sin(b), math.cos(b))
        pts = []
        for ox, y in arch(0.0, 1.9, 31.4, 36.4, True):
            pts.append((ox, y))
        p = [(d * u[0] + ox * v[0] + e * u[0], y, cz + d * u[1] + ox * v[1] + e * u[1]) for e in (-0.05, 0.12) for ox, y in pts]
        q = len(pts)
        m.solid("window", p, [tuple(range(q)), tuple(range(q, 2 * q))] + [(i, (i + 1) % q, q + (i + 1) % q, q + i) for i in range(q)])
    # The choir with its hipped end, and the ambulatory with its chapels round it (the OSM outline).
    choir = [(-n, tz0 + 1.0), (n, tz0 + 1.0), (n, -50.4), (4.2, -54.6), (1.8, -56.6), (-1.8, -56.6), (-4.2, -54.6), (-n, -50.4)]
    prism(m, "render_grey", choir, 0.0, VN_WALL)
    ridge = [(0.0, VN_RIDGE, tz0 + 6.0), (0.0, VN_RIDGE, -50.4)]
    base = [(x * 1.06, VN_WALL, z) for x, z in [(-n, tz0 + 6.0), (n, tz0 + 6.0)] + choir[2:]]
    c = (0.0, VN_WALL - 1.0, -45.0)
    m.face("slate", [base[1], base[2], ridge[1], ridge[0]], c)
    m.face("slate", [base[0], base[7], ridge[1], ridge[0]], c)
    for k in range(2, 7):
        m.face("slate", [base[k], base[k + 1], ridge[1]], c)
    apse = [(-w + 0.4, tz0 + 1.0), (w - 0.4, tz0 + 1.0), (w - 0.6, -62.0), (14.8, -66.0), (11.6, -68.4), (8.0, -70.0), (-5.0, -70.8),
            (-10.6, -68.6), (-13.9, -64.8), (-16.2, -56.6)]
    prism(m, "render_grey", apse, 0.0, a)
    prism(m, "concrete_light", apse, a, a + 0.8)
    for s in (-1, 1):
        side = "+x" if s > 0 else "-x"
        for zc in (-39.5, -45.0, -50.5):
            opening(m, side, s * n, zc, 2.2, 15.2, 21.8, True, trim="concrete_light", edge=0.3)
        for zc in (-42.2, -47.7, -53.2):
            m.beam("concrete", (s * (w - 3.4), a + 0.6, zc), (s * (n - 0.1), VN_WALL - 2.0, zc), 0.8)
            pinnacle(m, "concrete", s * (w - 3.2), zc, 0.6, a, a + 3.6, a + 7.0)
    for (xa, za), (xb, zb) in list(zip(apse, apse[1:] + apse[:1]))[1:]:                   # a window in each bay of its wall
        length = math.hypot(xb - xa, zb - za)
        count = max(1, int(length / 6.0))
        for k in range(count):
            q = (k + 0.5) / count
            chapel_window(m, (xa + (xb - xa) * q, za + (zb - za) * q), ((xb - xa) / length, (zb - za) / length), min(2.4, length - 1.4))
    # The chapel of the Immaculate Heart behind the apse, a small cross-shaped church of its own (OSM; heights estimated).
    for x0, x1, z0, z1 in ((-3.0, 6.2, -98.0, -69.0), (-7.6, 12.5, -92.1, -86.1)):
        m.box("render_grey", x0, x1, -1.0, 10.0, z0, z1)
    m.gable_roof("slate", -3.4, 6.6, -98.3, -69.5, 10.0, 5.6, along="z", hip=0.0)
    m.gable_roof("slate", -7.9, 12.8, -92.5, -85.7, 10.0, 4.0, along="x")
    m.frustum("render_grey", 1.6, -97.8, 3.9, 3.9, -1.0, 9.0, seg=8)
    m.frustum("slate", 1.6, -97.8, 4.2, 0.2, 9.0, 12.4, seg=8)
    for s, at in (("+x", 6.2), ("-x", -3.0)):
        for zc in (-83.5, -79.0, -74.5):
            opening(m, s, at, zc, 1.6, 3.0, 8.4, True, trim="concrete_light", edge=0.25)
    # The front between the towers: the middle door under its gable, the rose window, an arcade and the gable.
    f = front - 1.4
    m.box("render_grey", -n - 0.3, n + 0.3, 0.0, 30.0, 18.0, f)
    plate(m, "render_grey", "+z", f - 1.0, [(-n - 0.3, 29.9), (n + 0.3, 29.9), (0.0, 38.0)], 1.0, 1.5)
    opening(m, "+z", f, 0.0, 5.0, VN_BASE, 11.4, True, "door", "concrete_light", 1.0)
    plate(m, "concrete_light", "+z", f, [(-4.6, 11.2), (4.6, 11.2), (0.0, 17.4)], 0.1)
    plate(m, "concrete_light", "+z", f, round_pts(0.0, 22.4, 4.5, 20), 0.2)
    plate(m, "window", "+z", f, round_pts(0.0, 22.4, 3.9, 20), 0.3)
    for k in range(6):
        c, d = 3.9 * math.cos(math.pi * k / 6), 3.9 * math.sin(math.pi * k / 6)
        m.beam("concrete_light", (-c, 22.4 - d, f + 0.32), (c, 22.4 + d, f + 0.32), 0.25)
    for c in middles(-n + 0.4, n - 0.4, 5):
        opening(m, "+z", f, c, 1.2, 27.6, 31.0, True, trim="concrete_light", edge=0.2)
    for c in (0.0,):
        plate(m, "window", "+z", f, round_pts(c, 33.4, 0.9, 10), 0.2)
    for s in (-1, 1):
        vn_tower(m, s)


def vn_build(m):
    vn_real(m)
    finish(m, VN_ID)


VN_LAT2, VN_LON2 = origin_at(vn_build, VN_ID, VN_LAT, VN_LON, VN_HEADING)


@landmark(
    VN_ID, "Basilica of the National Vow",
    "The great neo-Gothic basilica above the old town of Quito, begun in the 1880s to keep the country's vow to the Sacred Heart "
    "and finished, as far as it is, in 1988: twin towers 83 m high with clocks and spires over the front, a rose window, flying "
    "buttresses along the nave and a third spire over the crossing. Instead of gargoyles its walls carry the animals of Ecuador.",
    "Basilica of the National Vow",
    dict(latitude=VN_LAT2, longitude=VN_LON2, heading_deg=VN_HEADING, osm="way/107938444"),
    storeys=1, jobs=40, basement_levels=1, depth_m=6.0)
def voto_nacional(m):
    vn_build(m)


EXTRA[VN_ID] = attraction(2500, None, None, None, 60, False)      # no hours in OSM; the capacity and the stay are estimates


# =============================================================================
# Catedral de Lima (the present church after the earthquake of 1746, its towers of 1794-1797)
# =============================================================================

CL_ID = "lima-cathedral"
CL_LAT, CL_LON, CL_HEADING = -12.0466107, -77.029892, 303.5     # a point on the axis between the towers; the front to the Plaza Mayor (OSM)
CL_TOP = 45.0                                                   # the towers: Rossi et al. 2020 (see the docstring)
CL_BODY, CL_SIDE, CL_WING = 15.0, 10.0, 14.0                    # OSM: the church, the range on its south side, the north wing and the Sagrario
CL_FRONT = 21.2                                                 # the OSM outline's front
CL_TOWER_X, CL_TOWER_Z, CL_TOWER_H = 23.8, 14.8, 6.4            # OSM: the towers' middles, 13 m a side
CL_DOMES = [(11.3, 4.5, 7.3), (12.4, -5.2, 7.3), (0.2, -2.8, 10.2), (-0.5, 7.6, 9.2), (9.4, 14.0, 7.3), (12.9, -15.1, 7.3),
            (0.4, -13.6, 10.2), (-1.2, 15.2, 7.4), (-12.8, -2.7, 7.1), (-11.9, 7.2, 8.5), (-11.3, -13.2, 7.7), (12.9, -24.5, 7.3),
            (1.0, -24.9, 10.7), (-12.4, 17.1, 6.6), (12.4, -39.4, 7.3), (-12.7, -42.0, 7.3), (14.2, -53.6, 7.7), (-0.8, -54.9, 7.3),
            (-13.4, -54.7, 7.7), (13.6, -63.7, 7.7), (-0.5, -63.6, 7.3), (-13.3, -64.0, 7.7), (0.1, -72.4, 7.3), (13.0, -73.2, 7.7)]
# OSM: each dome's middle and diameter (x, z, d)


def low_dome(m, x, z, d, y, rise=0.36, mat="concrete"):
    """A low dome on a ring, with a small lantern."""
    r = d / 2 - 0.3
    m.frustum("render_cream", x, z, d / 2, d / 2, y - 0.2, y + 0.7, seg=12)
    prev = (r, y + 0.7)
    for k in range(1, 4):
        ang = math.pi / 2 * k / 3
        now = (max(r * math.cos(ang), 0.6), y + 0.7 + d * rise * math.sin(ang))
        m.frustum(mat, x, z, prev[0], now[0], prev[1], now[1], seg=12)
        prev = now
    m.frustum("trim_white", x, z, 0.55, 0.45, prev[1], prev[1] + 0.9, seg=6)


def cl_tower(m, s):
    x, z, h = s * CL_TOWER_X, CL_TOWER_Z, CL_TOWER_H
    m.cbox("concrete_light", x, z, 2 * h + 0.4, 2 * h + 0.4, -0.8, 2.4)
    m.cbox("concrete_light", x, z, 2 * h - 0.4, 2 * h - 0.4, 2.4, 17.4)
    m.cbox("trim_white", x, z, 2 * h + 0.3, 2 * h + 0.3, 9.4, 9.9)
    m.cbox("trim_white", x, z, 2 * h + 0.8, 2 * h + 0.8, 17.4, 18.4)
    m.cbox("concrete_light", x, z, 2 * h - 1.0, 2 * h - 1.0, 18.4, 20.0)
    b = h - 0.9
    m.cbox("concrete_light", x, z, 2 * b, 2 * b, 20.0, 30.6)
    m.cbox("trim_white", x, z, 2 * b + 0.9, 2 * b + 0.9, 28.8, 29.4)
    m.cbox("trim_white", x, z, 2 * b + 1.5, 2 * b + 1.5, 30.6, 31.5)
    for side, c, at in (("+z", x, z), ("-z", x, z), ("+x", z, x), ("-x", z, x)):
        e = 1 if side[0] == "+" else -1
        lo, up = at + e * (h - 0.2), at + e * b
        for u in (-h + 0.9, h - 0.9):
            slab(m, "trim_white", side, lo, c + u - 0.6, c + u + 0.6, 2.4, 17.4, 0.25)
        slab(m, "window", side, lo, c - 0.9, c + 0.9, 11.6, 14.6, 0.14)
        slab(m, "trim_white", side, lo, c - 1.3, c + 1.3, 14.6, 15.0, 0.3)
        slab(m, "window", side, lo, c - 0.8, c + 0.8, 5.0, 7.6, 0.14)
        opening(m, side, up, c, 3.6, 20.6, 28.0, trim="trim_white", edge=0.45)      # the belfry's arches
        for u in (-4.7, -3.2, 3.2, 4.7):
            m_pts = [(c + u - 0.4, 20.0), (c + u + 0.4, 20.0), (c + u + 0.4, 28.8), (c + u - 0.4, 28.8)]
            plate(m, "trim_white", side, up, m_pts, 0.4)
        plate(m, "trim_white", side, up, [(c - 3.0, 31.5), (c + 3.0, 31.5), (c, 33.2)], 0.3, 0.8)
    for sx in (-1, 1):
        for sz in (-1, 1):
            cx, cz = x + sx * (b - 0.3), z + sz * (b - 0.3)
            m.cbox("trim_white", cx, cz, 1.0, 1.0, 31.5, 32.6)
            square_spire(m, "trim_white", cx, cz, 0.45, 0.05, 32.6, 34.6)
    # The upper stage and the slate spire.
    m.frustum("concrete_light", x, z, 4.6, 4.4, 31.5, 34.0, seg=8)
    m.frustum("trim_white", x, z, 4.9, 4.9, 34.0, 34.5, seg=8)
    for r0, r1, y0, y1 in ((4.6, 3.0, 34.5, 36.2), (3.0, 2.1, 36.2, 38.2), (2.1, 0.25, 38.2, CL_TOP - 1.8)):
        m.frustum("slate", x, z, r0, r1, y0, y1, seg=8)
    m.ellipsoid("sign_yellow", x, CL_TOP - 1.7, z, 0.4, 0.4, 0.4, seg=8, rings=4)
    m.cbox("iron", x, z, 0.16, 0.16, CL_TOP - 1.4, CL_TOP)
    m.box("iron", x - 0.6, x + 0.6, CL_TOP - 0.7, CL_TOP - 0.55, z - 0.08, z + 0.08)


def cl_portal(m, c, f, w, top, tiers):
    """A stone doorpiece: columned tiers that narrow upwards, under a broken pediment."""
    y0 = 1.2
    step = (top - y0) / (tiers + 0.35)
    for t in range(tiers):
        half = w / 2 * (1.0 - 0.17 * t)
        ya, yb = y0 + step * t, y0 + step * (t + 1)
        proud = 1.0 - 0.25 * t
        m.box("paving", c - half, c + half, ya, yb - 0.5, f - 0.3, f + proud - 0.4)
        m.box("concrete_light", c - half - 0.3, c + half + 0.3, yb - 0.5, yb, f - 0.3, f + proud)
        for u in (-half + 0.5, -half * 0.55, half * 0.55, half - 0.5):
            m.frustum("concrete_light", c + u, f + proud - 0.35, 0.32, 0.28, ya, yb - 0.5, seg=8)
        if t == 0:
            opening(m, "+z", f + proud - 0.4, c, w * 0.4, ya, yb - 1.0, mat="door", trim="concrete_light")
        elif t == 1:
            opening(m, "+z", f + proud - 0.4, c, w * 0.2, ya + 0.6, yb - 1.1, mat="concrete_dark", trim="concrete_light")
        else:
            slab(m, "concrete_dark", "+z", f + proud - 0.4, c - w * 0.09, c + w * 0.09, ya + 0.6, yb - 1.1)
    half = w / 2 * (1.0 - 0.17 * (tiers - 1))
    y = y0 + step * tiers
    plate(m, "concrete_light", "+z", f - 0.2, [(c - half, y), (c + half, y), (c, top)], 0.7)


def cl_real(m):
    f, tx = CL_FRONT - 0.8, CL_TOWER_X
    # The church, the range on its south side, the north wing, the Sagrario: the OSM plan, flat roofs behind parapets.
    parts = (([(-23.7, -77.5), (18.7, -77.5), (18.7, f), (-23.7, f)], CL_BODY),
             ([(-34.4, -82.6), (-23.7, -82.6), (-23.7, 9.0), (-34.4, 9.0)], CL_SIDE),
             ([(-23.7, -82.9), (24.7, -84.0), (24.7, -77.5), (-23.7, -77.5)], CL_WING - 0.4),
             ([(18.7, -77.5), (24.7, -77.5), (24.7, -24.0), (18.7, -24.0)], CL_WING))
    sagrario = [(18.7, -24.6), (42.7, -24.2), (42.3, -12.0), (40.1, 21.3), (29.0, 21.0), (18.7, 10.0)]
    for pts, y in parts + ((sagrario, CL_WING),):
        prism(m, "render_cream", pts, -0.8, y)
        n = len(pts)
        for k in range(n):                                         # the parapets
            (xa, za), (xb, zb) = pts[k], pts[(k + 1) % n]
            m.beam("trim_white", (xa, y + 0.3, za), (xb, y + 0.3, zb), 0.6)
    for x, z, d in CL_DOMES:
        low_dome(m, x, z, d, CL_BODY)
    low_dome(m, 33.6, -1.2, 11.1, CL_WING, 0.42)                    # the Sagrario's dome (OSM: 11.1 m across)
    # The steps along the front, the gradas.
    for k in range(6):
        m.box("paving", -30.6, 40.0, -0.8, 1.2 * (6 - k) / 6 - 0.02, f + 0.5 * k - (0.5 if k == 0 else 0.05), f + 0.5 * (k + 1) + 0.6)
    # The front between the towers: three doorpieces, round windows, a balustrade with pinnacles.
    half = tx - CL_TOWER_H + 0.1
    m.box("trim_white", -half, half, 14.6, 15.4, f - 0.5, f + 0.5)
    m.box("trim_white", -half, half, 15.4, 16.8, f - 0.3, f)
    cl_portal(m, 0.0, f, 11.0, 20.6, 3)
    for s in (-1, 1):
        cl_portal(m, s * 12.2, f, 6.4, 11.6, 2)
        plate(m, "trim_white", "+z", f, round_pts(s * 12.2, 12.9, 1.2), 0.15)
        plate(m, "window", "+z", f, round_pts(s * 12.2, 12.9, 0.85), 0.25)
        for c in (s * 7.4, s * 16.6):
            slab(m, "trim_white", "+z", f, c - 0.6, c + 0.6, 1.2, 14.6, 0.35)
        for c in (s * 7.4, s * 12.0, s * 16.6):
            m.cbox("trim_white", c, f - 0.2, 0.9, 0.9, 15.4, 17.4)
            square_spire(m, "trim_white", c, f - 0.2, 0.4, 0.05, 17.4, 19.4)
        cl_tower(m, s)
    # The Sagrario's front, beside the north tower: a carved doorpiece as high as its wall, two small belfries.
    cl_portal(m, 35.2, 21.0, 6.0, 15.4, 3)
    for c in (31.4, 39.0):
        m.cbox("render_cream", c, 20.0, 1.9, 1.9, CL_WING, 17.6)
        m.cbox("window", c, 20.0, 0.9, 2.0, 15.0, 16.8)
        m.cbox("window", c, 20.0, 2.0, 0.9, 15.0, 16.8)
        m.cbox("trim_white", c, 20.0, 2.3, 2.3, 17.6, 18.0)
        square_spire(m, "concrete", c, 20.0, 1.0, 0.05, 18.0, 20.2)
    # The south range's and the back's windows and doors.
    for zc in middles(-81.0, 7.0, 14):
        slab(m, "trim_white", "-x", -34.4, zc - 1.2, zc + 1.2, 4.6, 8.2, 0.1)
        slab(m, "window", "-x", -34.4, zc - 0.9, zc + 0.9, 4.9, 7.9, 0.2)
    opening(m, "-x", -34.4, middles(-81.0, 7.0, 14)[8] + 3.1, 2.4, 0.0, 4.2, mat="door", trim="trim_white")
    for zc in middles(-81.0, -27.0, 9):
        slab(m, "window", "+x", 24.7, zc - 0.9, zc + 0.9, 8.6, 11.6)
    for xc in middles(-22.0, 23.0, 8):
        slab(m, "window", "-z", -83.4 + (0.45 if xc < 0 else -0.45) * abs(xc) / 24.0, xc - 0.9, xc + 0.9, 6.6, 10.4, 0.5)


def cl_build(m):
    cl_real(m)
    finish(m, CL_ID)


CL_LAT2, CL_LON2 = origin_at(cl_build, CL_ID, CL_LAT, CL_LON, CL_HEADING)


@landmark(
    CL_ID, "Lima Cathedral",
    "The cathedral on the Plaza Mayor of Lima, on the ground where Francisco Pizarro laid out its first church in 1535 and where "
    "he is buried: rebuilt after the earthquake of 1746, with a carved stone portal over broad steps, two bell towers of the "
    "1790s 45 m high under slate spires, low domes over its naves and the Sagrario church at its side.",
    "Lima Cathedral",
    dict(latitude=CL_LAT2, longitude=CL_LON2, heading_deg=CL_HEADING, osm="relation/8531715"),
    storeys=1, jobs=50, basement_levels=1, depth_m=6.0)
def lima_cathedral(m):
    cl_build(m)


# OSM: the cathedral's museum opens 09:00-17:00 every day, fee=yes with no price. Capacity and stay are estimates.
EXTRA[CL_ID] = attraction(2500, 9, 17, None, 60, False)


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
        text = f.read().replace("europe_city.py", "landmarks_south_america.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
