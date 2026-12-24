#!/usr/bin/env python3
"""Generates the base game's landmarks of Algeria.

    python3 Tools/assets/landmarks_dz.py [--list]

core.landmarks-dz: unique landmarks that stand for real structures in Algeria, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries
232, 297 and 298, issue #1586). One pack for the country, built as landmarks_ma.py is; the models are original and
stylised, true to the scale of the figures below, never traced from drawings or photographs.

Names: the usual English names (the Arabic ones come later as the assets' own translations, issue #821).

Figures and where they come from (OpenStreetMap objects read with the Overpass API and Wikidata read with its SPARQL
endpoint, on 23 December 2026; "estimated" is chosen here for the model and is in neither source; "stylised" is the
model's simplification):

- Notre-Dame d'Afrique, Algiers (1872, Jean-Eugene Fromageau). Wikidata Q2088381: inception 2 July 1872, no height or
  size. OSM way 26614341 (building=basilica) and its building parts give the plan the model draws: the round drum of
  the dome (way 1420070458, 11.8 m across) over the crossing and its four walls (ways 1420084075 to 1420084078); the
  three rounded arms (ways 1420084071, 1420084072 and 1420070460); the short nave (way 1420070476) with a round turret
  on each side (ways 1420070462 and 1420070452); the porch, 20.5 by 7.5 m, under three small domes (ways 1420070473 to
  1420070475); four diagonal buttresses (ways 1420084073, 1420070477 to 1420070479); behind, the sacristy and the bell
  tower (way 1420070455). The nave runs along bearing 53.4 degrees to the porch over the bay: that is the heading; the
  plan is drawn about Wikidata's coordinate. No source gives a height (OSM's parts carry none), so all are estimated
  from the building's proportions: nave 18 m, the gables of the crossing 22 m, the drum 27.3 m, the dome 34.4 m, the
  cross 39 m, the bell tower 32 m. Stylised: the bands of blue and white tiles, the drum's columns, the statue on the
  gable (a plain figure), the steps round the porch (OSM maps none). The dome is of pale grey stone, as it stands. The
  attraction (free, its capacity and stay) is estimated.
- Santa Cruz Fort, Oran (Spanish, 1577 to 1604: Wikipedia, "Fort of Santa Cruz (Oran)"). OSM node 12433045874
  (historic=castle, wikidata Q524667) is the fort; its walls are mapped one by one and the model joins them: the outer
  wall (way 1343713996), the west bastion (way 1343713997), the walls of the passage between them (ways 1343713998,
  1343714004 and 1343714009), the keep (way 1343714005), a small building (way 1343714006), the court west of the keep
  (way 1343713999) and the round turret (way 1343714007, 4.4 m across). 121 by 45 m along bearings 63 and 153 degrees;
  the heading is 153, the long side over the city. No source gives a height: estimated, the outer walls 11 m, the
  west bastion 9 m and the keep 19.2 m to the parapets, the sentry box on the keep 23.1 m. The fort stands on a rocky peak
  about 400 m above the sea; the model stands on level ground and the rock is not drawn. Stylised: the battered faces,
  the parapets and their embrasures, the gates and stairs. The attraction (outdoor, its capacity and stay) is estimated.
- Sidi M'Cid Bridge, Constantine (Ferdinand Arnodin, opened 19 April 1912: Wikipedia). Wikidata Q12205505: 164 m
  long, 175 m high; the plate on the bridge gives 160 m long, 5.80 m wide, 175 m high, 1912. OSM: the bridge's outline
  way 368499974 (159 by 7.6 m) and its road, way 182691971 (highway=secondary, lanes=1, maxspeed=10, suspension),
  straight, bearing 46.1 degrees (the heading). The model has OSM's length, 159.1 m, the plate's width for the deck and
  OSM's 7.6 m across the towers. The road runs 48 m above the ground at the model's origin, not 175 m: the game's
  elevation data smooths the narrow gorge away (583 m at the middle, 628 to 636 m at the bridge's ends), and 48 m brings
  the road to both rims (seen in the game, 24 December 2026). The one lane serves both directions (OSM lanes 1, not one way): the deck declares it as taken in turns
  (alternating, issue #926). No footway is mapped on it. Estimated: the two stone towers (18 m above the road, their
  pointed portals 4.4 m wide), their centres 3 m inside the road's ends, the cables' sag, the stays and hangers
  (Arnodin's mixed system: stays from the towers over the outer quarters, hangers in the middle), the anchorages 21 m
  behind the towers' centres. The rock under the towers and anchorages is drawn down to the origin's ground so that
  nothing hangs in the air: on a real map it stands inside the cliffs. The attraction (OSM tourism=attraction; free,
  always open, its capacity and stay) is estimated.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); all are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-dz/ the same
way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, PER_DEGREE, coord, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_dz.py"

PACK_ID = "core.landmarks-dz"
PACK = dict(
    name="Landmarks of Algeria",
    description="Unique landmarks of Algeria at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Algeria, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at = KIT.finish, KIT.origin_at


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


# ---- shapes: walls with arched openings, domes, blocks on any outline ----------------------------------------------

def slab(m, mat, poly, w0, w1, axis="z"):
    """A convex polygon of (u, y) corners, w0 to w1 thick along the axis: u is x for axis z, z for axis x."""
    n = len(poly)
    p = [((u, y, w) if axis == "z" else (w, y, u)) for w in (w0, w1) for u, y in poly]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def round_levels(y0, half, spring, n=5):
    """A round-headed opening as (height, half width) levels."""
    arc = [(spring + half * math.sin(math.pi / 2 * k / n), half * math.cos(math.pi / 2 * k / n)) for k in range(n)]
    return [(y0, half)] + arc + [(spring + half, 0.0)]


def pointed_levels(y0, half, spring, radius, n=5):
    """A pointed opening: two arcs of `radius` from the springing line."""
    rise = math.sqrt(radius * radius - (radius - half) ** 2)
    arc = [(spring + rise * k / n, math.sqrt(max(0.0, radius * radius - (rise * k / n) ** 2)) - (radius - half)) for k in range(n)]
    return [(y0, half)] + arc + [(spring + rise, 0.0)]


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


def dome(m, mat, cx, cz, rx, rz, y, rise, seg=16, rings=5):
    """The upper half of an ellipsoid standing on y."""
    p = []
    for r in range(rings):
        phi = math.pi / 2 * r / rings
        for i in range(seg):
            a = 2 * math.pi * (i + 0.5) / seg
            p.append((cx + rx * math.cos(phi) * math.cos(a), y + rise * math.sin(phi), cz + rz * math.cos(phi) * math.sin(a)))
    p.append((cx, y + rise, cz))
    faces = [tuple(range(seg))]
    for r in range(rings - 1):
        faces += [(r * seg + i, r * seg + (i + 1) % seg, (r + 1) * seg + (i + 1) % seg, (r + 1) * seg + i) for i in range(seg)]
    faces += [((rings - 1) * seg + i, (rings - 1) * seg + (i + 1) % seg, rings * seg) for i in range(seg)]
    m.solid(mat, p, faces)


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
# Notre-Dame d'Afrique, Algiers
# =============================================================================

ND_ID = "notre-dame-d-afrique"
ND_LAT, ND_LON = 36.801111, 3.0425     # Wikidata; the plan is drawn about it
ND_HEADING = 53.4                      # the nave's axis, towards the porch (OSM)
ND_CX, ND_CZ = 11.75, -0.2             # the dome's centre (way 1420070458), metres right and forward of that point
ND_NAVE_H = 18.0                       # estimates from here on
ND_GABLE_H = 22.0
ND_DRUM_H = 27.3
ND_DOME_H = 33.4
ND_TOP = 39.0
ND_TOWER_H = 32.0

ND_WALL, ND_STONE, ND_TILE, ND_DOME = "render_cream", "render_ochre", "blue_paint", "concrete_light"


def nd_gable(m, uc, half, w0, w1, axis, outer):
    """A wall of the crossing or the front: to the nave's height, then a round gable edged with blue tiles."""
    rise = ND_GABLE_H - ND_NAVE_H
    r = (half * half + rise * rise) / (2 * rise)
    yc = ND_GABLE_H - r
    a = math.degrees(math.asin(half / r))
    pts = [(uc + r * math.cos(math.radians(90 - a + 2 * a * k / 10)), yc + r * math.sin(math.radians(90 - a + 2 * a * k / 10))) for k in range(11)]
    slab(m, ND_WALL, pts, w0, w1, axis)
    f0, f1 = sorted((w1 if outer > 0 else w0, (w1 + 0.12) if outer > 0 else (w0 - 0.12)))
    arch_ring(m, ND_TILE, uc, yc, r - 1.7, r - 0.45, f0, f1, axis, 90 - a, 90 + a, 10)
    arch_ring(m, "trim_white", uc, yc, r - 0.35, r + 0.25, w0 - 0.15, w1 + 0.15, axis, 90 - a, 90 + a, 10)


