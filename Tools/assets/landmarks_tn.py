#!/usr/bin/env python3
"""Generates the base game's landmarks of Tunisia.

    python3 Tools/assets/landmarks_tn.py [--list]

core.landmarks-tn: unique landmarks that stand for real structures in Tunisia, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries
233, 234, 299 and 300, issue #1586). One pack for the country, built as landmarks_ma.py is; the models are original and
stylised, true to the scale of the figures below, never traced from drawings or photographs.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read through its API, on
23 December 2026; "published" is a figure of the source named beside it; "estimated" is chosen here for the model and is in
no source read; "stylised" is the model's simplification):

- Great Mosque of Kairouan (founded 670). Wikidata Q1255269: 125 m long, 85 m wide, no height. OSM relation 1369784
  (building=mosque): its outer way 94481422, 73.6 by 127 m, its long sides running at bearing 148.7, and the courtyard
  (inner way 94481664), 51.5 by 57.8 m; the minaret (way 903863335, man_made=tower, tower:type=minaret, height 31.5),
  11.7 by 14.2 m, in the middle of the north-west side. The plan is OSM's (Wikidata's 85 m of width is not used). Published
  (Wikipedia, "Great Mosque of Kairouan"): the minaret square, in three tiers that narrow, the first two crowned by rounded
  merlons, the last by a small ribbed dome; the prayer hall 17 aisles wide, the middle one and the bay along the qibla wall
  wider and higher, 37.5 m deep; 13 arches on the hall's portico; ribbed domes over the mihrab, over the head of the
  middle aisle and on the gates' porches; buttresses along the outer walls. +Z faces bearing 328.7 (north-west, the
  minaret's side); the origin is the middle of the model's bounds. Not symmetric: drawn in real axes and mirrored.
  Estimated: the walls (8.5 m), the tiers' heights (to 18.9, 24 and 31.5 m) and widths, the domes' heights, the galleries'
  arch counts on the other three sides, the number and places of the buttresses and porches, which stand out up to 2.6 m
  from OSM's outline. The minaret is drawn as a square of OSM's width.
- Amphitheatre of El Jem (about 238). Wikidata Q2914326 gives no size. OSM relation 2894555 (historic=archaeological_site,
  building=ruins, start_date ~238): its outer way 218657180, an ellipse 150 by 128 m, its short axis at bearing 171.9, and
  the arena (inner way 975418627), 67 by 42 m, set 5 m north of the outline's middle; the trench under the arena (way
  598530234), 40.7 by 3.4 m; the walls still standing (ways 598530235 to 598530265: long curves on the south, east and
  west, short stubs of radial walls on the north) say which side is breached. Published: 36 m high, three storeys of
  arches (Wikipedia; its axes, 148 by 122 m, are not used). +Z faces bearing 171.9 (south, the side that stands); the origin
  is the middle of the model's bounds. Not symmetric: drawn in real axes and mirrored. Estimated: 64 bays round the
  whole ellipse, of which 45 stand at least in part (about two thirds) and 19 are the breach; the storeys (to 11.4, 22.2 and 32 m, the
  broken attic to 36 m), which bays have lost what, the banks of seats and the walls behind them. OSM's opening hours
  (07:30 to 17:30 in winter, an hour longer in summer) are the attraction's hours; its ticket is an estimate.
- Al-Zaytuna Mosque, Tunis (698). Wikidata Q1291779: 43 m (the minaret), drawn. OSM relation 1552764 (building=mosque): its
  outer way 28974582, 74.9 by 78.3 m with irregular sides, and the courtyard (inner way 109586053), 38 by 48 m; the
  minaret (way 521318798, height 43, brick), 9.3 by 8.5 m, at the courtyard's west corner. Published (Wikipedia,
  "Al-Zaytuna Mosque"): only the eastern front is open to the street, with an arcaded loggia of 1637; the prayer hall
  has 15 aisles of six bays, the middle one wider; a ribbed dome stands at the hall's entrance from the courtyard and a
  dome before the mihrab; the minaret (1894) is of ochre sandstone with a net of pale limestone on its faces. +Z faces
  bearing 59.4 (the loggia's front, east-north-east); the origin is the middle of the model's bounds. Not symmetric: drawn in
  real axes and mirrored. Estimated: the hall's height (8 m, the middle aisle 10 m), the domes' (14 and 13.5 m), the loggia's
  floor above the street (2.4 m) and its 12 arches, the minaret's stages (the shaft to 33.6 m, the lantern to 39.6 m).
  The shops built against the other sides are not drawn.
- Ribat of Monastir (796). Wikidata Q3430097 gives no size. OSM way 29152256 (historic=castle, castle_type=defensive) and
  relation 1388014: an outline of 87 corners, 83.6 by 81.4 m with its towers, its sides at bearings 51 and 141, and the
  courtyard (inner way 96261576), up to 47 by 44 m. Every tower, bastion and buttress drawn is one of the outline's. +Z
  faces bearing 231 (the south-west front with its gate: Wikipedia names a south-western gate); the origin is the middle of
  the model's bounds. Not symmetric: drawn in real axes and mirrored. The round watchtower (nador) stands in the
  south-east part of the old core (Tunisia's heritage agency AMVPPC, patrimoinedetunisie.com.tn), beside the courtyard; OSM
  does not map it. Estimated: every height (walls 9.5 m with merlons to 11 m, towers 11 to 14 m, the watchtower 25 m), the
  watchtower's exact place and width, the openings.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); all four are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Attractions: capacities and stays are estimates, and so are the hours and tickets not named above.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-tn/ the same
way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, poly_prism  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_tn.py"

PACK_ID = "core.landmarks-tn"
PACK = dict(
    name="Landmarks of Tunisia",
    description="Unique landmarks of Tunisia at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Tunisia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at = KIT.finish, KIT.origin_at


def landmark(id, name, description, real_name, location, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location))
        return fn
    return wrap


def attraction(lines):
    return "\n".join(["[attraction]"] + lines + [""])


# ---- walls, arches and domes ----------------------------------------------------------------------------------------
# A wall's frame is (x, z, ux, uz, nx, nz): a point on its face, the direction u runs along it and its outward normal.

def wall(a, b, out):
    """The frame of the face from a to b (x, z) with u = 0 at a; `out` is a point on the side it faces. And its length."""
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    ux, uz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
    nx, nz = uz, -ux
    if (out[0] - a[0]) * nx + (out[1] - a[1]) * nz < 0:
        nx, nz = -nx, -nz
    return (a[0], a[1], ux, uz, nx, nz), length


def on_wall(m, mat, fr, pts, d0, d1):
    """A convex (u, y) polygon on a wall, from d0 to d1 metres out of its face."""
    x, z, ux, uz, nx, nz = fr
    n = len(pts)
    p = [(x + ux * u + nx * d, y, z + uz * u + nz * d) for d in (d0, d1) for u, y in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def wall_box(m, mat, fr, u0, u1, y0, y1, d0, d1):
    on_wall(m, mat, fr, [(u0, y0), (u1, y0), (u1, y1), (u0, y1)], d0, d1)


def arch_points(u, y0, w, h, seg=6):
    """A round-headed opening w wide and h high in all, its foot at y0, middle at u."""
    r = w / 2
    return [(u - r, y0), (u + r, y0)] + [(u + r * math.cos(math.pi * k / seg), y0 + h - r + r * math.sin(math.pi * k / seg))
                                         for k in range(seg + 1)]


def arch_panel(m, mat, fr, u, y0, w, h, d0=-0.05, d1=0.08, seg=6):
    on_wall(m, mat, fr, arch_points(u, y0, w, h, seg), d0, d1)


def arch_bay(m, mat, fr, u0, u1, pier, y0, spring, y1, d0, d1, seg=4, posts=(True, True)):
    """One bay of a wall with an open round arch in it: half a pier each side and the wall over the arch, up to y1."""
    a, b = u0 + pier / 2, u1 - pier / 2
    if posts[0]:
        wall_box(m, mat, fr, u0, a, y0, y1, d0, d1)
    if posts[1]:
        wall_box(m, mat, fr, b, u1, y0, y1, d0, d1)
    c, r = (a + b) / 2, (b - a) / 2
    curve = [(c - r * math.cos(math.pi * k / seg), spring + r * math.sin(math.pi * k / seg)) for k in range(seg + 1)]
    for p, q in zip(curve, curve[1:]):
        on_wall(m, mat, fr, [p, q, (q[0], y1), (p[0], y1)], d0, d1)


def arcade(m, mat, a, b, out, bays, pier, y0, spring, y1, thick=0.8, seg=4, column=None):
    """An open arcade from a to b facing `out`: arch bays on piers, or on round columns when `column` names a material."""
    fr, length = wall(a, b, out)
    step = length / bays
    for k in range(bays):
        u0, u1 = k * step, (k + 1) * step
        if column is None:
            arch_bay(m, mat, fr, u0, u1, pier, y0, spring, y1, -thick, 0.0, seg)
        else:
            # The arches start on the capitals; the columns stand under them.
            a0, a1 = u0 + pier / 2, u1 - pier / 2
            wall_box(m, mat, fr, u0, a0, spring, y1, -thick, 0.0)
            wall_box(m, mat, fr, a1, u1, spring, y1, -thick, 0.0)
            arch_bay(m, mat, fr, u0, u1, pier, y0, spring, y1, -thick, 0.0, seg, posts=(False, False))
    if column is not None:
        x, z, ux, uz, nx, nz = fr
        for k in range(bays + 1):
            u = min(max(k * step, pier / 2), length - pier / 2)
            cx, cz = x + ux * u - nx * thick / 2, z + uz * u - nz * thick / 2
            m.frustum(column, cx, cz, 0.3, 0.26, y0, spring - 0.35, seg=6)
            m.frustum(column, cx, cz, 0.3, 0.5, spring - 0.35, spring, seg=4)


def gallery(m, mat, roof, a, b, out, depth, bays, pier, spring, top, y0=0.0, column=None):
    """A covered gallery behind an arcade from a to b: the arcade, and the roof slab running `depth` back from its face."""
    arcade(m, mat, a, b, out, bays, pier, y0, spring, top - 0.4, column=column)
    fr, length = wall(a, b, out)
    wall_box(m, roof, fr, 0.0, length, top - 0.4, top, -depth, 0.15)


def dome(m, mat, cx, cz, y, r, h, seg=16, rings=5, ribs=0.0):
    """A half ellipsoid standing at y. ribs > 0 draws every other meridian in by that share of the radius."""
    if ribs:
        for i in range(seg):
            # Ribbed: one gore at a time, its middle meridian standing out, so every face keeps its own shade.
            a = [2 * math.pi * (i + f) / seg for f in (0.0, 0.5, 1.0)]
            k = [1.0 - ribs, 1.0, 1.0 - ribs]
            for q in range(2):
                p = []
                for g in range(rings):
                    phi = math.pi / 2 * g / rings
                    for j in (q, q + 1):
                        p.append((cx + r * k[j] * math.cos(phi) * math.cos(a[j]), y + h * math.sin(phi),
                                  cz + r * k[j] * math.cos(phi) * math.sin(a[j])))
                p.append((cx, y + h, cz))
                faces = [(2 * g, 2 * g + 1, 2 * g + 3, 2 * g + 2) for g in range(rings - 1)]
                faces.append((2 * rings - 2, 2 * rings - 1, 2 * rings))
                for f in faces:
                    m.face(mat, [p[v] for v in f], (cx, y, cz))
        return
    p = []
    for g in range(rings):
        phi = math.pi / 2 * g / rings
        for i in range(seg):
            a = 2 * math.pi * (i + 0.5) / seg
            p.append((cx + r * math.cos(phi) * math.cos(a), y + h * math.sin(phi), cz + r * math.cos(phi) * math.sin(a)))
    top = len(p)
    p.append((cx, y + h, cz))
    faces = [tuple(range(seg))]
    for g in range(rings - 1):
        for i in range(seg):
            j = (i + 1) % seg
            faces.append((g * seg + i, g * seg + j, (g + 1) * seg + j, (g + 1) * seg + i))
    faces += [((rings - 1) * seg + i, (rings - 1) * seg + (i + 1) % seg, top) for i in range(seg)]
    m.solid(mat, p, faces)


def finial(m, mat, x, y0, y1, z):
    """The metal balls on a dome: a rod and two balls, up to y1."""
    h = y1 - y0
    m.frustum(mat, x, z, 0.08, 0.0, y0, y1, seg=4)
    for f, r in ((0.3, 0.16), (0.6, 0.12)):
        m.ellipsoid(mat, x, y0 + h * f, z, h * r, h * r, h * r, seg=6, rings=4)


def merlons(m, mat, a, b, y, w=1.0, h=1.2, gap=1.0, t=0.6, point=True):
    """A row of merlons from a to b (x, z) standing at y: a box and, with point, its pointed head."""
    fr, length = wall(a, b, (a[0] + (b[1] - a[1]), a[1] - (b[0] - a[0])))
    n = max(1, int((length + gap) // (w + gap)))
    lead = (length - n * w - (n - 1) * gap) / 2
    for k in range(n):
        u = lead + k * (w + gap)
        if point:
            on_wall(m, mat, fr, [(u, y), (u + w, y), (u + w, y + h * 0.6), (u + w / 2, y + h), (u, y + h * 0.6)], -t / 2, t / 2)
        else:
            wall_box(m, mat, fr, u, u + w, y, y + h, -t / 2, t / 2)


def ring_merlons(m, mat, cx, cz, r, n, y, w=0.9, h=1.1, t=0.5):
    """Merlons round a round tower."""
    for k in range(n):
        a = 2 * math.pi * k / n
        fr = (cx + r * math.cos(a), cz + r * math.sin(a), -math.sin(a), math.cos(a), math.cos(a), math.sin(a))
        wall_box(m, mat, fr, -w / 2, w / 2, y, y + h, -t, 0.0)


def lerp2(p, q, f):
    return (p[0] + (q[0] - p[0]) * f, p[1] + (q[1] - p[1]) * f)


def ridge(m, mat, p0, p1, q1, q0, y, rise):
    """A gable roof over the strip p0-p1 / q0-q1 (p0 to q0 is one end, p1 to q1 the other), its ridge down the middle."""
    r0, r1 = lerp2(p0, q0, 0.5), lerp2(p1, q1, 0.5)
    p = [(p0[0], y, p0[1]), (p1[0], y, p1[1]), (q1[0], y, q1[1]), (q0[0], y, q0[1]),
         (r0[0], y + rise, r0[1]), (r1[0], y + rise, r1[1])]
    m.solid(mat, p, [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])


# =============================================================================
# Great Mosque of Kairouan
# =============================================================================

KAI_ID = "great-mosque-of-kairouan"
KAI_H = 31.5                   # OSM way 903863335: the minaret (Wikidata gives no height)
KAI_HEADING = 328.7            # the minaret's side; the long sides run at 148.7 degrees
KAI_LAT, KAI_LON = 35.6816, 10.10395          # the plan is drawn about this point
# Metres right (real x, bearing 58.7) and forward (z, bearing 328.7) of that point (OSM): x0, x1, z0, z1.
KAI_OUTER = (-36.3, 37.3, -63.5, 63.4)        # way 94481422
KAI_COURT = (-24.3, 27.0, -8.5, 49.3)         # way 94481664
KAI_MINARET = (0.1, 11.8, 51.7, 63.4)         # way 903863335 (to z 49.3 with the gallery's bay), drawn square
KAI_WALL, KAI_ROOF = 8.5, 7.6                 # estimated
KAI_HALL_Z = -21.0                            # the prayer hall behind its portico (published: 37.5 m deep, and its wall)
KAI_AXIS = 0.5                                # the middle aisle


def kairouan_porch(m, side, z, w, out, h, domed):
    """A gate's porch on one of the long walls: a block with a dark horseshoe door, and a dome when domed."""
    wall_mat, dark, pale = "brick_yellow", "door", "render_cream"
    x = KAI_OUTER[1] if side > 0 else KAI_OUTER[0]
    x0, x1 = sorted((x - side * 1.5, x + side * out))
    m.box(wall_mat, x0, x1, 0.0, h, z - w / 2, z + w / 2)
    fr, _ = wall((x + side * out, z - w / 2), (x + side * out, z + w / 2), (x + side * 90, z))
    arch_panel(m, pale, fr, w / 2, 0.0, w * 0.62, h * 0.74, d1=0.06)
    arch_panel(m, dark, fr, w / 2, 0.0, w * 0.4, h * 0.56, d1=0.1)
    if domed:
        merlons(m, wall_mat, (x + side * (out - 0.3), z - w / 2), (x + side * (out - 0.3), z + w / 2), h, w=0.7, gap=0.5, h=0.9)
        cx = x + side * (out - w / 2 + 0.4)
        m.frustum(pale, cx, z, w * 0.36, w * 0.36, h, h + 1.5, seg=8)
        dome(m, pale, cx, z, h + 1.5, w * 0.34, w * 0.36, seg=10, rings=4, ribs=0.08)


