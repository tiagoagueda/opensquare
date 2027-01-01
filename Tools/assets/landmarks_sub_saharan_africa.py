#!/usr/bin/env python3
"""Generates the base game's landmarks of sub-Saharan Africa.

    python3 Tools/assets/landmarks_sub_saharan_africa.py [--list]

core.landmarks-sub-saharan-africa: unique landmarks that stand for real structures in South Africa, Mozambique, Angola, Mali,
Zambia, Zimbabwe, Cape Verde and Ethiopia, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a
map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the list (entries 235, 239, 240, 243, 248 and 252, issue #918; 241, 242, 245 and 247, issue #1586). One pack for the region, one
generator, built as landmarks_north_europe.py is (its helpers are copied here, not imported: importing that generator would
build its whole pack); the models are original and stylised, true to the scale of the figures below, never traced from
drawings or photographs.

Figures and where they come from (decided 8 December 2026, #918): OpenStreetMap (the API, read on 8 December 2026) for the
geometry, every position, heading, outline, length and span, and Wikidata (SPARQL, read on 8 December 2026) for heights; both
were read on 23 December 2026 for the four of issue #1586, the last four below. Where
one of them lacks a figure the other's is used and said so; where they disagree both are given below. A figure marked
"Estimated" is in neither and is a stylised guess; every structural detail (spans, storeys, towers' sections, domes,
pinnacles) is stylised.

- Hillbrow Tower, Johannesburg (1971; rights: not recorded, less than 70 years old). Wikidata Q1563940: 269 m, a transmitter
  mast owned by Telkom, opened 1971. OSM: node 764557028 (man_made=tower, tower:type=communication, height 270: the shaft's
  axis and the origin) and way 62930800 (building "Hillbrow Tower", old_name "J. G. Strijdom Tower"): a block 25 by 23 m south
  of the axis and an arc 6.7 m from it on the north, taken for the shaft's radius at the foot. The model is 269 m (Wikidata;
  OSM says 270). Estimated: the base block's height (8 m), the shaft's taper (6.7 m to 4.6 m at 178 m), the head (drums from
  178 to 212 m, 11.5 m in radius), the upper shaft, the steel mast's sections and the antenna from 226 m to the top. No source
  gives its services or whether it is open to visitors: no [broadcast], [attraction] none. RIGHTS: designer not recorded and
  less than 70 years old; the model is a stylised mass from the published overall dimensions, not a replica; the owner must do
  the rights check before release.
- Ponte Maputo-Katembe, Maputo (2018; rights: not recorded, less than 70 years old), in three pieces: the suspension bridge and
  the viaducts to it (#1682). Wikidata Q19275941: a suspension road bridge over Maputo Bay, 3 041 m long (OSM's line: 3 061 m),
  main span 680 m, towers 141 m, opened 10 November 2018. OSM: the two one-way trunk carriageways, ways 378386159 (southbound) and
  529725302 (northbound), both maxspeed 60, no lanes tag, 9.5 m apart (centre to centre) all the way across; the alignment is
  their middle line, smoothed (OSM has it straight from node to node). Everything else is from the paper of its supervising
  engineers: J. Seitz and M. Pohl, "Die Maputo-Katembe-Bruecke", 29. Dresdner Brueckenbausymposium, 2019 (tu-dresden.de): the
  main span of 680 m WITHOUT suspended side spans, a steel box 25.60 m wide and 3 m deep, cables of 0.51 m, hangers every 12 m
  and 2.70 m long at mid span, 60 m of clearance; the pylons 141 m over high water, legs of 7 by 5 m leaning in by 3.7 per cent
  with two cross beams; the backstays over the viaducts to round gravity anchors of 50 m, 260 m from the north pylon and 284 m
  from the south one; the north viaduct with 75 + 6 x 119 + 64 m of box girder built out from its piers (8 m deep there, 3.4 m in
  mid span) and 8 x 30 m of precast beams, in a curve of 350 m of radius, at 3.8 per cent; the south one with 12 x 45 m and 23 x
  30 m of precast beams, at 4 per cent; a deck 20.88 m wide for two lanes each way; the piers' sections. OSM maps neither the
  towers nor the anchorages: the north pylon is put on the quay's edge (chainage 1 137 m; an aerial view, a few metres).
  Estimated: the road's levels (23 m over the sea at the north abutment, 64 and 55 m at the pylons, 66 m at mid span, 5.8 m at the
  south abutment: from the grades, the clearance and the pylons' cross beams), the anchor blocks' housings, the abutments, the
  lamps. The deck is core.expressway, two carriageways with a median. The pieces join on piers N13 and S8 (chainage 824 and 2 177
  m), laid out in the game's metres. RIGHTS: designer not recorded and less than 70 years old; the model is a stylised mass from
  the published overall dimensions, not a replica; the owner must do the rights check before release.
- Estação Central dos Caminhos de Ferro de Maputo (1910). Wikidata Q2672929: opened 19 March 1910 (inception 1895), Beaux-Arts,
  2 floors above ground, on Praça dos Trabalhadores, a terminus. OSM way 248970809 (name:pt as the real name; building:levels
  1, heritage A): the outline, a front building about 76 m long along bearing 214 degrees with three pavilions projecting
  towards the square (bearing 124: the heading, +Z towards the square) and a wing 124 by 19 m running north-west along the
  platforms. The origin is the outline's centre as OSM gives it. Two storeys, as Wikidata gives (OSM says one). Estimated: the
  heights (10 m to the cornice, the end pavilions 13 m, the central pavilion 16 m), the wing's height (8 m); stylised: the
  central dome (to 25 m), the arcade and window bays, the parapet.
- Fortaleza de São Miguel, Luanda (Wikidata Q1408988: a fortress, home of the Museum of the Armed Forces). OSM: the site way
  1124468591 ("Fortaleza de São Miguel", 183 by 301 m: the osm reference), the outer castle wall way 432595645 (the same ring),
  the fortress building, relation 10755449 (an outer ring way 776638420 and an inner ring way 776638421 a few metres inside
  it), the central building, way 432595647 (relation 6431074, 30 by 25 m), and the barracks along the south wall, way 776638432.
  The rampart is drawn as the solid between the outer wall and the building's inner ring, with a parapet on the outer edge;
  the courtyard inside it is open. Heading 0 (north); drawn in real axes and mirrored. Estimated: the rampart's height (9 m),
  the parapet (1.4 m), the central building's (8 m, with a hipped roof) and the barracks' (6 m) heights, the gate. Open to
  visitors as a museum (Wikidata's occupant): [attraction] museum; its capacity and stay are estimates, no hours or ticket.
- Grande Mosquée de Djenné, Djenné (1907). Wikidata Q683632: 16 m high, 75 m long and 75 m wide, adobe, Sudano-Sahelian, with
  minarets; OSM relation 11916275 (height 10; the model's top is Wikidata's 16 m): the outline (way 437123394, 60 by 58 m, its sides bearing 1 and 91 degrees) with
  the courtyard (way 875171600, 23 by 48 m) in its west half. The front is the east (the qibla wall with its towers): heading 91.
  The model stands on a square plinth 75 m a side (Wikidata's length and width: OSM maps no plinth, only the building on it,
  60 by 58 m, and two wall ways, 876612216 and 876612217, round it about 78 by 72 m), its walls
  10 m above the ground (OSM's height), the towers of the east front 16 m (Wikidata's). Estimated: the plinth's height (3 m)
  and its place (centred on the outline), the towers' sections and their conical tops, the pinnacles along the parapets and the
  rows of palm-wood beams (toron) in the walls. OSM tags it as an attraction: [attraction] landmark, outdoor; capacity and stay
  estimated.
- Victoria Falls Bridge, Victoria Falls and Livingstone (Ralph Freeman, 1905), in two stages (#1667). Wikidata Q317323: a steel
  deck arch road-rail bridge over the Zambezi on the Zambia-Zimbabwe border, 198 m long, one span, 128 m of clearance, opened 12
  September 1905. OSM: the outline way 1425593384 (202.4 m long: the length used), the trunk road way 22083857 (lanes 1, maxspeed
  60, not one way) and the railway way 28293625 (gauge 1067, electrified no, main line), both straight, bearing 324.46 degrees
  from the Zimbabwe end to the Zambia end (the heading), the railway west of the road. The steelwork's figures are Wonders of
  World Engineering's ("The Victoria Falls Bridge", wondersofworldengineering.com/victoria-falls.html) and the American Society of
  Civil Engineers' (its landmark page and Civil Engineering, July 2021): 650 ft in all, an arch of 500 ft between its bearings and
  90 ft of rise in 20 panels of 25 ft, 15 ft deep at the crown and 105 ft at the ends, the ribs 27 ft 6 in apart at the top and
  53 ft 9 in at the bearings, end spans of 62 ft 6 in (north) and 87 ft 6 in (south) on girders 12 ft 6 in deep, silver grey.
  The deck of 1905 carried the railway only: two tracks on baulks in steel troughs, the rest of it of creosoted planks. In 1930
  (Wonders of World Engineering; ASCE has 1929) it was raised (ASCE: the rails by 4 ft 7 in, 1.40 m) and widened by 13 ft (3.96 m)
  for a road, one of the two tracks was taken up and two walkways were made. So the earlier stage's deck ends are 1.40 m LOWER
  than today's, at the same places. Heights are above the river (the ground at the origin, the gorge's floor): today's underside
  at 128 m. Estimated: the depth of the floors, 1905's width (9.1 m, so 13.06 m today), the places of the track, the road and the
  walkways on today's, the rock under the bearings (drawn as piers down to the river; on a real map it is in the gorge's walls), both prices.
  The road is one lane for both directions, taken in turns (#926). OSM marks a viewpoint on it: [attraction] landmark, outdoor;
  capacity and stay estimated.
- Fort Sao Sebastiao, Island of Mozambique (begun 1558). Wikidata Q1814572: no height. OSM: the fort, way 206235094, and on its
  nodes the four buildings that are its ramparts, ways 327712540, 327712541, 327712544 and 327962378: their inner sides are
  the courtyard's edge; the church of Sao Sebastiao (way 206237222), the open cistern (way 327575278) and the gate's passage
  (way 327575273). The fort's way takes in the platform at the island's tip with the chapel of Nossa Senhora do Baluarte (way
  327575277, Wikidata Q4992162, 1522), so both are drawn, and the forecourt of the gate. Four bastions (pt.wikipedia: Sao Joao,
  Nossa Senhora, Sao Gabriel, the largest, and Santa Barbara). Heading 298, square to the west curtain with the gate.
  Estimated: every height (the ramparts 11 m, the platform 3.5 m, the church 9 m to the eaves, the chapel 5.6 m), the walls'
  slope; stylised: the parapet's embrasures, the guns, the sentry boxes, the gate's portal, the doors and windows of the rooms under the
  ramparts, the ramp. OSM tags it an attraction and gives no hours or charge: [attraction] landmark, outdoor; capacity and
  stay estimated.
- Royal Fortress of Sao Filipe, Cidade Velha, Santiago (1587 to 1593). OSM: the wall, way 77275911 (barrier=city_wall,
  historic=castle, tourism=attraction, opening_hours Mo-Su 08:00-18:00), the high platform along its east side, way 160660880
  (building=yes), the entrance, node 2075192986 (fee=yes, no amount), the cistern, node 13502439201, and the footway from the
  gate, way 197244268. Neither OSM nor the Wikidata query gives a height. Heading 72.5, square to the land front. The breaks in
  the wall shorter than 4 m are left out. Estimated: the platform 10 m and the yard 7 m over the foot of the walls (the yard is
  filled to that level, as on its hill), the walls' slope, the places and sizes of the chapel, the governor's house and the
  barracks (en.wikipedia names them; OSM does not map them); stylised: embrasures, guns, sentry boxes, the gate's portal, the
  cistern's vault. [attraction] landmark, outdoor, OSM's hours; no ticket, as OSM gives no amount; capacity and stay estimated.
- Fasilides' Castle, Fasil Ghebbi, Gondar (17th century). Wikidata Q464695 is the whole enclosure (OSM way 1536242568, charge 35
  USD) and has no height; the main castle: OSM way 267159704, with node 3162884813 (its name) inside it: the block of 23 by 21
  m, round towers of 3.8 m radius at three corners and of 2.3 m at the fourth, a projection on the south-east and an arm 19 m
  long on the north-west. Its height, 32 m, is Lonely Planet's ("32m tall"; one other source gives the 32 m to the square tower,
  which is the top here too). Heading 61.4, the front between two of the large towers. Estimated: every height below the top (the roof 15.5 m, the domes'
  tops 24 m, the square tower's roof 27 m), the square tower's place and plan (at the corner with the small round tower: the
  sources say the south-west corner); stylised: the openings, the wooden balconies, the battlements, and the arm drawn as an
  outside stair to the upper floor. [attraction] landmark, outdoor: OSM's charge as 30 euros; no hours in OSM; capacity and
  stay estimated.
- The rest of Fasil Ghebbi (#1682), one site with that castle: the palace of Iyasu I (way 267159675), the library (way
  267159693) and the chancellery (way 182025517, "Fasiladas' Archive") of Yohannes I, Dawit III's Hall (way 182025103), Bakaffa's
  castle with its stables (ways 267159678 and 342847641), Mentewab's castle (way 267159703) and the enclosure's wall (way
  1536242568). Positions and headings are OSM's. Plans, heights and openings: the Zamani Project's laser survey of 2018
  (zamaniproject.org, "Fasil Ghebbi, Gondar": elevations with a 1 or 5 m grid) for all but Mentewab's castle, whose heights are
  estimated from photographs (string course 5.2 m, roof 11.2 m, tower 16.4 m). The ground there falls about 15 m from the castles
  to the enclosure's north end; the site stands on one level pad, so Bakaffa's hall, 7 m high on its court and 12 m on the
  valley side, is drawn 9 m high. en.wikipedia: the emperors, 70 000 m2, a wall of 900 m with twelve gates; OSM maps a ring of
  1 050 m and five gates. Estimated: the wall's height (4.2 m), its gatehouses, the places of seven gates, the low walls of
  vanished rooms, the price of the whole. Left out: the steam baths, the lions' cages, the churches.
- Dona Ana Bridge, Sena to Mutarara (1934; Wikidata Q1239603: 3 670 m, 1935). OSM: the railway on the main structure, way
  32776288 (one track, gauge 1067, electrified no, no maxspeed): straight, 2 993.2 m, bearing 74.2 from the Sena end; beyond
  it ways 410111566 (564 m) and 410111569 (114 m) are the approach viaducts on plate girders, which are not built (#925): Betar,
  engineers of the repairs, give 563 m and 122 m for them. The path (way 570690312, foot and bicycle, no vehicles) runs 4.4 to
  4.7 m south-east of the track: a core.shared-path deck. The spans: seven of 50.30 m and 33 of 80.00 m, 2 992.1 m (LNEC,
  "Avaliacao da resistencia a fadiga de pontes metalicas"; en.wikipedia and Betar the same), stretched by 0.04 per cent to
  OSM's length; Parker trusses at most 12 m deep and Pratt trusses for the short ones (CLME 2017). Estimated: the short spans'
  place (all at the Sena end, in the order LNEC lists them), the trusses' panels, their distance apart, the short ones' depth
  (8 m), the walkway's width (2.4 m), the piers' shape, the rails 11 m above the river. Two pieces that meet on the pier between spans 21
  and 22, laid out in the game's metres (GAME_SCALE, 0.11 per cent longer) so that they do. datum = "sea", so that both stand at one level: the river is 42 m above the sea there (SRTM 30 m, 41 to 44 m beside
  the bridge), the rails 53 m; the piers end 6 m under the water, so by hand on low ground the bridge stands high.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import Kit, coord, lerp_table, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_sub_saharan_africa.py"

lowpoly.MATERIALS.update({
    "coral_stone": (0.76, 0.68, 0.53, 0.0, 0.95),      # Fort Sao Sebastiao's weathered coral limestone
    "basalt_brown": (0.50, 0.39, 0.28, 0.0, 0.95),     # the brown basalt of Gondar and of Cidade Velha
    "basalt_light": (0.60, 0.49, 0.36, 0.0, 0.95),
    "tuff_red": (0.52, 0.27, 0.20, 0.0, 0.95),         # the dressings of Gondar's arches
})

PACK_ID = "core.landmarks-sub-saharan-africa"
PACK = dict(
    name="Landmarks of sub-Saharan Africa",
    description="Unique landmarks of South Africa, Mozambique, Angola, Mali, Zambia, Zimbabwe, Cape Verde and Ethiopia at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of sub-Saharan Africa, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# The sites of several buildings and the landmarks that changed over time, as landmark_blueprints.py says.
SITES = PACK["sites"] = {}
STAGES = PACK["stages"] = {}

RIGHTS_NOTE = " The model is a stylised mass from the published overall dimensions, not a replica."

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def lamp(light_id, m, x, y, z, height=9.0):
    """A street lamp on a post: its head glows and gives a warm halo."""
    m.box("steel", x - 0.12, x + 0.12, y, y + height, z - 0.12, z + 0.12)
    m.box("light_warm", x - 0.35, x + 0.35, y + height, y + height + 0.35, z - 0.35, z + 0.35)
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y + height + 0.15, 2), round(z, 2) + 0.0))


NOT_VISITED = "[attraction]\nnone = true\n"      # without a table a landmark draws visitors by its size


def attraction(kind, capacity, stay, outdoor):
    return "\n".join(["[attraction]", f"kind = {quote(kind)}", 'points = "auto"', f"capacity = {capacity}",
                      f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""])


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


def real_xz(origin, heading, lat, lon):
    """A place's x (to the right) and z (forward along the heading) from origin (lat, lon), metres, real axes."""
    e, n = offset(origin, (lat, lon))
    h = math.radians(heading)
    return round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)


def outline_xz(origin, heading, latlons):
    """An OSM outline (lat, lon nodes, the closing one left out) in real axes about origin."""
    return [real_xz(origin, heading, la, lo) for la, lo in latlons]


# ---- shapes -------------------------------------------------------------------------------------------------------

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


def signed_area(pts):
    n = len(pts)
    return sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2


def ear_clip(pts):
    """Ear clipping of a simple polygon given counter-clockwise (x, z points; a polygon bridged to a hole may repeat points):
    triples of points. A point that coincides with a corner of the ear does not block it."""
    order = list(range(len(pts)))

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    def same(p, q):
        return abs(p[0] - q[0]) < 1e-9 and abs(p[1] - q[1]) < 1e-9

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = pts[order[k - 1]], pts[order[k]], pts[order[(k + 1) % len(order)]]
            if cross(a, b, c) <= 1e-9:
                continue
            blocked = False
            for i in order:
                p = pts[i]
                if same(p, a) or same(p, b) or same(p, c):
                    continue
                if cross(a, b, p) > -1e-9 and cross(b, c, p) > -1e-9 and cross(c, a, p) > -1e-9:
                    blocked = True
                    break
            if blocked:
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            raise ValueError("ear clipping found no ear: the outline is not simple")
    tris.append(tuple(pts[i] for i in order))
    return tris


def walls(m, mat, pts, y0, y1, outward=True):
    """The vertical faces of a closed outline (x, z), facing away from its inside (outward) or into it (a courtyard's)."""
    n = len(pts)
    sign = (1.0 if signed_area(pts) > 0 else -1.0) * (1.0 if outward else -1.0)
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)