def nd_turret(m, x, z, r, y0, y1, seg=10):
    """A round turret: a band of tiles, an open lantern of small columns, a little dome and its point."""
    m.frustum(ND_WALL, x, z, r, r, y0, y1 - 1.6, seg=seg)
    m.frustum(ND_TILE, x, z, r + 0.08, r + 0.08, y1 - 1.6, y1 - 0.3, seg=seg)
    m.frustum("trim_white", x, z, r + 0.25, r + 0.25, y1 - 0.3, y1, seg=seg)
    m.frustum("window", x, z, r * 0.62, r * 0.62, y1, y1 + 2.2, seg=seg)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.cbox(ND_WALL, x + r * 0.82 * math.cos(a), z + r * 0.82 * math.sin(a), 0.28, 0.28, y1, y1 + 2.2)
    m.frustum("trim_white", x, z, r + 0.1, r + 0.1, y1 + 2.2, y1 + 2.5, seg=seg)
    dome(m, ND_DOME, x, z, r * 0.95, r * 0.95, y1 + 2.5, r * 1.25, seg=seg, rings=4)
    m.frustum("iron", x, z, 0.09, 0.0, y1 + 2.4 + r * 1.25, y1 + 3.6 + r * 1.25, seg=4)


def nd_arm(m, cx, cz, rx, rz, mid, spread):
    """A rounded arm: battered base, arcade of windows, cornice and half dome (the hidden half stands in the crossing).
    mid, spread: the middle and half width, in degrees (0 = +X, 90 = +Z), of the visible side."""
    m.frustum(ND_STONE, cx, cz, rx + 0.35, rx + 0.1, 0.0, 2.6, seg=24, rz0=rz + 0.35, rz1=rz + 0.1)
    m.frustum(ND_WALL, cx, cz, rx, rx, 2.6, 11.0, seg=24, rz0=rz, rz1=rz)
    m.frustum(ND_STONE, cx, cz, rx + 0.12, rx + 0.12, 6.3, 6.7, seg=24, rz0=rz + 0.12, rz1=rz + 0.12)
    m.frustum("trim_white", cx, cz, rx + 0.4, rx + 0.4, 10.3, 11.0, seg=24, rz0=rz + 0.4, rz1=rz + 0.4)
    n = 7
    for k in range(n):
        a = math.radians(mid + spread * (2 * k / (n - 1) - 1))
        ca, sa = math.cos(a), math.sin(a)
        px, pz = cx + rx * ca, cz + rz * sa
        ln = math.hypot(ca / rx, sa / rz)
        nx, nz = ca / rx / ln, sa / rz / ln
        q = [(px + nx * d - nz * o, pz + nz * d + nx * o) for o, d in ((-0.55, -0.3), (0.55, -0.3), (0.55, 0.1), (-0.55, 0.1))]
        poly_prism(m, "window", q, 7.2, 9.8)
    dome(m, ND_DOME, cx, cz, rx - 0.2, rz - 0.2, 11.0, 5.6, seg=24, rings=5)


