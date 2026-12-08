#!/usr/bin/env python3
"""Generates the base game's landmarks of Central Asia.

    python3 Tools/assets/landmarks_central_asia.py [--list]

core.landmarks-central-asia: unique landmarks that stand for real structures in Central Asia, so far in Uzbekistan,
Kazakhstan and Afghanistan, each placeable once per map ([landmark] unique) and carrying its real-world position
([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location
and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 307, 308, 314 and 318, issue #918). One pack for
the region, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the
figures below, never traced from drawings or photographs.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026; geometry from OSM, heights from Wikidata where it has one, else OSM's, as said for each; "estimated"
is chosen here for the model and is in neither source; "stylised" is the model's simplification):

- Kalyan Minaret, Bukhara (1127, Wikidata Q4294007). Wikidata gives no height: OSM's, 46.5 m (node 3628025870, and its
  seven building parts, ways 544425746 to 544425752). The parts are round, one above the other: 9 m across to 19.5 m,
  7 m to 32.5 m, a band 5.5 m across to 33.5 m, 6 m to 38.8 m, the lantern 7.4 m across to 41.5 m, then 2.1 m to
  43.1 m and 0.8 m to 46.5 m. The model keeps those heights and widths; stylised: the two lower parts drawn tapering
  (to 7.6 and 6.8 m at their tops) rather than as steps, the bands of patterned brick and the blue band under the
  lantern as rings, the lantern's arches as a dark band, the cap from the lantern to the 2.1 m part as a cone. The
  colours are stylised (OSM: building:material bricks). Round, so heading 0; the origin is its axis, at the node. Seen
  from outside, free (OSM opening_hours sunrise to sunset); its capacity is an estimate. The mosque it stands by is not
  drawn.
- Registan, Samarkand (Wikidata Q1373583, inception 1417). Wikidata gives no height: OSM's, 33 m, the Ulugh Beg
  Madrasah's four minarets (the highest parts). OSM relation 17141748 is the square with its gardens; the model is
  the three madrasas round it, from their OSM outlines (relations 2437665 Ulugh Beg, 2437666 Sher-Dor, 2437664
  Tilla Kari) and building parts:
  Ulugh Beg Madrasah, west of the square (relation 17770960, 12 m round a courtyard of 32 by 34 m): its front range on
  the square 15 m (way 1296464127), its portal 31.5 m (relation 17770961) with a block 24 m behind it (way
  1297399178), two domes 9.4 m across to 20 m on bases 17 m high at the front corners (ways 1296455133 to 1296455136,
  1297399177), the courtyard's four portals 17 and 20 m (ways 1296455137 to 1296455140) and the outer ones on the
  north and south (relation 19074575, way 1296464144), and the four minarets 3.4 m across, 33 m (ways 1296455126 to
  1296455132).
  Sher-Dor Madrasah, east of the square, facing Ulugh Beg's (relation 17771198, 12 m round a courtyard of 38 by 39 m):
  its front range 15 m (way 1296464139), its portal 32 m (relation 17141740) with a block 30 m behind it (way
  1297399179), two domes 8.5 m across to 24 m at the front corners (ways 1296464137, 1296464138), the courtyard's
  portals 15 m (ways 1296464140 to 1296464142) and two minarets 2.7 m across, 31 m, at the front corners (ways
  1296464135, 1296464136).
  Tilla Kari Madrasah, north of the square (relation 17771378, 9 m round a courtyard of 47 by 47 m): its front wings
  13 m (ways 1296476633, 1296476634), its portal 30 m (way 1296476628) with blocks of 15, 17 and 24 m behind it (ways
  1296476629, 1296476630, 1297399180), corner towers 2.7 m across, 20 m (ways 1296476635, 1296476636), and its
  mosque on the west of the courtyard: a base 15 m, a block 18 m and the drum and dome stepping up to 32 m (ways
  1296476618 to 1296476627); the courtyard's portals 15 m (relation 19074574, way 1296476631).
  The madrasas' sides run 79 degrees east of north (78.6 to 79.2 on the three courtyards' outlines): the heading is
  169 degrees, +Z towards the square's open side; the origin is the middle of the model's bounds. Not symmetric:
  drawn in real axes and mirrored for the game. Stylised: each madrasa's walls as four wings round its courtyard
  (OSM's outlines have more corners), the portals' faces as a panel of blue tiles round a dark arch, the minarets'
  bands and caps, the domes as smooth half ellipsoids on drums (the real ones are ribbed). Estimated: the drums of
  Sher-Dor's domes (to 19 m) and Tilla Kari's (18 to 25 m, OSM's stepped parts); the colours (OSM gives none). The
  square's paving and gardens are not drawn. An outdoor attraction, free (no source gives a ticket); capacity
  estimated.
- Mausoleum of Khoja Ahmed Yasawi, Turkistan (Wikidata Q46069, inception 1400; OSM start_date 1385). Wikidata gives no
  height: OSM's. OSM way 117854803 (the outline, 19 m, building:colour and roof:colour #bfa78d, brick) and its building
  parts: the portal 39 m (way 1375061346) round an arch open to 36 m (way 1375026083), the portal's side blocks with
  their round corner towers 6.4 m across, 37.5 m (ways 1375026084, 1375026085), the great dome 22 m across to 31 m and
  a dome 10.8 m across to 26 m (ways 1375026088, 1375026087; roof:colour #508ddc, blue) and a small dome 5.9 m across
  to 21 m (way 1375026086, #bfa78d). The model is 39 m high, OSM's portal. The outline's sides run 35 degrees east of
  north: the heading is 125 degrees, +Z out through the portal; the origin is the middle of the model's bounds. Not
  symmetric (the small dome is off the axis): drawn in real axes and mirrored. Estimated: the domes' drums (the great
  dome's from 19 to 22 m, the second's to 21 m). Stylised: smooth domes (the real ones are ribbed), the dark arch.
  OSM's opening_hours (08:00 to 19:00 every day) are the attraction's hours; its capacity is an estimate.
- Minaret of Jam, Shahrak district (1194, Wikidata Q192981; OSM start_date "~C11"). Height 65 m in Wikidata and in OSM
  (way 533125855), which agree. OSM's outline is a circle 10.8 m across. Estimated: the stages (the shaft from the
  foot to 38 m, tapering to 8.6 m, a balcony, a second shaft to 52 m, a balcony, a third to 60 m, the arcaded lantern
  to 63.5 m and its cap to the 65 m), the band of blue tiles at 33 to 36 m; the colours (OSM: brick). Round, so
  heading 0; the origin is its axis, at the outline's middle. Seen from outside, free; its capacity is an estimate.
  The archaeological remains round it (relation 22156939) are not drawn.

Not built here: none of this pack's starred entries (307, 308, 314 and 318 are all built).

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); all four are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-central-asia/
the same way as europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_central_asia.py"

PACK_ID = "core.landmarks-central-asia"
PACK = dict(
    name="Landmarks of Central Asia",
    description="Unique landmarks of Central Asia (Uzbekistan, Kazakhstan and Afghanistan so far) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Central Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Colours of this pack (the base palette has no buff brick or glazed tiles). Yasawi's brick and its domes' blue are
# OSM's building:colour #bfa78d and roof:colour #508ddc; the others are stylised.
lowpoly.MATERIALS.update({
    "ca_brick": (0.75, 0.65, 0.55, 0.0, 0.9),          # baked brick, OSM #bfa78d
    "ca_brick_dark": (0.58, 0.47, 0.37, 0.0, 0.9),     # bands of patterned brick
    "ca_tile_blue": (0.13, 0.30, 0.62, 0.1, 0.5),      # glazed tiles on the portals
    "ca_tile_turquoise": (0.16, 0.60, 0.66, 0.1, 0.5),  # glazed domes and bands
    "ca_dome_blue": (0.31, 0.55, 0.86, 0.1, 0.5),      # Yasawi's domes, OSM #508ddc
    "ca_arch": (0.16, 0.14, 0.13, 0.0, 0.9),           # the shadow of an arch or an arcade
})

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def landmark(id, name, description, real_name, location, storeys=1, jobs=0, basement_levels=0, depth_m=3.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=None))
        return fn
    return wrap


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
    build(Mesh())
    LIGHTS.pop(light_id, None)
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


# ---- the parts these buildings share ---------------------------------------------------------------------------------

def courtyard(m, mat, outer, inner, h):
    """Four wings h high between an outer and an inner rectangle (x0, x1, z0, z1): a building round its courtyard."""
    ox0, ox1, oz0, oz1 = outer
    ix0, ix1, iz0, iz1 = inner
    m.box(mat, ox0, ox1, 0.0, h, oz0, iz0)
    m.box(mat, ox0, ox1, 0.0, h, iz1, oz1)
    m.box(mat, ox0, ix0, 0.0, h, iz0, iz1)
    m.box(mat, ix1, ox1, 0.0, h, iz0, iz1)


def portal(m, x0, x1, z0, z1, h, face):
    """A pishtaq: a brick block h high, its face on the square (face "-x", "+x" or "+z") under a panel of blue tiles
    round a dark arch."""
    m.box("ca_brick", x0, x1, 0.0, h, z0, z1)
    t = 0.15
    if face in ("-x", "+x"):
        x = x0 if face == "-x" else x1
        s = -1 if face == "-x" else 1
        w = z1 - z0
        m.box("ca_tile_blue", min(x, x + s * t), max(x, x + s * t), 1.0, h - 1.0, z0 + 1.0, z1 - 1.0)
        m.box("ca_arch", min(x, x + 2 * s * t), max(x, x + 2 * s * t), 0.0, h * 0.68, z0 + w * 0.28, z1 - w * 0.28)
    else:
        z = z1 if face == "+z" else z0
        s = 1 if face == "+z" else -1
        w = x1 - x0
        m.box("ca_tile_blue", x0 + 1.0, x1 - 1.0, 1.0, h - 1.0, min(z, z + s * t), max(z, z + s * t))
        m.box("ca_arch", x0 + w * 0.28, x1 - w * 0.28, 0.0, h * 0.68, min(z, z + 2 * s * t), max(z, z + 2 * s * t))


def minaret(m, cx, cz, r, h, seg=12):
    """A slender round minaret h high: a tapering brick shaft, a band of tiles, a gallery and a cap."""
    m.frustum("ca_brick", cx, cz, r, r * 0.88, 0.0, h - 3.0, seg=seg)
    m.frustum("ca_tile_turquoise", cx, cz, r * 0.9, r * 0.9, h - 7.0, h - 5.0, seg=seg)
    m.frustum("ca_brick", cx, cz, r * 1.12, r * 1.12, h - 3.0, h - 2.0, seg=seg)
    m.frustum("ca_tile_turquoise", cx, cz, r * 0.9, 0.0, h - 2.0, h, seg=seg)


def dome(m, mat, cx, cz, r, base, top, drum_from=None, drum_mat="ca_brick", seg=16):
    """A dome of radius r springing at base and rising to top, as the upper half of an ellipsoid whose lower half is
    hidden in a drum (from drum_from up to base) or in the block under it."""
    if drum_from is not None:
        m.frustum(drum_mat, cx, cz, r, r, drum_from, base, seg=seg)
    m.ellipsoid(mat, cx, base, cz, r, top - base, r, seg=seg, rings=8)


# =============================================================================
# Kalyan Minaret, Bukhara
# =============================================================================

KALYAN_ID = "kalyan-minaret"
KALYAN_H = 46.5                # OSM (node 3628025870, way 544425746): Wikidata has no height
KAL_LAT, KAL_LON = 39.7756836, 64.4150096     # node 3628025870, the minaret's axis
# OSM building parts (ways 544425752 up to 544425746): radius and the heights between which each stands.
KAL_PARTS = [(4.5, 0.0, 19.5), (3.5, 19.5, 32.5), (2.75, 32.5, 33.5), (3.0, 33.5, 38.8), (3.7, 38.8, 41.5),
             (1.05, 41.5, 43.1), (0.4, 43.1, 46.5)]


def kalyan_real(m):
    seg = 16
    # The shaft, tapering (stylised) within OSM's two lower parts, with rings of patterned brick.
    m.frustum("ca_brick", 0.0, 0.0, 4.5, 3.8, 0.0, 19.5, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 3.5, 3.4, 19.5, 32.5, seg=seg)
    def shaft_r(y):
        return 4.5 - 0.7 * y / 19.5 if y < 19.5 else 3.5 - 0.1 * (y - 19.5) / 13.0

    for y0, y1 in ((6.0, 6.8), (12.0, 12.8), (17.5, 19.5), (25.0, 25.8)):
        r = shaft_r(y0) + 0.06
        m.frustum("ca_brick_dark", 0.0, 0.0, r, r, y0, y1, seg=seg)
    # The band (OSM 32.5 to 33.5) under the blue band and the lantern's foot.
    m.frustum("ca_brick_dark", 0.0, 0.0, 2.75, 2.75, 32.5, 33.5, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 3.0, 3.0, 33.5, 38.8, seg=seg)
    m.frustum("ca_tile_turquoise", 0.0, 0.0, 3.06, 3.06, 36.0, 37.0, seg=seg)
    # The lantern (OSM 38.8 to 41.5), its arches a dark band, then the cap and the finial.
    m.frustum("ca_brick", 0.0, 0.0, 3.7, 3.7, 38.8, 41.5, seg=seg)
    m.frustum("ca_arch", 0.0, 0.0, 3.76, 3.76, 39.3, 40.9, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 3.7, 1.05, 41.5, 43.1, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 0.4, 0.4, 43.1, KALYAN_H, seg=8)


def kalyan_build(m):
    kalyan_real(m)
    finish(m, KALYAN_ID)


KAL_LAT2, KAL_LON2 = origin_at(kalyan_build, KALYAN_ID, KAL_LAT, KAL_LON, 0.0)


@landmark(
    KALYAN_ID, "Kalyan Minaret",
    "Bukhara's great minaret, built in 1127: a round brick tower 9 m across at the foot, tapering and banded with "
    "patterned brick, under an arcaded lantern; 46.5 m to the top.",
    "Kalyan Minaret",
    dict(latitude=KAL_LAT2, longitude=KAL_LON2, heading_deg=0.0, osm="node/3628025870"),
    storeys=1, jobs=2)
def kalyan(m):
    kalyan_build(m)


EXTRA[KALYAN_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 300", "stay = 20", "outdoor = true"])


# =============================================================================
# Registan, Samarkand
# =============================================================================

REGISTAN_ID = "registan"
REGISTAN_H = 33.0              # OSM: the Ulugh Beg Madrasah's minarets (ways 1296455126 to 1296455132)
REGISTAN_HEADING = 169.0       # +Z towards the square's open side; the madrasas' sides run 79 degrees
REG_LAT, REG_LON = 39.6550036, 66.9759030     # relation 17141748's middle; the plan is drawn about it
# Metres right (real x, west-south-west) and forward (z, towards the open side) of that point, from the OSM parts.
# Ulugh Beg Madrasah (+x, west): outer and courtyard rectangles, 12 m; front range 15 m on the square.
UB_OUTER, UB_INNER = (51.3, 133.5, -4.7, 50.1), (72.8, 104.7, 5.6, 39.8)
UB_FRONT = (51.0, 62.7, -4.8, 50.5)
UB_PORTAL = (48.3, 57.8, 8.4, 37.9, 31.5)
UB_BEHIND = (53.5, 62.7, 13.9, 32.4, 24.0)
UB_DOMES = [(57.2, 44.1), (57.1, 1.5)]        # bases 10.3 m square to 17 m; domes 9.4 m across to 20 m
UB_IWANS = [(81.6, 95.9, 3.6, 5.6, 20.0), (81.6, 96.0, 39.7, 41.8, 17.0), (104.7, 106.7, 15.4, 29.8, 17.0),
            (70.9, 72.9, 15.5, 29.9, 17.0), (81.8, 96.2, -4.9, -2.8, 20.0), (81.8, 96.2, 48.3, 50.4, 17.0)]
UB_MINARETS = [(51.4, 50.4), (51.3, -4.6), (133.6, 49.8), (133.3, -4.9)]     # 3.4 m across, 33 m
# Sher-Dor Madrasah (-x, east), facing Ulugh Beg's.
SD_OUTER, SD_INNER = (-85.5, -17.3, -10.5, 48.0), (-73.5, -35.4, -0.9, 38.3)
SD_FRONT = (-26.5, -17.1, -10.1, 48.3)
SD_PORTAL = (-19.9, -14.1, 4.7, 34.0, 32.0)
SD_BEHIND = (-26.3, -19.3, 5.5, 33.0, 30.0)
SD_DOMES = [(-21.6, -2.1), (-21.8, 41.4)]     # 8.5 m across to 24 m
SD_IWANS = [(-60.6, -48.2, -2.5, -0.7, 15.0), (-60.8, -48.4, 38.2, 39.9, 15.0), (-75.2, -73.3, 11.4, 25.8, 15.0)]
SD_MINARETS = [(-17.2, -9.5), (-17.5, 47.9)]  # 2.7 m across, 31 m
# Tilla Kari Madrasah (-z, north), its front on the square.
TK_OUTER, TK_INNER = (-18.5, 60.0, -102.6, -29.2), (-4.8, 42.5, -92.6, -46.0)
TK_WINGS = [(-18.5, 10.4, -39.7, -30.0), (30.6, 53.2, -39.2, -29.8)]          # 13 m
TK_PORTAL = (6.2, 34.7, -35.8, -29.2, 30.0)
TK_BEHIND = [(10.3, 30.8, -46.2, -35.6, 15.0), (15.8, 25.9, -46.2, -45.1, 17.0), (14.1, 26.7, -39.3, -35.6, 24.0)]
TK_TOWERS = [(-17.2, -31.3), (51.9, -31.2)]   # 2.7 m across, 20 m
TK_MOSQUE = [(41.3, 60.0, -78.0, -60.2, 15.0), (44.1, 56.3, -75.2, -63.2, 18.0)]
TK_DOME = (50.2, -69.2)                       # 9.7 m across, drum to 25 m (estimated), dome to 32 m
TK_IWANS = [(-6.4, -4.6, -73.9, -65.1, 15.0), (14.6, 23.4, -94.2, -92.4, 15.0)]


def blocks(m, mat, rows):
    for x0, x1, z0, z1, h in rows:
        m.box(mat, x0, x1, 0.0, h, z0, z1)


def registan_real(m):
    # Ulugh Beg's, facing -x across the square.
    courtyard(m, "ca_brick", UB_OUTER, UB_INNER, 12.0)
    x0, x1, z0, z1 = UB_FRONT
    m.box("ca_brick", x0, x1, 0.0, 15.0, z0, z1)
    blocks(m, "ca_brick", [UB_BEHIND] + UB_IWANS)
    x0, x1, z0, z1, h = UB_PORTAL
    portal(m, x0, x1, z0, z1, h, "-x")
    for cx, cz in UB_DOMES:
        m.cbox("ca_brick", cx, cz, 10.3, 10.8, 0.0, 17.0)
        dome(m, "ca_tile_turquoise", cx, cz, 4.7, 17.0, 20.0)
    for cx, cz in UB_MINARETS:
        minaret(m, cx, cz, 1.7, REGISTAN_H)
    # Sher-Dor's, facing +x.
    courtyard(m, "ca_brick", SD_OUTER, SD_INNER, 12.0)
    x0, x1, z0, z1 = SD_FRONT
    m.box("ca_brick", x0, x1, 0.0, 15.0, z0, z1)
    blocks(m, "ca_brick", [SD_BEHIND] + SD_IWANS)
    x0, x1, z0, z1, h = SD_PORTAL
    portal(m, x0, x1, z0, z1, h, "+x")
    for cx, cz in SD_DOMES:
        dome(m, "ca_tile_turquoise", cx, cz, 4.25, 19.0, 24.0, drum_from=0.0)
    for cx, cz in SD_MINARETS:
        minaret(m, cx, cz, 1.35, 31.0)
    # Tilla Kari's, facing +z.
    courtyard(m, "ca_brick", TK_OUTER, TK_INNER, 9.0)
    blocks(m, "ca_brick", [w + (13.0,) for w in TK_WINGS] + TK_BEHIND + TK_MOSQUE + TK_IWANS)
    x0, x1, z0, z1, h = TK_PORTAL
    portal(m, x0, x1, z0, z1, h, "+z")
    cx, cz = TK_DOME
    dome(m, "ca_tile_turquoise", cx, cz, 4.85, 25.0, 32.0, drum_from=0.0)
    for cx, cz in TK_TOWERS:
        minaret(m, cx, cz, 1.35, 20.0)


def registan_build(m):
    registan_real(m)
    finish(m, REGISTAN_ID)


REG_LAT2, REG_LON2 = origin_at(registan_build, REGISTAN_ID, REG_LAT, REG_LON, REGISTAN_HEADING)


@landmark(
    REGISTAN_ID, "Registan",
    "Samarkand's old public square, framed on three sides by madrasas, the first begun in 1417: Ulugh Beg's to the west and "
    "Sher-Dor's facing it, each with a portal over 30 m high on the square, minarets and domes, and Tilla Kari's to "
    "the north, with the blue dome of its mosque.",
    "Registan",
    dict(latitude=REG_LAT2, longitude=REG_LON2, heading_deg=REGISTAN_HEADING, osm="relation/17141748"),
    storeys=2, jobs=40)
def registan(m):
    registan_build(m)


EXTRA[REGISTAN_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 3000", "stay = 60", "outdoor = true"])


# =============================================================================
# Mausoleum of Khoja Ahmed Yasawi, Turkistan
# =============================================================================

YASAWI_ID = "khoja-ahmed-yasawi-mausoleum"
YASAWI_H = 39.0                # OSM way 1375061346, the portal: Wikidata has no height
YASAWI_HEADING = 125.0         # +Z out through the portal; the outline's sides run 35 degrees
YAS_LAT, YAS_LON = 43.2977079, 68.2709531     # way 117854803's middle; the plan is drawn about it
# Metres right (real x) and forward (z, out through the portal) of that point (OSM).
YAS_BODY = [(-23.6, -31.8), (22.2, -32.5), (23.0, 25.3), (-22.8, 25.3)]      # way 117854803, 19 m
YAS_BACK = (-6.4, 4.9, -34.6, -32.2)                                         # the niche at the back, 19 m
YAS_SIDES = [(9.2, 23.0, 25.3, 30.0, (21.4, 29.5)), (-22.8, -9.0, 25.3, 30.1, (-21.2, 29.5))]   # 37.5 m, towers r 3.2
YAS_PORTAL = (-9.0, 9.3, 21.9, 30.1)          # way 1375061346, 39 m; the arch (way 1375026083) x -7.6..7.8, to 36 m
YAS_ARCH = (-7.6, 7.8, 23.4)
YAS_DOMES = [((0.5, -0.8), 11.0, 22.0, 31.0, 15.0, "ca_dome_blue"),   # way 1375026088; drum 15 to 22 m estimated
             ((0.2, -20.5), 5.4, 21.0, 26.0, 15.0, "ca_dome_blue"),   # way 1375026087; drum to 21 m estimated
             ((16.1, -22.4), 2.95, 19.0, 21.0, None, "ca_brick")]    # way 1375026086


def yasawi_real(m):
    poly_prism(m, "ca_brick", YAS_BODY, 0.0, 19.0)
    x0, x1, z0, z1 = YAS_BACK
    m.box("ca_brick", x0, x1, 0.0, 19.0, z0, z1)
    for x0, x1, z0, z1, (tx, tz) in YAS_SIDES:
        m.box("ca_brick", x0, x1, 0.0, 37.5, z0, z1)
        m.frustum("ca_brick", tx, tz, 3.2, 3.2, 0.0, 37.5, seg=12)
    # The portal: two piers and a back wall to 39 m, the arch open to 36 m.
    x0, x1, z0, z1 = YAS_PORTAL
    ax0, ax1, az = YAS_ARCH
    m.box("ca_brick", x0, ax0, 0.0, YASAWI_H, z0, z1)
    m.box("ca_brick", ax1, x1, 0.0, YASAWI_H, z0, z1)
    m.box("ca_brick", ax0, ax1, 0.0, YASAWI_H, z0, az)
    m.box("ca_brick", ax0, ax1, 36.0, YASAWI_H, az, z1)
    m.box("ca_arch", ax0 + 3.0, ax1 - 3.0, 0.0, 14.0, az, az + 0.1)
    for (cx, cz), r, base, top, drum, mat in YAS_DOMES:
        dome(m, mat, cx, cz, r, base, top, drum_from=drum, seg=20 if r > 6 else 14)


def yasawi_build(m):
    yasawi_real(m)
    finish(m, YASAWI_ID)


YAS_LAT2, YAS_LON2 = origin_at(yasawi_build, YASAWI_ID, YAS_LAT, YAS_LON, YASAWI_HEADING)


@landmark(
    YASAWI_ID, "Mausoleum of Khoja Ahmed Yasawi",
    "The brick mausoleum of Khoja Ahmed Yasawi in Turkistan, from the end of the 14th century: a body 19 m high under "
    "two blue domes, the larger 31 m to its crown, behind a broad portal 39 m high.",
    "Mausoleum of Khoja Ahmed Yasawi",
    dict(latitude=YAS_LAT2, longitude=YAS_LON2, heading_deg=YASAWI_HEADING, osm="way/117854803"),
    storeys=2, jobs=20)
def yasawi(m):
    yasawi_build(m)


EXTRA[YASAWI_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 800", "open = 8", "close = 19", 'days = "daily"',
    "stay = 45", "outdoor = false"])


# =============================================================================
# Minaret of Jam
# =============================================================================

JAM_ID = "minaret-of-jam"
JAM_H = 65.0                   # Wikidata Q192981 and OSM way 533125855
JAM_LAT, JAM_LON = 34.3964794, 64.5157246     # way 533125855's middle
JAM_R = 5.4                    # OSM: the outline, 10.8 m across


def jam_real(m):
    seg = 16
    m.frustum("ca_brick", 0.0, 0.0, JAM_R, 4.3, 0.0, 38.0, seg=seg)
    m.frustum("ca_tile_turquoise", 0.0, 0.0, 4.46, 4.4, 33.0, 36.0, seg=seg)
    m.frustum("ca_brick_dark", 0.0, 0.0, 4.8, 4.8, 38.0, 39.5, seg=seg)       # the first balcony
    m.frustum("ca_brick", 0.0, 0.0, 3.6, 3.2, 39.5, 52.0, seg=seg)
    m.frustum("ca_brick_dark", 0.0, 0.0, 3.7, 3.7, 52.0, 53.0, seg=seg)       # the second balcony
    m.frustum("ca_brick", 0.0, 0.0, 2.8, 2.5, 53.0, 60.0, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 2.2, 2.2, 60.0, 63.5, seg=seg)           # the lantern, its arcade dark
    m.frustum("ca_arch", 0.0, 0.0, 2.26, 2.26, 60.6, 62.9, seg=seg)
    m.frustum("ca_brick", 0.0, 0.0, 2.2, 1.2, 63.5, JAM_H, seg=seg)


def jam_build(m):
    jam_real(m)
    finish(m, JAM_ID)


JAM_LAT2, JAM_LON2 = origin_at(jam_build, JAM_ID, JAM_LAT, JAM_LON, 0.0)


@landmark(
    JAM_ID, "Minaret of Jam",
    "A brick minaret of 1194 at Jam in Afghanistan, standing alone: a round shaft 10.8 m across at the foot, tapering "
    "in stages divided by balconies, with a band of blue tiles; 65 m high.",
    "Minaret of Jam",
    dict(latitude=JAM_LAT2, longitude=JAM_LON2, heading_deg=0.0, osm="way/533125855"),
    storeys=1, jobs=0)
def jam(m):
    jam_build(m)


EXTRA[JAM_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 100", "stay = 30", "outdoor = true"])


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
