#!/usr/bin/env python3
"""Generates the base game's landmarks of North and Central America outside the United States.

    python3 Tools/assets/landmarks_north_america.py [--list]

core.landmarks-north-america: unique landmarks that stand for real structures in Canada and Mexico, each placeable
once per map ([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts
it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md
for the backlog (entries 111, 128 and 129). One pack for the region, one generator, built as landmarks_north_europe.py
is; the models are original and stylised, true to the scale of the figures below, never traced from drawings or
photographs. The United States have their own pack (landmarks_us.py).

Figures and where they come from: Wikidata (read through the query service on 8 December 2026) and OpenStreetMap (the
objects named below, read with the OpenStreetMap API on 8 December 2026). Nothing here is from memory. A figure marked
"estimated" is in no source; structural detail (how many terraces, drums, windows) is stylised.

- CN Tower, Toronto (1976; rights: stylised from published overall dimensions only; Wikidata Q134883): 553.3 m. Wikidata
  also gives 447 m, taken here as the top of the concrete shaft, where the upper pod (the SkyPod) is (an interpretation:
  Wikidata does not say what the 447 m is). OSM: way 32742038 (man_made=tower, height 553, communication:television and
  communication:radio yes, opening_hours 09:00-22:00), a round base building 51.8 by 51.3 m with three bulges, at 46, 159
  and 294 degrees from its middle: the three wings of the tower's Y are drawn towards them, 120 degrees apart from the
  first (heading 46.3, an interpretation of the outline). Estimated: the main pod's levels (335 to 366 m) and size
  (40 m across), the SkyPod's (440 to 447 m, 13 m across), the hexagonal core (15 m across at the foot), the wings'
  reach and taper, the base building's height (8 m), the mast's taper, the ticket (30), the capacity and the stay.
  Disagreement: the height, Wikidata 553.3 m, OSM 553 m (Wikidata's taken).
  Broadcast, from the regulator: Innovation, Science and Economic Development Canada's broadcasting database (the
  extract baserad.zip of 2 December 2026, https://www.ic.gc.ca/engineering/BC_DBF_FILES/baserad.zip, tables
  tvstatio, fmstatio and contours: every station in operation, banner OP, at the tower's site, 43 38 33 N, 79 23 14 W).
  Television: eight ATSC digital stations, one programme stream each, counted as eight channels: CICA-DT (TVO,
  channel 19, 106.5 kW ERP), CBLT-DT (CBC, 20, 106.9 kW), CBLFT-DT (ICI Radio-Canada Tele, 25, 106.2 kW), CFTO-DT (CTV,
  8, 13.8 kW), CITY-DT (18, 49.4 kW), CJMT-DT (26, 14.6 kW), CIII-DT-41 (Global, 17, 59.8 kW) and CFMT-DT (30, 16 kW);
  the declared ERP is CICA-DT's, the station whose service contour the database gives: grade A 61 to 66 km, grade B 93
  to 100 km (mean 97 km, the declared range). The antennas' radiation centres 597.8 to 608 m above the sea on ground at
  82 m: the highest 526 m above the ground (antenna_height_m). FM: nine stations, all class C1 at 449.3 m effective
  height: CJRT-FM 91.1 (36.2 kW), CBL-FM 94.1 (34.7 kW), CHBM-FM 97.3 (26.4 kW), CHFI-FM 98.1 (36.2 kW), CKFM-FM 99.9
  (36.2 kW), CHIN-FM 100.7 (7.75 kW), CFNY-FM 102.1 (32.3 kW), CHUM-FM 104.5 (36.2 kW) and CILQ-FM 107.1 (36.2 kW);
  their HD Radio sidebands are the same stations. The declared ERP is the commonest, 36.2 kW; the range the protected
  contour of a class C1 station, 86 km (Industry Canada's BPR-3 classes, as given in its GTA FM report of 1 June 2001,
  https://ised-isde.canada.ca/site/spectrum-management-telecommunications/sites/default/files/attachments/2022/gta_fm-final-eng.pdf).
  Mobile: no service at the tower is in these sources, none is declared. RIGHTS: the architect John Andrews died in 2022; the model is a hexagonal shaft with three wings, two pods and a
  mast within the published overall dimensions, plain concrete, not a replica; the owner must do the rights check
  before release.
- El Castillo (Temple of Kukulcan), Chichen Itza (Wikidata Q1128327): 24 m high, 55.5 m wide (Wikidata); OSM: relation
  3370923 (building=pyramid, height 30), its outline a square base 55.7 by 56.3 m with its sides on 24.07 and 114.07
  degrees, and four stairs 8.8 to 9.5 m wide reaching 7.5 m out from the base, the north one (facing 24.07 degrees, the
  heading) with the two serpent heads at its foot. The middle of the base square is the origin. Disagreement: the
  height, Wikidata 24 m, OSM 30 m: Wikidata's is taken, to the top of the temple. Estimated: the platform's level (18 m,
  the temple 6 m high on it), the top platform (19.5 m square), the temple's plan (13 by 12 m) and its doorways, the
  terraces' equal heights (nine, stylised), the attraction's hours, ticket (35) and capacity. The plan from OSM (the
  base 55.7 by 56.3 m against Wikidata's width of 55.5 m).
  Symmetric about its axis, no mirror.
- Mexico City Metropolitan Cathedral (begun 1570; Wikidata Q610961): 67 m high, 128 m long (Wikidata). OSM: the outline
  way 862852010 (height 67; Wikidata names way 862873648, not this outline), 134.9 by 80.3 m with its long axis on
  7.76 degrees; its parts: the nave (way 1050213473,
  128.6 by 20.2 m, gabled, height 40), the transept (way 1050213474, 18.2 by 57.0 m, height 40), the dome over the
  crossing (way 462287918, 19.3 by 18.0 m, height 55) and the tops of the two towers at the south front (ways 862366582
  and 862366583, 12 m square, 49.7 m apart, tagged height 55: the towers are drawn to Wikidata's and the outline's 67 m).
  The front faces the Zocalo, to the south (the Zocalo's flagpole, node 2022053400, is 185 m south of the middle): the
  heading is 187.76. The Sagrario Metropolitano beside it (way 862420735) is a building of its own and is not drawn.
  Estimated: the aisles' and chapels' height (20 m), the nave's eaves (32 m), the towers' footprint (15 m square) and
  their stages, the facade between them (45 m), the dome's drum, the attraction's hours and capacity (entry is taken
  as free). The outline is not symmetric (the north-west annex): drawn in real-world axes and mirrored for the game.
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

PACK_ID = "core.landmarks-north-america"
PACK = dict(
    name="Landmarks of North America",
    description="Unique landmarks of Canada and Mexico at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of North and Central America outside the United States, placed once per map, at their real place on real maps.",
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


def landmark(id, name, description, real_name, location, broadcast=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=None))
        return fn
    return wrap


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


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


def prism6(m, mat, a0, a1, b0, b1, y0, y1):
    """A solid from a bottom quad (a0, a1 and the same mirrored in x) to a top quad: (x, z) corners, x >= 0 halves."""
    p = [(-a0[0], y0, a0[1]), (a0[0], y0, a0[1]), (a1[0], y0, a1[1]), (-a1[0], y0, a1[1]),
         (-b0[0], y1, b0[1]), (b0[0], y1, b0[1]), (b1[0], y1, b1[1]), (-b1[0], y1, b1[1])]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def turned(m, deg, draw):
    """Draws into a scratch mesh and turns it deg degrees clockwise seen from above (+Z towards +X) about Y."""
    scratch = Mesh()
    draw(scratch)
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    for mat, (pos, nor, idx) in scratch.parts.items():
        dst = m._part(mat)
        base = len(dst[0])
        dst[0].extend((round(x * c + z * s, 4) + 0.0, y, round(-x * s + z * c, 4) + 0.0) for x, y, z in pos)
        dst[1].extend((round(nx * c + nz * s, 6) + 0.0, ny, round(-nx * s + nz * c, 6) + 0.0) for nx, ny, nz in nor)
        dst[2].extend(i + base for i in idx)


# =============================================================================
# CN Tower, Toronto (1976; rights: model stylised from published overall dimensions only)
# =============================================================================

CN_ID = "cn-tower"
CN_H = 553.3                     # Wikidata
CN_SHAFT_TOP = 447.0             # Wikidata's other height: the top of the concrete, with the SkyPod
CN_LAT, CN_LON, CN_HEADING = 43.6425658, -79.3871215, 46.3


def cn_wing(m):
    """One wing of the Y along +Z: from the core out to 24 m at the foot, tapering to the core under the main pod."""
    prism6(m, "concrete_light", (3.6, 4.0), (3.6, 24.0), (3.6, 4.0), (3.6, 20.0), 0.0, 8.0)
    prism6(m, "concrete_light", (3.6, 4.0), (3.6, 20.0), (2.4, 4.0), (2.4, 8.5), 8.0, 330.0)


@landmark(
    CN_ID, "CN Tower",
    "Toronto's communications and observation tower, opened in 1976: a concrete shaft braced by three wings in a Y, "
    "the main pod with its observation decks some 350 m up, the SkyPod at 447 m and an antenna mast to 553.3 m. It "
    "carries the transmitters of eight digital television stations and nine FM stations and is open to visitors. The model is a stylised mass from the published overall dimensions, not a replica.",
    "CN Tower",
    dict(latitude=CN_LAT, longitude=CN_LON, heading_deg=CN_HEADING, osm="way/32742038"),
    broadcast=dict(antenna_height_m=526.0, tv_range_km=97.0, tv_erp_kw=106.5, tv_channels=8,
                   radio_range_km=86.0, radio_erp_kw=36.2, radio_stations=9),
    storeys=4, jobs=150, basement_levels=1, depth_m=8.0)
def cn_tower(m):
    """Three-fold symmetric, each wing symmetric about its axis: no mirror. +Z is the first wing, bearing 46.3."""
    m.frustum("concrete", 0.0, 0.0, 25.8, 25.8, 0.0, 8.0, seg=18)                   # the base building, 51.5 m across (OSM)
    m.frustum("glass", 0.0, 0.0, 25.9, 25.9, 1.0, 6.0, seg=18)
    m.frustum("concrete_light", 0.0, 0.0, 7.5, 5.2, 0.0, CN_SHAFT_TOP, seg=6)      # the hexagonal core
    for k in range(3):
        turned(m, 120.0 * k, cn_wing)
    # The main pod: a flared underside, two glazed rings (the observation decks and the restaurant), the roof.
    m.frustum("concrete", 0.0, 0.0, 9.0, 18.0, 335.0, 342.0, seg=18)
    m.frustum("glass", 0.0, 0.0, 20.0, 20.0, 342.0, 350.0, seg=18)
    m.frustum("concrete_light", 0.0, 0.0, 20.0, 20.0, 350.0, 353.0, seg=18)
    m.frustum("glass", 0.0, 0.0, 18.5, 18.5, 353.0, 359.0, seg=18)
    m.frustum("concrete_light", 0.0, 0.0, 18.5, 8.0, 359.0, 366.0, seg=18)
    # The SkyPod: a glazed drum at the top of the concrete.
    m.frustum("concrete", 0.0, 0.0, 5.4, 6.5, 436.0, 440.0, seg=12)
    m.frustum("glass", 0.0, 0.0, 6.5, 6.5, 440.0, 445.0, seg=12)
    m.frustum("concrete_light", 0.0, 0.0, 6.5, 4.0, 445.0, CN_SHAFT_TOP, seg=12)
    # The antenna mast, in steel sections with service rings, to the top.
    m.frustum("steel", 0.0, 0.0, 3.6, 2.4, CN_SHAFT_TOP, 500.0, seg=8)
    m.frustum("paint_white", 0.0, 0.0, 2.4, 1.3, 500.0, 535.0, seg=8)
    m.frustum("steel", 0.0, 0.0, 1.3, 0.4, 535.0, CN_H - 1.0, seg=8)
    for y in (470.0, 500.0, 520.0):
        m.frustum("paint_grey", 0.0, 0.0, 4.2, 4.2, y, y + 0.8, seg=8)
    beacon(CN_ID, m, 0.0, CN_H - 1.0, 0.0)
    for y, r in ((520.0, 2.4), (480.0, 3.4), (CN_SHAFT_TOP - 1.0, 4.4), (365.0, 9.0)):
        for k in range(3):
            a = math.radians(120.0 * k + 60.0)
            beacon(CN_ID, m, r * math.sin(a), y, r * math.cos(a))


EXTRA[CN_ID] = "\n".join([
    # opening_hours Mo-Su 09:00-22:00 (OSM); the ticket, the capacity and the stay are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 5000",
    "open = 9",
    "close = 22",
    'days = "daily"',
    "ticket = 30",
    "stay = 120",
    "outdoor = false",
    "",
])


# =============================================================================
# El Castillo (Temple of Kukulcan), Chichen Itza
# =============================================================================

CAS_ID = "el-castillo-chichen-itza"
CAS_LAT, CAS_LON, CAS_HEADING = 20.6829897, -88.5686416, 24.07
CAS_X, CAS_Z = 56.34 / 2, 55.66 / 2      # half the base square across and along (OSM)
CAS_TOP_HALF = 9.75                      # the top platform, 19.5 m square (estimate)
CAS_TEMPLE = 24.0                        # Wikidata (OSM 30 m)
CAS_PLATFORM = 18.0                      # estimated: the temple 6 m high on it
CAS_STAIR_HALF = 4.6                     # stairs 8.8 to 9.5 m wide (OSM)
CAS_STAIR_OUT = 7.5                      # they reach this far out from the base (OSM)
CAS_TERRACES = 9


def cas_stair(m, half_base):
    """One stair along +Z, from its foot out on the ground to the top platform, with its balustrades."""
    r0, r1 = half_base + CAS_STAIR_OUT, CAS_TOP_HALF
    w = CAS_STAIR_HALF
    pts = [(-w, 0.0, r0), (w, 0.0, r0), (w, 0.0, r1), (-w, 0.0, r1), (-w, CAS_PLATFORM, r1), (w, CAS_PLATFORM, r1)]
    m.solid("paving", pts, [(0, 1, 2, 3), (0, 1, 5, 4), (1, 2, 5), (0, 3, 4), (2, 3, 4, 5)])
    for s in (-1, 1):
        x0, x1 = sorted((s * w, s * (w - 0.9)))
        p = [(x0, 0.0, r0), (x1, 0.0, r0), (x1, 0.0, r1), (x0, 0.0, r1),
             (x0, 0.9, r0), (x1, 0.9, r0), (x1, CAS_PLATFORM + 0.9, r1), (x0, CAS_PLATFORM + 0.9, r1)]
        m.solid("render_grey", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


@landmark(
    CAS_ID, "El Castillo, Chichen Itza",
    "The step pyramid of Kukulcan at Chichen Itza, Mexico: terraces on a square base 55.5 m wide, a stair up the "
    "middle of each side to a platform with a temple on it, 24 m above the plaza, two serpent heads at the foot "
    "of the north stair. Visitors see it from the plaza around it.",
    "Templo de Kukulkán",
    dict(latitude=CAS_LAT, longitude=CAS_LON, heading_deg=CAS_HEADING, osm="relation/3370923"),
    storeys=1, jobs=40, basement_levels=0, depth_m=2.0)
def el_castillo(m):
    """Symmetric about its axis (+Z is the north stair, bearing 24.07): no mirror; the origin is the base's middle."""
    h = CAS_PLATFORM / CAS_TERRACES
    for k in range(CAS_TERRACES):
        f0, f1 = k / CAS_TERRACES, (k + 0.85) / CAS_TERRACES
        hx0, hz0 = CAS_X + (CAS_TOP_HALF - CAS_X) * f0, CAS_Z + (CAS_TOP_HALF - CAS_Z) * f0
        hx1, hz1 = CAS_X + (CAS_TOP_HALF - CAS_X) * f1, CAS_Z + (CAS_TOP_HALF - CAS_Z) * f1
        m.taper("render_grey", 2 * hx0, 2 * hx1, k * h, (k + 1) * h, -hz0, hz0, -hz1, hz1)
        m.box("paving", -hx1, hx1, (k + 1) * h - 0.25, (k + 1) * h, -hz1, hz1)
    # Four stairs, one up the middle of each side.
    for k, half in enumerate((CAS_Z, CAS_X, CAS_Z, CAS_X)):
        turned(m, 90.0 * k, lambda mm, half=half: cas_stair(mm, half))
    # The serpent heads at the foot of the north stair.
    r0 = CAS_Z + CAS_STAIR_OUT
    for s in (-1, 1):
        x = s * (CAS_STAIR_HALF - 0.45)
        m.box("render_grey", x - 0.7, x + 0.7, 0.0, 1.4, r0 - 0.4, r0 + 1.6)
    # The temple on the platform: its walls, the north doorway of three openings, the others single, the roof.
    m.box("render_cream", -6.5, 6.5, CAS_PLATFORM, CAS_TEMPLE - 1.6, -6.0, 6.0)
    for k in (-1, 0, 1):
        m.box("concrete_dark", k * 3.0 - 0.9, k * 3.0 + 0.9, CAS_PLATFORM, CAS_PLATFORM + 3.2, 6.0, 6.1)
    m.box("concrete_dark", -0.9, 0.9, CAS_PLATFORM, CAS_PLATFORM + 3.2, -6.1, -6.0)
    for face in (-1, 1):
        m.box("concrete_dark", face * 6.55 - 0.05, face * 6.55 + 0.05, CAS_PLATFORM, CAS_PLATFORM + 3.2, -0.9, 0.9)
    m.box("render_grey", -6.9, 6.9, CAS_TEMPLE - 1.6, CAS_TEMPLE - 0.6, -6.4, 6.4)
    m.box("render_cream", -6.2, 6.2, CAS_TEMPLE - 0.6, CAS_TEMPLE, -5.7, 5.7)


