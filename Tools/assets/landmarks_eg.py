#!/usr/bin/env python3
"""Generates the base game's landmarks of Egypt.

    python3 Tools/assets/landmarks_eg.py [--list]

core.landmarks-eg: unique landmarks that stand for real structures in Egypt, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries
223, 224, 225 and 303, issue #918). One pack for the country, built as landmarks_north_europe.py is; the models are original
and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026; "estimated" is chosen here for the model and is in neither source; "stylised" is the model's
simplification):

- Great Pyramid of Giza (about 2560 BC). Wikidata Q37200: 146.7 m (qualified "original height") and 137.5 m
  (qualified "currently valid value": the height drawn, the pyramid as it stands without its top courses; heights come
  from Wikidata, issue #918); OSM way 4420397: height 138.8 m (not used), building outline
  of four corners, 224.6 m east to west and 232.0 m north to south (its sides 228.1, 223.6, 229.1 and 224.6 m), sides
  facing the cardinal points. The model's base is that outline's four corners; its faces slope up to an apex 146.7 m
  above the corners' middle (the height when built) and are cut flat at 137.5 m, so the platform on top comes out of the
  two heights (about 14 m across). The origin is the middle of the outline's bounding box, +Z north (heading 0). The
  outline is not quite square, so the model is drawn in real axes and mirrored for the game. Stylised: the faces drawn
  as 30 stepped courses (the bare core masonry; the real core has some 200 courses), no entrance or passages.
- Great Sphinx of Giza (about 2560 BC). Wikidata Q130958: 20.2 m high (drawn), 73.5 m long, 19 m wide; OSM way
  540058405 (the outline, 75.0 m east to west by 19.1 m, the paws to the east, the haunches rounded to the west): the
  plan is OSM's (geometry from OSM, issue #918), so the model is 75.0 by 19.1 m where Wikidata says 73.5 by 19. The model faces east
  (heading 90, the outline's long axis); the origin is the middle of the outline's bounding box. Symmetric about its
  axis, no mirror. Estimated: the heights of the body (11 m), the shoulders (13 m), the paws (3.5 m) and the chest
  between them (6 m); the head's width (10 m at the shoulders, 7 m at the top) and depth; only the head reaches the
  20.2 m. Stylised: the lion's body in boxes, the rump an elliptic drum, the headdress a tapered block; the pit it was
  carved in is not drawn.
- Cairo Tower, Gezira island, Zamalek (1961; rights: see below). Wikidata Q614684: 187 m; OSM way 767933342: height 187,
  tower:construction lattice, tower:type observation, an outline 23.9 by 25.0 m (the foot, drawn as a podium). The
  origin is the outline's bounding box middle, +Z north. Symmetric, no mirror. Estimated: the podium's height (6 m), the
  shaft's radius (7 m), the lattice of crossing concrete ribs (16 each way), the head (a flare from 140 to 150 m, the
  glazed restaurant drum 150 to 158 m, the open deck at 158 m, the roof cone to 165 m) and the mast from 165 to 187 m.
  No [broadcast] table: no source read says what it transmits today. OSM tags it tower:type=observation with no
  communication:* tags; Egypt's regulator (NTRA, tra.gov.eg) publishes no register of broadcast sites or licences
  that names it; the transmitter databases (FMLIST/FMSCAN) need an account; secondary sources say Cairo's FM and TV
  are mostly sent from the Mokattam hills (unconfirmed), so the tower is kept as an observation tower.
  RIGHTS: designed by Naoum Shebib, who died in 1985 (Wikidata), so the design may still be protected; the model is a
  plain round lattice shaft, a head and a mast within the published overall dimensions (187 m, the 24 m foot), not a
  replica; the owner must do the rights check before release.

- Mosque of Ibn Tulun, Cairo (879). Wikidata Q915413: the minaret 40.44 m (height qualified "applies to part:
  minaret", drawn), length and width 92 m (not used: they do not match OSM's outline; they are near the courtyard's
  size). OSM relation 74081 (building, place_of_worship): its outer way 24881993, 120.1 by 141.6 m, its sides running at
  bearings 51.5 and 141.5 degrees, and the courtyard (inner way 30802927), 89 by 90 m, set towards the north-west, so
  the prayer hall on the south-east side is 34.5 m deep and the other three sides 14 to 17 m; the minaret (way
  1312941209, man_made=tower, tower:type=minaret, brick), 12 by 13.5 m, stands outside the north-west wall; the domed
  fountain in the courtyard (way 1312941210, building=mosque), 15 by 13.4 m. +Z faces bearing 141.5 (towards the qibla
  wall); the origin is the middle of the model's bounds. Not symmetric (the minaret is off the axis): drawn in real
  axes and mirrored. Estimated: the walls' height (11 m, 12.5 m with the cresting), the fountain's (8 m, its dome to
  17 m), the minaret's stages (square to 21 m, round to 30 m, two octagons to 38.5 m, the cap to 40.44 m), the bridge
  from the minaret to the wall (7 to 11 m). Stylised: the arcades on the courtyard's faces as dark openings, the
  cresting as merlons, the minaret's outer stair as straight flights round the square stage and one turn round the
  round one. The outer enclosure (ziyada) round three sides is not drawn (not part of the OSM relation). The attraction
  (free, its hours and capacity) is estimated.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Not built here: none of this pack's starred entries; the Aswan High Dam (226: the dams are not built in this wave) and
the Muhammad Ali Mosque (227: not starred).

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); the pyramid is drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored, the
symmetric Sphinx and tower are not; the Mosque of Ibn Tulun is mirrored.

Attractions: hours, capacities and stays are estimates. Tickets (euros): the pyramid's 28 is OSM's charge tag (1500 EGP
for foreigners) at an estimated rate; the Sphinx's (13, the plateau) and the tower's (10) are estimates.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-eg/ the same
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
SCRIPT = "landmarks_eg.py"

PACK_ID = "core.landmarks-eg"
PACK = dict(
    name="Landmarks of Egypt",
    description="Unique landmarks of Egypt at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Egypt, placed once per map, at their real place on real maps.",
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


def poly_frustum(m, mat, bottom, top, y0, y1):
    """A solid between two convex polygons with the same number of corners (x, z), bottom at y0 and top at y1."""
    n = len(bottom)
    p = [(x, y0, z) for x, z in bottom] + [(x, y1, z) for x, z in top]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# =============================================================================
# Great Pyramid of Giza
# =============================================================================

PYRAMID_ID = "great-pyramid-of-giza"
PYR_H_BUILT = 146.7            # Wikidata: the height when built
PYR_H = 137.5                  # Wikidata: the height now (OSM way 4420397 says 138.8)
PYR_COURSES = 30               # stylised
PYR_LAT, PYR_LON, PYR_HEADING = 29.9791700, 31.1342122, 0.0     # the outline's bounding box middle
# The outline's corners, metres east (real x) and north (z) of that point (OSM way 4420397): NE, SE, SW, NW.
PYR_CORNERS = [(112.3, 113.8), (112.0, -114.3), (-111.6, -116.0), (-112.3, 113.1)]


def pyramid_at(y):
    """The pyramid's section at height y: the base corners drawn in towards the apex, above their middle."""
    cx = sum(p[0] for p in PYR_CORNERS) / 4
    cz = sum(p[1] for p in PYR_CORNERS) / 4
    f = 1.0 - y / PYR_H_BUILT
    return [(cx + (x - cx) * f, cz + (z - cz) * f) for x, z in PYR_CORNERS]


