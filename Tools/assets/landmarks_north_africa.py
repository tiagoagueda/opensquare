#!/usr/bin/env python3
"""Generates the base game's landmarks of North Africa (Egypt, Morocco and Algeria have their own packs).

    python3 Tools/assets/landmarks_north_africa.py [--list]

core.landmarks-north-africa: unique landmarks that stand for real structures in North Africa outside Egypt
(core.landmarks-eg), Morocco (core.landmarks-ma) and Algeria (core.landmarks-dz): in Sudan, Libya and Mauritania, each
placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a map made from that
place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entry 305, issue #918, and entries 301, 302 and 306, issue #1586). One pack
for the region, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the
figures below, never traced from drawings or photographs. The Hassan II and
Koutoubia mosques were in this pack before; they moved, under the same asset ids, to core.landmarks-ma when Morocco
reached three entries.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026, those of Libya and Mauritania on 23 December 2026; "estimated" is chosen here for the model and is
in neither source; "stylised" is the model's simplification):

- Pyramids of Meroë, Begrawiya, Sudan. Wikidata Q456939 gives no height, size or date (nor does OSM: the date is left
  out). OSM way 313649889 (historic=archaeological_site, tourism=attraction, UNESCO site 1336) is the
  site's outline, about 683 by 463 m; inside it OSM maps 38 small square buildings, ten of them tagged
  historic=tomb, tomb=pyramid, the others building=yes of the same shape among them: the model draws all 38 from their
  OSM footprints (4.8 to 18.3 m a side, each set at its own angle), in their places. Heights: no pyramid's own height
  is sourced. No footprint carries a ruins, ruins:* or height tag (all 38 read with the OSM
  API); Wikidata has items for two of them (Q71990802, Pyramid XI, and Q71990805, Pyramid XIX) without a height, and
  OSM does not say which footprint is which (only way 391101936 carries a name, name:pl "Król Natakamani", no number).
  Surveys sought on 8 December 2026, none with a height per pyramid that could be read: F. W. Hinkel, "The Royal
  Pyramids of Meroe. Architecture, Construction and Reconstruction of a Sacred Landscape", Sudan & Nubia 4 (2000),
  gives proportions and building method but no table of heights; A. Riedel et al., "The Qatari Mission for the
  Pyramids of Sudan ... 2015/2016", Sudan & Nubia 20 (2016), describes 3D surveys of single pyramids but gives no
  heights; D. Dunham, The Royal Cemeteries of Kush IV (1957) and V (1963), are not freely available; Hinkel's plans in
  the DAI archive are by appointment. Two figures for the whole group are sourced, from Sudan's documents on the World
  Heritage site (whc.unesco.org/en/list/1336/documents): the nomination text (document 168998) says that most of the
  pyramids stand to half their original height, their summits demolished; the State Party's state of conservation
  report of 2019 (document 219108) says their inclinations are about 70 degrees and that they measured up to 30 m
  high. So per pyramid: OSM ways 193240932 to 193240939, 391101936, 391101937 and 477145568 to 477145595 (38),
  Begrawiya numbers not matched; each is drawn as the whole pyramid its footprint would carry at 70 degrees, most cut at
  half that height (the group's sourced figures; each pyramid's own height is derived from them, not surveyed): the
  largest, 18.3 m a side, stands 12.5 m. Since #1682 they have their stepped courses and, but for the ruins, their offering
  chapels with pylons on the east sides (de.wikipedia, "Pyramiden von Meroe": stepped faces, chapels of one or two rooms behind a
  pylon; Ferlini took the tops off in 1834; F. W. Hinkel put some up again), and are not all alike. Estimated: which twelve are
  mounds (36 % of the height), which five stand to 78 % and which five are restored, plastered and nearly whole; the chapels' size. The origin is the middle of the drawn pyramids' bounds, +Z north (heading 0); the
  layout is not symmetric, so the model is drawn in real axes and mirrored. Stylised: some 0.85 m a course, no reliefs, no ground; one footprint just outside the site's outline
  (way 477145565) is left out. The attraction (outdoor, its ticket, hours and capacity) is estimated.
- South Cemetery of Meroë (#1682), the second piece of that site, some 400 m to the south. OSM does not map its pyramids: the
  places of the twelve drawn and of six mounds are read off an aerial photograph, a few metres' estimate, and so are their turn
  (14 degrees) and states. The sides, 6.5 to 10.45 m, are the range published for its numbered pyramids (de.wikipedia, "Pyramiden
  von Meroe"; which pyramid has which is estimated from the photograph); it was a burial ground from about 580 BC and the kings' from
  about 280 to 250 BC (same). At least 24 pyramids are counted there, most of them no more than a trace.
  Left out: the west cemetery, 500 m away, some 80 graves of the nobility, now rubble.
- Arch of Septimius Severus, Leptis Magna, Libya (about AD 203: Wikipedia; put together again from its fallen stones in
  the 20th century). Wikidata Q3621792 gives no height, size or date. OSM way 893077486 (building=roof,
  historic=monument) is its outline, 11.8 by 11.1 m, the sides at bearings 51 and 141 degrees; the arch stands over the
  crossing of the city's two main streets and has four like fronts, so the heading, 231 (towards those who come in from
  the south-west), is a choice. No source gives a height: 13.4 m is estimated from its proportions, and so are the
  openings (4.2 m wide, 7 m high) and the attic. Stylised: one free column and one half of the broken pediment on each
  side of every opening, plain panels where the reliefs are, the flat vault inside, a low roof.
- Red Castle (Assaraya al-Hamra), Tripoli, Libya. Wikidata Q11283904 gives no height, size or date. OSM way 100827834
  (historic=castle) is the outline, about 162 by 156 m, and seven building parts inside it (ways 477614692, 477614693,
  477614696, 477614698, 477614699, 477614704 and 477614706, without heights) are the ranges round its courts: the model
  draws all of them. The outer walls run at bearings 36 and 126 degrees; the front (heading 126.4) is the south-east
  side. The height, 21 m, is from The Libya Observer ("Red Castle of Tripoli", which also gives the sides as 115, 90, 130
  and 140 m). Estimated: how that height is shared out (the ramparts 12.2 m to the parapet, the ranges 16 to 21 m).
  Stylised: the sloping foot of the walls, the battlements, the gate, the windows and arcades, the colour (reddish
  ramparts, ochre ranges), the two low white domes, and the courts' trees and fountain, which no source places. It is a museum (OSM node 1108492326, tourism=museum): the attraction's capacity and stay are
  estimated; no hours or ticket are given.
- Chinguetti Mosque, Mauritania (13th or 14th century: Wikipedia). Wikidata Q2667425 gives no height, size or date, and a
  rounded coordinate (20.46333, -12.36667) that falls in the new town, 1 km north of the mosque; OSM way 312611332
  ("Mosquee de la vieille ville", amenity=place_of_worship) is the building in the old town and the place used. It gives
  the plan: the prayer hall, 31 by 10.2 m along bearing 10 degrees, the bay that projects into the court, the minaret at
  the court's south corner; way 224493188 is the walled court on its west side. The front (heading 280) is the court's
  side. The minaret's height, 12 m to the tips of the ostrich eggs, is the figure of plizio.com's page on the mosque, with
  no better source; estimated: the minaret 4.6 m square at its foot, the hall 3.4 m, the court's wall 1.5 m. Stylised: the
  courses of dry stone (bands), the triangular recesses, the stair to the roof, the arches of the court's front. The
  attraction (seen from outside: its capacity and stay) is estimated.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); the models are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-north-africa/
the same way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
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
SCRIPT = "landmarks_north_africa.py"

lowpoly.MATERIALS.update({
    "nubian_sandstone": (0.66, 0.47, 0.31, 0.0, 0.9),  # Meroe's pyramids: a warm brown stone, in two tones for its courses
    "nubian_dark": (0.55, 0.38, 0.25, 0.0, 0.9),
    "nubian_plaster": (0.86, 0.75, 0.58, 0.0, 0.9),    # the few put up again
    "nubian_shade": (0.24, 0.17, 0.12, 0.0, 0.95),     # a chapel's doorway
})

PACK_ID = "core.landmarks-north-africa"
PACK = dict(
    name="Landmarks of North Africa",
    description="Unique landmarks of North Africa (Sudan, Libya and Mauritania; Egypt, Morocco and Algeria have their own packs) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of North Africa, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes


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


# ---- shapes: walls with arched openings, blocks on any outline (as in landmarks_dz.py) ----------------------------

def slab(m, mat, poly, w0, w1, axis="z"):
    """A convex polygon of (u, y) corners, w0 to w1 thick along the axis: u is x for axis z, z for axis x."""
    n = len(poly)
    p = [((u, y, w) if axis == "z" else (w, y, u)) for w in (w0, w1) for u, y in poly]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def round_levels(y0, half, spring, n=5):
    """A round-headed opening as (height, half width) levels."""
    arc = [(spring + half * math.sin(math.pi / 2 * k / n), half * math.cos(math.pi / 2 * k / n)) for k in range(n)]
    return [(y0, half)] + arc + [(spring + half, 0.0)]


def arch_wall(m, mat, u0, u1, y1, uc, levels, w0, w1, axis="z"):
    """A wall u0 to u1, up to y1, round an opening centred on uc."""
    for (ya, ha), (yb, hb) in zip(levels, levels[1:]):
        slab(m, mat, [(u0, ya), (uc - ha, ya), (uc - hb, yb), (u0, yb)], w0, w1, axis)
        slab(m, mat, [(uc + ha, ya), (u1, ya), (u1, yb), (uc + hb, yb)], w0, w1, axis)
    slab(m, mat, [(u0, levels[-1][0]), (u1, levels[-1][0]), (u1, y1), (u0, y1)], w0, w1, axis)


def arch_panel(m, mat, uc, levels, w0, w1, axis="z"):
    """The opening itself as a panel (a door, a window)."""
    pts = [(uc + h, y) for y, h in levels] + [(uc - h, y) for y, h in reversed(levels) if h > 1e-9]
    slab(m, mat, pts, w0, w1, axis)


def arch_ring(m, mat, uc, yc, r0, r1, w0, w1, axis="z", a0=0.0, a1=180.0, n=10):
    """A band between two radii (an archivolt, a tiled band along a round gable)."""
    for k in range(n):
        a, b = (math.radians(a0 + (a1 - a0) * j / n) for j in (k, k + 1))
        slab(m, mat, [(uc + r * math.cos(t), yc + r * math.sin(t)) for r, t in ((r0, a), (r1, a), (r1, b), (r0, b))], w0, w1, axis)


def signed_area(pts):
    return math.fsum(a[0] * b[1] - b[0] * a[1] for a, b in zip(pts, pts[1:] + pts[:1])) / 2


def inset(pts, d):
    """The outline with every side moved in by d (out when negative); pts in either order."""
    k = 1.0 if signed_area(pts) > 0 else -1.0
    out = []
    n = len(pts)
    for i in range(n):
        a, b, c = pts[i - 1], pts[i], pts[(i + 1) % n]
        la, lb = math.dist(a, b), math.dist(b, c)
        na = (-(b[1] - a[1]) / la * k, (b[0] - a[0]) / la * k)
        nb = (-(c[1] - b[1]) / lb * k, (c[0] - b[0]) / lb * k)
        q = max(0.35, 1 + na[0] * nb[0] + na[1] * nb[1])           # a sharp corner moves at most about twice d
        out.append((b[0] + d * (na[0] + nb[0]) / q, b[1] + d * (na[1] + nb[1]) / q))
    return out


def triangles_of(pts):
    """Ear clipping: the outline's triangles, as corner triples."""
    ring = list(pts) if signed_area(pts) > 0 else list(reversed(pts))
    out = []

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    while len(ring) > 3:
        n = len(ring)
        for i in range(n):
            a, b, c = ring[i - 1], ring[i], ring[(i + 1) % n]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(p not in (a, b, c) and cross(a, b, p) >= -1e-9 and cross(b, c, p) >= -1e-9 and cross(c, a, p) >= -1e-9 for p in ring):
                continue
            out.append((a, b, c))
            del ring[i]
            break
        else:
            raise ValueError("the outline crosses itself")
    out.append(tuple(ring))
    return out


