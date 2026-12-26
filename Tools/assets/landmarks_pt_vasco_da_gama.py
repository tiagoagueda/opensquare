"""Ponte Vasco da Gama, Lisbon (1998), in eight pieces (#897, docs/LANDMARKS.md no. 32).

Part of Tools/assets/landmarks_portugal.py, which calls register() with its own globals (the landmark
decorator, Mesh, LIGHTS, TABLES, to_game_axes, rows, deck_table...), so these assets are written into
core.landmarks-portugal by the same run:

    python Tools/assets/landmarks_portugal.py --list

Why pieces. The bridge is 12.3 km of structure on 17.2 km of crossing (below) and the Earth is round: over a
chord L the surface drops L^2 / (8 R) below it, R = 6371 km. A 3 km piece drops 0.18 m at its middle, 12.3 km
drops 3.0 m and the whole 17.185 km crossing 5.8 m. A model is flat, so one model of the whole bridge would
stand up to 3 m off the sea at its middle, with its piers' heights wrong by as much and its deck level
(the thing the game's roads join) following a straight line the real alignment does not. Each piece here is at
most 2.23 km of line long, so it drops at most 0.1 m (2.23 km: 0.098 m; the 1.9 km South pieces: 0.07 m; the 826 m
main bridge: 0.013 m), under any tolerance of a model, and each stands on its own tangent plane at its own
[location], with its own heading and [structure] datum = "sea": heights are above mean sea level, so every
deck keeps the level the real alignment gives it and the vertical curve of the whole bridge (the viaducts
rise towards the main bridge) is carried by the pieces' decks, not by one rigid model.

How the pieces are placed. The whole alignment is one line: the middle of the OSM outline of the bridge (way
917157032, below), smoothed a little, with a chainage t in metres from its north-west end (Sacavem, the
Expo side) to its south-east end (Montijo). Each piece is the stretch [t0, t1] of it:
 - [location]: the point of the line at the middle of the stretch (latitude, longitude to 7 decimals);
 - heading_deg: the bearing, clockwise from north, of the chord from the stretch's first to its last point,
   rounded to 0.01 degree: where the model's front (+Z) faces, so +Z runs along the piece from the Expo end
   to the Montijo end and +X is a right angle clockwise from it (before the mirror below). Where the line curves (the Expo end bends from about 88 to 133 degrees over
   3 km, the south end from 134 to 117 degrees) the deck leaves the chord by up to the sagitta given per piece
   below, drawn and declared as it runs: the piece is not straight along +Z;
 - the model's coordinates are the line's offsets from the origin turned by that heading, so the model is
   what stands there; a curved piece is asymmetric, and every piece is drawn in real-world axes and mirrored
   for the game (to_game_axes: the game negates glTF's X) like the Aqueduto das Aguas Livres, its decks,
   [lights] and [clearance] as well (x negated);
 - heights: one vertical profile y(t) for the whole bridge (Hermite curves through the levels the sources
   give), so the end of piece N and the start of piece N+1 are one point at one level. Each piece's
   [deck-motorway] is that profile along the line from its first chainage to its last; a piece's last point
   and the next one's first are the same point of the real alignment (computed from the same latitude and
   longitude, so they agree to a centimetre in the models' own metres). In the game's map each is placed by
   the importer's projection, which scales longitude by the cosine of each point's latitude, so they agree
   to about a metre or two, not exactly (docs: "Landmark structures carry their own networks";
   StructureDeck joins ends within 8 m across and 2 m up or down).

Sources (all read on 6 Dec 2026; figures from memory are marked approximate):
 - Wikipedia "Vasco da Gama Bridge" and pt.wikipedia "Ponte Vasco da Gama": total 17.2 km; North viaduct 488 m
   on 10 pillars; Expo viaduct 672 m on 12 pairs of variable-height concrete pillars; main bridge 826 m
   (420 m main span, 203 m side spans, H-shaped pylons, 47 m of navigation clearance over the Cala do
   Norte at high tide); Central viaduct on 81 double pillars, 6 351 m in the text, the deck under 14 m above the
   water for most of its length and 30 m over the two navigable channels (Barcas and Samora), where the spans
   are 130 m; South viaduct 3 825 m, 45 m spans; six lanes (3 + 3), widenable to eight; 120 km/h (90 km/h in
   wind, rain or fog); deck 30 m wide (Wikipedia's infobox).
 - OSM's carriageways (read 8 December 2026): motorway, three lanes each way, maxspeed 120 from the main bridge
   (ways 405372510 and 405372511) to the south end (ways 29104538, 344085225, 344078815); 90 on the North viaduct
   (ways 405372522, 405180954, 405180956, 8136818, where slip roads join and the carriageways widen to four and
   five lanes), so that piece's limit is 90; on the Expo viaduct it steps from 90 to 100 to 120 towards the main
   bridge (ways 344129179, 4247904, 344085224), and that piece keeps 120. The slip-road lanes are not declared.
 - Lusoponte's description, as copied in the dossier mf.gov.cz/assets/en/media/Dossier-the-Vasco-da-Gama-Bridge-
   project.doc, and civildigital.com: North viaduct 488 m (11 spans, variable deck width for the slip roads),
   Expo viaduct 672 m (12 spans, precast segments), main bridge 826 m, Central viaduct 6 531 m (80 spans, precast
   double units 78 m long on 81 piers, the deck on two concrete edge beams to which the stays connect in the
   main bridge: "concrete slabs on steel cross beams cast onto two side concrete beams"), South viaduct 3 825 m
   (twin deck, 45 m spans cast in place), overall length 17 185 m and 12 345 m of structure.
 - The Central viaduct's length: the text gives 6 351 m and the statistics 6 531 m. The OSM outline settles it:
   its middle line is 12 352 m, the five sections 488 + 672 + 826 + 6 531 + 3 825 = 12 342 m (with 6 351 it
   would be 12 162 m), and OSM way 405372510, the main bridge's carriageway, runs from 1 156 to 1 990 m of that
   line (833.6 m), where 488 + 672 = 1 160 and 1 160 + 826 = 1 986 put the main bridge. 6 531 m is used and
   6 351 m is taken for a misprint.
 - OpenStreetMap through Nominatim: way 917157032 (man_made=bridge, the whole bridge's 223-node outline, about
   30 m wide: the middle line is the midpoints between its two long sides, listed in CENTRE below), way
   405372510 (the main bridge's carriageway), the fairways Cala das Barcas (way 1184303552 and 1189690228, whose
   gap crosses the bridge at chainage 2 480 m, found by joining the two ends, so it is good to some tens of
   metres) and Canal de Samora (way 514993484, which crosses it at 7 468 m).
 - The piers (read 26 December 2026, #1705): Sociedade Portuguesa de Geotecnia, a history of its field
   (htc.issmge.org/uploads/contributions/TCP-SPG_History.pdf), with the builders' elevation of the main bridge's
   south half (Bento Pedroso Construcoes, 2003): each side span stands on three pier lines, 72, 70.6 and 62 m apart
   from the pylon outwards, two shafts each on one pile cap; 24 stays a side per plane, the first 3.05 m from the
   pylon and the others 8.835 m apart, the last side one over the end pier. The same text has four piers in
   every line of the South viaduct, as the Lusoponte dossier has (85 groups of 4), and 60 piles of 2 m for it. S&P Clever Reinforcement
   (sp-reinforcement.eu, "Column rehabilitation - Vasco da Gama bridge"): 85 lines of four round columns, 2.00 and
   1.80 m across; its photograph shows one crosshead over the four and two girders under each deck.
 - The levels and the pylons (read 26 December 2026, #1705), from the same elevation, in metres above the sea (its high
   water is +3.30): the road at 52.16 at the pylon, 51.72, 51.16 and 50.57 at the three pier lines, the pylon's top at
   147.45 (the text rounds it to 148; 150 and 155 are given elsewhere) and the top of the wall between its feet at 8.50.
   The four road levels lie, to 2 cm, on one vertical curve of 40 000 m radius with its crest, 52.71, in the middle of
   the main span; under it the 2.6 m deep deck leaves the published 47 m at high water.
 - The road beyond the main bridge: Wikimedia Commons, "Panoramica da Ponte Vasco de Gama.jpg" (Emilio Garcia, 13 June
   2009, taken from 38.7738 N, 9.0916 W), which shows every pier line from the south pylon to the Samora channel. Scaled by
   the elevation's levels and each pier's distance, the road goes on down that same curve (43.9 and 40.9 m at the Barcas
   span's two piers, where the curve gives 43.8 and 40.9), then at about 2.7 per cent, and levels out at 14 m some
   2 000 m from the main bridge. So the Barcas span is on the way down, well over the published 30 m, not on a hump of its
   own as the Samora one is.
 - The pylons across the bridge: OSM's outlines of their bases (ways 297727868 and 297727871, 79 m long, 10.5 m wide
   and pointed at both ends) and photographs on Wikimedia Commons ("Ponte Vasco da Gama (tabuleiro).jpg", taken from the road
   straight at a pylon; "Towers of Ponte Vasco da Gama.JPG"; "Vasco da Gama Bridge 03.JPG" and "04.JPG").

The pieces (the sections' lengths are the sources', the cuts in the Central and the South viaduct are on
piers):
  1 viaduto-norte      0.0 to 488.0 m      North viaduct, 11 spans of 44.4 m
  2 viaduto-expo       488.0 to 1 160.0    Expo viaduct, 12 spans of 56 m
  3 ponte-principal    1 160.0 to 1 986.0  the cable-stayed main bridge, 203 + 420 + 203 m, three pier lines a side span
  4 viaduto-central-1  1 986.0 to 4 137.8 m (a pier near a third of the Central viaduct), the Barcas channel span in it
  5 viaduto-central-2  4 137.8 to 6 367.7 m
  6 viaduto-central-3  6 367.7 to 8 517.0 m, the Samora channel span in it
  7 viaduto-sul-1      8 517.0 to 10 407.0 m (42 spans of 45 m)
  8 viaduto-sul-2      10 407.0 to 12 342.0 m (43 spans)
The Central viaduct's 80 spans: 5 + 61 + 12 ordinary ones of about 86, 80 and 82 m between the two 130 m
channel spans, 130 m channel spans centred on the two fairways' crossings (the sources give the spans, not
where they are: the crossings are from OSM, above).

What is drawn, and what is stylised (everything is an original low-poly model at true scale; no drawings were
copied). From the sources: the sections' lengths and span counts, 30 m wide decks, the pylons' height,
their legs upright over the cross beam and splayed under it, the road's levels on the south half of the main bridge, 14 m
above the water on the Central viaduct and 30 m over the Samora channel, two channel spans of 130 m,
twin decks (two parallel boxes with a 1.6 m gap, a pair of piers) on the viaducts, a
single deck on two edge beams with steel cross beams and two planes of stays on the main bridge. Estimated:
 - the profile between those levels: the main bridge's north half as the mirror of the south one; from its south end the
   same 40 000 m curve down to a 2.8 per cent grade and a 30 000 m curve out of it to 14 m, which keep within 0.7 m of the
   levels scaled from the photograph (1.6 m at one pier line); at the Samora channel 700 m of ramp each way and 30 m held across the span; the
   40 m at the north abutment, from which the road climbs at 1.2 per cent at most, and the 9 m at the south one.
   The north abutment stands on the Sacavem hill: the ground there is about 40 m (the terrain
   of the game's Tejo map, #991), falling to about 15 m where Linha do Norte passes under the North viaduct
   (t 462 to 478 m) and to 5 m on the riverside by the Expo viaduct;
 - girder depths (about a seventeenth of the span: 2.8, 3.4, 4.2 m, 2.6 m on the 45 m spans, haunched to 6.8 m
   at the 130 m spans' piers, in the spans beside them too), the 7.4 m wide box under each 14.2 m deck of the other viaducts, their piers' sections
   (2.4 x 3.4 m), pile caps 9 x 6 m, on the Central viaduct one for each pair (28 x 8 m, the size of the builders'
   precast caissons, ersigroup.com) 3 m out of the water; on the South viaduct the girders' width, the crosshead's size and the columns'
   places across the deck (4.25 and 11.7 m from the axis, scaled from the photograph against their 2 m), and that the
   2 m ones are the first fifteen lines, the 60 piles, which reach the tidal flats (OSM); on the main bridge the shafts
   of the side piers (5 x 5 m, scaled from the elevation), their caps (10 x 28.2 m) and the cross beam over them,
   the pylons' widths across the bridge, scaled from the photographs (legs 4.6 m wide standing 14.6 m either side of the axis
   above the cross beam, from there out to 25.5 m and 9 m wide at the wall between their feet; along the bridge the
   elevation has them 5.9 and 11.5 m), the cross beam (91.5 m up, 7 m deep in the middle and 11 m at the legs, 4.5 m thick), the
   height at which the legs begin to splay (86 m), the pointed wall's 12 m of width, their pile cap across the bridge
   (81 m; 20 m along it by the elevation), the 48 m of leg the stays are fanned over,
   the cross-section of each 13.2 m carriageway (issue #946, chosen by Tiago on 9 December 2026: no source gives
   it): a 0.5 m strip by the central barrier, three 3.5 m lanes and a 2.2 m hard shoulder on the right, the deck's
   road being core.motorway-viaduct; the markings: continuous lines at the strip and the shoulder, the lanes
   divided by dashes 6 m long every 18 m, counted along the whole bridge so they run on across the joins;
 - the North viaduct's variable width for the slip roads is not drawn (30 m throughout);
 - the Expo viaduct has 12 spans and so 11 piers inside it; the pt.wikipedia counts 12 pairs, and the North
   viaduct 11 spans and 10 piers inside; the ends' abutments are drawn as piers;
 - the lights: aviation beacons on the pylons' tops only, no street lamps.

Not on the pieces: the access roads (945 m on the Sacavem side, 3 895 m towards Montijo), the toll plazas,
the lane-control gantries and the emergency-vehicle parking bays on five deck sections of the Central viaduct.

The Earth's curvature in the sources. Tourism pages say that the bridge's alignment had to take account of the
Earth's curvature (yellowcabtttours.pt: the end ramps would be 5 to 6 m out of the ground they had to meet; one
Portuguese blog 80 cm, another about 1 m; none cites an engineering source). 5.8 m is what a 17.185 km chord
drops, which is probably where that figure comes from. No source I could read says it was the FIRST engineering
project to do so, or confirms how it was handled, and the claim is not made in any asset text here: only that
the bridge is 17 km long, is Europe's longest crossing of 1998 and that the pieces keep to the sea's level.
"""

