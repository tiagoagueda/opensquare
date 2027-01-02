#!/usr/bin/env python3
"""Generates the base game's landmarks of Spain.

    python3 Tools/assets/landmarks_spain.py [--list]

core.landmarks-spain: unique landmarks that stand for real structures in
Spain, each placeable once per map ([landmark] unique) and carrying its
real-world position ([location]), so a map made from that place puts it where
it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 3, 4, 35, 36, 53, 54, 69, 82, 83
and 96). One generator per kind of structure, as in landmarks_portugal.py and
landmarks_uk.py; the models are original and stylised, true to the scale of
the figures below, never traced from drawings or photographs.

Figures and where they come from (Wikipedia's articles on each structure and
the OpenStreetMap outlines, read on 6 December 2026; a figure marked "memory"
is from memory and approximate):

- Torre de Collserola, Barcelona (Norman Foster, 1992): 288.4 m to the top of
  the antenna, a concrete shaft 4.5 m across narrowing to 3 m where it carries
  the radio mast, a pod of 13 floors hung from three steel trusses whose top is
  152 m up (the tenth floor is the public viewing floor), a telescoping mast
  2.7 m to 0.7 m across, upper guys of three sets of seven aramid cables. The
  OSM outline (relation 20725097) is a ring 31 m across, taken for the base
  building's radius. Stylised: the pod's lower floor (100 m), the pod's radius
  (11 m), the mast's sections, where the guys end and the base building's
  height are not in the sources.
- Torrespaña, "El Pirulí", Madrid (Emilio Fernández Rodríguez, 1982): 220 m of
  reinforced concrete shaft, 231 m with the antenna (Wikipedia gives 232 m;
  docs/LANDMARKS.md says 231 m, kept), eight floors in the head. The OSM
  outline (way 309746187, tagged as a studio) is a circle 24 m across: the
  round base building. Stylised: the shaft's width, the head's profile (a
  drum swelling out of the shaft about 165 m up, as the nickname says) and
  its height.
- Torre Glòries (formerly Agbar), Barcelona (Jean Nouvel, 2005): 144.4 m, 39 m
  across, two concentric oval concrete cylinders, a facade of painted metal
  strips and glass, the viewing floor ("Mirador") on the 30th floor at 125 m.
  The OSM outline (way 44213122) is an oval 40.0 m by 37.1 m, its long axis
  bearing 91.6 degrees, drawn here with the long axis along the model's X. The
  profile (a bullet: radius times the square root of one minus (y/H)^3), the
  colour fade from blue to red and the dome are stylised.
- Torre de Hércules, A Coruña: 55 m, 34 m of surviving Roman masonry (a
  lighthouse of the 1st or 2nd century, the oldest working one) and 21 m added
  in the restoration of the 18th century (the fourth storey and the lantern).
  The OSM outline (way 255916025) is a square 12.7 m a side, its sides bearing
  59.1 and 149.1 degrees. The storeys' setbacks (memory), the octagonal fourth
  storey and the lantern are stylised; the spiral ramp that once wound round
  the Roman core (its outline is visible on the walls) is drawn as four
  sloping bands.
- Aqueduct of Segovia (Roman, about 1st century AD): 28.5 m high including
  nearly 6 m of foundations, 167 arches of granite blocks without mortar, in
  the city 75 single and 44 double arches (two levels) and four single arches
  more; piers 1.8 by 2.5 m at the top and 2.4 by 3 m at the base, upper
  arches 5.1 m wide. The model draws the 44 double arches (pitch 7.0 m: the
  308 m of straight arcade in the OSM outline, relation 18134148, between the
  two bends), four single arches beyond its north-west end and eight beyond
  its south-east end, where the aqueduct turns 53.4 degrees to the left
  (bearing 148.3 to 94.8 degrees). The 6 m of foundations are drawn under the
  ground (y below 0), so the model is 22.5 m above its ground. The arch
  heights, the tiers' levels (lower arches from 8.5 m, upper from 17.3 m,
  channel at 22.5 m), the arches' faceted shape and the rising ground at the
  ends (drawn as gravel banks, since the game's ground is flat there) are
  stylised.
- Puente del Alamillo, Seville (Santiago Calatrava, 1992): 250 m long, a main
  span of 200 m, a single pylon (142 m, per docs/LANDMARKS.md; Wikipedia says
  140 m) leaning back 32 degrees from the vertical, away from the span, 13
  pairs of cables to the hexagonal spine at the middle of the deck, which the
  road runs either side of. The OSM outline (way 453809114) gives the deck's
  line (bearing 90.8 degrees) and its ends: the east end is 137.2 m from the
  outline's middle, which is where the origin stands, the west end 137.2 m the
  other way. Rechecked against the OSM geometry on 8 December 2026 (distances
  east of the origin along the deck's line): the road decks (ways 31828385,
  311743582, 311743595, bridge=yes) run from -117.4 to 136.4, 253.8 m (the
  sources' 250 m); west of them the outline narrows to the pylon's pedestal,
  from -137.2 to -104, between the two carriageways, and the walk on the spine
  (way 332163730) leaves it at -104; the river (way 60741751) runs from -69.1
  to 86.1. So the pylon stands on the west bank at the deck's west end: its
  foot is placed at -110 (between the road decks' end and the walk's start,
  an estimate within 7 m), and the 200 m main span reaches 90, just past the
  east bank, with the last 46 m on land to the east abutment. (The model of
  6 December put the foot at -62.8, 6 m into the river: corrected.) A model
  +Z runs east to the city. Levels: OSM gives none. The EU-DEM (25 m, read
  through OpenTopoData) puts the ground at 9.1 m above the sea at the deck's
  west end and 6.5 m at its east end, the water at 2.4 m; the pylon's foot
  stands at 9 m (that figure). The road's level, 12 m above the sea and
  level, is worked out from the ground (rechecked 8 December 2026): no
  published source gives the deck's height or a navigation clearance (the
  Spanish Wikipedia's "gálibo 140 m" is the pylon's height), so it is taken
  from the approaches, where the road comes down to grade on embankments:
  the EU-DEM reads 11.0 to 11.5 m from 250 to 175 m west of the origin and
  12.3 to 12.5 m from 300 to 325 m east of it (SRTM 13 to 14 m there, with
  the roofs and trees). The deck's own ends read lower (9.1 and 6.5 m), as
  the DEM's 25 m cells there are half water and half embankment. With the
  water at 2.4 m, the spine's underside (9 m) is 6.6 m above it. The deck's width (31 m, measured on
  the outline), the spine's depth, the cable fan and the pylon's section are
  stylised. The road is OSM's (ways 31828385 and 311743582): the A-8083,
  three lanes each way, maxspeed 60. The public walk on the spine's top
  (way 332163730, a cycleway with foot designated, "Paseo Puente del
  Alamillo") is a path deck, core.shared-path (walking and cycling), from -104.4 to 86.7, 1.6 m
  above the road.

- Sagrada Familia, Barcelona (Antoni Gaudi, 1882 on; read 6 December 2026 from Wikipedia's English and Spanish
  articles, sagradafamilia.org and the news of 20 February 2026): the state of 2026. The Tower of Jesus Christ was
  crowned with its cross on 20 February 2026 and stands 172.5 m (the 17 m cross is 13.5 m wide, on a pinnacle 29 m
  tall), the tallest church in the world; the tower of the Virgin Mary (138 m, the star of 12 points 7 m across, 2021)
  and the four Evangelists' towers (135 m, 22.5 m terminals) are built; so are the eight apostles' towers of the
  Nativity (98.4 m outer, 107 m inner) and Passion facades (107.4 m outer, 112.2 m inner); the western sacristy
  (2011 to 2016, 18 by 18 m planned, 35 m planned: drawn 20 m square and 30 m). NOT built and not drawn: the Glory
  facade and its four towers (112.2 and 120 m), planned; the nave ends in a plain wall where its steps and narthex
  will be. The nave is 90 m long and 45 m wide in five aisles (7.5, 7.5, 15, 7.5, 7.5 m), the vaults 45 m (nave), 30 m
  (aisles) and 60 m (crossing); the transept 60 by 30 m in three aisles; a module of 7.5 m. The OSM outline
  (relation 9194723) fixes the footprint (84 by 108 m with the facades, axis 44.5 degrees) and the 20 m sacristy. The
  Nativity facade faces north-east and the Passion facade south-west, the Glory facade (planned) south-east, on the
  street grid at 44.5 degrees. Stylised or from memory: the exterior roof levels (nave 47, aisles 36 and 30 m), the
  tower shafts' profiles (their radii, the louvre bands and ceramic crowns), the Jesus tower's profile (radius 8.6 m
  at the foot is a guess), the portals' gables, the Passion canopy's leaning piers, the heptagonal apse and its
  eight buttress spires (50 m, per the Spanish article), where the five towers over the crossing and the apse stand.
  Four stages (#1667), all from the one builder (sagrada_real's `state`):
  `sagrada-familia-1930`, the Nativity facade with its four towers (Saint Barnabas 1925, the other three 1930: ca.wikipedia.org, "Temple
  Expiatori de la Sagrada Familia") and the walls of the apse over the crypt, open to the sky, on an empty plot; `sagrada-familia-1976`,
  with the Passion facade and its four towers (finished in 1976: the English, Catalan and Spanish articles) and still nothing between
  the two; `sagrada-familia-2010`, with the nave, the transept and the apse roofed (covered in 2010 and consecrated by Benedict XVI on
  7 November 2010: en.wikipedia.org/wiki/Sagrada_Familia); and today's, since the last arm of the cross went up on 20 February 2026
  (vaticannews.va, archdaily.com). Left out: the towers of the Virgin (November 2021) and the Evangelists (2022 and 2023), which came one by
  one between the last two. Stylised in the earlier stages: the apse's open wall (22 m, a window and a gable a side), the yard, its
  hoarding, sheds and piles of stone, the drum of the Virgin's tower at 70 m and the two cranes of 2010; the school (Gaudi's of 1909,
  20 by 10 m and 5 m high with a waved roof, on the ground of the Glory facade until 2002: es.wikipedia) stands where I judged.
  Nothing of 1900 to 1930 is a stage: a crypt and a facade growing. Their visitors and tickets are estimates.
- Seville Cathedral and the Giralda (the cathedral built 1401 to 1528 on the mosque; Wikipedia read 6 December 2026,
  the cathedral's own website for the visit): the Gothic body 126 m by 76 m, five aisles and rows of chapels, 80
  chapels in all, the central nave about 36 m (40 m at the crossing); the Giralda 104 m to the Giraldillo (Wikipedia
  gives 104.5 m; docs/LANDMARKS.md 104), its Almohad shaft 50.51 m, 13.6 m a side at the foot, the Giraldillo 4 m, the
  belfry added in 1558 to 1568 by Hernan Ruiz. The OSM relation 5641600 outlines the cathedral and the Patio de los
  Naranjos together (162 by 147 m, rotated 5.3 degrees: the nave's axis bears 84.7 degrees) and the way 310065910 the
  tower (14 m square, 25 m north and 55 m east of the cathedral's point). The altar and the Capilla Real are at the east end
  and the main facade (the Puerta de la Asuncion) faces west, so the heading is 264.7 degrees. Stylised or from memory:
  the widths of the aisles, the roof levels (aisles 28 and 22 m, chapels 14 m), the cimborrio (about 56 m, memory), the
  buttresses, the west portals' size, the Capilla Real and the sacristies' domes, the Patio's galleries and orange
  trees (a grid of 24 trees), the heights of the Giralda's belfry stages, lantern and dome (50.5 m to the cornice, then
  to 71, 79, 89, 98 and 100.5 m: set so that the total is 104 m). Two pieces (#1682): the cathedral with the Patio de los Naranjos,
  which keeps the id, and the Giralda (`seville-giralda`, OSM way 310065910); together they are the one model they
  were. The 8,000 visitors a day are shared 6,000 and 2,000 and the 120 jobs 105 and 15 (estimates): one ticket has both, and each piece gives it.
- Alhambra, Granada (Nasrid, 13th and 14th centuries; Charles V's palace from 1527; Wikipedia read 6 December 2026):
  about 740 m by 200 m (the OSM outline, way 92528618, measures 745 by 256 m with its bastions), 142,000 square metres,
  on a hill whose long axis runs west-north-west to east-south-east (bearing 115.8 degrees). The model draws, in one
  complex on level ground (the hill is the map's own terrain): (a) the wall circuit from the OSM outline, simplified
  to 68 points, 9 m high and 2.4 m thick with merlons, its towers where the outline has small bumps (15 m, 7 m square:
  stylised, the real towers' sizes and number are not given); (b) the Alcazaba at the west end (OSM way 26935518,
  walls 13 m: memory), with the Torre de la Vela (16 m a side, 26.8 m, a Spanish academic article), the Torre del
  Homenaje (26 m, base 12.1 by 10.5 m, Wikipedia) and its ruined military quarter; (c) the Nasrid Palaces (OSM way
  279110939): the Mexuar, the Comares block round the Court of the Myrtles (36.6 by 23.5 m with a pool 34 by 7 m), the
  Comares tower (16 m a side, 45 m, Wikipedia) and the Palace of the Lions (a court of about 28 by 16 m: memory) as
  blocks of 7 to 10 m with low roofs (the palaces' heights and layout are stylised, their positions are inside the OSM
  outline); (d) the Palace of Charles V (OSM relation 2640220, a square 63 m a side, 17 m high, turned 15 degrees
  from the hill's axes as the outline is, a round court I took as 30 m across with two storeys of 24 columns each:
  memory); (e) the Partal and the upper Alhambra, on OSM's footprints read 25 December 2026: the Partal's portico, its tower, the Torre de
  las Damas, and its pool, the church of Santa Maria (1581 to 1618), the convent of San Francisco (1495, the Parador), the houses of the Calle
  Real, the Puerta del Vino, the hedged gardens, paths, pools, the trees OSM has and more for its wood and its row of cypresses; storeys
  from OSM's tags where given, the other heights estimated. NOT drawn: the Generalife (OSM way 196490785): it stands outside the walls beyond
  a ravine, on ground about 787 to 791 m high with 757 to 759 m between (Copernicus DEM, open-meteo.com, read 25 December 2026), so the hill's
  one level of 776.2 m would sink it 11 to 15 m and fill the ravine; the gates but the Puerta del Vino; what is inside the courts
  but their columns and pools.
  Five pieces (#1682), each at its own place: the Nasrid Palaces, which keep the id and the ticket, the Alcazaba, the palace of
  Charles V, drawn in its own axes (its front, the west one, bears 281.0 degrees: the OSM square's sides), the Partal with the upper
  Alhambra, and the walls and towers. The 6,600 visitors a day are shared 2,800, 1,500, 1,200 and 1,100 and the 360 jobs 150, 60, 70, 60 and
  20 (estimates); the one ticket is on each piece it opens; the palace of Charles V, with its museum, is free to enter (memory).
- Guggenheim Museum Bilbao (Frank Gehry, 1997; the museum's pages and Wikipedia read 6 December 2026): 24,000 square
  metres of floor, 11,000 of galleries, 19 galleries, the longest 130 by 30 m, the atrium 55 m high (the museum's own
  page; others say 45 m), titanium (about 33,000 plates), limestone and glass. The OSM way 118499485 outlines the
  footprint (199 by 153 m, its sides at 62.7 and 152.7 degrees; its extent along the river, a from -54 to 145 m and
  across it from -88 to 63 m, is the envelope of the model). RIGHTS: the building is Gehry's work under copyright
  (docs/LANDMARKS.md, Rights, marks it with a dagger; Spain's freedom of panorama covers permanent works in public
  places, but its owner must still check it before release). What keeps the model stylised: no curved or twisted
  sheet at all, only straight-edged blocks (convex prisms) of equal-looking titanium-grey, limestone and glass; the
  masses, their heights (the atrium's 55 m and the 130 by 30 m gallery apart), their turns and slopes are invented
  and do not repeat the arrangement of the building's wings, tower, ship's prow or the flower atrium's petals (an
  eight-sided drum with a crown). The Puppy, Maman, Tall Tree and the other artworks are works of their own and
  are not modelled. The front (+Z) is the city side, where the entrance is (the entrance is below the street on
  the Iparraguirre side, a long way from the river), at a right angle to the long axis along the Nervion.

The transmitters' services follow landmarks_portugal.py: ranges are game-design
values for open ground that the game cuts to the radio horizon, and the number
of TV multiplexes (6), radio stations (15) and mobile operators (4) are estimates for Spain; the antenna heights are the
mast's tops less a few metres. Opening hours and tickets of the attractions
(Collserola 11:00-18:00, EUR 6; Glòries 10:00-20:00, EUR 15; the Tower of
Hercules 10:00-18:00, EUR 3) are estimates too, not read from the operators'
pages.

Heading of the church, historic and modern landmarks: the Sagrada Familia's is the street grid's 44.5 degrees plus 90, +Z
along the nave towards the Glory facade (134.5; the Nativity facade is then to its left, the Passion facade to
its right, the apse behind); the cathedral of Seville's is its main front's, facing west (264.7, from the nave's axis
bearing 84.7); the Alhambra's is the long axis of its hill (115.8) with the Alcazaba behind; the Guggenheim's is the
city side, at a right angle to the museum's long axis (152.7).

Heading: heading_deg is where the model's front (+Z) faces, clockwise from
north. For the Segovia aqueduct and the Alamillo it is the bearing of their
long axes, with the model's +Z running along them (the bend then lies to the
left of +Z, towards -X, as the aqueduct runs); for the Glòries its long axis
is the model's X, so +Z faces 1.6 degrees (91.6 minus 90); for the Tower of
Hercules it follows the square's side; for the round towers it is north.

X mirror: the game negates glTF's X (docs/ASSETS.md). The aqueduct's bend is
the one asymmetric shape here: it is drawn in real axes (+X a right angle
clockwise from +Z) and mirrored before writing, as landmarks_portugal.py does
for the Ponte 25 de Abril; its [clearance] points are mirrored with it. The
model is then moved so the middle of its bounds is on its origin (as the game
asks of every model), which puts that origin 21 m or so off the aqueduct's
line: the [location] is the middle of the OSM line's straight run moved by
the same offset, along and across the heading. Everything else but the four landmarks above is symmetric
about its own centre line. Those four (all asymmetric: the Giralda at a corner, the Sagrada Familia's two facades,
the irregular Alhambra and Guggenheim) are drawn in real axes about the OSM object's point and mirrored by
to_game_axes (also their beacon), then moved so that the middle of their bounds is on their origin; their [location]
is that point moved by the same offset (origin_at). Not verified: the exact orientation of a few details; each
model was looked at from three sides in a WebGL view with X mirrored back.

Original work, MIT like the rest of the repository. Writes
Assets/StreamingAssets/Packages/core.landmarks-spain/ the same way as
europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh, _cross, _norm, _sub  # noqa: E402
from landmark_kit import Kit, coord, game_origin, mirror_x, move, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-spain"
PACK = dict(
    name="Spanish landmarks",
    description="Unique landmarks of Spain at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Spain, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Extra asset.toml tables per asset id (after [lights]) and the lights themselves.
LIGHTS = {}
EXTRA = {}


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


def banded(m, cx, cz, y0, y1, r, bands, seg=12):
    """A cylinder in alternate aviation red and white bands, red at both ends."""
    for k in range(bands):
        ya = y0 + (y1 - y0) * k / bands
        yb = y0 + (y1 - y0) * (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "trim_white", cx, cz, r, r, ya, yb, seg=seg)


def dishes(m, y, r, count, size, start=0.3):
    """Microwave link dishes (drums with a white radome face) around a radius at height y."""
    for i in range(count):
        a = start + 2 * math.pi * i / count
        ca, sa = math.cos(a), math.sin(a)
        m.tube("paint_grey", (r * ca, y, r * sa), ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), size / 2 * 0.95, size / 2, seg=10)
        m.tube("trim_white", ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), ((r + size * 0.5) * ca, y, (r + size * 0.5) * sa),
               size / 2, size / 2 * 0.9, seg=10)


# =============================================================================
# Torre de Collserola
# =============================================================================

COLLSEROLA_ID = "torre-de-collserola"
COLLSEROLA_H = 288.4
POD_BOTTOM, POD_TOP = 100.0, 152.0


@landmark(
    COLLSEROLA_ID, "Collserola Tower",
    "Barcelona's communications tower on the Collserola ridge, by Norman Foster for the 1992 Olympics: a slim concrete shaft "
    "carrying a pod of 13 floors hung from three steel trusses, with a viewing floor open to visitors, and above it a "
    "telescoping mast held by guys to 288 m. It broadcasts digital TV and radio to Barcelona and carries mobile and microwave links.",
    "Torre de Collserola",
    dict(latitude=41.4172598, longitude=2.1142642, heading_deg=0.0, osm="relation/20725097"),
    broadcast=dict(antenna_height_m=280.0, tv_range_km=70.0, tv_channels=6,
                   radio_range_km=80.0, radio_stations=15, mobile_range_km=6.0, mobile_operators=4),
    storeys=13, jobs=20, basement_levels=1, depth_m=8.0)
def collserola(m):
    # The base building, 31 m across as the OSM ring, and the shaft rising from it.
    m.frustum("concrete_light", 0, 0, 15.5, 15.5, 0.0, 6.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 15.8, 15.8, 6.0, 6.6, seg=16)
    m.frustum("glass", 0, 0, 15.55, 15.55, 1.2, 4.2, seg=16)
    m.frustum("concrete", 0, 0, 2.25, 1.5, 0.0, POD_TOP, seg=12)
    # The three steel trusses the pod hangs from, and the pod's 13 floors (slab and glazing each).
    for i in range(3):
        a = 2 * math.pi * i / 3 + 0.5
        m.beam("steel", (2.0 * math.cos(a), POD_BOTTOM - 4.0, 2.0 * math.sin(a)), (10.5 * math.cos(a), POD_BOTTOM + 1.0, 10.5 * math.sin(a)), 0.7)
    floor = (POD_TOP - POD_BOTTOM) / 13
    for k in range(13):
        y0 = POD_BOTTOM + k * floor
        m.frustum("concrete_dark", 0, 0, 11.0, 11.0, y0, y0 + 1.1, seg=10)
        m.frustum("glass", 0, 0, 10.95, 10.95, y0 + 1.1, y0 + floor, seg=10)
    m.frustum("concrete_dark", 0, 0, 11.4, 11.4, POD_TOP, POD_TOP + 0.8, seg=10)
    # The mast: sections telescoping from 2.7 m to 0.7 m across, steel, then red and white bands.
    for y0, y1, r in ((POD_TOP + 0.8, 185.0, 1.35), (185.0, 215.0, 1.0), (215.0, 240.0, 0.75)):
        m.frustum("steel", 0, 0, r, r, y0, y1, seg=8)
    banded(m, 0, 0, 240.0, 280.0, 0.55, 4, seg=8)
    m.frustum("steel", 0, 0, 0.35, 0.0, 280.0, COLLSEROLA_H, seg=6)
    for y in (200.0, 236.0):
        m.frustum("concrete_dark", 0, 0, 2.2, 2.2, y, y + 0.5, seg=10)
    dishes(m, 195.0, 1.1, 3, 2.0)
    # The upper guys, three sets, from the mast to the rim of the pod.
    for i in range(3):
        a = 2 * math.pi * i / 3 + 1.0
        m.beam("steel", (0.9 * math.cos(a), 236.0, 0.9 * math.sin(a)), (11.0 * math.cos(a), POD_TOP + 0.8, 11.0 * math.sin(a)), 0.3)
        beacon(COLLSEROLA_ID, m, 10.5 * math.cos(a), POD_TOP + 0.8, 10.5 * math.sin(a))
    beacon(COLLSEROLA_ID, m, 0.0, 236.5, 0.0)
    beacon(COLLSEROLA_ID, m, 0.0, COLLSEROLA_H - 1.0, 0.0)


# The viewing floor (the 10th) and the pod, open to visitors; hours and ticket estimated.
EXTRA[COLLSEROLA_ID] = "\n".join([
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 800",
    "open = 11",
    "close = 18",
    'days = "daily"',
    "ticket = 6",
    "stay = 60",
    "outdoor = false",
    "",
])


# =============================================================================
# Torrespaña ("El Pirulí")
# =============================================================================

PIRULI_ID = "torrespana-el-piruli"
PIRULI_H = 231.0


@landmark(
    PIRULI_ID, "Torrespaña (El Pirulí)",
    "Madrid's television tower in the Salamanca district, 1982: a concrete shaft 220 m high swelling into a drum of eight floors "
    "near its top, like the lollipop that gave it its nickname, and a steel antenna above. It broadcasts digital TV and radio "
    "to Madrid and carries mobile and microwave links. It is closed to visitors.",
    "Torrespaña",
    dict(latitude=40.4205164, longitude=-3.664196, heading_deg=0.0, osm="way/309746187"),
    broadcast=dict(antenna_height_m=226.0, tv_range_km=65.0, tv_channels=6,
                   radio_range_km=75.0, radio_stations=15, mobile_range_km=6.0, mobile_operators=4),
    storeys=8, jobs=40, basement_levels=1, depth_m=8.0)
def piruli(m):
    # The round base building (24 m, the OSM outline) and the shaft from it.
    m.frustum("concrete_light", 0, 0, 12.0, 12.0, 0.0, 9.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 12.3, 12.3, 9.0, 9.6, seg=16)
    m.frustum("window", 0, 0, 12.05, 12.05, 2.0, 6.5, seg=16)
    m.frustum("concrete", 0, 0, 5.0, 3.4, 9.6, 165.0, seg=12)
    # The head: a cone swelling out of the shaft, the drum of eight floors, then in again to the antenna.
    m.frustum("concrete", 0, 0, 3.4, 9.5, 165.0, 173.0, seg=14)
    m.frustum("concrete_dark", 0, 0, 9.8, 9.8, 173.0, 174.0, seg=14)
    floor = (203.0 - 174.0) / 8
    for k in range(8):
        y0 = 174.0 + k * floor
        m.frustum("concrete_light", 0, 0, 9.6, 9.6, y0, y0 + 0.9, seg=14)
        m.frustum("glass", 0, 0, 9.55, 9.55, y0 + 0.9, y0 + floor, seg=14)
    m.frustum("concrete_dark", 0, 0, 9.8, 9.8, 203.0, 204.0, seg=14)
    m.frustum("concrete", 0, 0, 9.5, 3.4, 204.0, 213.0, seg=14)
    m.frustum("concrete", 0, 0, 3.4, 3.0, 213.0, 220.0, seg=12)
    dishes(m, 168.0, 4.2, 4, 2.4)
    # The antenna: a steel mast with its red and white bands.
    banded(m, 0, 0, 220.0, 229.0, 0.6, 3, seg=8)
    m.frustum("steel", 0, 0, 0.12, 0.0, 229.0, PIRULI_H, seg=6)
    beacon(PIRULI_ID, m, 0.0, 227.5, 0.0)
    for a in (0.4, 0.4 + math.pi):
        beacon(PIRULI_ID, m, 9.0 * math.cos(a), 204.0, 9.0 * math.sin(a))


EXTRA[PIRULI_ID] = "\n".join([
    "[attraction]",
    "none = true",
    "",
])


# =============================================================================
# Torre Glòries
# =============================================================================

GLORIES_ID = "torre-glories"
GLORIES_H = 144.4
RX, RZ = 20.0, 18.55         # the oval, long axis along the model's X (OSM: 40.0 by 37.1 m)
RINGS = 15
PITCH = 9.0


def bullet(y):
    """The tower's radius at height y as a share of its largest: a bullet."""
    return math.sqrt(max(0.0, 1.0 - (y / GLORIES_H) ** 3))


