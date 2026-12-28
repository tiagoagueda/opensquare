#!/usr/bin/env python3
"""Generates the base game's landmarks of Central Asia.

    python3 Tools/assets/landmarks_central_asia.py [--list]

core.landmarks-central-asia: unique landmarks that stand for real structures in Central Asia, so far in Uzbekistan,
Kazakhstan, Kyrgyzstan and Afghanistan, each placeable once per map ([landmark] unique) and carrying its real-world position
([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location
and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 307 to 310, 314, 315 and 318, issues #918 and
#1586). One pack for
the region, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the
figures below, never traced from drawings or photographs.

Figures and where they come from (OpenStreetMap objects read with the OSM API and Wikidata read with its SPARQL endpoint,
on 8 December 2026, for the last three on 23 December 2026; geometry from OSM, heights from Wikidata where it has one, else OSM's, as said for each; "estimated"
is chosen here for the model and is in neither source; "stylised" is the model's simplification):

- Kalyan Minaret, Bukhara (1127, Wikidata Q4294007). Wikidata gives no height: OSM's, 46.5 m (node 3628025870, and its
  seven building parts, ways 544425746 to 544425752). The parts are round, one above the other: 9 m across to 19.5 m,
  7 m to 32.5 m, a band 5.5 m across to 33.5 m, 6 m to 38.8 m, the lantern 7.4 m across to 41.5 m, then 2.1 m to
  43.1 m and 0.8 m to 46.5 m. The model keeps those heights and widths; stylised: the two lower parts drawn tapering
  (to 7.6 and 6.8 m at their tops) rather than as steps, the bands of patterned brick and the blue band under the
  lantern as rings, the lantern's arches as a dark band, the cap from the lantern to the 2.1 m part as a cone. The
  colours are stylised (OSM: building:material bricks). Round, so heading 0; the origin is its axis, at the node. Seen
  from outside, free (OSM opening_hours sunrise to sunset); its capacity is an estimate.
- Po-i-Kalyan, Bukhara: the minaret with the mosque and the madrasa at its foot, one landmark in three pieces, the minaret
  the main one (#1682; OSM read on 25 December 2026). The Kalyan Mosque was finished in 1515, 130 by 81 m, its galleries
  under 288 small domes round a courtyard with four iwans; the Mir-i-Arab Madrasa, 73 by 55 m with a courtyard of 37 by
  33 m, two storeys, two blue domes, dates from 1535, the year the ensemble took today's shape
  (en.wikipedia.org/wiki/Po-i-Kalyan). OSM: the mosque's outline and courtyard (relation 5335620), the great iwan 26 m (way
  804744007), the other three 20 m (ways 804744008, 804744009, 804744011), the side portals 12 m (ways 804744003 to
  804744006), the blocks under the dome 13 and 20 m (ways 804743992, 804743991), the dome 12.4 m across to 38 m (way
  380265324; Wikipedia says 30 m, which would leave it hidden by OSM's iwan), the pavilion in the courtyard (ways 804743993,
  804743994); the madrasa's outline and courtyard with its cut corners, 12 m (relation 2002353), its portal 24 m (way
  804744000), the courtyard's iwans 15 and 18 m (ways 804743996 to 804743999) and the domes 9 m across to 24 m (ways
  804744001, 804744002). OSM's outlines are up to 4 degrees off square: each building is drawn square and symmetrical about
  its own axis (headings 83.4 and 263.4). Estimated: the galleries' height (8 m, where OSM's upper parts begin), the
  front of the mosque (10.5 m, its portal 20 m), the drums, the arches. Stylised: 269 small domes, as many as the grid has
  room for beside the blocks; the lettering as a pattern of tiles. The bridge from the mosque's roof to the minaret
  and the trees are not drawn. The stay (an hour) and the
  points are the whole's. The madrasa still teaches and its courtyard is closed to visitors: no attraction.
- Registan, Samarkand (Wikidata Q1373583, inception 1417). Wikidata gives no height: OSM's, 33 m, the Ulugh Beg
  Madrasah's four minarets (the highest parts). OSM relation 17141748 is the square with its gardens; one landmark in
  three pieces (#1682), the madrasas round it, Ulugh Beg's the main one, from their OSM outlines (relations 2437665 Ulugh Beg, 2437666 Sher-Dor, 2437664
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
  The madrasas' sides run 79 degrees east of north (78.6 to 79.2 on the three courtyards' outlines): the headings are 79
  degrees for Ulugh Beg's, 259 for Sher-Dor's and 169 for Tilla Kari's, each looking over the square; the three plans are
  drawn about one point, the middle of the square's relation. Not symmetric: drawn in real axes and mirrored for the
  game. Stylised: each madrasa's walls as four wings round its courtyard (OSM's outlines have more corners), the mosaics as
  bands, stars and patterns of tiles, Sher-Dor's tigers and suns as flat figures. Estimated: the arches' openings, the
  recesses' depths, the drums of Sher-Dor's domes (to 19 m) and Tilla Kari's (19 to 25 m, OSM's stepped parts); the colours
  (OSM gives none). Tilla Kari's corner towers stand 1 m further out than in OSM, clear of its front. The square's paving
  goes with Ulugh Beg's madrasa, its gardens are not drawn. Outdoor attractions, free (no source gives a ticket); the
  capacity, estimated, is shared among the three.
  Dates: the third madrasa was finished in 1660. The blue dome of its mosque is new: the original was lost or never finished
  and the drum stood bare until the restoration that ended in 1975 (Leiden University, iranturan.universiteitleiden.nl, "The
  Registan Square"; ancient-history-sites.com, "Registan": the outer dome completed in the first half of the 1970s, the
  drum repaired from 1950 to 1958). So registan-1660 is the square with registan-tilla-kari-1660, the drum open and worn (its
  rim is an estimate), and today's begins in 1975. The leaning minarets and the damaged portals of 1900 are not drawn. The
  prices are estimates.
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
- Gur-e-Amir, Samarkand (Wikidata Q1256223: 30 m high, inception 1403 and 1404). OSM relation 17849587 is the outline and its
  building parts the plan and the levels: the dome in steps from 14.4 m across at 20 m up to a point at 31 m (ways 1302130831
  to 1302130841), the octagon under it 17 m across, 15 m (way 1302130820), the hall west of it, 15 m (way 1302130821), the body,
  10 m (way 1302130819), the screen of the iwan on the courtyard, 10.7 m wide, 15 m (way 1302130824), two minarets 3.8 m across,
  17 m (ways 1302130822 and 1302130823), the courtyard's walls, 3 m (ways 1302130825 and 1302130827), a block of 4 m (way
  1302130826) and the portal, 9.7 by 5.6 m, 15 m, with its wings of 9 m (ways 1302130828 to 1302130830). OSM's dome ends at 31 m
  and Wikidata gives 30 m: the model's finial ends at 30 m. The courtyard's sides run 163.4 degrees: the heading is 343.4, +Z out
  through the portal; the plan is drawn about the dome's axis (way 1302130841). Not symmetric: drawn in real axes and
  mirrored. The dome's 64 ribs are the published number (ancient-history-sites.com, "Gur-e-Amir"; Indian Antiquary, July 1915).
  Estimated: the drum's width (13.1 m) and the split between drum and dome (19.6 m), the arches' openings, the iwan's depth (4.6 m),
  the windows. Stylised: the dome's swelling line (OSM's steps are a cone's), the lettering of the drum as a pattern of tiles, the
  mosaics as bands and stars, the colours. The older foundations west of the courtyard (way 615777354) are not drawn. Its
  capacity and jobs are estimates.
- Ark of Bukhara (Wikidata Q4069358: 20 m high, no date). OSM way 904471943 (height 20, the same) is the ring of the walls, 254 by 275 m
  in the gate's axes; its outer corners are the model's walls. The gate (way 904476707, 15.3 by 10.4 m) faces 256.1 degrees, the
  heading; its two towers stand at ways 904476709 and 904476711, the ramp at ways 904476712 and 904476713, 10.5 m long. OSM gives
  the gate 25 m and the towers' tops 33 and 36 m, more than the 20 m that Wikidata and OSM give the whole: the model's towers end at 20 m
  and the walls at 17 m (published: walls of 16 to 20 m, en.wikipedia.org/wiki/Ark_of_Bukhara). The buildings on the mound are
  OSM's outlines (ways 398989245, 398989249, 398989250, 904476714 to 904476718) and the Friday mosque (way 398989243). Estimated: the
  ground inside (14.6 m, flat), the walls' lean (2.6 m), the buttresses (one in about 8.5 m, 4.6 m across at the foot), the
  battlements, the gatehouse's levels, the houses' heights (4 to 5 m), the mosque's columns. Stylised: the ramp set on the gate's
  middle (OSM draws it 4 m to the right of it, as one goes in), the walls whole all round (their eastern half is in ruins); the digs
  on the eastern mound are not drawn. Not symmetric: drawn in real axes and mirrored. No hours: OSM has none for it. Its
  capacity and jobs are estimates.
- Burana Tower, near Tokmok (Wikidata Q852032: 25 m, and 45 m, the height it once had; inception 1100, OSM start_date C10-11). OSM: the
  platform, a circle 13.8 m across (way 163524875, its middle the origin), and the shaft, 5.8 m across, 25 m (way 397675829), taken as the
  shaft's width at the top. Published: the platform 1.2 m high with a ledge of 24 cm, the door on the south 5 to 6.45 m up and the
  steel stair on that side, of the restoration of 1970 to 1974 (ancient-history-sites.com, "Burana Tower"): heading 180, +Z
  south, the door's side. Estimated: the octagonal foot (10.6 m across the corners, to 6 m), the shaft's width over it (8.6 m), the
  bands' places, the stair's curve (down to the west). Stylised: the patterned brick as chequered bands, the broken top as an uneven
  rim, the colours. The hours are OSM's for the site (way 163525568, Mo-Fr 08:30-20:00). The mausoleums' footings, the stone figures
  and the museum are not drawn. Its capacity and jobs are estimates.

Not built here: entries 311 to 313, 316 and 317 of the backlog.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. X mirror: the game negates glTF's X
(docs/ASSETS.md); all are drawn in real-world axes (+X a right angle clockwise from +Z) and mirrored.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-central-asia/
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
SCRIPT = "landmarks_central_asia.py"

PACK_ID = "core.landmarks-central-asia"
PACK = dict(
    name="Landmarks of Central Asia",
    description="Unique landmarks of Central Asia (Uzbekistan, Kazakhstan, Kyrgyzstan and Afghanistan so far) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Central Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
    sites={},       # landmarks of several buildings, each a piece at its own place
    stages={},      # landmarks that changed over time
)

# Colours of this pack (the base palette has no buff brick or glazed tiles). Yasawi's brick and its domes' blue are
# OSM's building:colour #bfa78d and roof:colour #508ddc; the others are stylised.
lowpoly.MATERIALS.update({
    "ca_brick": (0.75, 0.65, 0.55, 0.0, 0.9),          # baked brick, OSM #bfa78d
    "ca_brick_dark": (0.58, 0.47, 0.37, 0.0, 0.9),     # bands of patterned brick
    "ca_tile_blue": (0.13, 0.30, 0.62, 0.1, 0.5),      # glazed tiles on the portals
    "ca_tile_turquoise": (0.16, 0.60, 0.66, 0.1, 0.5),  # glazed domes and bands
    "ca_dome_blue": (0.31, 0.55, 0.86, 0.1, 0.5),      # Yasawi's domes, OSM #508ddc
    "ca_tile_orange": (0.88, 0.50, 0.16, 0.1, 0.5),    # the tigers of Sher-Dor
    "ca_tile_white": (0.90, 0.90, 0.86, 0.1, 0.5),     # white glazed tiles
    "ca_gold": (0.88, 0.68, 0.22, 0.6, 0.4),           # finials
    "ca_brick_red": (0.70, 0.47, 0.33, 0.0, 0.9),      # Burana's redder brick
    "ca_brick_red_dark": (0.55, 0.34, 0.23, 0.0, 0.9),  # its patterned bands
    "ca_earth": (0.68, 0.59, 0.46, 0.0, 0.95),         # beaten earth and clay roofs
    "ca_paving": (0.72, 0.68, 0.60, 0.0, 0.95),
    "ca_arch": (0.16, 0.14, 0.13, 0.0, 0.9),           # the shadow of an arch or an arcade
})

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes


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


# ---- the parts these buildings share ---------------------------------------------------------------------------------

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
    'kind = "landmark"', "points = 130", "capacity = 300", "stay = 60", "outdoor = true"])      # the terms of the whole Po-i-Kalyan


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


# ---- shapes for the monuments below -----------------------------------------------------------------------------------

def signed_area(pts):
    n = len(pts)
    return math.fsum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2


def ear_clip(pts):
    """Ear clipping of a simple polygon given counter-clockwise (x, z points): triples of points."""
    order = list(range(len(pts)))

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            ia, ib, ic = order[k - 1], order[k], order[(k + 1) % len(order)]
            a, b, c = pts[ia], pts[ib], pts[ic]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(cross(a, b, pts[i]) > -1e-9 and cross(b, c, pts[i]) > -1e-9 and cross(c, a, pts[i]) > -1e-9
                   for i in order if i not in (ia, ib, ic)):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            raise ValueError("ear clipping found no ear: the outline is not simple")
    tris.append(tuple(pts[i] for i in order))
    return tris


def outline_prism(m, mat, pts, y0, y1, roof=None, foot=None):
    """Any simple outline (x, z corners in order) from y0 to y1: its walls and a flat top. foot: the outline at y0, corner
    by corner, when the walls lean."""
    foot = foot or pts
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    n = len(pts)
    for i in range(n):
        a, b, c, d = foot[i], foot[(i + 1) % n], pts[(i + 1) % n], pts[i]
        dx, dz = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dz)
        cx, cz = (a[0] + b[0] + c[0] + d[0]) / 4 - sign * dz / length, (a[1] + b[1] + c[1] + d[1]) / 4 + sign * dx / length
        # two triangles: a leaning wall's four corners need not lie in one plane
        m.face(mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (c[0], y1, c[1])], (cx, (y0 + y1) / 2, cz))
        m.face(mat, [(a[0], y0, a[1]), (c[0], y1, c[1]), (d[0], y1, d[1])], (cx, (y0 + y1) / 2, cz))
    for tri in ear_clip(pts if sign > 0 else list(reversed(pts))):
        m.face(roof or mat, [(x, y1, z) for x, z in tri],
               (math.fsum(p[0] for p in tri) / 3, y1 - 1.0, math.fsum(p[1] for p in tri) / 3))


def inset(pts, d):
    """A closed outline moved d metres inwards, its corners mitred (at most 1.6 d from where they were)."""
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    out = []
    n = len(pts)
    for i in range(n):
        p, q, r = pts[i - 1], pts[i], pts[(i + 1) % n]
        ns = []
        for a, b in ((p, q), (q, r)):
            length = math.hypot(b[0] - a[0], b[1] - a[1])
            ns.append((-sign * (b[1] - a[1]) / length, sign * (b[0] - a[0]) / length))
        nx, nz = (ns[0][0] + ns[1][0]) / 2, (ns[0][1] + ns[1][1]) / 2
        k = min(1.0 / (nx * nx + nz * nz), 1.6 / math.hypot(nx, nz))
        out.append((q[0] + nx * d * k, q[1] + nz * d * k))
    return out


def turned_box(m, mat, cx, cz, along, across, y0, y1, ux, uz):
    """A box round (cx, cz), `along` metres long on the unit direction (ux, uz) and `across` wide."""
    a, b = along / 2, across / 2
    pts = [(cx + ux * s * a - uz * t * b, cz + uz * s * a + ux * t * b) for s, t in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    poly_prism(m, mat, pts, y0, y1)


def rings(m, mats, cx, cz, plan, profile):
    """A round or ribbed shape through a [(y, r), ...] profile, bottom to top. plan: the share of the radius at each step
    round the circle; mats: a material, or a function (row, step) giving one. Open at its foot; closed where r is 0."""
    n = len(plan)
    for row, ((y0, r0), (y1, r1)) in enumerate(zip(profile, profile[1:])):
        slope = math.hypot(y1 - y0, r1 - r0)
        out, up = (y1 - y0) / slope, (r0 - r1) / slope
        for i in range(n):
            a, b = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            fa, fb = plan[i], plan[(i + 1) % n]
            pts = [(cx + r * f * math.cos(t), y, cz + r * f * math.sin(t)) for y, r, f, t in
                   ((y0, r0, fa, a), (y0, r0, fb, b), (y1, r1, fb, b), (y1, r1, fa, a))]
            if r1 <= 1e-6:
                pts = pts[:3]
            elif r0 <= 1e-6:
                pts = pts[1:]
            c = [math.fsum(p[j] for p in pts) / len(pts) for j in range(3)]
            t = (a + b) / 2
            m.face(mats if isinstance(mats, str) else mats(row, i), pts, (c[0] - out * math.cos(t), c[1] - up, c[2] - out * math.sin(t)))


def pointed(half, spring, crown, n=6):
    """A Timurid arch over an opening 2*half wide: (u, y) points from one springing over the crown to the other."""
    out = []
    for k in range(2 * n + 1):
        u = -1.0 + k / n
        out.append((u * half, spring + (crown - spring) * (0.72 * math.sqrt(max(0.0, 1.0 - u * u)) + 0.28 * (1.0 - abs(u)))))
    return out


def over_arch(m, mat, cx, arch, top, z0, z1):
    """What stands over an arch() up to top, from z0 to z1."""
    for (ua, ya), (ub, yb) in zip(arch, arch[1:]):
        p = [(cx + u, y, z) for z in (z0, z1) for u, y in ((ua, ya), (ub, yb), (ub, top), (ua, top))]
        m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# Gur-e-Amir, Samarkand
# =============================================================================

GUR_ID = "gur-e-amir"
GUR_H = 30.0                   # Wikidata; OSM's parts reach 31 m
GUR_HEADING = 343.4            # +Z out through the courtyard and its portal; the walls' sides run 163.4 degrees (OSM)
GUR_LAT, GUR_LON = 39.6484268, 66.9692295     # the middle of the dome (way 1302130841); the plan is drawn about it
# Metres right (real x) and forward (z) of the dome's axis, from the OSM building parts.
GUR_OCTAGON = [(4.0, 8.2), (-4.5, 8.2), (-8.7, 3.9), (-8.7, -4.9), (-4.5, -9.3), (4.0, -9.3), (8.2, -4.9), (8.2, 3.8)]   # 15 m
GUR_WEST = (-21.3, -8.7, -6.4, 6.0)           # way 1302130821, 15 m
GUR_BODY = (-21.3, 15.0, 17.4)                # way 1302130819, 10 m: its sides and its front
GUR_IWAN = (-7.2, 3.5, 12.6, 18.2)            # way 1302130824, 15 m: OSM's screen, here with its recess behind it
GUR_MINARETS = [(-21.3, 14.4), (15.0, 13.8)]  # ways 1302130822 and 1302130823, 3.8 m across, 17 m
GUR_EAST = (13.9, 23.4, 17.4, 25.1)           # way 1302130826, 4 m
GUR_PORTAL = (-8.0, 1.7, 52.0, 57.6)          # way 1302130828, 15 m
GUR_WINGS = [(-11.0, -8.0), (1.7, 4.8)]       # ways 1302130829 and 1302130830, 9 m
GUR_WALL_X = (-21.3, 15.0)                    # the courtyard's walls (ways 1302130825 and 1302130827, 3 m)
GUR_DOME_R, GUR_DRUM_R = 7.2, 6.55            # the dome 14.4 m across (way 1302130831); the drum a little less (estimate)


def tiled_arch(m, x0, x1, z0, z1, h, half, spring, crown, face_z, deep, back="ca_tile_blue", stars=True, n=6):
    """A pishtaq from x0 to x1, h high, its arch open from face_z back over `deep` metres to a tiled back wall (deep None: open
    right through), and on its face the bands of mosaic round the arch."""
    cx = (x0 + x1) / 2
    zb = z0 if deep is None else face_z - deep
    m.box("ca_brick", x0, cx - half, 0.0, h, zb, z1)
    m.box("ca_brick", cx + half, x1, 0.0, h, zb, z1)
    arch = pointed(half, spring, crown, n)
    over_arch(m, "ca_brick", cx, arch, h, zb, z1)
    if deep is not None:
        m.box("ca_brick", x0, x1, 0.0, h, z0, zb)
        m.box(back, cx - half, cx + half, 1.6, spring + 0.4, zb, zb + 0.08)
        m.box("ca_tile_white", cx - half, cx + half, 1.3, 1.6, zb, zb + 0.12)
        m.box("ca_arch", cx - 1.1, cx + 1.1, 0.0, 3.6, zb, zb + 0.14)
        # the honeycomb vault of the recess: tiers stepping forward under the crown
        for k, (y0, y1, out) in enumerate(((0.35, 0.55, 0.22), (0.55, 0.75, 0.42), (0.75, 0.97, 0.62))):
            ya, yb = spring + (crown - spring) * y0, spring + (crown - spring) * y1
            w = half * (0.93, 0.80, 0.52)[k]
            m.box(("ca_tile_white", "ca_tile_turquoise", "ca_tile_white")[k], cx - w, cx + w, ya, yb, zb, zb + deep * out)
    # the face: a wide band of mosaic up both sides and over the top between two thin lines, and the spandrels
    f = z1
    w = (x1 - x0) / 2 - half
    for s in (-1, 1):
        for a, b, mat, t in ((0.06, 0.16, "ca_tile_turquoise", 0.06), (0.16, 0.66, "ca_tile_blue", 0.09), (0.66, 0.76, "ca_tile_turquoise", 0.06)):
            u0, u1 = sorted((cx + s * (half + w * (1 - a)), cx + s * (half + w * (1 - b))))
            m.box(mat, u0, u1, 1.2, h - 0.4 - w * a, f, f + t)
        steps = int((h - 3.0) // 1.5) if stars else 0
        for k in range(steps):                                  # white stars down the band
            u = cx + s * (half + w * 0.59)
            y = 2.0 + k * 1.5
            d = min(0.42, w * 0.2)
            p = [(u + a, y + b, z) for z in (f + 0.09, f + 0.12) for a, b in ((0, -d), (d, 0), (0, d), (-d, 0))]
            m.solid("ca_tile_white", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    inner = half + w * 0.24
    m.box("ca_tile_blue", cx - half - w * 0.84, cx + half + w * 0.84, h - 0.4 - w * 0.66, h - 0.4 - w * 0.16, f, f + 0.08)
    m.box("ca_tile_turquoise", cx - half - w * 0.94, cx + half + w * 0.94, h - 0.4 - w * 0.16, h - 0.4 - w * 0.06, f, f + 0.06)
    top = h - 0.4 - w * 0.76
    over_arch(m, "ca_tile_blue", cx, pointed(half + 0.35, spring, crown + 0.35, n), top, f, f + 0.05)
    m.box("ca_tile_turquoise", cx - inner, cx + inner, top, top + w * 0.1, f, f + 0.06)
    m.box("ca_brick_dark", x0 - 0.05, x1 + 0.05, h - 0.3, h + 0.1, zb - 0.05, z1 + 0.12)


def gur_window(m, x, z, s, w, y0, y1):
    """A pointed blind arch with a tiled frame on a wall square to X (s its side)."""
    a, b = sorted((x, x + s * 0.08))
    m.box("ca_tile_turquoise", a, b, y0 - 0.3, y1 + 0.9, z - w / 2 - 0.35, z + w / 2 + 0.35)
    a, b = sorted((x, x + s * 0.14))
    p = [(xx, y, z + u) for xx in (a, b) for u, y in ((-w / 2, y0), (w / 2, y0), (w / 2, y1), (0.0, y1 + 0.6), (-w / 2, y1))]
    m.solid("ca_arch", p, [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)])


def gur_real(m):
    # the courtyard's floor and walls
    x0, x1 = GUR_WALL_X
    m.box("ca_paving", x0 + 1.0, x1 - 1.0, 0.0, 0.25, 17.4, 52.0)
    m.box("ca_brick", x0, x0 + 1.0, 0.0, 3.0, 17.4, 53.0)
    m.box("ca_brick", x1 - 1.1, x1, 0.0, 3.0, 25.1, 53.0)
    m.box("ca_brick", x0 + 1.0, GUR_WINGS[0][0], 0.0, 3.0, 52.0, 53.0)
    m.box("ca_brick", GUR_WINGS[1][1], x1 - 1.1, 0.0, 3.0, 52.0, 53.0)
    for x in (x0 + 0.4, x1 - 0.4):                                         # the little towers on its corners
        m.frustum("ca_brick", x, 52.8, 1.1, 1.0, 0.0, 3.6, seg=12)
        m.frustum("ca_tile_turquoise", x, 52.8, 1.05, 0.0, 3.6, 4.5, seg=12)
    ax0, ax1, az0, az1 = GUR_EAST
    m.box("ca_brick", ax0, ax1, 0.0, 4.0, az0, az1)
    # the body, 10 m, round the great iwan on the courtyard, and the west hall and the octagon, 15 m
    bx0, bx1, bz1 = GUR_BODY
    ix0, ix1, iz0, iz1 = GUR_IWAN
    m.box("ca_brick", bx0, ix0, 0.0, 10.0, 6.0, bz1)
    m.box("ca_brick", ix1, bx1, 0.0, 10.0, -6.0, bz1)
    m.box("ca_brick", ix0, ix1, 0.0, 10.0, 6.0, iz0)
    m.box("ca_brick", bx0, -6.6, 0.0, 10.0, -10.4, -6.4)
    wx0, wx1, wz0, wz1 = GUR_WEST
    m.box("ca_brick", wx0, wx1, 0.0, 15.0, wz0, wz1)
    poly_prism(m, "ca_brick", GUR_OCTAGON, 0.0, 15.0)
    poly_prism(m, "ca_brick_dark", GUR_OCTAGON, 14.4, 15.05, grow=0.15)
    m.box("ca_brick_dark", wx0 - 0.1, wx1, 14.5, 15.05, wz0 - 0.1, wz1 + 0.1)
    for x0_, x1_ in ((bx0, ix0), (ix1, bx1)):
        m.box("ca_brick_dark", x0_, x1_, 9.6, 10.05, bz1 - 0.6, bz1 + 0.1)
        cx, w = (x0_ + x1_) / 2, (x1_ - x0_)
        for dx in (-w * 0.22, w * 0.22):                                   # two storeys of niches on the courtyard
            for y0, y1 in ((0.6, 3.2), (5.4, 7.8)):
                m.box("ca_tile_blue", cx + dx - 1.6, cx + dx + 1.6, y0, y1 + 1.2, bz1, bz1 + 0.06)
                over = [(cx + dx + u, y, z) for z in (bz1, bz1 + 0.12) for u, y in
                        ((-1.15, y0), (1.15, y0), (1.15, y1), (0.0, y1 + 0.9), (-1.15, y1))]
                m.solid("ca_arch", over, [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)])
    for z in (-3.6, 3.4):
        gur_window(m, wx0, z, -1, 2.4, 2.0, 6.5)
        gur_window(m, wx0, z, -1, 2.4, 9.2, 12.4)
    for z in (-2.5, 4.0, 9.5):
        gur_window(m, bx1, z, 1, 2.2, 2.0, 6.4)
    # tiled panels on the octagon's back and its diagonals
    for (xa, za), (xb, zb) in zip(GUR_OCTAGON, GUR_OCTAGON[1:] + GUR_OCTAGON[:1]):
        length = math.hypot(xb - xa, zb - za)
        ux, uz = (xb - xa) / length, (zb - za) / length
        cx, cz = (xa + xb) / 2 - uz * 0.03, (za + zb) / 2 + ux * 0.03
        if (cx * -uz + cz * ux) < 0:
            cx, cz = (xa + xb) / 2 + uz * 0.03, (za + zb) / 2 - ux * 0.03
        turned_box(m, "ca_tile_blue", cx, cz, length * 0.62, 0.1, 10.6, 13.8, ux, uz)
        turned_box(m, "ca_tile_turquoise", cx, cz, length * 0.42, 0.16, 11.1, 13.3, ux, uz)
    tiled_arch(m, ix0, ix1, iz0, iz1, 15.0, 3.6, 7.0, 11.4, iz1, 4.6)
    # the drum: a tiled foot, a tall band of white letters on blue, a cornice of stalactites
    seg = 64
    flat = [1.0] * seg

    def letters(row, i):
        """Square Kufic as a pattern of white and dark blue tiles, eight columns to a word."""
        return "ca_tile_white" if ("11010111", "01110100", "11011101", "01000111", "11110101")[row][i % 8] == "1" else "ca_tile_blue"

    r = GUR_DRUM_R
    rings(m, "ca_brick", 0.0, 0.0, flat, [(15.0, r + 0.25), (15.5, r + 0.25), (15.5, r)])
    rings(m, lambda row, i: "ca_tile_turquoise" if (row + i // 2) % 2 else "ca_brick", 0.0, 0.0, flat, [(15.5, r), (15.8, r), (16.1, r)])
    rings(m, letters, 0.0, 0.0, flat, [(16.1 + 0.52 * k, r) for k in range(6)])
    rings(m, "ca_tile_turquoise", 0.0, 0.0, flat, [(18.7, r), (18.7, r + 0.06), (19.0, r + 0.06)])
    # the dome: 64 ribs, swelling over the drum, then drawn in to its point (to OSM's profile), 20 m to 29 m
    ribs = [1.0 if i % 2 else 0.925 for i in range(128)]
    rings(m, "ca_brick", 0.0, 0.0, flat, [(19.0, r + 0.06), (19.35, r + 0.35), (19.6, r + 0.35)])
    r = GUR_DOME_R
    rings(m, "ca_tile_turquoise", 0.0, 0.0, ribs,
          [(19.6, r * 0.90), (20.1, r * 0.97), (20.8, r), (21.7, r * 0.985), (22.7, r * 0.92), (23.8, r * 0.81), (24.9, r * 0.665),
           (26.0, r * 0.50), (27.0, r * 0.345), (27.9, r * 0.205), (28.6, r * 0.095), (29.0, 0.0)])
    m.frustum("ca_brick", 0.0, 0.0, GUR_DRUM_R + 0.3, GUR_DRUM_R + 0.3, 19.55, 19.65, seg=32)
    m.frustum("ca_gold", 0.0, 0.0, 0.16, 0.1, 28.7, GUR_H, seg=8)
    m.ellipsoid("ca_gold", 0.0, 29.35, 0.0, 0.32, 0.28, 0.32, seg=8, rings=4)
    # the two minarets, banded with glazed brick
    for cx, cz in GUR_MINARETS:
        m.frustum("ca_brick", cx, cz, 2.1, 2.1, 0.0, 1.0, seg=16)
        for k in range(10):
            y0, y1 = 1.0 + 1.35 * k, 1.0 + 1.35 * (k + 1)
            rings(m, lambda row, i, k=k: ("ca_tile_blue", "ca_brick", "ca_tile_turquoise", "ca_brick")[(i + row + 2 * k) % 4],
                  cx, cz, [1.0] * 16, [(y0, 1.9 - 0.025 * k), ((y0 + y1) / 2, 1.89 - 0.025 * k), (y1, 1.88 - 0.025 * k)])
        rings(m, "ca_brick", cx, cz, [1.0] * 16, [(14.5, 1.66), (14.9, 1.75), (15.4, 2.15), (15.9, 2.2), (16.4, 2.2), (16.4, 0.0)])
        m.frustum("ca_tile_turquoise", cx, cz, 1.35, 0.0, 16.4, 17.0, seg=16)
    # the portal of the courtyard, open right through, and its wings
    px0, px1, pz0, pz1 = GUR_PORTAL
    tiled_arch(m, px0, px1, pz0, pz1, 15.0, 2.9, 6.0, 9.8, pz1, None)
    m.box("ca_paving", px0, px1, 0.0, 0.2, pz1, pz1 + 1.2)
    m.box("ca_paving", (px0 + px1) / 2 - 2.9, (px0 + px1) / 2 + 2.9, 0.0, 0.2, pz0, pz1)                  # the way through
    m.box("ca_paving", (ix0 + ix1) / 2 - 3.6, (ix0 + ix1) / 2 + 3.6, 0.0, 0.25, 13.6, 17.4)              # and the iwan's floor
    for wx0, wx1 in GUR_WINGS:
        m.box("ca_brick", wx0, wx1, 0.0, 9.0, 52.0, 53.3)
        m.box("ca_tile_blue", wx0 + 0.45, wx1 - 0.45, 1.2, 8.4, 53.3, 53.38)
        m.box("ca_brick", wx0 + 0.85, wx1 - 0.85, 1.6, 8.0, 53.3, 53.44)


def gur_build(m):
    gur_real(m)
    finish(m, GUR_ID)


GUR_LAT2, GUR_LON2 = origin_at(gur_build, GUR_ID, GUR_LAT, GUR_LON, GUR_HEADING)


@landmark(
    GUR_ID, "Gur-e-Amir",
    "The mausoleum of Timur in Samarkand, begun in 1403: a ribbed azure dome on a tall drum lettered in glazed tiles, 30 m "
    "high, two minarets, and a courtyard entered through a portal covered in blue mosaic.",
    "Gur-e-Amir",
    dict(latitude=GUR_LAT2, longitude=GUR_LON2, heading_deg=GUR_HEADING, osm="relation/17849587"),
    storeys=1, jobs=15)
def gur_e_amir(m):
    gur_build(m)


EXTRA[GUR_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1200", "stay = 40", "outdoor = false"])


# =============================================================================
# Ark of Bukhara
# =============================================================================

ARK_ID = "ark-of-bukhara"
ARK_H = 20.0                   # Wikidata and OSM (way 904471943)
ARK_HEADING = 256.1            # +Z west, out through the gate (way 904476707's sides)
ARK_LAT, ARK_LON = 39.7778955, 64.4110065     # the middle of way 904471943's box; the plan is drawn about it
ARK_WALL = 17.0                # the parapet's top: the walls are 16 to 20 m high (en.wikipedia.org/wiki/Ark_of_Bukhara)
ARK_WALK = 14.6                # the ground inside, on the mound (estimate)
ARK_BATTER = 2.6               # how far the walls lean in by the walk's level (estimate)
# The outer face of the walls, way 904471943's outer corners from the gate round to it: right (real x) and forward (z).
ARK_OUTER = [
    (17.2, 134.0), (10.7, 130.9), (6.5, 129.7), (2.2, 117.4), (-18.5, 115.1), (-53.2, 118.5), (-65.3, 120.6), (-68.1, 126.7),
    (-75.0, 127.9), (-80.5, 125.4), (-84.4, 118.5), (-83.5, 112.2), (-80.5, 107.9), (-89.6, 81.1), (-95.8, 79.3), (-99.2, 73.1),
    (-96.3, 68.2), (-100.9, 53.2), (-105.8, 51.9), (-110.0, 46.4), (-104.4, 40.1), (-113.8, 12.0), (-123.0, 8.2), (-126.9, -1.2),
    (-120.6, -7.7), (-114.4, -8.2), (-92.7, -43.4), (-92.0, -51.5), (-86.4, -55.4), (-76.8, -57.1), (-74.6, -84.5), (-70.6, -89.1),
    (-48.1, -97.8), (-42.2, -98.6), (-9.4, -114.2), (-4.1, -119.6), (0.3, -119.3), (26.0, -137.5), (38.0, -136.6), (48.8, -129.4),
    (72.9, -68.5), (108.3, 30.2), (113.0, 45.8), (118.1, 66.4), (125.6, 72.5), (126.9, 77.7), (114.8, 87.2), (105.8, 93.0),
    (77.2, 102.8), (70.6, 110.5), (72.3, 115.0), (63.1, 118.9), (47.7, 124.6), (32.5, 134.0)]
# The buildings on the mound (OSM outlines; no heights there: 4 to 6 m, estimates).
ARK_HOUSES = [
    ([(11.0, 46.1), (18.2, 69.4), (12.8, 71.1), (16.1, 81.8), (26.9, 78.5), (23.7, 68.0), (16.8, 45.7), (13.6, 35.2), (-16.2, 44.3),
      (-12.8, 55.5), (-7.2, 73.6), (-14.3, 75.8), (-9.7, 90.8), (0.8, 87.5), (-3.7, 72.7), (-1.0, 71.9), (-7.2, 51.7)], 5.0),
    ([(16.6, 99.1), (14.7, 92.1), (12.0, 92.8), (11.0, 89.3), (0.6, 92.1), (3.4, 102.6)], 4.5),
    ([(-28.2, 84.3), (-13.4, 80.4), (-10.5, 91.5), (-15.3, 92.8), (-12.4, 103.6), (-22.4, 106.2)], 4.5),
    ([(45.0, 87.9), (43.4, 82.7), (42.4, 79.6), (21.0, 86.7), (23.8, 94.5), (41.5, 89.0)], 4.0),
    ([(57.0, 49.7), (51.3, 51.5), (47.8, 40.7), (45.0, 41.6), (48.9, 53.7), (35.7, 57.9), (34.8, 55.0), (40.5, 53.2), (37.3, 43.3),
      (39.6, 42.5), (37.8, 37.0), (34.3, 38.1), (36.4, 44.6), (27.2, 47.6), (31.0, 59.3), (36.4, 76.2), (30.4, 78.2), (22.3, 53.1),
      (16.6, 35.4), (15.5, 31.7), (19.8, 30.3), (23.5, 41.7), (28.7, 40.0), (26.8, 34.1), (32.1, 32.4), (30.0, 26.0), (38.4, 23.3),
      (42.4, 35.6), (45.8, 34.5), (44.9, 31.6), (50.6, 29.7), (54.0, 40.2)], 4.5),
    ([(50.1, 70.9), (49.0, 67.7), (41.1, 70.3), (38.7, 63.3), (45.8, 60.9), (44.7, 57.4), (34.5, 60.8), (39.1, 74.6)], 4.0),
    ([(84.6, 37.5), (77.8, 39.2), (76.3, 33.1), (83.1, 31.4)], 4.0),
    ([(90.6, 76.0), (83.3, 81.8), (80.0, 77.6), (87.4, 71.9)], 4.0)]
ARK_MOSQUE = [(77.0, 82.4), (54.5, 87.4), (50.9, 71.2), (73.4, 66.2)]          # way 398989243, the Friday mosque
ARK_GATE = (17.2, 32.5, 127.8, 138.2)         # way 904476707
ARK_TOWERS = [(18.8, 136.4), (30.9, 136.6)]   # ways 904476709 and 904476711, the middles of the lanterns


def ark_house(m, pts, y0, h):
    """A flat-roofed house of the citadel with doors along its longer walls."""
    outline_prism(m, "ca_brick", pts, y0, y0 + h, roof="ca_earth")
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    for (xa, za), (xb, zb) in zip(pts, pts[1:] + pts[:1]):
        length = math.hypot(xb - xa, zb - za)
        if length < 6.0:
            continue
        ux, uz = (xb - xa) / length, (zb - za) / length
        n = int(length // 4.5)
        for k in range(n):
            d = (k + 0.5) * length / n
            turned_box(m, "ca_arch", xa + ux * d + sign * uz * 0.03, za + uz * d - sign * ux * 0.03, 1.4, 0.14, y0, y0 + 2.6, ux, uz)


def ark_gate(m):
    x0, x1, z0, z1 = ARK_GATE
    cx = (x0 + x1) / 2
    # the gatehouse, its passage under a pointed arch, dark inside
    arch = pointed(2.4, 7.0, 9.6)
    zf = z1 - 1.2                                                  # its face, a little behind the towers'
    m.box("ca_brick", x0, x1, 0.0, 15.2, z0, zf - 3.0)
    m.box("ca_brick", x0, cx - 2.4, 0.0, 15.2, zf - 3.0, zf)
    m.box("ca_brick", cx + 2.4, x1, 0.0, 15.2, zf - 3.0, zf)
    over_arch(m, "ca_brick", cx, arch, 15.2, zf - 3.0, zf)
    m.box("ca_arch", cx - 2.4, cx + 2.4, 0.0, 9.0, zf - 3.0, zf - 2.9)
    m.box("timber_dark", cx - 1.9, cx + 1.9, 3.4, 7.4, zf - 2.9, zf - 2.75)              # the doors
    for (ua, ya), (ub, yb) in zip(arch, arch[1:]):                                       # a raised brick edge to the arch
        m.beam("ca_brick_dark", (cx + ua * 1.12, ya + 0.25, zf), (cx + ub * 1.12, yb + 0.25, zf), 0.35)
    # the gallery between the towers: a dark loggia behind wooden posts, under a jutting roof
    m.box("ca_arch", cx - 3.7, cx + 3.7, 11.2, 14.0, zf, zf + 0.05)
    m.box("timber_dark", cx - 3.8, cx + 3.8, 10.8, 11.2, zf - 0.1, zf + 1.1)
    m.box("timber", cx - 3.8, cx + 3.8, 11.9, 12.05, zf + 0.9, zf + 1.02)
    for k in range(7):
        x = cx - 3.6 + 1.2 * k
        m.box("timber", x - 0.09, x + 0.09, 11.2, 14.0, zf + 0.86, zf + 1.04)
    m.box("timber_dark", cx - 3.9, cx + 3.9, 14.0, 14.3, zf - 0.1, zf + 1.4)
    m.box("ca_brick", x0 + 2.0, x1 - 2.0, 15.2, 16.4, zf - 0.6, zf)                       # the parapet over it
    for k in range(6):
        m.box("ca_brick", cx - 4.9 + 1.8 * k, cx - 4.1 + 1.8 * k, 16.4, 17.0, zf - 0.6, zf)
    m.box("ca_brick", x0 + 2.6, x1 - 2.6, 15.2, 18.0, z0 + 0.8, zf - 2.6)                 # the rooms on the gatehouse
    m.box("ca_earth", x0 + 2.4, x1 - 2.4, 18.0, 18.3, z0 + 0.6, zf - 2.4)
    for k in range(4):
        x = cx - 3.6 + 2.4 * k
        m.box("ca_arch", x - 0.5, x + 0.5, 15.6, 17.3, zf - 2.6, zf - 2.52)
    # the two towers, tapering, a band of patterned brick under the lantern and its cap, 20 m to the top
    for tx, tz in ARK_TOWERS:
        m.frustum("ca_brick", tx, tz, 2.9, 2.1, 0.0, 15.0, seg=18)
        for y in (4.0, 8.0, 12.0):
            r = 2.9 - 0.8 * y / 15.0 + 0.06
            m.frustum("ca_brick_dark", tx, tz, r, r - 0.03, y, y + 0.5, seg=18)
        rings(m, "ca_brick_dark", tx, tz, [1.0] * 18, [(14.6, 2.12), (15.4, 2.5), (15.8, 2.5), (15.8, 0.0)])
        m.frustum("ca_brick", tx, tz, 1.95, 1.95, 15.8, 16.4, seg=18)
        m.frustum("ca_arch", tx, tz, 1.5, 1.5, 16.4, 18.0, seg=18)
        for k in range(8):
            a = 2 * math.pi * (k + 0.5) / 8
            m.cbox("ca_brick", tx + 1.65 * math.cos(a), tz + 1.65 * math.sin(a), 0.5, 0.5, 16.4, 18.0)
        m.frustum("ca_brick", tx, tz, 2.1, 2.1, 18.0, 18.45, seg=18)
        rings(m, "ca_brick", tx, tz, [1.0] * 18, [(18.45, 1.7), (19.0, 1.5), (19.4, 1.1), (19.65, 0.55), (19.72, 0.0)])
        m.frustum("ca_brick_dark", tx, tz, 0.14, 0.05, 19.6, ARK_H, seg=6)
    # the ramp up to the gate between its side walls (ways 904476712 and 904476713, 10.5 m long)
    top = 3.4
    zr = 148.6
    for mat, a, b, lift in (("ca_paving", cx - 2.6, cx + 2.6, 0.0), ("ca_brick", cx - 3.7, cx - 2.6, 1.1), ("ca_brick", cx + 2.6, cx + 3.7, 1.1)):
        p = [(a, 0.0, zr), (b, 0.0, zr), (a, 0.0, zf - 0.2), (b, 0.0, zf - 0.2),
             (a, 0.05 + lift, zr), (b, 0.05 + lift, zr), (a, top + lift, zf - 0.2), (b, top + lift, zf - 0.2)]
        m.solid(mat, p, [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)])
    m.box("ca_paving", cx - 2.4, cx + 2.4, 0.0, top, zf - 2.9, zf - 0.2)


def ark_real(m):
    top = inset(ARK_OUTER, ARK_BATTER)
    outline_prism(m, "ca_brick", top, 0.0, ARK_WALK, roof="ca_earth", foot=ARK_OUTER)
    # the parapet on the walls' edge and its battlements, leaving out the side at the gatehouse
    back = inset(ARK_OUTER, ARK_BATTER + 0.9)
    sign = 1.0 if signed_area(ARK_OUTER) > 0 else -1.0
    n = len(ARK_OUTER)
    for i in range(n - 1):
        a, b, c, d = top[i], top[i + 1], back[i + 1], back[i]
        p = [(x, y, z) for y in (ARK_WALK, ARK_WALL - 0.8) for x, z in (a, b, c, d)]
        m.solid("ca_brick", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        if length < 1.6:
            continue
        ux, uz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
        nx, nz = -sign * uz, sign * ux                             # inwards
        count = int(length // 2.0)
        for k in range(count):
            t = (k + 0.5) * length / count
            turned_box(m, "ca_brick", a[0] + ux * t + nx * 0.4, a[1] + uz * t + nz * 0.4, 1.15, 0.8, ARK_WALL - 0.8, ARK_WALL, ux, uz)
        # the rounded buttresses, leaning with the wall, and the ends of its timbers between them
        fa, fb = ARK_OUTER[i], ARK_OUTER[i + 1]
        flen = math.hypot(fb[0] - fa[0], fb[1] - fa[1])
        if flen < 4.0:
            continue
        ribs = max(1, int(round(flen / 8.5)))
        for k in range(ribs):
            f = (k + 0.5) / ribs
            foot = (fa[0] + (fb[0] - fa[0]) * f, fa[1] + (fb[1] - fa[1]) * f)
            head = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
            ark_buttress(m, foot, head)
        beams = int(flen // 2.8)
        for row, y in enumerate((5.0, 8.4, 11.8)):
            for k in range(beams):
                f = (k + (0.25 if row % 2 else 0.75)) / beams
                g = y / ARK_WALK
                x = (fa[0] + (fb[0] - fa[0]) * f) * (1 - g) + (a[0] + (b[0] - a[0]) * f) * g
                z = (fa[1] + (fb[1] - fa[1]) * f) * (1 - g) + (a[1] + (b[1] - a[1]) * f) * g
                m.beam("timber_dark", (x + nx * 0.3, y, z + nz * 0.3), (x - nx * 0.45, y, z - nz * 0.45), 0.24)
    for pts, h in ARK_HOUSES:
        ark_house(m, pts, ARK_WALK, h)
    # the Friday mosque: a hall inside a gallery of wooden columns under one flat roof
    hall = inset(ARK_MOSQUE, 3.2)
    outline_prism(m, "whitewash", hall, ARK_WALK, ARK_WALK + 5.2)
    outline_prism(m, "ca_brick_dark", inset(ARK_MOSQUE, 0.2), ARK_WALK, ARK_WALK + 0.35)
    outline_prism(m, "timber_dark", ARK_MOSQUE, ARK_WALK + 5.0, ARK_WALK + 5.4, roof="ca_earth")
    m_line = inset(ARK_MOSQUE, 0.8)
    for (xa, za), (xb, zb) in zip(m_line, m_line[1:] + m_line[:1]):
        count = int(round(math.hypot(xb - xa, zb - za) / 3.4))
        for k in range(count):
            x, z = xa + (xb - xa) * k / count, za + (zb - za) * k / count
            m.frustum("timber", x, z, 0.24, 0.17, ARK_WALK + 0.35, ARK_WALK + 5.0, seg=6)
    ark_gate(m)


def ark_buttress(m, foot, head, seg=10):
    """A rounded buttress leaning with the wall, 2.3 m in radius at the foot and 1.3 m under the parapet."""
    y1 = ARK_WALK + 0.9
    p = []
    for (cx, cz), r, y in ((foot, 2.3, 0.0), (head, 1.3, y1)):
        for i in range(seg):
            a = 2 * math.pi * i / seg
            p.append((cx + r * math.cos(a), y, cz + r * math.sin(a)))
    m.solid("ca_brick", p, [tuple(range(seg)), tuple(range(seg, 2 * seg))] + [(i, (i + 1) % seg, seg + (i + 1) % seg, seg + i) for i in range(seg)])


def ark_build(m):
    ark_real(m)
    finish(m, ARK_ID)


ARK_LAT2, ARK_LON2 = origin_at(ark_build, ARK_ID, ARK_LAT, ARK_LON, ARK_HEADING)


@landmark(
    ARK_ID, "Ark of Bukhara",
    "The citadel of the emirs of Bukhara on its mound above the old town: battered brick walls with rounded buttresses and "
    "battlements round some four hectares, a ramp up to the western gate between two towers, and the courts, houses and the "
    "Friday mosque of the palace inside; 20 m high.",
    "Ark of Bukhara",
    dict(latitude=ARK_LAT2, longitude=ARK_LON2, heading_deg=ARK_HEADING, osm="way/904471943"),
    storeys=1, jobs=60)
def ark_of_bukhara(m):
    ark_build(m)


EXTRA[ARK_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 2500", "stay = 75", "outdoor = true"])


# =============================================================================
# Burana Tower
# =============================================================================

BURANA_ID = "burana-tower"
BUR_H = 25.0                   # Wikidata (now; 45 m once) and OSM (way 397675829)
BUR_LAT, BUR_LON = 42.7464250, 75.2500792     # the middle of way 163524875, the platform's outline
BUR_PLATFORM_R = 6.9           # OSM: 13.8 m across
BUR_R1 = 2.9                   # OSM: the shaft, 5.8 m across (way 397675829), taken as its top
BUR_R0, BUR_FOOT = 4.3, 6.0    # its radius at the octagon's top, and that level (estimates)
BUR_DOOR = 6.0                 # the doorway's sill, 5 to 6.45 m up (published figures, see above)


def bur_r(y):
    return BUR_R0 + (BUR_R1 - BUR_R0) * (y - BUR_FOOT) / (BUR_H - BUR_FOOT)


def burana_real(m):
    brick, dark = "ca_brick_red", "ca_brick_red_dark"
    # the round platform and the ledge on it, then the octagonal foot with a sunk panel on each side
    m.frustum("ca_paving", 0.0, 0.0, BUR_PLATFORM_R, BUR_PLATFORM_R, 0.0, 1.2, seg=32)
    m.frustum(dark, 0.0, 0.0, 5.75, 5.75, 1.2, 1.45, seg=8)
    m.frustum(brick, 0.0, 0.0, 5.3, 5.2, 1.45, 5.6, seg=8)
    m.frustum(dark, 0.0, 0.0, 5.4, 5.4, 5.3, 5.6, seg=8)
    m.frustum(brick, 0.0, 0.0, 5.2, 4.4, 5.6, BUR_FOOT, seg=8)
    ap = math.cos(math.pi / 8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        r = 5.25 * ap
        ux, uz = -math.sin(a), math.cos(a)
        x, z = r * math.cos(a), r * math.sin(a)
        turned_box(m, dark, x, z, 2.9, 0.16, 1.9, 5.0, ux, uz)
        turned_box(m, brick, x, z, 2.3, 0.24, 2.2, 4.7, ux, uz)
        for j in range(3):                                         # the ornamental brick in the panel
            turned_box(m, dark, x, z, 1.7, 0.32, 2.55 + 0.75 * j, 2.8 + 0.75 * j, ux, uz)
    # the shaft: plain brick between bands of patterned brick, each band a chequer standing a little proud
    seg = 32
    round_ = [1.0] * seg
    bands = [(6.9, 8.1), (9.4, 11.0), (12.2, 13.8), (15.0, 16.6), (17.8, 19.4), (20.6, 22.0)]
    y = BUR_FOOT
    for y0, y1 in bands:
        rings(m, brick, 0.0, 0.0, round_, [(y, bur_r(y)), (y0, bur_r(y0)), (y0, bur_r(y0) + 0.08)])
        rows = 4
        rings(m, lambda row, i: dark if (i + row) % 4 in (0, 1) else brick, 0.0, 0.0, round_,
              [(y0 + (y1 - y0) * k / rows, bur_r(y0 + (y1 - y0) * k / rows) + 0.08) for k in range(rows + 1)])
        rings(m, dark, 0.0, 0.0, round_, [(y1, bur_r(y1) + 0.08), (y1 + 0.12, bur_r(y1) + 0.08), (y1 + 0.12, bur_r(y1 + 0.12))])
        y = y1 + 0.12
    top = 23.6
    rings(m, brick, 0.0, 0.0, round_, [(y, bur_r(y)), (top, bur_r(top)), (top, 0.0)])
    # the broken top: the wall round the platform on the stump, uneven as the earthquake and the repairs left it
    heights = (24.6, 24.9, BUR_H, 24.8, 24.5, 24.3, 24.4, 24.7, 24.9, 24.6, 24.2, 24.1, 24.3, 24.6, 24.8, 24.5)
    for i, h in enumerate(heights):
        a, b = 2 * math.pi * i / 16, 2 * math.pi * (i + 1) / 16
        r0, r1 = bur_r(top), bur_r(top) - 0.6
        poly_prism(m, brick, [(r0 * math.cos(a), r0 * math.sin(a)), (r0 * math.cos(b), r0 * math.sin(b)),
                              (r1 * math.cos(b), r1 * math.sin(b)), (r1 * math.cos(a), r1 * math.sin(a))], top, h)
    # the doorway on the south, over the octagon, in a plain frame
    r = bur_r(BUR_DOOR)
    m.box(brick, -1.15, 1.15, BUR_DOOR, BUR_DOOR + 3.0, r - 1.2, r + 0.25)
    m.box("ca_arch", -0.55, 0.55, BUR_DOOR, BUR_DOOR + 2.0, r + 0.25, r + 0.3)
    p = [(u, yy, z) for z in (r + 0.25, r + 0.3) for u, yy in ((-0.55, BUR_DOOR + 2.0), (0.55, BUR_DOOR + 2.0), (0.0, BUR_DOOR + 2.55))]
    m.solid("ca_arch", p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # the steel stair of the 1970s: a landing before the door and a flight down round the octagon, to the west
    steel = "steel"
    z0, z1 = 4.75, 5.95
    m.box(steel, -1.2, 1.2, BUR_DOOR - 0.15, BUR_DOOR, r, z1)
    n = 22
    for k in range(n):                                             # the treads
        yy = BUR_DOOR - (BUR_DOOR - 1.2) * (k + 1) / (n + 1)
        ang = math.radians(90.0 - 13.0 - 4.0 * k)
        rr = 5.95
        turned_box(m, steel, rr * math.cos(ang), rr * math.sin(ang), 0.48, 1.0, yy - 0.08, yy, -math.sin(ang), math.cos(ang))
    for rr in (5.48, 6.42):
        prev = None
        for k in range(-1, n, 3):
            yy = BUR_DOOR - (BUR_DOOR - 1.2) * (k + 1) / (n + 1)
            ang = math.radians(90.0 - 13.0 - 4.0 * k)
            x, z = rr * math.cos(ang), rr * math.sin(ang)
            m.box("iron", x - 0.04, x + 0.04, yy - 0.1, yy + 1.0, z - 0.04, z + 0.04)
            if prev:
                m.beam("iron", prev, (x, yy + 1.0, z), 0.07)
                m.beam(steel, (prev[0], prev[1] - 1.15, prev[2]), (x, yy - 0.15, z), 0.16)
            prev = (x, yy + 1.0, z)
    for x, z in ((-1.15, z1 - 0.05), (1.15, z1 - 0.05), (0.0, z1 - 0.05), (-1.15, z0 + 0.1)):
        m.box("iron", x - 0.04, x + 0.04, BUR_DOOR, BUR_DOOR + 1.0, z - 0.04, z + 0.04)
    m.box("iron", -1.19, 1.19, BUR_DOOR + 0.95, BUR_DOOR + 1.03, z1 - 0.09, z1 - 0.01)
    m.box("iron", -1.19, -1.11, BUR_DOOR + 0.95, BUR_DOOR + 1.03, r + 0.3, z1 - 0.09)
    for x in (-1.1, 1.1):
        m.box(steel, x - 0.07, x + 0.07, 1.2, BUR_DOOR - 0.15, z1 - 0.2, z1 - 0.06)
    for y, turn in ((11.6, 200.0), (17.2, 330.0), (22.6, 90.0)):    # slits for the winding stair inside
        a = math.radians(turn)
        rr = bur_r(y)
        m.beam("ca_arch", (rr * 0.985 * math.cos(a), y - 0.45, rr * 0.985 * math.sin(a)), (rr * 0.98 * math.cos(a), y + 0.45, rr * 0.98 * math.sin(a)), 0.3)


def burana_build(m):
    burana_real(m)
    finish(m, BURANA_ID)


BUR_LAT2, BUR_LON2 = origin_at(burana_build, BURANA_ID, BUR_LAT, BUR_LON, 180.0)


@landmark(
    BURANA_ID, "Burana Tower",
    "The stump of an 11th-century minaret, all that stands of the town of Balasagun near Tokmok: a tapering brick shaft with "
    "bands of patterned brick on an octagonal foot, once about 45 m high and 25 m since an earthquake threw down its top. A "
    "steel stair leads up to its door.",
    "Burana Tower",
    dict(latitude=BUR_LAT2, longitude=BUR_LON2, heading_deg=180.0, osm="way/163524875"),
    storeys=1, jobs=5)
def burana_tower(m):
    burana_build(m)


EXTRA[BURANA_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 400", "open = 8.5", "close = 20", 'days = "weekdays"',
    "stay = 40", "outdoor = true"])


# ---- madrasas and a mosque round their courtyards: the parts of the Registan and of the Po-i-Kalyan -------------------

class Turned(lowpoly.Mesh):
    """Draws into another mesh from a frame of its own: its origin at (cx, cz), its +Z along (fx, fz), +X a right angle
    clockwise from that, as everywhere in this file before the mirror."""

    def __init__(self, m, cx, cz, fx, fz):
        super().__init__()
        self.under, self.frame = m, (cx, cz, fx, fz)

    def at(self, p):
        cx, cz, fx, fz = self.frame
        return (cx + p[0] * fz + p[2] * fx, p[1], cz - p[0] * fx + p[2] * fz)

    def face(self, mat, points, centre):
        self.under.face(mat, [self.at(p) for p in points], self.at(centre))


def shape_on(m, mat, z, pts):
    """A flat figure of (x, y) corners standing at z, seen from +Z."""
    m.face(mat, [(x, y, z) for x, y in pts], (pts[0][0], pts[0][1], z - 1.0))


def niche(m, x, z, w, y0, y1, dark="ca_arch", frame="ca_tile_blue", sill=None):
    """A pointed arch w wide from y0 to its point at y1 on a wall standing at z (its face +Z), in a frame of tiles."""
    h, s = w / 2, y1 - 0.62 * w
    if frame:
        shape_on(m, frame, z + 0.05, [(x - h - 0.35, y0), (x + h + 0.35, y0), (x + h + 0.35, y1 + 0.4), (x - h - 0.35, y1 + 0.4)])
    shape_on(m, dark, z + 0.10, [(x - h, y0), (x + h, y0), (x + h, s), (x + 0.68 * h, s + 0.38 * w), (x, y1), (x - 0.68 * h, s + 0.38 * w), (x - h, s)])
    if sill:                                                    # the brick railing of an upper loggia, or a grille
        shape_on(m, sill, z + 0.14, [(x - h - 0.35, y0), (x + h + 0.35, y0), (x + h + 0.35, y0 + 0.8), (x - h - 0.35, y0 + 0.8)])


def niches(m, x0, x1, z, levels, w, step, dark="ca_arch", frame="ca_tile_blue"):
    """Rows of arches along a wall from x0 to x1, evenly `step` metres apart or a little more, one row a level (y0, y1)."""
    count = max(1, int((x1 - x0) / step + 0.02))
    for k in range(count):
        x = x0 + (x1 - x0) * (k + 0.5) / count
        for n, (y0, y1) in enumerate(levels):
            niche(m, x, z, w, y0, y1, dark, frame, "ca_brick" if n else None)


def wing(m, x0, x1, depth, h, front=(), back=(), levels=(), span=None, w=2.6, step=4.4, out_levels=(), frame="ca_tile_blue"):
    """One side of a courtyard: a range h high whose face on the courtyard is z = 0 and whose back is z = -depth. front, back:
    its iwans on either side, (middle, width, height, depth of the recess, how far it stands out). levels: the rows of arches
    on the courtyard between span[0] and span[1]; out_levels: blind arches on the outside."""
    def reach(iwans, a, b):
        return max([0.0] + [deep + 0.9 - out for c, wide, hi, deep, out in iwans if a >= c - wide / 2 - 1e-6 and b <= c + wide / 2 + 1e-6])

    cuts = sorted({x0, x1} | {round(c + s * wide / 2, 4) for c, wide, hi, deep, out in tuple(front) + tuple(back) for s in (-1, 1)})
    for a, b in zip(cuts, cuts[1:]):
        m.box("ca_brick", a, b, 0.0, h, -depth + reach(back, a, b), -reach(front, a, b))
    away = Turned(m, 0.0, -depth, 0, -1)
    for frame_, iwans, flip in ((m, front, 1), (away, back, -1)):
        for c, wide, hi, deep, out in iwans:
            c *= flip
            half = wide * 0.33
            tiled_arch(frame_, c - wide / 2, c + wide / 2, out - deep - 0.9, out, hi, half, hi * 0.46, hi * 0.46 + half * 1.25, out, deep, stars=False, n=4)
            frame_.box("ca_paving", c - half, c + half, 0.0, 0.15, out - deep, out)
    if levels:
        a = span[0]
        for c, wide, hi, deep, out in sorted(front) + [(span[1], 0.0, 0.0, 0.0, 0.0)]:
            if c - wide / 2 - a > w + 0.6:
                niches(m, a + 0.3, c - wide / 2 - 0.3, 0.0, levels, w, step, frame=frame)
            a = c + wide / 2
    if out_levels:
        a = -x1
        for c, wide, hi, deep, out in sorted((-c, wide, hi, deep, out) for c, wide, hi, deep, out in back) + [(-x0, 0.0, 0.0, 0.0, 0.0)]:
            if c - wide / 2 - a > 6.0:
                niches(away, a + 1.6, c - wide / 2 - 1.6, 0.0, out_levels, 3.6, 6.0, dark="ca_brick_dark", frame=None)
            a = c + wide / 2


def round_court(m, outer, inner, h, iwans, out_levels=(), **more):
    """Four wings round a courtyard, (x0, x1, z0, z1) both; iwans: for a side of the courtyard, "+x", "-x", "+z" or "-z", its
    iwans on the courtyard and on the outside, as wing() has them, their middles in x or in z. The front range hides the
    outside of the "+z" side, which has no arches there."""
    ox0, ox1, oz0, oz1 = outer
    ix0, ix1, iz0, iz1 = inner
    for side in ("-z", "+z", "-x", "+x"):
        front, back = iwans.get(side, ((), ()))
        # the frame of each side: where it stands, which way it looks, how its x runs along the courtyard
        cx, cz, fx, fz, s, a, b, sa, sb, depth = {
            "-z": (0.0, iz0, 0, 1, 1, ox0, ox1, ix0, ix1, iz0 - oz0), "+z": (0.0, iz1, 0, -1, -1, ox0, ox1, ix0, ix1, oz1 - iz1),
            "-x": (ix0, 0.0, 1, 0, -1, iz0, iz1, iz0, iz1, ix0 - ox0), "+x": (ix1, 0.0, -1, 0, 1, iz0, iz1, iz0, iz1, ox1 - ix1)}[side]
        lo, hi = sorted((s * a, s * b))
        turn = [tuple((s * i[0],) + tuple(i[1:]) for i in row) for row in (front, back)]
        wing(Turned(m, cx, cz, fx, fz), lo, hi, depth, h, turn[0], turn[1], span=sorted((s * sa, s * sb)),
             out_levels=() if side == "+z" else out_levels, **more)
    m.box("ca_paving", ix0, ix1, 0.0, 0.15, iz0, iz1)
    # clay roofs inside a low parapet
    d = 0.5
    for x0, x1, z0, z1 in ((ox0 + d, ox1 - d, oz0 + d, iz0 - d), (ox0 + d, ox1 - d, iz1 + d, oz1 - d),
                           (ox0 + d, ix0 - d, iz0 - d, iz1 + d), (ix1 + d, ox1 - d, iz0 - d, iz1 + d)):
        m.box("ca_earth", x0, x1, h - 0.1, h + 0.08, z0, z1)


RIBS_24 = [1.0 if i % 2 else 0.93 for i in range(48)]
ROUND_24, ROUND_16 = [1.0] * 24, [1.0] * 16


def tall_dome(m, cx, cz, r, y0, y1, plan, mat="ca_tile_turquoise"):
    """A Timurid dome: it swells over its drum and is drawn in to a point, gilt knobs on it (0.9 m over y1)."""
    h = y1 - y0
    rings(m, mat, cx, cz, plan, [(y0, r * 0.90), (y0 + 0.08 * h, r * 0.98), (y0 + 0.2 * h, r), (y0 + 0.36 * h, r * 0.93), (y0 + 0.52 * h, r * 0.77),
                                 (y0 + 0.68 * h, r * 0.55), (y0 + 0.84 * h, r * 0.28), (y1, 0.0)])
    m.frustum("ca_gold", cx, cz, 0.1, 0.05, y1 - 0.3, y1 + 0.9, seg=6)
    m.ellipsoid("ca_gold", cx, y1 + 0.25, cz, 0.24, 0.22, 0.24, seg=6, rings=4)


def lettered_drum(m, cx, cz, r, y0, y1, seg=48):
    """A drum of brick, a band of square lettering in glazed tiles round it, a turquoise cornice."""
    plan = [1.0] * seg
    a, b = y0 + (y1 - y0) * 0.30, y0 + (y1 - y0) * 0.84
    rows = 4

    def letters(row, i):
        return "ca_tile_white" if ("1101", "0111", "0101", "1110")[row][(i + i // 12) % 4] == "1" else "ca_tile_blue"

    rings(m, "ca_brick", cx, cz, plan, [(y0, r), (a, r)])
    rings(m, letters, cx, cz, plan, [(a + (b - a) * k / rows, r) for k in range(rows + 1)])
    rings(m, lambda row, i: "ca_tile_turquoise" if i % 2 else "ca_brick", cx, cz, plan, [(b, r), (y1 - 0.25, r)])
    rings(m, "ca_tile_turquoise", cx, cz, plan, [(y1 - 0.25, r), (y1 - 0.2, r + 0.22), (y1, r + 0.22), (y1, 0.0)])


def tiled_minaret(m, cx, cz, r, h, seg=12):
    """A minaret of Samarkand: its shaft wound with glazed bricks, its head stepping out in tiers of stalactites."""
    m.frustum("ca_brick_dark", cx, cz, r * 1.12, r * 1.08, 0.0, 1.6, seg=seg)
    foot, neck = 1.6, h - 5.2
    rows = max(4, int((neck - foot) / 2.2))
    plan = [1.0] * seg
    rings(m, lambda row, i: ("ca_tile_blue", "ca_brick", "ca_tile_turquoise", "ca_brick")[(i + row) % 4], cx, cz, plan,
          [(foot + (neck - foot) * k / rows, r * (1.0 - 0.14 * k / rows)) for k in range(rows + 1)])
    rings(m, "ca_tile_blue", cx, cz, plan, [(neck, r * 0.86), (neck + 0.1, r * 0.92), (neck + 1.5, r * 0.92)])
    rings(m, "ca_brick", cx, cz, plan, [(neck + 1.5, r * 0.92), (neck + 1.7, r * 0.86), (h - 2.6, r * 0.88)])
    rings(m, "ca_tile_white", cx, cz, plan, [(h - 2.6, r * 0.88), (h - 1.9, r * 1.12)])
    rings(m, "ca_tile_blue", cx, cz, plan, [(h - 1.9, r * 1.12), (h - 1.2, r * 1.34)])
    rings(m, "ca_brick", cx, cz, plan, [(h - 1.2, r * 1.34), (h - 0.6, r * 1.38), (h - 0.6, 0.0)])
    m.frustum("ca_tile_turquoise", cx, cz, r * 0.8, 0.0, h - 0.6, h, seg=seg)


def front_range(m, x0, x1, z0, z1, h, gate, levels, w, step, inset_x=(0.0, 0.0)):
    """The range on a square, its face at z1 and its portal in it: gate (x0, x1, its face's z, height, depth of the recess, half
    the opening, springing, crown). inset_x: what the corner towers take of the wall at either end."""
    gx0, gx1, gz, gh, deep, half, spring, crown = gate
    for a, b in ((x0, gx0), (gx1, x1)):
        m.box("ca_brick", a, b, 0.0, h, z0, z1)
        m.box("ca_brick_dark", a, b, h - 0.35, h + 0.1, z1 - 0.7, z1 + 0.1)
        m.box("ca_tile_turquoise", a, b, h - 1.1, h - 0.7, z1, z1 + 0.06)
        m.box("ca_earth", a, b, h - 0.1, h + 0.05, z0 + 0.4, z1 - 0.7)
        niches(m, a + (inset_x[0] if a == x0 else 0.5), b - (inset_x[1] if b == x1 else 0.5), z1, levels, w, step)
    back = gz - deep - 0.9
    if back > z0:
        m.box("ca_brick", gx0, gx1, 0.0, h, z0, back)
        m.box("ca_earth", gx0, gx1, h - 0.1, h + 0.05, z0 + 0.4, back)
    tiled_arch(m, gx0, gx1, back, gz, gh, half, spring, crown, gz, deep)
    m.box("ca_paving", (gx0 + gx1) / 2 - half, (gx0 + gx1) / 2 + half, 0.0, 0.15, gz - deep, gz)


# =============================================================================
# Registan, Samarkand: Ulugh Beg's, Sher-Dor's and Tilla Kari's madrasas
# =============================================================================
#
# Three pieces, each drawn looking out over the square and about the same point, the middle of OSM's relation of the square.

REGISTAN_ID, SHER_DOR_ID, TILLA_KARI_ID = "registan", "registan-sher-dor", "registan-tilla-kari"
TILLA_KARI_1660_ID = "registan-tilla-kari-1660"
REG_LAT, REG_LON = 39.6550036, 66.9759030     # relation 17141748's middle; the plans are drawn about it
UB_HEADING, SD_HEADING, TK_HEADING = 79.0, 259.0, 169.0      # +Z over the square; the madrasas' sides run 79 degrees
# Metres right (real x) and forward (z, towards the square) of that point, from the OSM parts, in each madrasa's own axes.
# Ulugh Beg's, west of the square: 12 m round its courtyard, the front range 15 m.
UB_OUTER, UB_INNER, UB_BACK = (-4.7, 50.1, -133.5, -62.7), (5.6, 39.8, -104.7, -72.8), 12.0
UB_GATE = (8.4, 37.9, -48.3, 31.5, 7.0, 8.0, 12.5, 23.0)
UB_IWANS = {"-x": (((-88.7, 14.3, 20.0, 3.4, 0.2),), ((-89.0, 14.4, 20.0, 1.2, 0.2),)), "+x": (((-88.8, 14.4, 17.0, 3.4, 0.2),), ((-89.0, 14.4, 17.0, 1.2, 0.2),)),
            "-z": (((22.6, 14.4, 17.0, 3.4, 0.2),), ()), "+z": (((22.7, 14.4, 17.0, 3.4, 0.2),), ())}
UB_DOMES = [(44.1, -57.2), (1.5, -57.1)]      # bases 10.3 m square to 17 m; domes 9.4 m across to 20 m
UB_MINARETS = [(50.4, -51.4), (-4.6, -51.3), (49.8, -133.6), (-4.9, -133.3)]     # 3.4 m across, 33 m
UB_SQUARE = (-29.0, 50.5, -48.3, 13.8)        # the paving of the square, up to the other two madrasas
# Sher-Dor's, east of the square, facing Ulugh Beg's.
SD_OUTER, SD_INNER = (-48.0, 10.5, -85.5, -26.5), (-38.3, 0.9, -73.5, -35.4)
SD_GATE = (-34.0, -4.7, -14.1, 32.0, 6.0, 8.0, 12.5, 23.0)
SD_IWANS = {"-x": (((-54.6, 12.4, 15.0, 3.4, 0.2),), ()), "+x": (((-54.4, 12.4, 15.0, 3.4, 0.2),), ()), "-z": (((-18.6, 14.4, 15.0, 3.4, 0.2),), ()),
            "+z": (((-18.7, 14.4, 15.0, 3.4, 0.2),), ())}
SD_DOMES = [(2.1, -21.6), (-41.4, -21.8)]     # 8.5 m across to 24 m
SD_MINARETS = [(9.5, -17.2), (-47.9, -17.5)]  # 2.7 m across, 31 m
# Tilla Kari's, north of the square: 9 m round its courtyard, the front wings 13 m.
TK_OUTER, TK_INNER = (-18.5, 60.0, -102.6, -39.5), (-4.8, 42.5, -92.6, -46.0)
TK_GATE = (6.2, 34.7, -29.2, 30.0, 5.6, 7.6, 11.5, 21.5)
TK_IWANS = {"-x": (((-69.5, 8.8, 15.0, 3.0, 0.2),), ()), "-z": (((19.0, 8.8, 15.0, 3.0, 0.2),), ()), "+x": (((-69.1, 17.8, 15.0, 4.0, 1.2),), ()),
            "+z": (((20.5, 10.0, 17.0, 3.0, 0.2),), ())}
TK_TOWERS = [(-18.2, -30.2), (52.9, -30.2)]   # 2.7 m across, 20 m; set out 1 m to the corners of the front
TK_MOSQUE = [(46.6, 60.0, -78.0, -60.2, 15.0), (46.6, 56.3, -75.2, -63.2, 18.0)]
TK_DOME = (50.9, -69.2)                       # 9.7 m across, drum to 25 m (estimated), dome to 32 m
MADRASA_LEVELS = ((0.4, 4.6), (5.9, 10.1))    # two storeys of cells


def sher_dor_beast(m, x, y, z, s):
    """The beast of the Lion Bearing madrasa: an orange tiger with a sun on its back, after a white deer, on the blue."""
    def fig(mat, pts, lift):
        shape_on(m, mat, z + lift, [(x + s * a, y + b) for a, b in pts])

    ring = [(math.cos(2 * math.pi * i / 10), math.sin(2 * math.pi * i / 10)) for i in range(10)]
    fig("ca_gold", [(0.2 + 1.05 * a, 1.35 + 1.05 * b) for a, b in ring], 0.02)
    fig("ca_tile_white", [(0.2 + 0.6 * a, 1.45 + 0.6 * b) for a, b in ring], 0.04)
    fig("ca_tile_orange", [(-1.5, 0.2), (1.4, 0.0), (1.7, 0.6), (1.3, 1.1), (-1.2, 1.0), (-1.6, 0.7)], 0.06)
    fig("ca_tile_orange", [(-2.3, 0.7), (-1.3, 0.5), (-1.1, 1.3), (-1.7, 1.6), (-2.3, 1.2)], 0.07)
    for a, b in ((-1.9, -1.3), (-1.2, -0.7), (0.6, 1.2), (1.2, 1.8)):
        fig("ca_tile_orange", [(a, -0.9), (a + 0.35, -0.9), (b + 0.2, 0.3), (b - 0.35, 0.3)], 0.05)
    fig("ca_tile_orange", [(1.4, 0.6), (1.7, 0.5), (2.5, 1.7), (2.2, 1.9)], 0.05)


def ulugh_beg_real(m):
    round_court(m, UB_OUTER, UB_INNER, UB_BACK, UB_IWANS, levels=MADRASA_LEVELS, out_levels=((1.2, 8.8),))
    front_range(m, -4.8, 50.5, -62.7, -51.0, 15.0, UB_GATE, ((0.8, 11.8),), 6.0, 12.0, (2.4, 2.4))
    m.box("ca_brick", 13.9, 32.4, 0.0, 24.0, -62.6, -56.2)                 # behind the portal
    for cx, cz in UB_DOMES:
        m.cbox("ca_brick", cx, cz, 10.3, 10.8, 0.0, 17.0)
        m.cbox("ca_brick_dark", cx, cz, 10.5, 11.0, 16.5, 16.9)
        rings(m, "ca_tile_turquoise", cx, cz, ROUND_24, [(17.0, 4.7), (17.8, 4.6), (18.7, 3.95), (19.4, 2.6), (19.85, 1.1), (20.0, 0.0)])
    for cx, cz in UB_MINARETS:
        tiled_minaret(m, cx, cz, 1.7, 33.0)
    x0, x1, z0, z1 = UB_SQUARE
    m.box("ca_paving", x0, x1, 0.0, 0.12, z0, z1)
    for z in range(-42, 13, 6):                                             # its bands of darker stone
        m.box("ca_brick_dark", x0 + 2.0, x1 - 2.0, 0.1, 0.15, z, z + 0.5)


def sher_dor_real(m):
    round_court(m, SD_OUTER, SD_INNER, 12.0, SD_IWANS, levels=MADRASA_LEVELS, out_levels=((1.2, 8.8),))
    front_range(m, -48.3, 10.1, -26.5, -17.1, 15.0, SD_GATE, ((0.8, 11.8),), 6.0, 12.0, (2.2, 2.2))
    m.box("ca_brick", -33.0, -5.5, 0.0, 30.0, -26.3, -20.6)                # behind the portal
    for s in (-1, 1):
        sher_dor_beast(m, (SD_GATE[0] + SD_GATE[1]) / 2 + s * 6.4, 22.2, SD_GATE[2] + 0.05, s)
    for cx, cz in SD_DOMES:
        m.frustum("ca_brick", cx, cz, 4.7, 4.7, 11.0, 15.6, seg=8)
        lettered_drum(m, cx, cz, 3.85, 15.6, 19.0)
        tall_dome(m, cx, cz, 4.25, 19.0, 24.0, RIBS_24)
    for cx, cz in SD_MINARETS:
        tiled_minaret(m, cx, cz, 1.35, 31.0)


def tilla_kari_real(m, dome=True):
    """dome False: the madrasa as it stood until the restoration, the drum of its mosque without the blue dome."""
    round_court(m, TK_OUTER, TK_INNER, 9.0, TK_IWANS, levels=((0.4, 5.6),), out_levels=((1.0, 6.8),))
    front_range(m, -18.5, 53.2, -39.5, -29.9, 13.0, TK_GATE, ((0.6, 5.2), (6.7, 11.0)), 3.0, 4.6, (2.6, 2.6))
    m.box("ca_brick", 14.1, 26.7, 0.0, 24.0, -39.3, -35.0)                 # behind the portal
    for x0, x1, z0, z1, h in TK_MOSQUE:
        m.box("ca_brick", x0, x1, 0.0, h, z0, z1)
        m.box("ca_brick_dark", x0 - 0.1, x1 + 0.1, h - 0.4, h + 0.05, z0 - 0.1, z1 + 0.1)
    cx, cz = TK_DOME
    m.frustum("ca_brick", cx, cz, 5.2, 5.2, 18.0, 19.2, seg=8)
    if dome:
        lettered_drum(m, cx, cz, 4.45, 19.2, 25.0)
        tall_dome(m, cx, cz, 4.85, 25.0, 32.0, RIBS_24)
    else:
        # the drum bare and open, its rim worn, the low inner vault inside it
        rim = [0.0, 0.3, 0.1, -0.5, -0.9, -0.4, 0.2, 0.0, -0.3, 0.1, 0.4, 0.1, -0.2, -0.7, -0.3, 0.2, 0.3, 0.0, -0.4, 0.1, 0.2, -0.1, 0.3, 0.1]
        for i in range(24):
            a, b = 2 * math.pi * i / 24, 2 * math.pi * (i + 1) / 24
            y = 24.0 + rim[i]
            p = [(cx + r * math.cos(t), v, cz + r * math.sin(t)) for v in (19.2, y) for r, t in ((4.45, a), (4.45, b), (3.8, b), (3.8, a))]
            m.solid("ca_brick", p, [(0, 1, 5, 4), (4, 5, 6, 7), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
            if i % 3:
                m.solid("ca_tile_blue", [(cx + r * math.cos(t), v, cz + r * math.sin(t)) for v in (21.0, 22.4) for r, t in ((4.5, a), (4.5, b), (4.4, b), (4.4, a))],
                        [(0, 1, 5, 4), (4, 5, 6, 7), (0, 1, 2, 3)])
        rings(m, "ca_earth", cx, cz, ROUND_24, [(20.4, 3.85), (21.8, 3.3), (22.7, 2.0), (23.1, 0.0)])
    for cx, cz in TK_TOWERS:
        tiled_minaret(m, cx, cz, 1.35, 20.0)


def ensemble_asset(asset_id, name, description, build, at, heading, osm, storeys, jobs, visit):
    lat, lon = origin_at(build, asset_id, at[0], at[1], heading, finish_build=True)

    @landmark(asset_id, name, description, name, dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), storeys=storeys, jobs=jobs)
    def built(m):
        build(m)
        finish(m, asset_id)
    EXTRA[asset_id] = attraction(visit)


def open_visit(points, capacity, stay):
    """The pieces of a site are one attraction: the terms of the piece with the most points, the main one, and the capacities
    added up."""
    return ['kind = "landmark"', f"points = {points}", f"capacity = {capacity}", f"stay = {stay}", "outdoor = true"]


ensemble_asset(
    REGISTAN_ID, "Ulugh Beg Madrasa",
    "The first of the Registan's three madrasas, built by Timur's grandson, the astronomer Ulugh Beg, from 1417 on the west side of the square: "
    "a portal 31.5 m high under a mosaic of stars, four minarets of 33 m and two storeys of cells round a courtyard, with the paving of the square.",
    ulugh_beg_real, (REG_LAT, REG_LON), UB_HEADING, "relation/2437665", 2, 14, open_visit(200, 1000, 60))
ensemble_asset(
    SHER_DOR_ID, "Sher-Dor Madrasa",
    "The lion bearing madrasa, built from 1619 to 1636 on the east side of the Registan as a mirror of Ulugh Beg's: tigers with suns on their "
    "backs over the arch of its portal, two minarets and two ribbed blue domes.",
    sher_dor_real, (REG_LAT, REG_LON), SD_HEADING, "relation/2437666", 2, 13, open_visit(150, 1000, 60))
ensemble_asset(
    TILLA_KARI_ID, "Tilla Kari Madrasa",
    "The gold covered madrasa of 1646 to 1660 on the north side of the Registan, two storeys of arches on either side of its portal, and the city's "
    "Friday mosque in its courtyard, whose blue dome was finished only in the restoration of the 1970s.",
    tilla_kari_real, (REG_LAT, REG_LON), TK_HEADING, "relation/2437664", 2, 13, open_visit(150, 1000, 60))
ensemble_asset(
    TILLA_KARI_1660_ID, "Tilla Kari Madrasa without its dome",
    "The gold covered madrasa on the north side of the Registan as it stood for centuries: the drum of its mosque is open to the sky, for "
    "the great dome that should have crowned it was missing until the restoration of the 1970s.",
    lambda m: tilla_kari_real(m, dome=False), (REG_LAT, REG_LON), TK_HEADING, "relation/2437664", 2, 13, open_visit(150, 1000, 60))

PACK["sites"][REGISTAN_ID] = {
    "name": "Registan", "real_name": "Registan", "main": REGISTAN_ID,
    "description": "Samarkand's old public square, framed on three sides by madrasas: Ulugh Beg's of 1417 to the west, Sher-Dor's facing it, each with "
                   "a portal over 30 m high on the square, and Tilla Kari's to the north, with the blue dome of its mosque.",
    "pieces": [REGISTAN_ID, SHER_DOR_ID, TILLA_KARI_ID], "ground": "pad"}
PACK["stages"][REGISTAN_ID] = {
    "upgrade": 8,                                        # the drum made good and the dome raised over it (estimate)
    "earlier": [{
        "id": "registan-1660", "name": "Registan without its blue dome (1660)", "real_name": "Registan", "main": REGISTAN_ID,
        "description": "The Registan from the completion of its third madrasa in 1660: two madrasas face each other across the square and Tilla "
                       "Kari's closes it to the north, the drum of its mosque without a dome.",
        "pieces": [REGISTAN_ID, SHER_DOR_ID, TILLA_KARI_1660_ID], "ground": "pad", "since": "1660", "price": 155}]}


# =============================================================================
# Po-i-Kalyan, Bukhara: the mosque and the madrasa at the foot of the Kalyan Minaret
# =============================================================================
#
# The minaret (above) is the main piece. OSM's plans are a few degrees off square: each building is drawn square and
# symmetrical about its own axis, on the mean of OSM's lines.

KALYAN_MOSQUE_ID, MIR_ARAB_ID = "kalyan-mosque", "mir-i-arab-madrasa"
KM_HEADING, MA_HEADING = 83.4, 263.4          # they face each other: the mosque looks 83.4 degrees, the madrasa back at it


def kalyan_from(east, north):
    """The point this far from the minaret's axis."""
    return (KAL_LAT + math.degrees(north / 6371000.0), KAL_LON + math.degrees(east / (6371000.0 * math.cos(math.radians(KAL_LAT)))))