def pyramid_real(m):
    # Stepped courses: each the section at its foot, so the steps' outer edges lie on the faces.
    step = PYR_H / PYR_COURSES
    for k in range(PYR_COURSES):
        y0, y1 = k * step, (k + 1) * step
        mat = "render_ochre" if k % 2 == 0 else "brick_yellow"
        top = pyramid_at(y1) if k == PYR_COURSES - 1 else pyramid_at(y0)
        poly_frustum(m, mat, pyramid_at(y0), top, y0, y1)


def pyramid_build(m):
    pyramid_real(m)
    finish(m, PYRAMID_ID)


PYR_LAT2, PYR_LON2 = origin_at(pyramid_build, PYRAMID_ID, PYR_LAT, PYR_LON, PYR_HEADING)


@landmark(
    PYRAMID_ID, "Great Pyramid of Giza",
    "The tomb of the pharaoh Khufu on the Giza plateau, built about 2560 BC: the oldest and largest of the three pyramids, "
    "a limestone mass on a base some 225 to 230 m a side, 146.7 m high when built and 137.5 m now that its top courses "
    "are gone.",
    "Great Pyramid of Giza",
    dict(latitude=PYR_LAT2, longitude=PYR_LON2, heading_deg=PYR_HEADING, osm="way/4420397"),
    storeys=1, jobs=40, basement_levels=0, depth_m=4.0)
