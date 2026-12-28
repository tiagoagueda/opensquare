#!/usr/bin/env python3
"""Generates the base game's landmarks of North and Central America outside the United States.

    python3 Tools/assets/landmarks_north_america.py [--list]

core.landmarks-north-america: unique landmarks that stand for real structures in Canada, Mexico and Panama, each placeable
once per map ([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts
it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md
for the backlog (entries 111, 116, 117 and 128 to 130). One pack for the region, one generator, built as
landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never traced
from drawings or photographs. The United States have their own pack (landmarks_us.py).

Figures and where they come from: Wikidata (read through the query service on 8 December 2026) and OpenStreetMap (the
objects named below, read with the OpenStreetMap API on 8 December 2026); entries 116, 117 and 130 were read on
23 December 2026. Nothing here is from memory. A figure marked "estimated" is in no source; structural detail (how many
terraces, drums, windows) is stylised.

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
- Lions Gate Bridge, Vancouver (1938; Wikidata Q124352): 1 823 m long with its viaduct, a main span of 472 m, 111 m
  high (Wikidata). OSM: the outline (way 497479013, 1 553.7 m on 30.95 degrees), the two towers (ways 497479011 and
  497479010, bridge:support=pylon, 25.1 by 5.6 m, height 111, 455.2 m apart), the south tower's pier (way 497479012,
  43.9 by 19.1 m), the road (way 4755915: trunk, three lanes, one each way and one reversible, 60 km/h, lit) and the
  path on each side (ways 70954672 and 70954668: foot and bicycle designated, segregated=no, one way for bicycles;
  bridge:colour=green). The model runs from the outline's south end to the end of the north side span, 885.2 m; the
  steel viaduct on the North Shore is a piece of its own (below). The side spans are 187.28 m (Structurae), the clearance 61 m
  (Wikipedia). Estimated: the road's levels, the lanes' width (3.6 m), the trusses' depth (4.6 m), the cables' planes
  and sag, the towers' bracing, the anchorages, the hours of the reversible lane (southbound from 06:00 to 10:00: in
  reality the operators switch it with the traffic). The lions are simple figures. Disagreement: the main span, OSM
  455.2 m between the towers, Wikidata 472 m (OSM's taken).
  Its north viaduct (read 25 December 2026): 669.5 m in 25 spans of steel plate girders on steel towers (the ministry's
  inspection report of 2021), its deck renewed in steel in 1975 (Wikipedia); the outline's north end is 668.5 m beyond
  the side span. It crosses the railway, Welch Street and two paths (OSM), which its towers stand clear of. Estimated: the
  towers' places and shape (from photographs), the girders' depth, the grades and the level at the abutment. The renewals of 1975
  and 2000-2001 do not show and are no stages. The south end is whole: OSM's structure ends by the lions.
- Bridge of the Americas, Panama (1962; Wikidata Q216061): 1 654 m long, a main span of 344 m, 106 m high (Wikidata).
  OSM: the outline (way 745707421, 1 676.3 m on 67.16 degrees, 15.8 m wide), the road (ways 147612377 and 863696429:
  trunk, four lanes, no direction split tagged, foot=no) and a footway on each side (ways 1294803418 and 1294803421).
  OSM maps no piers: the main span is centred on the water between the two shores (coastlines at 148 m and 178 m
  either side of Wikidata's point, along the bridge). From Wikipedia: the tied arch of 259 m in the middle of the main
  span, the roadway of 10.4 m and 61.3 m of clearance. The model is the main span and one span either side; the other
  approach spans are two pieces of their own, to the ends of the outline (read 25 December 2026): 14 spans in all, eleven of them
  deck trusses of 73 to 170 m, and two plate-girder spans of 23 m at the abutments (T.Y. Lin International; The Panama
  Canal Review), on 13 piers (WJE). Estimated in them: the length of each span, the trusses' depth, the piers' shape, the
  ground and the abutments' level (30 m elevation data). Estimated: those two spans' length (115 m, the mean of the eleven approach
  trusses), the piers, the trusses' shape and depth, the road's levels, the split of the lanes (two each way), the
  speed limit (60 km/h; no maxspeed is tagged). Disagreements: the length, OSM 1 676.3 m, Wikidata 1 654 m; Wikipedia
  gives the top as 117 m above mean sea level, Wikidata 106 m (Wikidata's taken).
- Quebec Bridge (1917; Wikidata Q1427489): 987 m long, a main span of 549 m, 104 m high, 30.5 m wide (Wikidata). OSM:
  the outline (way 487189031, 987.3 m on 337.66 degrees), the railway (way 25734029: one track, gauge 1435,
  electrified=no, 60 mph), the road (way 25734031: trunk, three lanes, one each way and one both ways, "middle lane
  reversible", 70 km/h, 9.17 m wide) and the footway (way 39456261, 1.3 m wide, bicycle=dismount). The whole outline
  is built: the cantilever bridge and its short approach spans. The suspended span of 195 m between arms of 177 m and
  the clearance of 46 m are Wikipedia's. OSM maps no piers: the main span is centred on the water between the shores
  (268 m south and 375 m north of Wikidata's point). Estimated: that place, the anchor arms (157 m) and so the
  approach spans (100.5 m south, 23.8 m north), the piers, the floor's level (49.6 m, taken as level), the trusses'
  profile and panels, the hours of the reversible lane (northbound from 06:00 to 10:00).
  Three stages (read 25 December 2026), told apart by the floor: from 3 December 1917 two railway tracks and no road; from
  22 September 1929 a roadway of 4.27 m between the tracks, 24 km/h, for a toll until 1942; the state of today since one
  track was taken away, the other moved and the road widened to 9.15 m, works of 1948 to 1952, inaugurated on 25 May 1952
  (canada.ca; Jacques Cartier and Champlain Bridges; French Wikipedia; Structurae). The federal pages give 1949 for the track.
  The marking of the third lane in 1992-1993 is no stage. Estimated: the first tracks' places (one where today's is),
  the first road's lanes (2.5 m, the game's least), the railway's early speed (80 km/h), the prices of the two changes.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from landmark_kit import GAME_PER_DEGREE, GAME_SCALE, Kit, coord, lerp_table, move, rows  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-north-america"
PACK = dict(
    name="Landmarks of North America",
    description="Unique landmarks of Canada, Mexico and Panama at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of North and Central America outside the United States, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
    sites={},
    stages={},
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes


def landmark(id, name, description, real_name, location, broadcast=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=None))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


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
    "El Castillo",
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
    "Mexico City Metropolitan Cathedral",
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
# Bridges: straight ones, drawn along +Z about the middle of their length
# =============================================================================

def en_from(at, heading, x, z):
    """The point z metres forward along the heading and x to its right of the place `at`."""
    h = math.radians(heading)
    return move(at[0], at[1], z * math.sin(h) + x * math.cos(h), z * math.cos(h) - x * math.sin(h))


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def steps(z0, z1, step):
    n = max(1, int(round((z1 - z0) / step)))
    return [z0 + (z1 - z0) * k / n for k in range(n + 1)]


def bridge_tables(pid, solids, deck, half_width, depth, decks):
    """[clearance] and the [deck-*] tables. solids: (x, z, half_x, half_z, top) in real axes; deck: (z, underside); decks:
    [(name, header lines, [(x, y, z) ...])]. finish() mirrored the model and took SHIFTS off, so the points go with it."""
    sx, sz = SHIFTS[pid]
    at = lambda x, z: (round(-x - sx, 2) + 0.0, round(z - sz, 2) + 0.0)
    out = ["[clearance]",
           "solids = " + rows([(*at(x, z), hx, hz, round(top, 2)) for x, z, hx, hz, top in solids]),
           "deck = " + rows([(at(0.0, z)[1], round(y, 2)) for z, y in deck]),
           f"deck_half_width_m = {num(half_width)}", f"deck_x = {num(at(0.0, 0.0)[0])}", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out += [f"[deck-{dname}]"] + header
        out += ["line = " + rows([(at(x, z)[0], round(y, 2), at(x, z)[1]) for x, y, z in pts]), ""]
    return "\n".join(out)


def bridge(pid, name, description, real_name, osm, at, heading, real, tables, structure, jobs=0):
    """Registers a bridge drawn by real(m) in real-world axes about the point `at`."""
    def build(m):
        real(m)
        finish(m, pid)

    lat, lon = origin_at(build, pid, at[0], at[1], heading)
    EXTRA[pid] = tables()
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=jobs, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=build,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), broadcast=None,
        structure=structure))


def carry_on(pid, name, description, main, osm, z0, z1, real, tables, structure):
    """Registers a piece that carries a straight bridge on: the viaduct from z0 to z1 of the bridge `main`, in the axes `main`
    was drawn in and in the game's metres, so that the two meet to the centimetre on the game's map (GAME_PER_DEGREE, #1594).
    real(m, zm) draws it about the middle zm; tables(zm) gives its [clearance] and decks. It takes main's real name."""
    zm = (z0 + z1) / 2
    whole = next(a for a in PACK["assets"] if a["id"] == main)
    loc = whole["location"]

    def build(m):
        real(m, zm)
        finish(m, pid)

    saved = LIGHTS.pop(pid, None)
    build(Mesh())
    LIGHTS.pop(pid, None)
    if saved is not None:
        LIGHTS[pid] = saved
    sx, sz = SHIFTS[pid]
    x, z = SHIFTS[main][0] - sx, zm + sz - SHIFTS[main][1]       # its origin, right of and before main's
    h = math.radians(loc["heading_deg"])
    lat = loc["latitude"] + (z * math.cos(h) - x * math.sin(h)) / GAME_PER_DEGREE
    lon = loc["longitude"] + (z * math.sin(h) + x * math.cos(h)) / (GAME_PER_DEGREE * math.cos(math.radians(loc["latitude"])))
    EXTRA[pid] = tables(zm)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=build,
        real_name=whole["real_name"], location=dict(latitude=lat, longitude=lon, heading_deg=loc["heading_deg"], osm=osm),
        broadcast=None, structure=structure))


