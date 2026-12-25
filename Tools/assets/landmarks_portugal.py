#!/usr/bin/env python3
"""Generates the base game's Portuguese landmarks pack.

    python3 Tools/assets/landmarks_portugal.py [--list]

core.landmarks-portugal: unique, hand-made-in-script landmarks that stand for
real structures. Each is placeable once per map ([landmark] unique), carries
its real-world position ([location]) so a map made from that place puts it
where it stands, and, for transmitters, its TV, radio and mobile services
([broadcast]). See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting".

The first two are the big Altice (formerly Portugal Telecom) transmitter
towers, which look alike apart from their height, so one generator draws
both from the measurements of each:

- Monsanto, Lisbon (Centro Emissor de Monsanto, Parque Florestal de
  Monsanto): the 1993 design is 106 m from foundation to top, a concrete
  shaft of about 62 m, a 20 m triangulated steel tower for the VHF
  antennas and a 20 m steel mast carrying a 1.65 m sleeve around the UHF
  antennas; a steel section for the FM antennas was added later between the
  shaft and the VHF tower, bringing it to about 120 m (Consulgeo project
  record; radiomap.eu). Ground about 187 m above sea level. The often quoted
  177 m belongs to the Gaia tower below.
- Monte da Virgem, Vila Nova de Gaia (Porto): 177 m, a 126 m reinforced
  concrete shaft and a 51 m steel mast; viewing room 104 m above the ground;
  built 1993-1995 (ISEP, Open House Porto, Altice Labs). Ground about 208 m.

The third is Lisbon's suspension bridge over the Tagus, the Ponte 25 de
Abril (opened 1966 as Ponte Salazar; David B. Steinman's office designed it,
and the American Bridge Company built it): a 1012.88 m main span and two side
spans of 483.42 m, 2277.64 m between its ends, towers 190.47 m above the
river and 70 m of navigation clearance under a Warren stiffening truss
10.67 m deep and 21 m wide. The motorway (A2, three lanes each way) runs on
the upper deck; in 1999 a second pair of main cables, laid above the first,
was added to carry a double-track electrified railway (Iberian gauge, 25 kV)
on a lower deck inside the truss. Its towers are portal frames of two legs,
braced between horizontal struts. Each side span ends at a red cable bent on
the river's edge (the OSM coastline), from whose saddles the cables drop into
their anchorages: in Lisbon two wedge-shaped blocks behind Pilar 7 (OSM way
485215117, the pier with the visitor centre's lift and viewing platform, where
the deck ends), past Avenida da India; in Almada a block on the cliff whose top
carries the road onto land and into whose river face the railway runs through
the double-track portal of the Pragal tunnel (OSM ways 22282352 and 26739991,
which start where the bridge's rail ways end), 10 m under the road. The deck
is not level: 70 m of clearance under the truss at mid-span puts the road at
81 m there, while the Copernicus GLO-30 clifftop it lands on in Almada is at
68 to 74 m, so the road follows a vertical curve falling to 72 m at each end
(under 2%), which the north viaduct carries on down. The Almada bent stands
20 m short of the side span's end (970 m, not 990 m from mid-span): at 30 m a
cell the elevation data already has the cliff there, 40 m up, and the flat
strip at the water's edge is where the bent can stand clear of it. Both the
bridge and the viaduct are drawn in heights above sea level and say so
([structure] datum = "sea"), so the game stands them on the sea level, not on
the river bed or the hillside under their origins. Position: the middle of the main
span, between the two tower foundations as the Copernicus GLO-30 elevation
model shows them in the river (caisson tops about 2 m above the water,
1015 m apart at its 8 m cells against the real 1012.88 m), bearing 170.2
degrees from the Lisbon tower to the Almada one. The OSM road (way 10073105)
is no guide to the axis: it includes the curving Alcântara viaduct. Outline
OSM way 485215103.

The fourth is that viaduct, the bridge's Lisbon approach, as a landmark of its
own placed with the bridge: its axis midway between the two carriageways of
OSM ways 10073105 and 22286596, about 900 m from Pilar 7 to the hillside,
curving north-east; the motorway on a concrete deck and, since 1999, the
railway beneath it in a red Warren truss between twin concrete columns
(street views from Rua Primeiro de Maio). The road leaves the bridge at its
level and fall and lands at 47.5 m, the GLO-30 level of the motorway for
400 m beyond the viaduct's end. Its piers' spacing is an estimate, about 70 m,
with a longer span where each street the map importer found under it passes
(Rua Primeiro de Maio, Rua Leão de Oliveira; VIADUCT_UNDERPASSES), so the
street falls between two piers (#1112).

The next six are Lisbon's and Porto's best-known monuments (#897), drawn in
the bridge's real-world axes (+X a right angle clockwise from +Z) and, where
asymmetric, mirrored for the game as the bridge is. Each one's origin is the
middle of its OpenStreetMap footprint, found with Nominatim (way ids below),
and its heading is the bearing of the footprint's axis, from the minimum
rectangle round the way's outline, turned to the side the front faces. Sizes
come from Wikipedia unless said; the plan of each from its OSM outline.

- Torre de Belém (way 24341353): about 30 m (the four-storey tower, about
  12 m wide; Wikipedia), on a hexagonal bastion with 17 gun ports and four
  bartizans, the tower on its north side and the front to the Tagus (OSM
  outline 25.2 x 41.3 m; heading 189.5). The height of the bastion's walls
  (6 m), the loggia and the merlons are estimates. Heights are above the
  river, which is at sea level here ([structure] datum = "sea").
- Torre Vasco da Gama (way 1387098203; architects Leonor Janeiro and Nick
  Jacobs with SOM, Wikipedia): 145 m to the tip of the flag mast (Wikipedia,
  Visit Lisboa, OSM height=145; the English infobox's 160 m is not used). A
  concrete mast, a blade about 8 x 4 m, with a white tubular steel "sail" on
  its west side, a round crow's nest (a white saucer, a band of restaurant
  glazing and the roof terrace, under a glass dome since 2023), and the
  Myriad hotel (2012, 78 m: pt.wikipedia's list of tallest buildings;
  en.wikipedia has 72 m) at its foot on the river side. Heights were measured
  on Wikimedia Commons photographs taken side on (Category:Torre Vasco da
  Gama: from the south, 2014; from the north, 2024; from the river path
  while the hotel was being built) scaled to the 145 m tip, which puts the 78 m hotel's roof where the
  photos show it: the concrete's top about 122 m (Wikipedia's "120 m
  platform"), the nest from about 89 to 99 m, its dome about 106 m, the
  sail's outer chord landing 26.6 m west of the mast and meeting it about
  114 m up. DN gives 120 m for the restaurant and 140 m for the climb to the
  terrace; the photographs do not bear those out, so they are not used. The
  plan is the OSM outline (29.6 x 77.3 m, front east to the Tagus, heading
  92.3): its pointed western tail is the plaza the sail lands on, its round
  middle the glazed lobby round the mast and its wide eastern half the hotel,
  with a low pavilion at the river. The mast's depth (north-south), the
  stair frames, the sail's strut levels and the dome's profile are estimates;
  the hotel's 22 floors (Wikipedia) are drawn 3.1 m apart. Drawn in
  real-world axes and mirrored for the game. Two stages (STAGES, #1682): the
  tower as Expo 98 opened it (22 May 1998) with its three-storey base over
  the river, the European Union's pavilion (en.wikipedia), and today's with
  the hotel (2012, en.wikipedia; the month was not found). The base's plan and
  heights (three glazed floors between white slabs, on pillars, reaching 64 m
  into the river, 17 m high) are read off Wikimedia Commons photographs of
  2003 to 2007 and are estimates. No stage of its own between them: the base
  was pulled down in 2007 for the hotel, and the tower stood closed on a
  building site until 2012. The glass dome of 2023 is on today's model only
  as a detail: it is no stage. All its prices are estimates.
- Torre dos Clérigos (way 211337881, church and tower): 75.6 m, six storeys
  (Wikipedia), Nasoni's elliptical baroque church, the Casa da Irmandade and
  the tower, tower at the back (OSM outline 74 x 20 m, heading 70, the
  church's flat front facing east-north-east). Tier heights, the church's
  height and the facade are estimates.
- Santuário de Cristo Rei (way 87891338): 110 m, a 28 m statue on an 82 m
  pedestal (pt.wikipedia), on a 24.7 m square base (OSM outline). The pedestal's
  two pylons, portico and the statue's arm span (26 m) are stylised. Heading
  359.3: the outline's sides bear 359.3 and 89.3 degrees (rechecked on
  8 December 2026), and the monument's axis runs the same way, north to Lisbon:
  the Cruz Alta (node 2455728197) and the viewpoint at the head of the
  esplanade (node 1678405217) stand 70 and 96 m due north of the lift (node
  256838200), on a bearing of 359.5. The statue faces along it, over the river.
- Praça do Comércio and the Arco da Rua Augusta (way 677181958 for the square;
  the arch is way 41683195): the U-shaped arcaded square, its OSM outline
  194 x 187 m of ground (Wikipedia gives 175 x 175 m, rounded), arcades 4.7 m
  deep inside it, wings 16.5 m deep as the arch is (OSM outline 20.3 x 16.5 m,
  passing through the north wing on the axis), the arch 30 m (about that to
  its top, with the figures inside it). Wing heights, the end pavilions, the
  arch's columns and the statue of D. José I (14 m) are estimates. Heading
  162.8, the open side towards the Tagus. The origin is the middle of the
  model's ground (the arch's back to the quay), 5.8 m towards the arch from the
  square's outline centre.
- Ponte Luís I (way 835566871): Seyrig's two-deck iron arch, 385.25 m on the
  upper deck (Infraestruturas de Portugal gives about 395 m, the OSM way 413 m
  with its approaches), a 172.5 m arch (Wikipedia; its rise 44.6 m), the upper
  deck about 60 m above the river, the lower deck 174 m (infopedia; its OSM way 165660759 is
  179 m between the quays). Levels rechecked on 8 December 2026: OSM gives
  no height for either deck (no ele, height or min_height on the bridge, the
  road or the metro ways). The EU-DEM, SRTM and ASTER ground (read through
  OpenTopoData) at the upper deck's ends is 54 to 66 m above the sea at the
  Porto end and 43 to 54 m at the Gaia end, and 60 to 72 m a few metres
  beyond them, which fits 60 m (an estimate); the river reads 1 to 2.5 m.
  The lower deck's level is worked out from the port authority's clearance:
  the APDL's opinion on a new Douro crossing (reported by Lusa in Diário de
  Notícias, 4 November 2019) gives 9.40 m clear under the lower deck at a
  4.40 m tide, spring high water, so its underside is 13.80 m above the
  hydrographic zero, which on the Portuguese mainland is 2.00 m below mean
  sea level (Cascais 1938; Instituto Hidrográfico): 11.8 m above the sea.
  With the model's 1.1 m girder and roadway, the road is at 12.9 m (it was
  10 m, from travel guides). The elevation models read the quays at its
  ends at 1 to 10 m (EU-DEM 4.0 and 4.9 m): the deck meets the streets above
  the quays, Avenida Gustavo Eiffel and Avenida Diogo Leite, not the quays
  themselves. The two decks are unlike
  most bridges' and are declared as they are used (Tiago, 6 Dec 2026): the
  UPPER deck carries two light-rail tracks (the Metro do Porto's line D, 750 V
  DC overhead, standard gauge) running at low speed (25 km/h, signed: OSM
  way 31572985, maxspeed 25, 15 at night),
  and a shared pedestrian and cycle path on each side AT THE SAME LEVEL as the
  rails (two [deck-path] decks, core.footpath: core.roads has no shared
  walking and cycling preset yet, so cycling is not declared); the LOWER deck
  (OSM way 165660759, 50 km/h) is a two-way road with a sidewalk on each side
  (core.local-street: one lane each way and a sidewalk each side). OSM also
  limits the lower deck to buses, taxis, cycles and pedestrians; that
  restriction is not declared. Heading
  166.2, from the two decks' OSM end points; the origin is the upper deck's
  midpoint. Widths (upper 12 m, lower 9.8 m) are estimates.
  Two stages (STAGES, #1682; dates from en.wikipedia): the bridge of 1886 (the
  upper deck inaugurated 31 October 1886, the lower one in 1887) with a road
  on BOTH decks, and today's, with the metro on the upper deck since 18
  September 2005; the upper deck closed to motor traffic on 27 June 2003. The
  upper deck also carried trams from 1908 to 1959: they are not drawn, and the
  deck is declared as the road alone. The lower deck closed for repair in
  October 2021 and reopened on 14 April 2023 to public transport, taxis,
  cycles and walkers only. The price of the first stage and of the change are
  estimates.

The last four (#897) are Porto's three newer Douro bridges and Lisbon's aqueduct. Each is drawn along +Z
with +X a right angle clockwise from it; the three bridges are symmetric across x = 0 and so need no mirror, the
aqueduct bends and is mirrored for the game (to_game_axes). The origin and the axis are found with Nominatim
from the OSM outline of each (way ids below): the minimum rectangle's long axis gives the heading, the middle of the
arch (or of the main span) the origin; the heading is the direction +Z runs, along the structure. Heights are above
sea level ([structure] datum = "sea"), the river being at sea level here.

- Ponte da Arrábida (way 460839285; Edgar Cardoso, 1963; heading 169.5, towards Gaia): a 270 m concrete arch of two
  hollow ribs 8 m wide, 52 m rise, a 26.5 m wide deck 70 m over the river and 493.2 m long (Wikipedia, pt.wikipedia
  has 614.6 m with the approaches; OSM outline 496.5 m, drawn). The ribs' spacing (outer faces 17.2 m out) is from the
  outline's springing bumps, which are 269 m apart along the axis. The ribs' depths, the 3 m deck, the posts every 30 m
  and the approach columns are estimates. Carries the VCI (OSM ways 460986073/4: 3 lanes each way, maxspeed 80).
  Wikipedia also gives two footways and two cycle tracks: OSM maps them as a footway each side open to cycles (ways
  460839288 and 460839289), declared as two [deck-path] decks (core.footpath) on the model's paved edges.
- Ponte Infante D. Henrique (way 835566537; 2003; heading 171.1): 371 m long (Wikipedia, the tourism board), a 20 m
  deck 75 m over the river on plate columns every 35 m, a 4.50 m deep constant box beam on a 280 m arch, 25 m rise,
  1.50 m thick, 10 m wide at the middle and 20 m at the abutments, and its middle 70 m a single 6 m box (A. Adão da
  Fonseca, "The Infant Dom Henrique Bridge over the River Douro, at Porto", ARCH'07, Fig. 3 and section 3.2). Straight
  pieces between the columns, as the paper says. Carries a road, 2 lanes each way (OSM way 49982592: no speed given,
  so the avenue preset's 50 km/h) and a footway each side (ways 460607444 and 460607445, declared as two [deck-path]
  decks); the supports beyond the arch are not measured.
- Ponte de São João (way 690242771; Edgar Cardoso, 1991; heading 48.6, towards Campanhã): a prestressed concrete
  twin-cell box girder, 1 140 m with its approaches (Wikipedia; Wikidata has 1 029 m), 250 m main span between two river
  piers and two 125 m side spans, 5 x 58 m to the south-west and 2 x 60 m to the north-east (the piers' places are
  those of the OSM outline), 66 m over the river (Wikidata, Commons), 12 m wide, 4 m deep on the viaducts, 14 m over
  the river piers and 7 m at mid-span; abutments 48 m and 62 m (pt.wikipedia). Drawn: 1 073 m, abutment to abutment.
  The outline bends a little at its ends; the model is straight. Carries the Linha do Norte (OSM way 14262188: double
  track in total, 25 kV 50 Hz, gauge 1668, maxspeed 120). The girder's shape between the stated depths is an estimate.
- Aqueduto das Águas Livres (way 675995512, the arcade over the Alcântara valley; 1731 to 1748; heading 146.5, the chord
  from the Benfica end to the Campolide end): 941 m, 35 arches (21 round: 18 on the Benfica slope and 3 at Campolide;
  14 pointed in the valley), the Arco Grande 65.29 m high and 28.86 m between its piers (Wikipedia, pt.wikipedia), a
  structure about 5 m wide (the OSM outline; 3.5 m between the parapets). Its axis is the OSM strip's: two straight
  legs bending 30 degrees, 337 m from the north-west end. The ground under it is Copernicus GLO-90 through Open-Meteo
  (90 m cells: 99 m at the Benfica end, 35 m at the valley floor, 98 m at Campolide), which sets the crown at 100.3 m
  and the top at 104 m above sea level (so the crowns stand level, as the channel does). The spans of the other arches,
  the piers' thickness, the lancet profile of the pointed arches and the cornice are estimates. It carries water,
  which the game does not take from a landmark, so no deck. The Barragem do Alqueva (#897 no. 95) is not drawn: real maps
  import it as a working dam (waterway=dam, OSM relation 19463731, docs/design/DAMS.md "Real maps"), so a second wall
  from a landmark would double it, and docs/ASSETS.md has no [dam] table to make a landmark one.

What the sources do not give (shaft diameters, the shape of the equipment
head, the order of the platforms) is drawn in the usual stylised way, true
to scale. Original work, MIT like the rest of the repository; no real
drawings were copied. Writes Assets/StreamingAssets/Packages/<id>/ the same
way as europe_city.py: true 1:1 metric scale, sizes measured from the model,
the same bytes on every run.
"""