KM_AT, MA_AT = kalyan_from(-75.0, 23.5), kalyan_from(64.91, 38.79)
KM_OUTER, KM_INNER = (-40.7, 40.7, -63.8, 63.2), (-21.0, 21.0, -39.4, 39.5)     # relation 5335620; galleries 8 m
KM_IWANS = {"+z": (((0.0, 12.5, 20.0, 4.4, 0.6),), ()), "-z": (((0.0, 17.8, 26.0, 5.0, 2.4),), ()),
            "-x": (((0.7, 9.2, 20.0, 3.0, 0.4),), ((29.8, 8.2, 12.0, 1.8, 1.4), (-28.0, 8.2, 12.0, 1.8, 1.4))),
            "+x": (((0.7, 9.2, 20.0, 3.0, 0.4),), ((29.8, 8.2, 12.0, 1.8, 1.4), (-28.0, 8.2, 12.0, 1.8, 1.4)))}
KM_GATE = (-6.9, 6.9, 67.0, 20.0, 3.6, 4.3, 9.0, 14.6)
KM_DOME = (0.0, -48.45)                       # 12.4 m across, the drum 20 to 28 m, the dome to 38 m (ways 380265324, 804743991)
KM_BAYS = (17, 27)                            # small domes across and along, where nothing else stands