def notre_dame_real(m):
    x0, x1 = 5.05, 18.5                 # the nave's side walls (way 1420070476)
    cx, cz = ND_CX, ND_CZ
    # The steps round the porch (stylised), then the porch: three bays, each with its door, its round gable and its dome.
    for k in range(5):
        m.box("paving" if k % 2 else "concrete_light", -1.6 + 0.45 * k, 24.6 - 0.45 * k, 0.28 * k, 0.28 * (k + 1), 20.0, 32.0 - 0.5 * k)
    py = 1.4
    zf = 28.4
    m.box(ND_WALL, 1.2, 21.8, py, 8.2, 20.7, zf - 1.2)
    bays = ((1.2, 8.4, 5.2), (8.4, 15.2, 12.0), (15.2, 21.8, 18.5))
    for u0, u1, uc in bays:
        lv = round_levels(py, 1.75, 5.2)
        arch_wall(m, ND_WALL, u0, u1, 8.2, uc, lv, zf - 1.2, zf)
        arch_panel(m, "door", uc, lv, zf - 1.25, zf - 0.95)
        arch_ring(m, "trim_white", uc, 5.2, 1.75, 2.15, zf - 0.05, zf + 0.12, n=8)
        # the bay's round gable
        rise, half = 1.7, 2.9
        r = (half * half + rise * rise) / (2 * rise)
        a = math.degrees(math.asin(half / r))
        pts = [(uc + r * math.cos(math.radians(90 - a + 2 * a * j / 8)), 8.2 + rise - r + r * math.sin(math.radians(90 - a + 2 * a * j / 8))) for j in range(9)]
        slab(m, ND_WALL, pts, zf - 0.9, zf)
        arch_ring(m, "trim_white", uc, 8.2 + rise - r, r - 0.1, r + 0.2, zf - 1.0, zf + 0.15, a0=90 - a, a1=90 + a, n=8)
        m.frustum("trim_white", uc, 25.0, 2.4, 2.4, 8.2, 8.7, seg=16)
        dome(m, ND_DOME, uc, 25.0, 2.2, 2.2, 8.7, 2.3, seg=16, rings=4)
    for x in (1.2, 8.4, 15.2, 21.8):
        m.cbox(ND_STONE, x, zf, 0.9, 0.7, py, 8.6)
        m.cbox("trim_white", x, zf, 1.1, 0.9, 8.6, 8.9)
    m.box("trim_white", 1.0, 22.0, 8.0, 8.3, 20.6, zf + 0.1)
    for x, s in ((1.2, -1), (21.8, 1)):                                         # the porch's sides: a blind arch each
        lv = round_levels(py + 0.6, 1.5, 4.8)
        a, b = sorted((x, x + 0.08 * s))
        arch_panel(m, ND_STONE, 24.2, lv, a, b, axis="x")

    # The nave: stone base, paired windows, the band of blue tiles, a low roof.
    m.box(ND_STONE, x0 - 0.25, x1 + 0.25, 0.0, 2.6, 6.3, 20.7)
    m.box(ND_WALL, x0, x1, 2.6, ND_NAVE_H, 6.3, 20.7)
    m.box(ND_TILE, x0 - 0.1, x1 + 0.1, 16.0, 17.4, 8.0, 20.6)
    m.box("trim_white", x0 - 0.3, x1 + 0.3, 17.4, ND_NAVE_H, 8.0, 20.7)
    m.gable_roof("zinc", x0, x1, 6.3, 20.0, ND_NAVE_H, 1.6, along="z")
    for x, s in ((x0, -1), (x1, 1)):
        a, b = sorted((x, x + 0.1 * s))
        for zc in (10.3, 11.7, 17.0, 18.4):
            arch_panel(m, "window", zc, round_levels(9.5, 0.42, 13.6, 3), a, b, axis="x")
        for zc in (9.0, 14.0, 19.6):
            c, d = sorted((x, x + 0.45 * s))
            m.box(ND_STONE, c, d, 0.0, 15.6, zc - 0.45, zc + 0.45)
    for tx, r in ((5.2, 2.1), (18.6, 2.35)):                                    # the low round turrets beside the nave
        m.frustum(ND_WALL, tx, 14.0, r, r, 0.0, 7.6, seg=16)
        m.frustum("trim_white", tx, 14.0, r + 0.2, r + 0.2, 7.6, 8.1, seg=16)
        dome(m, ND_DOME, tx, 14.0, r, r, 8.1, 2.4, seg=16, rings=4)
    # The front's gable over the porch: a pair of windows, the tiled band, the statue; a tall turret at each corner.
    mid = (x0 + x1) / 2
    nd_gable(m, mid, (x1 - x0) / 2, 19.9, 20.7, "z", 1)
    for xc in (mid - 0.85, mid + 0.85):
        arch_panel(m, "window", xc, round_levels(12.4, 0.55, 15.0, 4), 20.65, 20.82)
        arch_ring(m, "trim_white", xc, 15.0, 0.55, 0.8, 20.65, 20.9, n=6)
    m.cbox("trim_white", mid, 20.3, 1.0, 0.9, ND_GABLE_H, ND_GABLE_H + 0.7)
    m.frustum(ND_DOME, mid, 20.3, 0.42, 0.26, ND_GABLE_H + 0.7, ND_GABLE_H + 2.5, seg=8)
    m.ellipsoid(ND_DOME, mid, ND_GABLE_H + 2.72, 20.3, 0.22, 0.27, 0.22, seg=8, rings=4)
    for tx in (x0 - 0.2, x1 + 0.2):
        nd_turret(m, tx, 19.4, 1.35, 0.0, ND_NAVE_H + 1.8)

    # The crossing: a square block, its four gabled walls (ways 1420084075 to 1420084078), the diagonal buttresses.
    m.box(ND_WALL, 5.1, 18.7, 0.0, 20.2, -7.0, 6.3)
    m.box(ND_WALL, 4.9, 18.9, 0.0, ND_NAVE_H, -8.8, -7.0)
    m.box(ND_WALL, 3.3, 5.1, 0.0, ND_NAVE_H, -6.9, 6.3)
    m.box(ND_WALL, 18.7, 20.6, 0.0, ND_NAVE_H, -7.0, 6.3)
    m.box(ND_WALL, 5.05, 18.5, ND_NAVE_H, ND_NAVE_H + 0.05, 6.3, 8.2)
    nd_gable(m, 11.8, 6.8, 6.9, 8.2, "z", 1)
    nd_gable(m, 11.9, 6.9, -8.8, -7.4, "z", -1)
    nd_gable(m, -0.3, 6.5, 3.3, 4.8, "x", -1)
    nd_gable(m, -0.4, 6.6, 19.1, 20.6, "x", 1)
    for q in ([(3.3, -6.2), (5.2, -6.2), (5.3, -8.1), (2.9, -10.3), (0.9, -8.6)],
              [(5.0, 8.3), (2.2, 10.9), (0.2, 9.2), (3.3, 6.3), (5.1, 6.3)],
              [(18.5, 8.2), (20.9, 10.6), (23.1, 8.8), (20.6, 6.2), (18.5, 6.3)],
              [(18.9, -8.8), (21.8, -11.5), (24.1, -10.4), (20.6, -7.1), (18.9, -7.0)]):
        poly_prism(m, ND_STONE, q, 0.0, 4.0, grow=0.2)
        poly_prism(m, ND_WALL, q, 4.0, 14.5)
        poly_prism(m, "trim_white", q, 14.5, 15.0, grow=0.2)
    for tx, tz in ((3.9, -7.6), (3.9, 7.5), (19.8, 7.4), (19.9, -7.9)):
        nd_turret(m, tx, tz, 1.15, 14.0, 19.4)
    nd_arm(m, 3.3, 0.0, 7.3, 6.25, 180.0, 62.0)
    nd_arm(m, 20.6, -0.5, 7.9, 6.65, 0.0, 62.0)
    nd_arm(m, 11.9, -8.6, 6.8, 5.95, 270.0, 62.0)

    # The drum: base, ring of columns before a windowed wall, cornice; the ribbed dome, its lantern and the cross.
    m.frustum(ND_WALL, cx, cz, 6.5, 6.3, 20.0, 21.6, seg=24)
    m.frustum("trim_white", cx, cz, 6.5, 6.5, 21.6, 22.0, seg=24)
    m.frustum(ND_WALL, cx, cz, 5.1, 5.1, 22.0, 26.2, seg=24)
    for k in range(24):
        a = 2 * math.pi * k / 24
        ca, sa = math.cos(a), math.sin(a)
        if k % 2:
            q = [(cx + 5.0 * ca - sa * o + ca * d, cz + 5.0 * sa + ca * o + sa * d) for o, d in ((-0.42, -0.2), (0.42, -0.2), (0.42, 0.2), (-0.42, 0.2))]
            poly_prism(m, "window", q, 22.6, 25.4)
        else:
            m.frustum("trim_white", cx + 5.85 * ca, cz + 5.85 * sa, 0.27, 0.22, 22.0, 26.2, seg=6)
    m.frustum(ND_WALL, cx, cz, 6.2, 6.2, 26.2, 26.7, seg=24)
    m.frustum("trim_white", cx, cz, 6.2, 6.6, 26.7, ND_DRUM_H, seg=24)
    dome(m, ND_DOME, cx, cz, 5.9, 5.9, ND_DRUM_H, ND_DOME_H - ND_DRUM_H, seg=24, rings=7)
    m.frustum("trim_white", cx, cz, 0.95, 0.8, ND_DOME_H - 0.3, ND_DOME_H + 0.5, seg=12)
    m.frustum(ND_DOME, cx, cz, 0.7, 0.15, ND_DOME_H + 0.5, ND_DOME_H + 1.3, seg=12)
    m.cbox("iron", cx, cz, 0.28, 0.28, ND_DOME_H + 1.2, ND_TOP)
    m.box("iron", cx - 1.15, cx + 1.15, ND_TOP - 1.75, ND_TOP - 1.45, cz - 0.14, cz + 0.14)

    # Behind the apse: the passage with its two round bays, the sacristy, the bell tower.
    m.box(ND_WALL, 10.0, 14.4, 0.0, 6.4, -18.4, -14.0)
    m.box("trim_white", 9.8, 14.6, 6.4, 6.8, -18.4, -14.2)
    for tx in (10.4, 14.1):
        m.frustum(ND_WALL, tx, -16.45, 1.2, 1.2, 0.0, 5.6, seg=12)
        dome(m, ND_DOME, tx, -16.45, 1.2, 1.2, 5.6, 1.2, seg=12, rings=3)
    m.box(ND_STONE, 5.45, 19.35, 0.0, 1.6, -22.45, -18.25)
    m.box(ND_WALL, 5.6, 19.2, 1.6, 8.0, -22.3, -18.4)
    m.box("trim_white", 5.4, 19.4, 8.0, 8.5, -22.5, -18.2)
    for x in (7.4, 9.0, 15.8, 17.4):
        arch_panel(m, "window", x, round_levels(3.2, 0.45, 5.4, 3), -18.45, -18.3)
        arch_panel(m, "window", x, round_levels(3.2, 0.45, 5.4, 3), -22.4, -22.25)
    for x in (5.6, 19.2):
        for z in (-22.3, -18.4):
            m.cbox(ND_WALL, x, z, 0.9, 0.9, 0.0, 9.0)
            m.cbox(ND_DOME, x, z, 0.6, 0.6, 9.0, 9.7)
    m.frustum(ND_WALL, 12.0, -19.8, 1.5, 1.5, 8.5, 9.6, seg=12)
    dome(m, ND_DOME, 12.0, -19.8, 1.5, 1.5, 9.6, 1.5, seg=12, rings=3)
    tx, tz, h = 12.3, -23.7, 1.85
    m.cbox(ND_STONE, tx, tz, 2 * h + 0.4, 2 * h + 0.4, 0.0, 2.6)
    m.cbox(ND_WALL, tx, tz, 2 * h, 2 * h, 2.6, 24.2)
    for y in (9.4, 24.2):
        m.cbox("trim_white", tx, tz, 2 * h + 0.4, 2 * h + 0.4, y, y + 0.45)
    for s in (-1, 1):
        for o in (-1, 1):
            m.cbox(ND_WALL, tx + s * h, tz + o * h, 0.7, 0.7, 0.0, 24.2)        # the corners' pilasters
            m.frustum(ND_DOME, tx + s * (h - 0.1), tz + o * (h - 0.1), 0.3, 0.0, 25.7, 27.2, seg=6)
        w = sorted((s * h, s * (h + 0.1)))
        for o in (-0.7, 0.7):
            lv = round_levels(11.2, 0.42, 20.6, 4)
            arch_panel(m, "window", tx + o, lv, tz + w[0], tz + w[1])
            arch_panel(m, "window", tz + o, lv, tx + w[0], tx + w[1], axis="x")
        m.box(ND_TILE, tx - 1.5, tx + 1.5, 22.0, 23.3, tz + w[0], tz + w[1])
        m.box(ND_TILE, tx + w[0], tx + w[1], 22.0, 23.3, tz - 1.5, tz + 1.5)
    m.cbox(ND_WALL, tx, tz, 2 * h + 0.2, 2 * h + 0.2, 24.65, 25.4)
    m.cbox("trim_white", tx, tz, 2 * h + 0.6, 2 * h + 0.6, 25.4, 25.7)
    m.frustum(ND_WALL, tx, tz, 1.5, 1.5, 25.7, 27.4, seg=8)
    m.frustum("trim_white", tx, tz, 1.65, 1.65, 27.4, 27.7, seg=8)
    dome(m, ND_DOME, tx, tz, 1.5, 1.5, 27.7, 2.3, seg=12, rings=4)
    m.cbox("iron", tx, tz, 0.16, 0.16, 29.9, ND_TOWER_H)
    m.box("iron", tx - 0.55, tx + 0.55, ND_TOWER_H - 0.85, ND_TOWER_H - 0.68, tz - 0.08, tz + 0.08)