import argparse
import bisect
import functools
import importlib
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
from track_sleepers import sleepers, sleepers_z  # noqa: E402
import europe_city  # noqa: E402
import release_hold  # noqa: E402
import generic_landmarks  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-portugal"
VERSION = "1.0.0"
PACK = dict(
    name="Portuguese landmarks",
    description="Unique landmarks of Portugal at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Portugal, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Blueprints the pack ships beside its assets (docs/design/BLUEPRINTS.md, format 3): file name without its extension ->
# the file's text. A landmark in several pieces is one blueprint whose units are those pieces (#1587, #1623); its
# module adds it in register(g), from the same numbers its assets are written from.
BLUEPRINTS = {}

# Sites of several buildings, and landmarks that changed over time: landmark_blueprints.py says what they hold (#1682, #1667).
SITES, STAGES = {}, {}


def landmark(id, name, description, real_name, location, broadcast=None, storeys=1, jobs=0, visitors=0,
             basement_levels=1, depth_m=None, icon="landmark", structure=None):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
            depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5,
            footing=None, icon=icon, centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


# =============================================================================
# The transmitter tower generator
# =============================================================================

def lattice(m, mat, sides, y0, y1, r0, r1, bays, leg=0.35, brace=0.14, start=0.0):
    """A steel lattice tower from y0 to y1: `sides` legs on a circle of radius
    r0 at the bottom and r1 at the top, with a horizontal ring and one
    diagonal per face in each bay. start turns the first leg (radians)."""
    def corner(i, y):
        t = (y - y0) / (y1 - y0)
        r = r0 + (r1 - r0) * t
        a = start + 2 * math.pi * i / sides
        return (r * math.cos(a), y, r * math.sin(a))

    for i in range(sides):
        m.beam(mat, corner(i, y0), corner(i, y1), leg)
    for b in range(bays + 1):
        y = y0 + (y1 - y0) * b / bays
        for i in range(sides):
            m.beam(mat, corner(i, y), corner(i + 1, y), brace)
    for b in range(bays):
        ya = y0 + (y1 - y0) * b / bays
        yb = y0 + (y1 - y0) * (b + 1) / bays
        for i in range(sides):
            if b % 2 == 0:
                m.beam(mat, corner(i, ya), corner(i + 1, yb), brace)
            else:
                m.beam(mat, corner(i + 1, ya), corner(i, yb), brace)


def panels(m, mat, sides, y0, y1, r, rows, width=0.5, thick=0.25, start=0.0):
    """Antenna panels (FM or VHF dipole panels) on each face of a lattice section."""
    for k in range(rows):
        ya = y0 + (y1 - y0) * (k + 0.15) / rows
        yb = y0 + (y1 - y0) * (k + 0.85) / rows
        for i in range(sides):
            a = start + 2 * math.pi * (i + 0.5) / sides
            # The middle of a face is cos(pi/sides) of the corner radius out.
            d = r * math.cos(math.pi / sides) + thick / 2 + 0.05
            cx, cz = d * math.cos(a), d * math.sin(a)
            tx, tz = -math.sin(a) * width, math.cos(a) * width
            m.solid(mat, [(cx - tx - math.cos(a) * thick / 2, ya, cz - tz - math.sin(a) * thick / 2),
                          (cx + tx - math.cos(a) * thick / 2, ya, cz + tz - math.sin(a) * thick / 2),
                          (cx + tx + math.cos(a) * thick / 2, ya, cz + tz + math.sin(a) * thick / 2),
                          (cx - tx + math.cos(a) * thick / 2, ya, cz - tz + math.sin(a) * thick / 2),
                          (cx - tx - math.cos(a) * thick / 2, yb, cz - tz - math.sin(a) * thick / 2),
                          (cx + tx - math.cos(a) * thick / 2, yb, cz + tz - math.sin(a) * thick / 2),
                          (cx + tx + math.cos(a) * thick / 2, yb, cz + tz + math.sin(a) * thick / 2),
                          (cx - tx + math.cos(a) * thick / 2, yb, cz - tz + math.sin(a) * thick / 2)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def dishes(m, y, r, count, size, start=0.3):
    """Microwave link dishes (drums with a white radome face) around a radius at height y."""
    for i in range(count):
        a = start + 2 * math.pi * i / count
        ca, sa = math.cos(a), math.sin(a)
        back = (r * ca, y, r * sa)
        face = ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa)
        m.tube("paint_grey", back, face, size / 2 * 0.95, size / 2, seg=12)
        m.tube("trim_white", face, ((r + size * 0.5) * ca, y, (r + size * 0.5) * sa), size / 2, size / 2 * 0.9, seg=12)


def banded(m, y0, y1, r, bands, seg=12):
    """A cylinder in alternate aviation red and white bands, red at both ends."""
    for k in range(bands):
        ya = y0 + (y1 - y0) * k / bands
        yb = y0 + (y1 - y0) * (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "trim_white", 0, 0, r, r, ya, yb, seg=seg)


def transmitter_tower(m, t):
    """Draws a transmitter tower from a dict of measurements (metres).

    Bottom to top: the transmitter hall around the foot, the concrete shaft
    (tapering), the equipment head (stacked drums with platforms and link
    dishes) at the top of the concrete, the steel sections (FM, VHF), then the
    mast carrying the UHF sleeve, its aviation light and lightning rod."""
    # Transmitter hall: a low two-storey block the shaft rises through.
    hw, hd, hh = t["hall"]
    m.cbox("concrete_light", 0, 0, hw, hd, 0.0, hh)
    m.cbox("concrete", 0, 0, hw + 0.4, hd + 0.4, hh, hh + 0.6)  # parapet
    for side in ("front", "back"):
        m.windows("window", side, hw / 2, hd / 2, [1.0, 1.0 + hh / 2], 2.2, 1.4, 4.0, margin=2.0)
    m.facade_box("door", "front", hw / 2, hd / 2, -1.5, 1.5, 0.0, 2.8, 0.08)
    m.cbox("steel", -hw / 4, -hd / 4, 4.0, 3.0, hh + 0.6, hh + 2.4)  # cooling plant on the roof

    # Concrete shaft.
    shaft_top = t["shaft_top"]
    r0, r1 = t["shaft_r"]
    m.frustum("concrete", 0, 0, r0, r1, 0.0, shaft_top, seg=20)

    # Equipment head: drums (y0, y1, radius) and thin platforms (y, radius).
    for y0, y1, r, mat in t["drums"]:
        m.frustum(mat, 0, 0, r, r, y0, y1, seg=20)
    for y0, y1, r in t.get("glazing", []):  # bands of windows, just proud of their drum
        m.frustum("glass", 0, 0, r, r, y0, y1, seg=20)
    for y, r in t["platforms"]:
        m.frustum("concrete_dark", 0, 0, r, r, y - 0.35, y, seg=20)
        m.frustum("steel", 0, 0, r, r, y, y + 1.1, seg=20)  # railing, drawn solid at this distance
        m.frustum("concrete_dark", 0, 0, r - 0.08, r - 0.08, y, y + 1.0, seg=20)
    for y, r, n, size in t["dishes"]:
        dishes(m, y, r, n, size)

    # Steel sections: (sides, y0, y1, r0, r1, bays, panel rows or 0).
    for sides, y0, y1, ra, rb, bays, panel_rows in t["steel"]:
        lattice(m, "steel", sides, y0, y1, ra, rb, bays)
        if panel_rows:
            panels(m, "paint_grey", sides, y0, y1, min(ra, rb), panel_rows)

    # Mast and UHF sleeve to the top.
    my0, my1, mr = t["mast"]
    m.frustum("steel", 0, 0, mr, mr, my0, my1, seg=12)
    uy0, uy1, ur = t["uhf"]
    banded(m, uy0, uy1, ur, t["bands"])
    top = t["height"]
    m.frustum("red_paint", 0, 0, 0.35, 0.35, uy1, top - 1.2, seg=8)  # aviation light housing
    m.frustum("steel", 0, 0, 0.05, 0.0, top - 1.2, top, seg=6)  # lightning rod


# Ranges are game-design values for open ground, cut to the radio horizon by
# the game (BroadcastSpec.EffectiveRangeKm). Channel counts: Portugal's free
# DTT is one national multiplex; the big FM stations of each city; the three
# mobile operators share the main towers.
MONSANTO = dict(
    height=120.0, hall=(36.0, 20.0, 8.0),
    shaft_top=62.0, shaft_r=(4.2, 3.0),
    drums=[(50.0, 58.0, 5.6, "concrete_light"), (58.0, 62.0, 4.6, "concrete")],
    glazing=[(52.0, 56.5, 5.65)],
    platforms=[(50.0, 7.0), (58.0, 6.0), (62.0, 5.0)],
    dishes=[(46.0, 3.0, 4, 2.4), (60.0, 4.6, 3, 1.8)],
    steel=[(4, 62.0, 76.0, 2.4, 2.1, 4, 3),   # FM section, added later (14 m)
           (3, 76.0, 96.0, 2.2, 1.3, 6, 4)],  # VHF tower (20 m)
    mast=(96.0, 100.0, 0.5),
    uhf=(100.0, 117.0, 0.825),                # 1.65 m sleeve round the UHF antennas
    bands=5,
)

MONTE_DA_VIRGEM = dict(
    height=177.0, hall=(44.0, 24.0, 9.0),
    shaft_top=126.0, shaft_r=(6.5, 4.0),
    drums=[(96.0, 101.0, 9.0, "concrete"), (101.0, 108.0, 10.5, "concrete_light"),
           (108.0, 112.0, 9.0, "concrete"), (116.0, 126.0, 6.0, "concrete_light")],
    glazing=[(102.5, 106.5, 10.55)],          # the viewing room, 104 m up
    platforms=[(101.0, 12.0), (112.0, 10.0), (116.0, 7.5), (126.0, 6.0)],
    dishes=[(90.0, 4.6, 5, 3.0), (120.0, 6.0, 4, 2.4)],
    steel=[(3, 126.0, 150.0, 2.6, 1.6, 7, 5)],
    mast=(150.0, 152.0, 0.6),
    uhf=(152.0, 174.0, 0.9),
    bands=7,
)


@landmark("monsanto-telecom-tower", "Monsanto telecommunications tower",
          "The transmitter tower in Lisbon's Monsanto forest park: a concrete shaft with its equipment head, then steel sections for the FM and VHF antennas and the UHF sleeve on top. It broadcasts digital TV and radio to Greater Lisbon and carries mobile and microwave links.",
          "Torre de Telecomunicações de Monsanto",
          dict(latitude=38.7272065, longitude=-9.1890835, elevation_m=187.0, osm="node/1165292664"),
          broadcast=dict(antenna_height_m=116.0, tv_range_km=60.0, tv_channels=1,
                         radio_range_km=70.0, radio_stations=10, mobile_range_km=6.0, mobile_operators=3),
          storeys=2, jobs=25, basement_levels=1, depth_m=8.0)
def monsanto(m):
    transmitter_tower(m, MONSANTO)


@landmark("monte-da-virgem-telecom-tower", "Monte da Virgem telecommunications tower",
          "The tallest structure in Portugal, on the Monte da Virgem hill in Gaia, across the Douro from Porto: a 126 m concrete shaft with a viewing room 104 m up, and a 51 m steel mast. It broadcasts digital TV and radio to the north of Portugal and carries mobile and microwave links.",
          "Torre de Telecomunicações do Monte da Virgem",
          dict(latitude=41.11326, longitude=-8.59838, elevation_m=208.0, osm="way/522174962"),
          broadcast=dict(antenna_height_m=172.0, tv_range_km=80.0, tv_channels=1,
                         radio_range_km=90.0, radio_stations=10, mobile_range_km=6.0, mobile_operators=3),
          storeys=2, jobs=20, visitors=40, basement_levels=2, depth_m=12.0)
def monte_da_virgem(m):
    transmitter_tower(m, MONTE_DA_VIRGEM)


# =============================================================================
# Ponte 25 de Abril
# =============================================================================

def prism(m, mat, p0, p1, w0, d0, w1, d1):
    """A tapered vertical box from p0 (centre of the base) to p1 (centre of the
    top), w across x and d along z at each end: a tower leg that leans."""
    (x0, y0, z0), (x1, y1, z1) = p0, p1
    pts = [(x0 - w0 / 2, y0, z0 - d0 / 2), (x0 + w0 / 2, y0, z0 - d0 / 2), (x0 + w0 / 2, y0, z0 + d0 / 2), (x0 - w0 / 2, y0, z0 + d0 / 2),
           (x1 - w1 / 2, y1, z1 - d1 / 2), (x1 + w1 / 2, y1, z1 - d1 / 2), (x1 + w1 / 2, y1, z1 + d1 / 2), (x1 - w1 / 2, y1, z1 + d1 / 2)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


BRIDGE = dict(
    main=1012.88, side=483.42, total=2277.64,
    tower_top=190.47, clearance=70.0, truss_depth=10.67,
    end_road=72.0,          # road level at the Almada end, where it meets the clifftop (GLO-30: 68 to 74 m)
    truss_x=11.0,           # the two stiffening trusses, 22 m apart (21 m deck plus chords)
    cable_x=12.2,           # main cables over the tower legs
    saddle=189.0,           # cable at the top of each tower
    sag_low=84.5,           # the cable's lowest point, mid-span, just above the road
    side_sag=9.0,           # side-span cables between tower and cable bent
    bent_north=-990.0,      # the red cable bent ending the Lisbon side span, on the quay's edge (OSM coastline)
    bent_south=970.0,       # the Almada one: the side span ends at 990, but there the 30 m elevation data
                            # already has the cliff, 40 m up; this is the flat strip at the water's edge
    bent_rise=8.2,          # the cables over the bents, this far above the road
    north_end=-1198.0,      # the deck's north end, over Pilar 7 (OSM way 485215117), where the viaduct starts
    pier_6=-1075.0,         # the concrete pier on the Lisbon quay, between the bent and Pilar 7
    north_anchor=(29.5, 35.5, -1222.0),   # where the cables go into the Lisbon anchorage blocks
    south_face=1060.0,      # the river face of the Almada anchorage: the truss ends there, the railway goes in
    south_anchor_x=19.0,    # where the cables go into that face, 6 m under the road
    south_end=1138.82,      # the deck's south end, on the anchorage at the top of the cliff
    gantries=(-869.0, -218.0, 170.0, 446.0, 775.0, 1130.0),   # lane-control gantries (OSM man_made=gantry)
    panel=12.66,            # truss panels and hanger spacing
)


def road_y(z):
    """The road's level at z: a vertical curve, highest at mid-span (70 m of clearance
    under the truss) and falling to the clifftop's level at the Almada end, the same
    the other way; about 2% at the ends, which the north viaduct carries on down."""
    b = BRIDGE
    mid = b["clearance"] + b["truss_depth"] + 0.6
    return mid - (mid - b["end_road"]) * (z / b["south_end"]) ** 2


def road_fall(z):
    """How fast the road falls going north at z, metres per metre."""
    b = BRIDGE
    mid = b["clearance"] + b["truss_depth"] + 0.6
    return -2 * (mid - b["end_road"]) * z / b["south_end"] ** 2


RAIL_UNDER_ROAD = BRIDGE["truss_depth"] + 0.6 - 1.4   # the rails, this far under the road all the way


def cable_y(z):
    """Height of the original main cables at z (0 at mid-span), from bent to bent."""
    b = BRIDGE
    t = b["main"] / 2
    az = abs(z)
    if az <= t:
        return b["sag_low"] + (b["saddle"] - b["sag_low"]) * (az / t) ** 2
    bent = b["bent_north"] if z < 0 else b["bent_south"]
    u = (az - t) / (abs(bent) - t)
    return b["saddle"] + (road_y(bent) + b["bent_rise"] - b["saddle"]) * u - 4 * b["side_sag"] * u * (1 - u)


def span(m, mat, x0, x1, z0, z1, lo, hi):
    """A box from z0 to z1 whose bottom and top follow lo(z) and hi(z); plain numbers
    are level. Decks, chords and rails on a road that rises and falls."""
    def at(v, z):
        return v(z) if callable(v) else v
    pts = [(x0, at(lo, z0), z0), (x1, at(lo, z0), z0), (x1, at(lo, z1), z1), (x0, at(lo, z1), z1),
           (x0, at(hi, z0), z0), (x1, at(hi, z0), z0), (x1, at(hi, z1), z1), (x0, at(hi, z1), z1)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def run(m, mat, x0, x1, cuts, lo, hi):
    """span() from each cut to the next: one long member following a curve."""
    for za, zb in zip(cuts, cuts[1:]):
        span(m, mat, x0, x1, za, zb, lo, hi)


def above_road(d):
    """The level d metres above the road (below it when negative), as a function of z."""
    return lambda z: road_y(z) + d


# Lights each model declares for the game ([lights]): asset id -> [(kind, x, y, z)].
LIGHTS = {}
KIT = Kit(LIGHTS)
to_game_axes = KIT.to_game_axes


def wedge(m, mat, x0, x1, z0, z1, y0, top0, top1):
    """A block from y0 up to a top sloping from top0 at z0 to top1 at z1: an anchorage."""
    pts = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1),
           (x0, top0, z0), (x1, top0, z0), (x1, top1, z1), (x0, top1, z1)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def lane_gantry(m, z, road, tx):
    """A lane-control gantry across both carriageways: an arrow or cross over each lane, both ways."""
    for s in (-1, 1):
        m.beam("paint_grey", (s * (tx + 0.2), road, z), (s * (tx + 0.2), road + 7.2, z), 0.35)
    m.box("paint_grey", -tx - 0.2, tx + 0.2, road + 6.6, road + 7.4, z - 0.3, z + 0.3)
    for face in (-1, 1):
        for lane in (2.3, 5.75, 9.2):
            for s in (-1, 1):
                x = s * lane
                m.box("sign_black", x - 0.55, x + 0.55, road + 5.6, road + 6.6, z + face * 0.3, z + face * 0.45)
                m.box("sign_green", x - 0.25, x + 0.25, road + 5.85, road + 6.35, z + face * 0.45, z + face * 0.5)


ROAD_1966 = 8.2      # half the deck of 1966: two lanes each way and the dividing guardrail, between the two trusses


def ponte_25_de_abril(m, light_id="ponte-25-de-abril", rail=True):
    """The bridge as it is today; with rail=False as it opened in 1966: one pair of main cables, a road of four
    lanes and nothing in the truss under it."""
    b = BRIDGE
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    half_main = b["main"] / 2
    z_n, z_face, z_s = b["north_end"], b["south_face"], b["south_end"]
    bents = (b["bent_north"], b["bent_south"])
    tx, cx = b["truss_x"], b["cable_x"]
    R = above_road
    top, bottom, rails = R(-0.6), R(-0.6 - b["truss_depth"]), R(-RAIL_UNDER_ROAD)
    road_x = tx + 0.6 if rail else ROAD_1966

    # Panel points of the trusses, and the cuts long members are drawn between (every
    # second panel point; the road's curve is a millimetre off a chord that long).
    nodes = [k * b["panel"] for k in range(math.ceil(z_n / b["panel"]), math.floor(z_face / b["panel"]) + 1)]
    nodes = [z_n] + [z for z in nodes if z_n + 2.0 < z < z_face - 2.0] + [z_face]
    cuts = nodes[::2] + ([] if len(nodes) % 2 else [nodes[-1]])
    on_land = [z_face + (z_s - z_face) * k / 4 for k in range(5)]
    deck_cuts = cuts + on_land[1:]

    # Towers: caisson caps in the river, two leaning legs, a strut under the deck, then
    # struts from just over the road to the top with an X in every panel between them.
    def leg_x(y):
        return 15.0 + (cx - 15.0) * (y - 4.0) / (b["tower_top"] - 4.0)

    for zt in (-half_main, half_main):
        m.cbox("concrete", 0, zt, 46.0, 24.0, -8.0, 4.0)
        for s in (-1, 1):
            prism(m, "bridge_red", (s * 15.0, 4.0, zt), (s * cx, b["tower_top"], zt), 7.0, 10.0, 4.2, 6.0)
            # Aviation obstruction lights: on top of each leg and on its outer face half way up.
            m.cbox("beacon_red", s * cx, zt, 1.0, 1.0, b["tower_top"], b["tower_top"] + 1.2)
            lights.append(("beacon", s * cx, b["tower_top"] + 0.6, zt))
            ym = 126.0
            xo = s * (leg_x(ym) + 2.5)
            m.box("beacon_red", xo - 0.5, xo + 0.5, ym, ym + 1.0, zt - 0.5, zt + 0.5)
            lights.append(("beacon", xo, ym + 0.5, zt))
        struts = [bottom(zt) - 7.0, road_y(zt) + 15.0, 126.0, 156.0, b["tower_top"] - 6.0]
        for y in struts:
            w = leg_x(y)
            m.box("bridge_red", -w, w, y, y + 4.5, zt - 2.5, zt + 2.5)
        for ya, yb in zip(struts[1:], struts[2:]):
            wa, wb = leg_x(ya + 4.5), leg_x(yb)
            for s in (-1, 1):
                m.beam("bridge_red", (s * wa, ya + 4.5, zt), (-s * wb, yb, zt), 1.4)
        for s in (-1, 1):
            m.cbox("paint_grey", s * cx, zt, 3.0, 8.0, b["tower_top"] - 1.5, b["tower_top"])  # cable saddles

    # Cable bents at the river's edge, where the side spans end: slender red portals on
    # concrete footings, carrying the truss on a strut under it and the cables on saddles
    # over the road, from which the cables drop to their anchorages.
    foot = 3.0
    for zb in bents:
        saddle = road_y(zb) + b["bent_rise"]
        head = saddle - 1.0

        def bent_x(y):
            return 14.5 + (13.0 - 14.5) * (y - foot) / (head - foot)

        for s in (-1, 1):
            m.cbox("concrete", s * 14.5, zb, 6.0, 7.0, -4.0, foot)
            prism(m, "bridge_red", (s * 14.5, foot, zb), (s * 13.0, head, zb), 3.4, 4.6, 2.0, 3.0)
            m.cbox("paint_grey", s * cx, zb, 2.4, 5.0, head, saddle + 1.9)
        under = bottom(zb)
        for y0, y1 in ((34.0, 36.5), (under - 3.0, under), (head - 2.0, head)):
            w = bent_x(y1)
            m.box("bridge_red", -w, w, y0, y1, zb - 1.4, zb + 1.4)
        for s in (-1, 1):
            m.beam("bridge_red", (s * bent_x(36.5), 36.5, zb), (-s * bent_x(under - 3.0), under - 3.0, zb), 1.0)

    # Main cables: the 1966 pair and, laid above them in 1999, the second pair, from bent
    # to bent over the towers, then straight down from the bents into the anchorages.
    steps = 90
    zs = [bents[0] + (bents[1] - bents[0]) * k / steps for k in range(steps + 1)]
    zs = sorted(set([round(z, 3) for z in zs] + [-half_main, half_main]))
    south_anchor = (b["south_anchor_x"], road_y(z_face) - 6.0, z_face)
    for lift in (0.0, 1.9) if rail else (0.0,):
        for s in (-1, 1):
            for za, zb in zip(zs, zs[1:]):
                m.tube("bridge_red", (s * cx, cable_y(za) + lift, za), (s * cx, cable_y(zb) + lift, zb), 0.33, 0.33, seg=6)
            for zb, (ax, ay, az) in zip(bents, (b["north_anchor"], south_anchor)):
                m.tube("bridge_red", (s * cx, road_y(zb) + b["bent_rise"] + lift, zb), (s * ax, ay + lift, az), 0.33, 0.33, seg=6)

    # Hangers, a pair of ropes at every panel point of the suspended spans.
    for k in range(math.ceil(bents[0] / b["panel"]), math.floor(bents[1] / b["panel"]) + 1):
        z = k * b["panel"]
        if min(abs(abs(z) - half_main), abs(z - bents[0]), abs(z - bents[1])) < b["panel"] * 0.6:
            continue
        for s in (-1, 1):
            m.beam("paint_grey", (s * cx, cable_y(z), z), (s * tx, top(z), z), 0.12)

    # Stiffening trusses: chords, verticals and Warren diagonals, from Pilar 7 in Lisbon to
    # the face of the Almada anchorage.
    for s in (-1, 1):
        x = s * tx
        run(m, "bridge_red", x - 0.5, x + 0.5, cuts, R(-1.6), top)
        run(m, "bridge_red", x - 0.5, x + 0.5, cuts, bottom, R(-0.6 - b["truss_depth"] + 1.0))
    for i, z in enumerate(nodes):
        for s in (-1, 1):
            x = s * tx
            m.beam("bridge_red", (x, bottom(z) + 1.0, z), (x, top(z) - 1.0, z), 0.45)
            if i + 1 < len(nodes):
                za, zb = (z, nodes[i + 1]) if i % 2 == 0 else (nodes[i + 1], z)
                m.beam("bridge_red", (x, bottom(za) + 1.0, za), (x, top(zb) - 1.0, zb), 0.55)
        if i % 2 == 0:
            m.box("bridge_red", -tx, tx, bottom(z), bottom(z) + 0.8, z - 0.4, z + 0.4)  # floor beams under the railway
        if not rail:
            m.box("bridge_red", -tx + 0.5, tx - 0.5, top(z) - 0.9, top(z), z - 0.3, z + 0.3)       # the beams the road lies on

    # Upper deck: the motorway, three lanes each way (two in 1966), a steel guardrail between
    # the carriageways, red railings at the edges, lane marks.
    run(m, "asphalt", -road_x, road_x, deck_cuts, top, R(0.0))
    run(m, "paint_silver", -0.3, 0.3, deck_cuts, R(0.0), R(0.35))
    run(m, "paint_silver", -0.12, 0.12, deck_cuts, R(0.35), R(0.8))
    for s in (-1, 1):
        xr = s * (tx + 0.4 if rail else road_x - 0.2)
        run(m, "bridge_red", xr - 0.08, xr + 0.08, deck_cuts, R(1.0), R(1.15))   # top rail
        run(m, "bridge_red", xr - 0.06, xr + 0.06, deck_cuts, R(0.5), R(0.58))   # middle rail
        z = z_n
        while z <= z_s:
            m.box("bridge_red", xr - 0.07, xr + 0.07, road_y(z), road_y(z) + 1.15, z - 0.07, z + 0.07)
            z += 5.0
        for lane in (4.05, 7.5) if rail else (4.05,):
            x = s * lane
            z = z_n + 2.0
            while z + 4.5 < z_s:
                span(m, "paint_white", x - 0.08, x + 0.08, z, z + 4.5, R(0.0), R(0.02))
                z += 12.0
        for edge in (0.75, 10.9 if rail else 7.45):
            x = s * edge
            run(m, "paint_white", x - 0.08, x + 0.08, deck_cuts, R(0.0), R(0.02))

    # Street lamps: a tall post at each edge every 50 m, staggered from side to side,
    # with one arm reaching over the carriageway to its lamp (none through a bent's strut).
    post_h, reach = 12.0, 2.6
    for s in (-1, 1):
        xp = s * (tx + 0.1 if rail else road_x - 0.35)
        z = z_n + (12.5 if s < 0 else 37.5)
        while z < z_s:
            if min(abs(z - zb) for zb in bents) > 3.0:
                y = road_y(z)
                m.frustum("paint_grey", xp, z, 0.16, 0.11, y, y + post_h, seg=8)
                m.beam("paint_grey", (xp, y + post_h, z), (xp - s * reach, y + post_h + 0.9, z), 0.12)
                xh = xp - s * (reach + 0.35)
                m.box("paint_grey", xh - 0.45, xh + 0.45, y + post_h + 0.75, y + post_h + 1.0, z - 0.2, z + 0.2)
                m.box("light_warm", xh - 0.4, xh + 0.4, y + post_h + 0.65, y + post_h + 0.75, z - 0.16, z + 0.16)
                lights.append(("warm", xh, y + post_h + 0.6, z))
            z += 50.0

    if rail:
        for z in b["gantries"]:
            lane_gantry(m, z, road_y(z), tx)

    # Lower deck: the double-track railway inside the truss, Iberian gauge, with its
    # catenary, from Pilar 7 into the tunnel in the Almada anchorage.
    gallery = z_face + 45.0
    if rail:
        rail_cuts = cuts + [gallery]
        run(m, "concrete_dark", -6.2, 6.2, cuts, R(-0.6 - b["truss_depth"] + 0.8), rails)
        span(m, "concrete_dark", -4.6, 4.6, z_face, gallery, R(-0.6 - b["truss_depth"] + 0.8), rails)
        gauge = 1.668 + 0.07
        for track in (-2.1, 2.1):
            sleepers(m, lambda s, a, track=track: (track + a, rails(s) + 0.02, s), rail_cuts[0], rail_cuts[-1])     # #988
            for r in (-1, 1):
                x = track + r * gauge / 2
                run(m, "steel", x - 0.04, x + 0.04, rail_cuts, rails, R(-RAIL_UNDER_ROAD + 0.17))
            for wire in (5.5, 6.6):
                run(m, "iron", track - 0.03, track + 0.03, rail_cuts, R(-RAIL_UNDER_ROAD + wire), R(-RAIL_UNDER_ROAD + wire + 0.06))
        z = z_n + 25.0
        while z < z_face:
            y = rails(z)
            for s in (-1, 1):
                m.beam("paint_grey", (s * 6.0, y, z), (s * 6.0, y + 7.4, z), 0.22)
            m.beam("paint_grey", (-6.0, y + 7.4, z), (6.0, y + 7.4, z), 0.22)
            z += 50.0

    # Lisbon: Pilar 6 on the quay; Pilar 7 past Avenida da India, twin concrete walls under
    # the end of the deck (the visitor centre of 2017 beside it is pilar_7's); behind it, the
    # anchorage: a low central block and, either side, the two wedge-shaped blocks the cables
    # run into.
    zp = b["pier_6"]
    for s in (-1, 1):
        m.cbox("concrete", s * tx, zp, 3.0, 4.0, -2.0, bottom(zp))
    m.box("concrete", -tx - 1.5, tx + 1.5, bottom(zp) - 3.0, bottom(zp), zp - 2.0, zp + 2.0)
    under = bottom(z_n)
    for s in (-1, 1):
        m.box("concrete_light", *sorted((s * 10.5, s * 14.5)), -2.0, under, z_n - 6.0, z_n + 6.0)
    m.box("concrete_light", -14.5, 14.5, under - 4.0, under, z_n - 6.0, z_n + 6.0)
    m.box("concrete_light", -14.5, 14.5, 28.0, 31.0, z_n - 5.0, z_n + 5.0)
    m.box("concrete_light", -19.5, 19.5, -2.0, 20.0, -1239.0, z_n - 6.0)
    ax, ay, az = b["north_anchor"]
    for s in (-1, 1):
        wedge(m, "concrete_light", *sorted((s * 20.0, s * 39.0)), -1215.0, -1259.0, -2.0, 38.0, 24.0)
        m.cbox("concrete", s * ax, az, 6.0, 8.0, ay - 3.0, ay + 3.0)   # where the cables go in

    # Almada: the anchorage on the cliff, a block as wide as two decks whose top carries
    # the road onto land. The railway runs into its river face through the portal of the
    # Pragal tunnel (OSM Tunel do Pragal), one bore for both tracks, 10 m under the road. Without
    # the railway the face is drawn whole (what stood there before 1999 was not found).
    bore, crown = 4.6, 7.2          # the bore's half width, and its height over the rails
    crown_y = R(-RAIL_UNDER_ROAD + crown)
    for s in (-1, 1):
        span(m, "concrete_light", *sorted((s * bore, s * 40.0)), z_face, z_s, -10.0, top)
        wedge(m, "concrete_light", *sorted((s * 13.0, s * 40.0)), z_face - 14.0, z_face, -10.0, 46.0, 56.0)
        m.cbox("concrete", s * south_anchor[0], z_face - 1.5, 4.0, 3.0, south_anchor[1] - 3.0, south_anchor[1] + 3.0)  # where the cables go in
        span(m, "concrete_light", *sorted((s * 39.6, s * 40.0)), z_face, z_s, top, R(0.5))        # parapets
        m.box("concrete_light", *sorted((s * (tx + 0.6), s * 40.0)), top(z_face), top(z_face) + 1.1, z_face, z_face + 0.4)
        if rail:
            span(m, "concrete_dark", *sorted((s * (bore - 0.1), s * bore)), z_face, gallery, rails, crown_y)   # sooty lining
        else:
            span(m, "asphalt", *sorted((s * road_x, s * (tx + 0.6))), z_face, z_s, top, R(0.0))      # the paved shoulder on land
    if not rail:
        span(m, "concrete_light", -bore, bore, z_face, z_s, -10.0, top)
        return
    span(m, "concrete_light", -bore, bore, z_face, z_s, -10.0, R(-0.6 - b["truss_depth"] + 0.8))
    span(m, "concrete_light", -bore, bore, z_face, z_s, crown_y, top)
    span(m, "concrete_dark", -bore, bore, z_face, gallery, R(-RAIL_UNDER_ROAD + crown - 0.1), crown_y)
    m.box("paint_black", -bore, bore, rails(gallery), crown_y(gallery), gallery, gallery + 0.3)       # darkness beyond
    span(m, "concrete_light", -bore, bore, gallery + 0.3, z_s, rails, crown_y)
    # The portal's frame, proud of the face: jambs, a lintel, and haunches that round the bore's corners.
    y0, y1 = rails(z_face) - 0.6, crown_y(z_face)
    m.box("concrete", -bore - 1.4, bore + 1.4, y1, y1 + 1.8, z_face - 1.2, z_face)
    for s in (-1, 1):
        m.box("concrete", *sorted((s * bore, s * (bore + 1.4))), y0, y1, z_face - 1.2, z_face)
        corner = [(s * bore, y1), (s * (bore - 1.6), y1), (s * bore, y1 - 1.6)]
        m.solid("concrete", [(x, y, z_face - 1.2) for x, y in corner] + [(x, y, z_face + 3.0) for x, y in corner],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])


@landmark("ponte-25-de-abril", "25 de Abril Bridge",
          "Lisbon's suspension bridge over the Tagus, from Alcântara to Almada: a 1013 m main span between red towers 190 m high, 70 m above the river. The motorway runs on the upper deck, three lanes each way; the double-track electrified railway to the south bank runs on the lower deck inside the truss, carried since 1999 by a second pair of main cables, and goes straight into the Pragal tunnel in the Almada anchorage. Red bents at each river's edge turn the cables down into their anchorages; in Lisbon the deck ends on Pilar 7, where the north viaduct takes over.",
          "Ponte 25 de Abril",
          dict(latitude=38.6894977, longitude=-9.1770581, heading_deg=170.2, elevation_m=0.0, osm="way/485215103"),
          storeys=1, jobs=30, basement_levels=0, depth_m=11.0, icon="landmark",
          # Road: limited to 70 km/h with 40 km/h recommended (OSM way 10073105 tags the 40 as
          # minspeed; it is advisory). Rail: 60 km/h across the bridge (the Diretorio da Rede 2024
          # refers to specific regulations for it and gives no figure; 60 from local knowledge).
          structure=dict(road_speed_kmh=70, road_advisory_speed_kmh=40, rail_speed_kmh=60, datum="sea"))
def ponte(m):
    ponte_25_de_abril(m)
    to_game_axes(m, "ponte-25-de-abril")


# =============================================================================
# The north viaduct (Viaduto de acesso norte)
# =============================================================================

# The axis, midway between the two carriageways of OSM ways 10073105 and 22286596, in the
# bridge's own axes (metres; +Z towards Almada): straight from Pilar 7, then curving
# north-east up the side of the Alcantara valley. The railway's ways (26739898, 22281159,
# 1161702514/5) keep under it until they curve off for Campolide (VIADUCT_RAIL_LEAVES).
VIADUCT_ID = "ponte-25-de-abril-viaduto-norte"
VIADUCT_AXIS = [(0.0, -1198.0), (0.0, -1276.0), (-2.0, -1350.0), (-9.7, -1426.5), (-24.0, -1502.0),
                (-44.6, -1576.0), (-71.0, -1645.0), (-100.0, -1715.5), (-136.5, -1780.0), (-171.0, -1847.5),
                (-204.0, -1915.0), (-238.5, -1983.0), (-252.5, -2008.0), (-269.0, -2045.5), (-281.0, -2083.0)]
VIADUCT = dict(
    end_road=47.5,      # the motorway's level where the viaduct lands (GLO-30: 46 to 48 m for 400 m beyond it)
    span=70.0,          # about how far apart its piers stand
    column_t=9.5,       # the twin columns, either side of the railway truss
    truss_t=6.5,        # the railway truss's two sides
    panel=10.0,
)


def viaduct_axis():
    """The axis smoothed by corner cutting, and the distance along it at each point."""
    pts = VIADUCT_AXIS
    for _ in range(4):
        cut = [pts[0]]
        for a, c in zip(pts, pts[1:]):
            cut.append((0.75 * a[0] + 0.25 * c[0], 0.75 * a[1] + 0.25 * c[1]))
            cut.append((0.25 * a[0] + 0.75 * c[0], 0.25 * a[1] + 0.75 * c[1]))
        cut.append(pts[-1])
        pts = cut
    along = [0.0]
    for a, c in zip(pts, pts[1:]):
        along.append(along[-1] + math.hypot(c[0] - a[0], c[1] - a[1]))
    return pts, along


def viaduct_origin():
    """The middle of the viaduct's ground plan, in the bridge's axes: its model's origin."""
    pts, _ = viaduct_axis()
    xs, zs = [p[0] for p in pts], [p[1] for p in pts]
    return round((min(xs) + max(xs)) / 2, 1), round((min(zs) + max(zs)) / 2, 1)


def offset_location(loc, x, z):
    """The latitude and longitude of the point (x, z) of a located model (heading_deg turns
    +Z from north; +X is a right angle clockwise from it), as the map importer projects them."""
    h = math.radians(loc["heading_deg"])
    east = x * math.cos(h) + z * math.sin(h)
    north = -x * math.sin(h) + z * math.cos(h)
    lat = loc["latitude"] + north / 111320.0
    lon = loc["longitude"] + east / (111320.0 * math.cos(math.radians(lat)))
    return round(lat, 7), round(lon, 7)


PONTE_LOCATION = dict(latitude=38.6894977, longitude=-9.1770581, heading_deg=170.2)
VIADUCT_LAT, VIADUCT_LON = offset_location(PONTE_LOCATION, *viaduct_origin())


def bridge_point(lat, lon):
    """The point (x, z) in the bridge's axes of a latitude and longitude: offset_location the other way."""
    h = math.radians(PONTE_LOCATION["heading_deg"])
    north = (lat - PONTE_LOCATION["latitude"]) * 111320.0
    east = (lon - PONTE_LOCATION["longitude"]) * 111320.0 * math.cos(math.radians(lat))
    return east * math.cos(h) - north * math.sin(h), east * math.sin(h) + north * math.cos(h)


# Streets that pass under the viaduct, where no pier may stand (#1112). The repository holds no
# surveyed pier places (no OSM bridge:support or pier nodes, no extract of the place), so the piers
# keep the estimated spacing (VIADUCT["span"]) except where these streets pass. Each is the straight
# line between its OSM way's ends as the #1098 import audit of 13 Dec 2026 placed them (map "Ponte 25
# Norte 500 Sul", centred 38.70401,-9.1780; the two ways it refused for the piers, from (-165,-120) to
# (-125,-61) and from (-90,220) to (-75,179) in that map's metres), carried 10 m on past each end (both
# streets go on), and the half width the game imports a street of its kind at (OSM secondary: two
# 3.25 m lanes and 3 m pavements; residential: two 3 m lanes and 2 m pavements) with 0.75 m to spare.
# (OSM way, name, (latitude, longitude) of each end, half width in metres.)
VIADUCT_UNDERPASSES = [
    (1387133090, "Rua Primeiro de Maio", (38.702932, -9.1798993), (38.703462, -9.1794389), 7.0),
    (35593496, "Rua Leão de Oliveira", (38.7059863, -9.179036), (38.705618, -9.1788634), 5.75),
]


def viaduct_column(at, s, t, half_along, half_across):
    """The box (x, z, half_x, half_z) in the bridge's axes round a column s metres from Pilar 7 and t
    across the axis, half_along by half_across: its four corners' bounds, as [clearance] gives it."""
    xs, zs = [], []
    for ds, dt in ((-1, -1), (-1, 1), (1, 1), (1, -1)):
        x, z, dx, dz = at(s + ds * half_along)
        across = t + dt * half_across
        xs.append(x - across * dz)
        zs.append(z + across * dx)
    return (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2, (max(xs) - min(xs)) / 2, (max(zs) - min(zs)) / 2


# Where the railway leaves the road's axis (#1105): it runs under the motorway from Pilar 7, then
# curves off to the east for Campolide on a viaduct of its own while the road goes on to land on the
# hillside. The point is the node of OSM way 1161702515 (the railway's bridge) where it leaves the
# axis, as the #1098 import audit of 13 Dec 2026 placed it: (-12,-93) on its map "Ponte 25 Norte 500"
# (centred 38.7085,-9.1780), within a metre of the axis; the way's next node, (23,-29), is 21 m off it.
VIADUCT_RAIL_LEAVES = (38.7076646, -9.1781382)


@functools.cache
def viaduct_rail_end():
    """The distance from Pilar 7 at which the railway leaves the road's axis: the axis point nearest
    VIADUCT_RAIL_LEAVES, to the metre."""
    length, at, _ = viaduct_road()
    x, z = bridge_point(*VIADUCT_RAIL_LEAVES)
    return min(range(math.floor(length) + 1), key=lambda s: math.hypot(at(s)[0] - x, at(s)[1] - z)) * 1.0


@functools.cache
def viaduct_piers():
    """The distances from Pilar 7 at which the viaduct's piers stand. Each street under it
    (VIADUCT_UNDERPASSES) needs a stretch with no pier, where neither column's box (3 m each way along
    the axis, 2 m across, as viaduto_norte draws its foot), widened by the street's half width as the
    game does, takes in any point of the street: one span crosses that stretch whole, with a pier at
    each end, and the rest of the viaduct is shared out evenly in spans of about VIADUCT["span"]."""
    v = VIADUCT
    length, at, _ = viaduct_road()
    stretches = []
    for _, _, a, c, half in VIADUCT_UNDERPASSES:
        (ax, az), (cx, cz) = bridge_point(*a), bridge_point(*c)
        run = math.hypot(cx - ax, cz - az)
        ux, uz = (cx - ax) / run, (cz - az) / run
        ax, az, cx, cz = ax - 10.0 * ux, az - 10.0 * uz, cx + 10.0 * ux, cz + 10.0 * uz
        n = math.ceil((run + 20.0) / 0.5)
        street = [(ax + (cx - ax) * k / n, az + (cz - az) * k / n) for k in range(n + 1)]
        blocked = []
        for i in range(math.floor(length / 0.5) + 1):
            s = i * 0.5
            for side in (-1, 1):
                bx, bz, hx, hz = viaduct_column(at, s, side * v["column_t"], 3.0, 2.0)
                if any(abs(x - bx) <= hx + half and abs(z - bz) <= hz + half for x, z in street):
                    blocked.append(s)
                    break
        if blocked:
            stretches.append((max(0.0, min(blocked) - 1.0), min(length, max(blocked) + 1.0)))
    stretches.sort()
    merged = []
    for a, c in stretches:
        if merged and a <= merged[-1][1]:
            merged[-1] = (merged[-1][0], max(merged[-1][1], c))
        else:
            merged.append((a, c))
    ends = [0.0] + [s for st in merged for s in st] + [length]
    piers = []
    for a, c in zip(ends[0::2], ends[1::2]):
        n = max(1, round((c - a) / v["span"]))
        piers += [a + (c - a) * k / n for k in range(n + 1)]
    return sorted({round(s, 2) for s in piers if 0.0 < s < length})


def viaduto_norte(m, light_id=VIADUCT_ID, rail=True):
    """The viaduct as it is today; with rail=False as in 1966: a deck of four lanes on its twin columns, and nothing under it."""
    v, b = VIADUCT, BRIDGE
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    pts, along = viaduct_axis()
    length = along[-1]
    # The road leaves the bridge at its level and fall there, and steepens a little to land
    # on the hillside: about 2% growing to 3%.
    road0, fall0 = road_y(b["north_end"]), road_fall(b["north_end"])
    bend = (road0 - fall0 * length - v["end_road"]) / length ** 2
    rail_dy = -RAIL_UNDER_ROAD                        # the railway as far under the road as on the bridge
    bottom_dy = rail_dy - 1.4                         # bottom of the railway truss
    top_dy = -1.0                                     # its top chord, under the deck slab

    def yr(s):
        return road0 - fall0 * s - bend * s * s

    def at(s):
        """Point and unit direction of the axis s metres from Pilar 7."""
        s = min(max(s, 0.0), length)
        i = max(1, min(len(along) - 1, bisect.bisect_left(along, s)))
        (x0, z0), (x1, z1) = pts[i - 1], pts[i]
        seg = along[i] - along[i - 1]
        u = (s - along[i - 1]) / seg if seg > 0 else 0.0
        return x0 + (x1 - x0) * u, z0 + (z1 - z0) * u, (x1 - x0) / seg, (z1 - z0) / seg

    def p(s, t, dy, absolute=False):
        """The point t metres across the axis (+ to the bridge's +X side) and dy above the road."""
        x, z, dx, dz = at(s)
        return (x - t * dz, dy if absolute else yr(s) + dy, z + t * dx)

    def ribbon(mat, s0, s1, t0, t1, y0, y1, absolute=False):
        pts8 = [p(s0, t0, y0, absolute), p(s0, t1, y0, absolute), p(s1, t1, y0, absolute), p(s1, t0, y0, absolute),
                p(s0, t0, y1, absolute), p(s0, t1, y1, absolute), p(s1, t1, y1, absolute), p(s1, t0, y1, absolute)]
        m.solid(mat, pts8, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])

    steps = max(1, round(length / 6.0))
    cuts = [length * k / steps for k in range(steps + 1)]
    gauge = 1.668 + 0.07
    tt = v["truss_t"]
    rail_end = viaduct_rail_end() if rail else 0.0    # nothing of the railway is drawn beyond it
    edge_x = 11.8 if rail else ROAD_1966              # the roadway's edge, inside the parapet
    for s0, s1 in zip(cuts, cuts[1:]):
        # The motorway: a concrete box girder with a wide deck slab, parapets, the
        # guardrail between the carriageways, edge lines.
        ribbon("concrete_light", s0, s1, -edge_x - 0.8, edge_x + 0.8, -1.0, -0.55)
        ribbon("concrete_light", s0, s1, -5.6, 5.6, -2.8, -1.0)
        ribbon("asphalt", s0, s1, -edge_x, edge_x, -0.6, 0.0)
        for s in (-1, 1):
            ribbon("concrete_light", s0, s1, *sorted((s * edge_x, s * (edge_x + 0.8))), -0.6, 1.0)
            for edge in (0.75, 10.9 if rail else 7.45):
                ribbon("paint_white", s0, s1, s * edge - 0.08, s * edge + 0.08, 0.0, 0.02)
        ribbon("paint_silver", s0, s1, -0.3, 0.3, 0.0, 0.35)
        ribbon("paint_silver", s0, s1, -0.12, 0.12, 0.35, 0.8)
        # The railway, as far as it runs under the road: a red Warren truss slung under the deck,
        # its tracks and catenary.
        if s0 >= rail_end:
            continue
        s1 = min(s1, rail_end)
        for s in (-1, 1):
            ribbon("bridge_red", s0, s1, s * tt - 0.5, s * tt + 0.5, top_dy - 1.0, top_dy)
            ribbon("bridge_red", s0, s1, s * tt - 0.5, s * tt + 0.5, bottom_dy, bottom_dy + 1.0)
        ribbon("concrete_dark", s0, s1, -tt + 0.5, tt - 0.5, bottom_dy + 0.8, rail_dy)
        for track in (-2.1, 2.1):
            for r in (-1, 1):
                x = track + r * gauge / 2
                ribbon("steel", s0, s1, x - 0.04, x + 0.04, rail_dy, rail_dy + 0.17)
            for h in (5.5, 6.6):
                ribbon("iron", s0, s1, track - 0.03, track + 0.03, rail_dy + h, rail_dy + h + 0.06)
    for track in (-2.1, 2.1) if rail else ():         # the sleepers under both tracks (#988)
        sleepers(m, lambda s_, a, track=track: p(s_, track + a, rail_dy + 0.02), 0.0, rail_end)

    for lane in (4.05, 7.5) if rail else (4.05,):
        for s in (-1, 1):
            d = 2.0
            while d + 4.5 < length:
                ribbon("paint_white", d, d + 4.5, s * lane - 0.08, s * lane + 0.08, 0.0, 0.02)
                d += 12.0

    panels = max(1, round(rail_end / v["panel"]))
    nodes = [rail_end * k / panels for k in range(panels + 1)] if rail else []
    for i, s_ in enumerate(nodes):
        for s in (-1, 1):
            m.beam("bridge_red", p(s_, s * tt, bottom_dy + 1.0), p(s_, s * tt, top_dy - 1.0), 0.4)
            if i + 1 < len(nodes):
                a, c = (s_, nodes[i + 1]) if i % 2 == 0 else (nodes[i + 1], s_)
                m.beam("bridge_red", p(a, s * tt, bottom_dy + 1.0), p(c, s * tt, top_dy - 1.0), 0.5)
        if i % 2 == 0:
            ribbon("bridge_red", s_ - 0.35, s_ + 0.35, -tt, tt, bottom_dy, bottom_dy + 0.8)
    d = 25.0
    while d < rail_end:
        for s in (-1, 1):
            m.beam("paint_grey", p(d, s * 5.9, rail_dy), p(d, s * 5.9, rail_dy + 6.9), 0.22)
        m.beam("paint_grey", p(d, -5.9, rail_dy + 6.9), p(d, 5.9, rail_dy + 6.9), 0.22)
        d += 50.0

    # Piers: twin concrete columns, tapering as they rise, either side of the railway truss
    # to under the deck slab, with a cross beam that carries the truss.
    ct = v["column_t"]
    for sp in viaduct_piers():
        for s in (-1, 1):
            base = [p(sp + ds * 3.0, s * ct + dt * 2.0, -6.0, True) for ds, dt in ((-1, -1), (-1, 1), (1, 1), (1, -1))]
            head = [p(sp + ds * 2.4, s * ct + dt * 1.5, yr(sp) - 1.0, True) for ds, dt in ((-1, -1), (-1, 1), (1, 1), (1, -1))]
            m.solid("concrete_light", base + head, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        if rail:
            ribbon("concrete_light", sp - 2.0, sp + 2.0, -ct - 1.6, ct + 1.6, bottom_dy - 2.2, bottom_dy)
        else:                                         # the cross head under the deck slab, which the box girder runs through
            ribbon("concrete_light", sp - 2.4, sp + 2.4, -ct - 1.6, ct + 1.6, -3.4, -1.0)
    # The abutment where the motorway reaches the hillside.
    ribbon("concrete_light", length - 3.0, length + 3.0, -13.0, 13.0, -6.0, yr(length) - 0.6, True)

    # Street lamps every 50 m, staggered, as on the bridge; and the lane-control gantry
    # just past Pilar 7 (OSM way 1042075143).
    lx = edge_x - 0.4
    for s in (-1, 1):
        d = 12.5 if s < 0 else 37.5
        while d < length - 5.0:
            x, y, z = p(d, s * lx, 0.0)
            m.frustum("paint_grey", x, z, 0.16, 0.11, y, y + 12.0, seg=8)
            m.beam("paint_grey", (x, y + 12.0, z), p(d, s * (lx - 2.6), 12.9), 0.12)
            m.beam("paint_grey", p(d, s * (lx - 2.5), 12.87), p(d, s * (lx - 3.4), 12.87), 0.3)
            m.beam("light_warm", p(d, s * (lx - 2.55), 12.68), p(d, s * (lx - 3.35), 12.68), 0.2)
            lights.append(("warm",) + p(d, s * (lx - 2.95), 12.6))
            d += 50.0
    if rail:
        lane_gantry(m, -1214.0, yr(b["north_end"] - (-1214.0)), b["truss_x"])

    # From the bridge's axes to the viaduct's own, centred on its ground plan.
    ox, oz = viaduct_origin()
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - ox, 4), y, round(z - oz, 4)) for x, y, z in pos]
    lights[:] = [(k, round(x - ox, 2), round(y, 2), round(z - oz, 2)) for k, x, y, z in lights]


