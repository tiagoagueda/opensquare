#!/usr/bin/env python3
"""Generates the base game's landmarks of Japan.

    python3 Tools/assets/landmarks_jp.py [--list]

core.landmarks-jp: unique landmarks that stand for real structures in Japan, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 154, 155 and 157 to
161). Built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never
traced from drawings or photographs.

Sources, read on 8 December 2026 (entries 157 and 159 to 161 on 23 December 2026, the stages of Tokyo Station
and Himeji's baileys on 25 December 2026): Wikidata (through the query service) for
heights and dates; OpenStreetMap (the API) for the geometry (positions, outlines, lengths and spans) and the roads on the
bridges; where Wikidata gives no height, OSM's tagged height.
A figure marked "Estimated" is in neither; structural detail (bays, storeys, spans, colours' bands) is stylised. Names are the
usual English (romanised) ones; the Japanese ones come later as the assets' own translations (#821).

- Tokyo Tower, Shiba Park, Tokyo (Tachu Naito, 1958; rights: Naito died in 1970, see LANDMARKS_WORLD.md "Rights"). Wikidata: 332.6 m,
  opened 23 December 1958. OSM: relation 4247312 (the tower and the Foot Town building under it, its outline way 30526374, 21 m high);
  the four leg foundations (ways 1244967004 to 1244967007, 6.8 m square, 7 m high), whose centres are 57.5 to 60 m (58.3 on average)
  from their middle, the tower's centre and the origin, on the square's diagonals: the faces look 33.7 degrees east of north (the
  heading). The 3D parts tagged on OSM give the main deck (way 313815246, 120 to 130 m, 29.5 m across), the lattice 19.5 m square
  up to 150 m (way 315657519) and 8.3 m square from 217 to 241 m (way 1244966979), the top deck's drum 12.4 m across (224 to 227 m,
  241 to 251 m: ways 1244966986, 313815247, 1244966985) and the antenna 3 m square from 251 to 311 m, 0.5 m to the 332.6 m (ways
  1244966987 to 1244966990); OSM tags FM radio (communication:radio=fm) and the opening hours (09:00 to 23:00). OSM's top
  (way 1244966990, 332.6 m) agrees with Wikidata.
  Broadcasting now: the six Tokyo television broadcasters (NHK General and Educational, NTV, TBS, Fuji TV, TV Asahi, TV Tokyo)
  moved their digital transmitters to Tokyo Skytree on 31 May 2013, and Tokyo Tower has since been their standby (backup) site,
  with NHK-FM's; two FM stations broadcast from it as their main transmitter: TOKYO FM (JOAU-FM, 80.0 MHz, 10 kW, ERP 125 kW,
  from the top of the tower since 11 February 2013) and InterFM897 (JODW-FM, 89.7 MHz, 13 kW; the frequency since June 2015).
  Sources: the Ministry of Internal Affairs and Communications' licence register (無線局免許状情報, as cited by ja.wikipedia
  "東京タワー", read 8 December 2026: the station table, retrieved by it 16 December 2015); the MIC Kanto Bureau's press release
  of 24 June 2015 (soumu.go.jp/soutsu/kanto/press/27/0624ho.html: InterFM from 76.1 to 89.7 MHz). So [broadcast] declares the
  two FM stations (radio_stations = 2, radio_erp_kw = 125, TOKYO FM's; InterFM's ERP is not given) and no television: standby
  transmitters carry nothing while Skytree is on air. Estimated: the FM antennas' height (300 m, in the antenna section from
  251 to 311 m on OSM) and the radio range (70 km, about the radio horizon from 300 m: no service area in kilometres is
  published). Also estimated: the lattice's width at 40, 80 and 120 m (28, 18.5 and 13 m half sides, a curve between the legs'
  41.2 m and the 9.75 m at 150 m), the bands of orange and white, the bays, the ticket and the visitors. The model's Foot Town is the convex hull of its outline. RIGHTS: Tachu Naito's design (he died in
  1970); the model is a stylised lattice from the published overall dimensions, not a replica; the owner must do the rights check
  before release.
- Akashi Kaikyō Bridge, Kobe to Awaji Island (1998). Wikidata: towers 282.8 m (the height used), 3 911 m, longest span 1 991 m
  (and 1 990 m), opened 5 April 1998. OSM (the geometry used): relation 6011284 (the bridge, tagged length 3911m), its outline way
  400448368 (3 953 m along its middle line, 35 to 37 m wide), the two main towers (ways 400448366 and 400448367, 52 m across the
  deck and 12.5 to 18.6 m along it, tagged height 298.3 m; their centres 1 990 m apart: the main span), the Awaji anchorage (way
  400448369, from 12.7 m beyond the outline's south end to 50 m inside it, 63.9 m wide; its centre, 18.7 m from the end, is where
  the model's cables end). The Awaji side span is so 943 m from the anchorage's centre to the south tower; the Kobe anchorage is
  not on OSM, so the model's is the Awaji one's mirror, 943 m past the north tower. The alignment is the outline's middle line,
  straight, bearing 35.3 degrees from Awaji to Kobe.
  The roads: OSM ways 26809186 and 506522782, the Kobe-Awaji-Naruto Expressway (E28), highway=motorway, three lanes each way,
  oneway, maxspeed 80, foot=no, each a single way from 4 364 and 4 398 m long that covers the bridge from end to end, so the
  deck carries three lanes each way along its whole length (read from end to end; past the Kobe end they go on as viaducts,
  ways 506522781 and 18576866, to the Maiko tunnel). The bridge is cut into three pieces under 2.1 km (a model is flat: see
  landmarks_north_europe.py, "Bridges in pieces"): the Awaji side span, the main span with both towers, the Kobe side span. The
  approaches are not built: the Kobe viaducts and the Awaji end's roads are left to ordinary viaducts snapped to the deck's ends
  in the game (#925).
  Estimated: the road's level (a vertical curve from 50 m above the sea at the ends to 82 m at mid-span; 74 m at the towers),
  the stiffening truss (14 m deep, 35.5 m wide: the outline's width; panels about 30 m), the cables' sag (to 10 m above the road
  at mid-span), the towers' legs (12 m across, 14 m along, 20 m from the axis), cross beams and their bracing, the anchorages'
  height and the Kobe one's place and size (the Awaji one's mirror), the lane width (3.5 m) and the lamps.
- Himeji Castle, Himeji (the keeps finished in 1609, the west bailey about 1618; Wikidata gives the castle's founding, 1347, and no height). OSM way 23707900:
  the keep, 30.2 m east to west by 25.6 m north to south (its long side bears 95.4 degrees), 46.4 m high (OSM's height, used as
  Wikidata has none), six levels (building:levels),
  a charge of 1000 JPY and the opening hours (09:00 to 17:00 from late April to August, 16:00 the rest of the year). The keep faces
  south, down the castle's approach: heading 185.4, +Z to the south. Estimated: the stone base's height
  (15 m) and batter (3 m each side), the five tiers' sizes and heights, the roofs' overhangs, the gables, the ticket in euros (6,
  the 1000 JPY at an estimated rate).
  The site, read on 25 December 2026. ja.wikipedia "姫路城": a stone base of 14.85 m under 31.5 m of building; Himeyama, the hill, 45.6 m; the
  eastern and western small keeps of three tiers and three floors, the north-western (Inui) of three tiers and four; the ranges between
  them of two storeys; the west bailey laid out by Honda Tadamasa about 1618. Outlines from OSM: the small keeps and their ranges (way
  512413531, 512413532, the Bizen gate 694032161), the northern turrets (the I and Ro ranges 415824812, the Shio range 23707905, ways 415824811
  and 415824819), the Bizen-maru's retaining wall (363164099), the Drum Turret (236941966), the Nu gate (236855786), the Chi turret
  (236855797) and those after it (415824817, 415824813), the Hishi gate (236787752), the Ha and Ni gates and the Ro turret (279502224, 279502237,
  279502234), the west bailey's retaining wall (282198602), its range (282198599, 282198600, 23707897, 363164105, 282198596, 282198598, 363164106,
  282198597), the Kesho turret (23707898), the Wa turret (282198595) and the Ka turret (236941938). Each piece stands level on a pad of its own: the
  heights of the terraces (the west bailey 13 m over its pad, the Bizen-maru 7 m) were chosen from the pads' heights in the Copernicus DEM (50 m
  under the keeps, 49 the northern turrets, 43 the Bizen-maru and the Ni gate, 35 the Chi turret, 28 the Hishi gate, 24 the west bailey), so
  that they come out near the real ones. Estimated: every height but the main keep's, the turrets' tiers and windows, the walls' run where OSM
  has none, the trees, the price. Not built: the storehouses, the smaller gates, the To gates and the last 8 m of the northern range, the lower
  baileys, the moats. The outer walls of the site were longer; what is built is as it has stood since about 1618.
- Todai-ji, the Great Buddha Hall, Nara (founded 752, the present hall of 1709). Wikidata (Q3012032): 48.742 m high, 57.012 m
  wide, 50.48 m deep. OSM: way 43558119 (height 48.742, charge 800 JPY, three levels), whose outline, 73.7 by 65.6 m, is larger
  than the hall: it is taken as the stone terrace the hall stands on, and its south side (heading 179.8) as the front. The hours
  are OSM's for the temple (way 1134669589, April to October 07:30 to 17:30; 08:00 to 17:00 in winter). Estimated: the terrace's
  height (2.2 m) and steps, the seven bays a side, the eaves (70.8 by 64 m below, 59.2 by 53.2 m above, 14.4 and 29.8 m up), the
  upper storey's size, the curved gable over the doors (karahafu), the ticket in euros (5, the 800 JPY at Himeji's estimated
  rate), the visitors. Stylised: the bracket arms, the lattices, the gilded ridge ends. The octagonal lantern before the hall and
  the cloister are not built.
- To-ji, the five-storey pagoda, Kyoto (1644). Wikidata (Q107020572) and OSM (way 187657226, five levels): 55 m. OSM's outline,
  20.4 by 20.7 m, square to north, is taken as the stone terrace; the front is the south. The hours are OSM's for the halls beside
  it in the same precinct (ways 187657231 and 187657220: 08:00 to 17:00; the second fee=yes, with no amount, so no ticket here).
  Estimated: the storeys' heights and widths (the body 9.5 m square at the foot, 6.4 m at the top; the eaves 18.2 to 14.2 m), the
  finial's 15.6 m, the visitors. Stylised: brackets, railings, green barred windows, wind bells.
- Tokyo Station, the Marunouchi building, Tokyo (Tatsuno Kingo, who died in 1919; opened 20 December 1914, Wikidata Q283196, which
  gives no height). OSM: relation 4856156 (the building) and its parts, whose places and heights the model takes: the long wing 21
  m deep (4856157: 22 m, the roof 5 m of it), the two octagonal halls 20.1 m from middle to corner (4856158: 28 m) under domes on
  drums 11.2 m from middle to corner (4856159: 36 m, the roof 9 m of it), the carriage entrance (4856160: 7 m), the north wing
  (4856165) and the south wing (4856162 to 4856164), which turns back 45 degrees at its end, and the round corner turrets of the
  outline. The front looks west-north-west over the square (heading 287.1). 317 m from turret to turret along the front.
  Estimated: the storeys' heights, the middle pavilion's roof (24.4 m), the turrets' heights, the entrances' canopies, the jobs
  and visitors. Stylised: the windows, the white courses, the dormers, the chimneys and the gables. The platforms and their roofs
  are not built. OSM states neither hours nor a charge, so none are given.
  Stages, read on 25 December 2026. ja.wikipedia "東京駅", JR East's page on the restoration and an AIJ paper on the emergency repairs of 1945 to 1947
  (J-STAGE, "東京駅丸ノ内本屋の応急復旧工事"): opened on 20 December 1914; burnt out in the air raid of 25 May 1945; repaired by 1947 with two storeys, the third taken
  down, and plain eight-sided roofs in the domes' place, which stood until the works begun on 30 May 2007; restored to
  the state of 1914 by 1 October 2012 for 50 billion yen. The stage of 1914 is today's model; that of 1947 the same with the walls cut at
  the second storey (11.6 m, estimated) and the plain roofs. The ruin of 1945 to 1947 is not a stage of its own. Estimated: the plain
  roofs' height, the visitors of 1947 and the prices of the earlier stages.
- Great Seto Bridge, Honshu to Shikoku (10 April 1988). Wikidata (Q976648): 13 100 m with the coasts' viaducts. Built from the
  Honshu end of the Shimotsui-Seto Bridge to the Shikoku end of the Minami Bisan-Seto Bridge, 9 398 m, in nine pieces that join
  end to end: the six bridges between the islands and the three island viaducts that link their decks. The approach viaducts at
  the two coasts (on the Shikoku side the Bannosu Viaduct) are not built (#925). OSM: the expressway's two carriageways
  (highway=motorway, oneway, two lanes each, maxspeed 80, ref E30; from ways 83696970 and 83697001 in the north to 83697163 and
  83696925 in the south), whose middle line, smoothed over 60 m in the curves, is the alignment (they run 12 to 18 m apart, 8.4 m
  at the least on the Yoshima Bridge); the railway under it, the Honshi-Bisan line (ways 1160107315, 1160107316, 102203437 and
  102211197: two tracks, gauge 1067, 1500 V DC from a contact line, maxspeed 130; the tracks lie 5.1 m apart and are drawn 4 m
  apart, as the game spaces them); the bridges' outlines (relations 11161384 to 11161393, 25.7 m wide), which give the pieces'
  ends; and the footprints of towers, piers and anchorages (ways with bridge:support), which give the spans: Shimotsui-Seto
  (Q1795478): 1 475 m, towers 941 m apart (Wikidata: 1 447 and 940 m), 149 m high (Wikidata); its truss, side piers and the mouths
  of its anchor tunnels on Honshu from the owner's drawings (Honshi Technical Report 31, 33 and 129). Hitsuishijima (Q3424793): 781 m,
  towers 428 m apart. Iwakurojima (Q4571931): 813 m to the outline's end, towers 421 m apart. Wikidata has neither spans nor
  heights for the two; ja.wikipedia ("櫃石島橋", "岩黒島橋", read 23 December 2026) gives 790 m, main spans of 420 m and towers of 148 and
  152 m, and of 157 and 161 m, north to south: those heights are used. Yoshima (Q4572006): a truss of 843 m on OSM's piers, spans
  of 111, 141, 180, 238 and 172 m. Kita Bisan-Seto (Q3362596): 1 611 m from the north anchorage's front to the middle of the
  shared one, towers 990 m apart (Honshi Technical Report 33 and Wikidata, with side spans of 274 m; OSM has the southern tower 24 m
  too far north), 176 and 184 m high (report 33: the cables' tops at 175.4 and 183.8 m). Minami Bisan-Seto (Q3362454): 1 720 m, towers
  1 100 m apart (Wikidata: 1 723 and 1 100 m), 194 and 186 m high (report 33). Hitsuishijima Viaduct (Q11544656, 1 318 m): 30 piers
  from the general drawing in report 41 (47.1 m, 15 spans of 35 m, 52, 68, 68, 52 and ten of 40 m, and a steel truss of 101 m; OSM's
  footprints agree to 6 m but for 17P, which it has 27 m too far north). Iwakurojima Viaduct (Q11475711, 97 m), Yoshima Viaduct
  (Q11361910, 740 m): ten piers 62.5 m apart, the fourth 23 m long (report 25). The descriptions give the published spans. The
  levels are the owner's, over the datum T.P., the mean sea level. The road is at 52.93 m and the railway's formation at 40.02 m
  at Shimotsui-Seto's southern tower, falling 0.4 per cent to the south (Honshi Technical Report 31; the piers 21P to 24P of the
  Hitsuishijima Viaduct shorten by as much in report 41), and the road at 54.6 m at mid-span (the cables' top at 148.9 m less
  their sag of 94 m). The road then climbs 1 per cent (ja.wikipedia, "櫃石島橋": from Hitsuishijima): in the drawing of the
  Iwakurojima Bridge (report 31, scaled: its underside about 42 m up in the north and 49 m in the south), along the Yoshima
  Viaduct (report 25: 74.6 m at 1P, 78.6 m at 7P, 81.1 m at the end) and to the middle of the Kita Bisan-Seto Bridge (report 33:
  the formation at 76.4 m). It is at 89.73 m at the middle of the Minami Bisan-Seto Bridge and falls 1 per cent from there (report
  33). The grades meet over the anchorage the two last bridges share, where the road comes to 93 m, the figure en.wikipedia
  ("Great Seto Bridge") gives. From the road it is 12.91 m down to the formation and 1.72 and 14.72 m to the trusses' chords; the
  cables come down to 0.28 m over the road and splay at 45 m on Honshu (report 33) and 48 m on Hitsuishijima (report 31).
  Estimated: the lengths of the three vertical curves (180 m over the Shimotsui strait, 420 m at the end of the Hitsuishijima
  Viaduct, 1 800 m over the shared anchorage: those that fit the levels on either side, the cables' tops and the 93 m), the rails'
  top (0.4 m over the formation), the trusses' width (30 m), the hangers and the eleven stays each way, the towers' legs and
  bracing, the anchorages' and piers' heights and shapes, the Iwakurojima Viaduct's pier, the lane width (3.5 m) and the lamps.
  The piers go down to 10 m under the sea, so on an island they stand in the ground. The pieces are 0.11 per cent longer than the
  lengths above (GAME_SCALE), so that they meet to a centimetre or two on the game's map.
"""

import argparse
import bisect
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import GAME_SCALE, Kit, coord, game_origin, graded, lane_lines, lerp_table, move, poly_prism, rows, stretch  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
from lowpoly import Mesh  # noqa: E402
from track_sleepers import sleepers  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_jp.py"