FADE = ["blue_paint"] * 4 + ["paint_teal"] * 3 + ["paint_silver"] * 3 + ["paint_orange"] * 3 + ["red_paint"] * 2


@landmark(
    GLORIES_ID, "Glòries Tower",
    "Barcelona's bullet-shaped office tower by Jean Nouvel, 2005, 144 m tall: two oval concrete cylinders clad in painted "
    "metal strips and glass that fade from blue to red, with a viewing floor 125 m up under a glass dome.",
    "Torre Glòries",
    dict(latitude=41.4035197, longitude=2.1895204, heading_deg=1.6, osm="way/44213122"),
    storeys=34, jobs=800, basement_levels=4, depth_m=16.0)
def glories(m):
    for k in range(RINGS):
        y0 = k * PITCH
        y1 = y0 + 7.5
        s0, s1 = bullet(y0), bullet(y1)
        m.frustum(FADE[k], 0, 0, RX * s0, RX * s1, y0, y1, seg=16, rz0=RZ * s0, rz1=RZ * s1)
        s2 = bullet(y0 + PITCH)
        m.frustum("glass", 0, 0, RX * s1, RX * s2, y1, y0 + PITCH, seg=16, rz0=RZ * s1, rz1=RZ * s2)
    top = RINGS * PITCH
    s0, s1 = bullet(top), bullet(GLORIES_H - 1.0)
    m.frustum("glass", 0, 0, RX * s0, RX * s1, top, GLORIES_H - 1.0, seg=16, rz0=RZ * s0, rz1=RZ * s1)
    beacon(GLORIES_ID, m, 0.0, GLORIES_H - 1.0, 0.0)
    # The entrance and its canopy on the Carrer de Badajoz side.
    m.box("concrete_dark", -6.0, 6.0, 0.0, 0.4, RZ - 1.0, RZ + 6.5)
    m.box("concrete_light", -6.0, 6.0, 3.6, 4.0, RZ - 1.0, RZ + 6.5)
    for x in (-5.5, 5.5):
        m.box("steel", x - 0.15, x + 0.15, 0.4, 3.6, RZ + 6.0, RZ + 6.3)


EXTRA[GLORIES_ID] = "\n".join([
    # The Mirador on the 30th floor, 125 m up; hours and ticket estimated.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 1500",
    "open = 10",
    "close = 20",
    'days = "daily"',
    "ticket = 15",
    "stay = 60",
    "outdoor = false",
    "",
])


# =============================================================================
# Torre de Hércules
# =============================================================================

HERCULES_ID = "torre-de-hercules"
HERCULES_H = 55.0
SQ = 12.7                    # the OSM square


@landmark(
    HERCULES_ID, "Tower of Hercules",
    "The Roman lighthouse of A Coruña, 55 m on its rock above the Atlantic: the oldest lighthouse still working, a square tower "
    "of 34 m of Roman masonry with the fourth storey and lantern added in the 18th century. A World Heritage site, open to visitors.",
    "Torre de Hércules",
    dict(latitude=43.3859355, longitude=-8.406519, heading_deg=59.1, osm="way/255916025"),
    storeys=4, jobs=12, basement_levels=0, depth_m=4.0)
def hercules(m):
    m.cbox("concrete", 0, 0, SQ + 0.8, SQ + 0.8, 0.0, 1.2)                      # the plinth
    storeys = ((0.0, 12.0, SQ), (12.0, 23.0, SQ - 1.4), (23.0, 34.0, SQ - 2.6))   # the Roman three
    for y0, y1, w in storeys:
        m.cbox("render_grey", 0, 0, w, w, y0 if y0 else 1.2, y1)
        m.cbox("concrete_dark", 0, 0, w + 0.4, w + 0.4, y1 - 0.4, y1)             # the cornice
        for side in ("front", "back", "left", "right"):
            m.windows("window", side, w / 2, w / 2, [y0 + 4.5 if y0 else 6.0], 1.0, 2.0, 3.2, margin=2.5)
    m.facade_box("door", "front", SQ / 2, SQ / 2, -1.0, 1.0, 1.2, 4.2, 0.1)
    # The old spiral ramp's outline: a sloping band up each face of the Roman core, 8.5 m a face.
    for k, (sx, sz, ex, ez, half) in enumerate(((-1, -1, 1, -1, 6.35), (1, -1, 1, 1, 5.65), (1, 1, -1, 1, 5.65), (-1, 1, -1, -1, 5.05))):
        d = half + 0.06
        m.beam("render_ochre", (sx * d, 1.2 + k * 8.5, sz * d), (ex * d, 9.7 + k * 8.5, ez * d), 0.7)
    # The 18th-century fourth storey, an octagon, then its cornice, the lantern and its roof.
    m.frustum("render_grey", 0, 0, 4.9, 4.6, 34.0, 46.0, seg=8)
    m.frustum("concrete_dark", 0, 0, 5.4, 5.4, 46.0, 47.0, seg=8)
    for sx, sz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        cx, cz = 4.3 * sx, 4.3 * sz
        hx, hz = (0.07, 0.5) if sx else (0.5, 0.07)
        m.box("window", cx - hx, cx + hx, 38.0, 41.0, cz - hz, cz + hz)
    m.frustum("glass", 0, 0, 2.3, 2.3, 47.0, 51.0, seg=8)
    m.frustum("slate", 0, 0, 3.0, 0.15, 51.0, 54.0, seg=8)
    m.frustum("iron", 0, 0, 0.12, 0.0, 54.0, HERCULES_H, seg=6)
    LIGHTS.setdefault(HERCULES_ID, []).append(("warm", 0.0, 49.0, 0.0))


EXTRA[HERCULES_ID] = "\n".join([
    # Open to visitors (the tower and its viewpoint); hours and ticket estimated.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 1500",
    "open = 10",
    "close = 18",
    'days = "daily"',
    "ticket = 3",
    "stay = 60",
    "outdoor = true",
    "",
])


# =============================================================================
# Aqueduct of Segovia
# =============================================================================

AQUEDUCT_ID = "aqueduct-of-segovia"
PITCH_A = 7.0                # between the piers
DOUBLE = 44                  # the double arches
HALF_RUN = DOUBLE * PITCH_A / 2
NW_SINGLES, SE_SINGLES = 4, 8
BEND = -53.4                 # degrees, bearing 148.3 to 94.8
FOUNDATION = -6.0
LOW_PIER, UP_PIER = 2.4, 1.9
LOW_T, UP_T = 3.0, 2.5       # across
LOW_SPRING, LOW_TOP = 8.5, 13.0
UP_SPRING, UP_TOP = 17.3, 21.2
CHANNEL_TOP = 22.5
LOW_R, UP_R = (PITCH_A - LOW_PIER) / 2, (PITCH_A - UP_PIER) / 2
AQ_HEADING = 148.3
AQ_MID = (40.9476441, -4.1176218)     # the middle of the OSM line's straight run (relation 18134148)
DIR = (math.sin(math.radians(BEND)), math.cos(math.radians(BEND)))


def prism(m, mat, o, d, poly, t0, t1):
    """A convex prism: poly is its profile as (u along d, y) corners in order, t0..t1 across, in a frame at o
    (x, z) with direction d; across t is to the right of d."""
    n = (d[1], -d[0])
    pts = [(o[0] + d[0] * u + n[0] * t, y, o[1] + d[1] * u + n[1] * t) for t in (t0, t1) for u, y in poly]
    k = len(poly)
    m.solid(mat, pts, [tuple(range(k)), tuple(range(k, 2 * k))] + [(i, (i + 1) % k, k + (i + 1) % k, k + i) for i in range(k)])


def rect(u0, u1, y0, y1):
    return [(u0, y0), (u1, y0), (u1, y1), (u0, y1)]


def arch_bay(m, mat, o, d, u0, u1, spring, top, t):
    """The stone over one arch, faceted: two haunches and a block, between the pier faces u0 and u1."""
    r = (u1 - u0) / 2
    c = (u0 + u1) / 2
    yb = spring + r * math.sin(math.radians(60))
    prism(m, mat, o, d, [(u0, spring), (c - r / 2, yb), (c - r / 2, top), (u0, top)], -t / 2, t / 2)
    prism(m, mat, o, d, [(c + r / 2, yb), (u1, spring), (u1, top), (c + r / 2, top)], -t / 2, t / 2)
    prism(m, mat, o, d, rect(c - r / 2, c + r / 2, yb, top), -t / 2, t / 2)


def ground_height(i):
    """The ground's level under double bay i (0 at the middle, rising towards the ends)."""
    u = (i + 0.5 - DOUBLE / 2) / (DOUBLE / 2)
    return 8.0 * abs(u) ** 4


def bank(m, o, d, u0, u1, g):
    if g > 0.3:
        prism(m, "gravel", o, d, rect(u0, u1, -0.5, g), -5.0, 5.0)


def aqueduct_real(m):
    """The aqueduct in real axes: the run along +Z from z = -154 to 154, the bend beyond +Z, the singles beyond -Z."""
    straight = (0.0, 1.0)
    back = (0.0, -1.0)
    start = (0.0, -HALF_RUN)
    for j in range(DOUBLE + 1):
        z = -HALF_RUN + j * PITCH_A
        prism(m, "render_grey", (0.0, z), straight, rect(-LOW_PIER / 2, LOW_PIER / 2, FOUNDATION, LOW_TOP), -LOW_T / 2, LOW_T / 2)
        prism(m, "render_grey", (0.0, z), straight, rect(-UP_PIER / 2, UP_PIER / 2, LOW_TOP + 0.4, UP_TOP), -UP_T / 2, UP_T / 2)
    for i in range(DOUBLE):
        z = -HALF_RUN + i * PITCH_A
        o = (0.0, z)
        arch_bay(m, "render_grey", o, straight, LOW_PIER / 2, PITCH_A - LOW_PIER / 2, LOW_SPRING, LOW_TOP, LOW_T)
        arch_bay(m, "render_grey", o, straight, UP_PIER / 2, PITCH_A - UP_PIER / 2, UP_SPRING, UP_TOP, UP_T)
        bank(m, o, straight, 0.0, PITCH_A, ground_height(i))
    prism(m, "concrete_light", (0.0, -HALF_RUN), straight, rect(0.0, 2 * HALF_RUN, LOW_TOP, LOW_TOP + 0.4), -LOW_T / 2 - 0.1, LOW_T / 2 + 0.1)
    prism(m, "concrete_light", (0.0, -HALF_RUN), straight, rect(0.0, 2 * HALF_RUN, UP_TOP, CHANNEL_TOP), -UP_T / 2 - 0.1, UP_T / 2 + 0.1)

    def singles(o, d, count, ground):
        for j in range(count + 1):
            if j == 0:
                continue
            prism(m, "render_grey", (o[0] + d[0] * PITCH_A * j, o[1] + d[1] * PITCH_A * j), d,
                  rect(-UP_PIER / 2, UP_PIER / 2, FOUNDATION, UP_TOP), -UP_T / 2, UP_T / 2)
        for j in range(count):
            oj = (o[0] + d[0] * PITCH_A * j, o[1] + d[1] * PITCH_A * j)
            arch_bay(m, "render_grey", oj, d, UP_PIER / 2, PITCH_A - UP_PIER / 2, UP_SPRING, UP_TOP, UP_T)
            bank(m, oj, d, 0.0, PITCH_A, ground(j))
        prism(m, "concrete_light", o, d, rect(0.0, count * PITCH_A, UP_TOP, CHANNEL_TOP), -UP_T / 2 - 0.1, UP_T / 2 + 0.1)

    singles(start, back, NW_SINGLES, lambda j: 8.5 + 1.5 * j)
    # The bend: a round pier at the corner, then the singles on the new bearing.
    corner = (0.0, HALF_RUN)
    m.frustum("render_grey", corner[0], corner[1], 1.9, 1.7, FOUNDATION, UP_TOP, seg=8)
    singles(corner, DIR, SE_SINGLES, lambda j: 8.5 + 1.0 * j)