def flat(m, mat, tris, y, up=True):
    for tri in tris:
        cx = sum(p[0] for p in tri) / 3
        cz = sum(p[1] for p in tri) / 3
        m.face(mat, [(p[0], y, p[1]) for p in tri], (cx, y - 1.0 if up else y + 1.0, cz))


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top."""
    walls(m, mat, pts, y0, y1)
    ccw = pts if signed_area(pts) > 0 else list(reversed(pts))
    flat(m, roof or mat, ear_clip(ccw), y1)


def ring_prism(m, mat, outer, inner, y0, y1, roof=None):
    """The solid between an outline and a hole inside it (a rampart round a courtyard), from y0 to y1."""
    walls(m, mat, outer, y0, y1)
    walls(m, mat, inner, y0, y1, outward=False)
    ring_top(m, roof or mat, outer, inner, y1)


def ring_top(m, mat, outer, inner, y):
    """The flat surface between an outline and a hole inside it, at y."""
    o = outer if signed_area(outer) > 0 else list(reversed(outer))
    h = inner if signed_area(inner) < 0 else list(reversed(inner))
    # Bridge the hole to the outline: the hole's point furthest along +x to the nearest outline point that sees it.
    j = max(range(len(h)), key=lambda i: (h[i][0], h[i][1]))
    hp = h[j]

    def crosses(a, b, c, d):
        def side(p, q, r):
            return (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])
        return side(a, b, c) * side(a, b, d) < -1e-9 and side(c, d, a) * side(c, d, b) < -1e-9

    edges = list(zip(o, o[1:] + o[:1])) + list(zip(h, h[1:] + h[:1]))
    best = None
    for i, op in enumerate(o):
        if any(crosses(hp, op, a, b) for a, b in edges):
            continue
        d = math.hypot(op[0] - hp[0], op[1] - hp[1])
        if best is None or d < best[0]:
            best = (d, i)
    i = best[1]
    poly = o[:i + 1] + h[j:] + h[:j + 1] + o[i:]
    flat(m, mat, ear_clip(poly), y)


# ---- ramparts and arches ------------------------------------------------------------------------------------------

def inset(pts, d):
    """An outline moved inwards by d metres (a number, or one for each edge i, from corner i to the next), its corners
    mitred; a negative d moves it outwards."""
    n = len(pts)
    ds = list(d) if isinstance(d, (list, tuple)) else [d] * n
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    lines = []
    for i in range(n):
        (ax, az), (bx, bz) = pts[i], pts[(i + 1) % n]
        length = math.hypot(bx - ax, bz - az)
        ux, uz = (bx - ax) / length, (bz - az) / length
        lines.append((ax - uz * sign * ds[i], az + ux * sign * ds[i], ux, uz))
    out = []
    for i in range(n):
        ax, az, ux, uz = lines[i - 1]
        bx, bz, vx, vz = lines[i]
        cross = ux * vz - uz * vx
        if abs(cross) < 1e-6:
            out.append((bx, bz))
        else:
            t = ((bx - ax) * vz - (bz - az) * vx) / cross
            out.append((ax + ux * t, az + uz * t))
    return out


def edge_frame(pts, i):
    """Edge i of an outline: its first corner, its direction, its outward normal and its length."""
    (ax, az), (bx, bz) = pts[i], pts[(i + 1) % len(pts)]
    length = math.hypot(bx - ax, bz - az)
    ux, uz = (bx - ax) / length, (bz - az) / length
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    return (ax, az), (ux, uz), (uz * sign, -ux * sign), length


def battered(m, mat, low, high, y0, y1, edges=None):
    """Sloping walls between an outline at y0 and the same outline moved inwards at y1."""
    for i in range(len(low)) if edges is None else edges:
        j = (i + 1) % len(low)
        _, _, (nx, nz), _ = edge_frame(low, i)
        p, q, r, s = low[i], low[j], high[j], high[i]
        cx, cz = (p[0] + q[0]) / 2 - nx * 5.0, (p[1] + q[1]) / 2 - nz * 5.0
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (r[0], y1, r[1]), (s[0], y1, s[1])], (cx, (y0 + y1) / 2, cz))


def band(m, mat, outer, inner, y0, y1, edges=None):
    """A solid strip between two parallel outlines (a cordon, a low wall), edge by edge."""
    for i in range(len(outer)) if edges is None else edges:
        j = (i + 1) % len(outer)
        poly_prism(m, mat, [outer[i], outer[j], inner[j], inner[i]], y0, y1)


def parapet(m, mat, outer, inner, y, sill, top, unit, gap, edges=None):
    """A parapet with embrasures between two parallel outlines: solid up to the sill, then merlons about `unit` metres apart with
    gaps between them. Gives the embrasures: (x, z on the outer line, the outward bearing in degrees)."""
    out = []
    for i in range(len(outer)) if edges is None else edges:
        j = (i + 1) % len(outer)
        (ax, az), (ux, uz), (nx, nz), length = edge_frame(outer, i)
        band(m, mat, outer, inner, y, y + sill, [i])
        thick = -((inner[i][0] - ax) * nx + (inner[i][1] - az) * nz)
        n = max(1, int(length // unit))
        for k in range(n):
            s0, s1 = length * k / n + (gap / 2 if k else 0.0), length * (k + 1) / n - (gap / 2 if k < n - 1 else 0.0)
            p0, p1 = (ax + ux * s0, az + uz * s0), (ax + ux * s1, az + uz * s1)
            q0 = inner[i] if k == 0 else (p0[0] - nx * thick, p0[1] - nz * thick)
            q1 = inner[j] if k == n - 1 else (p1[0] - nx * thick, p1[1] - nz * thick)
            poly_prism(m, mat, [p0, p1, q1, q0], y + sill, y + top)
            if k:
                s = length * k / n
                out.append((ax + ux * s, az + uz * s, math.degrees(math.atan2(nx, nz))))
    return out


def turned(cx, cz, deg, u, v):
    """The point u to the right and v forward of (cx, cz) for something facing the bearing deg."""
    a = math.radians(deg)
    return cx + u * math.cos(a) + v * math.sin(a), cz - u * math.sin(a) + v * math.cos(a)


def panel(m, mat, cx, cz, deg, width, y0, y1, proud=0.08, arched=True, back=0.3):
    """A door, window or frame on a wall that faces the bearing deg at (cx, cz): round-headed, from y0 to y1, standing `proud`
    of the wall."""
    half = width / 2
    ring = [(-half, y0), (half, y0)]
    if arched:
        ring += [(half * math.cos(math.pi * k / 6), y1 - half + half * math.sin(math.pi * k / 6)) for k in range(7)]
    else:
        ring += [(half, y1), (-half, y1)]
    n = len(ring)
    pts = []
    for v in (-back, proud):
        for u, y in ring:
            x, z = turned(cx, cz, deg, u, v)
            pts.append((x, y, z))
    m.solid(mat, pts, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def cannon(m, x, z, deg, y):
    """A gun on its carriage at an embrasure at (x, z) that faces deg, on a rampart at y."""
    cx, cz = turned(x, z, deg, 0.0, -2.2)
    obox(m, "timber_dark", cx, cz, 0.45, 0.9, deg, y, y + 0.65)
    a, b = turned(x, z, deg, 0.0, -3.2), turned(x, z, deg, 0.0, -0.1)
    m.tube("iron", (a[0], y + 0.9, a[1]), (b[0], y + 0.9, b[1]), 0.26, 0.17, seg=6)


def sentry_box(m, mat, x, z, y, r=1.15):
    """A round sentry box (guarita) corbelled out over a rampart's corner, with a domed top; y is the rampart's walk."""
    m.frustum(mat, x, z, 0.35, r + 0.2, y - 1.8, y, seg=10)
    m.frustum(mat, x, z, r, r, y, y + 2.7, seg=10)
    m.frustum(mat, x, z, r + 0.2, r + 0.2, y + 2.7, y + 2.95, seg=10)
    m.ellipsoid(mat, x, y + 2.95, z, r, 1.3, r, seg=10, rings=6)
    m.frustum(mat, x, z, 0.16, 0.05, y + 4.2, y + 4.8, seg=6)
    for k in range(4):
        deg = 45.0 + 90.0 * k
        px, pz = turned(x, z, deg, 0.0, r * 0.95)
        panel(m, "window", px, pz, deg, 0.35, y + 1.3, y + 2.2, arched=False, back=0.1)


def quad_gable(m, mat, quad, y, rise, eaves=0.0):
    """A gabled roof over four corners in order, its ridge from the middle of the first side to the middle of the third."""
    p = inset(quad, -eaves) if eaves else quad
    a = ((p[0][0] + p[1][0]) / 2, (p[0][1] + p[1][1]) / 2)
    b = ((p[2][0] + p[3][0]) / 2, (p[2][1] + p[3][1]) / 2)
    m.solid(mat, [(x, y, z) for x, z in p] + [(a[0], y + rise, a[1]), (b[0], y + rise, b[1])],
            [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (1, 2, 5, 4), (3, 0, 4, 5)])


def middle(pts):
    return math.fsum(p[0] for p in pts) / len(pts), math.fsum(p[1] for p in pts) / len(pts)


# =============================================================================
# Hillbrow Tower, Johannesburg (1971; rights: stylised from published overall dimensions only)
# =============================================================================

HB_ID = "hillbrow-tower"
HB_H = 269.0                                  # Wikidata (OSM: 270)
HB_LAT, HB_LON = -26.1869911, 28.0492758      # node 764557028, the shaft's axis
HB_OUTLINE = [(-26.1869308, 28.0492845), (-26.1869418, 28.0493142), (-26.1869333, 28.0493923), (-26.1871121, 28.0494159),
              (-26.1871393, 28.0491672), (-26.1869605, 28.0491437), (-26.1869514, 28.0492269), (-26.1869348, 28.0492509)]
HB_R = 6.7                                    # the arc of way 62930800 round the axis


def hillbrow_real(m):
    base = outline_xz((HB_LAT, HB_LON), 0.0, HB_OUTLINE)
    outline_prism(m, "concrete_light", base, 0.0, 8.0, roof="concrete_dark")
    # the shaft, tapering, with the head's drums, the upper shaft and the steel mast
    m.frustum("concrete", 0, 0, HB_R, 4.6, 0.0, 178.0, seg=20)
    for y0, y1, r, mat in ((178.0, 184.0, 9.0, "concrete_light"), (184.0, 192.0, 11.5, "concrete"),
                           (192.0, 200.0, 11.5, "concrete_light"), (200.0, 206.0, 10.0, "concrete"),
                           (206.0, 212.0, 8.0, "concrete_light")):
        m.frustum(mat, 0, 0, r, r, y0, y1, seg=20)
    for y0, y1, r in ((185.0, 190.5, 11.55), (193.0, 198.5, 11.55), (201.0, 205.0, 10.05)):
        m.frustum("glass", 0, 0, r, r, y0, y1, seg=20)
    m.frustum("concrete", 0, 0, 4.4, 3.8, 212.0, 226.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 5.2, 5.2, 226.0, 227.0, seg=16)
    m.frustum("steel", 0, 0, 2.4, 1.6, 227.0, 250.0, seg=8)
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        m.beam("steel", (2.6 * math.cos(a), 227.0, 2.6 * math.sin(a)), (1.4 * math.cos(a), 250.0, 1.4 * math.sin(a)), 0.4)
    for k in range(6):
        y0 = 250.0 + k * (HB_H - 1.5 - 250.0) / 6
        y1 = 250.0 + (k + 1) * (HB_H - 1.5 - 250.0) / 6
        m.frustum("red_paint" if k % 2 == 0 else "paint_white", 0, 0, 0.9, 0.9, y0, y1, seg=8)
    m.frustum("steel", 0, 0, 0.3, 0.05, HB_H - 1.5, HB_H, seg=6)
    beacon(HB_ID, m, 0.0, HB_H - 1.5, 0.0)
    for y in (212.0, 250.0):
        beacon(HB_ID, m, 4.6 if y < 220 else 2.0, y, 0.0)
        beacon(HB_ID, m, -(4.6 if y < 220 else 2.0), y, 0.0)


def hillbrow_build(m):
    hillbrow_real(m)
    finish(m, HB_ID)


HB_LAT2, HB_LON2 = origin_at(hillbrow_build, HB_ID, HB_LAT, HB_LON, 0.0)


@landmark(
    HB_ID, "Hillbrow Tower",
    "Johannesburg's telecommunications tower in Hillbrow, opened in 1971 as the J. G. Strijdom Tower and owned by Telkom: a "
    "concrete shaft rising from a low block to a head of several drums and a steel mast, 269 m high." + RIGHTS_NOTE,
    "Hillbrow Tower",
    dict(latitude=HB_LAT2, longitude=HB_LON2, heading_deg=0.0, osm="node/764557028"),
    storeys=2, jobs=20, basement_levels=1, depth_m=8.0)
def hillbrow_tower(m):
    hillbrow_build(m)


EXTRA[HB_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Bridges on their OSM alignment
# =============================================================================
#
# The alignment is a polyline with a chainage s in metres along it. The Dona Ana Bridge, which is straight, goes through
# register_piece(): the model is the stretch [s0, s1], drawn along the chord between the stretch's ends and sheared sideways, x ->
# x + f(z), f being the line's lateral distance from the chord: the deck, its lines, [clearance] and [lights] move with it. The
# Maputo-Katembe Bridge, whose north viaduct turns through 90 degrees, is swept along its line instead (kt_sweep). Both are
# drawn in real-world axes and mirrored for the game by finish().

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
        heading = bearing(p0, p1)
        h = math.radians(heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        length = distance(p0, p1)
        pts = [p0] + [p for p, c in zip(self.pts, self.cum) if s0 < c < s1] + [p1]
        table = []
        for p in pts:
            e, n = offset(p0, p)
            table.append((e * fw[0] + n * fw[1] - length / 2, e * rt[0] + n * rt[1]))
        table[0], table[-1] = (table[0][0], 0.0), (table[-1][0], 0.0)
        return ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2), heading, length, table


def bend(m, f, light_id):
    """Shears a model sideways: x -> x + f(z), its lights with it."""
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x + f(z), 4), y, z) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x + f(z), 2) + 0.0, y, z) for k, x, y, z in pts]


# The game's map has 111 320 m to a degree (AssetLocation.MetresPerDegree), not PER_DEGREE's 111 195: pieces that must meet are
# laid out in the game's metres, 0.11 per cent longer, or they would stand apart by that share of their length.
GAME_SCALE = 111320.0 / PER_DEGREE


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, stretch=1.0):
    """One piece of a bridge: drawn about the chord's middle by build_real(m, scale), bent, mirrored and recentred. The
    chainage runs along the line; the chord is a little shorter where the line bends, so the piece is drawn with chainage
    scaled to the chord (scale = chord / stretch). stretch: GAME_SCALE for a piece that meets another one."""
    mid, heading, length, table = align.frame(s0, s1)
    if stretch != 1.0:
        length, table = length * stretch, [(z * stretch, x * stretch) for z, x in table]
    scale = length / (s1 - s0)
    f = lambda z: lerp_table(table, z)

    def full(m):
        build_real(m, scale)
        bend(m, f, pid)
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    if stretch != 1.0:
        lat, lon = mid[0] + (lat - mid[0]) / stretch, mid[1] + (lon - mid[1]) / stretch
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-(x + f(z)) - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at, scale)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck: (z, underside);
    decks: [(name, header lines, [(x, y, z) ...])]."""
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
        line = []
        for x, y, z in pts:
            gx, gz = at(x, z)
            line.append((gx, y, gz))
        out.append("line = " + rows(line))
        out.append("")
    return "\n".join(out)


# ---- Ponte Maputo-Katembe (2018): Maputo (north) to Katembe (south), 3 003 m between its abutments ------------------------
# The middle line of the OSM carriageways (ways 378386159 and 529725302), north to south.

KT_ID = "maputo-katembe-bridge"
KT_REAL = "Maputo-Katembe Bridge"
KT_PTS = [(-25.9605574, 32.5594122), (-25.9607809, 32.5597846), (-25.960951, 32.5600144), (-25.9611606, 32.5602611),
          (-25.961363, 32.5604611), (-25.9615585, 32.5606179), (-25.9617127, 32.5607234), (-25.9619135, 32.5608419),
          (-25.9621536, 32.560951), (-25.9623048, 32.5610151), (-25.9625872, 32.5610899), (-25.9628622, 32.5611288),
          (-25.9630805, 32.5611762), (-25.9634351, 32.5611806), (-25.9637231, 32.5611662), (-25.9639184, 32.5611239),
          (-25.9640777, 32.5610809), (-25.9642356, 32.5610241), (-25.9643716, 32.5609662), (-25.9645107, 32.5609039),
          (-25.9647022, 32.5607981), (-25.9648932, 32.5606875), (-25.9654728, 32.5602752), (-25.965653, 32.5601496),
          (-25.965884, 32.5599942), (-25.9661274, 32.559846), (-25.9663006, 32.5597566), (-25.9666438, 32.5595876),
          (-25.9668753, 32.559491), (-25.9670383, 32.5594281), (-25.967488, 32.5592654), (-25.9679217, 32.5591364),
          (-25.9694647, 32.5586347), (-25.9708722, 32.5581852), (-25.9728989, 32.5575313), (-25.9742803, 32.5570822),
          (-25.9753216, 32.5567407), (-25.976631, 32.556324), (-25.9769677, 32.5562172), (-25.9780797, 32.5558597),
          (-25.9786326, 32.5556686), (-25.9791992, 32.5554407), (-25.979773, 32.5551856), (-25.9806675, 32.5547963),
          (-25.9826647, 32.5538393), (-25.9828454, 32.5537596), (-25.9831685, 32.5536194), (-25.9835051, 32.5535019),
          (-25.9836769, 32.5534428), (-25.9839289, 32.5533611), (-25.9846649, 32.5531574), (-25.9851279, 32.5530585),
          (-25.986214, 32.5529061)]
KT_LINE = Alignment(KT_PTS)
KT_END = KT_LINE.length
KT_MAIN = 680.0                               # between the pylons
KT_M1 = 1137.0                                # chainage of the north pylon, on the quay's edge (from the shore line and an aerial view)
KT_M2 = KT_M1 + KT_MAIN
# The piers, from each pylon outwards: the north viaduct's cantilevered spans (75, 6 x 119 and 64 m) and eight of 30 m, the
# south one's twelve of 45 m and twenty-three of 30 m.
KT_NORTH = [75.0 + 119.0 * k for k in range(7)] + [853.0 + 30.0 * k for k in range(9)]        # N15 ... N9, N8 ... N0
KT_SOUTH = [45.0 * k for k in range(1, 13)] + [540.0 + 30.0 * k for k in range(1, 24)]         # S1 ... S35
KT_CUT_N, KT_CUT_S = KT_M1 - KT_NORTH[2], KT_M2 + KT_SOUTH[7]                                  # the joints of the pieces: piers N13, S8
KT_N0, KT_S35 = KT_M1 - KT_NORTH[-1], KT_M2 + KT_SOUTH[-1]
KT_TOWER_H = 141.0                            # over the sea
KT_SADDLE = 139.0
KT_Y1, KT_Y2 = 64.0, 55.0                     # the road at the pylons, over the sea (from the grades and the clearance of 60 m)
KT_UP, KT_DOWN = 0.038, 0.040                 # the grades up from Maputo and down to Katembe
KT_HALF, KT_HALF_BOX = 10.44, 12.8            # half the viaducts' deck (20.88 m) and half the steel box (25.60 m)
KT_BOX = 3.0
KT_CABLE_X = 12.4
# The backstays run 260 m and 284 m from the pylons to the saddles where they splay. Those stand at the front of the round anchor
# blocks, whose middles are 14 m farther (aerial views): so the south viaduct's S7, 315 m from the pylon, stands on the block and
# S6 just before it.
KT_SPLAYS = (KT_M1 - 260.0, KT_M2 + 284.0)
KT_ANCHORS = (KT_SPLAYS[0] - 14.0, KT_SPLAYS[1] + 14.0)
KT_ANCHOR_R = 25.0
KT_ROAD_DECK = ['network = "road"', 'preset = "core.expressway"', "lanes = [2, 2]", "lane_width_m = 3.5"]
KT_FOOT = -6.0                                # everything goes down to 6 m under the sea


def kt_smooth():
    """The bridge's line on the game's map: east and north metres (111 320 to a degree) from KT_O at every metre of chainage. OSM's
    line is straight between its nodes; here it is one curve, and quite straight from the curve's end to beyond the south pylon."""
    a, b = 940, 2060
    pa, pb = KT_LINE.at(a), KT_LINE.at(b)
    n = int(KT_END)
    raw = []
    for s in range(n + 1):
        p = KT_LINE.at(s)
        if a <= s <= b:
            f = (s - a) / (b - a)
            p = (pa[0] + (pb[0] - pa[0]) * f, pa[1] + (pb[1] - pa[1]) * f)
        e, no = offset(KT_O, p)
        raw.append((e * GAME_SCALE, no * GAME_SCALE))
    for half in (32, 24):
        out = []
        for s in range(n + 1):
            w = min(half, s, n - s)
            part = raw[s - w:s + w + 1]
            out.append((math.fsum(p[0] for p in part) / len(part), math.fsum(p[1] for p in part) / len(part)))
        raw = out
    return raw


KT_O = KT_LINE.at((KT_CUT_N + KT_CUT_S) / 2)
KT_MAP = kt_smooth()


def kt_at(s):
    """The line's point (east, north) and direction (east, north) at chainage s."""
    i = min(max(int(s), 1), len(KT_MAP) - 3)
    f = s - i
    (e0, n0), (e1, n1) = KT_MAP[i], KT_MAP[i + 1]

    def way(k):
        return KT_MAP[k + 1][0] - KT_MAP[k - 1][0], KT_MAP[k + 1][1] - KT_MAP[k - 1][1]

    (ax, ay), (bx, by) = way(i), way(i + 1)
    dx, dy = ax + (bx - ax) * f, ay + (by - ay) * f
    d = math.hypot(dx, dy)
    return (e0 + (e1 - e0) * f, n0 + (n1 - n0) * f), (dx / d, dy / d)


def kt_road(s):
    """The road's level over the sea: up at 3.8 per cent, one curve over the main span, down at 4."""
    if s <= KT_M1:
        return KT_Y1 - KT_UP * (KT_M1 - s)
    if s >= KT_M2:
        return KT_Y2 - KT_DOWN * (s - KT_M2)
    u = (s - KT_M1) / KT_MAIN
    h00, h10, h01, h11 = 2 * u ** 3 - 3 * u * u + 1, u ** 3 - 2 * u * u + u, 3 * u * u - 2 * u ** 3, u ** 3 - u * u
    return h00 * KT_Y1 + h10 * KT_MAIN * KT_UP + h01 * KT_Y2 - h11 * KT_MAIN * KT_DOWN


class KtFrame:
    """A piece's axes: x to the right and z forward of a heading (kept at the hundredth of a degree its [location] has), about a
    point of the map."""

    def __init__(self, s0, s1, heading=None):
        (e0, n0), _ = kt_at(s0)
        (e1, n1), _ = kt_at(s1)
        self.heading = round((math.degrees(math.atan2(e1 - e0, n1 - n0)) if heading is None else heading) % 360.0, 2)
        self.mid = ((e0 + e1) / 2, (n0 + n1) / 2)
        h = math.radians(self.heading)
        self.sin, self.cos = math.sin(h), math.cos(h)

    def at(self, s, u=0.0):
        """The point u metres to the right of the line at chainage s."""
        (e, n), (de, dn) = kt_at(s)
        e, n = e + dn * u - self.mid[0], n - de * u - self.mid[1]
        return e * self.cos - n * self.sin, e * self.sin + n * self.cos

    def turn(self, s):
        """How far the line is turned clockwise from the piece's z at chainage s, degrees."""
        _, (de, dn) = kt_at(s)
        return math.degrees(math.atan2(de * self.cos - dn * self.sin, de * self.sin + dn * self.cos))

    def place(self, sx, sz):
        """Latitude and longitude of the model's middle, after the shift finish() took off."""
        x, z = -sx, sz
        e, n = self.mid[0] + x * self.cos + z * self.sin, self.mid[1] - x * self.sin + z * self.cos
        return KT_O[0] + n / 111320.0, KT_O[1] + e / (111320.0 * math.cos(math.radians(KT_O[0])))


def kt_sweep(m, f, mat, stations, section, caps=True):
    """A convex cross section [(u, y) ...] drawn along the line through the stations; section(s) gives it at chainage s."""
    rings = []
    for s in stations:
        rings.append([(*f.at(s, u), y) for u, y in section(s)])
    rings = [[(x, y, z) for x, z, y in ring] for ring in rings]
    n = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        c = tuple(math.fsum(p[k] for p in a + b) / (2 * n) for k in range(3))
        for i in range(n):
            j = (i + 1) % n
            m.face(mat, [a[i], a[j], b[j], b[i]], c)
    if caps:
        for ring, other in ((rings[0], rings[1]), (rings[-1], rings[-2])):
            m.face(mat, ring, tuple(math.fsum(p[k] for p in other) / n for k in range(3)))


def kt_strip(m, f, mat, s0, s1, u0, u1, lift=0.02):
    """A painted line on the road."""
    n = max(1, int(math.ceil((s1 - s0) / 20.0)))
    cuts = [s0 + (s1 - s0) * k / n for k in range(n + 1)]
    for a, b in zip(cuts, cuts[1:]):
        pts = [(f.at(s, u), kt_road(s) + lift) for s, u in ((a, u0), (a, u1), (b, u1), (b, u0))]
        m.face(mat, [(p[0], y, p[1]) for p, y in pts], (pts[0][0][0], pts[0][1] - 5.0, pts[0][0][1]))


def kt_block(m, f, mat, s, u, width, along, y0, y1, shift=0.0, top=None):
    """A box square to the line at chainage s: u its middle to the right, width across, along along, `shift` its middle forward."""
    turn = f.turn(s)
    x, z = f.at(s, u)
    a = math.radians(turn)
    x, z = x + shift * math.sin(a), z + shift * math.cos(a)
    if top is None:
        obox(m, mat, x, z, width / 2, along / 2, turn, y0, y1)
        return
    s_, c = math.sin(a), math.cos(a)
    pts = []
    for y, w in ((y0, width), (y1, top)):
        for p, q in ((-w / 2, -along / 2), (w / 2, -along / 2), (w / 2, along / 2), (-w / 2, along / 2)):
            pts.append((x + p * c + q * s_, y, z - p * s_ + q * c))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def kt_depth(s):
    """The depth of the cantilevered north viaduct's box: 8 m at its piers, 3.4 m in mid span, a parabola between."""
    piers = [KT_M1] + [KT_M1 - d for d in KT_NORTH[:8]]              # M1, N15 ... N9, N8
    for a, b in zip(piers, piers[1:]):
        if b <= s <= a:
            half = 59.5
            d = min(s - b if b != piers[-1] else half, a - s if a != KT_M1 else half)
            return 3.4 + 4.6 * (1.0 - min(d, half) / half) ** 2
    return 3.4


def kt_steps(s0, s1, step):
    n = max(1, int(math.ceil((s1 - s0) / step - 1e-9)))
    return [s0 + (s1 - s0) * k / n for k in range(n + 1)]


def kt_surface(m, f, s0, s1, half):
    """The road with its parapets, its median barrier and its lines."""
    cuts = kt_steps(s0, s1, 15.0)

    def rect(u0, u1, y0, y1):
        return lambda s: [(u0, kt_road(s) + y0), (u1, kt_road(s) + y0), (u1, kt_road(s) + y1), (u0, kt_road(s) + y1)]

    kt_sweep(m, f, "asphalt", cuts, rect(-10.0, 10.0, -0.12, 0.0))
    kt_sweep(m, f, "concrete_light", cuts, rect(-0.3, 0.3, 0.0, 0.9))
    for s in (-1, 1):
        u0, u1 = sorted((s * 10.0, s * KT_HALF))
        kt_sweep(m, f, "concrete_light", cuts, rect(u0, u1, -0.12, 0.8))
        rail = sorted((s * 10.17, s * 10.27))
        kt_sweep(m, f, "steel", kt_steps(s0, s1, 45.0), rect(rail[0], rail[1], 1.0, 1.1))
        kt_strip(m, f, "paint_white", s0, s1, s * 8.95 - 0.1, s * 8.95 + 0.1)
        kt_strip(m, f, "paint_white", s0, s1, s * 1.55 - 0.1, s * 1.55 + 0.1)
        k = math.ceil(s0 / 15.0)
        while k * 15.0 + 5.0 < s1:
            kt_strip(m, f, "paint_white", k * 15.0, k * 15.0 + 5.0, s * 5.25 - 0.08, s * 5.25 + 0.08)
            k += 1


def kt_lamps(m, f, light_id, s0, s1):
    s = 60.0 * math.ceil((s0 + 8.0) / 60.0)
    while s < s1 - 8.0:
        x, z = f.at(s)
        lamp(light_id, m, x, kt_road(s) + 0.9, z, 9.5)
        s += 60.0


def kt_slab(m, f, s0, s1):
    """The viaducts' concrete slab, thin at its edges."""
    def section(s):
        y = kt_road(s) - 0.12
        return [(-KT_HALF, y), (KT_HALF, y), (KT_HALF, y - 0.3), (-KT_HALF, y - 0.3)]

    kt_sweep(m, f, "concrete", kt_steps(s0, s1, 15.0), section)


def kt_beams(m, f, a, b, depth):
    """A span of nine precast beams under the slab, straight from pier to pier, with a cross beam at each end."""
    def level(s, d):
        return kt_road(s) - 0.42 - d

    for k in range(9):
        u = -9.2 + 2.3 * k
        kt_sweep(m, f, "concrete_light", [a, b],
                 lambda s: [(u - 0.32, level(s, 0.0)), (u + 0.32, level(s, 0.0)), (u + 0.32, level(s, depth)), (u - 0.32, level(s, depth))])