def kalyan_mosque_real(m):
    round_court(m, KM_OUTER, KM_INNER, 8.0, KM_IWANS, levels=((0.15, 6.3),), out_levels=((0.8, 5.6),), w=3.2, step=4.6)
    # the front, a little higher than the galleries behind it
    x0, x1 = KM_OUTER[0], KM_OUTER[1]
    front_range(m, x0, x1, 63.2, 64.6, 10.5, KM_GATE, ((0.8, 8.6),), 4.4, 6.6, (1.0, 1.0))
    m.box("ca_paving", -9.0, 9.0, 0.0, 0.12, 64.6, 67.1)
    # the galleries' little domes, one to a bay: the published 288 less those the portals' and iwans' blocks take
    nx, nz = KM_BAYS
    z0, z1 = -63.6, 62.8
    blocked = [(-23.0, 23.0, -41.4, 41.5), (-10.9, 10.9, -62.0, -39.0), (-8.4, 8.4, 39.0, 46.2), (-26.4, 26.4, -5.8, 7.2), (-9.0, 9.0, 59.0, 65.0)]
    for i in range(nx):
        for k in range(nz):
            x, z = x0 + (x1 - x0) * (i + 0.5) / nx, z0 + (z1 - z0) * (k + 0.5) / nz
            if any(a < x < b and c < z < d for a, b, c, d in blocked):
                continue
            rings(m, "ca_brick", x, z, [1.0] * 7, [(8.0, 1.95), (8.9, 1.62), (9.6, 0.0)])
    # the sanctuary behind the great iwan: two square blocks, an eight-sided stage, the drum and the blue dome
    cx, cz = KM_DOME
    m.box("ca_brick", -8.9, 8.9, 0.0, 13.0, -60.1, -42.6)
    m.box("ca_brick_dark", -9.0, 9.0, 12.6, 13.05, -60.2, -42.6)
    m.box("ca_brick", -7.4, 7.4, 13.0, 20.0, -55.8, -42.6)
    m.frustum("ca_brick", cx, cz, 6.9, 6.9, 20.0, 21.2, seg=8)
    lettered_drum(m, cx, cz, 5.85, 21.2, 28.0, seg=36)
    tall_dome(m, cx, cz, 6.2, 28.0, 38.0, [1.0] * 32)
    # the little pavilion in the courtyard
    m.frustum("ca_paving", 0.0, -28.1, 4.4, 4.4, 0.1, 0.9, seg=8)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.cbox("ca_brick", 2.35 * math.cos(a), -28.1 + 2.35 * math.sin(a), 0.6, 0.6, 0.9, 3.4)
    m.frustum("ca_arch", 0.0, -28.1, 1.9, 1.9, 0.9, 3.4, seg=8)
    m.frustum("ca_brick", 0.0, -28.1, 2.9, 2.9, 3.4, 4.1, seg=8)
    rings(m, "ca_brick", 0.0, -28.1, ROUND_16, [(4.1, 2.3), (4.7, 1.9), (5.1, 0.0)])