def kairouan_real(m):
    stone, roof, pale, dark = "brick_yellow", "render_cream", "render_cream", "window"
    x0, x1, z0, z1 = KAI_OUTER
    cx0, cx1, cz0, cz1 = KAI_COURT
    t = 1.9                                     # the outer walls, published 1.90 m thick
    m.box("paving", x0 + 0.2, x1 - 0.2, 0.0, 0.15, z0 + 0.2, z1 - 0.2)
    m.box("concrete_light", cx0, cx1, 0.0, 0.25, cz0, cz1)     # the courtyard's marble
    # The outer walls round the courtyard, and the prayer hall's block.
    m.box(stone, x0, x0 + t, 0.0, KAI_WALL, KAI_HALL_Z, z1)
    m.box(stone, x1 - t, x1, 0.0, KAI_WALL, KAI_HALL_Z, z1)
    m.box(stone, x0 + t, x1 - t, 0.0, KAI_WALL, z1 - t, z1)
    m.box(stone, x0, x1, 0.0, KAI_WALL - 0.4, z0, KAI_HALL_Z)
    m.box(stone, x0, x1, KAI_WALL - 0.4, KAI_WALL + 0.3, z0, z0 + 1.0)                          # its parapet
    for a, b in ((x0, x0 + 1.0), (x1 - 1.0, x1)):
        m.box(stone, a, b, KAI_WALL - 0.4, KAI_WALL + 0.3, z0 + 1.0, KAI_HALL_Z)
    # The galleries round the courtyard: double bays, open arches on columns.
    gallery(m, stone, roof, (x0 + t, cz1), (KAI_MINARET[0], cz1), (0.0, 0.0), z1 - t - cz1, 7, 0.9, 3.9, KAI_ROOF, column="trim_white")
    gallery(m, stone, roof, (KAI_MINARET[1], cz1), (x1 - t, cz1), (0.0, 0.0), z1 - t - cz1, 5, 0.9, 3.9, KAI_ROOF, column="trim_white")
    gallery(m, stone, roof, (cx0, cz0 - 0.4), (cx0, cz1), (0.0, 0.0), cx0 - x0 - t, 13, 0.9, 3.9, KAI_ROOF, column="trim_white")
    gallery(m, stone, roof, (cx1, cz0 - 0.4), (cx1, cz1), (0.0, 0.0), x1 - t - cx1, 13, 0.9, 3.9, KAI_ROOF, column="trim_white")
    # The prayer hall's portico: six arches each side of the middle one, which carries a porch and a ribbed dome.
    half = 3.6
    gallery(m, stone, roof, (x0 + t, cz0), (KAI_AXIS - half, cz0), (0.0, 20.0), cz0 - KAI_HALL_Z, 8, 0.9, 3.9, KAI_ROOF, column="trim_white")
    gallery(m, stone, roof, (KAI_AXIS + half, cz0), (x1 - t, cz0), (0.0, 20.0), cz0 - KAI_HALL_Z, 8, 0.9, 3.9, KAI_ROOF, column="trim_white")
    arcade(m, stone, (KAI_AXIS - half, cz0 + 0.7), (KAI_AXIS + half, cz0 + 0.7), (KAI_AXIS, 40.0), 1, 2.0, 0.0, 5.0, 9.4, thick=1.5)
    m.box(stone, KAI_AXIS - half, KAI_AXIS + half, 7.2, 9.4, KAI_HALL_Z - 0.5, cz0 - 0.8)
    m.frustum(pale, KAI_AXIS, cz0 - 3.2, 3.1, 3.1, 9.4, 11.2, seg=12)
    for k in range(8):
        a = math.pi * k / 4
        m.cbox(dark, KAI_AXIS + 3.02 * math.cos(a), cz0 - 3.2 + 3.02 * math.sin(a), 0.7, 0.7, 9.8, 10.8)
    dome(m, pale, KAI_AXIS, cz0 - 3.2, 11.2, 3.0, 3.0, seg=16, rings=5, ribs=0.08)
    finial(m, "steel", KAI_AXIS, 14.1, 15.6, cz0 - 3.2)
    # The hall's doors behind the portico.
    fr, length = wall((x0 + t, KAI_HALL_Z), (x1 - t, KAI_HALL_Z), (0.0, 0.0))
    for k in range(17):
        arch_panel(m, "door", fr, length * (k + 0.5) / 17, 0.15, 2.1, 5.0, d1=0.12)
    # The roofs of the 16 side aisles, the higher middle aisle and the bay along the qibla wall.
    nave = 3.3
    base = KAI_WALL - 0.4
    for a, b in ((x0 + 1.0, KAI_AXIS - nave), (KAI_AXIS + nave, x1 - 1.0)):
        for k in range(8):
            m.gable_roof(roof, a + (b - a) * k / 8, a + (b - a) * (k + 1) / 8, z0 + 7.0, KAI_HALL_Z, base, 0.8, along="z", hip=0.4)
    m.box(stone, KAI_AXIS - nave, KAI_AXIS + nave, base, 10.4, z0 + 7.0, KAI_HALL_Z)
    m.gable_roof(roof, KAI_AXIS - nave - 0.2, KAI_AXIS + nave + 0.2, z0 + 7.0, KAI_HALL_Z + 0.2, 10.4, 0.9, along="z", hip=0.6)
    for s in (-1, 1):
        for k in range(7):
            m.box(dark, *sorted((KAI_AXIS + s * nave, KAI_AXIS + s * (nave + 0.08))), 9.2, 10.0, z0 + 11.0 + 4.2 * k, z0 + 12.4 + 4.2 * k)
    m.box(stone, x0 + 1.0, x1 - 1.0, base, 9.6, z0 + 1.0, z0 + 7.0)
    m.box(roof, x0 + 1.2, x1 - 1.2, 9.6, 9.8, z0 + 1.2, z0 + 6.8)
    # The mihrab's dome: a square base with niches, an octagonal drum with round windows, the ribbed cap.
    cz = z0 + 5.4
    m.cbox(stone, KAI_AXIS, cz, 9.0, 9.0, base, 12.6)
    for a, b in (((KAI_AXIS - 4.5, cz + 4.5), (KAI_AXIS + 4.5, cz + 4.5)), ((KAI_AXIS + 4.5, cz - 4.5), (KAI_AXIS - 4.5, cz - 4.5)),
                 ((KAI_AXIS + 4.5, cz + 4.5), (KAI_AXIS + 4.5, cz - 4.5)), ((KAI_AXIS - 4.5, cz - 4.5), (KAI_AXIS - 4.5, cz + 4.5))):
        mid = lerp2(a, b, 0.5)
        fr, _ = wall(a, b, (KAI_AXIS + (mid[0] - KAI_AXIS) * 3, cz + (mid[1] - cz) * 3))
        for u in (2.0, 4.5, 7.0):
            arch_panel(m, pale, fr, u, 10.4, 1.3, 1.7)
    m.frustum(stone, KAI_AXIS, cz, 4.5, 4.4, 12.6, 14.8, seg=8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        fr = (KAI_AXIS + 4.13 * math.cos(a), cz + 4.13 * math.sin(a), -math.sin(a), math.cos(a), math.cos(a), math.sin(a))
        arch_panel(m, dark, fr, 0.0, 13.2, 0.9, 1.1)
    m.frustum(pale, KAI_AXIS, cz, 4.4, 4.2, 14.8, 15.1, seg=16)
    dome(m, pale, KAI_AXIS, cz, 15.1, 4.1, 3.6, seg=24, rings=5, ribs=0.09)
    finial(m, "steel", KAI_AXIS, 18.6, 20.4, cz)
    # Buttresses round the outer walls: tapering blocks, and larger ones at the corners.
    for s, x in ((-1, x0), (1, x1)):
        for z, w, h in ((-61.4, 4.2, 9.4), (-50.0, 2.6, 7.2), (-39.5, 2.6, 7.2), (-14.0, 2.6, 7.0), (0.5, 2.6, 7.0), (12.0, 2.6, 7.0),
                        (36.0, 2.6, 7.0), (48.5, 2.6, 7.0), (61.3, 4.2, 9.4)):
            a, b, c = x - s * 0.4, x + s * 1.7, x + s * 0.7
            p = [(a, 0.0, z - w / 2), (b, 0.0, z - w / 2), (b, 0.0, z + w / 2), (a, 0.0, z + w / 2),
                 (a, h, z - w / 2), (c, h, z - w / 2), (c, h, z + w / 2), (a, h, z + w / 2)]
            m.solid(stone, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for x in (-27.0, -17.0, -7.0, 20.0, 29.5):
        for z, s in ((z0, -1), (z1, 1)):
            za, zb, zc = z - s * 0.4, z + s * 1.3, z + s * 0.5
            m.taper(stone, 2.4, 2.4, 0.0, 7.0, min(za, zb), max(za, zb), min(za, zc), max(za, zc), cx=x)
    # The gates' porches, four on each long side, the larger ones domed (the one into the prayer hall on the east first).
    for side, z, w, out, h, domed in ((1, -28.0, 6.4, 2.6, 9.6, True), (1, 6.0, 4.6, 1.8, 7.6, False), (1, 24.0, 6.0, 2.4, 9.0, True),
                                      (-1, -28.0, 4.6, 1.8, 7.6, False), (-1, 6.0, 6.0, 2.4, 9.0, True), (-1, 24.0, 4.6, 1.8, 7.6, False)):
        kairouan_porch(m, side, z, w, out, h, domed)
    # The minaret: three square tiers, each narrower, merlons on the first two and a ribbed dome on the last.
    mx0, mx1, mz0, mz1 = KAI_MINARET
    mx, mz, w = (mx0 + mx1) / 2, (mz0 + mz1) / 2, mx1 - mx0
    m.box(stone, mx0 - 0.4, mx1 + 0.4, 0.0, KAI_ROOF + 0.12, cz1, mz0 + 0.5)       # the foot towards the courtyard
    m.taper(stone, w, w - 1.0, 0.0, 18.9, mz0, mz1, mz0 + 0.5, mz1 - 0.5, cx=mx)
    tops = ((w - 1.0, 18.9), (7.6, 24.0))
    for ww, y in tops:
        m.cbox("render_ochre", mx, mz, ww + 0.5, ww + 0.5, y - 0.7, y + 0.08)
        h = ww / 2 + 0.05
        for a, b in (((-h, -h), (h, -h)), ((h, -h), (h, h)), ((h, h), (-h, h)), ((-h, h), (-h, -h))):
            merlons(m, stone, (mx + a[0], mz + a[1]), (mx + b[0], mz + b[1]), y, w=1.05, h=1.35, gap=0.45, t=0.45)
    m.cbox(stone, mx, mz, 7.6, 7.6, 18.9, 24.0)
    m.cbox(stone, mx, mz, 5.4, 5.4, 24.0, 28.6)
    m.cbox("render_ochre", mx, mz, 5.8, 5.8, 28.6, 29.0)
    dome(m, pale, mx, mz, 29.0, 2.5, 1.7, seg=16, rings=4, ribs=0.08)
    finial(m, "steel", mx, 30.5, KAI_H, mz)
    for sx, sz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        for half_w, y, ww, hh, us in ((3.8, 20.0, 1.2, 2.7, (-2.2, 0.0, 2.2)), (2.7, 24.8, 1.7, 3.2, (0.0,))):
            fr = (mx + sx * half_w, mz + sz * half_w, abs(sz), abs(sx), sx, sz)
            for u in us:
                arch_panel(m, "render_ochre" if half_w > 3 else dark, fr, u, y, ww, hh)
        # The first tier: three windows one over the other to the courtyard, loopholes on the other sides.
        for y in (4.5, 9.0, 13.5):
            d = w / 2 - 0.5 * y / 18.9
            fr = (mx + sx * d, mz + sz * d, abs(sz), abs(sx), sx, sz)
            if sz == -1:
                if y > KAI_ROOF:
                    arch_panel(m, dark, fr, 0.0, y, 1.5, 2.8, d0=-0.3)
            else:
                wall_box(m, dark, fr, -0.25, 0.25, y, y + 1.6, -0.3, 0.08)
    fr = (mx, cz1, 1, 0, 0, -1)
    arch_panel(m, pale, fr, 0.0, 0.0, 3.0, 4.6)
    arch_panel(m, "door", fr, 0.0, 0.0, 1.9, 3.4, d1=0.12)


def kairouan_build(m):
    kairouan_real(m)
    finish(m, KAI_ID)


KAI_LAT2, KAI_LON2 = origin_at(kairouan_build, KAI_ID, KAI_LAT, KAI_LON, KAI_HEADING)


@landmark(
    KAI_ID, "Great Mosque of Kairouan",
    "The mosque Uqba ibn Nafi founded in Kairouan in 670, rebuilt by the Aghlabids in the 9th century: buttressed walls "
    "round a block 127 by 74 m, an arcaded courtyard, a prayer hall of 17 aisles under ribbed domes, and a square minaret of "
    "three tiers, 31.5 m high, one of the oldest standing.",
    "Great Mosque of Kairouan",
    dict(latitude=KAI_LAT2, longitude=KAI_LON2, heading_deg=KAI_HEADING, osm="relation/1369784"),
    storeys=1, jobs=20, basement_levels=0, depth_m=3.0)
def great_mosque_of_kairouan(m):
    kairouan_build(m)


EXTRA[KAI_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 3000", "open = 8", "close = 15", 'days = "daily"',
    "stay = 45", "outdoor = true"])


# =============================================================================
# Amphitheatre of El Jem
# =============================================================================

JEM_ID = "amphitheatre-of-el-jem"
JEM_H = 36.0                   # published (Wikipedia); neither OSM nor Wikidata has a height
JEM_HEADING = 171.9            # the short axis, towards the side that stands
JEM_LAT, JEM_LON = 35.29638889, 10.70694444   # the plan is drawn about this point
# Metres right (real x, bearing 261.9) and forward (z, bearing 171.9) of that point: middle x, z and half axes (OSM).
JEM_OUTER = (0.35, -3.4, 75.05, 64.1)         # way 218657180
JEM_ARENA = (-0.15, -8.8, 33.65, 20.9)        # way 975418627
JEM_TRENCH = (-24.6, 15.7, -12.1, -8.7)       # way 598530234
JEM_BAYS = 64                                 # estimated
JEM_STOREYS = (0.0, 11.4, 22.2, 32.0)         # estimated
# What stands of each bay of the outer wall, from the breach's one end round the south to the other (estimated): storeys
# complete (1 to 3), 4 with the attic over the third, 0 in the breach. Bay k spans angles k to k + 1 of 64, from +X to +Z.
JEM_STANDS = "33343334433343333443334333443333434332" + "10" + "0" * 17 + "0122334"
JEM_THICK = 2.4


def jem_point(k, s):
    """The point at bay line k (a fraction is allowed) and s from the arena's edge (0) to the outline (1)."""
    t = 2 * math.pi * k / JEM_BAYS
    c, n = math.cos(t), math.sin(t)
    ax, az, aa, ab = JEM_ARENA
    ox, oz, oa, ob = JEM_OUTER
    return (ax + aa * c) * (1 - s) + (ox + oa * c) * s, (az + ab * n) * (1 - s) + (oz + ob * n) * s


def jem_block(m, mat, k0, k1, s0, s1, y0, top0, top1):
    """The ring sector between bay lines k0 and k1 and s0 and s1: from y0 up to top0 at s0 and top1 at s1."""
    q = [jem_point(k0, s0), jem_point(k1, s0), jem_point(k1, s1), jem_point(k0, s1)]
    p = [(x, y0, z) for x, z in q] + [(q[0][0], top0, q[0][1]), (q[1][0], top0, q[1][1]), (q[2][0], top1, q[2][1]), (q[3][0], top1, q[3][1])]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def jem_radial(m, mat, k, s0, s1, y0, y1, thick):
    """A wall on bay line k from s0 to s1."""
    a, b = jem_point(k, s0), jem_point(k, s1)
    fr, length = wall(a, b, (a[0] + (b[1] - a[1]), a[1] - (b[0] - a[0])))
    wall_box(m, mat, fr, 0.0, length, y0, y1, -thick / 2, thick / 2)


def jem_disc(m, mat, s, y0, y1, seg):
    pts = [jem_point(JEM_BAYS * k / seg, s) for k in range(seg)]
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def jem_real(m):
    stone, worn, dark = "render_ochre", "brick_yellow", "concrete_dark"
    n = JEM_BAYS
    stands = [int(c) for c in JEM_STANDS]
    jem_disc(m, "paving", 1.0, 0.0, 0.12, 48)
    jem_disc(m, "render_cream", 0.0, 0.12, 0.3, 48)
    m.box(dark, JEM_TRENCH[0], JEM_TRENCH[1], 0.2, 0.36, JEM_TRENCH[2], JEM_TRENCH[3])
    y = JEM_STOREYS
    for k in range(n):
        st, prev, nxt = stands[k], stands[k - 1], stands[(k + 1) % n]
        # The outer wall: a bay of open arches on each storey left, half columns and cornices on its face.
        a, b = jem_point(k, 1.0), jem_point(k + 1, 1.0)
        fr, length = wall(a, b, (a[0] * 3, a[1] * 3))
        for lv in range(min(st, 3)):
            y0, y1 = y[lv], y[lv + 1]
            sill = y0 if lv == 0 else y0 + 0.6
            arch_bay(m, stone, fr, 0.0, length, 2.7, y0, y0 + 6.0, y1, -JEM_THICK, 0.0, seg=5)
            if lv:
                wall_box(m, stone, fr, 1.35, length - 1.35, y0, sill, -JEM_THICK, -0.2)
            wall_box(m, worn, fr, -0.05, length + 0.05, y1 - 0.9, y1 + 0.07, -0.2, 0.55)
            wall_box(m, worn, fr, -0.5, 0.5, y0, y1 - 0.9, -0.1, 0.45)
        if st == 4:
            wall_box(m, stone, fr, 0.0, length, y[3], JEM_H, -1.6, -0.2)
            wall_box(m, dark, fr, length / 2 - 0.7, length / 2 + 0.7, y[3] + 0.9, y[3] + 2.3, -1.65, -0.12)
        elif st == 3 and (k * 5) % 7 < 3:
            wall_box(m, stone, fr, 0.0, length * 0.45, y[3], y[3] + 1.2 + 0.5 * (k % 3), -1.6, -0.2)     # stumps of the attic
        if st:
            # Behind it: the outer galleries' floors on the radial walls, the second wall with its arches over the seats.
            top = y[min(st, 2)]
            jem_block(m, worn, k, k + 1, 0.8, 0.95, top - 0.9, top - 0.06, top - 0.06)
            jem_radial(m, worn, k, 0.8, 0.95, 0.0, top - 0.5, 1.3)
            if st > 2:
                jem_radial(m, worn, k, 0.8, 0.95, top - 0.5, y[3] - 5.3, 1.0)
            if st > 1:
                c, d = jem_point(k, 0.79), jem_point(k + 1, 0.79)
                back, blen = wall(c, d, (0.0, -6.0))
                wall_box(m, stone, back, 0.0, blen, 0.0, 18.4, -1.2, 0.0)
                if st > 2:
                    arch_bay(m, stone, back, 0.0, blen, 1.9, 18.4, 22.6, 27.0 + 0.7 * ((k * 3) % 4), -1.2, 0.0, seg=4)
                else:
                    wall_box(m, stone, back, 0.0, 1.2, 18.4, 22.0, -1.2, 0.0)
            # The upper bank of seats, worn to a slope with three steps, on a wall of dark vaults.
            up = 0.0 if st > 1 else 4.0
            for j in range(4):
                s0, s1 = 0.5 + 0.28 * j / 4, 0.5 + 0.28 * (j + 1) / 4
                h = 11.0 + 7.4 * j / 4 - up * (j + 1) / 2
                jem_block(m, worn if (j + k // 3) % 2 else stone, k, k + 1, s0, s1, 0.0, h, h + 0.6)
            c, d = jem_point(k, 0.5), jem_point(k + 1, 0.5)
            fr2, l2 = wall(c, d, (0.0, -6.0))
            arch_panel(m, dark, fr2, l2 / 2, 5.4, l2 * 0.5, 3.6 if st > 1 else 2.6, seg=5)
        else:
            # The breach: the stumps of the radial walls and rubble where the galleries stood.
            if k % 2 or prev or nxt:
                jem_radial(m, worn, k, 0.62, 0.93 - 0.04 * (k % 3), 0.0, 2.2 + 1.3 * ((k * 5) % 4), 1.4)
            jem_block(m, worn, k, k + 1, 0.5, 0.56, 0.0, 5.0, 4.2 + 0.4 * (k % 3))
            jem_block(m, "paving", k, k + 1, 0.56, 0.62, 0.0, 2.6 + 0.4 * (k % 2), 1.0)
        # The lower bank, all round: five steps down to the podium's wall.
        for j in range(5):
            s0, s1 = 0.03 + 0.47 * j / 5, 0.03 + 0.47 * (j + 1) / 5
            h = 2.8 + 0.52 * j
            jem_block(m, stone if j % 2 else worn, k, k + 1, s0, s1, 0.0, h, h)
        jem_block(m, stone, k, k + 1, 0.0, 0.03, 0.0, 3.2, 3.2)


def jem_build(m):
    jem_real(m)
    finish(m, JEM_ID)


JEM_LAT2, JEM_LON2 = origin_at(jem_build, JEM_ID, JEM_LAT, JEM_LON, JEM_HEADING)


@landmark(
    JEM_ID, "Amphitheatre of El Jem",
    "The Roman amphitheatre of Thysdrus, begun about 238 and now a World Heritage Site: an ellipse of 150 by 128 m, its outer "
    "wall of three storeys of arches still standing 36 m high round about two thirds of it, the seats and the arena open on "
    "the breached north side.",
    "Amphitheatre of El Jem",
    dict(latitude=JEM_LAT2, longitude=JEM_LON2, heading_deg=JEM_HEADING, osm="relation/2894555"),
    storeys=3, jobs=30, basement_levels=1, depth_m=4.0)
def amphitheatre_of_el_jem(m):
    jem_build(m)


EXTRA[JEM_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 3000", "open = 7.5", "close = 17.5", 'days = "daily"',
    "ticket = 4", "stay = 75", "outdoor = true", 'owner = "state"'])


# =============================================================================
# Al-Zaytuna Mosque, Tunis
# =============================================================================

ZAY_ID = "al-zaytuna-mosque"
ZAY_H = 43.0                   # Wikidata and OSM: the minaret
ZAY_HEADING = 59.4             # the loggia's front
ZAY_LAT, ZAY_LON = 36.797222, 10.171111       # the plan is drawn about this point
# Metres right (real x, bearing 149.4: towards the qibla wall) and forward (z, bearing 59.4) of that point (OSM).
ZAY_COURT = [(0.9, -11.3), (-3.3, 36.5), (-35.6, 37.3), (-37.4, -10.0)]     # way 109586053
ZAY_HALL = [(5.0, -14.4), (36.1, -12.9), (29.6, 42.4), (0.7, 42.4)]         # way 28974582, behind the court's gallery
ZAY_MINARET = (-37.9, -12.9, 8.9)             # way 521318798: middle and the side of a square of its area
ZAY_ROOF, ZAY_NAVE = 8.0, 10.0                # estimated
ZAY_FLOOR = 2.4                               # estimated: the loggia's floor over the street


def zaytuna_real(m):
    pale, roof, white, dark = "render_cream", "render_grey", "whitewash", "window"
    c0, c1, c2, c3 = ZAY_COURT
    poly_prism(m, "paving", [(5.2, -15.0), (0.8, 42.6), (-39.0, 42.6), (-40.2, -15.0)], 0.0, 0.12)     # the galleries' floor
    poly_prism(m, "concrete_light", ZAY_COURT, 0.0, 0.25)
    # The prayer hall, its 15 aisles as low ridges to the qibla wall, the middle one higher.
    h0, h1, h2, h3 = ZAY_HALL
    poly_prism(m, white, ZAY_HALL, 0.0, ZAY_ROOF)
    cuts = [0.0]
    for k in range(15):
        cuts.append(cuts[-1] + (4.8 if k == 7 else 3.0))
    cuts = [c / cuts[-1] for c in cuts]
    for k in range(15):
        p0, q0 = lerp2(h0, h3, cuts[k]), lerp2(h0, h3, cuts[k + 1])
        p1, q1 = lerp2(h1, h2, cuts[k]), lerp2(h1, h2, cuts[k + 1])
        if k == 7:
            poly_prism(m, white, [p0, p1, q1, q0], ZAY_ROOF, ZAY_NAVE)
            ridge(m, roof, p0, p1, q1, q0, ZAY_NAVE, 1.0)
        else:
            ridge(m, roof, p0, p1, q1, q0, ZAY_ROOF, 0.9)
    # The two ribbed domes on the middle aisle: at the courtyard's side and before the mihrab.
    mid = (cuts[7] + cuts[8]) / 2
    a, b = lerp2(h0, h3, mid), lerp2(h1, h2, mid)
    g = lerp2(c0, c1, mid)
    for (x, z), y0, r, top in ((lerp2(g, a, 0.55), 0.0, 2.9, 14.0), (lerp2(b, a, 0.12), ZAY_ROOF, 2.8, 13.5)):
        # A square base banded in red and white, an octagon with windows, the ribbed cap and its finial.
        base = top - 5.0
        m.cbox(pale, x, z, r * 2 + 0.6, r * 2 + 0.6, max(y0, 6.5), base)
        m.cbox("roof_red", x, z, r * 2 + 0.7, r * 2 + 0.7, base - 0.9, base - 0.5)
        m.frustum(pale, x, z, r, r, base, base + 1.8, seg=8)
        for k in range(8):
            t = 2 * math.pi * k / 8
            d = r * math.cos(math.pi / 8)
            fr = (x + d * math.cos(t), z + d * math.sin(t), -math.sin(t), math.cos(t), math.cos(t), math.sin(t))
            arch_panel(m, dark, fr, 0.0, base + 0.3, 0.9, 1.2)
        dome(m, white, x, z, base + 1.8, r * 0.95, 2.4, seg=16, rings=5, ribs=0.09)
        finial(m, "steel", x, base + 4.1, top, z)
    # The galleries on the courtyard's four sides, on antique columns.
    gallery(m, white, roof, c0, c1, (-20.0, 10.0), 4.4, 12, 0.8, 4.2, 7.0, column="trim_white")
    gallery(m, white, roof, c1, c2, (-20.0, 0.0), 4.2, 8, 0.8, 4.2, 7.0, column="trim_white")
    gallery(m, white, roof, (c3[0], -8.0), c2, (0.0, 10.0), 3.4, 11, 0.8, 4.2, 7.0, column="trim_white")
    gallery(m, white, roof, (-32.8, -11.7), c0, (-10.0, 20.0), 3.6, 8, 0.8, 4.2, 7.0, column="trim_white")
    # The rooms round them: the back (south-west), the north-west side and its small porch, the street side.
    m.box(pale, -36.7, -20.5, 0.0, 7.6, -22.0, -15.0)
    m.box(pale, -20.5, 5.0, 0.0, 7.2, -15.6, -14.2)
    poly_prism(m, pale, [(0.8, -14.4), (5.2, -14.4), (4.9, -10.9), (0.8, -11.4)], 0.0, 6.9)          # the hall's front corners
    poly_prism(m, pale, [(-3.3, 36.6), (1.2, 36.3), (0.9, 42.4), (-3.3, 42.4)], 0.0, 6.9)
    m.box(pale, -38.8, -35.4, 0.0, 6.9, 37.1, 41.4)
    m.box(pale, -42.4, -40.0, 0.0, 7.6, -9.0, 14.2)
    m.box(pale, -40.6, -38.6, 0.0, 7.6, 14.2, 41.2)
    m.box(pale, -44.1, -42.4, 0.0, 5.0, 8.0, 14.2)
    m.box(pale, -38.6, 21.4, 0.0, 8.8, 41.2, 45.4)
    # The corner block beyond the loggia, up to the outline's east corner.
    poly_prism(m, pale, [(21.4, 42.0), (29.6, 42.0), (27.9, 56.4), (21.4, 56.4)], 0.0, 9.2)
    m.box("trim_white", 21.2, 28.2, 9.2, 9.6, 42.0, 56.6)
    fr = (21.4, 56.4, 1, 0, 0, 1)
    for u in (1.7, 4.7):
        arch_panel(m, dark, fr, u, 4.6, 1.3, 2.6)
        arch_panel(m, "shutter_blue", fr, u, 0.0, 1.6, 3.0)
    # The loggia over the street: its floor on a podium with a flight of steps, twelve arches on white columns.
    m.box("stone_masonry", -36.9, 21.4, 0.0, ZAY_FLOOR, 45.4, 49.4)
    for k in range(6):
        m.box("concrete_light", -30.0, 14.4, 0.0, ZAY_FLOOR * (6 - k) / 7, 49.4 + 0.37 * k, 49.4 + 0.37 * (k + 1))
    m.box("stone_masonry", -36.9, -30.0, 0.0, ZAY_FLOOR + 0.9, 49.4, 51.6)
    m.box("stone_masonry", 14.4, 21.4, 0.0, ZAY_FLOOR + 0.9, 49.4, 51.6)
    arcade(m, white, (-36.9, 49.2), (21.4, 49.2), (0.0, 90.0), 12, 0.9, ZAY_FLOOR, 6.0, 8.8, column="trim_white", seg=5)
    m.box(roof, -37.1, 21.4, 8.8, 9.2, 45.0, 49.6)
    m.box("trim_white", -37.2, 21.4, 9.2, 9.6, 49.0, 49.7)
    m.box(roof, -38.8, 21.4, 8.8, 9.1, 41.0, 45.0)
    fr = (-36.9, 45.4, 1, 0, 0, 1)
    for k in range(12):
        u = 58.3 * (k + 0.5) / 12
        arch_panel(m, "door" if k in (2, 5, 6, 9) else pale, fr, u, ZAY_FLOOR, 1.9, 3.6)
    # The minaret: an ochre shaft, a net of pale stone on every face, merlons, the lantern and its green cap.
    x, z, w = ZAY_MINARET
    ochre = "render_ochre"
    m.cbox(ochre, x, z, w, w, 0.0, 32.4)
    m.cbox(pale, x, z, w + 0.3, w + 0.3, 31.6, 32.48)
    h = w / 2 - 0.25
    for p, q in (((-h, -h), (h, -h)), ((h, -h), (h, h)), ((h, h), (-h, h)), ((-h, h), (-h, -h))):
        merlons(m, pale, (x + p[0], z + p[1]), (x + q[0], z + q[1]), 32.4, w=1.0, h=1.2, gap=0.5, t=0.4)
    m.cbox(ochre, x, z, 4.6, 4.6, 32.4, 38.2)
    m.cbox(pale, x, z, 5.0, 5.0, 38.2, 38.8)
    m.pyramid_roof("copper_green", x - 2.4, x + 2.4, z - 2.4, z + 2.4, 38.8, 2.4)
    finial(m, "yellow_paint", x, 41.0, ZAY_H, z)
    for sx, sz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        fr = (x + sx * w / 2, z + sz * w / 2, abs(sz), abs(sx), sx, sz)
        # A frame, then rows of lozenges: the net of the Almohad minarets.
        for u0, u1, y0, y1 in ((-3.6, 3.6, 13.0, 13.5), (-3.6, 3.6, 29.5, 30.0), (-3.6, -3.1, 13.5, 29.5), (3.1, 3.6, 13.5, 29.5)):
            wall_box(m, pale, fr, u0, u1, y0, y1, -0.05, 0.12)
        for j in range(8):
            for i in range(3 if j % 2 == 0 else 2):
                u = (i - (1.0 if j % 2 == 0 else 0.5)) * 2.0
                y = 14.6 + 1.95 * j
                on_wall(m, pale, fr, [(u, y - 0.95), (u + 0.85, y), (u, y + 0.95), (u - 0.85, y)], -0.05, 0.1)
        for y in (8.6, 11.0):
            arch_panel(m, dark, fr, 0.0, y, 0.8, 1.5)
        fr = (x + sx * 2.3, z + sz * 2.3, abs(sz), abs(sx), sx, sz)
        arch_panel(m, pale, fr, 0.0, 33.6, 2.6, 4.0, d1=0.06)
        arch_panel(m, dark, fr, 0.0, 33.6, 1.6, 3.2, d1=0.12)


def zaytuna_build(m):
    zaytuna_real(m)
    finish(m, ZAY_ID)


ZAY_LAT2, ZAY_LON2 = origin_at(zaytuna_build, ZAY_ID, ZAY_LAT, ZAY_LON, ZAY_HEADING)


@landmark(
    ZAY_ID, "Al-Zaytuna Mosque",
    "The great mosque in the middle of the medina of Tunis, founded in 698 and rebuilt in the 9th century: an arcaded "
    "courtyard, a prayer hall of 15 aisles with two ribbed domes, a loggia raised over the street on white columns, and a "
    "square minaret of 1894, 43 m high, with a net of pale stone on its faces.",
    "Al-Zaytuna Mosque",
    dict(latitude=ZAY_LAT2, longitude=ZAY_LON2, heading_deg=ZAY_HEADING, osm="relation/1552764"),
    storeys=1, jobs=20, basement_levels=0, depth_m=3.0)
def al_zaytuna_mosque(m):
    zaytuna_build(m)


EXTRA[ZAY_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 2000", "open = 8", "close = 12", 'days = "daily"',
    "stay = 30", "outdoor = true"])


# =============================================================================
# Ribat of Monastir
# =============================================================================

RIB_ID = "ribat-of-monastir"
RIB_H = 25.0                   # estimated: the watchtower
RIB_HEADING = 231.0            # the south-west front, with the gate
RIB_LAT, RIB_LON = 35.77616, 10.83291         # Wikidata's point; the plan is drawn about it
RIB_WALL = 9.5                 # estimated
# Metres right (real x, bearing 321) and forward (z, bearing 231) of that point (OSM ways 29152256 and 96261576).
# The ranges round the courtyard: x0, x1, z0, z1, height (estimated).
RIB_RANGES = [
    (-38.0, 35.2, 21.8, 30.4, 9.5), (-39.2, -12.6, -26.0, 10.8, 9.5), (-38.0, -9.0, 10.8, 21.8, 9.5),
    (25.0, 35.0, -26.5, 16.5, 8.6), (17.7, 35.0, 16.5, 21.8, 9.5), (-12.6, 14.6, -26.3, -17.0, 8.6), (14.6, 25.0, -26.5, -22.0, 8.6),
]
# The buttresses and bastions that stand out of the walls: x0, x1, z0, z1, height (estimated).
RIB_BASTIONS = [
    (-41.4, -39.0, 9.2, 15.8, 8.0), (-44.0, -39.0, -1.2, 9.2, 10.4), (-41.5, -39.0, -8.1, -1.2, 8.0), (-26.2, -18.6, -29.2, -26.0, 10.4),
    (-9.0, -1.7, -30.4, -26.0, 10.4), (31.8, 39.0, 25.7, 33.0, 11.0), (34.0, 36.7, -20.7, -15.2, 8.0),
    (-32.4, -27.8, 30.0, 32.2, 8.0),
]
# The round and polygonal towers: x, z, radius, sides, height (estimated).
RIB_TOWERS = [
    (-40.0, -24.6, 3.4, 12, 12.0), (-38.6, 30.0, 2.5, 12, 11.5), (-4.3, 32.0, 4.7, 8, 13.0), (28.6, 32.4, 4.6, 8, 14.0),
    (36.4, 0.8, 3.3, 8, 11.0), (33.6, -31.0, 3.0, 8, 11.0),
]
RIB_NADOR = (-17.4, -6.4, 3.0)                # estimated place and radius
RIB_COURT = (-12.6, 25.0, -17.0, 21.8)


def ribat_parapet(m, x0, x1, z0, z1, y, sides, mat):
    """Merlons with pointed heads along the named sides of a block's top (n: +Z, s: -Z, e: +X, w: -X)."""
    for s in sides:
        a, b = {"n": ((x0, z1 - 0.3), (x1, z1 - 0.3)), "s": ((x0, z0 + 0.3), (x1, z0 + 0.3)),
                "e": ((x1 - 0.3, z0), (x1 - 0.3, z1)), "w": ((x0 + 0.3, z0), (x0 + 0.3, z1))}[s]
        merlons(m, mat, a, b, y, w=1.2, h=1.5, gap=0.9, t=0.6)


def ribat_real(m):
    stone, worn, dark = "render_ochre", "brick_yellow", "window"
    m.box("paving", RIB_COURT[0], RIB_COURT[1], 0.0, 0.12, -22.0, RIB_COURT[3])
    for x0, x1, z0, z1, h in RIB_RANGES:
        m.box(stone, x0, x1, 0.0, h - 0.3, z0, z1)
        m.box("render_cream", x0 + 0.5, x1 - 0.5, h - 0.3, h, z0 + 0.5, z1 - 0.5)          # the plastered terraces
    # The merlons along the outer edges.
    ribat_parapet(m, -38.0, 31.8, 21.8, 30.4, 9.2, "n", stone)
    ribat_parapet(m, -39.2, 0.0, -26.0, 10.8, 9.2, "w", stone)
    ribat_parapet(m, -38.0, 0.0, 10.8, 30.4, 9.2, "w", stone)
    ribat_parapet(m, -39.2, -12.6, -26.0, 0.0, 9.2, "s", stone)
    ribat_parapet(m, 0.0, 35.0, -26.5, 25.0, 8.3, "e", stone)
    ribat_parapet(m, -12.6, 14.6, -26.3, 0.0, 8.3, "s", stone)
    # The north wing beyond the wall, and the slanting wall that leads to it.
    poly_prism(m, stone, [(-1.7, -26.2), (-1.7, -29.0), (14.6, -31.8), (14.6, -26.2)], 0.0, 8.3)
    poly_prism(m, stone, [(14.6, -26.4), (13.4, -43.7), (29.8, -44.4), (31.4, -26.4)], 0.0, 8.0)
    poly_prism(m, "render_cream", [(15.2, -27.0), (14.0, -43.1), (29.3, -43.7), (30.8, -27.0)], 8.0, 8.2)
    for a, b in (((13.6, -43.4), (29.6, -44.1)), ((14.9, -26.4), (13.7, -43.4)), ((31.1, -28.0), (29.5, -44.1))):
        merlons(m, stone, a, b, 8.0, w=1.2, h=1.5, gap=0.9, t=0.6)
    for x0, x1, z0, z1, h in RIB_BASTIONS:
        m.box(worn, x0, x1, 0.0, h, z0, z1)
        if h > 9.5:
            ribat_parapet(m, x0, x1, z0, z1, h, "nsew", stone)
    # The towers: a foot that spreads, the drum, a string course, merlons.
    for x, z, r, seg, h in RIB_TOWERS:
        m.frustum(worn, x, z, r + 0.35, r, 0.0, 3.5, seg=seg)
        m.frustum(worn, x, z, r, r, 3.5, h - 0.4, seg=seg)
        m.frustum(stone, x, z, r + 0.2, r + 0.2, h - 1.3, h, seg=seg)
        ring_merlons(m, stone, x, z, r * math.cos(math.pi / seg) + 0.1, 8, h, w=1.1, h=1.3)
        for k in range(3):
            a = math.atan2(z, x) + (k - 1) * 0.8
            d = r * math.cos(math.pi / seg) - 0.15
            fr = (x + d * math.cos(a), z + d * math.sin(a), -math.sin(a), math.cos(a), math.cos(a), math.sin(a))
            wall_box(m, dark, fr, -0.35, 0.35, h - 4.0, h - 2.8, -0.2, 0.32)
    # The gate: a block standing out of the front with a tall horseshoe arch, steps before it.
    m.box(worn, 8.2, 14.6, 0.0, 11.5, 29.0, 33.4)
    ribat_parapet(m, 8.2, 14.6, 29.0, 33.4, 11.5, "nsew", stone)
    fr = (11.4, 33.4, 1, 0, 0, 1)
    arch_panel(m, "render_cream", fr, 0.0, 0.0, 4.4, 6.8, d1=0.06, seg=8)
    arch_panel(m, "door", fr, 0.0, 0.0, 2.9, 5.0, d1=0.12, seg=8)
    wall_box(m, "render_cream", fr, -1.6, 1.6, 7.6, 8.6, -0.05, 0.1)
    # Loopholes along the outer walls.
    for k in range(9):
        for x, z, fr in ((-33.0 + 6.0 * k, 30.4, (0, 30.4, 1, 0, 0, 1)), (-34.5 + 5.6 * k, -26.0, (0, -26.0, 1, 0, 0, -1))):
            if fr[5] > 0 and (-9.5 < x < 0.9 or 7.5 < x < 15.2 or x > 23):
                continue
            if fr[5] < 0 and (x > -10 or -27 < x < -18):
                continue
            wall_box(m, dark, fr, x - 0.3, x + 0.3, 5.2, 6.6, -0.1, 0.08)
        z = -20.0 + 5.4 * k
        if not (-3.5 < z < 5.0 or z < -14.5):
            wall_box(m, dark, (35.0, 0, 0, 1, 1, 0), z - 0.3, z + 0.3, 5.0, 6.4, -0.1, 0.08)
    # The courtyard's faces: two tiers of arches, the cells' doors below.
    for a, b, out, h in (((-9.0, 21.8), (17.7, 21.8), (5, 0), 9.5), ((25.0, -21.0), (25.0, 16.5), (0, 0), 8.6),
                         ((-12.6, 10.6), (-12.6, -12.0), (0, 0), 9.5), ((-12.6, -17.0), (14.6, -17.0), (0, 0), 8.6)):
        fr, length = wall(a, b, out)
        n = int(length // 3.7)
        for k in range(n):
            u = length * (k + 0.5) / n
            arch_panel(m, "render_cream", fr, u, 0.0, 2.6, 3.9, d1=0.05)
            arch_panel(m, "door" if k % 2 else dark, fr, u, 0.0, 1.8, 3.2, d1=0.1)
            if h > 9:
                arch_panel(m, dark, fr, u, 5.2, 1.3, 2.2)
            else:
                wall_box(m, dark, fr, u - 0.4, u + 0.4, 5.4, 6.8, -0.05, 0.08)
    # The old core's stair and small dome over the prayer room (now the museum), low huts of the stairheads.
    for k in range(18):
        m.box(worn, -8.9, -5.9, 0.0, 9.2 * (k + 1) / 18, 10.8 + 11.0 * k / 18, 21.8)
    m.cbox("render_cream", -28.0, 6.0, 5.4, 5.4, 9.2, 11.2)
    dome(m, "render_cream", -28.0, 6.0, 11.2, 2.4, 2.2, seg=12, rings=4)
    m.box("paving", -33.5, -22.0, 9.3, 9.56, -21.0, -11.5)                                 # the second, smaller court's terrace
    for x, z in ((-32.0, 18.0), (20.5, 25.0), (30.0, -10.0)):
        m.cbox(worn, x, z, 3.0, 3.6, 8.5, 11.6)
    # The watchtower: a square foot, the round shaft, its platform with merlons, the lookout's turret and its cap.
    x, z, r = RIB_NADOR
    m.cbox(worn, x, z, 7.6, 7.6, 9.0, 11.2)
    m.frustum(stone, x, z, r + 0.3, r - 0.35, 11.2, 20.6, seg=16)
    m.frustum(worn, x, z, r - 0.35, r + 0.1, 20.6, 21.2, seg=16)
    m.frustum(stone, x, z, r + 0.1, r + 0.1, 21.2, 21.8, seg=16)
    ring_merlons(m, stone, x, z, r + 0.05, 10, 21.8, w=1.0, h=1.0, t=0.4)
    m.frustum(stone, x, z, 1.35, 1.25, 21.8, 24.1, seg=10)
    dome(m, "render_cream", x, z, 24.1, 1.35, RIB_H - 24.1, seg=10, rings=3)
    for k in range(5):
        a = 0.9 + 1.7 * k
        d = r + 0.3 - 0.65 * (1.6 + 1.9 * k) / 9.4 - 0.12
        fr = (x + d * math.cos(a), z + d * math.sin(a), -math.sin(a), math.cos(a), math.cos(a), math.sin(a))
        wall_box(m, dark, fr, -0.25, 0.25, 12.4 + 1.9 * k, 13.6 + 1.9 * k, -0.2, 0.2)


def ribat_build(m):
    ribat_real(m)
    finish(m, RIB_ID)


RIB_LAT2, RIB_LON2 = origin_at(ribat_build, RIB_ID, RIB_LAT, RIB_LON, RIB_HEADING)


@landmark(
    RIB_ID, "Ribat of Monastir",
    "The fortified monastery on Monastir's shore, founded in 796 and enlarged for centuries after: walls with merlons and "
    "round and many-sided towers close a block some 80 m across round its courtyard, and the round watchtower inside "
    "looks out over the sea.",
    "Ribat of Monastir",
    dict(latitude=RIB_LAT2, longitude=RIB_LON2, heading_deg=RIB_HEADING, osm="way/29152256"),
    storeys=2, jobs=15, basement_levels=0, depth_m=3.0)
def ribat_of_monastir(m):
    ribat_build(m)


EXTRA[RIB_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1200", "open = 8", "close = 17", 'days = "daily"',
    "ticket = 3", "stay = 60", "outdoor = true", 'owner = "state"'])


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
        f"heading_deg = {num(loc['heading_deg'])}",
        f"osm = {quote(loc['osm'])}",
        "",
    ]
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
        text = f.read().replace("europe_city.py", SCRIPT)
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