PACK_ID = "core.landmarks-jp"
PACK = dict(
    name="Landmarks of Japan",
    description="Unique landmarks of Japan at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Japan, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
    sites={},                                       # works of several pieces, and those that changed over time: landmark_blueprints.py
    stages={},
)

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


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def attraction(capacity, open_h, close_h, ticket, stay, outdoor=False, points=None):
    """The [attraction] table; no hours (None) or no ticket (None) leaves those keys out; points None: from the size."""
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"' if points is None else f"points = {points}",
        f"capacity = {capacity}",
    ] + ([] if open_h is None else [
        f"open = {num(open_h) if open_h != int(open_h) else int(open_h)}",
        f"close = {num(close_h) if close_h != int(close_h) else int(close_h)}",
        'days = "daily"',
    ]) + ([] if ticket is None else [f"ticket = {ticket}"]) + [
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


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


def real_xz(east, north, heading):
    """East and north metres to the real-axes model's (x, z): +Z along the heading, +X a right angle clockwise from it."""
    h = math.radians(heading)
    return (east * math.cos(h) - north * math.sin(h), east * math.sin(h) + north * math.cos(h))


# ---- shapes -------------------------------------------------------------------------------------------------------

def rect_frustum(m, mat, hx0, hz0, hx1, hz1, y0, y1):
    """A rectangular frustum centred on the axis: half sizes hx0, hz0 at y0 and hx1, hz1 at y1 (a battered base, a roof skirt)."""
    p = [(-hx0, y0, -hz0), (hx0, y0, -hz0), (hx0, y0, hz0), (-hx0, y0, hz0),
         (-hx1, y1, -hz1), (hx1, y1, -hz1), (hx1, y1, hz1), (-hx1, y1, hz1)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def put(m, sub, turn, cx, cz):
    """Adds the model `sub`, turned by `turn` degrees (its +X towards the real x, z direction (cos, sin)) about its origin, at
    (cx, cz)."""
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    for mat, (pos, nor, idx) in sub.parts.items():
        p2, n2, i2 = m._part(mat)
        base = len(p2)
        p2.extend((round(cx + x * c - z * s, 4), y, round(cz + x * s + z * c, 4)) for x, y, z in pos)
        n2.extend((round(a * c - d * s, 6), b, round(a * s + d * c, 6)) for a, b, d in nor)
        i2.extend(base + i for i in idx)


def lattice(m, mats, sides, y0, y1, r0, r1, bays, leg=0.35, brace=0.14, start=0.0):
    """A steel lattice from y0 to y1 (as landmarks_portugal.py's): `sides` legs on a circle of radius r0 at the bottom and r1 at
    the top, a ring and one diagonal per face in each bay. mats: (legs, braces)."""
    def corner(i, y):
        t = (y - y0) / (y1 - y0)
        r = r0 + (r1 - r0) * t
        a = start + 2 * math.pi * i / sides
        return (r * math.cos(a), y, r * math.sin(a))

    for i in range(sides):
        m.beam(mats[0], corner(i, y0), corner(i, y1), leg)
    for b in range(bays + 1):
        y = y0 + (y1 - y0) * b / bays
        for i in range(sides):
            m.beam(mats[1], corner(i, y), corner(i + 1, y), brace)
    for b in range(bays):
        ya = y0 + (y1 - y0) * b / bays
        yb = y0 + (y1 - y0) * (b + 1) / bays
        for i in range(sides):
            if b % 2 == 0:
                m.beam(mats[1], corner(i, ya), corner(i + 1, yb), brace)
            else:
                m.beam(mats[1], corner(i + 1, ya), corner(i, yb), brace)


# =============================================================================
# Tokyo Tower (rights: model stylised from published overall dimensions only)
# =============================================================================

TOKYO_ID = "tokyo-tower"
TOKYO_H = 332.6
# The relation's reference point and the four leg foundations' centres from it (east, north metres; OSM ways 1244967004-7).
TOKYO_REF = (35.6585639, 139.74544)
TOKYO_LEGS = [(60.1, 15.1), (-11.2, 59.3), (-55.4, -7.8), (11.7, -53.8)]
TOKYO_C = (sum(p[0] for p in TOKYO_LEGS) / 4, sum(p[1] for p in TOKYO_LEGS) / 4)
TOKYO_HEADING = round(sum(((math.degrees(math.atan2(e - TOKYO_C[0], n - TOKYO_C[1])) - 45.0) % 90.0) for e, n in TOKYO_LEGS) / 4, 1)
TOKYO_DIAG = sum(math.hypot(e - TOKYO_C[0], n - TOKYO_C[1]) for e, n in TOKYO_LEGS) / 4      # 58.3 m
TOKYO_LAT, TOKYO_LON = move(TOKYO_REF[0], TOKYO_REF[1], TOKYO_C[0], TOKYO_C[1])
# The Foot Town building's outline (way 30526374), east and north metres from the tower's centre: its convex hull.
FOOT_TOWN = [(-45.9, 1.9), (-1.0, -36.3), (14.1, -46.1), (43.3, -2.8), (-20.0, 39.7)]
FOOT_TOWN_H = 21.0
# The lattice's half side (centre to face) by height: the legs at the foot, estimated at 40, 80 and 120 m, OSM at 150, 217 and 251.
TOKYO_PROFILE = [(0.0, TOKYO_DIAG / math.sqrt(2)), (40.0, 28.0), (80.0, 18.5), (120.0, 13.0), (150.0, 9.75), (217.0, 4.15),
                 (251.0, 2.2)]


def tokyo_real(m):
    # The leg foundations (6.8 m square, 7 m high) and Foot Town under the tower, its roof railing to 24 m.
    for e, n in TOKYO_LEGS:
        x, z = real_xz(e - TOKYO_C[0], n - TOKYO_C[1], TOKYO_HEADING)
        m.cbox("concrete", x, z, 6.8, 6.8, 0.0, 7.0)
    hull = [real_xz(e, n, TOKYO_HEADING) for e, n in FOOT_TOWN]
    poly_prism(m, "concrete_light", hull, 0.0, 3.0)
    poly_prism(m, "glass", hull, 3.0, FOOT_TOWN_H - 4.0)
    poly_prism(m, "concrete_light", hull, FOOT_TOWN_H - 4.0, FOOT_TOWN_H)
    # The lattice: four legs on the diagonals, curving in; orange and white bands of sections.
    start = math.pi / 4
    k = 0
    for (y0, h0), (y1, h1) in zip(TOKYO_PROFILE, TOKYO_PROFILE[1:]):
        mats = ("paint_orange", "paint_orange") if k % 2 == 0 else ("trim_white", "trim_white")
        legt = 3.0 - 2.2 * y0 / 251.0
        bays = max(2, int(round((y1 - y0) / max(6.0, h0 * 0.45))))
        lattice(m, mats, 4, y0, y1, h0 * math.sqrt(2), h1 * math.sqrt(2), bays, leg=legt, brace=max(0.3, legt * 0.4), start=start)
        k += 1
    # The arches between the legs at the foot (stylised): a beam across each face, 30 m up.
    hb = lerp_table(TOKYO_PROFILE, 30.0)
    for i in range(4):
        a, b = start + math.pi / 2 * i, start + math.pi / 2 * (i + 1)
        r = hb * math.sqrt(2)
        m.beam("paint_orange", (r * math.cos(a), 30.0, r * math.sin(a)), (r * math.cos(b), 30.0, r * math.sin(b)), 1.6)
    # The main deck, 120 to 130 m, 29.5 m across (an octagon), its roof and floor plates.
    r8 = 14.75 / math.cos(math.pi / 8)
    m.frustum("concrete_light", 0, 0, r8 * 0.92, r8, 117.5, 120.0, seg=8)
    m.frustum("glass", 0, 0, r8, r8, 120.0, 129.0, seg=8)
    m.frustum("trim_white", 0, 0, r8, r8 * 0.9, 129.0, 130.0, seg=8)
    m.frustum("concrete_light", 0, 0, r8 * 0.98, r8 * 0.98, 124.4, 124.8, seg=8)
    # The top deck: the drum 12.4 m across, white at 224 to 227 m and 241 to 246 m, the red one to 251 m.
    m.frustum("trim_white", 0, 0, 6.2, 6.2, 224.0, 227.0, seg=16)
    m.frustum("glass", 0, 0, 6.0, 6.0, 227.0, 241.0, seg=16)
    m.frustum("trim_white", 0, 0, 6.2, 6.2, 241.0, 246.0, seg=16)
    m.frustum("paint_orange", 0, 0, 6.2, 4.0, 246.0, 251.0, seg=16)
    # The antenna: 3 m square, red, white, red from 251 to 311 m, then the 0.5 m mast to the top.
    for y0, y1, mat in ((251.0, 274.0, "paint_orange"), (274.0, 301.0, "trim_white"), (301.0, 311.0, "paint_orange")):
        m.box(mat, -1.5, 1.5, y0, y1, -1.5, 1.5)
    m.box("paint_orange", -0.25, 0.25, 311.0, TOKYO_H, -0.25, 0.25)
    beacon(TOKYO_ID, m, 0.0, TOKYO_H - 1.0, 0.0)
    for x, z in ((-1.5, -1.5), (1.5, 1.5)):
        beacon(TOKYO_ID, m, x, 300.0, z)
    for i in range(4):
        a = start + math.pi / 2 * i
        beacon(TOKYO_ID, m, r8 * 0.95 * math.cos(a), 130.0, r8 * 0.95 * math.sin(a))


def tokyo_build(m):
    tokyo_real(m)
    finish(m, TOKYO_ID)


TOKYO_LAT2, TOKYO_LON2 = origin_at(tokyo_build, TOKYO_ID, TOKYO_LAT, TOKYO_LON, TOKYO_HEADING)


@landmark(
    TOKYO_ID, "Tokyo Tower",
    "Tokyo's lattice tower in Shiba Park, 1958, 332.6 m: four legs 82 m apart at the foot rise in orange and white bands to "
    "the main deck 120 m up and the top deck at 250 m, under its antennas. Two FM stations, TOKYO FM and InterFM897, broadcast "
    "from it, and it stands by for Tokyo's television, which moved to Tokyo Skytree in 2013. Foot Town, a building of "
    "shops and attractions, stands between its legs. Open to visitors. The model is a stylised mass from the published overall "
    "dimensions, not a replica.",
    "Tokyo Tower",
    dict(latitude=TOKYO_LAT2, longitude=TOKYO_LON2, heading_deg=TOKYO_HEADING, osm="relation/4247312"),
    broadcast=dict(antenna_height_m=300.0, radio_range_km=70.0, radio_erp_kw=125.0, radio_stations=2),
    storeys=5, jobs=200, basement_levels=1, depth_m=8.0)
def tokyo_tower(m):
    tokyo_build(m)


EXTRA[TOKYO_ID] = attraction(capacity=8000, open_h=9, close_h=23, ticket=7, stay=90)      # OSM's hours; ticket and visitors estimated


# =============================================================================
# Akashi Kaikyō Bridge (1998): Awaji Island to Kobe, 3 953 m on OSM, in three pieces
# =============================================================================

AK_ID = "akashi-kaikyo-bridge"
# The outline's middle line (way 400448368): the middle of its south (Awaji) end and of its north (Kobe) end.
AK_S = ((34.6024517 + 34.6022435) / 2, (135.00844 + 135.008764) / 2)
AK_N = ((34.6312897 + 34.6314505) / 2, (135.0336744 + 135.0333974) / 2)
AK_TOWERS_LL = ((34.60940565, 135.0146798), (34.6240172, 135.02724245))      # ways 400448366 and 400448367's centres
AK_LEN = distance(AK_S, AK_N)                                                    # 3 953 m


def ak_chainage(p):
    e, n = offset(AK_S, p)
    h = math.radians(bearing(AK_S, AK_N))
    return e * math.sin(h) + n * math.cos(h)


AK_P0, AK_P1 = (ak_chainage(p) for p in AK_TOWERS_LL)                            # the towers: 962 and 2 952 m from the Awaji end
AK_ANCH = (-12.7, 50.0)                # the Awaji anchorage along the axis (way 400448369), from the outline's south end
AK_ANCH_HALF = 31.95                   # and its half width (63.9 m)
AK_A0 = (AK_ANCH[0] + AK_ANCH[1]) / 2                                             # the cables end at its centre
AK_SIDE = AK_P0 - AK_A0                                                           # 943 m side spans (OSM)
AK_A1 = AK_P1 + AK_SIDE                                                           # the Kobe anchorage: the Awaji one's mirror
AK_ANCH_HALF_LEN = (AK_ANCH[1] - AK_ANCH[0]) / 2
AK_TOWER_H = 282.8
AK_HALF = 17.75                       # the deck 35.5 m wide (the outline)
AK_DEPTH = 14.0                       # the stiffening truss (estimate)
AK_LEG_X = 20.0                       # the towers' legs and the cables' planes, either side of the axis (estimate)
AK_END_Y, AK_MID_Y = 50.0, 82.0       # the road above the sea at the ends and at mid-span (estimates)
AK_MID = (AK_P0 + AK_P1) / 2
AK_LANE = 3.5


def ak_road(t):
    """The road's level: a vertical curve (a parabola) from the ends to mid-span."""
    u = (t - AK_MID) / (AK_LEN / 2)
    return AK_MID_Y - (AK_MID_Y - AK_END_Y) * u * u


def ak_cable(t):
    """The main cables: a parabola over the main span to 10 m above the road at mid-span, straight to the anchorages."""
    saddle = AK_TOWER_H - 3.0
    if AK_P0 <= t <= AK_P1:
        u = (t - AK_MID) / ((AK_P1 - AK_P0) / 2)
        low = ak_road(AK_MID) + 10.0
        return low + (saddle - low) * u * u
    end = ak_road(0.0) + 6.0
    if t < AK_P0:
        return end + (saddle - end) * (t - AK_A0) / (AK_P0 - AK_A0)
    return end + (saddle - end) * (AK_A1 - t) / (AK_A1 - AK_P1)


def ak_truss_side(m, x, ta, tb, tm):
    """One side's Warren truss from ta to tb, depth AK_DEPTH under the road."""
    n = max(1, int(round((tb - ta) / 30.0)))
    top = lambda t: ak_road(t) - 0.9
    bot = lambda t: ak_road(t) - AK_DEPTH
    ts = [ta + (tb - ta) * k / n for k in range(n + 1)]
    for a, b in zip(ts, ts[1:]):
        m.beam("paint_grey", (x, top(a), a - tm), (x, top(b), b - tm), 1.2)
        m.beam("paint_grey", (x, bot(a), a - tm), (x, bot(b), b - tm), 1.2)
        c = (a + b) / 2
        m.beam("paint_grey", (x, bot(a), a - tm), (x, top(c), c - tm), 0.8)
        m.beam("paint_grey", (x, top(c), c - tm), (x, bot(b), b - tm), 0.8)


def ak_deck(m, t0, t1, tm):
    """The deck from t0 to t1: the road slab, the parapets and median, the two trusses, the floor beams under."""
    n = max(1, int(round((t1 - t0) / 60.0)))
    ts = [t0 + (t1 - t0) * k / n for k in range(n + 1)]
    for a, b in zip(ts, ts[1:]):
        ya, yb = ak_road(a), ak_road(b)
        deckbox(m, "asphalt", -AK_HALF, AK_HALF, a - tm, ya - 0.9, ya, b - tm, yb - 0.9, yb)
        deckbox(m, "concrete_light", -0.4, 0.4, a - tm, ya, ya + 0.9, b - tm, yb, yb + 0.9)
        for s in (-1, 1):
            x0, x1 = sorted((s * (AK_HALF - 0.4), s * AK_HALF))
            deckbox(m, "paint_grey", x0, x1, a - tm, ya, ya + 1.2, b - tm, yb, yb + 1.2)
        deckbox(m, "paint_grey", -AK_HALF + 0.6, AK_HALF - 0.6, a - tm, ya - AK_DEPTH, ya - AK_DEPTH + 0.8,
                b - tm, yb - AK_DEPTH, yb - AK_DEPTH + 0.8)
    for s in (-1, 1):
        ak_truss_side(m, s * (AK_HALF - 0.6), t0, t1, tm)


def ak_cables(m, t0, t1, tm):
    """The two main cables over t0..t1 and their hangers every 24 m down to the deck's edges."""
    ts = sorted(set([t0, t1] + [t for t in (AK_P0, AK_P1) if t0 < t < t1]
                    + [AK_A0 + 40.0 * k for k in range(int((AK_A1 - AK_A0) / 40.0) + 1) if t0 < AK_A0 + 40.0 * k < t1]))
    ts = [t for t in ts if AK_A0 <= t <= AK_A1] or [t0, t1]
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("steel", (s * AK_LEG_X, ak_cable(a), a - tm), (s * AK_LEG_X, ak_cable(b), b - tm), 0.6, 0.6, seg=6)
        t = AK_A0 + 24.0
        while t < AK_A1 - 20.0:
            if t0 <= t <= t1 and abs(t - AK_P0) > 15.0 and abs(t - AK_P1) > 15.0 and ak_cable(t) - ak_road(t) > 2.0:
                m.beam("steel", (s * AK_LEG_X, ak_cable(t), t - tm), (s * (AK_HALF - 0.6), ak_road(t) + 1.2, t - tm), 0.25)
            t += 24.0


def ak_tower(m, tp, tm):
    z = tp - tm
    for s in (-1, 1):
        m.taper("paint_grey", 12.0, 8.0, -10.0, AK_TOWER_H, z - 7.0, z + 7.0, z - 5.0, z + 5.0, cx=s * AK_LEG_X)
        m.box("concrete", s * AK_LEG_X - 12.0, s * AK_LEG_X + 12.0, -10.0, 2.0, z - 11.0, z + 11.0)      # the caisson at the water
    for yb, h in ((ak_road(tp) - AK_DEPTH - 6.0, 5.0), (150.0, 5.0), (215.0, 5.0), (AK_TOWER_H - 6.0, 6.0)):
        m.box("paint_grey", -AK_LEG_X, AK_LEG_X, yb, yb + h, z - 3.0, z + 3.0)
    for ya, yb in ((ak_road(tp) + 4.0, 150.0), (155.0, 215.0)):     # the X bracing between the legs (stylised)
        m.beam("paint_grey", (-AK_LEG_X, ya, z), (AK_LEG_X, yb, z), 1.8)
        m.beam("paint_grey", (AK_LEG_X, ya, z), (-AK_LEG_X, yb, z), 1.8)
    for s in (-1, 1):
        beacon(AK_ID, m, s * AK_LEG_X, AK_TOWER_H - 1.0, z)


def ak_anchorage_span(ta):
    """The anchorage block centred on the cables' end ta, cut to the outline (the Awaji one's OSM length)."""
    return max(ta - AK_ANCH_HALF_LEN, 0.0), min(ta + AK_ANCH_HALF_LEN, AK_LEN)


def ak_anchorage(m, ta, tm):
    """An anchorage block (the Awaji one 63.9 m wide on OSM), the cables tied into it."""
    a, b = ak_anchorage_span(ta)
    top = ak_road(ta) + 6.0
    m.box("concrete", -AK_ANCH_HALF, AK_ANCH_HALF, -6.0, top - 1.0, a - tm, b - tm)
    m.box("concrete_dark", -AK_ANCH_HALF, AK_ANCH_HALF, top - 1.0, top, a - tm, b - tm)


def ak_lamps(m, t0, t1, tm, pid):
    t = 50.0
    while t < AK_LEN:
        if t0 <= t < t1:
            y = ak_road(t)
            for x in (-(AK_HALF - 0.8), AK_HALF - 0.8):
                m.box("steel", x - 0.1, x + 0.1, y + 1.2, y + 9.0, t - tm - 0.1, t - tm + 0.1)
                m.box("light_warm", x - 0.3, x + 0.3, y + 9.0, y + 9.4, t - tm - 0.3, t - tm + 0.3)
                lamp_light(pid, x, y + 9.2, t - tm)
        t += 100.0


def ak_tables(t0, t1, at):
    tm = (t0 + t1) / 2
    solids = []
    for tp in (AK_P0, AK_P1):
        if t0 <= tp <= t1:
            for s in (-1, 1):
                solids.append((s * AK_LEG_X, tp - tm, 6.0, 7.0, AK_TOWER_H))
    for ta in (AK_A0, AK_A1):
        if t0 <= ta <= t1:
            a, b = ak_anchorage_span(ta)
            solids.append((0.0, (a + b) / 2 - tm, AK_ANCH_HALF, (b - a) / 2, ak_road(ta) + 6.0))
    n = max(2, int(round((t1 - t0) / 100.0)))
    ts = [t0 + (t1 - t0) * k / n for k in range(n + 1)]
    out = ["[clearance]", f"solids = {rows([(at(x, z)[0], at(x, z)[1], hx, hz, top) for x, z, hx, hz, top in solids])}"]
    out.append(f"deck = {rows([(at(0.0, t - tm)[0], at(0.0, t - tm)[1], ak_road(t) - AK_DEPTH) for t in ts])}")
    out += [f"deck_half_width_m = {num(AK_HALF)}", "deck_x = 0.0", f"deck_depth_m = {num(AK_DEPTH + 2.0)}", "",
            "[deck-road]", 'network = "road"', 'preset = "core.motorway"', "lanes = [3, 3]", f"lane_width_m = {num(AK_LANE)}",
            "line = " + rows([(at(0.0, t - tm)[0], ak_road(t), at(0.0, t - tm)[1]) for t in ts]), ""]
    return "\n".join(out)


def ak_piece(t0, t1):
    tm = (t0 + t1) / 2

    def build(m, pid):
        ak_deck(m, t0, t1, tm)
        ak_cables(m, t0, t1, tm)
        for tp in (AK_P0, AK_P1):
            if t0 <= tp <= t1:
                ak_tower(m, tp, tm)
        for ta in (AK_A0, AK_A1):
            if t0 <= ta <= t1:
                ak_anchorage(m, ta, tm)
        ak_lamps(m, t0, t1, tm, pid)
    return build


def ak_register():
    cut0, cut1 = AK_P0 - 12.0, AK_P1 + 12.0
    pieces = [
        ("akashi-kaikyo-bridge-awaji", "Akashi Kaikyō Bridge, Awaji side span", 0.0, cut0),
        (AK_ID, "Akashi Kaikyō Bridge, main span", cut0, cut1),
        ("akashi-kaikyo-bridge-kobe", "Akashi Kaikyō Bridge, Kobe side span", cut1, AK_LEN),
    ]
    heading = round(bearing(AK_S, AK_N), 2)
    for pid, name, t0, t1 in pieces:
        main = pid == AK_ID
        span = f"{AK_P1 - AK_P0:,.0f}".replace(",", " ")
        what = (f"the main span of {span} m between its two towers, 282.8 m high"
                if main else f"a side span of {AK_SIDE:.0f} m from its {'Awaji' if t0 < 1.0 else 'Kobe'} anchorage to a tower")
        build = ak_piece(t0, t1)
        # along the heading as the assets keep it, from the bridge's middle, so that the pieces meet (#1594)
        d, h = (t0 + t1) / 2 - AK_LEN / 2, math.radians(heading)
        mid = move((AK_S[0] + AK_N[0]) / 2, (AK_S[1] + AK_N[1]) / 2, d * math.sin(h), d * math.cos(h))

        def full(m, build=build, pid=pid):
            build(m, pid)
            stretch(m, LIGHTS.get(pid, []))
            finish(m, pid)

        lat, lon = game_origin(mid, origin_at(full, pid, mid[0], mid[1], heading))
        sx, sz = SHIFTS[pid]
        EXTRA[pid] = ak_tables(t0, t1, lambda x, z, sx=sx, sz=sz: (-x - sx + 0.0, z * GAME_SCALE - sz))
        PACK["assets"].append(dict(
            id=pid, name=name,
            description=(f"A stretch of the Akashi Kaikyō Bridge over the Akashi Strait between Kobe and Awaji Island, opened 1998, 3.9 km "
                         f"long (chainage {t0:.0f} to {t1:.0f} m from the Awaji end): {what}. A steel stiffening truss 35.5 m wide hangs "
                         "from two main cables and carries the Kobe-Awaji-Naruto Expressway, three lanes each way. Joins its neighbours end to end."),
            type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0, basement_levels=0, depth_m=10.0, footing=None,
            icon="landmark", centred=False, recentre=False, build=full, real_name="Akashi Kaikyō Bridge",
            location=dict(latitude=lat, longitude=lon, heading_deg=heading, osm="way/400448368"),
            broadcast=None, structure=dict(road_speed_kmh=80, datum="sea")))


ak_register()


# =============================================================================
# Himeji Castle: the keeps (1609) and the inner baileys round them
# =============================================================================

HIMEJI_ID = "himeji-castle"
HIMEJI_H = 46.4
HIMEJI_LAT, HIMEJI_LON = 34.8393314, 134.69402     # the middle of the keep's outline (way 23707900)
HIMEJI_HEADING = 185.4
HIMEJI_BASE = 15.0                                  # the stone base (estimate; ja.wikipedia: 14.85 m)
# The tiers above the base: (wall bottom, wall top, half x, half z), each with its roof skirt over it.
HIMEJI_TIERS = [(15.0, 21.0, 13.1, 10.8), (23.0, 27.5, 11.4, 9.2), (29.5, 33.5, 9.6, 7.8), (35.5, 38.8, 7.6, 6.2), (40.6, 43.0, 6.0, 4.8)]


def himeji_keep(m):
    """The main keep, symmetric about its axis (+Z is the front, to the south; X runs east to west, the outline's long side).
    The stone base's foot is the outline, 30.2 by 25.6 m; the top of the roof is 46.4 m (OSM)."""
    hx, hz = 15.1, 12.8
    rect_frustum(m, "concrete", hx, hz, hx - 2.0, hz - 2.0, 0.0, HIMEJI_BASE)
    prev = None
    for k, (y0, y1, ax, az) in enumerate(HIMEJI_TIERS):
        m.box("whitewash", -ax, ax, y0 if k == 0 else prev, y1, -az, az)
        for side in ("front", "back", "left", "right"):
            m.windows("concrete_dark", side, ax, az, [y0 + (y1 - y0) * 0.45], 0.9, 1.2, 2.6, margin=1.5)
        nx, nz = (HIMEJI_TIERS[k + 1][2], HIMEJI_TIERS[k + 1][3]) if k + 1 < len(HIMEJI_TIERS) else (ax * 0.5, az * 0.15)
        top = HIMEJI_TIERS[k + 1][0] if k + 1 < len(HIMEJI_TIERS) else HIMEJI_H - 1.6
        over = 2.2 - 0.2 * k
        if k + 1 < len(HIMEJI_TIERS):
            rect_frustum(m, "slate", ax + over, az + over, nx, nz, y1, top)
        else:                                       # the top roof: hipped below, a gable with white ends above
            rect_frustum(m, "slate", ax + over, az + over, ax * 0.72, az * 0.62, y1, y1 + 0.8)
            m.gable_roof("slate", -ax * 0.72, ax * 0.72, -az * 0.62, az * 0.62, y1 + 0.8, top - y1 - 0.8)
            for s in (-1, 1):
                x = s * (ax * 0.72 + 0.04)
                m.face("whitewash", [(x, y1 + 0.85, -az * 0.46), (x, y1 + 0.85, az * 0.46), (x, top - 0.4, 0.0)], (0.0, y1, 0.0))
        m.box("trim_white", -(ax + over), ax + over, y1 - 0.3, y1, -(az + over), az + over)
        prev = top
        # The gables (chidori-hafu) on the roofs: a triangular gable on the front and back of the lower three, the sides of the second.
        if k < 3:
            w = ax * (0.55 if k == 0 else 0.45)
            for s in (-1, 1):
                z = s * (az + over * 0.85)
                m.gable_roof("slate", -w, w, *sorted((z, s * (nz - 0.1))), y1 + 0.15, top - y1 + 0.7, along="z")
                m.face("whitewash", [(-w * 0.74, y1 + 0.2, z + s * 0.04), (w * 0.74, y1 + 0.2, z + s * 0.04), (0.0, top - 0.1, z + s * 0.04)], (0.0, y1, 0.0))
        if k == 1:
            for s in (-1, 1):
                x = s * (ax + over * 0.85)
                m.gable_roof("slate", *sorted((x, s * (nx - 0.1))), -az * 0.6, az * 0.6, y1 + 0.15, top - y1 + 1.0, along="x")
                m.face("whitewash", [(x + s * 0.04, y1 + 0.2, -az * 0.45), (x + s * 0.04, y1 + 0.2, az * 0.45), (x + s * 0.04, top + 0.1, 0.0)], (0.0, y1, 0.0))
    # The ridge of the top roof and its two ornaments (shachihoko) to the 46.4 m.
    ridge = HIMEJI_H - 1.6
    m.box("slate", -4.3, 4.3, ridge - 0.3, ridge + 0.6, -0.35, 0.35)
    for s in (-1, 1):
        m.box("aluminium", s * 3.8 - 0.4, s * 3.8 + 0.4, ridge + 0.6, HIMEJI_H, -0.3, 0.3)


# The rest of the inner castle: white plaster under grey tiles on stone. Every part is drawn about its own middle and put in its place.

def hj_gable_front(m, z, w, y, rise, s):
    """A white gable's face at x = z along the ridge, looking out along s."""
    m.face("whitewash", [(z, y, -w), (z, y, w), (z, y + rise, 0.0)], (z - s, y, 0.0))


def hj_roof(m, hx, hz, y, rise, over=1.1):
    """A hip-and-gable roof (irimoya), its ridge along X, over a building of half sizes hx, hz whose walls end at y."""
    ex, ez, k = hx + over, hz + over, rise * 0.4
    gx, gz = max(ex - ez * 0.55, ex * 0.35), ez * 0.6
    m.box("trim_white", -ex, ex, y - 0.25, y, -ez, ez)
    rect_frustum(m, "slate", ex, ez, gx, gz, y, y + k)
    m.gable_roof("slate", -gx, gx, -gz, gz, y + k, rise - k)
    for s in (-1, 1):
        hj_gable_front(m, s * (gx + 0.04), gz * 0.8, y + k + 0.05, (rise - k) * 0.78, s)
    m.box("concrete_dark", -gx - 0.15, gx + 0.15, y + rise - 0.25, y + rise + 0.25, -0.25, 0.25)


def hj_skirt(m, hx, hz, nx, nz, y, y1, over=1.0):
    m.box("trim_white", -hx - over, hx + over, y - 0.25, y, -hz - over, hz + over)
    rect_frustum(m, "slate", hx + over, hz + over, nx, nz, y, y1)


def hj_tower(m, x, z, turn, base, tiers, rise, foot=0.0, batter=0.14, gables=True):
    """A turret or a small keep: a battered stone base from `foot` up to the first tier, then the tiers (walls' bottom, top, half x, half z)
    with a skirt of roof between two, and a roof with its ridge along its own X. base: the stone's half sizes at its foot, or None."""
    sub = Mesh()
    y0, _, hx, hz = tiers[0]
    if base is not None and y0 > foot:
        d = min(1.6, (y0 - foot) * batter)
        rect_frustum(sub, base, hx + d + 0.15, hz + d + 0.15, hx + 0.15, hz + 0.15, foot, y0)
    for k, (a, b, hx, hz) in enumerate(tiers):
        sub.box("whitewash", -hx, hx, a if k == 0 else a - 0.4, b, -hz, hz)
        sill = a + (b - a) * 0.38
        for side in ("front", "back", "left", "right"):
            sub.windows("concrete_dark", side, hx, hz, [sill], 0.8, min(1.2, (b - a) * 0.4), 2.7, margin=1.3)
        if k + 1 < len(tiers):
            a2, _, nx, nz = tiers[k + 1]
            hj_skirt(sub, hx, hz, nx, nz, b, a2)
            if gables and k == 0 and len(tiers) > 2:
                for s in (-1, 1):
                    z0, z1 = sorted((s * (hz + 0.6), s * (nz - 0.2)))
                    sub.gable_roof("slate", -hx * 0.45, hx * 0.45, z0, z1, b + 0.3, (a2 - b) * 0.95, along="z")
    _, b, hx, hz = tiers[-1]
    hj_roof(sub, hx, hz, b, rise)
    put(m, sub, turn, x, z)


def hj_range(m, pts, width, y, h, rise, stone="stone_masonry", foot=None, step=2.6, ends=True):
    """A long turret (a corridor in the wall) along the points: walls of plaster h high from y, small barred windows, a tiled roof;
    foot: its own stone base starts there."""
    for i, (a, b) in enumerate(zip(pts, pts[1:])):
        length = math.dist(a, b)
        grow = []
        for p, q in ((pts[i - 1] if i else None, a), (pts[i + 2] if i + 2 < len(pts) else None, b)):
            if p is None:
                grow.append(0.0)
                continue
            u, v = ((b[0] - a[0]) / length, (b[1] - a[1]) / length), (p[0] - q[0], p[1] - q[1])
            bend = abs(math.atan2(u[0] * v[1] - u[1] * v[0], u[0] * v[0] + u[1] * v[1]))
            grow.append(width / 2 * math.tan(min(bend, math.pi - bend) / 2))
        half = (length + math.fsum(grow)) / 2
        mid = (grow[1] - grow[0]) / 2 + length / 2
        cx, cz = a[0] + (b[0] - a[0]) * mid / length, a[1] + (b[1] - a[1]) * mid / length
        sub, w = Mesh(), width / 2
        if foot is not None:
            d = min(1.5, (y - foot) * 0.14)
            rect_frustum(sub, stone, half + 0.1, w + d + 0.1, half + 0.1, w + 0.1, foot, y)
        sub.box("whitewash", -half, half, y, y + h, -w, w)
        for side in ("front", "back"):
            sub.windows("concrete_dark", side, half, w, [y + h - 1.9], 0.7, 1.0, step, margin=1.2)
        if h > 5.0:                                                             # the lower storey's loopholes, and the line between the storeys
            for side in ("front", "back"):
                sub.windows("concrete_dark", side, half, w, [y + 1.2], 0.3, 0.45, step * 2, margin=2.0, proud=0.05)
        sub.box("trim_white", -half - 0.5, half + 0.5, y + h - 0.2, y + h, -w - 0.95, w + 0.95)
        sub.gable_roof("slate", -half - 0.5, half + 0.5, -w - 0.95, w + 0.95, y + h, rise)
        sub.box("concrete_dark", -half - 0.4, half + 0.4, y + h + rise - 0.2, y + h + rise + 0.2, -0.2, 0.2)
        for s in (-1, 1):
            if ends and ((s < 0 and i == 0) or (s > 0 and i == len(pts) - 2)):
                hj_gable_front(sub, s * (half + 0.53), (w + 0.95) * 0.8, y + h + 0.05, rise * 0.78, s)
        put(m, sub, math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])), cx, cz)