def great_pyramid(m):
    pyramid_build(m)


EXTRA[PYRAMID_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 8000", "open = 8", "close = 17", 'days = "daily"',
    "ticket = 28", "stay = 90", "outdoor = true", 'owner = "state"'])


# =============================================================================
# Great Sphinx of Giza
# =============================================================================

SPHINX_ID = "great-sphinx-of-giza"
SPHINX_H = 20.2                # Wikidata
SPH_LAT, SPH_LON, SPH_HEADING = 29.9752813, 31.1375947, 90.0     # the outline's bounding box middle; facing east


@landmark(
    SPHINX_ID, "Great Sphinx of Giza",
    "The limestone statue of a recumbent lion with a human head on the Giza plateau, carved from the bedrock about "
    "2560 BC: 75 m long, 19 m wide and 20.2 m high, facing east below the pyramids.",
    "Great Sphinx of Giza",
    dict(latitude=SPH_LAT, longitude=SPH_LON, heading_deg=SPH_HEADING, osm="way/540058405"),
    storeys=1, jobs=0, basement_levels=0, depth_m=3.0)
def great_sphinx(m):
    """+Z is east, the face's side. The outline (OSM way 540058405) is 75.0 by 19.1 m: the haunches from -37.5 to -11 m,
    the shoulders 11 m wide from -11 to 9 m, the two paws to 37.5 m. Heights other than the head's 20.2 m are estimates."""
    stone, dark = "render_ochre", "brick_yellow"
    # The rear body and the rounded haunches (estimated 11 m high).
    m.box(stone, -9.5, 9.5, 0.0, 11.0, -29.0, -11.0)
    m.frustum(stone, 0.0, -29.0, 9.5, 9.5, 0.0, 11.0, seg=14, rz0=8.5, rz1=8.5)
    m.taper(dark, 19.0, 13.0, 11.0, 12.5, -29.0, -11.0, -28.0, -11.5)
    m.frustum(dark, 0.0, -29.0, 9.5, 6.5, 11.0, 12.5, seg=14, rz0=8.5, rz1=5.5)
    # The shoulders and chest, 11 m wide (estimated 13 m high), and the breast running down between the paws.
    m.box(stone, -5.6, 5.6, 0.0, 13.0, -11.0, 9.0)
    m.box(dark, -2.6, 2.6, 0.0, 6.0, 9.0, 21.6)
    # The paws (estimated 3.5 m high), to the outline's east end.
    for x0, x1 in ((-8.6, -2.6), (2.7, 8.3)):
        m.box(stone, x0, x1, 0.0, 3.5, 9.0, 37.0)
        m.box(dark, x0, x1, 0.0, 3.5, 37.0, 37.5)
    # The head: the headdress spreads over the shoulders and narrows to the top of the head at 20.2 m; the face in front.
    m.taper(dark, 10.0, 7.0, 12.0, SPHINX_H, -1.0, 8.0, 0.5, 7.0)
    m.taper(stone, 5.0, 4.2, 12.5, 18.5, 8.0, 9.6, 7.0, 8.6)
    m.box(dark, -1.6, 1.6, 10.0, 12.5, 7.0, 9.0)                   # the chin and the beard's place