def lamp(m, pid, mat, x, y, z, side, height=8.0):
    """A street lamp at the deck's edge, its arm over the road."""
    m.box(mat, x - 0.1, x + 0.1, y, y + height, z - 0.1, z + 0.1)
    xh = x + side * 1.4
    m.box(mat, min(x, xh), max(x, xh), y + height - 0.15, y + height, z - 0.08, z + 0.08)
    m.box("light_warm", xh - 0.35, xh + 0.35, y + height - 0.4, y + height - 0.15, z - 0.2, z + 0.2)
    lamp_light(pid, xh, y + height - 0.3, z)


def road_marks(m, y_of, x0, lanes, w, z0, z1, centre=False):
    """The lines of a road of `lanes` lanes w wide, the first one's left edge at x0: solid edges, dashes between.
    centre: a continuous double yellow line down the middle instead of its dashes."""
    zs = steps(z0, z1, 12.0)
    for k in range(lanes + 1):
        x = x0 + k * w
        if k in (0, lanes):
            x += 0.12 if k == 0 else -0.12
        for i, (a, b) in enumerate(zip(zs, zs[1:])):
            if centre and 2 * k == lanes:
                for xc in (x - 0.15, x + 0.15):
                    c = [(xc - 0.07, y_of(a) + 0.02, a), (xc + 0.07, y_of(a) + 0.02, a), (xc + 0.07, y_of(b) + 0.02, b), (xc - 0.07, y_of(b) + 0.02, b)]
                    m.face("yellow_paint", c, (xc, y_of(a) - 5.0, (a + b) / 2))
                continue
            if k not in (0, lanes) and i % 2:
                continue
            c = [(x - 0.07, y_of(a) + 0.02, a), (x + 0.07, y_of(a) + 0.02, a), (x + 0.07, y_of(b) + 0.02, b), (x - 0.07, y_of(b) + 0.02, b)]
            m.face("paint_white", c, (x, y_of(a) - 5.0, (a + b) / 2))


# =============================================================================
# Lions Gate Bridge, Vancouver (1938)
# =============================================================================

LG_ID = "lions-gate-bridge"
LG_AT = (49.3152778, -123.1383333)               # Wikidata's point, the origin of the OSM figures below
LG_HEADING = 30.95                               # Stanley Park to the North Shore (OSM way 497479013)
LG_AXIS_X = -23.9                                # the middle of the two paths (OSM)
LG_S0 = -464.0                                   # the bridge's south end (OSM)
LG_PYLONS = (-221.3, 233.9)                      # the towers (OSM ways 497479011 and 497479010)
LG_SIDE = 187.28                                 # the side spans (Structurae)
LG_S1 = LG_PYLONS[1] + LG_SIDE                   # the north end: where the viaduct begins
LG_MID_S = (LG_S0 + LG_S1) / 2
LG_L = (LG_S1 - LG_S0) / 2
LG_TOWERS = tuple(p - LG_MID_S for p in LG_PYLONS)
LG_BENTS = (LG_TOWERS[0] - LG_SIDE, LG_L)        # the ends of the side spans
LG_TOP = 111.0                                   # Wikidata and OSM
LG_CLEAR = 61.0                                  # 200 ft over the water (Wikipedia)
LG_TRUSS = 4.6                                   # the stiffening trusses' depth (estimate)
LG_CABLE_X = 9.9                                 # the cables' planes, outside the paths (estimate)
LG_ROAD_X = 0.35                                 # the road's middle (OSM way 4755915)
LG_LANE = 3.6                                    # three lanes (OSM); their width is an estimate
LG_PATH_X = 7.4                                  # the two paths (OSM ways 70954672 and 70954668)
LG_HALF = 10.5
LG_SADDLE = 109.6
LG_CENTRE = (LG_TOWERS[0] + LG_TOWERS[1]) / 2


def lg_road(z):
    """The road's level over the sea: a crest at mid-span, falling to both shores (estimated from the clearance)."""
    d = z - LG_CENTRE
    crest = LG_CLEAR + LG_TRUSS + 0.8
    return crest - (4.0 * (d / 470.0) ** 2 if d < 0 else 8.0 * (d / 415.0) ** 2)


def lg_cable(z):
    p0, p1 = LG_TOWERS
    if p0 <= z <= p1:
        low = lg_road(LG_CENTRE) + 2.2
        u = (z - LG_CENTRE) / ((p1 - p0) / 2)
        return low + (LG_SADDLE - low) * u * u
    tower, end = (p0, LG_BENTS[0]) if z < p0 else (p1, LG_BENTS[1] - 1.0)
    u = (z - tower) / (end - tower)
    y1 = lg_road(end) + 0.6
    return LG_SADDLE + (y1 - LG_SADDLE) * u - 4 * 6.0 * u * (1 - u)


def lg_leg_x(y):
    """The legs' middle at the height y: leaning in from the pier to the saddles."""
    return 11.0 + (LG_CABLE_X - 11.0) * min(1.0, y / 60.0)


def lg_tower(m, z):
    mat = "green_paint"
    # the pier: a long rounded block in the water (OSM way 497479012, 43.9 by 19.1 m)
    m.box("concrete", -14.5, 14.5, -10.0, 5.5, z - 9.5, z + 9.5)
    for s in (-1, 1):
        m.frustum("concrete", s * 14.5, z, 7.4, 7.4, -10.0, 5.5, seg=16, rz0=9.5, rz1=9.5)
        m.box("concrete_light", s * 11.0 - 3.0, s * 11.0 + 3.0, 5.5, 7.5, z - 4.4, z + 4.4)
        levels = [7.5, 24.0, 40.0, 56.0, 72.0, 90.0, LG_TOP - 1.4]
        for y0, y1 in zip(levels, levels[1:]):
            x0, x1 = s * lg_leg_x(y0), s * lg_leg_x(y1)
            w0, w1 = 2.7 - 0.012 * y0, 2.7 - 0.012 * y1
            d0, d1 = 5.4 - 0.02 * y0, 5.4 - 0.02 * y1
            m.taper(mat, w0, w1, y0, y1, z - d0 / 2, z + d0 / 2, z - d1 / 2, z + d1 / 2, cx=x0, cx1=x1)
        m.box(mat, s * LG_CABLE_X - 1.1, s * LG_CABLE_X + 1.1, LG_TOP - 1.4, LG_TOP - 0.4, z - 2.4, z + 2.4)
        beacon(LG_ID, m, s * LG_CABLE_X, LG_TOP - 1.0, z)
    # struts and crossed braces: three panels under the deck, two over the road, the portal at the top
    road = lg_road(z)
    under = [8.5, 26.0, 43.0, road - LG_TRUSS - 2.0]
    over = [road + 9.0, road + 23.0, LG_TOP - 5.0]
    for tier in (under, over):
        for y0, y1 in zip(tier, tier[1:]):
            for e in (-1.4, 1.4):
                m.beam(mat, (-lg_leg_x(y0) + 0.8, y0, z + e), (lg_leg_x(y1) - 0.8, y1, z + e), 0.8)
                m.beam(mat, (lg_leg_x(y0) - 0.8, y0, z + e), (-lg_leg_x(y1) + 0.8, y1, z + e), 0.8)
        for y in tier:
            x = lg_leg_x(y) - 0.9
            m.box(mat, -x, x, y - 0.9, y + 0.9, z - 1.8, z + 1.8)
    x = LG_CABLE_X - 0.9
    m.box(mat, -x, x, LG_TOP - 5.0, LG_TOP - 2.2, z - 1.8, z + 1.8)


def lg_lion(m, x, z):
    """A seated lion on its plinth, looking south to who drives onto the bridge: a simple figure."""
    y = lg_road(z)
    m.box("concrete_light", x - 1.3, x + 1.3, y - 4.0, y + 2.2, z - 2.2, z + 2.2)
    m.box("concrete", x - 1.5, x + 1.5, y + 2.2, y + 2.5, z - 2.4, z + 2.4)
    m.box("concrete_light", x - 0.95, x + 0.95, y + 2.5, y + 3.2, z - 2.0, z + 1.9)          # the paws and the haunches
    m.taper("concrete_light", 1.8, 1.4, y + 3.2, y + 5.2, z - 1.0, z + 1.9, z - 1.2, z + 0.4, cx=x)
    m.ellipsoid("concrete_light", x, y + 5.7, z - 0.9, 1.0, 1.05, 0.95, seg=8, rings=5)          # the mane
    m.box("concrete_light", x - 0.42, x + 0.42, y + 5.2, y + 6.0, z - 2.1, z - 1.2)


def lg_deck(m, zs, road, zm=0.0):
    """The deck from end to end of zs: the road, the kerbs, the two paths and their railings. zm: the place of the model's z = 0."""
    mat = "green_paint"
    r0 = LG_ROAD_X - 1.5 * LG_LANE
    r1 = LG_ROAD_X + 1.5 * LG_LANE
    for a, b in zip(zs, zs[1:]):
        ya, yb = road(a), road(b)
        a, b = a - zm, b - zm
        deckbox(m, "asphalt", r0, r1, a, ya - 0.45, ya, b, yb - 0.45, yb)
        for s in (-1, 1):
            edge = r0 if s < 0 else r1
            x0, x1 = sorted((edge, s * (LG_PATH_X - 1.35)))
            deckbox(m, "concrete_light", x0, x1, a, ya - 0.45, ya + 0.8, b, yb - 0.45, yb + 0.8)
            x0, x1 = sorted((s * (LG_PATH_X - 1.35), s * (LG_PATH_X + 1.35)))
            deckbox(m, "concrete", x0, x1, a, ya - 0.45, ya + 0.2, b, yb - 0.45, yb + 0.2)
            x = s * (LG_PATH_X + 1.4)
            for h in (0.7, 1.35):
                deckbox(m, mat, x - 0.05, x + 0.05, a, ya + h - 0.05, ya + h + 0.05, b, yb + h - 0.05, yb + h + 0.05)
            deckbox(m, mat, x - 0.07, x + 0.07, a, ya - 0.45, ya + 0.3, b, yb - 0.45, yb + 0.3)
            m.box(mat, x - 0.06, x + 0.06, ya + 0.2, ya + 1.4, a - 0.06, a + 0.06)