import bisect
import json
import math

import landmark_figures

K = 111320.0   # metres per degree of latitude: the game's constant (AssetLocation.MetresPerDegree)

# The middle line of the bridge's OSM outline, way 917157032 (Nominatim, polygon_geojson): the midpoint of each
# node of one long side and its nearest point on the other, from the middle of the north-west end cap to the
# middle of the south-east one. (longitude, latitude), 7 decimals.
CENTRE = [
    (-9.106088, 38.7859564), (-9.1058892, 38.7860007), (-9.1056116, 38.7860355),
    (-9.1052778, 38.786065), (-9.1046271, 38.7861026), (-9.1025872, 38.7862999),
    (-9.1010854, 38.7864176), (-9.0999308, 38.7865112), (-9.0983904, 38.7866451),
    (-9.0980913, 38.7866655), (-9.097812, 38.7866814), (-9.0974266, 38.7866996),
    (-9.0971179, 38.7867075), (-9.0967209, 38.7867091), (-9.0963208, 38.7867039),
    (-9.0955307, 38.7866662), (-9.0949922, 38.7866241), (-9.0944036, 38.7865657),
    (-9.0928656, 38.7863924), (-9.0904731, 38.7861161), (-9.0857871, 38.7855813),
    (-9.0831341, 38.7852815), (-9.0824047, 38.785196), (-9.0819801, 38.7851466),
    (-9.0815738, 38.7850893), (-9.0806573, 38.7849773), (-9.0799426, 38.7848713),
    (-9.0792255, 38.7847523), (-9.0785175, 38.7846175), (-9.0778139, 38.7844698),
    (-9.0772957, 38.7843521), (-9.0767914, 38.784229), (-9.0763812, 38.7841222),
    (-9.0759768, 38.7840134), (-9.0751714, 38.7837782), (-9.0746573, 38.7836169),
    (-9.0741547, 38.7834501), (-9.0734831, 38.7832137), (-9.0730002, 38.7830334),
    (-9.0725377, 38.7828531), (-9.0721393, 38.7826917), (-9.0717493, 38.7825255),
    (-9.0713907, 38.7823689), (-9.0710402, 38.7822103), (-9.0705564, 38.7819824),
    (-9.0700981, 38.7817572), (-9.0697772, 38.7815946), (-9.0694582, 38.7814264),
    (-9.0688342, 38.7810866), (-9.0684997, 38.780895), (-9.0681655, 38.7806981),
    (-9.0678225, 38.7804902), (-9.0674818, 38.7802773), (-9.0671346, 38.7800525),
    (-9.0667882, 38.7798212), (-9.066119, 38.779356), (-9.0654402, 38.7788645),
    (-9.0647703, 38.7783687), (-9.0642042, 38.7779482), (-9.063892, 38.7777157),
    (-9.0636018, 38.7774869), (-9.0586456, 38.7738131), (-9.0537142, 38.7701421),
    (-9.0534009, 38.7699094), (-9.0531083, 38.7696799), (-9.0432204, 38.7623378),
    (-9.0426174, 38.7618771), (-9.0399622, 38.7599132), (-9.0268131, 38.7501235),
    (-9.0262114, 38.7496625), (-9.0105196, 38.7379875), (-9.0099128, 38.7375382),
    (-9.0092516, 38.7370509), (-9.0087924, 38.7367431), (-9.0080935, 38.7362682),
    (-9.0074476, 38.7358387), (-9.00681, 38.7354339), (-9.0059815, 38.7349207),
    (-9.0051394, 38.7344175), (-9.0045318, 38.7340665), (-9.0039203, 38.7337258),
    (-9.0030648, 38.7332635), (-9.001962, 38.7326853), (-9.000966, 38.7321964),
    (-8.9977829, 38.7307482), (-8.9943812, 38.7292662), (-8.993235, 38.7287709),
    (-8.9911986, 38.7278843),
]