EXTRA[SPHINX_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 8000", "open = 8", "close = 17", 'days = "daily"',
    "ticket = 13", "stay = 45", "outdoor = true", 'owner = "state"'])


# =============================================================================
# Cairo Tower (rights: model stylised from published overall dimensions only)
# =============================================================================

CAIRO_ID = "cairo-tower"
CAIRO_H = 187.0                # Wikidata and OSM
CAIRO_LAT, CAIRO_LON = 30.0460300, 31.2243127   # way 767933342 outline: bounding box middle (23.9 by 25.0 m)
CAIRO_R = 7.0                  # estimated
CAIRO_RIBS = 16                # estimated
CAIRO_SECTIONS = 6             # estimated


@landmark(
    CAIRO_ID, "Cairo Tower",
    "Cairo's concrete tower on Gezira island in the Nile, opened in 1961: a round lattice shaft of concrete rises to a "
    "head with a viewing deck near the top, 187 m high." + RIGHTS_NOTE,
    "Cairo Tower",
    dict(latitude=CAIRO_LAT, longitude=CAIRO_LON, heading_deg=0.0, osm="way/767933342"),
    storeys=16, jobs=60, basement_levels=0, depth_m=4.0)
def cairo_tower(m):
    """RIGHTS: Naoum Shebib's design (he died in 1985); the model is a plain round lattice shaft, a head and a mast within
    the published overall dimensions (187 m, the 24 m foot of the OSM outline), not a replica; the owner must do the
    rights check before release. Symmetric, +Z north, no mirror. Estimated: everything but the height and the foot."""
    # The podium on the OSM outline (23.9 by 25.0 m), its height estimated.
    m.box("concrete_light", -11.95, 11.95, 0.0, 6.0, -12.5, 12.5)
    m.box("concrete_dark", -12.2, 12.2, 6.0, 6.6, -12.7, 12.7)
    m.box("glass", -12.0, 12.0, 1.0, 5.0, -12.55, 12.55)
    # The shaft: a core and a lattice of ribs crossing each way, section by section, flaring into the head.
    top = 140.0
    m.frustum("concrete_dark", 0, 0, CAIRO_R - 1.2, CAIRO_R - 1.2, 6.6, top, seg=16)
    sec = (top - 6.6) / CAIRO_SECTIONS
    turn = 2 * math.pi / CAIRO_RIBS
    for s in range(CAIRO_SECTIONS):
        y0, y1 = 6.6 + s * sec, 6.6 + (s + 1) * sec
        for i in range(CAIRO_RIBS):
            a = i * turn
            for d in (1, -1):
                b = a + d * turn
                m.beam("concrete_light", (CAIRO_R * math.cos(a), y0, CAIRO_R * math.sin(a)),
                       (CAIRO_R * math.cos(b), y1, CAIRO_R * math.sin(b)), 0.7)
        m.frustum("concrete_light", 0, 0, CAIRO_R + 0.3, CAIRO_R + 0.3, y1 - 0.4, y1 + 0.4, seg=16)
    # The head: a flare, the glazed restaurant drum, the open deck and its rail, the roof cone.
    m.frustum("concrete_light", 0, 0, CAIRO_R, 10.0, top, 150.0, seg=20)
    m.frustum("glass", 0, 0, 10.0, 10.0, 150.0, 157.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 10.8, 10.8, 157.0, 158.0, seg=20)
    m.frustum("concrete_light", 0, 0, 9.0, 9.0, 158.0, 161.0, seg=20)
    m.frustum("steel", 0, 0, 10.6, 10.6, 158.0, 159.1, seg=20)
    m.frustum("concrete_light", 0, 0, 9.0, 2.0, 161.0, 165.0, seg=20)
    # The mast.
    m.frustum("steel", 0, 0, 1.2, 0.6, 165.0, 182.0, seg=8)
    m.frustum("red_paint", 0, 0, 0.6, 0.0, 182.0, CAIRO_H, seg=6)
    for a in (0.3, 0.3 + math.pi):
        beacon(CAIRO_ID, m, 10.4 * math.cos(a), 159.2, 10.4 * math.sin(a))
    beacon(CAIRO_ID, m, 0.0, 180.5, 0.0)