def aqueduct_game(m):
    """The aqueduct as the game wants it: real axes mirrored (the game negates glTF's X)."""
    aqueduct_real(m)
    mirror_x(m)


def aqueduct_shift():
    """Where the middle of the mirrored model's bounds lies, in its frame: what the game's recentring takes off it."""
    m = Mesh()
    aqueduct_game(m)
    lo, hi = m.bounds()
    return (lo[0] + hi[0]) / 2, (lo[2] + hi[2]) / 2


SHIFT = aqueduct_shift()


def aqueduct_location():
    """The location of the recentred model's origin: the middle of the OSM run moved by the shift,
    forward (z) along the heading and to its right (the real x, the mirror of the model's)."""
    sx, sz = SHIFT
    h = math.radians(AQ_HEADING)
    forward = (math.sin(h), math.cos(h))             # east, north
    right = (math.cos(h), -math.sin(h))
    east = forward[0] * sz + right[0] * (-sx)
    north = forward[1] * sz + right[1] * (-sx)
    per_degree = math.pi / 180 * 6371000.0
    return (AQ_MID[0] + north / per_degree, AQ_MID[1] + east / (per_degree * math.cos(math.radians(AQ_MID[0]))))


AQ_LAT, AQ_LON = aqueduct_location()


@landmark(
    AQUEDUCT_ID, "Aqueduct of Segovia",
    "The Roman aqueduct of Segovia, 28.5 m at its highest with its foundations: granite blocks without mortar, 167 arches, "
    "the central ones in two tiers over the Plaza del Azoguejo. The model draws the 44 double arches, a few single arches either "
    "side and the bend at the south-east end where the channel turns towards the old town.",
    "Acueducto de Segovia",
    dict(latitude=AQ_LAT, longitude=AQ_LON, heading_deg=AQ_HEADING, osm="relation/18134148"),
    jobs=0, basement_levels=0, depth_m=8.0, recentre=True)
def aqueduct(m):
    aqueduct_game(m)


def aqueduct_tables():
    """[attraction] and [clearance], in the recentred model's axes (X mirrored, then shifted)."""
    sx, sz = SHIFT

    def at(x_real, z):
        return (-x_real - sx + 0.0, z - sz)

    solids = []
    for j in range(DOUBLE + 1):
        x, z = at(0.0, -HALF_RUN + j * PITCH_A)
        solids.append((x, z, LOW_T / 2, LOW_PIER / 2, UP_TOP))
    for count, d, ox, oz in ((NW_SINGLES, (0.0, -1.0), 0.0, -HALF_RUN), (SE_SINGLES, DIR, 0.0, HALF_RUN)):
        for j in range(1, count + 1):
            px, pz = ox + d[0] * PITCH_A * j, oz + d[1] * PITCH_A * j
            hx = abs(d[1]) * UP_T / 2 + abs(d[0]) * UP_PIER / 2
            hz = abs(d[0]) * UP_T / 2 + abs(d[1]) * UP_PIER / 2
            x, z = at(px, pz)
            solids.append((x, z, hx, hz, UP_TOP))
    # The deck: the channel's line, with the underside of the arches under it (the lower arches' crowns
    # over the double arcade, the upper arches' over the singles).
    low_crown = LOW_SPRING + LOW_R * math.sin(math.radians(60))
    up_crown = UP_SPRING + UP_R * math.sin(math.radians(60))
    line = [(0.0, -HALF_RUN - NW_SINGLES * PITCH_A, up_crown)]
    line += [(0.0, -HALF_RUN - PITCH_A, up_crown)]
    line += [(0.0, -HALF_RUN + PITCH_A, low_crown), (0.0, HALF_RUN - PITCH_A, low_crown), (0.0, HALF_RUN + 1.0, up_crown)]
    for k in range(1, SE_SINGLES + 1):
        line.append((DIR[0] * PITCH_A * k, HALF_RUN + DIR[1] * PITCH_A * k, up_crown))
    deck = [(at(x, z)[0], at(x, z)[1], y) for x, z, y in line]
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        "capacity = 6000",
        "stay = 30",
        "outdoor = true",
        "",
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(UP_T / 2 + 0.1)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(CHANNEL_TOP - low_crown)}",
        "",
    ])


EXTRA[AQUEDUCT_ID] = aqueduct_tables()


# =============================================================================
# Puente del Alamillo
# =============================================================================

ALAMILLO_ID = "puente-del-alamillo"
DECK_Y = 12.0                 # the road above the sea: the EU-DEM's ground on the approaches (see the docstring)
BANK_Y = 9.0                  # the pylon's foot above the sea: the EU-DEM's ground at the deck's west end
Z_WEST, Z_EAST = -117.4, 136.4    # the road decks' ends on OSM (ways 31828385, 311743582, 311743595)
Z_PYLON = -110.0              # the pylon's foot on the west bank, between the road decks' end and the spine walk's start (-104)
MAIN_SPAN = 200.0             # the main span runs east from the pylon to a pier just past the east bank (86.1)
PEDESTAL = (-137.2, -104.0)   # the pylon's pedestal on the OSM outline (way 453809114)
PYLON_H = 142.0
LEAN = math.radians(32.0)     # from the vertical, away from the span (to the west)
HALF_DECK = 15.5
SPINE_HALF = 2.5
SPINE_TOP = 1.6               # the spine's top above the road
ANCHORS = 13
SPINE_WALK = (-104.4, 86.7)   # the public walk on the spine's top, OSM way 332163730's ends along the deck's line


def tapered(m, mat, a, b, wa, da, wb, db):
    """A box tapering from a to b: width wa (across X) by depth da at a, wb by db at b; its depth lies in the plane of the axis."""
    axis = _norm(_sub(b, a))
    u = (1.0, 0.0, 0.0)
    v = _norm(_cross(axis, u))
    pts = []
    for end, w, d in ((a, wa, da), (b, wb, db)):
        for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pts.append(tuple(end[i] + su * w / 2 * u[i] + sv * d / 2 * v[i] for i in range(3)))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


