#!/usr/bin/env python3
"""Generates the base game's landmarks of northern Europe.

    python3 Tools/assets/landmarks_north_europe.py [--list]

core.landmarks-north-europe: unique landmarks that stand for real structures in the Netherlands, Belgium,
Denmark, Sweden, Finland, Norway and Iceland, each placeable once per map ([landmark] unique) and carrying its
real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS.md for the backlog (entries 91, 44, 19, 20, 23, 24, 88,
40, 41, 100, 65 and 93). One pack for the region, one generator, built as landmarks_spain.py and landmarks_portugal.py are; the
models are original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (Wikipedia's articles, the operators' pages and the OpenStreetMap outlines, read on 6 December 2026
with Nominatim; a figure marked "memory" is from memory and approximate; everything "stylised" or "estimated" is not in a source):

- Atomium, Brussels (1958; rights: see below). Wikipedia and atomium.be ("The Atomium in figures"): 102 m to the top of the mast, nine
  spheres 18 m across, 20 tubes 3.30 m across, 29 m between the spheres, the base pavilion 26 m across; skypoint.com's dimensions
  (a transcription of the 1958 figures): the top sphere's equator 92 m above the ground (302 ft), diagonal tubes 23 m long, twelve
  columns 5 m high under the base sphere. The cube's edge from centre to centre is 29 + 18 = 47 m; its body diagonal (81.4 m) stands
  vertical, so the lowest sphere's centre is 92 - 81.4 = 10.6 m up (the lowest sphere's foot is 1.6 m above the ground, on the
  pavilion) and the top sphere's top is 101 m, with a 1 m mast to the 102 m. The tubes run along the 12 edges and from the 8 corners
  to the middle sphere, 20 in all. Six spheres are open (the three on the axis and the three lower outer ones); the three upper outer ones are
  closed. Stylised: the three bipods under the lower outer spheres (Wikipedia and skypoint give them as 35 m high, 90 m apart; drawn as
  pairs of 1.4 m legs, simplified), the mast, the pavilion's height (4 m) and the spheres' faceting (12 by 6). The OSM relation 19189218
  is a ring 99.8 by 97.2 m (the site) round the structure: its centre is the origin (Nominatim's own centre for it is the same point).
  The Atomium is three-fold symmetric and no source gives the cube's orientation in the plane, so heading_deg is 0 (north): a model
  whose three lower spheres point in a direction that may be turned by 60 or 120 degrees from the real one.
  RIGHTS: the Atomium is a work of 1958 whose image is protected (Sabam in Belgium); the model is the nine spheres and 20 tubes the
  published overall dimensions give, plain grey, with no cladding, lighting or interior detail, not a replica; the owner must do the
  rights check before release.
- Erasmusbrug, Rotterdam (Ben van Berkel, 1996; Wikipedia): 802 m long, 33.8 m wide, a steel pylon 139 m tall, asymmetric and leaning
  back, pale blue, 16 pairs of front stays and two sets of back stays, two box spines (2.25 m high, 1.25 m wide) joined every 4.9 m by
  transverse sections that carry the cycle tracks and footways on 6.7 m cantilevers, four traffic lanes and two tram tracks between the
  spines, a main span of 284 m with 12.5 m of clearance, an 89 m bascule bridge between the pylon and the Kop van Zuid.
  Layout (#1705; the first model had the pylon at the city end, turned the wrong way round): Cement's article of 1994
  (cementonline.nl, "De Erasmusbrug in Rotterdam") numbers the piers from the city bank: pier 1 where the bridge bends, pier 2 51.5 m on,
  the pylon's pier, the bascule cellar that anchors the back stays, pier 5, the left bank; a leaf of 55 by 33 m. OpenStreetMap has the
  river piers from the building register (ways 931083211, 448910879, 448910880, 448910881): along the axis pier 2 stands at -182.5 m,
  the pylon's pier at 100.5 (283 m of main span), the skewed cellar at 178 to 223 and pier 5 at 254 to 282, 105 m of cellar and leaf.
  The outline (way 315069701) ends at 349 m in the south and after the 45 degree bend at the city end, 720 m of deck in all; the rest
  of the 802 m are the ramps, streets on the ground. The straight part of the road (way 45664765) bears 122.73 degrees; the deck's
  middle is 8 m to its left. Levels, the pylon's lean (its legs from beside the deck at 98 m to the kink above 124 m, the top above 129)
  and the back stays' line are measured on the AHN's surface model (0.5 m, PDOK, read 26 December 2026): the road at 7.6 m at the city
  end, 16.7 m over the river, 9.9 m at the bascule and 5 m at the south end; the kink's height (80 m) on side photographs (Commons).
  Estimated: pier 1's and pier 2's legs, the ramp and the building under the city end (way 255338443) as one block, the stays' spacing
  (three crossbeams, 14.7 m), the side girders' depth, the leaf's girders, angle and times; the leaf's hinge is drawn square to the
  road, the real one follows the skewed cellar. The leaf is a moving part (`bascule+z`, [movable], #39). The model is drawn in real
  axes and mirrored by finish(). The game's road deck is
  the avenue with tram (core.tram-avenue): two traffic lanes each way and the two tram tracks between them, as OSM maps the bridge
  (way 45662401, read 8 December 2026: railway=tram, gauge 1435, 600 V DC overhead, maxspeed 60; the road 2+2 at 50 km/h). The
  preset's track is standard gauge; a road deck takes no gauge_mm or power (those keys are for rail decks), and the game does not
  model a tram wire's voltage, so the 600 V DC is not declared. The deck takes the road's 50 and signs its tram tracks at 60
  (lane_speed_kmh, #923). A footpath deck each side.
- Euromast, Rotterdam (Hugh Maaskant, 1960; Wikipedia): 184.6 m (185) with the Space Tower of 1970, 101 m before it, the roof at 104 m,
  the viewing platform ("crow's nest") at 96 m, a concrete shaft 9 m inside with 30 cm walls; the OSM ring (way 238220164) is 26.4 m
  across, taken for the base building. Stylised or estimated: the shaft's outer radius (4.8 m: 9 m inside + walls), the platform's drum
  (22 to 24 m), the Space Tower's mast, its cabin and its top. No broadcast service is declared: the page does not give one.
  Two stages (#1667): `euromast-1960`, opened by Princess Beatrix on 25 March 1960 (nl.wikipedia.org/wiki/Euromast: 107 m with its
  flagpole, which is drawn; its lift house is estimated), and today's since the Space Tower's 85 m of 1970 (same page, and euromast.nl;
  no month found). The Space Cabin that turns round the mast came in 1983 (nl.wikipedia): no stage of its own, one small ring at this
  scale. The capacity of 1960 (1,000 a day) and its ticket are estimates.
- Turning Torso, Malmo (Santiago Calatrava, 2005; Wikipedia): 190 m, 54 floors in nine segments of five, the top floor at 178.79 m, the
  top segment turned 90 degrees clockwise from the ground floor, 27 500 m2 of floor, a steel exoskeleton, five lifts. The OSM building
  way 30926877 is an irregular pentagon 37 by 23 m (the base): its centre is the origin and the long axis (bearing 27 degrees) the heading.
  Stylised: the floor plates are square (the real ones are irregular pentagons), 26 m a side at the foot narrowing to 17 m (the mean floor is
  509 m2: 27 500 over 54), turned a constant 1.7 degrees a floor; the exoskeleton is a spine of white struts every five floors; the roof and its
  crown. Drawn in real axes (the twist is clockwise seen from above) and mirrored, like the Aqueduct of Segovia. RIGHTS: Calatrava's
  recent tower; the model keeps only the published dimensions, the twist and the nine-segment rhythm, with plain square plates and
  generic glazing, not a replica; the owner must check before release.
- Oresund Bridge (Georg Rotne, 2000; Wikipedia): 7 845 m between the Swedish coast and Peberholm, a cable-stayed bridge of 1 092 m
  (main span 490 m, side spans of 141 m next to the pylons and 160 m outside them, pylons of 204 m, 57 m of clearance), approaches of 140 m
  spans (120 m at the abutments), 23.5 m wide, the road (E20, four lanes) on top and the double-track Oresund railway under it inside a steel truss,
  a grade of 1.56 per cent, 120 km/h designed for the road, 200 km/h passenger trains. Memory: the Swedish approach 3 739 m and the Danish
  3 014 m (the OSM outlines give 3 744 and 3 008 m, so they are right). OSM: way 370256014 (the Swedish approach, a curve from 109 to 98
  degrees) and way 912575184 (the Danish approach, 120 to 113 degrees): the middle line between the two long sides of each outline
  is the alignment (see "Bridges in pieces" below), the cable-stayed bridge the straight line between them (1 099 m). The road's level
  at the pylons (67 m: 57 m of clearance and the truss's depth) and the truss's depth (10 m) and the rails' level are estimated; the approaches
  rise from 8.7 m at the Swedish end and 20 m at the Peberholm end at 1.56 per cent (from that 67 m). The railway's tags (OSM ways
  407577904, 148503045, 370256010 and 342936562 on the bridge, read 8 December 2026): Oresundsbanan, double track, gauge 1435, 25 kV
  50 Hz, 200 km/h, all the way across; the Danish system meets Sweden's 15 kV 16.7 Hz at a neutral section on land at Lernacken
  (way 806232321, frequency 0, about 600 m east of the Swedish abutment), so every piece carries 25 kV 50 Hz. The E20 (ways 148500437,
  370255940, 23283662, 304383858): two lanes each way, maxspeed 110. Each pier is one hollow shaft with pointed ends, about 18 m across the bridge and 6 m along it at the sea bed
  (Kirkegaard, Hebsgaard and Jensen, Coastal Engineering 1998; OSM maps the piers 18 m across, such as way 370255945); how little it narrows,
  its two bearings and the lower chords 16 m apart are from photographs.
  The spans, from the Swedish end: 3 of 120 m and 24 of 140, the cable-stayed 160 + 141 + 490 + 141 + 160, then 18 of 140 and 4 of 120. Published:
  42 spans of 140 m and 7 of 120 in the approaches (Dragados, who supplied them; ACI abstract 51709240) and 18 of 140 among the Danish approach's
  22 (Structurae); their order is that of the piers in OSM (ways 370255945 to 370255992 and 912575178 to 912575182: 364 m to the third, then
  3 366 m to the cable-stayed bridge; 141 and 160 m beyond each pylon), and a photograph measured in perspective has the same two side spans.
  The outlines are 0.1 to 0.3 per cent longer than these sums, and the spans are stretched to them. The truss has a node every 20 m (photographs:
  six bays in a 120 m span). The pylons' legs stand free above the deck, with a beam under it only, and each leg carries ten pairs of stays each
  way (80 pairs in all: oresundsbron.com), a harp of parallel lines reaching about 210 m from the pylon, past the first side pier (photographs).
- Great Belt East Bridge (Storebaelt, 1998; Wikipedia): 6 790 m, a suspension bridge with a main span of 1 624 m (side spans of 535 m: memory),
  pylons 254 m above the sea, 65 m of clearance, 31 m wide, four lanes of E20, 19 pillars 193 m apart outside the main span (12 in Zealand's
  approach, 7 by Sprogoe: 13 and 8 spans of 193 m); the rail goes through a tunnel (no railway is mapped on the bridge; the E20's ways
  4360591, 4360602, 652134635 and 652134636 have two lanes each way and maxspeed 110, read 8 December 2026). OSM: way 378889740 (Zealand's approach, 2 517 m), way 378892120
  ("Oestbroen", the suspension bridge, 2 691.5 m, bearing 77 degrees) and way 379382570 (Sprogoe's approach, 1 555 m), the alignment through
  their middle lines (see "Bridges in pieces" below); four pieces, heading about 257 from Zealand towards Sprogoe. Estimated: the deck level
  (72 m at the pylons, 52 m at the anchorages, 22 m at the ends), the girder's depth (4.4 m), the cable's sag (about 1:10) and the box
  girder (5.6 m deep). The anchor blocks stand on caissons of 121.5 by 54.5 m (Gimsing); above the water OSM maps them 106 to 110 m long and
  39 to 50 m wide (ways 378892119 and 379382569): from the joint of the decks, 535 m from the pylon, 27 m towards it and 81 m back, so the
  suspension bridge's piece has their front legs and the approaches' pieces the long legs behind. Their shape, an open A on each side of the
  deck, the pylons' cross beams (none under the deck: Gimsing), the pylons' base (47 by 16 m: OSM ways 378892121 and 389375714) and the approach
  piers, about 16 m wide and 5 m thick, are from photographs.
- Maeslantkering, Hook of Holland (1997; Wikipedia, rijkswaterstaat.nl): two gates 210 m long and 22 m high, two steel truss arms 237 m
  long and about 20 m high, ball joints 10 m across (680 t), the Nieuwe Waterweg 360 m wide. The OSM relation 279919 has two dock outlines
  245 m along the waterway by 211 m across, their centres 577 m apart along a line bearing 39.5 degrees, so the waterway runs at 129.5
  degrees; the heading is 309.5, +Z towards the sea. The model draws the barrier open, symmetric: the docks the size of the outlines, a gate
  and an arm in each, the joint at one end (which end is not verified: "at the rear of its gate", the sources say). Stylised: the arm's shape
  (two chords on top, one below, diagonals), the gate's thickness (15 m, the source gives 15 cm in one place and 15 m in another) and the 5 m of it
  below the dock's floor.
- Hallgrimskirkja, Reykjavik (Gudjon Samuelsson, 1937 design, built 1945-86; Wikipedia): the tower is 74.5 m, the tallest building in Iceland. The
  OSM relation 6184378 is 49.6 m wide and 67.6 m deep with its front (the tower's side) towards the NNW, the street Skolavordustigur: that
  is the heading, 329 degrees; the middle of the outline is the origin. Symmetric about the axis, no mirror. Stylised and estimated: the
  nave's height (24 m to the eaves, 31 m to the ridge), the wings' stepping and the column ribs, the tower's set-backs and its width,
  the spire. The real tower is more slender; the figures of the outline and the tower's height are the sources'.
- Oslo Opera House, Bjorvika (Snohetta, 2008; rights: stylised from published overall dimensions only): the OSM way 810259696 is 226.5 by
  122.9 m with its long axis along 108 degrees, so the front (towards the fjord) is bearing 198; the fly tower is 54 m (Wikipedia and the
  Opera's pages; memory for the exact figure), the building about 207 m long (NTNU). RIGHTS: Snohetta's building is protected
  architecture; the model is a plain faceted white roof sloping to the front, a fly tower and a stage house within those overall
  dimensions, not a replica; the owner must do the rights check before release. Estimated: the crest's height (21 m), the facets, the fly
  tower's footprint (80 by 40 m), the glass foyer.
- Gerbrandytoren, IJsselstein (1961; nl and en Wikipedia, read 8 December 2026): 366.8 m since 2007 (382.5 m from 1962, 375 m from
  1987; OSM height 367), a concrete tower of about 100 m with 25 floors, the top floor at 96 m, 10.3 m across inside with 30 cm walls,
  its widest landing ring 17.6 m across; a guyed steel tube mast 2 m across (266 m as built) standing on the 23rd floor's slab at 90 m,
  guyed on three sides at 155, 226, 297 and 350 m (12 guys) to three anchor blocks of about 1 000 t; at the top a square spine of about
  10 m and a glass-fibre cylinder of 1987, 1.6 m across and 18.7 m long. Broadcasts: national FM (11 stations listed for 2025), DAB+ and
  DVB-T. OSM: way 54688034 (the tower's ring from the BAG, round, 38 nodes 5.33 to 5.39 m out: the shaft is drawn 10.7 m across to
  the ground, its real footprint, with no wider foot; the middle of its bounding box is the tower's axis) and the three anchor
  blocks, ways 178709104, 178704223 and 178703435 (about 6 by 5.6 m, 219 to 225 m from the axis, bearing 338.3, 98.2 and 217.9 degrees),
  with their guys (ways 193000827, 193000828, 192998902). The heading is 338.1, +Z towards the north anchor; the anchors are drawn at
  their OSM places. The model, tower and anchors, is recentred on its bounds (the origin is 55 m from the tower along the heading) and
  mirrored by finish(). Estimates: the equipment rings' levels (66 to 96 m), the mast's split into tube, spine and cylinder (338 m and
  348.1 m), its red and white bands, the guys' thickness (0.25 m), the blocks' height (3 m), the door; the number of TV multiplexes (4)
  and the ranges are game values. No source mentions visitors: [attraction] none. The BAG building of 1960 41 m west of the tower
  (way 288506446) is a building of its own: a real map builds it.
- Kaknaestornet, Stockholm (Hans Borgstrom and Bengt Lindroos, 1967; sv and en Wikipedia, read 8 December 2026): 155 m, 170 m with a
  16 m antenna tower, 34 floors, square in plan; the restaurant at 134 m (the 28th floor; the cafe on the 30th, an outdoor caged deck on
  the 31st); Teracom's central node for radio and television; closed to the public since 2018 (the restaurant and shop with it),
  [attraction] none. OSM: way 593144774 (the outline, a square 15.2 m a side and the same square turned 45 degrees, 21.1 m across, an
  eight-pointed star: the shaft's plan) and its building parts: slabs at 98.5, 103.5, 108.5 and 113.5 m, the head from 136 to 148 m in
  glass and concrete bands, a turned square 10.7 m a side to 155 m. The square's sides bear 1.8 degrees, the heading. The low
  building round its foot is drawn from its OSM outline (relation 14254790, 61 by 58 m with an east wing; the entrance, the shop and
  the monitoring centre of 1991, sv.wikipedia), with the glass-roofed entrance south of it (way 1303205070, one storey, a gabled
  glass roof) and the 13 satellite dishes OSM maps on the east wing's roof (nodes 9819435092 to 9819435104). That makes the model
  asymmetric: drawn in real axes, mirrored and recentred on its bounds by finish() (the origin is about 9 m east of the tower).
  Estimates: the low building's height (6.5 m: no source gives it), the entrance's (3.5 m and a 1.5 m roof), the dishes' size, the
  dishes on the tower, the antenna's section; the TV multiplexes (5), radio stations (8) and ranges are game values (the sources
  give no counts). The seven dishes on the ground west of the building are not drawn.
- Naesinneula, Tampere (1971; fi and en Wikipedia, read 8 December 2026): 168 m with the antenna, the tower's body 134.5 m, the
  tallest free-standing structure in Finland; slip-formed from 8 June 1970, 10.525 m across where it began and 2 cm narrower each
  metre up, walls 60 cm; an open terrace at 110 m, the viewing deck and cafe at 120 m, the revolving restaurant at 124 m (a turn in 45
  minutes); three lifts; seven FM stations of Digita and two amateur transmitters. OSM: way 680725378 (the head's ring, 24.5 m across,
  the tower's axis) and its building parts: the shaft from 10 m, rising from the park's glass building (way 88360588: two storeys,
  10 m, a flat roof, 66.7 by 41.2 m with the tower at its east end, drawn from its outline) with the planetarium's dome on its roof
  (way 171495227: 13.5 m across, 4 m high, to 14 m), the balcony at 111 to 113 m (13.7 m across), the deck at 120
  to 124 m (22.1 m), the restaurant at 124 to 128 m (24.5 m) under a metal edge 25.7 m across, the antenna to 168 m and the weather
  light at 145 to 150 m. Heading 0; with its base building the model is asymmetric, so it is drawn in real axes, mirrored and
  recentred on its bounds by finish() (the origin is about 21 m west-south-west of the tower). Estimates: the opening hours (11 to 23), the
  ticket (12 euros), the capacity, the radio range, the glass building's roof slab.
- Not in this pack: Kapellbruecke and Wasserturm (entry 50) and Grande Dixence (entry 97), both in Switzerland.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import _cross, _norm, _sub  # noqa: E402
from landmark_kit import GAME_SCALE, Kit, coord, game_origin, lerp_table, move, poly_prism, rows, stretch  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
import release_hold  # noqa: E402
import generic_landmarks  # noqa: E402
from track_sleepers import sleepers, spacing_for  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-north-europe"
PACK = dict(
    name="Landmarks of northern Europe",
    description="Unique landmarks of the Netherlands, Belgium, Denmark, Sweden, Finland, Norway and Iceland at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of northern Europe, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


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


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def band(m, y0, y1, r0, r1, bands, seg=8):
    """A mast in alternate aviation red and white bands about the axis, the radius changing linearly."""
    for k in range(bands):
        fa, fb = k / bands, (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "paint_white", 0, 0, r0 + (r1 - r0) * fa, r0 + (r1 - r0) * fb,
                  y0 + (y1 - y0) * fa, y0 + (y1 - y0) * fb, seg=seg)


def dishes(m, y, r, count, size, start=0.3):
    """Microwave link dishes (drums with a white radome face) round a radius at height y."""
    for i in range(count):
        a = start + 2 * math.pi * i / count
        ca, sa = math.cos(a), math.sin(a)
        m.tube("paint_grey", (r * ca, y, r * sa), ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), size / 2 * 0.95, size / 2, seg=10)
        m.tube("paint_white", ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), ((r + size * 0.5) * ca, y, (r + size * 0.5) * sa),
               size / 2, size / 2 * 0.9, seg=10)


# ---- places on the globe ------------------------------------------------------------------------------------------

def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    e, n = offset(a, b)
    return math.hypot(e, n)


def along(a, b, s):
    """The point s metres from a towards b."""
    e, n = offset(a, b)
    d = math.hypot(e, n)
    return move(a[0], a[1], e / d * s, n / d * s)


# ---- real axes and the game's -------------------------------------------------------------------------------------

def triangulate(pts):
    """Ear clipping of a simple polygon (x, z points): triples of indices, counter-clockwise."""
    n = len(pts)
    order = list(range(n))
    if sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) < 0:
        order.reverse()

    def cross(a, b, c):
        return (pts[b][0] - pts[a][0]) * (pts[c][1] - pts[a][1]) - (pts[b][1] - pts[a][1]) * (pts[c][0] - pts[a][0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = order[k - 1], order[k], order[(k + 1) % len(order)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(i not in (a, b, c) and cross(a, b, i) >= 0 and cross(b, c, i) >= 0 and cross(c, a, i) >= 0 for i in order):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            break
    if len(order) == 3:
        tris.append(tuple(order))
    return tris


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top (the roof material, else mat)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)
    for a, b, c in triangulate(pts):
        cx = (pts[a][0] + pts[b][0] + pts[c][0]) / 3
        cz = (pts[a][1] + pts[b][1] + pts[c][1]) / 3
        m.face(roof or mat, [(pts[k][0], y1, pts[k][1]) for k in (a, b, c)], (cx, y1 - 1.0, cz))


def real_xz(origin, heading, lat, lon):
    """A place's x (to the right) and z (forward along the heading) from origin (lat, lon), metres, real axes."""
    e, n = offset(origin, (lat, lon))
    h = math.radians(heading)
    return round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)