MA_OUTER, MA_INNER = (-24.6, 24.6, -34.4, 14.6), (-16.5, 16.5, -26.0, 10.9)     # relation 2002353, 12 m, two storeys
MA_GATE = (-9.5, 9.5, 38.5, 24.0, 6.5, 5.6, 9.5, 17.0)                         # way 804744000
MA_IWANS = {"-z": (((0.0, 9.5, 15.0, 3.2, 0.2),), ()), "+z": (((0.0, 9.5, 15.0, 2.6, 0.2),), ()),
            "-x": (((-7.5, 12.0, 18.0, 3.4, 0.2),), ()), "+x": (((-7.5, 12.0, 18.0, 3.4, 0.2),), ())}
MA_DOMES = [(-16.4, 21.6), (16.4, 21.6)]      # 9 m across, the drums from 12 m, the domes to 24 m (ways 804744001 and 804744002)
MA_TOWERS = [(-24.4, 33.2), (24.4, 33.2), (-24.4, -34.4), (24.4, -34.4)]
MA_SQUARE = (-25.5, 26.5, 33.2, 73.2)         # the paving between the madrasa and the mosque, beside the minaret


def mir_i_arab_real(m):
    round_court(m, MA_OUTER, MA_INNER, 12.0, MA_IWANS, levels=((0.5, 4.8), (6.2, 10.3)), out_levels=((1.2, 8.8),))
    for sx in (-1, 1):                                                      # the courtyard's cut corners
        for z, sz in ((MA_INNER[2], -1), (MA_INNER[3], 1)):
            x = sx * MA_INNER[1]
            poly_prism(m, "ca_brick", [(x, z), (x - sx * 3.6, z), (x, z - sz * 3.6)], 0.0, 12.0)
            d = math.sqrt(0.5)
            c = Turned(m, x - sx * 1.8, z - sz * 1.8, -sx * d, -sz * d)
            for y0, y1 in ((0.5, 4.8), (6.2, 10.3)):
                niche(c, 0.0, 0.0, 2.6, y0, y1)
    front_range(m, -24.6, 24.6, 14.6, 33.2, 12.0, MA_GATE, ((0.5, 5.0), (6.1, 10.2)), 3.6, 4.4, (2.0, 2.0))
    for cx, cz in MA_DOMES:
        m.frustum("ca_brick", cx, cz, 5.4, 5.4, 12.0, 13.4, seg=8)
        lettered_drum(m, cx, cz, 4.25, 13.4, 18.8)
        tall_dome(m, cx, cz, 4.6, 18.8, 24.0, [1.0] * 32)
    for cx, cz in MA_TOWERS:
        rings(m, lambda row, i: "ca_brick" if row != 3 else "ca_tile_blue", cx, cz, ROUND_16,
              [(0.0, 2.2), (4.0, 2.15), (8.0, 2.1), (11.4, 2.05), (12.4, 2.05)])
        rings(m, "ca_brick", cx, cz, ROUND_16, [(12.4, 2.05), (12.7, 2.2), (13.2, 2.2), (13.2, 0.0)])
    x0, x1, z0, z1 = MA_SQUARE
    m.box("ca_paving", x0, x1, 0.0, 0.12, z0, z1)
    for z in range(46, 73, 6):
        m.box("ca_brick_dark", x0 + 2.0, x1 - 2.0, 0.1, 0.15, z, z + 0.5)