def notre_dame_build(m):
    notre_dame_real(m)
    finish(m, ND_ID)


ND_LAT2, ND_LON2 = origin_at(notre_dame_build, ND_ID, ND_LAT, ND_LON, ND_HEADING)


@landmark(
    ND_ID, "Notre-Dame d'Afrique",
    "The basilica of Our Lady of Africa on its headland over the Bay of Algiers, consecrated in 1872 (Jean-Eugene "
    "Fromageau): neo-Byzantine, three rounded arms and a short nave round a tall drum and dome, bands of blue tiles "
    "under the gables, and a square bell tower behind.",
    "Notre-Dame d'Afrique",
    dict(latitude=ND_LAT2, longitude=ND_LON2, heading_deg=ND_HEADING, osm="way/26614341"),
    storeys=2, jobs=10, basement_levels=0, depth_m=4.0)
def notre_dame_d_afrique(m):
    notre_dame_build(m)


EXTRA[ND_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 2500", "stay = 45", "outdoor = false"])


# =============================================================================
# Santa Cruz Fort, Oran
# =============================================================================

SC_ID = "santa-cruz-fort-oran"
SC_LAT, SC_LON = 35.70925, -0.66495    # the middle of the mapped walls; the plan is drawn about it
SC_HEADING = 153.0                     # the keep's and the court's walls (OSM), the long side over the city
# Metres right (real x: west-south-west) and forward (z: south-south-east) of that point, from the OSM walls.
SC_MAIN = [(46.0, 16.0), (37.5, 11.4), (22.3, 10.5), (20.7, 13.2), (3.8, 11.5), (0.7, 16.6), (-11.9, 19.2), (-14.3, 8.5),
           (-31.2, 5.3), (-32.9, 8.4), (-46.6, 11.9), (-46.1, 1.0), (-44.1, 0.2), (-37.4, -4.8), (-40.5, -10.8), (-49.9, -17.1),
           (-41.8, -19.4), (-35.0, -28.3), (-25.1, -21.7), (-18.6, -12.7), (-1.6, -11.9), (-1.4, -14.7), (1.0, -14.8),
           (32.1, -16.2), (43.8, -25.4), (50.5, -20.6), (46.7, -12.0), (37.8, -9.5), (38.6, 3.0), (42.7, 4.7), (44.2, 6.0),
           (48.5, 14.5)]                                                        # ways 1343713996, 1343713998, 1343714004
SC_WEST = [(52.3, -15.0), (55.1, -15.1), (68.9, -12.6), (70.8, -10.7), (71.3, -8.5), (70.6, -6.3), (63.8, -2.4), (60.2, 0.8),
           (58.8, 7.7), (56.8, 14.9), (54.4, 13.7), (50.6, 4.4), (52.2, 1.1)]   # way 1343713997
SC_PASSAGE = [(50.5, -20.6), (52.3, -15.0), (52.2, 1.1), (50.6, 4.4), (54.4, 13.7), (54.7, 17.5), (46.0, 16.0), (48.5, 14.5),
              (44.2, 6.0), (42.7, 4.7), (38.6, 3.0), (37.8, -9.5), (46.7, -12.0)]
SC_KEEP = [(1.0, -14.2), (1.0, 5.7), (-0.4, 7.6), (-10.8, 7.7), (-11.3, 4.2), (-11.3, 0.3), (-16.5, -0.1), (-16.4, -12.0),
           (-1.6, -11.3), (-1.4, -14.1)]                                        # way 1343714005
SC_HOUSE = [(-18.5, 0.1), (-26.7, -1.9), (-25.3, -7.1), (-18.8, -5.4)]          # way 1343714006
SC_COURT = [(21.4, -12.9), (21.7, 6.8), (1.0, 5.7), (1.0, -12.9)]               # way 1343713999
SC_TURRET = (36.9, -15.8, 2.2)                                                  # way 1343714007
SC_WALL_H, SC_WEST_H, SC_KEEP_H = 9.8, 7.8, 18.0                                # the walks (estimates); parapets 1.2 m more


def sc_sentry(m, x, z, y):
    """A stone sentry box on a corner: a corbel, the round box, its cap."""
    m.frustum("render_ochre", x, z, 0.3, 1.25, y - 2.2, y - 0.4, seg=10)
    m.frustum("render_ochre", x, z, 1.25, 1.25, y - 0.4, y + 2.4, seg=10)
    m.frustum("window", x, z, 1.28, 1.28, y + 1.2, y + 1.6, seg=10)
    m.frustum("stone_masonry", x, z, 1.45, 1.45, y + 2.4, y + 2.65, seg=10)
    dome(m, "render_ochre", x, z, 1.25, 1.25, y + 2.65, 1.25, seg=10, rings=3)


def sc_work(m, pts, y, batter, walk="paving"):
    """A bastioned work: battered walls, a string course, the parapet with its embrasures."""
    ring = [p for p in pts] if signed_area(pts) > 0 else list(reversed(pts))
    up = block(m, "render_ochre", ring, 0.0, y, batter, top=walk)
    parapet(m, "stone_masonry", inset(up, -0.12), y - 0.45, y - 0.1, 0.5)
    parapet(m, "render_ochre", up, y - 0.1, y + 1.2, 0.9)
    for a, b in zip(up, up[1:] + up[:1]):
        wall_boxes(m, "concrete_dark", a, b, y + 0.35, y + 1.23, 0.8, 5.0, 0.03, margin=2.2, back=0.93)
    return up


def santa_cruz_real(m):
    sc_work(m, SC_MAIN, SC_WALL_H, 0.8)
    sc_work(m, SC_WEST, SC_WEST_H, 0.6)
    # The passage between the two works, its walls at both ends, the gate in the south one.
    ring = SC_PASSAGE if signed_area(SC_PASSAGE) > 0 else list(reversed(SC_PASSAGE))
    block(m, "stone_masonry", ring, 0.0, 2.4, top="paving")
    lv = round_levels(2.4, 1.3, 4.0, 4)
    slab(m, "render_ochre", [(46.6, 0.0), (55.2, 0.0), (55.2, 2.4), (46.6, 2.4)], 14.9, 15.9)
    arch_wall(m, "render_ochre", 46.6, 55.2, 6.6, 50.9, lv, 14.9, 15.9)
    arch_panel(m, "door", 50.9, lv, 15.2, 15.5)
    m.box("render_ochre", 48.3, 53.0, 0.0, 6.0, -15.6, -14.4)
    for k in range(8):                                                          # steps up to the gate
        m.box("paving", 49.3, 52.5, 0.0, 2.4 - 0.3 * k, 15.9 + 0.35 * k, 16.25 + 0.35 * k)
    # The keep: high, thick walls, small windows, the string course, a gate and an outer stair on the court's side.
    keep = SC_KEEP if signed_area(SC_KEEP) > 0 else list(reversed(SC_KEEP))
    up = block(m, "render_ochre", keep, SC_WALL_H - 0.5, SC_KEEP_H, 0.45, top="paving")
    parapet(m, "stone_masonry", inset(up, -0.12), SC_KEEP_H - 0.5, SC_KEEP_H - 0.1, 0.5)
    parapet(m, "render_ochre", up, SC_KEEP_H - 0.1, SC_KEEP_H + 1.2, 0.8)
    for a, b in zip(up, up[1:] + up[:1]):
        wall_boxes(m, "concrete_dark", a, b, SC_KEEP_H + 0.35, SC_KEEP_H + 1.23, 0.8, 3.8, 0.03, margin=1.6, back=0.83)
        wall_boxes(m, "window", a, b, 14.2, 15.4, 0.7, 4.2, 0.3, margin=1.8, back=0.2)
    lv = round_levels(SC_WALL_H, 1.3, SC_WALL_H + 1.6, 4)
    arch_panel(m, "door", -3.0, lv, 0.8, 1.15, axis="x")
    arch_ring(m, "stone_masonry", -3.0, SC_WALL_H + 1.6, 1.3, 1.75, 0.8, 1.22, axis="x", n=8)
    for k in range(13):
        m.box("stone_masonry", 0.6, 2.4, SC_WALL_H - 0.2, SC_WALL_H + 0.5 * (k + 1), 5.0 - 0.42 * (k + 1), 5.0 - 0.42 * k)
    # The court west of the keep: a lower wall round it with a gate, two vaulted stores along its north side.
    court = SC_COURT if signed_area(SC_COURT) > 0 else list(reversed(SC_COURT))
    parapet(m, "stone_masonry", court, SC_WALL_H - 0.2, SC_WALL_H + 2.8, 0.7)
    arch_panel(m, "door", -2.5, round_levels(SC_WALL_H, 1.1, SC_WALL_H + 1.2, 4), 21.4, 21.75, axis="x")
    for x0 in (4.0, 12.4):
        m.box("render_ochre", x0, x0 + 7.6, SC_WALL_H - 0.2, SC_WALL_H + 2.6, -12.2, -7.4)
        m.gable_roof("stone_masonry", x0 - 0.2, x0 + 7.8, -12.4, -7.2, SC_WALL_H + 2.6, 1.5, along="x")
        for dx in (1.9, 5.7):
            arch_panel(m, "window", x0 + dx, round_levels(SC_WALL_H, 0.7, SC_WALL_H + 1.2, 3), -7.45, -7.3)
    # The small building east of the keep and the round turret at the west end.
    house = SC_HOUSE if signed_area(SC_HOUSE) > 0 else list(reversed(SC_HOUSE))
    block(m, "render_ochre", house, SC_WALL_H - 0.2, SC_WALL_H + 3.4, top="paving")
    parapet(m, "stone_masonry", inset(house, -0.1), SC_WALL_H + 3.1, SC_WALL_H + 3.9, 0.45)
    for a, b in zip(house, house[1:] + house[:1]):
        wall_boxes(m, "window", a, b, SC_WALL_H + 1.4, SC_WALL_H + 2.3, 0.7, 3.0, 0.08, margin=0.8)
    x, z, r = SC_TURRET
    m.frustum("render_ochre", x, z, r + 0.2, r, SC_WALL_H - 0.2, SC_WALL_H + 3.2, seg=16)
    m.frustum("stone_masonry", x, z, r + 0.2, r + 0.2, SC_WALL_H + 3.2, SC_WALL_H + 3.6, seg=16)
    m.frustum("render_ochre", x, z, r, r, SC_WALL_H + 3.6, SC_WALL_H + 4.3, seg=16)
    # Sentry boxes on the salients: the two horns of the east end, the south-west corner, the west bastion, the keep.
    for x, z in ((-45.7, 11.0), (-48.2, -16.8), (-11.3, 18.2), (43.7, -24.3)):
        sc_sentry(m, x, z, SC_WALL_H + 1.2)
    sc_sentry(m, 56.6, 17.0, SC_WEST_H + 1.2)                                   # OSM maps this one as a bulge of the wall
    m.frustum("render_ochre", 56.6, 17.0, 1.7, 1.3, 0.0, SC_WEST_H + 0.8, seg=10)
    poly_prism(m, "render_ochre", [(54.4, 13.7), (56.8, 14.7), (57.4, 16.6), (55.2, 16.6)], 0.0, SC_WEST_H + 1.0)
    sc_sentry(m, 0.4, -13.3, SC_KEEP_H + 1.2)


def santa_cruz_build(m):
    santa_cruz_real(m)
    finish(m, SC_ID)


SC_LAT2, SC_LON2 = origin_at(santa_cruz_build, SC_ID, SC_LAT, SC_LON, SC_HEADING)


@landmark(
    SC_ID, "Santa Cruz Fort",
    "The Spanish fort on the peak of the Aidour above Oran, built between 1577 and 1604 and restored by French military "
    "engineers in the 1850s: long battered walls following the ridge, sharp bastions at both ends, and a high keep in "
    "the middle.",
    "Santa Cruz Fort",
    dict(latitude=SC_LAT2, longitude=SC_LON2, heading_deg=SC_HEADING, osm="node/12433045874"),
    storeys=2, jobs=8, basement_levels=0, depth_m=4.0)
def santa_cruz_fort(m):
    santa_cruz_build(m)


EXTRA[SC_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1500", "stay = 60", "outdoor = true"])


# =============================================================================
# Sidi M'Cid Bridge, Constantine
# =============================================================================

SM_ID = "sidi-m-cid-bridge"
SM_A, SM_B = (36.3720316, 6.6137923), (36.3730226, 6.6150726)       # the road's ends (way 182691971)
SM_ROAD = 48.0                         # above the ground at the origin as the game has it: level with the rims (175 m in reality)
SM_WIDTH = 5.8                         # the plate: the deck's width
SM_TOWER_W = 7.6                       # the OSM outline's width (way 368499974)


def sm_frame():
    lat, lon = (SM_A[0] + SM_B[0]) / 2, (SM_A[1] + SM_B[1]) / 2
    north = (SM_B[0] - SM_A[0]) * PER_DEGREE
    east = (SM_B[1] - SM_A[1]) * PER_DEGREE * math.cos(math.radians(lat))
    return lat, lon, round(math.degrees(math.atan2(east, north)), 2), round(math.hypot(east, north), 2)


SM_LAT, SM_LON, SM_HEADING, SM_LENGTH = sm_frame()
SM_HALF = SM_LENGTH / 2
SM_TOWER_Z = SM_HALF - 3.0             # the towers' centres (estimates from here on)
SM_TOWER_H = 18.0                      # above the road
SM_SADDLE = SM_ROAD + SM_TOWER_H + 0.4
SM_LOW = SM_ROAD + 1.6                 # the cables' lowest point, at midspan
SM_CABLE_X = 2.95
SM_ANCHOR_Z = SM_TOWER_Z + 21.0
SM_LEDGE = SM_ROAD - 17.0              # the rock under the towers' masonry
SM_FOOT_TOP = SM_ROAD - 4.0            # the rock under the anchorages, below the road that runs between them


def sm_rock(e, z0, z1, w):
    """A cliff's outline from z0 to z1 (towards the end e), w either side of the road, its corners broken."""
    zm = (z0 + z1) / 2
    ring = [(-w + 1.5, z0 + 0.8), (-w * 0.2, z0), (w - 1.0, z0 + 0.4), (w, z0 + 3.0), (w - 0.9, zm), (w - 0.1, z1 - 3.5),
            (w * 0.4, z1), (-w + 2.2, z1 - 0.7), (-w, z1 - 4.0), (-w + 0.8, zm - 2.0), (-w - 0.2, z0 + 4.0)]
    return ring if e > 0 else [(x, -z) for x, z in reversed(ring)]


def sm_cable(z):
    u = z / SM_TOWER_Z
    return SM_LOW + (SM_SADDLE - SM_LOW) * u * u


def sidi_mcid_real(m):
    road, L, half = SM_ROAD, SM_HALF, SM_WIDTH / 2
    # The deck: cross beams, the slab, the lane between two narrow walks, and the lattice girders that are its parapets.
    m.box("asphalt", -1.9, 1.9, road - 0.3, road, -L, L)
    for s in (-1, 1):
        x0, x1 = sorted((s * 1.9, s * half))
        m.box("concrete_light", x0, x1, road - 0.3, road + 0.12, -L, L)
        x = s * (half - 0.08)
        for y in (road - 0.75, road + 1.25):
            m.box("paint_grey", x - 0.09, x + 0.09, y - 0.1, y + 0.1, -L + 0.0, L)
        n = 96
        step = 2 * L / n
        for k in range(n):
            za, zb = -L + step * k, -L + step * (k + 1)
            m.box("paint_grey", x - 0.05, x + 0.05, road - 0.65, road + 1.15, za, za + 0.1)
            lo, hi = (road - 0.65, road + 1.15) if k % 2 else (road + 1.15, road - 0.65)
            m.beam("paint_grey", (x, lo, za), (x, hi, zb), 0.07)
    n = 48
    for k in range(n + 1):
        z = -L + 0.15 + (2 * L - 0.3) * k / n
        m.box("paint_grey", -half, half, road - 0.8, road - 0.3, z - 0.12, z + 0.12)

    # The cables: a parabola between the towers, straight backstays; hangers in the middle, stays from the towers beyond.
    seg = 36
    zs = [-SM_TOWER_Z + 2 * SM_TOWER_Z * k / seg for k in range(seg + 1)]
    for s in (-1, 1):
        x = s * SM_CABLE_X
        for za, zb in zip(zs, zs[1:]):
            m.beam("iron", (x, sm_cable(za), za), (x, sm_cable(zb), zb), 0.34)
        for k in range(-13, 14):
            z = k * 3.2
            m.box("iron", x - 0.035, x + 0.035, road + 1.2, sm_cable(z), z - 0.035, z + 0.035)
        for e in (-1, 1):
            for j in range(9):
                z = 17.0 + 6.2 * j
                m.beam("iron", (x, SM_SADDLE - 0.4, e * SM_TOWER_Z), (x, road + 1.2, e * z), 0.09)
            m.beam("iron", (s * (SM_CABLE_X + 0.05), SM_SADDLE, e * SM_TOWER_Z), (s * 4.7, road + 1.0, e * SM_ANCHOR_Z), 0.34)

    for e in (-1, 1):
        zt = e * SM_TOWER_Z
        w = SM_TOWER_W / 2
        # The tower: a stone portal with a pointed arch over the lane, three lancets above it, cornice and saddles.
        lv = pointed_levels(road - 0.9, 2.2, road + 6.6, 3.6, 6)
        arch_wall(m, "stone_masonry", -w, w, road + SM_TOWER_H - 1.2, 0.0, lv, zt - 2.1, zt + 2.1)
        for sx in (-1, 1):
            a, b = sorted((sx * 1.95, sx * 2.2))
            for sz in (-1, 1):
                c, d = sorted((zt + sz * 2.1, zt + sz * 2.3))
                m.box("concrete_light", sx * (w - 0.45) - 0.55, sx * (w - 0.45) + 0.55, road - 0.9, road + SM_TOWER_H - 1.2, c, d)
        for sz in (-1, 1):
            f0, f1 = sorted((zt + sz * 2.05, zt + sz * 2.22))
            for (ya, ha), (yb, hb) in zip(lv[1:], lv[2:]):                      # the arch's pale edge
                for sx in (-1, 1):
                    slab(m, "concrete_light", [(sx * ha, ya), (sx * (ha + 0.45), ya), (sx * (hb + 0.45), yb + 0.05), (sx * hb, yb)], f0, f1)
            for xc in (-1.15, 0.0, 1.15):
                arch_panel(m, "window", xc, pointed_levels(road + 12.2, 0.38, road + 14.6, 0.7, 3), f0, f1)
            m.box("concrete_light", -w - 0.1, w + 0.1, road + 11.3, road + 11.7, f0, f1)
        m.cbox("concrete_light", 0.0, zt, SM_TOWER_W + 0.6, 4.8, road + SM_TOWER_H - 1.2, road + SM_TOWER_H - 0.6)
        for sx in (-1, 1):
            m.cbox("stone_masonry", sx * SM_CABLE_X, zt, 1.7, 3.6, road + SM_TOWER_H - 0.6, road + SM_TOWER_H)
            m.cbox("iron", sx * SM_CABLE_X, zt, 0.7, 2.0, road + SM_TOWER_H, road + SM_TOWER_H + 0.75)
        # Its foot: masonry under the road, then down to the origin's ground (inside the cliff on a real map).
        z0, z1 = sorted((e * (L - 6.2), e * L))
        m.box("stone_masonry", -w - 0.4, w + 0.4, SM_LEDGE - 0.5, road - 0.9, z0, z1)
        m.box("concrete_light", -w - 0.6, w + 0.6, road - 1.3, road - 0.9, z0, z1)
        # The anchorages: a block on each side of the road, on the rock.
        za = e * (SM_ANCHOR_Z + 1.0)
        for sx in (-1, 1):
            m.cbox("stone_masonry", sx * 5.0, za, 1.8, 4.4, SM_FOOT_TOP - 0.5, road + 1.5)
            m.cbox("concrete_light", sx * 5.0, za, 2.1, 4.7, road + 1.5, road + 1.8)
        # The rock they stand on, in beds, down to the origin's ground: inside the cliff on a real map.
        far = SM_ANCHOR_Z + 6.0
        beds = [(0.0, 11.0, 5.0, "stone_masonry"), (11.0, 21.0, 2.6, "render_ochre"), (21.0, SM_LEDGE, 0.8, "stone_masonry")]
        for y0, y1, out, mat in beds:
            block(m, mat, sm_rock(e, L - 6.2 - 0.4 * out, far + out, 8.0 + out), y0, y1, 1.2)
        block(m, "render_ochre", sm_rock(e, L + 0.4, far, 8.0), SM_LEDGE - 0.5, SM_FOOT_TOP, 0.5)


def sidi_mcid_build(m):
    sidi_mcid_real(m)
    finish(m, SM_ID)


SM_LAT2, SM_LON2 = origin_at(sidi_mcid_build, SM_ID, SM_LAT, SM_LON, SM_HEADING)


@landmark(
    SM_ID, "Sidi M'Cid Bridge",
    "The suspension bridge 175 m above the gorge of the Rhumel in Constantine, opened in 1912 (Ferdinand Arnodin) and "
    "for years the highest in the world: a narrow deck 159 m long with a single lane, hung from cables and stays "
    "between two stone towers with pointed portals.",
    "Sidi M'Cid Bridge",
    dict(latitude=SM_LAT2, longitude=SM_LON2, heading_deg=SM_HEADING, osm="way/368499974"),
    structure=dict(road_speed_kmh=10),
    storeys=1, jobs=0, basement_levels=0, depth_m=4.0)
def sidi_mcid_bridge(m):
    sidi_mcid_build(m)


def sm_tables():
    sx, sz = SHIFTS[SM_ID]

    def at(x, z):
        return (-x - sx + 0.0, z - sz)

    solids = []
    for e in (-1, 1):
        gx, gz = at(0.0, e * (SM_HALF - 3.1))
        solids.append((gx, gz, SM_TOWER_W / 2 + 0.4, 3.1, SM_ROAD - 1.0))
        for s in (-1, 1):
            gx, gz = at(s * 3.0, e * SM_TOWER_Z)
            solids.append((gx, gz, 0.8, 2.3, SM_ROAD + SM_TOWER_H + 0.8))
        gx, gz = at(0.0, e * (SM_HALF + SM_ANCHOR_Z + 6.0) / 2)
        solids.append((gx, gz, 8.0, (SM_ANCHOR_Z + 6.0 - SM_HALF) / 2, SM_FOOT_TOP))
        for s in (-1, 1):
            gx, gz = at(s * 5.0, e * (SM_ANCHOR_Z + 1.0))
            solids.append((gx, gz, 1.05, 2.35, SM_ROAD + 1.8))
    deck = [(at(0.0, z)[1], SM_ROAD - 0.85) for z in (-SM_HALF, 0.0, SM_HALF)]
    line = [(at(0.0, z)[0], SM_ROAD, at(0.0, z)[1]) for z in (-SM_HALF, SM_HALF)]
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(SM_WIDTH / 2)}",
        f"deck_x = {num(at(0.0, 0.0)[0])}",
        f"deck_depth_m = {num(SM_TOWER_H + 1.7)}",
        "",
        "[deck-road]",
        'network = "road"',
        'preset = "core.local-street"',
        "lanes = [1, 1]",
        "lane_width_m = 2.5",
        "alternating = true",  # one lane taken in turns (OSM lanes 1, both ways; issue #926)
        f"line = {rows(line)}",
        "",
        attraction([
            'kind = "landmark"', 'points = "auto"', "capacity = 2000", "open = 0", "close = 24", 'days = "daily"',
            "stay = 30", "outdoor = true"]),
    ])


EXTRA[SM_ID] = sm_tables()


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
    if a["structure"]:
        lines.append("[structure]")
        for key, value in a["structure"].items():
            lines.append(f"{key} = {value}")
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