def outline_xz(origin, heading, latlons):
    """An OSM outline (lat, lon nodes, the closing one left out) in real axes about origin."""
    return [real_xz(origin, heading, la, lo) for la, lo in latlons]


def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees clockwise seen from above
    (+Z towards +X) about Y."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    pts = []
    for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)):
        pts.append((cx + u * c + v * s, cz - u * s + v * c))
    poly_prism(m, mat, pts, y0, y1)


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# SECTIONS
# =============================================================================

# =============================================================================
# Atomium (rights: model stylised from published overall dimensions only)
# =============================================================================

ATOMIUM_ID = "nine-sphere-pavilion"      # was atomium (generic since #917, see generic_landmarks.py)
ATOM_R = 9.0                  # spheres 18 m across
ATOM_EDGE = 47.0              # centre to centre along a cube edge: 29 m between the spheres + 18 m
ATOM_BOTTOM_Y = 10.6          # the lowest sphere's centre: the top sphere's equator is 92 m (skypoint.com) less the diagonal
ATOM_TUBE_R = 1.65            # tubes 3.30 m across
ATOM_HEADING = 0.0
ATOM_LAT, ATOM_LON = 50.8949208, 4.341377


def atom_vertices():
    """The cube's 8 corners and its centre, with a body diagonal vertical (x, y, z in metres): the 3 lower and 3 upper outer
    spheres, the two on the axis and the one in the middle. Symmetric about the plane x = 0."""
    h = ATOM_EDGE / 2
    pts = {}
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                x = (sx - sy) / math.sqrt(2) * h
                y = (sx + sy + sz) / math.sqrt(3) * h
                z = (sx + sy - 2 * sz) / math.sqrt(6) * h
                pts[(sx, sy, sz)] = (x, y + ATOM_BOTTOM_Y + math.sqrt(3) * h, z)
    pts[(0, 0, 0)] = (0.0, ATOM_BOTTOM_Y + math.sqrt(3) * h, 0.0)
    return pts


def atomium_real(m):
    v = atom_vertices()
    for p in v.values():
        m.ellipsoid("paint_silver", p[0], p[1], p[2], ATOM_R, ATOM_R, ATOM_R, seg=12, rings=6)
    corners = [k for k in v if k != (0, 0, 0)]
    for a in corners:                                   # the 8 tubes from the corners to the centre
        m.tube("steel", v[a], v[(0, 0, 0)], ATOM_TUBE_R, ATOM_TUBE_R, seg=8)
    for i, a in enumerate(corners):                     # the 12 edges of the cube
        for b in corners[i + 1:]:
            if sum(1 for k in range(3) if a[k] != b[k]) == 1:
                m.tube("steel", v[a], v[b], ATOM_TUBE_R, ATOM_TUBE_R, seg=8)
    # the pavilion under the lowest sphere (26 m across) and the legs under the three lower outer spheres
    m.frustum("glass", 0.0, 0.0, 13.0, 13.0, 0.0, 4.0, seg=14)
    m.frustum("concrete_light", 0.0, 0.0, 13.6, 13.6, 4.0, 4.6, seg=14)
    for k in corners:
        x, y, z = v[k]
        if sum(k) == -1:                                 # the three lower outer spheres
            r = math.hypot(x, z)
            ux, uz = x / r, z / r
            for s in (-1, 1):
                fx, fz = x + ux * 4.0 + -uz * s * 6.0, z + uz * 4.0 + ux * s * 6.0
                m.beam("steel", (x * 0.97, y - ATOM_R * 0.7, z * 0.97), (fx, 0.0, fz), 1.4)
    top = v[(1, 1, 1)]
    m.tube("steel", (top[0], top[1] + ATOM_R - 0.5, top[2]), (top[0], 102.0, top[2]), 0.45, 0.05, seg=6)
    beacon(ATOMIUM_ID, m, top[0] + 3.0, top[1] + ATOM_R - 0.2, top[2])



def atomium_build(m):
    atomium_real(m)
    finish(m, ATOMIUM_ID)


ATOM_LAT2, ATOM_LON2 = origin_at(lambda m: atomium_build(m), ATOMIUM_ID, ATOM_LAT, ATOM_LON, ATOM_HEADING)


@landmark(
    ATOMIUM_ID, "Nine-Sphere Pavilion",
    "A monument of nine stainless-steel spheres 18 m across, the corners and centre of a cube stood on its corner, joined by "
    "20 tubes 3.3 m across, 102 m to the top of its mast. Six spheres are open to visitors, with an exhibition, a panoramic "
    "restaurant in the top sphere and a lift in the central tube. A stylised mass from overall dimensions, not a replica.",
    None,
    None,   # generic: stands for no real place (it was drawn from the Atomium; its place was relation/19189218)
    storeys=9, jobs=60, basement_levels=0, depth_m=8.0)
def atomium(m):
    atomium_build(m)


EXTRA[ATOMIUM_ID] = "\n".join([
    # Six of the nine spheres are open (Wikipedia); the hours and the ticket are estimates, not read from the operator.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 3000",
    "open = 10",
    "close = 18",
    'days = "daily"',
    "ticket = 16",
    "stay = 90",
    "outdoor = false",
    "",
])


# =============================================================================
# Erasmusbrug, Rotterdam
# =============================================================================
#
# Drawn in real axes about a point of its straight part, +Z along it from the city (north) bank to the Kop van Zuid (122.73 degrees), and
# mirrored and recentred by finish(): at the city end it bends 45 degrees to the north. The piers and the deck's middle line come from
# OpenStreetMap, the levels from the AHN's surface model (see the notes at the top).

ERASMUS_ID = "erasmusbrug"
ER_HEADING = 122.73
# The middle of the deck on the line z = 0: 8.0 m to the left of the southbound carriageway's line (OSM way 45664765).
ER_LAT, ER_LON = move(51.9093228, 4.4859616, -8.0 * math.cos(math.radians(ER_HEADING)), 8.0 * math.sin(math.radians(ER_HEADING)))
ER_PIER1, ER_PIER2 = -234.0, -182.5          # pier 1, where the bend begins, and pier 2 at the city quay, 51.5 m on
ER_PYLON_Z = 100.5                           # the pylon's pier: 283 m of main span between it and pier 2 (published: 284)
ER_HINGE, ER_TIP = 206.5, 263.5              # the bascule leaf, from the cellar to pier 5 (published: a leaf 55 m long)
ER_ABUTMENT = 333.0                          # the south abutment's face; the deck ends at 349
ER_PYLON_H = 139.0
# The deck's middle line, city end to south end: x, the road's level, z. The game carries the road on the smooth curve through these
# points (StructureDeck.Pieces), within 0.1 m of the surveyed surface, and the model is drawn along that same curve.
ER_LINE = [(-74.2, 7.6, -346.2), (-37.6, 9.36, -309.2), (-7.1, 11.24, -263.4), (0.0, 12.74, -215.0), (0.0, 13.85, ER_PIER2),
           (0.0, 16.03, -110.0), (0.0, 16.74, -35.0), (0.0, 15.81, 35.0), (0.0, 13.7, ER_PYLON_Z), (0.0, 10.9, 175.0),
           (0.0, 9.85, ER_HINGE), (0.0, 7.74, ER_TIP), (0.0, 5.0, 349.0)]
ER_STRAIGHT = 4                              # from this point of the line on (pier 2) the deck is straight
ER_HALF = 16.9                               # deck 33.8 m wide
ER_SPINE = 10.2                              # outer face of each box spine
ER_UNDER = 2.6                               # the deck's depth, road to the spines' underside
# The river piers' outlines (OSM ways 931083211, 448910879, 448910880 and 448910881, from the building register), x from the deck's middle.
ER_PIER2_RING = [(-13.5, -182.6), (-11.5, -185.3), (-4.0, -186.7), (4.0, -186.5), (12.0, -185.0), (13.8, -182.8), (12.0, -179.9), (0.0, -178.2),
                 (-8.0, -179.0)]
ER_PYLON_RING = [(-28.1, 93.7), (-21.7, 91.3), (21.5, 91.0), (29.6, 93.8), (22.7, 110.1), (-21.6, 110.1)]
ER_CELLAR_RING = [(-25.5, 185.8), (21.8, 177.7), (26.8, 191.0), (33.6, 194.8), (31.6, 198.2), (-31.5, 223.1), (-39.5, 222.6), (-38.1, 218.7),
                  (-33.3, 214.7)]
ER_PIER5_RING = [(21.0, 255.2), (30.2, 253.8), (29.3, 258.0), (25.7, 261.4), (21.0, 264.3), (-21.4, 281.3), (-29.0, 282.3), (-31.6, 280.4),
                 (-22.7, 272.7)]
# The pylon: (y, x of one leg's middle, z, half across, half along). Two legs outside the deck lean south and together up to the kink at
# 80 m; from there they stand upright, joined from about 95 m on.
ER_PYLON = [(3.5, 21.0, 98.0, 1.8, 6.6), (80.0, 4.6, 124.5, 2.4, 4.8), (96.0, 2.9, 126.3, 2.9, 4.8), (118.0, 2.1, 128.0, 2.1, 4.2),
            (133.0, 1.6, 129.0, 1.6, 3.0)]