def kt_pier_beam(m, f, s, kind, depth, halves=(-1, 1)):
    """A pier under the precast beams: its hammerhead and its shafts. halves: which side of its axis along the line to draw."""
    top = kt_road(s) - 0.42 - depth
    whole = len(halves) == 2
    shift = 0.0 if whole else halves[0] / 4.0

    def part(mat, u, width, along, y0, y1, wide=None):
        kt_block(m, f, mat, s, u, width, along if whole else along / 2, y0, y1, 0.0 if whole else shift * along, wide)

    across, along, n = kind
    part("concrete", 0.0, min(across, 9.0) + 1.0 if n == 1 else 12.6, 2.9, top - 2.7, top - 1.1, 19.6)
    part("concrete", 0.0, 19.6, 2.9, top - 1.1, top)
    if n == 1:
        part("concrete", 0.0, across, along, KT_FOOT, top - 2.7)
    else:
        for k in range(n):
            x, z = f.at(s, -4.8 + 9.6 * k / (n - 1))
            m.frustum("concrete", x, z, 0.7, 0.7, KT_FOOT, top - 2.6, seg=10)


def kt_box_viaduct(m, f, s0, s1):
    """The north viaduct built out from its piers: one box of varying depth under wide brackets."""
    cuts = set(kt_steps(s0, s1, 12.0)) | {KT_M1 - d for d in KT_NORTH[:8] if s0 < KT_M1 - d < s1}
    cuts = sorted(cuts)

    def brackets(s):
        y = kt_road(s) - 0.42
        return [(-KT_HALF, y), (KT_HALF, y), (5.7, y - 0.65), (-5.7, y - 0.65)]

    def box(s):
        y = kt_road(s) - 1.07
        return [(-5.4, y), (5.4, y), (4.8, y + 1.07 - kt_depth(s)), (-4.8, y + 1.07 - kt_depth(s))]

    kt_sweep(m, f, "concrete", cuts, brackets)
    kt_sweep(m, f, "concrete_light", cuts, box)


def kt_pier_box(m, f, s, twin, halves=(-1, 1)):
    top = kt_road(s) - kt_depth(s) + 0.3
    if twin:
        for t in (-1, 1):
            kt_block(m, f, "concrete", s, 0.0, 9.0, 1.8, KT_FOOT, top, t * 3.3)
        kt_block(m, f, "concrete", s, 0.0, 11.0, 11.0, KT_FOOT, 2.0)
    elif len(halves) == 2:
        kt_block(m, f, "concrete", s, 0.0, 9.6, 5.0, KT_FOOT, top)
    else:
        kt_block(m, f, "concrete", s, 0.0, 9.6, 2.5, KT_FOOT, top, halves[0] * 1.25)


def kt_viaduct_south(m, f, first, last):
    """The south viaduct from support `first` to support `last` (0 is the pylon, 35 the abutment)."""
    st = [KT_M2] + [KT_M2 + d for d in KT_SOUTH]
    kt_slab(m, f, st[first], st[last])
    for i in range(first, last):
        kt_beams(m, f, st[i], st[i + 1], 2.7 if i < 12 else 2.0)
    for i in range(max(first, 1), min(last, 34) + 1):
        kind = (9.0, 2.8, 1) if i <= 5 else (9.0, 2.5, 1) if i <= 12 else (8.0, 1.8, 1) if i <= 27 else (0.0, 0.0, 4)
        halves = (1,) if i == first and first else (-1,) if i == last and last < 35 else (-1, 1)
        kt_pier_beam(m, f, st[i], kind, 2.7 if i <= 12 else 2.0, halves)


def kt_abutment(m, f, s, sign):
    """The end of a viaduct: a wall under the beams and its wings, back from the last joint."""
    y = kt_road(s) - 0.42
    kt_block(m, f, "concrete", s, 0.0, 20.8, 1.6, KT_FOOT, y - 2.0, -sign * 0.8)
    for t in (-1, 1):
        kt_block(m, f, "concrete", s, t * 10.1, 0.6, 7.0, KT_FOOT, y - 2.0, -sign * 3.5)


def kt_north_real(m):
    f = KT_FRAMES["north"]
    kt_surface(m, f, KT_N0, KT_CUT_N, KT_HALF)
    n8 = KT_M1 - 853.0
    kt_slab(m, f, KT_N0, KT_CUT_N)
    kt_box_viaduct(m, f, n8, KT_CUT_N)
    supports = [KT_N0 + 30.0 * k for k in range(9)]                   # N0 ... N8
    for a, b in zip(supports, supports[1:]):
        kt_beams(m, f, a, b, 2.0)
    kinds = {1: (0.0, 0.0, 2), 2: (0.0, 0.0, 2), 3: (0.0, 0.0, 2), 4: (0.0, 0.0, 4), 5: (0.0, 0.0, 4), 6: (8.0, 1.8, 1),
             7: (8.0, 1.8, 1)}
    for i, kind in kinds.items():
        kt_pier_beam(m, f, supports[i], kind, 2.0)
    kt_block(m, f, "concrete", n8, 0.0, 8.5, 2.8, KT_FOOT, kt_road(n8) - 3.4 - 0.05)
    kt_block(m, f, "concrete", n8, 0.0, 20.0, 1.4, kt_road(n8) - 3.4 - 0.05, kt_road(n8) - 2.45, -0.7)
    for k in range(3, 7):                                             # N12 ... N9 on twin blades
        kt_pier_box(m, f, KT_M1 - KT_NORTH[k], True)
    kt_pier_box(m, f, KT_CUT_N, False, (-1,))
    kt_abutment(m, f, KT_N0, -1)
    kt_lamps(m, f, KT_ID + "-north", KT_N0, KT_CUT_N)


def kt_south_real(m):
    f = KT_FRAMES["south"]
    kt_surface(m, f, KT_CUT_S, KT_S35, KT_HALF)
    kt_viaduct_south(m, f, 8, 35)
    kt_abutment(m, f, KT_S35, 1)
    kt_lamps(m, f, KT_ID + "-south", KT_CUT_S, KT_S35)


def kt_cable(s):
    """The main cables between the pylons: a parabola, 2.7 m over the road at its lowest."""
    mid = (KT_M1 + KT_M2) / 2
    u = (s - mid) / (KT_MAIN / 2)
    low = kt_road(mid) + 2.7
    return low + (KT_SADDLE - low) * u * u