OSM_BRIDGE = "way/917157032"
OSM_MAIN = "way/405372510"
EARTH_R = 6_371_000.0

# The sections' lengths (m), from the north end: 488 + 672 + 826 + 6 531 + 3 825 = 12 342.
NORTH_END, EXPO_END, MAIN_END, CENTRAL_END, SOUTH_END = 488.0, 1160.0, 1986.0, 8517.0, 12342.0
PYLON_N, PYLON_S = 1363.0, 1783.0                 # 203 m from the main bridge's ends, 420 m apart
CHANNELS = (2480.0, 7468.0)                        # the Barcas and Samora channels' crossings, OSM; the 130 m spans
CHANNEL_SPAN = 130.0


def _along_metric(a, b):
    lat = math.radians((a[1] + b[1]) / 2)
    return math.hypot((b[0] - a[0]) * K * math.cos(lat), (b[1] - a[1]) * K)


def _smoothed():
    """The middle line with its corners cut three times (ends kept): the outline's nodes are surveyed
    points, not a design curve."""
    pts = list(CENTRE)
    for _ in range(3):
        cut = [pts[0]]
        for a, c in zip(pts, pts[1:]):
            cut.append((0.75 * a[0] + 0.25 * c[0], 0.75 * a[1] + 0.25 * c[1]))
            cut.append((0.25 * a[0] + 0.75 * c[0], 0.25 * a[1] + 0.75 * c[1]))
        cut.append(pts[-1])
        pts = cut
    return pts


AXIS = _smoothed()
ALONG = [0.0]
for _a, _c in zip(AXIS, AXIS[1:]):
    ALONG.append(ALONG[-1] + _along_metric(_a, _c))
LINE_LENGTH = ALONG[-1]


def axis_ll(t):
    """(longitude, latitude) of the line t metres from its north-west end."""
    t = min(max(t, 0.0), LINE_LENGTH)
    i = max(1, min(len(AXIS) - 1, bisect.bisect_left(ALONG, t)))
    seg = ALONG[i] - ALONG[i - 1]
    u = (t - ALONG[i - 1]) / seg if seg > 0 else 0.0
    (x0, y0), (x1, y1) = AXIS[i - 1], AXIS[i]
    return x0 + (x1 - x0) * u, y0 + (y1 - y0) * u


# -----------------------------------------------------------------------------
# The vertical profile: one curve for the whole bridge, running surface above sea level
# -----------------------------------------------------------------------------

CREST, CREST_R = 52.71, 40_000.0                   # the road in the middle of the main span and its vertical curve's radius
GRADE, SAG_R, LOW = 0.028, 30_000.0, 14.0          # the fall south of the Barcas channel, the curve out of it and the level there


def _profile_nodes():
    # 40 m at the north abutment, the ground on the Sacavem hill (#991). Over the main bridge one vertical curve, its
    # crest in the middle of the main span, which goes on over the Barcas channel until the road falls at GRADE; then a
    # straight grade and the curve out of it to LOW, the Central viaduct's level (#1705). A Hermite piece between two
    # points of a parabola with their slopes is that parabola.
    crest_t = (PYLON_N + PYLON_S) / 2
    north = EXPO_END - crest_t
    down = crest_t + GRADE * CREST_R                   # where the crest's curve ends
    down_y = CREST - GRADE ** 2 * CREST_R / 2
    flat = down + (down_y - LOW) / GRADE + GRADE * SAG_R / 2       # where the road is level again
    nodes = [(0.0, 40.0, 0.0), (EXPO_END, CREST - north ** 2 / (2 * CREST_R), -north / CREST_R), (crest_t, CREST, 0.0),
             (down, down_y, -GRADE), (flat - GRADE * SAG_R, LOW + GRADE ** 2 * SAG_R / 2, -GRADE), (flat, LOW, 0.0)]
    lo, hi = CHANNELS[1] - CHANNEL_SPAN / 2, CHANNELS[1] + CHANNEL_SPAN / 2
    nodes += [(lo - 700.0, LOW, 0.0), (lo, 30.0, 0.0), (hi, 30.0, 0.0), (hi + 700.0, LOW, 0.0)]
    nodes += [(9400.0, LOW, 0.0), (SOUTH_END, 9.0, 0.0)]
    return nodes


PROFILE = _profile_nodes()
_PT = [p[0] for p in PROFILE]


def level(t):
    """The running surface's height above sea level at chainage t: cubic Hermite pieces between the nodes."""
    t = min(max(t, 0.0), SOUTH_END)
    i = max(1, min(len(PROFILE) - 1, bisect.bisect_left(_PT, t)))
    (t0, y0, m0), (t1, y1, m1) = PROFILE[i - 1], PROFILE[i]
    h = t1 - t0
    u = (t - t0) / h
    return ((2 * u ** 3 - 3 * u ** 2 + 1) * y0 + (u ** 3 - 2 * u ** 2 + u) * h * m0
            + (-2 * u ** 3 + 3 * u ** 2) * y1 + (u ** 3 - u ** 2) * h * m1)