def curve_pieces(points):
    """The cubic Bezier pieces the game draws a deck's line with (StructureDeck.Pieces in AssetLandmark.cs), as control points."""
    n = len(points)
    h = [math.hypot(b[0] - a[0], b[2] - a[2]) for a, b in zip(points, points[1:])]
    tangent = []
    for i in range(n):
        j = min(max(i - 1, 0), n - 3)
        a, b = h[j], h[j + 1]
        if i == j:
            c = (-(2 * a + b) / (a * (a + b)), (a + b) / (a * b), -a / (b * (a + b)))
        elif i == j + 1:
            c = (-b / (a * (a + b)), (b - a) / (a * b), a / (b * (a + b)))
        else:
            c = (b / (a * (a + b)), -(a + b) / (a * b), (a + 2 * b) / (b * (a + b)))
        tangent.append([math.fsum(c[k] * points[j + k][q] for k in range(3)) for q in range(3)])
    return [(points[i], [points[i][q] + tangent[i][q] * h[i] / 3 for q in range(3)],
             [points[i + 1][q] - tangent[i + 1][q] * h[i] / 3 for q in range(3)], points[i + 1]) for i in range(n - 1)]


ER_PIECES = curve_pieces(ER_LINE)


def er_at(s):
    """A cross section of the deck at s, the line's point number and the way to the next (4.5: half way from pier 2 to the next point):
    x, the road's level and z of its middle, and the unit vector to its right."""
    i = min(int(s), len(ER_PIECES) - 1)
    t, b = s - i, ER_PIECES[i]
    u = 1.0 - t
    x, y, z = (u * u * u * b[0][q] + 3 * u * u * t * b[1][q] + 3 * u * t * t * b[2][q] + t * t * t * b[3][q] for q in range(3))
    dx, dz = (3 * u * u * (b[1][q] - b[0][q]) + 6 * u * t * (b[2][q] - b[1][q]) + 3 * t * t * (b[3][q] - b[2][q]) for q in (0, 2))
    d = math.hypot(dx, dz)
    return x, y, z, dz / d, -dx / d


def er_s(z):
    """The section at z on the straight part, where z runs evenly from point to point."""
    i = ER_STRAIGHT
    while i < len(ER_LINE) - 2 and z > ER_LINE[i + 1][2]:
        i += 1
    a, b = ER_LINE[i][2], ER_LINE[i + 1][2]
    return i + (z - a) / (b - a)


def er_road(z):
    return er_at(er_s(z))[1]


def er_corner(c, u, y):
    """The point u to the right of a cross section's middle, at height y."""
    return tuple(round(v, 12) for v in (c[0] + u * c[3], y, c[2] + u * c[4]))


def er_band(m, mat, a, b, u0, u1, lo, hi, origin=(0.0, 0.0, 0.0), foot=None):
    """A piece of the deck between cross sections a and b, from u0 to u1 right of its middle and from lo to hi above the road; foot: its
    underside's own height instead (a wall down to the ground)."""
    p = []
    for k, level in enumerate((lo, hi)):
        for c, us in ((a, (u0, u1)), (b, (u1, u0))):
            for u in us:
                q = er_corner(c, u, foot if foot is not None and k == 0 else c[1] + level)
                p.append(tuple(q[i] - origin[i] for i in range(3)))
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def er_deck(m, a, b, origin=(0.0, 0.0, 0.0), spines=True):
    """One length of the deck: two box spines, the road and tram floor between them, the cantilevers and the red cycle tracks on them."""
    for s in (-1, 1):
        if spines:
            er_band(m, "paint_silver", a, b, *sorted((s * (ER_SPINE - 1.25), s * ER_SPINE)), -2.5, -0.2, origin)
        er_band(m, "concrete_light", a, b, *sorted((s * ER_SPINE, s * ER_HALF)), -1.0, 0.0, origin)
        er_band(m, "brick_red", a, b, *sorted((s * (ER_SPINE + 0.4), s * (ER_SPINE + 3.4))), 0.0, 0.1, origin)
    er_band(m, "asphalt", a, b, -(ER_SPINE - 1.25), ER_SPINE - 1.25, -0.7, 0.0, origin)


def er_pylon(y):
    """One leg of the pylon at height y: x of its middle, z, half its width across the bridge and along it."""
    for (y0, *a), (y1, *b) in zip(ER_PYLON, ER_PYLON[1:]):
        if y <= y1:
            break
    f = (y - y0) / (y1 - y0)
    return [p + (q - p) * f for p, q in zip(a, b)]


def erasmus_real(m):
    # The deck: 8 m lengths round the bend, about 20 m on the straight; the bascule's opening is left to its leaf.
    stations = [k / 6.0 for k in range(6 * ER_STRAIGHT)]
    for i in range(ER_STRAIGHT, len(ER_LINE) - 1):
        n = max(1, int(round((ER_LINE[i + 1][2] - ER_LINE[i][2]) / 20.0)))
        stations += [i + k / n for k in range(n)]
    stations.append(len(ER_LINE) - 1.0)
    hinge = float([p[2] for p in ER_LINE].index(ER_HINGE))
    for sa, sb in zip(stations, stations[1:]):
        if not hinge <= sa < hinge + 1.0:
            er_deck(m, er_at(sa), er_at(sb))
    # The city end: a ramp between walls, then the building under the bridge; open to the quay from there to pier 1.
    for k in range(16):
        er_band(m, "concrete", er_at(k * 2.2 / 16.0), er_at((k + 1) * 2.2 / 16.0), -ER_HALF + 1.5, ER_HALF - 1.5, 0.0, -0.9, foot=-1.0)
    # Pier 1 on the quay and pier 2 at its edge: two slanting legs each under the spines, pier 2's on its base in the river.
    poly_prism(m, "concrete_dark", ER_PIER2_RING, -6.0, 3.0)
    for zp, c, foot in ((ER_PIER1, er_at(2.0 + (ER_PIER1 - ER_LINE[2][2]) / (ER_LINE[3][2] - ER_LINE[2][2])), 0.0),
                        (ER_PIER2, er_at(float(ER_STRAIGHT)), 3.0)):
        for s in (-1, 1):
            m.taper("concrete", 5.0, 6.5, foot, c[1] - 2.5, zp - 1.6, zp + 1.6, zp - 1.6, zp + 1.6, cx=c[0] + s * 4.8, cx1=c[0] + s * 8.6)
    # The pylon's pier, the bascule cellar, pier 5 beyond the opening and the south abutment.
    poly_prism(m, "concrete", ER_PYLON_RING, -6.0, 4.2)
    outline_prism(m, "concrete", ER_CELLAR_RING, -6.0, 8.0)
    outline_prism(m, "concrete", ER_PIER5_RING, -6.0, er_road(275.0) - 2.4)
    er_band(m, "concrete", er_at(er_s(ER_ABUTMENT)), er_at(er_s(349.0)), -ER_HALF + 1.5, ER_HALF - 1.5, 0.0, -0.9, foot=-1.0)
    # The deep side girders from the pylon's legs back to the cellar, where the back stays pull on them.
    for s in (-1, 1):
        x0, x1 = sorted((s * 16.9, s * 19.4))
        for za, ya, zb, yb in ((98.0, 4.0, 113.0, 6.4), (113.0, 6.4, 187.0, 8.0)):
            deckbox(m, "glass", x0, x1, za, ya, er_road(za) + 0.3, zb, yb, er_road(zb) + 0.3)
    # The pylon: its two legs and the shaft they join in, split at the tip.
    for s in (-1, 1):
        for (ya, xa, za, wa, da), (yb, xb, zb, wb, db) in zip(ER_PYLON, ER_PYLON[1:]):
            m.taper("glass", 2 * wa, 2 * wb, ya, yb, za - da, za + da, zb - db, zb + db, cx=s * xa, cx1=s * xb)
        y, x, z, w, d = ER_PYLON[-1]
        ring = [(s * (x - w), y, z - d), (s * (x + w), y, z - d), (s * (x + w), y, z + d), (s * (x - w), y, z + d)]
        m.solid("glass", ring + [(s * 0.3, y + 1.5, z), (s * 2.4, ER_PYLON_H, z - 1.2), (s * 2.4, ER_PYLON_H, z + 1.2)],
                [(0, 1, 2, 3), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 4, 6), (3, 0, 4), (4, 5, 6)])
    beacon(ERASMUS_ID, m, 0.0, ER_PYLON[-1][0] + 1.0, ER_PYLON[-1][2])
    # 16 pairs of front stays over the main span, one every 14.7 m (three crossbeams), and the back stays to the cellar.
    for k in range(16):
        ya, zk = 72.0 + 3.7 * k, 82.5 - 14.7 * k
        x, z, w, d = er_pylon(ya)
        for s in (-1, 1):
            m.beam("steel", (s * x, ya, z - d + 0.3), (s * 9.6, er_road(zk) - 0.1, zk), 0.35)
    for s in (-1, 1):
        m.beam("steel", (s * 1.6, 114.0, 131.2), (s * 18.2, 9.8, 186.0), 0.9)
    # Lamps along both edges every 40 m, none on the bascule's leaf.
    lamps = [k / 2.0 for k in range(1, 2 * ER_STRAIGHT)] + [er_s(-160.0 + 40.0 * k) for k in range(10)] + [er_s(z) for z in (275.0, 310.0, 342.0)]
    for c in map(er_at, lamps):
        for u in (-(ER_HALF - 0.4), ER_HALF - 0.4):
            x, y, z = er_corner(c, u, c[1])
            m.box("steel", x - 0.1, x + 0.1, y, y + 8.0, z - 0.1, z + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, y + 8.0, y + 8.4, z - 0.3, z + 0.3)
            lamp_light(ERASMUS_ID, x, y + 8.2, z)


def er_leaf(m):
    """The bascule's leaf, drawn about its hinge at the cellar: the deck to pier 5, two girders and the ribs under it, and its
    counterweight, which goes down into the cellar as the leaf rises. Symmetric about its axis, so no mirror."""
    o = (0.0, er_road(ER_HINGE), ER_HINGE)
    reach = ER_TIP - 0.1 - ER_HINGE
    deep = lambda z: -3.0 + 1.4 * (z - ER_HINGE) / reach
    for k in range(5):
        a, b = er_at(er_s(ER_HINGE + reach * k / 5)), er_at(er_s(ER_HINGE + reach * (k + 1) / 5))
        er_deck(m, a, b, o, spines=False)
        for s in (-1, 1):
            u0, u1 = sorted((s * (ER_SPINE - 1.25), s * ER_SPINE))
            deckbox(m, "paint_silver", u0, u1, a[2] - o[2], a[1] - o[1] + deep(a[2]), a[1] - o[1] - 0.2,
                    b[2] - o[2], b[1] - o[1] + deep(b[2]), b[1] - o[1] - 0.2)
    for k in range(1, 10):
        c = er_at(er_s(ER_HINGE + reach * k / 10))
        m.box("paint_silver", -ER_HALF + 0.4, ER_HALF - 0.4, c[1] - o[1] - 1.5, c[1] - o[1] - 0.7, c[2] - o[2] - 0.2, c[2] - o[2] + 0.2)
    m.box("concrete_dark", -ER_SPINE + 1.4, ER_SPINE - 1.4, -2.4, -0.8, -9.0, -0.5)


def erasmus_build(m):
    erasmus_real(m)
    finish(m, ERASMUS_ID)
    sx, sz = SHIFTS[ERASMUS_ID]
    er_leaf(m.child("bascule+z", (-sx, er_road(ER_HINGE), ER_HINGE - sz)))


def er_tables():
    """[clearance], [movable] and the decks, in the finished model's axes: mirrored, then moved as finish() moved the model."""
    sx, sz = SHIFTS[ERASMUS_ID]
    at = lambda x, z: (round(-x - sx, 2) + 0.0, round(z - sz, 2) + 0.0)
    # (x, z, half across, half along, top): the ramp and the building at the city end in three boxes along the bend, piers 1 and 2,
    # the pylon's pier, its two legs to 42 m and the pylon above that, the bascule cellar, pier 5 and the south abutment.
    solids = [(-61.0, -334.0, 13.0, 12.0, 8.0), (-39.0, -311.0, 13.0, 12.0, 9.2), (-14.0, -276.0, 16.0, 22.0, 10.6),
              (-1.0, ER_PIER1, 11.9, 1.6, 9.6), (0.0, ER_PIER2, 13.7, 4.2, 11.3), (0.0, ER_PYLON_Z, 28.0, 9.5, 4.2),
              (-17.1, 104.5, 5.7, 13.1, 42.0), (17.1, 104.5, 5.7, 13.1, 42.0), (0.0, 124.5, 11.5, 11.0, ER_PYLON_H),
              (0.0, 200.4, 32.0, 17.5, 8.0), (0.0, 268.0, 26.0, 8.5, 5.0), (0.0, 341.0, 15.4, 8.0, 4.4)]
    # the deck's underside; the back span's side girders hang lower, down to 6.4 m by the pylon and 8 m at the cellar
    under = [(c[0], c[2], c[1] - ER_UNDER) for c in [er_at(k / 2.0) for k in range(2 * ER_STRAIGHT)]
             + [er_at(float(k)) for k in range(ER_STRAIGHT, len(ER_LINE))]]
    under = sorted([p for p in under if p[1] != 175.0] + [(0.0, 107.0, 5.4), (0.0, 113.0, 6.4)], key=lambda p: p[1])
    middle = (ER_HINGE + ER_TIP) / 2
    out = [
        "[clearance]",
        f"solids = {rows([(*at(x, z), hx, hz, top) for x, z, hx, hz, top in solids])}",
        f"deck = {rows([(*at(x, z), round(y, 2)) for x, z, y in under])}",
        f"deck_half_width_m = {num(ER_HALF)}",
        "deck_x = 0.0",
        "deck_depth_m = 17.0",
        "",
        # Its leaf opens for ships that do not pass under the main span, 57 m from its hinge to pier 5 on the axis. The headroom shut
        # is under the leaf's middle, above mean high water (NAP + 1.2 m); the angle and the times are estimates.
        "[movable]",
        'kind = "bascule"',
        f"span_m = {num(ER_TIP - ER_HINGE)}",
        f"width_m = {num(2 * ER_HALF)}",
        f"closed_clearance_m = {num(round(er_road(middle) - 2.3 - 1.2, 1))}",
        "open_clearance_m = 0.0",
        "motion = 80.0",
        "warning_s = 120",
        "raise_s = 90",
        "lower_s = 90",
        f"centre = {rows([(at(0.0, 0.0)[0], round(er_road(middle), 2), at(0.0, middle)[1])])[1:-1]}",
        "",
        "[animation]",
        'parts = ["bascule+z:bridge"]',
        "",
        "[deck-road]",
        'network = "road"',
        'preset = "core.tram-avenue"',
        "lanes = [2, 2]",
        "lane_width_m = 3.3",
        'lane_speed_kmh = ["light-rail 60"]',
        f"line = {rows([(at(x, z)[0], y, at(x, z)[1]) for x, y, z in ER_LINE])}",
        "",
    ]
    for name, u in (("path-west", 13.6), ("path-east", -13.6)):          # the real west side is at +x, the model's at -x
        pts = [er_corner(c, u, c[1] + 0.1) for c in map(er_at, map(float, range(len(ER_LINE))))]
        out += [f"[deck-{name}]", 'network = "path"', 'preset = "core.footpath"',
                f"line = {rows([(at(x, z)[0], round(y, 2), at(x, z)[1]) for x, y, z in pts])}", ""]
    return "\n".join(out)


ER_PLACE = origin_at(erasmus_build, ERASMUS_ID, ER_LAT, ER_LON, ER_HEADING)


