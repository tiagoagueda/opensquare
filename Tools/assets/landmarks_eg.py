#!/usr/bin/env python3
"""Generates the base game's landmarks of Egypt.

    python3 Tools/assets/landmarks_eg.py [--list]

core.landmarks-eg: unique landmarks that stand for real structures in Egypt, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries
223, 224, 225 and 303, issue #918; entry 227, issue #1586). One pack for the country, built as landmarks_north_europe.py is; the models are original
and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026, the Muhammad Ali Mosque's on 23 December 2026; "estimated" is chosen here for the model and is in neither source; "stylised" is the model's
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
- The rest of the Giza plateau (#1682), one site with those two, named great-pyramid-of-giza; OSM's outlines and places, each
  piece facing a cardinal point, drawn in real axes and mirrored:
  - Pyramid of Khafre (about 2530 BC; way 4420396). en.wikipedia, "Pyramid of Khafre": 215.25 m a side, 143.5 m high when
    built, 136.4 m now (drawn), 53 degrees 10 minutes, casing stones left on its top third, a lowest course of red granite.
    Estimated: the casing's broken edge (93 to 102 m up), the lengths of the granite course; the core as 44 courses.
  - Pyramid of Menkaure (about 2510 BC; way 4420398). en.wikipedia, "Pyramid of Menkaure": 102.2 by 104.6 m, 65.5 m high when
    built, 61 m now (drawn), 51 degrees 20 minutes, the first sixteen courses of red granite, the breach in the north face of
    1196. Estimated: the granite's height (16 m), the breach's size, the rubble under it.
  - Pyramids of Khufu's Queens (G1-a, b, c; ways 198032492, 219797724, 219797726), 30.25, 30 and 29.6 m high when built
    (en.wikipedia, "Pyramid G1-a" and so on). Estimated: what stands now (11, 13 and 17.5 m), the chapels' remains.
  - Pyramids of Menkaure's Queens (G3-a, b, c; ways 25416060, 25416067, 25416093): G3-a 44 m a side and 28.4 m high when
    built, partly cased in granite, the other two of four steps (en.wikipedia, "Pyramid of Menkaure"); OSM's height 21.2 m for
    the middle one. Estimated: the others' heights now (21.5 and 19.6 m), the chapels' foundations.
  - Valley Temple of Khafre (way 1238523832) with the Temple of the Sphinx (way 297954353) next to it: OSM's outlines, the
    sixteen granite pillars, the T-shaped hall and the two entrances as published. Estimated: the walls' heights (10 to 13.7 m and
    3.4 to 6.9 m), the pillars' (4.1 m), the Sphinx temple's piers.
  Left out: the causeways, the mortuary temples, the boat pits and the tombs of the cemeteries.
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
- Muhammad Ali Mosque, Cairo (1848), on the Citadel. Wikidata Q652046: 82 m (the minarets, drawn). OSM relation 446128
  (building=mosque, building:architecture=ottoman, height 8, start_date 1848): its outer way 27904618, 56.2 by 111.7 m, the
  courtyard (inner way 52015089), 45.6 by 46 m, and its building parts mapped in detail (ways 1104471451 to 1104471470):
  the prayer hall's block 49.6 by 49.5 m, the central dome 20.7 m across on a square of 24.8 m and an octagon, the four
  half domes round it of the same width, four corner domes of 8.7 m, the apse with its half dome (15.8 m), two corner turrets
  and the two minarets, 4 m across, where the hall meets the courtyard. The plan is OSM's throughout. +Z faces bearing 312.9
  (north-west, the courtyard's side); the origin is the middle of the model's bounds. Not symmetric: drawn in real axes and
  mirrored. Heights: OSM gives the minarets 64 m and the central dome 37 m; the minarets are drawn to Wikidata's 82 m (OSM's
  shape scaled by 82/64), and the dome to 52 m, its published height (Wikipedia, "Mosque of Muhammad Ali": 21 m across and
  52 m high inside), with every other height of the block and the courtyard OSM's scaled by 52/37 (the courtyard's 8 m to
  11.2 m, the block's 18 m to 25.3 m). Published too: arcades under small domes round the courtyard, the ablutions
  fountain under a wooden roof in its middle, the iron clock tower (a gift of Louis Philippe of France) on its north-west
  side, alabaster on the lower walls. Estimated: the minarets' balconies, the number of small domes (42) and arches, the
  windows, the clock tower's height (23 m), the fountain, the four turrets round the central dome. The attraction (its
  hours, ticket and capacity) is estimated.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Not built here: the Aswan High Dam (226: the dams wait for issue #400).

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); the pyramid is drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored, the
symmetric Sphinx and tower are not; the plateau's other pieces and the mosques of Ibn Tulun and Muhammad Ali are mirrored.

Attractions: hours, capacities and stays are estimates. Tickets (euros): the pyramid's 28 is OSM's charge tag (1500 EGP
for foreigners) at an estimated rate; the 13 of the Sphinx and the plateau's other pieces (the plateau's own ticket) and the
tower's 10 are estimates. A site is one attraction in the game: its terms are those of the piece with the most points (the Great
Pyramid's 300, a size-based piece has 250 at most), its capacity the sum, its ticket the average by capacity. Nobody comes for the
queens' pyramids alone ([attraction] none).

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-eg/ the same
way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import Kit, coord, poly_prism  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_eg.py"

lowpoly.MATERIALS.update({
    "granite_red": (0.56, 0.36, 0.30, 0.0, 0.85),      # Aswan granite: Menkaure's casing, the valley temple's halls
    "granite_dark": (0.49, 0.32, 0.27, 0.0, 0.85),
})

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
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
RIGHTS_NOTE = " The model is a stylised mass from the published overall dimensions, not a replica."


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


def attraction(lines):
    return "\n".join(["[attraction]"] + lines + [""])


# ---- places on the globe, real axes and the game's (as landmarks_north_europe.py) ----------------------------------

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
    'kind = "landmark"', "points = 300", "capacity = 6000", "open = 8", "close = 17", 'days = "daily"',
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
    'kind = "landmark"', 'points = "auto"', "capacity = 5000", "open = 8", "close = 17", 'days = "daily"',
    "ticket = 13", "stay = 45", "outdoor = true", 'owner = "state"'])


# =============================================================================
# The rest of the Giza plateau: Khafre's and Menkaure's pyramids, the queens' and the temples by the Sphinx (#1682)
# =============================================================================
#
# All in real axes about their OSM outlines' middles and mirrored for the game by finish(). The pyramids' courses are drawn as the
# Great Pyramid's are, in two sandy colours.

CORE = ("render_ochre", "brick_yellow")


def square(hx, hz, cx=0.0, cz=0.0):
    return [(cx + hx, cz + hz), (cx + hx, cz - hz), (cx - hx, cz - hz), (cx - hx, cz + hz)]


def giza_register(pid, real, name, description, lat, lon, heading, osm, visitors, stay=30):
    def build(m):
        real(m)
        finish(m, pid)

    lat2, lon2 = origin_at(build, pid, lat, lon, heading)
    landmark(pid, name, description, name, dict(latitude=lat2, longitude=lon2, heading_deg=heading, osm=osm),
             storeys=1, jobs=0, basement_levels=0, depth_m=4.0)(build)
    EXTRA[pid] = attraction([
        'kind = "landmark"', 'points = "auto"', f"capacity = {visitors}", "open = 8", "close = 17", 'days = "daily"',
        "ticket = 13", f"stay = {stay}", "outdoor = true", 'owner = "state"']) if visitors else attraction(["none = true"])


# Khafre's pyramid: 215.25 m a side and 143.5 m high when built, 136.4 m now; the casing is left on its top third.
KHA_HALF, KHA_BUILT, KHA_H = 215.25 / 2, 143.5, 136.4
KHA_CORE = 105.1                       # half the core's foot: OSM's outline, 210 by 211 m
KHA_JAG = [99.0, 95.5, 98.5, 93.5, 97.0, 101.5, 97.5, 94.5, 98.0, 95.0, 99.5]      # the casing's broken lower edge, along a side


def khafre_real(m):
    def casing(y):
        return KHA_HALF * (1.0 - y / KHA_BUILT)

    core_apex = KHA_CORE * KHA_BUILT / KHA_HALF

    def core(y):
        return KHA_CORE * (1.0 - y / core_apex)

    courses, top = 44, 103.0
    for k in range(courses):
        y0, y1 = top * k / courses, top * (k + 1) / courses
        h = core(y0)
        poly_frustum(m, CORE[k % 2], square(h, h), square(h, h), y0, y1)
    # the casing on the top: four smooth faces to a small platform, their foot broken, overhanging the core
    n = len(KHA_JAG)
    cap = casing(KHA_H)
    for side in range(4):
        def at(u, y, h):
            """The point at u (-1 to 1) along this side, at height y on a square of half size h."""
            x, z = u * h, h
            for _ in range(side):
                x, z = z, -x
            return x, y, z

        jag = KHA_JAG[side:] + KHA_JAG[:side]
        ys = jag[:-1] + [None]
        first = KHA_JAG[side], KHA_JAG[(side + 1) % 4]                    # the corners belong to two sides
        ys = [first[0]] + jag[1:-1] + [first[1]]
        us = [-1.0 + 2.0 * k / (n - 1) for k in range(n)]
        for k in range(n - 1):
            a, b = at(us[k], ys[k], casing(ys[k])), at(us[k + 1], ys[k + 1], casing(ys[k + 1]))
            c, d = at(us[k + 1], KHA_H, cap), at(us[k], KHA_H, cap)
            m.face("render_cream", [a, b, c], (0.0, 60.0, 0.0))
            m.face("render_cream", [a, c, d], (0.0, 60.0, 0.0))
            e, f = at(us[k], ys[k], core(ys[k]) - 2.0), at(us[k + 1], ys[k + 1], core(ys[k + 1]) - 2.0)
            m.face("brick_yellow", [a, b, f], (0.0, 200.0, 0.0))
            m.face("brick_yellow", [a, f, e], (0.0, 200.0, 0.0))
    m.face("render_cream", [(x, KHA_H, z) for x, z in square(cap, cap)], (0.0, 0.0, 0.0))
    # what is left of the lowest course, of red granite, along the west and south sides
    for z0, z1 in ((-96.0, -58.0), (-40.0, 8.0), (30.0, 88.0)):
        m.box("granite_red", -KHA_HALF, -KHA_CORE + 0.5, 0.0, 1.05, z0, z1)
    for x0, x1 in ((-90.0, -44.0), (-20.0, 36.0)):
        m.box("granite_red", x0, x1, 0.0, 1.05, -KHA_HALF, -KHA_CORE + 0.5)


# Menkaure's pyramid: 102.2 by 104.6 m and 65.5 m high when built, 61 m now; its lowest sixteen courses are cased in red granite.
MEN_X, MEN_Z, MEN_BUILT, MEN_H = 51.1, 52.3, 65.5, 61.0
MEN_GRANITE = 16.0
MEN_BREACH = (4.0, 7.2, 33.0)          # half the width of the breach in the north face, its foot and its top


def menkaure_real(m):
    def half(y, back):
        f = 1.0 - y / MEN_BUILT
        return MEN_X * f - back, MEN_Z * f - back

    def course(mat, y0, y1, low, high):
        """A course, or its three parts round the breach in the north (+z) face."""
        w, b0, b1 = MEN_BREACH
        if y1 <= b0 or y0 >= b1:
            poly_frustum(m, mat, square(*low), square(*high), y0, y1)
            return
        z = high[1] - (3.2 + 2.4 * (b1 - y0) / (b1 - b0))                 # the breach's back
        poly_frustum(m, mat, [(low[0], z), (low[0], -low[1]), (-low[0], -low[1]), (-low[0], z)],
                     [(high[0], z), (high[0], -high[1]), (-high[0], -high[1]), (-high[0], z)], y0, y1)
        for s in (-1, 1):
            poly_frustum(m, mat, [(s * w, low[1]), (s * low[0], low[1]), (s * low[0], z), (s * w, z)],
                         [(s * w, high[1]), (s * high[0], high[1]), (s * high[0], z), (s * w, z)], y0, y1)

    n = 8
    for k in range(n):                                                    # the granite, smooth but for its joints
        y0, y1 = MEN_GRANITE * k / n, MEN_GRANITE * (k + 1) / n
        course("granite_red" if k % 2 == 0 else "granite_dark", y0, y1, half(y0, 0.0), half(y1, 0.0))
    n = 19
    for k in range(n):
        y0, y1 = MEN_GRANITE + (MEN_H - MEN_GRANITE) * k / n, MEN_GRANITE + (MEN_H - MEN_GRANITE) * (k + 1) / n
        h = half(y0, 1.6)
        course(CORE[k % 2], y0, y1, h, h)
    # rubble under the breach
    for x, z, r, h in ((-2.0, MEN_Z + 1.2, 3.0, 1.6), (2.6, MEN_Z + 0.6, 2.4, 1.2), (0.4, MEN_Z + 3.0, 2.0, 0.9)):
        m.frustum("brick_yellow", x, z, r, r * 0.35, 0.0, h, seg=7)


def ruined_pyramid(m, cx, cz, hx, hz, slope, height, courses, rough):
    """A small pyramid without its casing: courses up to `height`, the last ones crumbled to one side (rough, metres)."""
    for k in range(courses):
        y0, y1 = height * k / courses, height * (k + 1) / courses
        back = y0 / slope
        off = rough * max(0.0, (k - courses * 0.55) / (courses * 0.45))
        w, d = hx - back, hz - back
        poly_frustum(m, CORE[(k + 1) % 2], square(w - off / 2, d - off / 2, cx + off / 2, cz - off / 2),
                     square(w - off / 2, d - off / 2, cx + off / 2, cz - off / 2), y0, y1)


def khufu_queens_real(m):
    # G1-a, G1-b, G1-c from north to south: OSM's outlines (ways 198032492, 219797724, 219797726) about the middle one's middle
    ruined_pyramid(m, -0.2, 58.4, 21.6, 22.2, 1.28, 11.0, 8, 5.0)
    ruined_pyramid(m, 0.0, 0.0, 22.8, 23.3, 1.28, 13.0, 9, 4.0)
    ruined_pyramid(m, -1.0, -51.6, 22.9, 23.8, 1.28, 17.5, 12, 1.5)
    # the foot of the chapels at their east sides; the south one became a temple of Isis
    for z, d, h in ((58.4, 5.0, 1.0), (0.0, 5.0, 1.2)):
        for s in (-1, 1):
            m.box("brick_yellow", 23.4, 28.4, 0.0, h, z + s * d - 0.6, z + s * d + 0.6)
        m.box("brick_yellow", 27.2, 28.4, 0.0, h, z - d, z + d)
    for s in (-1, 1):
        m.box("render_ochre", 22.4, 33.0, 0.0, 2.8, -51.6 + s * 5.0 - 0.6, -51.6 + s * 5.0 + 0.6)
        for x in (27.0, 31.0):
            m.frustum("render_ochre", x, -51.6 + s * 1.9, 0.45, 0.42, 0.0, 3.2, seg=8)
    m.box("render_ochre", 22.4, 24.0, 0.0, 3.4, -56.0, -47.2)


def menkaure_queens_real(m):
    # G3-a, the true pyramid, east; G3-b and G3-c, of four steps (OSM: ways 25416060, 25416067 and 25416093), about the middle one
    x = 47.5
    ruined_pyramid(m, x, -0.9, 21.0, 21.0, 1.28, 21.5, 14, 2.5)
    for k in range(2):                                                    # its granite foot
        poly_frustum(m, "granite_red", square(22.0 - k * 1.2, 22.0 - k * 1.2, x, -0.9), square(22.0 - k * 1.2, 22.0 - k * 1.2, x, -0.9),
                     1.1 * k, 1.1 * (k + 1))
    for cx, hx, hz, top in ((0.0, 15.7, 15.5, 21.2), (-45.3, 14.7, 13.9, 19.6)):
        cz = 0.0 if cx == 0.0 else -1.6
        for k in range(4):
            y0, y1 = top * k / 4, top * (k + 1) / 4
            f = 1.0 - 0.235 * k
            for j in range(3):                                            # each step of three courses, leaning a little
                a, b = y0 + (y1 - y0) * j / 3, y0 + (y1 - y0) * (j + 1) / 3
                q = 0.35 * j
                poly_frustum(m, CORE[(k + j) % 2], square(hx * f - q, hz * f - q, cx, cz), square(hx * f - q, hz * f - q, cx, cz), a, b)
    for cx in (x, 0.0, -45.3):                                            # the mud-brick chapels' foundations to the east
        for s in (-1, 1):
            m.box("brick_brown", cx + 1.0 + s * 6.0 - 0.5, cx + 1.0 + s * 6.0 + 0.5, 0.0, 0.8, -29.0, -22.5)
        m.box("brick_brown", cx - 5.5, cx + 7.5, 0.0, 0.8, -30.0, -29.0)


# The temples below the Sphinx, facing east (heading 90: x to the south, z to the east), about the valley temple's middle: Khafre's
# valley temple, its halls on granite pillars now open to the sky, and the Sphinx's temple before the paws.

def valley_temple_real(m):
    stone, dark, granite, floor = "render_ochre", "brick_yellow", "granite_red", "paving"
    X, Z = 23.2, 21.9
    # the masses between the halls: (x0, x1, z0, z1, height)
    halls = {"cross": (-12.6, 12.6, 1.5, 9.0), "long": (-4.6, 4.6, -15.0, 1.5), "ante": (-9.5, 9.5, 13.0, 16.4)}
    blocks = [
        (-X, -12.6, -Z, 13.0, 11.5), (12.6, X, -Z, 13.0, 12.6),           # north and south
        (-12.6, -4.6, -Z, 1.5, 12.0), (4.6, 12.6, -Z, 1.5, 12.8), (-4.6, 4.6, -Z, -15.0, 13.0),                       # west
        (-12.6, -1.2, 9.0, 13.0, 10.6), (1.2, 12.6, 9.0, 13.0, 11.2),     # between the hall of pillars and the antechamber
        (-X, -9.5, 13.0, 16.4, 11.0), (9.5, X, 13.0, 16.4, 11.8),
        (-9.0, 9.0, 16.4, Z, 10.8), (-X, -11.6, 16.4, Z, 10.2), (11.6, X, 16.4, Z, 11.4),                             # the front
    ]
    for k, (x0, x1, z0, z1, h) in enumerate(blocks):
        m.box(stone, x0, x1, 0.0, h - 2.6, z0, z1)
        e = 0.35
        west, east = (e if x0 == -X else 0.0), (e if x1 == X else 0.0)
        back, front = (e if z0 == -Z else 0.0), (e if z1 == Z else 0.0)
        m.box(dark, x0 + west, x1 - east, h - 2.6, h, z0 + back, z1 - front)
        if k in (1, 3, 9):                                                # a last broken course
            m.box(stone, x0 + 1.6, x1 - 2.2, h, h + 0.9, z0 + 2.0, z0 + (z1 - z0) * 0.6)
    for x0, x1, z0, z1 in halls.values():
        m.box(floor, x0, x1, 0.0, 0.12, z0, z1)
    for x0, x1 in ((-11.6, -9.0), (9.0, 11.6)):                           # the two entrances, framed in granite
        m.box(floor, x0, x1, 0.0, 0.1, 16.4, Z + 1.6)
        for a in (x0, x1):
            s = 1 if a == x0 else -1
            m.box(granite, min(a, a + s * 0.5), max(a, a + s * 0.5), 0.0, 6.6, 17.0, Z + 0.25)
        m.box(granite, x0 + 0.5, x1 - 0.5, 5.6, 6.6, 17.0, Z + 0.2)
    m.box(floor, -1.2, 1.2, 0.0, 0.12, 9.0, 13.0)
    # the granite lining of the halls, and the sixteen pillars with what is left of their beams
    for x0, x1, z0, z1 in ((-12.6, -12.2, 1.5, 9.0), (12.2, 12.6, 1.5, 9.0), (-12.2, -4.6, 1.5, 1.9), (4.6, 12.2, 1.5, 1.9),
                           (-12.2, -1.2, 8.6, 9.0), (1.2, 12.2, 8.6, 9.0), (-4.6, -4.2, -15.0, 1.5), (4.2, 4.6, -15.0, 1.5),
                           (-4.2, 4.2, -15.0, -14.6)):
        m.box(granite, x0, x1, 0.0, 4.6, z0, z1)
    cross = [(-10.0 + 4.0 * k, 5.2) for k in range(6)]
    long = [(s * 1.9, -12.4 + 3.1 * k) for s in (-1, 1) for k in range(5)]
    for x, z in cross + long:
        m.box("granite_dark", x - 0.5, x + 0.5, 0.0, 4.1, z - 0.5, z + 0.5)
    m.box(granite, -10.5, 10.5, 4.1, 5.0, 4.72, 5.68)
    m.box(granite, -2.38, -1.42, 4.1, 5.0, -12.9, 0.5)
    m.box(granite, 1.42, 2.38, 4.1, 5.0, -12.9, -2.7)

    # the Sphinx's temple, to the north (OSM way 297954353: its walls round the open court), of bare core blocks
    N = -53.3                                                             # its middle, x
    walls = [(N - 26.0, N - 21.2, -21.5, 21.5, 5.2), (N + 21.4, N + 26.0, -21.8, 21.8, 5.8),                          # north and south
             (N - 21.2, N - 8.5, -22.0, -13.0, 6.6), (N - 8.5, N + 8.5, -22.0, -15.4, 5.6), (N + 8.5, N + 21.4, -22.0, -13.0, 6.9),
             (N - 21.2, N - 14.5, 12.0, 21.5, 4.0), (N - 11.5, N + 11.5, 12.0, 21.8, 3.4), (N + 14.5, N + 21.4, 12.0, 21.8, 4.4),
             (N - 21.2, N - 17.0, -13.0, 12.0, 3.8), (N + 17.2, N + 21.4, -13.0, 12.0, 4.2)]
    for k, (x0, x1, z0, z1, h) in enumerate(walls):
        m.box(stone, x0, x1, 0.0, h * 0.55, z0, z1)
        m.box(dark, x0 + 0.3, x1 - 0.3, h * 0.55, h, z0 + 0.3, z1 - 0.3)
    m.box(floor, N - 17.0, N + 17.2, 0.0, 0.1, -13.0, 12.0)
    for k in range(5):                                                    # the piers of the court, each worn to its own height
        for s, h in ((-1, 3.2 + 0.5 * ((k * 2) % 3)), (1, 2.6 + 0.6 * ((k + 1) % 3))):
            x = N - 13.2 + 6.6 * k
            m.box(dark, x - 1.35, x + 1.35, 0.0, h, s * 7.6 - 1.2 - 0.5, s * 7.6 + 1.2 - 0.5)


giza_register(
    "pyramid-of-khafre", khafre_real, "Pyramid of Khafre",
    "The second pyramid of Giza, built for the pharaoh Khafre about 2530 BC: 136 m high on a base of 215 m a side. Its top still "
    "has the smooth casing of white limestone that once covered all three.",
    29.9759896, 31.1307366, 0.0, "way/4420396", 2500, 45)
giza_register(
    "pyramid-of-menkaure", menkaure_real, "Pyramid of Menkaure",
    "The third and smallest of the great pyramids of Giza, built for the pharaoh Menkaure about 2510 BC: 61 m high, its foot cased "
    "in red granite, with the breach that was cut into its north face in the 12th century.",
    29.9725095, 31.1282609, 0.0, "way/4420398", 1500)
giza_register(
    "khufu-queens-pyramids", khufu_queens_real, "Pyramids of Khufu's Queens",
    "The three small pyramids at the foot of the Great Pyramid's east side, built for the queens of the pharaoh Khufu; they stood "
    "30 m high and are now ruins.",
    29.9783421, 31.1362145, 0.0, "way/219797724", 0)
giza_register(
    "menkaure-queens-pyramids", menkaure_queens_real, "Pyramids of Menkaure's Queens",
    "The three small pyramids south of the Pyramid of Menkaure: one with smooth sides, begun in granite, and two of four steps.",
    29.9716306, 31.1278092, 0.0, "way/25416067", 0)
giza_register(
    "khafre-valley-temple", valley_temple_real, "Valley Temple of Khafre",
    "The temple at the lower end of the causeway to the Pyramid of Khafre, beside the Sphinx: walls of huge limestone blocks round "
    "halls on pillars of red granite, open to the sky. The ruined Temple of the Sphinx stands next to it, before the paws.",
    29.974737, 31.1382939, 90.0, "way/1238523832", 1000)

PACK["sites"] = {
    PYRAMID_ID: {
        "name": "Pyramids of Giza", "real_name": "Pyramids of Giza", "main": PYRAMID_ID,
        "description": "The Giza plateau as one landmark: the pyramids of Khufu, Khafre and Menkaure, the small pyramids of their queens, the Great Sphinx and the temples below it.",
        "pieces": [PYRAMID_ID, "khufu-queens-pyramids", "pyramid-of-khafre", "pyramid-of-menkaure", "menkaure-queens-pyramids", SPHINX_ID,
                   "khafre-valley-temple"],
        "ground": "pads"}}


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
# Muhammad Ali Mosque, Cairo
# =============================================================================

ALI_ID = "muhammad-ali-mosque"
ALI_H = 82.0                   # Wikidata: the minarets (OSM's parts: 64 m)
ALI_DOME_H = 52.0              # published (Wikipedia); OSM's part 1104471467: 37 m
ALI_K = ALI_DOME_H / 37.0      # OSM's heights of the hall and the courtyard, scaled so the dome's is the published one
ALI_M = ALI_H / 64.0           # and the minarets', scaled so their top is Wikidata's
ALI_HEADING = 312.9            # the courtyard's side
ALI_LAT, ALI_LON = 30.0289, 31.25985          # the plan is drawn about this point
# Metres right (real x, bearing 42.9) and forward (z, bearing 312.9) of that point (OSM).
ALI_OUTER = (-29.1, 27.1, 24.7, 81.4)         # way 27904618 round the courtyard: x0, x1, z0, z1
ALI_COURT = (-24.0, 21.6, 30.3, 76.0)         # way 52015089
ALI_BLOCK = (-25.6, 22.6, -22.4, 24.7)        # way 1104471452, 18 m
ALI_SIDES = -22.0                             # the porticoes along the hall's sides run from here to the courtyard
ALI_APSE = (-11.6, 9.8, -30.2, -22.4)         # way 1104471458, 9 m
ALI_CENTRE = (-1.25, 1.05)                    # way 1104471467: the central dome, 10.35 m in radius
ALI_DOME_R = 10.35
ALI_HALVES = [(9.35, 1.15), (-12.25, 0.95), (-1.25, -9.85), (-1.3, 11.75)]       # ways 1104471463 to 1104471466, 27 m
ALI_CORNERS = [(14.5, -15.05), (-17.0, -15.35), (14.3, 17.55), (-17.9, 17.2)]    # ways 1104471459 to 1104471462, 23 m
ALI_TURRETS = [(21.15, -20.9), (-23.3, -21.45)]                                    # ways 1104471453 and 1104471454, 28 m
ALI_MINARETS = [(20.45, 23.7), (-24.0, 22.8)]                                      # ways 1104471455 and 1104471456


def on_wall(m, mat, fr, pts, d0, d1):
    """A convex (u, y) polygon on a wall, from d0 to d1 metres out of its face. fr: (x, z, ux, uz, nx, nz), a point on the
    face, the direction u runs along it and its outward normal."""
    x, z, ux, uz, nx, nz = fr
    n = len(pts)
    p = [(x + ux * u + nx * d, y, z + uz * u + nz * d) for d in (d0, d1) for u, y in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def arch_panel(m, mat, fr, u, y0, w, h, d0=-0.05, d1=0.08, seg=6):
    """A round-headed opening w wide and h high, its foot at y0, drawn a little proud of the wall."""
    r = w / 2
    pts = [(u - r, y0), (u + r, y0)] + [(u + r * math.cos(math.pi * k / seg), y0 + h - r + r * math.sin(math.pi * k / seg))
                                        for k in range(seg + 1)]
    on_wall(m, mat, fr, pts, d0, d1)


def colonnade(m, mat, column, fr, length, bays, pier, spring, top, thick=0.8, seg=4):
    """An open arcade along a wall's frame: round arches on slender columns, the wall over them up to top."""
    x, z, ux, uz, nx, nz = fr
    step = length / bays
    for k in range(bays):
        a, b = k * step + pier / 2, (k + 1) * step - pier / 2
        for u0, u1 in ((k * step, a), (b, (k + 1) * step)):
            on_wall(m, mat, fr, [(u0, spring), (u1, spring), (u1, top), (u0, top)], -thick, 0.0)
        c, r = (a + b) / 2, (b - a) / 2
        curve = [(c - r * math.cos(math.pi * j / seg), spring + r * math.sin(math.pi * j / seg)) for j in range(seg + 1)]
        for p, q in zip(curve, curve[1:]):
            on_wall(m, mat, fr, [p, q, (q[0], top), (p[0], top)], -thick, 0.0)
    for k in range(bays + 1):
        u = min(max(k * step, pier / 2), length - pier / 2)
        cx, cz = x + ux * u - nx * thick / 2, z + uz * u - nz * thick / 2
        m.frustum(column, cx, cz, 0.36, 0.3, 0.0, spring - 0.4, seg=6)
        m.frustum(column, cx, cz, 0.34, 0.56, spring - 0.4, spring, seg=4)