# -----------------------------------------------------------------------------
# The spans
# -----------------------------------------------------------------------------

def _central_piers():
    nodes = [MAIN_END, CHANNELS[0] - CHANNEL_SPAN / 2, CHANNELS[0] + CHANNEL_SPAN / 2,
             CHANNELS[1] - CHANNEL_SPAN / 2, CHANNELS[1] + CHANNEL_SPAN / 2, CENTRAL_END]
    counts = [5, 1, 61, 1, 12]                       # 80 spans, two of them the 130 m ones
    piers = [nodes[0]]
    for a, b, n in zip(nodes, nodes[1:], counts):
        piers += [a + (b - a) * k / n for k in range(1, n + 1)]
    return piers


CENTRAL_PIERS = _central_piers()


def _nearest(values, target):
    return min(values, key=lambda v: abs(v - target))


CUT_1 = _nearest(CENTRAL_PIERS, MAIN_END + (CENTRAL_END - MAIN_END) / 3)
CUT_2 = _nearest(CENTRAL_PIERS, MAIN_END + 2 * (CENTRAL_END - MAIN_END) / 3)
SOUTH_CUT = CENTRAL_END + 45.0 * 42               # 10 407: the 42nd of the South viaduct's 45 m spans


def _every(a, b, n):
    return [a + (b - a) * k / n for k in range(n + 1)]


NORTH_PIERS = _every(0.0, NORTH_END, 11)           # 11 spans
EXPO_PIERS = _every(NORTH_END, EXPO_END, 12)       # 12 spans
SOUTH_PIERS = [CENTRAL_END + 45.0 * k for k in range(86)]   # 85 spans of 45 m

# Each piece: id suffix, name, real name, chainage range, kind, spans' piers, the girder's depth (m), the pier's style.
VIADUCT = dict(deck_w=14.2, gap=0.8)
BOX = ((7.9, 7.4, 5.6),)                          # one box under the middle of each deck
# girders: under each deck, how far its middle is from the bridge's axis, its width at the top and at the bottom.
STYLES = {
    "north": dict(depth=2.8, girders=BOX, col=(2.0, 3.0), cap=(2.0, 7.0), foot=(5.0, 8.0)),
    "expo": dict(depth=3.4, girders=BOX, col=(2.2, 3.2), cap=(2.2, 7.2), foot=(5.5, 8.5)),
    "central": dict(depth=4.2, girders=BOX, col=(2.4, 3.4), cap=(2.4, 7.2), foot=(8.0, 28.0), foot_top=3.2),   # one cap a pair
    # The South viaduct (#1705): in every line four round columns, each its own pile, under one crosshead (along, across, high).
    "south": dict(depth=2.6, girders=((4.25, 2.4, 1.7), (11.7, 2.4, 1.7)), head=(2.2, 27.4, 2.2)),
}
SOUTH_WET = 15                                    # its first lines, on the 60 piles of 2 m bored from the river; 1.8 m beyond


def south_column(p):
    """The radius of the South viaduct's columns in the line at chainage p."""
    return 1.0 if round((p - CENTRAL_END) / 45.0) < SOUTH_WET else 0.9


# The main bridge's pier lines (#1705): 72 and 70.6 m out from each pylon and then the end, 62 m on by the drawing
# (60.4 m here: its spans add up to 204.6 m, the section's length gives each side 203 m).
SIDE_PIERS = [EXPO_END, PYLON_N - 72.0 - 70.6, PYLON_N - 72.0, PYLON_S + 72.0, PYLON_S + 72.0 + 70.6, MAIN_END]

PIECES = [
    dict(key="north", id="ponte-vasco-da-gama-viaduto-norte", name="Vasco da Gama Bridge, North Viaduct",
         real="Ponte Vasco da Gama, Viaduto Norte", t0=0.0, t1=NORTH_END, kind="north", piers=NORTH_PIERS, speed=90,
         text="The Sacavem end of the Vasco da Gama Bridge: the 488 m North viaduct, 11 spans of 44 m on ten pairs of piers, "
              "where the A12 rises from the Lisbon side towards the Expo viaduct. Two decks side by side, three lanes each way."),
    dict(key="expo", id="ponte-vasco-da-gama-viaduto-expo", name="Vasco da Gama Bridge, Expo Viaduct",
         real="Ponte Vasco da Gama, Viaduto Expo", t0=NORTH_END, t1=EXPO_END, kind="expo", piers=EXPO_PIERS,
         text="The 672 m Expo viaduct of the Vasco da Gama Bridge, 12 spans of 56 m of precast concrete segments on tall pairs of piers, "
              "climbing from the Parque das Nacoes shore to the main bridge."),
    dict(key="main", id="ponte-vasco-da-gama-ponte-principal", name="Vasco da Gama Bridge, Main Bridge",
         real="Ponte Vasco da Gama, Ponte Principal", t0=EXPO_END, t1=MAIN_END, kind="main",
         piers=SIDE_PIERS,
         text="The cable-stayed main bridge of the Vasco da Gama Bridge over the Tagus's navigation channel: 826 m, a 420 m main span between "
              "two H-shaped pylons 147 m high and a 203 m side span at each end on three lines of piers, the road 52 m up to leave ships 47 m at high tide. The A12 crosses it in three lanes "
              "each way, 120 km/h."),
    dict(key="central-1", id="ponte-vasco-da-gama-viaduto-central-1", name="Vasco da Gama Bridge, Central Viaduct (north)",
         real="Ponte Vasco da Gama, Viaduto Central (norte)", t0=MAIN_END, t1=CUT_1, kind="central", piers=CENTRAL_PIERS,
         text="The first third of the 6.5 km Central viaduct of the Vasco da Gama Bridge, a low concrete causeway of 80 m spans over the "
              "shallows of the Tagus: from 50 m at the main bridge the road comes down over the 130 m span of the Barcas channel to 14 m above the water."),
    dict(key="central-2", id="ponte-vasco-da-gama-viaduto-central-2", name="Vasco da Gama Bridge, Central Viaduct (middle)",
         real="Ponte Vasco da Gama, Viaduto Central (meio)", t0=CUT_1, t1=CUT_2, kind="central", piers=CENTRAL_PIERS,
         text="The middle third of the 6.5 km Central viaduct of the Vasco da Gama Bridge: precast double units on pairs of piers, "
              "14 m above the water, straight on the line the bridge keeps for most of its length."),
    dict(key="central-3", id="ponte-vasco-da-gama-viaduto-central-3", name="Vasco da Gama Bridge, Central Viaduct (south)",
         real="Ponte Vasco da Gama, Viaduto Central (sul)", t0=CUT_2, t1=CENTRAL_END, kind="central", piers=CENTRAL_PIERS,
         text="The last third of the 6.5 km Central viaduct of the Vasco da Gama Bridge, rising to 30 m over the 130 m span of the Samora "
              "channel before the South viaduct."),
    dict(key="south-1", id="ponte-vasco-da-gama-viaduto-sul-1", name="Vasco da Gama Bridge, South Viaduct (north)",
         real="Ponte Vasco da Gama, Viaduto Sul (norte)", t0=CENTRAL_END, t1=SOUTH_CUT, kind="south", piers=SOUTH_PIERS,
         text="The first half of the 3.8 km South viaduct of the Vasco da Gama Bridge towards Montijo: twin decks cast in place, "
              "45 m spans, four round columns in every line."),
    dict(key="south-2", id="ponte-vasco-da-gama-viaduto-sul-2", name="Vasco da Gama Bridge, South Viaduct (south)",
         real="Ponte Vasco da Gama, Viaduto Sul (sul)", t0=SOUTH_CUT, t1=SOUTH_END, kind="south", piers=SOUTH_PIERS,
         text="The south half of the South viaduct of the Vasco da Gama Bridge, bending south over the Alcochete marshes to land at Montijo, "
              "the end of the 17 km crossing."),
]
DESCRIPTION_TAIL = " One piece of the bridge's eight, placed where it stands so that its deck meets its neighbours'."