@landmark(
    ERASMUS_ID, "Erasmus Bridge",
    "Rotterdam's cable-stayed bridge over the Nieuwe Maas, 1996, 802 m long with its ramps and 33.8 m wide: near the south bank a single "
    "pale blue steel pylon 139 m tall leans back from the river on two legs, kinks upright half way and holds the 284 m main span to the "
    "city quay with 16 pairs of cables; two box-girder spines carry four traffic lanes and two tram tracks, with cycle tracks and "
    "footways on cantilevers either side. Behind the pylon the back stays are held at the cellar of an 89 m bascule bridge, whose leaf "
    "opens for tall ships. \"The Swan\".",
    "Erasmusbrug",
    dict(latitude=ER_PLACE[0], longitude=ER_PLACE[1], heading_deg=ER_HEADING, osm="way/315069701"),
    structure=dict(road_speed_kmh=50, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def erasmus(m):
    erasmus_build(m)


EXTRA[ERASMUS_ID] = er_tables()

# =============================================================================
# Euromast, Rotterdam
# =============================================================================

EUROMAST_ID = "euromast"
EUROMAST_H = 185.0
EUROMAST_1960_ID = "euromast-1960"
EUROMAST_1960_H = 107.0                    # with the flagpole (nl.wikipedia)
EUROMAST_LAT, EUROMAST_LON = 51.9054049, 4.4666141


@landmark(
    EUROMAST_ID, "Euromast",
    "Rotterdam's observation tower on the Nieuwe Maas, 1960 by Hugh Maaskant, 185 m with its Space Tower: a concrete shaft 9 m inside "
    "with 30 cm walls, a viewing platform and restaurant 96 m up, the roof at 104 m, and above it the steel Space Tower added in "
    "1970, with a revolving glass cabin, the Euroscoop, rising to the top. Open to visitors.",
    "Euromast",
    dict(latitude=EUROMAST_LAT, longitude=EUROMAST_LON, heading_deg=0.0, osm="way/238220164"),
    storeys=3, jobs=40, basement_levels=1, depth_m=8.0)
def euromast(m):
    euromast_tower(m, EUROMAST_ID)


@landmark(
    EUROMAST_1960_ID, "Euromast (1960)",
    "Rotterdam's observation tower on the Nieuwe Maas as Hugh Maaskant built it for the Floriade of 1960: a concrete shaft 9 m inside, "
    "a viewing platform and restaurant 96 m up, the roof at 104 m and a flagpole to 107 m. The Space Tower that carries it to 185 m "
    "came in 1970. Open to visitors.",
    "Euromast",
    dict(latitude=EUROMAST_LAT, longitude=EUROMAST_LON, heading_deg=0.0, osm="way/238220164"),
    storeys=3, jobs=30, basement_levels=1, depth_m=8.0)
def euromast_1960(m):
    euromast_tower(m, EUROMAST_1960_ID, space_tower=False)


def euromast_tower(m, light_id, space_tower=True):
    m.frustum("concrete_dark", 0, 0, 13.2, 13.2, 0.0, 6.0, seg=16)                     # the base building: the OSM ring, 26.4 m across
    m.frustum("glass", 0, 0, 13.25, 13.25, 1.0, 4.5, seg=16)
    m.frustum("concrete", 0, 0, 5.2, 4.8, 6.0, 90.0, seg=16)                            # the shaft
    # the platform: a drum under the "crow's nest", the restaurant and the saucer roof
    m.frustum("concrete", 0, 0, 4.8, 11.0, 90.0, 96.0, seg=16)
    m.frustum("glass", 0, 0, 11.0, 11.0, 96.0, 101.0, seg=16)
    m.frustum("concrete_light", 0, 0, 12.0, 12.0, 101.0, 104.0, seg=16)
    if space_tower:
        # the Space Tower: a steel mast with its revolving cabin, then the antenna
        m.frustum("steel", 0, 0, 3.4, 2.6, 104.0, 150.0, seg=10)
        m.frustum("paint_white", 0, 0, 2.6, 2.2, 150.0, 175.0, seg=10)
        m.frustum("glass", 0, 0, 5.2, 5.2, 158.0, 166.0, seg=12)
        m.frustum("concrete_dark", 0, 0, 5.4, 5.4, 166.0, 167.0, seg=12)
        m.frustum("red_paint", 0, 0, 2.2, 1.2, 175.0, 181.0, seg=8)
        m.tube("steel", (0, 181.0, 0), (0, EUROMAST_H, 0), 0.7, 0.05, seg=6)
    else:
        # the open roof of 1960: a rail round it, the lift house and the flagpole
        for k in range(16):
            a, b = 2 * math.pi * (k + 0.5) / 16, 2 * math.pi * (k + 1.5) / 16
            for y in (104.5, 105.1):
                m.beam("steel", (11.6 * math.cos(a), y, 11.6 * math.sin(a)), (11.6 * math.cos(b), y, 11.6 * math.sin(b)), 0.12)
            m.beam("steel", (11.6 * math.cos(a), 104.0, 11.6 * math.sin(a)), (11.6 * math.cos(a), 105.1, 11.6 * math.sin(a)), 0.14)
        m.frustum("concrete", 0, 0, 3.4, 3.4, 104.0, 105.2, seg=10)
        m.tube("trim_white", (0, 105.2, 0), (0, EUROMAST_1960_H, 0), 0.35, 0.2, seg=6)
    for k in range(8):                                                                  # brackets under the platform
        t = 2 * math.pi * (k + 0.5) / 8
        m.beam("concrete_dark", (4.8 * math.cos(t), 80.0, 4.8 * math.sin(t)), (10.4 * math.cos(t), 93.0, 10.4 * math.sin(t)), 1.2)
    if not space_tower:
        beacon(light_id, m, 2.4, 105.2, 0.0)
        return
    for k in range(4):                                                                  # the Space Tower's stays to the platform's roof
        t = 2 * math.pi * k / 4 + 0.4
        m.beam("steel", (2.6 * math.cos(t), 150.0, 2.6 * math.sin(t)), (10.0 * math.cos(t), 104.0, 10.0 * math.sin(t)), 0.5)
    for y in (140.0, 175.0):
        beacon(light_id, m, 2.4, y, 0.0)
    beacon(light_id, m, 0.0, EUROMAST_H - 1.0, 0.0)


def euromast_attraction(capacity, ticket):
    # The platform at 96 m and, today, the Euroscoop; opening hours and ticket are estimates.
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        f"capacity = {capacity}",
        "open = 10",
        "close = 22",
        'days = "daily"',
        f"ticket = {ticket}",
        "stay = 75",
        "outdoor = false",
        "",
    ])


EXTRA[EUROMAST_ID] = euromast_attraction(1500, 13)
EXTRA[EUROMAST_1960_ID] = euromast_attraction(1000, 8)
PACK["stages"] = {EUROMAST_ID: {
    "upgrade": 9,                                    # an estimate, as the whole's price is
    "earlier": [{"id": EUROMAST_1960_ID, "pieces": [EUROMAST_1960_ID], "since": "1960-03", "price": 20,
                 "description": "Rotterdam's observation tower before its Space Tower: the platform 96 m up, and a flagpole to 107 m."}],
}}


# =============================================================================
# Gerbrandytoren, IJsselstein (1961): a concrete tower and a guyed steel mast
# =============================================================================

GERB_ID = "gerbrandytoren"
GERB_H = 366.8                               # since 2007 (en.wikipedia; OSM height 367)
GERB_LAT, GERB_LON = 52.0100465, 5.053551    # way 54688034: the middle of its outline, a ring 10.7 m across
GERB_HEADING = 338.1                         # towards the north anchor block: +Z, the other two 120 degrees either side
GERB_ANCHORS = [(52.0118998, 5.0523512), (52.0097639, 5.0567481), (52.0084698, 5.051559)]   # ways 178709104, 178704223, 178703435
GERB_GUYS = (155.0, 226.0, 297.0, 350.0)     # the guys' levels on the mast (nl.wikipedia), on three sides: 12 guys
GERB_SHAFT_R = 5.36                          # the OSM ring (way 54688034, from the BAG): 38 nodes 5.33 to 5.39 m out
GERB_ROOF = 100.0                            # about 100 m of concrete, the top floor at 96 m


def gerb_real_xz(lat, lon):
    """A place's x (to the right) and z (forward along the heading) from the tower's middle, in metres, real axes."""
    return real_xz((GERB_LAT, GERB_LON), GERB_HEADING, lat, lon)


def gerbrandy_real(m):
    # The concrete tower: 25 floors, the shaft 10.7 m across (its OSM footprint, round, to the ground), a ring of equipment floors 17.6 m across under the top (their levels
    # are estimates: the source gives the widest landing only), the roof at 100 m.
    m.frustum("concrete", 0, 0, GERB_SHAFT_R, GERB_SHAFT_R, 0.0, GERB_ROOF, seg=20)
    for y in (66.0, 72.0, 78.0, 84.0, 90.0):
        m.frustum("concrete_light", 0, 0, 8.8, 8.8, y, y + 0.8, seg=20)
        m.frustum("glass", 0, 0, 8.6, 8.6, y + 0.8, y + 5.2, seg=20)
    m.frustum("concrete_light", 0, 0, 8.8, 8.8, 95.2, 96.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 6.0, 6.0, 96.0, GERB_ROOF, seg=20)
    m.box("door", -1.2, 1.2, 0.0, 2.6, -GERB_SHAFT_R - 0.05, -GERB_SHAFT_R + 0.2)        # the door (its side: stylised)
    # The steel tube mast, 2 m across, from the roof to 338 m, then a square spine (about 10 m) and the glass-fibre cylinder of
    # 1987, 1.6 m across and 18.7 m long, to the top. Red and white bands on the upper mast (their number is stylised).
    m.frustum("steel", 0, 0, 1.0, 1.0, GERB_ROOF, 230.0, seg=10)
    band(m, 230.0, 338.0, 1.0, 1.0, 6)
    m.cbox("steel", 0.0, 0.0, 1.2, 1.2, 338.0, GERB_H - 18.7)
    m.frustum("paint_white", 0, 0, 0.8, 0.8, GERB_H - 18.7, GERB_H, seg=10)
    # The 12 guys: three sides, four levels each, to three anchor blocks of about 1 000 t (the OSM outlines, about 6 by 5.6 m).
    for lat, lon in GERB_ANCHORS:
        ax, az = gerb_real_xz(lat, lon)
        m.cbox("concrete_dark", ax, az, 6.0, 5.6, 0.0, 3.0)
        d = math.hypot(ax, az)
        ux, uz = ax / d, az / d
        for y in GERB_GUYS:
            m.beam("steel", (ux * 1.0, y, uz * 1.0), (ax - ux * 2.0, 2.6, az - uz * 2.0), 0.25)
    for y in GERB_GUYS[:3]:
        beacon(GERB_ID, m, 1.2, y - 2.0, 0.0)
    beacon(GERB_ID, m, 7.0, GERB_ROOF - 1.0, 0.0)
    beacon(GERB_ID, m, 0.0, GERB_H - 1.0, 0.0)


def gerbrandy_build(m):
    gerbrandy_real(m)
    finish(m, GERB_ID)


GERB_LAT2, GERB_LON2 = origin_at(gerbrandy_build, GERB_ID, GERB_LAT, GERB_LON, GERB_HEADING)


@landmark(
    GERB_ID, "Gerbrandytoren",
    "The Netherlands' main broadcasting tower at IJsselstein, near Lopik, 1961: a concrete tower about 100 m high, its 25 floors "
    "full of transmitters, carrying a guyed steel tube mast 2 m across, held by 12 guys on four levels to three anchor blocks, "
    "366.8 m to the top. It broadcasts national FM and DAB+ radio and digital television; it is not open to visitors.",
    "Gerbrandytoren",
    dict(latitude=GERB_LAT2, longitude=GERB_LON2, heading_deg=GERB_HEADING, osm="way/54688034"),
    broadcast=dict(antenna_height_m=340.0, tv_range_km=80.0, tv_channels=4,
                   radio_range_km=90.0, radio_stations=11),
    storeys=25, jobs=20, basement_levels=0, depth_m=8.0)
def gerbrandytoren(m):
    gerbrandy_build(m)