def hj_wall(m, pts, y, h=2.5, foot=None):
    """A white plastered wall under a tiled cap along the points, with its loopholes; foot: how deep its stone footing goes."""
    for a, b in zip(pts, pts[1:]):
        length = math.dist(a, b)
        sub, half = Mesh(), length / 2 + 0.25
        sub.box("stone_masonry", -half, half, y - 0.3 if foot is None else foot, y + 0.35, -0.4, 0.4)
        sub.box("whitewash", -half, half, y + 0.35, y + h, -0.25, 0.25)
        sub.gable_roof("slate", -half, half, -0.65, 0.65, y + h, 0.55)
        n = max(1, int(length / 3.2))
        for k in range(n):
            x, w, y0 = -length / 2 + length * (k + 0.5) / n, 0.16, y + (1.25 if k % 2 else 1.05)
            sub.box("concrete_dark", x - w, x + w, y0, y0 + (0.6 if k % 2 else 0.34), -0.29, 0.29)
        put(m, sub, math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])), (a[0] + b[0]) / 2, (a[1] + b[1]) / 2)


def hj_ears(poly):
    """The triangles of a simple polygon (index triples), by cutting ears."""
    area = math.fsum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1]))
    left, out = list(range(len(poly))) if area > 0 else list(range(len(poly)))[::-1], []

    def side(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    while len(left) > 3:
        for k in range(len(left)):
            i, j, l = left[k - 1], left[k], left[(k + 1) % len(left)]
            a, b, c = poly[i], poly[j], poly[l]
            if side(a, b, c) > 1e-9 and not any(side(a, b, poly[q]) >= 0 and side(b, c, poly[q]) >= 0 and side(c, a, poly[q]) >= 0
                                                for q in left if q not in (i, j, l)):
                out.append((i, j, l))
                left.pop(k)
                break
        else:
            raise ValueError("not a simple polygon")
    return out + [tuple(left)]


def hj_terrace(m, poly, y0, y1, batter, top="gravel", stone="stone_masonry"):
    """A terrace behind battered stone walls: its top the polygon at y1, its foot at y0 pushed out by `batter`."""
    area = math.fsum(a[0] * b[1] - b[0] * a[1] for a, b in zip(poly, poly[1:] + poly[:1]))
    if area < 0:
        poly = poly[::-1]
    n, foot = len(poly), []
    for k in range(n):
        a, b, c = poly[k - 1], poly[k], poly[(k + 1) % n]
        u, v = [((q[1] - p[1]) / math.dist(p, q), (p[0] - q[0]) / math.dist(p, q)) for p, q in ((a, b), (b, c))]
        d = 1.0 + u[0] * v[0] + u[1] * v[1]
        foot.append((b[0] + (u[0] + v[0]) / d * batter, b[1] + (u[1] + v[1]) / d * batter))
    for k in range(n):
        a, b, c, d = poly[k], poly[(k + 1) % n], foot[(k + 1) % n], foot[k]
        inner = ((a[0] + b[0]) / 2 - (b[1] - a[1]) , y0 - 50.0, (a[1] + b[1]) / 2 + (b[0] - a[0]))
        quad = [(a[0], y1, a[1]), (b[0], y1, b[1]), (c[0], y0, c[1]), (d[0], y0, d[1])]
        for tri in ((0, 1, 2), (0, 2, 3)):
            m.face(stone, [quad[i] for i in tri], inner)
    for tri in hj_ears(poly):
        m.face(top, [(poly[i][0], y1, poly[i][1]) for i in tri], (poly[tri[0]][0], y0 - 50.0, poly[tri[0]][1]))


def hj_tree(m, x, z, y, h, mat="leaf_green"):
    m.box("bark", x - 0.2, x + 0.2, y - 0.2, y + h * 0.5, z - 0.2, z + 0.2)
    m.ellipsoid(mat, x, y + h * 0.66, z, h * 0.36, h * 0.34, h * 0.36, seg=7, rings=4)


def hj_gate(m, x, z, turn, hx, hz, pass_half, low, high, rise, y=0.0, front=True):
    """A gate under a turret: +Z of its own is the front; two stone or timber sides, a passage between them with its doors open, a storey of
    plaster over it. front: whether it has windows to the front."""
    sub, ux, uz = Mesh(), hx, hz
    for s in (-1, 1):
        x0, x1 = sorted((s * pass_half, s * hx))
        sub.box("stone_masonry", x0, x1, y - 6.0, y + 0.5, -hz + 0.3, hz - 0.3)
        sub.box("whitewash", x0, x1, y + 0.5, y + low, -hz + 0.35, hz - 0.35)
        for f in (-1, 1):
            sub.cbox("timber_dark", s * pass_half, f * (hz - 0.4), 0.7, 0.7, y - 1.0, y + low)
        sub.box("door", *sorted((s * (pass_half - 0.35), s * (pass_half - 0.15))), y, y + low - 0.5, -hz + 0.9, -hz + 0.9 + pass_half * 0.9)
    sub.box("timber_dark", -hx - 0.06, hx + 0.06, y + low - 0.5, y + low, -hz + 0.1, hz - 0.1)
    sub.box("whitewash", -ux, ux, y + low, y + high, -uz, uz)
    for side in ("front",) * front + ("back", "left", "right"):
        sub.windows("concrete_dark", side, ux, uz, [y + low + (high - low) * 0.35], 1.0, (high - low) * 0.4, 2.2, margin=1.0)
    hj_roof(sub, ux, uz, y + high, rise)
    put(m, sub, turn, x, z)


def himeji_real(m):
    """The keeps: the main one, and round the court north and west of it the eastern, north-western and western small keeps with the
    ranges between them; the range and the gate at its south-east corner."""
    himeji_keep(m)
    s = "concrete"
    hj_tower(m, -8.2, -23.6, 90.0, s, [(8.0, 11.8, 4.7, 3.9), (13.2, 16.2, 3.9, 3.2), (17.4, 20.2, 3.1, 2.5)], 3.2, gables=False)          # the eastern
    hj_tower(m, 29.6, -21.4, 0.0, s, [(9.0, 14.2, 6.2, 6.2), (16.0, 19.4, 5.1, 5.1), (21.0, 24.0, 3.9, 3.7)], 3.8)                       # Inui, the north-western
    hj_tower(m, 27.8, -2.6, 0.0, s, [(8.0, 12.6, 5.4, 4.6), (14.2, 17.2, 4.5, 3.8), (18.6, 21.2, 3.5, 2.9)], 3.4)                        # the western
    hj_range(m, [(-3.4, -25.6), (23.4, -25.6)], 6.4, 8.0, 6.0, 2.6, stone=s, foot=0.0, ends=False)                                         # the ranges
    hj_range(m, [(28.2, -15.2), (28.2, -7.2)], 8.0, 8.0, 6.0, 2.8, stone=s, foot=0.0, ends=False)
    hj_range(m, [(22.6, -1.6), (11.0, -1.6)], 5.4, 9.0, 6.0, 2.4, stone=s, foot=0.0, ends=False)
    hj_range(m, [(-8.4, -19.8), (-8.4, -9.0)], 5.0, 9.0, 5.4, 2.2, stone=s, foot=0.0, ends=False)
    hj_range(m, [(-31.8, 4.4), (-12.5, 3.4)], 7.2, 5.0, 7.0, 2.6, stone=s, foot=0.0)                                                      # the south-eastern range
    hj_gate(m, -28.6, 11.6, 90.0, 3.4, 3.2, 1.6, 3.6, 7.0, 2.4)                                                                          # the Bizen gate
    m.box("timber_dark", 16.0, 18.4, 0.0, 3.2, 1.2, 1.75)                       # the fifth water gate, under the range to the western keep


# ---- the pieces beside the keeps: (east, north) from the keep's middle, as OSM has them ----

def hj_piece(key, name, description, osm, heading, east, north, draw, depth_m, **terms):
    """Registers a piece drawn by draw(m, at), at(east, north) being the place in the piece's axes."""
    pid = f"{HIMEJI_ID}-{key}" if key else HIMEJI_ID
    lat0, lon0 = move(HIMEJI_LAT, HIMEJI_LON, east, north)

    def at(e, n):
        return real_xz(e - east, n - north, heading)

    def build(m):
        draw(m, at)
        finish(m, pid)
    lat, lon = origin_at(build, pid, lat0, lon0, heading)
    landmark(pid, name, description, "Himeji Castle", dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), depth_m=depth_m, **terms)(build)
    return pid


def hj_turn(a, b):
    """The turn of a part whose own X runs from a to b, two points in the piece's axes."""
    return math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))


def hj_block(m, at, quad, **kw):
    """The middle, the turn and the half sizes of a four-cornered outline, for hj_tower and hj_gate: its X runs along the first side."""
    q = [at(*p) for p in quad]
    x, z = math.fsum(p[0] for p in q) / 4, math.fsum(p[1] for p in q) / 4
    return x, z, hj_turn(q[0], q[1]), math.dist(q[0], q[1]) / 2, math.dist(q[1], q[2]) / 2


HJ_BIZEN = 7.0                                      # the terrace over its own pad: up to the keeps' ground