# -----------------------------------------------------------------------------
# A piece's frame: the line's offsets from the piece's origin, turned by its heading
# -----------------------------------------------------------------------------

class Frame:
    def __init__(self, t0, t1):
        self.t0, self.t1 = t0, t1
        lon, lat = axis_ll((t0 + t1) / 2)
        self.lon, self.lat = round(lon, 7), round(lat, 7)
        self.cos = math.cos(math.radians(self.lat))
        a, b = self.local(t0), self.local(t1)
        self.heading = round(math.degrees(math.atan2(b[0] - a[0], b[1] - a[1])) % 360.0, 2)
        h = math.radians(self.heading)
        self.sh, self.ch = math.sin(h), math.cos(h)
        self.chord = math.hypot(b[0] - a[0], b[1] - a[1])
        # The origin goes to the middle of the piece's footprint, as the game's placement check asks: a bent piece's
        # chord middle is up to 100 m off the middle of the box round it. Move it there (the heading stays the chord's).
        pts = [self.local(t0 + (t1 - t0) * k / 60) for k in range(61)]
        xs = [e * self.ch - n * self.sh for e, n in pts]
        zs = [e * self.sh + n * self.ch for e, n in pts]
        cx, cz = (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2
        east, north = cx * self.ch + cz * self.sh, -cx * self.sh + cz * self.ch
        self.lon = round(self.lon + east / (K * self.cos), 7)
        self.lat = round(self.lat + north / K, 7)
        self.cos = math.cos(math.radians(self.lat))

    def local(self, t):
        lon, lat = axis_ll(t)
        return (lon - self.lon) * K * self.cos, (lat - self.lat) * K

    def tangent(self, t):
        a, b = self.local(t - 0.5), self.local(t + 0.5)
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        return (b[0] - a[0]) / d, (b[1] - a[1]) / d

    def at(self, t, off=0.0, along=0.0):
        """Model (x, z) of the point off metres to the right of the line at t and along metres on from it."""
        e, n = self.local(t)
        te, tn = self.tangent(t)
        e += off * tn + along * te
        n += -off * te + along * tn
        return e * self.ch - n * self.sh, e * self.sh + n * self.ch

    def dir(self, t):
        """The line's unit direction at t in model (x, z)."""
        te, tn = self.tangent(t)
        return te * self.ch - tn * self.sh, te * self.sh + tn * self.ch

    def sagitta(self):
        """How far the line leaves the chord, metres."""
        a, b = self.local(self.t0), self.local(self.t1)
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        worst = 0.0
        for k in range(1, 40):
            p = self.local(self.t0 + (self.t1 - self.t0) * k / 40)
            worst = max(worst, abs((p[0] - a[0]) * (b[1] - a[1]) - (p[1] - a[1]) * (b[0] - a[0])) / L)
        return worst


# The carriageway's cross-section, metres from the bridge's axis (issue #946): the central barrier's face, the strip
# beside it, the three lanes and the hard shoulder to the outer parapet's face. The same on every piece and in the
# deck's road preset, core.motorway-viaduct, so the lanes cars drive in are the painted ones.
BARRIER, STRIP, LANE, SHOULDER = 1.3, 0.5, 3.5, 2.2
LANE_EDGES = [BARRIER + STRIP + LANE * k for k in range(4)]      # 1.8, 5.3, 8.8, 12.3
OUTER = LANE_EDGES[-1] + SHOULDER                                   # 14.5: the outer parapet's face
LINE_W, EDGE_W = 0.15, 0.2                                          # a lane line, an edge line
DASH, DASH_EVERY = 6.0, 18.0
# How far each piece but the first reaches back under the one before it (issue #945): a flat map of a real place
# cannot hold rigid pieces end to end exactly (its longitudes are scaled by each point's own latitude), so on a map
# centred some kilometres away the joins open by up to 1.5 m along the deck. The sleeve, 2 cm inside the piece's
# own section, stays hidden where the pieces meet and fills the joint where they do not. Its road and lines are at the
# running surface's own height (issue #979): a centimetre lower, a join open by a centimetre or two showed the step down
# and back up as a faint line across the carriageway; level with it, the two coplanar asphalts are one colour.
SLEEVE, INSET = 1.5, 0.02


def spans_between(breaks, step):
    """Chainages through the breaks, no two further apart than step."""
    out = [breaks[0]]
    for a, b in zip(breaks, breaks[1:]):
        n = max(1, math.ceil((b - a) / step - 1e-9))
        out += [a + (b - a) * k / n for k in range(1, n + 1)]
    return out


def sweep(m, mat, fr, ts, section, sides=None):
    """A prism along the line: section(t) gives its corners as (offset, height), in order round the
    section; one quad per side between consecutive chainages, and a cap at each end."""
    rings = []
    for t in ts:
        ring = []
        for o, y in section(t):
            x, z = fr.at(t, o)
            ring.append((x, y, z))
        rings.append(ring)
    k = len(rings[0])
    sides = range(k) if sides is None else sides
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        pts = a + b
        centre = tuple(sum(p[c] for p in pts) / len(pts) for c in range(3))
        for j in sides:
            m.face(mat, [a[j], a[(j + 1) % k], b[(j + 1) % k], b[j]], centre)
        if i == 0:
            m.face(mat, a, centre)
        if i == len(rings) - 2:
            m.face(mat, b, centre)


def strip(m, mat, fr, ts, o0, o1, y):
    """A flat band, o0 to o1 across, at height y(t) over the line: a road surface or a marking."""
    for ta, tb in zip(ts, ts[1:]):
        pts = []
        for t, o in ((ta, o0), (ta, o1), (tb, o1), (tb, o0)):
            x, z = fr.at(t, o)
            pts.append((x, y(t), z))
        centre = (sum(p[0] for p in pts) / 4, sum(p[1] for p in pts) / 4 - 1.0, sum(p[2] for p in pts) / 4)
        m.face(mat, pts, centre)


def road(m, fr, ts, o0, o1, y, under=0.08):
    """A carriageway's surface, o0 to o1 across at y(t) (strip), closed at both ends down to the deck slab's top,
    `under` metres below it (issue #979). The surface is a sheet over a hollow as deep as that; where a join between
    two pieces opens a little, the hollow showed at the next piece's start through the centimetre between its road
    and the sleeve's, then a centimetre lower, as a faint light line across the carriageway (the slab's concrete
    beneath). The sleeve's road is now level with it (SLEEVE), and the walls stay for a join that opens wider."""
    strip(m, "asphalt", fr, ts, o0, o1, y)
    for t, back in ((ts[0], 1.0), (ts[-1], -1.0)):
        pts = []
        for o, dy in ((o0, -under), (o1, -under), (o1, 0.0), (o0, 0.0)):
            x, z = fr.at(t, o)
            pts.append((x, y(t) + dy, z))
        cx, cz = fr.at(t, (o0 + o1) / 2, back)
        m.face("asphalt", pts, (cx, y(t) - under / 2, cz))      # facing out of the piece


def inset(section, d=INSET):
    """The same section d metres inside itself: each corner moved towards the middle across and in height."""
    def inner(t):
        pts = section(t)
        oc, yc = sum(o for o, _ in pts) / len(pts), sum(y for _, y in pts) / len(pts)
        return [(o + math.copysign(d, oc - o), y + math.copysign(d, yc - y)) for o, y in pts]
    return inner


def sleeve(piece):
    """The chainages of the piece's sleeve back under the piece before it, or None for the first piece."""
    return [piece["t0"] - SLEEVE, piece["t0"]] if piece["t0"] > 0 else None


def markings(m, fr, ts, t0, t1, lift=0.02, dashed=True):
    """The carriageways' lines between t0 and t1 (ts their chainages), lift above the running surface. A dash that
    starts before t0 is drawn from t0 on, so one across a join is drawn on both sides of it (issue #979)."""
    y = lambda t: level(t) + lift
    for s in (-1, 1):
        a, b = LANE_EDGES[0], LANE_EDGES[-1]
        strip(m, "paint_white", fr, ts, s * (a - EDGE_W), s * a, y)          # by the central barrier
        strip(m, "paint_white", fr, ts, s * b, s * (b + EDGE_W), y)          # before the hard shoulder
        if not dashed:
            continue
        for o in LANE_EDGES[1:-1]:
            k = math.floor((t0 - DASH) / DASH_EVERY + 1e-9) + 1
            while k * DASH_EVERY < t1 - 1e-6:
                da, db = max(k * DASH_EVERY, t0), min(k * DASH_EVERY + DASH, t1)
                strip(m, "paint_white", fr, [da, db], s * (o - LINE_W / 2), s * (o + LINE_W / 2), y)
                k += 1


def block(m, mat, fr, t, off, along0, across0, y0, along1, across1, y1):
    """A square-ish column at chainage t, off to the right of the line, turned with the line: along x across at
    the foot (y0) and along x across at the top (y1)."""
    pts = []
    for y, al, ac in ((y0, along0, across0), (y1, along1, across1)):
        for sa, sc in ((-1, -1), (-1, 1), (1, 1), (1, -1)):
            x, z = fr.at(t, off + sc * ac / 2, sa * al / 2)
            pts.append((x, y, z))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# -----------------------------------------------------------------------------
# Models
# -----------------------------------------------------------------------------

def depth_at(piece, t):
    """The girder's depth under the running surface at t: constant, but haunched to 6.8 m at the piers of the 130 m spans,
    on both sides of them."""
    base = STYLES[piece["kind"]]["depth"] if piece["kind"] in STYLES else 2.6
    if piece["kind"] == "central":
        for c in CHANNELS:
            lo, hi = c - CHANNEL_SPAN / 2, c + CHANNEL_SPAN / 2
            if lo <= t <= hi:
                u = (t - lo) / (hi - lo)
                return base + 2.6 * (2 * u - 1) ** 2
            out = min(abs(t - lo), abs(t - hi)) / (CHANNEL_SPAN / 2)
            if out < 1.0:
                return base + 2.6 * (1 - out) ** 2
    return base


def viaduct_model(m, fr, piece):
    st = STYLES[piece["kind"]]
    v = VIADUCT
    t0, t1 = piece["t0"], piece["t1"]
    inside = [p for p in piece["piers"] if t0 - 1e-6 <= p <= t1 + 1e-6]
    ts = spans_between([t0] + [p for p in inside if t0 + 1e-6 < p < t1 - 1e-6] + [t1], 25.0)
    g = v["gap"]
    wide = g + v["deck_w"]
    mid = g + v["deck_w"] / 2
    for s in (-1, 1):
        def slab(t, s=s):
            y = level(t)
            return [(s * g, y - 0.53), (s * wide, y - 0.53), (s * wide, y - 0.08), (s * g, y - 0.08)]

        def girder(c, top, bottom, s=s):
            def box(t):
                y = level(t)
                d = depth_at(piece, t)
                return [(s * (c - top / 2), y - 0.53), (s * (c + top / 2), y - 0.53),
                        (s * (c + bottom / 2), y - d), (s * (c - bottom / 2), y - d)]
            return box

        def inner(t, s=s):
            y = level(t)
            return [(s * g, y - 0.08), (s * (g + 0.5), y - 0.08), (s * (g + 0.5), y + 0.9), (s * g, y + 0.9)]

        def outer(t, s=s):
            y = level(t)
            return [(s * (wide - 0.5), y - 0.08), (s * wide, y - 0.08), (s * wide, y + 1.0), (s * (wide - 0.5), y + 1.0)]

        sweep(m, "concrete_light", fr, ts, slab)
        for one in st["girders"]:
            sweep(m, "concrete_light", fr, ts, girder(*one), sides=[1, 2, 3])
        sweep(m, "concrete", fr, ts, inner, sides=[1, 2, 3])
        sweep(m, "concrete", fr, ts, outer, sides=[1, 2, 3])
        road(m, fr, ts, s * (g + 0.5), s * (wide - 0.5), level)
        sl = sleeve(piece)
        if sl:
            sweep(m, "concrete_light", fr, sl, inset(slab))
            for one in st["girders"]:
                sweep(m, "concrete_light", fr, sl, inset(girder(*one)), sides=[1, 2, 3])
            sweep(m, "concrete", fr, sl, inset(inner), sides=[1, 2, 3])
            sweep(m, "concrete", fr, sl, inset(outer), sides=[1, 2, 3])
            strip(m, "asphalt", fr, sl, s * (g + 0.5 + INSET), s * (wide - 0.5 - INSET), level)
    markings(m, fr, ts, t0, t1)
    if sleeve(piece):
        markings(m, fr, sleeve(piece), t0 - SLEEVE, t0)
    for p in inside:
        top = level(p) - depth_at(piece, p)
        if "head" in st:                                      # the South viaduct's round columns under one crosshead
            along, across, high = st["head"]
            block(m, "concrete", fr, p, 0.0, along, across, top - high, along, across, top)
            for s in (-1, 1):
                for c, _, _ in st["girders"]:
                    x, z = fr.at(p, s * c)
                    m.frustum("concrete", x, z, south_column(p), south_column(p), -3.0, top - high, seg=10)
            continue
        for s in (-1, 1):
            off = s * mid
            cap_h = 1.4
            block(m, "concrete", fr, p, off, st["col"][0], st["col"][1], -1.0, st["col"][0], st["col"][1], top - cap_h)
            block(m, "concrete", fr, p, off, st["cap"][0], st["col"][1], top - cap_h, st["cap"][0], st["cap"][1], top)
            if "foot_top" not in st:
                block(m, "concrete_dark", fr, p, off, st["foot"][0], st["foot"][1], -3.0, st["foot"][0], st["foot"][1], 1.0)
        if "foot_top" in st:                                  # the Central viaduct's one cap under both
            block(m, "concrete_dark", fr, p, 0.0, st["foot"][0], st["foot"][1], -3.0, st["foot"][0], st["foot"][1], st["foot_top"])


# A pylon (#1705): each leg upright from its top (its inner edge `slant` lower) down to `knee`, its middle leg_x from the axis,
# then splayed out to foot_x at the top of the wall between the feet; leg_top and leg_foot: its size along the bridge and across
# it. wall: half its length without its two pointed ends and with them, its width along the bridge and at the points, its top.
# cap: along, across, bottom, top. strut: the cross beam's thickness, its top, its underside in the middle and at the legs.
MAIN = dict(top=147.45, slant=4.0, knee=86.0, leg_x=14.6, foot_x=25.5, leg_top=(5.9, 4.6), leg_foot=(11.5, 9.0),
            wall=(31.0, 39.5, 12.0, 4.0, 8.5), cap=(20.0, 81.0, -5.5, -2.5), strut=(4.5, 91.5, 84.5, 80.5),
            stays=24, stay_gap=8.835, stay_first=3.05, stay_low=94.0, stay_top=142.0, beam_depth=2.6,
            pier=5.0, pier_x=8.0, pier_cap=(10.0, 28.2, 3.3))


def hull6(m, mat, fr, t, first, second, faces=(0, 1, 2, 3, 4, 5)):
    """A six-sided solid at chainage t between two ends, each four corners (off, along, y) in order round it. faces: which of
    the first end, the second one and the four sides are drawn."""
    pts = []
    for off, along, y in first + second:
        x, z = fr.at(t, off, along)
        pts.append((x, y, z))
    every = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    m.solid(mat, pts, [every[k] for k in faces])


def leg_at(y):
    """A pylon leg at height y: its middle's distance from the axis, its size along the bridge and across it."""
    b = MAIN
    u = min(max((b["knee"] - y) / (b["knee"] - b["wall"][4]), 0.0), 1.0)
    return (b["leg_x"] + (b["foot_x"] - b["leg_x"]) * u,
            b["leg_top"][0] + (b["leg_foot"][0] - b["leg_top"][0]) * u,
            b["leg_top"][1] + (b["leg_foot"][1] - b["leg_top"][1]) * u)


def pylon(m, fr, tp):
    """One pylon: pile cap, the pointed wall between the feet, the two legs and the cross beam over the road."""
    b = MAIN

    def ring(s, y, y_in=None):
        c, al, ac = leg_at(y)
        y_in = y if y_in is None else y_in
        return [(s * (c - ac / 2), -al / 2, y_in), (s * (c + ac / 2), -al / 2, y),
                (s * (c + ac / 2), al / 2, y), (s * (c - ac / 2), al / 2, y_in)]

    along, across, y0, y1 = b["cap"]
    block(m, "concrete_dark", fr, tp, 0.0, along, across, y0, along, across, y1)
    half, tip, thick, tip_w, high = b["wall"]
    block(m, "concrete_light", fr, tp, 0.0, thick, 2 * half, y1, thick, 2 * half, high)
    for s in (-1, 1):
        hull6(m, "concrete_light", fr, tp,
              [(s * half, -thick / 2, y1), (s * half, thick / 2, y1), (s * half, thick / 2, high), (s * half, -thick / 2, high)],
              [(s * tip, -tip_w / 2, y1), (s * tip, tip_w / 2, y1), (s * tip, tip_w / 2, 0.5), (s * tip, -tip_w / 2, 0.5)], (1, 2, 3, 4, 5))
        hull6(m, "concrete_light", fr, tp, ring(s, high), ring(s, b["knee"]), (2, 3, 4, 5))
        hull6(m, "concrete_light", fr, tp, ring(s, b["knee"]), ring(s, b["top"], b["top"] - b["slant"]), (1, 2, 3, 4, 5))
    thick, top, low, low_leg = b["strut"]
    c, _, ac = leg_at(low_leg)
    end = c - ac / 2 + 0.3                                    # just inside the legs

    def cut(x, h):
        return [(x, -thick / 2, h), (x, thick / 2, h), (x, thick / 2, top), (x, -thick / 2, top)]

    for x0, h0, x1, h1 in ((-end, low_leg, -6.0, low), (-6.0, low, 6.0, low), (6.0, low, end, low_leg)):
        hull6(m, "concrete_light", fr, tp, cut(x0, h0), cut(x1, h1), (2, 3, 4, 5))


def main_model(m, fr, piece, lights):
    t0, t1 = piece["t0"], piece["t1"]
    b = MAIN
    ts = spans_between([t0, t1], 20.65)

    def slab(t):
        y = level(t)
        return [(-15.0, y - 0.58), (15.0, y - 0.58), (15.0, y - 0.08), (-15.0, y - 0.08)]

    sweep(m, "concrete_light", fr, ts, slab)
    for s in (-1, 1):
        def beam(t, s=s):
            y = level(t)
            return [(s * 12.6, y - 0.58), (s * 15.0, y - 0.58), (s * 15.0, y - b["beam_depth"]), (s * 12.6, y - b["beam_depth"])]

        sweep(m, "concrete_light", fr, ts, beam, sides=[1, 2, 3])
    road(m, fr, ts, -14.5, -0.45, level)
    road(m, fr, ts, 0.45, 14.5, level)
    markings(m, fr, ts, t0, t1)

    def median(t):
        y = level(t)
        return [(-0.45, y - 0.08), (0.45, y - 0.08), (0.45, y + 0.9), (-0.45, y + 0.9)]

    sweep(m, "concrete", fr, ts, median, sides=[1, 2, 3])
    for s in (-1, 1):
        def parapet(t, s=s):
            y = level(t)
            return [(s * 14.5, y - 0.08), (s * 15.0, y - 0.08), (s * 15.0, y + 1.0), (s * 14.5, y + 1.0)]

        sweep(m, "concrete", fr, ts, parapet, sides=[1, 2, 3])
    sl = sleeve(piece)
    if sl:
        sweep(m, "concrete_light", fr, sl, inset(slab))
        sweep(m, "concrete", fr, sl, inset(median), sides=[1, 2, 3])
        for s in (-1, 1):
            sweep(m, "concrete_light", fr, sl, inset(lambda t, s=s: [(s * 12.6, level(t) - 0.58), (s * 15.0, level(t) - 0.58),
                                                                    (s * 15.0, level(t) - b["beam_depth"]), (s * 12.6, level(t) - b["beam_depth"])]),
                  sides=[1, 2, 3])
            sweep(m, "concrete", fr, sl, inset(lambda t, s=s: [(s * 14.5, level(t) - 0.08), (s * 15.0, level(t) - 0.08),
                                                             (s * 15.0, level(t) + 1.0), (s * 14.5, level(t) + 1.0)]), sides=[1, 2, 3])
            strip(m, "asphalt", fr, sl, s * (0.45 + INSET), s * (14.5 - INSET), level)
        markings(m, fr, sl, t0 - SLEEVE, t0)
    # The steel cross beams under the slab, every 4.2 m: 826 / 4.2 = 197.
    n = round((t1 - t0) / 4.2)
    for k in range(n):
        tc = t0 + (t1 - t0) * (k + 0.5) / n

        def cross(t):
            y = level(t)
            return [(-12.6, y - 0.58), (12.6, y - 0.58), (12.6, y - 2.1), (-12.6, y - 2.1)]

        sweep(m, "paint_grey", fr, [tc - 0.3, tc + 0.3], cross, sides=[1, 2, 3])
    # The side spans' pier lines, the end ones among them: two shafts on one pile cap, under a cross beam between the edge beams.
    for p in piece["piers"]:
        y = level(p) - b["beam_depth"]
        along, across, cap_top = b["pier_cap"]
        block(m, "concrete_dark", fr, p, 0.0, along, across, -3.0, along, across, cap_top)
        for s in (-1, 1):
            block(m, "concrete", fr, p, s * b["pier_x"], b["pier"], b["pier"], cap_top, b["pier"], b["pier"], y)
        block(m, "concrete_light", fr, p, 0.0, 3.0, 25.2, y, 3.0, 25.2, level(p) - 0.58)
    # The pylons and their stays.
    for tp in (PYLON_N, PYLON_S):
        pylon(m, fr, tp)
        for s in (-1, 1):
            x, z = fr.at(tp, s * (b["leg_x"] + b["leg_top"][1] / 2 - 0.5))      # on the slanted top's higher, outer edge
            lights.append(("beacon", x, b["top"] + 0.6, z))
            for d in (-1, 1):
                for i in range(b["stays"]):
                    # The last one towards the bank is held over the end pier.
                    ta = min(max(tp + d * (b["stay_first"] + b["stay_gap"] * i), t0 + 0.6), t1 - 0.6)
                    ya = b["stay_low"] + (b["stay_top"] - b["stay_low"]) * i / (b["stays"] - 1)
                    px, pz = fr.at(tp, s * b["leg_x"], d * (b["leg_top"][0] / 2 - 0.2))
                    dx, dz = fr.at(ta, s * 13.8)
                    m.beam("paint_white", (px, ya, pz), (dx, level(ta) - 0.4, dz), 0.3)


# -----------------------------------------------------------------------------
# The decks and the clearance
# -----------------------------------------------------------------------------

def deck_line(fr, piece):
    """[x, y, z] of the running surface's middle, every 50 m or so, in the model's axes (x negated: the glTF's)."""
    n = max(2, math.ceil((piece["t1"] - piece["t0"]) / 50.0))
    pts = []
    for k in range(n + 1):
        t = piece["t0"] + (piece["t1"] - piece["t0"]) * k / n
        x, z = fr.at(t)
        pts.append((-x + 0.0, level(t), z))
    return pts


def clearance(fr, piece, rows):
    t0, t1 = piece["t0"], piece["t1"]
    solids = []

    def add(t, off, along, across, top):
        x, z = fr.at(t, off)
        dx, dz = fr.dir(t)                           # along the line; across is its right: (dz, -dx)
        hx = abs(dz) * across / 2 + abs(dx) * along / 2
        hz = abs(dx) * across / 2 + abs(dz) * along / 2
        solids.append((-x + 0.0, z, hx, hz, top))

    if piece["kind"] == "main":
        b = MAIN
        for tp in (PYLON_N, PYLON_S):
            # The wall between the feet to its points; then each leg, from its foot's outer face to its inner one at the road.
            add(tp, 0.0, b["wall"][2], 2 * b["wall"][1], b["wall"][4])
            c, _, ac = leg_at(level(tp))
            inner, outer = c - ac / 2, b["foot_x"] + b["leg_foot"][1] / 2
            for s in (-1, 1):
                add(tp, s * (inner + outer) / 2, b["leg_foot"][0], outer - inner, b["top"])
        for p in piece["piers"]:                       # each line's pile cap, then its two shafts
            add(p, 0.0, b["pier_cap"][0], b["pier_cap"][1], b["pier_cap"][2])
            for s in (-1, 1):
                add(p, s * b["pier_x"], b["pier"], b["pier"], level(p) - b["beam_depth"])
        depth = b["beam_depth"]
    else:
        st = STYLES[piece["kind"]]
        mid = VIADUCT["gap"] + VIADUCT["deck_w"] / 2
        for p in piece["piers"]:
            if t0 - 1e-6 <= p <= t1 + 1e-6:
                for s in (-1, 1):
                    if "head" not in st:
                        add(p, s * mid, st["cap"][0], st["cap"][1], level(p) - depth_at(piece, p))
                        continue
                    for c, _, _ in st["girders"]:      # a round column's box, not turned with the line
                        x, z = fr.at(p, s * c)
                        solids.append((-x + 0.0, z, south_column(p), south_column(p), level(p) - depth_at(piece, p)))
        if "foot_top" in st:                           # then the pile caps, one a pair
            for p in piece["piers"]:
                if t0 - 1e-6 <= p <= t1 + 1e-6:
                    add(p, 0.0, st["foot"][0], st["foot"][1], st["foot_top"])
        depth = max(depth_at(piece, t) for t in (t0, t1, (t0 + t1) / 2)) + 2.6
    # The deck's underside along the line; the first and last 30 m of the bridge are left out where it meets the
    # ground (a road built on from the end must not be taken for one passing under).
    a = 30.0 if t0 == 0.0 else 0.0
    z_end = 30.0 if t1 == SOUTH_END else 0.0
    n = max(2, math.ceil((t1 - t0 - a - z_end) / 40.0))
    deck = []
    for k in range(n + 1):
        t = t0 + a + (t1 - t0 - a - z_end) * k / n
        x, z = fr.at(t)
        deck.append((-x + 0.0, z, level(t) - depth_at(piece, t) if piece["kind"] != "main" else level(t) - MAIN["beam_depth"]))
    text = "\n".join([
        "", "[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
        "deck_half_width_m = 15.0", "deck_x = 0.0", f"deck_depth_m = {depth + 7.4:.1f}", ""])
    return text


def register(g):
    """Registers this module's assets with landmarks_portugal's landmark decorator, g["landmark"]."""
    landmark, LIGHTS, TABLES = g["landmark"], g["LIGHTS"], g["TABLES"]
    to_game_axes, deck_table = g["to_game_axes"], g["deck_table"]
    rows = g["rows"]
    for piece in PIECES:
        fr = Frame(piece["t0"], piece["t1"])
        piece["frame"] = fr
        line = deck_line(fr, piece)
        text = deck_table("motorway", line, network="road", preset="core.motorway-viaduct", lanes=[3, 3], lane_width_m=LANE)
        TABLES[piece["id"]] = text + clearance(fr, piece, rows)
        LIGHTS.setdefault(piece["id"], [])

        def build(m, piece=piece, fr=fr):
            lights = LIGHTS[piece["id"]]
            lights.clear()
            if piece["kind"] == "main":
                main_model(m, fr, piece, lights)
            else:
                viaduct_model(m, fr, piece)
            to_game_axes(m, piece["id"])

        osm = OSM_MAIN if piece["kind"] == "main" else OSM_BRIDGE
        landmark(piece["id"], piece["name"], piece["text"] + DESCRIPTION_TAIL, piece["real"],
                 dict(latitude=fr.lat, longitude=fr.lon, heading_deg=fr.heading, elevation_m=0.0, osm=osm),
                 storeys=1, jobs=0, basement_levels=0, depth_m=(8.0 if piece["kind"] == "main" else 4.0), icon="landmark",
                 structure=dict(road_speed_kmh=piece.get("speed", 120), datum="sea"))(build)
    if "BLUEPRINTS" in g:
        g["BLUEPRINTS"][BLUEPRINT] = blueprint(g["PACK_ID"], g["coord"], g["num"])


# -----------------------------------------------------------------------------
# The bridge as one blueprint
# -----------------------------------------------------------------------------

BLUEPRINT = "ponte-vasco-da-gama"


def blueprint(pack_id, coord, num):
    """The whole bridge as one blueprint (docs/design/BLUEPRINTS.md, format 3; #1587, #1623): its eight pieces are its
    units, north to south, each at its asset's own latitude, longitude and heading, so a unit stands exactly where its
    asset stood by itself. The landmark's location is the main bridge's. Heights are from the sea, as each piece's
    are, and on a map that holds only part of the bridge that part stands (off_map = clip), as the pieces did."""
    main = next(p for p in PIECES if p["kind"] == "main")["frame"]
    units = []
    for piece in PIECES:
        fr = piece["frame"]
        units.append(f'    {{"id": "{piece["key"]}", "asset": "{pack_id}/{piece["id"]}", '
                     f'"at": {{"latitude": {coord(fr.lat)}, "longitude": {coord(fr.lon)}, "heading_deg": {num(fr.heading)}}}}}')
    return "\n".join([
        "{",
        '  "format": 3,',
        '  "requires": ["landmark", "units"],',
        '  "name": "Vasco da Gama Bridge",',
        '  "author": "OpenSquare",',
        '  "description": "The 12.3 km crossing of the Tagus between Sacavem and Montijo as one landmark: the North and Expo '
        'viaducts, the cable-stayed main bridge, the Central viaduct in three pieces and the South viaduct in two.",',
        '  "offered": false,',
        '  "datum": "sea",',
        '  "real_map": {"off_map": "clip"},',
        '  "landmark": {"real_name": "Ponte Vasco da Gama", "unique": true, "location": {"latitude": ' + coord(main.lat)
        + ', "longitude": ' + coord(main.lon) + ', "elevation_m": 0, "osm": "' + OSM_MAIN + '"}, '
        + json.dumps(landmark_figures.of(BLUEPRINT))[1:-1] + "},",
        '  "units": [',
        ",\n".join(units),
        "  ]",
        "}",
        "",
    ])