EXTRA[GERB_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Kaknästornet, Stockholm (1967)
# =============================================================================

KAKNAS_ID = "kaknastornet"
KAKNAS_ROOF = 155.0                          # 155 m, 170 m with the antenna tower (sv.wikipedia)
KAKNAS_H = 170.0
KAKNAS_LAT, KAKNAS_LON = 59.3350356, 18.1267479   # way 593144774: the middle of its outline
KAKNAS_HEADING = 1.8                         # the outline's square sides bear 1.8 and 91.8 degrees, its turned square 46.8
KAK_SQ = 7.6                                 # the square's half side (the OSM parts: 15.2 m)
KAK_DIA = 10.6                               # the turned square's half diagonal (the OSM outline: 21.1 m across)
# The low building round the tower's foot (OSM relation 14254790: its outer ways 23276757, 1069882272 and 1069882274, joined), with
# the entrance, shop and the monitoring centre of 1991 (sv.wikipedia); no source gives its height: 6.5 m, two storeys, estimated.
KAK_BASE = [
    (59.3348798, 18.1263996), (59.3352734, 18.1264475), (59.335274, 18.1263369), (59.3353323, 18.126429), (59.3353841, 18.1266322),
    (59.3353874, 18.1268989), (59.3353566, 18.1271244), (59.3353064, 18.1272355), (59.3352562, 18.1273057), (59.3352608, 18.1271631),
    (59.3350927, 18.127149), (59.335087, 18.1274826), (59.3349906, 18.1274736), (59.3349988, 18.12714), (59.3348599, 18.127124),
    (59.3348643, 18.1269629), (59.3348694, 18.1267769), (59.3348702, 18.1267494), (59.3348709, 18.1267214), (59.3348759, 18.1265404),
]
KAK_BASE_H = 6.5
# The glass-roofed entrance south of it (OSM way 1303205070: one storey, concrete, a gabled glass roof), the passage through it
# (ways 1303205069 and 1303205071); 3.5 m to the eaves and a 1.5 m roof, estimated.
KAK_ENTRANCE = [(59.3348709, 18.1267214), (59.3347339, 18.1267069), (59.3347324, 18.1267624), (59.3348694, 18.1267769)]
# The satellite dishes on its east wing's roof (OSM nodes 9819435092 to 9819435104, man_made=satellite_dish); their size is estimated
# (1.8 m). The seven on the ground west of the building (nodes 9819435084 to 9819435091) are not drawn.
KAK_DISHES = [
    (59.3350443, 18.127164), (59.3350428, 18.1272043), (59.3350428, 18.1272627),
    (59.3350395, 18.1273351), (59.3350333, 18.1274139), (59.3350053, 18.1271553), (59.3350056, 18.1271944), (59.3350047, 18.1272463),
    (59.3350026, 18.1273024), (59.3350005, 18.1273543), (59.334999, 18.127411), (59.3350787, 18.1270946), (59.3350826, 18.1270237),
]


def kak_star(m, mat, sq, dia, y0, y1):
    """The plan of the shaft: a square and the same square turned 45 degrees, together an eight-pointed star."""
    m.box(mat, -sq, sq, y0, y1, -sq, sq)
    poly_prism(m, mat, [(0.0, -dia), (dia, 0.0), (0.0, dia), (-dia, 0.0)], y0, y1)


def kaknas_real(m):
    # The shaft, square and star in plan (the OSM outline), to the head.
    kak_star(m, "concrete", KAK_SQ, KAK_DIA, 0.0, 136.0)
    m.box("concrete_dark", -KAK_SQ - 0.4, KAK_SQ + 0.4, 0.0, 4.5, -KAK_SQ - 0.4, KAK_SQ + 0.4)   # the entrance (stylised)
    # The equipment floors' slabs (OSM building parts at 98.5, 103.5, 108.5 and 113.5 m), a little proud of the shaft.
    for y in (98.5, 103.5, 108.5, 113.5):
        m.box("concrete_dark", -KAK_SQ - 0.3, KAK_SQ + 0.3, y, y + 1.5, -KAK_SQ - 0.3, KAK_SQ + 0.3)
    # The head, 136 to 148 m (OSM): glass bands of the restaurant, cafe and viewing floors between concrete ones.
    for y0, y1, mat in ((136.0, 138.0, "concrete_light"), (138.0, 142.0, "glass"), (142.0, 144.0, "concrete_light"),
                        (144.0, 146.0, "glass"), (146.0, 148.0, "concrete_light")):
        kak_star(m, mat, KAK_SQ + 0.15, KAK_DIA + 0.2, y0, y1)
    # The top (OSM: the turned square 10.7 m a side, to 155 m), the antenna tower to 170 m (16 m, sv.wikipedia).
    poly_prism(m, "concrete", [(0.0, -7.55), (7.55, 0.0), (0.0, 7.55), (-7.55, 0.0)], 148.0, KAKNAS_ROOF)
    m.cbox("steel", 0.0, 0.0, 2.6, 2.6, KAKNAS_ROOF, 162.0)
    band(m, 162.0, KAKNAS_H - 1.0, 0.9, 0.5, 2)
    m.frustum("steel", 0, 0, 0.5, 0.0, KAKNAS_H - 1.0, KAKNAS_H, seg=6)
    dishes(m, 125.0, KAK_SQ, 4, 2.6)
    for x, z in ((KAK_DIA, 0.0), (-KAK_DIA, 0.0)):
        beacon(KAKNAS_ID, m, x * 0.9, 148.0, z)
    beacon(KAKNAS_ID, m, 0.0, KAKNAS_H - 1.5, 0.0)
    # The low building round the foot, its entrance and the dishes on its roof (OSM; heights estimated).
    origin = (KAKNAS_LAT, KAKNAS_LON)
    outline_prism(m, "concrete", outline_xz(origin, KAKNAS_HEADING, KAK_BASE), 0.0, KAK_BASE_H, roof="concrete_dark")
    ent = outline_xz(origin, KAKNAS_HEADING, KAK_ENTRANCE)
    outline_prism(m, "concrete_light", ent, 0.0, 3.5)
    xs, zs = [p[0] for p in ent], [p[1] for p in ent]
    m.gable_roof("glass", min(xs), max(xs), min(zs), max(zs), 3.5, 1.5, along="z")
    for la, lo in KAK_DISHES:
        x, z = real_xz(origin, KAKNAS_HEADING, la, lo)
        m.frustum("paint_grey", x, z, 0.25, 0.25, KAK_BASE_H, KAK_BASE_H + 0.8, seg=6)
        m.frustum("paint_white", x, z, 0.9, 0.2, KAK_BASE_H + 0.8, KAK_BASE_H + 1.4, seg=8)


def kaknas_build(m):
    kaknas_real(m)
    finish(m, KAKNAS_ID)


KAKNAS_LAT2, KAKNAS_LON2 = origin_at(kaknas_build, KAKNAS_ID, KAKNAS_LAT, KAKNAS_LON, KAKNAS_HEADING)


@landmark(
    KAKNAS_ID, "Kaknästornet",
    "Stockholm's television tower on Ladugardsgardet, 1967: a square concrete shaft with a star-shaped plan, 34 floors and 155 m, "
    "170 m with its antenna tower. It is the central node of Teracom's network, relaying radio and television across Sweden. Its "
    "restaurant at 134 m and its viewing decks have been closed to the public since 2018.",
    "Kaknästornet",
    dict(latitude=KAKNAS_LAT2, longitude=KAKNAS_LON2, heading_deg=KAKNAS_HEADING, osm="way/593144774"),
    broadcast=dict(antenna_height_m=165.0, tv_range_km=60.0, tv_channels=5,
                   radio_range_km=70.0, radio_stations=8),
    storeys=34, jobs=60, basement_levels=1, depth_m=8.0)
def kaknastornet(m):
    kaknas_build(m)


EXTRA[KAKNAS_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Näsinneula, Tampere (1971)
# =============================================================================

NASI_ID = "nasinneula"
NASI_H = 168.0                               # the antenna's top (fi.wikipedia; OSM part way 680725376)
NASI_TOP = 134.5                             # the tower's body (fi.wikipedia, OSM)
NASI_LAT, NASI_LON = 61.5049597, 23.7432888  # way 680725378: the middle of its outline, a ring 24.5 m across


# The park's building the shaft rises from (OSM way 88360588: glass, two storeys, 10 m, flat roof), round the tower at its east end.
NASI_BASE = [
    (61.5048304, 23.7422826), (61.5050109, 23.7423114), (61.5050039, 23.7425059), (61.5049185, 23.7424923), (61.5048963, 23.7424888),
    (61.5048958, 23.7425039), (61.5049185, 23.7425074), (61.5049035, 23.7429383), (61.5050657, 23.7429676), (61.5050622, 23.7430676),
    (61.5050584, 23.7431501), (61.5050658, 23.743172), (61.5050783, 23.7432618), (61.5050741, 23.74335), (61.5050557, 23.7434363),
    (61.5050277, 23.7434953), (61.5049881, 23.7435328), (61.5049441, 23.7435401), (61.5049154, 23.7435243), (61.5048883, 23.7434931),
    (61.5048612, 23.743429), (61.5047075, 23.7433924), (61.5047158, 23.7431633), (61.5047211, 23.7430173), (61.5047271, 23.7428527),
    (61.5047364, 23.7425965), (61.5047406, 23.7424804), (61.5048227, 23.7424935),
]
NASI_BASE_H = 10.0
# The planetarium's dome on its roof (OSM way 171495227: 13.5 m across, a dome roof 4 m high, to 14 m).
NASI_DOME = (61.5048065, 23.7428027)


def nasi_r(y):
    """The shaft's radius at height y: 10.525 m across where slip-forming began, 2 cm narrower each metre up (fi.wikipedia)."""
    return (10.525 - 0.02 * y) / 2


def nasi_real(m):
    # The foot: the park's glass building the shaft rises from (OSM way 88360588, 10 m) and the planetarium's dome on it.
    origin = (NASI_LAT, NASI_LON)
    base = outline_xz(origin, 0.0, NASI_BASE)
    outline_prism(m, "glass", base, 0.0, NASI_BASE_H - 0.6)
    outline_prism(m, "concrete_light", base, NASI_BASE_H - 0.6, NASI_BASE_H)
    dx, dz = real_xz(origin, 0.0, *NASI_DOME)
    m.frustum("concrete_light", dx, dz, 6.75, 6.75, NASI_BASE_H, NASI_BASE_H + 0.4, seg=16)
    m.ellipsoid("paint_white", dx, NASI_BASE_H + 0.4, dz, 6.75, 3.6, 6.75, seg=16, rings=6)
    m.frustum("concrete_light", 0, 0, nasi_r(0.0), nasi_r(118.5), 10.0, 118.5, seg=16)
    # The terrace at 110 m (OSM: a balcony 13.7 m across, 111 to 113 m).
    m.frustum("concrete_light", 0, 0, 6.85, 6.85, 110.0, 110.6, seg=16)
    m.frustum("steel", 0, 0, 6.8, 6.8, 110.6, 111.8, seg=16)
    # The head (OSM building parts): a collar, the deck and cafe at 120 m (22.1 m across), the revolving restaurant at 124 m
    # (24.5 m), its roof's metal edge (25.7 m) and the shaft above to 134.5 m.
    m.frustum("concrete_light", 0, 0, 5.65, 5.65, 118.5, 119.5, seg=16)
    m.frustum("concrete_light", 0, 0, 11.05, 11.05, 119.5, 120.0, seg=20)
    m.frustum("glass", 0, 0, 11.05, 11.05, 120.0, 124.0, seg=20)
    m.frustum("paint_grey", 0, 0, 12.45, 12.45, 124.0, 124.5, seg=20)
    m.frustum("glass", 0, 0, 12.3, 12.3, 124.5, 127.0, seg=20)
    m.frustum("paint_grey", 0, 0, 12.9, 12.9, 127.0, 128.0, seg=20)
    m.frustum("paint_grey", 0, 0, 12.9, nasi_r(128.0) + 0.5, 128.0, 129.5, seg=20)
    m.frustum("concrete_light", 0, 0, nasi_r(128.0), nasi_r(NASI_TOP), 128.0, NASI_TOP, seg=16)
    # The antenna (OSM: 0.4 m across to 168 m) and the weather light, 145 to 150 m.
    m.frustum("steel", 0, 0, 1.2, 0.6, NASI_TOP, 145.0, seg=8)
    m.frustum("paint_white", 0, 0, 0.8, 0.8, 145.0, 150.0, seg=10)
    m.frustum("steel", 0, 0, 0.3, 0.2, 150.0, NASI_H - 1.0, seg=6)
    m.frustum("steel", 0, 0, 0.2, 0.0, NASI_H - 1.0, NASI_H, seg=6)
    for a in (0.3, 0.3 + math.pi):
        beacon(NASI_ID, m, 12.0 * math.cos(a), 128.0, 12.0 * math.sin(a))
    beacon(NASI_ID, m, 0.0, NASI_H - 2.0, 0.0)


def nasi_build(m):
    nasi_real(m)
    finish(m, NASI_ID)


NASI_LAT2, NASI_LON2 = origin_at(nasi_build, NASI_ID, NASI_LAT, NASI_LON, 0.0)


@landmark(
    NASI_ID, "Näsinneula",
    "Tampere's observation tower in the Sarkanniemi amusement park, 1971, 168 m with its antenna, the tallest free-standing "
    "structure in Finland: a tapering concrete shaft, an open terrace at 110 m, a viewing deck and cafe at 120 m and a revolving "
    "restaurant at 124 m that turns once in 45 minutes, and a light on the antenna that gives the weather forecast. It also "
    "carries FM transmitters.",
    "Näsinneula",
    dict(latitude=NASI_LAT2, longitude=NASI_LON2, heading_deg=0.0, osm="way/680725378"),
    broadcast=dict(antenna_height_m=150.0, radio_range_km=50.0, radio_stations=7),
    storeys=4, jobs=40, basement_levels=1, depth_m=8.0)
def nasinneula(m):
    nasi_build(m)


EXTRA[NASI_ID] = "\n".join([
    # The viewing deck and the restaurant; opening hours and ticket are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 1500",
    "open = 11",
    "close = 23",
    'days = "daily"',
    "ticket = 12",
    "stay = 75",
    "outdoor = false",
    "",
])


# =============================================================================
# Turning Torso, Malmo (HSB, Santiago Calatrava, 2005)
# =============================================================================

TORSO_ID = "twisting-tower"      # was turning-torso (generic since #917, see generic_landmarks.py)
TT_FLOORS = 54
TT_TOP_FLOOR = 178.79                    # the top floor's level (Wikipedia); 190 m to the roof
TT_FH = TT_TOP_FLOOR / TT_FLOORS
TT_TWIST = 90.0                          # the top floor is twisted 90 degrees clockwise from the ground floor
TT_H = 190.0
TT_LAT, TT_LON, TT_HEADING = 55.6133123, 12.9763554, 27.0


def tt_width(i):
    """A floor plate's side: 509 square metres a floor on average (27 500 m2 over 54 floors), so 26 m at the foot
    narrowing to 17 m at the top, a stylised taper averaging about that."""
    return 26.0 - 9.0 * i / (TT_FLOORS - 1)


def tt_angle(i):
    return TT_TWIST * i / (TT_FLOORS - 1)


def torso_real(m):
    m.cbox("paving", 0, 0, 46.0, 46.0, 0.0, 0.3)
    for i in range(TT_FLOORS):
        y0 = i * TT_FH
        hw = tt_width(i) / 2
        a = tt_angle(i)
        obox(m, "concrete_light", 0.0, 0.0, hw, hw, a, y0, y0 + 0.7)
        obox(m, "glass", 0.0, 0.0, hw - 0.15, hw - 0.15, a, y0 + 0.7, y0 + TT_FH)
    # the roof: a plate and the crown of the steel frame, turned with the top floor
    hw = tt_width(TT_FLOORS - 1) / 2
    a = TT_TWIST
    obox(m, "concrete_light", 0.0, 0.0, hw, hw, a, TT_TOP_FLOOR, TT_TOP_FLOOR + 0.7)
    obox(m, "glass", 0.0, 0.0, hw - 0.15, hw - 0.15, a, TT_TOP_FLOOR + 0.7, TT_TOP_FLOOR + TT_FH)
    top = TT_TOP_FLOOR + TT_FH
    obox(m, "concrete_dark", 0.0, 0.0, hw - 1.5, hw - 1.5, a, top, top + 4.0)
    obox(m, "steel", 0.0, 0.0, hw - 3.0, hw - 3.0, a, top + 4.0, TT_H - 0.6)
    obox(m, "concrete_light", 0.0, 0.0, hw - 2.5, hw - 2.5, a, TT_H - 0.6, TT_H)
    # the white steel spine up one side, joined to a floor every 5 floors by two struts (the exoskeleton)
    pts = []
    for k in range(10):
        i = min(5 * k, TT_FLOORS - 1)
        y = i * TT_FH
        ar = math.radians(tt_angle(i))
        hwk = tt_width(i) / 2
        r = hwk + 1.6
        pts.append((r * math.cos(ar), y, -r * math.sin(ar)))
    for p, q in zip(pts, pts[1:]):
        m.beam("paint_white", p, q, 1.1)
    for k, p in enumerate(pts[:-1]):
        i = 5 * k
        ar = math.radians(tt_angle(i))
        hwk = tt_width(i) / 2
        for dv in (-hwk * 0.7, hwk * 0.7):
            e = (hwk * math.cos(ar) + dv * math.sin(ar), p[1] + 6.0, -hwk * math.sin(ar) + dv * math.cos(ar))
            m.beam("paint_white", p, e, 0.5)
    beacon(TORSO_ID, m, hw - 3.0, TT_H - 1.0, hw - 3.0)


def torso_build(m):
    torso_real(m)
    finish(m, TORSO_ID)


TT_LAT2, TT_LON2 = origin_at(lambda m: (torso_real(m), finish(m, TORSO_ID)), TORSO_ID, TT_LAT, TT_LON, TT_HEADING)


@landmark(
    TORSO_ID, "Twisting Tower",
    "A twisting residential tower, 190 m and 54 storeys: nine segments of five floors rotate round a concrete core so that "
    "the top is turned 90 degrees clockwise from the foot, with a white steel exoskeleton up one side. Offices below, "
    "apartments above.",
    None,
    None,   # generic: stands for no real place (it was drawn from the Turning Torso; its place was way/30926877)
    storeys=54, jobs=200, basement_levels=2, depth_m=12.0)
def turning_torso(m):
    torso_build(m)


# =============================================================================
# Bridges in pieces: Oresund Bridge and the Great Belt East Bridge
# =============================================================================
#
# Both bridges are long and curve. Each is cut into pieces that join end to end, each piece standing on its own tangent plane
# (a model is flat and the Earth is round: a piece of 1.9 km drops 0.07 m at its middle, one of 2.7 km 0.14 m, under any tolerance
# of a model; see landmarks_pt_vasco_da_gama.py). The alignment is the middle line of the OpenStreetMap outline of the bridge
# (the midpoints between the outline's two long sides), kept here as a polyline of a dozen points a section with a chainage s in
# metres along it. A piece is the stretch [s0, s1]: its [location] is the middle of the chord between the stretch's two ends (moved by
# the recentring shift), its heading the chord's bearing, +Z running along the chord in the order of the chainage. Where the line
# bends inside the piece (up to 23 m from the chord in a 1.9 km piece) the model is drawn straight along its centre line and then
# sheared sideways, x -> x + f(z), f being the line's lateral distance from the chord: everything about the piece (the deck, the
# decks' lines, [clearance] and [lights]) moves with it. A piece is therefore asymmetric: drawn in real-world axes (+X a right angle
# clockwise from +Z) and mirrored for the game by finish(), like the Aqueduct of Segovia. The Oresund Bridge's pieces, which meet in
# curves, also have their cross sections turned square to the line (register_piece(square=True)); the Great Belt's joins are straight.

class Alignment:
    """A line of latitude and longitude points with the distance s along it."""

    def __init__(self, pts):
        self.pts = list(pts)
        self.cum = [0.0]
        for a, b in zip(self.pts, self.pts[1:]):
            self.cum.append(self.cum[-1] + distance(a, b))

    @property
    def length(self):
        return self.cum[-1]

    def at(self, s):
        s = min(max(s, 0.0), self.length)
        for i in range(len(self.pts) - 1):
            if s <= self.cum[i + 1]:
                f = (s - self.cum[i]) / (self.cum[i + 1] - self.cum[i])
                a, b = self.pts[i], self.pts[i + 1]
                return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
        return self.pts[-1]

    def frame(self, s0, s1):
        """The chord of the stretch: its middle (lat, lon), its bearing, its length, and the line's lateral offset
        from it as a [(z, x)] table, z from the chord's middle, x to the right."""
        p0, p1 = self.at(s0), self.at(s1)
        mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2)
        heading = round(bearing(p0, p1), 2)      # as the asset keeps it: the line's offsets are from the axis it stands on
        h = math.radians(heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        length = 2 * distance(mid, p1)
        pts = [p0] + [p for p, c in zip(self.pts, self.cum) if s0 < c < s1] + [p1]
        table = []
        for p in pts:
            e, n = offset(mid, p)
            table.append((e * fw[0] + n * fw[1], e * rt[0] + n * rt[1]))
        return mid, heading, length, table

    def turn(self, s, heading, reach=40.0):
        """How far the line at s, taken over this reach to both sides, bears to the right of a heading, in radians."""
        d = bearing(self.at(s - reach), self.at(s + reach)) - heading
        return math.radians((d + 180.0) % 360.0 - 180.0)


def bend(m, f, light_id, turn=None):
    """Shears a model sideways: x -> x + f(z), its lights with it. With turn(z), its cross sections also stand square to the line."""
    def moved(x, z, digits):
        if turn is None:
            return round(x + f(z), digits), z
        a = turn(z)
        return round(x * math.cos(a) + f(z), digits), round(z - x * math.sin(a), 4)

    for pos, _, _ in m.parts.values():
        pos[:] = [(nx, y, nz) for (nx, nz), y in ((moved(x, z, 4), y) for x, y, z in pos)]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, nx + 0.0, y, nz) for k, (nx, nz), y in ((k, moved(x, z, 2), y) for k, x, y, z in pts)]


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, square=False):
    """One piece of a bridge: drawn about the chord's middle by build_real(m), bent, mirrored and recentred. square: its cross
    sections stand square to the line, not to the chord, so that two pieces that meet in a curve leave no gap between them."""
    mid, heading, length, table = align.frame(s0, s1)
    turn = (lambda z: align.turn((s0 + s1) / 2 + z, heading)) if square else None
    # drawn as long as the line is, from s0 to s1, and stood between the two ends of its chord: on a bend the chord is shorter
    chord = length / (s1 - s0)
    f = lambda z: lerp_table(table, z * chord) * GAME_SCALE

    def full(m):
        build_real(m)
        bend(m, f, pid, turn)
        stretch(m, LIGHTS.get(pid, []), chord * GAME_SCALE)
        finish(m, pid)

    lat, lon = game_origin(mid, origin_at(full, pid, mid[0], mid[1], heading))
    sx, sz = SHIFTS[pid]

    def at(x, z):
        a = turn(z) if square else 0.0
        return (-(x * math.cos(a) + f(z)) - sx + 0.0, (z - x * math.sin(a)) * chord * GAME_SCALE - sz)

    EXTRA[pid] = tables(at)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck: (z, underside);
    decks: [(name, header lines, [(y, z) ...])]."""
    out = ["[clearance]"]
    sol = []
    for x, z, hx, hz, top in solids:
        gx, gz = at(x, z)
        sol.append((gx, gz, hx, hz, top))
    out.append(f"solids = {rows(sol)}")
    dk = []
    for z, y in deck:
        gx, gz = at(0.0, z)
        dk.append((gx, gz, y))
    out.append(f"deck = {rows(dk)}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        out.append("line = " + rows([(at(0.0, z)[0], y, at(0.0, z)[1]) for y, z in pts]))
        out.append("")
    return "\n".join(out)


def trusses(m, x, xb, ta, tb, tm, road, depth, panels, t_chord=1.3):
    """One side's Warren truss over the span ta..tb: top and bottom chords and diagonals, no posts. The top chord runs at x, the
    bottom one at xb. Chainage t at model z = t - tm; the road's level road(t); the chords run depth below it."""
    top = lambda t: (x, road(t) - 0.9, t - tm)
    bot = lambda t: (xb, road(t) - depth, t - tm)
    m.beam("steel", top(ta), top(tb), t_chord)
    m.beam("steel", bot(ta), bot(tb), t_chord)
    step = (tb - ta) / panels
    for j in range(panels):
        t0, t1 = ta + j * step, ta + (j + 1) * step
        tc = (t0 + t1) / 2
        m.beam("steel", bot(t0), top(tc), 0.9)
        m.beam("steel", top(tc), bot(t1), 0.9)