@landmark(
    ALAMILLO_ID, "Alamillo Bridge",
    "Seville's cable-stayed bridge over the old channel of the Guadalquivir, by Santiago Calatrava for Expo '92: a single "
    "steel pylon 142 m tall leaning back 32 degrees from the vertical holds the 200 m main span with 13 pairs of cables, "
    "no back stays. The road runs on either side of a hexagonal spine, three lanes each way, with a path in the middle.",
    "Puente del Alamillo",
    dict(latitude=37.4133592, longitude=-5.9906341, heading_deg=90.8, osm="way/453809114"),
    structure=dict(road_speed_kmh=60, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def alamillo(m):
    top = (0.0, BANK_Y + PYLON_H, Z_PYLON - PYLON_H * math.tan(LEAN))
    foot = (0.0, BANK_Y, Z_PYLON)
    # The pedestal on the bank, the pylon, and its aviation lights.
    m.box("concrete", -5.0, 5.0, 0.0, BANK_Y, PEDESTAL[0], PEDESTAL[1])
    tapered(m, "paint_silver", foot, top, 4.4, 8.5, 2.0, 3.5)
    beacon(ALAMILLO_ID, m, 0.0, top[1], top[2])
    # The cables: 13 pairs from the pylon's upper part to the spine along the main span.
    for k in range(ANCHORS):
        t = 0.40 + 0.56 * k / (ANCHORS - 1)
        p = tuple(foot[i] + (top[i] - foot[i]) * t for i in range(3))
        zk = Z_PYLON + 10.0 + k * (MAIN_SPAN - 14.0) / (ANCHORS - 1)
        for s in (-1, 1):
            m.beam("steel", (s * 0.6, p[1], p[2]), (s * 0.6, DECK_Y + SPINE_TOP, zk), 0.35)
    # The deck: the spine, the carriageways either side, and the ribs under them.
    m.box("paint_silver", -SPINE_HALF, SPINE_HALF, DECK_Y - 3.0, DECK_Y + SPINE_TOP, Z_PYLON + 6.0, Z_EAST)
    m.box("concrete_dark", -SPINE_HALF, SPINE_HALF, DECK_Y - 1.0, DECK_Y, Z_WEST, Z_PYLON - 6.0)
    for s in (-1, 1):
        lo, hi = sorted((s * SPINE_HALF, s * HALF_DECK))
        m.box("asphalt", lo, hi, DECK_Y - 0.8, DECK_Y, Z_WEST, Z_EAST)
    for z in [Z_WEST + 6.0 + 12.5 * k for k in range(int((Z_EAST - Z_WEST - 8.0) // 12.5))]:
        if z > Z_PYLON - 7.0 and z < Z_PYLON + 7.0:
            continue
        m.box("steel", -HALF_DECK + 0.5, HALF_DECK - 0.5, DECK_Y - 2.0, DECK_Y - 0.8, z - 0.3, z + 0.3)
    # The pier at the main span's east end, past the east bank, the east abutment, and the lamps along both edges.
    m.box("concrete", -HALF_DECK + 2.0, HALF_DECK - 2.0, 0.0, DECK_Y - 3.0, Z_PYLON + MAIN_SPAN - 2.0, Z_PYLON + MAIN_SPAN + 2.0)
    m.box("concrete", -HALF_DECK, HALF_DECK, 0.0, DECK_Y - 0.8, Z_EAST - 8.0, Z_EAST)
    for z in [Z_WEST + 12.5 + 25.0 * k for k in range(10)]:
        if Z_PYLON - 8.0 < z < Z_PYLON + 8.0:
            continue
        for x in (-(HALF_DECK - 0.4), HALF_DECK - 0.4):
            m.box("steel", x - 0.1, x + 0.1, DECK_Y, DECK_Y + 8.5, z - 0.1, z + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, DECK_Y + 8.5, DECK_Y + 9.0, z - 0.3, z + 0.3)
            LIGHTS.setdefault(ALAMILLO_ID, []).append(("warm", round(x, 2) + 0.0, DECK_Y + 8.75, round(z, 2) + 0.0))


UNDER = DECK_Y - 3.0
ROAD_X = (SPINE_HALF + HALF_DECK) / 2      # the middle of each roadway
EXTRA[ALAMILLO_ID] = "\n".join([
    "[clearance]",
    f"solids = {rows([(0.0, Z_PYLON, 6.0, 6.5, 30.0), (0.0, Z_PYLON + MAIN_SPAN, HALF_DECK - 2.0, 2.0, DECK_Y - 3.0), (0.0, Z_EAST - 4.0, HALF_DECK, 4.0, DECK_Y)])}",
    f"deck = {rows([(Z_WEST, UNDER), (Z_EAST, UNDER)])}",
    f"deck_half_width_m = {num(HALF_DECK)}",
    "deck_x = 0.0",
    f"deck_depth_m = {num(SPINE_TOP + 3.0 + 8.0)}",
    "",
    # The walk on top of the spine, public: OSM way 332163730 (read 8 December 2026), "Paseo Puente del Alamillo",
    # highway=cycleway, foot and bicycle designated, from 104.4 m west of the origin (the pylon's pedestal) to 86.7 m
    # east: the shared path, walking and cycling.
    "[deck-path-spine]",
    'network = "path"',
    'preset = "core.shared-path"',
    f"line = {rows([(0.0, DECK_Y + SPINE_TOP, SPINE_WALK[0]), (0.0, DECK_Y + SPINE_TOP, SPINE_WALK[1])])}",
    "",
    # Its road: three lanes each way either side of the spine, at the deck's level, abutment to abutment. OSM (ways 31828385
    # and 311743582, read 8 December 2026): the A-8083, highway=secondary, motorroad=yes, three lanes each way, maxspeed 60.
    # One deck a roadway, each one way, in the middle of its side of the spine (#1601): core.avenue's reserve is narrower
    # than the spine, and put the inner lanes under it. Traffic on the right: towards +z on -x.
    "[deck-road]",
    'network = "road"',
    'preset = "core.rural-road"',
    "lanes = [3, 0]",
    "lane_width_m = 3.5",
    f"line = {rows([(-ROAD_X, DECK_Y, Z_WEST), (-ROAD_X, DECK_Y, (Z_WEST + Z_EAST) / 2), (-ROAD_X, DECK_Y, Z_EAST)])}",
    "",
    "[deck-road-back]",
    'network = "road"',
    'preset = "core.rural-road"',
    "lanes = [3, 0]",
    "lane_width_m = 3.5",
    f"line = {rows([(ROAD_X, DECK_Y, Z_EAST), (ROAD_X, DECK_Y, (Z_WEST + Z_EAST) / 2), (ROAD_X, DECK_Y, Z_WEST)])}",
    "",
])


# =============================================================================
# Church, historic and modern landmarks (docs/LANDMARKS.md 53, 54, 69 and 83)
# =============================================================================
#
# Each is drawn in real-world axes about the OSM object's point (+Z the heading,
# +X a right angle clockwise from it), mirrored for the game, and then moved so
# the middle of its bounds is on its origin (the game wants that of every model);
# its [location] is the OSM point moved by the same offset.

SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes


def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees about Y (+ turns +X towards -Z)."""
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    poly_prism(m, mat, [(cx + u * c + v * s, cz - u * s + v * c) for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd))], y0, y1)


def wall_between(m, mat, a, b, t, y0, y1):
    """A wall t thick along the segment a to b (x, z points)."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = math.hypot(dx, dz)
    nx, nz = -dz / length * t / 2, dx / length * t / 2
    poly_prism(m, mat, [(a[0] + nx, a[1] + nz), (b[0] + nx, b[1] + nz), (b[0] - nx, b[1] - nz), (a[0] - nx, a[1] - nz)], y0, y1)


def piece_at(build, light_id, osm, heading):
    """Where the origin of a piece of a site stands, its shift taken as the game's metres, so that the pieces fit. build
    draws it in real axes about the site's point."""
    return game_origin(osm, origin_at(build, light_id, osm[0], osm[1], heading, finish_build=True))


def attraction(capacity, open_h, close_h, ticket, stay, outdoor, kind="landmark", points='"auto"'):
    """points: a number for a piece of a site, the main building's the most; the game reckons them otherwise."""
    lines = ["[attraction]", f'kind = "{kind}"', f"points = {points}", f"capacity = {capacity}", f"open = {open_h}", f"close = {close_h}", 'days = "daily"']
    if ticket:
        lines.append(f"ticket = {ticket}")
    return "\n".join(lines + [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""])


# =============================================================================
# Sagrada Família
# =============================================================================

SAGRADA_ID = "sagrada-familia"
SAGRADA_H = 172.5
SAG_OSM = (41.4035046, 2.1744283)    # relation 9194723
SAG_HEADING = 134.5
SAG_X0 = -1.9                        # the nave's axis (the OSM outline's is 1.9 m south-west of its centre)
SAG_CZ = -11.5                       # the crossing, along the nave axis (+Z towards the Glory facade)
STONE, STONE_LIGHT, CERAMIC = "render_cream", "concrete_light", "brick_yellow"


def gaudi_tower(m, cx, cz, r, y0, h, seg=8, ceramic=CERAMIC):
    """A bell tower: a tapering shaft with three louvre bands, a ceramic crown and a spire with a finial."""
    span = h - y0
    neck = y0 + span * 0.72
    m.frustum(STONE, cx, cz, r, r * 0.82, y0, neck, seg=seg)
    for f in (0.18, 0.38, 0.58):
        rr = r + (r * 0.82 - r) * (f / 0.72) + 0.12
        m.frustum("window", cx, cz, rr, rr, y0 + span * f, y0 + span * (f + 0.08), seg=seg)
    m.frustum(ceramic, cx, cz, r * 0.82 + 0.35, r * 0.7, neck, y0 + span * 0.84, seg=seg)
    m.frustum(STONE, cx, cz, r * 0.7, r * 0.2, y0 + span * 0.84, y0 + span * 0.96, seg=seg)
    m.ellipsoid(ceramic, cx, y0 + span * 0.97, cz, r * 0.22, span * 0.03, r * 0.22, seg=6, rings=3)


def tower_crane(m, cx, cz, h, side, jib, back):
    """A tower crane on the ground at (cx, cz): a lattice mast to h, its jib along X towards `side` and its ballast the other way."""
    mat = "yellow_paint"
    m.cbox("concrete", cx, cz, 5.0, 5.0, 0.0, 0.9)
    for dx in (-0.9, 0.9):
        for dz in (-0.9, 0.9):
            m.beam(mat, (cx + dx, 0.0, cz + dz), (cx + dx, h, cz + dz), 0.26)
    n = round(h / 4.0)
    for k in range(n):
        y0, y1 = h * k / n, h * (k + 1) / n
        e = 0.9 if k % 2 else -0.9
        for a, b in (((-e, -0.9), (e, -0.9)), ((e, 0.9), (-e, 0.9)), ((-0.9, e), (-0.9, -e)), ((0.9, -e), (0.9, e))):
            m.beam(mat, (cx + a[0], y0, cz + a[1]), (cx + b[0], y1, cz + b[1]), 0.16)
    m.cbox(mat, cx, cz, 2.2, 2.2, h, h + 1.6)
    m.beam(mat, (cx, h + 1.6, cz), (cx, h + 7.0, cz), 0.7)
    m.beam(mat, (cx - side * back, h + 1.0, cz), (cx + side * jib, h + 1.0, cz), 1.0)
    m.cbox("concrete", cx - side * (back - 1.4), cz, 2.8, 1.9, h - 1.2, h + 1.3)
    for x in (cx - side * (back - 1.0), cx + side * jib * 0.7):
        m.beam("iron", (cx, h + 6.8, cz), (x, h + 1.4, cz), 0.18)
    m.beam("iron", (cx + side * jib * 0.6, h + 0.6, cz), (cx + side * jib * 0.6, h * 0.7, cz), 0.12)


def sagrada_yard(m, state, apse):
    """What stood on the plot before the nave: the apse's outer wall, open to the sky over the crypt, and the building yard."""
    cz = SAG_CZ
    m.box("gravel", -40.8, 40.8, 0.0, 0.12, -60.8, 44.8)
    poly_prism(m, STONE_LIGHT, apse, 0.0, 1.4)                              # the crypt's roof is the apse's floor
    for a, b in zip(apse, apse[1:]):
        part = lambda f: (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
        wall_between(m, STONE, a, b, 2.2, 0.0, 22.0)
        wall_between(m, "window", part(0.36), part(0.64), 2.5, 6.0, 17.0)
        # the gable over the window
        dx, dz = b[0] - a[0], b[1] - a[1]
        ln = math.hypot(dx, dz)
        nx, nz = -dz / ln * 0.9, dx / ln * 0.9
        q = [part(0.2), part(0.8), part(0.5)]
        pts = [(x + s * nx, y, z + s * nz) for s in (-1, 1) for (x, z), y in zip(q, (22.0, 22.0, 30.0))]
        m.solid(STONE_LIGHT, pts, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # the backs of the facades, made for a church that is not there yet: three tall windows and the ends of the transept's walls
    for side, x in ((-1, -30.5), (1, 28.0)):
        if side > 0 and state < 1976:
            continue
        inner = x - side * 0.12
        for dz, y1 in ((-9.5, 20.0), (0.0, 23.0), (9.5, 20.0)):
            m.box("window", min(inner, x + side * 0.1), max(inner, x + side * 0.1), 6.0, y1, cz + dz - 1.9, cz + dz + 1.9)
        for dz in (-14.2, -4.8, 4.8, 14.2):
            lo, hi = sorted((x + side * 0.5, x - side * 3.0))
            m.box(STONE_LIGHT, lo, hi, 0.0, 19.0 - abs(dz) * 0.4, cz + dz - 0.8, cz + dz + 0.8)
    # the hoarding round the plot, a gate at the corner; the facades close it where they stand
    fence = [(-41.0, 4.2), (-41.0, 44.9), (41.0, 44.9), (41.0, 4.2)]
    back = [(-41.0, -27.2), (-41.0, -60.9), (41.0, -60.9), (41.0, -27.2)]
    runs = [fence, back] if state >= 1976 else [fence + back[::-1]]
    for run in runs:
        for a, b in zip(run, run[1:]):
            wall_between(m, "timber", a, b, 0.25, 0.0, 2.6)
    # Gaudi's school of 1909, brick under a waved roof, and the workshops
    for k in range(5):
        xa = 14.0 + 4.0 * k
        m.box("brick_red", xa, xa + 4.0, 0.0, 4.2, 30.0, 40.0)
        m.gable_roof("terracotta", xa, xa + 4.0, 29.6, 40.4, 4.2, 0.9, along="z")
    m.box("window", 15.0, 33.0, 1.2, 3.0, 29.9, 30.0)
    m.box("door", 23.0, 25.0, 0.0, 2.6, 29.85, 30.0)
    for xa, xb, za, zb, h in ((-36.0, -22.0, 32.0, 41.0, 4.5), (-36.0, -28.0, 16.0, 27.0, 3.6), (24.0, 37.0, -56.0, -47.0, 4.0)):
        m.box("render_ochre", xa, xb, 0.0, h, za, zb)
        m.gable_roof("terracotta", xa - 0.4, xb + 0.4, za - 0.4, zb + 0.4, h, 2.0, along="x" if xb - xa > zb - za else "z")
    # dressed stone waiting in rows
    for i in range(4):
        for k in range(5):
            if state >= 1976 and i == 3:
                continue
            x, z = -14.0 + 7.0 * i, 8.0 + 4.2 * k
            m.cbox(STONE_LIGHT, x, z, 3.6, 1.6, 0.0, 1.1 + 0.5 * ((i + k) % 3))


def sagrada_real(m, state=2026):
    """The church as it stood in `state`: 1930, 1976, 2010 or 2026."""
    x0, cz = SAG_X0, SAG_CZ
    if state >= 2010:
        # --- the nave: five aisles of 7.5, 7.5, 15, 7.5 and 7.5 m (45 m), from the crossing to the unbuilt Glory facade
        z_end, z_cross = 43.0, cz + 7.5
        m.box(STONE, x0 - 7.5, x0 + 7.5, 0.0, 41.0, z_cross, z_end)
        m.gable_roof(STONE_LIGHT, x0 - 7.9, x0 + 7.9, z_cross, z_end + 0.4, 41.0, 6.0, along="z")
        for s in (-1, 1):
            a, b = sorted((x0 + s * 7.5, x0 + s * 15.0))
            m.box(STONE, a, b, 0.0, 28.0, z_cross, z_end)
            m.gable_roof(STONE_LIGHT, a - 0.2, b + 0.2, z_cross, z_end + 0.4, 28.0, 3.5, along="z")
            a, b = sorted((x0 + s * 15.0, x0 + s * 22.5))
            m.box(STONE, a, b, 0.0, 22.0, z_cross, z_end)
            m.gable_roof(STONE_LIGHT, a - 0.2, b + 0.2, z_cross, z_end + 0.4, 22.0, 3.0, along="z")
            # buttress piers and tall windows along the outer wall, a bay of 7.5 m
            for k in range(7):
                z = z_cross + 3.75 + 7.5 * k
                pier_x = x0 + s * 23.4
                m.box(STONE_LIGHT, pier_x - 0.9, pier_x + 0.9, 0.0, 30.0, z - 3.75 - 0.5, z - 3.75 + 0.5)
                m.pyramid_roof(STONE_LIGHT, pier_x - 0.9, pier_x + 0.9, z - 3.75 - 0.5, z - 3.75 + 0.5, 30.0, 4.0)
                m.beam(STONE_LIGHT, (pier_x, 28.0, z - 3.75), (x0 + s * 8.0, 40.0, z - 3.75), 0.8)
                m.box("window", x0 + s * 22.5 + (0.0 if s > 0 else -0.1), x0 + s * 22.5 + (0.1 if s > 0 else 0.0), 6.0, 18.0, z - 1.2, z + 1.2)
        # the unbuilt end: a plain wall (the Glory facade is not built)
        m.box(STONE_LIGHT, x0 - 22.5, x0 + 22.5, 0.0, 30.0, z_end, z_end + 1.2)
        m.box(STONE_LIGHT, x0 - 7.5, x0 + 7.5, 30.0, 44.0, z_end, z_end + 1.2)
        # --- the transept, 60 m by 30 m: three aisles (7.5, 15, 7.5)
        m.box(STONE, x0 - 30.0, x0 + 30.0, 0.0, 41.0, cz - 7.5, cz + 7.5)
        m.gable_roof(STONE_LIGHT, x0 - 30.0, x0 + 30.0, cz - 7.9, cz + 7.9, 41.0, 6.0, along="x")
        for s in (-1, 1):
            a, b = sorted((cz + s * 7.5, cz + s * 15.0))
            m.box(STONE, x0 - 30.0, x0 + 30.0, 0.0, 28.0, a, b)
            m.gable_roof(STONE_LIGHT, x0 - 30.0, x0 + 30.0, a - 0.2, b + 0.2, 28.0, 3.5, along="x")
        # --- the crossing, up to the 60 m vault, and the central towers on it
        m.box(STONE, x0 - 7.5, x0 + 7.5, 0.0, 56.0, cz - 7.5, cz + 7.5)
        m.frustum(STONE_LIGHT, x0, cz, 9.2, 8.8, 56.0, 60.0, seg=12)
        # --- the apse: a lobed ambulatory with seven chapels, the apse proper above it
    ts = [-math.pi / 2 + math.pi * k / 7 for k in range(8)]
    if state < 2010:
        sagrada_yard(m, state, [(x0 + 24.0 * math.sin(t), cz - 15.0 - 29.0 * math.cos(t)) for t in ts])
    if state >= 2010:
        poly_prism(m, STONE, [(x0 + 24.0 * math.sin(t), cz - 15.0 - 29.0 * math.cos(t)) for t in ts], 0.0, 22.0)
        poly_prism(m, STONE, [(x0 + 17.0 * math.sin(t), cz - 15.0 - 21.0 * math.cos(t)) for t in ts], 22.0, 40.0)
        m.box(STONE, x0 - 17.0, x0 + 17.0, 0.0, 40.0, cz - 15.0, cz - 7.5)
    for t in [-math.pi / 2 + math.pi * (k + 0.5) / 8 for k in range(8)]:
        px, pz = x0 + 24.5 * math.sin(t), cz - 15.0 - 29.5 * math.cos(t)
        m.frustum(STONE_LIGHT, px, pz, 1.4, 0.9, 0.0, 50.0, seg=6)       # the eight buttress spires, about 50 m
        m.frustum(CERAMIC, px, pz, 0.9, 0.0, 50.0, 53.0, seg=6)
    if state >= 2026:
        # --- the western sacristy, 2011 to 2016, about 20 m square
        m.box(STONE, 18.0, 38.0, 0.0, 30.0, -64.0, -43.0)
        m.gable_roof(STONE_LIGHT, 17.8, 38.2, -64.2, -42.8, 30.0, 5.0, along="x")
    # --- the Nativity facade (north-east, -X here): three portals under gables, 30 m wide
    for k, (dz, hh, rise) in enumerate(((-9.5, 30.0, 12.0), (0.0, 40.0, 30.0), (9.5, 30.0, 12.0))):
        m.box(STONE, -41.8, -31.0, 0.0, hh, cz + dz - 4.3, cz + dz + 4.3)
        m.pyramid_roof(STONE_LIGHT, -41.8, -31.0, cz + dz - 4.3, cz + dz + 4.3, hh, rise)
        m.box("door", -42.0, -41.7, 0.0, 9.0 if k == 1 else 7.0, cz + dz - 2.0, cz + dz + 2.0)
    m.box(STONE, -40.5, -30.5, 0.0, 26.0, cz - 15.0, cz + 15.0)
    if state >= 1976:
        # --- the Passion facade (south-west, +X): a canopy on six leaning piers
        m.box(STONE, 28.0, 36.0, 0.0, 32.0, cz - 15.0, cz + 15.0)
        for k in range(6):
            z = cz - 12.5 + 5.0 * k
            m.beam(STONE_LIGHT, (41.4, 0.0, z), (34.5, 27.0, z), 1.7)
        m.taper("concrete_dark", 12.0, 8.0, 27.0, 33.0, cz - 15.0, cz + 15.0, cz - 15.0, cz + 15.0, cx=36.0, cx1=33.5)
    # --- the twelve apostles' towers: four on each facade built (the Glory facade's four are not)
    for dz, h_nat, h_pas in ((-10.5, 98.4, 107.4), (-3.5, 107.0, 112.2), (3.5, 107.0, 112.2), (10.5, 98.4, 107.4)):
        m.frustum(STONE, -36.5, cz + dz, 3.4, 3.2, 26.0, 40.0, seg=8)
        gaudi_tower(m, -36.5, cz + dz, 3.2, 40.0, h_nat, ceramic="paint_orange")
        if state >= 1976:
            m.frustum(STONE, 36.5, cz + dz, 3.4, 3.2, 28.0, 42.0, seg=8)
            gaudi_tower(m, 36.5, cz + dz, 3.2, 42.0, h_pas, ceramic="paint_teal")
    if state == 2010:
        # the drum of the Virgin Mary's tower over the apse, as far as it was, and two cranes
        m.frustum(STONE, x0, cz - 31.0, 6.0, 5.4, 40.0, 70.0, seg=10)
        m.frustum("concrete_dark", x0, cz - 31.0, 4.9, 4.9, 70.0, 70.6, seg=10)
        tower_crane(m, 30.0, 22.0, 96.0, -1.0, 44.0, 9.0)
        tower_crane(m, -30.0, -44.0, 84.0, 1.0, 44.0, 9.0)
    if state < 2026:
        return
    # --- the four Evangelists' towers (135 m) round the crossing, tied to the central one by bridges
    for sx in (-1, 1):
        for sz in (-1, 1):
            ex, ez = x0 + sx * 10.5, cz + sz * 10.5
            m.frustum(STONE, ex, ez, 5.0, 4.6, 56.0, 100.0, seg=8)
            m.frustum("window", ex, ez, 4.8, 4.5, 80.0, 85.0, seg=8)
            m.frustum(STONE, ex, ez, 4.6, 3.8, 100.0, 112.5, seg=8)
            m.frustum("paint_orange" if sx * sz > 0 else CERAMIC, ex, ez, 3.8, 5.6, 112.5, 119.0, seg=8)      # the 22.5 m terminal
            m.ellipsoid(CERAMIC, ex, 124.0, ez, 4.4, 5.0, 4.4, seg=8, rings=4)
            m.frustum(STONE, ex, ez, 2.6, 0.3, 129.0, 135.0, seg=8)
            m.beam(STONE_LIGHT, (x0 + sx * 6.0, 96.0, cz + sz * 6.0), (ex - sx * 3.0, 96.0, ez - sz * 3.0), 1.6)
    # --- the tower of Jesus Christ, 172.5 m over the crossing: twelve faces, a 29 m pinnacle and the 17 m cross
    for y0, y1, r0, r1 in ((60.0, 85.0, 8.6, 8.2), (85.0, 112.0, 8.2, 7.2), (112.0, 126.0, 7.2, 5.6)):
        m.frustum(STONE, x0, cz, r0, r1, y0, y1, seg=12)
    for y in (70.0, 92.0, 106.0):
        m.frustum("window", x0, cz, 8.5, 8.4, y, y + 4.0, seg=12)
    m.frustum(CERAMIC, x0, cz, 6.2, 5.9, 126.0, 134.0, seg=12)
    m.frustum(STONE, x0, cz, 5.6, 3.4, 134.0, 146.0, seg=12)
    m.frustum(STONE_LIGHT, x0, cz, 3.4, 1.4, 146.0, 155.5, seg=12)       # the pinnacle, to 155.5 m (29 m from 126.5)
    m.beam("paint_silver", (x0, 155.5, cz), (x0, SAGRADA_H, cz), 1.6)       # the cross: 17 m tall, 13.5 m wide
    m.beam("paint_silver", (x0 - 6.75, 166.0, cz), (x0 + 6.75, 166.0, cz), 1.6)
    beacon(SAGRADA_ID, m, x0 + 0.0, SAGRADA_H - 1.0, cz + 1.2)
    # --- the tower of the Virgin Mary, 138 m, over the apse, with its star
    maz = cz - 31.0
    m.frustum(STONE, x0, maz, 6.0, 5.4, 40.0, 70.0, seg=10)
    m.frustum(STONE, x0, maz, 5.4, 4.2, 70.0, 112.0, seg=10)
    m.frustum("window", x0, maz, 5.0, 4.8, 90.0, 96.0, seg=10)
    m.frustum(STONE_LIGHT, x0, maz, 4.2, 3.4, 112.0, 126.0, seg=10)
    m.frustum(CERAMIC, x0, maz, 3.4, 2.4, 126.0, 131.0, seg=10)
    m.frustum("paint_silver", x0, maz, 3.75, 3.75, 131.0, 131.6, seg=12)    # the 7.5 m star of twelve points
    m.frustum("paint_silver", x0, maz, 1.0, 0.0, 131.6, 138.0, seg=6)


# The unbuilt part (the Glory facade and its four towers) is left out; see the docstring.
SAG_LAT, SAG_LON = origin_at(lambda m: (sagrada_real(m), finish(m, SAGRADA_ID)), SAGRADA_ID, SAG_OSM[0], SAG_OSM[1], SAG_HEADING)


@landmark(
    SAGRADA_ID, "Sagrada Família",
    "Barcelona's basilica by Antoni Gaudí, begun in 1882 and still under construction: the nave and transept in five and three aisles, "
    "the apse with the 138 m Tower of the Virgin Mary, the Nativity and Passion facades with their eight apostles' towers, the four "
    "Evangelists' towers (135 m) and, since February 2026, the Tower of Jesus Christ at 172.5 m, the tallest church in the world. "
    "The Glory facade and its four towers are not built yet. A basilica open to visitors.",
    "Basílica de la Sagrada Família",
    dict(latitude=SAG_LAT, longitude=SAG_LON, heading_deg=SAG_HEADING, osm="relation/9194723"),
    storeys=40, jobs=300, basement_levels=0, depth_m=12.0, recentre=False)
def sagrada(m):
    sagrada_real(m)
    finish(m, SAGRADA_ID)


def sagrada_stage(state, name, description, storeys, jobs, visitors):
    """An earlier stage, `sagrada-familia-<state>`, drawn about the same point."""
    light_id = f"{SAGRADA_ID}-{state}"
    lat, lon = origin_at(lambda m: sagrada_real(m, state), light_id, SAG_OSM[0], SAG_OSM[1], SAG_HEADING, finish_build=True)

    @landmark(light_id, name, description, "Temple Expiatori de la Sagrada Família",
              dict(latitude=lat, longitude=lon, heading_deg=SAG_HEADING, osm="relation/9194723"),
              storeys=storeys, jobs=jobs, basement_levels=0, depth_m=12.0, recentre=False)
    def build(m):
        sagrada_real(m, state)
        finish(m, light_id)
    EXTRA[light_id] = visitors
    return light_id


sagrada_stage(
    1930, "Sagrada Família (1930)",
    "Gaudí's church in Barcelona as his followers had it four years after his death: the Nativity facade with its four bell towers, up to "
    "107 m, and the walls of the apse over the crypt, open to the sky. The rest is a building yard, with the little school he built for the "
    "workers' children.", 26, 120, attraction(500, 9, 18, 2, 45, True))
sagrada_stage(
    1976, "Sagrada Família (1976)",
    "Gaudí's church in Barcelona between two facades: the Nativity, and since 1976 the four towers of the Passion facing it across the "
    "plot, up to 112 m. Of the nave between them nothing stands yet.", 28, 150, attraction(3000, 9, 18, 5, 60, True))
sagrada_stage(
    2010, "Sagrada Família (2010)",
    "Barcelona's basilica when the pope consecrated it in November 2010: nave, transept and apse are roofed at last, and eight bell towers "
    "stand on the two facades. The six towers over the crossing and the apse are still to come, and the cranes with them.",
    28, 300, attraction(7000, 9, 18, 18, 90, False))


EXTRA[SAGRADA_ID] = "\n".join([
    # Official ticket EUR 26 (2026); hours 9 to 18 daily as the secondary listings agree (they differ by a half hour);
    # the daily capacity is an estimate (none was found).
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 12000",
    "open = 9",
    "close = 18",
    'days = "daily"',
    "ticket = 26",
    "stay = 90",
    "outdoor = false",
    "",
])
PACK["stages"] = {SAGRADA_ID: {
    "upgrade": 330,                                  # the prices are estimates, shared by what each stage added
    "earlier": [
        {"id": "sagrada-familia-1930", "pieces": ["sagrada-familia-1930"], "since": "1930", "price": 170,
         "description": "The Nativity facade with its four towers and the apse's open walls, alone on the plot."},
        {"id": "sagrada-familia-1976", "pieces": ["sagrada-familia-1976"], "since": "1976", "price": 290, "upgrade": 120,
         "description": "The Nativity and the Passion facades with eight towers, and nothing between them yet."},
        {"id": "sagrada-familia-2010", "pieces": ["sagrada-familia-2010"], "since": "2010-11", "price": 770, "upgrade": 480,
         "description": "The church roofed and consecrated, before the six towers in its middle."},
    ],
}}


# =============================================================================
# Seville Cathedral and the Giralda
# =============================================================================

SEVILLE_ID = "seville-cathedral-giralda"
GIRALDA_ID = "seville-giralda"
GIRALDA_H = 104.0
SEV_OSM = (37.385915, -5.9931406)    # relation 5641600: the cathedral and its Patio de los Naranjos
SEV_HEADING = 264.7                  # the main (west) front; the altar and the Capilla Real are east
SEV_XC = -29.0                       # the nave's axis, in metres north (+X) of the OSM point
GX, GZ = 25.5, -54.5                 # the Giralda, from the OSM way 310065910 (14 m square)
GS = 13.6


def sev_cathedral(m):
    xc = SEV_XC
    z0, z1 = -62.0, 64.0
    # the five aisles and the chapel rows, 76 m across: chapels 6.5, aisles 11 and 12.5, nave 16
    rows = (((-67.0, -60.5), 14.0, 2.5), ((-60.5, -49.5), 22.0, 4.0), ((-49.5, -37.0), 28.0, 5.0),
            ((-37.0, -21.0), 34.0, 7.0),
            ((-21.0, -8.5), 28.0, 5.0), ((-8.5, 2.5), 22.0, 4.0), ((2.5, 9.0), 14.0, 2.5))
    for (a, b), h, rise in rows:
        m.box("render_cream", a, b, 0.0, h, z0, z1)
        m.gable_roof("slate", a - 0.2, b + 0.2, z0 - 0.2, z1 + 0.2, h, rise, along="z")
    # the buttresses and their pinnacles along both flanks, every 9 m, and flying buttresses to the nave
    for k in range(15):
        z = z0 + 4.0 + 8.8 * k
        m.box("concrete_light", -69.0, -67.0, 0.0, 16.0, z - 0.8, z + 0.8)
        m.box("concrete_light", 9.0, 11.0, 0.0, 16.0, z - 0.8, z + 0.8)
        for xs, xn in ((-67.0, -37.0), (9.0, -21.0)):
            m.beam("concrete_light", (xs, 16.0, z), (xn, 31.0, z), 1.1)
        for xs in (-68.0, 10.0):
            m.pyramid_roof("concrete_light", xs - 0.6, xs + 0.6, z - 0.6, z + 0.6, 16.0, 3.0)
    # tall windows on the nave's clerestory
    for k in range(13):
        z = z0 + 6.0 + 9.4 * k
        for x in (-37.0 - 0.05, -21.0 + 0.05):
            m.box("window", x - 0.1, x + 0.1, 20.0, 31.0, z - 1.0, z + 1.0)
    # the crossing's lantern (the cimborrio): about 56 m inside, a stone drum with a pyramid
    m.box("render_cream", xc - 8.0, xc + 8.0, 34.0, 52.0, -30.0, -14.0)
    m.pyramid_roof("slate", xc - 8.4, xc + 8.4, -30.4, -13.6, 52.0, 8.0)
    for dx, dz in ((-8.0, -30.0), (8.0, -30.0), (-8.0, -14.0), (8.0, -14.0)):
        m.frustum("concrete_light", xc + dx, dz, 1.1, 0.8, 34.0, 56.0, seg=6)
        m.frustum("concrete_light", xc + dx, dz, 0.8, 0.0, 56.0, 60.0, seg=6)
    # the west front: three portals, with the Puerta Mayor in the middle, under gables
    for xp, wp, hp in ((xc, 11.0, 24.0), (xc - 22.0, 8.0, 17.0), (xc + 22.0, 8.0, 17.0)):
        m.box("render_cream", xp - wp / 2, xp + wp / 2, 0.0, hp, z1, z1 + 2.2)
        m.pyramid_roof("concrete_light", xp - wp / 2, xp + wp / 2, z1, z1 + 2.2, hp, 6.0)
        m.box("door", xp - wp / 4, xp + wp / 4, 0.0, hp * 0.4, z1 + 2.2, z1 + 2.5)
    # the Capilla Real at the east end, with its dome, and the sacristies in a row along the south flank
    m.box("render_cream", xc - 11.0, xc + 11.0, 0.0, 26.0, -70.0, z0)
    m.frustum("render_cream", xc, -66.0, 10.0, 9.0, 26.0, 32.0, seg=8)
    m.ellipsoid("zinc", xc, 32.0, -66.0, 9.0, 7.0, 9.0, seg=8, rings=4)
    m.box("render_cream", -80.0, -67.0, 0.0, 16.0, z0, 48.0)
    m.gable_roof("slate", -80.2, -66.8, z0 - 0.2, 48.2, 16.0, 3.0, along="z")
    for zd in (-42.0, -14.0, 14.0):
        m.ellipsoid("zinc", -73.5, 17.0, zd, 5.5, 4.0, 5.5, seg=8, rings=3)
    # the Patio de los Naranjos: a paved court with arcaded walls, the Puerta del Perdon, trees and a fountain
    m.box("paving", 11.0, 81.0, 0.0, 0.2, -47.5, 67.5)
    for a, b in (((81.0, -47.5), (81.0, 67.5)), ((81.0, 67.5), (11.0, 67.5)), ((81.0, -47.5), (33.0, -47.5))):
        wall_between(m, "render_ochre", a, b, 2.0, 0.0, 8.5)
        wall_between(m, "concrete_light", a, b, 2.3, 8.5, 9.4)
    m.box("render_ochre", 40.0, 56.0, 0.0, 14.0, 66.5, 71.0)      # the Puerta del Perdon, a horseshoe arch in a tower-like gate
    m.box("door", 44.5, 51.5, 0.0, 7.0, 71.0, 71.3)
    m.pyramid_roof("slate", 40.0, 56.0, 66.5, 71.0, 14.0, 3.5)
    m.frustum("water", 46.0, 10.0, 2.4, 2.4, 0.2, 1.4, seg=8)
    for ix in range(4):
        for iz in range(6):
            tx, tz = 20.0 + 17.0 * ix, -33.0 + 18.0 * iz
            if abs(tz - 10.0) < 4.0 and abs(tx - 46.0) < 4.0:
                continue
            m.beam("bark", (tx, 0.0, tz), (tx, 3.2, tz), 0.4)
            m.ellipsoid("leaf_green", tx, 4.8, tz, 2.4, 2.0, 2.4, seg=6, rings=3)
    # the annex joining the Giralda to the cathedral's north wall
    m.box("render_cream", 9.0, GX - GS / 2, 0.0, 20.0, GZ - GS / 2, GZ + GS / 2)


def giralda(m):
    """The tower: the Almohad shaft to 50.5 m with its panels, the Renaissance belfry, lantern, dome and the Giraldillo."""
    s = GS / 2
    m.box("render_ochre", GX - s, GX + s, 0.0, 50.5, GZ - s, GZ + s)
    for face in range(4):
        hx, hz = (3.6, 0.15) if face < 2 else (0.15, 3.6)
        cx, cz = ((0.0, s), (0.0, -s), (s, 0.0), (-s, 0.0))[face]
        for y in (8.0, 20.0, 32.0, 44.0):
            m.box("render_cream", GX + cx - hx, GX + cx + hx, y, y + 7.0, GZ + cz - hz, GZ + cz + hz)
            m.box("window", GX + cx - hx / 3, GX + cx + hx / 3, y + 1.5, y + 5.5, GZ + cz - hz * 1.4, GZ + cz + hz * 1.4)
    m.box("concrete_light", GX - s - 0.3, GX + s + 0.3, 50.5, 51.5, GZ - s - 0.3, GZ + s + 0.3)
    # the belfry, 16th century: the bell stage with five openings a side, the upper stages and the lantern
    b = s - 0.7
    m.box("render_cream", GX - b, GX + b, 51.5, 70.0, GZ - b, GZ + b)
    for face in range(4):
        cx, cz = ((0.0, b), (0.0, -b), (b, 0.0), (-b, 0.0))[face]
        for k in range(5):
            u = (k - 2) * 2.1
            hx, hz = (0.7, 0.2) if face < 2 else (0.2, 0.7)
            ox, oz = (u, 0.0) if face < 2 else (0.0, u)
            m.box("window", GX + cx + ox - hx, GX + cx + ox + hx, 57.0, 66.0, GZ + cz + oz - hz, GZ + cz + oz + hz)
    m.box("concrete_light", GX - b - 0.3, GX + b + 0.3, 70.0, 71.2, GZ - b - 0.3, GZ + b + 0.3)
    m.box("render_cream", GX - 4.6, GX + 4.6, 71.2, 79.0, GZ - 4.6, GZ + 4.6)
    for dx, dz in ((-4.6, -4.6), (4.6, -4.6), (-4.6, 4.6), (4.6, 4.6)):
        m.frustum("concrete_light", GX + dx, GZ + dz, 0.7, 0.5, 71.2, 79.0, seg=6)
    m.box("concrete_light", GX - 5.2, GX + 5.2, 79.0, 80.0, GZ - 5.2, GZ + 5.2)
    m.frustum("render_cream", GX, GZ, 3.4, 3.2, 80.0, 89.0, seg=8)              # the round stages
    m.frustum("concrete_light", GX, GZ, 3.9, 3.9, 89.0, 89.9, seg=8)
    m.frustum("render_cream", GX, GZ, 2.6, 2.4, 89.9, 94.0, seg=8)
    m.frustum("terracotta", GX, GZ, 2.7, 0.8, 94.0, 98.0, seg=8)                # the dome
    m.beam("iron", (GX, 98.0, GZ), (GX, 100.5, GZ), 0.5)
    m.frustum("copper_green", GX, GZ, 0.9, 1.4, 100.5, 102.5, seg=6)            # the Giraldillo, 4 m, with its palm
    m.frustum("copper_green", GX, GZ, 1.4, 0.0, 102.5, GIRALDA_H, seg=6)


SEV_LAT, SEV_LON = piece_at(sev_cathedral, SEVILLE_ID, SEV_OSM, SEV_HEADING)
GIR_LAT, GIR_LON = piece_at(giralda, GIRALDA_ID, SEV_OSM, SEV_HEADING)


@landmark(
    SEVILLE_ID, "Seville Cathedral",
    "The cathedral of Seville, the largest Gothic cathedral in the world, built from 1401 on the site of the great mosque: five aisles "
    "and 80 chapels, a nave 36 m high, the Capilla Real at its east end and the Patio de los Naranjos, the mosque's court of oranges. "
    "The Giralda stands at its north-east corner. A World Heritage site, open to visitors.",
    "Catedral de Sevilla",
    dict(latitude=SEV_LAT, longitude=SEV_LON, heading_deg=SEV_HEADING, osm="relation/5641600"),
    storeys=8, jobs=105, basement_levels=0, depth_m=6.0, recentre=False)
def seville(m):
    sev_cathedral(m)
    finish(m, SEVILLE_ID)


@landmark(
    GIRALDA_ID, "Giralda",
    "The bell tower of Seville's cathedral: the minaret of the great mosque, of the 12th century, raised in the 16th with a Renaissance "
    "belfry to 104 m and crowned by the Giraldillo weathervane. Ramps lead up inside it. The cathedral's ticket has it.",
    "Giralda",
    dict(latitude=GIR_LAT, longitude=GIR_LON, heading_deg=SEV_HEADING, osm="way/310065910"),
    storeys=8, jobs=15, basement_levels=0, depth_m=6.0, recentre=False)
def giralda_tower(m):
    giralda(m)
    finish(m, GIRALDA_ID)


# Cathedral and Giralda EUR 13 online (official page, 2026); the hours (11 to 18 on weekdays) differ between listings.
EXTRA[SEVILLE_ID] = attraction(6000, 11, 18, 13, 75, False, points=220)
EXTRA[GIRALDA_ID] = attraction(2000, 11, 18, 13, 40, False, points=150)
PACK["sites"] = {SEVILLE_ID: {
    "name": "Seville Cathedral and the Giralda", "real_name": "Catedral de Sevilla y la Giralda", "main": SEVILLE_ID,
    "description": "The largest Gothic cathedral in the world with its court of oranges, and beside it the Giralda, the minaret of the mosque "
                   "that stood there, with its belfry 104 m high.",
    "pieces": [SEVILLE_ID, GIRALDA_ID],
    "ground": "pad",
}}


# =============================================================================
# Alhambra
# =============================================================================

ALHAMBRA_ID = "alhambra"
ALCAZABA_ID, CHARLES_V_ID, ALH_WALLS_ID = "alhambra-alcazaba", "alhambra-palace-of-charles-v", "alhambra-walls"
ALH_UPPER_ID = "alhambra-partal-and-upper-town"
ALH_OSM = (37.1760548, -3.5881101)   # way 92528618: the outline of the walls
ALH_HEADING = 115.8                  # +Z along the hill's long axis, west-north-west to east-south-east
# Points below are (z along the axis, x across it to its right), metres from the OSM point, read from the OSM
# outlines (Douglas-Peucker simplified, 3.5 to 6 m): the walls (way 92528618), the Alcazaba (way 26935518).
ALH_WALL = [(-444, 93), (-407, 106), (-374, 87), (-369, 94), (-353, 88), (-357, 78), (-283, 47), (-253, 56), (-239, 76),
            (-190, 74), (-189, 88), (-175, 87), (-176, 69), (-54, 61), (24, 76), (18, 100), (24, 104), (31, 104), (38, 78),
            (87, 95), (87, 88), (122, 87), (129, 94), (129, 86), (163, 79), (183, 109), (193, 100), (180, 72), (230, 52),
            (233, 60), (235, 50), (261, 40), (268, 47), (265, 36), (278, 19), (299, 11), (282, -19), (282, -46), (204, -50),
            (205, -60), (195, -61), (194, -51), (172, -57), (136, -78), (144, -90), (138, -94), (130, -83), (78, -107),
            (76, -117), (73, -108), (30, -115), (35, -126), (21, -154), (10, -136), (-6, -143), (-36, -116), (-99, -128),
            (-127, -107), (-165, -118), (-191, -93), (-195, -101), (-209, -94), (-202, -80), (-334, -28), (-360, 18),
            (-382, 21), (-376, 29), (-441, 78)]
ALH_ALCAZABA = [(-398, 59), (-386, 77), (-382, 75), (-376, 84), (-371, 82), (-368, 89), (-361, 86), (-366, 73), (-301, 41),
                (-299, 45), (-290, 42), (-303, 3), (-307, 4), (-313, -7), (-307, -10), (-313, -20), (-322, -16), (-319, -8),
                (-328, -4), (-328, 3), (-355, 40), (-374, 15), (-382, 21), (-366, 42)]
CHARLES_V = [(-218.4, -22.0), (-202.6, 37.8), (-142.0, 21.8), (-157.8, -38.0)]      # the OSM square, 62 m a side (relation 2640220)
WALL_H, WALL_T = 9.0, 2.4


def zx(p):
    """A point (z, x) of the hill's frame as the model's (x, z)."""
    return (p[1], p[0])


def ring_walls(m, mat, pts, t, h, tower_h, tower_w, tower_mat, merlon=True):
    """A closed wall along the points, its short sides (the OSM towers' outlines) as towers."""
    n = len(pts)
    for i in range(n):
        a, b = zx(pts[i]), zx(pts[(i + 1) % n])
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        if length < 14.0:
            cx, cz = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
            dx, dz = b[0] - a[0], b[1] - a[1]
            deg = -math.degrees(math.atan2(dz, dx))
            obox(m, tower_mat, cx, cz, tower_w / 2, tower_w / 2, deg, 0.0, tower_h)
            obox(m, "concrete_light", cx, cz, tower_w / 2 + 0.3, tower_w / 2 + 0.3, deg, tower_h, tower_h + 1.0)
        else:
            wall_between(m, mat, a, b, t, 0.0, h)
            if merlon:
                wall_between(m, "concrete_light", a, b, t + 0.2, h, h + 0.9)


def charles_v(m):
    """The palace of Charles V: a square of 63 m, 17 m high, round court of about 30 m with two storeys of columns. In its own
    axes about its middle: +Z its west front, s and t along the OSM square's sides (south and east)."""
    def at(s, t):
        return -s, -t

    hh = 31.4
    wing = 16.4
    for (s0, s1, t0, t1) in ((-hh, hh, -hh, -hh + wing), (-hh, hh, hh - wing, hh), (-hh, -hh + wing, -hh + wing, hh - wing),
                             (hh - wing, hh, -hh + wing, hh - wing)):
        poly_prism(m, "render_ochre", [at(s0, t0), at(s1, t0), at(s1, t1), at(s0, t1)], 0.0, 17.0)
        poly_prism(m, "concrete_light", [at(s0 - 0.3, t0 - 0.3), at(s1 + 0.3, t0 - 0.3), at(s1 + 0.3, t1 + 0.3), at(s0 - 0.3, t1 + 0.3)], 17.0, 17.8)
    poly_prism(m, "concrete", [at(-hh - 0.2, -hh - 0.2), at(hh + 0.2, -hh - 0.2), at(hh + 0.2, -hh + 4.0), at(-hh - 0.2, -hh + 4.0)], 0.0, 1.0)
    # the colonnade of the round court: 24 columns on each of two storeys
    for storey, (y0, y1) in enumerate(((0.0, 7.0), (8.0, 15.0))):
        for k in range(24):
            a = 2 * math.pi * k / 24
            px, pz = at(14.2 * math.cos(a), 14.2 * math.sin(a))
            m.frustum("concrete_light", px, pz, 0.45, 0.4, y0, y1, seg=5)
        poly_prism(m, "concrete_light", [at(14.8 * math.cos(2 * math.pi * k / 16), 14.8 * math.sin(2 * math.pi * k / 16)) for k in range(16)], y1, y1 + 1.0)
    poly_prism(m, "paving", [at(14.0 * math.cos(2 * math.pi * k / 16), 14.0 * math.sin(2 * math.pi * k / 16)) for k in range(16)], 0.0, 0.2)
    # the main portals on two facades
    for sgn in (-1, 1):
        px, pz = at(0.0, sgn * (hh + 0.3))
        obox(m, "concrete_light", px, pz, 7.0, 0.5, 0.0, 0.0, 14.0)


def nasrid_palaces(m):
    """The Nasrid palaces: the Mexuar, the Comares block round the Court of the Myrtles (36.6 by 23.5 m) with the Comares
    tower (about 16 m square, 45 m), and the Palace of the Lions round its court (a patio about 28 by 16 m). Stylised blocks."""
    wall, roof = "render_ochre", "roof_red"
    # (x0, x1, z0, z1, height): the rooms, x across the hill (negative: north side), z along it
    for x0, x1, z0, z1, h in ((-70.0, -45.0, -246.0, -216.0, 9.0),      # the Mexuar
                              (-72.0, -50.0, -216.0, -199.0, 7.0),      # the Cuarto Dorado court side
                              (-118.0, -52.0, -199.0, -190.0, 10.0),    # Comares: west range
                              (-118.0, -52.0, -166.0, -154.0, 10.0),    # between the two courts
                              (-61.0, -52.0, -190.0, -166.0, 10.0),     # south range
                              (-102.0, -98.0, -190.0, -166.0, 10.0),    # the north gallery above the court
                              (-74.0, -66.0, -154.0, -126.0, 10.0),     # the Lions: north range
                              (-50.0, -42.0, -154.0, -126.0, 10.0),     # south range
                              (-74.0, -42.0, -126.0, -116.0, 10.0)):    # east range
        m.box(wall, x0, x1, 0.0, h, z0, z1)
        m.gable_roof(roof, x0 - 0.3, x1 + 0.3, z0 - 0.3, z1 + 0.3, h, 1.8, along="z" if (z1 - z0) > (x1 - x0) else "x")
    m.box("water", -96.0, -64.0, 0.0, 0.3, -180.0, -176.0)                                   # the long pool of the Myrtles
    m.box("paving", -98.0, -61.0, 0.0, 0.2, -190.0, -166.0)
    m.box("paving", -66.0, -50.0, 0.0, 0.2, -154.0, -126.0)
    m.frustum("concrete_light", -58.0, -140.0, 2.6, 2.6, 0.0, 1.6, seg=8)                  # the Fountain of the Lions
    for k in range(12):                                                                      # the Lions' court gallery
        a = 2 * math.pi * k / 12
        m.frustum("concrete_light", -58.0 + 6.5 * math.cos(a), -140.0 + 11.0 * math.sin(a), 0.25, 0.25, 0.0, 3.5, seg=4)
    # the Comares tower, 45 m, at the north end of the Myrtles court, and the lower tower of the Hall of Ambassadors
    m.box("render_cream", -117.0, -101.0, 0.0, 45.0, -180.0, -164.0)
    for y in (14.0, 30.0):
        for dx, dz, hx, hz in ((-117.1, -172.0, 0.1, 2.0), (-101.1, -172.0, 0.1, 2.0), (-109.0, -180.1, 2.0, 0.1), (-109.0, -163.9, 2.0, 0.1)):
            m.box("window", dx - hx, dx + hx, y, y + 4.0, dz - hz, dz + hz)
    m.box("concrete_light", -117.6, -100.4, 45.0, 46.0, -180.6, -163.4)
    for dx in (-117.6, -100.4):
        for dz in (-180.6, -163.4):
            m.box("concrete_light", dx - 0.5, dx + 0.5, 46.0, 48.5, dz - 0.5, dz + 0.5)
    m.box("render_cream", -109.0 - 4.0, -109.0 + 4.0, 0.0, 14.0, -156.0, -146.0)


def alcazaba(m):
    """The Alcazaba: the oldest part, a military fortress at the west end; its walls and towers, the Torre del Homenaje
    (26 m, base 12.1 by 10.5 m), the Torre de la Vela (16 m a side, about 27 m) and the ruined military quarter."""
    ring_walls(m, "render_ochre", ALH_ALCAZABA, 3.2, 13.0, 18.0, 7.0, "render_ochre")
    vx, vz = (64.0, -383.0)
    m.box("render_ochre", vx - 8.0, vx + 8.0, 0.0, 26.8, vz - 8.0, vz + 8.0)                       # the Torre de la Vela
    m.box("concrete_light", vx - 8.4, vx + 8.4, 26.8, 27.8, vz - 8.4, vz + 8.4)
    for dx, dz in ((-8.0, -8.0), (8.0, -8.0), (-8.0, 8.0), (8.0, 8.0)):
        m.box("concrete_light", vx + dx - 0.6, vx + dx + 0.6, 27.8, 29.2, vz + dz - 0.6, vz + dz + 0.6)
    m.box("render_ochre", 2.0 - 5.2, 2.0 + 5.2, 0.0, 26.0, -305.0 - 6.0, -305.0 + 6.0)             # the Torre del Homenaje
    m.box("concrete_light", 2.0 - 5.6, 2.0 + 5.6, 26.0, 27.0, -305.0 - 6.4, -305.0 + 6.4)
    # the military quarter: rows of low ruined houses round the parade ground
    for k in range(5):
        m.box("render_grey", 8.0 + 6.0 * k - 3.0, 8.0 + 6.0 * k + 3.0, 0.0, 3.5, -345.0, -337.0)
        m.box("render_grey", 8.0 + 6.0 * k - 3.0, 8.0 + 6.0 * k + 3.0, 0.0, 3.0, -330.0, -322.0)


def alhambra_walls(m):
    ring_walls(m, "render_ochre", ALH_WALL, WALL_T, WALL_H, 15.0, 7.0, "render_ochre")


# The upper Alhambra (below): what OSM maps inside the walls beside the palaces, as (z, x) points of the hill's frame. The
# hedged beds, the paths (width, points), the houses along the Calle Real (storeys, corners), the pools, the garden
# lawns (the Partal's, a parterre by the Puerta del Vino, the Secano's, the convent's two and the wood on the east end) and the trees.
ALH_BEDS = [
    [(-240.4, 16.5), (-227.4, 13.1), (-212.7, 23.5), (-209.6, 35.0), (-233.0, 37.5)],
    [(-126.2, -36.8), (-107.8, -42.4), (-100.7, -24.6), (-121.5, -19.4)], [(-80.1, -113.7), (-40.1, -113.0), (-71.5, -97.5)],
    [(134.8, 10.5), (143.2, 9.7), (143.9, 14.9), (135.2, 15.6)], [(135.1, 17.4), (139.2, 17.0), (139.8, 20.9), (135.5, 22.3)],
    [(139.7, 28.4), (141.5, 23.0), (143.3, 22.5), (144.2, 24.7), (140.2, 28.9)], [(135.3, 25.0), (139.2, 23.9), (137.5, 28.0), (135.4, 27.8)],
    [(126.0, 43.9), (137.8, 43.6), (139.4, 51.3), (136.9, 53.4), (129.2, 54.6), (126.4, 50.7)],
    [(139.8, 43.2), (148.3, 37.9), (151.9, 49.2), (143.7, 51.6), (141.3, 50.8)], [(138.9, 39.1), (140.4, 37.7), (144.0, 38.2), (139.4, 41.0)],
    [(131.1, 41.7), (134.4, 39.4), (136.5, 39.5), (137.0, 41.4)], [(126.0, 41.0), (131.2, 37.5), (132.2, 39.0), (127.0, 42.5)],
    [(125.8, 36.3), (130.3, 36.0), (125.9, 38.9)], [(125.2, 28.9), (131.2, 31.2), (130.9, 33.5), (125.7, 33.8)],
    [(126.5, 27.8), (133.9, 25.5), (134.0, 28.1), (131.8, 29.8)], [(141.6, 30.3), (144.6, 26.7), (145.8, 30.3), (142.5, 31.2)],
    [(140.9, 36.6), (141.7, 34.8), (147.4, 35.2), (147.8, 36.4), (146.5, 37.2)], [(154.1, 12.9), (157.0, 12.5), (157.7, 15.5), (154.7, 16.4)],
    [(153.6, 8.3), (155.9, 8.2), (156.5, 10.8), (153.9, 11.1)], [(145.7, 9.1), (152.1, 8.5), (152.3, 11.3), (145.9, 12.0)],
    [(145.7, 13.9), (151.9, 13.2), (152.3, 17.1), (146.2, 19.0)], [(140.9, 16.8), (144.2, 16.5), (144.6, 19.5), (141.5, 20.4)],
    [(103.2, 30.1), (108.1, 30.0), (122.8, 33.7), (122.8, 37.7), (103.3, 38.0)], [(118.8, 40.1), (123.6, 39.9), (123.9, 46.8), (119.2, 47.0)],
    [(103.0, 40.7), (109.7, 40.4), (110.0, 47.2), (103.3, 47.5)], [(100.7, 49.9), (118.8, 48.8), (124.1, 48.7), (124.3, 56.6), (100.8, 57.0)],
    [(49.4, 15.5), (51.2, 12.8), (58.8, 10.9), (59.9, 15.4), (50.0, 17.8)],
    [(41.1, 15.3), (45.6, 14.2), (48.1, 15.7), (48.6, 18.0), (42.0, 19.5)],
    [(39.4, 7.4), (43.8, 6.4), (46.3, 7.6), (46.8, 9.7), (45.2, 11.9), (40.8, 13.0)],
    [(48.7, 5.6), (55.8, 3.8), (57.4, 5.0), (58.5, 9.2), (50.8, 11.1), (48.0, 9.4)], [(99.5, -1.8), (104.2, -2.6), (104.8, 0.3), (100.1, 1.3)],
    [(100.5, 3.5), (105.0, 2.5), (105.8, 6.2), (101.2, 7.2)], [(88.6, 5.9), (98.2, 3.9), (99.0, 7.9), (89.4, 9.9)],
    [(87.5, 0.5), (97.3, -1.4), (97.9, 1.8), (88.1, 3.8)], [(77.7, 2.3), (85.0, 0.9), (85.6, 4.2), (78.4, 5.7)],
    [(78.9, 7.9), (86.4, 6.4), (87.2, 10.7), (79.7, 12.2)], [(62.3, 11.4), (76.5, 8.5), (77.3, 12.9), (63.2, 15.8)],
    [(7.0, 16.3), (11.4, 14.1), (15.4, 21.7), (9.7, 22.2)], [(3.6, 9.2), (7.8, 6.7), (10.5, 11.8), (5.9, 14.2)],
    [(-11.9, 18.4), (1.5, 10.4), (6.9, 22.3), (-9.6, 23.2)], [(-262.2, -10.7), (-259.4, -11.8), (-242.4, 32.7), (-245.2, 33.8)],
    [(8.7, -92.1), (11.2, -97.1), (83.5, -82.9), (82.4, -77.4)], [(-81.1, -48.4), (-71.0, -53.3), (-67.9, -46.8), (-78.0, -42.0)],
    [(-84.8, -56.2), (-74.7, -61.0), (-71.6, -54.6), (-81.7, -49.7)], [(-90.8, -65.8), (-82.2, -70.1), (-78.6, -62.7), (-87.2, -58.4)],
    [(-107.3, -53.8), (-93.9, -60.2), (-92.0, -56.2), (-105.3, -49.8)], [(-95.9, -75.4), (-79.0, -83.7), (-75.0, -75.6), (-91.9, -67.3)],
    [(-114.4, -66.0), (-100.4, -72.9), (-96.5, -64.8), (-110.4, -57.9)], [(12.5, -98.2), (14.8, -110.2), (25.1, -108.2), (22.8, -96.1)],
    [(107.4, -58.7), (108.2, -65.9), (116.4, -65.0), (115.6, -57.8)], [(98.3, -59.8), (99.3, -69.1), (106.4, -68.3), (105.4, -59.0)],
    [(84.4, -61.6), (86.2, -71.8), (98.0, -69.7), (96.3, -59.5)], [(73.7, -63.4), (75.5, -73.7), (85.0, -72.1), (83.2, -61.7)],
    [(62.9, -65.5), (64.7, -75.7), (74.2, -74.1), (72.5, -63.8)], [(52.5, -67.2), (54.3, -77.7), (63.8, -76.0), (62.0, -65.5)],
    [(41.8, -69.0), (43.6, -79.6), (53.1, -78.0), (51.3, -67.4)], [(31.3, -70.9), (33.1, -81.6), (42.6, -79.9), (40.8, -69.2)],
    [(77.3, -86.6), (79.6, -95.3), (87.6, -91.3), (84.6, -84.5)], [(66.9, -88.6), (69.5, -100.0), (78.4, -96.8), (76.5, -86.4)],
    [(56.8, -90.0), (59.3, -102.6), (68.1, -100.9), (65.6, -88.3)], [(44.9, -92.4), (47.3, -104.8), (57.8, -102.8), (55.3, -90.3)],
    [(35.2, -94.0), (37.6, -106.4), (45.9, -104.7), (43.5, -92.4)], [(24.2, -95.9), (26.6, -108.1), (35.9, -106.2), (33.5, -94.0)],
    [(-100.4, -40.1), (-91.6, -44.3), (-88.5, -37.8), (-97.3, -33.6)], [(-104.7, -48.9), (-95.9, -53.1), (-92.8, -46.7), (-101.6, -42.4)],
    [(-73.8, -80.3), (-66.4, -84.3), (-65.0, -81.6), (-72.3, -77.6)], [(-68.1, -87.4), (-60.8, -91.3), (-59.1, -88.2), (-66.4, -84.3)],
    [(-75.4, -83.4), (-68.1, -87.4), (-66.4, -84.3), (-73.8, -80.3)], [(-60.8, -91.3), (-53.9, -95.1), (-52.2, -92.0), (-59.1, -88.2)],
    [(-66.4, -84.3), (-59.1, -88.2), (-57.7, -85.5), (-65.0, -81.6)], [(-53.9, -95.1), (-46.2, -99.2), (-44.6, -96.1), (-52.2, -92.0)],
    [(-52.2, -92.0), (-44.6, -96.1), (-43.1, -93.4), (-50.7, -89.3)], [(-41.2, -81.8), (-39.2, -86.4), (-37.7, -83.2)],
    [(-40.6, -92.9), (-36.9, -94.8), (-39.2, -89.9)], [(-34.2, -96.2), (-30.2, -98.4), (-27.9, -93.6)],
    [(-38.0, -86.9), (-33.2, -85.1), (-36.5, -83.7)], [(-29.8, -86.6), (-27.5, -92.9), (-25.4, -88.4)],
    [(-36.4, -93.1), (-34.0, -94.2), (-31.4, -93.3), (-30.3, -90.9), (-31.2, -88.3), (-36.2, -88.1)],
    [(-46.2, -85.9), (-45.5, -87.9), (-43.6, -88.8), (-41.7, -88.1), (-40.8, -86.2), (-43.3, -83.4)],
    [(-54.5, -83.9), (-52.6, -84.8), (-49.8, -82.3), (-50.5, -80.3), (-52.3, -79.4), (-54.2, -80.1)],
    [(-64.1, -80.4), (-61.7, -81.7), (-58.4, -80.5), (-57.5, -78.7), (-60.7, -73.6)],
    [(-59.1, -88.2), (-52.2, -92.0), (-50.7, -89.3), (-57.7, -85.5)], [(85.2, -76.8), (86.0, -82.5), (110.8, -75.4), (110.4, -72.6)],
    [(-7.6, -70.5), (4.8, -74.2), (8.4, -61.9), (-3.9, -58.3)],
    [(34.1, 37.2), (36.1, 35.3), (49.2, 40.3), (55.6, 53.2), (51.6, 51.8), (43.4, 46.5)],
]
ALH_PATHS = [
    (2.4, [(-246.4, 44.0), (-242.3, 63.4), (-237.3, 70.2), (-233.5, 71.4), (-209.1, 69.2)]), (2.4, [(-209.1, 69.2), (-210.6, 59.2)]),
    (2.4, [(-137.3, 24.4), (-146.2, -10.3)]), (2.4, [(-65.2, -27.5), (-41.3, -38.8), (-56.6, -71.4)]),
    (2.4, [(-18.8, -72.7), (-20.9, -77.1), (-8.7, -81.3), (-8.1, -77.0), (7.1, -80.3)]), (2.4, [(25.3, 26.3), (29.7, 34.2)]),
    (2.4, [(-213.1, 7.2), (-228.0, 11.1)]), (2.4, [(-253.1, -11.6), (-236.8, 34.3), (-232.7, 41.4)]),
    (2.4, [(-231.3, -31.7), (-230.3, -29.6), (-265.9, -12.7), (-246.3, 35.6), (-246.4, 44.0)]),
    (5, [(-131.2, 30.2), (-26.3, 25.0), (25.3, 26.3)]), (2.4, [(-232.7, 41.4), (-213.2, 37.9), (-204.4, 42.2)]),
    (5, [(-65.2, -27.5), (-41.9, 26.0)]), (5, [(-192.5, 39.4), (-190.5, 47.1), (-184.1, 53.0), (-171.5, 58.4), (-136.3, 56.7)]),
    (2.4, [(-99.5, -77.4), (-31.6, -110.5)]), (2.4, [(-184.2, 73.1), (-184.7, 66.5), (-209.1, 69.2)]),
    (2.4, [(-184.1, 53.0), (-201.5, 55.1), (-204.4, 42.2)]), (2.4, [(-89.0, -56.0), (-56.6, -71.4)]), (2.4, [(-99.5, -77.4), (-94.5, -67.2)]),
    (5, [(-89.2, 59.4), (-89.2, 58.0), (-103.2, 56.9), (-133.0, 56.5)]), (2.4, [(-289.9, 6.4), (-257.6, 29.6), (-246.4, 44.0)]),
    (2.4, [(29.7, 34.2), (40.8, 46.7), (51.3, 53.8), (88.3, 59.9)]), (2.4, [(-144.0, -10.9), (-97.0, -23.2)]),
    (2.4, [(25.3, 26.3), (36.7, 15.2)]), (2.4, [(36.7, 15.2), (46.3, 13.1)]), (2.4, [(77.8, 6.7), (105.7, 1.0)]),
    (2.4, [(129.9, 60.0), (151.0, 55.5)]), (2.4, [(88.3, 59.9), (129.9, 60.0)]),
    (2.4, [(151.0, 55.5), (163.1, 49.3), (190.6, 29.1), (255.1, 10.7), (263.2, 3.5), (269.6, -19.3), (282.4, -24.4)]),
    (2.4, [(97.4, 60.3), (101.9, 28.6)]), (2.4, [(-204.4, 42.2), (-152.8, 29.0)]), (5, [(-131.2, 30.2), (-145.3, 32.2), (-152.8, 29.0)]),
    (2.4, [(-132.5, 21.6), (-134.3, 14.2), (-125.4, 12.0)]), (2.4, [(-152.8, 29.0), (-137.3, 24.4)]),
    (2.4, [(-31.6, -110.5), (-16.6, -120.6), (-6.6, -134.0)]), (2.4, [(-6.7, -100.1), (23.6, -95.5)]), (2.4, [(23.6, -95.5), (84.9, -83.6)]),
    (2.4, [(-78.0, -84.5), (-69.0, -65.5)]), (2.4, [(-94.5, -67.2), (-89.0, -56.0)]), (2.4, [(-24.0, -87.8), (-60.9, -72.2)]),
    (2.4, [(163.1, 49.3), (173.9, 54.1), (178.6, 64.7), (168.9, 69.0), (171.8, 75.3)]), (2.4, [(-97.0, -23.2), (-68.5, -34.5), (-65.2, -27.5)]),
    (2.4, [(155.9, 6.4), (144.2, 7.7)]), (2.4, [(152.8, 6.8), (154.0, 17.7)]), (2.4, [(154.0, 17.7), (145.4, 20.5)]),
    (2.4, [(154.0, 17.7), (159.0, 16.1), (155.9, 6.4)]), (2.4, [(117.7, 38.7), (118.1, 47.9)]), (2.4, [(111.0, 39.0), (100.3, 39.5)]),
    (2.4, [(111.4, 48.2), (111.0, 39.0)]), (2.4, [(128.2, 56.5), (153.5, 50.3)]), (2.4, [(127.8, 43.1), (137.0, 36.7), (147.1, 37.7)]),
    (2.4, [(132.6, 36.0), (124.7, 41.3)]), (2.4, [(133.3, 8.9), (134.8, 28.6)]), (2.4, [(124.0, 27.6), (145.4, 20.5)]),
    (2.4, [(128.5, 56.4), (128.3, 52.1), (125.3, 52.3), (124.0, 27.6)]), (2.4, [(144.8, 12.9), (144.2, 7.7), (133.3, 8.9)]),
    (2.4, [(125.1, 47.6), (99.0, 48.7)]), (2.4, [(149.0, 36.6), (138.7, 42.8), (124.8, 43.1)]), (2.4, [(153.5, 50.3), (143.8, 21.0)]),
    (2.4, [(141.8, 57.9), (137.0, 36.7)]), (2.4, [(50.1, 12.3), (60.1, 10.3)]), (2.4, [(60.1, 10.3), (77.8, 6.7)]),
    (2.4, [(58.7, 3.9), (61.8, 17.7)]), (2.4, [(39.3, 14.5), (37.6, 6.4), (44.1, 5.1)]), (2.4, [(61.8, 17.7), (106.9, 6.5)]),
    (2.4, [(5.6, 15.6), (28.6, 4.1)]), (2.4, [(23.2, 26.3), (10.4, 1.7), (1.4, 6.5)]), (2.4, [(10.4, 26.3), (1.4, 6.5), (-26.3, 25.0)]),
    (2.4, [(-60.3, -69.6), (-52.5, -52.9)]), (2.4, [(-70.2, -54.4), (-66.4, -46.3), (-48.7, -54.7)]), (2.4, [(-115.3, -31.2), (-126.0, -31.7)]),
    (2.4, [(-128.0, -39.0), (-122.0, -16.7)]), (2.4, [(-82.7, -48.5), (-70.2, -54.4), (-74.2, -63.0)]),
    (2.4, [(-97.0, -23.2), (-104.5, -39.6), (-90.0, -46.7)]), (2.4, [(-40.7, -69.9), (-39.0, -65.4), (-18.8, -72.7)]),
    (2.4, [(-48.4, -76.9), (-45.1, -68.2)]), (2.4, [(-45.1, -68.2), (-36.7, -71.3), (-40.0, -80.1)]), (2.4, [(-56.6, -71.4), (-47.8, -75.5)]),
    (2.4, [(-46.3, -83.5), (-42.0, -81.7), (-40.1, -86.2)]), (2.4, [(-48.4, -76.9), (-11.8, -91.3)]),
    (2.4, [(-41.1, -88.4), (-45.5, -90.1), (-47.3, -85.6)]), (2.4, [(-38.7, -89.5), (-35.8, -96.0), (-28.2, -92.8)]),
    (2.4, [(-60.9, -72.2), (-65.2, -80.6)]), (2.4, [(-29.8, -100.1), (-24.0, -87.8)]), (2.4, [(-37.7, -87.3), (-31.0, -84.9), (-28.2, -92.8)]),
    (2.4, [(-80.4, -72.2), (-29.8, -100.1)]), (2.4, [(132.8, -52.5), (132.5, -65.1)]), (2.4, [(21.7, -67.0), (10.3, -64.9)]),
    (2.4, [(56.6, -50.7), (59.0, -50.4), (59.6, -55.6), (57.1, -55.9)]), (2.4, [(63.5, -47.3), (133.0, -43.0), (132.8, -52.5), (65.3, -62.0)]),
    (2.4, [(50.0, -63.8), (48.3, -48.2)]), (2.4, [(36.0, -65.4), (34.2, -49.1)]), (2.4, [(28.6, -66.2), (26.7, -49.5)]),
    (2.4, [(57.1, -55.9), (54.6, -56.1), (54.0, -51.0), (56.6, -50.7)]), (2.4, [(119.9, -48.0), (132.9, -46.7)]),
    (2.4, [(93.0, -50.7), (103.7, -49.6)]), (2.4, [(78.0, -52.2), (88.1, -51.2)]), (2.4, [(59.4, -54.2), (73.7, -52.6)]),
    (2.4, [(113.9, -55.2), (113.3, -44.2)]), (2.4, [(98.8, -57.3), (97.8, -45.1)]), (2.4, [(83.2, -46.0), (83.9, -59.4)]),
    (2.4, [(67.9, -47.0), (69.0, -61.5)]), (5, [(39.4, 30.7), (59.3, 25.7)]), (5, [(25.3, 26.3), (34.5, 27.0), (39.4, 30.7)]),
    (2.4, [(-228.0, 11.1), (-241.1, 14.5)]), (5, [(-136.3, 56.7), (-133.0, 56.5), (-131.2, 30.2)]),
    (2.4, [(132.5, -65.1), (178.8, -48.9), (267.1, -33.2), (269.6, -19.3)]), (2.4, [(-253.1, -11.6), (-217.7, -26.3)]),
    (2.4, [(32.2, 38.3), (34.6, 35.7), (31.2, 30.6), (28.7, 32.2)]), (2.4, [(-231.9, -33.0), (-232.5, -34.2), (-217.3, -41.4), (-216.6, -40.1)]),
    (2.4, [(-132.5, 49.0), (-85.1, 52.5), (-85.0, 54.3), (-66.9, 53.6), (-67.7, 36.5)]),
    (2.4, [(-10.9, -109.1), (-10.6, -107.8), (-5.6, -108.7), (-3.5, -103.5), (11.4, -103.6), (12.0, -113.2), (28.5, -108.7), (65.0, -102.9), (88.6, -91.8), (84.9, -83.6)]),
    (2.4, [(7.4, -73.2), (116.6, -57.0), (122.6, -68.3)]),
    (2.4, [(-11.2, -115.4), (-8.9, -115.9), (-8.6, -114.4), (-11.9, -113.6), (-10.9, -109.1)]), (2.4, [(-13.7, -90.6), (-10.7, -80.7)]),
    (2.4, [(8.9, -82.4), (8.5, -88.5), (131.5, -65.5)]), (2.4, [(88.0, -83.0), (126.3, -71.0)]),
    (2.4, [(-12.4, -119.3), (-10.4, -119.7), (-7.4, -125.2), (24.3, -113.3), (69.1, -104.9), (82.1, -100.2), (100.4, -87.7), (130.2, -78.1), (130.5, -74.2)]),
    (2.4, [(-8.7, -81.3), (-9.3, -87.7), (1.4, -87.8)]), (2.4, [(130.5, -74.2), (132.9, -73.8), (132.5, -65.1)]),
    (2.4, [(-88.7, -121.3), (-83.1, -117.8), (-67.7, -113.1), (-41.8, -114.2), (-31.6, -110.5)]),
    (2.4, [(-101.3, -115.0), (-101.3, -117.7), (-90.2, -123.4), (-88.7, -121.3)]), (2.4, [(-107.0, -93.3), (-104.8, -111.8), (-101.3, -115.0)]),
    (2.4, [(-209.4, -28.5), (-201.3, -30.8), (-204.5, -37.5)]), (2.4, [(-265.9, -12.7), (-276.6, -39.4), (-299.7, -29.1), (-306.6, -31.1)]),
]
ALH_HOUSES = [
    (1, [(-82.8, -118.4), (-81.9, -121.5), (-66.7, -117.3), (-67.5, -114.2)]),
    (2, [(-232.4, 47.1), (-215.0, 43.3), (-212.8, 53.4), (-230.2, 57.2)]), (1, [(-1.6, -19.2), (14.8, -32.9), (20.3, -21.2), (5.9, -3.1)]),
    (3, [(-24.7, -14.7), (-11.9, -21.7), (-5.4, -9.8), (-18.3, -2.8)]), (4, [(-112.8, 41.6), (-100.1, 37.5), (-99.2, 49.6), (-112.5, 50.1)]),
    (1, [(-83.5, 3.9), (-52.2, 11.1), (-51.3, 21.7), (-76.4, 24.4)]), (2, [(-100.6, 30.5), (-88.5, 30.0), (-88.1, 37.0), (-100.1, 37.5)]),
    (3, [(-88.5, 30.0), (-69.5, 29.3), (-69.2, 36.0), (-87.3, 48.7)]), (3, [(-82.8, 36.5), (-69.2, 36.0), (-68.4, 51.1), (-82.8, 51.7)]),
    (2, [(-69.5, 29.3), (-59.7, 28.9), (-59.4, 36.1), (-69.2, 36.5)]), (2, [(-113.2, 31.0), (-102.4, 30.6), (-102.2, 34.6), (-112.9, 38.3)]),
    (3, [(-33.9, -5.7), (-24.2, -10.0), (-21.4, -3.9), (-31.4, 0.4)]), (3, [(-59.0, -17.3), (-38.6, -26.6), (-30.4, -7.2), (-54.9, -8.7)]),
    (3, [(-30.2, 8.5), (-20.3, 2.2), (-14.6, 12.5), (-27.2, 20.6)]), (2, [(-59.7, 28.9), (-36.1, 29.2), (-38.7, 41.7), (-59.4, 36.1)]),
    (1, [(-59.4, 36.1), (-38.7, 41.7), (-39.6, 51.8), (-58.7, 50.5)]), (2, [(-241.8, 47.4), (-232.8, 45.5), (-229.4, 60.7), (-238.5, 62.7)]),
]
ALH_POOLS = [
    [(-100.7, -113.8), (-88.5, -89.9), (-76.7, -95.9), (-88.8, -119.8)], [(-41.4, -63.6), (-31.4, -39.9), (-25.8, -42.3), (-35.7, -66.0)],
    [(140.4, -21.0), (112.6, -20.5), (112.5, -26.2), (140.3, -26.7)], [(-89.2, -49.2), (-87.1, -44.8), (-83.9, -46.3), (-86.0, -50.8)],
    [(-63.7, -58.8), (-61.4, -54.4), (-59.0, -55.6), (-61.3, -60.0)], [(-57.7, -44.6), (-55.1, -39.4), (-53.4, -40.2), (-55.9, -45.4)],
    [(-76.7, -2.8), (-76.3, 0.2), (-60.6, -2.1), (-61.0, -5.1)], [(93.0, 27.1), (90.1, 26.7), (87.3, 46.1), (90.2, 46.5)],
    [(112.9, 47.3), (115.7, 47.2), (115.3, 40.5), (112.6, 40.6)],
]
ALH_LAWNS = [
    [(-70.4, -42.1), (-97.9, -29.2), (-115.3, -66.2), (-31.7, -109.1), (-23.1, -87.7), (-55.7, -74.2), (-51.0, -62.7), (-29.8, -71.0), (-23.7, -54.7), (-10.6, -59.5), (-7.0, -58.8), (-3.2, -49.0), (-24.3, -40.5), (-23.1, -37.6), (-39.3, -30.5), (-40.6, -33.4), (-61.9, -24.2)],
    [(-220.7, -5.9), (-225.0, -21.5), (-249.5, -9.6), (-241.7, 12.8), (-228.5, 9.3), (-231.8, -3.1)],
    [(96.3, 57.7), (123.2, 58.2), (134.0, 57.0), (155.2, 51.4), (145.0, 20.5), (160.0, 16.7), (156.8, -2.2), (130.1, 2.6), (132.1, 18.6), (100.1, 23.2)],
    [(11.0, -71.5), (1.2, -106.5), (2.1, -118.9), (35.4, -109.3), (71.0, -104.6), (82.0, -102.8), (104.5, -87.8), (130.1, -81.4), (134.3, -71.4), (133.9, -53.2), (143.8, -51.8), (144.2, -35.7), (108.5, -35.3), (84.6, -35.6), (70.0, -32.7), (72.2, -25.8), (55.3, -22.7), (52.6, -36.5), (23.6, -31.1), (18.8, -53.2), (17.2, -54.1)],
    [(117.5, -6.7), (117.7, 4.8), (153.8, -5.4), (151.5, -50.7), (143.8, -51.8), (144.2, -35.7), (144.1, -7.2)],
    [(134.3, -71.4), (140.0, -71.0), (163.1, -47.6), (177.3, -43.6), (262.6, -29.9), (264.6, -21.0), (251.2, -14.8), (237.5, -3.7), (204.5, -2.6), (190.7, 6.0), (161.2, 7.5), (159.9, -3.3), (153.8, -5.4), (151.5, -50.7), (133.9, -53.2)],
]
ALH_TREES = [
    (-90.3, -85.5), (-93.5, -91.9), (-87.4, -73.4), (-75.8, -49.4), (-100.5, -106.4), (-80.1, -56.6), (-97.4, -100.0), (-83.7, -65.7),
    (-14.1, -76.4), (-49.9, -64.7), (-78.7, -112.7), (-107.9, -49.5), (-110.1, -55.7), (22.8, -73.8), (11.4, 18.9), (7.0, 8.6), (0.1, 12.6),
    (-2.3, 19.4), (19.7, 9.7), (-8.6, 17.7), (-4.3, 15.2), (-106.2, 53.5), (-115.1, 52.3), (-123.9, 51.1), (-142.5, 49.3), (-148.2, 49.5),
    (-153.8, 49.6), (-162.0, 49.9), (-169.7, 50.1), (-176.2, 49.7), (-182.0, 46.1), (-187.8, 42.6), (-268.1, -2.6), (-264.4, 7.0), (-260.7, 16.2),
    (-256.5, 26.8), (-33.7, -90.6), (-60.5, -78.4), (36.8, 26.5), (34.8, 12.2), (31.0, 1.9), (30.2, -1.3), (23.0, -10.5), (19.9, -9.1),
    (10.2, -4.1), (-41.7, 19.4), (-50.2, 15.3), (-49.6, 18.4), (-50.7, 12.6), (-257.4, 41.9), (4.0, -88.1),
]
# The Parador de San Francisco, the convent of 1495: its ranges round two courts (relation 2640382 and its parts).
ALH_CONVENT = [
    (2, [(39.1, -31.7), (50.2, -33.9), (53.4, -19.0), (41.9, -17.0)]), (2, [(30.9, -16.4), (37.9, -17.6), (39.9, -2.1), (36.2, -1.4)]),
    (2, [(37.7, -11.8), (71.3, -17.4), (72.7, -8.1), (39.9, -2.1)]), (2, [(63.1, -6.4), (87.9, -10.8), (88.4, -0.3), (65.4, 4.0)]),
    (3, [(74.7, -31.2), (108.7, -34.5), (110.3, -24.6), (76.8, -21.6)]), (3, [(101.6, -26.0), (110.3, -26.0), (113.3, -9.9), (103.2, -9.0)]),
    (3, [(90.6, -10.4), (113.3, -11.4), (114.4, -5.0), (92.4, -1.2)]), (1, [(114.3, -17.8), (144.2, -18.4), (144.1, -7.2), (114.1, -6.6)]),
]
# The dug-out palaces and houses, as footings: simplified, the ones without an outline in OSM are estimated.
ALH_RUINS = [[(-175.4, 38.5), (-173.5, 50.1), (-150.4, 46.5), (-151.6, 32.9)], [(229.9, 8.4), (202.1, 10.6), (200.8, 1.2), (229.2, 0.8)],
             [(-20.0, 32.0), (14.0, 33.0), (12.0, 56.0), (-14.0, 54.0)], [(-10.0, 38.0), (6.0, 38.5), (5.0, 50.0), (-8.0, 49.0)],
             [(168.0, 44.0), (186.0, 30.0), (198.0, 46.0), (180.0, 58.0)], [(-10.0, -103.0), (18.0, -98.0), (16.0, -90.5), (-9.0, -92.5)]]


def alh_flat(m, mat, pts, y):
    """A flat piece of ground of any outline (z, x points), by clipping its ears."""
    if math.fsum(a[0] * b[1] - b[0] * a[1] for a, b in zip(pts, pts[1:] + pts[:1])) < 0:
        pts = pts[::-1]
    left = list(pts)

    def turn(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    while len(left) > 2:
        for i in range(len(left)):
            a, b, c = left[i - 1], left[i], left[(i + 1) % len(left)]
            if len(left) == 3 or (turn(a, b, c) > 1e-9 and not any(
                    turn(a, b, p) >= 0 and turn(b, c, p) >= 0 and turn(c, a, p) >= 0 for p in left if p not in (a, b, c))):
                m.face(mat, [(x, y, z) for z, x in (a, b, c)], (a[1], -100.0, a[0]))
                left.pop(i)
                break
        else:
            raise ValueError("an outline that crosses itself")


def alh_windows(m, p, q, centre, count, width, levels, mat="window"):
    """Flat openings, evenly spaced, on the wall from p to q (z, x) on the side away from centre."""
    ln = math.dist(p, q)
    uz, ux = (q[0] - p[0]) / ln, (q[1] - p[1]) / ln
    oz, ox = -ux, uz
    if (p[0] - centre[0]) * oz + (p[1] - centre[1]) * ox < 0:
        oz, ox = -oz, -ox
    for i in range(count):
        s = ln * (i + 0.5) / count
        z, x = p[0] + s * uz + 0.06 * oz, p[1] + s * ux + 0.06 * ox
        for y0, y1 in levels:
            m.face(mat, [(x - ux * width / 2, y0, z - uz * width / 2), (x + ux * width / 2, y0, z + uz * width / 2),
                         (x + ux * width / 2, y1, z + uz * width / 2), (x - ux * width / 2, y1, z - uz * width / 2)], (centre[1], (y0 + y1) / 2, centre[0]))


def alh_hip(m, corners, y, rise, share=0.45):
    """A hipped tiled roof over four corners (z, x) in order, its ridge along the longer way; the hips run in by share of its width."""
    a, b, c, d = corners
    if math.dist(a, b) + math.dist(c, d) < math.dist(b, c) + math.dist(d, a):
        a, b, c, d = b, c, d, a
    e0, e1 = [((p[0] + q[0]) / 2, (p[1] + q[1]) / 2) for p, q in ((d, a), (b, c))]
    t = min(0.42, share * math.dist(b, c) / math.dist(e0, e1))
    r0, r1 = [(p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1])) for p, q in ((e0, e1), (e1, e0))]
    pts = [(x, y, z) for z, x in (a, b, c, d)] + [(x, y + rise, z) for z, x in (r0, r1)]
    m.solid("roof_red", pts, [(0, 1, 2, 3), (0, 1, 5), (0, 5, 4), (2, 3, 4), (2, 4, 5), (3, 0, 4), (1, 2, 5)])


def alh_cap(m, corners, y, rise):
    """A tiled pyramid over four corners (z, x)."""
    top = (math.fsum(p[1] for p in corners) / 4, y + rise, math.fsum(p[0] for p in corners) / 4)
    m.solid("roof_red", [(x, y, z) for z, x in corners] + [top], [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])


def alh_house(m, plan, storeys, wall="render_cream", rise=None):
    """A house on four corners (z, x) with a hipped tiled roof and windows on all sides."""
    h = 3.1 * storeys + 0.6
    poly_prism(m, wall, [zx(p) for p in plan], 0.0, h)
    cz, cx = math.fsum(p[0] for p in plan) / 4, math.fsum(p[1] for p in plan) / 4
    eaves = []
    for p in plan:
        r = math.hypot(p[0] - cz, p[1] - cx)
        eaves.append((p[0] + 0.5 * (p[0] - cz) / r, p[1] + 0.5 * (p[1] - cx) / r))
    span = min(math.dist(plan[0], plan[1]), math.dist(plan[1], plan[2]))
    alh_hip(m, eaves, h, min(3.2, 0.22 * span) if rise is None else rise)
    for p, q in zip(plan, plan[1:] + plan[:1]):
        alh_windows(m, p, q, (cz, cx), max(1, int(math.dist(p, q) / 4.5)), 1.0, [(1.4 + 3.1 * s, 2.9 + 3.1 * s) for s in range(storeys)])


def alh_frame(origin, along):
    """Points of a building's own axes, u along it from origin and v to its left, as (z, x)."""
    r = math.hypot(*along)
    uz, ux = along[0] / r, along[1] / r
    return lambda u, v: (origin[0] + u * uz - v * ux, origin[1] + u * ux + v * uz)


def alh_rect(at, u0, u1, v0, v1):
    return [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]


def alh_block(m, mat, corners, y0, y1):
    poly_prism(m, mat, [zx(p) for p in corners], y0, y1)


def alh_tree(m, z, x, k):
    r = 2.6 + (k % 3) * 0.5
    m.frustum("bark", x, z, 0.3, 0.25, 0.0, 2.4, seg=5)
    m.ellipsoid(("leaf_green", "leaf_dark", "leaf_olive")[k % 3], x, 2.0 + r, z, r, r * 1.05, r, seg=6, rings=4)


def alh_cypress(m, z, x, k):
    m.frustum("leaf_dark", x, z, 0.8, 1.15, 0.0, 2.6, seg=6)
    m.frustum("leaf_dark", x, z, 1.15, 0.0, 2.6, 10.0 + (k % 3) * 1.2, seg=6)


def alh_within(pts, z, x, margin):
    """Whether a point lies in an outline, no nearer than margin to its sides."""
    within = False
    for a, b in zip(pts, pts[1:] + pts[:1]):
        dz, dx = b[0] - a[0], b[1] - a[1]
        t = max(0.0, min(1.0, ((z - a[0]) * dz + (x - a[1]) * dx) / (dz * dz + dx * dx)))
        if math.hypot(z - a[0] - t * dz, x - a[1] - t * dx) < margin:
            return False
        if (a[1] > x) != (b[1] > x) and z < dz * (x - a[1]) / dx + a[0]:
            within = not within
    return within


def alh_gardens(m):
    """Lawns, paths, beds between clipped hedges, pools, the footings of the dug-out palaces, and trees."""
    for i, lawn in enumerate(ALH_LAWNS):
        alh_flat(m, "leaf_olive" if i == len(ALH_LAWNS) - 1 else "grass", lawn, 0.12)
    for width, line in ALH_PATHS:
        for a, b in zip(line, line[1:]):
            wall_between(m, "paving" if width > 3 else "gravel", zx(a), zx(b), width, 0.0, 0.3 if width > 3 else 0.24)
    for bed in ALH_BEDS:
        cz, cx = math.fsum(p[0] for p in bed) / len(bed), math.fsum(p[1] for p in bed) / len(bed)
        reach = min(math.dist(p, (cz, cx)) for p in bed)
        alh_block(m, "leaf_dark", bed, 0.0, 0.9)
        if reach > 1.6:                                  # planting inside the hedge
            t = 1.0 - 0.8 / reach
            alh_block(m, "leaf_green", [(cz + t * (z - cz), cx + t * (x - cx)) for z, x in bed], 0.5, 0.98)
    for pool in ALH_POOLS:
        cz, cx = math.fsum(p[0] for p in pool) / len(pool), math.fsum(p[1] for p in pool) / len(pool)
        rim = [(z + 0.7 * (z - cz) / math.hypot(z - cz, x - cx), x + 0.7 * (x - cx) / math.hypot(z - cz, x - cx)) for z, x in pool]
        alh_block(m, "concrete_light", rim, 0.0, 0.42)
        alh_block(m, "water", pool, 0.2, 0.5)
    for ruin in ALH_RUINS:
        for a, b in zip(ruin, ruin[1:] + ruin[:1]):
            wall_between(m, "render_grey", zx(a), zx(b), 0.8, 0.0, 0.8)
    for k, (z, x) in enumerate(ALH_TREES):
        alh_tree(m, z, x, k)
    # The walk of cypresses to the Generalife's gate, a few more in the gardens, and the wood at the east end.
    line, k = [(163.0, 52.5), (194.0, 28.5), (256.0, 9.0)], 0
    for a, b in zip(line, line[1:]):
        ln = math.dist(a, b)
        steps = int(ln / 8.0)
        oz, ox = -(b[1] - a[1]) / ln * 3.0, (b[0] - a[0]) / ln * 3.0
        for i in range(steps):
            t = (i + 0.5) / steps
            for s in (-1, 1):
                alh_cypress(m, a[0] + t * (b[0] - a[0]) + s * oz, a[1] + t * (b[1] - a[1]) + s * ox, k)
                k += 1
    for z, x in ((-70.9, -62.6), (-62.3, -47.0), (-26.0, -98.0), (-44.0, -101.0), (118.0, -31.5), (126.0, -31.5), (134.0, -31.5), (20.0, -38.0), (24.0, -48.0)):
        alh_cypress(m, z, x, k)
        k += 1
    for i in range(12):
        for j in range(5):
            z, x = 140.0 + 11.0 * i + 3.0 * (j % 2), -62.0 + 13.0 * j + 2.0 * (i % 3)
            if alh_within(ALH_LAWNS[-1], z, x, 4.0):
                alh_tree(m, z, x, i + 2 * j)


def alh_partal(m):
    """The Partal: the portico of five arches before its pool, the Torre de las Damas behind it, a wing at its west end, its oratory."""
    at = alh_frame((-120.8, -110.6), (30.5, -15.4))
    for u0, u1, v0, v1 in ((0.0, 34.2, -0.4, 1.4), (0.0, 5.0, 1.4, 16.9), (5.0, 8.0, 1.4, 5.0), (31.2, 34.2, 1.4, 5.0)):
        alh_block(m, "render_ochre", alh_rect(at, u0, u1, v0, v1), 0.0, 6.6)
    alh_block(m, "paving", alh_rect(at, 8.0, 31.2, 1.4, 6.4), 0.0, 0.34)
    alh_block(m, "render_cream", alh_rect(at, 8.0, 31.2, 4.4, 5.0), 4.9, 6.6)
    for u in (8.3, 12.4, 16.7, 22.5, 26.8, 30.9):        # slender columns, the middle arch the widest
        z, x = at(u, 4.7)
        m.frustum("concrete_light", x, z, 0.24, 0.2, 0.3, 4.0, seg=6)
        alh_block(m, "render_cream", alh_rect(at, u - 0.75, u + 0.75, 4.42, 4.98), 3.9, 4.95)
    alh_hip(m, alh_rect(at, -0.4, 34.6, -0.8, 5.5), 6.6, 1.8)
    alh_hip(m, alh_rect(at, -0.35, 5.4, 2.6, 17.3), 6.6, 1.6)
    alh_block(m, "render_ochre", alh_rect(at, 21.2, 27.9, -5.9, 1.2), 0.0, 14.0)
    square = alh_rect(at, 21.2, 27.9, -5.9, 1.2)
    for a, b in zip(square, square[1:] + square[:1]):
        alh_windows(m, a, b, at(24.5, -2.4), 3, 0.9, [(9.6, 11.8)])
    alh_cap(m, alh_rect(at, 20.7, 28.4, -6.4, 1.7), 14.0, 2.4)
    alh_house(m, [(-82.8, -118.4), (-81.9, -121.5), (-66.7, -117.3), (-67.5, -114.2)], 1, "render_ochre", 1.6)


def alh_church(m):
    """Santa Maria de la Alhambra (1581 to 1618): a Latin cross of brick under tiled roofs, with one tower (heights estimated)."""
    at = alh_frame((-125.35, 12.2), (35.5, -7.6))
    for u0, u1, v0, v1, h, rise in ((0.0, 29.0, -6.4, 6.4, 13.0, 3.6), (17.7, 29.7, -12.9, 11.9, 13.0, 3.5), (28.0, 36.3, -5.9, 5.7, 12.0, 3.0)):
        alh_block(m, "brick_yellow", alh_rect(at, u0, u1, v0, v1), 0.0, h)
        alh_block(m, "concrete_light", alh_rect(at, u0 - 0.3, u1 + 0.3, v0 - 0.3, v1 + 0.3), h, h + 0.5)
        alh_hip(m, alh_rect(at, u0 - 0.3, u1 + 0.3, v0 - 0.3, v1 + 0.3), h + 0.5, rise, share=0.3)
    for v in (-6.4, 6.4):
        alh_windows(m, at(0.0, v), at(17.7, v), at(9.0, 0.0), 3, 1.5, [(7.0, 10.5)])
    for v in (-12.9, 11.9):
        alh_windows(m, at(17.7, v), at(29.7, v), at(23.7, 0.0), 1, 2.0, [(6.5, 10.5)])
    alh_windows(m, at(0.0, -1.6), at(0.0, 1.6), at(9.0, 0.0), 1, 2.6, [(0.3, 5.0)], mat="door")
    alh_windows(m, at(0.0, -1.6), at(0.0, 1.6), at(9.0, 0.0), 1, 1.8, [(7.5, 10.0)])
    alh_block(m, "brick_yellow", alh_rect(at, 29.0, 34.4, -11.0, -5.6), 0.0, 22.0)
    alh_block(m, "concrete_light", alh_rect(at, 28.7, 34.7, -11.3, -5.3), 22.0, 22.6)
    square = alh_rect(at, 29.4, 34.0, -10.6, -6.0)
    alh_block(m, "brick_yellow", square, 22.6, 26.6)
    for a, b in zip(square, square[1:] + square[:1]):
        alh_windows(m, a, b, at(31.7, -8.3), 2, 1.1, [(23.2, 25.8)])
    alh_cap(m, alh_rect(at, 29.0, 34.4, -11.0, -5.6), 26.6, 3.4)


def upper_alhambra(m):
    """The Partal and the upper Alhambra: gardens, church, convent, the houses of the Calle Real and the Puerta del Vino."""
    alh_gardens(m)
    alh_partal(m)
    alh_church(m)
    for storeys, plan in ALH_CONVENT:                    # and the convent's little bell tower
        alh_house(m, plan, storeys, "render_ochre" if storeys > 2 else "render_cream")
    at = alh_frame((61.0, -5.0), (24.8, -4.4))
    square = alh_rect(at, 0.0, 4.4, 0.0, 4.4)
    alh_block(m, "brick_yellow", square, 0.0, 15.0)
    for a, b in zip(square, square[1:] + square[:1]):
        alh_windows(m, a, b, at(2.2, 2.2), 1, 1.4, [(11.4, 14.0)])
    alh_cap(m, alh_rect(at, -0.4, 4.8, -0.4, 4.8), 15.0, 2.4)
    for i, (storeys, plan) in enumerate(ALH_HOUSES):
        alh_house(m, plan, storeys, ("render_cream", "render_grey", "render_ochre")[i % 3])
    gate = [(-243.2, 39.2), (-235.9, 37.6), (-234.2, 45.8), (-241.5, 47.4)]
    alh_block(m, "render_ochre", gate, 0.0, 10.0)
    alh_hip(m, gate, 10.0, 1.8)
    for a, b in ((gate[3], gate[0]), (gate[1], gate[2])):
        alh_windows(m, a, b, (-238.7, 42.5), 1, 3.2, [(0.0, 5.6)], mat="door")
        alh_windows(m, a, b, (-238.7, 42.5), 2, 1.0, [(7.0, 9.0)])


def charles_v_place():
    """The palace's middle and the bearing of its west front, from the OSM square (its corners are in the hill's frame)."""
    z, x = (math.fsum(p[i] for p in CHARLES_V) / 4 for i in (0, 1))
    h = math.radians(ALH_HEADING)
    at = move(ALH_OSM[0], ALH_OSM[1], z * math.sin(h) + x * math.cos(h), z * math.cos(h) - x * math.sin(h))
    east = math.degrees(math.atan2(CHARLES_V[3][1] - CHARLES_V[0][1], CHARLES_V[3][0] - CHARLES_V[0][0]))
    return game_origin(ALH_OSM, at), round(ALH_HEADING + east + 180.0, 1)


ALH_LAT, ALH_LON = piece_at(nasrid_palaces, ALHAMBRA_ID, ALH_OSM, ALH_HEADING)
ALC_LAT, ALC_LON = piece_at(alcazaba, ALCAZABA_ID, ALH_OSM, ALH_HEADING)
ALW_LAT, ALW_LON = piece_at(alhambra_walls, ALH_WALLS_ID, ALH_OSM, ALH_HEADING)
ALU_LAT, ALU_LON = piece_at(upper_alhambra, ALH_UPPER_ID, ALH_OSM, ALH_HEADING)
CV_MID, CV_HEADING = charles_v_place()
CV_LAT, CV_LON = piece_at(charles_v, CHARLES_V_ID, CV_MID, CV_HEADING)


@landmark(
    ALHAMBRA_ID, "Nasrid Palaces",
    "The palaces of the Nasrid sultans in the Alhambra of Granada, of the 14th century: the Mexuar, the Court of the Myrtles with its pool, the "
    "Comares tower, 45 m high over the ravine, and the Palace of the Lions round its fountain. Open to visitors by the hour.",
    "Palacios Nazaríes",
    dict(latitude=ALH_LAT, longitude=ALH_LON, heading_deg=ALH_HEADING, osm="way/279110939"),
    storeys=3, jobs=150, basement_levels=0, depth_m=4.0, recentre=False)
def alhambra(m):
    nasrid_palaces(m)
    finish(m, ALHAMBRA_ID)


@landmark(
    ALCAZABA_ID, "Alcazaba of the Alhambra",
    "The fortress at the west end of the Alhambra, its oldest part, of the 13th century: thick walls, the Torre del Homenaje, the Torre de la "
    "Vela with its view over Granada, and the foundations of the garrison's houses.",
    "Alcazaba de la Alhambra",
    dict(latitude=ALC_LAT, longitude=ALC_LON, heading_deg=ALH_HEADING, osm="way/26935518"),
    storeys=3, jobs=60, basement_levels=0, depth_m=4.0, recentre=False)
def alhambra_alcazaba(m):
    alcazaba(m)
    finish(m, ALCAZABA_ID)


@landmark(
    CHARLES_V_ID, "Palace of Charles V",
    "The emperor's Renaissance palace in the middle of the Alhambra, begun in 1527: a square block 63 m a side round a circular courtyard "
    "with two storeys of columns. It has the Museum of the Alhambra. Free to enter.",
    "Palacio de Carlos V",
    dict(latitude=CV_LAT, longitude=CV_LON, heading_deg=CV_HEADING, osm="relation/2640220"),
    storeys=2, jobs=70, basement_levels=0, depth_m=4.0, recentre=False)
def alhambra_charles_v(m):
    charles_v(m)
    finish(m, CHARLES_V_ID)


@landmark(
    ALH_UPPER_ID, "Partal and upper Alhambra",
    "The gardens and the old town between the palaces and the east walls of the Alhambra: the Partal, a portico of the early 14th century before its "
    "long pool, the church of Santa Maria, the convent of San Francisco, now a Parador, the Calle Real and gardens between clipped hedges.",
    "Partal y Alhambra Alta",
    dict(latitude=ALU_LAT, longitude=ALU_LON, heading_deg=ALH_HEADING, osm="way/117357971"),
    storeys=3, jobs=60, basement_levels=0, depth_m=4.0, recentre=False)
def alhambra_upper(m):
    upper_alhambra(m)
    finish(m, ALH_UPPER_ID)


@landmark(
    ALH_WALLS_ID, "Walls and towers of the Alhambra",
    "The walls round the Sabika hill in Granada with their towers, 740 m from end to end, that close the Nasrid sultans' palace city.",
    "Murallas de la Alhambra",
    dict(latitude=ALW_LAT, longitude=ALW_LON, heading_deg=ALH_HEADING, osm="way/92528618"),
    storeys=2, jobs=20, basement_levels=0, depth_m=4.0, recentre=False)
def alhambra_wall_ring(m):
    alhambra_walls(m)
    finish(m, ALH_WALLS_ID)


# 6,600 tickets a day; EUR 21 (a 2026 guide, EUR 22.27 online); 8:30 to 20:00 in summer, 18:00 in winter
# (the larger of the two kept, since the file has a single closing hour); a visit takes about 3 hours in all (estimate).
EXTRA[ALHAMBRA_ID] = attraction(2800, 8.5, 20, 21, 90, True, points=250)
EXTRA[ALCAZABA_ID] = attraction(1500, 8.5, 20, 21, 50, True, points=140)
EXTRA[CHARLES_V_ID] = attraction(1200, 8.5, 20, None, 40, False, kind="museum", points=100)
EXTRA[ALH_UPPER_ID] = attraction(1100, 8.5, 20, 21, 50, True, points=80)
PACK["sites"][ALHAMBRA_ID] = {
    "name": "Alhambra", "real_name": "Alhambra", "main": ALHAMBRA_ID,
    "description": "The Nasrid sultans' palace city on the Sabika hill over Granada: the Alcazaba, the Nasrid Palaces, the palace of Charles V and the "
                   "Partal with its gardens, inside 740 m of walls and towers. A World Heritage site.",
    "pieces": [ALHAMBRA_ID, ALCAZABA_ID, CHARLES_V_ID, ALH_UPPER_ID, ALH_WALLS_ID],
    "ground": "hill",
}


# =============================================================================
# Guggenheim Museum Bilbao
# =============================================================================

GUGGENHEIM_ID = "guggenheim-museum-bilbao"
GUG_OSM = (43.2684285, -2.9340613)   # way 118499485
GUG_HEADING = 152.7                  # +Z faces the city side, at a right angle to the long axis (bearing 62.7) along the river
GUG_H = 55.0                         # the atrium, 55 m (the museum's own page)


def agu(a, c):
    """The OSM footprint's frame, (along the river axis a, across it c towards the city), as the model's (x, z)."""
    return (-a, c)


def slab_roof(m, mat, cx, cz, hw, hd, deg, y0, y_west, y_east, pointed=False):
    """A block turned deg degrees, its roof sloping along its length from y_west (at -u) to y_east (at +u); pointed
    makes its +u end a wedge, the faceted prow of the long gallery."""
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))

    def at(u, v):
        return (cx + u * c + v * s, cz - u * s + v * c)
    base = [(-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)]
    if pointed:
        base = [(-hw, -hd), (hw - hd * 1.4, -hd), (hw, 0.0), (hw - hd * 1.4, hd), (-hw, hd)]
    pts = [(at(u, v)[0], y0, at(u, v)[1]) for u, v in base]
    top = [(at(u, v)[0], y_west + (y_east - y_west) * (u + hw) / (2 * hw), at(u, v)[1]) for u, v in base]
    n = len(base)
    m.solid(mat, pts + top, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def guggenheim_real(m):
    """A stylised mass for the museum: faceted blocks, no curved sheet. The footprint's extent is the OSM outline's
    (a -54 to 145, c -88 to 63); the atrium is 55 m high; the 130 by 30 m long gallery is the published size; the other
    blocks, their heights and angles are invented. Never traced; see the docstring on its rights."""
    # the long gallery (130 x 30 m): a faceted hull with a pointed east end
    x, z = agu(80.0, 12.0)
    slab_roof(m, "paint_silver", x, z, 65.0, 15.0, 180.0, 0.0, 14.0, 26.0, pointed=True)
    # angular wings leaning towards the river (c negative), each turned a little, roofs sloping
    for a, c, hw, hd, ang, y0, yw, ye, mat in ((48.0, -24.0, 36.0, 15.0, 170.0, 0.0, 28.0, 18.0, "zinc"),
                                                (104.0, -22.0, 28.0, 13.0, -12.0, 0.0, 12.0, 22.0, "aluminium"),
                                                (4.0, -44.0, 28.0, 17.0, 32.0, 0.0, 30.0, 18.0, "zinc"),
                                                (-24.0, -8.0, 17.0, 16.0, 0.0, 0.0, 32.0, 36.0, "paint_silver"),
                                                (72.0, -52.0, 26.0, 10.0, 6.0, 0.0, 10.0, 16.0, "paint_silver")):
        x, z = agu(a, c)
        slab_roof(m, mat, x, z, hw, hd, ang, y0, yw, ye)
    # the stone galleries on the city side: a podium of limestone blocks of different heights
    for a, c, hw, hd, h in ((-20.0, 40.0, 34.0, 18.0, 12.0), (40.0, 46.0, 26.0, 14.0, 17.0), (92.0, 40.0, 20.0, 12.0, 10.0),
                            (-36.0, 52.0, 14.0, 8.0, 22.0)):
        x, z = agu(a, c)
        m.cbox("render_cream", x, z, hw * 2, hd * 2, 0.0, h)
    # the atrium: a faceted drum widening to a crown of eight petals under a skylight, 55 m
    ax, az = agu(-4.0, 10.0)
    m.frustum("glass", ax, az, 16.0, 12.0, 0.0, 38.0, seg=8)
    m.frustum("paint_silver", ax, az, 12.0, 19.0, 38.0, 52.0, seg=8)
    m.frustum("glass", ax, az, 19.0, 17.0, 52.0, 55.0, seg=8)
    for k in range(8):                                                    # ribs of the crown
        t = 2 * math.pi * (k + 0.5) / 8
        m.beam("steel", (ax + 12.0 * math.cos(t), 38.0, az + 12.0 * math.sin(t)), (ax + 19.0 * math.cos(t), 52.0, az + 19.0 * math.sin(t)), 0.8)
    # the entrance on the city side: a canopy on two posts
    ex, ez = agu(-4.0, 60.0)
    m.cbox("steel", ex, ez, 20.0, 10.0, 8.6, 9.2)
    for dx in (-9.0, 9.0):
        m.box("steel", ex + dx - 0.3, ex + dx + 0.3, 0.0, 8.6, ez + 4.0, ez + 4.6)


GUG_LAT, GUG_LON = origin_at(lambda m: (guggenheim_real(m), finish(m, GUGGENHEIM_ID)), GUGGENHEIM_ID, GUG_OSM[0], GUG_OSM[1], GUG_HEADING)


@landmark(
    GUGGENHEIM_ID, "Guggenheim Museum Bilbao",
    "Frank Gehry's museum of modern and contemporary art on the Nervion, opened in 1997: 24,000 square metres with a 55 m atrium and "
    "19 galleries, the longest of them 130 by 30 m, clad in titanium and limestone. The model is a stylised mass in the building's "
    "footprint, not a replica. Open to visitors, closed on Mondays.",
    "Museo Guggenheim Bilbao",
    dict(latitude=GUG_LAT, longitude=GUG_LON, heading_deg=GUG_HEADING, osm="way/118499485"),
    storeys=5, jobs=300, basement_levels=0, depth_m=8.0, recentre=False)
def guggenheim(m):
    guggenheim_real(m)
    finish(m, GUGGENHEIM_ID)


EXTRA[GUGGENHEIM_ID] = "\n".join([
    # Adults EUR 15 on the museum's Basque site (18 on its Spanish one: they disagree); Tuesday to Sunday 10 to 19,
    # every day 10 to 20 in summer; the daily capacity and stay are estimates.
    "[attraction]",
    'kind = "museum"',
    'points = "auto"',
    "capacity = 4000",
    "open = 10",
    "close = 19",
    'days = "tue-sun"',
    "ticket = 15",
    "stay = 120",
    "outdoor = false",
    "",
])


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_spain.py")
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
    if "elevation_m" in loc:
        lines.append(f"elevation_m = {num(loc['elevation_m'])}")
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
    st = a.get("structure")
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "road_advisory_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        if "datum" in st:
            lines.append(f"datum = {quote(st['datum'])}")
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
        text = f.read().replace("europe_city.py", "landmarks_spain.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