@landmark(VIADUCT_ID, "25 de Abril Bridge North Viaduct",
          "The Lisbon approach to the 25 de Abril Bridge: nearly a kilometre from Pilar 7, where the bridge's deck ends, over Alcântara and up the side of the valley, curving to the north-east. The motorway runs on a concrete deck, three lanes each way; since 1999 the railway hangs beneath it in a red steel truss, carried between twin concrete columns up to 65 m tall. Placed with the bridge, it meets its deck at Pilar 7.",
          "Viaduto de acesso norte da Ponte 25 de Abril",
          dict(latitude=VIADUCT_LAT, longitude=VIADUCT_LON, heading_deg=170.2, elevation_m=0.0, osm="way/485215103"),
          storeys=1, jobs=10, basement_levels=0, depth_m=8.0, icon="landmark",
          structure=dict(road_speed_kmh=70, rail_speed_kmh=60, datum="sea"))
def viaduto(m):
    viaduto_norte(m)
    to_game_axes(m, VIADUCT_ID)


# =============================================================================
# What the bridge and the viaduct carry (#591, [deck-*]) and keep clear (#571, [clearance])
# =============================================================================

# Extra asset.toml tables per asset id, written after [lights].
TABLES = {}


def deck_table(name, line, **keys):
    """A [deck-<name>] table: the keys in order, then the running surface's line in model axes."""
    out = [f"[deck-{name}]"]
    for key, value in keys.items():
        if isinstance(value, str):
            out.append(f"{key} = {quote(value)}")
        elif isinstance(value, (list, tuple)):
            out.append(f"{key} = [" + ", ".join(quote(v) if isinstance(v, str) else str(v) for v in value) + "]")
        else:
            out.append(f"{key} = {value}")
    out.append(f"line = {rows(line)}")
    return "\n".join(out) + "\n"