def half_dome(m, mat, cx, cz, y, r, h, seg=16, rings=5):
    """The upper half of an ellipsoid standing at y."""
    p = []
    for g in range(rings):
        phi = math.pi / 2 * g / rings
        for i in range(seg):
            a = 2 * math.pi * (i + 0.5) / seg
            p.append((cx + r * math.cos(phi) * math.cos(a), y + h * math.sin(phi), cz + r * math.cos(phi) * math.sin(a)))
    p.append((cx, y + h, cz))
    faces = [tuple(range(seg))]
    for g in range(rings - 1):
        faces += [(g * seg + i, g * seg + (i + 1) % seg, (g + 1) * seg + (i + 1) % seg, (g + 1) * seg + i) for i in range(seg)]
    faces += [((rings - 1) * seg + i, (rings - 1) * seg + (i + 1) % seg, rings * seg) for i in range(seg)]
    m.solid(mat, p, faces)


def drum_windows(m, mat, cx, cz, r, n, y, w, h, facing=None):
    """n round-headed windows round a drum; facing: only those that look away from that point (x, z)."""
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        if facing and (cx - facing[0]) * c + (cz - facing[1]) * s < 0.35 * math.hypot(cx - facing[0], cz - facing[1]):
            continue
        arch_panel(m, mat, (cx + r * c, cz + r * s, -s, c, c, s), 0.0, y, w, h, d0=-0.4, d1=0.06, seg=4)