def block(m, mat, pts, y0, y1, batter=0.0, top=None):
    """A solid on any simple outline, its walls leaning in by `batter` towards the top (pts is the foot)."""
    up = inset(pts, batter) if batter else list(pts)
    k = 1.0 if signed_area(pts) > 0 else -1.0
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        a, b = pts[i], pts[j]
        ln = math.dist(a, b)
        inner = ((a[0] + b[0]) / 2 - (b[1] - a[1]) / ln * k * (batter + 1.0), (y0 + y1) / 2,
                 (a[1] + b[1]) / 2 + (b[0] - a[0]) / ln * k * (batter + 1.0))
        m.face(mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (up[j][0], y1, up[j][1]), (up[i][0], y1, up[i][1])], inner)
    for tri in triangles_of(up):
        c = (math.fsum(p[0] for p in tri) / 3, y1 - 1.0, math.fsum(p[1] for p in tri) / 3)
        m.face(top or mat, [(p[0], y1, p[1]) for p in tri], c)
    return up


def parapet(m, mat, pts, y0, y1, t):
    """A wall t thick just inside an outline."""
    inn = inset(pts, t)
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        poly_prism(m, mat, [pts[i], pts[j], inn[j], inn[i]], y0, y1)


def wall_boxes(m, mat, a, b, y0, y1, width, step, proud, margin=1.0, back=0.05):
    """Openings along the wall a to b (outward to its right), width wide every `step`, standing `proud` of it."""
    ln = math.dist(a, b)
    ux, uz = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
    n = int((ln - 2 * margin - width) // step) + 1
    if ln < 2 * margin + width:
        return
    s0 = ln / 2 - step * (n - 1) / 2
    for i in range(n):
        s = s0 + i * step
        q = [(a[0] + ux * (s + o * width / 2) + uz * d, a[1] + uz * (s + o * width / 2) - ux * d)
             for o, d in ((-1, -back), (1, -back), (1, proud), (-1, proud))]
        poly_prism(m, mat, q, y0, y1)


# =============================================================================
# Pyramids of Meroë, Sudan
# =============================================================================

MEROE_ID = "pyramids-of-meroe"
MEROE_SLOPE = 70.0             # degrees: the faces' slope (Sudan's 2019 state of conservation report, about 70)
MEROE_LEFT = 0.5               # the share still standing (the nomination text: most stand to half their height)
MEROE_LAT, MEROE_LON = 16.9367965, 33.7498899   # the site's outline (way 313649889): bounding box middle
# The pyramids' footprints inside the site, metres east (real x) and north (z) of that point (OSM ways 193240932 to
# 193240939, 391101936, 391101937 and 477145568 to 477145595).
MEROE_PYRAMIDS = [
    [(-50.4, 257.8), (-36.9, 252.6), (-41.9, 239.7), (-55.4, 244.9)],
    [(-134.2, 134.9), (-118.3, 130.3), (-122.6, 115.3), (-138.5, 119.8)],
    [(-91.1, 258.6), (-75.7, 252.6), (-81.3, 238.1), (-96.7, 244.0)],
    [(-128.0, 159.1), (-110.2, 156.1), (-113.3, 138.1), (-131.1, 141.0)],
    [(-97.7, 240.8), (-82.3, 234.9), (-87.9, 220.3), (-103.4, 226.3)],
    [(-105.4, 216.1), (-90.0, 210.2), (-95.7, 195.6), (-111.1, 201.6)],
    [(-137.0, 83.3), (-123.7, 85.2), (-121.7, 71.7), (-135.0, 69.8)],
    [(-108.4, 269.4), (-100.5, 271.6), (-98.4, 264.2), (-106.3, 262.0)],
    [(136.8, 292.6), (143.2, 286.8), (137.6, 280.6), (131.2, 286.5)],
    [(37.3, 258.2), (50.8, 253.0), (45.8, 240.1), (32.3, 245.3)],
    [(-88.8, 93.7), (-82.2, 91.1), (-84.8, 84.6), (-91.3, 87.2)],
    [(-148.3, 95.4), (-138.9, 93.9), (-140.2, 85.3), (-149.6, 86.7)],
    [(-142.1, 116.0), (-126.9, 111.3), (-131.3, 97.0), (-146.6, 101.7)],
    [(-96.3, 79.7), (-90.7, 79.3), (-91.2, 73.3), (-96.7, 73.6)],
    [(-85.8, 62.4), (-78.1, 62.2), (-78.3, 54.8), (-85.9, 54.9)],
    [(-71.4, 74.6), (-64.1, 72.4), (-66.2, 65.3), (-73.5, 67.4)],
    [(-62.8, 72.1), (-57.3, 70.1), (-59.4, 64.4), (-64.9, 66.4)],
    [(-64.2, 84.1), (-57.0, 80.8), (-60.2, 74.0), (-67.3, 77.3)],
    [(-66.2, 96.1), (-59.8, 92.8), (-62.9, 86.6), (-69.3, 89.9)],
    [(-60.5, 105.4), (-52.4, 102.7), (-54.9, 95.3), (-63.0, 98.0)],
    [(-32.3, 116.6), (-26.8, 113.7), (-30.0, 107.8), (-35.4, 110.8)],
    [(-45.9, 125.2), (-39.2, 122.0), (-42.9, 114.2), (-49.6, 117.3)],
    [(-51.0, 139.4), (-44.7, 136.7), (-47.6, 130.1), (-53.8, 132.8)],
    [(-42.9, 156.3), (-36.1, 153.4), (-39.3, 146.0), (-46.0, 148.9)],
    [(-61.5, 174.0), (-53.3, 168.6), (-58.1, 161.2), (-66.4, 166.6)],
    [(-65.1, 163.1), (-59.5, 159.7), (-62.7, 154.7), (-68.2, 158.1)],
    [(-62.1, 155.0), (-55.5, 150.7), (-60.1, 143.5), (-66.8, 147.9)],
    [(-82.9, 156.4), (-75.2, 154.3), (-77.5, 146.0), (-85.2, 148.2)],
    [(-78.8, 196.4), (-73.6, 194.1), (-75.6, 189.7), (-80.7, 192.0)],
    [(-82.0, 187.2), (-77.2, 185.0), (-80.2, 178.5), (-85.1, 180.8)],
    [(-95.0, 175.5), (-87.5, 172.4), (-90.4, 165.2), (-98.0, 168.4)],
    [(-110.0, 194.3), (-99.4, 189.9), (-103.9, 179.4), (-114.4, 183.8)],
    [(-118.3, 182.3), (-107.8, 177.7), (-112.7, 166.7), (-123.1, 171.4)],
    [(-109.5, 44.1), (-100.4, 42.2), (-102.4, 33.1), (-111.5, 35.1)],
    [(-131.2, 51.9), (-121.0, 54.4), (-118.1, 43.1), (-128.4, 40.5)],
    [(-124.4, 65.8), (-115.8, 68.1), (-113.6, 59.8), (-122.2, 57.5)],
    [(145.0, 290.9), (149.0, 295.2), (153.3, 291.2), (149.2, 286.9)],
    [(-108.9, 282.3), (-101.9, 283.8), (-100.5, 277.6), (-107.5, 276.0)],
]


# How each pyramid stands, by its place in the list above: "half" (cut at half its height, as most are), "ruin" (crumbled to a
# mound), "tall" (its courses to four fifths), "restored" (put up again and plastered). Which are which is estimated.
MEROE_STATE = {0: "ruin", 7: "ruin", 8: "ruin", 9: "ruin", 10: "ruin", 13: "ruin", 16: "ruin", 20: "ruin", 28: "ruin", 29: "ruin",
               36: "ruin", 37: "ruin",
               14: "tall", 18: "tall", 24: "tall", 26: "tall", 30: "tall",
               15: "restored", 19: "restored", 21: "restored", 23: "restored", 27: "restored"}
MEROE_LAYERS = ("nubian_sandstone", "nubian_dark")
MEROE_NO_CHAPEL = {8, 36}      # the two that stand apart in the north-east


def scaled(quad, f, dx=0.0, dz=0.0):
    cx, cz = math.fsum(p[0] for p in quad) / 4, math.fsum(p[1] for p in quad) / 4
    return [(cx + dx + (x - cx) * f, cz + dz + (z - cz) * f) for x, z in quad]


def frustum_of(m, mat, low, high, y0, y1):
    pts = [(x, y0, z) for x, z in low] + [(x, y1, z) for x, z in high]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def meroe_height(quad):
    """The apex's height a whole pyramid on this footprint would reach: half its mean side at the faces' slope."""
    side = math.fsum(math.dist(quad[i], quad[(i + 1) % 4]) for i in range(4)) / 4
    return side / 2 * math.tan(math.radians(MEROE_SLOPE))


def east_side(quad):
    """The middle of the footprint's most eastern side, the unit vector out of it, one along it, and its length."""
    cx, cz = math.fsum(p[0] for p in quad) / 4, math.fsum(p[1] for p in quad) / 4
    best = None
    for i in range(4):
        a, b = quad[i], quad[(i + 1) % 4]
        ln = math.dist(a, b)
        mx, mz = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
        ux, uz = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
        ox, oz = uz, -ux
        if ox * (mx - cx) + oz * (mz - cz) < 0:
            ox, oz = -ox, -oz
        if best is None or ox > best[2]:
            best = (mx, mz, ox, oz, ux, uz, ln)
    return best


def chapel_foot(quad):
    """The ground a chapel and its pylon take: its four corners."""
    mx, mz, ox, oz, ux, uz, s = east_side(quad)
    return [(mx + ux * a * s + ox * d * s, mz + uz * a * s + oz * d * s) for a, d in ((-0.31, 0.0), (0.31, 0.0), (0.31, 0.6), (-0.31, 0.6))]


def apart(p, q):
    """Whether two convex outlines have a line between them."""
    for ring in (p, q):
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]
            nx, nz = b[1] - a[1], a[0] - b[0]
            u, v = [x * nx + z * nz for x, z in p], [x * nx + z * nz for x, z in q]
            if max(u) <= min(v) or max(v) <= min(u):
                return True
    return False