EXTRA[CAIRO_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 2000", "open = 9", "close = 24", 'days = "daily"',
    "ticket = 10", "stay = 60", "outdoor = false", "storm_closes = true"])


# =============================================================================
# Mosque of Ibn Tulun, Cairo
# =============================================================================

TULUN_ID = "mosque-of-ibn-tulun"
TULUN_MINARET_H = 40.44        # Wikidata: the minaret
TULUN_HEADING = 141.5          # towards the qibla wall
TULUN_LAT, TULUN_LON = 30.0286585, 31.2496105   # the outer way's bounding box middle in the heading's axes
# Metres right (real x, bearing 231.5) and forward (z, bearing 141.5) of that point (OSM).
TUL_OUTER = (-60.0, 60.1, -70.8, 70.8)          # way 24881993
TUL_COURT = (-43.2, 45.6, -53.6, 36.0)          # way 30802927
TUL_FOUNTAIN = (-7.6, 7.3, -22.3, -9.1)         # way 1312941210
TUL_MINARET = [(-9.0, -90.0), (-10.7, -76.6), (-22.6, -78.1), (-20.9, -91.4)]   # way 1312941209
TUL_WALL, TUL_CREST = 11.0, 12.5                # estimated


def tulun_real(m):
    wall, dark = "render_ochre", "concrete_dark"
    x0, x1, z0, z1 = TUL_OUTER
    cx0, cx1, cz0, cz1 = TUL_COURT
    # The four ranges round the courtyard, the prayer hall the deepest (to the qibla wall at +Z).
    for bx0, bx1, bz0, bz1 in ((x0, x1, cz1, z1), (x0, x1, z0, cz0), (x0, cx0, cz0, cz1), (cx1, x1, cz0, cz1)):
        m.box(wall, bx0, bx1, 0.0, TUL_WALL, bz0, bz1)
    # The arcades on the courtyard's faces: dark openings between the piers.
    for k in range(13):
        a = cx0 + (cx1 - cx0) * (k + 0.2) / 13
        b = cx0 + (cx1 - cx0) * (k + 0.8) / 13
        m.box(dark, a, b, 0.0, 7.5, cz1 - 0.1, cz1)
        m.box(dark, a, b, 0.0, 7.5, cz0, cz0 + 0.1)
        c = cz0 + (cz1 - cz0) * (k + 0.2) / 13
        d = cz0 + (cz1 - cz0) * (k + 0.8) / 13
        m.box(dark, cx0, cx0 + 0.1, 0.0, 7.5, c, d)
        m.box(dark, cx1 - 0.1, cx1, 0.0, 7.5, c, d)
    # The cresting along the outer walls: merlons every 4 m.
    for k in range(int((x1 - x0) // 4)):
        x = x0 + 2.0 + 4 * k
        for z in (z0 + 0.4, z1 - 0.4):
            m.cbox(wall, x, z, 1.6, 0.8, TUL_WALL, TUL_CREST)
    for k in range(int((z1 - z0) // 4)):
        z = z0 + 2.0 + 4 * k
        for x in (x0 + 0.4, x1 - 0.4):
            m.cbox(wall, x, z, 0.8, 1.6, TUL_WALL, TUL_CREST)
    # The domed fountain in the courtyard.
    fx0, fx1, fz0, fz1 = TUL_FOUNTAIN
    fx, fz = (fx0 + fx1) / 2, (fz0 + fz1) / 2
    m.box(wall, fx0, fx1, 0.0, 8.0, fz0, fz1)
    m.box(dark, fx0 + 2.0, fx1 - 2.0, 0.0, 5.5, fz0 - 0.1, fz1 + 0.1)
    m.box(dark, fx0 - 0.1, fx1 + 0.1, 0.0, 5.5, fz0 + 2.0, fz1 - 2.0)
    m.frustum(wall, fx, fz, 5.8, 5.8, 8.0, 11.0, seg=8)
    m.ellipsoid("render_cream", fx, 11.0, fz, 5.4, 6.0, 5.4, seg=12, rings=5)
    # The minaret: the square stage on the OSM outline, the round one, two octagons and the cap.
    mx = sum(p[0] for p in TUL_MINARET) / 4
    mz = sum(p[1] for p in TUL_MINARET) / 4
    poly_prism(m, wall, TUL_MINARET, 0.0, 21.0)
    m.frustum(wall, mx, mz, 4.5, 4.5, 21.0, 30.0, seg=16)
    m.frustum(wall, mx, mz, 3.2, 3.2, 30.0, 35.0, seg=8)
    m.frustum(wall, mx, mz, 2.4, 2.4, 35.0, 38.5, seg=8)
    m.frustum("render_cream", mx, mz, 2.4, 0.4, 38.5, TULUN_MINARET_H, seg=8)
    # Its outer stair: straight flights round the square stage, then a turn round the round one.
    out = [(mx + (x - mx) * 1.13, mz + (z - mz) * 1.13) for x, z in TUL_MINARET]
    for k in range(8):
        (ax, az), (bx, bz) = out[k % 4], out[(k + 1) % 4]
        m.beam(wall, (ax, 21.0 * k / 8, az), (bx, 21.0 * (k + 1) / 8, bz), 1.4)
    for k in range(8):
        a, b = 2 * math.pi * k / 8, 2 * math.pi * (k + 1) / 8
        m.beam(wall, (mx + 5.2 * math.cos(a), 21.0 + 9.0 * k / 8, mz + 5.2 * math.sin(a)),
               (mx + 5.2 * math.cos(b), 21.0 + 9.0 * (k + 1) / 8, mz + 5.2 * math.sin(b)), 1.2)
    # The bridge from the minaret to the north-west wall.
    m.box(wall, mx - 2.0, mx + 2.0, 7.0, 11.0, max(p[1] for p in TUL_MINARET) - 0.5, z0 + 0.5)


def tulun_build(m):
    tulun_real(m)
    finish(m, TULUN_ID)


TULUN_LAT2, TULUN_LON2 = origin_at(tulun_build, TULUN_ID, TULUN_LAT, TULUN_LON, TULUN_HEADING)


@landmark(
    TULUN_ID, "Mosque of Ibn Tulun",
    "Cairo's mosque of Ahmed Ibn Tulun, from 879: a square of arcades about 120 by 140 m round a courtyard 90 m across "
    "with a domed fountain in the middle, and outside its north-west wall a brick minaret 40.44 m high with a stair "
    "round the outside.",
    "Mosque of Ibn Tulun",
    dict(latitude=TULUN_LAT2, longitude=TULUN_LON2, heading_deg=TULUN_HEADING, osm="relation/74081"),
    storeys=1, jobs=10, basement_levels=0, depth_m=3.0)
def mosque_of_ibn_tulun(m):
    tulun_build(m)


EXTRA[TULUN_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 3000", "open = 8", "close = 17", 'days = "daily"',
    "stay = 45", "outdoor = true"])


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
    b = a["broadcast"]
    if b:
        lines.append("[broadcast]")
        for key in ("antenna_height_m", "tv_range_km", "tv_erp_kw", "tv_channels", "radio_range_km", "radio_erp_kw",
                    "radio_stations", "mobile_range_km", "mobile_erp_kw", "mobile_operators"):
            if key in b:
                v = b[key]
                lines.append(f"{key} = {v if isinstance(v, int) else num(v)}")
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