def ali_real(m):
    stone, alabaster, trim, lead, dark = "render_cream", "whitewash", "brick_yellow", "zinc", "window"
    k = ALI_K
    ox0, ox1, oz0, oz1 = ALI_OUTER
    cx0, cx1, cz0, cz1 = ALI_COURT
    bx0, bx1, bz0, bz1 = ALI_BLOCK
    low = 8.0 * k                                            # the courtyard's ranges and the porticoes
    m.box("paving", ox0 + 0.1, ox1 - 0.1, 0.0, 0.15, ALI_SIDES, oz1 - 0.1)
    m.box("concrete_light", cx0, cx1, 0.0, 0.3, cz0, cz1)
    # The prayer hall: a tall block, alabaster below and stone above, pilasters and rows of round-headed windows.
    roof = 18.0 * k
    m.box(stone, bx0, bx1, 0.0, roof, bz0, bz1)
    m.box(trim, bx0 - 0.35, bx1 + 0.35, roof - 0.9, roof + 0.1, bz0 - 0.35, bz1 + 0.35)
    m.box(trim, bx0 - 0.2, bx1 + 0.2, low + 0.6, low + 1.2, bz0 - 0.2, bz1 + 0.2)
    xm, zm = (bx0 + bx1) / 2, (bz0 + bz1) / 2
    faces = (((bx1, zm, 0, 1, 1, 0), (bz1 - bz0) / 2), ((bx0, zm, 0, 1, -1, 0), (bz1 - bz0) / 2),
             ((xm, bz0, 1, 0, 0, -1), (bx1 - bx0) / 2), ((xm, bz1, 1, 0, 0, 1), (bx1 - bx0) / 2))
    for fr, half in faces:
        for i in range(8):
            u = -half + 0.7 + (2 * half - 1.4) * i / 7
            on_wall(m, trim, fr, [(u - 0.6, low + 1.2), (u + 0.6, low + 1.2), (u + 0.6, roof - 0.9), (u - 0.6, roof - 0.9)], -0.1, 0.25)
        for i in range(7):
            u = -half + 0.7 + (2 * half - 1.4) * (i + 0.5) / 7
            for y, h in ((low + 2.0, 4.0), (low + 7.4, 3.6)):
                arch_panel(m, trim, fr, u, y, 2.9, h + 0.5, d1=0.06)
                arch_panel(m, dark, fr, u, y + 0.3, 2.0, h - 0.2, d1=0.12)
            if fr[5] < 0:
                arch_panel(m, dark, fr, u, 2.4, 1.8, 5.0, d1=0.12)
    # The cascade of domes: the half domes and the corner domes on their drums, the square and the octagon under the great dome.
    spring = 19.0 * k
    x, z = ALI_CENTRE
    for hx, hz in ALI_HALVES:
        m.frustum(stone, hx, hz, ALI_DOME_R + 0.35, ALI_DOME_R + 0.35, roof, spring, seg=24)
        half_dome(m, lead, hx, hz, spring, ALI_DOME_R, 8.0 * k, seg=24, rings=6)
        d = math.hypot(hx - x, hz - z)
        for i in range(-3, 4):                               # the windows round its foot, on the outer side
            a = math.atan2(hz - z, hx - x) + i * 0.27
            c, s = math.cos(a), math.sin(a)
            if (hx - x) / d * c + (hz - z) / d * s > 0:
                fr = (hx + (ALI_DOME_R - 0.2) * c, hz + (ALI_DOME_R - 0.2) * s, -s, c, c, s)
                on_wall(m, stone, fr, [(-0.95, spring), (0.95, spring), (0.95, spring + 2.4), (0.0, spring + 3.1), (-0.95, spring + 2.4)], -1.2, 0.3)
                arch_panel(m, dark, fr, 0.0, spring + 0.3, 1.1, 2.0, d1=0.38, seg=4)
    for hx, hz in ALI_CORNERS:
        m.frustum(stone, hx, hz, 4.8, 4.8, roof, spring, seg=16)
        m.frustum(stone, hx, hz, 4.45, 4.45, spring, spring + 1.6, seg=16)
        drum_windows(m, dark, hx, hz, 4.4, 8, spring + 0.25, 0.8, 1.2)
        half_dome(m, lead, hx, hz, spring + 1.6, 4.35, 23.0 * k - spring - 1.6, seg=16, rings=4)
        finial_ball(m, hx, 23.0 * k - 0.1, hz, 2.0)
    m.cbox(stone, x, z, 24.8, 24.8, roof, 28.0 * k)
    m.cbox(trim, x, z, 25.3, 25.3, 28.0 * k - 0.6, 28.0 * k + 0.08)
    m.frustum(stone, x, z, 12.3, 12.0, 28.0 * k, 29.0 * k, seg=8)
    drum = 29.0 * k + 3.4                                    # the window ring at the great dome's foot
    m.frustum(stone, x, z, ALI_DOME_R + 0.3, ALI_DOME_R + 0.1, 29.0 * k, drum, seg=24)
    drum_windows(m, dark, x, z, ALI_DOME_R + 0.2, 24, 29.0 * k + 0.6, 1.2, 2.3)
    m.frustum(trim, x, z, ALI_DOME_R + 0.45, ALI_DOME_R + 0.45, drum - 0.3, drum + 0.08, seg=24)
    half_dome(m, lead, x, z, drum, ALI_DOME_R, ALI_DOME_H - drum, seg=24, rings=7)
    finial_ball(m, x, ALI_DOME_H - 0.1, z, 4.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            tx, tz = x + sx * 11.2, z + sz * 11.2
            m.frustum(stone, tx, tz, 1.35, 1.3, 28.0 * k, 28.0 * k + 5.0, seg=8)
            half_dome(m, lead, tx, tz, 28.0 * k + 5.0, 1.4, 1.8, seg=8, rings=3)
            finial_ball(m, tx, 28.0 * k + 6.7, tz, 1.2)
    for tx, tz in ALI_TURRETS:
        m.frustum(stone, tx, tz, 2.0, 1.9, roof, 26.0 * k, seg=8)
        m.frustum(trim, tx, tz, 2.2, 2.2, 26.0 * k - 0.5, 26.0 * k + 0.06, seg=8)
        half_dome(m, lead, tx, tz, 26.0 * k, 1.95, 2.0 * k, seg=10, rings=3)
        finial_ball(m, tx, 28.0 * k - 0.1, tz, 1.4)
    # The apse with the mihrab, under a half dome of its own against the hall's back.
    ax0, ax1, az0, az1 = ALI_APSE
    m.box(alabaster, ax0, ax1, 0.0, 9.0 * k, az0, az1)
    m.box(trim, ax0 - 0.25, ax1 + 0.25, 9.0 * k - 0.6, 9.0 * k + 0.08, az0 - 0.25, az1)
    m.frustum(stone, -0.9, -20.9, 8.3, 8.3, 9.0 * k, 10.0 * k, seg=20)
    half_dome(m, lead, -0.9, -20.9, 10.0 * k, 7.9, 5.0 * k, seg=20, rings=5)
    for u in (-6.0, 0.0, 6.0):
        arch_panel(m, dark, ((ax0 + ax1) / 2, az0, 1, 0, 0, -1), u, 3.0, 2.0, 5.6, d1=0.12)
    # The porticoes along the hall's two sides, and the ranges round the courtyard, on slender columns.
    for fx, back, n in ((ox1, bx1, 1), (ox0, bx0, -1)):
        colonnade(m, alabaster, "trim_white", (fx, ALI_SIDES, 0, 1, n, 0), oz0 - ALI_SIDES, 10, 1.0, 5.6, low - 0.5)
        m.box(trim, *sorted((back, fx + n * 0.25)), low - 0.5, low, ALI_SIDES - 0.2, oz0)
        for i in range(3):
            arch_panel(m, "door" if i == 1 else dark, (back, 0, 0, 1, n, 0), -13.0 + 14.0 * i, 0.15, 3.0, 6.6, d1=0.14)
    wall_t = 0.9
    for x0, x1, z0, z1 in ((ox0, ox1, oz1 - wall_t, oz1), (ox0, ox0 + wall_t, oz0, oz1 - wall_t), (ox1 - wall_t, ox1, oz0, oz1 - wall_t)):
        m.box(stone, x0, x1, 0.0, low - 0.5, z0, z1)
    for x0, x1, z0, z1 in ((ox0, ox1, cz1 - 0.2, oz1), (ox0, ox1, oz0, cz0 + 0.2), (ox0, cx0 + 0.2, cz0 + 0.2, cz1 - 0.2), (cx1 - 0.2, ox1, cz0 + 0.2, cz1 - 0.2)):
        m.box(trim, x0 - (0.25 if x0 == ox0 else 0.0), x1 + (0.25 if x1 == ox1 else 0.0), low - 0.5, low, z0, z1 + (0.25 if z1 == oz1 else 0.0))
    w, d = cx1 - cx0, cz1 - cz0
    colonnade(m, alabaster, "trim_white", (cx0, cz0, 1, 0, 0, 1), w, 11, 1.0, 5.6, low - 0.5)
    colonnade(m, alabaster, "trim_white", (cx0, cz1, 1, 0, 0, -1), w, 11, 1.0, 5.6, low - 0.5)
    colonnade(m, alabaster, "trim_white", (cx0, cz0, 0, 1, 1, 0), d, 11, 1.0, 5.6, low - 0.5)
    colonnade(m, alabaster, "trim_white", (cx1, cz0, 0, 1, -1, 0), d, 11, 1.0, 5.6, low - 0.5)
    arch_panel(m, "door", (-1.2, bz1, 1, 0, 0, 1), 0.0, 0.15, 3.4, 7.0, d1=0.14)
    # The small domes on the ranges: 13 along each front and back, 9 more on each side between them.
    sx0, sx1, sz0, sz1 = (ox0 + cx0) / 2, (cx1 + ox1) / 2, (oz0 + cz0) / 2, (cz1 + oz1) / 2
    spots = [(sx0 + (sx1 - sx0) * i / 12, sv) for sv in (sz0, sz1) for i in range(13)]
    spots += [(su, sz0 + (sz1 - sz0) * i / 10) for su in (sx0, sx1) for i in range(1, 10)]
    for px, pz in spots:
        if abs(px - x) < 2.4 and pz > 70 or min(math.hypot(px - a, pz - b) for a, b in ALI_MINARETS) < 4.0:
            continue
        m.frustum(stone, px, pz, 2.05, 2.05, low, low + 0.5, seg=8)
        half_dome(m, lead, px, pz, low + 0.5, 1.9, 1.7, seg=8, rings=3)
    # The windows on the courtyard's outer walls: two rows, a gate in the middle of the long sides.
    for fr, a, b in (((ox1, 0, 0, 1, 1, 0), oz0, oz1), ((ox0, 0, 0, 1, -1, 0), oz0, oz1), ((0, oz1, 1, 0, 0, 1), ox0, ox1)):
        for i in range(12):
            u = a + (b - a) * (i + 0.5) / 12
            gate = i in (5, 6)
            if not gate:
                arch_panel(m, dark, fr, u, 1.6, 1.8, 3.6, d1=0.1)
            arch_panel(m, dark, fr, u, 6.9, 1.4, 2.4, d1=0.1)
        if fr[4]:
            arch_panel(m, alabaster, fr, (a + b) / 2, 0.0, 5.0, 6.4, d1=0.3)
            arch_panel(m, "door", fr, (a + b) / 2, 0.0, 3.2, 5.2, d1=0.36)
    # The ablutions fountain: a marble basin and an octagon of columns under a broad wooden roof and a small dome.
    fx, fz = (cx0 + cx1) / 2, (cz0 + cz1) / 2
    m.frustum("concrete_light", fx, fz, 5.6, 5.4, 0.3, 0.9, seg=8)
    m.frustum("trim_white", fx, fz, 2.4, 2.4, 0.9, 3.6, seg=8)
    half_dome(m, "trim_white", fx, fz, 3.6, 2.4, 1.0, seg=8, rings=3)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.frustum("trim_white", fx + 4.6 * math.cos(a), fz + 4.6 * math.sin(a), 0.26, 0.2, 0.9, 5.4, seg=6)
    m.frustum("timber", fx, fz, 5.2, 7.2, 5.4, 6.1, seg=8)
    m.frustum(lead, fx, fz, 7.2, 3.6, 6.1, 7.2, seg=8)
    m.frustum("timber", fx, fz, 3.4, 3.4, 7.2, 8.0, seg=8)
    half_dome(m, lead, fx, fz, 8.0, 3.4, 2.6, seg=12, rings=4)
    finial_ball(m, fx, 10.5, fz, 1.3)
    # The clock tower on the north-west range: iron posts and braces, a floor, the clock's faces and a small cap.
    tz, h0 = sz1, low
    for y0, y1, r in ((h0, h0 + 4.6, 2.1), (h0 + 4.6, h0 + 8.0, 1.8)):
        for sx in (-1, 1):
            for s in (-1, 1):
                m.beam("copper_green", (x + sx * r, y0, tz + s * r), (x + sx * r, y1, tz + s * r), 0.35)
                m.beam("iron", (x + sx * r, y0, tz - s * r), (x + sx * r, y1, tz + s * r), 0.14)
                m.beam("iron", (x - s * r, y0, tz + sx * r), (x + s * r, y1, tz + sx * r), 0.14)
        m.cbox("copper_green", x, tz, 2 * r + 0.9, 2 * r + 0.9, y1 - 0.3, y1)
    m.cbox("render_sage", x, tz, 2.8, 2.8, h0 + 4.6, h0 + 7.7)
    for fr in ((x, tz + 1.4, 1, 0, 0, 1), (x, tz - 1.4, 1, 0, 0, -1), (x + 1.4, tz, 0, 1, 1, 0), (x - 1.4, tz, 0, 1, -1, 0)):
        on_wall(m, "trim_white", fr, [(1.05 * math.cos(math.pi * j / 6), h0 + 6.2 + 1.05 * math.sin(math.pi * j / 6)) for j in range(12)], -0.05, 0.12)
        on_wall(m, "iron", fr, [(-0.06, h0 + 6.2), (0.06, h0 + 6.2), (0.06, h0 + 7.0), (-0.06, h0 + 7.0)], 0.0, 0.18)
        on_wall(m, "iron", fr, [(0.0, h0 + 6.14), (0.6, h0 + 6.14), (0.6, h0 + 6.26), (0.0, h0 + 6.26)], 0.0, 0.18)
    m.frustum("copper_green", x, tz, 1.9, 1.7, h0 + 8.0, h0 + 9.0, seg=8)
    half_dome(m, "copper_green", x, tz, h0 + 9.0, 1.8, 1.6, seg=8, rings=4)
    finial_ball(m, x, h0 + 10.5, tz, 1.3)
    # The two pencil minarets: a square foot to the hall's roof, the slender shaft, two balconies and a lead cone.
    for px, pz in ALI_MINARETS:
        m.cbox(stone, px, pz, 5.1, 5.1, 0.0, roof + 1.2)
        m.cbox(trim, px, pz, 5.5, 5.5, roof + 0.6, roof + 1.26)
        m.frustum(stone, px, pz, 2.5, 1.95, roof + 1.2, roof + 4.0, seg=12)
        cone = 54.0 * ALI_M
        lo_b, hi_b = 44.0, 57.5                                # estimated: the balconies' floors
        for y0, y1, r0, r1 in ((roof + 4.0, lo_b, 1.95, 1.85), (lo_b, hi_b, 1.7, 1.6), (hi_b, cone, 1.45, 1.4)):
            m.frustum(stone, px, pz, r0, r1, y0, y1, seg=12)
        for y, r in ((lo_b, 1.85), (hi_b, 1.6)):
            m.frustum(trim, px, pz, r, 2.8, y - 1.3, y, seg=12)
            m.frustum(alabaster, px, pz, 2.8, 2.8, y, y + 1.1, seg=12)
        m.frustum(trim, px, pz, 1.7, 1.7, cone - 0.5, cone, seg=12)
        m.frustum(lead, px, pz, 1.75, 0.12, cone, ALI_H - 1.6, seg=12)
        finial_ball(m, px, ALI_H - 1.7, pz, 1.7)


def finial_ball(m, x, y, z, h):
    """The gilt rod and ball on a dome, from y to y + h."""
    m.frustum("yellow_paint", x, z, 0.07 * math.sqrt(h), 0.0, y, y + h, seg=4)
    m.ellipsoid("yellow_paint", x, y + h * 0.45, z, h * 0.13, h * 0.13, h * 0.13, seg=6, rings=4)


def ali_build(m):
    ali_real(m)
    finish(m, ALI_ID)


ALI_LAT2, ALI_LON2 = origin_at(ali_build, ALI_ID, ALI_LAT, ALI_LON, ALI_HEADING)


@landmark(
    ALI_ID, "Muhammad Ali Mosque",
    "The mosque Muhammad Ali Pasha built on Cairo's Citadel in the Ottoman style, finished in 1848: a great dome among half "
    "domes, 52 m high, two pencil minarets of 82 m, and an arcaded courtyard with a fountain and an iron clock tower that "
    "came from France.",
    "Muhammad Ali Mosque",
    dict(latitude=ALI_LAT2, longitude=ALI_LON2, heading_deg=ALI_HEADING, osm="relation/446128"),
    storeys=2, jobs=40, basement_levels=0, depth_m=4.0)
def muhammad_ali_mosque(m):
    ali_build(m)


EXTRA[ALI_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 5000", "open = 8", "close = 17", 'days = "daily"',
    "ticket = 10", "stay = 60", "outdoor = false", 'owner = "state"'])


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