# ---- Oresund Bridge (1999/2000): Lernacken (Sweden) to Peberholm (Denmark), 7 845 m ------------------------------------
# The OSM outlines: way 370256014 (the Swedish approach, 3 744 m on its middle line, bearing 109 to 98 degrees) and way 912575184
# (the Danish approach, 3 008 m, bearing 120 to 113 degrees); the cable-stayed bridge between them has no outline of its own and
# is the straight line from the Swedish approach's west end to the Danish one's east end (1 099 m against the sources' 1 092 m).

ORE_ID = "oresund-bridge"
ORE_SE = [(55.5654114, 12.8924967), (55.5657555, 12.888456), (55.5660518, 12.8842417), (55.5664014, 12.8799747),
          (55.5667879, 12.8758002), (55.5672389, 12.8715779), (55.5677307, 12.8674498), (55.5682766, 12.8632694),
          (55.5688641, 12.8591835), (55.5695121, 12.8550481), (55.5701944, 12.851004), (55.5709398, 12.8469116),
          (55.5717208, 12.842911), (55.5725607, 12.8388603), (55.5732937, 12.834991)]
ORE_DK = [(55.5769705, 12.8188921), (55.5776729, 12.8157044), (55.5783995, 12.8125385), (55.5791545, 12.8093982),
          (55.5799482, 12.8062258), (55.5807557, 12.8031328), (55.5815888, 12.8000629), (55.5824637, 12.7969637),
          (55.5833499, 12.7939417), (55.5842619, 12.790943), (55.5852175, 12.7879165), (55.5861816, 12.7849647),
          (55.5871743, 12.7820387), (55.5881918, 12.779135), (55.5890989, 12.7762659)]
ORE_LINE = Alignment(ORE_SE + ORE_DK)
ORE_T_MAIN0 = ORE_LINE.cum[len(ORE_SE) - 1]
ORE_T_MAIN1 = ORE_LINE.cum[len(ORE_SE)]
ORE_END = ORE_LINE.length
ORE_SPANS_SE = [120.0] * 3 + [140.0] * 24                     # the Swedish approach's spans from its shore, 3 720 m
ORE_SPANS_DK = [140.0] * 18 + [120.0] * 4                    # the Danish approach's, towards its shore, 3 000 m
ORE_OUTER, ORE_INNER, ORE_MAIN = 160.0, 141.0, 490.0         # the cable-stayed bridge's: the inner side spans are next to the pylons
ORE_BAY = 20.0                                               # the truss's nodes
ORE_STAYS, ORE_SLOPE = 10, 0.6                               # stays each way from a leg, parallel: 12 m up the leg for a bay of the deck
ORE_GRADE = 0.0156                                           # the approaches' grade (Wikipedia)
ORE_DECK = 67.0                                              # the road at the pylons: 57 m under the main span + the truss's depth
ORE_ROAD = [(0.0, ORE_DECK - ORE_GRADE * ORE_T_MAIN0), (ORE_T_MAIN0, ORE_DECK), (ORE_T_MAIN1, ORE_DECK),
            (ORE_END, ORE_DECK - ORE_GRADE * (ORE_END - ORE_T_MAIN1))]
ORE_DEPTH = 10.0                                             # road to the lower chord (estimate)
ORE_RAIL = 8.5                                               # road to the top of the rails (estimate)
ORE_HALF = 11.75                                             # 23.5 m wide
ORE_CHORD = 8.0                                              # the lower chords, from the middle: over the ends of the piers (photographs)
ORE_PIER = (9.0, 3.0)                                        # half of a pier's 18 m across the bridge and 6 m along it at the sea bed
ORE_SCALE = (ORE_T_MAIN1 - ORE_T_MAIN0) / 1092.0             # the main bridge's spans, from the sources' 1 092 m to the outline's gap
ORE_PYLONS = (ORE_T_MAIN0 + (ORE_OUTER + ORE_INNER) * ORE_SCALE, ORE_T_MAIN0 + (ORE_OUTER + ORE_INNER + ORE_MAIN) * ORE_SCALE)


def ore_road(t):
    return lerp_table(ORE_ROAD, t)


def ore_places(t0, t1, spans):
    """The piers of these spans, stretched to the outline from t0 to t1."""
    return [t0] + [t0 + (t1 - t0) * math.fsum(spans[:k]) / math.fsum(spans) for k in range(1, len(spans))] + [t1]


def ore_piers():
    se = ore_places(0.0, ORE_T_MAIN0, ORE_SPANS_SE)
    dk = ore_places(ORE_T_MAIN1, ORE_END, ORE_SPANS_DK)
    main = [ORE_T_MAIN0, ORE_T_MAIN0 + ORE_OUTER * ORE_SCALE, ORE_PYLONS[0], ORE_PYLONS[1], ORE_PYLONS[1] + ORE_INNER * ORE_SCALE, ORE_T_MAIN1]
    return se, main, dk


def ore_bays(ta, tb):
    """The truss's bays in a span."""
    return max(2, int(round((tb - ta) / ORE_BAY)))


def pier_side(t, t0, t1, start, end):
    """Which half of the pier at t a piece from t0 to t1 has: where two pieces meet each has the half under its own deck, 1 or -1 along z;
    0, the whole pier, anywhere else and at the bridge's own ends."""
    return 1 if abs(t - t0) < 0.5 < abs(t - start) else -1 if abs(t - t1) < 0.5 < abs(t - end) else 0


def pier_span(z, hz, side):
    """From where to where along z the pier at z, hz either way, or its half on one side."""
    return (z - hz if side <= 0 else z), (z + hz if side >= 0 else z)


def pier_solid(z, hx, hz, side, top):
    """The box of a pier, or of its half, for the solids."""
    a, b = pier_span(z, hz, side)
    return (0.0, (a + b) / 2, hx, (b - a) / 2, top)


ORE_TRACKS = (-2.25, 2.25)


def ore_deck_carriageways(m, t0, t1, tm, spacing):
    za, zb = t0 - tm, t1 - tm
    ya, yb = ore_road(t0), ore_road(t1)
    deckbox(m, "asphalt", -ORE_HALF, ORE_HALF, za, ya - 0.9, ya, zb, yb - 0.9, yb)
    deckbox(m, "concrete_light", -0.35, 0.35, za, ya, ya + 0.9, zb, yb, yb + 0.9)         # the median barrier
    for s in (-1, 1):
        deckbox(m, "concrete_light", min(s * (ORE_HALF - 0.4), s * ORE_HALF), max(s * (ORE_HALF - 0.4), s * ORE_HALF),
                za, ya, ya + 1.0, zb, yb, yb + 1.0)
    # the railway's floor inside the truss, with its two tracks' ballast, sleepers and rails (#988), the rails' top at ORE_RAIL
    deckbox(m, "concrete_dark", -ORE_CHORD, ORE_CHORD, za, ya - ORE_RAIL - 0.9, ya - ORE_RAIL - 0.3, zb, yb - ORE_RAIL - 0.9, yb - ORE_RAIL - 0.3)
    deckbox(m, "gravel", -4.8, 4.8, za, ya - ORE_RAIL - 0.3, ya - ORE_RAIL - 0.2, zb, yb - ORE_RAIL - 0.3, yb - ORE_RAIL - 0.2)
    for x in ORE_TRACKS:
        sleepers(m, lambda t, a, x=x: (x + a, ya + (yb - ya) * (t - t0) / (t1 - t0) - ORE_RAIL - 0.18, t - tm), t0, t1, spacing)
        for r in (-0.7525, 0.7525):
            deckbox(m, "steel", x + r - 0.04, x + r + 0.04, za, ya - ORE_RAIL - 0.18, ya - ORE_RAIL, zb, yb - ORE_RAIL - 0.18, yb - ORE_RAIL)


def ore_pier(m, t, tm, side=0):
    """A pier: one hollow shaft 18 m across the bridge with pointed ends, hardly narrower at its top, and a bearing under each truss;
    side 1 or -1 is the half of it on that side, where two pieces meet."""
    z, y1 = t - tm, max(1.0, ore_road(t) - ORE_DEPTH - 0.6)

    def ring(hx, hz, y):
        back, front = [(1.5 - hx, y, z - hz), (hx - 1.5, y, z - hz)], [(hx - 1.5, y, z + hz), (1.5 - hx, y, z + hz)]
        return [(-hx, y, z)] + (back if side <= 0 else []) + [(hx, y, z)] + (front if side >= 0 else [])

    low, high = ring(*ORE_PIER, -6.0), ring(8.7, 2.6, y1 - 2.0)
    n = len(low)
    m.solid("concrete", low + high, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])
    for x in (-8.4, 5.8):
        m.box("concrete", x, x + 2.6, y1 - 2.0, y1, *pier_span(z, 2.2, side))


def ore_approach(m, piers, k0, k1):
    """Approach spans between piers k0 and k1 of the list (chainage values)."""
    t0, t1 = piers[k0], piers[k1]
    tm = (t0 + t1) / 2
    for k in range(k0, k1):
        ta, tb = piers[k], piers[k + 1]
        for s in (-1, 1):
            trusses(m, s * (ORE_HALF - 0.4), s * ORE_CHORD, ta, tb, tm, ore_road, ORE_DEPTH, ore_bays(ta, tb))
        ore_deck_carriageways(m, ta, tb, tm, spacing_for(ORE_END))                      # one spacing in all four approach pieces
    for k in range(k0, k1 + 1):
        ore_pier(m, piers[k], tm, pier_side(piers[k], t0, t1, 0.0, ORE_END))


def ore_main(m):
    se, main, dk = ore_piers()
    t0, t1 = ORE_T_MAIN0, ORE_T_MAIN1
    tm = (t0 + t1) / 2
    for ta, tb in zip(main, main[1:]):
        for s in (-1, 1):
            trusses(m, s * (ORE_HALF - 0.4), s * ORE_CHORD, ta, tb, tm, ore_road, ORE_DEPTH, ore_bays(ta, tb))
        ore_deck_carriageways(m, ta, tb, tm, spacing_for(t1 - t0))
    for t in main:
        if t not in ORE_PYLONS:
            ore_pier(m, t, tm, pier_side(t, t0, t1, 0.0, ORE_END))
    top_y = 204.0
    for tp in ORE_PYLONS:
        z = tp - tm
        for s in (-1, 1):
            m.taper("concrete", 5.2, 3.2, -6.0, top_y, z - 3.4, z + 3.4, z - 2.0, z + 2.0, cx=s * 12.6)
        # the one beam between the legs, under the deck
        m.box("concrete", -12.6, 12.6, ORE_DECK - ORE_DEPTH - 9.0, ORE_DECK - ORE_DEPTH - 0.7, z - 2.8, z + 2.8)
        beacon(ORE_ID, m, 12.6, top_y - 1.0, z)
        beacon(ORE_ID, m, -12.6, top_y - 1.0, z)
        # the stays: a harp each way off each leg, each to a node of the truss's top chord
        for d in (-1, 1):
            beyond = main[main.index(tp) + d]                         # the pier or pylon at the other end of the span on this side
            bay = abs(beyond - tp) / ore_bays(min(tp, beyond), max(tp, beyond))
            for k in range(ORE_STAYS):
                t = tp + d * bay * (k + 1.5)
                for s in (-1, 1):
                    m.beam("steel", (s * 11.9, ORE_DECK + ORE_SLOPE * abs(t - tp), z), (s * ORE_HALF, ore_road(t) + 0.1, t - tm), 0.28)