def meroe_chapel(m, quad, mat, whole):
    """The offering chapel on the east side: a small room against the pyramid behind a pylon of two towers and a door."""
    mx, mz, ox, oz, ux, uz, s = east_side(quad)

    def part(material, a0, a1, d0, d1, y0, y1, lean=0.0):
        low = [(a0, d0), (a1, d0), (a1, d1), (a0, d1)]
        high = [(a0 + lean, d0), (a1 - lean, d0), (a1 - lean, d1 - lean), (a0 + lean, d1 - lean)]
        at = [[(mx + ux * a * s + ox * d * s, mz + uz * a * s + oz * d * s) for a, d in ring] for ring in (low, high)]
        frustum_of(m, material, at[0], at[1], y0, y1)

    h = 0.30 * s if whole else 0.20 * s
    part(mat, -0.19, 0.19, -0.12, 0.44, 0.0, h)                           # the room, its back inside the pyramid's foot
    if not whole:                                                         # walls only: the pylon's stumps
        part(mat, -0.31, -0.08, 0.44, 0.58, 0.0, 0.16 * s)
        part(mat, 0.08, 0.31, 0.44, 0.58, 0.0, 0.24 * s)
        part("nubian_shade", -0.08, 0.08, 0.40, 0.46, 0.0, 0.15 * s)
        return
    for a0, a1 in ((-0.31, -0.08), (0.08, 0.31)):
        part(mat, a0, a1, 0.44, 0.58, 0.0, 0.42 * s, 0.02)
    part("nubian_shade", -0.08, 0.08, 0.42, 0.47, 0.0, 0.24 * s)
    part(mat, -0.08, 0.08, 0.44, 0.55, 0.24 * s, 0.31 * s)                # the lintel