EXTRA[CAS_ID] = "\n".join([
    # The site's hours, ticket and capacity are estimates (not on the OSM object or Wikidata).
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 8000",
    "open = 8",
    "close = 17",
    'days = "daily"',
    "ticket = 35",
    "stay = 90",
    "outdoor = true",
    'owner = "state"',
    "",
])


# =============================================================================
# Mexico City Metropolitan Cathedral (begun 1570)
# =============================================================================

CAT_ID = "mexico-city-metropolitan-cathedral"
CAT_LAT, CAT_LON = 19.4343938, -99.1331342       # the middle of the outline's bounds (OSM way 862852010)
CAT_AXIS = 7.76                                  # the outline's long axis (north)
CAT_HEADING = 187.76                             # the front, to the Zocalo
CAT_TOWER_H = 67.0                               # Wikidata and the outline's height tag
CAT_ROOF = 40.0                                  # the nave's and transept's OSM parts
CAT_DOME = 55.0                                  # the dome's OSM part
CAT_AXIS_X = 7.5                                 # the nave's axis, east of the outline's middle (OSM parts)


def cat_box(m, mat, s0, s1, x0, x1, y0, y1):
    """A box given in the outline's frame (s north along the axis, x east), drawn in the model's real axes (+Z south,
    the front; +X west)."""
    m.box(mat, -max(x0, x1), -min(x0, x1), y0, y1, -max(s0, s1), -min(s0, s1))