def lg_signals(m, y, z):
    """The lane signals over the road, on a gantry."""
    for s in (-1, 1):
        m.box("paint_grey", s * 5.95 - 0.12, s * 5.95 + 0.12, y, y + 6.4, z - 0.12, z + 0.12)
    m.box("paint_grey", -6.07, 6.07, y + 6.2, y + 6.6, z - 0.12, z + 0.12)
    for k in (-1, 0, 1):
        m.box("paint_black", LG_ROAD_X + k * LG_LANE - 0.5, LG_ROAD_X + k * LG_LANE + 0.5, y + 5.4, y + 6.4, z - 0.25, z + 0.25)


def lg_bents(m, z0, z1, top, foot, zm=0.0, wide=(8.6, 7.2), thick=0.95):
    """A steel tower of the viaduct: two bents of two leaning legs, crossed bracing on its four sides, a cap under the girders
    of each bent and four concrete feet. top(z): the girders' underside."""
    mat = "green_paint"
    y1 = min(top(z0), top(z1)) - 0.9
    n = max(1, int(round((y1 - foot) / 13.0)))
    levels = [foot + 1.0 + (y1 - foot - 1.0) * k / n for k in range(n + 1)]
    x_at = lambda y: wide[0] + (wide[1] - wide[0]) * (y - foot) / (y1 - foot)
    a, b = z0 - zm, z1 - zm
    for z, zr in ((a, z0), (b, z1)):
        for s in (-1, 1):
            m.cbox("concrete", s * wide[0], z, 3.0, 3.0, foot - 8.0, foot + 1.0)
            m.beam(mat, (s * x_at(foot), foot + 0.5, z), (s * x_at(y1), y1, z), thick)
        m.box(mat, -wide[1] - 0.8, wide[1] + 0.8, y1 - 0.2, top(zr), z - 0.55, z + 0.55)
        for ya, yb in zip(levels, levels[1:]):
            m.beam(mat, (-x_at(ya), ya, z), (x_at(yb), yb, z), 0.4)
            m.beam(mat, (x_at(ya), ya, z), (-x_at(yb), yb, z), 0.4)
            m.beam(mat, (-x_at(ya), ya, z), (x_at(ya), ya, z), 0.45)
    for s in (-1, 1):
        for ya, yb in zip(levels, levels[1:]):
            m.beam(mat, (s * x_at(ya), ya, a), (s * x_at(yb), yb, b), 0.4)
            m.beam(mat, (s * x_at(ya), ya, b), (s * x_at(yb), yb, a), 0.4)
            m.beam(mat, (s * x_at(yb), yb, a), (s * x_at(yb), yb, b), 0.45)


def lg_real(m):
    mat = "green_paint"
    zs = sorted(set(steps(-LG_L, LG_L, 14.0) + list(LG_TOWERS) + [LG_BENTS[0]]))
    r0 = LG_ROAD_X - 1.5 * LG_LANE
    lg_deck(m, zs, lg_road)
    # The stiffening trusses under the deck, over the three suspended spans.
    spans = ((LG_BENTS[0], LG_TOWERS[0], 13), (LG_TOWERS[0], LG_TOWERS[1], 32), (LG_TOWERS[1], LG_BENTS[1], 13))
    for z0, z1, n in spans:
        ps = [z0 + (z1 - z0) * k / n for k in range(n + 1)]
        for s in (-1, 1):
            x = s * (LG_CABLE_X - 0.7)
            for a, b in zip(ps, ps[1:]):
                c = (a + b) / 2
                top, bot = (lambda z: lg_road(z) - 0.8), (lambda z: lg_road(z) - LG_TRUSS + 0.3)
                m.beam(mat, (x, top(a), a), (x, top(b), b), 0.7)
                m.beam(mat, (x, bot(a), a), (x, bot(b), b), 0.6)
                m.beam(mat, (x, bot(a), a), (x, top(c), c), 0.4)
                m.beam(mat, (x, top(c), c), (x, bot(b), b), 0.4)
        for z in ps:
            y = lg_road(z)
            m.box(mat, -LG_CABLE_X, LG_CABLE_X, y - 1.5, y - 0.45, z - 0.25, z + 0.25)
            m.box(mat, -LG_CABLE_X + 0.7, LG_CABLE_X - 0.7, y - LG_TRUSS + 0.1, y - LG_TRUSS + 0.5, z - 0.2, z + 0.2)
    for z in LG_TOWERS:
        lg_tower(m, z)
    # The two main cables and their hangers.
    cs = (steps(LG_BENTS[0], LG_TOWERS[0], 24.0)[:-1] + steps(LG_TOWERS[0], LG_TOWERS[1], 15.0)[:-1] + steps(LG_TOWERS[1], LG_BENTS[1] - 1.0, 24.0))
    for s in (-1, 1):
        x = s * LG_CABLE_X
        for a, b in zip(cs, cs[1:]):
            m.tube(mat, (x, lg_cable(a), a), (x, lg_cable(b), b), 0.24, 0.24, seg=6)
        for z0, z1, n in spans:
            for k in range(1, 2 * n):
                z = z0 + (z1 - z0) * k / (2 * n)
                if lg_cable(z) > lg_road(z) + 1.0:
                    m.beam(mat, (x, lg_cable(z), z), (x, lg_road(z) - 0.9, z), 0.09)
                    m.box(mat, min(x, x - s * 0.7), max(x, x - s * 0.7), lg_road(z) - 1.0, lg_road(z) - 0.7, z - 0.1, z + 0.1)
    # The south end: the anchorage and the approach on the bluff of Prospect Point, the two lions either side of the road.
    a0, a1 = -LG_L, LG_BENTS[0]
    deckbox(m, "concrete", -11.0, 11.0, a0, 0.0, lg_road(a0) - 0.45, a1, 0.0, lg_road(a1) - 0.45)
    deckbox(m, "concrete_light", -11.4, 11.4, a0, lg_road(a0) - 1.8, lg_road(a0) - 0.5, a1 + 0.3, lg_road(a1) - 1.8, lg_road(a1) - 0.5)
    for s in (-1, 1):
        lg_lion(m, s * 12.3, a0 + 4.0)
    # The north end: the braced steel tower the cables come down to, their saddles beside the road; the viaduct begins there.
    z = LG_BENTS[1]
    lg_bents(m, z - 12.5, z - 1.0, lambda _: lg_road(z) - LG_TRUSS - 0.2, 5.0, wide=(10.6, 9.4), thick=1.5)
    for s in (-1, 1):
        x = s * LG_CABLE_X
        m.beam(mat, (x, lg_road(z) - 1.0, z - 5.5), (x, lg_road(z) + 0.4, z - 1.0), 0.6)
        m.box(mat, x - 0.5, x + 0.5, lg_road(z) - 2.4, lg_road(z) + 0.5, z - 1.6, z - 0.4)
    road_marks(m, lg_road, r0, 3, LG_LANE, -LG_L, LG_L)
    # The lane signals over the road: a gantry at each end of the suspended spans and at mid-span.
    for z in (LG_BENTS[0] + 20.0, LG_CENTRE, LG_BENTS[1] - 30.0):
        lg_signals(m, lg_road(z), z)
    for s in (-1, 1):
        z = -LG_L + 20.0 + (15.0 if s > 0 else 0.0)
        while z < LG_L - 5.0:
            if min(abs(z - t) for t in LG_TOWERS) > 6.0:
                lamp(m, LG_ID, mat, s * 5.95, lg_road(z) + 0.8, z, -s, 7.5)
            z += 40.0


def lg_decks(line):
    """The road and the two paths along the (y, z) points of the road."""
    # Three lanes, the middle one drawn northbound (OSM lanes:reversible=1): southbound into the city in the morning. The
    # hours are estimates; in the real bridge the operators change it with the traffic, by the signals over the lanes.
    road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [2, 1]", f"lane_width_m = {num(LG_LANE)}",
                     'reversible = ["forward 1 06:00-10:00"]', 'reversible_by = "signals"'],
            [(LG_ROAD_X, y, z) for y, z in line])
    paths = [(name, ['network = "path"', 'preset = "core.shared-path"'], [(x, y + 0.2, z) for y, z in line])
             for name, x in (("path-west", -LG_PATH_X), ("path-east", LG_PATH_X))]
    return [road] + paths


def lg_tables():
    solids = [(0.0, z, 21.9, 9.5, 5.5) for z in LG_TOWERS]
    for z in LG_TOWERS:
        solids += [(s * 10.0, z, 2.6, 2.8, LG_TOP) for s in (-1, 1)]
    solids.append((0.0, (LG_BENTS[0] - LG_L) / 2, 11.0, (LG_BENTS[0] + LG_L) / 2, lg_road(LG_BENTS[0]) - 0.5))
    solids += [(s * 10.0, LG_BENTS[1] - d, 1.6, 1.6, lg_road(LG_BENTS[1]) - LG_TRUSS - 0.3) for s in (-1, 1) for d in (12.5, 1.6)]
    zs = steps(-LG_L, LG_L, 40.0)
    deck = [(z, lg_road(z) - LG_TRUSS) for z in zs]
    return bridge_tables(LG_ID, solids, deck, LG_HALF, LG_TRUSS + 7.0, lg_decks([(lg_road(z), z) for z in zs]))