def meroe_pyramid(m, quad, state, turn):
    """One pyramid on its footprint."""
    full = meroe_height(quad)
    if state == "restored":                                               # plastered smooth on a plinth, up to its small platform
        plinth = round(0.05 * full, 2)
        frustum_of(m, "render_ochre", quad, quad, 0.0, plinth)
        low, f = scaled(quad, 0.96), 0.86
        y1 = round(plinth + (full - plinth) * f, 2)
        frustum_of(m, "nubian_plaster", low, scaled(low, 1.0 - f), plinth, y1)
        return
    share = {"half": MEROE_LEFT, "tall": 0.78, "ruin": 0.36}[state]
    top = round(full * share, 2)
    n = max(3, int(round(top / 0.85)))
    for k in range(n):
        y0, y1 = top * k / n, top * (k + 1) / n
        f = 1.0 - y0 / full
        dx = dz = 0.0
        if state == "ruin" and k >= n - 2:                                # its last courses broken away to one side
            f *= 0.80 if k == n - 2 else 0.55
            a = math.radians(90.0 * turn + 35.0)
            dx, dz = 0.09 * full * share * math.cos(a), 0.09 * full * share * math.sin(a)
        q = scaled(quad, f, dx, dz)
        frustum_of(m, MEROE_LAYERS[(k + turn) % 2], q, q, y0, y1)
    if state == "ruin":                                                   # and lying at its foot
        cx, cz = math.fsum(p[0] for p in quad) / 4, math.fsum(p[1] for p in quad) / 4
        r = 0.17 * full
        a, b = quad[(turn + 1) % 4], quad[(turn + 2) % 4]
        x, z = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
        m.frustum(MEROE_LAYERS[turn % 2], x + (cx - x) * 0.12, z + (cz - z) * 0.12, r, r * 0.3, 0.0, r * 0.6, seg=7)


def meroe_cemetery(m, quads, states, bare=()):
    for k, quad in enumerate(quads):
        state = states.get(k, "half")
        meroe_pyramid(m, quad, state, k)
        foot = chapel_foot(quad)
        if state == "ruin" or k in bare or not all(apart(foot, q) for j, q in enumerate(quads) if j != k):
            continue
        if not all(apart(foot, chapel_foot(q)) for j, q in enumerate(quads) if j < k):
            continue
        meroe_chapel(m, quad, "render_ochre" if state == "restored" else "nubian_dark", state != "half" or k % 3 == 0)


def meroe_real(m):
    meroe_cemetery(m, MEROE_PYRAMIDS, MEROE_STATE, MEROE_NO_CHAPEL)


# The south cemetery, some 400 m to the south across the wadi, older and more ruined. OSM does not map its pyramids: places (metres
# east and north of MEROE_SOUTH) read off an aerial photograph, a few metres' estimate; sides 6.5 to 10.5 m as published.
MEROE_SOUTH_ID = "pyramids-of-meroe-south"
MEROE_SOUTH = (16.93455, 33.75105)
MEROE_SOUTH_AT = [                     # east, north, side, state
    (14.0, 15.0, 10.45, "half"), (30.0, 17.0, 9.0, "half"), (8.0, -15.0, 7.65, "tall"), (-10.0, -3.0, 7.5, "restored"),
    (42.0, 8.0, 6.6, "ruin"), (47.0, 31.0, 6.65, "tall"), (57.0, 43.0, 6.5, "half"), (66.0, 30.0, 7.5, "ruin"),
    (70.0, 46.0, 7.5, "half"), (81.0, 53.0, 6.6, "ruin"), (-28.0, -46.0, 7.5, "half"), (-28.0, -83.0, 6.6, "ruin")]
MEROE_SOUTH_TURN = 14.0                # degrees: about how they are turned, their chapels to the east-south-east
MEROE_MOUNDS = [(-76.0, 82.0, 4.4), (-66.0, 74.0, 4.0), (-61.0, 62.0, 3.6), (-42.0, 77.0, 3.8), (-10.0, 88.0, 3.4), (24.0, 52.0, 3.2)]


def meroe_south_real(m):
    a = math.radians(MEROE_SOUTH_TURN)
    c, s = math.cos(a), math.sin(a)
    quads = [[(x + (u * c + v * s) * d / 2, z + (v * c - u * s) * d / 2) for u, v in ((-1, 1), (1, 1), (1, -1), (-1, -1))]
             for x, z, d, _ in MEROE_SOUTH_AT]
    meroe_cemetery(m, quads, {k: p[3] for k, p in enumerate(MEROE_SOUTH_AT)})
    for k, (x, z, r) in enumerate(MEROE_MOUNDS):                          # graves under heaps of stones
        m.frustum(MEROE_LAYERS[k % 2], x, z, r, r * 0.45, 0.0, r * 0.32, seg=9)


def meroe_south_build(m):
    meroe_south_real(m)
    finish(m, MEROE_SOUTH_ID)


def meroe_build(m):
    meroe_real(m)
    finish(m, MEROE_ID)


MEROE_LAT2, MEROE_LON2 = origin_at(meroe_build, MEROE_ID, MEROE_LAT, MEROE_LON, 0.0)


@landmark(
    MEROE_ID, "Pyramids of Meroë",
    "The royal pyramids of Meroë in Sudan, part of the World Heritage site of the Island of Meroë: some forty small, "
    "steep pyramids in the desert, the largest about 18 m a side, with offering chapels on their east sides. Most lost their "
    "tops to a treasure hunter in 1834; a few have been put up again.",
    "Pyramids of Meroë",
    dict(latitude=MEROE_LAT2, longitude=MEROE_LON2, heading_deg=0.0, osm="way/313649889"),
    storeys=1, jobs=10, basement_levels=0, depth_m=3.0)
def pyramids_of_meroe(m):
    meroe_build(m)


EXTRA[MEROE_ID] = attraction([                     # the site is one attraction, on the terms of the piece with the most points
    'kind = "landmark"', "points = 235", "capacity = 1000", "open = 7", "close = 18", 'days = "daily"',
    "ticket = 10", "stay = 90", "outdoor = true"])

MEROE_SOUTH_LAT2, MEROE_SOUTH_LON2 = origin_at(meroe_south_build, MEROE_SOUTH_ID, *MEROE_SOUTH, 0.0)