def cat_gable(m, mat, s0, s1, x0, x1, y0, y1, along_s=True):
    """A gabled roof over the box s0..s1, x0..x1 from eaves y0 to ridge y1, the ridge along s (or along x)."""
    X0, X1, Z0, Z1 = -max(x0, x1), -min(x0, x1), -max(s0, s1), -min(s0, s1)
    if along_s:
        xm = (X0 + X1) / 2
        p = [(X0, y0, Z0), (X1, y0, Z0), (X1, y0, Z1), (X0, y0, Z1), (xm, y1, Z0), (xm, y1, Z1)]
        m.solid(mat, p, [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
    else:
        zm = (Z0 + Z1) / 2
        p = [(X0, y0, Z0), (X1, y0, Z0), (X1, y0, Z1), (X0, y0, Z1), (X0, y1, zm), (X1, y1, zm)]
        m.solid(mat, p, [(0, 1, 2, 3), (0, 3, 4), (1, 2, 5), (0, 1, 5, 4), (3, 2, 5, 4)])


def cat_tower(m, s, x):
    X, Z = -x, -s
    m.box("render_grey", X - 7.5, X + 7.5, 0.0, 44.0, Z - 7.5, Z + 7.5)
    m.box("concrete_light", X - 8.0, X + 8.0, 44.0, 45.5, Z - 8.0, Z + 8.0)
    m.box("render_grey", X - 6.0, X + 6.0, 45.5, 56.0, Z - 6.0, Z + 6.0)            # the belfry, 12 m square (OSM)
    for face in (-1, 1):
        for k in (-1, 1):
            m.box("concrete_dark", X + k * 2.6 - 1.2, X + k * 2.6 + 1.2, 47.5, 54.0, Z + face * 6.0 - 0.1, Z + face * 6.0 + 0.1)
            m.box("concrete_dark", X + face * 6.0 - 0.1, X + face * 6.0 + 0.1, 47.5, 54.0, Z + k * 2.6 - 1.2, Z + k * 2.6 + 1.2)
    m.box("concrete_light", X - 6.5, X + 6.5, 56.0, 57.0, Z - 6.5, Z + 6.5)
    # the bell-shaped top
    m.frustum("render_grey", X, Z, 5.0, 5.6, 57.0, 59.5, seg=8)
    m.frustum("render_grey", X, Z, 5.6, 3.2, 59.5, 63.0, seg=8)
    m.frustum("render_grey", X, Z, 3.2, 1.2, 63.0, 65.0, seg=8)
    m.frustum("yellow_paint", X, Z, 0.6, 0.6, 65.0, 66.2, seg=6)
    m.box("iron", X - 0.15, X + 0.15, 66.2, CAT_TOWER_H, Z - 0.15, Z + 0.15)
    m.box("iron", X - 0.6, X + 0.6, 66.4, 66.7, Z - 0.15, Z + 0.15)


def cathedral_real(m):
    # The aisles and side chapels under flat roofs, the full outline (s -67.4 to 67.4, x -23.0 to 38.0), and the
    # north-west annex (x -40.1 to -23.0 from s 15.7).
    cat_box(m, "render_grey", -67.4, 67.4, -23.0, 38.0, 0.0, 20.0)
    cat_box(m, "concrete_light", -67.4, 67.4, -23.0, 38.0, 20.0, 20.8)
    cat_box(m, "render_grey", 15.7, 67.1, -40.1, -23.0, 0.0, 15.0)
    cat_box(m, "concrete_light", 15.7, 67.1, -40.1, -23.0, 15.0, 15.6)
    # Buttresses along the aisles, the chapels' domes along each side.
    for k in range(9):
        s = -50.0 + k * 13.0
        for x in (-23.4, 38.4):
            cat_box(m, "render_grey", s - 1.0, s + 1.0, x - 0.4, x + 0.4, 0.0, 18.0)
        for x in (-16.0, 31.0):
            if abs(s) > 10.0:
                X, Z = -x, -s
                m.frustum("render_grey", X, Z, 3.0, 3.0, 20.8, 22.4, seg=8)
                m.frustum("render_grey", X, Z, 3.0, 0.6, 22.4, 25.0, seg=8)
    # The nave (128.6 by 20.2 m) and the transept (18.2 by 57.0 m), gabled to 40 m.
    nx0, nx1 = CAT_AXIS_X - 10.1, CAT_AXIS_X + 10.1
    cat_box(m, "render_grey", -67.2, 61.4, nx0, nx1, 20.0, 32.0)
    cat_gable(m, "terracotta", -67.2, 61.4, nx0 - 0.4, nx1 + 0.4, 32.0, CAT_ROOF, along_s=True)
    for k in range(10):                                                         # the clerestory windows
        s = -52.0 + k * 11.0
        if abs(s) > 12.0:
            for x in (nx0 - 0.1, nx1 + 0.1):
                cat_box(m, "glass", s - 1.5, s + 1.5, x - 0.1, x + 0.1, 24.0, 30.0)
    tx0, tx1 = CAT_AXIS_X - 28.5, CAT_AXIS_X + 28.5
    cat_box(m, "render_grey", -9.1, 9.1, tx0, tx1, 20.0, 32.0)
    cat_gable(m, "terracotta", -9.5, 9.5, tx0, tx1, 32.0, CAT_ROOF, along_s=False)
    # The dome over the crossing: an octagonal drum, the dome and its lantern, to 55 m.
    X, Z = -CAT_AXIS_X, 0.0
    m.frustum("render_grey", X, Z, 9.6, 9.6, 32.0, 41.0, seg=8)
    m.frustum("glass", X, Z, 9.65, 9.65, 37.0, 40.0, seg=8)
    m.frustum("concrete_light", X, Z, 9.9, 9.9, 41.0, 42.0, seg=8)
    m.frustum("yellow_paint", X, Z, 9.4, 7.2, 42.0, 47.0, seg=16)
    m.frustum("yellow_paint", X, Z, 7.2, 2.2, 47.0, 51.0, seg=16)
    m.frustum("render_grey", X, Z, 1.8, 1.6, 51.0, 54.0, seg=8)
    m.frustum("render_grey", X, Z, 1.6, 0.0, 54.0, CAT_DOME, seg=8)
    # The front between the towers: the facade's three storeys and its central crest.
    cat_box(m, "render_grey", -67.4, -60.0, -10.0, 25.0, 0.0, 42.0)
    cat_box(m, "concrete_light", -67.6, -60.0, -10.4, 25.4, 42.0, 43.0)
    cat_box(m, "render_grey", -67.4, -62.0, 0.5, 14.5, 43.0, 48.0)
    for x0 in (-6.0, 4.5, 15.0):
        cat_box(m, "door", -67.55, -67.4, x0, x0 + 6.0, 0.0, 9.0)
        cat_box(m, "concrete_light", -67.7, -67.4, x0 - 0.8, x0 + 6.8, 9.0, 10.0)
    cat_box(m, "glass", -67.55, -67.4, CAT_AXIS_X - 2.5, CAT_AXIS_X + 2.5, 25.0, 31.0)
    # The two towers at the front, 67 m.
    cat_tower(m, -61.4, 32.3)
    cat_tower(m, -61.9, -17.4)
    # Floodlights on the front, at its foot.
    for x in (-12.0, CAT_AXIS_X, 27.0):
        lamp_light(CAT_ID, -x, 6.0, 67.6)


def cathedral_build(m):
    cathedral_real(m)
    finish(m, CAT_ID)


CAT_LAT2, CAT_LON2 = origin_at(cathedral_build, CAT_ID, CAT_LAT, CAT_LON, CAT_HEADING)


@landmark(
    CAT_ID, "Mexico City Metropolitan Cathedral",
    "Mexico City's cathedral on the north side of the Zocalo, begun in 1570: a nave 128 m long between aisles of side "
    "chapels, a dome over the crossing 55 m up, and on the front two bell towers 67 m high. Open to visitors.",
    "Catedral Metropolitana de la Ciudad de México",
    dict(latitude=CAT_LAT2, longitude=CAT_LON2, heading_deg=CAT_HEADING, osm="way/862852010"),
    storeys=2, jobs=30, basement_levels=1, depth_m=6.0)
def cathedral(m):
    cathedral_build(m)


EXTRA[CAT_ID] = "\n".join([
    # Entry is taken as free; the hours, capacity and stay are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 6000",
    "open = 8",
    "close = 20",
    'days = "daily"',
    "stay = 45",
    "outdoor = false",
    "",
])


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_north_america.py")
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
        text = f.read().replace("europe_city.py", "landmarks_north_america.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