bridge(
    LG_ID, "Lions Gate Bridge",
    "Vancouver's green suspension bridge over the First Narrows of Burrard Inlet, from Stanley Park to the North Shore, opened in "
    "1938: two steel towers 111 m high, the deck some 61 m above the water and two concrete lions at its south end. The "
    "road has three lanes, the middle one reversible, with a path for walking and cycling on each side.",
    "Lions Gate Bridge", "way/497479013", en_from(LG_AT, LG_HEADING, LG_AXIS_X, LG_MID_S), LG_HEADING, lg_real, lg_tables,
    dict(road_speed_kmh=60, datum="sea"), jobs=10)


# The viaduct on the North Shore, from the end of the north side span to the abutment (the end of OSM way 497479013).
LV_ID = "lions-gate-bridge-north-viaduct"
LV_Z0 = LG_L
LV_Z1 = LG_L + (1089.7 - LG_S1) * GAME_SCALE
LV_END_Y = 19.5                                  # the road at the abutment, some 7 m over the ground (estimate)
LV_BEND = 80.0                                   # the length over which the side span's grade steepens to the viaduct's
LV_GIRDER = 2.9                                  # the plate girders' depth (estimate)
LV_FOOT = 9.0                                    # the ground of the shore, 5 to 13 m (30 m elevation data)
# The steel towers' two bents, from the viaduct's start: 25 spans (the ministry's report), 12 towers of 14 m between 13 spans of
# some 38 m, as photographs show them; the seventh moved clear of Welch Street (OSM).
LV_TOWERS = [(38.3 + 52.2 * k - (11.0 if k == 6 else 0.0), 52.2 + 52.2 * k - (11.0 if k == 6 else 0.0)) for k in range(12)]
LV_ANCHOR = 76.0                                 # the cables' anchorage beyond the side span (estimate from photographs)


def lv_road(z):
    """The road's level: on from the bridge's end at its grade, then at one grade down to the abutment."""
    u, run = z - LV_Z0, LV_Z1 - LV_Z0
    y0 = lg_road(LV_Z0)
    g0 = 16.0 * (LV_Z0 - LG_CENTRE) / 415.0 ** 2
    g1 = (y0 - LV_END_Y - g0 * LV_BEND / 2) / (run - LV_BEND / 2)
    if u <= LV_BEND:
        return y0 - g0 * u - (g1 - g0) * u * u / (2 * LV_BEND)
    return LV_END_Y + g1 * (run - u)


def lv_line():
    return sorted([LV_Z0 + LV_BEND * k / 4 for k in range(4)] + steps(LV_Z0 + LV_BEND, LV_Z1, 60.0))