ensemble_asset(
    KALYAN_MOSQUE_ID, "Kalyan Mosque",
    "The great Friday mosque of Bukhara, finished in 1515 beside the older minaret: galleries under hundreds of small brick domes round a "
    "courtyard with four iwans, and the blue dome, the Kok Gumbaz, over its sanctuary.",
    kalyan_mosque_real, KM_AT, KM_HEADING, "relation/5335620", 1, 10, open_visit(100, 1500, 40))
ensemble_asset(
    MIR_ARAB_ID, "Mir-i-Arab Madrasa",
    "A madrasa of about 1535 facing the Kalyan Mosque, still teaching: two storeys of arched loggias on either side of a tall portal, and two "
    "blue domes on lettered drums behind them. Its courtyard is closed to visitors.",
    mir_i_arab_real, MA_AT, MA_HEADING, "relation/2002353", 2, 20, ["none = true"])

PACK["sites"][KALYAN_ID] = {
    "name": "Po-i-Kalyan", "real_name": "Po-i-Kalyan", "main": KALYAN_ID,
    "description": "The heart of old Bukhara, the square at the foot of the great minaret of 1127: the Kalyan Mosque of 1515 with its courtyard and "
                   "blue dome on one side, the Mir-i-Arab Madrasa of about 1535 with its two domes on the other.",
    "pieces": [KALYAN_ID, KALYAN_MOSQUE_ID, MIR_ARAB_ID], "ground": "pad"}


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