# The motorway (A2, three lanes each way, 70 km/h, 40 advised) on the upper deck and the
# Linha do Sul (double track, Iberian gauge, 25 kV 50 Hz, 60 km/h) on the lower one: the
# limits are [structure]'s. Lanes as the model's markings, about 3.4 m.
MOTORWAY = dict(network="road", preset="core.motorway", lanes=[3, 3], lane_width_m=3.4)
MOTORWAY_1966 = MOTORWAY | dict(lanes=[2, 2])      # two lanes each way, until the fifth lane of 1990 and the sixth of 1998
LINHA_DO_SUL = dict(network="rail", rail="heavy", tracks=2, electrification="overhead", power="25kV 50Hz", gauge_mm=1668)


def ponte_tables(asset_id="ponte-25-de-abril", with_rail=True):
    """The bridge's decks and clearance, in the model's axes: everything here lies on x = 0 or is
    symmetric about it, so the mirror changes nothing. with_rail: as today; otherwise as in 1966."""
    b = BRIDGE
    z_n, z_face, z_s = b["north_end"], b["south_face"], b["south_end"]
    half_main = b["main"] / 2
    under = b["truss_depth"] + 0.6                    # the truss's bottom chord, this far under the road
    # The road's vertical curve is a parabola: its ends and the middle give it exactly. The
    # railway runs from Pilar 7 into the Pragal tunnel in the Almada anchorage (its gallery,
    # 45 m in), 34 m short of the road's end there, so the two ends are not one place.
    gallery = z_face + 45.0
    road = [(0.0, road_y(z), z) for z in (z_n, 0.0, z_s)]
    rail = [(0.0, road_y(z) - RAIL_UNDER_ROAD, z) for z in (z_n, 0.0, gallery)]
    text = deck_table("motorway", road, **(MOTORWAY if with_rail else MOTORWAY_1966))
    if with_rail:
        text += "\n" + deck_table("railway", rail, **LINHA_DO_SUL)

    # Solids: the two towers on their caissons, the cable bents, Pilar 6, Pilar 7, the two anchorages. Boxes [x, z, half_x, half_z, top].
    solids = [(0.0, zt, 23.0, 12.0, b["tower_top"]) for zt in (-half_main, half_main)]
    solids += [(0.0, zb, 17.5, 3.5, road_y(zb) + b["bent_rise"] + 1.9) for zb in (b["bent_north"], b["bent_south"])]
    solids.append((0.0, b["pier_6"], b["truss_x"] + 1.5, 2.0, road_y(b["pier_6"]) - under))
    solids.append((0.0, z_n, 14.5, 6.0, road_y(z_n)))
    solids.append((0.0, (-1259.0 + z_n - 6.0) / 2, 39.0, (z_n - 6.0 + 1259.0) / 2, 38.0))  # the Lisbon anchorage
    solids.append((0.0, (z_face - 14.0 + z_s) / 2, 40.0, (z_s - z_face + 14.0) / 2, road_y(z_face) + 0.5))  # Almada's
    # The deck's underside (the truss's bottom chord) from Pilar 7 to the Almada anchorage, every
    # 50 m or so; its depth reaches over the road's traffic and gantries.
    steps = round((z_face - z_n) / 50.0)
    deck = [(z_n + (z_face - z_n) * k / steps, road_y(z_n + (z_face - z_n) * k / steps) - under) for k in range(steps + 1)]
    text += "\n".join([
        "",
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(b['cable_x'])}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(under + 7.4)}",
        "",
    ])
    TABLES[asset_id] = text


def viaduct_road():
    """The viaduct's axis (bridge axes), its length, and the road's level s metres from Pilar 7,
    as viaduto_norte draws them."""
    v, b = VIADUCT, BRIDGE
    pts, along = viaduct_axis()
    length = along[-1]
    road0, fall0 = road_y(b["north_end"]), road_fall(b["north_end"])
    bend = (road0 - fall0 * length - v["end_road"]) / length ** 2

    def at(s):
        s = min(max(s, 0.0), length)
        i = max(1, min(len(along) - 1, bisect.bisect_left(along, s)))
        (x0, z0), (x1, z1) = pts[i - 1], pts[i]
        seg = along[i] - along[i - 1]
        u = (s - along[i - 1]) / seg if seg > 0 else 0.0
        return x0 + (x1 - x0) * u, z0 + (z1 - z0) * u, (x1 - x0) / seg, (z1 - z0) / seg

    return length, at, lambda s: road0 - fall0 * s - bend * s * s


def viaduct_tables(asset_id=VIADUCT_ID, with_rail=True):
    """The viaduct's decks and clearance in its model's axes: centred on its ground plan, x mirrored
    as the game draws glTF (the viaduct curves to the bridge's -X, so the mirror matters here)."""
    v = VIADUCT
    length, at, yr = viaduct_road()
    ox, oz = viaduct_origin()
    under = RAIL_UNDER_ROAD + 1.4                      # the railway truss's bottom chord under the road

    def model(x, y, z):
        return (-(x - ox) + 0.0, y, z - oz)

    def on_axis(s, dy):
        x, z, _, _ = at(s)
        return model(x, yr(s) + dy, z)

    # Points every 75 m or so along the curve (the Bezier pieces through them keep within a few
    # centimetres of the drawn axis). The railway ends where it leaves the road's axis for
    # Campolide (viaduct_rail_end), some 80 m before the road lands on the hillside, so its end
    # and the road's are apart, and the railway OSM draws on from there joins it. Where its end
    # is under the ground, the game cuts a deck's end back to where its line meets the map's
    # terrain (StructureDeck.TrimToGround), for a cutting or tunnel built on from it.
    n = round(length / 75.0)
    road = [on_axis(length * k / n, 0.0) for k in range(n + 1)]
    rail_end = viaduct_rail_end()
    rail = [on_axis(rail_end * k / n, -RAIL_UNDER_ROAD) for k in range(n + 1)]
    text = deck_table("motorway", road, **(MOTORWAY if with_rail else MOTORWAY_1966))
    if with_rail:
        text += "\n" + deck_table("railway", rail, **LINHA_DO_SUL)
    else:
        under = 3.4                                    # the cross heads' underside: no railway hangs there

    # Solids: each pier's two columns, one box each, and the abutment (#1112). A box round the
    # whole pier, 23 m across, took in the 15 m between its columns, where streets pass under
    # the viaduct: the cross beam that joins the columns is up under the railway truss, part of
    # the deck. Each column's box is the one round its foot (3 m each way along the axis, 2 m
    # across, where viaduto_norte draws it), in the model's axes, at viaduct_piers()'s places.
    def box(s, half_along, half_across, top):
        x, z, dx, dz = at(s)
        hx = abs(dz) * half_across + abs(dx) * half_along
        hz = abs(dx) * half_across + abs(dz) * half_along
        mx, _, mz = model(x, 0.0, z)
        return (mx, mz, hx, hz, top)

    def column(s, t, half_along, half_across, top):
        x, z, hx, hz = viaduct_column(at, s, t, half_along, half_across)
        mx, _, mz = model(x, 0.0, z)
        return (mx, mz, hx, hz, top)

    solids = []
    for sp in viaduct_piers():
        for side in (-1, 1):
            solids.append(column(sp, side * v["column_t"], 3.0, 2.0, yr(sp) - 1.0))
    solids.append(box(length, 3.0, 13.0, yr(length) - 0.6))
    # The deck's underside (the railway truss's bottom chord) along the curve, every 30 m or so, to
    # 30 m short of where the road lands: there the deck is at the ground, and a road built on from
    # its end (at the deck's level, inside the deck's depth) must not be taken for one passing under.
    covered = length - 30.0
    m = round(covered / 30.0)
    deck = []
    for k in range(m + 1):
        x, y, z = on_axis(covered * k / m, -under)
        deck.append((x, z, y))
    text += "\n".join([
        "",
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(12.6 if with_rail else 11.1)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(under + 7.4)}",
        "",
    ])
    TABLES[asset_id] = text


ponte_tables()
viaduct_tables()


# =============================================================================
# Lisbon, Almada and Porto's monuments (#897)
# =============================================================================

def hull(points):
    """The convex hull of (x, z) points, counter-clockwise (monotone chain)."""
    pts = sorted(set(points))

    def half(seq):
        out = []
        for p in seq:
            while len(out) >= 2 and (out[-1][0] - out[-2][0]) * (p[1] - out[-2][1]) - (out[-1][1] - out[-2][1]) * (p[0] - out[-2][0]) <= 0:
                out.pop()
            out.append(p)
        return out

    lower, upper = half(pts), half(reversed(pts))
    return lower[:-1] + upper[:-1]


def edge_box(m, mat, p, q, t0, t1, y0, y1, s0, s1, centre):
    """A box on the wall from p to q of a polygon: t0..t1 metres along it, s0..s1 out from it
    (outwards from `centre`), y0..y1 up. Gun ports, merlons, windows on a slanted wall."""
    dx, dz = q[0] - p[0], q[1] - p[1]
    length = math.hypot(dx, dz)
    ux, uz = dx / length, dz / length
    nx, nz = uz, -ux
    if (p[0] - centre[0]) * nx + (p[1] - centre[1]) * nz < 0:
        nx, nz = -nx, -nz

    def at(t, s, y):
        return (p[0] + ux * t + nx * s, y, p[1] + uz * t + nz * s)

    pts = [at(t0, s0, y0), at(t1, s0, y0), at(t1, s1, y0), at(t0, s1, y0),
           at(t0, s0, y1), at(t1, s0, y1), at(t1, s1, y1), at(t0, s1, y1)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def merge(m, t, dx=0.0, dz=0.0):
    """Adds the triangles of mesh t to m, moved by (dx, dz)."""
    for mat, (pos, nor, idx) in t.parts.items():
        P, N, I = m._part(mat)
        base = len(P)
        P.extend((round(x + dx, 4) + 0.0, y, round(z + dz, 4) + 0.0) for x, y, z in pos)
        N.extend(nor)
        I.extend(i + base for i in idx)


def shift_z(m, dz):
    for pos, _, _ in m.parts.values():
        pos[:] = [(x, y, round(z + dz, 4) + 0.0) for x, y, z in pos]


def ring_edges(pts):
    return list(zip(pts, pts[1:] + pts[:1]))


# -----------------------------------------------------------------------------
# Torre de Belém
# -----------------------------------------------------------------------------

BELEM_BASTION = [(12.6, 14.1), (5.0, 20.6), (-5.0, 20.6), (-12.6, 14.1), (-12.6, -10.6), (12.6, -10.6)]


@landmark("torre-de-belem", "Belém Tower",
          "The fortified tower on the Tagus at Belém, built 1514 to 1519 to guard the harbour: a 30 m, four-storey Manueline tower of pale limestone on a hexagonal bastion with gun ports for 17 cannon, bartizans at the corners and a loggia on the river side. Its front faces the river to the south.",
          "Torre de Belém",
          dict(latitude=38.6916007, longitude=-9.2159255, heading_deg=189.5, osm="way/24341353"),
          storeys=5, jobs=12, visitors=60, basement_levels=0, depth_m=3.0, icon="landmark",
          structure=dict(datum="sea"))
def torre_de_belem(m):
    centre = (0.0, 4.0)
    poly_prism(m, "concrete_dark", BELEM_BASTION, -3.0, 0.0, grow=0.8)          # the rock it stands on
    poly_prism(m, "render_cream", BELEM_BASTION, 0.0, 6.0)                      # the bastion's walls
    poly_prism(m, "concrete_light", BELEM_BASTION, 6.0, 6.7, grow=0.35)         # the terrace's edge
    poly_prism(m, "concrete", BELEM_BASTION, 6.7, 6.8)
    edges = ring_edges(BELEM_BASTION)
    # Gun ports on the five river-side walls: 17 in all.
    river_walls = [edges[5], edges[0], edges[1], edges[2], edges[3]]
    for (p, q), count in zip(river_walls, (4, 3, 3, 3, 4)):
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        for k in range(count):
            t = length * (k + 0.5) / count
            edge_box(m, "window", p, q, t - 0.6, t + 0.6, 2.2, 3.8, -0.05, 0.12, centre)
    # Merlons round the river sides of the terrace, a bartizan at each corner.
    for p, q in river_walls:
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        count = max(2, int(length / 3.0))
        for k in range(count):
            t = length * (k + 0.5) / count
            edge_box(m, "render_cream", p, q, t - 0.7, t + 0.7, 6.8, 8.0, -0.8, 0.3, centre)
    for x, z in BELEM_BASTION[:4]:
        m.frustum("render_cream", x * 0.97, z * 0.97, 1.15, 1.15, 6.8, 9.2, seg=8)
        m.frustum("concrete_light", x * 0.97, z * 0.97, 1.4, 0.0, 9.2, 11.0, seg=8)
    # The tower on the north side: a rectangular shaft, a string course, the loggia on the river side,
    # the terrace with its merlons and, on each corner, a bartizan with a ridged dome.
    x0, x1, z0, z1 = -7.0, 7.0, -20.6, -10.5
    m.box("render_cream", x0, x1, 6.8, 24.0, z0, z1)
    m.box("concrete_light", x0 - 0.3, x1 + 0.3, 12.0, 12.6, z0 - 0.3, z1 + 0.3)
    m.box("concrete_light", x0 - 0.5, x1 + 0.5, 24.0, 24.9, z0 - 0.5, z1 + 0.5)
    m.box("concrete_light", x0 - 0.5, x1 + 0.5, 24.9, 25.6, z0 - 0.5, z1 - 0.3)   # the terrace's wall
    for k in range(7):                                   # the seven-arch loggia, second floor
        x = -5.1 + 1.7 * k
        m.box("window", x - 0.55, x + 0.55, 14.2, 17.4, z1, z1 + 0.15)
        m.box("concrete_light", x + 0.65, x + 0.85, 14.2, 17.6, z1, z1 + 0.3)
    m.box("concrete_light", -5.9, 5.9, 13.3, 14.2, z1, z1 + 0.6)
    m.box("window", -1.0, 1.0, 7.6, 10.6, z1, z1 + 0.15)  # the door on the bastion
    for z in (z0, z1):
        for k in range(5):
            x = x0 + 1.4 + 2.8 * k
            m.box("concrete_light", x - 0.55, x + 0.55, 25.6, 26.6, z - 0.5 if z == z0 else z - 0.3, z + 0.3 if z == z0 else z + 0.5)
    for x in (x0, x1):
        for z in (-19.0, -16.0, -13.0):
            sx = x - 0.5 if x == x0 else x + 0.5
            m.box("concrete_light", min(x, sx), max(x, sx), 25.6, 26.6, z - 0.55, z + 0.55)
        for y in (18.0,):
            for z in (-17.5, -13.5):
                m.box("window", x - 0.05 if x == x0 else x, x if x == x0 else x + 0.05, y, y + 2.6, z - 0.5, z + 0.5)
    for x in (x0 - 0.1, x1 + 0.1):
        for z in (z0 - 0.1, z1 + 0.1):
            m.frustum("render_cream", x, z, 1.4, 1.4, 24.0, 27.6, seg=8)
            m.frustum("concrete_light", x, z, 1.6, 0.0, 27.6, 30.0, seg=8)
    # The staircase turret on the north-west corner.
    m.box("render_cream", -12.6, -7.0, 6.8, 20.0, -20.7, -15.1)
    m.frustum("concrete_light", -9.8, -17.9, 3.4, 0.0, 20.0, 23.0, seg=8)
    to_game_axes(m, "torre-de-belem")


# -----------------------------------------------------------------------------
# Torre Vasco da Gama
# -----------------------------------------------------------------------------

VASCO_OUTLINE = [(-1.2, -38.7), (0.3, -35.9), (2.6, -30.3), (4.0, -25.0), (5.2, -19.1), (5.9, -14.1), (7.6, -12.6), (9.0, -10.7),
                 (10.3, -7.2), (10.4, -3.6), (9.6, -0.6), (14.3, -0.6), (14.8, 5.8), (14.8, 10.9), (14.8, 16.3), (14.0, 22.5),
                 (12.7, 26.1), (9.8, 29.9), (7.7, 31.9), (5.2, 33.2), (5.1, 38.7), (-4.3, 38.6), (-4.5, 33.3), (-7.3, 31.8),
                 (-10.2, 28.9), (-12.4, 25.7), (-13.2, 23.5), (-14.4, 17.1), (-14.8, 9.7), (-14.7, -0.1), (-10.7, -0.3),
                 (-10.9, -1.1), (-11.7, -4.6), (-11.2, -8.2), (-9.6, -11.5), (-8.3, -13.0), (-6.8, -14.3), (-6.6, -19.3),
                 (-5.8, -25.0), (-4.6, -29.9), (-2.6, -35.9)]
# Heights measured on photographs (Wikimedia Commons, Category:Torre Vasco da Gama: the tower and hotel
# side on from the south, 2014, and from the north, 2024), scaled to the 145 m top of the flag mast and
# checked against the 78 m hotel; plan sizes against the OSM outline.
VASCO = dict(
    height=145.0,                 # the tip of the flag mast (Wikipedia, Visit Lisboa, OSM height=145)
    shaft=(-0.4, -7.7),           # the concrete mast's middle, in the round base of the OSM outline
    shaft_size=(8.0, 4.2),        # its blade: across (north-south) and through (east-west), below the nest
    shaft_top=120.5, cap=122.0,   # the top of the concrete and its cap: the "120 m platform"
    nest=(88.7, 98.6),            # the crow's nest's underside and its roof (restaurant floor about 92 m)
    nest_r=11.3,                  # 22.6 m across
    dome_top=105.5,               # the glazed dome closing the roof terrace (2023)
    hotel_top=78.0,               # the Myriad hotel (pt.wikipedia; en.wikipedia has 72 m), 22 floors
    sail_foot=26.6,               # the sail's outer chord lands this far west of the mast
)
# The sail's outer chord: (height, distance west of the mast's west face), measured.
VASCO_CHORD = [(0.0, 26.6), (20.0, 26.4), (40.7, 25.7), (58.5, 24.8), (73.8, 22.3), (89.0, 17.2),
               (97.3, 14.0), (102.0, 10.6), (106.2, 6.4), (110.0, 3.2), (114.3, 0.0)]
VASCO_LEVELS = (13.0, 28.3, 43.6, 58.9, 74.2, 89.4)      # the sail's struts, about 15.3 m apart
LIGHTS.setdefault("torre-vasco-da-gama", [])


def vasco_chord(h):
    """How far west of the mast's west face the sail's outer chord is at height h."""
    for (h0, d0), (h1, d1) in zip(VASCO_CHORD, VASCO_CHORD[1:]):
        if h <= h1:
            return d0 + (d1 - d0) * (h - h0) / (h1 - h0)
    return 0.0


def cage(m, mat, x0, x1, z0, z1, y0, y1, bays, flights=False):
    """An open steel frame round a stair: four posts, a ring of beams every bay and a
    diagonal on the long sides (or, with flights, stair flights zig-zagging up them)."""
    corners = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]
    for x, z in corners:
        m.beam(mat, (x, y0, z), (x, y1, z), 0.3)
    for k in range(1, bays + 1):
        y = y0 + (y1 - y0) * k / bays
        for (xa, za), (xb, zb) in zip(corners, corners[1:] + corners[:1]):
            m.beam(mat, (xa, y, za), (xb, y, zb), 0.22)
    for k in range(bays):
        ya = y0 + (y1 - y0) * k / bays
        yb = y0 + (y1 - y0) * (k + 1) / bays
        for z in (z0, z1):
            xa, xb = (x0, x1) if (k % 2 == 0) == (z == z0) else (x1, x0)
            m.beam(mat, (xa, ya, z), (xb, yb, z), 0.22 if not flights else 0.5)