def ore_tables(t0, t1, piers, pylons, at):
    tm = (t0 + t1) / 2
    solids = [pier_solid(t - tm, *ORE_PIER, pier_side(t, t0, t1, 0.0, ORE_END), max(1.0, ore_road(t) - ORE_DEPTH))
              for t in piers if t0 - 1.0 <= t <= t1 + 1.0 and t not in pylons]
    for tp in pylons:
        for s in (-1, 1):
            solids.append((s * 12.6, tp - tm, 2.7, 3.4, 204.0))
    ts = sorted({t0, t1} | {t for t in piers if t0 <= t <= t1})
    deck = [(t - tm, ore_road(t) - ORE_DEPTH) for t in ts]
    decks = [("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [2, 2]", "lane_width_m = 3.5"],
              [(ore_road(t), t - tm) for t in ts]),
             ("rail", ['network = "rail"', 'rail = "heavy"', "tracks = 2", 'electrification = "overhead"', 'power = "25kV 50Hz"',
                       "gauge_mm = 1435", "speed_kmh = 200"],
              [(ore_road(t) - ORE_RAIL, t - tm) for t in ts])]
    return bridge_tables(at, solids, deck, ORE_HALF, ORE_DEPTH + 1.5, decks)


def ore_register():
    se, main, dk = ore_piers()
    pieces = [
        ("oresund-bridge-sweden-1", "Oresund Bridge, Swedish approach 1", lambda m: ore_approach(m, se, 0, 13), se[0], se[13], se, ()),
        ("oresund-bridge-sweden-2", "Oresund Bridge, Swedish approach 2", lambda m: ore_approach(m, se, 13, len(ORE_SPANS_SE)), se[13], se[-1], se, ()),
        (ORE_ID, "Oresund Bridge, cable-stayed bridge", ore_main, ORE_T_MAIN0, ORE_T_MAIN1, main, ORE_PYLONS),
        ("oresund-bridge-denmark-1", "Oresund Bridge, Danish approach 1", lambda m: ore_approach(m, dk, 0, 11), dk[0], dk[11], dk, ()),
        ("oresund-bridge-denmark-2", "Oresund Bridge, Danish approach 2", lambda m: ore_approach(m, dk, 11, len(ORE_SPANS_DK)), dk[11], dk[-1], dk, ()),
    ]
    for pid, name, build, t0, t1, piers, pylons in pieces:
        what = ("the cable-stayed bridge, 1 092 m with its two 204 m pylons, a main span of 490 m between side spans of 141 and 160 m, and 57 m of clearance under it" if pylons
                else f"an approach of {t1 - t0:.0f} m on pillars 140 m apart" + (", 120 m near the shore" if t0 == 0.0 or t1 == ORE_END else ""))
        register_piece(
            pid, name,
            f"A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage {t0:.0f} to {t1:.0f} m from the Swedish abutment): {what}. "
            "A steel truss carries the E20 motorway (two lanes each way) on top and the Oresund railway (double track) inside, 23.5 m wide; "
            "the road climbs at 1.56 per cent to the cable-stayed bridge. Joins its neighbours end to end.",
            "Oresundsbron", "way/370256014" if t1 <= ORE_T_MAIN0 + 1.0 else ("way/912575184" if t0 >= ORE_T_MAIN1 - 1.0 else "way/370256014"),
            ORE_LINE, t0, t1, build, lambda at, t0=t0, t1=t1, piers=piers, pylons=pylons: ore_tables(t0, t1, piers, pylons, at),
            dict(road_speed_kmh=110, rail_speed_kmh=200, datum="sea"), square=True)


ore_register()

# ---- Great Belt East Bridge (1998): Halsskov (Zealand) to Sprogoe, 6 790 m ---------------------------------------------

GB_ID = "great-belt-east-bridge"
# The OSM outlines: way 378889740 (the Zealand approach, 2 517 m, bearing 78 degrees, bending at its east end), way 378892120 (the suspension
# bridge, "Østbroen", 2 691.5 m, a straight rectangle 37 m wide at 77 degrees) and way 379382570 (the Sprogoe approach, 1 555 m, 77 degrees):
# the middle lines of the three, joined end to end (their ends, 12 m apart, meet at their averages), are the alignment.
GB_Z = [(55.3493836, 11.0953018), (55.349071, 11.0920106), (55.348699, 11.0887417), (55.3483048, 11.0855319),
        (55.3478878, 11.0822798), (55.3474709, 11.0790276), (55.3470539, 11.0757755), (55.346637, 11.0725234),
        (55.34622, 11.0692712), (55.3458093, 11.0660676), (55.3453923, 11.0628155), (55.3449754, 11.0595633)]
GB_J1 = ((55.3446796 + 55.3445708) / 2, (11.0564185 + 11.0564081) / 2)        # Zealand approach meets the suspension bridge
GB_J2 = ((55.3391511 + 55.3392496) / 2, (11.0149789 + 11.0149093) / 2)        # the suspension bridge meets the Sprogoe approach
GB_PTS = GB_Z + [GB_J1, GB_J2, (55.3360749, 10.9909908)]
GB_LINE = Alignment(GB_PTS)
GB_C1, GB_C2, GB_END = GB_LINE.cum[len(GB_Z)], GB_LINE.cum[len(GB_Z) + 1], GB_LINE.length
GB_N_Z, GB_N_W = 13, 8         # approach spans: 12 pillars in Zealand's approach, 7 in Sprogoe's (Wikipedia): 13 and 8 spans
GB_SPAN_Z, GB_SPAN_W = GB_C1 / GB_N_Z, (GB_END - GB_C2) / GB_N_W
GB_SIDE = 535.0                                # side spans (memory)
GB_SUSP = GB_C2 - GB_C1                        # anchorage to anchorage: 2 692 m on the outline (535 + 1 624 + 535 = 2 694 in the sources)
GB_MAIN = GB_SUSP - 2 * GB_SIDE
GB_T_S0, GB_T_S1 = GB_C1, GB_C2
GB_PYLONS = (GB_T_S0 + GB_SIDE, GB_T_S0 + GB_SIDE + GB_MAIN)
GB_PYLON_TOP = 254.0
GB_DECK_MAIN = 72.0                           # 65 m of clearance + the girder's depth (estimate)
GB_ROAD = [(0.0, 22.0), (GB_T_S0, 52.0), (GB_PYLONS[0], GB_DECK_MAIN), (GB_PYLONS[1], GB_DECK_MAIN), (GB_T_S1, 52.0), (GB_END, 22.0)]
GB_HALF = 15.5                                # 31 m wide
GB_PIER = (8.0, 2.4)                          # half of an approach pier's width across the bridge and its length along it (photographs)
GB_BLOCK_FRONT, GB_BLOCK_BACK = 27.0, 81.0    # an anchor block above water reaches 27 m from the joint of the decks to the pylon and 81 m back (OSM)
GB_BLOCK_HALF = 25.0                          # and is 50 m wide there; its caisson under water is 121.5 by 54.5 m
GB_BLOCK_BASE, GB_BLOCK_TOP = 9.0, 6.0        # its base's top above the sea, its head's above the road (photographs)


def gb_road(t):
    return lerp_table(GB_ROAD, t)


def gb_box_span(m, ta, tb, tm, step=64.0):
    """The concrete box girder of an approach: the slab, the box under it and the road, in sections along the grade."""
    n = max(1, int(round((tb - ta) / step)))
    for k in range(n):
        t0, t1 = ta + (tb - ta) * k / n, ta + (tb - ta) * (k + 1) / n
        ya, yb = gb_road(t0), gb_road(t1)
        deckbox(m, "asphalt", -GB_HALF, GB_HALF, t0 - tm, ya - 0.9, ya, t1 - tm, yb - 0.9, yb)
        deckbox(m, "concrete", -7.5, 7.5, t0 - tm, ya - 5.6, ya - 0.9, t1 - tm, yb - 5.6, yb - 0.9)


def gb_piers(m, ts, t0, t1):
    """The approach's piers: a wide thin shaft each, broader at the water, with a bearing under each web of the girder; where two pieces
    meet, the half on this side."""
    hx, hz = GB_PIER
    for t in ts:
        z, y1, side = t - (t0 + t1) / 2, gb_road(t) - 5.6, pier_side(t, t0, t1, 0.0, GB_END)
        shaft = pier_span(z, hz, side)
        m.taper("concrete", 2 * hx + 1.6, 2 * hx, -6.0, 6.0, *pier_span(z, hz + 0.4, side), *shaft)
        m.box("concrete", -hx, hx, 6.0, y1 - 1.2, *shaft)
        for x in (-hx + 0.3, hx - 3.0):
            m.box("concrete_dark", x, x + 2.7, y1 - 1.2, y1, *pier_span(z, hz - 0.3, side))


def gb_block(m, z, d, road, back):
    """An anchor block's part in one piece: an open concrete A over the water on each side of the deck, its head at the joint z of the
    decks, where the main cable goes in. The suspension bridge has the steep front leg (back False), the approach the long sloping
    back leg that the cable is anchored down; d is the direction from the joint, +1 or -1 along z."""
    reach, inner = (GB_BLOCK_BACK, 50.0) if back else (GB_BLOCK_FRONT, 14.0)
    head, top = (13.0 if back else 5.0), road + GB_BLOCK_TOP
    span = lambda u, v: sorted((z + d * u, z + d * v))
    m.box("concrete", -GB_BLOCK_HALF, GB_BLOCK_HALF, -8.0, GB_BLOCK_BASE, *span(0.0, reach))
    for s in (-1, 1):
        m.taper("concrete", 13.0, 5.0, GB_BLOCK_BASE, top, *span(inner, reach), *span(0.0, head), cx=s * 18.5, cx1=s * (GB_HALF + 2.6))
    m.box("concrete", -18.0, 18.0, road - 12.0, road - 5.6, *span(0.0, 5.0))        # the beam the two decks end on


def gb_pier_places(t0, t1, n):
    """The approach's piers, by number from its end t0: an anchor block stands in for the one at the suspension bridge."""
    return [k for k in range(n + 1) if not (k == 0 and t0 == GB_T_S1) and not (k == n and t1 == GB_T_S0)]


def gb_approach(m, t0, t1, span):
    tm = (t0 + t1) / 2
    n = int(round((t1 - t0) / span))
    for k in range(n):
        gb_box_span(m, t0 + k * span, t0 + (k + 1) * span, tm)
    gb_piers(m, [t0 + k * span for k in gb_pier_places(t0, t1, n)], t0, t1)
    for t, d in ((t0, 1), (t1, -1)):
        if t in (GB_T_S0, GB_T_S1):
            gb_block(m, t - tm, d, gb_road(t), True)
    for s in (-1, 1):                                       # the railings
        nn = int(round((t1 - t0) / 64.0))
        for k in range(nn):
            a, b = t0 + (t1 - t0) * k / nn, t0 + (t1 - t0) * (k + 1) / nn
            x0, x1 = sorted((s * (GB_HALF - 0.3), s * GB_HALF))
            deckbox(m, "concrete_light", x0, x1, a - tm, gb_road(a), gb_road(a) + 1.0, b - tm, gb_road(b), gb_road(b) + 1.0)


def gb_cable(t):
    """The main cables' height at chainage t: a parabola over the main span, a straight run over each side span."""
    p0, p1 = GB_PYLONS
    saddle = GB_PYLON_TOP - 4.0
    if p0 <= t <= p1:
        u = (t - (p0 + p1) / 2) / (GB_MAIN / 2)
        mid = GB_DECK_MAIN + 7.0
        return mid + (saddle - mid) * u * u
    if t < p0:
        u = (p0 - t) / GB_SIDE
        return saddle + (gb_road(GB_T_S0) + 4.0 - saddle) * u
    u = (t - p1) / GB_SIDE
    return saddle + (gb_road(GB_T_S1) + 4.0 - saddle) * u


def gb_suspension(m):
    t0, t1 = GB_T_S0, GB_T_S1
    tm = (t0 + t1) / 2
    n = 42
    for k in range(n):                                       # the steel box girder
        a, b = t0 + (t1 - t0) * k / n, t0 + (t1 - t0) * (k + 1) / n
        ya, yb = gb_road(a), gb_road(b)
        deckbox(m, "asphalt", -GB_HALF, GB_HALF, a - tm, ya - 0.7, ya, b - tm, yb - 0.7, yb)
        deckbox(m, "paint_grey", -GB_HALF + 0.5, GB_HALF - 0.5, a - tm, ya - 4.4, ya - 0.7, b - tm, yb - 4.4, yb - 0.7)
        for s in (-1, 1):
            x0, x1 = sorted((s * (GB_HALF - 0.3), s * GB_HALF))
            deckbox(m, "concrete_light", x0, x1, a - tm, ya, ya + 1.0, b - tm, yb, yb + 1.0)
    # the main cables (two planes) and the hangers every 24 m
    cx = GB_HALF + 0.6
    ts = sorted(set([t0 + 2.0, GB_PYLONS[0]] + [GB_PYLONS[0] - GB_SIDE * k / 6.0 for k in range(1, 6)]
                    + [GB_PYLONS[0] + GB_MAIN * k / 24.0 for k in range(1, 24)] + [GB_PYLONS[1]]
                    + [GB_PYLONS[1] + GB_SIDE * k / 6.0 for k in range(1, 6)] + [t1 - 2.0]))
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("steel", (s * cx, gb_cable(a), a - tm), (s * cx, gb_cable(b), b - tm), 0.55, 0.55, seg=5)
        t = t0 + 48.0
        while t < t1 - 40.0:
            if abs(t - GB_PYLONS[0]) > 30.0 and abs(t - GB_PYLONS[1]) > 30.0:
                m.beam("steel", (s * cx, gb_cable(t), t - tm), (s * cx, gb_road(t) + 0.5, t - tm), 0.22)
            t += 24.0
    # the pylons: two legs on a base in the water, with a cross beam half way up from the deck and one at the top, 254 m, and none
    # under the deck; the front of the anchor blocks at the ends
    for tp in GB_PYLONS:
        z = tp - tm
        for s in (-1, 1):
            m.taper("concrete", 9.0, 5.0, -8.0, GB_PYLON_TOP, z - 8.2, z + 8.2, z - 3.4, z + 3.4, cx=s * 19.0, cx1=s * cx)
        m.taper("concrete", 38.0, 37.0, -8.0, 16.0, z - 7.6, z + 7.6, z - 7.2, z + 7.2)
        for yb, h, hz in ((124.0, 13.0, 4.8), (GB_PYLON_TOP - 14.0, 14.0, 3.0)):
            m.box("concrete", -cx, cx, yb, yb + h, z - hz, z + hz)
        beacon(GB_ID, m, cx, GB_PYLON_TOP - 1.0, z)
        beacon(GB_ID, m, -cx, GB_PYLON_TOP - 1.0, z)
    for ta, d in ((t0, 1), (t1, -1)):
        gb_block(m, ta - tm, d, gb_road(ta), False)


def gb_block_solids(z, d, road, back):
    """gb_block's boxes: its base, then the legs, the sloping ones in two steps."""
    top = road + GB_BLOCK_TOP
    steps = [(0.0, 40.0, top), (40.0, GB_BLOCK_BACK, 38.0)] if back else [(0.0, GB_BLOCK_FRONT, top)]
    reach = GB_BLOCK_BACK if back else GB_BLOCK_FRONT
    return ([(0.0, z + d * reach / 2, GB_BLOCK_HALF, reach / 2, GB_BLOCK_BASE)]
            + [(s * 18.5, z + d * (u + v) / 2, 6.5, (v - u) / 2, y) for u, v, y in steps for s in (-1, 1)])