def hj_bizen(m, at):
    """The Bizen-maru: the terrace south of the keeps behind its high stone wall, white walls along its edge, and the Drum Turret
    below its corner."""
    top = [(-33.6, 19.0), (-21.0, 60.6), (-11.7, 59.7), (-10.6, 66.6), (28.0, 65.8), (28.6, 19.0)]
    hj_terrace(m, top, -6.0, HJ_BIZEN, 2.4)
    inset = [(-32.6, 20.6), (-20.2, 59.6), (-10.8, 58.8), (-9.7, 65.6), (27.1, 64.9), (27.6, 20.0)]
    hj_wall(m, inset, HJ_BIZEN)
    for x, z, h, mat in ((-16.0, 52.0, 8.0, "leaf_green"), (4.0, 59.0, 7.0, "leaf_dark"), (22.0, 57.5, 8.5, "leaf_green"), (24.0, 33.0, 7.0, "leaf_light"),
                         (-22.0, 38.0, 7.5, "leaf_light")):
        hj_tree(m, x, z, HJ_BIZEN, h, mat)
    x, z, turn, hx, hz = hj_block(m, at, [(10.0, -72.6), (19.4, -75.8), (21.2, -70.4), (11.8, -67.2)])
    hj_tower(m, x, z, turn, "stone_masonry", [(3.0, 6.4, hx, hz)], 2.8, foot=-6.0)


def hj_north(m, at):
    """The northern line: the I turret, the Ro range, the Shio range, the turret at the bend and the range down to the east."""
    x, z, turn, hx, hz = hj_block(m, at, [(-32.4, 48.0), (-28.2, 54.6), (-20.8, 50.2), (-25.0, 43.6)])
    hj_tower(m, x, z, turn, "stone_masonry", [(3.0, 7.0, hx, hz), (8.4, 11.4, hx - 1.2, hz - 1.2)], 3.0, foot=-8.0)
    line = lambda pts: [at(*p) for p in pts]
    hj_range(m, line([(-21.5, 48.2), (-9.2, 45.3)]), 6.2, 3.0, 4.0, 2.2, foot=-8.0)
    hj_range(m, line([(-9.2, 43.0), (3.2, 40.8), (15.0, 45.0), (20.0, 50.2)]), 7.4, 3.0, 4.2, 2.4, foot=-8.0)
    x, z, turn, hx, hz = hj_block(m, at, [(22.6, 49.8), (31.1, 44.9), (26.0, 36.0), (17.5, 40.9)])
    hj_tower(m, x, z, turn, "stone_masonry", [(3.0, 7.2, hx - 0.4, hz - 0.4), (8.6, 11.6, hx - 1.6, hz - 1.6)], 3.0, foot=-8.0)
    hj_range(m, line([(27.0, 40.6), (33.6, 37.4), (37.4, 32.4)]), 7.4, 3.0, 4.0, 2.4, foot=-8.0)


def hj_chi(m, at):
    """The Nu gate, two storeys over its passage, and the turrets Chi and Ri south of it in a row."""
    x, z, turn, hx, hz = hj_block(m, at, [(-52.8, -63.0), (-45.4, -59.7), (-48.8, -52.2), (-56.2, -55.5)])
    hj_gate(m, x, z, turn, hx - 0.8, hz - 0.8, 1.9, 4.0, 7.6, 2.8)
    s = "stone_masonry"
    x, z, turn, hx, hz = hj_block(m, at, [(-67.0, -61.4), (-57.4, -57.0), (-53.3, -66.0), (-62.9, -70.4)])
    hj_tower(m, x, z, turn, s, [(3.4, 7.2, hx - 0.8, hz - 0.8)], 2.8, foot=-6.0)
    line = lambda pts: [at(*p) for p in pts]
    hj_range(m, line([(-60.0, -68.7), (-54.4, -81.0)]), 6.6, 3.4, 3.6, 2.2, foot=-6.0)
    x, z, turn, hx, hz = hj_block(m, at, [(-53.0, -95.0), (-58.3, -83.0), (-49.6, -79.2), (-44.3, -91.2)])
    hj_tower(m, x, z, turn, s, [(3.4, 7.0, hx - 0.8, hz - 0.8), (8.3, 10.9, hx - 2.2, hz - 1.9)], 2.8, foot=-6.0)
    x, z, turn, hx, hz = hj_block(m, at, [(-50.4, -102.4), (-41.0, -98.4), (-44.2, -91.4), (-53.6, -95.4)])
    hj_tower(m, x, z, turn, s, [(3.4, 6.8, hx - 0.8, hz - 0.6)], 2.6, foot=-6.0)


HJ_WEST = 13.0                                      # the west bailey over its own pad