@landmark("torre-vasco-da-gama", "Vasco da Gama Tower",
          "The 145 m tower built for Expo 98 on the Tagus at Parque das Nações, the tallest in Lisbon: a slender concrete mast with a white tubular steel sail, shaped like a caravel's, a round crow's nest about 90 m up with a restaurant and a glass-domed roof terrace, and a flag mast on top. At its foot, the 78 m Myriad hotel runs out towards the river. Its front faces the river to the east.",
          "Torre Vasco da Gama",
          dict(latitude=38.7747411, longitude=-9.0912903, heading_deg=92.3, osm="way/1387098203"),
          storeys=22, jobs=120, visitors=60, basement_levels=1, depth_m=6.0, icon="landmark")
def torre_vasco_da_gama(m):
    vasco_tower(m, "torre-vasco-da-gama")
    to_game_axes(m, "torre-vasco-da-gama")


VASCO_1998 = "torre-vasco-da-gama-1998"
VASCO_1998_SHIFT = 8.65          # its base reached further into the river than the hotel: the middle of its ground, this far east of today's
VASCO_BASE = dict(west=-13.0, middle=-5.0, ground=3.0, bow=45.0, east=56.0, half=12.0, tip=4.0, floors=(2.3, 6.3, 11.2, 16.5))


def vasco_base_of_1998(m):
    """The tower's first building, the European Union's pavilion at the Expo: three storeys on pillars in the river, glass
    between white slabs, each floor reaching further inland than the one under it, its far end drawn in like a bow."""
    b = VASCO_BASE
    y0, y1, y2, y3 = b["floors"]

    def plan(west, grow=0.0):
        h, t = b["half"] + grow, b["tip"] + grow
        return [(-h, west - grow), (h, west - grow), (h, b["bow"]), (t, b["east"] + grow), (-t, b["east"] + grow), (-h, b["bow"])]

    for z in [b["ground"] + 1.0 + 7.0 * k for k in range(8)]:                      # the pillars in the water
        w = b["half"] - 1.5 if z <= b["bow"] else b["tip"]
        for x in (-w, 0.0, w):
            m.cbox("concrete", x, z, 0.9, 0.9, 0.0, y0 - 0.5)
    for x in (-9.5, 9.5):                                                           # and those the upper floors stand on over the quay
        for z in (b["west"] + 1.2, b["middle"] + 1.2):
            m.cbox("trim_white", x, z, 0.8, 0.8, 0.0, y1 if z > b["middle"] else y2)
    poly_prism(m, "concrete_light", plan(b["ground"], 0.6), y0 - 0.5, y0)
    for west, lo, hi in ((b["ground"], y0, y1), (b["middle"], y1, y2), (b["west"], y2, y3)):
        poly_prism(m, "glass" if lo > y0 else "window", plan(west), lo, hi - 0.9)
        poly_prism(m, "trim_white", plan(west, 0.5), hi - 0.9, hi)
        if lo > y0:
            poly_prism(m, "trim_white", plan(west, 0.5), lo, lo + 0.35)             # each floor's own slab, over the quay too
        n = round((b["bow"] - west) / 4.0)
        for k in range(n + 1):
            z = west + (b["bow"] - west) * k / n
            for s in (-1, 1):
                m.box("trim_white", *sorted((s * (b["half"] - 0.05), s * (b["half"] + 0.12))), lo, hi - 0.9, z - 0.1, z + 0.1)
    for z0, z1, top in ((b["west"] + 3.0, 10.0, y3 + 3.2), (36.0, 47.0, y3 + 3.8)):  # the glazed rooms on the roof
        half = 8.0 if z0 < 0 else 6.0
        m.box("glass", -half, half, y3, top - 0.4, z0, z1)
        m.box("trim_white", -half - 0.4, half + 0.4, top - 0.4, top, z0 - 0.4, z1 + 0.4)
    m.box("paving", -b["half"], b["half"], 0.0, 0.3, -38.7, b["ground"] - 1.0)       # the quay under them


@landmark(VASCO_1998, "Vasco da Gama Tower (1998)",
          "The 145 m tower as it stood on the Tagus for Expo 98: a slender concrete mast with a white tubular steel sail, shaped like a caravel's, a round crow's nest about 90 m up with a restaurant and an open terrace round its white dome, and at its foot a glass building of three storeys on pillars in the river, the European Union's pavilion. The building was taken down in 2007 for the hotel that stands there now.",
          "Torre Vasco da Gama",
          dict(zip(("latitude", "longitude"), offset_location(dict(latitude=38.7747411, longitude=-9.0912903, heading_deg=92.3), 0.0, VASCO_1998_SHIFT)),
               heading_deg=92.3, osm="way/1387098203"),
          storeys=3, jobs=60, visitors=120, basement_levels=0, depth_m=6.0, icon="landmark")
def torre_vasco_da_gama_1998(m):
    vasco_tower(m, VASCO_1998, hotel=False)
    shift_z(m, -VASCO_1998_SHIFT)
    LIGHTS[VASCO_1998][:] = [(k, x, y, round(z - VASCO_1998_SHIFT, 2)) for k, x, y, z in LIGHTS[VASCO_1998]]
    to_game_axes(m, VASCO_1998)


STAGES["torre-vasco-da-gama"] = {
    "upgrade": 50,                                    # an estimate: a five-star hotel of 186 rooms, and taking the old base down
    "earlier": [{"id": VASCO_1998, "pieces": [VASCO_1998], "since": "1998-05", "price": 55}]}


def vasco_tower(m, light_id, hotel=True):
    """Drawn in real-world axes (+Z east, +X south, as VASCO_OUTLINE). hotel=False: as in 1998, with its first base, an
    open terrace on the nest and the lifts' rails up the mast's east face."""
    v = VASCO
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    sx, sz = v["shaft"]
    across, through = v["shaft_size"]
    west_face, east_face = sz - through / 2, sz + through / 2
    if hotel:
        # The ground: a paved plaza on the sail's narrow western tail of the outline, and the glazed
        # lobby round the mast's foot on its round middle.
        poly_prism(m, "paving", hull([p for p in VASCO_OUTLINE if p[1] <= -12.6]), 0.0, 0.3)
        lobby = hull([p for p in VASCO_OUTLINE if -14.3 <= p[1] <= -0.5])
        poly_prism(m, "window", lobby, 0.0, 5.0, grow=-0.6)
        poly_prism(m, "trim_white", lobby, 5.0, 5.6)
        # The hotel: the outline's wide eastern half, 22 floors of blue ribbon windows on white, a
        # glazed ground floor, a glass slot up each side by the tower and a low pavilion at the river.
        hotel = hull([p for p in VASCO_OUTLINE if -0.6 <= p[1] <= 33.3])
        top = v["hotel_top"]
        poly_prism(m, "window", hotel, 0.0, 6.4, grow=-0.5)
        poly_prism(m, "trim_white", hotel, 6.4, top - 1.4)
        poly_prism(m, "trim_white", hotel, top - 1.4, top, grow=0.15)
        poly_prism(m, "concrete_light", hotel, top, top + 0.05, grow=-0.6)
        for k in range(22):
            y = 7.6 + 3.1 * k
            poly_prism(m, "glass", hotel, y, y + 1.6, grow=0.12)
        centre = (sum(p[0] for p in hotel) / len(hotel), sum(p[1] for p in hotel) / len(hotel))
        for p, q in (((14.3, -0.6), (14.8, 5.8)), ((-14.7, -0.1), (-14.8, 9.7))):
            edge_box(m, "glass", p, q, 0.6, 5.8, 6.4, top - 1.4, -0.05, 0.2, centre)
        poly_prism(m, "window", [(5.2, 30.0), (5.1, 38.7), (-4.3, 38.6), (-4.5, 30.0)], 0.0, 4.5)
        poly_prism(m, "trim_white", [(5.2, 30.0), (5.1, 38.7), (-4.3, 38.6), (-4.5, 30.0)], 4.5, 5.1, grow=0.3)
    else:
        vasco_base_of_1998(m)
    # The mast: a concrete blade, narrower above the nest, its cap and the flag mast with its stays.
    n0, n1 = v["nest"]
    m.box("concrete", sx - across / 2, sx + across / 2, 0.0, n1, west_face, east_face)
    m.box("concrete", sx - across / 2 + 0.5, sx + across / 2 - 0.5, n1, v["shaft_top"], sz - 1.5, sz + 1.5)
    m.box("concrete_light", sx - across / 2, sx + across / 2, v["shaft_top"], v["cap"], sz - 2.0, sz + 2.0)
    pole_top = v["height"] - 0.8
    m.tube("steel", (sx, v["cap"], sz), (sx, pole_top, sz), 0.35, 0.12, seg=6)
    for dx, dz in ((-3.4, -1.6), (3.4, -1.6), (3.4, 1.6), (-3.4, 1.6)):
        m.beam("steel", (sx, v["cap"] + 9.0, sz), (sx + dx, v["cap"], sz + dz), 0.08)
    m.cbox("beacon_red", sx, sz, 0.6, 0.6, pole_top, v["height"])
    lights.append(("beacon", sx, v["height"] - 0.4, sz))
    # The white stair frames: the lift and stair cage between mast and hotel, the open stair on
    # the mast's west face up to the nest.
    if hotel:
        cage(m, "paint_white", sx - 3.6, sx + 3.6, east_face, -0.6, 5.6, 74.2, 11)
    else:
        cage(m, "steel", sx - 2.4, sx + 2.4, east_face, east_face + 1.6, 5.6, n0 + 0.5, 22)
    cage(m, "paint_white", sx - 2.6, sx + 2.6, west_face - 3.6, west_face, 5.6, n0, 14, flights=True)
    # The crow's nest: a white saucer, the restaurant's band of glass, the terrace's parapet and,
    # since 2023, a glass dome over the terrace with the lift's drum inside it.
    r = v["nest_r"]
    m.frustum("trim_white", sx, sz, 6.0, r, n0, n0 + 2.6, seg=16)
    m.frustum("trim_white", sx, sz, r, r, n0 + 2.6, n0 + 3.9, seg=16)
    m.frustum("glass", sx, sz, r - 0.3, r - 0.3, n0 + 3.9, n0 + 7.7, seg=16)
    m.frustum("trim_white", sx, sz, r + 0.1, r + 0.1, n0 + 7.7, n1, seg=16)
    if hotel:
        dome = v["dome_top"] - n1
        m.frustum("glass", sx, sz, r - 0.9, r - 1.9, n1, n1 + dome * 0.4, seg=16)
        m.frustum("glass", sx, sz, r - 1.9, r - 4.6, n1 + dome * 0.4, n1 + dome * 0.8, seg=16)
        m.frustum("glass", sx, sz, r - 4.6, 0.0, n1 + dome * 0.8, v["dome_top"], seg=16)
    else:                                             # a white dome round the mast, and the terrace open round it
        for y0, y1, ra, rb in ((0.0, 2.2, 7.2, 6.9), (2.2, 4.0, 6.9, 5.4), (4.0, 5.2, 5.4, 3.0), (5.2, 5.7, 3.0, 1.8)):
            m.frustum("trim_white", sx, sz, ra, rb, n1 + y0, n1 + y1, seg=16)
        for k in range(16):
            t = 2 * math.pi * k / 16
            m.cbox("paint_white", sx + (r - 0.2) * math.cos(t), sz + (r - 0.2) * math.sin(t), 0.12, 0.12, n1, n1 + 1.1)
    # The sail: a white tubular outer chord curving from the plaza up past the nest into the mast
    # above it, tied to the mast's two west corners by struts and crossed diagonals in each bay.
    chord = [(sx, h, west_face - d) for h, d in VASCO_CHORD]
    for a, b in zip(chord, chord[1:]):
        m.tube("paint_white", a, b, 0.6, 0.6, seg=8)
    for a in chord[1:-1]:
        m.frustum("paint_white", a[0], a[2], 0.62, 0.62, a[1] - 0.45, a[1] + 0.45, seg=8)   # the joints
    m.cbox("concrete", sx, west_face - v["sail_foot"], 2.6, 2.6, 0.0, 1.2)
    corners = (sx - across / 2, sx + across / 2)

    def at_chord(h):
        return (sx, h, west_face - vasco_chord(h))

    for h in VASCO_LEVELS + (104.0,):
        for cx in corners:
            m.beam("paint_white", at_chord(h), (cx, h, west_face), 0.55)
    for ha, hb in zip(VASCO_LEVELS, VASCO_LEVELS[1:]):
        for cx in corners:
            m.beam("paint_white", at_chord(ha), (cx, hb, west_face), 0.4)
            m.beam("paint_white", (cx, ha, west_face), at_chord(hb), 0.4)


# -----------------------------------------------------------------------------
# Torre dos Clérigos
# -----------------------------------------------------------------------------

@landmark("torre-dos-clerigos", "Clérigos Tower and Church",
          "Nasoni's baroque church and tower in the middle of Porto, built 1732 to 1763: an oval-naved church with a carved front, the Casa da Irmandade behind it and, at the back, the six-storey granite tower, 75.6 m tall, the highest in the country for its time, a landmark seen from the whole city. The front of the church faces east-north-east.",
          "Igreja e Torre dos Clérigos",
          dict(latitude=41.1457556, longitude=-8.6142579, heading_deg=70.0, osm="way/211337881"),
          storeys=6, jobs=15, visitors=60, basement_levels=0, depth_m=3.0, icon="landmark")