@landmark(
    MEROE_SOUTH_ID, "South Cemetery of Meroë",
    "The older royal cemetery of Meroë, across the valley from the northern one: a dozen small pyramids, the first kings' of "
    "the 3rd century BC among them, most of them ruined, beside graves under heaps of stones.",
    "South Cemetery of Meroe",
    dict(latitude=MEROE_SOUTH_LAT2, longitude=MEROE_SOUTH_LON2, heading_deg=0.0, osm="way/313649889"),
    storeys=1, jobs=0, basement_levels=0, depth_m=3.0)
def pyramids_of_meroe_south(m):
    meroe_south_build(m)


EXTRA[MEROE_SOUTH_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 150", "open = 7", "close = 18", 'days = "daily"',
    "ticket = 10", "stay = 30", "outdoor = true"])

PACK["sites"] = {
    MEROE_ID: {
        "name": "Pyramids of Meroë", "real_name": "Pyramids of Meroë", "main": MEROE_ID,
        "description": "The royal cemeteries of Meroë in Sudan as one landmark: some forty steep little pyramids on the northern ridge and the older, more ruined ones on the southern.",
        "pieces": [MEROE_ID, MEROE_SOUTH_ID],
        "ground": "pads"}}


# =============================================================================
# Arch of Septimius Severus, Leptis Magna
# =============================================================================

LS_ID = "arch-of-septimius-severus-leptis-magna"
LS_LAT, LS_LON = 32.63563, 14.28915    # a point under the arch; the plan is drawn about it
LS_HEADING = 231.0                     # one of the four like fronts, towards the south-west (OSM's sides: 51 and 141)
LS_XC, LS_ZC = 0.15, -0.6              # the outline's middle (way 893077486), metres right and forward of that point
LS_HX, LS_HZ = 5.55, 5.9               # its half sides
LS_H = 13.4                            # estimate, as all heights below


def leptis_real(m):
    stone, carved, shade = "render_cream", "brick_yellow", "render_ochre"
    xc, zc = LS_XC, LS_ZC
    for k in range(3):                                      # the steps the piers stand on
        m.cbox(shade if k % 2 else carved, xc, zc, 2 * (LS_HX - 0.12 * k), 2 * (LS_HZ - 0.12 * k), 0.15 * k, 0.15 * (k + 1))
    y0 = 0.45
    bx, bz = LS_HX - 1.0, LS_HZ - 1.0                       # the body behind the columns
    lv = round_levels(y0, 2.1, 4.9, 7)
    for s in (-1, 1):
        a, b = sorted((zc + s * (bz - 2.3), zc + s * bz))
        arch_wall(m, stone, xc - bx, xc + bx, 8.7, xc, lv, a, b)
        a, b = sorted((xc + s * (bx - 2.3), xc + s * bx))
        arch_wall(m, stone, zc - bz + 2.3, zc + bz - 2.3, 8.7, zc, lv, a, b, axis="x")
    m.box(shade, xc - bx + 2.3, xc + bx - 2.3, 7.7, 8.7, zc - bz + 2.3, zc + bz - 2.3)      # the vault, flat
    # Entablature, attic and roof.
    for y, y1, out, mat in ((8.7, 9.15, 0.12, stone), (9.15, 9.6, 0.06, carved), (9.6, 9.95, 0.42, stone)):
        m.cbox(mat, xc, zc, 2 * (bx + out), 2 * (bz + out), y, y1)
    ax, az = bx - 0.4, bz - 0.4
    m.cbox(stone, xc, zc, 2 * (ax + 0.12), 2 * (az + 0.12), 9.95, 10.4)
    m.cbox(stone, xc, zc, 2 * ax, 2 * az, 10.4, 12.6)
    m.cbox(stone, xc, zc, 2 * (ax + 0.15), 2 * (az + 0.15), 12.6, 12.85)
    m.cbox(stone, xc, zc, 2 * (ax + 0.32), 2 * (az + 0.32), 12.85, 13.1)
    m.pyramid_roof("paving", xc - ax - 0.32, xc + ax + 0.32, zc - az - 0.32, zc + az + 0.32, 13.1, LS_H - 13.1)

    for axis, uc, wc, U, B in (("z", xc, zc, bx, bz), ("x", zc, xc, bz, bx)):
        for s in (-1, 1):
            def bx3(mat, u0, u1, ya, yb, w0, w1):
                a, b = sorted((wc + s * w0, wc + s * w1))
                if axis == "z":
                    m.box(mat, uc + u0, uc + u1, ya, yb, a, b)
                else:
                    m.box(mat, a, b, ya, yb, uc + u0, uc + u1)

            def ring(mat, r0, r1, w0, w1):
                a, b = sorted((wc + s * w0, wc + s * w1))
                arch_ring(m, mat, uc, 4.9, r0, r1, a, b, axis=axis, n=12)

            def post(mat, u, w, r0, r1, ya, yb, seg):
                if axis == "z":
                    m.frustum(mat, uc + u, wc + s * w, r0, r1, ya, yb, seg=seg)
                else:
                    m.frustum(mat, wc + s * w, uc + u, r0, r1, ya, yb, seg=seg)

            ring(carved, 2.1, 2.55, B - 0.05, B + 0.14)
            ring(stone, 2.55, 2.7, B - 0.05, B + 0.22)
            bx3(carved, -0.32, 0.32, 6.85, 7.75, B - 0.05, B + 0.3)                         # the keystone
            for t in (-1, 1):
                def pair(mat, u0, u1, ya, yb, w0, w1):
                    a, b = sorted((t * u0, t * u1))
                    bx3(mat, a, b, ya, yb, w0, w1)

                # The jamb's pilaster and the corner's, carved with vines, on their bases, with their capitals.
                pair(carved, 2.1, 2.55, y0, 4.6, B - 0.05, B + 0.12)
                pair(stone, 2.05, 2.65, 4.6, 4.9, B - 0.05, B + 0.25)
                pair(stone, U - 0.95, U + 0.12, y0, 1.7, B - 0.05, B + 0.25)
                pair(carved, U - 0.85, U + 0.04, 1.7, 7.9, B - 0.05, B + 0.12)
                for k in range(8):
                    pair(shade, U - 0.62, U - 0.2, 2.05 + 0.72 * k, 2.45 + 0.72 * k, B + 0.1, B + 0.17)
                pair(stone, U - 0.98, U + 0.14, 7.9, 8.7, B - 0.05, B + 0.24)
                # The free column on its pedestal, its piece of entablature and half of the broken pediment.
                u = t * 3.1
                pair(stone, 2.62, 3.58, y0, 0.75, B - 0.05, B + 1.0)
                pair(carved, 2.7, 3.5, 0.75, 1.65, B - 0.05, B + 0.92)
                pair(stone, 2.62, 3.58, 1.65, 1.85, B - 0.05, B + 1.0)
                post(stone, u, B + 0.52, 0.42, 0.36, 1.85, 2.1, 12)
                post("concrete_light", u, B + 0.52, 0.34, 0.29, 2.1, 7.9, 12)
                post(stone, u, B + 0.52, 0.3, 0.5, 7.9, 8.5, 8)
                pair(stone, 2.65, 3.55, 8.5, 8.7, B, B + 0.98)
                pair(stone, 2.7, 3.5, 8.7, 9.6, B - 0.05, B + 0.9)
                pair(stone, 2.55, 3.65, 9.6, 9.95, B - 0.05, B + 1.0)
                pts = [(uc + t * a, y) for a, y in ((3.8, 9.95), (3.8, 10.25), (2.55, 11.95), (2.55, 9.95))]
                a, b = sorted((wc + s * (B - 0.5), wc + s * (B + 0.8)))
                slab(m, stone, pts, a, b, axis)
                pts = [(uc + t * a, y) for a, y in ((3.95, 10.1), (3.95, 10.35), (2.45, 12.4), (2.45, 12.1))]
                a, b = sorted((wc + s * (B - 0.5), wc + s * (B + 1.0)))
                slab(m, carved, pts, a, b, axis)
                # The victories beside the arch and the attic's reliefs, as plain raised panels.
                pts = [(uc + t * a, y) for a, y in ((2.62, 6.1), (2.62, 7.6), (1.0, 7.6))]
                a, b = sorted((wc + s * (B - 0.05), wc + s * (B + 0.09)))
                slab(m, carved, pts, a, b, axis)
                pair(carved, 0.15, 1.9, 10.65, 12.35, B - 0.45, B - 0.32)
                pair(shade, 0.45, 0.8, 10.75, 12.0, B - 0.34, B - 0.24)
                pair(shade, 1.2, 1.55, 10.75, 12.0, B - 0.34, B - 0.24)
                pair(carved, U - 1.1, U - 0.6, 10.65, 12.35, B - 0.45, B - 0.3)