def hj_west(m, at):
    """The west bailey: its terrace behind high stone walls, the range of a hundred ken along its northern and western edge from the Kesho
    turret (Princess Sen's) to the Wa turret, the Ka turret at the southern corner and the white walls between."""
    y, line = HJ_WEST, lambda pts: [at(*p) for p in pts]
    edge = [(-167.6, 17.2), (-196.4, 16.4), (-214.7, -2.8), (-246.6, -14.2), (-247.4, -17.8), (-270.6, -18.6), (-281.6, -49.3), (-260.9, -68.0),
            (-251.4, -137.4), (-176.3, -147.6), (-168.2, -99.0), (-176.0, -96.6), (-170.6, -78.0), (-153.0, -20.0), (-151.4, 9.6), (-158.0, 14.6)]
    hj_terrace(m, line(edge), -6.0, y, 3.0, top="grass")
    path = [(-178.0, -90.0), (-186.0, -108.0), (-186.0, -124.0), (-228.0, -118.0), (-234.0, -76.0), (-252.0, -44.0), (-243.0, -36.0), (-202.0, -24.0), (-172.0, -8.0),
            (-166.0, -20.0)]
    for a, b in zip(line(path), line(path[1:])):                                # the gravel walk round the lawn
        sub, half = Mesh(), math.dist(a, b) / 2 + 1.0
        sub.box("gravel", -half, half, y - 0.1, y + 0.05, -1.7, 1.7)
        put(m, sub, hj_turn(a, b), (a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
    # The Kesho turret and the range, from the north-east round to the south-west.
    x, z, turn, hx, hz = hj_block(m, at, [(-167.0, -2.0), (-160.8, 13.0), (-152.6, 9.6), (-158.8, -5.4)])
    hj_tower(m, x, z, turn, None, [(y, y + 4.2, hx, hz), (y + 5.6, y + 8.6, hx - 1.8, hz - 1.0)], 3.2)
    kw = dict(ends=False)
    hj_range(m, line([(-164.0, 11.0), (-187.6, 11.0)]), 7.6, y, 5.6, 2.6, **kw)
    x, z, turn, hx, hz = hj_block(m, at, [(-194.6, 15.0), (-187.4, 15.0), (-187.4, 6.9), (-194.6, 6.9)])
    hj_tower(m, x, z, turn, None, [(y, y + 6.0, hx, hz), (y + 7.4, y + 10.0, hx - 0.9, hz - 1.0)], 2.8)
    hj_range(m, line([(-193.6, 10.4), (-211.6, -7.6), (-241.8, -18.4), (-242.4, -23.2), (-264.0, -23.4)]), 7.4, y, 5.6, 2.6, **kw)
    x, z, turn, hx, hz = hj_block(m, at, [(-272.6, -29.9), (-269.8, -21.0), (-262.0, -23.6), (-264.8, -32.5)])
    hj_tower(m, x, z, turn, None, [(y, y + 6.0, hx, hz), (y + 7.4, y + 10.0, hx - 1.0, hz - 0.9)], 2.8)
    hj_range(m, line([(-268.6, -31.0), (-275.4, -47.6), (-266.6, -56.0), (-255.6, -65.6), (-252.6, -75.0)]), 6.0, y, 5.6, 2.4, **kw)
    x, z, turn, hx, hz = hj_block(m, at, [(-253.6, -82.8), (-254.6, -75.0), (-247.0, -73.8), (-246.0, -81.6)])
    hj_tower(m, x, z, turn, None, [(y, y + 6.0, hx, hz), (y + 7.4, y + 10.0, hx - 0.9, hz - 0.9)], 2.8)
    hj_range(m, line([(-249.6, -82.0), (-243.2, -124.0)]), 7.4, y, 5.6, 2.6, **kw)
    x, z, turn, hx, hz = hj_block(m, at, [(-247.6, -134.0), (-236.4, -135.0), (-235.3, -124.4), (-246.5, -123.4)])
    hj_tower(m, x, z, turn, None, [(y, y + 5.2, hx, hz), (y + 6.8, y + 9.8, hx - 1.6, hz - 1.6)], 3.2)
    x, z, turn, hx, hz = hj_block(m, at, [(-184.6, -142.0), (-181.9, -130.4), (-173.9, -132.2), (-176.6, -143.8)])
    hj_tower(m, x, z, turn, None, [(y, y + 4.6, hx, hz), (y + 6.0, y + 8.8, hx - 1.5, hz - 1.1)], 3.0)
    for pts in ([(-236.0, -136.6), (-251.0, -136.4)], [(-236.2, -138.4), (-184.6, -145.4)], [(-175.0, -132.4), (-169.6, -99.8), (-177.2, -97.4), (-171.8, -78.2), (-154.2, -20.0), (-153.2, -4.0)]):
        hj_wall(m, line(pts), y)
    for k, (e, n) in enumerate(((-176.0, -30.0), (-190.0, -46.0), (-176.0, -62.0), (-196.0, -78.0), (-212.0, -58.0), (-222.0, -38.0), (-208.0, -98.0), (-238.0, -58.0),
                                (-186.0, -88.0), (-222.0, -84.0), (-206.0, -130.0), (-182.0, -16.0))):
        x, z = at(e, n)
        hj_tree(m, x, z, y, 6.0 + (k * 7) % 5 * 0.7, ("leaf_green", "leaf_light", "leaf_dark")[k % 3])


def hj_hishi(m, at):
    """The Hishi gate, the largest of the castle: a storey of plaster with its bell-shaped windows over the passage, and the white wall
    that runs on from it to the east."""
    x, z = at(-142.7, -74.2)
    hj_gate(m, x, z, 0.0, 8.8, 4.0, 2.4, 4.6, 8.8, 3.4, front=False)
    for s in (-3.4, -1.1, 1.1, 3.4):                                            # the bell windows' black frames
        m.box("iron", x + s - 0.55, x + s + 0.55, 5.9, 7.8, z + 4.0, z + 4.1)
    a, b = at(-133.4, -76.8), at(-88.0, -83.4)
    hj_wall(m, [a, b], 1.6, foot=-5.0)


def hj_ni(m, at):
    """The Ha gate, the Ni gate with its turret over the bend, the Ro turret at the northern corner, and the white walls between."""
    line = lambda pts: [at(*p) for p in pts]
    x, z, turn, hx, hz = hj_block(m, at, [(-94.6, 25.8), (-88.8, 23.6), (-87.8, 27.0), (-93.6, 29.2)])
    hj_gate(m, x, z, turn, hx, hz + 0.6, 1.5, 3.2, 5.8, 2.2)
    x, z, turn, hx, hz = hj_block(m, at, [(-80.4, 38.0), (-71.6, 31.0), (-67.2, 36.0), (-76.0, 43.0)])
    hj_gate(m, x, z, turn, hx - 0.4, hz, 1.6, 3.4, 6.8, 2.6)
    x, z, turn, hx, hz = hj_block(m, at, [(-90.6, 65.6), (-82.6, 64.6), (-81.8, 70.0), (-89.8, 71.0)])
    hj_tower(m, x, z, turn, "stone_masonry", [(3.0, 6.6, hx, hz)], 2.6, foot=-6.0)
    hj_range(m, line([(-89.4, 68.4), (-95.4, 64.4)]), 5.2, 3.0, 3.4, 2.0, foot=-6.0)
    for pts in ([(-97.0, 64.6), (-103.6, 60.4)], [(-81.4, 66.8), (-77.6, 65.8), (-79.6, 43.0)], [(-95.4, 27.4), (-102.0, 27.4), (-104.0, 40.0), (-103.6, 60.4)],
                [(-87.4, 26.4), (-73.0, 29.8)]):
        hj_wall(m, line(pts), 0.8, foot=-6.0)
    for k, (e, n) in enumerate(((-96.0, 50.0), (-90.0, 41.0), (-98.0, 37.0), (-88.0, 55.0))):
        x, z = at(e, n)
        hj_tree(m, x, z, 0.0, 7.0 + k, ("leaf_green", "leaf_dark")[k % 2])


HJ_PIECES = [
    hj_piece("west-bailey", "Himeji Castle, West Bailey",
             "The west bailey of Himeji Castle, laid out about 1618 for Princess Sen: a lawn behind high stone walls, with the Range of a Hundred Ken, "
             "a corridor of turrets some 240 m long, along its edge from the princess's Kesho turret to the Wa turret. Open with the keep.",
             "way/282198602", 193.0, -216.0, -60.0, hj_west, 10.0, jobs=8, storeys=2),
    hj_piece("ni-gate", "Himeji Castle, Ha and Ni Gates",
             "Two of the gates on the winding way up to the keep of Himeji Castle, the Ha gate and the Ni gate, with the Ro turret at the northern corner and "
             "the white walls with loopholes between them.", "way/279502237", 15.0, -86.0, 46.0, hj_ni, 10.0),
    hj_piece("hishi-gate", "Himeji Castle, Hishi Gate",
             "The Hishi gate, the largest gate of Himeji Castle and the way in: a plastered storey with bell-shaped windows over the passage, and the "
             "white wall beside it.", "way/236787752", 188.3, -142.7, -74.2, hj_hishi, 9.0, storeys=2),
    hj_piece("north-turrets", "Himeji Castle, Northern Turrets",
             "The line of turrets that closes Himeji Castle to the north behind the keeps: the I turret, the Ro range, the Shio range where salt was "
             "kept, and the range that bends round to the east, all white on stone bases.", "way/23707905", HIMEJI_HEADING, 0.0, 44.0, hj_north, 12.0, storeys=2),
    hj_piece("bizen-maru", "Himeji Castle, Bizen-maru",
             "The terrace at the foot of Himeji Castle's keeps, where the lord's palace stood until a fire of 1882: an open court behind a high stone wall, "
             "with the Drum Turret below it.", "way/363164099", HIMEJI_HEADING, 0.0, 0.0, hj_bizen, 10.0),
    hj_piece("chi-turret", "Himeji Castle, Nu Gate and Chi Turret",
             "The Nu gate, clad in iron, and the row of turrets south of it, the Chi and the Ri, that watch over the court below Himeji Castle's keeps.",
             "way/236855797", 156.0, -53.0, -77.0, hj_chi, 10.0, storeys=2),
    hj_piece("", "Himeji Castle",
             "The keeps of Himeji Castle, the best preserved of Japan's castles and a World Heritage Site: the main keep, completed in 1609, a timber "
             "keep of six floors under five tiers of grey tiled roofs with white plastered walls, \"the white heron\", on a battered stone "
             "base, 46.4 m to the top of its roof, joined by covered ranges to three smaller keeps round a court. Open to visitors.",
             "way/23707900", HIMEJI_HEADING, 0.0, 0.0, lambda m, at: himeji_real(m), 7.0, storeys=6, jobs=32),
]
# A site is one attraction in the game: the piece with the most points gives its terms, the capacities add up and the ticket is their average.
EXTRA[HIMEJI_ID] = attraction(capacity=4500, open_h=9, close_h=17, ticket=6, stay=120, points=200)       # OSM's summer hours; 1000 JPY
EXTRA[HIMEJI_ID + "-west-bailey"] = attraction(capacity=1500, open_h=9, close_h=17, ticket=6, stay=40, points=60)      # on the same ticket
PACK["sites"][HIMEJI_ID] = dict(
    name="Himeji Castle", real_name="Himeji Castle", main=HIMEJI_ID, pieces=HJ_PIECES, ground="pads",
    description="The inner castle of Himeji on its hill, as it has stood since about 1618: the great white keep with its three small keeps, the terrace "
                "before them, the turrets and gates round them and the west bailey with its long range.")


# ---- shapes of the temples and the station ------------------------------------------------------------------------

def swept_roof(m, mat, ex, ez, rx, rz, y0, y1, lift=0.0, sag=0.35, nu=6, nv=4, edge=0.4, soffit=None, wx=0.0, wz=0.0, wy=None,
               soffit_mat="timber_dark"):
    """A hipped Japanese roof centred on the axis: eaves of half sizes ex, ez at y0, up to a ridge (or a flat top) of half sizes
    rx, rz at y1. The slope is hollow (sag 0 to 1: flat at the eaves, steep at the top) and the eaves rise by `lift` to the
    corners. Closed under the eaves: a fascia `edge` deep and a soffit in to the wall (half sizes wx, wz) at the height wy."""
    def ring(v):
        hx, hz = ex + (rx - ex) * v, ez + (rz - ez) * v
        y = y0 + (y1 - y0) * ((1.0 - sag) * v + sag * v * v)
        return hx, hz, y, lift * (1.0 - v) ** 2

    def at(side, u, v, dy=0.0, size=None):
        hx, hz, y, up = ring(v)
        if size:
            hx, hz = size
        y += up * abs(u) ** 3 + dy
        return {0: (u * hx, y, hz), 1: (hx, y, u * hz), 2: (u * hx, y, -hz), 3: (-hx, y, u * hz)}[side]

    us = [-1.0 + 2.0 * k / nu for k in range(nu + 1)]
    deep, high = (0.0, y0 - 40.0, 0.0), (0.0, y0 + 400.0, 0.0)
    for side in range(4):
        for ua, ub in zip(us, us[1:]):
            for k in range(nv):
                va, vb = k / nv, (k + 1) / nv
                a, b, c, d = at(side, ua, va), at(side, ub, va), at(side, ub, vb), at(side, ua, vb)
                for tri in ((a, b, c), (a, c, d)):
                    if len(set(tri)) == 3 and min(math.dist(tri[i], tri[(i + 1) % 3]) for i in range(3)) > 1e-6:
                        m.face(mat, list(tri), deep)
            a, b, c, d = at(side, ua, 0.0), at(side, ub, 0.0), at(side, ub, 0.0, -edge), at(side, ua, 0.0, -edge)
            mid = (0.0, a[1], 0.0)
            for tri in ((a, b, c), (a, c, d)):
                m.face(mat, list(tri), mid)
            hy = (y0 - edge if wy is None else wy) - y0
            e = {0: (ub * wx, y0 + hy, wz), 1: (wx, y0 + hy, ub * wz), 2: (ub * wx, y0 + hy, -wz), 3: (-wx, y0 + hy, ub * wz)}[side]
            f = {0: (ua * wx, y0 + hy, wz), 1: (wx, y0 + hy, ua * wz), 2: (ua * wx, y0 + hy, -wz), 3: (-wx, y0 + hy, ua * wz)}[side]
            for tri in ((d, c, e), (d, e, f)):
                m.face(soffit_mat, list(tri), high)
    if rx > 0.3 and rz > 0.3:
        m.box(mat, -rx, rx, y1 - 0.3, y1 + 0.02, -rz, rz)


# =============================================================================
# Todai-ji, the Great Buddha Hall (rebuilt 1709)
# =============================================================================

TODAI_ID = "todai-ji-great-buddha-hall"
TODAI_H = 48.742                                    # Wikidata (Q3012032) and OSM
TODAI_HX, TODAI_HZ = 57.012 / 2, 50.48 / 2          # the hall's half width and half depth (Wikidata)
TODAI_PX, TODAI_PZ = 73.7 / 2, 65.6 / 2             # its stone terrace: OSM's outline (way 43558119)
TODAI_LAT, TODAI_LON = move(34.689166666667, 135.83972222222, 13.8, -19.3)       # the outline's middle
TODAI_HEADING = 179.8
TODAI_BASE = 2.2                                    # the terrace (estimate)


def todai_columns(m, hx, hz, y0, y1, nx, nz, r):
    """Round columns along the four walls."""
    for k in range(nx + 1):
        x = -hx + 2 * hx * k / nx
        for s in (-1, 1):
            m.frustum("timber_dark", x, s * hz, r, r * 0.92, y0, y1, seg=8)
    for k in range(1, nz):
        z = -hz + 2 * hz * k / nz
        for s in (-1, 1):
            m.frustum("timber_dark", s * hx, z, r, r * 0.92, y0, y1, seg=8)


def todai_brackets(m, hx, hz, y0, y1, reach, nx, nz, w=0.7):
    """The stepped bracket arms at each column, reaching out under the eaves (stylised: three steps)."""
    steps = 3
    for j in range(steps):
        ya, yb = y0 + (y1 - y0) * j / steps, y0 + (y1 - y0) * (j + 0.62) / steps
        out = reach * (j + 1) / steps
        for k in range(nx + 1):
            x = -hx + 2 * hx * k / nx
            for s in (-1, 1):
                z0, z1 = sorted((s * (hz - 0.3), s * (hz + out)))
                m.box("timber", x - w / 2, x + w / 2, ya, yb, z0, z1)
        for k in range(nz + 1):
            z = -hz + 2 * hz * k / nz
            for s in (-1, 1):
                x0, x1 = sorted((s * (hx - 0.3), s * (hx + out)))
                m.box("timber", x0, x1, ya, yb, z - w / 2, z + w / 2)


def todai_real(m):
    """+Z the front, to the south. The terrace, the hall under its lower roof, the narrower upper storey and the great roof."""
    b = TODAI_BASE
    m.box("concrete", -TODAI_PX, TODAI_PX, 0.0, b - 0.35, -TODAI_PZ, TODAI_PZ)
    m.box("concrete_light", -TODAI_PX, TODAI_PX, b - 0.35, b, -TODAI_PZ, TODAI_PZ)
    bay = 2 * TODAI_HX / 7
    for k in range(6):                                                         # the steps: broad ones before the doors, two narrow
        y = b * (6 - k) / 7
        z1 = TODAI_PZ + 0.62 * (k + 1)
        m.box("concrete_light", -bay * 1.5, bay * 1.5, 0.0, y, TODAI_PZ, z1)
        for s in (-1, 1):
            m.box("concrete_light", s * bay * 3.0 - 2.4, s * bay * 3.0 + 2.4, 0.0, y, TODAI_PZ, z1)
    # The lower storey: plastered walls between round columns, seven bays each way, doors and lattices on the front.
    hx, hz, wall = TODAI_HX - 0.6, TODAI_HZ - 0.6, 13.4
    m.box("whitewash", -hx, hx, b, wall, -hz, hz)
    todai_columns(m, hx, hz, b, wall, 7, 7, 0.75)
    for y in (b + 0.1, 7.6, 10.4, wall - 0.9):                                  # the tie beams through the columns
        m.box("timber_dark", -hx - 0.35, hx + 0.35, y, y + 0.55, -hz - 0.35, hz + 0.35)
    for k in range(7):
        x = -hx + 2 * hx * (k + 0.5) / 7
        half = hx / 7 - 1.0
        door = 2 <= k <= 4
        m.box("door" if door else "timber_dark", x - half, x + half, b + 0.6, 7.6, hz, hz + 0.25)
        if door:                                                               # the doors stand open: the dark hall behind
            m.box("iron", x - half * 0.72, x + half * 0.72, b + 0.6, 7.3, hz + 0.25, hz + 0.3)
        else:                                                                  # latticed shutters
            for j in range(5):
                xx = x - half + 2 * half * (j + 0.5) / 5
                m.box("timber", xx - 0.12, xx + 0.12, b + 0.8, 7.4, hz + 0.25, hz + 0.34)
        m.box("timber_dark", x - half, x + half, b + 0.6, 6.2, -hz - 0.2, -hz)
    for s in (-1, 1):
        for k in range(7):
            z = -hz + 2 * hz * (k + 0.5) / 7
            x0, x1 = sorted((s * hx, s * (hx + 0.2)))
            m.box("timber_dark", x0, x1, b + 0.6, 6.2, z - hz / 7 + 1.0, z + hz / 7 - 1.0)
    todai_brackets(m, hx, hz, wall - 2.6, wall + 0.5, 4.2, 7, 7)
    # The lower roof, its eaves out over the terrace, and the curved gable (karahafu) over the doors.
    ux, uz = 21.6, 18.4                                                        # the upper storey's half sizes (estimate)
    swept_roof(m, "slate", 35.4, 32.0, ux, uz, 14.4, 21.8, lift=1.3, sag=0.3, nu=10, nv=4, edge=0.7, wx=hx, wz=hz, wy=wall)
    todai_karahafu(m, 12.4, 32.9, 21.0, 14.1, 5.6)
    # The upper storey and the great hipped roof.
    m.box("whitewash", -ux, ux, 21.0, 29.0, -uz, uz)
    todai_columns(m, ux, uz, 21.6, 28.6, 5, 5, 0.6)
    for y in (22.1, 24.4, 27.0):
        m.box("timber_dark", -ux - 0.3, ux + 0.3, y, y + 0.45, -uz - 0.3, uz + 0.3)
    for k in range(5):                                                         # its shuttered windows
        x = -ux + 2 * ux * (k + 0.5) / 5
        for s in (-1, 1):
            z0, z1 = sorted((s * uz, s * (uz + 0.2)))
            m.box("timber_dark", x - 2.6, x + 2.6, 22.5, 24.4, z0, z1)
    todai_brackets(m, ux, uz, 26.2, 29.4, 4.6, 5, 5)
    ridge = 13.2
    swept_roof(m, "slate", 29.6, 26.6, ridge, 0.0, 29.8, 45.4, lift=1.6, sag=0.35, nu=10, nv=6, edge=0.8, wx=ux, wz=uz, wy=28.9)
    m.box("slate", -ridge - 0.8, ridge + 0.8, 44.9, 46.5, -0.8, 0.8)
    m.box("concrete_light", -ridge - 0.8, ridge + 0.8, 45.5, 45.7, -0.85, 0.85)
    for s in (-1, 1):                                                          # the gilded ridge ends (shibi), curling inwards
        x = s * ridge
        p = [(x + s * 1.1, 46.3), (x - s * 1.0, 46.3), (x - s * 0.9, 47.4), (x - s * 1.5, TODAI_H), (x + s * 0.5, 48.2), (x + s * 1.2, 47.3)]
        for i in range(1, len(p) - 1):                                         # thin prisms fanned from the foot
            tri = (p[0], p[i], p[i + 1])
            pts = [(px, py, -0.6) for px, py in tri] + [(px, py, 0.6) for px, py in tri]
            m.solid("yellow_paint", pts, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The four hip ridges of each roof.
    for ex, ez, rx, rz, y0, y1, lift, sag in ((29.6, 26.6, ridge, 0.0, 29.8, 45.4, 1.6, 0.35), (35.4, 32.0, ux, uz, 14.4, 21.8, 1.3, 0.3)):
        n = 6
        for sx in (-1, 1):
            for sz in (-1, 1):
                pts = []
                for k in range(n + 1):
                    v = k / n
                    pts.append((sx * (ex + (rx - ex) * v), y0 + (y1 - y0) * ((1 - sag) * v + sag * v * v) + lift * (1 - v) ** 2 + 0.15,
                                sz * (ez + (rz - ez) * v)))
                for a, c in zip(pts, pts[1:]):
                    m.beam("slate", a, c, 0.75)


def todai_karahafu(m, w, z1, z0, y, rise):
    """The curved gable: a bell-shaped roof w metres either side of the axis, from z0 (in the main roof) to z1, its ends at y."""
    n = 14
    curve = lambda x: y + rise * (0.5 * (1.0 + math.cos(math.pi * x / w))) ** 1.15
    xs = [-w + 2 * w * k / n for k in range(n + 1)]
    for xa, xb in zip(xs, xs[1:]):
        ya, yb = curve(xa), curve(xb)
        p = [(xa, ya, z0), (xb, yb, z0), (xb, yb, z1), (xa, ya, z1), (xa, ya + 0.9, z0), (xb, yb + 0.9, z0), (xb, yb + 0.9, z1), (xa, ya + 0.9, z1)]
        m.solid("slate", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        p = [(xa, ya - 0.45, z1 - 0.5), (xb, yb - 0.45, z1 - 0.5), (xb, yb - 0.45, z1 + 0.1), (xa, ya - 0.45, z1 + 0.1),
             (xa, ya, z1 - 0.5), (xb, yb, z1 - 0.5), (xb, yb, z1 + 0.1), (xa, ya, z1 + 0.1)]
        m.solid("timber_dark", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])    # the bargeboard
        if min(ya, yb) - 0.45 > y - 0.4:                                       # the panel behind it
            p = [(xa, y - 0.3, z1 - 2.2), (xb, y - 0.3, z1 - 2.2), (xb, y - 0.3, z1 - 1.8), (xa, y - 0.3, z1 - 1.8),
                 (xa, ya, z1 - 2.2), (xb, yb, z1 - 2.2), (xb, yb, z1 - 1.8), (xa, ya, z1 - 1.8)]
            m.solid("whitewash", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("timber_dark", -w * 0.62, w * 0.62, y + 0.5, y + 1.1, z1 - 1.8, z1 - 1.3)       # the tie beam and its posts
    for x in (-3.4, 0.0, 3.4):
        m.box("timber_dark", x - 0.3, x + 0.3, y - 0.3, curve(x) - 0.2, z1 - 1.8, z1 - 1.4)
    m.box("timber_dark", -0.9, 0.9, y + rise - 1.6, y + rise - 0.3, z1 + 0.1, z1 + 0.25)  # the pendant under the crown, gilded
    m.box("yellow_paint", -0.45, 0.45, y + rise - 1.3, y + rise - 0.6, z1 + 0.25, z1 + 0.32)
    m.box("slate", -0.6, 0.6, y + rise + 0.7, y + rise + 1.35, z0, z1)                     # its ridge


def todai_build(m):
    todai_real(m)
    finish(m, TODAI_ID)


TODAI_LAT2, TODAI_LON2 = origin_at(todai_build, TODAI_ID, TODAI_LAT, TODAI_LON, TODAI_HEADING)


@landmark(
    TODAI_ID, "Todai-ji, the Great Buddha Hall",
    "The Great Buddha Hall (Daibutsuden) of Todai-ji in Nara, founded in 752 and rebuilt in 1709, one of the largest timber "
    "buildings in the world: 57 m wide, 50 m deep and 48.7 m high, under two sweeping tiled roofs with gilded ridge ends and a "
    "curved gable over its doors. It houses the bronze Great Buddha. Open to visitors.",
    "Todai-ji Great Buddha Hall",
    dict(latitude=TODAI_LAT2, longitude=TODAI_LON2, heading_deg=TODAI_HEADING, osm="way/43558119"),
    storeys=2, jobs=40, basement_levels=0, depth_m=3.0)
def todai_ji(m):
    todai_build(m)


EXTRA[TODAI_ID] = attraction(capacity=8000, open_h=7.5, close_h=17.5, ticket=5, stay=60)     # OSM's summer hours and 800 JPY


# =============================================================================
# To-ji, the five-storey pagoda (1644)
# =============================================================================

TOJI_ID = "to-ji-pagoda"
TOJI_H = 55.0                                       # Wikidata (Q107020572) and OSM
TOJI_LAT, TOJI_LON = move(34.980555555556, 135.74777777778, 86.1, -76.1)          # the middle of way 187657226
TOJI_HEADING = 180.0
TOJI_PX, TOJI_PZ = 20.4 / 2, 20.7 / 2               # OSM's outline: the stone terrace
# The storeys (estimates): (floor, eaves, the body's half width, the eaves' half width).
TOJI_STOREYS = [(1.5, 8.4, 4.75, 9.1), (10.6, 15.0, 4.35, 8.6), (17.2, 21.4, 3.95, 8.1), (23.6, 27.6, 3.55, 7.6), (29.8, 33.6, 3.2, 7.1)]
TOJI_ROOF = 39.4                                    # the top roof's peak: the finial (sorin) takes the last 15.6 m (estimate)


def toji_real(m):
    """+Z the front, to the south: the four faces are alike but for the steps."""
    m.box("concrete", -TOJI_PX, TOJI_PX, 0.0, 0.45, -TOJI_PZ, TOJI_PZ)
    m.box("concrete", -7.4, 7.4, 0.45, 1.3, -7.4, 7.4)
    m.box("concrete_light", -7.4, 7.4, 1.3, 1.5, -7.4, 7.4)
    for k in range(4):
        y = 0.45 + 1.05 * (4 - k) / 5
        r = 7.4 + 0.42 * (k + 1)
        for s in (-1, 1):
            a, b = sorted((s * 7.4, s * r))
            m.box("concrete_light", -1.6, 1.6, 0.45, y, a, b)
            m.box("concrete_light", a, b, 0.45, y, -1.6, 1.6)
    for i, (y0, ye, w, e) in enumerate(TOJI_STOREYS):
        wall = ye - 1.9 if i == 0 else ye - 1.6
        m.box("whitewash", -w, w, y0, wall + 0.6, -w, w)
        for y in (y0, wall - 0.4) + ((y0 + (wall - y0) * 0.5,) if i == 0 else ()):
            m.box("timber_dark", -w - 0.16, w + 0.16, y, y + 0.4, -w - 0.16, w + 0.16)
        for k in range(4):                                                      # three bays a side
            c = -w + 2 * w * k / 3
            for s in (-1, 1):
                m.box("timber_dark", c - 0.24, c + 0.24, y0, wall, s * w - 0.24, s * w + 0.24)
                if 0 < k < 3:
                    m.box("timber_dark", s * w - 0.24, s * w + 0.24, y0, wall, c - 0.24, c + 0.24)
        top = y0 + (3.9 if i == 0 else (wall - y0) - 0.5)
        for side in ("front", "back", "left", "right"):
            m.facade_box("door", side, w, w, -w / 3 + 0.3, w / 3 - 0.3, y0 + 0.4, top, 0.1)         # the doors, and barred windows beside
            for s in (-1, 1):
                a, b = sorted((s * (w / 3 + 0.3), s * (w - 0.3)))
                m.facade_box("green_paint", side, w, w, a, b, y0 + (1.6 if i == 0 else 0.7), top - 0.1, 0.08)
        # The brackets: three stepped courses growing outwards under the eaves.
        for j in range(3):
            g0 = w + 0.25 + 0.75 * j
            ya = wall + (ye - 0.35 - wall) * j / 3
            yb = wall + (ye - 0.35 - wall) * (j + 1) / 3
            m.box("timber_dark", -g0, g0, ya, ya + (yb - ya) * 0.55, -g0, g0)
            n = 5
            for k in range(n):
                c = -g0 + 2 * g0 * (k + 0.5) / n
                for s in (-1, 1):
                    z0, z1 = sorted((s * (g0 - 0.2), s * (g0 + 0.55)))
                    m.box("timber", c - 0.17, c + 0.17, ya + (yb - ya) * 0.45, yb, z0, z1)
                    m.box("timber", z0, z1, ya + (yb - ya) * 0.45, yb, c - 0.17, c + 0.17)
        last = i + 1 == len(TOJI_STOREYS)
        nw = 0.75 if last else TOJI_STOREYS[i + 1][2] + 0.55
        peak = TOJI_ROOF if last else TOJI_STOREYS[i + 1][0] - 0.3
        swept_roof(m, "slate", e, e, nw, nw, ye, peak, lift=0.75, sag=0.35 if last else 0.25, nu=8, nv=5 if last else 3, edge=0.32,
                   wx=w + 1.7, wz=w + 1.7, wy=ye - 0.3)
        for k in range(10):                                                     # the rafters' ends under the eaves
            c = -e * 0.86 + 2 * e * 0.86 * k / 9
            for s in (-1, 1):
                z0, z1 = sorted((s * (w + 1.8), s * (e - 0.25)))
                m.box("timber", c - 0.11, c + 0.11, ye - 0.5, ye - 0.27, z0, z1)
                m.box("timber", z0, z1, ye - 0.5, ye - 0.27, c - 0.11, c + 0.11)
        for sx in (-1, 1):
            for sz in (-1, 1):                                                  # the hips, and the wind bells at the corners
                n, sag = 4, (0.35 if last else 0.25)
                pts = [(e + (nw - e) * k / n, ye + (peak - ye) * ((1 - sag) * k / n + sag * (k / n) ** 2) + 0.75 * (1 - k / n) ** 2 + 0.06)
                       for k in range(n + 1)]
                for (ra, ya), (rb, yb) in zip(pts, pts[1:]):
                    m.beam("slate", (sx * ra, ya, sz * ra), (sx * rb, yb, sz * rb), 0.34)
                m.cbox("copper_green", sx * (e - 0.15), sz * (e - 0.15), 0.28, 0.28, ye - 0.35, ye + 0.45)
        if not last:                                                            # the next storey's balcony and its railing
            r, y = nw + 0.15, TOJI_STOREYS[i + 1][0]
            m.box("timber_dark", -r, r, y - 0.45, y, -r, r)
            for s in (-1, 1):
                for h in (0.35, 0.75):
                    m.box("timber_dark", -r, r, y + h, y + h + 0.1, s * (r - 0.1) - 0.05, s * (r - 0.1) + 0.05)
                    m.box("timber_dark", s * (r - 0.1) - 0.05, s * (r - 0.1) + 0.05, y + h, y + h + 0.1, -r, r)
                for k in range(6):
                    c = -(r - 0.1) + 2 * (r - 0.1) * k / 5
                    m.cbox("timber_dark", c, s * (r - 0.1), 0.12, 0.12, y, y + 0.9)
                    m.cbox("timber_dark", s * (r - 0.1), c, 0.12, 0.12, y, y + 0.9)
    # The finial: the dew basin, the inverted bowl, nine rings on the mast, the water flame and the jewel.
    y = TOJI_ROOF
    m.cbox("copper_green", 0.0, 0.0, 1.9, 1.9, y - 0.4, y + 0.7)
    m.ellipsoid("copper_green", 0.0, y + 0.8, 0.0, 0.85, 0.6, 0.85, seg=8, rings=4)
    m.frustum("copper_green", 0.0, 0.0, 0.18, 0.12, y + 0.7, TOJI_H - 0.8, seg=6)
    for k in range(9):
        yy = y + 2.0 + 0.98 * k
        r = 0.95 - 0.035 * k
        m.frustum("copper_green", 0.0, 0.0, r, r, yy, yy + 0.26, seg=10)
    yy = y + 11.1
    for w0, d in ((0.62, 0.05), (0.05, 0.62)):
        m.solid("copper_green", [(-w0, yy, -d), (w0, yy, -d), (w0, yy, d), (-w0, yy, d), (0.0, yy + 2.0, -0.04), (0.0, yy + 2.0, 0.04)],
                [(0, 1, 2, 3), (0, 1, 4), (1, 2, 5, 4), (2, 3, 5), (3, 0, 4, 5)])
    m.ellipsoid("copper_green", 0.0, TOJI_H - 1.6, 0.0, 0.3, 0.3, 0.3, seg=6, rings=4)
    m.ellipsoid("copper_green", 0.0, TOJI_H - 0.45, 0.0, 0.36, 0.45, 0.36, seg=6, rings=4)


def toji_build(m):
    toji_real(m)
    finish(m, TOJI_ID)


TOJI_LAT2, TOJI_LON2 = origin_at(toji_build, TOJI_ID, TOJI_LAT, TOJI_LON, TOJI_HEADING)


@landmark(
    TOJI_ID, "To-ji Pagoda",
    "The five-storey pagoda of To-ji in Kyoto, rebuilt in 1644 and at 55 m the tallest timber tower in Japan: five tiled roofs, "
    "each a little smaller than the one below, on dark brackets, under a bronze finial of nine rings. The precinct is open to visitors.",
    "To-ji Pagoda",
    dict(latitude=TOJI_LAT2, longitude=TOJI_LON2, heading_deg=TOJI_HEADING, osm="way/187657226"),
    storeys=5, jobs=10, basement_levels=0, depth_m=3.0)
def toji_pagoda(m):
    toji_build(m)


EXTRA[TOJI_ID] = attraction(capacity=3000, open_h=8, close_h=17, ticket=None, stay=45, outdoor=True)   # the halls' hours on OSM


# =============================================================================
# Tokyo Station, the Marunouchi building (Tatsuno Kingo, 1914)
# =============================================================================

TS_ID = "tokyo-station-marunouchi"
TS_LAT, TS_LON, TS_HEADING = 35.68136, 139.76599, 287.1     # the point the model is drawn about, and the way its front faces
# OSM's building parts in the model's real axes (+X to the north along the front, +Z to the square, metres).
TS_BACK, TS_FRONT = -16.4, 4.8                      # the long wings' two walls
TS_WEST_X, TS_EAST_X = -133.4, 138.7                # the straight front's south end, where it turns, and its north end
TS_DOMES = (-95.5, 102.8)                           # the octagons' middles along the front ...
TS_DOME_Z = -5.8                                    # ... and across it
TS_OCT, TS_DRUM = 20.1, 11.2                        # their corner radii: relations 4856158 and 4856159
TS_EAVES, TS_RIDGE = 17.0, 22.0                     # the wings: 22 m, their roofs 5 m of it (OSM)
TS_DRUM_TOP, TS_TOP = 27.0, 36.0                    # the domes: 36 m, their roofs 9 m of it (OSM)
TS_BANDS = (1.3, 5.6, 6.5, 10.9, 11.8, 16.1)        # the white courses' heights (stylised)
TS_ROWS = ((2.2, 2.5), (7.3, 2.7), (12.5, 2.4))     # the three storeys' windows: sill, height
TS_LOW = 11.6                                       # the eaves of 1947: the upper storey taken off, plain roofs over two (estimate)


def ts_pane(m, mat, x0, x1, y0, y1, z):
    """A flat panel facing +Z."""
    m.face(mat, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], ((x0 + x1) / 2, (y0 + y1) / 2, z - 1.0))


def ts_wall(m, x0, x1, z, spacing=3.9, y1=TS_EAVES, rows_=TS_ROWS, bands=TS_BANDS, plinth=True):
    """The dress of a wall facing +Z from x0 to x1: the granite foot, the white courses, the windows in their white frames."""
    if plinth:
        m.box("concrete", x0, x1, 0.0, 1.3, z - 0.1, z + 0.2)
    for y in bands:
        if y < y1:
            m.box("trim_white", x0, x1, y, y + 0.32, z - 0.05, z + 0.14)
    m.box("trim_white", x0, x1, y1 - 0.55, y1 + 0.1, z - 0.05, z + 0.5)
    n = max(1, int((x1 - x0) / spacing))
    step = (x1 - x0) / n
    for k in range(n):
        c = x0 + step * (k + 0.5)
        for j, (sill, h) in enumerate(rows_):
            w = 0.85 if j else 0.95
            ts_pane(m, "trim_white", c - w - 0.28, c + w + 0.28, sill - 0.25, sill + h + 0.45, z + 0.16)
            ts_pane(m, "window", c - w, c + w, sill, sill + h, z + 0.2)
            ts_pane(m, "trim_white", c - 0.06, c + 0.06, sill, sill + h, z + 0.22)
        if k and y1 > 16.4:                                                     # the pilaster between the bays
            m.box("trim_white", c - step / 2 - 0.22, c - step / 2 + 0.22, 11.9, 16.4, z, z + 0.12)


def ts_dormer(m, x, z0, z1, y, w=1.3, h=1.7):
    """A dormer window on a roof, its front at z1 (facing +Z)."""
    m.box("trim_white", x - w / 2, x + w / 2, y, y + h, z0, z1)
    ts_pane(m, "window", x - w / 2 + 0.25, x + w / 2 - 0.25, y + 0.35, y + h - 0.15, z1 + 0.03)
    m.gable_roof("slate", x - w / 2 - 0.2, x + w / 2 + 0.2, z0, z1 + 0.2, y + h, 0.7, along="z")


def ts_dress(low):
    """The arguments of ts_wall() for the walls of 1914 and today, and for those of 1947."""
    return dict(y1=TS_LOW, rows_=TS_ROWS[:2], bands=TS_BANDS[:3]) if low else {}


def ts_block(m, x0, x1, z0, z1, front=True, back=True, left=False, right=False, dormers=True, hip=(0.0, 0.0), spacing=3.9, low=False):
    """A stretch of the building: brick walls, the dressed sides, the slate roof with its dormers and chimneys. low: as repaired
    in 1947, two storeys under a plain hipped roof."""
    dress = ts_dress(low)
    m.box("brick_red", x0, x1, 0.0, TS_LOW if low else TS_EAVES, z0, z1)
    zc, half = (z0 + z1) / 2, (z1 - z0) / 2
    if front:
        w = Mesh()
        ts_wall(w, x0, x1, z1, spacing, **dress)
        put(m, w, 0.0, 0.0, 0.0)
    if back:
        w = Mesh()
        ts_wall(w, -x1, -x0, -z0, spacing, **dress)
        put(m, w, 180.0, 0.0, 0.0)
    for on, x, turn in ((right, x1, -90.0), (left, x0, 90.0)):
        if on:
            w = Mesh()
            ts_wall(w, -half, half, 0.0, spacing, **dress)
            put(m, w, turn, x, zc)
    if low:
        m.gable_roof("slate", x0 - 0.3 * bool(hip[0]), x1 + 0.3 * bool(hip[1]), z0 - 0.4, z1 + 0.4, TS_LOW, 5.2, along="x", hip=max(hip))
        for x in ([x0 + (x1 - x0) * k / 4 for k in (1, 3)] if x1 - x0 > 60.0 else []):
            m.cbox("brick_red", x, zc + 4.0, 1.0, 1.6, TS_LOW + 2.0, TS_LOW + 6.0)
        return
    # A mansard: steep slate sides, then a low top to the ridge.
    y0, y1, y2 = TS_EAVES, TS_EAVES + 3.4, TS_RIDGE
    a, b = hip
    p = [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1),
         (x0 + a * 0.3, y1, z0 + 2.4), (x1 - b * 0.3, y1, z0 + 2.4), (x1 - b * 0.3, y1, z1 - 2.4), (x0 + a * 0.3, y1, z1 - 2.4)]
    m.solid("slate", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    p = p[4:] + [(x0 + a, y2, zc), (x1 - b, y2, zc)]
    m.solid("slate", p, [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])
    if dormers:
        n = max(1, int((x1 - x0 - a - b) / 7.8))
        for k in range(n):
            x = x0 + a + (x1 - x0 - a - b) * (k + 0.5) / n
            ts_dormer(m, x, z1 - 3.4, z1 - 0.9, y0 + 0.5)
            w = Mesh()
            ts_dormer(w, -x, -z0 - 3.4, -z0 - 0.9, y0 + 0.5)
            put(m, w, 180.0, 0.0, 0.0)
        for k in range(1, n, 3):
            x = x0 + a + (x1 - x0 - a - b) * k / n
            m.cbox("brick_red", x, zc + 4.0, 1.0, 1.6, y1 - 0.2, y2 + 1.4)
            m.cbox("trim_white", x, zc + 4.0, 1.3, 1.9, y2 + 1.4, y2 + 1.7)


def ts_turret(m, x, z, r, top, cap, seg=12):
    """A round corner turret: brick with the white courses, windows, a slate cone and its finial."""
    m.frustum("concrete", x, z, r + 0.2, r + 0.2, 0.0, 1.3, seg=seg)
    m.frustum("brick_red", x, z, r, r, 1.3, top, seg=seg)
    for y in [b for b in TS_BANDS[1:] if b < top - 1.0]:
        m.frustum("trim_white", x, z, r + 0.13, r + 0.13, y, y + 0.32, seg=seg)
    m.frustum("trim_white", x, z, r + 0.4, r + 0.4, top - 0.5, top + 0.1, seg=seg)
    m.frustum("slate", x, z, r + 0.2, r * 0.55, top + 0.1, top + 0.1 + cap * 0.6, seg=seg)
    m.frustum("slate", x, z, r * 0.55, 0.0, top + 0.1 + cap * 0.6, top + cap, seg=seg)
    sub = Mesh()
    for sill, h in [r for r in TS_ROWS if r[0] + r[1] < top]:
        ts_pane(sub, "trim_white", -0.85, 0.85, sill - 0.2, sill + h + 0.3, r + 0.16)
        ts_pane(sub, "window", -0.6, 0.6, sill, sill + h, r + 0.2)
    for turn in (0.0, 90.0, 180.0, 270.0):
        put(m, sub, turn, x, z)


def ts_gable(m, x, z, w, y, h):
    """A brick gable standing on the cornice at z, facing +Z, with white copings and a round window."""
    m.solid("brick_red", [(x - w, y, z - 1.4), (x + w, y, z - 1.4), (x + w, y, z), (x - w, y, z), (x - w * 0.42, y + h, z - 1.4), (x + w * 0.42, y + h, z - 1.4),
                          (x + w * 0.42, y + h, z), (x - w * 0.42, y + h, z)],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for s in (-1, 1):
        m.beam("trim_white", (x + s * w, y + 0.1, z - 0.7), (x + s * w * 0.42, y + h, z - 0.7), 0.7)
    m.gable_roof("trim_white", x - w * 0.5, x + w * 0.5, z - 1.5, z + 0.2, y + h, 1.2, along="z")
    ts_pane(m, "trim_white", x - 1.35, x + 1.35, y + 0.5, y + 3.2, z + 0.04)
    ts_pane(m, "window", x - 0.95, x + 0.95, y + 0.85, y + 2.85, z + 0.08)


def ts_dome(m, x, low=False):
    """A domed hall: the octagon under a steep slate roof, the drum with its round windows, the dome and its lantern. low: as
    repaired in 1947, a plain eight-sided roof cut off flat in the dome's place."""
    z = TS_DOME_Z
    apo = TS_OCT * math.cos(math.pi / 8)
    side = 2 * TS_OCT * math.sin(math.pi / 8)
    eaves = TS_LOW + 0.8 if low else TS_EAVES + 1.0
    m.frustum("brick_red", x, z, TS_OCT, TS_OCT, 0.0, eaves, seg=8)
    for k in range(8):                                                          # the eight faces' dress
        sub = Mesh()
        ts_wall(sub, -side / 2, side / 2, apo, 3.8, **(ts_dress(low) | dict(y1=eaves)))
        put(m, sub, 45.0 * k, x, z)
    if low:
        ts_dome_1947(m, x, z, eaves, apo)
        ts_dome_doors(m, x, z + apo)
        return
    # The steep roof of the octagon, its attic dormers (a big one on each face), then the drum.
    m.frustum("slate", x, z, TS_OCT - 0.1, 15.6, TS_EAVES + 1.0, 22.6, seg=8)
    m.frustum("slate", x, z, 15.6, TS_DRUM + 0.4, 22.6, 24.0, seg=8)
    m.frustum("brick_red", x, z, TS_DRUM, TS_DRUM, 23.0, TS_DRUM_TOP, seg=8)
    m.frustum("trim_white", x, z, TS_DRUM + 0.25, TS_DRUM + 0.25, 23.9, 24.3, seg=8)
    m.frustum("trim_white", x, z, TS_DRUM + 0.55, TS_DRUM + 0.55, TS_DRUM_TOP - 0.5, TS_DRUM_TOP, seg=8)
    dap = TS_DRUM * math.cos(math.pi / 8)
    rap = 15.6 * math.cos(math.pi / 8)
    for k in range(8):
        sub = Mesh()
        for c in (-2.6, 0.0, 2.6):                                              # the drum's windows
            ts_pane(sub, "trim_white", c - 1.0, c + 1.0, 24.5, 26.3, dap + 0.05)
            ts_pane(sub, "window", c - 0.7, c + 0.7, 24.7, 26.1, dap + 0.1)
        if k in (0, 4):                                                         # a gable over the front and the back (the wings' roofs meet the sides)
            ts_gable(sub, 0.0, apo - 0.2, 4.6, TS_EAVES + 1.0, 4.4)
        elif k % 2:                                                             # white dormers on the four corner faces
            for c in (-3.4, 0.0, 3.4):
                ts_dormer(sub, c, rap - 1.0, apo - 0.8, TS_EAVES + 1.6, 1.5, 1.8)
        # An eye window low on the dome, over each face.
        ts_dormer(sub, 0.0, dap - 4.0, dap - 0.9, TS_DRUM_TOP + 0.3, 1.5, 1.5)
        put(m, sub, 45.0 * k, x, z)
    prof = [(TS_DRUM + 0.1, TS_DRUM_TOP), (10.4, 28.9), (8.8, 30.7), (6.3, 32.2), (3.2, 33.1), (1.5, 33.4)]
    for (r0, y0), (r1, y1) in zip(prof, prof[1:]):
        m.frustum("slate", x, z, r0, r1, y0, y1, seg=8)
    for i in range(8):                                                          # the copper ribs
        a = 2 * math.pi * (i + 0.5) / 8
        for (r0, y0), (r1, y1) in zip(prof[:-1], prof[1:-1]):
            m.beam("copper_green", (x + r0 * math.cos(a), y0, z + r0 * math.sin(a)), (x + r1 * math.cos(a), y1, z + r1 * math.sin(a)), 0.3)
    m.frustum("trim_white", x, z, 1.4, 1.4, 33.2, 34.4, seg=8)                  # the lantern, to the 36 m
    m.frustum("copper_green", x, z, 1.7, 0.25, 34.4, 35.2, seg=8)
    m.frustum("copper_green", x, z, 0.15, 0.05, 35.2, TS_TOP, seg=6)
    # The turrets beside the main fronts, and the doors under the front gable.
    for s in (-1, 1):
        for zz in (z + apo - 0.6, z - apo + 0.6):
            ts_turret(m, x + s * (side / 2 + 0.4), zz, 2.0, 20.5, 6.0, seg=8)
    ts_dome_doors(m, x, z + apo)


def ts_dome_1947(m, x, z, eaves, apo):
    """The roof put over a hall after the war: eight plain slate slopes to a small flat top, one low dormer on every other face."""
    m.frustum("slate", x, z, TS_OCT + 0.5, 7.0, eaves + 0.1, 24.5, seg=8)
    m.frustum("zinc", x, z, 7.3, 7.3, 24.5, 25.0, seg=8)
    m.frustum("zinc", x, z, 1.2, 0.9, 25.0, 26.6, seg=8)
    for k in (0, 2, 4, 6):
        sub = Mesh()
        ts_dormer(sub, 0.0, apo - 6.5, apo - 2.4, eaves + 2.0, 3.4, 2.2)
        put(m, sub, 45.0 * k, x, z)


def ts_dome_doors(m, x, zf):
    """The doors under the front gable of a hall, and their canopy."""
    for c in (-4.0, 0.0, 4.0):
        ts_pane(m, "trim_white", x + c - 1.75, x + c + 1.75, 0.0, 5.2, zf + 0.26)
        ts_pane(m, "window", x + c - 1.35, x + c + 1.35, 0.0, 4.7, zf + 0.3)
    m.box("copper_green", x - 6.4, x + 6.4, 5.2, 5.6, zf - 0.1, zf + 3.4)       # the entrance's canopy
    for c in (-5.8, 5.8):
        m.box("iron", x + c - 0.12, x + c + 0.12, 0.0, 5.2, zf + 3.0, zf + 3.24)


def ts_centre(m, low=False):
    """The middle pavilion with the carriage entrance (kurumayose, 7 m high on OSM), a gabled front between two turrets."""
    eaves, dress = (TS_LOW, ts_dress(True)) if low else (TS_EAVES, {})
    c, half, z1 = 3.6, 9.0, TS_FRONT + 0.9
    m.box("brick_red", c - half, c + half, 0.0, eaves + 2.0, TS_BACK - 0.3, z1)
    sub = Mesh()
    ts_wall(sub, c - half, c + half, z1, 3.6, **(dress | dict(y1=eaves + 2.0)))
    put(m, sub, 0.0, 0.0, 0.0)
    sub = Mesh()
    ts_wall(sub, -c - half, -c + half, -TS_BACK + 0.3, 3.6, **(dress | dict(y1=eaves + 2.0)))
    put(m, sub, 180.0, 0.0, 0.0)
    m.mansard("slate", c - half, c + half, TS_BACK - 0.3, z1, eaves + 2.0, 5.2, 3.4)
    m.box("copper_green", c - half + 3.2, c + half - 3.2, eaves + 7.0, eaves + 7.4, TS_BACK + 2.9, z1 - 3.2)   # the crest round the flat top
    m.box("slate", c - half + 3.6, c + half - 3.6, eaves + 7.4, eaves + 7.45, TS_BACK + 3.3, z1 - 3.6)
    ts_gable(m, c, z1 + 0.1, 5.2, eaves + 2.1, 3.6)
    for s in (-1, 1):
        ts_turret(m, c + s * (half - 0.2), z1 - 0.3, 1.9, eaves + (2.4 if low else 4.0), 2.4 if low else 5.6, seg=8)
    z0, zf = z1, 13.1                                                           # the carriage entrance
    m.box("brick_red", c - 3.4, c + 3.4, 4.6, 6.2, z0, zf)
    for x in (c - 3.0, c + 3.0):
        for z in (z0 + 0.6, (z0 + zf) / 2, zf - 0.5):
            m.cbox("concrete_light", x, z, 0.9, 0.9, 0.0, 4.6)
    m.box("trim_white", c - 3.7, c + 3.7, 6.0, 6.4, z0, zf + 0.3)
    m.box("concrete", c - 3.4, c + 3.4, 0.0, 0.2, z0, zf)
    m.gable_roof("slate", c - 3.5, c + 3.5, z0, zf + 0.1, 6.4, 0.6, along="z", hip=1.0)


def ts_real(m, low=False):
    """+Z the front, to the square (bearing 287); +X to the north along it. low: as repaired in 1947."""
    eaves = TS_LOW if low else TS_EAVES
    b, f = TS_BACK, TS_FRONT
    ddx = TS_OCT * math.cos(math.pi / 8) - 0.5
    south, north = TS_DOMES
    ts_block(m, south + ddx, 3.6 - 8.8, b, f, low=low)                                   # the long wings between the domes and the middle
    ts_block(m, 3.6 + 8.8, north - ddx, b, f, low=low)
    ts_block(m, north + ddx, TS_EAST_X, b, f, right=True, hip=(0.0, 7.0), low=low)       # the short north wing
    ts_block(m, TS_WEST_X, south - ddx, b, f, hip=(5.0, 0.0), low=low)                   # the short south wing, then its bend
    # The projecting bay on the south wing (OSM: x -46.5 to -36.2, out to 7.4), with a gable over it.
    m.box("brick_red", -46.5, -36.2, 0.0, eaves, f - 1.0, 7.4)
    sub = Mesh()
    ts_wall(sub, -46.5, -36.2, 7.4, 3.4, **ts_dress(low))
    put(m, sub, 0.0, 0.0, 0.0)
    ts_gable(m, -41.4, 7.4, 4.2, eaves + 0.1, 3.6)
    m.gable_roof("slate", -46.5, -36.2, f - 6.0, 6.0, eaves, 4.2, along="z")
    # The south end, turned back 45 degrees from the front: its middle line and depth from OSM's outline (relations 4856162, 4856163).
    sub = Mesh()
    ts_block(sub, -39.6, 7.3, -21.1, 0.0, left=True, hip=(7.0, 5.0), spacing=3.9, low=low)
    put(m, sub, 45.0, -138.6, -0.4)
    ts_centre(m, low)
    for x in TS_DOMES:
        ts_dome(m, x, low)
    # The round turrets at the corners (OSM's outline): in 1947 their roofs were low cones.
    corner = (12.6, 2.6) if low else (18.6, 6.4)
    ts_turret(m, 139.0, 4.2, 3.6, *corner)
    ts_turret(m, 138.8, -16.4, 3.4, *corner)
    ts_turret(m, -131.6, 4.6, 3.4, *corner)
    ts_turret(m, -167.4, -37.6, 6.2, *((12.4, 3.6) if low else (18.0, 7.0)), seg=16)


def ts_build(m):
    ts_real(m)
    finish(m, TS_ID)


TS_LAT2, TS_LON2 = origin_at(ts_build, TS_ID, TS_LAT, TS_LON, TS_HEADING)


@landmark(
    TS_ID, "Tokyo Station, Marunouchi Building",
    "The Marunouchi side of Tokyo Station, designed by Tatsuno Kingo and opened in 1914: more than 300 m of red brick banded in white "
    "stone under slate roofs, with a domed octagonal hall at each end, 36 m high, and the carriage entrance in the middle. "
    "Entrance halls, a hotel and a gallery; the platforms behind it are not part of it.",
    "Tokyo Station Marunouchi Building",
    dict(latitude=TS_LAT2, longitude=TS_LON2, heading_deg=TS_HEADING, osm="relation/4856156"),
    storeys=3, jobs=300, basement_levels=2, depth_m=10.0)
def tokyo_station(m):
    ts_build(m)


EXTRA[TS_ID] = attraction(capacity=10000, open_h=None, close_h=None, ticket=None, stay=30)      # OSM states neither hours nor a charge


TS_WAR = "tokyo-station-marunouchi-1947"


def ts_war_build(m):
    ts_real(m, low=True)
    finish(m, TS_WAR)


TS_LAT3, TS_LON3 = origin_at(ts_war_build, TS_WAR, TS_LAT, TS_LON, TS_HEADING)


@landmark(
    TS_WAR, "Tokyo Station, Marunouchi Building (1947)",
    "The Marunouchi side of Tokyo Station as it was patched up after the air raid of 25 May 1945 burnt out its domes and roofs: "
    "the third storey taken off, plain slate roofs over the wings and a blunt eight-sided roof over each hall in its dome's place. "
    "Meant to last a few years, it stood for sixty.",
    "Tokyo Station Marunouchi Building",
    dict(latitude=TS_LAT3, longitude=TS_LON3, heading_deg=TS_HEADING, osm="relation/4856156"),
    storeys=2, jobs=250, basement_levels=2, depth_m=10.0)
def tokyo_station_1947(m):
    ts_war_build(m)


EXTRA[TS_WAR] = attraction(capacity=6000, open_h=None, close_h=None, ticket=None, stay=20)       # estimates

PACK["stages"][TS_ID] = dict(upgrade=350, earlier=[
    dict(id="tokyo-station-marunouchi-1914", name="Tokyo Station, Marunouchi Building (1914)", pieces=[TS_ID],
         description="The Marunouchi side of Tokyo Station as Tatsuno Kingo built it, opened on 20 December 1914: three storeys of red brick banded in "
                     "white under slate roofs, and a dome over the hall at each end.",
         since="1914-12", price=400),
    dict(id=TS_WAR, name="Tokyo Station, Marunouchi Building (1947)", pieces=[TS_WAR],
         description="The station as patched up after the air raid of May 1945: two storeys, and plain eight-sided roofs where the domes were.",
         since="1947", loss=True, rebuild=300)])


# =============================================================================
# Great Seto Bridge (1988): Honshu to Shikoku over five islands, 9.4 km of bridges and island viaducts in nine pieces
# =============================================================================

GS_ID = "great-seto-bridge"
# The middle line between the two carriageways of the expressway (OSM), from the Honshu end of the Shimotsui-Seto Bridge to the
# Shikoku end of the Minami Bisan-Seto Bridge: (chainage, latitude, longitude, bearing). Straight between the nodes over the six
# suspension and cable-stayed spans, curving through the rest.
GS_NODES = [
    (0.0, 34.4374372, 133.8076614, 192.05),
    (1474.8, 34.4244660, 133.8043053, 192.05),
    (1560.0, 34.4237150, 133.8041220, 190.52),
    (1640.0, 34.4230051, 133.8039810, 187.70),
    (1720.0, 34.4222895, 133.8038943, 183.92),
    (1800.0, 34.4215710, 133.8038523, 181.56),
    (1880.0, 34.4208519, 133.8038595, 177.45),
    (1960.0, 34.4201348, 133.8039265, 173.97),
    (2040.0, 34.4194219, 133.8040416, 170.67),
    (2120.0, 34.4187158, 133.8042078, 167.56),
    (2200.0, 34.4180178, 133.8044185, 164.57),
    (2280.0, 34.4173290, 133.8046696, 162.28),
    (2360.0, 34.4166448, 133.8049392, 161.65),
    (2480.0, 34.4156217, 133.8053553, 161.59),
    (2590.0, 34.4146790, 133.8057188, 163.23),
    (2700.0, 34.4137262, 133.8060407, 165.56),
    (2792.9, 34.4129133, 133.8062744, 167.93),
    (3573.5, 34.4060483, 133.8080531, 167.93),
    (3670.8, 34.4051929, 133.8082765, 168.09),
    (4440.0, 34.3984244, 133.8100071, 168.09),
    (4520.0, 34.3977234, 133.8102026, 165.26),
    (4600.0, 34.3970345, 133.8104527, 161.64),
    (4680.0, 34.3963577, 133.8107481, 158.67),
    (4760.0, 34.3956959, 133.8110890, 155.29),
    (4840.0, 34.3950531, 133.8114799, 151.43),
    (4920.0, 34.3944325, 133.8119203, 147.68),
    (5000.0, 34.3938383, 133.8124112, 144.35),
    (5080.0, 34.3932619, 133.8129328, 142.07),
    (5150.0, 34.3927736, 133.8134142, 140.18),
    (5240.0, 34.3921548, 133.8140463, 139.94),
    (5330.0, 34.3915335, 133.8146751, 140.28),
    (5410.0, 34.3909764, 133.8152266, 141.68),
    (5490.0, 34.3903999, 133.8157477, 145.10),
    (5570.0, 34.3897978, 133.8162245, 148.47),
    (5650.0, 34.3891741, 133.8166584, 152.12),
    (5730.0, 34.3885261, 133.8170365, 156.38),
    (5810.0, 34.3878570, 133.8173559, 160.45),
    (5890.0, 34.3871736, 133.8176274, 163.17),
    (5975.0, 34.3864402, 133.8178886, 163.85),
    (6066.3, 34.3856513, 133.8181644, 164.57),
    (7677.8, 34.3716815, 133.8228381, 164.62),
    (9397.6, 34.3567655, 133.8277933, 164.67),
]


class SweptLine:
    """A smooth line through nodes of (chainage, latitude, longitude, bearing): a cubic between each two, sampled every 12 m or so.
    Unlike landmarks_br.py's bend(), which shears a piece sideways, a model is swept along it, its cross sections square to the
    line, so two pieces of a curve meet in one plane (the Yoshima Bridge turns 28 degrees)."""

    def __init__(self, nodes, step=12.0):
        self.s, self.lat, self.lon, self.head = [], [], [], []
        for (s0, la0, lo0, h0), (s1, la1, lo1, h1) in zip(nodes, nodes[1:]):
            e, n = offset((la0, lo0), (la1, lo1))
            run = math.hypot(e, n)
            a0, a1 = math.radians(h0), math.radians(h1)
            t0, t1 = (math.sin(a0) * run, math.cos(a0) * run), (math.sin(a1) * run, math.cos(a1) * run)
            k = max(1, int(round((s1 - s0) / step)))
            for i in range(k):
                u = i / k
                b, c, d = u * (1 - u) ** 2, u * u * (3 - 2 * u), u * u * (u - 1)
                p = move(la0, lo0, b * t0[0] + c * e + d * t1[0], b * t0[1] + c * n + d * t1[1])
                self.s.append(s0 + (s1 - s0) * u)
                self.lat.append(p[0])
                self.lon.append(p[1])
                self.head.append(h0 + (h1 - h0) * u)
        s1, la1, lo1, h1 = nodes[-1]
        self.s.append(s1)
        self.lat.append(la1)
        self.lon.append(lo1)
        self.head.append(h1)

    def at(self, s):
        """(latitude, longitude, bearing) at the chainage s; past the ends, straight on."""
        i = min(max(bisect.bisect_right(self.s, s) - 1, 0), len(self.s) - 2)
        f = (s - self.s[i]) / (self.s[i + 1] - self.s[i])
        g = min(max(f, 0.0), 1.0)
        return (self.lat[i] + (self.lat[i + 1] - self.lat[i]) * f, self.lon[i] + (self.lon[i + 1] - self.lon[i]) * f,
                self.head[i] + (self.head[i + 1] - self.head[i]) * g)


class SweptPiece:
    """The stretch s0 to s1 of a line: the chord's middle and bearing, and the way from (x to the right, chainage) to the piece's
    real axes about that middle."""

    def __init__(self, line, s0, s1):
        self.line, self.s0, self.s1 = line, s0, s1
        a, b = line.at(s0), line.at(s1)
        self.mid = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
        self.heading = round(bearing(a, b), 2)
        self.tm = (s0 + s1) / 2
        self.cache = {}

    def frame(self, z):
        """The line's point at the model's z (chainage less the middle's), and its turn from the chord as (cos, sin)."""
        if z not in self.cache:
            la, lo, h = self.line.at(self.tm + z)
            e, n = offset(self.mid, (la, lo))
            x0, z0 = real_xz(e * GAME_SCALE, n * GAME_SCALE, self.heading)
            d = math.radians(h - self.heading)
            self.cache[z] = (x0, z0, math.cos(d), math.sin(d))
        return self.cache[z]

    def point(self, x, z):
        x0, z0, c, s = self.frame(z)
        return x0 + x * c, z0 - x * s

    def sweep(self, m, light_id):
        """Lays a model drawn along a straight line (x, y, chainage less the middle's) along this one, its lights too."""
        for pos, nor, _ in m.parts.values():
            for i, (x, y, z) in enumerate(pos):
                _, _, c, s = self.frame(z)
                a, b, d = nor[i]
                nor[i] = (round(a * c + d * s, 6) + 0.0, b, round(d * c - a * s, 6) + 0.0)
                px, pz = self.point(x, z)
                pos[i] = (round(px, 4) + 0.0, y, round(pz, 4) + 0.0)
        pts = LIGHTS.get(light_id, [])
        for i, (k, x, y, z) in enumerate(pts):
            px, pz = self.point(x, z)
            pts[i] = (k, round(px, 2) + 0.0, y, round(pz, 2) + 0.0)


GS_LINE = SweptLine(GS_NODES)
GS_STEEL = "render_grey"                            # the bridges' light grey paint
# The road above the sea, from the owner's drawings (Honshi Technical Reports 25, 31, 33 and 41): 0.4 per cent up and down over the
# Shimotsui strait, one per cent up from the end of Hitsuishijima, one per cent down from the anchorage in the Bisan strait. Where the
# grades meet: (chainage, level, length of the vertical curve); the curves' lengths are estimates.
GS_ROAD = [(-400.0, 50.332, 0.0), (719.5, 54.81, 180.0), (2659.6, 47.05, 420.0), (7730.35, 97.757, 1800.0), (9900.0, 76.061, 0.0)]
GS_HALF = 12.9                                      # the road's half width: OSM's outline, 25.7 m
GS_RESERVE, GS_LANE = 1.5, 3.5                      # the reserve's half width and the lanes, as the game sets them out
GS_TRUSS_X = 15.0                                   # the trusses' planes (estimate)
GS_RAIL = 12.5                                      # the road down to the rails' top: 0.4 m over the formation, which is 12.91 m down
GS_CHORDS = (1.72, 14.72)                           # the road down to the middles of the trusses' chords, 13 m apart
GS_DEPTH = GS_CHORDS[1] + 0.55                      # the road down to the truss's underside
GS_TRACKS = (-2.0, 2.0)                             # the two tracks as the game spaces them (5.1 m apart on OSM)
GS_GAUGE = 1.067
GS_CABLE_X = 18.5                                   # the towers' legs and the cables' planes (the piers' footprints: about 40 m across)
# The pieces' ends, from the outlines of the bridges (OSM relations 11161384 to 11161393), and the supports of each (ways with
# bridge:support), as chainages along the line.
# The suspension bridges' spans are the owner's (Honshi Technical Report): towers 940, 990 and 1 100 m apart, the cables splayed 230 m
# (Shimotsui) and 274 m (the other two) behind them. OSM has the Kita Bisan-Seto's southern tower 24 m too near the other one (#1705).
# Shimotsui's truss hangs from 130 m behind each tower; concrete spans on piers lead from it to the anchorages.
GS_SHIMO = dict(s0=0.0, s1=1474.8, towers=(248.8, 1190.2), anchors=((1414.6, 1474.8),), cables=(18.8, 1420.2), splay=(45.0, 48.0), tops=(149.0, 149.0),
                truss=(118.8, 1320.2), piers=(24.5, 65.8, 105.5, 116.6, 1322.4, 1333.6, 1372.8, 1427.8), tunnels=True)
GS_KITA = dict(s0=6066.3, s1=7677.8, towers=(6387.7, 7377.7), anchors=((6066.3, 6120.5), (7645.0, 7677.8)), cables=(6113.7, 7651.7), tops=(176.0, 184.0))
GS_MINAMI = dict(s0=7677.8, s1=9397.6, towers=(7977.3, 9077.8), anchors=((7677.8, 7711.0), (9331.7, 9397.6)), cables=(7703.3, 9351.8), tops=(194.0, 186.0))
GS_HITSU = dict(s0=2792.9, s1=3573.5, towers=(2972.4, 3400.3), ends=(2792.9, 3573.5), tops=(148.0, 152.0))
GS_IWA = dict(s0=3670.8, s1=4484.0, towers=(3859.6, 4280.8), ends=(3670.8, 4468.0), tops=(157.0, 161.0))
GS_YOSHIMA = dict(s0=4484.0, s1=5326.8, piers=(4594.9, 4735.9, 4915.5, 5153.5, 5325.8))


def gs_spans(start, *spans):
    """The supports after `start`, from (count, metres) of equal spans."""
    out = [start]
    for n, span in spans:
        out += [out[-1] + span * k for k in range(1, n + 1)]
    return tuple(out[1:])


# The two long viaducts' piers, from the owner's general drawings. Hitsuishijima (Honshi Technical Report 41): 1P to 30P, then a
# steel truss of 101 m to the cable-stayed bridge, 1 315.85 m in all, 1 318.1 along this line.
GS_HITSU_PIERS = gs_spans(1474.8, *((n, m * 1318.1 / 1315.85) for n, m in ((1, 47.1), (15, 35.0), (1, 52.0), (2, 68.0), (1, 52.0), (10, 40.0))))
GS_IWA_PIERS = (3622.0,)                                                 # estimated
# Yoshima (report 25), by its stations: YB4P, at 264+76.006, is the pier at 5 325.8. 1P to 3P; 4P, a frame of two pairs of legs
# that holds the railway's girders; 5P to 10P. All spans 62.5 m.
GS_YOSHIMA_PIERS = gs_spans(5349.8, (3, 62.5)) + (5603.0, 5623.0) + gs_spans(5626.3, (6, 62.5))
GS_YOSHIMA_END = (5326.8, 5347.0)                                        # the southern part of the abutment YB4P


def gs_road(t):
    return graded(GS_ROAD, t)


def gs_stations(a, b, step):
    n = max(1, int(round((b - a) / step)))
    return [a + (b - a) * k / n for k in range(n + 1)]


def gs_decks(m, ts, tm, walkway=True):
    """The two decks along the stations ts: the road with its median and parapets, and the railway's floor with its two tracks."""
    for a, b in zip(ts, ts[1:]):
        za, zb, ya, yb = a - tm, b - tm, gs_road(a), gs_road(b)
        deckbox(m, "asphalt", -GS_HALF, GS_HALF, za, ya - 0.6, ya, zb, yb - 0.6, yb)
        # The central reserve, as wide as core.motorway's, a guard rail along each side of it on posts (the rails are an estimate).
        deckbox(m, "concrete_dark", -GS_RESERVE, GS_RESERVE, za, ya, ya + 0.25, zb, yb, yb + 0.25)
        for s in (-1, 1):
            deckbox(m, "trim_white", s * 1.1 - 0.06, s * 1.1 + 0.06, za, ya + 0.6, ya + 1.05, zb, yb + 0.6, yb + 1.05)
            m.box("trim_white", s * 0.97 - 0.07, s * 0.97 + 0.07, ya + 0.25, ya + 1.0, za, za + 0.14)
        for s in (-1, 1):
            x0, x1 = sorted((s * (GS_HALF - 0.35), s * GS_HALF))
            deckbox(m, "concrete_light", x0, x1, za, ya, ya + 1.05, zb, yb, yb + 1.05)
            if walkway:                                                                            # the gratings out to the trusses
                x0, x1 = sorted((s * GS_HALF, s * (GS_TRUSS_X - 0.3)))
                deckbox(m, "concrete_dark", x0, x1, za, ya - 0.75, ya - 0.6, zb, yb - 0.75, yb - 0.6)
        ra, rb = ya - GS_RAIL, yb - GS_RAIL
        deckbox(m, "concrete_dark", -6.2, 6.2, za, ra - 1.1, ra - 0.4, zb, rb - 1.1, rb - 0.4)
        deckbox(m, "gravel", -4.1, 4.1, za, ra - 0.4, ra - 0.2, zb, rb - 0.4, rb - 0.2)
        for x in GS_TRACKS:
            for r in (-1, 1):
                xr = x + r * (GS_GAUGE / 2 + 0.035)
                deckbox(m, "steel", xr - 0.05, xr + 0.05, za, ra - 0.2, ra, zb, rb - 0.2, rb)
    # The lanes where the game drives them, 1 m from the reserve (core.motorway): solid edges, 8 m dashes 12 m apart.
    lane_lines(m, ts, gs_road, tm, [s * (GS_RESERVE + 1.0 + k * GS_LANE) for s in (-1, 1) for k in (0, 2)],
               [s * (GS_RESERVE + 1.0 + GS_LANE) for s in (-1, 1)], dash=8.0, gap=12.0)
    for x in GS_TRACKS:                                                                            # Cape-gauge sleepers (#988)
        sleepers(m, lambda t, a, x=x: (x + a, gs_road(t) - GS_RAIL - 0.18, t - tm), ts[0], ts[-1], 1.3, length=2.1)


def gs_truss(m, ts, tm, chord=1.1):
    """The stiffening truss along the stations ts: two Warren trusses with posts, the cross beams under both decks."""
    top, bot = (lambda t: gs_road(t) - GS_CHORDS[0]), (lambda t: gs_road(t) - GS_CHORDS[1])
    for s in (-1, 1):
        x = s * GS_TRUSS_X
        for k, (a, b) in enumerate(zip(ts, ts[1:])):
            m.beam(GS_STEEL, (x, top(a), a - tm), (x, top(b), b - tm), chord)
            m.beam(GS_STEEL, (x, bot(a), a - tm), (x, bot(b), b - tm), chord)
            up = k % 2 == 0
            m.beam(GS_STEEL, (x, bot(a) if up else top(a), a - tm), (x, top(b) if up else bot(b), b - tm), 0.75)
        for t in ts:
            m.beam(GS_STEEL, (x, bot(t), t - tm), (x, top(t), t - tm), 0.5)
    for k, t in enumerate(ts):
        z0, z1 = t - tm - 0.3, t - tm + 0.3
        if k == 0:
            z0 = t - tm
        if k + 1 == len(ts):
            z1 = t - tm
        y = gs_road(t)
        m.box(GS_STEEL, -GS_TRUSS_X, GS_TRUSS_X, y - 1.9, y - 0.75, z0, z1)
        m.box(GS_STEEL, -GS_TRUSS_X, GS_TRUSS_X, y - GS_DEPTH + 0.1, y - GS_RAIL - 1.1, z0, z1)


def gs_lamps(m, pid, t0, t1, tm):
    for t in gs_stations(t0, t1, 80.0)[:-1]:
        t += 40.0
        if t >= t1:
            continue
        y = gs_road(t)
        for s in (-1, 1):
            x = s * (GS_HALF - 0.18)
            m.box("steel", x - 0.1, x + 0.1, y + 1.05, y + 9.0, t - tm - 0.1, t - tm + 0.1)
            x0, x1 = sorted((x, x - s * 1.8))
            m.box("light_warm", x0, x1, y + 9.0, y + 9.3, t - tm - 0.25, t - tm + 0.25)
            lamp_light(pid, x - s * 1.2, y + 8.9, t - tm)


def gs_tower(m, pid, tp, top, tm, half_z, foot, bars, braces, lean=0.0, leg=4.6):
    """A steel tower of two legs on its pier: bars [(bottom, height)] across them, braces [(bottom, top)] crossed between them.
    lean: how far each leg leans in to the top."""
    z = tp - tm
    m.box("concrete", -21.0, 21.0, -10.0, foot, z - half_z, z + half_z)
    m.box("concrete_dark", -22.0, 22.0, -10.0, 2.0, z - half_z - 1.0, z + half_z + 1.0)
    at = lambda y: GS_CABLE_X - lean * (y - foot) / (top - foot)
    for s in (-1, 1):
        m.taper(GS_STEEL, leg, leg * 0.8, foot, top, z - 3.6, z + 3.6, z - 2.6, z + 2.6, cx=s * at(foot), cx1=s * at(top))
        beacon(pid, m, s * at(top), top - 1.0, z)
    for y, h in bars:
        x = at(y) - 0.5
        m.box(GS_STEEL, -x, x, y, y + h, z - 1.9, z + 1.9)
    for ya, yb in braces:
        for s in (-1, 1):
            m.beam(GS_STEEL, (-s * at(ya), ya, z), (s * at(yb), yb, z), 2.0)


def gs_splay(b, k):
    """The level the cables splay at, at the end k: the owner's, or 4 m under the road, as on Hitsuishijima."""
    return b["splay"][k] if "splay" in b else gs_road(b["cables"][k]) - 4.0


def gs_cable(b, t):
    """A suspension bridge's main cable: a parabola to 2 m over the trusses' top chords at mid-span (the owner's drawings), 0.3 m over
    the road; the side spans' hang a little (an estimate) on the way down to the splay."""
    p0, p1 = b["towers"]
    y0, y1 = b["tops"][0] - 1.5, b["tops"][1] - 1.5
    c0, c1 = b["cables"]
    if p0 <= t <= p1:
        u = (t - p0) / (p1 - p0)
        mid = (p0 + p1) / 2
        return y0 + (y1 - y0) * u - 4 * ((y0 + y1) / 2 - gs_road(mid) - 2.0 + GS_CHORDS[0]) * u * (1 - u)
    if t < p0:
        u, ye, yt = (p0 - t) / (p0 - c0), gs_splay(b, 0), y0
    else:
        u, ye, yt = (t - p1) / (c1 - p1), gs_splay(b, 1), y1
    return yt + (ye - yt) * u - 4 * 6.0 * u * (1 - u)


def gs_suspension(b, side_hangers=True, braced=True):
    s0, s1 = b["s0"], b["s1"]
    tm = (s0 + s1) / 2
    p0, p1 = b["towers"]
    c0, c1 = b["cables"]
    t0, t1 = b.get("truss", (s0, s1))

    def build(m, pid):
        # Stations from tower to tower, so that posts stand at the towers and the anchorages.
        cuts = sorted({s0, t0, p0, p1, t1, s1})
        ts = [s0]
        for a, c in zip(cuts, cuts[1:]):
            ts += gs_stations(a, c, 20.0)[1:-1] + [c]
        gs_decks(m, [t for t in ts if t0 <= t <= t1], tm)
        for a, c, d in ((s0, t0, -1), (t1, s1, 1)):
            if a < c:                                                                              # concrete spans to the anchorage
                part = [t for t in ts if a <= t <= c]
                gs_decks(m, part, tm, walkway=False)
                gs_girders(m, part, tm)
                t = t0 if d < 0 else t1                                                            # the head the truss's end rests on
                y, (za, zc) = gs_road(t) - GS_DEPTH - 0.15, sorted((t - tm - d * 1.5, t - tm + d * 4.1))
                m.box("concrete", -17.0, 17.0, y - 2.6, y, za, zc)
        for t in b.get("piers", ()):
            gs_portal(m, t, tm)
        gs_truss(m, [t for t in ts if t0 <= t <= t1], tm)
        gs_lamps(m, pid, s0, s1, tm)
        for tp, top in zip((p0, p1), b["tops"]):
            y = gs_road(tp)
            under = y - GS_DEPTH - 5.5
            over = y + 9.0
            gap = (top - 6.0 - over) / 3
            if braced:
                bars = [(under, 4.5), (top - 5.0, 4.5)]
                braces = [(over - 4.0 + gap * k, over - 4.0 + gap * (k + 1)) for k in range(3)] + [(11.0, under)]
            else:
                bars = [(under, 5.0), (over + 14.0, 4.5), (over + 47.0, 4.5), (top - 6.0, 5.0)]
                braces = []
            gs_tower(m, pid, tp, top, tm, 5.7 if braced else 9.6, 8.0, bars, braces)
        # The cables and their hangers.
        for s in (-1, 1):
            x = s * GS_CABLE_X
            for a, c, step in ((c0, p0, 25.0), (p0, p1, 24.0), (p1, c1, 25.0)):
                for ta, tb in zip(gs_stations(a, c, step), gs_stations(a, c, step)[1:]):
                    m.tube(GS_STEEL, (x, gs_cable(b, ta), ta - tm), (x, gs_cable(b, tb), tb - tm), 0.55, 0.55, seg=6)
            for t in ts:
                hung = p0 + 12.0 < t < p1 - 12.0 or (side_hangers and (c0 < t < p0 - 12.0 or p1 + 12.0 < t < c1))
                if hung and gs_cable(b, t) > gs_road(t):
                    m.beam("steel", (x, gs_cable(b, t), t - tm), (s * GS_TRUSS_X, gs_road(t) - GS_CHORDS[0] + 0.5, t - tm), 0.22)
        # The anchorages: blocks under the deck, their shoulders beside it holding the cables.
        for a, c in b["anchors"]:
            za, zc = a - tm, c - tm
            y = min(gs_road(a), gs_road(c)) - GS_DEPTH - 0.4
            m.box("concrete", -25.0, 25.0, -10.0, y, za, zc)
            for s in (-1, 1):
                x0, x1 = sorted((s * 16.2, s * 23.0))
                m.box("concrete", x0, x1, y, y + 13.0, za, zc)
        if b.get("tunnels"):
            gs_tunnel_anchors(m, b, tm)
    return build, tm


# Shimotsui-Seto's anchorage 1A on Honshu: no block but two tunnels, 35 m apart, going down at 38 degrees into the hill (Honshi
# Technical Report 33). What shows: a concrete mouth 8.7 m wide where each cable, splayed out, goes in, and between the two the
# abutment the first girder starts from.
GS_MOUTH = dict(foot=10.0, sill=31.6, head=4.6, top=43.5, half=4.35)
GS_ABUTMENT = (0.0, 30.0, 13.6)                                          # from, to, half width


def gs_tunnel_anchors(m, b, tm):
    g, c0 = GS_MOUTH, b["cables"][0]
    y0 = gs_splay(b, 0)
    for s in (-1, 1):
        x = s * GS_CABLE_X
        side = [(0.0, -10.0), (g["foot"], -10.0), (g["foot"], g["sill"]), (g["head"], g["top"]), (0.0, g["top"])]
        pts = [(x + e * g["half"], y, t - tm) for e in (-1, 1) for t, y in side]
        m.solid("concrete", pts, [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(k, (k + 1) % 5, 5 + (k + 1) % 5, 5 + k) for k in range(5)])

        def face(u, dx, x=x):
            """A point on the mouth's sloping face, u of the way up."""
            return x + dx, g["sill"] + (g["top"] - g["sill"]) * u, g["foot"] + (g["head"] - g["foot"]) * u - tm + 0.06

        m.face("concrete_dark", [face(0.1, -3.4), face(0.1, 3.4), face(0.82, 3.4), face(0.82, -3.4)], (x, 30.0, -tm - 5.0))
        for dx in (-1.7, 0.0, 1.7):                                                                # the strands from the splay saddle
            for u in (0.28, 0.64):
                m.beam(GS_STEEL, (x, y0, c0 - tm), face(u, dx), 0.45)
    a, c, half = GS_ABUTMENT
    m.box("concrete", -half, half, -10.0, gs_road(a) - GS_DEPTH - 0.1, a - tm, c - tm)


def gs_suspension_tables(b, at):
    tm = (b["s0"] + b["s1"]) / 2
    solids = []
    for tp, top in zip(b["towers"], b["tops"]):
        for s in (-1, 1):
            solids.append((s * GS_CABLE_X, tp - tm, 2.5, 5.7, top))
    for a, c in b["anchors"]:
        solids.append((0.0, (a + c) / 2 - tm, 25.0, (c - a) / 2, min(gs_road(a), gs_road(c)) - GS_DEPTH - 0.4))
    on = b["anchors"]
    if b.get("tunnels"):
        a, c, half = GS_ABUTMENT
        on += ((a, c),)
        solids.append((0.0, (a + c) / 2 - tm, half, (c - a) / 2, gs_road(a) - GS_DEPTH - 0.1))
        solids += [(s * GS_CABLE_X, GS_MOUTH["foot"] / 2 - tm, GS_MOUTH["half"], GS_MOUTH["foot"] / 2, GS_MOUTH["top"]) for s in (-1, 1)]
    solids += [(s * 12.5, t - tm, 1.9, 1.9, gs_road(t) - 3.0) for t in b.get("piers", ()) for s in (-1, 1)
               if not any(a <= t <= c for a, c in on)]                                             # those on an anchorage are in its box
    return gs_tables(b["s0"], b["s1"], solids, at, 100.0)


def gs_tables(s0, s1, solids, at, step, depth=GS_DEPTH, half=GS_TRUSS_X + 0.5):
    """[clearance] and the two decks of a piece."""
    tm = (s0 + s1) / 2
    ts = gs_stations(s0, s1, step)
    pt = lambda x, t: at(x, t - tm)
    out = ["[clearance]", f"solids = {rows([(*at(x, z), hx, hz, top) for x, z, hx, hz, top in solids])}",
           f"deck = {rows([(*pt(0.0, t), gs_road(t) - depth) for t in ts])}",
           f"deck_half_width_m = {num(half)}", "deck_x = 0.0", f"deck_depth_m = {num(depth + 2.0)}", "",
           "[deck-road]", 'network = "road"', 'preset = "core.motorway"', "lanes = [2, 2]", "lane_width_m = 3.5",
           "line = " + rows([(pt(0.0, t)[0], gs_road(t), pt(0.0, t)[1]) for t in ts]), "",
           "[deck-rail]", 'network = "rail"', 'rail = "heavy"', "tracks = 2", 'electrification = "overhead"', 'power = "1.5kV DC"',
           "gauge_mm = 1067", "line = " + rows([(pt(0.0, t)[0], gs_road(t) - GS_RAIL, pt(0.0, t)[1]) for t in ts]), ""]
    return "\n".join(out)


def gs_pier(m, t, tm, half_z=5.5, s0=None, s1=None):
    """A concrete pier under a truss: two columns and a head (at a piece's end the half on its side)."""
    z0, z1 = t - tm - half_z, t - tm + half_z
    if s0 is not None:
        z0, z1 = max(z0, s0 - tm), min(z1, s1 - tm)
    y = gs_road(t) - GS_DEPTH - 0.15
    m.box("concrete_dark", -21.0, 21.0, -10.0, 3.0, z0, z1)
    for s in (-1, 1):
        x0, x1 = sorted((s * 8.5, s * 17.0))
        m.box("concrete", x0, x1, 3.0, y - 4.5, z0, z1)
    m.box("concrete", -17.5, 17.5, y - 4.5, y, z0, z1)


def gs_stayed(b):
    """A cable-stayed bridge: the truss over two towers, eleven stays each way from each leg."""
    s0, s1 = b["s0"], b["s1"]
    tm = (s0 + s1) / 2
    p0, p1 = b["towers"]
    e0, e1 = b["ends"]

    def build(m, pid):
        ts = [s0]
        for a, c in zip((s0, p0, p1, s1), (p0, p1, s1)):
            ts += gs_stations(a, c, 14.0)[1:]
        gs_decks(m, ts, tm)
        gs_truss(m, ts, tm)
        gs_lamps(m, pid, s0, s1, tm)
        for tp, top in zip((p0, p1), b["tops"]):
            y = gs_road(tp)
            lean = 3.2
            gs_tower(m, pid, tp, top, tm, 6.2, 8.0, [(y - GS_DEPTH - 5.0, 4.2), (y + 30.0, 3.6), (top - 5.0, 5.0)], [], lean=lean, leg=4.8)
            # The stays: near the tower from low on the leg, the far ones from its top, to the trusses' top chords.
            for d, far in ((-1, (p1 - p0) / 2 - 8.0 if tp == p1 else tp - e0 - 5.0), (1, (p1 - p0) / 2 - 8.0 if tp == p0 else e1 - tp - 5.0)):
                for k in range(11):
                    ta = tp + d * (20.0 + (far - 20.0) * k / 10)
                    ys = y + 38.0 + (top - 7.0 - y - 38.0) * k / 10
                    for s in (-1, 1):
                        xs = s * (GS_CABLE_X - lean * (ys - 8.0) / (top - 8.0))
                        m.beam("trim_white", (xs, ys, tp - tm), (s * GS_TRUSS_X, gs_road(ta) - GS_CHORDS[0] + 0.4, ta - tm), 0.34)
        for t in b["ends"]:
            gs_pier(m, t, tm, 5.0, s0, s1)
    return build, tm


def gs_stayed_tables(b, at):
    tm = (b["s0"] + b["s1"]) / 2
    solids = []
    for tp, top in zip(b["towers"], b["tops"]):
        for s in (-1, 1):
            solids.append((s * 17.0, tp - tm, 4.0, 6.2, top))
    for t in b["ends"]:
        z0, z1 = max(t - 5.0, b["s0"]), min(t + 5.0, b["s1"])
        solids.append((0.0, (z0 + z1) / 2 - tm, 17.5, (z1 - z0) / 2, gs_road(t) - GS_DEPTH - 0.15))
    return gs_tables(b["s0"], b["s1"], solids, at, 80.0)


def gs_yoshima(m, pid):
    """The Yoshima Bridge: a continuous truss curving over five spans."""
    b = GS_YOSHIMA
    s0, s1 = b["s0"], b["s1"]
    tm = (s0 + s1) / 2
    ts = [s0]
    for a, c in zip((s0,) + b["piers"][:-1], b["piers"][:-1] + (s1,)):
        ts += gs_stations(a, c, 14.0)[1:]
    gs_decks(m, ts, tm)
    gs_truss(m, ts, tm, 1.3)
    gs_lamps(m, pid, s0, s1, tm)
    for t in b["piers"]:
        gs_pier(m, t, tm, 6.5, s0, s1)


def gs_yoshima_tables(at):
    b = GS_YOSHIMA
    s0, s1 = b["s0"], b["s1"]
    solids = []
    for t in b["piers"]:
        z0, z1 = max(t - 6.5, s0), min(t + 6.5, s1)
        solids.append((0.0, (z0 + z1) / 2 - (s0 + s1) / 2, 17.5, (z1 - z0) / 2, gs_road(t) - GS_DEPTH - 0.15))
    return gs_tables(s0, s1, solids, at, 30.0)


def gs_girders(m, ts, tm):
    """The concrete girders under the road and under the railway, and the railway's parapets."""
    for a, c in zip(ts, ts[1:]):
        za, zc, ya, yc = a - tm, c - tm, gs_road(a), gs_road(c)
        for x in (-7.0, 7.0):
            deckbox(m, "concrete", x - 3.4, x + 3.4, za, ya - 3.0, ya - 0.6, zc, yc - 3.0, yc - 0.6)
        deckbox(m, "concrete", -4.6, 4.6, za, ya - GS_DEPTH, ya - GS_RAIL - 1.1, zc, yc - GS_DEPTH, yc - GS_RAIL - 1.1)
        for s in (-1, 1):
            x0, x1 = sorted((s * 6.0, s * 6.2))
            deckbox(m, "concrete_light", x0, x1, za, ya - GS_RAIL - 0.4, ya - GS_RAIL + 1.2, zc, yc - GS_RAIL - 0.4, yc - GS_RAIL + 1.2)


def gs_portal(m, t, tm):
    """A pier of two storeys: two columns, a beam under the road's girders and one under the railway's."""
    z, y = t - tm, gs_road(t)
    for s in (-1, 1):
        x0, x1 = sorted((s * 10.6, s * 14.4))
        m.box("concrete", x0, x1, -10.0, y - 4.9, z - 1.9, z + 1.9)
    m.box("concrete", -14.4, 14.4, y - 4.9, y - 3.0, z - 1.9, z + 1.9)
    m.box("concrete", -10.6, 10.6, y - GS_DEPTH - 2.2, y - GS_DEPTH, z - 1.6, z + 1.6)


def gs_viaduct(s0, s1, piers, end=None, truss=False):
    """An island viaduct, plain: concrete girders under the road and under the railway, on two-storey portal piers. end: an abutment
    (from, to) under the deck; truss: the last span is a steel truss, not concrete."""
    tm = (s0 + s1) / 2

    def build(m, pid):
        last = piers[-1] if truss else s1
        cuts = (s0,) + piers + (() if truss else (s1,))
        ts = [s0]
        for a, c in zip(cuts, cuts[1:]):
            ts += gs_stations(a, c, 22.0)[1:]
        gs_decks(m, ts, tm, walkway=False)
        gs_girders(m, ts, tm)
        if truss:
            span = gs_stations(last, s1, 14.0)
            gs_decks(m, span, tm)
            gs_truss(m, span, tm)
            y = gs_road(last) - GS_DEPTH - 0.15
            m.box("concrete", -17.0, 17.0, y - 2.6, y, last - tm - 1.95, last - tm + 1.95)         # the head under its end
        gs_lamps(m, pid, s0, s1, tm)
        if end:
            m.box("concrete", -17.0, 17.0, -10.0, gs_road(end[0]) - GS_DEPTH - 0.1, end[0] - tm, end[1] - tm)
        for t in piers:
            gs_portal(m, t, tm)
    return build


def gs_viaduct_tables(s0, s1, piers, at, end=None, truss=False):
    tm = (s0 + s1) / 2
    solids = [(s * 12.5, t - tm, 1.9, 1.9, gs_road(t) - 3.0) for t in piers for s in (-1, 1)]
    if end:
        solids.append((0.0, (end[0] + end[1]) / 2 - tm, 17.0, (end[1] - end[0]) / 2, gs_road(end[0]) - GS_DEPTH - 0.1))
    return gs_tables(s0, s1, solids, at, 30.0, GS_DEPTH, GS_TRUSS_X + 0.5 if truss else 14.4)


def gs_register():
    shimo, _ = gs_suspension(GS_SHIMO, side_hangers=False, braced=False)
    kita, _ = gs_suspension(GS_KITA)
    minami, _ = gs_suspension(GS_MINAMI)
    hitsu, _ = gs_stayed(GS_HITSU)
    iwa, _ = gs_stayed(GS_IWA)
    pieces = [
        ("shimotsui-seto", "Shimotsui-Seto Bridge", 11161384, 0.0, 1474.8, shimo, lambda at: gs_suspension_tables(GS_SHIMO, at),
         "a suspension bridge with a main span of 940 m between two towers 149 m high, from Honshu to the island of Hitsuishijima"),
        ("hitsuishijima-viaduct", "Hitsuishijima Viaduct", 11161385, 1474.8, 2792.9, gs_viaduct(1474.8, 2792.9, GS_HITSU_PIERS, truss=True),
         lambda at: gs_viaduct_tables(1474.8, 2792.9, GS_HITSU_PIERS, at, truss=True), "the concrete viaduct that curves across the island of Hitsuishijima"),
        ("hitsuishijima", "Hitsuishijima Bridge", 11161386, 2792.9, 3573.5, hitsu, lambda at: gs_stayed_tables(GS_HITSU, at),
         "a cable-stayed bridge with a main span of 420 m between towers 148 and 152 m high, the first of a pair of twins, from "
         "Hitsuishijima to Iwakurojima"),
        ("iwakurojima-viaduct", "Iwakurojima Viaduct", 11161387, 3573.5, 3670.8, gs_viaduct(3573.5, 3670.8, GS_IWA_PIERS),
         lambda at: gs_viaduct_tables(3573.5, 3670.8, GS_IWA_PIERS, at), "the short viaduct on the island of Iwakurojima, between the two cable-stayed bridges"),
        ("iwakurojima", "Iwakurojima Bridge", 11161388, 3670.8, 4484.0, iwa, lambda at: gs_stayed_tables(GS_IWA, at),
         "a cable-stayed bridge with a main span of 420 m between towers 157 and 161 m high, the second of a pair of twins, from "
         "Iwakurojima to Wasajima"),
        ("yoshima", "Yoshima Bridge", 11161390, 4484.0, 5326.8, gs_yoshima, gs_yoshima_tables,
         "a continuous truss of five spans, the longest about 240 m, curving from Wasajima to the island of Yoshima"),
        ("yoshima-viaduct", "Yoshima Viaduct", 11161391, 5326.8, 6066.3, gs_viaduct(5326.8, 6066.3, GS_YOSHIMA_PIERS, GS_YOSHIMA_END),
         lambda at: gs_viaduct_tables(5326.8, 6066.3, GS_YOSHIMA_PIERS, at, GS_YOSHIMA_END), "the concrete viaduct that curves across the island of Yoshima"),
        ("kita-bisan-seto", "Kita Bisan-Seto Bridge", 11161392, 6066.3, 7677.8, kita, lambda at: gs_suspension_tables(GS_KITA, at),
         "the northern of two suspension bridges in line over the Bisan strait, a main span of 990 m between towers 176 and 184 m high, from "
         "Yoshima to the anchorage in the sea that the two share"),
        ("minami-bisan-seto", "Minami Bisan-Seto Bridge", 11161393, 7677.8, 9397.6, minami, lambda at: gs_suspension_tables(GS_MINAMI, at),
         "the southern of two suspension bridges in line over the Bisan strait, a main span of 1 100 m between towers 194 and 186 m high, the "
         "road 90 m above the sea at its middle, from the anchorage the two share to Shikoku"),
    ]
    for key, own, relation, s0, s1, draw, tables, what in pieces:
        pid = f"{GS_ID}-{key}"
        piece = SweptPiece(GS_LINE, s0, s1)

        def full(m, draw=draw, pid=pid, piece=piece):
            draw(m, pid)
            piece.sweep(m, pid)
            finish(m, pid)

        lat, lon = game_origin(piece.mid, origin_at(full, pid, piece.mid[0], piece.mid[1], piece.heading))
        sx, sz = SHIFTS[pid]

        def at(x, z, piece=piece, sx=sx, sz=sz):
            px, pz = piece.point(x, z)
            return (-px - sx + 0.0, pz - sz)

        EXTRA[pid] = tables(at)
        PACK["assets"].append(dict(
            id=pid, name=f"Great Seto Bridge, {own}",
            description=(f"The {own}, a part of the Great Seto Bridge between Honshu and Shikoku, opened in 1988: {what}. The Seto-Chuo "
                         "Expressway runs on its upper deck, two lanes each way, and the Honshi-Bisan railway line, double track, on the "
                         "lower one. Joins its neighbours end to end."),
            type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0, basement_levels=0, depth_m=10.0, footing=None,
            icon="landmark", centred=False, recentre=False, build=full, real_name=own,
            location=dict(latitude=lat, longitude=lon, heading_deg=piece.heading, osm=f"relation/{relation}"),
            broadcast=None, structure=dict(road_speed_kmh=80, rail_speed_kmh=130, datum="sea")))


gs_register()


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
        text = f.read().replace("europe_city.py", SCRIPT)
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