def gb_tables(t0, t1, suspension, span, at):
    tm = (t0 + t1) / 2
    solids = []
    if suspension:
        for tp in GB_PYLONS:
            for s in (-1, 1):
                solids.append((s * 18.8, tp - tm, 4.7, 8.2, GB_PYLON_TOP))
        for ta, d in ((t0, 1), (t1, -1)):
            solids += gb_block_solids(ta - tm, d, gb_road(ta), False)
        ts = [t0 + k * (t1 - t0) / 42 for k in range(43)]
        depth = 4.4
    else:
        n = int(round((t1 - t0) / span))
        solids = [pier_solid(t - tm, *GB_PIER, pier_side(t, t0, t1, 0.0, GB_END), gb_road(t) - 5.6)
                  for t in (t0 + k * span for k in gb_pier_places(t0, t1, n))]
        for t, d in ((t0, 1), (t1, -1)):
            if t in (GB_T_S0, GB_T_S1):
                solids += gb_block_solids(t - tm, d, gb_road(t), True)
        ts = [t0 + k * span for k in range(n + 1)]
        depth = 5.6
    deck = [(t - tm, gb_road(t) - depth) for t in ts]
    decks = [("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [2, 2]", "lane_width_m = 3.5"],
              [(gb_road(t), t - tm) for t in ts])]
    return bridge_tables(at, solids, deck, GB_HALF, depth + 2.0, decks)


def gb_register():
    n1 = 7
    t_mid = n1 * GB_SPAN_Z
    pieces = [
        ("great-belt-east-bridge-zealand-1", "Great Belt East Bridge, Zealand approach 1", lambda m: gb_approach(m, 0.0, t_mid, GB_SPAN_Z), 0.0, t_mid, False, GB_SPAN_Z, "way/378889740"),
        ("great-belt-east-bridge-zealand-2", "Great Belt East Bridge, Zealand approach 2", lambda m: gb_approach(m, t_mid, GB_T_S0, GB_SPAN_Z), t_mid, GB_T_S0, False, GB_SPAN_Z, "way/378889740"),
        (GB_ID, "Great Belt East Bridge, suspension bridge", gb_suspension, GB_T_S0, GB_T_S1, True, 0.0, "way/378892120"),
        ("great-belt-east-bridge-sprogoe", "Great Belt East Bridge, Sprogoe approach", lambda m: gb_approach(m, GB_T_S1, GB_END, GB_SPAN_W), GB_T_S1, GB_END, False, GB_SPAN_W, "way/379382570"),
    ]
    for pid, name, build, t0, t1, susp, span, osm in pieces:
        what = (f"the suspension bridge, {t1 - t0:.0f} m between its anchorages (side spans 535 m, main span {GB_MAIN:.0f} m, pylons 254 m, clearance 65 m)" if susp
                else f"an approach viaduct of {t1 - t0:.0f} m, a concrete box girder on pillars {span:.0f} m apart")
        register_piece(
            pid, name,
            f"A stretch of the Great Belt East Bridge between Zealand and Sprogoe, 6.8 km in all (chainage {t0:.0f} to {t1:.0f} m from the Zealand end): {what}, "
            "31 m wide, carrying the E20 motorway (four lanes). Joins its neighbours end to end.",
            "Storebaeltsbroen", osm, GB_LINE, t0, t1, build,
            lambda at, t0=t0, t1=t1, susp=susp, span=span: gb_tables(t0, t1, susp, span, at),
            dict(road_speed_kmh=110, datum="sea"))


gb_register()


# =============================================================================
# Maeslantkering, Hook of Holland (1997)
# =============================================================================

MAES_ID = "maeslantkering"
MAES_CHANNEL = 360.0               # the Nieuwe Waterweg at the barrier
MAES_GATE = 210.0                  # each gate 210 m long, 22 m high
MAES_GATE_H = 22.0
MAES_ARM = 237.0                   # each truss arm 237 m long, about 20 m high
MAES_BALL_R = 5.0                  # the ball joint 10 m across
MAES_LAT, MAES_LON, MAES_HEADING = 51.9547084, 4.1634302, 309.5


def maes_truss(m, s, x, z0, z1, h, w):
    """A pipe truss from z0 to z1 (z1 < z0, away from the joint): two upper chords w apart, a lower chord, diagonals."""
    bays = 12
    zs = [z0 + (z1 - z0) * k / bays for k in range(bays + 1)]
    ys_top, ys_bot = h, 1.0
    m.tube("paint_white", (x - w / 2, ys_top, z0), (x - w / 2, ys_top, z1), 0.8, 0.8, seg=6)
    m.tube("paint_white", (x + w / 2, ys_top, z0), (x + w / 2, ys_top, z1), 0.8, 0.8, seg=6)
    m.tube("paint_white", (x, ys_bot, z0), (x, ys_bot, z1), 0.8, 0.8, seg=6)
    for k in range(bays):
        za, zb = zs[k], zs[k + 1]
        for dx in (-w / 2, w / 2):
            m.beam("paint_white", (x + dx, ys_top, za), (x, ys_bot, zb), 0.7)
        m.beam("paint_white", (x - w / 2, ys_top, zb), (x + w / 2, ys_top, zb), 0.6)


@landmark(
    MAES_ID, "Maeslant Barrier",
    "The storm surge barrier across the Nieuwe Waterweg at Hook of Holland, 1997, the movable heart of the Delta Works: two hollow "
    "gates 210 m long and 22 m high, each on a steel truss arm 237 m long that turns on a ball joint 10 m across, wait in dry docks on "
    "the banks, and when a surge of 3 m is forecast the docks flood, the gates float across the 360 m channel and sink to shut it. "
    "The model shows the barrier open, with the gates in their docks.",
    "Maeslantkering",
    dict(latitude=MAES_LAT, longitude=MAES_LON, heading_deg=MAES_HEADING, osm="relation/279919"),
    storeys=1, jobs=30, basement_levels=0, depth_m=8.0)
def maeslantkering(m):
    """Drawn open, symmetric about the waterway's axis (the model's Z): each dock is the OSM outline's size, 245 m along
    the waterway by 211 m across, its centre 288 m from the axis (the two outlines' centres are 577 m apart)."""
    zj = 122.5                                   # the ball joints at one end of the docks (which end is not verified)
    for s in (-1, 1):
        xd = s * 288.0
        # the dry dock: a floor, and walls round it
        m.box("concrete", xd - 105.5, xd + 105.5, -6.0, 0.0, -122.5, 122.5)
        for wx in (xd - 105.5, xd + 105.5):
            m.box("concrete_dark", wx - 1.5, wx + 1.5, -6.0, 2.5, -122.5, 122.5)
        for wz in (-122.5, 122.5):
            m.box("concrete_dark", xd - 105.5, xd + 105.5, -6.0, 2.5, wz - 1.5, wz + 1.5)
        # the gate: a hollow steel pontoon, 210 m long, 22 m high (5 m of it below the dock's floor level, an estimate)
        zg0, zg1 = zj - 27.0 - MAES_GATE, zj - 27.0
        m.box("hull_red", xd - 7.5, xd + 7.5, -5.0, MAES_GATE_H - 5.0, zg0, zg1)
        m.box("paint_white", xd - 7.5, xd + 7.5, MAES_GATE_H - 5.0 - 0.01, MAES_GATE_H - 4.4, zg0, zg1)
        # the arm: a pipe truss from the joint along the gate, 237 m
        maes_truss(m, s, xd, zj, zj - MAES_ARM, 20.0, 14.0)
        # the ball joint on its concrete foundation, 10 m across
        m.box("concrete", xd - 14.0, xd + 14.0, -6.0, 3.0, zj - 14.0, zj + 14.0)
        m.ellipsoid("steel", xd, 8.0, zj, MAES_BALL_R, MAES_BALL_R, MAES_BALL_R, seg=12, rings=6)
        m.box("paint_grey", xd - 2.5, xd + 2.5, 3.0, 8.0, zj - 2.5, zj + 2.5)


# =============================================================================
# Hallgrimskirkja, Reykjavik (Gudjon Samuelsson, 1945-86)
# =============================================================================

HALL_ID = "hallgrimskirkja"
HALL_H = 74.5                      # the tower (Wikipedia and the church's own pages)
HALL_LAT, HALL_LON, HALL_HEADING = 64.1417426, -21.9266397, 329.0


@landmark(
    HALL_ID, "Hallgrimskirkja",
    "Reykjavik's Lutheran parish church on Skolavordholt, designed by Gudjon Samuelsson in 1937 and built 1945 to 1986: a concrete "
    "tower 74.5 m high, the tallest building in Iceland, rising from stepped wings that echo basalt columns, with a long nave behind. "
    "Its tower is open to visitors.",
    "Hallgrimskirkja",
    dict(latitude=HALL_LAT, longitude=HALL_LON, heading_deg=HALL_HEADING, osm="relation/6184378"),
    storeys=3, jobs=10, basement_levels=0, depth_m=4.0)
def hallgrimskirkja(m):
    """Symmetric about its axis (+Z is the front, the tower's side, towards the street Skolavordustigur; no mirror). The
    footprint is the OSM outline of relation 6184378 (49.6 m wide, 67.6 m deep); the tower is 74.5 m (published). Estimated or
    stylised: the nave's height (about 26 m), the wings' steps, the tower's set-backs and its width, and the columns' rhythm."""
    # the nave, 20 m wide, with a gabled roof, and the lower chancel behind it
    m.box("concrete_light", -10.0, 10.0, 0.0, 24.0, -26.0, 21.0)
    m.solid("concrete_dark", [(-11.5, 24.0, -26.0), (11.5, 24.0, -26.0), (11.5, 24.0, 21.0), (-11.5, 24.0, 21.0),
                              (0.0, 31.0, -26.0), (0.0, 31.0, 21.0)],
            [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
    m.box("concrete_light", -7.0, 7.0, 0.0, 14.0, -33.8, -26.0)
    m.frustum("concrete_dark", 0.0, -31.0, 7.0, 7.0, 14.0, 15.0, seg=8, rz0=2.8, rz1=2.8)
    for s in (-1, 1):                                 # the nave's tall windows
        for k in range(9):
            cz = -22.0 + 5.0 * k
            m.box("glass", s * 10.0 - 0.25 + 0.25 * s, s * 10.0 + 0.25 + 0.25 * s, 5.0, 20.0, cz - 1.0, cz + 1.0)
    # the wings: each side a stack of steps rising towards the tower, as the basalt columns of its facade
    for s in (-1, 1):
        for k, (x0, x1, y1) in enumerate(((10.0, 15.0, 30.0), (15.0, 20.0, 22.0), (20.0, 24.8, 15.0))):
            a, b = sorted((s * x0, s * x1))
            m.box("concrete_light", a, b, 0.0, y1, 21.0 - 2.0 * k, 33.0)
            for j in range(4):                       # the basalt-column ribs on the front
                cx = a + (b - a) * (j + 0.5) / 4
                m.box("concrete_dark", cx - 0.6, cx + 0.6, 0.0, y1 + 3.0 - 0.8 * j, 33.0, 33.8)
    # the tower: a wide base with a glazed porch, then set-backs to the 74.5 m
    m.box("concrete_light", -9.0, 9.0, 0.0, 38.0, 21.0, 33.0)
    m.box("glass", -4.0, 4.0, 0.0, 12.0, 33.0, 33.7)
    for j in range(7):
        cx = -7.5 + 2.5 * j
        m.box("concrete_dark", cx - 0.5, cx + 0.5, 4.0, 38.0 - 3.0 * abs(j - 3) / 3, 33.0, 33.8)
    m.box("concrete_light", -6.5, 6.5, 38.0, 52.0, 23.0, 32.0)
    m.box("concrete_light", -4.8, 4.8, 52.0, 62.0, 24.5, 30.5)
    m.box("glass", -3.0, 3.0, 54.0, 60.0, 30.5, 31.0)      # the belfry's openings
    m.taper("concrete_light", 9.6, 1.4, 62.0, HALL_H, 24.5, 30.5, 27.0, 28.0, cx=0.0)
    m.box("concrete_dark", -0.3, 0.3, HALL_H - 1.0, HALL_H, 27.2, 27.8)


# =============================================================================
# Oslo Opera House, Bjorvika (Snohetta, 2008; rights: stylised from published overall dimensions only)
# =============================================================================

OPERA_ID = "oslo-opera-house"
OPERA_LAT, OPERA_LON, OPERA_HEADING = 59.9074735, 10.7526474, 198.0


@landmark(
    OPERA_ID, "Oslo Opera House",
    "The home of the Norwegian opera and ballet on the fjord at Bjorvika, opened 2008, designed by Snohetta: a faceted white building "
    "whose roof slopes down to the water so that visitors can walk up it, with the fly tower of its stage standing 54 m high behind.",
    "Operahuset i Oslo",
    dict(latitude=OPERA_LAT, longitude=OPERA_LON, heading_deg=OPERA_HEADING, osm="way/810259696"),
    storeys=3, jobs=60, basement_levels=0, depth_m=4.0)
def oslo_opera(m):
    """RIGHTS: Snohetta's building of 2008, protected architecture; the model is a handful of plain white planes within the
    published overall dimensions (the OSM outline 226.5 by 122.9 m, the fly tower 54 m), not a replica; the owner must check before
    release. Symmetric about its axis (+Z towards the fjord, bearing 198: the outline's long axis runs 108), no mirror.
    Estimated: the roof's height (21 m at its crest) and its facets, the glass foyer, the fly tower's footprint (80 by 40 m)."""
    # the sloping, faceted roof: three facets either side of a crest, falling to the water at the front (+Z)
    xs = (-113.0, -75.0, -35.0, 35.0, 75.0, 113.0)
    crest = (8.0, 17.0, 21.0, 21.0, 17.0, 8.0)
    for i in range(5):
        x0, x1 = xs[i], xs[i + 1]
        c0, c1 = crest[i], crest[i + 1]
        p = [(x0, 0.0, 61.5), (x1, 0.0, 61.5), (x1, 0.0, -15.0), (x0, 0.0, -15.0),
             (x0, c0, -15.0), (x1, c1, -15.0), (x1, 0.8, 61.5), (x0, 0.8, 61.5)]
        m.solid("paint_white" if i % 2 == 0 else "concrete_light", p,
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 6, 7), (1, 2, 5, 6), (2, 3, 4, 5), (3, 0, 7, 4)])
    # fold lines: low ridges along each facet's slope
    for i in range(5):
        for t in (0.25, 0.5, 0.75):
            x = xs[i] + (xs[i + 1] - xs[i]) * t
            c = crest[i] + (crest[i + 1] - crest[i]) * t
            m.beam("paint_white", (x, 0.9, 60.0), (x, c + 0.2, -14.0), 0.5)
    # the glass foyer under the roof's low edge, and the entrance of the stage house
    m.box("glass", -60.0, 60.0, 0.0, 6.0, 50.0, 61.5)
    for k in range(-5, 6):                          # mullions of the foyer
        m.box("steel", 10.0 * k - 0.2, 10.0 * k + 0.2, 0.0, 6.0, 61.0, 61.5)
    # the fly tower and the stage house behind the crest
    m.box("concrete_light", -40.0, 40.0, 0.0, 54.0, -61.5, -21.5)
    m.box("paint_white", -40.0, 40.0, 54.0, 54.8, -61.5, -21.5)
    m.box("concrete_light", -90.0, 90.0, 0.0, 24.0, -61.5, -15.0)
    for k in range(-4, 5):                          # ribs up the fly tower's sides
        m.box("concrete_dark", 9.0 * k - 0.4, 9.0 * k + 0.4, 24.0, 54.0, -21.5, -20.9)
        m.box("concrete_dark", 9.0 * k - 0.4, 9.0 * k + 0.4, 24.0, 54.0, -62.1 + 0.6, -61.5)
    # the walkable roof's rails of the slope: a row of low panels on the crest
    for k in range(-6, 7):
        m.box("steel", 10.0 * k - 0.3, 10.0 * k + 0.3, 21.0, 22.2, -14.0, -13.4)


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_north_europe.py")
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
        text = f.read().replace("europe_city.py", "landmarks_north_europe.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