def kt_main_real(m):
    f = KT_FRAMES["main"]
    kt_surface(m, f, KT_CUT_N, KT_CUT_S, KT_HALF)
    # the viaducts under the backstays
    kt_slab(m, f, KT_CUT_N, KT_M1)
    kt_box_viaduct(m, f, KT_CUT_N, KT_M1)
    kt_pier_box(m, f, KT_CUT_N, False, (1,))
    for d in KT_NORTH[:2]:
        kt_pier_box(m, f, KT_M1 - d, False)
    kt_viaduct_south(m, f, 0, 8)
    # the steel box over the bay, its edges sharp against the wind
    cuts = kt_steps(KT_M1, KT_M2, 24.0)

    def steel(s):
        y = kt_road(s) - 0.12
        return [(-11.3, y), (11.3, y), (KT_HALF_BOX, y - 1.2), (7.6, y - 2.88), (-7.6, y - 2.88), (-KT_HALF_BOX, y - 1.2)]

    kt_sweep(m, f, "paint_grey", cuts, steel)
    # the cables and their hangers, every 12 m
    hangers = [KT_M1 + 10.0 + 12.0 * k for k in range(56)]
    points = [KT_M1] + hangers[1::2] + [KT_M2]
    for t in (-1, 1):
        u = t * KT_CABLE_X
        run = [(s, kt_cable(s)) for s in points]
        for (a, ya), (b, yb) in zip(run, run[1:]):
            (xa, za), (xb, zb) = f.at(a, u), f.at(b, u)
            m.tube("steel", (xa, ya, za), (xb, yb, zb), 0.32, 0.32, seg=6)
        for s in hangers:
            x, z = f.at(s, u)
            m.beam("steel", (x, kt_road(s) - 0.9, z), (x, kt_cable(s), z), 0.14)
        for tower, splay, sign in ((KT_M1, KT_SPLAYS[0], -1), (KT_M2, KT_SPLAYS[1], 1)):
            (xa, za), (xb, zb) = f.at(tower, u), f.at(splay + sign * 1.0, u)
            m.tube("steel", (xa, KT_SADDLE, za), (xb, 25.0, zb), 0.32, 0.32, seg=6)
    # the pylons: two legs leaning in, a cross beam under the road and one at the top
    for s in (KT_M1, KT_M2):
        _, z = f.at(s)
        x0, _ = f.at(s)
        foot = KT_CABLE_X + 0.037 * (KT_TOWER_H - KT_FOOT)
        for t in (-1, 1):
            m.taper("concrete_light", 5.0, 5.0, KT_FOOT, KT_TOWER_H - 1.0, z - 3.5, z + 3.5, z - 3.5, z + 3.5,
                    cx=x0 + t * foot, cx1=x0 + t * KT_CABLE_X)
            beacon(KT_ID, m, x0 + t * KT_CABLE_X, KT_TOWER_H - 1.0, z)
        low = kt_road(s) - KT_BOX - 1.1
        m.box("concrete_light", x0 - 14.4, x0 + 14.4, low - 6.0, low, z - 2.9, z + 2.9)
        m.box("concrete_light", x0 - 10.4, x0 + 10.4, KT_TOWER_H - 8.0, KT_TOWER_H - 2.0, z - 2.9, z + 2.9)
        for t in (-1, 1):
            m.box("concrete_dark", x0 + t * 8.0 - 1.0, x0 + t * 8.0 + 1.0, low, low + 0.98, z - 1.0, z + 1.0)       # bearings
            m.box("concrete", x0 + t * 17.7 - 7.5, x0 + t * 17.7 + 7.5, KT_FOOT, 3.0, z - 11.0, z + 11.0)
        m.box("concrete", x0 - 10.3, x0 + 10.3, KT_FOOT, 2.6, z - 4.5, z + 4.5)
    # the round anchor blocks: the splay chambers of the two cables rise from each towards its pylon
    for s, sign in ((KT_ANCHORS[0], 1), (KT_ANCHORS[1], -1)):
        x, z = f.at(s)
        m.frustum("concrete", x, z, KT_ANCHOR_R, KT_ANCHOR_R, KT_FOOT, 10.0, seg=28)
        for t in (-1, 1):
            cx = x + t * KT_CABLE_X
            z0, z1 = sorted((z - sign * 17.0, z + sign * 16.0))
            back, front = (z0, z1) if sign > 0 else (z1, z0)
            half = 5.2
            pts = [(cx - half, 10.0, back), (cx + half, 10.0, back), (cx + half, 10.0, front), (cx - half, 10.0, front),
                   (cx - half, 17.0, back), (cx + half, 17.0, back), (cx + half, 27.0, front - sign * 2.0), (cx - half, 27.0, front - sign * 2.0)]
            m.solid("concrete_light", pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    kt_lamps(m, f, KT_ID, KT_CUT_N, KT_CUT_S)


KT_FRAMES = {"north": KtFrame(KT_N0, KT_CUT_N), "main": KtFrame(KT_CUT_N, KT_CUT_S, bearing(KT_LINE.at(940), KT_LINE.at(2060))),
             "south": KtFrame(KT_CUT_S, KT_S35)}


def kt_tables(pid, f, s0, s1, solids, under):
    """[clearance] and the road deck of a piece; solids: (chainage, u, half width, half length, top)."""
    sx, sz = SHIFTS[pid]

    def game(s, u=0.0):
        x, z = f.at(s, u)
        return -x - sx + 0.0, z - sz

    sol = []
    for s, u, hw, hd, top in solids:
        a = math.radians(f.turn(s))
        c, n = abs(math.cos(a)), abs(math.sin(a))
        sol.append((*game(s, u), hw * c + hd * n, hw * n + hd * c, top))
    deck = [(*game(s), under(s)) for s in kt_steps(s0, s1, 20.0)]
    line = [(game(s)[0], kt_road(s), game(s)[1]) for s in kt_steps(s0, s1, 12.0)]
    return "\n".join(["[clearance]", f"solids = {rows(sol)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(KT_HALF_BOX if pid == KT_ID else KT_HALF)}",
                      "deck_x = 0.0", f"deck_depth_m = {num(KT_BOX + 1.1)}", "", "[deck-road]"] + KT_ROAD_DECK
                     + ["line = " + rows(line), ""])


def kt_piece(pid, part, real, name, description, s0, s1, solids, under):
    f = KT_FRAMES[part]

    def build(m):
        real(m)
        finish(m, pid)

    build(lowpoly.Mesh())
    LIGHTS.pop(pid, None)
    lat, lon = f.place(*SHIFTS[pid])
    PACK["assets"].append(dict(
        id=pid, name=name, description=description + RIGHTS_NOTE, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=build,
        real_name=KT_REAL, location=dict(latitude=lat, longitude=lon, heading_deg=f.heading, osm="way/378386159"),
        broadcast=None, structure=dict(road_speed_kmh=60, datum="sea")))
    EXTRA[pid] = kt_tables(pid, f, s0, s1, solids, under) + ("" if pid == KT_ID else "\n" + NOT_VISITED)


def kt_under(s):
    """The underside of what carries the road at chainage s."""
    if KT_M1 <= s <= KT_M2:
        return kt_road(s) - KT_BOX
    if s < KT_M1:
        return kt_road(s) - (kt_depth(s) if s >= KT_M1 - 853.0 else 2.42)
    return kt_road(s) - (3.12 if s <= KT_M2 + 540.0 else 2.42)


def kt_solids_main():
    out = []
    for s in (KT_M1, KT_M2):
        for t in (-1, 1):
            out.append((s, t * 15.0, 4.8, 4.0, KT_TOWER_H))
    for s in KT_ANCHORS:
        out.append((s, 0.0, KT_ANCHOR_R, KT_ANCHOR_R, 27.0))
    out += [(KT_M1 - d, 0.0, 4.8, 2.5, kt_under(KT_M1 - d)) for d in KT_NORTH[:2]] + [kt_half(KT_CUT_N, 4.8, 2.5, 1)]
    return out + [(KT_M2 + d, 0.0, 9.8, 1.45, kt_under(KT_M2 + d)) for d in KT_SOUTH[:7]] + [kt_half(KT_CUT_S, 9.8, 1.45, -1)]


def kt_half(s, hw, hd, side):
    """The box of the half that a piece draws of the pier it shares with the next piece, on its own side of s (1 after, -1 before)."""
    return (s + side * hd / 2, 0.0, hw, hd / 2, kt_under(s))


kt_piece(
    KT_ID, "main", kt_main_real, "Maputo-Katembe Bridge",
    "The suspension bridge over Maputo Bay between Maputo and Katembe, opened in 2018: a main span of 680 m, 60 m over the ships, "
    "between two pylons 141 m high, its cables carried down over the first spans of the viaducts to two round anchor blocks. It "
    "carries the trunk road on two carriageways. The viaducts on either side are pieces of their own.",
    KT_CUT_N, KT_CUT_S, kt_solids_main(), kt_under)
kt_piece(
    KT_ID + "-north", "north", kt_north_real, "Maputo-Katembe Bridge, north viaduct",
    "The viaduct that climbs from Maputo in a wide curve to the suspension bridge over the bay: eight short spans on beams and then "
    "spans of 119 m built out from their piers, 780 m of its 1.1 km.",
    KT_N0, KT_CUT_N,
    [kt_half(KT_CUT_N, 4.8, 2.5, -1)] + [(KT_M1 - d, 0.0, 4.8, 5.0, kt_under(KT_M1 - d)) for d in KT_NORTH[3:7]] + [(KT_M1 - d, 0.0, 9.8, 1.45, kt_under(KT_M1 - d)) for d in KT_NORTH[7:]],
    kt_under)
kt_piece(
    KT_ID + "-south", "south", kt_south_real, "Maputo-Katembe Bridge, south viaduct",
    "The viaduct that comes down from the suspension bridge over the bay to Katembe: spans of 45 m and 30 m on beams, 870 m of its "
    "1.2 km.",
    KT_CUT_S, KT_S35, [kt_half(KT_CUT_S, 9.8, 1.45, 1)] + [(KT_M2 + d, 0.0, 9.8, 1.45, kt_under(KT_M2 + d)) for d in KT_SOUTH[8:]], kt_under)

SITES[KT_ID] = {
    "name": "Maputo-Katembe Bridge", "real_name": KT_REAL, "main": KT_ID,
    "description": "The suspension bridge over Maputo Bay as one landmark, with the viaducts that bring the road up to it from Maputo and Katembe.",
    "pieces": [KT_ID + "-north", KT_ID, KT_ID + "-south"], "ground": None,
}


# =============================================================================
# Estação Central dos Caminhos de Ferro de Maputo (1910)
# =============================================================================

ST_ID = "maputo-railway-station"
ST_LAT, ST_LON, ST_HEADING = -25.9708373, 32.5640784, 124.0
ST_OUTLINE = [(-25.9706435, 32.5645543), (-25.9708069, 32.5648249), (-25.9709138, 32.5647496), (-25.9708796, 32.5646992),
              (-25.9709904, 32.5646093), (-25.9710308, 32.5646699), (-25.9711557, 32.564581), (-25.9711119, 32.564515),
              (-25.9712473, 32.5644086), (-25.971282, 32.5644696), (-25.971373, 32.5643999), (-25.9711959, 32.5641305),
              (-25.9711319, 32.5641805), (-25.9711852, 32.5642733), (-25.9710856, 32.5643421), (-25.9704447, 32.5633318),
              (-25.9703015, 32.5634407), (-25.9709127, 32.5644795), (-25.9707812, 32.56457), (-25.9707253, 32.5644844)]
ST_EAVES = 10.0                        # two storeys (Wikidata) to the cornice (estimate)


def station_real(m):
    o = (ST_LAT, ST_LON)
    pts = outline_xz(o, ST_HEADING, ST_OUTLINE)
    # The wing along the platforms (the outline's corners 14 to 17) is lower: draw the whole outline at its height, then the
    # front building over it.
    outline_prism(m, "render_cream", pts, 0.0, 8.0, roof="concrete_dark")
    front = [p for i, p in enumerate(pts) if i not in (15, 16)]
    outline_prism(m, "render_cream", front, 0.0, ST_EAVES, roof="concrete_dark")
    # the cornice and parapet along the front building
    walls(m, "trim_white", front, ST_EAVES, ST_EAVES + 0.8)
    # windows of the two storeys along the recessed stretches of the front (corners 2-3... are the recesses' faces)
    for i0, i1 in ((3, 4), (7, 8)):
        (xa, za), (xb, zb) = pts[i0], pts[i1]
        x0, x1, zr = min(xa, xb), max(xa, xb), max(za, zb)
        for k in range(int((x1 - x0) // 4.0)):
            cx = x0 + 2.0 + 4.0 * k + ((x1 - x0) % 4.0) / 2
            m.box("window", cx - 0.8, cx + 0.8, 1.2, 4.2, zr, zr + 0.06)
            m.box("window", cx - 0.8, cx + 0.8, 6.0, 9.0, zr, zr + 0.06)
    # the three pavilions on the front (+z, towards the square): the outline's projecting bays (corners 1-2, 5-6 and
    # 9-10), taller than the rest (heights estimated)
    for (i0, i1, top) in ((1, 2, 13.0), (5, 6, 16.0), (9, 10, 13.0)):
        sel = pts[i0:i1 + 1]
        x0, x1 = min(p[0] for p in sel), max(p[0] for p in sel)
        z1 = max(p[1] for p in sel)
        m.box("render_cream", x0, x1, 0.0, top, z1 - 14.0, z1)
        m.box("trim_white", x0 - 0.3, x1 + 0.3, top, top + 0.8, z1 - 14.3, z1 + 0.3)
        for k in range(int((x1 - x0) // 4.0)):
            cx = x0 + 2.0 + 4.0 * k + ((x1 - x0) % 4.0) / 2
            m.box("window", cx - 0.8, cx + 0.8, 2.0, 5.0, z1, z1 + 0.06)
            m.box("window", cx - 0.8, cx + 0.8, 6.5, 9.5, z1, z1 + 0.06)
        if top == 16.0:
            cxm, czm = (x0 + x1) / 2, z1 - 7.0
            m.frustum("render_cream", cxm, czm, 5.5, 5.5, top + 0.8, top + 3.0, seg=16)
            m.ellipsoid("copper_green", cxm, top + 3.0, czm, 5.5, 5.5, 5.5, seg=16, rings=8)
            m.frustum("copper_green", cxm, czm, 0.8, 0.1, top + 8.0, top + 9.0, seg=8)
            m.box("door", cxm - 2.5, cxm + 2.5, 0.0, 6.0, z1, z1 + 0.08)


def station_build(m):
    station_real(m)
    finish(m, ST_ID)


ST_LAT2, ST_LON2 = origin_at(station_build, ST_ID, ST_LAT, ST_LON, ST_HEADING)


@landmark(
    ST_ID, "Maputo Railway Station",
    "Maputo's railway terminus on Praça dos Trabalhadores, opened in 1910 and run by Caminhos de Ferro de Moçambique: a "
    "Beaux-Arts building of two storeys with three pavilions on its front to the square and a long wing along the platforms. "
    "The Pretoria-Maputo, Goba and Limpopo railways end here; it is still in use.",
    "Maputo Railway Station",
    dict(latitude=ST_LAT2, longitude=ST_LON2, heading_deg=ST_HEADING, osm="way/248970809"),
    storeys=2, jobs=60, basement_levels=0, depth_m=4.0)
def maputo_station(m):
    station_build(m)


EXTRA[ST_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Fortaleza de São Miguel, Luanda
# =============================================================================

FORT_ID = "fortaleza-de-sao-miguel"
FORT_LAT, FORT_LON = -8.8077552, 13.2232012    # node 7246710027 (tourism=attraction, the fortress's Wikidata id)
FORT_OUTER_WALL = [(-8.8092344, 13.2234004), (-8.8091947, 13.2236172), (-8.808726, 13.2238624), (-8.8083147, 13.2239302),
                   (-8.8081636, 13.2238246), (-8.8078622, 13.2238386), (-8.8075903, 13.2239136), (-8.807554, 13.2238613),
                   (-8.8074107, 13.2236606), (-8.8072734, 13.2237045), (-8.8072182, 13.2236575), (-8.8072083, 13.2233919),
                   (-8.8071685, 13.2233207), (-8.8070352, 13.2232024), (-8.8068726, 13.2231827), (-8.8068375, 13.2231654),
                   (-8.8066213, 13.2231845), (-8.8065951, 13.2231868), (-8.8065281, 13.2230068), (-8.8066018, 13.2228935),
                   (-8.8067456, 13.222843), (-8.8068029, 13.222781), (-8.8068175, 13.2227652), (-8.8068182, 13.2226696),
                   (-8.8068766, 13.222623), (-8.8068619, 13.2224507), (-8.8068923, 13.2223065), (-8.8069443, 13.2222646),
                   (-8.8070458, 13.2222633), (-8.807122, 13.2223309), (-8.8071848, 13.2224023), (-8.8073025, 13.2224873),
                   (-8.8075285, 13.2224932), (-8.8076486, 13.2225622), (-8.8077741, 13.2226179), (-8.8082834, 13.2227672),
                   (-8.8084979, 13.2227556), (-8.8087204, 13.2227748), (-8.8092351, 13.2231858)]
FORT_RING_IN = [(-8.807028, 13.2230442), (-8.8069053, 13.2227391), (-8.8069732, 13.222702), (-8.8069865, 13.222384),
                (-8.807268, 13.2226097), (-8.8075095, 13.2225903), (-8.8076728, 13.2227625), (-8.8083012, 13.2228973),
                (-8.8084152, 13.2228743), (-8.8086305, 13.2229068), (-8.8085611, 13.2231069), (-8.8084437, 13.2231118),
                (-8.8084546, 13.2236341), (-8.8085736, 13.2236364), (-8.8086489, 13.2238291), (-8.8084397, 13.2238487),
                (-8.8084193, 13.2238635), (-8.8083043, 13.2237774), (-8.8081598, 13.2236909), (-8.8078588, 13.2236895),
                (-8.8076392, 13.2238202), (-8.8075859, 13.2235449), (-8.8073861, 13.223417), (-8.807433, 13.2231451),
                (-8.8072824, 13.22293)]
FORT_HOUSE = [(-8.8075971, 13.2232965), (-8.8077025, 13.2230304), (-8.8079151, 13.2231166), (-8.8078097, 13.2233827)]
FORT_BARRACKS = [(-8.8083135, 13.223758), (-8.8084247, 13.2238349), (-8.8084213, 13.2236776), (-8.8083382, 13.2235566),
                 (-8.8083382, 13.2231655), (-8.8084221, 13.2230469), (-8.8084217, 13.2228986), (-8.8083168, 13.2229471),
                 (-8.8083159, 13.2230718), (-8.8082329, 13.223072), (-8.8082349, 13.2233291), (-8.8082351, 13.2233834),
                 (-8.8082347, 13.2236563), (-8.8083119, 13.223656)]
FORT_RAMPART = 9.0                              # estimate


def fort_real(m):
    o = (FORT_LAT, FORT_LON)
    outer = outline_xz(o, 0.0, FORT_OUTER_WALL)
    inner = outline_xz(o, 0.0, FORT_RING_IN)
    ring_prism(m, "render_ochre", outer, inner, 0.0, FORT_RAMPART, roof="gravel")
    # the parapet on the outer edge: a band of short wall pieces just inside it
    n = len(outer)
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        if length < 1.0:
            continue
        ang = math.degrees(math.atan2(xb - xa, zb - za))
        ux, uz = (xb - xa) / length, (zb - za) / length
        sign = 1.0 if signed_area(outer) > 0 else -1.0
        nx, nz = -uz * sign, ux * sign                 # towards the inside
        cx, cz = (xa + xb) / 2 + nx * 0.6, (za + zb) / 2 + nz * 0.6
        obox(m, "render_cream", cx, cz, 0.6, length / 2, ang, FORT_RAMPART, FORT_RAMPART + 1.4)
    # the central building (relation 6431074) with a hipped roof, and the barracks along the south wall
    house = outline_xz(o, 0.0, FORT_HOUSE)
    outline_prism(m, "whitewash", house, 0.0, 8.0)
    cx = sum(p[0] for p in house) / 4
    cz = sum(p[1] for p in house) / 4
    top = [(cx + (x - cx) * 0.35, cz + (z - cz) * 0.35) for x, z in house]
    m.solid("terracotta", [(x, 8.0, z) for x, z in house] + [(x, 12.0, z) for x, z in top],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    barracks = outline_xz(o, 0.0, FORT_BARRACKS)
    outline_prism(m, "whitewash", barracks, 0.0, 6.0, roof="terracotta")
    # the gate: a passage through the north rampart, marked by a portal on its face (stylised)
    gx, gz = max(outer, key=lambda p: p[1])
    m.box("render_cream", gx - 4.0, gx + 4.0, 0.0, FORT_RAMPART + 2.5, gz - 1.0, gz + 0.6)
    m.box("door", gx - 2.0, gx + 2.0, 0.0, 4.5, gz + 0.6, gz + 0.7)


def fort_build(m):
    fort_real(m)
    finish(m, FORT_ID)


FORT_LAT2, FORT_LON2 = origin_at(fort_build, FORT_ID, FORT_LAT, FORT_LON, 0.0)


@landmark(
    FORT_ID, "Fortress of São Miguel",
    "Luanda's Portuguese fortress: a ring of bastioned ramparts round a courtyard, with a central building and barracks "
    "inside. It houses the Museum of the Armed Forces.",
    "Fortress of São Miguel",
    dict(latitude=FORT_LAT2, longitude=FORT_LON2, heading_deg=0.0, osm="way/1124468591"),
    storeys=1, jobs=25, basement_levels=0, depth_m=4.0)
def fortaleza_de_sao_miguel(m):
    fort_build(m)


EXTRA[FORT_ID] = attraction("museum", 600, 75, True)


# =============================================================================
# Grande Mosquée de Djenné (1907)
# =============================================================================

DJ_ID = "great-mosque-of-djenne"
DJ_LAT, DJ_LON, DJ_HEADING = 13.9050989, -4.5554401, 91.0     # relation 11916275; the east front
DJ_OUTER = [(13.9048745, -4.5554284), (13.9048714, -4.5552427), (13.9049543, -4.5552412), (13.9049537, -4.5552034),
            (13.9050112, -4.5552024), (13.9050116, -4.5552269), (13.9050824, -4.5552256), (13.9050818, -4.55519),
            (13.9051356, -4.5551891), (13.905136, -4.5552106), (13.9052131, -4.5552093), (13.9052122, -4.5551605),
            (13.9052635, -4.5551596), (13.9052645, -4.5552152), (13.9053333, -4.5552139), (13.9053348, -4.5553053),
            (13.905352, -4.555305), (13.9053526, -4.5553435), (13.9053317, -4.5553438), (13.9053326, -4.5553994),
            (13.9053619, -4.5553989), (13.9053627, -4.555442), (13.9053308, -4.5554426), (13.9053354, -4.5557118),
            (13.9048399, -4.5557206), (13.904835, -4.5554291)]
DJ_COURT = [(13.9053062, -4.5556769), (13.9052981, -4.5554649), (13.9048689, -4.5554823), (13.904877, -4.5556943)]
DJ_PLINTH, DJ_HALF = 3.0, 37.5           # the plinth's height (estimate); 75 m a side (Wikidata)
DJ_WALL, DJ_H = 10.0, 16.0               # OSM height; Wikidata height


def djenne_real(m):
    o = (DJ_LAT, DJ_LON)
    outer = outline_xz(o, DJ_HEADING, DJ_OUTER)
    court = outline_xz(o, DJ_HEADING, DJ_COURT)
    xs, zs = [p[0] for p in outer], [p[1] for p in outer]
    mx, mz = (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2
    m.box("render_ochre", mx - DJ_HALF, mx + DJ_HALF, 0.0, DJ_PLINTH, mz - DJ_HALF, mz + DJ_HALF)
    ring_prism(m, "render_ochre", outer, court, DJ_PLINTH, DJ_WALL, roof="render_ochre")
    # the pinnacles along the outer parapet, every 3 m
    n = len(outer)
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        for k in range(int(length // 3.0)):
            f = (k + 0.5) / max(1, int(length // 3.0))
            px, pz = xa + (xb - xa) * f, za + (zb - za) * f
            m.frustum("render_ochre", px, pz, 0.45, 0.15, DJ_WALL, DJ_WALL + 1.6, seg=4)
    # the three towers of the east front (+z): the outline's projections, rising to 16 m with conical tops
    towers = []
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        if za > max(zs) - 5.0 and zb > max(zs) - 5.0 and abs(xb - xa) > 3.0:
            towers.append(((xa + xb) / 2, max(za, zb), abs(xb - xa)))
    for x, z, w in towers:
        m.taper("render_ochre", w + 1.0, w * 0.6, DJ_PLINTH, DJ_H - 2.5, z - 7.0, z, z - 6.0, z - 1.2, cx=x)
        m.frustum("render_ochre", x, z - 3.6, w * 0.3, 0.1, DJ_H - 2.5, DJ_H, seg=6)
        m.frustum("paint_white", x, z - 3.6, 0.12, 0.1, DJ_H - 0.2, DJ_H, seg=4)
        for y in (6.0, 9.0, 12.0):                     # toron: palm-wood beams through the tower's walls
            for dx in (-w * 0.3, 0.0, w * 0.3):
                m.box("timber", x + dx - 0.1, x + dx + 0.1, y - 0.1, y + 0.1, z - 0.2, z + 0.8)
    # toron along the long walls
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        if length < 10.0:
            continue
        ux, uz = (xb - xa) / length, (zb - za) / length
        sign = 1.0 if signed_area(outer) > 0 else -1.0
        nx, nz = uz * sign, -ux * sign
        for k in range(int(length // 4.0)):
            f = (k + 0.5) / int(length // 4.0)
            px, pz = xa + (xb - xa) * f, za + (zb - za) * f
            m.beam("timber", (px - nx * 0.2, 7.0, pz - nz * 0.2), (px + nx * 0.8, 7.0, pz + nz * 0.8), 0.2)


def djenne_build(m):
    djenne_real(m)
    finish(m, DJ_ID)


DJ_LAT2, DJ_LON2 = origin_at(djenne_build, DJ_ID, DJ_LAT, DJ_LON, DJ_HEADING)


@landmark(
    DJ_ID, "Great Mosque of Djenné",
    "The mosque of Djenné in Mali, built of adobe in 1906 and 1907 in the Sudano-Sahelian style, 75 m long and wide: its prayer "
    "hall and courtyard stand behind an east front of three tower-like minarets 16 m high, the walls bristling with palm-wood "
    "beams and crowned with pinnacles. Part of the Old Towns of Djenné World Heritage Site.",
    "Great Mosque of Djenné",
    dict(latitude=DJ_LAT2, longitude=DJ_LON2, heading_deg=DJ_HEADING, osm="relation/11916275"),
    storeys=1, jobs=10, basement_levels=0, depth_m=2.0)
def great_mosque_of_djenne(m):
    djenne_build(m)


EXTRA[DJ_ID] = attraction("landmark", 1500, 45, True)


# =============================================================================
# Victoria Falls Bridge (Ralph Freeman, 1905; its deck raised and widened in 1930)
# =============================================================================
#
# One builder draws both states: the steelwork of 1905 is the same, the floor on it is not.

VF_ID = "victoria-falls-bridge"
VF_1905 = "victoria-falls-bridge-1905"
VF_A, VF_B = (-17.9290267, 25.8577111), (-17.9275457, 25.8565992)     # the road's ends (way 22083857), Zimbabwe to Zambia
VF_HEADING = 324.46
VF_OUTLINE = [(-17.9275659, 25.8565695), (-17.9275507, 25.8565919), (-17.9275457, 25.8565992), (-17.9275286, 25.8566244),
              (-17.9290108, 25.8577345), (-17.9290267, 25.8577111), (-17.9290312, 25.8577044), (-17.9290481, 25.8576796)]
VF_CLEAR = 128.0                       # Wikidata: the deck's underside over the river
VF_ROAD = VF_CLEAR + 2.0               # today's road and foot of the rails (the floor's depth is an estimate)
VF_RAISED = 1.40                       # 4 ft 7 in: the rails' level raised in 1930 (ASCE)
VF_SPAN = 152.4                        # the arch between its bearings, 500 ft
VF_PANELS = 20                         # of 25 ft
VF_ZC = 3.81                           # the arch's middle: the south end span, 87 ft 6 in, is longer than the north one, 62 ft 6 in
VF_ENDS = (-(VF_SPAN / 2 + 26.67) + VF_ZC, VF_SPAN / 2 + 19.05 + VF_ZC)
VF_TOP = 127.2                         # the top chord's axis, under the floor of 1905
VF_RISE, VF_CROWN_DEPTH = 27.43, 4.57  # 90 ft and 15 ft: 32 m from the bearings to the top chord
VF_SPRING = VF_TOP - VF_CROWN_DEPTH - VF_RISE
VF_HALF_TOP, VF_HALF_FOOT = 4.19, 8.19  # half the distance between the two ribs: 27 ft 6 in at the top, 53 ft 9 in at the bearings
VF_STEEL = "paint_silver"              # a silver grey since 1905


def vf_frame():
    lat, lon = (VF_A[0] + VF_B[0]) / 2, (VF_A[1] + VF_B[1]) / 2
    pts = outline_xz((lat, lon), VF_HEADING, VF_OUTLINE)
    xs, zs = [p[0] for p in pts], [p[1] for p in pts]
    return (lat, lon), (min(xs) + max(xs)) / 2, (max(zs) - min(zs)) / 2


VF_ORIGIN, VF_XC, VF_HALF_LEN = vf_frame()
# The two states: half the floor's width, the level of the road and of the rails' foot, the tracks' centre lines, the road's.
VF_NOW = dict(id=VF_ID, half=6.53, level=VF_ROAD, under=VF_CLEAR, tracks=(VF_XC - 2.9,), road=VF_XC + 2.3)
VF_THEN = dict(id=VF_1905, half=4.55, level=VF_ROAD - VF_RAISED, under=VF_CLEAR - 0.4, tracks=(VF_XC - 2.0, VF_XC + 2.0), road=None)


def vf_low(z):
    """The arch's lower chord: a parabola through its bearings and its crown."""
    u = (z - VF_ZC) / (VF_SPAN / 2)
    return VF_TOP - VF_CROWN_DEPTH - VF_RISE * u * u


def vf_x(s, y):
    """The rib on side s at height y: the two lean towards each other from the bearings up."""
    return VF_XC + s * (VF_HALF_TOP + (VF_TOP - y) / (VF_RISE + VF_CROWN_DEPTH) * (VF_HALF_FOOT - VF_HALF_TOP))


def vf_steelwork(m):
    """The arch of 1905, its spandrels braced in N panels, and the two end spans on girders."""
    def at(s, y, z):
        return (vf_x(s, y), y, z)

    zs = [VF_ZC - VF_SPAN / 2 + VF_SPAN * k / VF_PANELS for k in range(VF_PANELS + 1)]
    lows = [vf_low(z) for z in zs]
    half = VF_PANELS // 2
    for s in (-1, 1):
        for k in range(VF_PANELS):
            m.beam(VF_STEEL, at(s, lows[k], zs[k]), at(s, lows[k + 1], zs[k + 1]), 0.92)          # the hollow rib, 3 ft square
            m.beam(VF_STEEL, at(s, VF_TOP, zs[k]), at(s, VF_TOP, zs[k + 1]), 0.7)
            outer, inner = (k, k + 1) if k < half else (k + 1, k)                                 # built out as two cantilevers:
            m.beam(VF_STEEL, at(s, VF_TOP, zs[outer]), at(s, lows[inner], zs[inner]), 0.5)        # ties from the top down to the rib
        for k, z in enumerate(zs):
            m.beam(VF_STEEL, at(s, lows[k], z), at(s, VF_TOP, z), 0.8 if k in (0, VF_PANELS) else 0.52)
        for k in list(range(4)) + list(range(VF_PANELS - 4, VF_PANELS)):                          # struts half way up the tall panels
            m.beam(VF_STEEL, at(s, (lows[k] + VF_TOP) / 2, zs[k]), at(s, (lows[k + 1] + VF_TOP) / 2, zs[k + 1]), 0.3)
    for k, z in enumerate(zs):
        m.beam(VF_STEEL, at(-1, lows[k], z), at(1, lows[k], z), 0.45)
        if VF_TOP - lows[k] > 8.0:                                                                # sway bracing between the ribs
            for s in (-1, 1):
                m.beam(VF_STEEL, at(s, lows[k], z), at(-s, VF_TOP, z), 0.3)
    for k in range(VF_PANELS):                                                                    # wind bracing in the arch's soffit
        s = 1 if k % 2 else -1
        m.beam(VF_STEEL, at(s, lows[k], zs[k]), at(-s, lows[k + 1], zs[k + 1]), 0.3)
    # the end spans: girders 12 ft 6 in deep from the arch's end posts to the abutments
    foot = VF_TOP - 3.81
    for z0, z1, n in ((VF_ENDS[0], zs[0], 7), (zs[-1], VF_ENDS[1], 5)):
        cuts = [z0 + (z1 - z0) * k / n for k in range(n + 1)]
        for s in (-1, 1):
            x = VF_XC + s * VF_HALF_TOP
            m.beam(VF_STEEL, (x, VF_TOP, z0), (x, VF_TOP, z1), 0.6)
            m.beam(VF_STEEL, (x, foot, z0), (x, foot, z1), 0.6)
            for k in range(n):
                up, down = (VF_TOP, foot) if k % 2 else (foot, VF_TOP)
                m.beam(VF_STEEL, (x, up, cuts[k]), (x, down, cuts[k + 1]), 0.35)
            for z in cuts[1:-1]:
                m.beam(VF_STEEL, (x, foot, z), (x, VF_TOP, z), 0.35)
        for z in cuts[1:-1]:
            m.beam(VF_STEEL, (VF_XC - VF_HALF_TOP, foot, z), (VF_XC + VF_HALF_TOP, foot, z), 0.3)


def vf_rock(m, st):
    """The bearings on the gorge's walls and the abutments at its rims, drawn down to the river: on a real map they are in the rock."""
    L = VF_HALF_LEN
    for s, end in ((-1, VF_ENDS[0]), (1, VF_ENDS[1])):
        z = VF_ZC + s * VF_SPAN / 2
        for t in (-1, 1):
            x = VF_XC + t * VF_HALF_FOOT
            m.taper("basalt_brown", 8.0, 4.2, 0.0, VF_SPRING - 2.6, z - 5.0 + s * 3.0, z + 5.0 + s * 3.0, z - 2.4, z + 2.4,
                    cx=x + t * 1.0, cx1=x)
            m.box("concrete", x - 1.7, x + 1.7, VF_SPRING - 2.6, VF_SPRING - 1.0, z - 1.9, z + 1.9)
            m.taper("iron", 2.0, 1.0, VF_SPRING - 1.0, VF_SPRING - 0.1, z - 1.0, z + 1.0, z - 0.4, z + 0.4, cx=x)
        z0, z1 = sorted((s * L, end - s * 1.0))
        foot = sorted((s * L, s * (L - 9.0)))
        m.taper("basalt_brown", 17.0, 2 * st["half"], 0.0, VF_TOP - 4.4, foot[0], foot[1], z0, z1, cx=VF_XC)
        z2, z3 = sorted((s * L, end))
        m.box("concrete", VF_XC - st["half"], VF_XC + st["half"], VF_TOP - 4.4, st["level"] - 0.35, z2, z3)


def vf_railing(m, st, posts, bars):
    """Open railings along both edges of the floor."""
    L, y = VF_HALF_LEN, st["level"]
    n = 72
    for s in (-1, 1):
        x = VF_XC + s * (st["half"] - 0.08)
        for k in range(n + 1):
            z = -L + 0.05 + (2 * L - 0.1) * k / n
            m.box(VF_STEEL, x - 0.05, x + 0.05, y, y + posts, z - 0.05, z + 0.05)
        for h in bars:
            m.box(VF_STEEL, x - 0.04, x + 0.04, y + h - 0.04, y + h + 0.04, -L, L)


def vf_real(m, st):
    L, xc, half, y = VF_HALF_LEN, VF_XC, st["half"], st["level"]
    e0, e1 = VF_ENDS
    vf_steelwork(m)
    vf_rock(m, st)
    # the floor: cross girders on the top chords, stringers under the rails, and the slab or the planks
    for k in range(53):
        z = e0 + 1.0 + (e1 - e0 - 2.0) * k / 52
        m.box(VF_STEEL, xc - half + 0.1, xc + half - 0.1, y - 0.85, y - 0.35, z - 0.18, z + 0.18)
    for s in (-1, 1):
        x = xc + s * VF_HALF_TOP
        if y - 0.85 > VF_TOP + 0.4:
            m.box(VF_STEEL, x - 0.25, x + 0.25, VF_TOP + 0.35, y - 0.85, e0, e1)                  # the girders that raised it in 1930
        x0, x1 = sorted((xc + s * (half - 0.14), xc + s * half))
        m.box(VF_STEEL, x0, x1, y - 0.75, y, e0, e1)                                              # the edge girders
    if st["road"] is not None:
        rx = st["tracks"][0]
        kerb = rx + 1.75
        m.box("concrete_light", xc - half + 0.14, xc + half - 0.14, y - 0.35, y - 0.2, -L, L)
        m.box("concrete", xc - half + 0.14, rx - 1.75, y - 0.2, y + 0.12, -L, L)                  # the west walkway
        m.box("gravel", rx - 1.75, kerb, y - 0.2, y, -L, L)
        m.box("asphalt", kerb, xc + half - 1.7, y - 0.2, y, -L, L)
        m.box("concrete", xc + half - 1.7, xc + half - 0.14, y - 0.2, y + 0.12, -L, L)            # the east walkway
        sleepers_z(m, rx, y + 0.02, -L, L, length=2.1)                                            # Cape-gauge sleepers (#988)
        for k in range(17):                                                                       # the edge line between road and railway
            z = -L + 6.0 + (2 * L - 12.0) * k / 16
            m.box("paint_white", kerb + 0.25, kerb + 0.37, y, y + 0.02, z - 3.0, z + 3.0)
        vf_railing(m, st, 1.2, (0.35, 0.62, 0.9, 1.16))
    else:
        m.box("timber", xc - half + 0.14, xc + half - 0.14, y - 0.35, y - 0.12, -L, L)            # creosoted planks
        for k in range(100):
            z = -L + 1.0 + (2 * L - 2.0) * k / 99
            m.box("timber_dark", xc - half + 0.14, xc + half - 0.14, y - 0.12, y - 0.09, z - 0.45, z + 0.45)
        for rx in st["tracks"]:
            for r in (-1, 1):                                                                     # baulks along the rails, in steel troughs
                x = rx + r * 1.067 / 2
                m.box("timber_dark", x - 0.18, x + 0.18, y - 0.12, y, -L, L)
        vf_railing(m, st, 1.1, (0.55, 1.06))
    for rx in st["tracks"]:
        for r in (-1, 1):
            x = rx + r * 1.067 / 2
            m.box("steel", x - 0.05, x + 0.05, y, y + 0.15, -L, L)


def vf_tables(st, attraction_table):
    sx, sz = SHIFTS[st["id"]]

    def at(x, z):
        return (-x - sx + 0.0, z - sz)

    L = VF_HALF_LEN
    solids = []
    for s in (-1, 1):
        z = VF_ZC + s * VF_SPAN / 2
        for t in (-1, 1):
            gx, gz = at(VF_XC + t * VF_HALF_FOOT, z)
            solids.append((gx, gz, 4.5, 6.0, VF_SPRING))
        gx, gz = at(VF_XC, s * (L - 3.0))
        solids.append((gx, gz, 8.5, 3.0, VF_CLEAR - 0.5))
    deck = [(at(VF_XC, z)[1], st["under"]) for z in (-L, 0.0, L)]
    mid = math.fsum(st["tracks"]) / len(st["tracks"])
    rail = [(at(mid, z)[0], st["level"] + 0.15, at(mid, z)[1]) for z in (-L, L)]
    out = [
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(st['half'])}",
        f"deck_x = {num(at(VF_XC, 0.0)[0])}",
        f"deck_depth_m = {num(st['level'] - st['under'] + 1.2)}",
        "",
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        f"tracks = {len(st['tracks'])}",
        'electrification = "none"',
        "gauge_mm = 1067",
        f"line = {rows(rail)}",
        "",
    ]
    if st["road"] is not None:
        road = [(at(st["road"], z)[0], st["level"], at(st["road"], z)[1]) for z in (-L, L)]
        out += [
            "[deck-road]",
            'network = "road"',
            'preset = "core.trunk-road"',
            "lanes = [1, 1]",
            "lane_width_m = 2.5",
            "alternating = true",  # one lane taken in turns, signals at both ends (issue #926)
            f"line = {rows(road)}",
            "",
        ]
    return "\n".join(out + [attraction_table])


def vf_register(st, name, description, real_name, structure, attraction_table):
    def build(m):
        vf_real(m, st)
        finish(m, st["id"])

    lat, lon = origin_at(build, st["id"], VF_ORIGIN[0], VF_ORIGIN[1], VF_HEADING)
    landmark(st["id"], name, description, real_name,
             dict(latitude=lat, longitude=lon, heading_deg=VF_HEADING, osm="way/1425593384"),
             structure=structure, storeys=1, jobs=0, basement_levels=0, depth_m=4.0)(build)
    EXTRA[st["id"]] = vf_tables(st, attraction_table)


vf_register(
    VF_NOW, "Victoria Falls Bridge",
    "The steel arch bridge over the Zambezi's gorge below the Victoria Falls, on the border between Zimbabwe and Zambia, designed "
    "by Ralph Freeman and opened in 1905: an arch of 152 m between its bearings, 202 m from end to end. Since its deck was raised "
    "and widened in 1930 it carries, 128 m above the river, a single railway track (1067 mm gauge, not electrified), one lane of "
    "road for both directions and a walkway on each side.",
    "Victoria Falls Bridge", dict(road_speed_kmh=60), attraction("landmark", 800, 30, True))
vf_register(
    VF_THEN, "Victoria Falls Bridge (1905)",
    "The steel arch bridge over the Zambezi's gorge below the Victoria Falls as it was opened in September 1905, for the railway "
    "alone: two tracks (1067 mm gauge, not electrified) on timber baulks over a narrow floor of planks, 1.4 m lower than today's "
    "deck. There is no road on it.",
    "Victoria Falls Bridge (1905)", dict(datum="ground"), attraction("landmark", 400, 30, True))

STAGES[VF_ID] = {
    "upgrade": 8,
    "earlier": [{
        "id": VF_1905, "name": "Victoria Falls Bridge (1905)",
        "description": "The bridge as opened in 1905, for the railway only: two tracks on a narrow deck of timber.",
        "pieces": [VF_1905], "main": VF_1905, "ground": None, "since": "1905-09", "price": 30,
    }],
}


# =============================================================================
# Fort Sao Sebastiao, Ilha de Mocambique (1558)
# =============================================================================
#
# The rampart is one ring between the outer wall (way 206235094, without its two outworks) and the courtyard's edge (the inner
# sides of the four rampart buildings, ways 327712540, 327712541, 327712544 and 327962378).

SS_ID = "fortaleza-de-sao-sebastiao"
SS_LAT, SS_LON = -15.0288, 40.7434             # a point in the courtyard, the model's drawing origin
SS_HEADING = 298.0                             # square to the west curtain, the one with the gate (nodes of way 206235094)
SS_OUTER = [(-15.0296547, 40.742165), (-15.0295283, 40.742773), (-15.0292772, 40.7428417), (-15.0293042, 40.7430265),
            (-15.029353, 40.7432704), (-15.029521, 40.7437033), (-15.0295926, 40.7436775), (-15.0295873, 40.7435382),
            (-15.0296547, 40.7435114), (-15.029893, 40.7439889), (-15.0295633, 40.7441257), (-15.0295239, 40.7440495),
            (-15.0291438, 40.7442909), (-15.0291672, 40.7443449), (-15.0290078, 40.7444695), (-15.0288853, 40.7443241),
            (-15.0289268, 40.7442705), (-15.0288669, 40.7441944), (-15.0284113, 40.743616), (-15.0280046, 40.74338),
            (-15.0279553, 40.7434283), (-15.0276756, 40.7432164), (-15.0276885, 40.7431842), (-15.0281444, 40.7429857),
            (-15.02816, 40.7430367), (-15.0286781, 40.7431198), (-15.0290278, 40.7429267), (-15.029178, 40.7424627),
            (-15.0291241, 40.7424327), (-15.0294112, 40.7421435)]
SS_COURT = [(-15.0291188, 40.74306), (-15.0287479, 40.7432653), (-15.0281379, 40.743199), (-15.0280675, 40.7432946),
            (-15.0284527, 40.7435465), (-15.0289959, 40.7441899), (-15.0290613, 40.7441485), (-15.0293385, 40.7439876),
            (-15.0294573, 40.7439298), (-15.0293905, 40.7437749), (-15.0293683, 40.7437838), (-15.0291974, 40.7433591),
            (-15.0291461, 40.7430918)]
# the platform at the island's tip with the chapel: its outer edge, then back along the rampart
SS_TIP = [(-15.0295633, 40.7441257), (-15.0296214, 40.7442406), (-15.0292846, 40.7444282), (-15.028977, 40.7445733),
          (-15.0288864, 40.7446971), (-15.0288163, 40.7446865), (-15.0287958, 40.7445414), (-15.0288591, 40.7442848),
          (-15.0288403, 40.74426), (-15.0288669, 40.7441944), (-15.0289268, 40.7442705), (-15.0288853, 40.7443241),
          (-15.0290078, 40.7444695), (-15.0291672, 40.7443449), (-15.0291438, 40.7442909), (-15.0295239, 40.7440495)]
SS_TIP_OUTER = 9                               # its first nine edges are open to the sea
SS_FORECOURT = [(-15.0289615, 40.7429633), (-15.0288669, 40.7428638), (-15.0289373, 40.7427997), (-15.0290696, 40.7424091)]
SS_CHURCH = [(-15.0286892, 40.7433036), (-15.0287298, 40.7434936), (-15.028513, 40.7435433), (-15.0285046, 40.7435044),
             (-15.0284211, 40.7435236), (-15.0283888, 40.7433725)]                                   # way 206237222
SS_CHAPEL = [(-15.0288104, 40.7445264), (-15.0288295, 40.7445396), (-15.028881, 40.7444596), (-15.0289394, 40.7444999),
             (-15.0288599, 40.7446232), (-15.0288291, 40.7446293), (-15.0288057, 40.7446131), (-15.0288019, 40.7445823),
             (-15.0287828, 40.7445691)]                                                              # way 327575277
SS_CISTERN = [(-15.0289603, 40.7439902), (-15.0292452, 40.7438239), (-15.0293385, 40.7439876), (-15.0290613, 40.7441485)]
SS_H = 11.0                                    # the ramparts' walk over the ground (estimate)
SS_BATTER, SS_PARAPET = 0.9, 1.0               # estimates
SS_TIP_H = 3.5                                 # estimate


def ss_real(m):
    o = (SS_LAT, SS_LON)
    outer = outline_xz(o, SS_HEADING, SS_OUTER)
    court = outline_xz(o, SS_HEADING, SS_COURT)
    top = inset(outer, SS_BATTER)
    # the ramparts: sloping walls, a cordon under the parapet, the walk, the parapet with its embrasures and guns
    battered(m, "coral_stone", outer, top, 0.0, SS_H)
    band(m, "render_cream", inset(outer, SS_BATTER - 0.22), top, SS_H - 0.45, SS_H)
    ring_top(m, "paving", top, court, SS_H)
    guns = parapet(m, "coral_stone", top, inset(outer, SS_BATTER + SS_PARAPET), SS_H, 0.6, 1.6, 6.5, 1.3)
    for k, (x, z, deg) in enumerate(guns):
        if k % 2 == 0:
            cannon(m, x, z, deg, SS_H)
    # sentry boxes on the bastions' points (stylised)
    for i in (0, 9, 14, 21, 29):
        sentry_box(m, "render_cream", top[i][0], top[i][1], SS_H)
    # the courtyard: its limewashed fronts with a cornice, the doors and windows of the vaulted rooms under the ramparts
    walls(m, "render_cream", court, 0.0, SS_H, outward=False)
    band(m, "trim_white", court, inset(court, 0.3), SS_H - 0.5, SS_H + 0.25)
    ccw = court if signed_area(court) > 0 else list(reversed(court))
    flat(m, "gravel", ear_clip(ccw), 0.1)
    for i in range(len(court)):
        (ax, az), (ux, uz), (nx, nz), length = edge_frame(court, i)
        n = int((length - 3.0) // 5.0)
        deg = math.degrees(math.atan2(-nx, -nz))
        for k in range(max(0, n)):
            s = length * (k + 0.5) / n
            px, pz = ax + ux * s, az + uz * s
            panel(m, "door", px, pz, deg, 1.7, 0.1, 3.4)
            panel(m, "window", px, pz, deg, 1.3, 6.0, 8.2)
    # the ramp up to the ramparts, along the courtyard's south side
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(court, 10)
    s0, s1, w = 7.0, length - 5.0, 3.6
    quad = [(ax + ux * s - nx * v, az + uz * s - nz * v) for s, v in ((s0, 0.0), (s1, 0.0), (s1, w), (s0, w))]
    m.solid("coral_stone", [(x, 0.0, z) for x, z in quad] + [(quad[1][0], SS_H, quad[1][1]), (quad[2][0], SS_H, quad[2][1])],
            [(0, 1, 2, 3), (1, 2, 5, 4), (0, 3, 5, 4), (0, 1, 4), (3, 2, 5)])
    # the gate in the west curtain: a portal with pilasters and a pediment, its passage dark, the Portuguese arms over it
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(outer, 25)
    deg = math.degrees(math.atan2(nx, nz))
    s = length - 4.8                                                   # where the path (way 327575273) goes in
    gx, gz = ax + ux * s, az + uz * s
    px, pz = turned(gx, gz, deg, 0.0, -0.6)
    obox(m, "render_cream", px, pz, 3.6, 1.1, deg, 0.0, 8.2)
    fx, fz = turned(gx, gz, deg, 0.0, 0.5)
    for u in (-2.9, 2.9):
        qx, qz = turned(fx, fz, deg, u, 0.0)
        obox(m, "trim_white", qx, qz, 0.4, 0.25, deg, 0.0, 7.4)
    obox(m, "trim_white", fx, fz, 3.8, 0.35, deg, 7.4, 8.2)
    a, b = turned(fx, fz, deg, -3.8, 0.35), turned(fx, fz, deg, 3.8, 0.35)
    c, d = turned(fx, fz, deg, 3.8, -1.4), turned(fx, fz, deg, -3.8, -1.4)
    quad_gable(m, "trim_white", [a, b, c, d], 8.2, 2.0)
    panel(m, "door", fx, fz, deg, 3.2, 0.0, 4.6)
    panel(m, "stone_masonry", fx, fz, deg, 1.4, 5.2, 6.9, proud=0.15)
    # the forecourt before it: a low wall, open where the path comes in
    fore = outline_xz(o, SS_HEADING, SS_FORECOURT)
    for (xa, za), (xb, zb) in zip(fore, fore[1:]):
        obox(m, "coral_stone", (xa + xb) / 2, (za + zb) / 2, 0.5, math.hypot(xb - xa, zb - za) / 2 + 0.5,
             math.degrees(math.atan2(xb - xa, zb - za)), 0.0, 3.2)
    # the church of Sao Sebastiao in the courtyard: a gabled nave, a lower chancel, a bell gable over the door
    ch = outline_xz(o, SS_HEADING, SS_CHURCH)
    corner = (ch[0][0] + (ch[5][0] - ch[0][0]) * 0.72, ch[0][1] + (ch[5][1] - ch[0][1]) * 0.72)
    nave, chancel = [ch[0], ch[1], ch[2], corner], [corner, ch[3], ch[4], ch[5]]
    outline_prism(m, "whitewash", nave, 0.0, 9.0)
    quad_gable(m, "terracotta", nave, 9.0, 4.2)
    outline_prism(m, "whitewash", chancel, 0.0, 6.5)
    quad_gable(m, "terracotta", chancel, 6.5, 3.2)
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(ch, 0)
    deg = math.degrees(math.atan2(nx, nz))
    cx, cz = ax + ux * length / 2, az + uz * length / 2
    quad = [turned(cx, cz, deg, u, v) for u, v in ((-length / 2, 0.5), (length / 2, 0.5), (length / 2, -0.5), (-length / 2, -0.5))]
    m.solid("whitewash", [(x, y, z) for y in (0.0, 9.6) for x, z in quad]
            + [turned(cx, cz, deg, 0.0, v)[0:1] + (14.6,) + turned(cx, cz, deg, 0.0, v)[1:2] for v in (0.5, -0.5)],
            [(0, 1, 2, 3), (0, 1, 5, 8, 4), (3, 2, 6, 9, 7), (1, 2, 6, 5), (0, 3, 7, 4), (4, 7, 9, 8), (5, 6, 9, 8)])
    bx, bz = turned(cx, cz, deg, 0.0, 0.0)
    obox(m, "whitewash", bx, bz, 1.5, 0.5, deg, 13.4, 16.6)
    panel(m, "window", *turned(cx, cz, deg, 0.0, 0.5), deg, 1.2, 14.2, 16.0)
    quad_gable(m, "trim_white", [turned(cx, cz, deg, u, v) for u, v in ((-1.8, 0.6), (1.8, 0.6), (1.8, -0.6), (-1.8, -0.6))], 16.6, 1.0)
    fx, fz = turned(cx, cz, deg, 0.0, 0.5)
    panel(m, "trim_white", fx, fz, deg, 4.0, 0.0, 5.6, proud=0.12)
    panel(m, "door", fx, fz, deg, 2.8, 0.0, 5.0, proud=0.2)
    panel(m, "window", fx, fz, deg, 1.8, 7.6, 10.0)
    for u in (-6.0, 6.0):
        panel(m, "window", *turned(fx, fz, deg, u, 0.0), deg, 1.3, 4.4, 7.0)
    for i in (1, 3):                                                   # the nave's two long sides
        (ax, az), (ux, uz), (nx, nz), length = edge_frame(nave, i)
        for k in range(4):
            s = length * (k + 0.5) / 4
            panel(m, "window", ax + ux * s, az + uz * s, math.degrees(math.atan2(nx, nz)), 1.2, 4.0, 7.0)
    # the open cistern (way 327575278)
    pool = outline_xz(o, SS_HEADING, SS_CISTERN)
    band(m, "coral_stone", pool, inset(pool, 0.7), 0.0, 1.1)
    w = inset(pool, 0.7)
    flat(m, "water", ear_clip(w if signed_area(w) > 0 else list(reversed(w))), 0.7)
    # the platform at the island's tip, reaching under the rampart, its breastwork and the chapel of Nossa Senhora do Baluarte
    tip = outline_xz(o, SS_HEADING, SS_TIP)
    n = len(tip)
    (ax, az), (bx, bz) = tip[-2], tip[-1]                              # its last corner a little further, inside the bastion
    f = 1.0 + 2.5 / math.hypot(bx - ax, bz - az)
    tip[-1] = (ax + (bx - ax) * f, az + (bz - az) * f)
    plate = inset(tip, [-0.8 if SS_TIP_OUTER <= i < n - 1 else 0.0 for i in range(n)])
    outline_prism(m, "coral_stone", plate, 0.0, SS_TIP_H, roof="gravel")
    parapet(m, "coral_stone", plate, inset(plate, 0.8), SS_TIP_H, 0.5, 1.2, 7.0, 1.2, range(SS_TIP_OUTER))
    chapel = outline_xz(o, SS_HEADING, SS_CHAPEL)
    y = SS_TIP_H + 5.6
    outline_prism(m, "whitewash", chapel, 0.0, y, roof="paving")
    band(m, "trim_white", inset(chapel, -0.2), chapel, y - 0.4, y)
    parapet(m, "whitewash", chapel, inset(chapel, 0.4), y, 0.35, 1.05, 1.6, 0.6)
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(chapel, 2)       # the door towards the fort (south-west)
    deg = math.degrees(math.atan2(nx, nz))
    dx, dz = ax + ux * length / 2, az + uz * length / 2
    panel(m, "trim_white", dx, dz, deg, 2.6, SS_TIP_H, SS_TIP_H + 3.6, proud=0.1)
    panel(m, "door", dx, dz, deg, 1.7, SS_TIP_H, SS_TIP_H + 3.0, proud=0.18)
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(chapel, 3)
    for k in range(3):
        s = length * (k + 0.5) / 3
        panel(m, "window", ax + ux * s, az + uz * s, math.degrees(math.atan2(nx, nz)), 0.8, SS_TIP_H + 2.0, SS_TIP_H + 4.0)
    for la, lo in ((-15.02905, 40.74335), (-15.02845, 40.74335), (-15.02882, 40.74372)):
        x, z = real_xz(o, SS_HEADING, la, lo)
        lamp(SS_ID, m, x, 0.1, z, height=5.0)


def ss_build(m):
    ss_real(m)
    finish(m, SS_ID)


SS_LAT2, SS_LON2 = origin_at(ss_build, SS_ID, SS_LAT, SS_LON, SS_HEADING)


@landmark(
    SS_ID, "Fort São Sebastião",
    "The Portuguese fortress on the northern tip of the Island of Mozambique, begun in 1558: ramparts with four bastions, the "
    "largest towards the town and the harbour, round a courtyard with a church and an open cistern. On the platform outside, at "
    "the water, stands the chapel of Nossa Senhora do Baluarte of 1522. Part of a World Heritage Site.",
    "Fort Sao Sebastiao",
    dict(latitude=SS_LAT2, longitude=SS_LON2, heading_deg=SS_HEADING, osm="way/206235094"),
    storeys=2, jobs=15, basement_levels=0, depth_m=3.0)
def fortaleza_de_sao_sebastiao(m):
    ss_build(m)


EXTRA[SS_ID] = attraction("landmark", 400, 75, True)


# =============================================================================
# Royal Fortress of Sao Filipe, Cidade Velha (1587 to 1593)
# =============================================================================
#
# The wall is way 77275911; the high platform along its east (land) side is way 160660880, on the same nodes. The nodes of a few
# breaks shorter than 4 m are left out.

SF_ID = "fortaleza-real-de-sao-filipe"
SF_LAT, SF_LON = 14.9163, -23.6018             # a point in the enclosure, the model's drawing origin
SF_HEADING = 72.5                              # square to the land front between its bastions (nodes of way 77275911)
SF_OUTER = [(14.9163438, -23.6024287), (14.9164008, -23.6023819), (14.9164453, -23.6019147), (14.9165067, -23.6019058),
            (14.9165585, -23.6017609), (14.9165099, -23.6017489), (14.91661, -23.6016152), (14.9165894, -23.6015456),
            (14.9163713, -23.601542), (14.9163602, -23.6015983), (14.9160982, -23.6015126), (14.9161313, -23.6014524),
            (14.9159817, -23.6013224), (14.9158635, -23.6014978), (14.9159122, -23.6015481), (14.915751, -23.6016728),
            (14.9157066, -23.6016295), (14.9155706, -23.6016681), (14.9155571, -23.6017049), (14.9156844, -23.6018466),
            (14.9158814, -23.6020231), (14.9160104, -23.6021103), (14.9159676, -23.6021657), (14.9161227, -23.6023362),
            (14.9162387, -23.6023316)]
SF_HIGH_EDGES = (6, 19)                        # the platform runs from edge 5 (partly) to corner 19 of the wall
SF_HIGH_NW = (14.9165955, -23.6016334)         # where it leaves the wall, on edge 5
SF_HIGH_IN = [(14.9160001, -23.6015036), (14.9161406, -23.6015765), (14.9161341, -23.6016101), (14.9164821, -23.6017075),
              (14.9165515, -23.6016216)]
SF_LOW, SF_TOP = 7.0, 10.0                     # the ground inside and the platform, over the foot of the walls (estimates)
SF_BATTER = 0.12                               # metres in for each metre up (estimate)
SF_PARAPET = 0.9
SF_WAY = [(14.9160731, -23.602223), (14.9162207, -23.6022956), (14.9162526, -23.602203), (14.9161675, -23.6019578),
          (14.9162454, -23.6018303), (14.9164132, -23.6018494), (14.9165054, -23.6017207)]     # way 197244268, to the platform
SF_CISTERN = (14.916167, -23.602013)           # node 13502439201


def sf_real(m):
    o = (SF_LAT, SF_LON)
    at = lambda la, lo: real_xz(o, SF_HEADING, la, lo)
    stone, light = "basalt_brown", "basalt_light"
    outer = outline_xz(o, SF_HEADING, SF_OUTER)
    n = len(outer)
    low = inset(outer, SF_BATTER * SF_LOW)
    # the whole enclosure is filled to the level of its yard, as on its hill, behind sloping walls
    battered(m, stone, outer, low, 0.0, SF_LOW)
    flat(m, "gravel", ear_clip(low if signed_area(low) > 0 else list(reversed(low))), SF_LOW)
    # the high platform along the land front: the wall's own outer edges go on up; its inner side is upright
    (ax, az), (ux, uz), _, _ = edge_frame(outer, 5)
    qx, qz = at(*SF_HIGH_NW)
    s = (qx - ax) * ux + (qz - az) * uz
    nodes = [(ax + ux * s, az + uz * s)] + outer[SF_HIGH_EDGES[0]:SF_HIGH_EDGES[1] + 1] + outline_xz(o, SF_HEADING, SF_HIGH_IN)
    out_edges = SF_HIGH_EDGES[1] - SF_HIGH_EDGES[0] + 1
    k = len(nodes)
    walk = lambda d: inset(nodes, [d if i < out_edges else 0.0 for i in range(k)])
    p0, p1 = walk(SF_BATTER * SF_LOW), walk(SF_BATTER * SF_TOP)
    battered(m, stone, p0, p1, SF_LOW, SF_TOP)
    flat(m, "paving", ear_clip(p1 if signed_area(p1) > 0 else list(reversed(p1))), SF_TOP)
    band(m, light, walk(SF_BATTER * SF_TOP - 0.2), p1, SF_TOP - 0.4, SF_TOP, range(out_edges))
    guns = parapet(m, stone, p1, walk(SF_BATTER * SF_TOP + SF_PARAPET), SF_TOP, 0.6, 1.5, 6.0, 1.2, range(out_edges))
    for x, z, deg in guns:
        cannon(m, x, z, deg, SF_TOP)
    # the lower wall on the cliffs round the rest, with its own parapet
    rest = [i for i in range(n) if not SF_HIGH_EDGES[0] <= i < SF_HIGH_EDGES[1] and i != 5]
    band(m, light, inset(outer, SF_BATTER * SF_LOW - 0.2), low, SF_LOW - 0.4, SF_LOW, rest)
    inner = inset(outer, SF_BATTER * SF_LOW + SF_PARAPET)
    guns = parapet(m, stone, low, inner, SF_LOW, 0.7, 1.7, 8.0, 1.2, rest)
    for i, (x, z, deg) in enumerate(guns):
        if i % 2 == 0:
            cannon(m, x, z, deg, SF_LOW)
    # and on the stretch of edge 5 before the platform
    f = s / edge_frame(outer, 5)[3]
    stretch = [low[5], (low[5][0] + (low[6][0] - low[5][0]) * f, low[5][1] + (low[6][1] - low[5][1]) * f),
               (inner[5][0] + (inner[6][0] - inner[5][0]) * f, inner[5][1] + (inner[6][1] - inner[5][1]) * f), inner[5]]
    poly_prism(m, stone, stretch, SF_LOW, SF_LOW + 1.7)
    # sentry boxes on the corners (stylised)
    for x, z, y in [(p1[i][0], p1[i][1], SF_TOP) for i in (2, 7, 13)] + [(low[i][0], low[i][1], SF_LOW) for i in (0, 22, 23)]:
        sentry_box(m, light, x, z, y)
    # the gate beside the north bastion (node 2075192986): an arched portal in the land front
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(outer, 7)
    deg = math.degrees(math.atan2(nx, nz))
    gx, gz = ax + ux * 6.0, az + uz * 6.0
    obox(m, light, *turned(gx, gz, deg, 0.0, -0.6), 2.6, 1.0, deg, 0.0, 6.4)
    obox(m, light, *turned(gx, gz, deg, 0.0, -0.6), 2.9, 1.2, deg, 6.4, 6.9)
    fx, fz = turned(gx, gz, deg, 0.0, 0.4)
    panel(m, "stone_masonry", fx, fz, deg, 3.4, 0.0, 4.9, proud=0.1)
    panel(m, "door", fx, fz, deg, 2.5, 0.0, 4.3, proud=0.18)
    # the stairs from the yard to the platform, along its inner side
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(nodes, out_edges)
    for j in range(10):
        s0 = 14.0 + 0.6 * j
        cx, cz = ax + ux * (s0 + 0.3) + nx * 1.4, az + uz * (s0 + 0.3) + nz * 1.4
        obox(m, light, cx, cz, 1.4, 0.3, math.degrees(math.atan2(ux, uz)), SF_LOW, SF_LOW + 0.3 * (j + 1))
    # inside: the barracks against the platform, the governor's house, the chapel's roofless walls, the brick cistern
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(nodes, k - 3)
    quad = [(ax + ux * a + nx * b, az + uz * a + nz * b) for a, b in ((3.0, 0.6), (27.0, 0.6), (27.0, 7.2), (3.0, 7.2))]
    outline_prism(m, "render_cream", quad, SF_LOW, SF_LOW + 3.2)
    quad_gable(m, "terracotta", [quad[1], quad[2], quad[3], quad[0]], SF_LOW + 3.2, 2.2, eaves=0.4)
    (bx, bz), (vx, vz), (wx, wz), blen = edge_frame(quad, 2)
    for j in range(6):
        t = blen * (j + 0.5) / 6
        panel(m, "door" if j % 3 == 1 else "window", bx + vx * t, bz + vz * t, math.degrees(math.atan2(wx, wz)), 1.1,
              SF_LOW + (0.0 if j % 3 == 1 else 1.0), SF_LOW + 2.4, arched=False)

    def ruin(la, lo, deg, hw, hd, t, h, mat):
        cx, cz = at(la, lo)
        for u, v, a, b in ((0.0, hd - t, hw, t), (0.0, t - hd, hw, t), (hw - t, 0.0, t, hd - 2 * t), (t - hw, 0.0, t, hd - 2 * t)):
            obox(m, mat, *turned(cx, cz, deg, u, v), a, b, deg, SF_LOW, SF_LOW + h)
        return cx, cz

    # the paved way (way 197244268) and the passage it takes under the platform to the gate
    way = outline_xz(o, SF_HEADING, SF_WAY)
    for (xa, za), (xb, zb) in zip(way, way[1:]):
        obox(m, "paving", (xa + xb) / 2, (za + zb) / 2, 1.0, math.hypot(xb - xa, zb - za) / 2 + 0.6,
             math.degrees(math.atan2(xb - xa, zb - za)), SF_LOW, SF_LOW + 0.06)
    (ax, az), (ux, uz), (nx, nz), length = edge_frame(nodes, k - 2)
    deg = math.degrees(math.atan2(nx, nz))
    panel(m, "door", ax + ux * length / 2, az + uz * length / 2, deg, 1.9, SF_LOW, SF_LOW + 2.5)

    axis = 42.0 - SF_HEADING                                       # along the platform's south-west arm
    cx, cz = ruin(14.915915, -23.601855, axis, 4.0, 8.5, 0.4, 3.4, light)                         # the chapel of Sao Goncalo
    quad = [turned(cx, cz, axis, u, v) for u, v in ((-4.0, 8.5), (4.0, 8.5), (4.0, 7.7), (-4.0, 7.7))]
    m.solid(light, [(x, SF_LOW + 3.4, z) for x, z in quad] + [turned(cx, cz, axis, 0.0, v)[0:1] + (SF_LOW + 6.0,)
            + turned(cx, cz, axis, 0.0, v)[1:2] for v in (8.5, 7.7)], [(0, 1, 2, 3), (0, 1, 4), (3, 2, 5), (1, 2, 5, 4), (0, 3, 5, 4)])
    panel(m, "door", *turned(cx, cz, axis, 0.0, 8.5), axis, 1.6, SF_LOW, SF_LOW + 2.8, proud=0.06, back=0.05)
    ruin(14.916100, -23.601712, axis, 5.0, 7.0, 0.4, 2.2, light)                                  # the governor's house
    cx, cz = at(*SF_CISTERN)
    obox(m, "brick_red", cx, cz, 3.2, 5.5, axis, SF_LOW, SF_LOW + 0.8)
    ring = [(3.0 * math.cos(math.pi * j / 6), 1.5 * math.sin(math.pi * j / 6)) for j in range(7)]
    pts = []
    for v in (-5.3, 5.3):
        for u, y in ring:
            x, z = turned(cx, cz, axis, u, v)
            pts.append((x, SF_LOW + 0.8 + y, z))
    m.solid("brick_red", pts, [tuple(range(7)), tuple(range(7, 14))] + [(j, (j + 1) % 7, 7 + (j + 1) % 7, 7 + j) for j in range(7)])
    panel(m, "door", *turned(cx, cz, axis, 0.0, 5.5), axis, 1.0, SF_LOW, SF_LOW + 1.9, proud=0.05, back=0.05)
    for la, lo in ((14.91640, -23.60196), (14.91618, -23.60176)):
        x, z = at(la, lo)
        lamp(SF_ID, m, x, SF_LOW, z, height=4.0)


def sf_build(m):
    sf_real(m)
    finish(m, SF_ID)


SF_LAT2, SF_LON2 = origin_at(sf_build, SF_ID, SF_LAT, SF_LON, SF_HEADING)


@landmark(
    SF_ID, "Royal Fortress of São Filipe",
    "The fortress on the plateau above Cidade Velha on Santiago, Cape Verde, built from 1587 to 1593 after Francis Drake's raid: "
    "walls of brown stone along the cliffs' edge and a high platform with bastions and guns on the side of the land, a cistern, "
    "the governor's house and a chapel inside. Part of a World Heritage Site.",
    "Royal Fortress of Sao Filipe",
    dict(latitude=SF_LAT2, longitude=SF_LON2, heading_deg=SF_HEADING, osm="way/77275911"),
    storeys=1, jobs=10, basement_levels=0, depth_m=3.0)
def fortaleza_real_de_sao_filipe(m):
    sf_build(m)


EXTRA[SF_ID] = attraction("landmark", 500, 60, True).replace("stay = ", 'open = 8\nclose = 18\ndays = "daily"\nstay = ')


# =============================================================================
# Fasilides' Castle, Fasil Ghebbi, Gondar (17th century)
# =============================================================================
#
# Way 267159704 about the middle of its main block, facing the front between the two large round towers: the block from
# x -12.7 to 10.45 and z -9.7 to 11.5, the towers' centres and radii, the projection on the right and the arm on the left are
# that outline's.

FG_ID = "fasil-ghebbi"
FG_LAT, FG_LON, FG_HEADING = 12.6074, 37.47001, 61.4
FG_H = 32.0                                    # Lonely Planet: "32m tall" (Wikidata and OSM have no height)
FG_X0, FG_X1, FG_Z0, FG_Z1 = -12.7, 10.45, -9.7, 11.5
FG_TOWERS = [(-12.25, 11.6, 3.8), (10.1, 12.2, 3.8), (13.7, -12.5, 3.8)]      # the domed corner towers
FG_TURRET = (-11.8, -9.4, 2.35)                # the small round one at the fourth corner
FG_ROOF, FG_FLOOR = 15.5, 7.6                  # the flat roof and the upper floor (estimates)
FG_KEEP = (-12.9, -3.9, -9.9, -1.0, 27.0)      # the square tower at that corner: x, z and its roof (estimates)


def fg_merlons(m, mat, x0, x1, z0, z1, y, step=1.5):
    """Battlements round a rectangle: a low parapet and merlons with pointed tops."""
    m.box(mat, x0, x1, y, y + 0.8, z1 - 0.5, z1)
    m.box(mat, x0, x1, y, y + 0.8, z0, z0 + 0.5)
    m.box(mat, x0, x0 + 0.5, y, y + 0.8, z0 + 0.5, z1 - 0.5)
    m.box(mat, x1 - 0.5, x1, y, y + 0.8, z0 + 0.5, z1 - 0.5)

    def merlon(cx, cz):
        m.cbox(mat, cx, cz, 0.8 if cz in (z0 + 0.25, z1 - 0.25) else 0.5, 0.5 if cz in (z0 + 0.25, z1 - 0.25) else 0.8, y + 0.8, y + 1.5)
        w, d = (0.4, 0.25) if cz in (z0 + 0.25, z1 - 0.25) else (0.25, 0.4)
        m.pyramid_roof(mat, cx - w, cx + w, cz - d, cz + d, y + 1.5, 0.55)

    n = max(2, int(round((x1 - x0 - 0.8) / step)))
    for k in range(n + 1):
        for cz in (z0 + 0.25, z1 - 0.25):
            merlon(x0 + 0.4 + (x1 - x0 - 0.8) * k / n, cz)
    n = max(2, int(round((z1 - z0 - 0.8) / step)))
    for k in range(1, n):
        for cx in (x0 + 0.25, x1 - 0.25):
            merlon(cx, z0 + 0.4 + (z1 - z0 - 0.8) * k / n)


def fg_opening(m, x, z, deg, width, y0, y1, mat="window"):
    """An arched opening in a surround of red tuff."""
    panel(m, "tuff_red", x, z, deg, width + 0.7, y0 - (0.0 if mat == "door" else 0.3), y1 + 0.35, proud=0.08)
    panel(m, mat, x, z, deg, width, y0, y1, proud=0.16)


def fg_balcony(m, x, z, deg, half, y):
    """A wooden balcony on brackets, with its rail."""
    obox(m, "timber", *turned(x, z, deg, 0.0, 0.8), half, 0.8, deg, y - 0.2, y)
    for u in (-half + 0.2, 0.0, half - 0.2):
        a, b = turned(x, z, deg, u, 0.0), turned(x, z, deg, u, 1.4)
        m.beam("timber_dark", (a[0], y - 1.5, a[1]), (b[0], y - 0.2, b[1]), 0.18)
    obox(m, "timber", *turned(x, z, deg, 0.0, 1.55), half, 0.05, deg, y + 0.9, y + 1.05)
    for u in (-half + 0.05, half - 0.05):
        obox(m, "timber", *turned(x, z, deg, u, 0.8), 0.05, 0.8, deg, y + 0.9, y + 1.05)
    for k in range(9):
        obox(m, "timber", *turned(x, z, deg, -half + 0.05 + (2 * half - 0.1) * k / 8, 1.55), 0.05, 0.05, deg, y, y + 0.9)


def fg_real(m):
    stone, light = "basalt_brown", "basalt_light"
    x0, x1, z0, z1 = FG_X0, FG_X1, FG_Z0, FG_Z1
    # the main block of two storeys, its plinth, string course and battlements
    m.box("stone_masonry", x0 - 0.35, x1 + 0.35, 0.0, 0.9, z0 - 0.35, z1 + 0.35)
    m.box(stone, x0, x1, 0.0, FG_ROOF, z0, z1)
    m.box("paving", x0 + 0.5, x1 - 0.5, FG_ROOF, FG_ROOF + 0.1, z0 + 0.5, z1 - 0.5)
    m.box(light, x0 - 0.15, x1 + 0.15, FG_FLOOR - 0.3, FG_FLOOR, z0 - 0.15, z1 + 0.15)
    m.box(light, x0 - 0.2, x1 + 0.2, FG_ROOF - 0.35, FG_ROOF, z0 - 0.2, z1 + 0.2)
    fg_merlons(m, stone, x0, x1, z0, z1, FG_ROOF)
    # the projection on the right side
    m.box(stone, x1 - 0.5, 14.7, 0.0, 11.5, -9.0, -0.95)
    m.box(light, x1 - 0.5, 14.85, 11.2, 11.5, -9.15, -0.8)
    fg_merlons(m, stone, x1 + 0.1, 14.7, -9.0, -0.95, 11.5)
    # the round corner towers, a little narrower at the top, with their egg-shaped domes
    for cx, cz, r in FG_TOWERS:
        top = 18.6
        m.frustum("stone_masonry", cx, cz, r + 0.3, r + 0.25, 0.0, 0.9, seg=20)
        m.frustum(stone, cx, cz, r, r - 0.35, 0.0, top, seg=20)
        for y in (FG_FLOOR, FG_ROOF, top):
            m.frustum(light, cx, cz, r - 0.1, r - 0.1, y - 0.3, y, seg=20)
        m.ellipsoid(light, cx, top, cz, r - 0.6, 4.9, r - 0.6, seg=20, rings=12)
        m.frustum(light, cx, cz, 0.35, 0.12, top + 4.7, top + 5.8, seg=8)
        away = math.degrees(math.atan2(cx - (x0 + x1) / 2, cz - (z0 + z1) / 2))
        for y in (3.0, 10.2, 16.2):
            for turn in (-50.0, 0.0, 50.0):
                rr = r - 0.35 * y / top - 0.03
                fg_opening(m, *turned(cx, cz, away + turn, 0.0, rr), away + turn, 0.6, y, y + 1.6)
    # the square tower that rises over the roof, with the small round turret on its corner
    kx0, kx1, kz0, kz1, ktop = FG_KEEP
    m.box(stone, kx0, kx1, 0.0, ktop, kz0, kz1)
    for y in (FG_FLOOR, FG_ROOF, 21.5, ktop):
        m.box(light, kx0 - 0.15, kx1 + 0.15, y - 0.3, y, kz0 - 0.15, kz1 + 0.15)
    fg_merlons(m, stone, kx0, kx1, kz0, kz1, ktop)
    tx, tz, tr = FG_TURRET
    m.frustum(stone, tx, tz, tr, tr - 0.15, 0.0, 28.6, seg=16)
    m.frustum(light, tx, tz, tr + 0.1, tr + 0.1, 28.3, 28.6, seg=16)
    m.ellipsoid(light, tx, 28.6, tz, tr - 0.25, 2.7, tr - 0.25, seg=16, rings=10)
    m.frustum(light, tx, tz, 0.22, 0.06, 31.1, FG_H, seg=8)
    cx, cz = (kx0 + kx1) / 2, (kz0 + kz1) / 2
    for y in (17.6, 23.0):
        for u in (-2.0, 2.0):
            fg_opening(m, cx + u, kz1, 0.0, 1.1, y, y + 2.2)
            fg_opening(m, kx1, cz + u, 90.0, 1.1, y, y + 2.2)
        fg_opening(m, kx0, cz + 1.0, 270.0, 1.1, y, y + 2.2)
        fg_opening(m, cx + 1.5, kz0, 180.0, 1.1, y, y + 2.2)
    # the front between the two towers: three arches below, the hall's openings above, the middle one on a wooden balcony
    xm = -1.1
    fg_opening(m, xm, z1, 0.0, 2.4, 0.0, 4.6, "door")
    for u in (-4.6, 4.6):
        fg_opening(m, xm + u, z1, 0.0, 1.8, 0.0, 4.0, "door")
        fg_opening(m, xm + u, z1, 0.0, 1.5, FG_FLOOR + 1.0, FG_FLOOR + 4.2)
    fg_opening(m, xm, z1, 0.0, 1.8, FG_FLOOR, FG_FLOOR + 4.0, "door")
    fg_balcony(m, xm, z1, 0.0, 2.2, FG_FLOOR)
    for s in range(3):
        m.box("stone_masonry", xm - 2.4 - 0.4 * (2 - s), xm + 2.4 + 0.4 * (2 - s), 0.0, 0.3 * (s + 1), z1, z1 + 2.2 - 0.6 * s)
    # the right side before the projection, the back and the left side
    for z in (2.2, 6.4):
        fg_opening(m, x1, z, 90.0, 1.4, 1.6, 4.4)
        fg_opening(m, x1, z, 90.0, 1.5, FG_FLOOR + 1.0, FG_FLOOR + 4.2)
        fg_opening(m, x0, z - 0.6, 270.0, 1.4, 1.6, 4.4)
        fg_opening(m, x0, z - 0.6, 270.0, 1.5, FG_FLOOR + 1.0, FG_FLOOR + 4.2)
    fg_balcony(m, x1, 4.3, 90.0, 3.2, FG_FLOOR + 0.8)
    for x in (-1.5, 2.5, 6.5):
        fg_opening(m, x, z0, 180.0, 1.4, 1.6, 4.4)
        fg_opening(m, x, z0, 180.0, 1.5, FG_FLOOR + 1.0, FG_FLOOR + 4.2)
    for y in (1.8, FG_FLOOR + 0.6):
        fg_opening(m, 14.7, -4.0, 90.0, 1.2, y, y + 2.4)
    # the arm on the left: an outside stair of stone up to the upper floor, on an arched wall
    a, b = (-31.5, -6.8), (-12.7, -4.75)
    deg = math.degrees(math.atan2(b[0] - a[0], b[1] - a[1]))
    length, steps, hw = math.hypot(b[0] - a[0], b[1] - a[1]), 32, 1.7
    run = length - 2.5
    for k in range(steps):
        s0, s1 = run * k / steps, run * (k + 1) / steps
        cx, cz = turned(a[0], a[1], deg, 0.0, (s0 + s1) / 2)
        obox(m, "stone_masonry", cx, cz, hw - 0.35, (s1 - s0) / 2, deg, 0.0, FG_FLOOR * (k + 1) / steps)
    cx, cz = turned(a[0], a[1], deg, 0.0, run + 1.25)
    obox(m, "stone_masonry", cx, cz, hw - 0.35, 1.25, deg, 0.0, FG_FLOOR)
    for s in (-1, 1):                                                   # its side walls, a metre over the steps
        q = [turned(a[0], a[1], deg, s * u, v) for v in (0.0, run, length) for u in (hw - 0.35, hw)]
        m.solid(stone, [(q[0][0], 0.0, q[0][1]), (q[1][0], 0.0, q[1][1]), (q[3][0], 0.0, q[3][1]), (q[2][0], 0.0, q[2][1]),
                        (q[0][0], 1.0, q[0][1]), (q[1][0], 1.0, q[1][1]), (q[3][0], FG_FLOOR + 1.0, q[3][1]), (q[2][0], FG_FLOOR + 1.0, q[2][1])],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        poly_prism(m, stone, [q[2], q[3], q[5], q[4]], 0.0, FG_FLOOR + 1.0)
        for v, h in ((run * 0.62, 3.0), (run * 0.88, 4.4)):
            px, pz = turned(a[0], a[1], deg, s * hw, v)
            panel(m, "window", px, pz, deg + 90.0 * s, 2.0, 0.0, h, proud=0.06)
    fg_opening(m, FG_KEEP[0], b[1] - 0.1, 270.0, 1.5, FG_FLOOR, FG_FLOOR + 3.4, "door")
    for x, z in ((-6.5, 17.0), (5.0, 17.0), (-22.0, 2.0)):
        lamp(FG_ID, m, x, 0.0, z, height=3.5)


def fg_build(m):
    fg_real(m)
    finish(m, FG_ID)


FG_LAT2, FG_LON2 = origin_at(fg_build, FG_ID, FG_LAT, FG_LON, FG_HEADING)


@landmark(
    FG_ID, "Fasilides' Castle",
    "The oldest and largest castle of Fasil Ghebbi, the royal enclosure of Gondar in Ethiopia, built for Emperor Fasilides in the "
    "17th century: two storeys of brown basalt with round corner towers under egg-shaped domes, battlements and a square tower "
    "that rises over the roof, 32 m high in all. A World Heritage Site.",
    "Fasilides' Castle",
    dict(latitude=FG_LAT2, longitude=FG_LON2, heading_deg=FG_HEADING, osm="way/267159704"),
    storeys=3, jobs=20, basement_levels=0, depth_m=3.0)
def fasil_ghebbi(m):
    fg_build(m)


# OSM's charge for the whole enclosure, 35 USD, about 30 euros.
# One attraction in the game: the terms of the piece with the most points, the capacities added, the ticket averaged by capacity.
FG_TICKET = ("stay = ", "ticket = 30\nstay = ")                          # the enclosure's, so every visited piece's
EXTRA[FG_ID] = attraction("landmark", 800, 60, True).replace(*FG_TICKET).replace('points = "auto"', "points = 100")


# ---- the rest of the enclosure: six more castles and halls, and the walls (#1682) ----------------------------------------
#
# Plans and elevations: the Zamani Project's laser survey of 2018 (its published sheets with a metre grid), Mentewab's castle from
# photographs. Each is drawn about its OSM outline's middle, +z to its front. The enclosure falls away to the north and west; here
# it is level, so each building has the height it has on its uphill or its entrance side.

GD_STONE, GD_LIGHT, GD_RED = "basalt_brown", "basalt_light", "tuff_red"


def gd_wall(m, mat, a, b, t, y0, y1, holes=(), ring=None, ends=True):
    """A wall t thick whose outer face runs from a to b (x, z), the outside on the right; holes: (distance of the middle from a,
    width, sill, top) round-headed openings one can see through. ring: the material of a surround on the outside."""
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    dx, dz = (b[0] - a[0]) / length, (b[1] - a[1]) / length

    def p(u, v, y):                                                   # u along, v into the wall
        return a[0] + dx * u - dz * v, y, a[1] + dz * u + dx * v

    def arch(h, u):
        """The opening's top at u: a semicircle on its jambs, in four chords."""
        c, w, _, top = h
        r = w / 2
        xs = [-r, -r * 0.7071, 0.0, r * 0.7071, r]
        hs = [0.0, 0.7071 * r, r, 0.7071 * r, 0.0]
        return top - r + lerp_table(list(zip(xs, hs)), u - c)

    cuts = {0.0, length}
    for c, w, _, _ in holes:
        cuts |= {round(c + k * w / 2, 4) for k in (-1.0, -0.7071, 0.0, 0.7071, 1.0)}
    cuts = sorted(cuts)
    for u0, u1 in zip(cuts, cuts[1:]):
        if u1 - u0 < 1e-3:
            continue
        mid = (u0 + u1) / 2
        low = (y0, y0)
        for h in sorted((h for h in holes if abs(h[0] - mid) < h[1] / 2), key=lambda h: h[2]):
            if h[2] > low[0] + 1e-6 or h[2] > low[1] + 1e-6:
                gd_cell(m, mat, p, u0, u1, t, low, (h[2], h[2]), low[0] > y0)
            low = (arch(h, u0), arch(h, u1))
        gd_cell(m, mat, p, u0, u1, t, low, (y1, y1), low != (y0, y0))
    for c, w, sill, top in holes:                                       # the jambs
        for s in (-1, 1):
            u = c + s * w / 2
            m.face(mat, [p(u, 0.0, sill), p(u, t, sill), p(u, t, top - w / 2), p(u, 0.0, top - w / 2)], p(u + s, t / 2, sill))
        if ring:
            gd_ring(m, ring, lambda u, v, y: p(c + u, v, y), w, sill, top)
    if ends:
        for u, s in ((0.0, 1.0), (length, -1.0)):
            m.face(mat, [p(u, 0.0, y0), p(u, t, y0), p(u, t, y1), p(u, 0.0, y1)], p(u + s, t / 2, y0))


def gd_cell(m, mat, p, u0, u1, t, low, high, under):
    """A piece of wall between two heights at each of its ends: its two faces, its top and, over an opening, its soffit."""
    c = p((u0 + u1) / 2, t / 2, (low[0] + high[0]) / 2)
    for v in (0.0, t):
        m.face(mat, [p(u0, v, low[0]), p(u1, v, low[1]), p(u1, v, high[1]), p(u0, v, high[0])], c)
    m.face(mat, [p(u0, 0.0, high[0]), p(u1, 0.0, high[1]), p(u1, t, high[1]), p(u0, t, high[0])], c)
    if under:
        m.face(mat, [p(u0, 0.0, low[0]), p(u1, 0.0, low[1]), p(u1, t, low[1]), p(u0, t, low[0])], c)


def gd_ring(m, mat, p, w, sill, top, thick=0.32, proud=0.1):
    """A surround of dressed red stone round an opening: two jambs and five voussoir blocks."""
    r = w / 2
    spring = top - r
    inner = [(-r, sill), (-r, spring)] + [(-r * math.cos(math.pi * k / 6), spring + r * math.sin(math.pi * k / 6)) for k in range(1, 6)] + [(r, spring), (r, sill)]
    q = r + thick
    outer = [(-q, sill), (-q, spring)] + [(-q * math.cos(math.pi * k / 6), spring + q * math.sin(math.pi * k / 6)) for k in range(1, 6)] + [(q, spring), (q, sill)]
    for i in range(len(inner) - 1):
        quad = [inner[i], inner[i + 1], outer[i + 1], outer[i]]
        c = p(math.fsum(x for x, _ in quad) / 4, 0.0, math.fsum(y for _, y in quad) / 4)
        m.face(mat, [p(x, -proud, y) for x, y in quad], c)
        for (x0, ya), (x1, yb) in ((inner[i], inner[i + 1]), (outer[i], outer[i + 1])):
            m.face(mat, [p(x0, -proud, ya), p(x1, -proud, yb), p(x1, 0.0, yb), p(x0, 0.0, ya)], c)


def gd_shell(m, mat, box, t, y1, front=(), right=(), back=(), left=(), ring=GD_RED, y0=0.0):
    """Four walls without a roof round a rectangle (x0, x1, z0, z1); the openings of each side as (x or z of the middle, width,
    sill, top)."""
    x0, x1, z0, z1 = box
    gd_wall(m, mat, (x1, z1), (x0, z1), t, y0, y1, [(x1 - c, w, a, b) for c, w, a, b in front], ring)
    gd_wall(m, mat, (x0, z0), (x1, z0), t, y0, y1, [(c - x0, w, a, b) for c, w, a, b in back], ring)
    gd_wall(m, mat, (x1, z0 + t), (x1, z1 - t), t, y0, y1, [(c - z0 - t, w, a, b) for c, w, a, b in right], ring, ends=False)
    gd_wall(m, mat, (x0, z1 - t), (x0, z0 + t), t, y0, y1, [(z1 - t - c, w, a, b) for c, w, a, b in left], ring, ends=False)


def gd_merlons(m, mat, a, b, y, t=0.45, step=1.55, w=0.85, h=1.1):
    """Rounded merlons along the outer face from a to b, as Gondar's battlements have."""
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    dx, dz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
    n = max(1, int(round((length - w) / step)))
    prof = [(-w / 2, 0.0), (w / 2, 0.0), (w / 2, 0.62 * h), (w * 0.27, h), (-w * 0.27, h), (-w / 2, 0.62 * h)]
    for k in range(n + 1):
        u = w / 2 + (length - w) * k / n
        pts = [(a[0] + dx * (u + q) - dz * v, y + r, a[1] + dz * (u + q) + dx * v) for v in (0.0, t) for q, r in prof]
        m.solid(mat, pts, [(0, 1, 2, 3, 4, 5), (6, 7, 8, 9, 10, 11)] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)])


def gd_crown(m, mat, box, y, **kw):
    x0, x1, z0, z1 = box
    gd_merlons(m, mat, (x1, z1), (x0, z1), y, **kw)
    gd_merlons(m, mat, (x0, z0), (x1, z0), y, **kw)
    gd_merlons(m, mat, (x1, z0 + 1.0), (x1, z1 - 1.0), y, **kw)
    gd_merlons(m, mat, (x0, z1 - 1.0), (x0, z0 + 1.0), y, **kw)


def gd_course(m, box, y, out=0.12, h=0.25, mat=GD_LIGHT):
    """A string course round a rectangle: four strips on its faces, so that a roofless shell stays open."""
    x0, x1, z0, z1 = box
    m.box(mat, x0 - out, x1 + out, y, y + h, z1 - 0.1, z1 + out)
    m.box(mat, x0 - out, x1 + out, y, y + h, z0 - out, z0 + 0.1)
    m.box(mat, x1 - 0.1, x1 + out, y, y + h, z0 + 0.1, z1 - 0.1)
    m.box(mat, x0 - out, x0 + 0.1, y, y + h, z0 + 0.1, z1 - 0.1)


def gd_steps(m, mat, x0, x1, z0, z1, y0, y1, along, n):
    """A solid outside stair on a rectangle, rising towards +x, -x, +z or -z."""
    for k in range(n):
        f0, f1 = k / n, (k + 1) / n
        top = y0 + (y1 - y0) * f1
        if along == "+x":
            m.box(mat, x0 + (x1 - x0) * f0, x0 + (x1 - x0) * f1, 0.0, top, z0, z1)
        elif along == "-x":
            m.box(mat, x1 - (x1 - x0) * f1, x1 - (x1 - x0) * f0, 0.0, top, z0, z1)
        elif along == "+z":
            m.box(mat, x0, x1, 0.0, top, z0 + (z1 - z0) * f0, z0 + (z1 - z0) * f1)
        else:
            m.box(mat, x0, x1, 0.0, top, z1 - (z1 - z0) * f1, z1 - (z1 - z0) * f0)


def gd_slope(m, mat, a, b, t, ya, yb):
    """A wall t thick from a to b (its middle line) whose top goes from ya to yb."""
    length = math.hypot(b[0] - a[0], b[1] - a[1])
    nx, nz = (b[1] - a[1]) / length * t / 2, -(b[0] - a[0]) / length * t / 2
    q = [(a[0] - nx, a[1] - nz, ya), (a[0] + nx, a[1] + nz, ya), (b[0] + nx, b[1] + nz, yb), (b[0] - nx, b[1] - nz, yb)]
    m.solid(mat, [(x, 0.0, z) for x, z, _ in q] + [(x, y, z) for x, z, y in q],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def gd_dome(m, x, z, r, y0, y1, top, mat=GD_STONE, cap=GD_LIGHT, taper=0.2):
    """A round tower with its plastered dome."""
    m.frustum(mat, x, z, r, r - taper, y0, y1, seg=18)
    m.frustum(cap, x, z, r - taper + 0.15, r - taper + 0.15, y1 - 0.25, y1, seg=18)
    m.ellipsoid(cap, x, y1, z, r - taper, top - y1, r - taper, seg=18, rings=10)


# The palace of Iyasu I: a roofless hall of two storeys, north-west front; at its north-east end a tower under a barrel vault with an
# apse and a round one with a dome and a winding stair, at the other end a ruined square tower and an outside stair.

def iyasu_real(m):
    hall = (-10.1, 7.1, -2.4, 4.3)
    doors = [(3.6, 1.9, 0.0, 3.4), (-1.5, 2.0, 0.0, 3.4), (-6.6, 2.0, 0.0, 3.4)]
    upper = [(3.0, 1.1, 5.8, 8.4), (-2.0, 1.2, 5.8, 8.5), (-6.9, 1.2, 5.8, 8.5)]
    rear = [(1.6, 1.0, 1.2, 3.6), (-4.2, 1.0, 1.2, 3.6), (3.4, 1.1, 5.8, 8.4), (-0.6, 1.1, 5.8, 8.2), (-4.0, 1.2, 5.8, 8.4)]
    gd_shell(m, GD_STONE, hall, 0.95, 13.5, front=doors + upper, back=rear, right=[(0.6, 1.3, 0.0, 3.2), (0.6, 1.2, 5.6, 8.6)],
             left=[(1.6, 1.4, 5.6, 8.4)])
    m.box("gravel", hall[0] + 0.5, hall[1] - 0.5, 0.0, 0.06, hall[2] + 0.5, hall[3] - 0.5)
    for y in (5.35, 12.2):
        gd_course(m, hall, y)
    gd_crown(m, GD_STONE, hall, 13.5, step=1.75, w=1.0, h=1.15)
    # the vaulted tower and its apse
    tx0, tx1, tz0, tz1 = 7.1, 11.5, 2.6, 6.9
    m.box(GD_STONE, tx0, tx1, 0.0, 15.6, tz0, tz1)
    m.box(GD_LIGHT, tx0 - 0.12, tx1 + 0.12, 12.2, 12.45, tz0 - 0.12, tz1 + 0.12)
    n = 10
    arc = [(tz1 + 0.1 - (tz1 - tz0 + 0.2) * (1 - math.cos(math.pi * k / n)) / 2, 15.6 + 2.35 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    pts = [(x, y, z) for x in (tx0 - 0.1, tx1 + 0.1) for z, y in arc]
    m.solid("render_ochre", pts, [tuple(range(n + 1)), tuple(range(n + 1, 2 * n + 2))]
            + [(i, (i + 1) % (n + 1), n + 1 + (i + 1) % (n + 1), n + 1 + i) for i in range(n + 1)])
    zc = (tz0 + tz1) / 2
    gd_dome(m, tx1, zc, 2.25, 0.0, 14.6, 16.7)
    fg_opening(m, (tx0 + tx1) / 2, tz1, 0.0, 0.8, 12.6, 14.4)
    fg_opening(m, tx1 - 1.0, tz1, 0.0, 0.5, 8.6, 10.0)
    for deg in (40.0, 90.0, 140.0):
        fg_opening(m, *turned(tx1, zc, deg, 0.0, 2.05), deg, 0.5, 12.7, 14.0)
    # the round tower, and the stair that winds up round it to the upper floor's door between the two
    cx, cz, r, ro = 7.7, -3.3, 2.35, 4.0
    gd_dome(m, cx, cz, r, 0.0, 15.0, 16.9)
    for deg in (100.0, 180.0):
        for y in (4.2, 9.5):
            fg_opening(m, *turned(cx, cz, deg, 0.0, r - 0.2 * y / 15.0 - 0.03), deg, 0.35, y, y + 1.0)
    k0, steps = 205.0, 18
    for k in range(steps):
        d0, d1 = k0 - 200.0 * k / steps, k0 - 200.0 * (k + 1) / steps
        y = 0.4 + 5.2 * (k + 1) / steps
        for r0, r1, top, mat in ((r - 0.25, ro - 0.4, y, "stone_masonry"), (ro - 0.4, ro, y + 1.7, GD_STONE)):
            ring = [turned(cx, cz, d, 0.0, q) for d, q in ((d0, r0), (d0, r1), (d1, r1), (d1, r0))]
            poly_prism(m, mat, ring, 0.0, top)
    # the ruined square tower at the south corner, open on one side
    q = (-11.7, -6.7, -6.6, -2.4)
    gd_wall(m, GD_STONE, (q[1], q[2]), (q[1], q[3]), 0.85, 0.0, 14.8, [(2.1, 0.9, 5.8, 8.2)], GD_RED)
    gd_wall(m, GD_STONE, (q[0], q[2]), (q[1], q[2]), 0.85, 0.0, 9.2, [(2.6, 1.1, 5.8, 8.2)], GD_RED)
    gd_wall(m, GD_STONE, (q[0], q[3]), (q[0], q[2]), 0.85, 0.0, 14.8, [(2.0, 0.9, 5.8, 8.0), (2.0, 1.0, 10.8, 13.0)], GD_RED)
    gd_wall(m, GD_STONE, (q[1], q[3]), (q[0], q[3]), 0.85, 13.5, 17.4, [(2.4, 1.1, 14.6, 16.7)], GD_RED)
    gd_wall(m, GD_STONE, (hall[0], q[3]), (q[0], q[3]), 0.85, 0.0, 13.5)
    m.box(GD_STONE, q[0], q[0] + 0.85, 14.8, 16.2, q[3] - 1.8, q[3])
    m.box(GD_STONE, q[1] - 0.85, q[1], 14.8, 15.9, q[3] - 1.3, q[3])
    # the outside stair at the south-west end
    gd_steps(m, "stone_masonry", -17.6, -11.4, 0.6, 2.9, 0.3, 5.6, "+x", 16)
    m.box("stone_masonry", -11.4, hall[0] + 0.05, 0.0, 5.6, 0.6, 2.9)
    gd_slope(m, GD_STONE, (-17.6, 3.2), (hall[0], 3.2), 0.6, 1.4, 6.7)
    gd_slope(m, GD_STONE, (-17.6, 0.35), (-11.7, 0.35), 0.5, 1.2, 5.9)


# The hall of Dawit III: a long roofless shell with one round corner tower.

def dawit_real(m):
    box = (-14.4, 14.4, -5.5, 5.5)
    front = [(11.2, 1.2, 2.9, 5.2), (-1.2, 1.2, 2.9, 5.2), (-10.2, 1.2, 2.9, 5.2), (11.2, 1.2, 0.0, 2.1)]
    back = [(-8.0, 1.2, 2.9, 5.1), (0.9, 1.2, 2.9, 5.1), (13.0 - 1.2, 1.1, 2.9, 5.1), (-8.0, 1.2, 0.0, 2.4)]
    gd_shell(m, GD_STONE, box, 0.85, 7.9, front=front, back=back, right=[(2.0, 1.5, 3.2, 6.5), (-2.9, 1.3, 3.8, 6.2)],
             left=[(-2.3, 1.5, 3.0, 5.9), (2.0, 1.2, 3.7, 5.9)])
    gd_course(m, box, 7.0)
    gd_course(m, box, 2.45, h=0.2)
    gd_crown(m, GD_STONE, box, 7.9, step=1.5, w=0.85, h=1.0)
    for x in (4.6, -5.8):
        fg_opening(m, x, box[3], 0.0, 1.3, 0.0, 1.9, "stone_masonry")
    m.box("gravel", box[0] + 0.5, box[1] - 0.5, 0.0, 0.06, box[2] + 0.5, box[3] - 0.5)
    # the round tower at the south corner, broken off at the top
    m.frustum(GD_STONE, -14.4, 5.4, 1.95, 1.7, 0.0, 8.9, seg=16)
    m.frustum(GD_LIGHT, -14.4, 5.4, 1.85, 1.85, 6.9, 7.15, seg=16)
    m.frustum("iron", -14.4, 5.4, 1.15, 1.15, 8.9, 8.93, seg=12)
    fg_opening(m, *turned(-14.4, 5.4, 330.0, 0.0, 1.76), 330.0, 0.35, 5.2, 6.4)
    # the room in that corner
    gd_wall(m, GD_STONE, (-14.0, -0.6), (-6.6, -0.6), 0.7, 0.0, 4.6, [(5.2, 1.1, 0.0, 2.2)])
    gd_wall(m, GD_STONE, (-6.6, -0.6), (-6.6, 5.0), 0.7, 0.0, 4.6)
    # low walls of vanished rooms along the back
    for a, b in (((-2.2, -5.5), (-2.2, -8.2)), ((-2.2, -8.2), (2.2, -8.2)), ((2.2, -8.2), (2.2, -5.5))):
        gd_slope(m, "stone_masonry", a, b, 0.6, 0.8, 0.8)


# The library: a square house of two storeys in ochre plaster, its roof behind a pierced balustrade; the walled ranges beside it.

def library_real(m):
    x0, x1, z0, z1 = -5.9, 5.9, -5.5, 5.5
    wall, trim = "render_ochre", "basalt_light"
    m.box(wall, x0, x1, 0.0, 8.5, z0, z1)
    for x in (x0 + 0.5, x1 - 0.5):
        for z in (z0 + 0.5, z1 - 0.5):
            m.cbox(wall, x, z, 1.3, 1.3, 0.0, 8.5)
    for y in (4.75, 8.4):
        gd_course(m, (x0 - 0.15, x1 + 0.15, z0 - 0.15, z1 + 0.15), y, 0.14, 0.26, trim)
    m.box("paving", x0, x1, 8.5, 8.6, z0, z1)
    # the balustrade: piers with crossed red stones between, a rail, and the merlons
    t = 0.4
    for a, b in (((x1, z1), (x0, z1)), ((x0, z0), (x1, z0)), ((x1, z0), (x1, z1)), ((x0, z1), (x0, z0))):
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        dx, dz = (b[0] - a[0]) / length, (b[1] - a[1]) / length

        def at(u, v, y):
            return a[0] + dx * u - dz * v, y, a[1] + dz * u + dx * v

        gd_wall(m, wall, (a[0] + dz * 0.05, a[1] - dx * 0.05), (b[0] + dz * 0.05, b[1] - dx * 0.05), t, 9.5, 9.8)
        n = 4
        for k in range(n + 1):
            u = 0.45 + (length - 0.9) * k / n
            q = [at(u + s, v, 0.0) for s, v in ((-0.4, 0.0), (0.4, 0.0), (0.4, t), (-0.4, t))]
            poly_prism(m, wall, [(p[0], p[2]) for p in q], 8.6, 9.5)
        for k in range(n):
            u0, u1 = 0.85 + (length - 0.9) * k / n, 0.05 + (length - 0.9) * (k + 1) / n
            for j in range(3):
                p0, p1 = u0 + (u1 - u0) * j / 3, u0 + (u1 - u0) * (j + 1) / 3
                m.beam(GD_RED, at(p0, t / 2, 8.62), at(p1, t / 2, 9.5), 0.14)
                m.beam(GD_RED, at(p1, t / 2, 8.62), at(p0, t / 2, 9.5), 0.14)
        gd_merlons(m, wall, a, b, 9.8, t=t, step=1.42, w=0.62, h=1.0)
    # the front: a door and a wide arch below, five small windows above
    fg_opening(m, 3.0, z1, 0.0, 1.9, 0.0, 3.3, "door")
    fg_opening(m, -2.2, z1, 0.0, 3.7, 0.0, 3.4)
    for x, w, y0, y1 in ((4.3, 0.7, 5.6, 7.3), (2.1, 0.7, 5.6, 7.3), (0.0, 1.0, 5.1, 7.6), (-2.1, 0.7, 5.6, 7.3), (-4.3, 0.7, 5.6, 7.3)):
        fg_opening(m, x, z1, 0.0, w, y0, y1)
    # the north-west side with its stair to the upper floor
    fg_opening(m, x1, -3.9, 90.0, 1.3, 5.0, 7.3, "door")
    fg_opening(m, x1, -1.0, 90.0, 1.0, 5.2, 7.2)
    fg_opening(m, x1, 3.3, 90.0, 0.6, 5.6, 7.2)
    fg_opening(m, x1, 0.4, 90.0, 1.2, 0.0, 2.8, "door")
    panel(m, "window", x1, 3.2, 90.0, 1.1, 1.2, 2.8, arched=False)
    gd_steps(m, "stone_masonry", 7.6, 13.8, -4.9, -2.9, 0.3, 5.0, "-x", 15)
    m.box("stone_masonry", x1, 7.6, 0.0, 5.0, -4.9, -2.9)
    gd_slope(m, GD_STONE, (15.4, -5.2), (x1, -5.2), 0.6, 2.3, 6.0)
    gd_slope(m, wall, (13.8, -2.7), (x1 + 0.2, -2.7), 0.4, 1.2, 5.9)
    # the other two sides
    fg_opening(m, x0, 2.6, 270.0, 0.7, 5.4, 7.3)
    panel(m, "window", x0, -1.4, 270.0, 0.95, 5.4, 6.7, arched=False)
    for x in (-2.0, 2.6):
        fg_opening(m, x, z0, 180.0, 0.8, 5.4, 7.2)
    # the yard, the gate and the long roofless range to the south-east
    for a, b, h in (((-5.9, -2.7), (-12.8, -2.7), 5.6), ((-12.8, -2.7), (-12.8, -8.0), 5.2), ((-12.8, -8.0), (-6.2, -8.4), 5.0),
                    ((-6.2, -8.4), (-5.2, -5.4), 5.4)):
        gd_slope(m, GD_STONE, a, b, 0.75, h, h)
    gd_wall(m, GD_STONE, (-12.8, -2.4), (-16.9, -2.4), 0.8, 0.0, 7.2, [(2.05, 2.1, 0.0, 4.3), (2.05, 0.8, 5.3, 6.4)])
    corners = [(-16.9, -2.4), (-40.2, -0.4), (-40.6, -5.0), (-17.3, -7.0)]
    for i in range(4):
        a, b = corners[i], corners[(i + 1) % 4]
        gd_wall(m, GD_STONE, a, b, 0.75, 0.0, 5.1, [(2.3, 1.2, 0.0, 2.3)] if i == 1 else [(6.0, 0.8, 1.4, 2.7), (15.0, 0.8, 1.4, 2.7)] if i == 2 else [])
    poly_prism(m, "gravel", [(-17.5, -3.2), (-39.7, -1.2), (-40.0, -4.4), (-17.9, -6.4)], 0.0, 0.06)


# The chancellery of Yohannes I, the royal archive: a small roofless hall on two arches, a slender square tower and a stair that turns
# round two of its sides.

def chancellery_real(m):
    box = (-6.7, 6.7, 0.4, 7.4)
    front = [(2.8, 3.0, 0.0, 3.9), (-2.8, 2.8, 0.0, 3.9), (2.4, 1.2, 6.5, 9.2), (0.0, 0.6, 7.4, 9.0), (-2.6, 1.3, 6.5, 9.2)]
    back = [(-1.4, 1.8, 0.0, 3.4), (2.2, 1.7, 0.0, 3.4), (-3.4, 1.1, 6.5, 9.0), (-1.0, 0.7, 7.3, 8.8), (1.4, 1.2, 6.5, 9.0)]
    gd_shell(m, GD_STONE, box, 0.75, 10.7, front=front, back=back, right=[(4.4, 1.2, 0.0, 3.8), (4.4, 1.1, 7.3, 9.2)],
             left=[(4.6, 1.1, 0.0, 2.9), (4.4, 1.1, 6.5, 9.2)])
    gd_course(m, box, 6.1, h=0.22)
    gd_course(m, box, 10.1, h=0.22)
    gd_crown(m, GD_STONE, box, 10.7, step=1.25, w=0.65, h=1.1, t=0.4)
    m.box("gravel", box[0] + 0.4, box[1] - 0.4, 0.0, 0.06, box[2] + 0.4, box[3] - 0.4)
    # the square tower
    q = (3.5, 7.1, -2.4, 1.2)
    m.taper(GD_STONE, q[1] - q[0] + 0.3, q[1] - q[0], 0.0, 16.7, q[2] - 0.15, q[3] + 0.15, q[2], q[3], cx=(q[0] + q[1]) / 2)
    for y in (13.6, 16.3):
        gd_course(m, q, y, 0.14, 0.22)
    m.box("paving", q[0] + 0.3, q[1] - 0.3, 16.7, 16.75, q[2] + 0.3, q[3] - 0.3)
    gd_crown(m, GD_STONE, q, 16.7, step=0.95, w=0.55, h=1.1, t=0.4)
    for x, z, deg in (((q[0] + q[1]) / 2, q[3], 0.0), ((q[0] + q[1]) / 2, q[2], 180.0), (q[1], (q[2] + q[3]) / 2, 90.0), (q[0], (q[2] + q[3]) / 2, 270.0)):
        panel(m, "window", x, z, deg, 0.75, 14.3, 15.6, arched=False, proud=0.06)
    # the round stair turret at the other corner, broken off
    m.frustum(GD_STONE, -7.2, 0.6, 1.75, 1.55, 0.0, 9.4, seg=14)
    m.frustum("iron", -7.2, 0.6, 1.0, 1.0, 9.4, 9.43, seg=12)
    m.box(GD_STONE, -7.6, -6.7, 9.4, 11.0, 0.4, 1.4)
    # the stair: up along the back to the corner, then along the side to the upper floor
    gd_steps(m, "stone_masonry", 0.2, 6.9, -4.2, -2.4, 0.3, 4.1, "+x", 13)
    m.box("stone_masonry", 6.9, 9.1, 0.0, 4.1, -4.2, -2.0)
    gd_steps(m, "stone_masonry", 7.1, 9.1, -2.0, 2.6, 4.1, 6.3, "+z", 8)
    m.box("stone_masonry", 6.7, 9.1, 0.0, 6.3, 2.6, 7.0)
    gd_slope(m, GD_STONE, (0.2, -4.4), (9.5, -4.4), 0.45, 0.9, 5.2)
    gd_slope(m, GD_STONE, (9.3, -4.4), (9.3, 2.6), 0.45, 5.2, 7.5)
    gd_slope(m, GD_STONE, (9.3, 2.6), (9.3, 7.4), 0.45, 7.5, 7.5)
    gd_slope(m, GD_STONE, (6.7, 7.2), (9.5, 7.2), 0.45, 7.5, 7.5)
    fg_opening(m, 9.52, 4.4, 90.0, 1.7, 0.0, 4.4, "door")
    # the garden wall and its small gate
    gd_wall(m, GD_STONE, (-6.4, -5.8), (-9.6, -4.6), 0.7, 0.0, 3.6, [(1.7, 1.5, 0.0, 2.7)])
    gd_slope(m, "stone_masonry", (-6.6, -5.6), (-6.9, -1.0), 0.6, 2.4, 2.4)
    gd_slope(m, "stone_masonry", (-6.4, -6.0), (9.8, -8.2), 0.6, 1.5, 1.3)


# The palace of Bakaffa: a long hall under a flat roof behind close battlements, a round domed tower, a wing, and the stables opposite.

def bakaffa_real(m):
    hall, wing = (-27.0, 23.0, -6.6, 0.8), (16.7, 23.0, 0.8, 10.2)
    top = 9.0
    for box in (hall, wing):
        m.box(GD_STONE, *box[:2], 0.0, top, *box[2:])
        m.box("paving", box[0] + 0.45, box[1] - 0.45, top, top + 0.06, box[2] + 0.45, box[3] - 0.45)
    side = (23.0, 26.8, -1.3, 2.7)
    m.box(GD_STONE, *side[:2], 0.0, 7.2, *side[2:])
    m.box("paving", side[0] + 0.3, side[1] - 0.45, 7.2, 7.26, side[2] + 0.45, side[3] - 0.45)
    m.box("whitewash", hall[1], hall[1] + 0.06, 0.3, 6.6, hall[2] + 0.2, side[2])                # the limewashed end
    low = dict(t=0.45, step=1.45, w=0.8, h=1.05)
    gd_merlons(m, GD_STONE, (23.0, 10.2), (16.7, 10.2), top, **low)
    gd_merlons(m, GD_STONE, (16.7, 10.2), (16.7, 0.8), top, **low)
    gd_merlons(m, GD_STONE, (23.0, 0.8), (23.0, 9.2), top, **low)
    gd_merlons(m, GD_STONE, (16.7, 0.8), (-25.6, 0.8), top, **low)
    gd_merlons(m, GD_STONE, (-27.0, -6.6), (23.0, -6.6), top, **low)
    gd_merlons(m, GD_STONE, (23.0, -5.6), (23.0, 0.0), top, **low)
    gd_merlons(m, GD_STONE, (-27.0, -1.5), (-27.0, -5.6), top, **low)
    gd_merlons(m, GD_STONE, (26.8, 2.7), (23.0, 2.7), 7.2, **low)
    gd_merlons(m, GD_STONE, (23.0, -1.3), (26.8, -1.3), 7.2, **low)
    gd_merlons(m, GD_STONE, (26.8, -0.3), (26.8, 1.7), 7.2, **low)
    for y in (4.3, 8.4):
        m.box(GD_LIGHT, hall[0] - 0.1, 23.1, y, y + 0.22, hall[2] - 0.1, hall[2])
        m.box(GD_LIGHT, hall[0], 16.7, y, y + 0.22, hall[3], hall[3] + 0.1)
        m.box(GD_LIGHT, 16.6, 23.1, y, y + 0.22, 10.2, 10.3)
        m.box(GD_LIGHT, 16.6, 16.7, y, y + 0.22, 0.9, 10.2)
        m.box(GD_LIGHT, 23.0, 23.1, y, y + 0.22, 2.7, 10.2)
    # the round tower at the west end
    gd_dome(m, -27.3, 0.4, 2.3, 0.0, 12.6, 15.0)
    for deg in (270.0, 0.0):
        fg_opening(m, *turned(-27.3, 0.4, deg, 0.0, 2.1), deg, 0.5, 10.6, 11.7)
    # small windows to the north, doors to the court on the south, the wing's openings
    for k in range(7):
        fg_opening(m, 12.0 - 6.0 * k, hall[3], 0.0, 0.7, 5.4, 6.9)
    for k in range(3):
        fg_opening(m, 6.0 - 14.0 * k, hall[3], 0.0, 0.5, 2.0, 3.0)
    for x, w in ((19.0, 1.6), (9.0, 1.4), (-1.0, 1.6), (-11.0, 1.4), (-22.0, 1.6)):
        fg_opening(m, x, hall[2], 180.0, w, 0.0, 3.2, "door")
    for x in (14.0, 4.0, -6.0, -16.5):
        fg_opening(m, x, hall[2], 180.0, 0.8, 5.4, 7.0)
    fg_opening(m, hall[1] + 0.06, -4.2, 90.0, 1.7, 0.0, 3.7, "door")
    fg_opening(m, 21.3, 10.2, 0.0, 0.9, 5.2, 6.8)
    fg_opening(m, 18.6, 10.2, 0.0, 1.0, 4.9, 7.0)
    for z, w, y0, y1, mat in ((8.4, 0.9, 1.0, 2.4, "window"), (5.4, 1.7, 0.0, 2.7, "door"), (8.4, 0.8, 5.2, 6.9, "window"), (5.4, 0.9, 5.0, 7.3, "window")):
        fg_opening(m, 23.0, z, 90.0, w, y0, y1, mat)
    fg_opening(m, side[1], 0.7, 90.0, 1.5, 0.0, 3.6, "door")
    fg_opening(m, -27.0, -4.0, 270.0, 1.6, 0.0, 3.6, "door")
    # the stables across the court, roofless, and the two walls that join them to the hall
    q = [(-20.6, -18.4), (22.0, -23.0), (21.2, -27.2), (-22.0, -23.4)]
    holes = {0: [(3.4 + 6.0 * k, 1.1, 0.0, 2.4) for k in range(7)], 2: [(4.0 + 8.6 * k, 0.7, 2.0, 3.2) for k in range(5)]}
    for i in range(4):
        a, b = q[(i + 1) % 4], q[i]
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        gd_wall(m, GD_STONE, a, b, 0.8, 0.0, 4.6, [(length - c, w, y0, y1) for c, w, y0, y1 in holes.get(i, [])])
        gd_merlons(m, GD_STONE, a, b, 4.6, t=0.45, step=1.55, w=0.8, h=0.95)
    poly_prism(m, "gravel", [(-20.6, -19.2), (21.2, -23.7), (20.6, -26.5), (-21.2, -22.7)], 0.0, 0.06)
    gd_slope(m, GD_STONE, (-26.4, -6.6), (-21.6, -19.0), 0.7, 5.2, 4.6)
    gd_slope(m, GD_STONE, (-20.4, -6.6), (-17.2, -18.6), 0.7, 5.2, 4.6)


# Mentewab's castle: two storeys of brown stone with red dressings, a square tower over the front.

def mentewab_real(m):
    x0, x1, z0, z1 = -7.9, 8.1, -2.1, 10.4
    top = 11.2
    m.box("stone_masonry", x0 - 0.2, x1 + 0.2, 0.0, 0.4, z0 - 0.2, z1 + 0.2)
    m.box(GD_LIGHT, x0, x1, 0.0, top, z0, z1)
    m.box("paving", x0 + 0.5, x1 - 0.5, top, top + 0.06, z0 + 0.5, z1 - 0.5)
    for y in (5.2, 10.8):
        gd_course(m, (x0, x1, z0, z1), y, 0.14, 0.24, GD_STONE)
    q = (-2.6, 3.0, 5.0, z1)
    for a, b in (((x1, z1), (q[1] + 0.2, z1)), ((q[0] - 0.2, z1), (x0, z1)), ((x0, z0), (x1, z0)), ((x1, z0 + 1.0), (x1, z1 - 1.0)),
                 ((x0, z1 - 1.0), (x0, z0 + 1.0))):
        gd_merlons(m, GD_STONE, a, b, top + 0.5, t=0.5, step=1.4, w=0.75, h=1.05)
    for a, b in (((x1, z1), (x0, z1)), ((x0, z0), (x1, z0)), ((x1, z0 + 0.5), (x1, z1 - 0.5)), ((x0, z1 - 0.5), (x0, z0 + 0.5))):
        gd_wall(m, GD_STONE, a, b, 0.5, top, top + 0.5)
    # the tower, with the arch of a bell in its front battlement
    m.box(GD_LIGHT, q[0], q[1], top, 16.4, q[2], q[3] + 0.05)
    gd_course(m, (q[0], q[1], q[2], q[3] + 0.05), 16.2, 0.14, 0.24, GD_STONE)
    mid = (q[0] + q[1]) / 2
    for a, b in (((q[1], z1), (q[0], z1)), ((q[0], q[2]), (q[1], q[2])), ((q[1], q[2] + 0.5), (q[1], z1 - 0.5)), ((q[0], z1 - 0.5), (q[0], q[2] + 0.5))):
        gd_wall(m, GD_STONE, a, b, 0.5, 16.4, 16.9)
    gd_wall(m, GD_STONE, (mid + 1.0, z1 + 0.05), (mid - 1.0, z1 + 0.05), 0.55, 16.4, 18.4, [(1.0, 1.0, 16.9, 18.0)], GD_RED)
    gd_merlons(m, GD_STONE, (q[1], z1), (mid + 1.2, z1), 16.9, t=0.5, step=0.95, w=0.5, h=1.15)
    gd_merlons(m, GD_STONE, (mid - 1.2, z1), (q[0], z1), 16.9, t=0.5, step=0.95, w=0.5, h=1.15)
    for a, b in (((q[0], q[2]), (q[1], q[2])), ((q[1], q[2] + 0.9), (q[1], z1 - 0.9)), ((q[0], z1 - 0.9), (q[0], q[2] + 0.9))):
        gd_merlons(m, GD_STONE, a, b, 16.9, t=0.5, step=1.2, w=0.65, h=1.1)
    fg_opening(m, mid, z1 + 0.05, 0.0, 1.1, 11.4, 14.0, "door")
    for x in (q[0] + 0.9, q[1] - 0.9):
        obox(m, "timber_dark", x, z1 + 0.4, 0.12, 0.45, 0.0, 11.0, 11.2)
    # the front: three doors below, three tall windows above, with the red crosses and niches between them
    for x in (5.5, 0.2, -5.0):
        fg_opening(m, x, z1, 0.0, 1.7, 0.0, 3.8, "door")
        fg_opening(m, x, z1, 0.0, 1.5, 6.0, 9.1)
        m.box(GD_RED, x - 0.14, x + 0.14, 9.7, 10.5, z1, z1 + 0.1)
        m.box(GD_RED, x - 0.36, x + 0.36, 10.0, 10.25, z1, z1 + 0.09)
    for x in (2.9, -2.45):
        panel(m, GD_RED, x, z1, 0.0, 1.2, 6.2, 8.2)
        panel(m, GD_LIGHT, x, z1, 0.0, 0.7, 6.4, 7.7, proud=0.12)
        m.box(GD_RED, x - 0.45, x + 0.45, 8.2, 8.35, z1, z1 + 0.1)
        m.box(GD_RED, x - 0.12, x + 0.12, 8.35, 9.0, z1, z1 + 0.1)
    for x, deg in ((x1, 90.0), (x0, 270.0)):
        for z in (7.6, 3.6):
            fg_opening(m, x, z, deg, 1.0, 6.0, 8.6)
        fg_opening(m, x, 5.6, deg, 1.3, 0.0, 3.2, "door")
    for x in (-5.0, -1.6):
        fg_opening(m, x, z0, 180.0, 1.0, 6.0, 8.4)
        fg_opening(m, x, z0, 180.0, 1.0, 1.4, 3.6)
    # the low range behind
    w = (0.3, 6.7, -12.4, z0)
    m.box(GD_STONE, w[0], w[1], 0.0, 5.0, w[2], w[3])
    m.box("paving", w[0] + 0.4, w[1] - 0.4, 5.0, 5.05, w[2] + 0.4, w[3])
    gd_merlons(m, GD_STONE, (w[0], w[2]), (w[1], w[2]), 5.0, t=0.4, w=0.7, h=0.9)
    gd_merlons(m, GD_STONE, (w[1], w[2] + 1.0), (w[1], w[3] - 0.4), 5.0, t=0.4, w=0.7, h=0.9)
    gd_merlons(m, GD_STONE, (w[0], w[3] - 0.4), (w[0], w[2] + 1.0), 5.0, t=0.4, w=0.7, h=0.9)
    for z in (-9.6, -5.4):
        fg_opening(m, w[1], z, 90.0, 1.2, 0.0, 2.7, "door")
        fg_opening(m, w[0], z, 270.0, 0.8, 1.4, 2.8)


# The enclosure's wall: OSM's ring (way 1536242568), with the gates on it, and the wall between Bakaffa's wing and Mentewab's castle.

FG_RING = [(12.6083683, 37.4706865), (12.6079114, 37.4706345), (12.6074214, 37.4705696), (12.6069436, 37.4704776), (12.6068984, 37.4704602),
           (12.6067807, 37.4703824), (12.6067396, 37.4702587), (12.606848, 37.4699155), (12.6069039, 37.4697685), (12.6069196, 37.469727),
           (12.6069098, 37.4697071), (12.6069, 37.4696872), (12.6068996, 37.4696713), (12.606806, 37.4696734), (12.6068932, 37.4693256),
           (12.6070131, 37.4691403), (12.6071143, 37.4690405), (12.6076916, 37.4691619), (12.6076806, 37.4692834), (12.6080225, 37.4692806),
           (12.6081231, 37.4692311), (12.6081603, 37.4690842), (12.608567, 37.4691633), (12.6086284, 37.4688145), (12.6087202, 37.4688428),
           (12.6088593, 37.4689093), (12.6092307, 37.4693068), (12.6096181, 37.4697333), (12.6097069, 37.4702233), (12.6097042, 37.470533),
           (12.6097436, 37.470606), (12.6096799, 37.4706421), (12.6096602, 37.4706533), (12.6095816, 37.4706581), (12.6094975, 37.4705137),
           (12.6093406, 37.4703223), (12.6089751, 37.470352), (12.6089241, 37.4703546), (12.6089153, 37.4701742), (12.6087009, 37.4701879),
           (12.608547, 37.4704242), (12.608377, 37.4705968)]
FG_COURT = [[(12.6094606, 37.4697925), (12.6095323, 37.4697781), (12.6095879, 37.4700675)], [(12.6094543, 37.4700944), (12.6094321, 37.4700989)],
            [(12.6083579, 37.4703246), (12.6084181, 37.4702763), (12.6084993, 37.470118), (12.6085595, 37.4699786)]]
FG_WALL_AT = (12.60830, 37.46985)
# The gates: metres along the ring from its first point (OSM maps five on it: the places of the others are estimated).
FG_GATES = [70.0, 165.0, 247.0, 330.0, 420.0, 510.0, 625.0, 706.0, 800.0, 880.0, 960.0, 1010.0]


def fg_walls_real(m):
    ring = outline_xz(FG_WALL_AT, FG_HEADING, FG_RING)
    cum = [0.0]
    for a, b in zip(ring, ring[1:] + ring[:1]):
        cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    high = 4.2

    def stretch_of(a, b, h=high):
        """A stretch of wall with its rounded coping."""
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        if length < 0.3:
            return
        ux, uz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
        p, q = (a[0] - ux * 0.3, a[1] - uz * 0.3), (b[0] + ux * 0.3, b[1] + uz * 0.3)            # the corners closed
        gd_slope(m, GD_STONE, p, q, 0.9, h, h)
        n = (uz * 0.55, -ux * 0.55)
        pts = [(s[0] + n[0] * k, y, s[1] + n[1] * k) for s in (p, q) for k, y in ((-1, h), (1, h), (0.4, h + 0.35), (-0.4, h + 0.35))]
        m.solid(GD_LIGHT, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])

    for i, (a, b) in enumerate(zip(ring, ring[1:] + ring[:1])):
        length = cum[i + 1] - cum[i]
        ux, uz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
        s = 0.0
        for g in FG_GATES:
            if cum[i] <= g < cum[i + 1]:
                c = min(max(g - cum[i], 3.2), length - 3.2)
                stretch_of((a[0] + ux * s, a[1] + uz * s), (a[0] + ux * (c - 2.6), a[1] + uz * (c - 2.6)))
                gx, gz = a[0] + ux * c, a[1] + uz * c
                # a gatehouse: two walls with the archway through them, a vault's roof and battlements
                deg = math.degrees(math.atan2(uz, -ux))                                             # facing the ring's right, outwards
                p = [turned(gx, gz, deg, u, v) for u, v in ((2.6, 1.7), (-2.6, 1.7), (-2.6, -1.7), (2.6, -1.7))]
                gd_wall(m, GD_STONE, p[0], p[1], 0.7, 0.0, 6.0, [(2.6, 2.4, 0.0, 3.6)], GD_RED)
                gd_wall(m, GD_STONE, p[2], p[3], 0.7, 0.0, 6.0, [(2.6, 2.4, 0.0, 3.6)], GD_RED)
                for u in (-1, 1):
                    obox(m, GD_STONE, *turned(gx, gz, deg, u * 1.9, 0.0), 0.7, 1.05, deg, 0.0, 5.8)
                obox(m, GD_STONE, gx, gz, 1.3, 1.05, deg, 3.75, 5.8)
                gd_merlons(m, GD_STONE, p[0], p[1], 6.0, t=0.45, step=1.4, w=0.75, h=0.9)
                gd_merlons(m, GD_STONE, p[2], p[3], 6.0, t=0.45, step=1.4, w=0.75, h=0.9)
                s = c + 2.6
        stretch_of((a[0] + ux * s, a[1] + uz * s), b)
    for line in FG_COURT:
        pts = outline_xz(FG_WALL_AT, FG_HEADING, line)
        for a, b in zip(pts, pts[1:]):
            stretch_of(a, b, 3.2)


def gd_register(part, real, name, description, lat, lon, heading, osm, visitors, storeys):
    pid = f"{FG_ID}-{part}"

    def build(m):
        real(m)
        finish(m, pid)

    lat2, lon2 = origin_at(build, pid, lat, lon, heading)
    landmark(pid, name, description, name, dict(latitude=lat2, longitude=lon2, heading_deg=heading, osm=osm),
             storeys=storeys, jobs=2 if visitors else 0, basement_levels=0, depth_m=3.0)(build)
    EXTRA[pid] = attraction("landmark", visitors, 30, True).replace(*FG_TICKET) if visitors else NOT_VISITED
    return pid


FG_PIECES = [
    FG_ID,
    gd_register("iyasu-palace", iyasu_real, "Palace of Iyasu I",
                "The palace of Emperor Iyasu I in the royal enclosure of Gondar, of the end of the 17th century: a hall of two storeys, "
                "now roofless, with a tower under a barrel vault and a round one with a dome.",
                12.607698, 37.4702926, 319.9, "way/267159675", 150, 2),
    gd_register("library", library_real, "Library of Yohannes I",
                "The library of Emperor Yohannes I in the royal enclosure of Gondar, of about 1670: a square house of two "
                "storeys in ochre plaster under a pierced balustrade, with walled yards beside it.",
                12.6079891, 37.4697217, 230.0, "way/267159693", 60, 2),
    gd_register("chancellery", chancellery_real, "Chancellery of Yohannes I",
                "The chancellery and archive of Emperor Yohannes I in the royal enclosure of Gondar, of about 1670: a small "
                "hall over two arches, now without its roof, with a slender square tower.",
                12.608243, 37.469408, 200.0, "way/182025517", 60, 2),
    gd_register("dawit-hall", dawit_real, "Dawit III's Hall",
                "The hall that Emperor Dawit III built for song and dance in the royal enclosure of Gondar, about 1720: a long hall "
                "with a round corner tower, now without its roof.",
                12.6086414, 37.4700631, 213.0, "way/182025103", 100, 1),
    gd_register("bakaffa-castle", bakaffa_real, "Bakaffa's Castle",
                "The long banqueting hall of Emperor Bakaffa in the royal enclosure of Gondar, of the 1720s: a flat roof behind close "
                "battlements, a round tower with a dome, and the stables across the court.",
                12.6093311, 37.4696683, 345.0, "way/267159678", 150, 2),
    gd_register("mentewab-castle", mentewab_real, "Mentewab's Castle",
                "The castle of Empress Mentewab in the royal enclosure of Gondar, of the second quarter of the 18th century: two storeys of brown stone with red "
                "dressings and Gondar's crosses, and a square tower over the front.",
                12.6095407, 37.4701752, 255.0, "way/267159703", 100, 2),
    gd_register("walls", fg_walls_real, "Walls of Fasil Ghebbi",
                "The wall round the royal enclosure of Gondar, about 1 km long, and its gates.",
                *FG_WALL_AT, FG_HEADING, "way/1536242568", 0, 1),
]

SITES[FG_ID] = {
    "name": "Fasil Ghebbi", "real_name": "Fasil Ghebbi", "main": FG_ID,
    "description": "The royal enclosure of Gondar as one landmark: the castles, the halls, the library and the chancellery of Ethiopia's emperors of the 17th and 18th centuries, inside their wall.",
    "pieces": FG_PIECES, "ground": "pad",
}


# =============================================================================
# Dona Ana Bridge over the Zambezi, Sena to Mutarara (1934)
# =============================================================================
#
# The 40 truss spans, way 32776288, straight from end to end, in two pieces that meet on a pier (see "register_piece").

DA_ID = "dona-ana-bridge"
DA_LINE = Alignment([(-17.4455004, 35.0386104), (-17.4381711, 35.0657601)])     # Sena (south-west) to Mutarara
DA_SPANS = [50.3] * 7 + [80.0] * 33            # LNEC: seven of 50.30 m and 33 of 80.00 m, 2 992.1 m (their order: estimate)
DA_PIERS = [DA_LINE.length * math.fsum(DA_SPANS[:k]) / math.fsum(DA_SPANS) for k in range(len(DA_SPANS) + 1)]
DA_CUT = 21                                    # the pier where the two pieces meet
DA_WATER = 42.0                                # the river here above the sea (SRTM, 41 to 44 m beside the bridge)
DA_RAIL = DA_WATER + 11.0                      # the rails over the water (estimate)
DA_CHORD = DA_RAIL - 1.3                       # the lower chords' middle (estimate)
DA_UNDER = DA_CHORD - 0.3
DA_X = 2.75                                    # each truss from the track's middle (estimate)
DA_PATH_X, DA_PATH_HALF = 4.5, 1.2             # way 570690312: 4.4 to 4.7 m south-east of the track; its width an estimate
# The trusses' depth at the panel points: Parker trusses of ten panels, 12 m deep at most, and Pratt trusses of six.
DA_PARKER = [0.0, 8.0, 10.0, 11.2, 11.8, 12.0, 11.8, 11.2, 10.0, 8.0, 0.0]
DA_PRATT = [0.0, 8.0, 8.0, 8.0, 8.0, 8.0, 0.0]


def da_span(m, z0, z1):
    """One simple span between two piers: two trusses with curved or level top chords, the floor beams and the bracing."""
    steel = "paint_grey"
    depth = DA_PARKER if z1 - z0 > 65.0 else DA_PRATT
    a, b = z0 + 0.35, z1 - 0.35
    n = len(depth) - 1
    zs = [a + (b - a) * k / n for k in range(n + 1)]
    top = [DA_CHORD + d for d in depth]
    for s in (-1, 1):
        x = s * DA_X
        m.box(steel, x - 0.25, x + 0.25, DA_CHORD - 0.3, DA_CHORD + 0.3, a, b)
        for k in range(n):                                              # the end posts and the upper chord
            m.beam(steel, (x, top[k], zs[k]), (x, top[k + 1], zs[k + 1]), 0.55)
        for k in range(1, n):
            m.beam(steel, (x, DA_CHORD, zs[k]), (x, top[k], zs[k]), 0.32)
        for k in range(1, n - 1):                                       # the diagonals fall towards mid-span
            p, q = ((top[k], DA_CHORD) if k < n // 2 else (DA_CHORD, top[k + 1]))
            m.beam(steel, (x, p, zs[k]), (x, q, zs[k + 1]), 0.28)
        for z in (a + 0.5, b - 0.5):                                    # the bearings on the piers
            m.box("iron", x - 0.45, x + 0.45, DA_UNDER - 0.5, DA_UNDER, z - 0.4, z + 0.4)
    for k in range(1, n):                                               # the struts between the upper chords, the wind bracing
        m.beam(steel, (-DA_X, top[k], zs[k]), (DA_X, top[k], zs[k]), 0.3)
        if k < n - 1:
            s = 1 if k % 2 else -1
            m.beam(steel, (-s * DA_X, top[k], zs[k]), (s * DA_X, top[k + 1], zs[k + 1]), 0.2)
    for k in (1, n - 1):                                                # the portals
        m.box(steel, -DA_X, DA_X, top[k] - 1.3, top[k] - 0.7, zs[k] - 0.12, zs[k] + 0.12)
    for k in range(n + 1):                                              # the floor beams, carried out under the walkway
        m.box(steel, -DA_X, DA_PATH_X + DA_PATH_HALF, DA_CHORD - 0.2, DA_CHORD + 0.3, zs[k] - 0.15, zs[k] + 0.15)


def da_pier(m, z, side):
    """A concrete pier with pointed ends, down into the river's bed; side 1 or -1 is the half of it on that side of z (at a
    piece's end), 0 the whole."""
    for grow, y0, y1, mat in ((0.0, DA_WATER - 6.0, DA_UNDER - 1.3, "concrete"), (0.35, DA_UNDER - 1.3, DA_UNDER - 0.5, "concrete_light"),
                              (0.8, DA_WATER - 6.0, DA_WATER + 1.0, "concrete_dark")):
        x, tip, h = 3.6 + grow, 5.0 + grow, 1.5 + grow
        front, back = [(x, z + h), (-x, z + h)], [(-x, z - h), (x, z - h)]
        pts = [(tip, z)] + (front if side >= 0 else []) + [(-tip, z)] + (back if side <= 0 else [])
        poly_prism(m, mat, pts, y0, y1)


def da_build(k0, k1):
    def build(m, scale):
        tm = (DA_PIERS[k0] + DA_PIERS[k1]) / 2
        zs = [(t - tm) * scale for t in DA_PIERS[k0:k1 + 1]]
        z0, z1 = zs[0], zs[-1]
        for a, b in zip(zs, zs[1:]):
            da_span(m, a, b)
        for i, z in enumerate(zs):
            da_pier(m, z, 1 if i == 0 else -1 if i == len(zs) - 1 else 0)
        # the track in its trough, on stringers
        m.box("paint_grey", -1.6, 1.6, DA_CHORD + 0.3, DA_RAIL - 0.45, z0, z1)
        m.box("gravel", -1.5, 1.5, DA_RAIL - 0.45, DA_RAIL - 0.15, z0, z1)
        sleepers_z(m, 0.0, DA_RAIL - 0.13, z0, z1, spacing=1.3, length=2.0)       # Cape-gauge sleepers (#988)
        for r in (-1, 1):
            x = r * 1.067 / 2
            m.box("steel", x - 0.05, x + 0.05, DA_RAIL - 0.15, DA_RAIL, z0, z1)
        # the walkway outside the south-east truss, with its railings
        p0, p1 = DA_PATH_X - DA_PATH_HALF, DA_PATH_X + DA_PATH_HALF
        m.box("concrete_light", p0, p1, DA_CHORD + 0.3, DA_RAIL - 0.75, z0, z1)
        for x in (p0 + 0.04, p1 - 0.04):
            for y in (DA_RAIL - 0.2, DA_RAIL + 0.35):
                m.box("steel", x - 0.04, x + 0.04, y - 0.04, y + 0.04, z0, z1)
            n = int(round((z1 - z0) / 8.0))
            for i in range(n):
                z = z0 + (z1 - z0) * (i + 0.5) / n
                m.box("steel", x - 0.05, x + 0.05, DA_RAIL - 0.75, DA_RAIL + 0.35, z - 0.05, z + 0.05)
    return build


def da_tables(k0, k1):
    def tables(at, scale):
        tm = (DA_PIERS[k0] + DA_PIERS[k1]) / 2
        zs = [(t - tm) * scale for t in DA_PIERS[k0:k1 + 1]]
        solids = []
        for i, z in enumerate(zs):
            if i in (0, len(zs) - 1):
                solids.append((0.0, z + (0.9 if i == 0 else -0.9), 5.4, 0.9, DA_UNDER - 0.5))
            else:
                solids.append((0.0, z, 5.4, 1.85, DA_UNDER - 0.5))
        line = (zs[0], (zs[0] + zs[-1]) / 2, zs[-1])
        return bridge_tables(at, solids, [(z, DA_UNDER) for z in line], DA_PATH_X + DA_PATH_HALF, 12.6, [
            # OSM way 32776288: one track, 1067 mm, not electrified, no maxspeed.
            ("railway", ['network = "rail"', 'rail = "heavy"', "tracks = 1", 'electrification = "none"', "gauge_mm = 1067"],
             [(0.0, DA_RAIL, z) for z in line]),
            # OSM way 570690312: a path for walking and cycling, no vehicles.
            ("path", ['network = "path"', 'preset = "core.shared-path"'], [(DA_PATH_X, DA_RAIL - 0.75, z) for z in line])])
    return tables


for da_key, da_name, da_k0, da_k1, da_what in (
        ("sena", "Dona Ana Bridge, Sena side", 0, DA_CUT, "seven spans of 50 m and fourteen of 80 m from the Sena bank"),
        ("mutarara", "Dona Ana Bridge, Mutarara side", DA_CUT, len(DA_SPANS), "nineteen spans of 80 m to the Mutarara bank")):
    register_piece(
        f"{DA_ID}-{da_key}", da_name,
        f"One of the two parts of the railway bridge over the lower Zambezi between Sena and Mutarara in Mozambique, finished in 1934 "
        f"and 3.67 km long with its approach viaducts: {da_what}, steel trusses with curved upper chords on concrete piers. One track "
        "of 1067 mm gauge, not electrified, and a walkway for people and bicycles. Joins the other part end to end.",
        "Dona Ana Bridge", "way/32776288", DA_LINE, DA_PIERS[da_k0], DA_PIERS[da_k1], da_build(da_k0, da_k1), da_tables(da_k0, da_k1),
        dict(datum="sea"), stretch=GAME_SCALE)


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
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
        text = f.read().replace("europe_city.py", SCRIPT)
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