def lv_real(m, zm):
    mat = "green_paint"
    marks = [LV_Z0] + [LV_Z0 + u for t in LV_TOWERS for u in t] + [LV_Z1]
    zs = []
    for a, b in zip(marks, marks[1:]):
        zs += steps(a, b, 13.0)[:-1]
    zs = sorted(set(zs + [LV_Z0 + LV_BEND * k / 6 for k in range(7)] + [LV_Z1]))
    lg_deck(m, zs, lv_road, zm)
    # Two plate girders with their stiffeners, floor beams and brackets under the paths.
    for a, b in zip(zs, zs[1:]):
        ya, yb = lv_road(a), lv_road(b)
        for s in (-1, 1):
            x0, x1 = sorted((s * 6.35, s * 6.75))
            deckbox(m, mat, x0, x1, a - zm, ya - LV_GIRDER, ya - 0.45, b - zm, yb - LV_GIRDER, yb - 0.45)
            for h in (LV_GIRDER, 0.75):
                x0, x1 = sorted((s * 6.1, s * 7.0))
                deckbox(m, mat, x0, x1, a - zm, ya - h, ya - h + 0.18, b - zm, yb - h, yb - h + 0.18)
            m.solid(mat, [(s * 6.7, ya - 0.45, a - zm - 0.12), (s * 8.7, ya - 0.45, a - zm - 0.12), (s * 6.7, ya - 1.9, a - zm - 0.12),
                          (s * 6.7, ya - 0.45, a - zm + 0.12), (s * 8.7, ya - 0.45, a - zm + 0.12), (s * 6.7, ya - 1.9, a - zm + 0.12)],
                    [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        m.box(mat, -6.5, 6.5, ya - 1.7, ya - 0.45, a - zm - 0.2, a - zm + 0.2)
        x = (ya + yb) / 2 - LV_GIRDER + 0.3
        m.beam(mat, (-6.3, x, a - zm), (6.3, x, b - zm), 0.25)
    top = lambda z: lv_road(z) - LV_GIRDER
    for a, b in LV_TOWERS:
        lg_bents(m, LV_Z0 + a, LV_Z0 + b, top, LV_FOOT, zm)
    # The cables go on down from their saddles at the bridge's end to the anchorage in the ground.
    z = LV_Z0 + LV_ANCHOR
    m.box("concrete", -13.0, 13.0, 2.0, 15.0, z - zm - 5.0, z - zm + 14.0)
    m.box("concrete_light", -13.4, 13.4, 14.4, 15.4, z - zm - 5.4, z - zm + 14.4)
    for s in (-1, 1):
        a, b = (s * LG_CABLE_X, lg_road(LG_BENTS[1]) + 0.6, LV_Z0 - 1.0 - zm), (s * LG_CABLE_X, 14.0, z - zm)
        m.tube(mat, a, b, 0.24, 0.24, seg=6)
    # The abutment on the North Shore.
    y = lv_road(LV_Z1)
    m.box("concrete", -9.2, 9.2, LV_FOOT - 6.0, y - 0.45, LV_Z1 - zm - 1.6, LV_Z1 - zm)
    for s in (-1, 1):
        x0, x1 = sorted((s * 8.6, s * 9.2))
        m.box("concrete", x0, x1, LV_FOOT - 6.0, y + 0.2, LV_Z1 - zm - 6.0, LV_Z1 - zm)
    road_marks(m, lambda v: lv_road(v + zm), LG_ROAD_X - 1.5 * LG_LANE, 3, LG_LANE, LV_Z0 - zm, LV_Z0 + LV_BEND - zm)
    road_marks(m, lambda v: lv_road(v + zm), LG_ROAD_X - 1.5 * LG_LANE, 3, LG_LANE, LV_Z0 + LV_BEND - zm, LV_Z1 - zm)
    for u in (215.0, 475.0):
        lg_signals(m, lv_road(LV_Z0 + u), LV_Z0 + u - zm)
    for s in (-1, 1):
        u = 12.0 + (20.0 if s > 0 else 0.0)
        while u < LV_Z1 - LV_Z0 - 5.0:
            lamp(m, LV_ID, mat, s * 5.95, lv_road(LV_Z0 + u) + 0.8, LV_Z0 + u - zm, -s, 7.5)
            u += 40.0


def lv_tables(zm):
    top = lambda z: lv_road(z) - LV_GIRDER
    solids = [(s * 8.2, LV_Z0 + u - zm, 1.6, 1.6, top(LV_Z0 + u)) for t in LV_TOWERS for u in t for s in (-1, 1)]
    solids.append((0.0, LV_Z0 + LV_ANCHOR + 4.5 - zm, 13.4, 9.9, 15.4))
    solids.append((0.0, LV_Z1 - 0.8 - zm, 9.2, 0.8, top(LV_Z1)))
    line = lv_line()
    return bridge_tables(LV_ID, solids, [(z - zm, top(z)) for z in line], LG_HALF, LV_GIRDER + 7.0, lg_decks([(lv_road(z), z - zm) for z in line]))


carry_on(
    LV_ID, "Lions Gate Bridge, north viaduct",
    "The viaduct that brings the road down from the Lions Gate Bridge to the North Shore: 669 m of green plate girders in 25 spans "
    "on tall braced steel towers, over the railway and Welch Street, its deck renewed in steel in 1975. The bridge's three lanes, "
    "the middle one reversible, and its two paths carry on along it. Joins the bridge at the end of its north side span.",
    LG_ID, "way/497479013", LV_Z0, LV_Z1, lv_real, lv_tables, dict(road_speed_kmh=60, datum="sea"))
PACK["sites"][LG_ID] = {
    "name": "Lions Gate Bridge", "real_name": "Lions Gate Bridge", "main": LG_ID,
    "description": "Vancouver's suspension bridge over the First Narrows as one landmark, with the steel viaduct that brings its road down to the North Shore.",
    "pieces": [LG_ID, LV_ID], "ground": None}


# =============================================================================
# Bridge of the Americas, Panama (1962)
# =============================================================================

BA_ID = "bridge-of-the-americas"
BA_AT = (8.9430556, -79.565)                     # Wikidata's point, the origin of the OSM figures below
BA_HEADING = 67.16                               # from the west bank to Panama City (OSM way 745707421)
BA_AXIS_X = -14.55                               # the middle of the two footways at the canal (OSM)
BA_MID_S = 15.0                                  # the middle of the water between the shores (OSM coastlines, 326 m apart)
BA_MAIN = 344.0                                  # Wikidata
BA_ARCH = 259.0                                  # the tied arch in the middle of it (Wikipedia)
BA_SIDE = 115.0                                  # the spans beside it: the mean of the approach trusses (estimate)
BA_TOP = 106.0                                   # Wikidata
BA_CLEAR = 61.3                                  # over high water (Wikipedia)
BA_L = BA_MAIN / 2 + BA_SIDE
BA_ROAD_MID = 64.8                               # estimate: the hung floor 3.5 m deep over the clearance
BA_FALL = 7.0                                    # the road's fall from the middle to the model's ends (estimate)
BA_RIB_X = 8.7                                   # the trusses' planes, outside the footways (estimate)
BA_LANE = 2.6                                    # four lanes on a roadway of 10.4 m (OSM and Wikipedia)
BA_PATH_X = 6.85                                 # the footways (OSM ways 1294803418 and 1294803421)
BA_SPRING = 30.0                                 # the piers' tops (estimate)


def ba_road(z):
    return BA_ROAD_MID - BA_FALL * (z / BA_L) ** 2


def ba_lower(z):
    """The trusses' lower chord: from the pier up to the arch's spring at the road, and level under the anchor spans' ends."""
    a = abs(z)
    if a <= BA_MAIN / 2:
        u = (a - BA_ARCH / 2) / (BA_MAIN / 2 - BA_ARCH / 2)
        return ba_road(z) - 3.0 - (ba_road(BA_MAIN / 2) - 3.0 - BA_SPRING) * max(0.0, u) ** 1.3
    u = (a - BA_MAIN / 2) / BA_SIDE
    low = ba_road(BA_L) - 11.0
    return low - (low - BA_SPRING) * (1 - u) ** 2


def ba_arch(z):
    """The arch's two chords over the road: they meet at its springs, 6.5 m apart at the crown."""
    u = z / (BA_ARCH / 2)
    foot = ba_road(BA_ARCH / 2) - 1.0
    outer = foot + (BA_TOP - 0.7 - foot) * (1 - u * u)
    return outer - 6.5 * (1 - u ** 4), outer


def ba_pier(m, z, top, w, d):
    """A concrete pier: two shafts on a footing, tied by a cap and a cross wall."""
    m.box("concrete", -w - 5.0, w + 5.0, -10.0, 4.0, z - d - 3.0, z + d + 3.0)
    for s in (-1, 1):
        m.taper("concrete_light", 6.4, 4.6, 4.0, top - 2.0, z - d, z + d, z - d * 0.7, z + d * 0.7, cx=s * w, cx1=s * BA_RIB_X)
    m.box("concrete_light", -w, w, 4.0, 4.0 + (top - 6.0) * 0.45, z - d * 0.35, z + d * 0.35)
    m.box("concrete", -BA_RIB_X - 2.6, BA_RIB_X + 2.6, top - 2.0, top, z - d * 0.75, z + d * 0.75)


def ba_deck(m, zs, road, zm=0.0):
    """The roadway, the footways with their kerbs and railings, and the stringers, from end to end of zs. zm: the place of z = 0."""
    mat = "steel"
    half = 2 * BA_LANE
    for a, b in zip(zs, zs[1:]):
        ya, yb = road(a), road(b)
        a, b = a - zm, b - zm
        deckbox(m, "asphalt", -half, half, a, ya - 0.5, ya, b, yb - 0.5, yb)
        for s in (-1, 1):
            x0, x1 = sorted((s * half, s * 7.95))
            deckbox(m, "concrete_light", x0, x1, a, ya - 0.5, ya + 0.2, b, yb - 0.5, yb + 0.2)
            x0, x1 = sorted((s * half, s * (half + 0.3)))
            deckbox(m, "concrete", x0, x1, a, ya + 0.2, ya + 0.8, b, yb + 0.2, yb + 0.8)
            for h in (0.7, 1.3):
                x = s * 7.9
                deckbox(m, mat, x - 0.05, x + 0.05, a, ya + h - 0.05, ya + h + 0.05, b, yb + h - 0.05, yb + h + 0.05)
        for s in (-1, 1):
            m.box(mat, s * 7.9 - 0.06, s * 7.9 + 0.06, ya + 0.2, ya + 1.35, a - 0.06, a + 0.06)
        for x in (-4.0, 0.0, 4.0):
            deckbox(m, mat, x - 0.2, x + 0.2, a, ya - 1.6, ya - 0.5, b, yb - 1.6, yb - 0.5)


def ba_real(m):
    mat = "steel"
    half = 2 * BA_LANE
    ba_deck(m, steps(-BA_L, BA_L, 14.0), ba_road)
    road_marks(m, ba_road, -half, 4, BA_LANE, -BA_L, BA_L, centre=True)      # double yellow, no barrier (photographs on Commons)
    X = BA_RIB_X
    arch = [-BA_ARCH / 2 + BA_ARCH * k / 20 for k in range(21)]
    arm = BA_MAIN / 2 - BA_ARCH / 2
    sides = [BA_ARCH / 2 + arm * k / 4 for k in range(4)] + [BA_MAIN / 2 + BA_SIDE * k / 10 for k in range(11)]
    # The tied arch: two chords, posts and diagonals, the tie along the road and the hangers.
    for s in (-1, 1):
        x = s * X
        for i, (a, b) in enumerate(zip(arch, arch[1:])):
            (la, ua), (lb, ub) = ba_arch(a), ba_arch(b)
            m.beam(mat, (x, la, a), (x, lb, b), 1.3)
            m.beam(mat, (x, ua, a), (x, ub, b), 1.3)
            if a + b < 0:
                m.beam(mat, (x, ua, a), (x, lb, b), 0.6)
            else:
                m.beam(mat, (x, la, a), (x, ub, b), 0.6)
            m.beam(mat, (x, ba_road(a) - 1.2, a), (x, ba_road(b) - 1.2, b), 1.2)
        for z in arch[1:-1]:
            lo, hi = ba_arch(z)
            m.beam(mat, (x, lo, z), (x, hi, z), 0.7)
            m.beam(mat, (x, ba_road(z) - 1.0, z), (x, lo, z), 0.3)
        # The cantilever arms and the spans beside them: trusses under the road.
        for e in (-1, 1):
            for i, (a, b) in enumerate(zip(sides, sides[1:])):
                za, zb = e * a, e * b
                ta, tb = ba_road(za) - 1.2, ba_road(zb) - 1.2
                m.beam(mat, (x, ta, za), (x, tb, zb), 1.2)
                m.beam(mat, (x, ba_lower(za), za), (x, ba_lower(zb), zb), 1.2)
                if i % 2:
                    m.beam(mat, (x, ta, za), (x, ba_lower(zb), zb), 0.7)
                else:
                    m.beam(mat, (x, ba_lower(za), za), (x, tb, zb), 0.7)
            for z in sides:
                m.beam(mat, (x, ba_lower(e * z), e * z), (x, ba_road(e * z) - 1.2, e * z), 0.8)
    # The bracing between the two sides.
    for a, b in zip(arch, arch[1:]):
        for f in (0, 1):
            ya, yb = ba_arch(a)[f], ba_arch(b)[f]
            if min(ya, yb) > ba_road(a) + 6.5:
                m.beam(mat, (-X, ya, a), (X, yb, b), 0.45)
                m.beam(mat, (X, ya, a), (-X, yb, b), 0.45)
    for z in arch:
        lo, hi = ba_arch(z)
        for y in (lo, hi):
            if y > ba_road(z) + 6.5:
                m.beam(mat, (-X, y, z), (X, y, z), 0.7)
        m.box(mat, -X, X, ba_road(z) - 2.9, ba_road(z) - 1.4, z - 0.35, z + 0.35)
    for e in (-1, 1):
        for a, b in zip(sides, sides[1:]):
            m.beam(mat, (-X, ba_lower(e * a), e * a), (X, ba_lower(e * b), e * b), 0.5)
            m.beam(mat, (X, ba_lower(e * a), e * a), (-X, ba_lower(e * b), e * b), 0.5)
        for z in sides[1:]:
            m.box(mat, -X, X, ba_road(e * z) - 2.6, ba_road(e * z) - 1.4, e * z - 0.35, e * z + 0.35)
            m.beam(mat, (-X, ba_lower(e * z), e * z), (X, ba_lower(e * z), e * z), 0.7)
        ba_pier(m, e * BA_MAIN / 2, BA_SPRING - 0.5, 9.5, 6.5)
        ba_pier(m, e * (BA_L - 2.5), ba_lower(BA_L) - 0.5, 9.0, 2.5)
    for z in (-BA_MAIN / 2, BA_MAIN / 2):                                             # the bearings on the main piers
        for s in (-1, 1):
            m.box("iron", s * X - 1.1, s * X + 1.1, BA_SPRING - 0.6, BA_SPRING + 0.2, z - 1.3, z + 1.3)
    for s in (-1, 1):
        beacon(BA_ID, m, s * X, BA_TOP - 1.0, 0.0)
        z = -BA_L + 15.0 + (20.0 if s > 0 else 0.0)
        while z < BA_L - 5.0:
            lamp(m, BA_ID, "aluminium", s * 5.65, ba_road(z) + 0.2, z, -s, 6.0)
            z += 40.0


def ba_decks(line):
    """The road and the two footways along the (y, z) points of the road."""
    road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [2, 2]", f"lane_width_m = {num(BA_LANE)}"],
            [(0.0, y, z) for y, z in line])
    paths = [(name, ['network = "path"', 'preset = "core.footpath"'], [(x, y + 0.2, z) for y, z in line])
             for name, x in (("path-north", -BA_PATH_X), ("path-south", BA_PATH_X))]
    return [road] + paths


def ba_tables():
    solids = [(0.0, e * BA_MAIN / 2, 14.5, 9.5, BA_SPRING) for e in (-1, 1)]
    solids += [(0.0, e * (BA_L - 2.75), 14.0, 2.75, ba_lower(BA_L)) for e in (-1, 1)]
    zs = steps(-BA_L, BA_L, 20.0)
    deck = [(z, ba_lower(z) - 0.6 if abs(z) > BA_ARCH / 2 else ba_road(z) - 2.9) for z in zs]
    line = steps(-BA_L, BA_L, 40.0)
    return bridge_tables(BA_ID, solids, deck, 9.4, 46.0, ba_decks([(ba_road(z), z) for z in line]))


bridge(
    BA_ID, "Bridge of the Americas",
    "The steel bridge over the Pacific entrance of the Panama Canal at Balboa, opened in 1962 and for decades the only fixed "
    "road between the two continents: a main span of 344 m with a tied arch in its middle, 106 m high, on "
    "cantilever arms reaching out from the piers. It carries four lanes, with a footway on each side.",
    "Bridge of the Americas", "way/745707421", en_from(BA_AT, BA_HEADING, BA_AXIS_X, BA_MID_S), BA_HEADING, ba_real, ba_tables,
    dict(road_speed_kmh=60, datum="sea"), jobs=10)


# The approaches on either bank, to the abutments (the ends of OSM way 745707421): deck trusses, and a short span of plate
# girders at the abutment. side: -1 the west bank, 1 the Balboa side. A truss's depth is from the road to its lower chord.
BA_GIRDER = 23.0                                 # the two end spans (T.Y. Lin)
BA_SIDES = {
    -1: dict(run=(711.6 + BA_MID_S) * GAME_SCALE - BA_L, end=36.2, ground=((0.0, 6.0), (150.0, 7.0), (300.0, 15.0), (440.0, 32.0)),
             spans=((0.265, 11.0), (0.255, 11.0), (0.25, 10.4), (0.23, 8.6))),
    1: dict(run=(964.2 - BA_MID_S) * GAME_SCALE - BA_L, end=27.0, ground=((0.0, 3.0), (150.0, 21.0), (300.0, 19.0), (500.0, 9.0), (590.0, 12.0), (662.0, 20.0)),
            spans=((0.205, 11.0), (0.205, 11.0), (0.2, 11.0), (0.2, 10.0), (0.19, 6.8))),
}


def ba_side_road(side, u):
    """The road's level u metres beyond the bridge's end: on at its grade, easing to the abutment's level."""
    run, y0 = BA_SIDES[side]["run"], ba_road(BA_L)
    g0 = 2 * BA_FALL / BA_L
    k = (y0 - g0 * run - BA_SIDES[side]["end"]) / run ** 2
    return y0 - g0 * u - k * u * u


def ba_piers(side):
    """The approach's spans, from the bridge's end: (start, end, depth) of its trusses, then the end girder's."""
    run = BA_SIDES[side]["run"]
    out, u = [], 0.0
    for share, depth in BA_SIDES[side]["spans"]:
        v = u + share * (run - BA_GIRDER)
        out.append((u, v, depth))
        u = v
    return out + [(u, run, 1.9)]


def ba_side_foot(side, u):
    return lerp_table(BA_SIDES[side]["ground"], u)


def ba_side_real(side):
    def real(m, zm):
        mat, X = "steel", BA_RIB_X
        spans = ba_piers(side)
        road = lambda z: ba_side_road(side, abs(z) - BA_L)
        at = lambda u: side * (BA_L + u) - zm                     # the model's z at u beyond the bridge's end
        us = []
        for a, b, _ in spans:
            us += steps(a, b, 13.0)[:-1]
        us.append(spans[-1][1])
        zs = sorted(side * (BA_L + u) for u in us)
        ba_deck(m, zs, road, zm)
        lo, hi = zs[0] - zm, zs[-1] - zm
        road_marks(m, lambda v: road(v + zm), -2 * BA_LANE, 4, BA_LANE, lo, hi, centre=True)
        for a, b, depth in spans[:-1]:
            ps = steps(a, b, 11.5)
            n = len(ps) - 1
            top = lambda u: ba_side_road(side, u) - 1.2
            # The lower chord: at the depth, drawn up to the bearings of the shallower neighbour.
            low = lambda u: ba_side_road(side, u) - depth + 0.6
            for s in (-1, 1):
                x = s * X
                for k in range(n):
                    p, q = ps[k], ps[k + 1]
                    m.beam(mat, (x, top(p), at(p)), (x, top(q), at(q)), 1.1)
                    m.beam(mat, (x, low(p), at(p)), (x, low(q), at(q)), 1.1)
                    if (k % 2 == 0) == (k < n / 2):
                        m.beam(mat, (x, top(p), at(p)), (x, low(q), at(q)), 0.7)
                    else:
                        m.beam(mat, (x, low(p), at(p)), (x, top(q), at(q)), 0.7)
                for p in ps:
                    m.beam(mat, (x, low(p), at(p)), (x, top(p), at(p)), 0.65)
            for k in range(n):
                p, q = ps[k], ps[k + 1]
                m.beam(mat, (-X, low(p), at(p)), (X, low(q), at(q)), 0.45)
                m.beam(mat, (X, low(p), at(p)), (-X, low(q), at(q)), 0.45)
            for p in ps[1:] if a == 0.0 else ps:
                y = ba_side_road(side, p)
                m.box(mat, -X, X, y - 2.6, y - 1.4, at(p) - 0.35, at(p) + 0.35)
                m.beam(mat, (-X, low(p), at(p)), (X, low(p), at(p)), 0.6)
            for p in (ps[0], ps[-1]):                                      # crossed frames over the piers
                m.beam(mat, (-X, low(p), at(p)), (X, top(p) - 1.0, at(p)), 0.5)
                m.beam(mat, (X, low(p), at(p)), (-X, top(p) - 1.0, at(p)), 0.5)
        # The end span: four plate girders.
        a, b, depth = spans[-1]
        za, zb = sorted((at(a), at(b)))
        for x in (-7.2, -2.4, 2.4, 7.2):
            deckbox(m, mat, x - 0.25, x + 0.25, za, road(za + zm) - depth, road(za + zm) - 0.5, zb, road(zb + zm) - depth, road(zb + zm) - 0.5)
        # The concrete piers: two shafts under a cap, stepped where a shallower span meets a deeper one.
        for (_, u, d0), (_, _, d1) in zip(spans, spans[1:]):
            z, y = at(u), ba_side_road(side, u)
            foot, top = ba_side_foot(side, u), y - d0
            m.box("concrete", -13.0, 13.0, foot - 9.0, foot + 0.6, z - 4.0, z + 4.0)
            for s in (-1, 1):
                m.taper("concrete_light", 4.8, 4.0, foot + 0.6, top - 2.0, z - 2.2, z + 2.2, z - 1.7, z + 1.7, cx=s * 9.0, cx1=s * X)
            m.box("concrete", -X - 2.4, X + 2.4, top - 2.0, top, z - 2.1, z + 2.1)
            if d0 - d1 > 0.3:
                z0, z1 = sorted((z + side * 0.3, z + side * 2.0))
                if d1 < 3.0:
                    m.box("concrete_light", -X - 0.6, X + 0.6, top, y - d1, z0, z1)
                else:
                    for s in (-1, 1):
                        m.box("concrete_light", s * X - 1.0, s * X + 1.0, top, y - d1, z0, z1)
        # The abutment.
        run = spans[-1][1]
        z, y, foot = at(run), ba_side_road(side, run), ba_side_foot(side, run)
        z0, z1 = sorted((z, z - side * 2.0))
        m.box("concrete", -8.6, 8.6, foot - 8.0, y - depth, z0, z1)
        z0, z1 = sorted((z, z - side * 0.6))
        m.box("concrete", -8.0, 8.0, y - depth, y - 0.5, z0, z1)
        z0, z1 = sorted((z, z - side * 5.0))
        for s in (-1, 1):
            m.box("concrete_light", s * 8.35 - 0.35, s * 8.35 + 0.35, foot - 8.0, y + 1.1, z0, z1)
        for s in (-1, 1):
            u = 15.0 + (20.0 if s > 0 else 0.0)
            while u < run - 5.0:
                lamp(m, BA_SIDE_ID[side], "aluminium", s * 5.65, ba_side_road(side, u) + 0.2, at(u), -s, 6.0)
                u += 40.0
    return real


def ba_side_tables(side):
    def tables(zm):
        spans = ba_piers(side)
        solids = []
        for (_, u, d0), _ in zip(spans, spans[1:]):
            top = ba_side_road(side, u) - d0
            solids += [(s * 9.0, side * (BA_L + u) - zm, 2.4, 2.4, top) for s in (-1, 1)]
        run = spans[-1][1]
        solids.append((0.0, side * (BA_L + run - 1.0) - zm, 8.7, 1.0, ba_side_road(side, run) - 1.9))
        under = []
        for a, b, depth in spans:
            under += [(u, ba_side_road(side, u) - depth) for u in (a + 0.3, b - 0.3)]
        under = sorted((side * (BA_L + u) - zm, y) for u, y in under)
        line = sorted((side * (BA_L + u) - zm, ba_side_road(side, u)) for u in steps(0.0, run, 60.0))
        return bridge_tables(BA_SIDE_ID[side], solids, under, 9.4, 18.0, ba_decks([(y, z) for z, y in line]))
    return tables


BA_SIDE_ID = {-1: BA_ID + "-west", 1: BA_ID + "-east"}
for _side, _name, _what in (
        (-1, "west approach", "The approach to the Bridge of the Americas from the west bank of the canal: four spans of steel deck trusses on "
                              "concrete piers and a short one of girders, over the road along the bank."),
        (1, "east approach", "The approach to the Bridge of the Americas from Panama City: five spans of steel deck trusses on concrete piers "
                             "and a short one of girders, over the hill and the streets of Balboa.")):
    carry_on(
        BA_SIDE_ID[_side], "Bridge of the Americas, " + _name,
        _what + " Its four lanes and two footways are the bridge's own; it joins the bridge end to end.",
        BA_ID, "way/863696429" if _side < 0 else "way/147612377",
        *sorted((_side * BA_L, _side * (BA_L + BA_SIDES[_side]["run"]))), ba_side_real(_side), ba_side_tables(_side),
        dict(road_speed_kmh=60, datum="sea"))
PACK["sites"][BA_ID] = {
    "name": "Bridge of the Americas", "real_name": "Bridge of the Americas", "main": BA_ID,
    "description": "The bridge over the Pacific entrance of the Panama Canal as one landmark: its great arch and the approaches on both banks.",
    "pieces": [BA_SIDE_ID[-1], BA_ID, BA_SIDE_ID[1]], "ground": None}


# =============================================================================
# Quebec Bridge (1917)
# =============================================================================

QB_ID = "quebec-bridge"
QB_AT = (46.74556, -71.28806)                    # Wikidata's point, the origin of the OSM figures below
QB_HEADING = 337.66                              # from Levis, on the south shore, to Quebec City (OSM way 25734029)
QB_AXIS_X = 11.1                                 # the middle of the outline (OSM way 487189031)
QB_S0, QB_S1 = -478.5, 508.8                     # its ends (OSM), 987.3 m apart; Wikidata 987 m
QB_L = (QB_S1 - QB_S0) / 2
QB_MID_S = (QB_S0 + QB_S1) / 2
QB_C = 53.5 - QB_MID_S                           # the middle of the main span: half way over the water (OSM)
QB_MAIN = 549.0                                  # Wikidata
QB_SUSP = 195.0                                  # the suspended span between arms of 177 m (Wikipedia)
QB_ANCHOR = 157.0                                # the anchor arms (estimate)
QB_TOP = 104.0                                   # Wikidata
QB_CLEAR = 46.0                                  # under the suspended span (Wikipedia)
QB_ROAD = 49.6                                   # the road and the rails (estimate: the floor over the clearance)
QB_TRUSS_X = 13.4                                # the trusses' planes: 30.5 m wide in all (Wikidata), less the chords
QB_RAIL_X = -6.1                                 # the track (OSM way 25734029)
QB_ROAD_X = 2.65                                 # the road's middle (OSM way 25734031)
QB_LANE = 3.05                                   # three lanes on 9.17 m (OSM width)
QB_RAIL2_X = 11.0                                # the second track until 1949 (estimate: beside the footway of today)
QB_LANE_1929 = 2.5                               # the first road's lanes: 4.27 m in all, drawn at the game's least width
QB_WALK_X = 8.3                                  # the footway, 1.3 m wide (OSM way 39456261)
QB_SHOE = 9.0                                    # the main piers' tops (estimate)
QB_PIERS = (QB_C - QB_MAIN / 2, QB_C + QB_MAIN / 2)
QB_ENDS = (QB_PIERS[0] - QB_ANCHOR, QB_PIERS[1] + QB_ANCHOR)


def qb_lower(z):
    """The lower chord: from the shoe on the main pier up to the floor over the arms, level under the suspended span."""
    d = abs(z - QB_C)
    level = QB_CLEAR + 1.0
    if d <= QB_SUSP / 2:
        return level
    if d <= QB_MAIN / 2:
        u = (QB_MAIN / 2 - d) / (QB_MAIN / 2 - QB_SUSP / 2)
    else:
        u = (d - QB_MAIN / 2) / QB_ANCHOR
    return QB_SHOE + 1.6 + (level - QB_SHOE - 1.6) * (1 - (1 - u) ** 1.7)


def qb_upper(z):
    """The upper chord: the peaks over the main piers, falling to the ends; the suspended span's bowed top."""
    d = abs(z - QB_C)
    end = 69.0
    peak = QB_TOP - 1.0
    if d <= QB_SUSP / 2:
        return end + 11.0 * (1 - (2 * d / QB_SUSP) ** 2)
    if d <= QB_MAIN / 2:
        u = (QB_MAIN / 2 - d) / (QB_MAIN / 2 - QB_SUSP / 2)
        return peak + (end - peak) * u ** 0.85
    u = (d - QB_MAIN / 2) / QB_ANCHOR
    return peak + (end - peak) * u ** 0.9


def qb_panels():
    """The panel points of the trusses, from anchor pier to anchor pier, and which of them are over the main piers."""
    p0, p1 = QB_PIERS
    s0, s1 = QB_C - QB_SUSP / 2, QB_C + QB_SUSP / 2
    out = []
    for a, b, n in ((QB_ENDS[0], p0, 10), (p0, s0, 11), (s0, s1, 12), (s1, p1, 11), (p1, QB_ENDS[1], 10)):
        out += [a + (b - a) * k / n for k in range(n)]
    return out + [QB_ENDS[1]]


def qb_truss(m, x):
    mat = "paint_grey"
    zs = qb_panels()
    near = lambda z: min(abs(z - p) for p in QB_PIERS)
    for a, b in zip(zs, zs[1:]):
        big = 2.2 if near((a + b) / 2) < 120.0 else 1.6
        la, lb, ua, ub = qb_lower(a), qb_lower(b), qb_upper(a), qb_upper(b)
        m.beam(mat, (x, la, a), (x, lb, b), big)
        m.beam(mat, (x, ua, a), (x, ub, b), 1.5)
        # K bracing in the deep panels of the arms: from the middle of the post away from the pier to both chords' ends
        # at the one nearer to it; a single diagonal in the shallow ones and in the suspended span.
        inner, outer = (a, b) if near(a) < near(b) else (b, a)
        li, ui, lo, uo = qb_lower(inner), qb_upper(inner), qb_lower(outer), qb_upper(outer)
        if ui - li > 34.0:
            ym = (lo + uo) / 2
            m.beam(mat, (x, li, inner), (x, ym, outer), 1.0)
            m.beam(mat, (x, ui, inner), (x, ym, outer), 0.9)
        else:
            m.beam(mat, (x, ui, inner), (x, lo, outer), 0.9)
    for z in zs:
        t = 2.8 if near(z) < 1.0 else 1.0
        m.beam(mat, (x, qb_lower(z), z), (x, qb_upper(z), z), t)
        if qb_lower(z) > QB_ROAD - 1.0:
            m.beam(mat, (x, QB_ROAD - 1.0, z), (x, qb_lower(z), z), 0.8)


def qb_track(m, x, half):
    """A track from end to end, on ballast `half` metres to each side."""
    y = QB_ROAD
    m.box("gravel", x - half, x + half, y - 0.5, y - 0.2, -QB_L, QB_L)
    for r in (-0.7525, 0.7525):
        m.box("steel", x + r - 0.04, x + r + 0.04, y - 0.18, y, -QB_L, QB_L)
    sleepers_z(m, x, y - 0.17, -QB_L, QB_L)


def qb_first_floor(m, stage):
    """The floor of the bridge's first decades: two tracks, each on a slab of its own with the river seen between them (1917),
    and from 1929 a narrow road and a footway between the tracks."""
    mat, y = "paint_grey", QB_ROAD
    for x, half in ((QB_RAIL_X, 2.1), (QB_RAIL2_X, 1.6)):
        m.box("concrete_dark", x - half, x + half, y - 1.2, y - 0.5, -QB_L, QB_L)
        qb_track(m, x, half)
    edge = QB_RAIL2_X - 1.6
    if stage == 1917:                                                                 # planks for the railwaymen beside each track
        for x in (QB_RAIL_X + 2.6, edge - 0.5):
            m.box("timber", x - 0.5, x + 0.5, y - 0.6, y - 0.45, -QB_L, QB_L)
        return
    r0, r1 = QB_ROAD_X - QB_LANE_1929, QB_ROAD_X + QB_LANE_1929
    m.box("concrete_dark", r0 - 0.5, edge, y - 1.2, y - 0.5, -QB_L, QB_L)
    m.box("asphalt", r0, r1, y - 0.5, y, -QB_L, QB_L)
    m.box("steel", QB_WALK_X - 0.75, QB_WALK_X + 0.75, y - 0.5, y + 0.2, -QB_L, QB_L)
    for x in (r0 - 0.2, r1 + 0.1):
        m.box("timber", x - 0.1, x + 0.2, y - 0.5, y + 0.5, -QB_L, QB_L)
    for x in (r0 - 0.35, QB_WALK_X + 0.8):                                            # railings against the trains
        for h in (0.7, 1.3):
            m.box(mat, x - 0.05, x + 0.05, y + h - 0.05, y + h + 0.05, -QB_L, QB_L)
        for z in steps(-QB_L, QB_L, 6.0):
            m.box(mat, x - 0.05, x + 0.05, y - 0.5, y + 1.3, max(z - 0.05, -QB_L), min(z + 0.05, QB_L))
    road_marks(m, lambda z: y, r0, 2, QB_LANE_1929, -QB_L, QB_L)


def qb_floor(m):
    """The floor of today."""
    mat, y, X = "paint_grey", QB_ROAD, QB_TRUSS_X
    # The floor from end to end: the road, the footway outside it, the track on its ballast.
    r0, r1 = QB_ROAD_X - 1.5 * QB_LANE, QB_ROAD_X + 1.5 * QB_LANE
    m.box("concrete_dark", -X + 2.2, X - 2.2, y - 1.2, y - 0.5, -QB_L, QB_L)
    m.box("asphalt", r0, r1, y - 0.5, y, -QB_L, QB_L)
    m.box("gravel", QB_RAIL_X - 2.1, QB_RAIL_X + 2.1, y - 0.5, y - 0.2, -QB_L, QB_L)
    m.box("steel", QB_WALK_X - 0.75, QB_WALK_X + 0.75, y - 0.5, y + 0.2, -QB_L, QB_L)
    for x in (r0 - 0.2, r1 + 0.1):
        m.box("concrete_light", x - 0.1, x + 0.2, y - 0.5, y + 0.8, -QB_L, QB_L)
    for h in (0.7, 1.3):
        x = QB_WALK_X + 0.8
        m.box(mat, x - 0.05, x + 0.05, y + h - 0.05, y + h + 0.05, -QB_L, QB_L)
    for z in steps(-QB_L, QB_L, 6.0):
        x = QB_WALK_X + 0.8
        m.box(mat, x - 0.05, x + 0.05, y - 0.5, y + 1.3, max(z - 0.05, -QB_L), min(z + 0.05, QB_L))
    for r in (-0.7525, 0.7525):
        m.box("steel", QB_RAIL_X + r - 0.04, QB_RAIL_X + r + 0.04, y - 0.18, y, -QB_L, QB_L)
    sleepers_z(m, QB_RAIL_X, y - 0.17, -QB_L, QB_L)
    road_marks(m, lambda z: y, r0, 3, QB_LANE, -QB_L, QB_L)


def qb_real(m, pid=None, stage=0):
    """stage: 1917 or 1929 for the floor of those years, 0 for today's."""
    mat, y, X = "paint_grey", QB_ROAD, QB_TRUSS_X
    r1 = QB_ROAD_X + 1.5 * QB_LANE
    if stage:
        qb_first_floor(m, stage)
    else:
        qb_floor(m)
    for x in (-9.5, -2.8, 3.0, 9.5):
        m.box(mat, x - 0.25, x + 0.25, y - 2.4, y - 1.2, -QB_L, QB_L)
    # The two trusses and what ties them: floor beams, crossed bracing along the chords, portals over the road.
    for s in (-1, 1):
        qb_truss(m, s * X)
    zs = qb_panels()
    for z in zs:
        m.box(mat, -X, X, y - 3.0, y - 1.2, z - 0.45, z + 0.45)
        lo, hi = qb_lower(z), qb_upper(z)
        m.beam(mat, (-X, hi, z), (X, hi, z), 0.9)
        if hi - y > 24.0:                                                             # the sway frames in the high panels
            m.beam(mat, (-X, y + 11.0, z), (X, y + 11.0, z), 0.8)
            m.beam(mat, (-X, y + 11.0, z), (X, hi, z), 0.6)
            m.beam(mat, (X, y + 11.0, z), (-X, hi, z), 0.6)
        if lo < y - 9.0:
            m.beam(mat, (-X, lo, z), (X, lo, z), 1.0)
            m.beam(mat, (-X, lo, z), (X, y - 2.5, z), 0.6)
            m.beam(mat, (X, lo, z), (-X, y - 2.5, z), 0.6)
    for a, b in zip(zs, zs[1:]):
        for f in (qb_lower, qb_upper):
            m.beam(mat, (-X, f(a), a), (X, f(b), b), 0.5)
            m.beam(mat, (X, f(a), a), (-X, f(b), b), 0.5)
    # The main piers in the river, of granite, their ends pointed against the ice; the shoes on them.
    for p in QB_PIERS:
        m.taper("stone_masonry", 44.0, 38.0, -10.0, QB_SHOE - 1.5, p - 11.0, p + 11.0, p - 8.0, p + 8.0)
        for s in (-1, 1):
            m.solid("stone_masonry", [(s * 22.0, -10.0, p - 11.0), (s * 22.0, -10.0, p + 11.0), (s * 30.0, -10.0, p),
                                      (s * 19.0, QB_SHOE - 1.5, p - 8.0), (s * 19.0, QB_SHOE - 1.5, p + 8.0), (s * 24.0, QB_SHOE - 1.5, p)],
                    [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
            m.taper(mat, 5.0, 3.0, QB_SHOE - 0.1, QB_SHOE + 2.4, p - 4.5, p + 4.5, p - 1.8, p + 1.8, cx=s * X)
        m.box("concrete_light", -20.0, 20.0, QB_SHOE - 1.5, QB_SHOE, p - 8.6, p + 8.6)
        for s in (-1, 1) if not stage else ():
            beacon(QB_ID, m, s * X, QB_TOP - 1.0, p)
    # The anchor piers: tall towers of stone with an opening, and the plate girders of the approach spans to the abutments.
    for e, z in ((-1, QB_ENDS[0]), (1, QB_ENDS[1])):
        top = qb_lower(z) - 0.8
        for s in (-1, 1):
            m.taper("stone_masonry", 8.4, 7.0, 0.0, top - 3.0, z - 5.0, z + 5.0, z - 3.6, z + 3.6, cx=s * X)
        m.box("stone_masonry", -X, X, top - 12.0, top - 3.0, z - 3.2, z + 3.2)
        m.box("concrete_light", -X - 4.2, X + 4.2, top - 3.0, top, z - 4.2, z + 4.2)
        za, zb = sorted((z + e * 0.8, e * QB_L))
        for x in (-9.5, -2.8, 3.0, 9.5):
            m.box(mat, x - 0.4, x + 0.4, y - 4.2, y - 2.4, za, zb)
        length = zb - za
        if length > 60.0:                                                             # one bent in the middle of the longer one
            zm = (za + zb) / 2
            for s in (-1, 1):
                m.taper("stone_masonry", 5.0, 4.0, 0.0, y - 6.0, zm - 2.6, zm + 2.6, zm - 1.8, zm + 1.8, cx=s * 8.0)
            m.box("concrete_light", -11.0, 11.0, y - 6.0, y - 4.2, zm - 2.2, zm + 2.2)
        zo = e * QB_L
        m.box("stone_masonry", -11.5, 11.5, 0.0, y - 4.2, min(zo, zo - e * 6.0), max(zo, zo - e * 6.0))
        m.box("concrete_light", -11.8, 11.8, y - 4.2, y - 1.2, min(zo, zo - e * 1.5), max(zo, zo - e * 1.5))
    if stage == 1917:
        return
    if stage:
        r1 = QB_ROAD_X + QB_LANE_1929
    z = -QB_L + 20.0
    while z < QB_L - 10.0:
        lamp(m, pid or QB_ID, mat, r1 + 0.15, y + (0.5 if stage else 0.8), z, -1, 7.0)
        z += 40.0


def qb_tables(pid=None, stage=0):
    solids = [(0.0, p, 24.0, 9.5, QB_SHOE) for p in QB_PIERS]
    solids += [(s * QB_TRUSS_X, p, 2.0, 2.0, QB_TOP) for p in QB_PIERS for s in (-1, 1)]
    solids += [(s * QB_TRUSS_X, z, 4.2, 5.0, qb_lower(z) - 0.8) for z in QB_ENDS for s in (-1, 1)]
    zm = (-QB_L + QB_ENDS[0]) / 2
    solids += [(s * 8.0, zm, 2.5, 2.6, QB_ROAD - 4.2) for s in (-1, 1)]
    solids += [(0.0, e * (QB_L - 3.0), 11.5, 3.0, QB_ROAD - 4.2) for e in (-1, 1)]
    zs = [-QB_L] + [z for z in qb_panels()] + [QB_L]
    deck = [(z, min(QB_CLEAR, qb_lower(z) - 1.1) if QB_ENDS[0] <= z <= QB_ENDS[1] else QB_ROAD - 4.2) for z in zs]
    line = [-QB_L, 0.0, QB_L]
    # Three lanes, the middle one reversible (OSM lanes:both_ways=1 and its note): drawn southbound, northbound into
    # Quebec City in the morning. The hours are estimates.
    road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [1, 2]", f"lane_width_m = {num(QB_LANE)}",
                     'reversible = ["backward 1 06:00-10:00"]', 'reversible_by = "signals"'],
            [(QB_ROAD_X, QB_ROAD, z) for z in line])
    rail = ("railway", ['network = "rail"', 'rail = "heavy"', "tracks = 1", 'electrification = "none"', "gauge_mm = 1435"],
            [(QB_RAIL_X, QB_ROAD, z) for z in line])
    walk = ("path-walk", ['network = "path"', 'preset = "core.footpath"'], [(QB_WALK_X, QB_ROAD + 0.2, z) for z in line])
    if stage:
        road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [1, 1]", f"lane_width_m = {num(QB_LANE_1929)}"], road[2])
        rail2 = ("railway-2", rail[1], [(QB_RAIL2_X, QB_ROAD, z) for z in line])
        decks = [rail, rail2] if stage == 1917 else [road, rail, rail2, walk]
    else:
        decks = [road, rail, walk]
    return bridge_tables(pid or QB_ID, solids, deck, 14.5, QB_TOP - QB_CLEAR + 1.0, decks)


bridge(
    QB_ID, "Quebec Bridge",
    "The riveted steel bridge over the Saint Lawrence between Quebec City and Levis, opened in 1917 after two collapses while it "
    "was built: 987 m long, its main span of 549 m still the longest cantilever span in the world, with a suspended "
    "span between two arms and steel peaks 104 m high over the piers. It carries a railway track, a road of three lanes, the "
    "middle one reversible, and a footway.",
    "Quebec Bridge", "way/487189031", en_from(QB_AT, QB_HEADING, QB_AXIS_X, QB_MID_S), QB_HEADING, qb_real, qb_tables,
    dict(road_speed_kmh=70, rail_speed_kmh=97, datum="sea"), jobs=20)
QB_1917, QB_1929 = "quebec-bridge-1917", "quebec-bridge-1929"
bridge(
    QB_1917, "Quebec Bridge (1917)",
    "The riveted steel bridge over the Saint Lawrence between Quebec City and Levis as it opened for the railway in December 1917, "
    "after two collapses while it was built: two tracks between its trusses and no road, the river seen through the floor. "
    "987 m long, with the longest cantilever span in the world, 549 m.",
    "Quebec Bridge (1917)", "way/487189031", en_from(QB_AT, QB_HEADING, QB_AXIS_X, QB_MID_S), QB_HEADING,
    lambda m: qb_real(m, QB_1917, 1917), lambda: qb_tables(QB_1917, 1917), dict(rail_speed_kmh=80, datum="sea"), jobs=20)
bridge(
    QB_1929, "Quebec Bridge (1929)",
    "The railway bridge over the Saint Lawrence between Quebec City and Levis with its first road: from September 1929 the cars, "
    "till then on the ferry, crossed it slowly on a narrow roadway of two lanes between the two tracks, for a toll. 987 m long, "
    "with the longest cantilever span in the world, 549 m.",
    "Quebec Bridge (1929)", "way/487189031", en_from(QB_AT, QB_HEADING, QB_AXIS_X, QB_MID_S), QB_HEADING,
    lambda m: qb_real(m, QB_1929, 1929), lambda: qb_tables(QB_1929, 1929),
    dict(road_speed_kmh=25, rail_speed_kmh=80, datum="sea"), jobs=20)
PACK["stages"][QB_ID] = {
    "upgrade": 15,                                                                    # estimate
    "earlier": [{"id": QB_1917, "pieces": [QB_1917], "since": "1917-12", "price": 250},     # "22 million Canadian dollars, 1919"
                {"id": QB_1929, "pieces": [QB_1929], "since": "1929-09", "price": 255, "upgrade": 5}]}      # estimates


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
    st = a["structure"]
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        lines += [f"datum = {quote(st['datum'])}", ""]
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