def leptis_build(m):
    leptis_real(m)
    finish(m, LS_ID)


LS_LAT2, LS_LON2 = origin_at(leptis_build, LS_ID, LS_LAT, LS_LON, LS_HEADING)


@landmark(
    LS_ID, "Arch of Septimius Severus, Leptis Magna",
    "The four-way arch over the crossing of Leptis Magna's main streets, raised about AD 203 for the emperor born in the "
    "city: four like fronts, each with a round arch between free columns that carry the two halves of a broken pediment.",
    "Arch of Septimius Severus, Leptis Magna",
    dict(latitude=LS_LAT2, longitude=LS_LON2, heading_deg=LS_HEADING, osm="way/893077486"),
    storeys=1, jobs=3, basement_levels=0, depth_m=2.0)
def arch_of_septimius_severus(m):
    leptis_build(m)


EXTRA[LS_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1000", "stay = 20", "outdoor = true"])


# =============================================================================
# Red Castle, Tripoli
# =============================================================================

RC_ID = "red-castle-of-tripoli"
RC_LAT, RC_LON = 32.8961, 13.1804      # Wikidata; the plan is drawn about it
RC_HEADING = 126.4                     # the south-east front
RC_H = 21.0                            # The Libya Observer
# Metres right (real x: south-west) and forward (z: south-east) of that point (OSM way 100827834).
RC_OUTLINE = [
    (44.9, -82.0), (47.6, -65.5), (49.7, -65.8), (52.1, -52.7), (43.8, -50.1), (65.2, 43.0), (71.2, 41.6), (84.5, 74.3),
    (37.5, 71.6), (37.7, 61.6), (-12.9, 57.0), (-26.4, 60.1), (-26.2, 68.2), (-41.8, 69.1), (-52.3, 59.7), (-60.2, 62.0),
    (-65.6, 56.7), (-77.8, 51.9), (-74.2, 30.0), (-78.0, 24.4), (-71.3, 19.1), (-62.0, 1.3), (-61.0, -21.9), (-65.1, -21.9),
    (-64.8, -40.2), (-59.3, -40.9), (-58.7, -65.0), (-51.0, -65.7), (-51.0, -71.9), (-31.1, -73.2), (-30.9, -67.2),
    (-14.9, -68.0), (-14.8, -65.9), (8.3, -66.4), (8.5, -75.2)]
# The ranges inside: the way, its outline, its height to the parapet's top (estimates; the tallest is the castle's 21 m).
RC_PARTS = [
    ("477614693", [(20.7, 18.8), (17.6, 7.2), (6.6, 10.3), (5.8, 7.5), (3.7, 7.9), (4.2, 9.9), (-9.9, 12.6), (-6.3, 30.7), (6.8, 27.2), (5.8, 22.5)], 19.0),
    ("477614698", [(-11.8, -24.4), (-6.1, 6.9), (-0.8, 5.8), (-3.1, -5.7), (37.3, -16.3), (28.9, -44.9), (18.6, -42.6), (21.8, -25.8)], 17.0),
    ("477614696", [(37.3, -16.3), (-3.1, -5.7), (-0.4, 7.3), (30.0, -0.3), (34.4, 13.4), (39.6, 11.8), (42.9, 22.6), (2.3, 32.5), (6.4, 51.9), (56.1, 39.5), (51.5, 24.7), (50.3, 25.1)], 18.2),
    ("477614699", [(-36.7, -47.3), (-52.2, -46.2), (-52.7, -20.1), (-50.9, -20.1), (-46.3, 32.7), (-30.1, 31.3), (-28.7, 46.7), (-16.1, 46.0), (-16.6, 38.4), (-10.0, 38.2), (-13.0, -13.1), (-26.1, -11.9), (-26.9, -23.0), (-34.7, -22.6)], RC_H),
    ("477614706", [(10.7, -67.4), (10.8, -59.5), (-14.9, -59.5), (-15.1, -24.5), (21.8, -25.8), (18.6, -42.6), (37.2, -47.1), (34.0, -71.9)], 16.0),
    ("477614692", [(-14.9, -61.1), (-37.6, -59.8), (-34.7, -22.6), (-15.1, -24.5), (-14.9, -59.5)], 18.6),
    ("477614704", [(69.0, 47.8), (56.7, 52.5), (59.7, 58.6), (56.9, 59.1), (58.6, 61.9), (40.3, 60.4), (39.4, 69.9), (75.5, 72.2), (74.9, 70.0), (78.1, 69.6)], 17.6),
]
RC_WALK = 11.0                         # the ramparts' walk (estimate); the parapet 1.2 m more


def left_hand(pts):
    """The outline in the order wall_boxes() wants (outward to the right of each side)."""
    return list(pts) if signed_area(pts) > 0 else list(reversed(pts))


def battlements(m, mat, a, b, y, t=0.7, width=1.5, step=2.6):
    """Merlons along the inside of a wall's edge a to b."""
    wall_boxes(m, mat, a, b, y, y + 0.9, width, step, 0.0, margin=0.3, back=t)


def red_castle_real(m):
    red, ochre, pale, walk = "render_pink", "render_ochre", "whitewash", "paving"
    ring = left_hand(RC_OUTLINE)
    # The ramparts: a sloping foot, a string course, the wall, the parapet with its merlons.
    up = block(m, red, ring, 0.0, 6.4, 1.6)
    parapet(m, pale, inset(up, -0.18), 6.2, 6.55, 0.8)
    block(m, red, up, 6.4, RC_WALK, top=walk)
    parapet(m, red, up, RC_WALK - 0.1, RC_WALK + 0.55, 0.9)
    for a, b in zip(up, up[1:] + up[:1]):
        battlements(m, red, a, b, RC_WALK + 0.5, 0.88)
        wall_boxes(m, "concrete_dark", a, b, 8.4, 9.3, 0.9, 7.5, 0.04, margin=3.0)
    # The ranges round the courts, their windows, and white arcades on the longer court sides.
    for k, (way, pts, h) in enumerate(RC_PARTS):
        part = left_hand(pts)
        mat = (ochre, "render_cream", ochre, red, "render_cream", ochre, red)[k]
        block(m, mat, part, RC_WALK - 0.2, h - 0.9, top=walk)
        parapet(m, mat, part, h - 1.0, h - 0.45, 0.5)
        parapet(m, pale, inset(part, -0.12), h - 1.5, h - 1.2, 0.4)
        for a, b in zip(part, part[1:] + part[:1]):
            wall_boxes(m, mat, a, b, h - 0.5, h, 1.0, 2.0, 0.0, margin=0.3, back=0.48)
            wall_boxes(m, "window", a, b, RC_WALK + 1.3, RC_WALK + 3.0, 1.1, 3.6, 0.07, margin=1.4)
            wall_boxes(m, pale, a, b, RC_WALK + 3.0, RC_WALK + 3.25, 1.5, 3.6, 0.12, margin=1.2)
            if h > 18.5:
                wall_boxes(m, "window", a, b, RC_WALK + 5.0, RC_WALK + 6.3, 0.9, 3.6, 0.07, margin=1.5)
    # The court round the middle range: its paving, a fountain, trees; more trees on the terrace behind the front.
    court = [(-0.2, 7.5), (29.8, 0.0), (34.2, 13.6), (39.4, 12.1), (42.6, 22.4), (2.4, 32.2), (6.0, 50.0), (-9.8, 50.0), (-9.8, 7.5)]
    block(m, ochre, left_hand(court), RC_WALK - 0.2, RC_WALK + 0.07)
    m.frustum(pale, 26.5, 8.0, 2.0, 2.0, RC_WALK, RC_WALK + 0.7, seg=8)
    m.frustum("water", 26.5, 8.0, 1.7, 1.7, RC_WALK + 0.5, RC_WALK + 0.74, seg=8)
    m.frustum(pale, 26.5, 8.0, 0.25, 0.2, RC_WALK + 0.5, RC_WALK + 1.9, seg=6)
    for x, z, r in ((31.5, 17.5, 1.9), (25.5, 20.5, 1.7), (12.0, 7.8, 1.5), (-3.0, 38.0, 2.1), (-4.5, 45.0, 1.8), (18.0, 53.0, 1.9),
                    (27.0, 52.5, 2.1), (-56.0, 40.0, 2.0), (-62.0, 46.0, 1.8), (-54.0, 50.0, 2.2), (-38.0, 56.0, 1.9), (-22.0, 52.0, 1.8)):
        m.frustum("bark", x, z, 0.2, 0.15, RC_WALK, RC_WALK + 2.4, seg=6)
        m.ellipsoid("leaf_olive", x, RC_WALK + 3.2, z, r, 1.7, r, seg=8, rings=4)
    # A small white dome on the tallest range and one on the range at the back.
    for x, z, y in ((-32.0, 8.0, RC_H - 0.9), (-25.0, -42.0, 18.6 - 0.9)):
        m.cbox(pale, x, z, 6.0, 6.0, y - 0.1, y + 0.45)
        m.ellipsoid(pale, x, y + 0.45, z, 2.4, 0.45, 2.4, seg=12, rings=4)
    # The gate in the south-east front, between two pilasters under a round arch, and the steps up to it.
    a, b = (-12.9, 57.0), (37.7, 61.6)
    ln = math.dist(a, b)
    ux, uz = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln

    def at(s, d):
        return (a[0] + ux * s - uz * d, a[1] + uz * s + ux * d)

    def bar(mat, s0, s1, y0, y1, d0, d1):
        poly_prism(m, mat, [at(s0, d0), at(s1, d0), at(s1, d1), at(s0, d1)], y0, y1)

    mid = ln / 2
    bar(ochre, mid - 4.2, mid + 4.2, 0.0, 8.6, -2.0, 0.9)
    bar(pale, mid - 4.5, mid + 4.5, 8.6, 9.0, -2.0, 1.2)
    for t in (-1, 1):
        s0, s1 = sorted((mid + t * 3.0, mid + t * 3.7))
        bar(pale, s0, s1, 0.0, 8.6, 0.8, 1.15)
    lv = round_levels(0.0, 1.9, 4.4, 6)
    for (ya, ha), (yb, hb) in zip(lv, lv[1:]):
        bar("door", mid - (ha + hb) / 2, mid + (ha + hb) / 2, ya, yb, 0.8, 1.0)
        bar(pale, mid - (ha + hb) / 2 - 0.4, mid - (ha + hb) / 2, ya, yb + 0.05, 0.8, 1.1)
        bar(pale, mid + (ha + hb) / 2, mid + (ha + hb) / 2 + 0.4, ya, yb + 0.05, 0.8, 1.1)
    bar(pale, mid - 0.5, mid + 0.5, 6.2, 6.9, 0.8, 1.15)


def red_castle_build(m):
    red_castle_real(m)
    finish(m, RC_ID)


RC_LAT2, RC_LON2 = origin_at(red_castle_build, RC_ID, RC_LAT, RC_LON, RC_HEADING)


@landmark(
    RC_ID, "Red Castle of Tripoli",
    "Assaraya al-Hamra, the fortress at the corner of Tripoli's old town: sloping ramparts and bastions raised by the "
    "Spanish and the Knights of Saint John in the 16th century on far older walls, and inside them the ranges and courts "
    "the city's rulers built, a museum since 1919.",
    "Red Castle of Tripoli",
    dict(latitude=RC_LAT2, longitude=RC_LON2, heading_deg=RC_HEADING, osm="way/100827834"),
    storeys=4, jobs=60, basement_levels=0, depth_m=4.0)
def red_castle(m):
    red_castle_build(m)


EXTRA[RC_ID] = attraction([
    'kind = "museum"', 'points = "auto"', "capacity = 3000", "stay = 90", "outdoor = false"])


# =============================================================================
# Chinguetti Mosque, Mauritania
# =============================================================================

CM_ID = "chinguetti-mosque"
CM_LAT, CM_LON = 20.4548011, -12.3635751    # the middle of way 312611332's corners; the plan is drawn about it
CM_HEADING = 280.0                     # the front over the court
CM_H = 12.0                            # plizio.com: the minaret; to the tips of the eggs
CM_HALL_H = 3.4                        # estimate
# Metres right (real x: north) and forward (z: west) of that point (OSM).
CM_HALL = (-12.5, 18.5, -9.6, 0.6)
CM_BAY = (4.5, 8.6, 3.0)               # the bay that projects into the court
CM_MINARET = (-7.4, 1.6)               # its middle: way 312611332's south projection, 0.6 to 3.9 m forward
CM_COURT = [(-9.0, 3.9), (-9.2, 16.9), (-9.3, 24.2), (4.6, 30.1), (7.1, 30.2), (10.6, 27.8), (12.4, 22.0), (13.0, 18.7),
            (16.8, 18.6), (18.5, 0.6)]      # way 224493188: the court's wall
CM_STONES = ("wicker", "bark_plane", "wicker", "timber", "wicker", "bark_plane", "timber")    # the brown of the split stone


def chinguetti_real(m):
    clay, stone, dark = "render_ochre", "bark_plane", "timber_dark"
    x0, x1, z0, z1 = CM_HALL
    h = CM_HALL_H
    court = CM_COURT + [(-9.0, 0.6)]
    block(m, "brick_yellow", left_hand(court), 0.0, 0.08)                       # the sand of the court
    # The hall: dry stone behind and at the ends, the plastered front with its arches, the flat roof and its edge.
    m.box(stone, x0, x1, 0.0, h - 0.3, z0, z1 - 0.7)
    m.box(clay, x0 + 0.5, x1 - 0.5, h - 0.35, h - 0.25, z0 + 0.5, z1 - 0.6)
    for a, b, c, d in ((x0, x1, z0, z0 + 0.5), (x0, x0 + 0.5, z0 + 0.5, z1 - 0.7), (x1 - 0.5, x1, z0 + 0.5, z1 - 0.7)):
        m.box(stone, a, b, h - 0.3, h, c, d)
    for k in range(3):                                                          # courses of darker stone
        y = 0.55 + 0.9 * k
        m.box("timber", x0 - 0.04, x1 + 0.04, y, y + 0.16, z0 - 0.04, z1 - 0.75)
    arches = [(x0, -5.2, None), (-5.2, -0.6, -2.7), (-0.6, 4.6, 1.8), (8.5, 12.2, None), (12.2, x1, 15.3)]
    lv = round_levels(0.0, 0.85, 1.45, 5)
    for a, b, c in arches:
        if c is None:
            m.box(clay, a, b, 0.0, h, z1 - 0.7, z1)
        else:
            arch_wall(m, clay, a, b, h, c, lv, z1 - 0.7, z1)
            arch_panel(m, dark, c, lv, z1 - 0.72, z1 - 0.6)
        n = int((b - a) // 2.4)
        for k in range(n):                                                      # the roof's wooden spouts
            sx = a + (b - a) * (k + 0.5) / n
            m.box(dark, sx - 0.07, sx + 0.07, h - 0.55, h - 0.42, z1 - 0.1, z1 + 0.35)
    b0, b1, bz = CM_BAY
    bc = (b0 + b1) / 2
    m.box(clay, b0, b1, 0.0, h, z1 - 0.7, bz - 0.7)
    arch_wall(m, clay, b0, b1, h + 0.15, bc, lv, bz - 0.7, bz)
    arch_panel(m, dark, bc, lv, bz - 0.72, bz - 0.6)
    steps = 10                                                                  # the stair to the roof beside the bay
    for k in range(steps):
        m.box(clay, b1, b1 + 1.3, 0.0, (h - 0.25) * (k + 1) / steps, z1 + 3.3 - 0.33 * (k + 1), z1 + 3.3 - 0.33 * k)
    m.box(clay, b1 + 1.3, b1 + 1.55, 0.0, 1.0, z1, z1 + 3.0)

    # The minaret: courses of dry stone tapering to a corbelled band, four corner finials and the eggs.
    cx, cz = CM_MINARET
    n = 24
    y_neck, y_top = 8.5, 10.4

    def half(y):
        return 2.3 - 0.62 * y / y_neck

    for k in range(n):
        ya, yb = y_neck * k / n, y_neck * (k + 1) / n
        out = 0.05 if k % 2 else 0.0
        m.taper(CM_STONES[k % 7], 2 * (half(ya) + out), 2 * (half(yb) + out), ya, yb, cz - half(ya) - out, cz + half(ya) + out,
                cz - half(yb) - out, cz + half(yb) + out, cx=cx)
    w = half(y_neck)
    for y, y1, out, mat in ((y_neck, 8.7, 0.12, "timber"), (8.7, 8.9, 0.24, stone), (8.9, 9.25, 0.2, clay), (9.25, 9.45, 0.3, "timber"),
                            (9.45, 9.75, 0.24, stone), (9.75, 10.0, 0.26, "brick_yellow")):
        m.cbox(mat, cx, cz, 2 * (w + out), 2 * (w + out), y, y1)
    e = w + 0.24
    for s in (-1, 1):                                                           # the low parapet, a finial on each corner
        m.box(stone, cx - e, cx + e, 10.0, y_top, cz + s * (e - 0.2) - 0.2, cz + s * (e - 0.2) + 0.2)
        m.box(stone, cx + s * (e - 0.2) - 0.2, cx + s * (e - 0.2) + 0.2, 10.0, y_top, cz - e + 0.4, cz + e - 0.4)
        for t in (-1, 1):
            fx, fz = cx + s * (e - 0.34), cz + t * (e - 0.34)
            m.taper(stone, 0.68, 0.5, 10.0, 11.05, fz - 0.34, fz + 0.34, fz - 0.25, fz + 0.25, cx=fx)
            m.taper("timber", 0.5, 0.26, 11.05, 11.4, fz - 0.25, fz + 0.25, fz - 0.13, fz + 0.13, cx=fx)
            m.cbox("iron", fx, fz, 0.06, 0.06, 11.4, 11.65)
            m.ellipsoid("whitewash", fx, CM_H - 0.2, fz, 0.15, 0.2, 0.15, seg=8, rings=4)
    m.box(clay, cx - w, cx + w, 9.95, 10.05, cz - w, cz + w)
    m.frustum(clay, cx, cz, 0.5, 0.2, 10.05, 10.9, seg=8)
    m.cbox("iron", cx, cz, 0.06, 0.06, 10.9, 11.1)
    m.ellipsoid("whitewash", cx, 11.28, cz, 0.15, 0.2, 0.15, seg=8, rings=4)
    for y in (3.9, 6.2):                                                        # triangular recesses over small openings
        for s in (-1, 1):
            f = half(y) + 0.02
            a, b = sorted((cz + s * (f - 0.3), cz + s * (f + 0.07)))
            slab(m, dark, [(cx - 0.24, y + 0.75), (cx + 0.24, y + 0.75), (cx, y + 1.25)], a, b)
            m.box(dark, cx - 0.17, cx + 0.17, y, y + 0.45, a, b)
            a, b = sorted((cx + s * (f - 0.3), cx + s * (f + 0.07)))
            slab(m, dark, [(cz - 0.24, y + 0.75), (cz + 0.24, y + 0.75), (cz, y + 1.25)], a, b, axis="x")
            m.box(dark, a, b, y, y + 0.45, cz - 0.17, cz + 0.17)
    m.box(clay, cx - 1.7, cx + 2.2, 0.0, 2.7, cz + 1.9, cz + 2.75)              # the plastered porch of its door
    m.box(dark, cx + 0.2, cx + 1.1, 0.35, 2.1, cz + 2.7, cz + 2.8)
    for k in range(2):
        m.box(stone, cx - 0.3, cx + 1.6, 0.0, 0.35 - 0.17 * k, cz + 2.75 + 0.35 * k, cz + 3.1 + 0.35 * k)

    # The court's low wall of dry stone, open at the gate in its west side.
    for k, (a, b) in enumerate(zip(CM_COURT, CM_COURT[1:])):
        ln = math.dist(a, b)
        ux, uz = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
        cuts = [(0.0, ln)] if k != 2 else [(0.0, ln / 2 - 1.0), (ln / 2 + 1.0, ln)]
        for s0, s1 in cuts:
            q = [(a[0] + ux * s + uz * d, a[1] + uz * s - ux * d) for s, d in ((s0 - 0.3, -0.3), (s1 + 0.3, -0.3), (s1 + 0.3, 0.3), (s0 - 0.3, 0.3))]
            top = 1.5 - 0.02 * k                                                # a shade lower each time: no two tops in one plane
            poly_prism(m, stone, q, 0.0, top)
            q = [(a[0] + ux * s + uz * d, a[1] + uz * s - ux * d) for s, d in ((s0 - 0.33, -0.34), (s1 + 0.33, -0.34), (s1 + 0.33, 0.34), (s0 - 0.33, 0.34))]
            poly_prism(m, "timber", q, 0.62 - 0.01 * k, 0.8 - 0.01 * k)


def chinguetti_build(m):
    chinguetti_real(m)
    finish(m, CM_ID)


CM_LAT2, CM_LON2 = origin_at(chinguetti_build, CM_ID, CM_LAT, CM_LON, CM_HEADING)


@landmark(
    CM_ID, "Chinguetti Mosque",
    "The old mosque of Chinguetti, the caravan town in the Sahara of Mauritania, from the 13th or 14th century: a low "
    "hall and walled court of dry stone, and a square tapering minaret with ostrich eggs on its corner finials.",
    "Chinguetti Mosque",
    dict(latitude=CM_LAT2, longitude=CM_LON2, heading_deg=CM_HEADING, osm="way/312611332"),
    storeys=1, jobs=3, basement_levels=0, depth_m=2.0)
def chinguetti_mosque(m):
    chinguetti_build(m)


EXTRA[CM_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 500", "stay = 30", "outdoor = true"])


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