def torre_dos_clerigos(m):
    # The church: an oval nave on the OSM outline (20 m across the widest, from z 9.4 to 36.9), a roof of red tile,
    # a flat front with its broken pediment.
    m.frustum("concrete", 0.0, 23.4, 10.0, 10.0, 0.0, 17.0, seg=16, rz0=13.5, rz1=13.5)
    m.frustum("concrete_light", 0.0, 23.4, 10.3, 10.3, 17.0, 17.8, seg=16, rz0=13.8, rz1=13.8)
    m.frustum("roof_red", 0.0, 23.4, 10.0, 0.0, 17.8, 23.0, seg=16, rz0=13.5)
    m.box("concrete_light", -7.2, 7.2, 0.0, 24.0, 35.4, 37.0)
    m.solid("concrete_light", [(-7.2, 24.0, 35.4), (7.2, 24.0, 35.4), (0.0, 27.4, 35.4), (-7.2, 24.0, 37.0), (7.2, 24.0, 37.0), (0.0, 27.4, 37.0)],
            [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    m.box("door", -1.5, 1.5, 0.0, 5.2, 37.0, 37.15)
    for x in (-5.0, 5.0):
        m.box("window", x - 0.8, x + 0.8, 4.0, 8.0, 37.0, 37.12)
    for x in (-3.8, 0.0, 3.8):
        m.box("window", x - 0.8, x + 0.8, 12.0, 16.5, 37.0, 37.12)
    m.box("concrete", -1.2, 1.2, 18.5, 21.5, 37.0, 37.12)
    for x in (-6.9, 6.9):
        m.box("concrete", x - 0.3, x + 0.3, 0.0, 24.0, 37.0, 37.3)           # the pilasters
    # The Casa da Irmandade, joining church and tower.
    m.box("concrete_light", -7.7, 7.7, 0.0, 17.0, -14.0, 10.0)
    m.gable_roof("roof_red", -7.9, 7.9, -14.0, 10.0, 17.0, 3.2, along="z")
    for sx in (-1, 1):
        for y in (3.5, 9.0):
            for k in range(5):
                z = -10.0 + 4.5 * k
                m.box("window", 7.7 * sx if sx > 0 else -7.82, 7.82 if sx > 0 else -7.7, y, y + 2.8, z - 0.6, z + 0.6)
    m.box("concrete_light", -4.1, 4.1, 0.0, 15.0, -29.2, -14.0)
    m.gable_roof("roof_red", -4.3, 4.3, -29.2, -14.0, 15.0, 2.2, along="z")
    # The tower: square tiers that step in, a balcony, an octagonal lantern and its stone spire.
    tz = -33.1
    tiers = [(3.9, 0.0, 28.0), (3.5, 28.6, 46.0), (3.1, 46.8, 58.0)]
    for half, ya, yb in tiers:
        m.cbox("concrete", 0.0, tz, 2 * half, 2 * half, ya, yb)
    for ycut, half in ((28.0, 4.5), (46.0, 4.2), (58.0, 4.6)):
        m.cbox("concrete_light", 0.0, tz, 2 * half, 2 * half, ycut, ycut + 0.7)
    for (half, ya, yb), ys in zip(tiers, ((6.0, 12.0, 19.0), (32.0, 38.0), (50.0, 54.0))):
        for y in ys:
            for sx in (-1, 1):
                m.box("window", sx * half - 0.05 if sx < 0 else sx * half - 0.05, sx * half + 0.05 if sx > 0 else sx * half + 0.05,
                      y, y + 3.2, tz - 0.6, tz + 0.6)
            for sz in (-1, 1):
                m.box("window", -0.6, 0.6, y, y + 3.2, tz + sz * half - 0.05, tz + sz * half + 0.05)
    m.frustum("concrete", 0.0, tz, 2.5, 2.4, 58.7, 66.0, seg=8)
    m.frustum("concrete_light", 0.0, tz, 2.9, 2.9, 64.5, 65.2, seg=8)
    m.frustum("concrete", 0.0, tz, 2.1, 0.0, 66.0, 75.6, seg=8)


# -----------------------------------------------------------------------------
# Santuário de Cristo Rei
# -----------------------------------------------------------------------------

@landmark("cristo-rei", "Christ the King Sanctuary",
          "The Cristo Rei monument on the cliff at Almada, facing Lisbon across the Tagus: opened in 1959, a 28 m concrete statue of Christ with open arms on an 82 m pedestal, a portico of two pylons joined by a lintel, 110 m in all, with a lift to a viewing platform in the pedestal's head.",
          "Santuário Nacional de Cristo Rei",
          dict(latitude=38.6786025, longitude=-9.1713376, heading_deg=359.3, osm="way/87891338"),
          storeys=8, jobs=15, visitors=80, basement_levels=0, depth_m=3.0, icon="landmark")
def cristo_rei(m):
    m.cbox("concrete_light", 0.0, 0.0, 24.8, 24.8, 0.0, 5.0)
    m.cbox("concrete", 0.0, 0.0, 20.0, 20.0, 5.0, 8.0)
    for s in (-1, 1):
        prism(m, "concrete_light", (s * 8.2, 8.0, 0.0), (s * 7.4, 75.0, 0.0), 7.6, 13.0, 6.2, 11.0)
    m.box("concrete", -4.6, 4.6, 8.0, 40.0, -5.5, 5.5)                              # the lower core between the pylons
    m.box("concrete_dark", -4.4, 4.4, 8.0, 36.0, 5.5, 5.6)
    m.box("concrete_light", -12.4, 12.4, 58.0, 75.0, -6.0, 6.0)                       # the portico's lintel
    m.box("concrete_dark", -4.4, 4.4, 40.0, 58.0, 5.5, 6.1)
    m.box("concrete_dark", -4.4, 4.4, 40.0, 58.0, -6.1, -5.5)
    m.box("window", -5.4, 5.4, 75.0, 82.0, -5.6, 5.6)
    m.cbox("concrete_light", 0.0, 0.0, 13.0, 11.0, 75.0, 82.0)
    m.box("window", -3.0, 3.0, 77.0, 80.0, 5.5, 5.62)                                  # the viewing platform
    # The statue: robe, torso, head, and arms held out sideways.
    m.frustum("concrete_light", 0.0, 0.0, 3.6, 2.1, 82.0, 97.0, seg=10)
    m.cbox("concrete_light", 0.0, 0.0, 3.6, 2.4, 96.0, 105.0)
    m.ellipsoid("concrete_light", 0.0, 107.5, 0.1, 1.4, 2.5, 1.5, seg=8, rings=4)
    for s in (-1, 1):
        m.beam("concrete_light", (s * 1.6, 103.2, 0.0), (s * 13.0, 101.5, 0.0), 1.5)
    m.beam("concrete", (0.0, 97.0, 1.3), (0.0, 104.0, 1.3), 0.5)
    for k in range(8):                                                               # the folds of the robe
        a = 2 * math.pi * (k + 0.5) / 8
        m.beam("concrete", (3.5 * math.cos(a), 82.5, 3.5 * math.sin(a)), (2.0 * math.cos(a), 96.0, 2.0 * math.sin(a)), 0.4)
    for s in (-1, 1):                                                                # recesses in the pylons' faces
        for k in range(4):
            x = s * (8.2 + (k - 1.5) * 1.5)
            m.box("concrete", x - 0.3, x + 0.3, 12.0 + 0.0, 70.0, 6.4, 6.55)
            m.box("concrete", x - 0.3, x + 0.3, 12.0, 70.0, -6.55, -6.4)


# -----------------------------------------------------------------------------
# Arco da Rua Augusta and the Praça do Comércio
# -----------------------------------------------------------------------------

PRACA = dict(
    x_in=92.0, x_wall=96.7, x_out=108.5,        # the east and west wings: arcade front, the arcade's back wall, the outer wall
    z_in=-88.8, z_wall=-93.5, z_out=-105.3,     # the north wing, the same way
    z_end=52.5, z_quay=93.7, z_pavilion=36.0,   # where the side wings end (and their pavilions begin), the river's edge
    arcade=8.0, eaves=19.0, bay=8.0, arch_h=30.0, arch_half=10.15, passage=3.5,
    shift=5.8,                                   # the model's ground stands this far further north-west: its middle
)
PRACA_LOCATION = dict(latitude=38.7076025, longitude=-9.1364842, heading_deg=162.8)
PRACA_LAT, PRACA_LON = offset_location(PRACA_LOCATION, 0.0, -PRACA["shift"])


def north_wing(m, xa, xb):
    p = PRACA
    zf, zb, zo = p["z_in"], p["z_wall"], p["z_out"]
    a, e = p["arcade"], p["eaves"]
    m.box("render_ochre", xa, xb, 0.0, a + 1.0, zo, zb)                           # the mass behind the gallery
    m.box("render_ochre", xa, xb, a + 1.0, e, zo, zf)                            # the upper floors, over the gallery
    m.box("concrete_dark", xa, xb, 0.0, 0.15, zb, zf)
    m.box("trim_white", xa - 0.2, xb + 0.2, e, e + 0.8, zo - 0.6, zf + 0.6)
    m.gable_roof("terracotta", xa - 0.2, xb + 0.2, zo - 0.6, zf + 0.6, e + 0.8, 4.5, along="x", hip=3.0)
    k0 = math.ceil((xa + 2.0) / p["bay"])
    k1 = math.floor((xb - 2.0) / p["bay"])
    for k in range(k0, k1 + 1):
        x = k * p["bay"]
        m.box("render_cream", x - 1.2, x + 1.2, 0.0, a + 1.0, zf - 2.4, zf)      # the gallery's piers
        if k < k1:
            xc = x + p["bay"] / 2
            m.box("window", xc - 0.8, xc + 0.8, a + 3.5, a + 7.5, zf, zf + 0.12)
            m.box("window", xc - 1.5, xc + 1.5, 1.0, a - 0.5, zb, zb + 0.12)      # the doors and shops at the back of the gallery


def side_wing(m, s):
    p = PRACA
    xf, xb, xo = s * p["x_in"], s * p["x_wall"], s * p["x_out"]
    a, e = p["arcade"], p["eaves"]
    z0, z1 = p["z_in"], p["z_end"]
    lo, hi = sorted((xb, xo))
    m.box("render_ochre", lo, hi, 0.0, a + 1.0, z0, z1)
    m.box("render_ochre", *sorted((xf, xo)), a + 1.0, e, z0, z1)
    m.box("concrete_dark", *sorted((xf, xb)), 0.0, 0.15, z0, z1)
    m.box("trim_white", *sorted((xf - s * 0.6, xo + s * 0.2)), e, e + 0.8, z0 - 0.2, z1 + 0.2)
    m.gable_roof("terracotta", *sorted((xf - s * 0.6, xo + s * 0.2)), z0 - 0.2, z1 + 0.2, e + 0.8, 4.5, along="z", hip=3.0)
    n = int((p["z_pavilion"] - z0) // p["bay"])
    for k in range(n + 1):
        z = z0 + 4.0 + k * p["bay"]
        if z > p["z_pavilion"] - 2.0:
            break
        m.box("render_cream", *sorted((xf, xf + s * 2.4)), 0.0, a + 1.0, z - 1.2, z + 1.2)
        zc = z + p["bay"] / 2
        if zc < p["z_pavilion"] - 3.0:
            m.box("window", *sorted((xf, xf - s * 0.12)), a + 3.5, a + 7.5, zc - 0.8, zc + 0.8)
            m.box("window", *sorted((xb, xb - s * 0.12)), 1.0, a - 0.5, zc - 1.5, zc + 1.5)
    # The end pavilion, taller, with a pyramid roof.
    zp0, zp1 = p["z_pavilion"], z1
    m.box("render_cream", *sorted((xf, xo)), 0.0, 22.0, zp0, zp1)
    m.box("trim_white", *sorted((xf - s * 0.5, xo + s * 0.5)), 22.0, 22.8, zp0 - 0.5, zp1 + 0.5)
    m.pyramid_roof("terracotta", *sorted((xf - s * 0.5, xo + s * 0.5)), zp0 - 0.5, zp1 + 0.5, 22.8, 4.2)
    for y in (4.0, 11.0, 17.0):
        m.box("window", *sorted((xf, xf - s * 0.12)), y, y + 3.4, (zp0 + zp1) / 2 - 1.0, (zp0 + zp1) / 2 + 1.0)
        m.box("window", (xf + xo) / 2 - 1.0, (xf + xo) / 2 + 1.0, y, y + 3.4, zp1, zp1 + 0.12)


def rua_augusta_arch(m):
    p = PRACA
    h, e = p["arch_half"], p["arch_h"]
    zf, zo = p["z_in"], p["z_out"]
    ps = p["passage"]
    top = e - 5.0                                                       # the cornice, under the figures
    m.box("render_cream", -h, -ps, 0.0, top, zo, zf - 1.0)              # the two piers either side of the passage
    m.box("render_cream", ps, h, 0.0, top, zo, zf - 1.0)
    m.box("render_cream", -ps, ps, 12.5, top, zo, zf - 1.0)             # the attic over the passage
    m.box("concrete_dark", -ps, ps, 0.0, 0.2, zo, zf - 1.0)
    for x in (-8.6, -6.4, -4.2, 4.2, 6.4, 8.6):                         # six columns on the front
        m.frustum("trim_white", x, zf - 1.0, 0.85, 0.75, 0.0, 11.5, seg=8)
        m.cbox("render_cream", x, zf - 1.0, 2.0, 2.0, 11.5, 12.3)
    m.box("render_cream", -h - 0.3, h + 0.3, 12.3, 14.3, zf - 2.2, zf + 0.2)   # the entablature
    m.box("render_cream", -h - 0.5, h + 0.5, top, top + 1.0, zo - 0.4, zf + 0.4)  # the cornice
    m.box("window", -1.8, 1.8, 17.0, 20.6, zf - 1.0, zf - 0.9)               # the clock
    m.box("concrete_light", -h + 1.0, -2.6, 15.0, top - 0.5, zf - 1.0, zf - 0.85)
    m.box("concrete_light", 2.6, h - 1.0, 15.0, top - 0.5, zf - 1.0, zf - 0.85)
    # The sculpture on top: Glory between two figures, on a stepped plinth.
    m.cbox("render_cream", 0.0, (zo + zf) / 2, 10.0, 8.0, top + 1.0, top + 2.2)
    m.frustum("trim_white", 0.0, (zo + zf) / 2, 1.6, 0.7, top + 2.2, p["arch_h"], seg=6)
    for x in (-3.6, 3.6):
        m.frustum("trim_white", x, (zo + zf) / 2, 1.1, 0.5, top + 2.2, top + 4.8, seg=6)


def statue_of_joseph(m):
    z = 9.2
    m.cbox("concrete", 0.0, z, 6.0, 11.0, 0.0, 6.0)
    m.cbox("concrete_light", 0.0, z, 4.6, 8.4, 6.0, 8.6)
    m.ellipsoid("copper_green", 0.0, 10.4, z, 0.9, 1.3, 2.2, seg=8, rings=4)               # the horse
    m.beam("copper_green", (0.0, 10.8, z + 1.6), (0.0, 12.6, z + 2.6), 0.9)
    m.ellipsoid("copper_green", 0.0, 12.9, z + 2.9, 0.45, 0.55, 0.8, seg=6, rings=3)
    for sx in (-0.5, 0.5):
        m.beam("copper_green", (sx, 9.4, z + 1.2), (sx, 8.7, z + 1.5), 0.3)
        m.beam("copper_green", (sx, 9.4, z - 1.2), (sx, 8.7, z - 1.4), 0.3)
    m.frustum("copper_green", 0.0, z - 0.2, 0.55, 0.4, 11.4, 13.2, seg=6)                    # the king
    m.ellipsoid("copper_green", 0.0, 13.7, z - 0.1, 0.35, 0.4, 0.35, seg=6, rings=3)


@landmark("praca-do-comercio", "Praça do Comércio and Rua Augusta Arch",
          "Lisbon's great waterfront square, rebuilt after the 1755 earthquake: a U of ochre arcaded buildings round about 190 m of open ground, its open side on the Tagus, with the equestrian statue of King José I in the middle and, in the north wing, the 30 m triumphal Arco da Rua Augusta over the street that leads to the Rossio. The model is a ground piece and stands on the square.",
          "Praça do Comércio e Arco da Rua Augusta",
          dict(latitude=PRACA_LAT, longitude=PRACA_LON, heading_deg=162.8, osm="way/677181958"),
          storeys=5, jobs=40, visitors=200, basement_levels=0, depth_m=2.0, icon="landmark")
def praca_do_comercio(m):
    p = PRACA
    m.box("paving", -p["x_wall"], p["x_wall"], 0.0, 0.25, p["z_wall"], p["z_quay"])
    north_wing(m, -p["x_out"], -p["arch_half"])
    north_wing(m, p["arch_half"], p["x_out"])
    side_wing(m, -1)
    side_wing(m, 1)
    rua_augusta_arch(m)
    statue_of_joseph(m)
    shift_z(m, p["shift"])


# -----------------------------------------------------------------------------
# Ponte Luís I
# -----------------------------------------------------------------------------

LUIS = dict(
    half=192.625,          # the upper deck's half length: 385.25 m
    chord=86.25,           # half the arch's 172.5 m span
    spring=15.0,           # the arch's axis at its springing, above the river
    crown=57.0,            # and at the crown, under the upper deck
    rib=1.6,               # half the rib's depth
    deck=60.0,             # the upper deck's running surface above the river
    lower=12.9,            # the lower deck's: its underside 11.8 m above the sea (APDL, see the docstring)
    lower_half=87.0,       # the lower deck's half length: 174 m
    panel=14.375,          # posts and hangers: 12 panels over the arch
)
LUIS_ID = "ponte-luis-i"
LIGHTS.setdefault(LUIS_ID, [])


def luis_arch(z):
    b = LUIS
    return b["crown"] - (b["crown"] - b["spring"]) * (z / b["chord"]) ** 2


@landmark(LUIS_ID, "Dom Luís I Bridge",
          "Porto's two-deck iron arch bridge over the Douro to Vila Nova de Gaia, built 1881 to 1886 by Théophile Seyrig: a 172.5 m arch carrying the upper deck, about 60 m above the river, and the lower deck hung beneath, 385 m from end to end. The upper deck carries the Metro do Porto's line D, two light-rail tracks run at low speed, with a shared pedestrian and cycle path at the same level on each side; the lower deck is a two-way road with a sidewalk on each side. Its front faces Gaia to the south.",
          "Ponte Luiz I",
          dict(latitude=41.1401159, longitude=-8.6095425, heading_deg=166.2, elevation_m=0.0, osm="way/835566871"),
          storeys=1, jobs=10, basement_levels=0, depth_m=4.0, icon="landmark",
          # The lower deck's 50 km/h is OSM's (way 165660759). The metro's limit on the bridge is not given.
          structure=dict(road_speed_kmh=50, datum="sea"))
def ponte_luis_i(m):
    luis_bridge(m, LUIS_ID)


LUIS_1886 = "ponte-luis-i-1886"
LUIS_ROAD = 3.4        # half the upper deck's roadway before the metro


@landmark(LUIS_1886, "Dom Luís I Bridge (1886)",
          "Porto's two-deck iron arch bridge over the Douro to Vila Nova de Gaia as it was until 2003, a road on both decks: a 172.5 m arch by Théophile Seyrig, opened on 31 October 1886, with a two-way street and its sidewalks about 60 m above the river, and another on the lower deck, hung beneath the arch. Trams shared the upper deck from 1908 to 1959, then trolleybuses; the metro took it over in 2005.",
          "Ponte Luiz I",
          dict(latitude=41.1401159, longitude=-8.6095425, heading_deg=166.2, elevation_m=0.0, osm="way/835566871"),
          storeys=1, jobs=10, basement_levels=0, depth_m=4.0, icon="landmark",
          structure=dict(road_speed_kmh=50, datum="sea"))
def ponte_luis_i_1886(m):
    luis_bridge(m, LUIS_1886, metro=False)


STAGES[LUIS_ID] = {
    "upgrade": 15,                                    # an estimate: no source found gives the deck's share of line D
    "earlier": [{"id": LUIS_1886, "pieces": [LUIS_1886], "since": "1886-10", "price": 90}]}


def luis_bridge(m, light_id, metro=True):
    """metro=False: with the street that ran on the upper deck until June 2003."""
    b = LUIS
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    chord, half, rib = b["chord"], b["half"], b["rib"]
    under = b["deck"] - 1.4
    # The arch: two lattice ribs, in segments along the parabola, braced across at every panel.
    cuts = [-chord + 2 * chord * i / 24 for i in range(25)]
    for s in (-1, 1):
        x = s * 4.3
        for za, zb in zip(cuts, cuts[1:]):
            span(m, "paint_grey", x - 0.6, x + 0.6, za, zb, lambda z: luis_arch(z) - rib, lambda z: luis_arch(z) + rib)
            m.beam("paint_grey", (x, luis_arch(za) - rib + 0.3, za), (x, luis_arch(zb) + rib - 0.3, zb), 0.3)
    for k in range(-6, 7):
        z = k * b["panel"]
        m.box("paint_grey", -4.9, 4.9, luis_arch(z) - 0.4, luis_arch(z) + 0.4, z - 0.4, z + 0.4)
    # Posts from the arch to the upper deck, hangers from the arch to the lower, and piers on the land beyond.
    for k in range(-6, 7):
        z = k * b["panel"]
        for s in (-1, 1):
            x = s * 4.3
            if under - (luis_arch(z) + rib) > 0.6:
                m.box("paint_grey", x - 0.45, x + 0.45, luis_arch(z) + rib - 0.2, under, z - 0.45, z + 0.45)
            if abs(z) < b["lower_half"] - 3.0:
                m.box("paint_grey", x - 0.15, x + 0.15, b["lower"] - 1.0, luis_arch(z) - rib + 0.2, z - 0.15, z + 0.15)
    for k in range(1, 8):
        for sz in (-1, 1):
            z = sz * (chord + k * b["panel"])
            ground = 14.0 + (abs(z) - chord) / (half - chord) * 40.0
            for s in (-1, 1):
                x = s * 4.3
                m.box("concrete", x - 0.6, x + 0.6, ground, under, z - 0.6, z + 0.6)
    # The masonry the arch springs from: above the lower deck, on columns beside it.
    for sz in (-1, 1):
        zc = sz * chord
        m.box("concrete", -7.4, 7.4, b["lower"] + 1.0, under, zc - 7.0, zc + 7.0)
        for s in (-1, 1):
            m.box("concrete", *sorted((s * 5.2, s * 7.4)), -3.0, b["lower"] + 1.0, zc - 7.0, zc + 7.0)
        m.box("concrete_dark", -5.0, 5.0, b["lower"] + 1.0, b["lower"] + 1.1, zc - 7.0, zc + 7.0)
    # The upper deck: the girder, the ballast, the footways, the two metro tracks, the rail and the catenary.
    m.box("paint_grey", -6.0, 6.0, under, b["deck"] - 0.2, -half, half)
    if metro:
        m.box("concrete_dark", -4.3, 4.3, b["deck"] - 0.2, b["deck"] + 0.05, -half, half)
        for s in (-1, 1):
            m.box("paving", *sorted((s * 4.4, s * 5.8)), b["deck"] - 0.2, b["deck"], -half, half)
            m.box("paint_grey", *sorted((s * 5.85, s * 6.0)), b["deck"], b["deck"] + 1.15, -half, half)
            for track in (-2.0, 2.0):
                for r in (-1, 1):
                    x = track + r * 0.7175
                    m.box("steel", x - 0.06, x + 0.06, b["deck"] + 0.05, b["deck"] + 0.2, -half, half)
        for track in (-2.0, 2.0):                                                   # the metro's sleepers (#988)
            sleepers_z(m, track, b["deck"] + 0.07, -half, half)
        for track in (-2.0, 2.0):
            m.box("iron", track - 0.04, track + 0.04, b["deck"] + 5.0, b["deck"] + 5.1, -half, half)
        z = -half + 12.0
        while z < half - 6.0:
            for s in (-1, 1):
                m.box("paint_grey", s * 4.55 - 0.15, s * 4.55 + 0.15, b["deck"], b["deck"] + 6.4, z - 0.15, z + 0.15)
            m.box("paint_grey", -4.7, 4.7, b["deck"] + 6.1, b["deck"] + 6.4, z - 0.15, z + 0.15)
            for s in (-1, 1):
                m.box("light_warm", *sorted((s * 4.3, s * 4.9)), b["deck"] + 6.0, b["deck"] + 6.1, z - 0.3, z + 0.3)
                lights.append(("warm", s * 4.6, b["deck"] + 5.9, z))
            z += 36.0
    else:
        # The street: asphalt between two kerbs, the sidewalks, the iron railings and their lamps.
        y, w = b["deck"], LUIS_ROAD
        m.box("asphalt", -w, w, y - 0.2, y, -half, half)
        z = -half + 3.0
        while z < half - 4.0:                          # the line between the two lanes
            m.box("paint_white", -0.07, 0.07, y, y + 0.02, z, z + 3.0)
            z += 9.0
        for s in (-1, 1):
            m.box("paving", *sorted((s * w, s * 5.85)), y - 0.2, y + 0.12, -half, half)
            m.box("paint_grey", *sorted((s * 5.85, s * 6.0)), y - 0.2, y + 0.35, -half, half)
            for h in (0.72, 1.15):
                m.box("paint_grey", *sorted((s * 5.88, s * 5.97)), y + h, y + h + 0.08, -half, half)
            n = 154
            for k in range(n + 1):
                z = -half + 0.1 + (2 * half - 0.2) * k / n
                m.box("paint_grey", *sorted((s * 5.89, s * 5.96)), y + 0.35, y + 1.15, z - 0.05, z + 0.05)
        z = -half + 12.0
        while z < half - 6.0:
            for s in (-1, 1):
                x = s * 5.6
                m.frustum("iron", x, z, 0.14, 0.08, y + 0.12, y + 5.2, seg=6)
                m.frustum("light_warm", x, z, 0.16, 0.3, y + 5.2, y + 5.8, seg=6)
                m.frustum("iron", x, z, 0.32, 0.05, y + 5.8, y + 6.1, seg=6)
                lights.append(("warm", x, y + 5.5, z))
            z += 36.0
    # The lower deck: its girder, the roadway and the footways, railings, and the quays it lands on.
    lh = b["lower_half"]
    m.box("paint_grey", -4.9, 4.9, b["lower"] - 1.1, b["lower"] - 0.1, -lh, lh)
    m.box("asphalt", -3.4, 3.4, b["lower"] - 0.1, b["lower"], -lh, lh)
    for s in (-1, 1):
        m.box("paving", *sorted((s * 3.4, s * 4.8)), b["lower"] - 0.1, b["lower"], -lh, lh)
        m.box("paint_grey", *sorted((s * 4.8, s * 4.95)), b["lower"], b["lower"] + 1.05, -lh, lh)
        m.box("paint_silver", *sorted((s * 3.38, s * 3.44)), b["lower"], b["lower"] + 0.05, -lh, lh)
    for sz in (-1, 1):
        m.box("concrete", -5.5, 5.5, -3.0, b["lower"] - 0.1, *sorted((sz * lh, sz * (lh + 9.0))))


def luis_tables(asset_id=LUIS_ID, metro=True):
    b = LUIS
    lh = b["lower_half"]
    road = [(0.0, b["lower"], -lh), (0.0, b["lower"], lh)]
    rail = [(0.0, b["deck"] + 0.2, -b["half"]), (0.0, b["deck"] + 0.2, b["half"])]
    text = deck_table("road", road, network="road", preset="core.local-street", lanes=[1, 1], speed_kmh=50) + "\n"
    if not metro:
        text += deck_table("street", [(0.0, b["deck"], -b["half"]), (0.0, b["deck"], b["half"])], network="road", preset="core.local-street",
                           lanes=[1, 1], speed_kmh=50)
        TABLES[asset_id] = text + luis_clearance()
        return
    # OSM way 31572985 (read 8 December 2026): light_rail, voltage 750, frequency 0, gauge 1435, maxspeed 25 (signed; 15 at night).
    text += deck_table("metro", rail, network="rail", rail="light_rail", tracks=2, electrification="overhead", power="750V DC", gauge_mm=1435, speed_kmh=25)
    # The shared pedestrian and cycle paths flank the tracks, flush with the rails: the model's two paved
    # strips (x = +-4.4 to 5.8, centre 5.1) are 5 cm under the ballast, i.e. at rail level.
    for side, x in (("west", -5.1), ("east", 5.1)):
        text += "\n" + deck_table("path-" + side, [(x, b["deck"], -b["half"]), (x, b["deck"], b["half"])], network="path", preset="core.footpath")
    TABLES[asset_id] = text + luis_clearance()


def luis_clearance():
    b = LUIS
    under, lh = b["deck"] - 1.4, b["lower_half"]
    solids = [(s * 6.3, sz * b["chord"], 1.1, 7.0, under) for sz in (-1, 1) for s in (-1, 1)]
    deck = [(-b["half"], under), (-96.0, under), (-lh, b["lower"] - 1.1), (lh, b["lower"] - 1.1), (96.0, under), (b["half"], under)]
    return "\n".join([
        "",
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        "deck_half_width_m = 6.0",
        "deck_x = 0.0",
        f"deck_depth_m = {num(8.0)}",
        "",
    ])


luis_tables()
luis_tables(LUIS_1886, metro=False)

# Their tourism roles (#418), as far as the sources give them: Belém's and Cristo Rei's opening and
# tickets are from 2026 visitor guides (Belém Tuesday to Sunday, about 8 euros; Cristo Rei's lift about
# 10 euros) and are approximate; the square is free and always open. The Clérigos tower and the Vasco
# da Gama tower keep the guess from their size, as no figure was found.
TABLES["torre-de-belem"] = "\n".join([
    "[attraction]", 'kind = "landmark"', 'points = "auto"', "capacity = 1500", "open = 10.0", "close = 17.5",
    'days = "tue-sun"', "ticket = 8", "stay = 45", "outdoor = false", ""])
TABLES["cristo-rei"] = "\n".join([
    "[attraction]", 'kind = "landmark"', 'points = "auto"', "capacity = 4000", "open = 10.0", "close = 18.0",
    'days = "daily"', "ticket = 10", "stay = 60", "outdoor = true", ""])
TABLES["praca-do-comercio"] = "\n".join([
    "[attraction]", 'kind = "landmark"', 'points = "auto"', "capacity = 30000", "stay = 40", "outdoor = true", ""])


# =============================================================================
# Porto's three newer bridges and Lisbon's Aqueduto das Águas Livres (#897)
# =============================================================================

def loft(m, mat, z0, a, z1, b):
    """A solid from section a at z0 to section b at z1; a section is four (x, y) corners in the
    order bottom-left, bottom-right, top-right, top-left."""
    pts = [(x, y, z0) for x, y in a] + [(x, y, z1) for x, y in b]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def rect(x0, x1, y0, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def table_at(table, z):
    """Linear interpolation in a sorted list of (z, value) pairs, held beyond its ends."""
    if z <= table[0][0]:
        return table[0][1]
    for (z0, v0), (z1, v1) in zip(table, table[1:]):
        if z <= z1:
            return v0 + (v1 - v0) * (z - z0) / (z1 - z0)
    return table[-1][1]


def lamp(m, lights, x, z, y0, height, reach):
    """A street lamp: a post, an arm reaching `reach` towards x = 0 and the lamp head under it."""
    m.box("paint_grey", x - 0.15, x + 0.15, y0, y0 + height, z - 0.15, z + 0.15)
    xe = x - math.copysign(reach, x)
    m.box("paint_grey", min(x, xe), max(x, xe), y0 + height - 0.15, y0 + height, z - 0.1, z + 0.1)
    m.box("light_warm", xe - 0.4, xe + 0.4, y0 + height - 0.3, y0 + height - 0.15, z - 0.25, z + 0.25)
    lights.append(("warm", xe, y0 + height - 0.4, z))


# -----------------------------------------------------------------------------
# Ponte da Arrábida
# -----------------------------------------------------------------------------

# Drawn along +Z towards Gaia (south) and symmetric across x = 0, so it needs no mirror. z = 0 is the middle of
# the arch (its springings' middle on the OSM outline, way 460839285); the deck runs from z_n to z_s there.
ARR_ID = "ponte-da-arrabida"
ARR = dict(
    half=135.0,           # half the arch's 270 m span (Wikipedia; the outline's springing bumps are 269 m apart)
    rise=52.0,            # the arch's rise (Wikipedia)
    top=70.0,             # the roadway above the river: 70 m (Wikipedia, OSM height=70)
    bottom=67.0,          # the deck's underside: an estimate of a 3 m deep deck
    crown=64.0,           # the ribs' axis at the crown (estimate): the springing is then at 12 m
    rib_c=13.2, rib_w=8.0,    # two hollow ribs 8 m wide (pt.wikipedia); the outline's bumps put their outer faces 17.2 m out
    d_crown=4.0, d_spring=6.5,    # the ribs' depth: estimates
    hw=13.25,             # the deck's 26.5 m (Wikipedia)
    z_n=-244.2, z_s=252.3,    # the outline's ends: 496.6 m (Wikipedia: 493.2 m deck, 614.6 m with the approaches)
    foot=56.0,            # approach piers' feet: Copernicus GLO-90 gives 66 m at both ends; a few metres under it
)
LIGHTS.setdefault(ARR_ID, [])


def arr_rib(z):
    """The rib's axis height and depth at z."""
    b = ARR
    t = (z / b["half"]) ** 2
    return b["crown"] - b["rise"] * t, b["d_crown"] + (b["d_spring"] - b["d_crown"]) * t


@landmark(ARR_ID, "Arrábida Bridge",
          "Porto's great concrete arch over the Douro, Edgar Cardoso's bridge of 1963: a 270 m arch of two hollow ribs, 52 m high, that was the longest concrete arch in the world when it opened, carrying a 26.5 m wide deck 70 m above the river. The motorway (VCI) crosses it in two carriageways of three lanes, from Porto in the north to Vila Nova de Gaia in the south. Its front faces Gaia to the south.",
          "Ponte da Arrábida",
          dict(latitude=41.1474324, longitude=-8.6403414, heading_deg=169.5, elevation_m=0.0, osm="way/460839285"),
          storeys=1, jobs=10, basement_levels=0, depth_m=4.0, icon="landmark",
          # OSM ways 460986073 and 460986074 (the two carriageways): maxspeed 80, minspeed 50.
          structure=dict(road_speed_kmh=80, datum="sea"))
def ponte_da_arrabida(m):
    b = ARR
    lights = LIGHTS[ARR_ID]
    lights.clear()
    half, top, bottom = b["half"], b["top"], b["bottom"]
    cuts = [-half + 2 * half * i / 24 for i in range(25)]
    for s in (-1, 1):
        xc = s * b["rib_c"]
        x0, x1 = xc - b["rib_w"] / 2, xc + b["rib_w"] / 2
        for za, zb in zip(cuts, cuts[1:]):
            ya, da = arr_rib(za)
            yb, db = arr_rib(zb)
            loft(m, "concrete", za, rect(x0, x1, ya - da / 2, ya + da / 2), zb, rect(x0, x1, yb - db / 2, yb + db / 2))
        for sz in (-1, 1):                                                 # the footings the ribs spring from
            m.box("concrete_dark", x0 - 0.4, x1 + 0.4, 4.0, 17.0, *sorted((sz * (half - 4.0), sz * (half + 14.0))))
            m.box("concrete_dark", xc - 0.5, xc + 0.5, -2.0, 4.0, sz * (half + 3.0) - 0.5, sz * (half + 3.0) + 0.5)   # a pin into the rock: the model reaches the ground
        # The posts that carry the deck, over each rib; the two end ones stand on the springings.
        for z in range(-135, 136, 30):
            yc, d = arr_rib(z)
            y0 = yc + d / 2 - 0.5
            if bottom - y0 > 1.2:
                m.box("concrete_light", xc - 2.8, xc + 2.8, y0, bottom, z - 0.9, z + 0.9)
    for z in range(-105, 106, 30):                                         # the bracing between the ribs
        yc, d = arr_rib(z)
        m.box("concrete", -9.2, 9.2, yc - 0.9, yc + 0.9, z - 0.7, z + 0.7)
    # The approach spans: pairs of columns under a cross beam every 30 m, and the abutments.
    for z in (-225, -195, -165, 165, 195, 225):
        for s in (-1, 1):
            m.box("concrete_light", s * 6.0 - 1.7, s * 6.0 + 1.7, b["foot"], bottom - 2.0, z - 1.4, z + 1.4)
        m.box("concrete_light", -11.5, 11.5, bottom - 2.0, bottom, z - 1.4, z + 1.4)
    m.box("concrete_dark", -b["hw"], b["hw"], b["foot"], bottom, b["z_n"], b["z_n"] + 10.0)
    m.box("concrete_dark", -b["hw"], b["hw"], b["foot"], bottom, b["z_s"] - 10.0, b["z_s"])
    # The deck: the slab, two carriageways of three lanes with a concrete median, a footway and a rail each side.
    zn, zs = b["z_n"], b["z_s"]
    hw = b["hw"]
    m.box("concrete", -hw, hw, bottom, top - 0.06, zn, zs)
    m.box("concrete_dark", -1.5, 1.5, top - 0.06, top + 0.4, zn, zs)
    for s in (-1, 1):
        m.box("asphalt", *sorted((s * 1.5, s * 11.9)), top - 0.06, top, zn, zs)
        m.box("paving", *sorted((s * 11.9, s * hw)), top - 0.06, top + 0.15, zn, zs)
        m.box("paint_grey", *sorted((s * (hw - 0.15), s * hw)), top + 0.15, top + 1.2, zn, zs)
        for k in range(1, 3):
            m.box("paint_white", s * (1.5 + 3.4 * k) - 0.07, s * (1.5 + 3.4 * k) + 0.07, top, top + 0.02, zn, zs)
    z = zn + 25.0
    while z < zs - 10.0:
        for s in (-1, 1):
            lamp(m, lights, s * (hw - 0.6), z, top + 0.15, 8.0, 2.4)
        z += 50.0


def arr_tables():
    b = ARR
    zn, zs, top = b["z_n"], b["z_s"], b["top"]
    line = [(0.0, top, zn), (0.0, top, 0.0), (0.0, top, zs)]
    text = deck_table("motorway", line, network="road", preset="core.motorway", lanes=[3, 3], lane_width_m=3.4)
    # A footway each side, open to cycles (OSM ways 460839288 and 460839289: footway, bicycle=yes), on the model's paved
    # strips (x = +-11.9 to 13.25, 15 cm above the road); core.footpath, as on the Luís I (no shared preset yet).
    for side, sx in (("west", -1), ("east", 1)):
        text += "\n" + deck_table("path-" + side, [(sx * (11.9 + b["hw"]) / 2, top + 0.15, zn), (sx * (11.9 + b["hw"]) / 2, top + 0.15, zs)],
                                   network="path", preset="core.footpath")
    solids = [(s * b["rib_c"], sz * b["half"], 3.2, 1.0, b["bottom"]) for sz in (-1, 1) for s in (-1, 1)]
    solids += [(s * 6.0, z, 1.7, 1.4, b["bottom"] - 2.0) for z in (-225, -195, -165, 165, 195, 225) for s in (-1, 1)]
    deck = [(zn + (zs - zn) * k / 10, b["bottom"]) for k in range(11)]
    text += "\n".join([
        "", "[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(b['hw'])}", "deck_x = 0.0", f"deck_depth_m = {num(top - b['bottom'] + 7.4)}", ""])
    TABLES[ARR_ID] = text


arr_tables()


# -----------------------------------------------------------------------------
# Ponte Infante D. Henrique
# -----------------------------------------------------------------------------

# Along +Z towards Gaia (south), symmetric across x = 0. z = 0 is the middle of the arch: the middle of the
# outline's two footing bumps (way 835566537), 19.5 m from the middle of its 403 m.
IDH_ID = "ponte-infante-d-henrique"
IDH = dict(
    half=140.0,           # the arch's 280 m span between abutments (A. Adão da Fonseca, ARCH'07)
    rise=25.0,            # its rise to the crown (same paper)
    top=75.0,             # the roadway: the bridge is 75 m above the Douro (Wikipedia)
    bottom=70.5,          # the box beam is 4.50 m high, constant (same paper)
    mid=35.0,             # the central 70 m, where arch and beam are one 6 m high box (same paper)
    thick=1.5,            # the arch is 1.50 m thick
    w_mid=10.0, w_end=20.0,   # its width: 10 m at the middle, 20 m at the abutments, linearly
    hw=10.0,              # the deck's 20 m (Wikipedia)
    half_deck=185.5,      # 371 m long (Wikipedia and the tourism board)
    foot=50.0,            # the supports beyond the arch; not measured: the cliff tops are 55 to 75 m (GLO-90 is unreliable at the edge)
)
LIGHTS.setdefault(IDH_ID, [])


def idh_yc(z):
    """The arch's axis at z: the 280 m arch is drawn with straight pieces between the columns (the paper: lines and planes)."""
    b = IDH
    return b["bottom"] - 0.75 - b["rise"] * (z / b["half"]) ** 2


def idh_w(z):
    b = IDH
    a = abs(z)
    return b["w_mid"] if a <= b["mid"] else b["w_mid"] + (b["w_end"] - b["w_mid"]) * (a - b["mid"]) / (b["half"] - b["mid"])


@landmark(IDH_ID, "Infante Dom Henrique Bridge",
          "Porto's newest bridge over the Douro, opened in 2003 between the Dom Luís I and Maria Pia bridges: a very shallow, thin concrete arch, 280 m between its footings on the granite cliffs and 25 m high, the longest of its kind when built, under a stiff box beam 4.5 m deep that carries the 20 m wide deck 75 m above the river on plate columns every 35 m. It carries a road, two lanes each way, between the Ribeira and Vila Nova de Gaia. Its front faces Gaia to the south.",
          "Ponte Infante Dom Henrique",
          dict(latitude=41.1410443, longitude=-8.6016719, heading_deg=171.1, elevation_m=0.0, osm="way/835566537"),
          storeys=1, jobs=10, basement_levels=0, depth_m=4.0, icon="landmark",
          # OSM way 49982592 (lanes 2 each way); no speed limit is given, so the avenue preset's 50 applies.
          structure=dict(datum="sea"))
def ponte_infante_d_henrique(m):
    b = IDH
    lights = LIGHTS[IDH_ID]
    lights.clear()
    half, top, bottom, t = b["half"], b["top"], b["bottom"], b["thick"]
    nodes = [-140.0, -105.0, -70.0, -35.0, 0.0, 35.0, 70.0, 105.0, 140.0]
    for za, zb in zip(nodes, nodes[1:]):
        wa, wb = idh_w(za) / 2, idh_w(zb) / 2
        ya, yb = idh_yc(za), idh_yc(zb)
        if max(abs(za), abs(zb)) <= b["mid"]:
            # The middle 70 m: the arch and the beam are one box, from the arch's soffit up to the beam's underside.
            loft(m, "concrete", za, rect(-wa, wa, ya - t / 2, bottom), zb, rect(-wb, wb, yb - t / 2, bottom))
        else:
            loft(m, "concrete", za, rect(-wa, wa, ya - t / 2, ya + t / 2), zb, rect(-wb, wb, yb - t / 2, yb + t / 2))
    for z in (-140, -105, -70, 70, 105, 140):                              # the plate columns on the arch
        y0 = idh_yc(z) + t / 2 - 0.2
        m.box("concrete_light", -idh_w(z) / 2, idh_w(z) / 2, y0, bottom, z - 0.8, z + 0.8)
    for sz in (-1, 1):
        m.box("concrete_dark", -10.5, 10.5, 36.0, 47.0, *sorted((sz * (half - 4.0), sz * (half + 14.0))))   # the footings in the cliffs
        m.box("concrete_dark", -0.5, 0.5, -2.0, 36.0, sz * (half + 3.0) - 0.5, sz * (half + 3.0) + 0.5)       # a pin into the rock: the model reaches the ground
        m.box("concrete_light", -b["hw"], b["hw"], b["foot"], bottom, *sorted((sz * 174.2, sz * 175.8)))     # the end columns
        m.box("concrete_dark", -b["hw"], b["hw"], b["foot"], bottom, *sorted((sz * b["half_deck"], sz * (b["half_deck"] - 8.0))))
    # The deck: the box beam, the roadway (two lanes each way round a median), a footway and a rail each side.
    zn = b["half_deck"]
    hw = b["hw"]
    m.box("concrete", -hw, hw, bottom, top - 0.05, -zn, zn)
    m.box("concrete_dark", -0.5, 0.5, top - 0.05, top + 0.3, -zn, zn)
    for s in (-1, 1):
        m.box("asphalt", *sorted((s * 0.5, s * 7.4)), top - 0.05, top, -zn, zn)
        m.box("paving", *sorted((s * 7.4, s * hw)), top - 0.05, top + 0.15, -zn, zn)
        m.box("paint_grey", *sorted((s * (hw - 0.15), s * hw)), top + 0.15, top + 1.2, -zn, zn)
        m.box("paint_white", s * 3.95 - 0.07, s * 3.95 + 0.07, top, top + 0.02, -zn, zn)
    z = -zn + 17.5
    while z < zn - 5.0:
        for s in (-1, 1):
            lamp(m, lights, s * (hw - 0.6), z, top + 0.15, 8.0, 2.2)
        z += 35.0


def idh_tables():
    b = IDH
    zn, top, bottom = b["half_deck"], b["top"], b["bottom"]
    line = [(0.0, top, -zn), (0.0, top, 0.0), (0.0, top, zn)]
    text = deck_table("road", line, network="road", preset="core.avenue", lanes=[2, 2], lane_width_m=3.25)
    # A footway each side (OSM ways 460607444 and 460607445), on the model's paved strips (x = +-7.4 to 10, 15 cm up).
    for side, sx in (("west", -1), ("east", 1)):
        text += "\n" + deck_table("path-" + side, [(sx * (7.4 + b["hw"]) / 2, top + 0.15, -zn), (sx * (7.4 + b["hw"]) / 2, top + 0.15, zn)],
                                   network="path", preset="core.footpath")
    solids = [(0.0, z, idh_w(z) / 2, 0.8, bottom) for z in (-175, -140, -105, -70, 70, 105, 140, 175)]
    deck = [(-zn, bottom), (-35.0, idh_yc(-35.0) - b["thick"] / 2), (0.0, idh_yc(0.0) - b["thick"] / 2),
            (35.0, idh_yc(35.0) - b["thick"] / 2), (zn, bottom)]
    text += "\n".join([
        "", "[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(b['hw'])}", "deck_x = 0.0", f"deck_depth_m = {num(top - 67.0 + 7.4)}", ""])
    TABLES[IDH_ID] = text


idh_tables()


# -----------------------------------------------------------------------------
# Ponte de São João
# -----------------------------------------------------------------------------

# Along +Z towards Porto's Campanhã (north-east), symmetric across x = 0. z = 0 is the middle of the 250 m main
# span. The OSM outline (way 690242771, 1 144 m) shows the piers: two in the river 250 m apart (z = +-125), two
# on the banks 125 m further (z = +-250), five 58.4 m spans to the south-west and two of about 60 m to the north-east.
SJ_ID = "ponte-de-sao-joao"
SJ = dict(
    top=66.0,             # the rails' top: 66 m above the Douro (Wikidata, Commons, Portugal Visitor)
    slab=65.2,            # the top slab, under 0.45 m of ballast and the rails (estimates)
    hw=6.0,               # 12 m wide (Structurae, the outline)
    z_a=-590.0, z_b=483.0,    # the abutments' far ends: 48 m and 62 m long behind the first and last pier (pt.wikipedia)
    river=125.0, bank=250.0,
    piers_sw=(-308.4, -366.8, -425.2, -483.6, -542.0), piers_ne=(310.0, 370.0), abut_ne=421.0,
)
# The ground under the approach, every 30 m from the south-west (Copernicus GLO-90 through Open-Meteo, 90 m cells:
# coarse; only used to stand the approach piers on something below it).
SJ_GROUND = [(-660, 65.0), (-630, 71.0), (-600, 62.0), (-570, 62.0), (-540, 62.0), (-510, 53.0), (-480, 52.0),
             (-450, 52.0), (-420, 52.0), (-390, 42.0), (-360, 58.0), (-330, 58.0), (-300, 48.0), (-270, 48.0),
             (-240, 48.0), (-210, 22.0), (240, 45.0), (270, 45.0), (300, 45.0), (330, 61.0), (360, 61.0),
             (390, 61.0), (420, 60.0), (450, 60.0), (480, 81.0)]
LIGHTS.setdefault(SJ_ID, [])


def sj_depth(z):
    """The box girder's depth: 4 m on the viaducts, 14 m over the river piers, 7 m at mid-span (pt.wikipedia);
    the shape between them is an estimate."""
    a = abs(z)
    if a <= SJ["river"]:
        return 7.0 + 7.0 * (a / SJ["river"]) ** 2
    if a <= SJ["bank"]:
        return 14.0 - 8.0 * ((a - SJ["river"]) / (SJ["bank"] - SJ["river"])) ** 2
    return max(4.0, 6.0 - 2.0 * (a - SJ["bank"]) / 60.0)


def sj_foot(z):
    return min(table_at(SJ_GROUND, z) - 4.0, SJ["slab"] - sj_depth(z) - 6.0)


@landmark(SJ_ID, "São João Bridge",
          "The railway bridge over the Douro between Porto's Campanhã and Vila Nova de Gaia, Edgar Cardoso's last bridge, opened on 24 June 1991 for the Linha do Norte, replacing the Maria Pia bridge: a prestressed concrete box girder 66 m above the river, 1.1 km long, with a 250 m main span between two river piers and two 125 m side spans, a girder 14 m deep over the piers and 7 m at mid-span. It carries the double-track electrified line (25 kV 50 Hz, Iberian gauge). Its front faces Porto's Campanhã to the north-east.",
          "Ponte de São João",
          dict(latitude=41.1388597, longitude=-8.5954222, heading_deg=48.6, elevation_m=0.0, osm="way/690242771"),
          storeys=1, jobs=10, basement_levels=0, depth_m=8.0, icon="landmark",
          # OSM way 14262188: maxspeed 120, 25 kV 50 Hz, gauge 1668.
          structure=dict(rail_speed_kmh=120, datum="sea"))
def ponte_de_sao_joao(m):
    b = SJ
    lights = LIGHTS[SJ_ID]
    lights.clear()
    za, zb = b["z_a"], b["z_b"]
    top, slab, hw = b["top"], b["slab"], b["hw"]
    cuts = [za + (zb - za) * i / 72 for i in range(73)] + [-b["bank"], -b["river"], 0.0, b["river"], b["bank"]]
    cuts = sorted(set(round(c, 3) for c in cuts))
    for c0, c1 in zip(cuts, cuts[1:]):
        d0, d1 = sj_depth(c0), sj_depth(c1)
        # The trapezoid box and the top slab over it.
        loft(m, "concrete", c0, [(-3.6, slab - d0), (3.6, slab - d0), (5.0, slab - 0.8), (-5.0, slab - 0.8)],
             c1, [(-3.6, slab - d1), (3.6, slab - d1), (5.0, slab - 0.8), (-5.0, slab - 0.8)])
        m.box("concrete_light", -hw, hw, slab - 0.8, slab, c0, c1)
    m.box("gravel", -5.4, 5.4, slab, slab + 0.45, za, zb)
    for tx in (-2.0, 2.0):                                                  # two tracks, rails 1.668 m apart
        sleepers_z(m, tx, slab + 0.47, za, zb)                              # on sleepers (#988)
        for r in (-1, 1):
            x = tx + r * 0.834
            m.box("steel", x - 0.07, x + 0.07, slab + 0.45, top, za, zb)
        m.box("iron", tx - 0.04, tx + 0.04, top + 5.2, top + 5.3, za, zb)  # the contact wire
    for s in (-1, 1):
        m.box("paint_grey", *sorted((s * (hw - 0.15), s * hw)), slab, slab + 1.1, za, zb)
    z = za + 20.0
    while z < zb - 10.0:                                                    # the catenary masts and their cross arms
        for s in (-1, 1):
            m.box("paint_grey", s * 5.3 - 0.15, s * 5.3 + 0.15, slab, top + 6.8, z - 0.15, z + 0.15)
        m.box("paint_grey", -5.3, 5.3, top + 6.2, top + 6.5, z - 0.1, z + 0.1)
        z += 60.0
    # The piers: two in the river, the others on the banks and the approaches; the abutments at both ends.
    for s in (-1, 1):
        z = s * b["river"]
        m.box("concrete_light", -3.8, 3.8, -5.0, slab - sj_depth(z), z - 3.2, z + 3.2)
        z = s * b["bank"]
        m.box("concrete_light", -3.4, 3.4, sj_foot(z), slab - sj_depth(z), z - 2.4, z + 2.4)
    for z in b["piers_sw"] + b["piers_ne"]:
        m.box("concrete_light", -3.0, 3.0, sj_foot(z), slab - sj_depth(z), z - 1.5, z + 1.5)
    m.box("concrete_dark", -hw, hw, sj_foot(-570.0), slab - 4.0, za, -542.0)
    m.box("concrete_dark", -hw, hw, sj_foot(450.0), slab - 4.0, b["abut_ne"], zb)


def sj_tables():
    b = SJ
    za, zb, top = b["z_a"], b["z_b"], b["top"]
    line = [(0.0, top, za), (0.0, top, 0.0), (0.0, top, zb)]
    text = deck_table("railway", line, **LINHA_DO_SUL)
    solids = [(0.0, z, 3.8, 3.2, b["slab"] - sj_depth(z)) for z in (-b["river"], b["river"])]
    solids += [(0.0, z, 3.4, 2.4, b["slab"] - sj_depth(z)) for z in (-b["bank"], b["bank"])]
    solids += [(0.0, z, 3.0, 1.5, b["slab"] - sj_depth(z)) for z in b["piers_sw"] + b["piers_ne"]]
    deck = [(z, b["slab"] - sj_depth(z)) for z in (-542.0, -b["bank"], -b["river"], 0.0, b["river"], b["bank"], b["abut_ne"])]
    text += "\n".join([
        "", "[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(b['hw'])}", "deck_x = 0.0", f"deck_depth_m = {num(14.0 + 7.4)}", ""])
    TABLES[SJ_ID] = text


sj_tables()


# -----------------------------------------------------------------------------
# Aqueduto das Águas Livres, the Alcântara valley arcade
# -----------------------------------------------------------------------------

# The OSM outline (way 675995512, man_made=bridge, bridge=aqueduct) is a 5 m wide strip of two straight legs
# bending 30 degrees 337 m from its north-west end; its axis here is the middle of the strip's two sides, at the
# points below (longitude, latitude). The arcade is 941 m long (Wikipedia, pt.wikipedia: the outline's axis is
# 932 m, so the south-east leg is carried on 8.8 m). Heading is the chord from end to end, +Z towards Campolide;
# the model is drawn in real-world axes and mirrored for the game: the bend makes it asymmetric.
AQ_ID = "aqueduto-das-aguas-livres"
AQ_AXIS = [(-9.1723956, 38.7336134), (-9.17206295, 38.7325785), (-9.17202885, 38.73247245),
           (-9.17142945, 38.73065215), (-9.16666295, 38.726796449999995)]
AQ = dict(
    length=941.0,
    apex=100.3,           # the arches' crowns: the Arco Grande's 65.29 m above the valley floor, 35 m (GLO-90)
    deck=104.0,           # the top of the masonry; the cornice and parapet rise 1.0 m more (estimates)
    width=5.0,            # the OSM outline's 4.7 to 6 m (pt.wikipedia: 3.5 m between the parapets)
    big=28.86,            # the Arco Grande's span between piers (pt.wikipedia, the plaque)
)
# Ground along the axis from its north-west end every 20 m (Copernicus GLO-90 through Open-Meteo: 90 m cells, so a
# smoothed valley; 35 m at the floor, with the Arco Grande's 65.29 m rising from it).
AQ_GROUND = [(0.0, 99.0), (20.0, 99.0), (40.0, 100.0), (120.0, 100.0), (140.0, 92.0), (220.0, 92.0), (240.0, 88.0),
             (260.0, 86.0), (300.0, 86.0), (320.0, 81.0), (400.0, 81.0), (420.0, 71.0), (440.0, 59.0), (500.0, 59.0),
             (520.0, 45.0), (560.0, 45.0), (580.0, 35.0), (620.0, 35.0), (640.0, 46.0), (680.0, 46.0), (700.0, 69.0),
             (720.0, 69.0), (740.0, 81.0), (820.0, 81.0), (840.0, 94.0), (920.0, 94.0), (941.0, 98.0)]
LIGHTS.setdefault(AQ_ID, [])


def aq_path():
    """The axis in metres from its chord's middle (east, north) turned to the model's (x, z) and its length by
    stretch: returns (heading_deg, location, points, along)."""
    lat0 = sum(p[1] for p in AQ_AXIS) / len(AQ_AXIS)
    kx, ky = 111320.0 * math.cos(math.radians(lat0)), 110574.0
    pts = [((lon - AQ_AXIS[0][0]) * kx, (lat - AQ_AXIS[0][1]) * ky) for lon, lat in AQ_AXIS]
    (x3, y3), (x4, y4) = pts[-2], pts[-1]
    leg = math.hypot(x4 - x3, y4 - y3)
    total = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(pts, pts[1:]))
    extra = AQ["length"] - total
    pts[-1] = (x4 + (x4 - x3) / leg * extra, y4 + (y4 - y3) / leg * extra)
    ex, ny = pts[-1]
    heading = math.degrees(math.atan2(ex, ny)) % 360.0
    mid = (ex / 2, ny / 2)
    h = math.radians(heading)
    local = []
    for e, n in pts:
        e, n = e - mid[0], n - mid[1]
        local.append((e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h)))
    # The origin goes to the middle of the footprint, as the game's placement check asks (the axis bends, so its
    # chord's middle is up to 55 m off the middle of the box round it): move it there and the points with it.
    cx = (min(p[0] for p in local) + max(p[0] for p in local)) / 2
    cz = (min(p[1] for p in local) + max(p[1] for p in local)) / 2
    local = [(x - cx, z - cz) for x, z in local]
    mid = (mid[0] + cx * math.cos(h) + cz * math.sin(h), mid[1] - cx * math.sin(h) + cz * math.cos(h))
    lat = AQ_AXIS[0][1] + mid[1] / ky
    lon = AQ_AXIS[0][0] + mid[0] / kx
    return round(heading, 1), (round(lat, 7), round(lon, 7)), local


AQ_HEADING, (AQ_LAT, AQ_LON), AQ_POINTS = aq_path()
AQ_ALONG = [0.0]
for _a, _b in zip(AQ_POINTS, AQ_POINTS[1:]):
    AQ_ALONG.append(AQ_ALONG[-1] + math.hypot(_b[0] - _a[0], _b[1] - _a[1]))


def aq_at(s):
    """The axis point s metres from the north-west end: (x, z, direction x, direction z)."""
    s = min(max(s, 0.0), AQ_ALONG[-1])
    i = max(1, min(len(AQ_ALONG) - 1, bisect.bisect_left(AQ_ALONG, s)))
    (x0, z0), (x1, z1) = AQ_POINTS[i - 1], AQ_POINTS[i]
    seg = AQ_ALONG[i] - AQ_ALONG[i - 1]
    u = (s - AQ_ALONG[i - 1]) / seg
    return x0 + (x1 - x0) * u, z0 + (z1 - z0) * u, (x1 - x0) / seg, (z1 - z0) / seg


def aq_height(s):
    """How high the arcade's crown stands over the ground at s: the ground is kept 12 m under it at most."""
    return AQ["apex"] - min(table_at(AQ_GROUND, s), AQ["apex"] - 12.0)


def aq_bays():
    """The 35 arches and 36 piers: 18 round arches down the north-west slope, 14 pointed ones over the valley and
    3 round ones up to Campolide (pt.wikipedia), the Arco Grande at the valley's floor with its 28.86 m span;
    each one's span from the height it must clear, the piers (thicker where taller) taking up the rest of 941 m.
    Returns [(kind, centre, span)] and [(centre, width)]."""
    kinds = "r" * 18 + "p" * 14 + "r" * 3
    total = AQ["length"]
    cent = [total * (i + 0.5) / 35 for i in range(35)]
    for _ in range(60):
        spans = []
        for kind, c in zip(kinds, cent):
            h = aq_height(c)
            if kind == "r":
                spans.append(min(17.0 + 5.0 * min(1.0, h / 30.0), 2.0 * (h - 0.5)))
            else:
                spans.append(min(23.0 + 5.5 * min(1.0, max(0.0, (h - 10.0) / 55.29)), (h - 0.5) / 0.866))
        big = max(range(35), key=lambda i: aq_height(cent[i]))
        spans[big] = AQ["big"]
        edges = [0.0] + [(cent[i] + cent[i + 1]) / 2 for i in range(34)] + [total]
        weights = [3.5 + 3.0 * min(1.0, aq_height(e) / 65.0) for e in edges]
        k = (total - sum(spans)) / sum(weights)
        piers = [w * k for w in weights]
        pos = piers[0]
        cent = []
        for i in range(35):
            cent.append(pos + spans[i] / 2)
            pos += spans[i] + piers[i + 1]
    pier_at = [piers[0] / 2]
    for i in range(35):
        pier_at.append(cent[i] + spans[i] / 2 + piers[i + 1] / 2)
    return list(zip(kinds, cent, spans)), list(zip(pier_at, piers))


AQ_BAYS, AQ_PIERS = aq_bays()


def aq_block(m, mat, s0, s1, w, ya0, ya1, yb0, yb1):
    """A solid on the axis from s0 to s1, w wide, its bottom and top at ya0..ya1 at the start and yb0..yb1 at the end."""
    xa, za, dxa, dza = aq_at(s0)
    xb, zb, dxb, dzb = aq_at(s1)
    dx, dz = xb - xa, zb - za
    n = math.hypot(dx, dz)
    px, pz = dz / n * w / 2, -dx / n * w / 2
    pts = [(xa - px, ya0, za - pz), (xa + px, ya0, za + pz), (xa + px, ya1, za + pz), (xa - px, ya1, za - pz),
           (xb - px, yb0, zb - pz), (xb + px, yb0, zb + pz), (xb + px, yb1, zb + pz), (xb - px, yb1, zb - pz)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def aq_intrados(kind, span, h):
    """The arch's soffit from its left springing to its right one: (distance from the left springing, height)
    points, the crown at the apex. A pointed arch is a lancet of two arcs meeting at the crown, tall for its span
    (the rise 1.6 times the span, or the ground's height if less; an estimate: the Arco Grande's 65 m would
    otherwise be a squat arch on a stack of pier); a round one is a half circle."""
    pts = []
    if kind == "p":
        rise = max(min(h - 0.8, 1.6 * span), span * math.sqrt(3) / 2)
        sp = AQ["apex"] - rise
        r = (span * span / 4 + rise * rise) / span
        phi = math.acos(1 - span / (2 * r))
        for i in range(6):
            a = phi * i / 5
            pts.append((r - r * math.cos(a), sp + r * math.sin(a)))
        pts += [(span - x, y) for x, y in reversed(pts[:5])]
    else:
        r = span / 2
        sp = AQ["apex"] - r
        for i in range(7):
            a = math.radians(180 - 30 * i)
            pts.append((r + r * math.cos(a), sp + r * math.sin(a)))
    return pts


@landmark(AQ_ID, "Águas Livres Aqueduct",
          "Lisbon's great eighteenth-century aqueduct where it strides across the Alcântara valley: 941 m of 35 stone arches, 21 round and 14 pointed, built from 1731 and finished in 1748 to bring the water of the Águas Livres to the city, and spared by the 1755 earthquake. The pointed Arco Grande over the valley floor, 65 m high and 29 m between its piers, was the tallest stone arch in the world when it was finished. Two narrow walkways run either side of the water gallery. The valley's far end faces Campolide to the south-east.",
          "Aqueduto das Águas Livres",
          dict(latitude=AQ_LAT, longitude=AQ_LON, heading_deg=AQ_HEADING, osm="way/675995512"),
          storeys=1, jobs=0, visitors=0, basement_levels=0, depth_m=4.0, icon="landmark",
          structure=dict(datum="sea"))
def aqueduto_das_aguas_livres(m):
    b = AQ
    deck = b["deck"]
    w = b["width"]
    for (kind, c, span), (pa, pw), (pb, pw2) in zip(AQ_BAYS, AQ_PIERS, AQ_PIERS[1:]):
        left = c - span / 2
        pts = aq_intrados(kind, span, aq_height(c))
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            aq_block(m, "concrete_light", left + x0, left + x1, w, y0, deck, y1, deck)
        # the haunches above the springings are the pier's mass; the cornice and the parapets run along the top
        aq_block(m, "concrete", left - 0.2, left + span + 0.2, w + 0.8, deck, deck + 0.6, deck, deck + 0.6)
        aq_block(m, "concrete_light", left, left + span, w - 1.4, deck + 0.6, deck + 1.6, deck + 0.6, deck + 1.6)   # the gallery's cover
    for i, (c, pw) in enumerate(AQ_PIERS):
        g = min(table_at(AQ_GROUND, c), b["apex"] - 12.0)
        top = deck
        lo = 0.0                      # down into the ground: the model stands on the sea level
        # a pier: wider across at the foot (buttressed), straight above, up to the top of the masonry
        xa, za, _, _ = aq_at(c - pw / 2)
        xb, zb, _, _ = aq_at(c + pw / 2)
        dx, dz = xb - xa, zb - za
        n = math.hypot(dx, dz)
        ux, uz = dx / n, dz / n
        cx, cz = (xa + xb) / 2, (za + zb) / 2
        h = top - g
        w0 = w + 4.0 * min(1.0, h / 65.0)
        for lvl0, lvl1, wa, wb in ((lo, g, w0, w0), (g, g + 0.55 * h, w0, w + 0.4 * (w0 - w)), (g + 0.55 * h, top, w + 0.4 * (w0 - w), w)):
            pts = []
            for y, ww in ((lvl0, wa), (lvl1, wb)):
                for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    pts.append((cx + ux * sz * n / 2 + uz * sx * ww / 2, y, cz + uz * sz * n / 2 - ux * sx * ww / 2))
            m.solid("concrete", pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    to_game_axes(m, AQ_ID)


def aq_tables():
    b = AQ
    solids = []
    for c, pw in AQ_PIERS:
        x, z, dx, dz = aq_at(c)
        hx = abs(dz) * b["width"] / 2 + abs(dx) * pw / 2
        hz = abs(dx) * b["width"] / 2 + abs(dz) * pw / 2
        solids.append((-x + 0.0, z, hx, hz, b["deck"]))
    deck = []
    for k in range(0, 48):
        s = 941.0 * k / 47
        x, z, _, _ = aq_at(s)
        deck.append((-x + 0.0, z, b["apex"]))
    text = "\n".join([
        "[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(b['width'] / 2)}", "deck_x = 0.0", f"deck_depth_m = {num(b['deck'] + 1.6 - b['apex'])}", ""])
    TABLES[AQ_ID] = text


aq_tables()



# Landmarks too many or too large for this file live in modules of their own, as europe_transit.py's
# transit_*.py do: each defines register(g), called with this file's globals (landmark, Mesh, LIGHTS,
# TABLES, to_game_axes, rows, deck_table, hull, span...), and adds its assets to this pack in the same run.
# A module that is not there yet is skipped.
for _module in ("landmarks_pt_25_de_abril", "landmarks_pt_lisbon", "landmarks_pt_monuments", "landmarks_pt_vasco_da_gama"):
    if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), _module + ".py")):
        importlib.import_module(_module).register(globals())


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_portugal.py")
    loc = a["location"]
    lines = ["[landmark]"]
    if a["real_name"] is not None:      # a real structure is unique; a generic building (generic_landmarks.py) may be placed again
        lines += ["unique = true", f"real_name = {quote(a['real_name'])}"]
    lines += generic_landmarks.former_lines(a["id"]) + release_hold.hold_lines(a["id"]) + [""]
    if loc is not None:       # a generic landmark (generic_landmarks.py) stands for no real place
        lines += [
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
    extra = TABLES.get(a["id"])
    if extra:
        lines.append(extra)
    return text + "\n" + "\n".join(lines)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    PACK["own_blueprints"] = BLUEPRINTS   # the rest are landmark_blueprints.py's
    PACK["sites"], PACK["stages"] = SITES, STAGES
    # Same folder handling and manifest as the city packs; only the asset.toml gains tables.
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_portugal.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
