#!/usr/bin/env python3
"""Generates the base game's landmarks of Central Europe.

    python3 Tools/assets/landmarks_central_europe.py [--list]

core.landmarks-central-europe: unique landmarks that stand for real structures in Czechia, Hungary, Slovakia, Austria,
Poland, Serbia, Bulgaria and Switzerland, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so
a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 79, 78, 45, 62, 47, 89, 11, 18, 48, 25, 12, 30, 26, 50 and
97). One generator per kind of structure, as in landmarks_spain.py; the models are original and stylised, true to the scale of
the figures below, never traced from drawings or photographs.

Where the figures come from: Wikipedia's articles on each structure (English, and Slovak, Polish for some) and OpenStreetMap,
read on 6 December 2026 unless a line says otherwise. A figure marked "memory" is from memory and approximate; one marked "estimate" is mine. The
position of each is the middle of the smallest rectangle enclosing its OSM outline (or the OSM point), derived from the
geometry, never from memory. Nominatim answered every request with an error (HTTP 629 from its cache) all through the
session, so the geometry was read from the Overpass API instead (same OSM data), with the same User-Agent.

- Hungarian Parliament Building, Budapest (Imre Steindl, 1885 to 1904): 268 m long, 123 m wide (Wikipedia; the OSM
  relation 3199085 is 265.8 by 118.7 m, taken for the model: 266 by 118.6), 96 m high (the dome's spire), 691 rooms.
  The long axis bears 6 degrees (along the Danube) and the main front faces the river, east: heading 96. Stylised, not
  verified: the 16-sided drum and dome (drum 31 m across: memory), the wings' heights, the two chambers and corner towers'
  positions, the pinnacles, the steps. Symmetric about its centre line, so no X mirror.
- Prague Castle (#1682), a site in eight pieces, each built on its OSM outline (read 25 December 2026) in the axes of the castle's
  outline (way 1568419131: 558.3 by 183.5 m, its long axis bearing 70.8 degrees, +Z east): the New Royal Palace round the first two
  courts and along the south front (relation 3367557: height 25, hipped red roofs), St Vitus (way 1568419039 and its building
  parts, on its own axis, 69.4 degrees), the Old Royal Palace with All Saints' (way 1568419129), St George's (way 1568419057 and
  relation 28652), the Rosenberg (28649) and Lobkowicz (3367881) palaces, the Golden Lane with the White Tower, Daliborka, the
  Burgrave's House and the Black Tower (36 m), and the Powder Tower (35 m) with Vikarska Street. They replace the one model of
  before, whose ring of fourteen towers was invented and whose blocks stood only about in their places. Ranges are drawn as straight
  pieces of the outline with even rows of windows; a height without an OSM tag follows its storeys, an estimate, as are the
  window counts, the paving and the colours not tagged. The castle stands level here: the real courts step down to the east.
  St Vitus: 124 by 60 m, west towers 82 m, vault 33 m (Wikipedia); the great south tower 102.8 m (English Wikipedia; Czech Wikipedia
  has 96.6 and OSM 99); ridge 54 m, chapels, buttress lines 7.2 m apart and flyers from the OSM building parts. Its helm, tracery,
  portals and the mosaic over the Golden Gate are stylised.
  Stages (#1667): today's from September 1929, when the finished cathedral was opened to the public (28 September 1929; it had
  been consecrated again on 12 May). The stage of 1899: the west front with its two towers was complete by 1892 (celebrated on 15
  October 1892: virtualni.praha.eu, "Cathedral of St Vitus"), and the west front, nave and crossing were built from 1872 to 1899
  under Josef Mocker (Prague Castle Archive); when he died on 16 January 1899 the towers, nave and transept stood, without vaults and
  window tracery, the buttresses unfinished and an iron roof frame going up (Czech Wikipedia on the cathedral; all read 25 December
  2026). So it was not a choir and one tower alone in 1900. How far the frame had come, the scaffolds, and the height of the
  unfinished buttresses are estimates. The obelisk of 1928 is drawn with the finished cathedral, so it is not there in 1899.
  Prices are estimates. The visitors and jobs of the old model are shared among the pieces.
- Charles Bridge, Prague: 515.8 m long, 9.5 m wide (nearly 10), 16 arches, 13 m of clearance (Wikipedia; the OSM way
  119016167, which carries no towers, is 502.6 by 33 m, its axis bearing 103 degrees: that is the heading, +Z to the Old Town).
  30 statues, 15 a side (Wikipedia). Stylised or from memory: the arches' spans (16.6 m at the ends to 23.4 m in the middle
  and their piers 9 m: memory, approximate, scaled to fit the length), the arch rise, the deck 13.5 m up, the ice-breakers,
  the statues' shapes and spacing, the Old Town Bridge Tower (47 m, memory) and the two Lesser Town towers (43.5 m and 26 m,
  memory). The deck is level here (it climbs slightly in reality). Its [deck-path] is a pedestrian path (core.footpath); the
  height datum is the ground at its middle (the river), not the sea.
- Szechenyi Chain Bridge, Budapest (1849): 375 m long, 202 m main span, 14.8 m wide, two road lanes (Wikipedia). The OSM way
  172699280 is the 206.8 m main span, bearing 73.9 degrees (Buda to Pest), its middle the bridge's. Not in the sources, so
  stylised: the deck 9 m above the river, the pylons' height (48 m: memory), their gate shape, the chains' sag and their
  two-per-side layout, the lions' size, the lamps. The speed limit (30 km/h) is an estimate. Symmetric about its centre
  line, no mirror.
  Stages (#1667; Hungarian Wikipedia, "Szechenyi lanchid", read 25 December 2026): opened 20 November 1849 with a shallow
  deck, a hanger every 1.8 m, chain plates 26 cm high, wood-block paving and no stiffening girder: only timber trusses of
  St Andrew's crosses, the railing itself. Closed on 3 February 1914, all its iron replaced (steel girders, hangers every
  3.6 m, plates 36 cm high) on the old piers and in the old form, opened again on 27 November 1915; blown up on 18 January
  1945; opened again on 20 November 1949 in the form of 1915, with 76 per cent of the old chains. So the bridge of 1849 has a
  model of its own (chain_bridge_of, first=True), and those of 1915 and 1949 share today's: the carriageway through the
  pylons grew only from 5.4 to 6.45 m in 1949, which does not show here. No source gives the first deck's whole width: it
  is drawn as wide as today's, with the same deck ends. The prices are estimates.
- Most SNP, Bratislava (1972): spans of 54, 303 and 74.8 m from the Old Town to Petrzalka, one side span at each end
  (Structurae; sk.wikipedia: 74.8 m to the pylon, 303 m on to the second pier), 431.8 m together (Wikipedia gives 430.8 m);
  the piers mapped in OSM stand 302 m north of the pylon and the bridge's joints lie at both ends of those spans. The pylon,
  84.6 m high with its top 95 m above the Danube, stands on the Petrzalka bank; the deck is 21 m wide with four road lanes, the
  UFO 25.8 m across (OSM way 378574918). The bridge's axis, from the OSM lines of its lanes, bears 178.1 degrees to Petrzalka,
  and the location is its middle. From photographs, with the UFO's width and the 95 m as scales: the pylon's two legs stand
  outside the deck and lean 16.5 m south in 69 m, the deck lies 15.5 m above the river, the girder is 4.4 m deep, and the
  first two of the three river stays are held 54 and 126 m from the pylon (the last 86 m short of the quay's pier: Balaz and
  Kolekova, 2017). The back stays end in an anchor block at the end of the 74.8 m (Dopravoprojekt). Stylised: the piers'
  sections and the saucer's profile. No road speed is declared (the avenue preset's applies).
- St. Stephen's Cathedral, Vienna: 107 m long, the south tower 136.7 m, the north tower about 68 m (stump with its
  Renaissance cap), the Roman towers about 65 m (Wikipedia), the roof 111 m long and 38 m high; the OSM way 212496461 is
  109.3 by 71.5 m with its axis bearing 305 degrees, the west front's heading. Stylised or estimated: the body 38 m wide,
  the eave at 24 m and ridge at 60 m, the roof's tiling drawn as plain bands, the towers' positions (at the transept, 27 m
  from the axis), the tower stages and spire's profile, the portals. Drawn in real axes (the south tower on the left looking
  out from the west front), mirrored and re-centred like the castle.
- Palace of Culture and Science, Warsaw (1955): 237 m with the spire, the roof at 187.68 m, 42 floors, a terrace on the 30th
  floor at 114 m, four 6.3 m clocks (Wikipedia, 6 December 2026). The OSM relation 1319250's outer ring (216 by 267 m) is the
  podium, simplified to 75 points; it is mirror symmetric. The front faces ul. Marszalkowska (Polish Wikipedia): bearing
  249.9 degrees, the outline's short axis. The podium's height (30 m), the tower's setbacks and widths, and the corner
  pavilions are estimated.
- Zizkov Television Tower, Prague (1992): 216 m, nine pods, an observatory at 93 m with three cabins (Wikipedia, prague.eu). The
  OSM node 2060618801 places it. Stylised: the circle of the three tubes (7.5 m radius), the tubes' width, the pods' sizes
  and heights (63 to 70 m, 93 m, an equipment level at 110 m), the transmitter shaft above them. [attraction]: 9:00 to
  midnight every day and 350 CZK (prague.eu, December 2026; the third-party sites differ). No [broadcast]: nothing was found
  about what it transmits today (Wikipedia says the transmitter was converted to a data centre).
- Donauturm, Vienna (1964): 252 m, the viewing platform at 150 m, the cafe and restaurant at 160 and 170 m (Wikipedia gives 161.2 and
  169.4 m for their floors; the Turm sites say 160 and 170), the shaft 181.95 m (Austria-Forum), 12 m across at its foot and
  6 m at 160 m, the foundation 31 m (ORF); the OSM way 46965660 is a 23.5 m ring (the base building). Broadcast: Radio
  Arabella Wien, Orange 94.0, 98.3 Superfly and Radio Stephansdom (Wikipedia), so four FM stations; its cellular antennas
  are not counted (no operators are named); no TV. The range (60 km) and antenna height (244 m) are design values.
  [attraction]: 10:00 to 22:00 every day (the tower's own pages through 365austria); the ticket (20 euros) and capacity are
  estimates.
- Kamzik TV Tower, Bratislava (1975): 194 m (OSM way 230944086 and Slovak Wikipedia; docs/LANDMARKS.md says about 195 and English
  Wikipedia 196), a reinforced concrete core about 7 m across, the head of platforms A to E (the restaurant "Veza" on
  platform E at about 70 m, the cafe on D, the viewing platform C closed since 1997), a steel structure and a UHF antenna
  tube above. Broadcast (Slovak Wikipedia): ten FM stations, four DVB-T2 multiplexes (DAB+ is not counted). Stylised: the
  head's size (22 m), the platforms' levels, the mast's section. No mobile operators are declared (none named).
- Avala Tower, Belgrade (rebuilt 2010): 204.68 m (OSM way 656543148 and Wikipedia), a reinforced concrete part of 136.65 m
  and a 68 m steel antenna structure, an equilateral triangle in plan on a tripod of three legs; the original's viewing
  gallery ran 102 to 135 m (Wikipedia). The OSM outline is 16.4 by 14.3 m (the tripod's feet; legs at 9 m radius), so the
  tower is centred on its footprint's bounds (centre_bounds). Broadcast (Wikipedia): FM (Radio Belgrade on three
  frequencies, Hit FM, Karolina: five stations) and three DVB-T2 multiplexes. Stylised or estimated: the legs' and shaft's
  sizes, the gallery's width, the mast's lattice. [attraction]: the hours, ticket and capacity are estimates.
  Stages (#1667): the first tower, built 1961 to 1965, 202.87 m (srbija.gov.rs), destroyed on 29 April 1999 (English
  Wikipedia), and today's, built after the same design and opened on 21 April 2010; both read 25 December 2026. They differ
  by the mast's 1.8 m, so avala_tower() draws either. The new tower cost about 13 million US dollars (trend.az); the first
  one's price and its broadcast are estimates.
- Gliwice Radio Tower, wooden: 111 or 112 m (the OSM way 89954086 and Wikipedia say 112; docs/LANDMARKS.md 111), four
  platforms at 40.4, 55.3, 80 and 109.7 m, the top platform 2.13 m square (Wikipedia), impregnated larch with brass joints.
  The base's width (8 m) and the bracing's layout are estimates (the OSM outline, 22 m square, is wider than the lattice and
  probably includes its foundations). Broadcast (Wikipedia): a low-power FM transmitter (Radio CCM, 93.4 MHz, 2 kW) and mobile
  transceivers (no count): one radio station. No [attraction]: no regular opening was found.
- Vitosha Mountain TV Tower (Kopitoto), Sofia, no. 26 (the entry means this tower, decided 8 December 2026; it was listed as
  a 206 m "Sofia TV Tower"). Read 8 December 2026: the OSM way 230625827 (man_made=tower, height=186, ele=1348, wikidata
  Q1407304), English, Bulgarian and German Wikipedia: 186 m, reinforced concrete, built 1985 to 1986 (the German article says
  1985, the Bulgarian 1986), architects Lyuben Popdonev and Stefan Tilev, on the Kopitoto outcrop of Vitosha at 1,348 m; a
  17-storey concrete shaft to 108 m, hexagonal at its foot with three sides drawn out so it is nearly triangular, two hexagonal
  baskets, one at the foot of the shaft and one at its top ("am Fusse des hexagonalen Turmschaftes und am oberen Ende"),
  four antenna platforms for radio-relay dishes in a ring between them, a steel antenna above, red and white; not open to the
  public (German Wikipedia, re-read 8 December 2026; the English and Bulgarian articles add nothing on the shape). The OSM outline is that hexagon: three long sides (apothems 6.56, 7.17 and 7.01 m from its area centroid,
  mean 6.91) and three short ones (8.44, 7.91 and 8.64 m, mean 8.33), drawn regular from those means; its centroid is the
  origin, and a short side faces 0.6 degrees (the six sides' normals, three ways round, averaged): the heading. The lower
  basket is drawn to that outline (the widest part at the ground), four storeys to 14 m. Estimates, in no source: the
  baskets' heights (0 to 14 m and 92 to 106 m) and the upper one's plan (0.95 of the outline), the shaft's width (0.6 of the
  outline above the lower basket to 0.5 under the top), the platforms' levels (40, 52, 64 and 76 m), the antenna's sections.
  Not drawn: the untagged building (OSM way 380714684, 1,776 m2) south-east of the tower and the disused lift station (way
  380714686) to its west, as no source ties them to the tower. Broadcast: the sources say it
  carries Sofia's radio and television but list nothing, so the counts (3 TV multiplexes, 10 FM stations) are estimates, and
  the ranges game values as for the other towers. [attraction] none.
- Kapellbruecke and the Wasserturm, Lucerne, no. 50. German Wikipedia (read 8 December 2026): the covered wooden footbridge,
  about 1365, 202.90 m long (204.70 m with its end roofs; about 75 m were taken off when the bank was filled in, 1833 to
  1838), 111 triangular paintings before the fire of 18 August 1993 (78 or 86 of them lost), reopened 14 April 1994; the
  Wasserturm, octagonal, 35 m high, slightly leaning, built after 1262, a prison, treasury and archive, rarely open (usually
  in summer). OSM: the bridge's outline (way 396669328, covered, wood, height=2.5, a gabled roof of tiles), its footway (way
  265741898, width=3), which bends twice (bearings 353.9, 53.9, 36.2 and 34.1 degrees from the south-west bank to the
  Kapellplatz, 200.5 m), and the tower's outline (way 35862663, height=35, roof:height=12, a pyramidal roof), whose west side
  touches the bridge. Drawn in real axes (+X east, +Z north, heading 0) from those outlines measured from 47.0515 N 8.3073 E,
  then mirrored (to_game_axes) and moved so the middle of its bounds is on the origin (finish, origin_at). Estimates: the
  walkway 4.0 m above the Reuss (the bridge's end is 12 steps above the Kapellplatz, OSM way 265741899), the roof 4.6 m wide
  (the outline's width) with its eaves 2.3 m and its ridge 3.6 m above the walkway, the side walls and posts, a triangular
  panel every 8 m (not 111), the tower's 23 m of wall under its 12 m
  roof, its plinth and windows. It stands on 27 yokes in the river (the city of Lucerne's notices on their upkeep, 2021, and the
  Luzerner Zeitung; English Wikipedia: 27 spans, 20 supports of wood and 8 of stone), drawn where photographs show them (KAP_STONE,
  KAP_TIMBER), and the same ones before the fire of 1993 and after it. It carries a footpath (core.footpath) along the footway's line, with its two bends. Its
  [clearance] keeps the Wasserturm solid (the box round its outline, 35 m) and the river under the deck open: the deck's
  underside follows the bent walkway ([x, z, underside] points, issue #591) at 2.85 m above the water (the yokes' cross beams,
  an estimate), 4.6 m wide, 4.75 m deep to the ridge; the pile yokes are not solids. [attraction]: free and always open, capacity and stay
  estimates.
  Stages (#1667; German Wikipedia and swissinfo.ch, read 25 December 2026): the bridge was last shortened, by a few metres at the
  right bank, about 1897 and 1898, and not since, so what stood until the fire of the night of 17 to 18 August 1993 shares
  today's model. The fire took the middle, about two thirds by one account; the two bridge heads and the Wasserturm were
  saved. That loss has a model of its own (kapell_real, burnt=True); where the standing ends stop is an estimate. Rebuilt for
  3.4 million Swiss francs and opened again on 14 April 1994.
- Grande Dixence Dam, Valais, no. 97. English Wikipedia (read 8 December 2026): a concrete gravity dam, 285 m high, the crest 700 m
  long and 15 m wide at 2,365 m above the sea, 200 m thick at the base, 6 million m3 of concrete, built 1950 to 1961,
  commissioned 1965; the Lac des Dix holds 400 million m3. The OSM way 26306915 (waterway=dam, height=285, concrete) outlines
  its footprint: points 8 to 17 are the crest along the upstream face (686 m, bending at its west end), the rest the foot of the
  downstream face and the abutments. Drawn in real axes about 46.0812 N 7.403 E (heading 0, +Z north, downstream), mirrored and
  moved to the middle of its bounds like the bridge above. Heights are above the sea (datum = "sea"): the crest at 2,365 m.
  The sections are cut every 10 m along the crest; at each the base width is the outline's depth along the normal into the
  valley, and the height follows from it with one slope for the downstream face, taken so the deepest section (196 m) is 285 m
  high (0.63 horizontal to 1 vertical: about the published 200 m base under 285 m). So the valley's profile comes from the
  outline, an inference, not a survey; the upstream face is drawn vertical, the crest 15 m wide with 1.1 m parapets (estimate:
  the model is 286.1 m to the parapets' top), and dark lift joints every 30 m of height on the downstream face (stylised).
  [attraction]: the crest walk and the information pavilion (OSM node 8923297655: 09:00 to 18:00, free) in summer; the capacity
  and the stay are estimates, and the winter closure is not modelled: the operator's visitor pages (visit-grande-dixence.ch, read 8 December 2026) say the
  access road closes for the winter and visits resume in early June, but [attraction] has no season key, so it stays daily.

Landmarks that carry traffic declare their decks ([deck-*], docs/ASSETS.md) and [clearance]; heights are above the ground at
the model's origin (the river), not above the sea (no `datum = "sea"`): the Budapest, Prague and Bratislava sites are 96, 177
and 130 m up, which a model standing on the real terrain does not need to repeat. The Kapellbruecke's [clearance] follows its bent
walkway (see above); the Grande Dixence Dam, which carries no traffic, is the one model on the sea datum.

The transmitters' services follow landmarks_spain.py: ranges are game-design values for open ground that the game cuts to the
radio horizon, and the antenna heights are the mast's tops less a few metres. Aviation obstruction lights ([lights] beacon)
are placed on the towers as in the Spanish pack; none was verified on site.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north: the Parliament's river front (96), the
Chain Bridge's axis from Buda to Pest (73.9), the Charles Bridge's axis to the Old Town (103), Most SNP's axis to Petrzalka
(178.1), the castle's long axis to the east (70.8; its cathedral's choir, 69.4), St Stephen's west front (305), the palace's front on Marszalkowska (249.9);
the round or three-fold towers and the Gliwice lattice face north, except the Vitosha tower (0.6, a short side of its outline);
the Kapellbruecke and the Grande Dixence Dam are drawn in real axes, heading 0.

X mirror: the game negates glTF's X (docs/ASSETS.md). The Parliament, the two bridges, Most SNP, the palace and every tower
are symmetric about their centre line (the towers about their axis), which is why no mirror was needed. The Vitosha tower's
plan is symmetric about its Z axis (a short side on +Z), so it needs no mirror either. St Stephen's, the castle, the
Kapellbruecke and the Grande Dixence Dam are drawn in real axes (+X a right angle clockwise from +Z) and mirrored by to_game_axes, as landmarks_spain.py does.
Each model was looked at from at least three sides in a WebGL view with X mirrored.

Original work, MIT like the rest of the repository. Writes
Assets/StreamingAssets/Packages/core.landmarks-central-europe/ the same way as europe_city.py: true 1:1 metric scale, the same
bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import Kit, coord, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-central-europe"
PACK = dict(
    name="Central European landmarks",
    description="Unique landmarks of Czechia, Hungary, Slovakia, Austria, Poland, Serbia, Bulgaria and Switzerland at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Central Europe, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
    sites={},       # works of several buildings (landmark_blueprints.py)
    stages={},      # landmarks that changed over time
)

# Extra asset.toml tables per asset id (after [lights]) and the lights themselves.
LIGHTS = {}
EXTRA = {}

SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes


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


def attraction(asset_id, kind, capacity, open_h, close_h, days, ticket, stay, outdoor=False, none=False, note=None, points=None):
    """The [attraction] table (docs/ASSETS.md, Roles); `none` for a landmark closed to visitors."""
    lines = ([f"# {note}"] if note else []) + ["[attraction]"]
    if none:
        lines.append("none = true")
    else:
        lines += [f'kind = "{kind}"', f'points = {points or chr(34) + "auto" + chr(34)}', f"capacity = {capacity}", f"open = {num(open_h)}", f"close = {num(close_h)}",
                  f'days = "{days}"']
        if ticket:
            lines.append(f"ticket = {num(ticket)}")
        lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}"]
    lines.append("")
    EXTRA[asset_id] = EXTRA.get(asset_id, "") + "\n".join(lines) + "\n"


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


def clearance_table(solids, deck, half_width, depth, x=0.0):
    return "\n".join(["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}",
                      f"deck_half_width_m = {num(half_width)}", f"deck_x = {num(x)}", f"deck_depth_m = {num(depth)}", ""]) + "\n"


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


def lamp(light_id, m, x, y, z, h=6.0):
    """A street lamp: a post, a warm head and its light."""
    m.box("steel", x - 0.1, x + 0.1, y, y + h, z - 0.1, z + 0.1)
    m.box("light_warm", x - 0.3, x + 0.3, y + h, y + h + 0.5, z - 0.3, z + 0.3)
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y + h + 0.25, 2), round(z, 2) + 0.0))


def ring_prism(m, mat, cx, cz, r, y0, y1, seg):
    m.frustum(mat, cx, cz, r, r, y0, y1, seg=seg)


def spire(m, mat, cx, cz, r, y0, y1, seg=8, steps=1):
    """A cone from y0 to y1, in `steps` stacked frusta so it reads concave."""
    for k in range(steps):
        a = y0 + (y1 - y0) * k / steps
        b = y0 + (y1 - y0) * (k + 1) / steps
        ra = r * (1 - k / steps) ** 1.6
        rb = r * (1 - (k + 1) / steps) ** 1.6 if k + 1 < steps else 0.0
        m.frustum(mat, cx, cz, ra, rb, a, b, seg=seg)


def centre_bounds(m, light_id):
    """Moves the model (and its lights) across the ground so the middle of its bounds is on the origin."""
    lo, hi = m.bounds()
    dx, dz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - dx, 4) + 0.0, y, round(z - dz, 4) + 0.0) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x - dx, 2) + 0.0, y, round(z - dz, 2) + 0.0) for k, x, y, z in pts]


# Real places (OpenStreetMap geometry, read on 6 December 2026; see the docstring): the middle of the outline's smallest
# enclosing rectangle, and the heading from its axis.
PARL_LAT, PARL_LON, PARL_HEADING = 47.5070732, 19.0459223, 96.0
CHAIN_LAT, CHAIN_LON, CHAIN_HEADING = 47.4987173, 19.0423323, 73.9
CHARLES_LAT, CHARLES_LON, CHARLES_HEADING = 50.0865874, 14.4105344, 103.0
ZIZ_LAT, ZIZ_LON, ZIZ_OSM = 50.0810184, 14.4510579, "node/2060618801"
DONAU_LAT, DONAU_LON = 48.2402478, 16.4100567
KAMZIK_LAT, KAMZIK_LON, KAMZIK_OSM = 48.1825739, 17.0947305, "way/230944086"
STE_OSM = (48.2084619, 16.3731915)
AVALA_LAT, AVALA_LON, AVALA_OSM = 44.6961778, 20.5144512, "way/656543148"
GLI_LAT, GLI_LON, GLI_OSM = 50.3133397, 18.6887633, "way/89954086"


# =============================================================================
# Hungarian Parliament Building, Budapest
# =============================================================================

PARLIAMENT_ID = "hungarian-parliament-building"
PARL_HALF, PARL_DEPTH = 133.0, 59.3          # half the long side (266 m, OSM 265.8) and half the depth (118.6 m)


def pinnacle(m, x, z, y, h, r=0.9, mat="trim_white"):
    m.frustum(mat, x, z, r, 0.0, y, y + h, seg=4)


@landmark(
    PARLIAMENT_ID, "Hungarian Parliament Building",
    "Imre Steindl's Gothic Revival parliament on the Pest bank of the Danube, finished in 1904: 268 m long, 96 m high under a "
    "sixteen-sided central dome, with 691 rooms round ten courtyards. The model is a stylised mass in the building's real "
    "footprint, facing the river: long wings, a domed hall, two chambers, four corner towers and a forest of pinnacles. "
    "Open to visitors on guided tours.",
    "Országház",
    dict(latitude=PARL_LAT, longitude=PARL_LON, heading_deg=PARL_HEADING, osm="relation/3199085"),
    storeys=6, jobs=500, basement_levels=1, depth_m=8.0)
def parliament(m):
    hw = PARL_HALF
    wall, roof = "concrete_light", "slate"
    # The front (river) and back blocks, the whole length, with a steep roof and pinnacles on the ridge.
    for side in (1, -1):
        z0, z1 = sorted((side * 22.0, side * 57.0))
        m.box(wall, -hw, hw, 0.0, 22.0, z0, z1)
        m.gable_roof(roof, -hw - 0.5, hw + 0.5, z0 - 0.6, z1 + 0.6, 22.0, 10.0, along="x")
        for x in range(-126, 127, 14):
            pinnacle(m, x, side * 39.5, 32.0, 7.0)
            pinnacle(m, x, side * 57.2, 22.0, 6.0, 0.7)
    # Two rows of windows and the buttress shafts on the river front.
    for x in range(-129, 130, 4):
        for y in (4.0, 11.0):
            m.box("window", x - 0.7, x + 0.7, y, y + 4.5, 57.0, 57.25)
        if x % 8 == 3 or x % 8 == -5:
            m.box("trim_white", x + 1.7, x + 2.3, 0.0, 22.0, 57.0, 57.7)
    # The end pavilions across the full depth, higher and steeper.
    for s in (1, -1):
        x0, x1 = sorted((s * 111.0, s * hw))
        m.box(wall, x0, x1, 0.0, 26.0, -57.0, 57.0)
        m.gable_roof(roof, x0 - 0.6, x1 + 0.6, -57.6, 57.6, 26.0, 13.0, along="z")
        for z in (-48, -24, 0, 24, 48):
            pinnacle(m, (x0 + x1) / 2, z, 39.0, 7.0)
    # The two chambers inside the courts, with steep roofs, and the corridors that join them to the dome hall.
    for s in (1, -1):
        x0, x1 = sorted((s * 52.0, s * 90.0))
        m.box(wall, x0, x1, 0.0, 30.0, -21.0, 21.0)
        m.gable_roof(roof, x0 - 0.5, x1 + 0.5, -21.5, 21.5, 30.0, 17.0, along="z")
        for z in (-18, -9, 0, 9, 18):
            pinnacle(m, (x0 + x1) / 2, z, 47.0, 6.0, 0.8)
        x0, x1 = sorted((s * 26.0, s * 52.0))
        m.box(wall, x0, x1, 0.0, 15.0, -8.0, 8.0)
        m.box(roof, x0, x1, 15.0, 15.6, -8.6, 8.6)
        x0, x1 = sorted((s * 90.0, s * 111.0))
        m.box(wall, x0, x1, 0.0, 15.0, -8.0, 8.0)
        m.box(roof, x0, x1, 15.0, 15.6, -8.6, 8.6)
    # The domed central hall, straight through from river to the back.
    m.box(wall, -26.0, 26.0, 0.0, 26.0, -57.0, 57.0)
    m.box(roof, -26.5, 26.5, 26.0, 26.6, -57.5, 57.5)
    m.box("trim_white", -24.0, 24.0, 0.0, 6.0, 57.0, 61.0)                   # the stair to the main entrance
    m.box("trim_white", -20.0, 20.0, 6.0, 8.0, 57.0, 59.0)
    for k in range(3):
        m.box("trim_white", -24.0 + 2 * k, 24.0 - 2 * k, 2.0 * k, 2.0 * k + 2.0, 57.0, 61.0 - 1.5 * k)
    m.gable_roof("trim_white", -12.0, 12.0, 45.0, 57.5, 22.0, 14.0, along="x")  # the river gable over the entrance
    drum = 15.5
    m.frustum(wall, 0, 0, drum, drum, 26.0, 56.0, seg=16)                       # the sixteen-sided drum
    for k in range(16):
        a = 2 * math.pi * (k + 0.5) / 16
        m.beam("trim_white", (drum * math.cos(a), 26.0, drum * math.sin(a)), (drum * math.cos(a), 58.0, drum * math.sin(a)), 1.2)
        pinnacle(m, drum * math.cos(a), drum * math.sin(a), 58.0, 7.0, 0.9)
    m.frustum("window", 0, 0, drum + 0.1, drum + 0.1, 40.0, 50.0, seg=16)
    m.frustum("trim_white", 0, 0, drum + 0.6, drum + 0.6, 56.0, 58.0, seg=16)
    rings = [(15.0, 58.0), (14.0, 63.0), (12.2, 68.0), (9.8, 73.0), (7.2, 78.0), (4.6, 83.0), (3.0, 87.0)]
    for (r0, y0), (r1, y1) in zip(rings, rings[1:]):
        m.frustum("zinc", 0, 0, r0, r1, y0, y1, seg=16)
    m.frustum("trim_white", 0, 0, 3.0, 2.2, 87.0, 90.0, seg=16)
    m.frustum("steel", 0, 0, 2.2, 0.0, 90.0, 96.0, seg=8)
    # Four tall corner towers with their spires, and two more at the river gable.
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * 124.0, sz * 51.0
            m.frustum(wall, x, z, 5.5, 4.8, 26.0, 42.0, seg=8)
            spire(m, "slate", x, z, 5.2, 42.0, 66.0, seg=8, steps=4)
    for s in (-1, 1):
        x, z = s * 40.0, 57.0
        m.frustum(wall, x, z, 4.0, 3.6, 22.0, 40.0, seg=8)
        spire(m, "slate", x, z, 4.0, 40.0, 56.0, seg=8, steps=3)


EXTRA[PARLIAMENT_ID] = ""


# =============================================================================
# Széchenyi Chain Bridge, Budapest
# =============================================================================

CHAIN_ID = "szechenyi-chain-bridge"
CHAIN_1849_ID = "szechenyi-chain-bridge-1849"
CH_LEN, CH_MAIN = 375.0, 202.0            # Wikipedia: total and main span
CH_HALF = CH_LEN / 2
CH_P = CH_MAIN / 2                        # the pylons stand 101 m either side of the middle
CH_DECK = 9.0                             # the roadway's level above the river (estimate)
CH_WIDTH = 14.8                           # Wikipedia
CH_PYLON_TOP = 48.0                       # estimate (memory: about 48 m above the river)
CH_CHAIN_X = 7.6                          # the chain planes, just outside the roadway
CH_SAG = 20.0                             # how far the main chains hang at mid-span, from the pylon tops (estimate)


def chain_y(z):
    """The main chains' height above the river, a parabola between the pylon tops (top chain)."""
    top = CH_PYLON_TOP - 6.0
    low = CH_DECK + 3.0
    if abs(z) <= CH_P:
        return low + (top - low) * (z / CH_P) ** 2
    # the side spans run straight down to the anchorages at the deck's level
    t = (abs(z) - CH_P) / (CH_HALF - CH_P - 6.0)
    return top + (CH_DECK + 2.0 - top) * min(1.0, t)


@landmark(
    CHAIN_ID, "Szechenyi Chain Bridge",
    "Budapest's oldest bridge over the Danube, opened in 1849 (William Tierney Clark, Adam Clark): 375 m with a 202 m main "
    "span hung from iron chains between two stone gate pylons, joining Buda and Pest, with a stone lion at each corner. "
    "A two-lane road with a footway each side.",
    "Szechenyi lanchid",
    dict(latitude=CHAIN_LAT, longitude=CHAIN_LON, heading_deg=CHAIN_HEADING, osm="way/172699280"),
    structure=dict(road_speed_kmh=30),
    storeys=1, jobs=0, basement_levels=0, depth_m=10.0)
def chain_bridge(m):
    chain_bridge_of(m, CHAIN_ID)


@landmark(
    CHAIN_1849_ID, "Szechenyi Chain Bridge (1849)",
    "The first permanent bridge between Buda and Pest as William Tierney Clark designed it and Adam Clark built it, opened on 20 "
    "November 1849: iron chains between two stone gate pylons, a hanger every 1.8 m, and a light deck paved with wood blocks and "
    "stiffened only by its railings of crossed timbers. All its iron was replaced in 1914 and 1915; the pylons and the lions stayed.",
    "Szechenyi lanchid",
    dict(latitude=CHAIN_LAT, longitude=CHAIN_LON, heading_deg=CHAIN_HEADING, osm="way/172699280"),
    structure=dict(road_speed_kmh=30),
    storeys=1, jobs=0, basement_levels=0, depth_m=10.0)
def chain_bridge_1849(m):
    chain_bridge_of(m, CHAIN_1849_ID, first=True)


def chain_bridge_of(m, light_id, first=False):
    """The bridge since 1915, with its steel stiffening girders; first: the one of 1849 on the same piers and pylons."""
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    hw = CH_WIDTH / 2
    if first:
        chain_deck_1849(m, hw)
        chain_masonry(m, hw, CHAIN_1849_UNDER)
        chain_iron_1849(m)
        chain_lamps(m, light_id, hw, 50.0)
        return
    # The deck: a plate girder and the roadway with a footway each side, as long as the bridge.
    m.box("iron", -hw, hw, CH_DECK - 1.8, CH_DECK - 0.4, -CH_HALF, CH_HALF)
    m.box("asphalt", -4.4, 4.4, CH_DECK - 0.4, CH_DECK, -CH_HALF, CH_HALF)
    for s in (-1, 1):
        m.box("paving", *sorted((s * 4.4, s * hw)), CH_DECK - 0.4, CH_DECK + 0.1, -CH_HALF, CH_HALF)
        m.box("iron", *sorted((s * (hw - 0.1), s * (hw + 0.15))), CH_DECK + 0.1, CH_DECK + 1.2, -CH_HALF, CH_HALF)
    chain_masonry(m, hw, CHAIN_UNDER)
    # Chains (two on each side, one over the other) and hangers.
    def chain(z0, z1, dy):
        for sx in (-1, 1):
            x = sx * CH_CHAIN_X
            a, b = chain_y(z0) + dy, chain_y(z1) + dy
            m.beam("iron", (x, a, z0), (x, b, z1), 0.55)

    zs = [-CH_P + CH_MAIN * k / 24 for k in range(25)]
    for dy in (0.0, 1.1):
        for z0, z1 in zip(zs, zs[1:]):
            chain(z0, z1, dy)
        for s in (-1, 1):
            za, zb = s * CH_P, s * (CH_HALF - 6.0)
            chain(za, zb, dy)
    for sx in (-1, 1):
        for sz in (-1, 1):
            chain_anchor(m, sx, sz)
        for k in range(-47, 48):
            z = k * 4.0
            if abs(z) < CH_P - 2.0 or CH_P + 2.0 < abs(z) < CH_HALF - 8.0:
                if abs(z) > CH_P + 2.0 and abs(z) < CH_P + 6.0:
                    continue
                m.box("iron", sx * CH_CHAIN_X - 0.07, sx * CH_CHAIN_X + 0.07, CH_DECK + 0.1, chain_y(z), z - 0.07, z + 0.07)
    chain_lamps(m, light_id, hw, 25.0)


def chain_anchor(m, sx, sz):
    m.box("concrete", sx * CH_CHAIN_X - 1.0, sx * CH_CHAIN_X + 1.0, 0.0, CH_DECK + 2.4, sz * (CH_HALF - 6.0) - 1.0, sz * (CH_HALF - 6.0) + 1.0)


def chain_lamps(m, light_id, hw, step):
    """Lamps on the parapet, every `step` metres."""
    n = int(175.0 / step)
    for k in range(-n, n + 1):
        for sx in (-1, 1):
            lamp(light_id, m, sx * (hw + 0.0), CH_DECK + 1.2, k * step, 4.5)


def chain_deck_1849(m, hw):
    """The first deck: shallow iron cross beams, a roadway of wood blocks, and railings of crossed timbers, which were all that
    spread a load between the hangers."""
    m.box("iron", -hw, hw, CH_DECK - 0.7, CH_DECK - 0.4, -CH_HALF, CH_HALF)
    m.box("timber_dark", -4.4, 4.4, CH_DECK - 0.4, CH_DECK, -CH_HALF, CH_HALF)
    n = int(CH_HALF / 3.6)
    for k in range(-n, n + 1):
        m.box("iron", -hw, hw, CH_DECK - 1.0, CH_DECK - 0.7, k * 3.6 - 0.12, k * 3.6 + 0.12)
    for s in (-1, 1):
        m.box("timber", *sorted((s * 4.4, s * hw)), CH_DECK - 0.4, CH_DECK + 0.1, -CH_HALF, CH_HALF)
        x, y0, y1 = s * (hw - 0.1), CH_DECK + 0.1, CH_DECK + 1.75
        for a, b in ((-CH_HALF, -CH_P - 3.4), (-CH_P + 3.4, CH_P - 3.4), (CH_P + 3.4, CH_HALF)):
            for y in (y0 + 0.1, y1):
                m.box("timber", x - 0.13, x + 0.13, y - 0.1, y + 0.1, a, b)
            bays = round((b - a) / 3.6)
            for i in range(bays):
                za, zb = a + 0.1 + (b - a - 0.2) * i / bays, a + 0.1 + (b - a - 0.2) * (i + 1) / bays
                m.beam("timber", (x, y0, za), (x, y1, zb), 0.17)
                m.beam("timber", (x, y1, za), (x, y0, zb), 0.17)
                m.box("timber", x - 0.1, x + 0.1, y0, y1, zb - 0.1, zb + 0.1)


def chain_iron_1849(m):
    """The first chains, two thirds of today's depth, and their hangers every 1.8 m."""
    ends = CH_HALF - 6.0
    runs = [[-CH_P + CH_MAIN * k / 24 for k in range(25)], [CH_P, ends], [-CH_P, -ends]]
    for sx in (-1, 1):
        x = sx * CH_CHAIN_X
        for dy in (0.0, 0.8):
            for zs in runs:
                for z0, z1 in zip(zs, zs[1:]):
                    m.beam("iron", (x, chain_y(z0) + dy, z0), (x, chain_y(z1) + dy, z1), 0.38)
        for sz in (-1, 1):
            chain_anchor(m, sx, sz)
        for k in range(-100, 101):
            z = k * 1.8
            if abs(z) < CH_P - 3.6 or CH_P + 3.6 < abs(z) < CH_HALF - 8.0:
                top = chain_y(z)
                q = [(x + a, y, z + b) for y in (CH_DECK - 0.6, top) for a, b in ((-0.06, -0.05), (0.06, -0.05), (0.0, 0.07))]
                m.solid("iron", q, [(0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])


def chain_masonry(m, hw, under):
    """What has stood since 1849 (the lions since 1852): abutments, piers and pylons; under: the deck's underside."""
    # The abutments, a stone block each end, and the stone lions on their pedestals.
    for sz in (-1, 1):
        zc = sz * (CH_HALF - 5.0)
        m.box("concrete", -hw - 1.5, hw + 1.5, 0.0, under, zc - 5.0, zc + 5.0)
        for sx in (-1, 1):
            x, z = sx * (hw + 1.2), sz * (CH_HALF - 2.0)
            m.box("concrete_light", x - 1.3, x + 1.3, 0.0, CH_DECK + 1.0, z - 1.3, z + 1.3)
            lion_z = z
            m.box("concrete_dark", x - 0.8, x + 0.8, CH_DECK + 1.0, CH_DECK + 2.0, lion_z - 1.3, lion_z + 1.3)
            m.box("concrete_dark", x - 0.65, x + 0.65, CH_DECK + 2.0, CH_DECK + 3.0, lion_z - 0.4, lion_z + 0.6)
    # Piers in the river and the two gate pylons: two stone legs round the roadway and a lintel with a cornice.
    for sz in (-1, 1):
        zc = sz * CH_P
        m.box("concrete", -hw - 1.0, hw + 1.0, 0.0, under, zc - 4.5, zc + 4.5)
        for sx in (-1, 1):
            lo, hi = sorted((sx * 3.4, sx * (hw + 0.5)))
            m.box("concrete_light", lo, hi, CH_DECK - 1.8, CH_PYLON_TOP - 10.0, zc - 3.4, zc + 3.4)
        m.box("concrete_light", -hw - 0.5, hw + 0.5, CH_DECK + 9.0, CH_PYLON_TOP - 10.0, zc - 3.4, zc + 3.4)
        m.box("concrete_light", -hw - 0.8, hw + 0.8, CH_PYLON_TOP - 10.0, CH_PYLON_TOP - 7.5, zc - 4.0, zc + 4.0)
        m.box("concrete_light", -hw - 0.3, hw + 0.3, CH_PYLON_TOP - 7.5, CH_PYLON_TOP - 1.5, zc - 3.0, zc + 3.0)
        m.box("concrete_dark", -hw - 0.9, hw + 0.9, CH_PYLON_TOP - 1.5, CH_PYLON_TOP, zc - 3.8, zc + 3.8)
        # the arch's soffit: a slab over the roadway opening
        m.box("concrete", -3.4, 3.4, CH_DECK + 7.5, CH_DECK + 9.0, zc - 3.4, zc + 3.4)


CHAIN_UNDER = CH_DECK - 1.8
CHAIN_1849_UNDER = CH_DECK - 1.0
for chain_id, chain_under in ((CHAIN_ID, CHAIN_UNDER), (CHAIN_1849_ID, CHAIN_1849_UNDER)):
    EXTRA[chain_id] = (
        deck_table("road", [(0.0, CH_DECK, -CH_HALF), (0.0, CH_DECK, CH_HALF)], network="road", preset="core.local-street", lanes=[1, 1], lane_width_m=3.5)
        + "\n" + clearance_table([(0.0, -CH_P, 8.8, 4.5, CH_PYLON_TOP), (0.0, CH_P, 8.8, 4.5, CH_PYLON_TOP)],
                                 [(-CH_HALF, chain_under), (CH_HALF, chain_under)], CH_WIDTH / 2, 11.0))
PACK["stages"][CHAIN_ID] = {
    "upgrade": 75,                                       # new girders and a quarter of the chains on the old piers
    "earlier": [
        {"id": CHAIN_1849_ID, "pieces": [CHAIN_1849_ID], "since": "1849-11", "price": 110},
        {"id": "szechenyi-chain-bridge-1915", "pieces": [CHAIN_ID], "since": "1915-11", "until": "1945-01", "price": 120, "upgrade": 60,
         "name": "Szechenyi Chain Bridge (1915)",
         "description": "The Chain Bridge with its new steel, opened on 27 November 1915: heavier chains, fewer hangers and girders that keep "
                        "the deck stiff, between the stone pylons of 1849. It was blown up on 18 January 1945 and opened again in this "
                        "form in 1949."}]}


# =============================================================================
# Charles Bridge, Prague
# =============================================================================

CHARLES_ID = "charles-bridge"
CB_LEN, CB_W = 516.0, 9.5                  # Wikipedia: 515.8 m long, 9.5 m wide (nearly 10)
CB_DECK = 13.5                             # roadway above the river: the 13 m of clearance under the bridge, plus the arch's crown (estimate)
CB_SPRING = 4.0                            # the arches spring from here (estimate)
CB_PIER = 9.0                              # a pier's width along the bridge (estimate; the ice-breakers make them wider)
CB_ARCHES = 16


def cb_layout():
    """Arch spans and pier positions along z (west, Lesser Town, at negative z). The 16 arches
    run 16.6 to 23.4 m wide (memory, approximate), the widest in the middle, 15 piers between them."""
    raw = [16.6 + (23.4 - 16.6) * math.sin(math.pi * (i + 0.5) / CB_ARCHES) for i in range(CB_ARCHES)]
    abut = 12.0                                              # each end carries a short solid stretch before the first arch
    scale = (CB_LEN - 2 * abut - (CB_ARCHES - 1) * CB_PIER) / sum(raw)
    spans = [r * scale for r in raw]
    z = -CB_LEN / 2 + abut
    arches = []
    for s in spans:
        arches.append((z, z + s))
        z += s + CB_PIER
    return arches


def cb_arch_y(a, b, z):
    """The vault's soffit: a segmental arch between its springings."""
    c, hw = (a + b) / 2, (b - a) / 2
    rise = 0.26 * (b - a)                                    # a shallow segmental arch: rise about a quarter of the span
    return CB_SPRING + rise * (1 - ((z - c) / hw) ** 2)


@landmark(
    CHARLES_ID, "Charles Bridge",
    "Prague's medieval stone bridge over the Vltava, begun by Charles IV in 1357 and finished about 1402 (Peter Parler): 516 m "
    "long and nearly 10 m wide on 16 arches, with the Old Town Bridge Tower at the east end and the two Lesser Town towers at the "
    "west, and 30 Baroque statues along its parapets. Pedestrians only.",
    "Karluv most",
    dict(latitude=CHARLES_LAT, longitude=CHARLES_LON, heading_deg=CHARLES_HEADING, osm="way/119016167"),
    storeys=1, jobs=0, basement_levels=0, depth_m=10.0)
def charles_bridge(m):
    hw = CB_W / 2
    arches = cb_layout()
    half = CB_LEN / 2
    # The solid ends, the piers up to the springings, and the spandrels: slices of masonry over each vault.
    m.box("concrete", -hw, hw, 0.0, CB_DECK - 0.6, -half + 6.0, arches[0][0])
    m.box("concrete", -hw, hw, 0.0, CB_DECK - 0.6, arches[-1][1], half - 6.0)
    for (a0, b0), (a1, b1) in zip(arches, arches[1:]):
        m.box("concrete", -hw, hw, 0.0, CB_DECK - 0.6, b0, a1)
        # the ice-breaker upstream and downstream: a pointed prow
        for s in (-1, 1):
            xc = s * hw
            m.solid("concrete_dark", [(xc, 0.0, b0), (xc, 0.0, a1), (xc + s * 3.0, 0.0, (b0 + a1) / 2), (xc, CB_SPRING + 3.5, b0),
                                     (xc, CB_SPRING + 3.5, a1), (xc + s * 3.0, CB_SPRING + 3.0, (b0 + a1) / 2)],
                    [(0, 1, 2), (3, 4, 5), (0, 2, 5, 3), (1, 2, 5, 4), (0, 1, 4, 3)])
    for a, b in arches:
        n = max(6, int((b - a) / 1.8))
        for k in range(n):
            za, zb = a + (b - a) * k / n, a + (b - a) * (k + 1) / n
            ym = max(cb_arch_y(a, b, za), cb_arch_y(a, b, zb))      # above the higher end of the slice, so the vault stays open
            m.box("concrete", -hw, hw, ym, CB_DECK - 0.6, za, zb)
    # The roadway, paved, and the parapets.
    m.box("paving", -hw + 0.5, hw - 0.5, CB_DECK - 0.6, CB_DECK, -half, half)
    for s in (-1, 1):
        m.box("concrete_light", *sorted((s * (hw - 0.5), s * hw)), CB_DECK - 0.6, CB_DECK + 1.0, -half + 4.0, half - 4.0)
        # 15 statues along each parapet (30 in all): a pedestal and a figure
        for k in range(15):
            z = -half + 40.0 + k * ((CB_LEN - 80.0) / 14)
            x = s * (hw - 0.25)
            m.box("concrete_dark", x - 0.7, x + 0.7, CB_DECK + 1.0, CB_DECK + 3.2, z - 0.7, z + 0.7)
            m.frustum("bark_plane" if k % 2 else "concrete_dark", x, z, 0.5, 0.3, CB_DECK + 3.2, CB_DECK + 5.2, seg=6)
            m.ellipsoid("bark_plane", x, CB_DECK + 5.5, z, 0.3, 0.35, 0.3, seg=6, rings=3)
    # The Old Town Bridge Tower at the east end: a Gothic gate with a steep roof and four corner turrets, a passage through it.
    zt = half - 12.0
    m.box("concrete_light", -7.5, -2.9, CB_DECK - 0.6, 29.0, zt - 6.0, zt + 6.0)
    m.box("concrete_light", 2.9, 7.5, CB_DECK - 0.6, 29.0, zt - 6.0, zt + 6.0)
    m.box("concrete_light", -7.5, 7.5, CB_DECK + 6.0, 29.0, zt - 6.0, zt + 6.0)
    m.box("concrete_light", -7.9, 7.9, 29.0, 31.0, zt - 6.4, zt + 6.4)
    m.box("concrete_light", -6.0, 6.0, 31.0, 35.0, zt - 4.6, zt + 4.6)
    m.gable_roof("slate", -6.4, 6.4, zt - 5.0, zt + 5.0, 35.0, 12.0, along="x")
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * 6.0, zt + sz * 4.6
            m.frustum("concrete_light", x, z, 1.1, 1.1, 31.0, 37.0, seg=6)
            m.frustum("slate", x, z, 1.5, 0.0, 37.0, 44.0, seg=6)
    # The Lesser Town end: the lower Judith Tower and the taller Lesser Town Bridge Tower, as gates.
    for zc, h, hroof, wd in ((-half + 8.0, 19.0, 7.0, 5.0), (-half + 24.0, 33.5, 10.0, 6.0)):
        m.box("concrete_light", -7.0, -2.9, CB_DECK - 0.6, h, zc - wd, zc + wd)
        m.box("concrete_light", 2.9, 7.0, CB_DECK - 0.6, h, zc - wd, zc + wd)
        m.box("concrete_light", -7.0, 7.0, CB_DECK + 6.0, h, zc - wd, zc + wd)
        m.gable_roof("slate", -7.4, 7.4, zc - wd - 0.4, zc + wd + 0.4, h, hroof, along="x")


EXTRA[CHARLES_ID] = (
    deck_table("path", [(0.0, CB_DECK, -CB_LEN / 2 + 1.0), (0.0, CB_DECK, CB_LEN / 2 - 1.0)], network="path", preset="core.footpath")
    + "\n" + clearance_table(
        [(0.0, (b0 + a1) / 2, CB_W / 2 + 1.0, CB_PIER / 2, CB_DECK - 0.6) for (a0, b0), (a1, b1) in zip(cb_layout(), cb_layout()[1:])]
        + [(0.0, CB_LEN / 2 - 12.0, 8.0, 6.0, 47.0), (0.0, -CB_LEN / 2 + 8.0, 7.5, 5.0, 26.0), (0.0, -CB_LEN / 2 + 24.0, 7.5, 6.0, 43.5)],
        [(-CB_LEN / 2 + 6.0, CB_DECK - 0.6), (CB_LEN / 2 - 6.0, CB_DECK - 0.6)], CB_W / 2, 3.0))


# =============================================================================
# Žižkov Television Tower, Prague
# =============================================================================

ZIZKOV_ID = "zizkov-television-tower"
ZIZ_H = 216.0
ZIZ_R = 7.5                       # the three tubes stand on a circle of this radius (estimate)


@landmark(
    ZIZKOV_ID, "Zizkov Television Tower",
    "Prague's television tower on the Mahlerovy sady hill (Vaclav Aulik and Alois Bubak, 1992): three steel tubes with a double "
    "wall carry nine pods and a mast, 216 m to the tip. Three of the pods hold an observatory at 93 m, with three cabins; "
    "lower ones hold a restaurant and a bar, and a hotel room. Ten crawling babies by David Cerny climb the tubes. "
    "Open every day to late at night.",
    "Zizkovska televizni vez",
    dict(latitude=ZIZ_LAT, longitude=ZIZ_LON, heading_deg=0.0, osm=ZIZ_OSM),
    storeys=9, jobs=40, basement_levels=1, depth_m=8.0)
def zizkov(m):
    lights = LIGHTS.setdefault(ZIZKOV_ID, [])
    lights.clear()
    # The base building, the machine hall at the foot of the tubes.
    m.frustum("concrete_dark", 0, 0, 14.0, 14.0, 0.0, 7.0, seg=12)
    m.frustum("concrete", 0, 0, 14.4, 14.4, 7.0, 7.6, seg=12)
    tubes = []
    for i in range(3):
        a = 2 * math.pi * i / 3 + math.pi / 2
        tubes.append((ZIZ_R * math.cos(a), ZIZ_R * math.sin(a), a))
    for x, z, a in tubes:
        m.frustum("concrete", x, z, 1.9, 1.7, 0.0, 112.0, seg=10)
        # a pod of each of the three levels: the lower (63 to 70 m: restaurant, bar and the hotel room), the observatory
        # (89 to 97 m) and the equipment pod (110 to 117 m, closed to the public)
        for y0, y1, r in ((62.5, 70.5, 3.6), (89.0, 97.0, 3.8), (110.0, 116.5, 3.0)):
            m.ellipsoid("paint_silver", x, (y0 + y1) / 2, z, r, (y1 - y0) / 2, r * 1.5, seg=10, rings=4)
            m.frustum("glass", x, z, r * 1.01, r * 1.01, y0 + (y1 - y0) * 0.38, y0 + (y1 - y0) * 0.62, seg=10, rz0=r * 1.52, rz1=r * 1.52)
    # The ten babies of David Cerny, three or four to a tube.
    for k in range(10):
        x, z, a = tubes[k % 3]
        y = 24.0 + (k // 3) * 11.0 + (k % 3) * 2.0
        m.box("bark_birch", x + 1.5 * math.cos(a) - 0.9, x + 1.5 * math.cos(a) + 0.9, y, y + 1.0, z + 1.5 * math.sin(a) - 0.9, z + 1.5 * math.sin(a) + 0.9)
    # Above the tubes: braces join the tubes at 110 m, the transmitter shaft rises from the middle.
    for k in range(3):
        for j in range(3):
            if k != j:
                m.beam("steel", (tubes[k][0], 110.5, tubes[k][1]), (tubes[j][0], 110.5, tubes[j][1]), 0.8)
    m.frustum("concrete", 0, 0, 3.0, 2.6, 112.0, 142.0, seg=10)
    m.frustum("concrete_dark", 0, 0, 4.5, 4.5, 138.0, 142.0, seg=10)
    m.frustum("steel", 0, 0, 2.4, 1.6, 142.0, 176.0, seg=8)
    banded(m, 0, 0, 176.0, 206.0, 1.3, 6, seg=8)
    m.frustum("steel", 0, 0, 0.8, 0.0, 206.0, ZIZ_H, seg=6)
    dishes(m, 150.0, 3.2, 3, 2.4)
    for y in (142.0, 176.0, 206.0):
        beacon(ZIZKOV_ID, m, 0.0, y, 1.2)


attraction(ZIZKOV_ID, "landmark", 600, 9, 24, "daily", 14, 60,
           note="The observatory at 93 m: 9:00 to midnight every day, 350 CZK (about 14 euros) on prague.eu's page, December 2026; "
                "the capacity is an estimate.")


# =============================================================================
# Donauturm, Vienna
# =============================================================================

DONAU_ID = "donauturm"
DONAU_H = 252.0


@landmark(
    DONAU_ID, "Donauturm",
    "Vienna's Danube Tower in the Donaupark (Hannes Lintl, 1964): a concrete shaft 12 m across at its foot and 6 m at the "
    "head, a platform at 150 m, two revolving restaurants above it and a mast to 252 m. Its antennas carry mobile networks "
    "and a handful of private radio stations. Open every day.",
    "Donauturm",
    dict(latitude=DONAU_LAT, longitude=DONAU_LON, heading_deg=0.0, osm="way/46965660"),
    broadcast=dict(antenna_height_m=244.0, radio_range_km=60.0, radio_stations=4),
    storeys=2, jobs=60, basement_levels=1, depth_m=8.0)
def donauturm(m):
    lights = LIGHTS.setdefault(DONAU_ID, [])
    lights.clear()
    # The foot: the 31 m foundation is underground; the base building is the OSM ring, 23.5 m across.
    m.frustum("concrete_light", 0, 0, 11.75, 11.75, 0.0, 6.0, seg=16)
    m.frustum("glass", 0, 0, 11.8, 11.8, 1.0, 4.5, seg=16)
    m.frustum("concrete_dark", 0, 0, 12.0, 12.0, 6.0, 6.6, seg=16)
    # The shaft, 12 m across at the foot and 6 m at 160 m; its height to the head is 181.95 m (Austria-Forum).
    m.frustum("concrete", 0, 0, 6.0, 3.0, 0.0, 160.0, seg=16)
    m.frustum("concrete", 0, 0, 3.0, 3.0, 160.0, 180.0, seg=16)
    # The head: the viewing platform at 150 m (with the lift lobby), the revolving cafe at 160 m and restaurant at 170 m.
    m.frustum("concrete_dark", 0, 0, 9.0, 11.5, 146.0, 148.0, seg=16)
    m.frustum("glass", 0, 0, 11.5, 11.5, 148.0, 152.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 11.7, 11.7, 152.0, 153.0, seg=16)
    m.frustum("concrete_light", 0, 0, 12.0, 12.0, 153.0, 158.0, seg=16)
    m.frustum("glass", 0, 0, 13.0, 13.0, 158.0, 162.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 14.0, 14.0, 162.0, 163.0, seg=16)
    m.frustum("concrete_light", 0, 0, 12.5, 12.5, 163.0, 167.0, seg=16)
    m.frustum("glass", 0, 0, 13.2, 13.2, 167.0, 172.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 14.0, 12.0, 172.0, 174.0, seg=16)
    m.frustum("concrete", 0, 0, 12.0, 4.0, 174.0, 180.0, seg=16)
    # The mast on the head: concrete to 182 m, then steel; the broadcasting antennas on it.
    m.frustum("steel", 0, 0, 2.6, 1.6, 180.0, 215.0, seg=8)
    banded(m, 0, 0, 215.0, 240.0, 1.1, 5, seg=8)
    m.frustum("steel", 0, 0, 0.6, 0.0, 240.0, DONAU_H, seg=6)
    for y in (195.0, 225.0):
        m.frustum("concrete_dark", 0, 0, 2.0, 2.0, y, y + 0.6, seg=8)
    dishes(m, 192.0, 2.4, 3, 1.6)
    beacon(DONAU_ID, m, 0.0, 188.0, 2.0)
    beacon(DONAU_ID, m, 0.0, 244.0, 1.0)
    beacon(DONAU_ID, m, 0.0, 173.0, 13.2)


attraction(DONAU_ID, "landmark", 800, 10, 22, "daily", 20, 75,
           note="The viewing platform at 150 m: 10:00 to 22:00 every day (365austria, tower pages); the ticket (about 20 euros) and capacity "
                "are estimates, the sources differ.")


# =============================================================================
# Kamzik TV Tower, Bratislava
# =============================================================================

KAMZIK_ID = "kamzik-tv-tower"
KAMZIK_H = 194.0


@landmark(
    KAMZIK_ID, "Kamzik TV Tower",
    "Bratislava's television tower on the Kamzik hill in the Little Carpathians, opened in 1975: a reinforced concrete core 7 m "
    "across carries a head of platforms (a rotating restaurant at about 70 m, a coffee shop below it) and, above it, a steel "
    "mast with the UHF antennas, 194 m in all. It broadcasts FM radio, DAB+ and four DVB-T2 multiplexes.",
    "Televizna vez Kamzik",
    dict(latitude=KAMZIK_LAT, longitude=KAMZIK_LON, heading_deg=0.0, osm=KAMZIK_OSM),
    broadcast=dict(antenna_height_m=186.0, tv_range_km=70.0, tv_channels=4, radio_range_km=70.0, radio_stations=10),
    storeys=6, jobs=30, basement_levels=1, depth_m=8.0)
def kamzik(m):
    lights = LIGHTS.setdefault(KAMZIK_ID, [])
    lights.clear()
    m.cbox("concrete_light", 0, 0, 22.0, 22.0, 0.0, 5.0)
    m.cbox("window", 0, 0, 22.2, 22.2, 1.0, 3.2)
    m.cbox("concrete_dark", 0, 0, 22.6, 22.6, 5.0, 5.6)
    # The concrete core, about 7 m a side at its foot, up to the head.
    m.cbox("concrete", 0, 0, 7.0, 7.0, 0.0, 52.0)
    m.cbox("concrete", 0, 0, 6.0, 6.0, 52.0, 90.0)
    # The head: platforms A to E, the machinery, the coffee shop (D) and the revolving restaurant (E, about 70 m).
    m.frustum("concrete_dark", 0, 0, 5.0, 10.5, 52.0, 56.0, seg=12)
    m.frustum("concrete_light", 0, 0, 10.5, 10.5, 56.0, 62.0, seg=12)
    m.frustum("glass", 0, 0, 10.8, 10.8, 62.0, 66.0, seg=12)
    m.frustum("concrete_dark", 0, 0, 11.0, 11.0, 66.0, 67.0, seg=12)
    m.frustum("glass", 0, 0, 11.4, 11.4, 67.0, 73.0, seg=12)
    m.frustum("concrete_dark", 0, 0, 11.8, 9.0, 73.0, 76.0, seg=12)
    m.frustum("concrete", 0, 0, 9.0, 6.0, 76.0, 80.0, seg=12)
    # Above platform A the steel box columns, braced, then the steel tube with the UHF antennas.
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("steel", (sx * 2.8, 80.0, sz * 2.8), (sx * 1.6, 130.0, sz * 1.6), 0.7)
    for y in range(86, 130, 6):
        w = 2.8 - 1.2 * (y - 80.0) / 50.0
        for sx, sz, ex, ez in ((-1, -1, 1, -1), (1, -1, 1, 1), (1, 1, -1, 1), (-1, 1, -1, -1)):
            m.beam("steel", (sx * w, y, sz * w), (ex * w, y, ez * w), 0.35)
        m.beam("steel", (-w, y, -w), (w, y + 6.0, -w), 0.3)
        m.beam("steel", (w, y, w), (-w, y + 6.0, w), 0.3)
    m.frustum("steel", 0, 0, 1.4, 1.0, 130.0, 150.0, seg=8)
    banded(m, 0, 0, 150.0, 182.0, 0.9, 4, seg=8)
    m.frustum("steel", 0, 0, 0.5, 0.0, 182.0, KAMZIK_H, seg=6)
    dishes(m, 128.0, 2.0, 4, 1.8)
    for y in (90.0, 130.0, 160.0):
        m.frustum("concrete_dark", 0, 0, 2.0, 2.0, y, y + 0.5, seg=8)
    beacon(KAMZIK_ID, m, 0.0, 131.0, 1.5)
    beacon(KAMZIK_ID, m, 0.0, KAMZIK_H - 1.0, 0.0)
    beacon(KAMZIK_ID, m, 0.0, 80.0, 9.0)


attraction(KAMZIK_ID, "other", 0, 0, 0, "daily", 0, 0, none=True,
           note="The restaurant is a business and the observation platform has been closed since 1997 (Slovak Wikipedia): not an attraction.")


# =============================================================================
# Avala Tower, Belgrade
# =============================================================================

AVALA_ID = "avala-tower"
AVALA_H = 204.68
AVALA_1965_ID = "avala-tower-1965"
AVALA_1965_H = 202.87             # the Serbian government on the rebuilding (srbija.gov.rs)


def tri(r, rot=0.0):
    """The corners of an equilateral triangle of circumradius r."""
    return [(r * math.cos(rot + 2 * math.pi * k / 3), r * math.sin(rot + 2 * math.pi * k / 3)) for k in range(3)]


@landmark(
    AVALA_ID, "Avala Tower",
    "Belgrade's television tower on Avala hill, rebuilt in 2010 after the 1999 bombing destroyed the 1965 original (Uglješa "
    "Bogunovic): a reinforced concrete tripod and triangular shaft 136.65 m high, an enclosed viewing gallery between about 102 "
    "and 135 m, and a 68 m steel mast, 204.68 m in all. It carries Radio Belgrade and other FM stations and three DVB-T2 multiplexes.",
    "Avalski toranj",
    dict(latitude=AVALA_LAT, longitude=AVALA_LON, heading_deg=0.0, osm=AVALA_OSM),
    broadcast=dict(antenna_height_m=196.0, tv_range_km=70.0, tv_channels=3, radio_range_km=70.0, radio_stations=5),
    storeys=8, jobs=25, basement_levels=1, depth_m=8.0)
def avala(m):
    avala_tower(m, AVALA_ID, AVALA_H)


@landmark(
    AVALA_1965_ID, "Avala Tower (1965)",
    "The first television tower on Avala hill above Belgrade, finished in 1965 after a design by Uglješa Bogunovic: a concrete "
    "shaft of triangular plan on three legs, a glazed viewing gallery between about 102 and 135 m and a steel mast, 202.87 m in all. "
    "It carried Belgrade's television until bombs brought it down on 29 April 1999.",
    "Avalski toranj",
    dict(latitude=AVALA_LAT, longitude=AVALA_LON, heading_deg=0.0, osm=AVALA_OSM),
    broadcast=dict(antenna_height_m=194.0, tv_range_km=70.0, tv_channels=3, radio_range_km=70.0, radio_stations=3),
    storeys=8, jobs=25, basement_levels=1, depth_m=8.0)
def avala_1965(m):
    avala_tower(m, AVALA_1965_ID, AVALA_1965_H)


def avala_tower(m, light_id, height):
    """Either tower: they differ in their height alone, which is the mast's."""
    lights = LIGHTS.setdefault(light_id, [])
    lights.clear()
    # The tripod: three legs from a ring of radius 13 m (estimate) to the shaft at 62 m, tied by triangular girdles.
    feet = tri(9.0, math.pi / 2)
    heads = tri(4.2, math.pi / 2)
    for (fx, fz), (hx, hz) in zip(feet, heads):
        m.beam("concrete", (fx, 0.0, fz), (hx, 62.0, hz), 3.4)
    for k, y in enumerate((14.0, 30.0, 46.0)):
        r = 9.0 + (4.2 - 9.0) * y / 62.0
        pts = tri(r, math.pi / 2)
        for i in range(3):
            a, b = pts[i], pts[(i + 1) % 3]
            m.beam("concrete_dark", (a[0], y, a[1]), (b[0], y, b[1]), 1.1)
    # The triangular shaft, 62 m up to the gallery; a lift core in it.
    for y0, y1, r in ((62.0, 102.0, 5.2),):
        poly_prism(m, "concrete", tri(r, math.pi / 2), y0, y1)
    # The viewing gallery: a wider triangular drum, glazed, from 102 m to 135 m, with its roof.
    poly_prism(m, "concrete_dark", tri(12.5, math.pi / 2), 102.0, 106.0)
    poly_prism(m, "glass", tri(12.0, math.pi / 2), 106.0, 126.0)
    poly_prism(m, "concrete_light", tri(12.4, math.pi / 2), 126.0, 130.0)
    poly_prism(m, "concrete", tri(8.0, math.pi / 2), 130.0, 136.65)
    # Mullions on the gallery's glazing.
    for (ax, az), (bx, bz) in zip(tri(12.0, math.pi / 2), tri(12.0, math.pi / 2)[1:] + tri(12.0, math.pi / 2)[:1]):
        for k in range(1, 6):
            t = k / 6
            m.beam("concrete_light", (ax + (bx - ax) * t, 106.0, az + (bz - az) * t), (ax + (bx - ax) * t, 126.0, az + (bz - az) * t), 0.25)
    # The steel mast, 68 m with its antenna: three lattice legs with girdles and bracing, then the banded tube.
    base, topr = 2.6, 1.0
    def mast_r(y):
        return base + (topr - base) * (y - 136.65) / (170.0 - 136.65)
    ys = [136.65 + (170.0 - 136.65) * k / 6 for k in range(7)]
    for y0, y1 in zip(ys, ys[1:]):
        p0, p1 = tri(mast_r(y0), math.pi / 2), tri(mast_r(y1), math.pi / 2)
        for i in range(3):
            m.beam("steel", (p0[i][0], y0, p0[i][1]), (p1[i][0], y1, p1[i][1]), 0.42)
            j = (i + 1) % 3
            m.beam("steel", (p1[i][0], y1, p1[i][1]), (p1[j][0], y1, p1[j][1]), 0.22)
            m.beam("steel", (p0[i][0], y0, p0[i][1]), (p1[j][0], y1, p1[j][1]), 0.18)
    tube = round(height - 4.68, 2)
    banded(m, 0, 0, 170.0, tube, 0.8, 4, seg=8)
    m.frustum("steel", 0, 0, 0.4, 0.0, tube, height, seg=6)
    dishes(m, 150.0, 2.0, 3, 2.0)
    for y in (136.65, 170.0):
        beacon(light_id, m, 0.0, y, 1.0)
    beacon(light_id, m, 0.0, height - 1.0, 0.0)
    centre_bounds(m, light_id)


attraction(AVALA_ID, "landmark", 400, 10, 22, "daily", 4, 45,
           note="The gallery reopened with the rebuilt tower in 2010. The hours, the ticket (4 euros, about 470 dinars) and the capacity are "
                "estimates: no source for them was found.")
attraction(AVALA_1965_ID, "landmark", 400, 10, 22, "daily", 4, 45,
           note="The first tower had the same gallery. The hours, the ticket and the capacity are the present tower's, estimates.")
PACK["stages"][AVALA_ID] = {
    "upgrade": 24,                                       # nothing stood: the whole tower again
    "earlier": [{"id": AVALA_1965_ID, "pieces": [AVALA_1965_ID], "since": "1965", "until": "1999-04", "price": 23}]}


# =============================================================================
# Gliwice Radio Tower (wooden), Gliwice
# =============================================================================

GLIWICE_ID = "gliwice-radio-tower"
GLI_H = 112.0
GLI_PLATFORMS = (40.4, 55.3, 80.0, 109.7)
GLI_BASE = 4.0                            # half the lattice's width at the foot (estimate: not in the sources)
GLI_TOP = 1.065                           # half of the 2.13 m top platform


def gli_half(y):
    """Half the lattice's width at height y: a straight taper from the foot to the top platform."""
    return GLI_BASE + (GLI_TOP - GLI_BASE) * y / GLI_PLATFORMS[-1]


@landmark(
    GLIWICE_ID, "Gliwice Radio Tower",
    "The tallest wooden structure in Europe, on the grounds of the old Gleiwitz radio station (Telefunken, 1935): a lattice of "
    "impregnated Siberian larch joined with brass fittings, 112 m high with four platforms at 40, 55, 80 and 110 m, a 2.13 m square "
    "top platform and 365 steps to climb. It carries a low-power FM transmitter and mobile antennas. The transmitter hut beside it "
    "is not modelled.",
    "Radiostacja Gliwice, drewniana wieza",
    dict(latitude=GLI_LAT, longitude=GLI_LON, heading_deg=0.0, osm=GLI_OSM),
    broadcast=dict(antenna_height_m=105.0, radio_range_km=35.0, radio_stations=1),
    storeys=1, jobs=2, basement_levels=0, depth_m=4.0)
def gliwice(m):
    lights = LIGHTS.setdefault(GLIWICE_ID, [])
    lights.clear()
    top = GLI_PLATFORMS[-1]
    panels = 22
    ys = [top * k / panels for k in range(panels + 1)]
    corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    for y0, y1 in zip(ys, ys[1:]):
        h0, h1 = gli_half(y0), gli_half(y1)
        for k, (sx, sz) in enumerate(corners):
            m.beam("timber_dark", (sx * h0, y0, sz * h0), (sx * h1, y1, sz * h1), 0.34)
        for (sx, sz), (ex, ez) in zip(corners, corners[1:] + corners[:1]):
            # one diagonal in each face, alternating, and the ring beam at the top of the panel
            m.beam("timber", (sx * h0, y0, sz * h0), (ex * h1, y1, ez * h1), 0.2)
            m.beam("timber", (sx * h1, y1, sz * h1), (ex * h1, y1, ez * h1), 0.22)
    for y in GLI_PLATFORMS:
        h = gli_half(y) + 0.3
        m.box("timber", -h, h, y, y + 0.25, -h, h)
        m.box("timber_dark", -h, h, y + 0.25, y + 1.1, h - 0.1, h)
        m.box("timber_dark", -h, h, y + 0.25, y + 1.1, -h, -h + 0.1)
        m.box("timber_dark", h - 0.1, h, y + 0.25, y + 1.1, -h, h)
        m.box("timber_dark", -h, -h + 0.1, y + 0.25, y + 1.1, -h, h)
    # The mast on the top platform: the FM antenna and the aviation light.
    m.beam("steel", (0.0, top, 0.0), (0.0, GLI_H, 0.0), 0.3)
    beacon(GLIWICE_ID, m, 0.0, top + 0.3, 0.8)


attraction(GLIWICE_ID, "other", 0, 0, 0, "daily", 0, 0, none=True,
           note="Visiting is by arrangement at the museum of the radio station; no regular hours or ticket were found, so none is declared.")


# =============================================================================
# Most SNP with its UFO restaurant, Bratislava
# =============================================================================
#
# +Z runs south, over the Danube to Petrzalka (heading 178.1 degrees, from the OSM lines of the four lanes); the pylon
# stands on the Petrzalka bank: from north to south the spans are 54 m over the Old Town's quay, 303 m over the river and
# 74.8 m behind the pylon, down to the block that anchors the back stays.
# Symmetric about its own centre line (the plane of the stays is drawn on that line), so no X mirror.
#
# The model ends at the bridge's own joints; the viaducts and slip ramps beyond them are left out on purpose (#1715). They
# are roads the player builds: OSM maps separate viaducts, 153 m on to the north and 105 m to the south, and the heritage
# listing of 2018 names them apart from the bridge ("najazd mostny" of the right and of the left bank, dnes24.sk). The
# slip ramps of the Old Town fork off within a few metres of the deck's north end (OSM ways 5000652 and 31975412), and a
# landmark's decks join other roads only at their ends: with a drawn viaduct the player could not build those ramps. On
# a real map the import brings the viaducts and the ramps from OSM up to the deck, so drawn ones would stand there twice.

SNP_ID = "most-snp"
SNP_HEADING = 178.1
SNP_PYLON_LAT, SNP_PYLON_LON = 48.136861, 17.104594          # between the feet of the pylon's legs (OSM ways 123233334 and 123233335)
SNP_QUAY, SNP_MAIN, SNP_BACK = 54.0, 303.0, 74.8             # Structurae, sk.wikipedia: 74.8 m to the pylon, 303 m on to the second pier, 54 m
SNP_LEN = round(SNP_QUAY + SNP_MAIN + SNP_BACK, 6)              # 431.8 m (Structurae; Wikipedia gives 430.8 m)
SNP_Z0, SNP_Z1 = -SNP_LEN / 2, SNP_LEN / 2                   # the ends of the deck: -215.9 and +215.9
SNP_ZP = round(SNP_Z1 - SNP_BACK, 6)                            # the pylon's feet, 141.1 m south of the middle
SNP_ZQ = round(SNP_ZP - SNP_MAIN, 6)                            # the pier on the Old Town's quay
SNP_DECK = 15.5                                               # the roadway above the Danube (from photographs, with the pylon's 95 m as the scale)
SNP_GIRDER = 4.4                                              # the roadway above the girder's underside (from the same photographs)
SNP_BANK = 5.0                                                # the top of the pylon's concrete base (from the same photographs)
SNP_TOP = 95.0
SNP_W = 21.0                                                  # Wikipedia
SNP_HEAD = SNP_TOP - 14.0                                     # the legs end under the saucer
SNP_LEAN = 0.239                                              # the pylon leans away from the river by 16.5 m in 69 m (from photographs)


def snp_leg(y):
    """The z of the pylon's legs at the height y: they lean south, away from the river."""
    return round(SNP_ZP + (y - SNP_BANK) * SNP_LEAN, 6)


def snp_origin():
    """The middle of the bridge: SNP_ZP metres north of the pylon along the heading."""
    h = math.radians(SNP_HEADING)
    north, east = -SNP_ZP * math.cos(h), -SNP_ZP * math.sin(h)
    per_degree = math.pi / 180 * 6371000.0
    return (SNP_PYLON_LAT + north / per_degree, SNP_PYLON_LON + east / (per_degree * math.cos(math.radians(SNP_PYLON_LAT))))


SNP_LAT, SNP_LON = snp_origin()


@landmark(
    SNP_ID, "Most SNP (Bridge of the Slovak National Uprising)",
    "Bratislava's cable-stayed bridge over the Danube, opened in 1972: 432 m long with a main span of 303 m, a single steel pylon "
    "84.6 m high on the Petrzalka bank, leaning away from the river, and a flying-saucer restaurant and viewing deck on top (the "
    "\"UFO\"). Four road lanes on the upper deck, footways and cycle lanes below. Its front faces south, to Petrzalka.",
    "Most SNP",
    dict(latitude=SNP_LAT, longitude=SNP_LON, heading_deg=SNP_HEADING, osm="way/378574918"),
    storeys=1, jobs=30, basement_levels=0, depth_m=10.0)
def most_snp(m):
    lights = LIGHTS.setdefault(SNP_ID, [])
    lights.clear()
    hw = SNP_W / 2
    under = SNP_DECK - SNP_GIRDER
    lower = SNP_ZP + 50.0                                     # the lower level leaves the bridge 50 m behind the pylon (OSM)
    # The box girder, the roadway on its brackets, the parapets and the two lower walkways slung beside the box.
    m.box("concrete_light", -6.4, 6.4, under, SNP_DECK - 0.4, SNP_Z0, SNP_Z1)
    m.box("asphalt", -hw, hw, SNP_DECK - 0.4, SNP_DECK, SNP_Z0, SNP_Z1)
    m.box("paint_white", -0.12, 0.12, SNP_DECK, SNP_DECK + 0.02, SNP_Z0, SNP_Z1)
    for s in (-1, 1):
        m.box("concrete_light", *sorted((s * (hw - 0.3), s * hw)), SNP_DECK - 1.0, SNP_DECK + 1.0, SNP_Z0, SNP_Z1)
        m.box("paving", *sorted((s * 6.4, s * (hw + 0.2))), under - 0.1, under + 0.3, SNP_Z0, lower)
        m.box("steel", *sorted((s * hw, s * (hw + 0.2))), under + 0.3, under + 1.4, SNP_Z0, lower)
    # The pier on the Old Town's quay: two steel columns, wider at the foot. The end of the bridge rests on the first
    # pier of the ramps, and the other end on the block that holds the back stays down.
    for s in (-1, 1):
        m.taper("steel", 2.6, 1.8, 0.0, under, SNP_ZQ - 2.0, SNP_ZQ + 2.0, SNP_ZQ - 1.2, SNP_ZQ + 1.2, s * 4.9)
        m.box("concrete", *sorted((s * 3.6, s * 6.2)), 0.0, under, SNP_Z0 + 0.4, SNP_Z0 + 2.4)
    m.box("concrete", -hw + 1.5, hw - 1.5, 0.0, under, SNP_Z1 - 4.0, SNP_Z1)
    # The pylon: two legs outside the deck, from the base on the bank, leaning together and south to the head.
    m.box("concrete", -17.6, 17.6, 0.0, SNP_BANK, SNP_ZP - 8.0, SNP_ZP + 8.0)
    top_z = snp_leg(SNP_HEAD)
    for s in (-1, 1):
        m.taper("paint_silver", 4.8, 3.6, SNP_BANK, SNP_HEAD, SNP_ZP - 5.5, SNP_ZP + 5.5, top_z - 3.7, top_z + 3.7, s * 14.4, s * 6.0)
    beam_z = snp_leg(SNP_HEAD - 7.8)
    m.box("paint_silver", -5.6, 5.6, SNP_HEAD - 9.0, SNP_HEAD - 6.6, beam_z - 2.6, beam_z + 2.6)
    m.box("paint_silver", -5.0, 5.0, SNP_HEAD - 3.4, SNP_HEAD, top_z - 3.0, top_z + 3.0)
    # The UFO: a saucer 25.8 m across (the OSM outline), restaurant and viewing deck, on the pylon's head, to 95 m.
    cz = top_z
    m.frustum("concrete_dark", 0, cz, 5.0, 12.9, SNP_TOP - 14.0, SNP_TOP - 10.0, seg=16)
    m.frustum("glass", 0, cz, 12.9, 12.9, SNP_TOP - 10.0, SNP_TOP - 5.0, seg=16)
    m.frustum("concrete_light", 0, cz, 12.9, 9.0, SNP_TOP - 5.0, SNP_TOP - 2.5, seg=16)
    m.frustum("paint_silver", 0, cz, 9.0, 2.5, SNP_TOP - 2.5, SNP_TOP, seg=16)
    m.frustum("steel", 0, cz, 0.35, 0.0, SNP_TOP, SNP_TOP + 4.0, seg=6)
    # The stays, all in one plane over the middle of the deck: three over the river, the last 86 m short of the quay's
    # pier, and three close together behind, down to the anchor block.
    for k, out in enumerate((54.0, 126.0, SNP_MAIN - 86.0)):
        y = SNP_HEAD - 8.6 + k * 3.4
        m.beam("steel", (0.0, y, snp_leg(y)), (0.0, SNP_DECK + 0.4, SNP_ZP - out), 0.5)
        m.beam("steel", (0.0, y, snp_leg(y)), (0.0, SNP_DECK + 0.4, SNP_Z1 - 7.0 + k * 3.0), 0.5)
    m.box("steel", -0.4, 0.4, SNP_DECK, SNP_DECK + 0.7, SNP_Z0 + 4.0, SNP_Z1 - 0.5)
    beacon(SNP_ID, m, 0.0, SNP_TOP + 4.0, cz)
    for k in range(-10, 11):
        for s in (-1, 1):
            lamp(SNP_ID, m, s * (hw - 0.15), SNP_DECK + 1.0, k * 20.0, 6.0)


def snp_clearance():
    under, end = round(SNP_DECK - SNP_GIRDER, 6), snp_leg(SNP_HEAD) + 12.9
    solids = [(0.0, SNP_ZP, 17.6, 8.0, SNP_BANK)]                                               # the pylon's base
    solids += [(s * 14.0, SNP_ZP + 2.0, 3.0, 7.5, 20.0) for s in (-1, 1)]                       # the feet of its legs, beside the deck
    solids += [(0.0, round((SNP_ZP + end) / 2, 6), 12.9, round((end - SNP_ZP) / 2, 6), SNP_TOP)]      # the pylon and the saucer
    solids += [(s * 4.9, SNP_ZQ, 1.3, 2.0, under) for s in (-1, 1)]                             # the pier on the quay
    solids += [(0.0, round(SNP_Z0 + 1.4, 6), 6.2, 1.0, under)]                                     # the end by the ramps
    solids += [(0.0, round(SNP_Z1 - 2.0, 6), SNP_W / 2 - 1.5, 2.0, under)]                         # the anchor block
    return clearance_table(solids, [(SNP_Z0, under), (SNP_Z1, under)], SNP_W / 2, 9.0)


EXTRA[SNP_ID] = (
    deck_table("road", [(0.0, SNP_DECK, SNP_Z0), (0.0, SNP_DECK, SNP_Z1)], network="road", preset="core.avenue", lanes=[2, 2], lane_width_m=3.5)
    + "\n" + snp_clearance())
attraction(SNP_ID, "landmark", 500, 10, 23, "daily", 11.9, 75,
           note="The lift to the UFO costs 11.90 euros (January 2024, Wikipedia), deducted from a restaurant bill; the hours and the capacity are estimates.")


# =============================================================================
# St. Stephen's Cathedral (Stephansdom), Vienna
# =============================================================================
#
# Drawn in real-world axes about the OSM outline's middle (+Z the west front, the heading; +X a right angle
# clockwise from it, so the north side), mirrored for the game, then moved so the middle of its bounds is on its origin.

STEPHANS_ID = "stephansdom"
STE_LEN = 107.0                       # Wikipedia: 107 m overall (the OSM outline, 109.3 m, includes the Roman towers and buttresses)


def stephans_real(m):
    z_w, z_e = STE_LEN / 2, -STE_LEN / 2
    wall, stone = "concrete_light", "concrete"
    hw, eave, rise = 19.0, 24.0, 36.0
    # The hall of nave and aisles under one huge steep roof, and the choir at the east end with a hipped roof.
    m.box(wall, -hw, hw, 0.0, eave, z_e + 12.0, z_w)
    m.box(wall, -hw + 2.0, hw - 2.0, 0.0, eave, z_e, z_e + 12.0)
    bands = int((STE_LEN - 12.0) // 5)
    for k in range(bands):
        zb = z_w - (STE_LEN - 12.0) * (k + 1) / bands
        zz = z_w - (STE_LEN - 12.0) * k / bands
        m.gable_roof("terracotta" if k % 2 == 0 else "slate", -hw - 0.6, hw + 0.6, zb, zz, eave, rise, along="z")
    m.gable_roof("slate", -hw + 1.4, hw - 1.4, z_e - 0.4, z_e + 18.0, eave, rise - 2.0, along="z", hip=hw - 2.0)
    # Buttresses with pinnacles along both flanks, tall windows between them.
    for side in (-1, 1):
        for k in range(15):
            z = z_e + 6.0 + k * 6.6
            if abs(side * (hw + 1.5)) and 3.0 < z < 17.0:
                continue                                    # the tower and transept stand there
            m.box(wall, *sorted((side * hw, side * (hw + 1.4))), 0.0, eave - 2.0, z - 0.6, z + 0.6)
            m.frustum(wall, side * (hw + 1.0), z, 0.5, 0.0, eave - 2.0, eave + 3.0, seg=4)
            m.box("window", *sorted((side * (hw + 0.02), side * (hw + 0.22))), 5.0, 18.0, z + 1.0, z + 2.4)
    # The west front: the gable (as the roof's end), the Giants' Door and the two Roman towers beside it.
    m.box("concrete_dark", -2.8, 2.8, 0.0, 12.0, z_w, z_w + 1.4)
    m.gable_roof("concrete_dark", -3.6, 3.6, z_w, z_w + 1.4, 12.0, 6.0, along="x")
    m.box("window", -6.5, -3.5, 20.0, 34.0, z_w, z_w + 0.2)
    m.box("window", 3.5, 6.5, 20.0, 34.0, z_w, z_w + 0.2)
    m.box("window", -2.0, 2.0, 14.0, 30.0, z_w, z_w + 0.2)
    for s in (-1, 1):
        x = s * 11.0
        m.box(stone, x - 4.2, x + 4.2, 0.0, 55.0, z_w - 8.0, z_w + 0.6)
        m.frustum(stone, x, z_w - 3.7, 4.6, 4.2, 55.0, 62.0, seg=8)
        m.frustum("slate", x, z_w - 3.7, 5.0, 0.0, 62.0, 70.0, seg=8)                     # the Roman towers: about 65 m, taken to the spire's foot
    # The south tower (Gothic, 136 m) and the north tower stump (the Renaissance cap, about 68 m), at the transept.
    tz = 8.0
    sx = -27.0
    m.box(stone, sx - 9.0, sx + 9.0, 0.0, 48.0, tz - 9.0, tz + 9.0)
    m.box("window", sx - 3.0, sx + 3.0, 16.0, 26.0, tz + 9.0, tz + 9.2)
    m.box("window", sx - 3.0, sx + 3.0, 16.0, 26.0, tz - 9.2, tz - 9.0)
    m.box(stone, sx - 7.0, sx + 7.0, 48.0, 62.0, tz - 7.0, tz + 7.0)
    for dx in (-1, 1):
        for dz in (-1, 1):
            m.frustum(stone, sx + dx * 7.4, tz + dz * 7.4, 1.2, 0.9, 48.0, 76.0, seg=4)
            m.frustum("slate", sx + dx * 7.4, tz + dz * 7.4, 1.4, 0.0, 76.0, 86.0, seg=4)
    m.frustum(stone, sx, tz, 6.5, 5.6, 62.0, 78.0, seg=8)
    m.frustum("window", sx, tz, 6.2, 5.9, 66.0, 74.0, seg=8)
    spire(m, stone, sx, tz, 5.8, 78.0, 133.0, seg=8, steps=9)
    m.beam("steel", (sx, 133.0, tz), (sx, 136.7, tz), 0.4)
    m.beam("steel", (sx - 0.8, 135.2, tz), (sx + 0.8, 135.2, tz), 0.3)
    nx = 27.0
    m.box(stone, nx - 9.0, nx + 9.0, 0.0, 44.0, tz - 9.0, tz + 9.0)
    m.box(stone, nx - 7.0, nx + 7.0, 44.0, 52.0, tz - 7.0, tz + 7.0)
    m.frustum(stone, nx, tz, 6.5, 5.5, 52.0, 60.0, seg=8)
    m.ellipsoid("copper_green", nx, 61.0, tz, 6.0, 4.5, 6.0, seg=8, rings=4)
    m.frustum("copper_green", nx, tz, 2.0, 1.5, 65.0, 67.0, seg=8)
    m.frustum("steel", nx, tz, 0.4, 0.0, 67.0, 70.0, seg=4)
    # The Eligius and Singer gates and the Giants' Door side porches are not drawn (small).
    m.box("concrete_dark", -hw - 0.3, hw + 0.3, 0.0, 0.5, z_e - 0.3, z_w + 1.7)          # the plinth


STE_HEADING = 305.0
STE_LAT, STE_LON = origin_at(lambda m: (stephans_real(m), finish(m, STEPHANS_ID)), STEPHANS_ID, STE_OSM[0], STE_OSM[1], STE_HEADING)


@landmark(
    STEPHANS_ID, "St. Stephen's Cathedral",
    "Vienna's Gothic cathedral on Stephansplatz, the seat of the archbishop: 107 m long under a roof 38 m high, its south tower "
    "rising 136.7 m, the unfinished north tower with its Renaissance cap about 68 m, and the two Romanesque Roman Towers flanking the "
    "Giants' Door on the west front. Stylised: the roofs' tiled pattern is drawn as plain bands and the carving not at all.",
    "Stephansdom",
    dict(latitude=STE_LAT, longitude=STE_LON, heading_deg=STE_HEADING, osm="way/212496461"),
    storeys=6, jobs=30, basement_levels=1, depth_m=8.0)
def stephansdom(m):
    stephans_real(m)
    finish(m, STEPHANS_ID)



attraction(STEPHANS_ID, "landmark", 6000, 6, 22, "daily", 0, 45,
           note="The nave is free to enter; the south tower's climb, the north tower's lift and the catacombs are paid, and are not "
                "counted. The hours and the capacity are estimates.")


# =============================================================================
# Prague Castle and St Vitus Cathedral
# =============================================================================
#
# A site in eight pieces, each drawn from its OSM outline in real axes about CASTLE_OSM, the middle of the outline's smallest enclosing
# rectangle (+Z along its long axis, to the east, the heading; +X a right angle clockwise from it, so the south side), then mirrored
# and moved to the middle of its bounds (finish). Corners of ranges are written (z, x), as the plan was read. The cathedral has its own axes.

CASTLE_ID = "prague-castle"
CASTLE_HEADING = 70.8
CASTLE_OSM = (50.0908630, 14.4017330)     # the middle of the OSM outline's smallest enclosing rectangle (way 1568419131)
VITUS_ID, VITUS_1899_ID = "prague-castle-st-vitus", "prague-castle-st-vitus-1899"
VITUS_OSM, VITUS_HEADING = (50.0907700, 14.4007900), 69.4      # the cathedral's own axes: 1.4 degrees from the castle's
lowpoly.MATERIALS.update({
    "pc_stone": (0.64, 0.57, 0.47, 0.0, 0.95),         # the cathedral's newer half
    "pc_stone_old": (0.50, 0.44, 0.36, 0.0, 0.95),     # its sandstone of the 14th century, dark with age
    "pc_slate": (0.37, 0.38, 0.42, 0.0, 0.7),
    "pc_gold": (0.83, 0.64, 0.24, 0.5, 0.4),
    "pc_george": (0.66, 0.27, 0.18, 0.0, 0.9),         # St George's red Baroque front
    "pc_rosenberg": (0.80, 0.86, 0.77, 0.0, 0.9),      # the Rosenberg Palace's pale green (OSM building:colour #DBF4E0)
    "pc_oculus": (0.13, 0.17, 0.30, 0.0, 0.5),         # clock faces
})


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


def pane(m, mat, p, t, n, w, y0, y1, head="flat", proud=0.07):
    """One flat opening on a wall: p its foot's middle on the wall (x, z), t along the wall, n outward (unit vectors). head: flat,
    round or pointed, all of the opening w wide from y0 to y1."""
    h = w / 2
    if head == "flat":
        shape = [(-h, y0), (h, y0), (h, y1), (-h, y1)]
    elif head == "round":
        shape = [(-h, y0), (h, y0)] + [(h * math.cos(a), y1 - h + h * math.sin(a)) for a in (0.0, math.pi / 4, math.pi / 2, 3 * math.pi / 4, math.pi)]
    else:
        s = y1 - 0.95 * w
        shape = [(-h, y0), (h, y0), (h, s), (0.62 * h, s + 0.55 * w), (0.0, y1), (-0.62 * h, s + 0.55 * w), (-h, s)]
    m.face(mat, [(p[0] + t[0] * u + n[0] * proud, y, p[1] + t[1] * u + n[1] * proud) for u, y in shape], (p[0] - n[0], (y0 + y1) / 2, p[1] - n[1]))


def traceried(m, trim, p, t, n, w, y0, y1, lights=3, proud=0.07):
    """A pointed Gothic window with its stone mullions and a bar where its tracery starts."""
    pane(m, "window", p, t, n, w, y0, y1, "pointed", proud)
    top = y1 - 0.62 * w
    for k in range(1, lights):
        u = -w / 2 + w * k / lights
        pane(m, trim, (p[0] + t[0] * u, p[1] + t[1] * u), t, n, 0.24, y0, top, "flat", proud + 0.06)
    pane(m, trim, p, t, n, w * 0.94, top, top + 0.35, "flat", proud + 0.06)


def disc(m, mat, p, t, n, r, y, proud=0.07, seg=12):
    m.face(mat, [(p[0] + t[0] * r * math.cos(2 * math.pi * i / seg) + n[0] * proud, y + r * math.sin(2 * math.pi * i / seg),
                  p[1] + t[1] * r * math.cos(2 * math.pi * i / seg) + n[1] * proud) for i in range(seg)], (p[0] - n[0], y, p[1] - n[1]))


def edge(a, b, inside):
    """The unit vector from a to b, the outward normal (away from the point inside) and the length."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    ln = math.hypot(dx, dz)
    t = (dx / ln, dz / ln)
    n = (t[1], -t[0])
    if n[0] * (inside[0] - a[0]) + n[1] * (inside[1] - a[1]) > 0:
        n = (-n[0], -n[1])
    return t, n, ln


def pane_row(m, mat, a, b, inside, levels, w, step, margin=1.6, head="flat", proud=0.07):
    """Rows of openings along the wall from a to b (x, z), evenly `step` metres apart or a little less."""
    t, n, ln = edge(a, b, inside)
    count = max(1, int((ln - 2 * margin) / step) + 1)
    for k in range(count):
        u = ln / 2 if count == 1 else margin + (ln - 2 * margin) * k / (count - 1)
        for y0, y1 in levels:
            pane(m, mat, (a[0] + t[0] * u, a[1] + t[1] * u), t, n, w, y0, y1, head, proud)


def wing(m, quad, eave, rise, wall="render_cream", roof="terracotta", levels=(), sides="ac", hips=(0.0, 0.0), w=1.4, step=4.2, over=0.5, trim=True, y0=0.0,
         head="flat"):
    """A range of a building on four corners [A, B, C, D], each (z, x) in the castle's axes: its ridge runs from the middle of D-A to
    that of B-C, pulled in by the hips. sides: which walls have windows: a (A-B), b (B-C), c (C-D), d (D-A)."""
    q = [(x, z) for z, x in quad]
    mid = (math.fsum(p[0] for p in q) / 4, math.fsum(p[1] for p in q) / 4)
    poly_prism(m, wall, q, y0, eave)
    if trim:
        poly_prism(m, "trim_white", q, eave - 0.45, eave + 0.05, grow=0.22)
    for name, i in (("a", 0), ("b", 1), ("c", 2), ("d", 3)):
        if name in sides and levels:
            pane_row(m, "window", q[i], q[(i + 1) % 4], mid, levels, w, step, head=head)
    if rise <= 0:
        return
    out = []
    for i in range(4):
        (px, pz), (ax, az), (bx, bz) = q[i], q[i - 1], q[(i + 1) % 4]
        la, lb = math.hypot(px - ax, pz - az), math.hypot(px - bx, pz - bz)
        out.append((px + over * ((px - ax) / la + (px - bx) / lb), pz + over * ((pz - az) / la + (pz - bz) / lb)))
    r0 = ((out[3][0] + out[0][0]) / 2, (out[3][1] + out[0][1]) / 2)
    r1 = ((out[1][0] + out[2][0]) / 2, (out[1][1] + out[2][1]) / 2)
    ln = math.hypot(r1[0] - r0[0], r1[1] - r0[1])
    fx, fz = (r1[0] - r0[0]) / ln, (r1[1] - r0[1]) / ln
    r0, r1 = (r0[0] + fx * hips[0], r0[1] + fz * hips[0]), (r1[0] - fx * hips[1], r1[1] - fz * hips[1])
    p = [(x, eave + 0.05, z) for x, z in out] + [(r0[0], eave + rise, r0[1]), (r1[0], eave + rise, r1[1])]
    m.solid(roof, p, [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (3, 0, 4), (1, 2, 5)])


def paved(m, *quads, mat="paving"):
    for quad in quads:
        poly_prism(m, mat, [(x, z) for z, x in quad], 0.0, 0.08)


def paved_at(m, y, quad, mat="paving"):
    poly_prism(m, mat, [(x, z) for z, x in quad], y, y + 0.1)


def ngon(cx, cz, r, n, turn=0.0):
    """The corners of a regular polygon, one side's middle at `turn` radians from +Z towards +X."""
    return [(cx + r * math.sin(turn + math.pi / n + 2 * math.pi * k / n), cz + r * math.cos(turn + math.pi / n + 2 * math.pi * k / n)) for k in range(n)]


def cap(m, mat, ring, y0, apex, y1):
    """A pyramid over any convex ring of corners."""
    n = len(ring)
    m.solid(mat, [(x, y0, z) for x, z in ring] + [(apex[0], y1, apex[1])], [tuple(range(n))] + [(i, (i + 1) % n, n) for i in range(n)])


def turned_profile(m, mat, cx, cz, profile, seg=8):
    """Stacked frusta through a profile of (radius, height)."""
    for (r0, y0), (r1, y1) in zip(profile, profile[1:]):
        m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)


# --- the New Royal Palace: the ranges round the first two courtyards and along the south front -------------------------------

PALACE_LEVELS = ((2.2, 5.2), (8.0, 11.2), (13.6, 16.0))


def palace_real(m):
    lv = PALACE_LEVELS
    # The honour court, open to the west: two ranges with their end pavilions.
    wing(m, [(-266.0, -2.0), (-244.5, -7.0), (-243.0, 3.0), (-264.0, 6.5)], 17.0, 5.5, levels=lv, hips=(0.0, 0.0))
    wing(m, [(-278.8, 1.0), (-265.0, -2.2), (-262.0, 13.4), (-275.3, 16.5)], 18.0, 7.0, levels=lv, sides="acdb", hips=(6.0, 6.0))
    wing(m, [(-250.5, 68.3), (-230.0, 62.0), (-229.0, 77.4), (-249.0, 77.4)], 17.0, 5.5, levels=lv)
    wing(m, [(-265.4, 64.5), (-252.0, 61.3), (-248.4, 77.3), (-261.5, 80.4)], 18.0, 7.0, levels=lv, sides="acdb", hips=(6.0, 6.0))
    # The range between the first and the second court, bent twice, with the Matthias Gate in its west front.
    wing(m, [(-250.8, -76.0), (-244.5, -7.0), (-228.4, -7.0), (-235.5, -76.0)], 18.0, 7.0, levels=lv)
    wing(m, [(-244.5, -7.0), (-239.0, 19.0), (-225.8, 19.0), (-228.4, -7.0)], 18.0, 7.0, levels=lv)
    wing(m, [(-239.0, 19.0), (-229.8, 62.0), (-221.5, 62.0), (-225.8, 19.0)], 18.0, 7.0, levels=lv)
    m.box("concrete_light", 25.0, 38.5, 0.0, 12.5, -239.8, -234.5)
    m.box("concrete_light", 24.4, 39.1, 12.5, 13.6, -240.3, -234.5)
    m.solid("concrete_light", [(27.0, 13.6, -240.0), (36.5, 13.6, -240.0), (31.75, 16.6, -240.0), (27.0, 13.6, -236.0), (36.5, 13.6, -236.0),
                               (31.75, 16.6, -236.0)], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    west = ((1.0, 0.0), (0.0, -1.0))
    pane(m, "door", (31.75, -239.8), *west, 4.6, 0.0, 8.4, "round")
    for x in (26.8, 36.7):
        pane(m, "door", (x, -239.8), *west, 1.9, 0.0, 4.6)
    pane(m, "pc_gold", (31.75, -240.3), *west, 5.4, 12.75, 13.35)
    for x in (25.7, 28.1, 35.4, 37.8):
        m.box("trim_white", x - 0.45, x + 0.45, 0.0, 12.5, -240.2, -239.8)
    # The Spanish Hall and the Rudolph Gallery behind it, along the Deer Moat, and the way out to the north.
    wing(m, [(-248.3, -91.4), (-184.0, -81.8), (-184.5, -69.0), (-249.4, -75.5)], 19.0, 7.0, levels=((3.0, 6.0), (9.5, 16.0)), sides="abd", hips=(6.0, 5.0),
         w=1.8, step=5.4)
    wing(m, [(-236.0, -74.8), (-184.5, -69.2), (-182.0, -54.0), (-233.0, -53.4)], 18.0, 7.0, levels=lv, sides="c")
    m.box("render_cream", -72.2, -66.0, 0.0, 14.0, -260.0, -250.0)
    m.pyramid_roof("terracotta", -72.6, -65.6, -260.4, -249.6, 14.0, 5.0)
    wing(m, [(-185.5, -70.0), (-142.5, -63.8), (-145.0, -44.0), (-182.0, -54.0)], 17.0, 7.5, levels=lv, sides="abc", hips=(0.0, 7.0))
    # The range between the second and the third court.
    wing(m, [(-182.0, -54.0), (-180.0, 0.0), (-157.5, 0.0), (-160.6, -46.8)], 18.0, 7.5, levels=lv)
    wing(m, [(-180.0, 0.0), (-175.6, 32.5), (-155.8, 32.5), (-157.5, 0.0)], 18.0, 7.5, levels=lv)
    wing(m, [(-175.6, 32.5), (-172.0, 64.0), (-154.0, 64.0), (-155.8, 32.5)], 18.0, 7.5, levels=lv, sides="c")
    # The south front, 200 m of it over the gardens and the Lesser Town, down to the Old Royal Palace.
    wing(m, [(-230.0, 58.5), (-193.0, 55.5), (-194.5, 68.4), (-230.0, 77.4)], 18.0, 7.0, levels=lv)
    wing(m, [(-194.0, 48.5), (-147.0, 66.0), (-150.0, 83.8), (-195.3, 68.3)], 18.0, 7.0, levels=lv)
    wing(m, [(-147.0, 67.0), (-121.0, 72.6), (-127.0, 91.6), (-150.0, 83.8)], 18.0, 7.0, levels=lv, sides="ac")
    wing(m, [(-121.0, 72.6), (-66.0, 44.5), (-60.0, 63.6), (-127.0, 91.6)], 18.0, 7.0, levels=lv)
    wing(m, [(-66.5, 44.7), (-52.5, 38.0), (-50.0, 49.2), (-60.5, 57.0)], 18.0, 6.0, levels=lv)
    # A porch with columns on the south front's bend (stylised), as the Theresian Wing has towards the third court.
    m.box("trim_white", 68.4, 70.4, 0.0, 6.0, -139.0, -131.0)
    # The chapel of the Holy Cross in the second court.
    poly_prism(m, "render_cream", [(18.0, -195.2), (47.8, -193.0), (46.6, -180.2), (18.0, -183.2)], 0.0, 13.0)
    m.frustum("render_cream", 20.0, -189.2, 6.1, 6.1, 0.0, 13.0, seg=12)
    poly_prism(m, "trim_white", [(18.0, -195.2), (47.8, -193.0), (46.6, -180.2), (18.0, -183.2)], 12.5, 13.1, grow=0.25)
    m.solid("copper_green", [(19.0, 13.1, -195.4), (48.0, 13.1, -193.2), (46.8, 13.1, -180.0), (19.0, 13.1, -183.0), (25.0, 20.0, -189.0), (42.0, 20.0, -187.6)],
            [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (3, 0, 4), (1, 2, 5)])
    m.frustum("copper_green", 20.0, -189.2, 6.4, 0.0, 13.1, 19.0, seg=12)
    turned_profile(m, "copper_green", 31.0, -188.5, [(1.5, 18.5), (1.5, 23.5), (2.0, 24.2), (0.9, 26.5), (0.0, 29.0)], seg=8)
    pane_row(m, "window", (20.0, -195.0), (46.0, -193.1), (30.0, -188.0), ((4.0, 10.0),), 1.8, 5.5, head="round")
    # The Old Provost's Residence beside the cathedral.
    wing(m, [(-139.6, -4.8), (-121.0, -4.2), (-118.4, 17.0), (-138.3, 17.8)], 12.0, 6.5, wall="whitewash", levels=((2.0, 4.4), (7.0, 9.6)), sides="abcd",
         hips=(7.0, 7.0), step=3.6)
    # Kohl's fountain in the second court.
    m.frustum("concrete", -2.0, -205.0, 4.6, 4.6, 0.0, 1.1, seg=12)
    m.frustum("water", -2.0, -205.0, 4.1, 4.1, 1.0, 1.15, seg=12)
    turned_profile(m, "concrete", -2.0, -205.0, [(0.8, 1.1), (0.6, 3.6), (1.9, 4.0), (0.5, 4.3), (0.4, 6.0), (0.0, 7.4)], seg=8)
    # The grille across the honour court, its piers and the two groups of fighting giants.
    a, b = (17.5, -275.0), (63.5, -265.8)
    t, _, ln = edge(a, b, (40.0, -250.0))
    for k in range(9):
        u = ln * k / 8
        x, z = a[0] + t[0] * u, a[1] + t[1] * u
        big = k in (3, 5)
        m.cbox("concrete_light", x, z, 1.8 if big else 1.0, 1.8 if big else 1.0, 0.0, 4.2 if big else 3.2)
        if big:
            m.frustum("concrete_dark", x, z, 0.9, 0.5, 4.2, 6.4, seg=6)
            m.ellipsoid("concrete_dark", x, 6.9, z, 0.7, 0.8, 0.9, seg=6, rings=4)
        elif k not in (0, 8):
            m.frustum("concrete_light", x, z, 0.4, 0.15, 3.2, 4.4, seg=6)
    for k in range(int(ln / 0.95)):
        u = 0.95 * k + 0.4
        if abs(u - ln / 2) > 2.6:
            m.box("iron", a[0] + t[0] * u - 0.05, a[0] + t[0] * u + 0.05, 0.0, 2.7, a[1] + t[1] * u - 0.05, a[1] + t[1] * u + 0.05)
    for lo, hi in ((0.0, ln / 2 - 2.6), (ln / 2 + 2.6, ln)):
        for y in (0.4, 2.4):
            m.beam("iron", (a[0] + t[0] * lo, y, a[1] + t[1] * lo), (a[0] + t[0] * hi, y, a[1] + t[1] * hi), 0.12)
    # The courts' paving.
    paved(m, [(-275.0, 14.0), (-262.0, 6.0), (-243.0, 1.5), (-239.0, 19.0), (-229.8, 62.0), (-252.0, 63.0), (-265.5, 64.8)],
          [(-234.0, -54.0), (-181.0, -54.0), (-175.5, 33.0), (-181.0, 56.0), (-222.0, 60.0), (-226.0, 19.0)],
          [(-161.0, -46.0), (-139.0, -40.0), (-139.0, 73.0), (-147.0, 67.0), (-154.5, 60.0)], [(-139.0, 1.0), (-52.0, 1.0), (-55.0, 38.0), (-121.0, 73.0), (-139.0, 70.0)],
          [(-139.0, -47.0), (-17.0, -47.0), (-17.0, -5.0), (-42.6, 4.0), (-52.0, 1.0), (-139.0, 1.0)])


# --- the cathedral ----------------------------------------------------------------------------------------------------------

VX = -16.7                                 # the vessel's axis, in the cathedral's axes (x to the south, z to the east)
V_HALF, V_EAVE, V_RIDGE = 5.75, 38.0, 54.0
V_AISLE, V_OUT = 12.6, 20.4                # the inner aisle and the chapels, metres from the axis
V_LOW, V_LEAN = 15.5, 20.5                 # the chapels' eaves and where their roofs meet the vessel
V_APSE = 32.2                              # the centre of the apse
V_CHOIR = [3.4, 10.6, 17.8, 25.0, 32.2]    # the buttresses' lines, 7.2 m apart
V_NAVE = [-53.6, -46.3, -39.0, -31.7, -24.4]
V_TR0, V_TR1 = -17.2, -5.8                 # the transept
VT_X, VT_Z, VT_HALF = 0.3, -28.2, 7.6      # the great south tower


def vitus_pinnacle(m, mat, x, z, y0, y1, r):
    m.cbox(mat, x, z, 2 * r, 2 * r, y0, y0 + (y1 - y0) * 0.35)
    m.frustum(mat, x, z, r * 1.7, 0.0, y0 + (y1 - y0) * 0.35, y1, seg=4)


def vitus_buttress(m, mat, z, side, full=True, top=24.0):
    """A pier against the chapels, the one that rises between aisle and chapel, their pinnacles and the double flyers."""
    x = lambda u: VX + side * u
    m.box(mat, *sorted((x(V_OUT - 0.4), x(V_OUT + 2.2))), 0.0, top, z - 0.75, z + 0.75)
    if not full:
        return
    vitus_pinnacle(m, mat, x(V_OUT + 0.9), z, top, 32.0, 0.6)
    m.box(mat, *sorted((x(V_AISLE - 0.7), x(V_AISLE + 0.9))), V_LOW, 33.0, z - 0.65, z + 0.65)
    vitus_pinnacle(m, mat, x(V_AISLE + 0.1), z, 33.0, 41.0, 0.6)
    m.beam(mat, (x(V_AISLE), 31.5, z), (x(V_HALF), 36.0, z), 0.8)
    m.beam(mat, (x(V_AISLE), 25.0, z), (x(V_HALF), 30.0, z), 0.8)
    m.beam(mat, (x(V_OUT + 0.6), 22.5, z), (x(V_AISLE), 28.5, z), 0.8)


def vitus_chapels(m, mat, side, z0, z1, outer=V_OUT, roof="pc_slate"):
    """The aisle and the chapels of one side from z0 to z1, with their lean-to roof and parapet."""
    x = lambda u: VX + side * u
    m.box(mat, *sorted((x(V_HALF), x(outer))), 0.0, V_LOW, z0, z1)
    p = [(x(V_HALF), V_LOW, z0), (x(outer), V_LOW, z0), (x(V_HALF), V_LEAN, z0), (x(V_HALF), V_LOW, z1), (x(outer), V_LOW, z1), (x(V_HALF), V_LEAN, z1)]
    m.solid(roof, p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    if outer == V_OUT:
        m.box(mat, *sorted((x(outer - 0.3), x(outer + 0.25))), V_LOW - 0.5, V_LOW + 1.2, z0, z1)


def vitus_bay(m, mat, side, z0, z1, high=True, low=True):
    """The windows of one bay: the chapel's and the clerestory's."""
    t, n, z, w = (0.0, 1.0), (float(side), 0.0), (z0 + z1) / 2, z1 - z0
    if low:
        traceried(m, mat, (VX + side * V_OUT, z), t, n, min(4.4, w - 2.0), 3.4, 13.6)
    if high:
        traceried(m, mat, (VX + side * V_HALF, z), t, n, min(5.2, w - 1.8), 21.8, 36.4, 4)


def vitus_spin(a, r, side=0.0):
    """The point r from the apse's centre at the angle a from the axis, and `side` metres across."""
    return VX + r * math.sin(a) + side * math.cos(a), V_APSE + r * math.cos(a) - side * math.sin(a)


def vitus_chevet(m, mat):
    """The apse, the ambulatory round it, five radiating chapels and the buttresses between them."""
    def half(r):
        return [vitus_spin(math.radians(a), r) for a in (-90, -54, -18, 18, 54, 90)]
    poly_prism(m, mat, half(V_HALF), 0.0, V_EAVE)
    poly_prism(m, mat, half(V_AISLE), 0.0, V_LOW)
    lo, hi = half(V_AISLE), half(V_HALF)
    m.solid("pc_slate", [(x, V_LOW, z) for x, z in lo] + [(x, V_LEAN, z) for x, z in hi],
            [tuple(range(6)), tuple(range(6, 12))] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)])
    cap(m, "pc_slate", half(V_HALF + 0.4), V_EAVE, (VX, V_APSE), V_RIDGE)
    for d in (-72, -36, 0, 36, 72):
        a = math.radians(d)
        n, t = (math.sin(a), math.cos(a)), (math.cos(a), -math.sin(a))
        ap = V_HALF * math.cos(math.radians(18))
        traceried(m, mat, vitus_spin(a, ap), t, n, 2.6, 21.8, 36.4, 2)
        cx, cz = vitus_spin(a, 14.6)
        ring = ngon(cx, cz, 5.0, 8, a)
        poly_prism(m, mat, ring, 0.0, V_LOW)
        poly_prism(m, mat, ring, V_LOW - 0.5, V_LOW + 0.6, grow=0.2)
        cap(m, "pc_slate", ring, V_LOW + 0.6, (cx, cz), V_LOW + 7.5)
        for turn in (-45, 0, 45):
            b = a + math.radians(turn)
            r = 5.0 * math.cos(math.pi / 8)
            traceried(m, mat, (cx + r * math.sin(b), cz + r * math.cos(b)), (math.cos(b), -math.sin(b)), (math.sin(b), math.cos(b)), 2.2, 3.4, 13.4, 2)
    for d in (-54, -18, 18, 54):
        a = math.radians(d)
        poly_prism(m, mat, [vitus_spin(a, r, s) for r, s in ((17.6, -0.7), (20.2, -0.7), (20.2, 0.7), (17.6, 0.7))], 0.0, 24.0)
        poly_prism(m, mat, [vitus_spin(a, r, s) for r, s in ((11.9, -0.6), (13.5, -0.6), (13.5, 0.6), (11.9, 0.6))], V_LOW, 33.0)
        vitus_pinnacle(m, mat, *vitus_spin(a, 18.9), 24.0, 32.0, 0.6)
        vitus_pinnacle(m, mat, *vitus_spin(a, 12.7), 33.0, 41.0, 0.6)
        for (r0, y0), (r1, y1) in (((12.6, 31.5), (V_HALF, 36.0)), ((12.6, 25.0), (V_HALF, 30.0)), ((19.0, 22.5), (12.6, 28.5))):
            (x0, z0), (x1, z1) = vitus_spin(a, r0), vitus_spin(a, r1)
            m.beam(mat, (x0, y0, z0), (x1, y1, z1), 0.8)
        vitus_pinnacle(m, mat, *vitus_spin(a, V_HALF + 0.3), V_EAVE, V_EAVE + 5.0, 0.4)


def vitus_vessel(m, mat, z0, z1, lines):
    """The high walls, the roof with its parapets and the pinnacles on them."""
    m.box(mat, VX - V_HALF, VX + V_HALF, 0.0, V_EAVE, z0, z1)
    m.gable_roof("pc_slate", VX - V_HALF - 0.4, VX + V_HALF + 0.4, z0, z1, V_EAVE, V_RIDGE - V_EAVE, along="z")
    for s in (-1, 1):
        m.box(mat, *sorted((VX + s * (V_HALF + 0.4), VX + s * (V_HALF + 0.8))), V_EAVE - 0.7, V_EAVE + 1.4, z0, z1)
        for z in lines:
            vitus_pinnacle(m, mat, VX + s * (V_HALF + 0.6), z, V_EAVE + 1.0, V_EAVE + 5.5, 0.4)


def vitus_great_tower(m, mat="pc_stone_old"):
    """The great south tower: the Gothic shaft, the Renaissance gallery with its four turrets, and the Baroque helm."""
    x, z, h = VT_X, VT_Z, VT_HALF
    m.box(mat, x - h, x + h, 0.0, 55.0, z - h, z + h)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox(mat, x + sx * (h - 1.0), z + sz * (h - 1.0), 2.9, 2.9, 0.0, 53.0)
            tx, tz = x + sx * (h - 1.2), z + sz * (h - 1.2)
            m.frustum("pc_stone", tx, tz, 1.5, 1.5, 56.4, 63.0, seg=8)
            turned_profile(m, "copper_green", tx, tz, [(1.8, 63.0), (1.7, 64.6), (0.8, 66.4), (0.5, 67.4), (0.0, 71.5)], seg=8)
    for y in (16.5, 38.0):
        m.box(mat, x - h - 0.35, x + h + 0.35, y, y + 0.9, z - h - 0.35, z + h + 0.35)
    m.box("pc_stone", x - h - 0.9, x + h + 0.9, 55.0, 56.4, z - h - 0.9, z + h + 0.9)
    for s in (-1, 1):                                                      # the gallery's balustrade
        m.box("pc_stone", *sorted((x + s * (h + 0.5), x + s * (h + 0.8))), 56.4, 57.5, z - h - 0.8, z + h + 0.8)
        m.box("pc_stone", x - h - 0.8, x + h + 0.8, 56.4, 57.5, *sorted((z + s * (h + 0.5), z + s * (h + 0.8))))
    south, west, east, north = ((0.0, 1.0), (1.0, 0.0)), ((1.0, 0.0), (0.0, -1.0)), ((1.0, 0.0), (0.0, 1.0)), ((0.0, 1.0), (-1.0, 0.0))
    for t, n in (south, west, east, north):
        px, pz = x + n[0] * h, z + n[1] * h
        for u in (-2.6, 2.6):
            pane(m, "window", (px + t[0] * u, pz + t[1] * u), t, n, 2.7, 42.6, 53.0, "pointed")
        disc(m, "pc_oculus", (px, pz), t, n, 1.5, 40.8, proud=0.09)
        pane(m, "pc_gold", (px, pz), t, n, 0.2, 40.8, 42.0, proud=0.14)
    # The great window over the street side, behind its gilded grille.
    t, n = south
    p = (x + h, z)
    pane(m, "window", p, t, n, 6.4, 18.6, 36.8, "pointed")
    for k in range(1, 8):
        pane(m, "pc_gold", (p[0], p[1] - 3.2 + 0.8 * k), t, n, 0.16, 18.6, 31.4 + 0.7 * min(k, 8 - k), proud=0.13)
    for k in range(6):
        pane(m, "pc_gold", p, t, n, 6.2, 19.6 + 2.3 * k, 19.8 + 2.3 * k, proud=0.13)
    pane(m, "door", p, t, n, 2.6, 0.0, 5.0, "pointed")
    # The octagon and the helm: a bell, a lantern, an onion and the lion on the point.
    ring = ngon(x, z, 6.9, 8)
    poly_prism(m, "pc_stone", ring, 56.4, 65.6)
    for k in range(8):
        a = 2 * math.pi * k / 8
        r = 6.9 * math.cos(math.pi / 8)
        pane(m, "window", (x + r * math.sin(a), z + r * math.cos(a)), (math.cos(a), -math.sin(a)), (math.sin(a), math.cos(a)), 2.0, 58.2, 63.8, "round")
    poly_prism(m, "pc_stone", ngon(x, z, 7.5, 8), 65.6, 66.6)
    turned_profile(m, "copper_green", x, z, [(7.1, 66.6), (7.5, 69.0), (6.9, 72.0), (5.0, 75.6), (3.1, 78.4), (2.5, 80.0)], seg=8)
    m.frustum("copper_green", x, z, 2.1, 2.1, 80.0, 86.0, seg=8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        r = 2.1 * math.cos(math.pi / 8)
        pane(m, "window", (x + r * math.sin(a), z + r * math.cos(a)), (math.cos(a), -math.sin(a)), (math.sin(a), math.cos(a)), 0.8, 81.0, 85.0, "round")
    turned_profile(m, "copper_green", x, z, [(2.6, 86.0), (2.9, 87.6), (2.0, 90.0), (0.9, 92.6), (0.6, 95.0)], seg=8)
    m.frustum("pc_gold", x, z, 0.5, 0.0, 95.0, 102.8, seg=6)
    m.ellipsoid("pc_gold", x, 96.4, z, 0.9, 0.9, 0.9, seg=6, rings=4)


def vitus_west_front(m, mat="pc_stone"):
    """The west front of 1892: two towers with stone spires, the rose, three portals."""
    west = ((1.0, 0.0), (0.0, -1.0))
    zc, half = -66.6, 4.6
    m.box(mat, VX - 6.4, VX + 6.4, 0.0, V_EAVE + 1.0, -70.4, -62.0)
    g = [(VX - 6.4, V_EAVE + 1.0), (VX + 6.4, V_EAVE + 1.0), (VX, V_RIDGE + 2.2)]
    m.solid(mat, [(x, y, -70.4) for x, y in g] + [(x, y, -69.2) for x, y in g], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    vitus_pinnacle(m, mat, VX, -69.8, V_RIDGE + 1.4, V_RIDGE + 7.0, 0.45)
    disc(m, "window", (VX, -70.4), *west, 5.2, 25.6, seg=16)
    for k in range(6):
        a = math.pi * k / 6
        c, s = math.cos(a), math.sin(a)
        m.face(mat, [(VX + r * c - w * s, 25.6 + r * s + w * c, -70.52) for r, w in ((-5.2, -0.14), (5.2, -0.14), (5.2, 0.14), (-5.2, 0.14))], (VX, 25.6, -60.0))
    disc(m, mat, (VX, -70.4), *west, 1.0, 25.6, proud=0.17, seg=8)
    m.box(mat, VX - 6.4, VX + 6.4, 17.2, 18.4, -70.9, -70.4)
    m.box(mat, VX - 6.4, VX + 6.4, 33.4, 34.4, -70.9, -70.4)
    for x in (-3.6, 0.0, 3.6):
        pane(m, "window", (VX + x, -70.4), *west, 1.6, V_EAVE + 2.2, V_EAVE + (9.5 if x == 0.0 else 5.5), "pointed")
    for u, w, y in ((0.0, 6.0, 10.6), (-10.9, 4.2, 8.0), (10.9, 4.2, 8.0)):
        # each portal: its gable, the deep arch, the doors under the carved field
        x, h = VX + u, w / 2 + 0.9
        zf = -70.4 if u == 0.0 else zc - half
        m.solid(mat, [(x + a, b, z) for z in (zf, zf - 0.9) for a, b in ((-h, 0.0), (h, 0.0), (h, y - 0.42 * w), (0.0, y + 3.0), (-h, y - 0.42 * w))],
                [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)])
        pane(m, "pc_stone_old", (x, zf - 0.9), *west, w, 0.0, y, "pointed")
        pane(m, "door", (x, zf - 0.9), *west, w * 0.7, 0.0, y * 0.5, proud=0.13)
    for s in (-1, 1):
        x = VX + s * 10.9
        m.cbox(mat, x, zc, 2 * half, 2 * half, 0.0, 46.0)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.cbox(mat, x + sx * (half - 0.4), zc + sz * (half - 0.4), 1.6, 1.6, 0.0, 46.6)
                vitus_pinnacle(m, mat, x + sx * (half - 0.7), zc + sz * (half - 0.7), 46.6, 58.0, 0.75)
        for y in (17.2, 33.4, 45.2):
            m.cbox(mat, x, zc, 2 * half + 1.0, 2 * half + 1.0, y, y + 0.9)
        for t, n in (west, ((0.0, 1.0), (float(s), 0.0))):
            p = (x + n[0] * half, zc + n[1] * half)
            traceried(m, mat, p, t, n, 4.2, 19.6, 32.2, 3)
            for u in (-1.6, 1.6):
                pane(m, "window", (p[0] + t[0] * u, p[1] + t[1] * u), t, n, 1.9, 35.2, 44.6, "pointed")
        for u in (-1.6, 1.6):                                             # the towers' backs, over the nave's roofs
            pane(m, "window", (x + u, zc + half), (1.0, 0.0), (0.0, 1.0), 1.9, 35.2, 44.6, "pointed")
        ring = ngon(x, zc, 4.2, 8)
        poly_prism(m, mat, ring, 46.0, 60.0)
        poly_prism(m, mat, ring, 59.4, 60.4, grow=0.35)
        for k in range(8):
            a = 2 * math.pi * k / 8
            r = 4.2 * math.cos(math.pi / 8)
            pane(m, "window", (x + r * math.sin(a), zc + r * math.cos(a)), (math.cos(a), -math.sin(a)), (math.sin(a), math.cos(a)), 1.7, 48.0, 58.6, "pointed")
            vitus_pinnacle(m, mat, x + 4.2 * math.sin(a + math.pi / 8), zc + 4.2 * math.cos(a + math.pi / 8), 60.4, 65.0, 0.3)
        turned_profile(m, "pc_stone_old", x, zc, [(3.7, 60.4), (2.3, 68.0), (1.15, 75.0), (0.55, 80.0)], seg=8)
        m.frustum("pc_stone_old", x, zc, 1.0, 0.0, 80.0, 82.4, seg=4)


def vitus_transept(m, mat="pc_stone"):
    """The finished transept: the front of the Golden Gate to the south, its gables, its roof and the fleche over the crossing."""
    zc, s_end, n_end = (V_TR0 + V_TR1) / 2, VX + 29.4, VX - 21.9
    m.box(mat, n_end, s_end, 0.0, V_EAVE, V_TR0, V_TR1)
    m.gable_roof("pc_slate", n_end + 0.5, s_end - 0.5, V_TR0 - 0.35, V_TR1 + 0.35, V_EAVE, V_RIDGE - V_EAVE, along="x")
    for x, s in ((n_end, -1), (s_end, 1)):
        t, n = (0.0, 1.0), (float(s), 0.0)
        g = [(V_TR0, V_EAVE), (V_TR1, V_EAVE), (zc, V_RIDGE + 2.0)]
        m.solid(mat, [(x, y, z) for z, y in g] + [(x - s * 1.0, y, z) for z, y in g], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        vitus_pinnacle(m, mat, x - s * 0.5, zc, V_RIDGE + 1.2, V_RIDGE + 6.0, 0.45)
        for z in (V_TR0 + 0.4, V_TR1 - 0.4):
            m.frustum(mat, x - s * 0.6, z, 1.5, 1.4, 0.0, 44.0, seg=8)
            m.frustum(mat, x - s * 0.6, z, 1.7, 0.0, 44.0, 53.0, seg=8)
        for u in (-1.7, 1.7):
            pane(m, "window", (x, zc + u), t, n, 1.7, V_EAVE + 2.0, V_EAVE + 7.0, "pointed")
        traceried(m, mat, (x, zc), t, n, 7.4, 17.0 if s > 0 else 9.0, 36.0, 6)
    # The Golden Gate: three arches under the mosaic of the Last Judgment.
    t, n = (0.0, 1.0), (1.0, 0.0)
    m.box("pc_stone_old", s_end, s_end + 2.4, 0.0, 14.2, V_TR0, V_TR1)
    for u, w, y in ((0.0, 3.0, 8.4), (-3.7, 2.4, 7.4), (3.7, 2.4, 7.4)):
        pane(m, "door", (s_end + 2.4, zc + u), t, n, w, 0.0, y, "pointed")
        pane(m, "pc_gold", (s_end + 2.4, zc + u), t, n, w + 0.7, 9.0, 13.2)
    for z, s in ((V_TR0, -1), (V_TR1, 1)):
        for u in (-17.6, -13.2, 13.2, 17.6, 25.0) if s > 0 else (-17.6, -13.2):
            traceried(m, mat, (VX + u, z), (1.0, 0.0), (0.0, float(s)), 3.2, 24.0, 36.0, 2)
    m.frustum("pc_slate", VX, zc, 2.0, 1.6, V_RIDGE - 3.0, V_RIDGE + 4.0, seg=8)
    turned_profile(m, "copper_green", VX, zc, [(1.3, V_RIDGE + 4.0), (1.3, V_RIDGE + 8.5), (1.8, V_RIDGE + 8.6), (0.8, V_RIDGE + 15.0), (0.0, V_RIDGE + 26.0)], seg=8)


def scaffold(m, a, b, height, step=3.4, lift=4.0, deep=1.5):
    """A builder's scaffold of poles along the ground line a to b (x, z), its second row `deep` metres to the right."""
    t, _, ln = edge(a, b, (0.0, 0.0))
    n = (t[1], -t[0])
    count = max(1, round(ln / step))
    for k in range(count + 1):
        for d in (0.0, deep):
            x, z = a[0] + t[0] * ln * k / count + n[0] * d, a[1] + t[1] * ln * k / count + n[1] * d
            m.box("timber", x - 0.1, x + 0.1, 0.0, height + (1.5 if (k + int(d)) % 2 else 0.4), z - 0.1, z + 0.1)
    for j in range(1, int(height / lift) + 1):
        y = j * lift
        poly_prism(m, "timber", [(a[0] + n[0] * d + t[0] * u, a[1] + n[1] * d + t[1] * u) for u, d in ((-0.4, -0.1), (ln + 0.4, -0.1), (ln + 0.4, deep + 0.1),
                                                                                                    (-0.4, deep + 0.1))], y - 0.1, y)
    for k in range(count):
        y0 = (k % 3) * lift
        p, q = (ln * k / count, ln * (k + 1) / count)
        m.beam("timber", (a[0] + t[0] * p + n[0] * deep, y0, a[1] + t[1] * p + n[1] * deep), (a[0] + t[0] * q + n[0] * deep, y0 + 2 * lift, a[1] + t[1] * q + n[1] * deep), 0.12)


def vitus_shell(m, mat="pc_stone"):
    """The new half as Mocker left it in 1899: walls without vaults, tracery or roof, the first iron trusses, scaffolds."""
    wall, top = 1.3, 36.6
    zc = (V_TR0 + V_TR1) / 2
    m.box("paving", VX - V_HALF, VX + V_HALF, 0.0, 0.35, -62.0, V_TR1)
    m.box("paving", VX - 21.9, VX + 29.4, 0.0, 0.3, V_TR0, V_TR1)

    def open_wall(horizontal, at, inner, stops, holes, y0):
        """A wall with window openings: solid to y0, piers between the holes, a course over them. horizontal: along X."""
        def put(u0, u1, a, b):
            if u1 - u0 > 0.02:
                (m.box(mat, u0, u1, a, b, *sorted((at, inner))) if horizontal else m.box(mat, *sorted((at, inner)), a, b, u0, u1))
        put(stops[0], stops[1], 0.0, y0)
        put(stops[0], stops[1], 35.4, top)
        u = stops[0]
        for h0, h1 in holes:
            put(u, h0, y0, 35.4)
            u = h1
        put(u, stops[1], y0, 35.4)

    marks = [-62.0] + V_NAVE + [V_TR0]
    holes = [((a + b) / 2 - 2.5, (a + b) / 2 + 2.5) for a, b in zip(marks, marks[1:])]
    for s in (-1, 1):
        open_wall(False, VX + s * V_HALF, VX + s * (V_HALF - wall), (-62.0, V_TR0), holes, 21.8)
        for z in V_NAVE:                                                  # stumps where the pinnacles are to stand
            m.cbox(mat, VX + s * (V_HALF - 0.4), z, 1.2, 1.2, top, top + 1.4)
    for z, inner, s in ((V_TR0, V_TR0 + wall, -1), (V_TR1, V_TR1 - wall, 1)):
        open_wall(True, z, inner, (VX - 21.9, VX - V_HALF), [(VX - 19.2, VX - 16.0), (VX - 14.8, VX - 11.6)], 24.0)
        open_wall(True, z, inner, (VX + V_HALF, VX + 29.4), [(VX + 11.6, VX + 14.8), (VX + 16.0, VX + 19.2), (VX + 23.4, VX + 26.6)], 24.0)
    for x, inner in ((VX - 21.9, VX - 21.9 + wall), (VX + 29.4, VX + 29.4 - wall)):
        open_wall(False, x, inner, (V_TR0, V_TR1), [(zc - 3.7, zc + 3.7)], 17.0)
        for z in (V_TR0 + 0.4, V_TR1 - 0.4):
            m.frustum(mat, x + (0.6 if inner > x else -0.6), z, 1.5, 1.4, 0.0, 38.4, seg=8)
    # The Golden Gate of the 14th century, with its mosaic, before the new front.
    m.box("pc_stone_old", VX + 29.4, VX + 31.8, 0.0, 14.2, V_TR0, V_TR1)
    for u, w, y in ((0.0, 3.0, 8.4), (-3.7, 2.4, 7.4), (3.7, 2.4, 7.4)):
        pane(m, "door", (VX + 31.8, zc + u), (0.0, 1.0), (1.0, 0.0), w, 0.0, y, "pointed")
        pane(m, "pc_gold", (VX + 31.8, zc + u), (0.0, 1.0), (1.0, 0.0), w + 0.7, 9.0, 13.2)
    # The wall that has closed the choir since the Middle Ages, taken down when the two halves were joined.
    m.box("render_grey", VX - V_HALF, VX + V_HALF, 0.0, V_EAVE, V_TR1 - 0.9, V_TR1)
    g = [(VX - V_HALF - 0.4, V_EAVE), (VX + V_HALF + 0.4, V_EAVE), (VX, V_RIDGE + 0.4)]
    m.solid("render_grey", [(x, y, V_TR1 - 0.9) for x, y in g] + [(x, y, V_TR1) for x, y in g], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The roof's iron frame, begun from the west.
    trusses = [-60.6 + 3.65 * k for k in range(9)]
    for z in trusses:
        for s in (-1, 1):
            m.beam("iron", (VX + s * 5.2, top, z), (VX, 52.6, z), 0.32)
            m.beam("iron", (VX + s * 2.6, top, z), (VX + s * 2.6, 44.6, z), 0.2)
        m.beam("iron", (VX - 5.2, top + 0.15, z), (VX + 5.2, top + 0.15, z), 0.26)
        m.beam("iron", (VX - 2.7, 44.4, z), (VX + 2.7, 44.4, z), 0.22)
    for u, y in ((0.0, 52.6), (-2.7, 44.6), (2.7, 44.6)):
        m.beam("iron", (VX + u, y, trusses[0]), (VX + u, y, trusses[-1] + 1.8), 0.24)
    scaffold(m, (VX - 23.6, V_TR1 + 1.0), (VX - 23.6, V_TR0 - 1.0), 40.0)
    scaffold(m, (VX - 8.0, -52.0), (VX - 8.0, -20.0), 40.0, step=4.0)
    scaffold(m, (VX + 32.6, V_TR0 - 0.4), (VX + 32.6, V_TR1 + 0.4), 38.0)


def vitus_real(m, first=False):
    """The cathedral in its own axes (+X south, +Z east) about VITUS_OSM. first: as it stood from 1899, its new half a shell."""
    old, new = "pc_stone_old", "pc_stone"
    # The choir of the 14th century.
    vitus_vessel(m, old, V_TR1, V_APSE, V_CHOIR[:-1])
    for s in (-1, 1):
        vitus_chapels(m, old, s, V_TR1, V_APSE)
        for z0, z1 in zip([V_TR1] + V_CHOIR, V_CHOIR):
            vitus_bay(m, old, s, z0, z1)
        for z in V_CHOIR:
            vitus_buttress(m, old, z, s)
    vitus_chevet(m, old)
    vitus_great_tower(m)
    vitus_west_front(m)
    # The new half, 1873 to 1929: the nave's aisles, the tower taking the place of three of the south one's bays.
    marks = [-62.0] + V_NAVE + [V_TR0]
    roof = "zinc" if first else "pc_slate"
    vitus_chapels(m, new, -1, -62.0, V_TR0, roof=roof)
    vitus_chapels(m, new, 1, -62.0, VT_Z - VT_HALF, roof=roof)
    vitus_chapels(m, new, 1, VT_Z - VT_HALF, V_TR0, outer=VT_X - VT_HALF - VX + 0.1, roof=roof)
    for i, (z0, z1) in enumerate(zip(marks, marks[1:])):
        for s in (-1, 1):
            south = s > 0 and z1 > VT_Z - VT_HALF
            vitus_bay(m, new, s, z0, z1, high=not first, low=not south)
    for i, z in enumerate(V_NAVE):
        for s in (-1, 1):
            if s > 0 and z > VT_Z - VT_HALF - 1.0:
                continue
            vitus_buttress(m, new, z, s, full=not first, top=(17.5, 21.0, 19.0, 16.6, 18.0)[i] if first else 24.0)
    if first:
        vitus_shell(m)
        return
    vitus_vessel(m, new, -69.2, V_TR0 + 0.5, V_NAVE)
    vitus_transept(m)
    # The granite obelisk of 1928 in the court before it: here and not with the palace, so that it stands with the finished church only.
    m.cbox("concrete", 38.0, -68.0, 2.6, 2.6, 0.0, 1.2)
    m.frustum("concrete_light", 38.0, -68.0, 1.15, 0.85, 1.2, 15.6, seg=4)
    m.frustum("pc_gold", 38.0, -68.0, 0.85, 0.0, 15.6, 17.2, seg=4)


# --- the other pieces, in the castle's axes ---------------------------------------------------------------------------------

def old_palace_real(m):
    """The Old Royal Palace: the Vladislav Hall across its middle, the Diet before it, the Ludwig Wing to the south, All Saints'."""
    cream, red = "render_cream", "terracotta"
    wing(m, [(-55.5, 5.6), (-42.8, 4.2), (-35.5, 44.3), (-50.6, 49.0)], 18.0, 7.0, levels=((3.0, 5.6), (8.4, 11.0), (13.8, 16.2)), sides="abd", hips=(6.0, 0.0))
    # The hall: tall Renaissance windows under a very steep roof with two rows of dormers.
    wing(m, [(-40.0, 19.6), (24.6, 17.0), (24.6, 37.2), (-37.0, 39.0)], 18.5, 13.0, levels=((10.2, 16.2),), sides="ac", hips=(6.5, 6.5), w=3.0, step=8.6)
    for z in (-24.0, -12.0, 0.0, 12.0):
        for s in (-1, 1):
            x = 28.2 + s * 7.4
            m.box(cream, x - 1.0, x + 1.0, 19.0, 23.4, z - 1.0, z + 1.0)
            m.pyramid_roof(red, x - 1.3, x + 1.3, z - 1.3, z + 1.3, 23.4, 2.6)
    # The Diet and the Riders' Staircase towards St George's Square, and the entrance hall.
    wing(m, [(-15.0, -6.2), (10.2, -7.4), (10.4, 18.4), (-7.6, 19.2)], 15.0, 6.5, levels=((4.0, 9.0),), sides="abd", hips=(8.0, 8.0), w=2.2, step=5.2)
    wing(m, [(10.2, -0.8), (24.2, -1.0), (24.8, 17.6), (10.4, 18.4)], 13.0, 5.0, levels=((3.0, 8.5),), sides="ab", hips=(0.0, 5.0), w=2.0, step=5.0, head="pointed")
    # The Ludwig Wing, from whose windows the governors were thrown in 1618.
    wing(m, [(-37.0, 38.0), (-23.4, 38.0), (-22.4, 64.8), (-37.0, 64.8)], 20.0, 6.0, levels=((3.0, 5.4), (8.6, 11.4), (14.6, 17.6)), sides="bcd", hips=(0.0, 0.0), step=3.8)
    m.pyramid_roof(red, 50.0, 65.4, -37.5, -21.9, 20.05, 8.0)
    # The terrace over the lower floors, along the south front.
    wing(m, [(-22.6, 46.5), (59.8, 38.0), (60.2, 43.2), (-22.4, 55.4)], 7.0, 0.0, wall="stone_masonry", levels=((2.0, 4.6),), sides="c", step=6.0, trim=False)
    paved_at(m, 7.0, [(-22.4, 46.7), (59.6, 38.2), (60.0, 43.0), (-22.2, 55.2)])
    poly_prism(m, "render_cream", [(47.4, -12.6), (58.6, -12.6), (61.2, -8.4), (59.0, -4.4), (47.4, -4.4)], 0.0, 12.0)
    cap(m, "copper_green", [(47.4, -12.9), (58.9, -12.9), (61.6, -8.4), (59.3, -4.1), (47.4, -4.1)], 12.0, (54.0, -8.5), 16.5)
    # The church of All Saints: a Gothic choir with buttresses under a hipped roof.
    x0, x1 = 21.6, 34.4
    m.box("concrete_light", x0, x1, 0.0, 14.0, 24.6, 50.0)
    m.box("concrete_light", 17.2, 37.4, 0.0, 11.0, 24.6, 40.6)
    apse = [(x0, 50.0), (x1, 50.0), (32.6, 54.6), (28.0, 56.6), (23.4, 54.6)]
    poly_prism(m, "concrete_light", apse, 0.0, 14.0)
    p = [(x0 - 0.4, 14.0, 24.6), (x1 + 0.4, 14.0, 24.6), (x1 + 0.4, 14.0, 50.0), (x0 - 0.4, 14.0, 50.0), (28.0, 21.0, 24.6), (28.0, 21.0, 50.0)]
    m.solid(red, p, [(0, 1, 2, 3), (0, 3, 5, 4), (1, 2, 5, 4), (0, 1, 4), (3, 2, 5)])
    cap(m, red, [(x0 - 0.4, 50.0), (x1 + 0.4, 50.0), (33.0, 54.9), (28.0, 57.0), (23.0, 54.9)], 14.0, (28.0, 50.0), 21.0)
    for z in (43.0, 47.6):
        for s, x in ((-1, x0), (1, x1)):
            traceried(m, "concrete_light", (x, z), (0.0, 1.0), (float(s), 0.0), 2.4, 4.0, 12.4, 2)
            m.box("concrete_light", *sorted((x, x + s * 1.4)), 0.0, 11.5, z + 1.9, z + 2.8)
    for a, b in zip(apse[1:4], apse[2:5]):
        t, n, ln = edge(a, b, (28.0, 50.0))
        traceried(m, "concrete_light", ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), t, n, 2.2, 4.0, 12.4, 2)
    turned_profile(m, "copper_green", 28.0, 30.0, [(1.0, 20.0), (1.0, 23.0), (1.4, 23.2), (0.0, 28.0)], seg=8)
    paved(m, [(-42.5, 4.0), (-15.0, -6.0), (-7.6, 19.4), (-40.0, 20.0)], [(-23.0, 38.6), (24.0, 37.0), (24.0, 43.0), (-23.0, 47.0)])


def st_george_real(m):
    """St George's Basilica: the red Baroque front, the Romanesque nave with its two white towers, and the convent beside it."""
    white, red = "concrete_light", "terracotta"
    xc = -18.2
    west = ((1.0, 0.0), (0.0, -1.0))
    m.box(white, xc - 4.6, xc + 4.6, 0.0, 15.0, 48.0, 90.0)
    m.gable_roof(red, xc - 5.0, xc + 5.0, 48.0, 90.4, 15.0, 6.5, along="z")
    for s, x1 in ((-1, xc - 8.0), (1, xc + 8.2)):
        m.box(white, *sorted((xc + s * 4.6, x1)), 0.0, 8.6, 48.0, 88.0)
        x0 = xc + s * 4.6
        m.solid(red, [(x0, 8.6, 48.0), (x1, 8.6, 48.0), (x0, 11.6, 48.0), (x0, 8.6, 88.0), (x1, 8.6, 88.0), (x0, 11.6, 88.0)],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        for k in range(7):
            pane(m, "window", (xc + s * 4.6, 51.0 + 4.0 * k), (0.0, 1.0), (float(s), 0.0), 1.0, 12.2, 14.4, "round")
        pane_row(m, "window", (x1, 57.0), (x1, 74.0), (xc, 66.0), ((3.0, 6.4),), 1.1, 4.4, head="round")
    m.frustum(white, xc, 90.0, 4.1, 4.1, 0.0, 11.0, seg=12)
    m.frustum(red, xc, 90.0, 4.5, 0.0, 11.0, 15.0, seg=12)
    # The towers, white marl with rows of small arched openings, under stone pyramids.
    for x in (-27.4, -10.9):
        m.cbox(white, x, 79.5, 5.4, 5.4, 0.0, 29.5)
        for y in (11.5, 17.2, 22.4, 29.0):
            m.cbox(white, x, 79.5, 5.9, 5.9, y, y + 0.5)
        m.cbox("concrete", x, 79.5, 5.0, 5.0, 29.5, 30.0)
        m.solid(white, [(x - 2.8, 29.8, 76.7), (x + 2.8, 29.8, 76.7), (x + 2.8, 29.8, 82.3), (x - 2.8, 29.8, 82.3), (x, 40.0, 79.5)],
                [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])
        for t, n in (west, ((1.0, 0.0), (0.0, 1.0)), ((0.0, 1.0), (1.0, 0.0)), ((0.0, 1.0), (-1.0, 0.0))):
            p = (x + n[0] * 2.7, 79.5 + n[1] * 2.7)
            for y, us in ((13.0, (0.0,)), (18.4, (-0.9, 0.9)), (23.8, (-1.4, 0.0, 1.4))):
                for u in us:
                    pane(m, "window", (p[0] + t[0] * u, p[1] + t[1] * u), t, n, 0.95 if len(us) > 1 else 1.3, y, y + 3.2, "round")
    # The front of about 1670, brick red with white pilasters, volutes and a gable.
    front = "pc_george"
    m.box(front, xc - 8.2, xc + 8.2, 0.0, 13.2, 46.2, 48.4)
    m.box(front, xc - 5.2, xc + 5.2, 13.2, 19.6, 46.2, 48.4)
    m.solid(front, [(xc + a, y, z) for z in (46.4, 48.2) for a, y in ((-5.2, 19.6), (5.2, 19.6), (0.0, 23.4))], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    for s in (-1, 1):
        m.solid(front, [(xc + s * a, y, z) for z in (46.5, 48.1) for a, y in ((5.2, 13.2), (8.0, 13.2), (5.2, 17.6))], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    m.box("trim_white", xc - 8.6, xc + 8.6, 12.6, 13.4, 45.8, 48.4)
    m.box("trim_white", xc - 5.5, xc + 5.5, 19.2, 19.9, 45.9, 48.4)
    m.box("trim_white", xc - 8.4, xc + 8.4, 0.0, 1.0, 45.9, 46.2)
    for x in (-7.6, -4.7, -2.4, 2.4, 4.7, 7.6):
        m.box("trim_white", xc + x - 0.4, xc + x + 0.4, 1.0, 12.6, 45.85, 46.2)
        if abs(x) < 5:
            m.box("trim_white", xc + x - 0.35, xc + x + 0.35, 13.4, 19.2, 45.9, 46.2)
    pane(m, "door", (xc, 46.2), *west, 2.4, 0.0, 4.6, "round")
    pane(m, "window", (xc, 46.2), *west, 2.4, 6.4, 11.4, "round")
    pane(m, "window", (xc, 46.2), *west, 2.2, 14.2, 18.4, "round")
    for x in (-6.15, 6.15, -3.55, 3.55):
        pane(m, "window", (xc + x, 46.2), *west, 1.3, 3.0, 6.0, "round")
        pane(m, "window", (xc + x, 46.2), *west, 1.3, 8.2, 11.0)
    # The Baroque chapel of St John of Nepomuk at the front's right, and St Ludmila's beside the choir.
    m.box(front, -10.0, -3.6, 0.0, 10.5, 47.0, 55.2)
    m.box("trim_white", -10.0, -3.3, 10.0, 10.7, 46.7, 55.5)
    m.frustum(front, -6.8, 51.1, 3.0, 3.0, 10.7, 12.6, seg=8)
    turned_profile(m, "copper_green", -6.8, 51.1, [(3.3, 12.6), (2.9, 14.4), (1.6, 16.0), (0.7, 16.6), (0.7, 18.2), (0.0, 19.6)], seg=8)
    pane(m, "window", (-6.8, 47.0), *west, 1.8, 3.0, 8.0, "round")
    m.box(white, -10.0, -5.6, 0.0, 9.0, 73.2, 84.0)
    m.frustum(white, -8.2, 90.0, 3.9, 3.9, 0.0, 9.0, seg=8)
    m.frustum(red, -8.2, 90.0, 4.3, 0.0, 9.0, 13.5, seg=8)
    m.gable_roof(red, -10.4, -5.2, 73.0, 88.0, 9.0, 3.2, along="z")
    m.box(white, -10.0, -5.6, 0.0, 9.0, 84.0, 88.0)
    # The convent round its garth, and the ranges to the east that close the block.
    lv = ((2.0, 4.0), (5.8, 7.8), (9.4, 11.2))
    wing(m, [(43.0, -75.8), (95.4, -74.2), (94.0, -59.0), (44.0, -60.0)], 12.6, 5.5, levels=lv, step=3.8, hips=(7.0, 0.0), sides="acd")
    wing(m, [(43.6, -62.0), (45.8, -26.2), (51.8, -28.0), (50.0, -62.0)], 12.6, 4.0, levels=lv, step=3.8, sides="ac")
    wing(m, [(46.0, -32.6), (92.0, -31.6), (92.0, -26.0), (46.2, -26.8)], 12.6, 3.6, levels=lv, step=3.8, sides="ac")
    wing(m, [(87.4, -60.0), (87.0, -26.4), (98.0, -26.0), (98.4, -57.0)], 12.6, 4.6, levels=lv, step=3.8, sides="ac")
    wing(m, [(94.0, -69.6), (131.0, -68.4), (131.0, -56.0), (95.0, -56.8)], 13.0, 5.0, levels=lv, step=3.8, hips=(0.0, 0.0))
    wing(m, [(117.0, -60.0), (117.0, -29.0), (132.3, -24.0), (131.0, -60.0)], 13.0, 5.0, levels=lv, step=3.8, hips=(0.0, 0.0))
    wing(m, [(98.0, -39.4), (118.0, -38.8), (117.0, -29.0), (98.0, -28.8)], 13.0, 4.0, levels=lv, step=3.8, sides="ac")
    wing(m, [(103.0, -25.0), (130.0, -31.0), (132.4, -23.4), (103.0, -12.8)], 13.0, 4.6, levels=lv, step=3.8, hips=(4.0, 0.0), sides="acd")
    paved(m, [(-17.0, -57.6), (10.0, -56.0), (46.0, -37.0), (46.0, -3.0), (24.0, -1.4), (-15.0, -6.6)], [(50.0, -60.0), (87.0, -59.4), (87.0, -32.0), (51.6, -32.6)])


def rosenberg_real(m):
    """The Rosenberg Palace, later the Institute of Noblewomen, between Jirska Street and the gardens: three courts in a row."""
    lv = ((2.0, 4.2), (6.4, 8.6), (10.6, 12.8), (14.4, 16.0))
    k = dict(levels=lv, step=3.9, wall="pc_rosenberg")
    wing(m, [(44.0, 3.4), (95.0, -2.4), (98.0, 7.0), (46.0, 13.6)], 17.0, 5.5, hips=(6.0, 0.0), sides="acd", **k)
    wing(m, [(95.0, -2.4), (137.0, -14.8), (139.5, -5.0), (98.0, 7.0)], 17.0, 5.5, **k)
    wing(m, [(137.0, -14.8), (165.0, -20.6), (166.0, -11.0), (139.5, -5.0)], 17.0, 5.5, sides="a", **k)
    wing(m, [(165.0, -20.6), (202.0, -21.4), (201.6, -13.6), (166.0, -11.6)], 17.0, 5.5, **k)
    wing(m, [(60.0, 23.8), (100.0, 18.8), (98.5, 31.4), (59.8, 37.2)], 17.0, 5.5, hips=(0.0, 0.0), sides="acd", **k)
    wing(m, [(100.0, 18.8), (141.0, 8.6), (142.0, 25.4), (98.5, 31.4)], 17.0, 5.5, **k)
    wing(m, [(141.0, 8.6), (201.4, -2.6), (201.6, 13.4), (142.0, 25.4)], 17.0, 5.5, **k)
    wing(m, [(69.6, 9.0), (57.6, 10.0), (57.6, 30.0), (71.4, 28.0)], 17.0, 5.0, sides="a", **k)
    wing(m, [(98.0, 3.0), (100.0, 26.0), (111.4, 22.0), (108.4, 1.0)], 17.0, 5.0, **k)
    wing(m, [(139.0, -9.0), (141.4, 14.0), (165.8, 10.0), (164.0, -14.0)], 17.0, 6.0, **k)
    wing(m, [(185.0, -16.0), (186.8, 6.0), (201.6, 4.0), (201.6, -16.0)], 17.0, 5.0, sides="a", **k)
    # The portal of the institute, with its columns, towards the square.
    m.box("trim_white", -1.6, 1.8, 0.0, 7.0, 59.0, 66.0)
    for z in (59.8, 65.2):
        m.frustum("trim_white", -2.2, z, 0.5, 0.45, 0.0, 6.4, seg=8)
    m.box("trim_white", -2.9, 1.8, 6.4, 7.4, 58.6, 66.4)
    # The turrets along the garden front.
    for z, x in ((73.0, 37.0), (95.4, 33.6), (117.0, 29.8), (149.0, 22.6), (171.0, 17.8), (193.0, 15.2)):
        m.frustum("pc_rosenberg", x, z, 3.2, 3.2, 0.0, 14.0, seg=8)
        m.frustum("terracotta", x, z, 3.7, 0.0, 14.0, 18.0, seg=8)


def lobkowicz_real(m):
    """The Lobkowicz Palace at the castle's east end, round its court, down to the eastern gate."""
    lv = ((2.0, 4.6), (7.0, 9.8), (11.6, 13.4))
    k = dict(levels=lv, step=4.0)
    wing(m, [(202.6, -21.0), (252.0, -18.4), (250.0, -11.8), (202.6, -12.6)], 14.6, 4.6, hips=(4.0, 0.0), sides="acd", **k)
    wing(m, [(202.6, -20.0), (202.6, 13.0), (210.6, 11.6), (210.0, -18.0)], 14.6, 4.6, sides="ac", **k)
    wing(m, [(202.6, 1.0), (240.0, -1.0), (240.0, 9.8), (202.6, 13.4)], 14.6, 5.4, hips=(0.0, 0.0), **k)
    wing(m, [(230.0, -18.0), (230.4, 8.0), (240.6, 8.0), (239.6, -18.0)], 14.6, 4.8, sides="ac", **k)
    wing(m, [(249.0, -18.4), (239.0, 0.0), (250.4, 3.8), (262.4, -16.0)], 14.6, 5.0, sides="abcd", hips=(3.0, 4.0), **k)
    m.box("trim_white", -21.8, -20.4, 0.0, 6.0, 221.5, 227.0)
    pane(m, "door", (-21.8, 224.2), (0.0, 1.0), (-1.0, 0.0), 2.8, 0.0, 4.8, "round")
    # The terrace over the old castle steps, and the east gate beside the Black Tower.
    poly_prism(m, "stone_masonry", [(8.6, 258.6), (2.4, 252.4), (-15.8, 262.4), (-12.4, 269.4), (-7.8, 275.0)], 0.0, 4.0)
    poly_prism(m, "paving", [(8.2, 258.6), (2.6, 252.8), (-15.4, 262.6), (-12.2, 269.0), (-7.8, 274.4)], 4.0, 4.1)
    paved(m, [(203.0, -14.0), (240.0, -14.0), (240.0, 2.0), (203.0, 2.0)])


GOLDEN_WALLS = ["render_ochre", "shutter_blue", "render_pink", "whitewash", "render_sage", "brick_red", "render_cream", "render_ochre", "whitewash",
                "render_pink", "brick_yellow", "render_sage", "render_ochre", "shutter_blue", "render_cream", "render_pink"]
GOLDEN_ENDS = [151.6, 155.0, 160.1, 164.8, 170.1, 175.0, 179.8, 185.3, 190.4, 195.0, 199.0, 203.6, 213.7, 218.8, 228.7, 233.6, 243.4]


def golden_lane_real(m):
    """The north-east corner: the Golden Lane's little houses under the wall walk, the White Tower, Daliborka, the Burgrave's
    House, the Black Tower over the east gate, and the houses along Jirska Street."""
    red = "terracotta"
    front = lambda z: -69.8 + (z - 152.0) * 0.0411                        # the lane's south side: the houses follow the wall
    for i, (z0, z1) in enumerate(zip(GOLDEN_ENDS, GOLDEN_ENDS[1:])):
        x = front((z0 + z1) / 2) + 1.7
        eave = (2.9, 3.4, 2.7, 3.1, 2.8, 3.6)[i % 6]
        wall = GOLDEN_WALLS[i]
        m.box(wall, x - 3.4, x, 0.0, eave, z0 + 0.03, z1 - 0.03)
        p = [(x + 0.35, eave, z0), (x + 0.35, eave, z1), (x - 3.4, eave + 2.3, z1), (x - 3.4, eave + 2.3, z0), (x - 3.4, eave, z0), (x - 3.4, eave, z1)]
        m.solid(red, p, [(0, 1, 2, 3), (0, 1, 5, 4), (4, 5, 2, 3), (0, 3, 4), (1, 2, 5)])
        t, n = (0.0, 1.0), (1.0, 0.0)
        door = z0 + (0.28 if i % 2 else 0.72) * (z1 - z0)
        pane(m, "door", (x, door), t, n, 0.95, 0.0, 2.0, "round" if i % 3 == 0 else "flat")
        for f in ((0.62, 0.84) if i % 2 else (0.14, 0.40)):
            u = z0 + f * (z1 - z0)
            pane(m, "trim_white", (x, u), t, n, 1.1, 0.85, 1.95)
            pane(m, "window", (x, u), t, n, 0.8, 1.0, 1.8, proud=0.13)
        m.cbox("whitewash", x - 2.4, z0 + 0.5 * (z1 - z0), 0.55, 0.55, eave + 1.2, eave + 3.0)
    # The wall behind them with its covered defence walk.
    for a, b in ((151.6, 199.0), (199.0, 243.4), (243.4, 259.4)):
        xa, xb = front(a) - 1.7, front(b) - 1.7
        wing(m, [(a, xa - 2.3), (b, xb - 2.3), (b, xb), (a, xa)], 7.4, 1.9, wall="whitewash", levels=((5.6, 6.5),), sides="ac", w=0.7, step=3.4, trim=False, over=0.3)
    wall_between(m, "stone_masonry", (-68.8, 259.0), (-57.6, 263.6), 1.8, 0.0, 6.5)
    wall_between(m, "stone_masonry", (-57.6, 263.6), (-46.4, 264.8), 1.8, 0.0, 6.5)
    # The White Tower and Daliborka, round towers of about 1490, prisons both.
    m.frustum("stone_masonry", -74.0, 145.2, 5.4, 5.2, 0.0, 13.0, seg=14)
    m.frustum(red, -74.0, 145.2, 6.0, 0.0, 13.0, 19.5, seg=14)
    wing(m, [(136.0, -73.8), (151.6, -73.2), (151.6, -68.6), (139.0, -68.4)], 7.4, 2.4, wall="whitewash", trim=False)
    m.frustum("stone_masonry", -79.0, 268.2, 5.4, 5.2, 0.0, 14.5, seg=14)
    m.frustum(red, -79.0, 268.2, 5.9, 0.0, 14.5, 20.0, seg=14)
    for a in range(0, 14, 2):
        b = 2 * math.pi * a / 14
        for cx, cz, y in ((-74.0, 145.2, 9.4), (-79.0, 268.2, 10.4)):
            r = 5.3 * math.cos(math.pi / 14)
            pane(m, "window", (cx + r * math.sin(b), cz + r * math.cos(b)), (math.cos(b), -math.sin(b)), (math.sin(b), math.cos(b)), 0.8, y, y + 1.6, proud=0.16)
    wing(m, [(263.6, -73.0), (264.4, -64.6), (271.4, -65.4), (270.6, -74.0)], 6.0, 3.0, wall="stone_masonry", trim=False, levels=((2.4, 4.0),), sides="ac")
    wall_between(m, "stone_masonry", (-64.6, 268.6), (-46.6, 273.6), 1.4, 0.0, 4.0)
    # The Supreme Burgrave's House with its white Renaissance gables, now the Toy Museum.
    wing(m, [(207.6, -63.2), (240.2, -61.8), (239.4, -51.2), (207.8, -51.4)], 9.6, 6.5, wall="whitewash", levels=((2.0, 4.2), (5.8, 8.2)), sides="abcd", step=3.4, trim=False)
    for z in (213.0, 221.0, 229.0, 236.0):
        p = [(-51.2, 9.6, z - 2.6), (-51.2, 9.6, z + 2.6), (-51.2, 14.2, z), (-56.6, 9.6, z - 2.6), (-56.6, 9.6, z + 2.6), (-56.6, 14.2, z)]
        m.solid("whitewash", p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        pane(m, "window", (-51.2, z), (0.0, 1.0), (1.0, 0.0), 1.1, 10.4, 12.2)
    m.box("whitewash", -51.4, -47.4, 0.0, 6.0, 222.0, 226.6)
    m.pyramid_roof(red, -51.8, -47.0, 221.6, 227.0, 6.0, 3.0)
    # The Black Tower, square and dark, and the guard house against it.
    black = [(-33.6, 255.2), (-34.2, 266.0), (-21.0, 264.2), (-22.4, 253.4)]
    poly_prism(m, "concrete_dark", black, 0.0, 27.0)
    poly_prism(m, "concrete_dark", black, 26.2, 27.2, grow=0.4)
    cap(m, red, [(-34.4, 254.4), (-35.0, 266.8), (-20.2, 264.9), (-21.6, 252.6)], 27.2, (-27.8, 259.7), 36.0)
    for a, b in zip(black, black[1:] + black[:1]):
        pane_row(m, "window", a, b, (-27.8, 259.7), ((9.0, 11.0), (17.0, 19.0), (23.0, 25.0)), 1.0, 5.0, margin=3.4)
    wing(m, [(256.8, -46.4), (265.4, -45.4), (265.8, -34.4), (255.2, -33.8)], 11.0, 5.0, wall="render_cream", levels=((2.0, 4.0), (6.4, 8.6)), sides="acd", hips=(4.0, 0.0))
    # The houses between the lane and Jirska Street.
    lv = ((1.8, 3.8), (5.4, 7.4))
    wing(m, [(147.4, -61.8), (167.0, -65.8), (167.0, -51.8), (147.0, -49.0)], 9.0, 5.0, levels=lv, sides="acd", hips=(5.0, 0.0), step=3.4)
    wing(m, [(167.0, -65.8), (174.8, -65.2), (174.6, -51.4), (167.0, -51.8)], 8.6, 4.4, wall="whitewash", levels=lv, sides="abc", step=3.4)
    wing(m, [(131.4, -62.0), (147.2, -61.8), (146.6, -50.6), (131.6, -52.0)], 6.0, 4.0, wall="whitewash", levels=((1.8, 3.8),), sides="ac", step=3.6)
    wing(m, [(144.6, -36.0), (163.8, -42.6), (164.0, -29.2), (144.8, -27.6)], 12.0, 5.0, levels=((2.0, 4.0), (5.8, 7.8), (9.2, 11.0)), sides="acd", hips=(5.0, 0.0), step=3.6)
    wing(m, [(163.8, -43.0), (180.5, -43.4), (180.6, -29.8), (164.2, -29.2)], 9.4, 5.0, wall="render_ochre", levels=lv, sides="abc", hips=(0.0, 5.0), step=3.6)
    wing(m, [(179.0, -61.4), (189.4, -61.8), (189.4, -49.2), (179.0, -49.6)], 7.6, 4.0, wall="render_pink", levels=lv[:1], sides="abcd", hips=(4.0, 4.0), step=3.4)
    wing(m, [(189.4, -62.0), (207.4, -62.4), (207.6, -52.4), (189.4, -51.6)], 7.6, 4.0, levels=lv[:1], sides="ac", step=3.4)
    wing(m, [(185.2, -52.0), (183.0, -29.8), (189.4, -29.6), (191.8, -52.0)], 7.6, 3.4, levels=lv[:1], sides="abc", hips=(0.0, 3.0), step=3.4)
    # The lane and the street, down to the gate.
    paved(m, [(131.0, -28.0), (150.0, -27.4), (202.0, -29.6), (202.0, -21.4), (165.0, -20.8), (131.0, -13.0)], [(202.0, -48.0), (254.0, -48.0), (253.6, -21.0), (240.0, -19.6), (202.0, -21.4)],
          [(152.0, -68.0), (243.0, -64.4), (243.0, -62.0), (175.0, -65.0), (152.0, -66.2)])


def powder_tower_real(m):
    """The north side behind the cathedral: the Powder Tower (Mihulka), Vikarska Street, the Chapter Deanery and the New Provost's House."""
    red = "terracotta"
    m.frustum("stone_masonry", -82.4, -71.4, 9.2, 9.0, 0.0, 26.0, seg=20)
    m.frustum("stone_masonry", -82.4, -71.4, 9.5, 9.5, 25.2, 26.0, seg=20)
    m.frustum(red, -82.4, -71.4, 10.0, 0.0, 26.0, 35.0, seg=20)
    for k in range(0, 20, 2):
        a = 2 * math.pi * k / 20
        r = 9.05 * math.cos(math.pi / 20)
        for y in ((8.0, 18.5) if k % 4 else (13.0, 21.5)):
            pane(m, "window", (-82.4 + r * math.sin(a), -71.4 + r * math.cos(a)), (math.cos(a), -math.sin(a)), (math.sin(a), math.cos(a)), 1.0, y, y + 1.8, proud=0.18)
    lv1, lv2 = ((1.6, 3.6),), ((1.8, 3.8), (5.2, 7.2))
    wing(m, [(-143.4, -80.4), (-98.0, -79.0), (-98.2, -66.2), (-143.8, -64.2)], 7.0, 5.0, wall="whitewash", levels=lv1, step=3.8)
    wing(m, [(-142.4, -63.8), (-101.8, -66.0), (-102.0, -59.6), (-142.6, -56.6)], 7.4, 3.4, wall="render_ochre", levels=lv2, step=3.6, sides="bcd", hips=(0.0, 0.0))
    wing(m, [(-98.0, -79.6), (-80.2, -79.0), (-81.0, -61.0), (-101.4, -60.4)], 9.0, 5.0, levels=lv2, step=3.6, sides="ac")
    wing(m, [(-80.0, -72.0), (-59.2, -68.4), (-58.8, -59.4), (-80.8, -61.0)], 7.6, 4.0, wall="whitewash", levels=lv2, step=3.6)
    wing(m, [(-59.2, -68.6), (-17.0, -70.6), (-17.4, -58.2), (-58.8, -59.4)], 9.4, 5.0, wall="render_pink", levels=lv2, step=3.6)
    wing(m, [(-16.8, -76.8), (-1.4, -76.0), (-1.2, -56.2), (-17.2, -58.0)], 9.0, 5.0, wall="render_ochre", levels=lv2, step=3.6, hips=(0.0, 5.0))
    wing(m, [(-1.2, -70.0), (13.4, -76.0), (12.2, -57.8), (-1.2, -56.2)], 8.6, 4.6, wall="whitewash", levels=lv2, step=3.6)
    wing(m, [(12.0, -57.8), (44.2, -52.2), (45.6, -37.0), (10.2, -40.2)], 11.0, 5.5, levels=((1.8, 3.8), (5.0, 7.0), (8.2, 10.0)), sides="abcd", hips=(6.0, 6.0), step=3.6)
    paved(m, [(-139.0, -56.8), (-102.0, -60.0), (-17.0, -58.4), (-17.0, -47.0), (-139.0, -47.0)])


def castle_piece(asset_id, build, at=CASTLE_OSM, heading=CASTLE_HEADING):
    """Where the piece's finished model has its origin, as a [location]."""
    lat, lon = origin_at(build, asset_id, at[0], at[1], heading, finish_build=True)
    return dict(latitude=lat, longitude=lon, heading_deg=heading)


def castle_asset(asset_id, name, description, real_name, build, osm, storeys, jobs, capacity, stay, points, note=None, at=CASTLE_OSM, heading=CASTLE_HEADING):
    loc = castle_piece(asset_id, build, at, heading)
    if osm:
        loc["osm"] = osm

    @landmark(asset_id, name, description, real_name, loc, storeys=storeys, jobs=jobs, basement_levels=0, depth_m=8.0)
    def built(m):
        build(m)
        finish(m, asset_id)
    # the pieces are one attraction: the terms of the one with the most points (the palace), the capacities added up, the tickets
    # averaged by capacity, so the castle's one ticket stands on every piece
    attraction(asset_id, "landmark", capacity, 9, 17, "daily", 14, stay, points=points,
               note=note or "One ticket covers the whole castle: 14 euros on each piece. The hours and the capacity are estimates.")


castle_asset(
    CASTLE_ID, "New Royal Palace of Prague Castle",
    "The ranges that Maria Theresa's builders joined into one palace round the honour court and the second court of Prague Castle and along "
    "200 m of its south front, today the seat of the Czech president. The Matthias Gate of 1614 stands in the west front, the Spanish "
    "Hall over the Deer Moat, and the chapel of the Holy Cross in the second court.",
    "Novy kralovsky palac", palace_real, "way/1568419131", 4, 200, 1500, 180, 250,
    note="One ticket covers the whole castle: about 350 CZK (14 euros), an estimate, as are the hours and the capacity. The stay is the whole castle's.")
VITUS_NOTE = "One ticket covers the whole castle: 14 euros on each piece. The hours are OSM's (November to March), the capacity is an estimate."
castle_asset(
    VITUS_ID, "St Vitus Cathedral",
    "The cathedral of Prague, begun in 1344 by Matthias of Arras and Peter Parler and finished in 1929: the dark Gothic choir with its double "
    "flying buttresses and ring of chapels, the great south tower under its green Baroque helm, the Golden Gate with its mosaic, and the lighter "
    "nave and west front with two spires of 82 m that Josef Mocker and Kamil Hilbert added.",
    "Katedrala svateho Vita", vitus_real, "way/1568419039", 1, 40, 3500, 60, 200, note=VITUS_NOTE, at=VITUS_OSM, heading=VITUS_HEADING)
castle_asset(
    VITUS_1899_ID, "St Vitus Cathedral, unfinished (1899)",
    "St Vitus as it stood when its architect Josef Mocker died in January 1899: the Gothic choir and the great south tower of the 14th "
    "century, the west front with its two spires finished in 1892, and between them the walls of the new nave and transept, without vaults, "
    "tracery or buttresses, under the first trusses of an iron roof.",
    "Katedrala svateho Vita", lambda m: vitus_real(m, first=True), "way/1568419039", 1, 40, 2000, 40, 150,
    note="The choir served as the church. The hours and the capacity are estimates.", at=VITUS_OSM, heading=VITUS_HEADING)
castle_asset(
    "prague-castle-old-royal-palace", "Old Royal Palace",
    "The palace of the kings of Bohemia, south-east of the cathedral: Benedikt Rejt's Vladislav Hall of about 1500 with its tall windows under a steep "
    "roof, the Ludwig Wing from whose window two governors were thrown in 1618, the Diet, the Riders' Staircase, and the church of All Saints.",
    "Stary kralovsky palac", old_palace_real, "way/1568419129", 3, 40, 1400, 45, 120)
castle_asset(
    "prague-castle-st-george", "St George's Basilica and Convent",
    "The oldest church standing in Prague Castle, founded about 920 and rebuilt after a fire in 1142: a Romanesque basilica with two white "
    "towers behind a red Baroque front, and the first convent in Bohemia round its garth.",
    "Bazilika svateho Jiri", st_george_real, "way/1568419057", 3, 30, 800, 30, 90)
castle_asset(
    "prague-castle-rosenberg-palace", "Rosenberg Palace",
    "The palace of the Rosenberg family on the castle's south side, made over from 1753 into the Institute of Noblewomen: three courts in a row "
    "between Jirska Street and the gardens.",
    "Rozmbersky palac", rosenberg_real, "relation/28649", 5, 25, 600, 30, 60)
castle_asset(
    "prague-castle-lobkowicz-palace", "Lobkowicz Palace",
    "The easternmost palace of Prague Castle, rebuilt in the Baroque style in the 17th century round an arcaded court, and a museum of the "
    "Lobkowicz family's collections, beside the steps down from the east gate.",
    "Lobkovicky palac", lobkowicz_real, "relation/3367881", 4, 30, 600, 45, 60)
castle_asset(
    "prague-castle-golden-lane", "Golden Lane and its towers",
    "A row of tiny coloured houses built into the arches of the castle's north wall from the 16th century, between the White Tower and Daliborka, "
    "two round prison towers, with the Burgrave's House, the square Black Tower over the east gate and the houses along Jirska Street.",
    "Zlata ulicka", golden_lane_real, "way/1568419097", 2, 25, 1200, 40, 100)
castle_asset(
    "prague-castle-powder-tower", "Powder Tower and Vikarska Street",
    "The largest of the round towers on the castle's north side, built about 1490 for its cannon and later a bell founder's and alchemist's workshop, "
    "also called Mihulka, with the houses of Vikarska Street, the Chapter Deanery and the New Provost's House behind the cathedral.",
    "Prasna vez", powder_tower_real, "way/1568419103", 2, 10, 400, 20, 50)

CASTLE_REST = ["prague-castle-old-royal-palace", "prague-castle-st-george", "prague-castle-rosenberg-palace", "prague-castle-lobkowicz-palace",
               "prague-castle-golden-lane", "prague-castle-powder-tower"]
PACK["sites"][CASTLE_ID] = {
    "name": "Prague Castle", "real_name": "Prazsky hrad", "main": CASTLE_ID,
    "description": "The largest ancient castle complex in the world, on the hill above the Vltava, the seat of Czech rulers for a thousand years: "
                   "558 m from the Matthias Gate to the Black Tower, with the New Royal Palace round its courts, St Vitus Cathedral, finished in 1929, "
                   "the Old Royal Palace with the Vladislav Hall, St George's Basilica, two noble palaces and the Golden Lane.",
    "pieces": [CASTLE_ID, VITUS_ID] + CASTLE_REST, "ground": "hill"}
PACK["stages"][CASTLE_ID] = {
    "upgrade": 85,                                       # the cathedral's vaults, roofs, tracery, buttresses and south front
    "earlier": [{
        "id": "prague-castle-1899", "name": "Prague Castle (1899)", "real_name": "Prazsky hrad", "main": CASTLE_ID,
        "description": "Prague Castle while its cathedral was still a building site: the Gothic choir and tower at one end, the new west front with "
                       "its two spires at the other, and between them a nave and a transept without vaults or roof. It was finished in 1929.",
        "pieces": [CASTLE_ID, VITUS_1899_ID] + CASTLE_REST, "ground": "hill", "since": "1899", "price": 1420}]}


# =============================================================================
# Palace of Culture and Science, Warsaw
# =============================================================================
#
# Symmetric about its own centre line (the OSM outline is mirror symmetric across it), so no X mirror. +Z is the front,
# towards ul. Marszalkowska, bearing 249.9 degrees (the outline's short axis, 20.1 degrees off the street grid's).

PKIN_ID = "palace-of-culture-and-science"
PKIN_H = 237.0
PKIN_LAT, PKIN_LON, PKIN_HEADING = 52.2317111, 21.0059392, 249.9
# The outline of the palace (OSM relation 1319250, outer ring of 234 points) simplified to 75 with Douglas-Peucker at 4 m,
# as (z, x) metres from the middle of its smallest enclosing rectangle (216.1 by 267.2 m).
PKIN_RING = [(66.6, 40.2), (83.6, 37.3), (97.8, 26.4), (108.0, -0.3), (97.2, -27.4), (64.7, -41.8), (64.8, -64.7), (72.2, -67.5), (68.1, -78.9), (72.1, -122.7), (59.8, -125.4), (55.4, -133.5), (42.1, -133.5), (38.2, -125.1), (22.0, -121.9), (21.9, -112.2), (31.3, -110.9), (31.1, -74.6), (0.1, -74.7), (0.1, -61.0), (-10.0, -69.9), (-25.4, -70.0), (-29.9, -60.9), (-35.0, -60.9), (-35.0, -75.5), (-67.2, -75.6), (-67.1, -110.7), (-57.9, -111.7), (-58.4, -124.2), (-92.4, -133.6), (-96.2, -125.1), (-107.9, -121.9), (-108.0, -109.9), (-102.9, -109.8), (-107.9, -65.8), (-97.2, -63.3), (-94.8, -55.1), (-73.7, -55.2), (-71.1, -63.3), (-52.4, -64.3), (-54.3, -20.7), (-69.9, -20.5), (-69.9, 21.4), (-54.2, 21.5), (-52.5, 65.1), (-71.1, 64.4), (-73.7, 56.0), (-94.8, 56.2), (-97.1, 64.4), (-108.0, 67.1), (-108.0, 79.0), (-102.8, 79.0), (-107.9, 123.0), (-96.0, 125.8), (-92.0, 133.5), (-73.8, 131.2), (-73.8, 126.2), (-57.6, 121.9), (-57.5, 112.0), (-66.8, 110.3), (-66.6, 76.1), (-35.0, 76.2), (-34.9, 63.7), (-25.9, 72.1), (-10.2, 72.1), (-0.8, 63.9), (-0.8, 76.1), (30.8, 76.2), (30.7, 110.6), (21.7, 113.2), (21.7, 121.7), (37.6, 125.6), (42.3, 133.2), (56.7, 133.3), (72.8, 122.6)]


def extrude(m, mat, ring_zx, y0, y1):
    """A prism of any simple polygon, (z, x) corners, from y0 to y1: the top by ear clipping, the sides as quads."""
    pts = [(x, z) for z, x in ring_zx]
    area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    if area < 0:
        pts.reverse()
    n = len(pts)
    for i in range(n):
        (xa, za), (xb, zb) = pts[i], pts[(i + 1) % n]
        dx, dz = xb - xa, zb - za
        length = math.hypot(dx, dz)
        nx, nz = dz / length, -dx / length                      # outward for a counter-clockwise polygon
        mid = ((xa + xb) / 2 - nx, (y0 + y1) / 2, (za + zb) / 2 - nz)
        m.face(mat, [(xa, y0, za), (xb, y0, zb), (xb, y1, zb), (xa, y1, za)], mid)

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    idx = list(range(n))
    guard = 0
    while len(idx) > 3 and guard < 10000:
        guard += 1
        for k in range(len(idx)):
            i0, i1, i2 = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]
            a, b, c = pts[i0], pts[i1], pts[i2]
            if cross(a, b, c) <= 1e-9:
                continue
            inside = False
            for j in idx:
                if j in (i0, i1, i2):
                    continue
                p = pts[j]
                if cross(a, b, p) >= -1e-9 and cross(b, c, p) >= -1e-9 and cross(c, a, p) >= -1e-9:
                    inside = True
                    break
            if inside:
                continue
            m.face(mat, [(a[0], y1, a[1]), (b[0], y1, b[1]), (c[0], y1, c[1])], ((a[0] + b[0] + c[0]) / 3, y1 - 1.0, (a[1] + b[1] + c[1]) / 3))
            idx.pop(k)
            break
        else:
            break
    if len(idx) == 3:
        a, b, c = (pts[i] for i in idx)
        m.face(mat, [(a[0], y1, a[1]), (b[0], y1, b[1]), (c[0], y1, c[1])], ((a[0] + b[0] + c[0]) / 3, y1 - 1.0, (a[1] + b[1] + c[1]) / 3))


@landmark(
    PKIN_ID, "Palace of Culture and Science",
    "Warsaw's tallest building, a gift of the Soviet Union built in 1952 to 1955 (Lev Rudnev): a stepped tower of 42 floors "
    "rising to a roof at 187.68 m and a spire to 237 m, with four clock faces, on a podium of wings that holds theatres, "
    "cinemas, museums, offices and the Congress Hall. The model draws the OSM outline's footprint, the stepped tower and the "
    "corner pavilions; a terrace on the 30th floor at 114 m is open to visitors. Its front faces ul. Marszalkowska.",
    "Palac Kultury i Nauki",
    dict(latitude=PKIN_LAT, longitude=PKIN_LON, heading_deg=PKIN_HEADING, osm="relation/1319250"),
    storeys=42, jobs=3000, basement_levels=1, depth_m=8.0)
def pkin(m):
    # The podium: the whole outline, 30 m high, with a parapet.
    extrude(m, "concrete_light", PKIN_RING, 0.0, 30.0)
    # The wing ends: higher corner pavilions at the four outer corners.
    for sx in (-1, 1):
        for z in (-94.0, 62.0):
            m.cbox("concrete_light", sx * 118.0, z, 20.0, 24.0, 30.0, 42.0)
            m.cbox("concrete_dark", sx * 118.0, z, 22.0, 26.0, 42.0, 43.5)
            spire(m, "concrete_light", sx * 118.0, z, 5.0, 43.5, 58.0, seg=4, steps=3)
    # The tower: stepped, with corner buttresses, from the podium to the roof at 187.68 m.
    cz = -3.0
    steps = ((30.0, 66.0, 26.0), (66.0, 96.0, 21.5), (96.0, 128.0, 17.0), (128.0, 160.0, 13.0), (160.0, 187.68, 9.5))
    for y0, y1, h in steps:
        m.box("concrete_light", -h, h, y0, y1, cz - h, cz + h)
        m.box("concrete_dark", -h - 0.8, h + 0.8, y1, y1 + 1.6, cz - h - 0.8, cz + h + 0.8)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.box("concrete", sx * h - 1.8 if sx < 0 else sx * h - 0.0, sx * h + 0.0 if sx < 0 else sx * h + 1.8, y0, y1, cz + sz * h - (1.8 if sz < 0 else 0.0), cz + sz * h + (0.0 if sz < 0 else 1.8))
        # window rows: the facades' bays
        for side in (-1, 1):
            for k in range(-int(h // 5), int(h // 5) + 1):
                m.box("window", side * h - 0.1, side * h + 0.1, y0 + 3.0, y1 - 3.0, cz + k * 4.5 - 1.0, cz + k * 4.5 + 1.0)
                m.box("window", k * 4.5 - 1.0, k * 4.5 + 1.0, y0 + 3.0, y1 - 3.0, cz + side * h - 0.1, cz + side * h + 0.1)
    # The four clock faces, 6.3 m, under the crown.
    for side in (-1, 1):
        m.box("trim_white", side * 9.6, side * 9.9, 168.0, 174.3, cz - 3.15, cz + 3.15)
        m.box("trim_white", -3.15, 3.15, 168.0, 174.3, cz + side * 9.6 if side > 0 else cz + side * 9.9, cz + side * 9.9 if side > 0 else cz + side * 9.6)
    # The crown and the spire to 237 m.
    m.box("concrete_dark", -7.0, 7.0, 189.28, 197.0, cz - 7.0, cz + 7.0)
    m.frustum("concrete_light", 0, cz, 6.0, 4.0, 197.0, 206.0, seg=8)
    m.frustum("steel", 0, cz, 2.4, 0.6, 206.0, 222.0, seg=8)
    banded(m, 0, cz, 222.0, PKIN_H - 2.0, 0.5, 3, seg=6)
    m.frustum("steel", 0, cz, 0.4, 0.0, PKIN_H - 2.0, PKIN_H, seg=4)
    beacon(PKIN_ID, m, 0.0, 207.0, cz + 3.0)
    beacon(PKIN_ID, m, 0.0, PKIN_H - 3.0, cz)


attraction(PKIN_ID, "landmark", 3000, 10, 20, "daily", 8, 60,
           note="The terrace on the 30th floor at 114 m (Wikipedia); the hours, the ticket (about 8 euros) and the capacity are estimates, not read from the palace's pages.")

# =============================================================================
# Vitosha Mountain TV Tower (Kopitoto), Sofia
# =============================================================================

VITOSHA_ID = "vitosha-tv-tower"
VIT_H = 186.0                     # OSM way 230625827 (height=186), Wikipedia
VIT_CONCRETE = 108.0              # the concrete shaft (German Wikipedia)
VIT_LONG, VIT_SHORT = 6.91, 8.33  # the outline's apothems: its three long sides and its three short ones (OSM way 230625827)
# The outline's area centroid, and its heading: a short side faces 0.6 degrees (the six sides' normals, three ways round).
VIT_LAT, VIT_LON, VIT_HEADING, VIT_OSM = 42.6368975, 23.2438504, 0.6, "way/230625827"


def vit_hex(s):
    """The plan of the shaft, scaled by s: a hexagon with three long sides and three short ones, nearly a triangle, a short
    side facing +Z. Symmetric about the Z axis, so the game's mirrored X leaves it the same."""
    lines = [(math.radians(60.0 * k), (VIT_SHORT if k % 2 == 0 else VIT_LONG) * s) for k in range(6)]
    pts = []
    for k in range(6):
        (t0, d0), (t1, d1) = lines[k], lines[(k + 1) % 6]
        a0, b0, a1, b1 = math.sin(t0), math.cos(t0), math.sin(t1), math.cos(t1)
        det = a0 * b1 - a1 * b0
        pts.append(((d0 * b1 - d1 * b0) / det, (a0 * d1 - a1 * d0) / det))
    return pts


def vit_slab(m, mat, s0, s1, y0, y1):
    """A piece of the shaft or a basket: the plan at scale s0 at y0 and s1 at y1."""
    lo, hi = vit_hex(s0), vit_hex(s1)
    p = [(x, y0, z) for x, z in lo] + [(x, y1, z) for x, z in hi]
    m.solid(mat, p, [tuple(range(6)), tuple(range(6, 12))] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)])


# Levels (estimates: no source gives them): the lower basket at the foot, the shaft between, the upper basket at the top of
# the concrete, and the four antenna platforms in a ring between the two baskets (German Wikipedia gives their order).
VIT_LOW = (0.0, 14.0)             # the lower basket, the outline's plan (four storeys)
VIT_UP = (92.0, 106.0)            # the upper basket, under the top of the concrete at 108 m
VIT_PLATFORMS = (40.0, 52.0, 64.0, 76.0)
VIT_BASKET = 0.95                 # the upper basket's plan against the outline


def vit_shaft_scale(y):
    """The shaft between the baskets: 0.6 of the outline above the lower basket to 0.5 under the top (an estimate)."""
    y0 = VIT_LOW[1]
    return 0.6 + (0.5 - 0.6) * (y - y0) / (VIT_CONCRETE - y0)


@landmark(
    VITOSHA_ID, "Vitosha TV Tower (Kopitoto)",
    "Sofia's television tower on Kopitoto, a rock outcrop of Vitosha mountain above the city at 1,348 m, built in 1985 and 1986 to "
    "replace the old Sofia tower: a reinforced concrete shaft of 17 storeys, hexagonal with three sides drawn out so it is nearly "
    "triangular, rising 108 m with two hexagonal baskets and four antenna platforms between them, and a steel antenna above to "
    "186 m. It carries the capital's television and radio. Not open to visitors.",
    "ТВ кула Копитото",
    dict(latitude=VIT_LAT, longitude=VIT_LON, heading_deg=VIT_HEADING, osm=VIT_OSM),
    broadcast=dict(antenna_height_m=180.0, tv_range_km=70.0, tv_channels=3, radio_range_km=80.0, radio_stations=10),
    storeys=17, jobs=20, basement_levels=1, depth_m=8.0)
def vitosha(m):
    # The lower basket at the foot of the shaft (German Wikipedia: a basket at the foot and one at the top, both hexagonal),
    # drawn to the OSM outline, four storeys of glazed bands between solid rims, then narrowing to the shaft.
    y0, y1 = VIT_LOW
    vit_slab(m, "concrete_dark", 1.02, 1.02, y0, y0 + 1.0)
    for k in range(4):
        a = y0 + 1.0 + k * 3.25
        vit_slab(m, "glass", 0.98, 0.98, a, a + 2.25)
        vit_slab(m, "concrete_light", 1.0, 1.0, a + 2.25, a + 3.25)
    vit_slab(m, "concrete_dark", 1.0, vit_shaft_scale(y1) * 1.05, y1, y1 + 2.0)
    # Doors in the short side facing +Z (stylised).
    d = VIT_SHORT * 0.98
    m.box("door", -2.4, 2.4, y0 + 1.0, y0 + 4.0, d - 0.1, d + 0.06)
    # The shaft, in pieces so its faces stay planar enough.
    ys = [y1] + list(VIT_PLATFORMS) + [VIT_UP[0] - 3.0, VIT_UP[1], VIT_CONCRETE]
    for a, b in zip(ys, ys[1:]):
        vit_slab(m, "concrete", vit_shaft_scale(a), vit_shaft_scale(b), a, b)
    # The four antenna platforms in a ring round the shaft between the baskets, carrying radio-relay dishes.
    for i, y in enumerate(VIT_PLATFORMS):
        s = vit_shaft_scale(y) * 1.6
        vit_slab(m, "concrete_light", s, s, y, y + 0.8)
        for x, z in vit_hex(s * 0.92)[i % 2::2]:
            m.cbox("paint_grey", x, z, 1.2, 1.2, y + 0.8, y + 3.4)
    # The upper basket: a chamfered underside, glazed storeys between rims, and a roof stepping in to the shaft's top.
    u0, u1 = VIT_UP
    vit_slab(m, "concrete_dark", vit_shaft_scale(u0 - 3.0), VIT_BASKET, u0 - 3.0, u0)
    for k in range(4):
        a = u0 + k * 3.5
        vit_slab(m, "concrete_light", VIT_BASKET, VIT_BASKET, a, a + 1.0)
        vit_slab(m, "glass", VIT_BASKET * 0.97, VIT_BASKET * 0.97, a + 1.0, a + 3.5)
    vit_slab(m, "concrete_dark", VIT_BASKET, vit_shaft_scale(VIT_CONCRETE) * 1.05, u1, VIT_CONCRETE)
    # The top of the concrete at 108 m and the steel antenna to 186 m, red and white (German Wikipedia).
    vit_slab(m, "concrete_dark", vit_shaft_scale(VIT_CONCRETE) * 0.8, vit_shaft_scale(VIT_CONCRETE) * 0.8, VIT_CONCRETE, VIT_CONCRETE + 1.0)
    m.frustum("steel", 0, 0, 2.2, 1.6, VIT_CONCRETE + 1.0, 150.0, seg=10)
    banded(m, 0, 0, 150.0, 180.0, 1.1, 5, seg=8)
    m.frustum("steel", 0, 0, 0.5, 0.0, 180.0, VIT_H, seg=6)
    dishes(m, 115.0, 2.2, 3, 2.2)
    dishes(m, 130.0, 2.0, 3, 1.8, start=0.9)
    for x, z in vit_hex(VIT_BASKET)[1::2][:2]:
        beacon(VITOSHA_ID, m, x * 0.95, u1, z * 0.95)
    beacon(VITOSHA_ID, m, 0.0, 149.0, 0.0)
    beacon(VITOSHA_ID, m, 0.0, VIT_H - 3.0, 0.0)


attraction(VITOSHA_ID, "landmark", 0, 0, 0, "daily", 0, 0, none=True,
           note="Not open to visitors (German Wikipedia).")


# =============================================================================
# Kapellbruecke and the Wasserturm, Lucerne
# =============================================================================

KAPELL_ID = "kapellbruecke"
KAP_REF = (47.0515, 8.3073)       # the point the outlines below are measured from, east and north in metres
# The footway along the bridge (OSM way 265741898), south-west bank to the Kapellplatz end: it bends twice.
KAP_PATH = [(-49.05, -64.26), (-50.89, -49.85), (-6.08, -17.12), (7.44, 1.36), (67.4, 90.0)]
# The Wasserturm's outline (OSM way 35862663), octagonal and a little irregular, its west side touching the bridge.
KAP_TOWER = [(-5.06, -19.77), (-2.77, -18.14), (2.97, -18.57), (7.18, -23.0), (7.03, -29.01), (2.48, -33.41), (-3.78, -33.07),
             (-8.15, -28.34), (-8.12, -26.36), (-7.73, -22.42)]
KAP_TOWER_H = 35.0                # German Wikipedia and OSM (height=35)
KAP_TOWER_ROOF = 12.0             # OSM roof:height=12, a pyramidal roof
KAP_DECK = 4.0                    # the walkway above the Reuss (estimate)
KAP_WALK = 1.5                    # half the walkway: OSM width=3
KAP_HALF = 2.3                    # half the roof: the OSM outline is about 4.6 m wide
KAP_EAVE = 2.3                    # the eaves above the walkway (estimate; OSM gives the building height=2.5)
KAP_RIDGE = 3.6                   # the ridge above the walkway (estimate)
KAP_BAY = 8.0                     # the spacing of the roof's posts and painted panels drawn (estimate)
# The 27 yokes in the river (the city of Lucerne), by the stretch of the path and the metres along it: 8 on pairs of stone posts, from
# the first bend to the third, and 19 of oak piles, before and after them. The places are read from photographs (estimates to about a
# metre): 3 timber ones by the south bank, the stone ones 11 m apart, then a timber one every 6.9 m but for the boats' passage, 10 m
# clear between two pairs. The bridge's north end rests on the quay.
KAP_STONE = [(0, 14.5), (1, 11.1), (1, 22.2), (1, 33.3), (1, 44.4), (2, 0.0), (2, 11.45), (3, 0.0)]
KAP_TIMBER = [(0, 3.6), (0, 7.4), (0, 11.0)] + [(3, t) for t in (6.9, 13.8, 20.7, 27.6, 34.4, 41.2, 48.1, 54.9, 61.7, 67.9, 69.7, 79.6, 81.4,
                                                                 88.2, 94.6, 101.0)]
KAP_BURNT_FROM, KAP_BURNT_TO = (1, 22.2), (3, 79.6)       # the yokes the bridge heads that the fire of 1993 spared end on


def along(m, mat, a, b, section, ext=0.0):
    """A straight piece between ground points a and b (x east, z north): the convex cross section [(u, y), ...] (u to the
    right of the direction a to b) carried from a to b, each end pushed out by ext so bent pieces meet."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    ln = math.hypot(dx, dz)
    fx, fz = dx / ln, dz / ln
    rx, rz = fz, -fx
    ax, az = a[0] - fx * ext, a[1] - fz * ext
    bx, bz = b[0] + fx * ext, b[1] + fz * ext
    n = len(section)
    p = [(ax + rx * u, y, az + rz * u) for u, y in section] + [(bx + rx * u, y, bz + rz * u) for u, y in section]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def kapell_point(k, t):
    """The point t metres along the path's k-th stretch (from its end if t is negative)."""
    (ax, az), (bx, bz) = KAP_PATH[k], KAP_PATH[k + 1]
    ln = math.hypot(bx - ax, bz - az)
    f = (t if t >= 0 else ln + t) / ln
    return ax + (bx - ax) * f, az + (bz - az) * f


# What the fire of 1993 left of the walkway: from the south bank to 22 m past the first bend, and the last 27 m to the
# Kapellplatz (the sources say the two bridge heads; the lengths are estimates).
KAP_SOUTH_END = kapell_point(*KAP_BURNT_FROM)
KAP_NORTH_END = kapell_point(*KAP_BURNT_TO)


def kapell_yokes(burnt):
    """The yokes of the burnt middle, or of the rest, in order: (number, x, z, the path's direction there, stone or not)."""
    out = []
    for i, (k, t) in enumerate(sorted(KAP_STONE + KAP_TIMBER)):
        if burnt != (KAP_BURNT_FROM < (k, t) < KAP_BURNT_TO):
            continue
        (ax, az), (bx, bz) = KAP_PATH[k], KAP_PATH[k + 1]
        ln = math.hypot(bx - ax, bz - az)
        out.append((i, *kapell_point(k, t), (bx - ax) / ln, (bz - az) / ln, (k, t) in KAP_STONE))
    return out


def kapell_yoke(m, x, z, fx, fz, stone, mat, tops, cap):
    """One yoke: a pair of stone posts or three piles up to the heights tops, and the cross beam under the deck if it has one."""
    rx, rz = fz, -fx
    if stone:
        for u in (-1.3, 1.3):
            along(m, "concrete", (x - fx * 0.35, z - fz * 0.35), (x + fx * 0.35, z + fz * 0.35),
                  [(u - 0.5, 0.0), (u + 0.5, 0.0), (u + 0.35, KAP_DECK - 1.0), (u - 0.35, KAP_DECK - 1.0)])
    else:
        for u, top in zip((-1.2, 0.0, 1.2), tops):
            m.beam(mat, (x + rx * u, 0.0, z + rz * u), (x + rx * u, top, z + rz * u), 0.35)
    if cap:
        m.beam(mat, (x - rx * 1.7, KAP_DECK - 1.0, z - rz * 1.7), (x + rx * 1.7, KAP_DECK - 1.0, z + rz * 1.7), 0.3)


def kapell_ruin(m):
    """The burnt middle: the yokes in the river, the timber ones charred, their cross beams, and what is left of the deck on some."""
    d, char = KAP_DECK, "paint_black"
    for i, x, z, fx, fz, stone in kapell_yokes(True):
        kapell_yoke(m, x, z, fx, fz, stone, char, [d - 0.6 - 0.35 * ((i * 5 + j * 3) % 4) for j in range(3)], i % 3)
        if i % 4 == 1:                                        # a stretch of the deck's beams, down in the water at one end
            rx, rz = fz, -fx
            for u in (-0.9, 0.7):
                m.beam(char, (x + rx * u, d - 1.1, z + rz * u), (x + fx * 6.5 + rx * u, 0.2, z + fz * 6.5 + rz * u), 0.28)
    # The two raw ends: charred deck beams, wall plates and ridge sticking out of the standing roofs.
    for (x, z), k, s in ((KAP_SOUTH_END, 1, 1.0), (KAP_NORTH_END, 3, -1.0)):
        (ax, az), (bx, bz) = KAP_PATH[k], KAP_PATH[k + 1]
        ln = math.hypot(bx - ax, bz - az)
        fx, fz = s * (bx - ax) / ln, s * (bz - az) / ln
        w = KAP_HALF - 0.4
        for u, y, out in ((-w, d - 0.3, 2.4), (0.0, d - 0.3, 1.6), (w, d - 0.3, 2.9), (-w, d + KAP_EAVE - 0.15, 1.3), (w, d + KAP_EAVE - 0.15, 2.0),
                          (0.0, d + KAP_RIDGE - 0.3, 1.5)):
            m.beam(char, (x - fx * 0.5 + fz * u, y, z - fz * 0.5 - fx * u), (x + fx * out + fz * u, y - 0.12 * out, z + fz * out - fx * u), 0.24)


def kapell_real(m, burnt=False):
    """Drawn in real axes (+X east, +Z north) about KAP_REF. burnt: as the fire of August 1993 left it."""
    d = KAP_DECK
    stretches = list(zip(KAP_PATH, KAP_PATH[1:]))
    if burnt:
        stretches = [stretches[0], (KAP_PATH[1], KAP_SOUTH_END), (KAP_NORTH_END, KAP_PATH[4])]
        kapell_ruin(m)
    for _, x, z, fx, fz, stone in kapell_yokes(False) + ([] if burnt else kapell_yokes(True)):
        kapell_yoke(m, x, z, fx, fz, stone, "timber_dark", [d - 0.6] * 3, True)
    for a, b in stretches:
        ext = KAP_HALF * 0.5
        # The deck, the walkway's planks, the side walls (a solid parapet with open bays above) and the roof.
        along(m, "timber_dark", a, b, [(-KAP_HALF + 0.3, d - 0.6), (KAP_HALF - 0.3, d - 0.6), (KAP_HALF - 0.3, d), (-KAP_HALF + 0.3, d)], ext)
        along(m, "timber", a, b, [(-KAP_WALK, d), (KAP_WALK, d), (KAP_WALK, d + 0.05), (-KAP_WALK, d + 0.05)], ext)
        for s in (-1, 1):
            u0, u1 = sorted((s * (KAP_HALF - 0.45), s * (KAP_HALF - 0.3)))
            along(m, "timber", a, b, [(u0, d), (u1, d), (u1, d + 1.0), (u0, d + 1.0)], ext)
            along(m, "timber_dark", a, b, [(u0, d + KAP_EAVE - 0.3), (u1, d + KAP_EAVE - 0.3), (u1, d + KAP_EAVE), (u0, d + KAP_EAVE)], ext)
        along(m, "roof_red", a, b, [(-KAP_HALF, d + KAP_EAVE), (KAP_HALF, d + KAP_EAVE), (0.0, d + KAP_RIDGE)], ext)
        # Posts carrying the roof, and the triangular panels in the roof trusses.
        dx, dz = b[0] - a[0], b[1] - a[1]
        ln = math.hypot(dx, dz)
        fx, fz, rx, rz = dx / ln, dz / ln, dz / ln, -dx / ln
        n = max(1, int(ln / KAP_BAY))
        for k in range(n + 1):
            t = ln * k / n
            cx, cz = a[0] + fx * t, a[1] + fz * t
            for s in (-1, 1):
                px, pz = cx + rx * s * (KAP_HALF - 0.38), cz + rz * s * (KAP_HALF - 0.38)
                m.beam("timber", (px, d + 1.0, pz), (px, d + KAP_EAVE - 0.3, pz), 0.18)
            p0 = (cx - rx * (KAP_HALF - 0.6), d + KAP_EAVE - 0.1, cz - rz * (KAP_HALF - 0.6))
            p1 = (cx + rx * (KAP_HALF - 0.6), d + KAP_EAVE - 0.1, cz + rz * (KAP_HALF - 0.6))
            p2 = (cx, d + KAP_RIDGE - 0.35, cz)
            m.solid("poster", [p0, p1, p2, (p0[0] + fx * 0.05, p0[1], p0[2] + fz * 0.05), (p1[0] + fx * 0.05, p1[1], p1[2] + fz * 0.05),
                               (p2[0] + fx * 0.05, p2[1], p2[2] + fz * 0.05)], [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The Wasserturm: an octagonal stone tower standing in the river, 23 m of wall under a pyramidal roof 12 m high.
    cx = sum(p[0] for p in KAP_TOWER) / len(KAP_TOWER)
    cz = sum(p[1] for p in KAP_TOWER) / len(KAP_TOWER)
    wall = KAP_TOWER_H - KAP_TOWER_ROOF
    plinth = [(cx + (x - cx) * 1.06, cz + (z - cz) * 1.06) for x, z in KAP_TOWER]
    poly_prism(m, "concrete_dark", plinth, 0.0, 1.5)
    poly_prism(m, "brick_yellow", KAP_TOWER, 1.5, wall)
    eave = [(cx + (x - cx) * 1.08, cz + (z - cz) * 1.08) for x, z in KAP_TOWER]
    n = len(eave)
    p = [(x, wall, z) for x, z in eave] + [(cx, KAP_TOWER_H, cz)]
    m.solid("roof_red", p, [tuple(range(n))] + [(i, (i + 1) % n, n) for i in range(n)])
    # Small windows, slits low down and larger openings under the roof (stylised).
    for (ax, az), (bx, bz) in zip(KAP_TOWER, KAP_TOWER[1:] + KAP_TOWER[:1]):
        if math.hypot(bx - ax, bz - az) < 4.0:
            continue
        mx, mz = (ax + bx) / 2, (az + bz) / 2
        ox, oz = (mx - cx), (mz - cz)
        ol = math.hypot(ox, oz)
        ox, oz = ox / ol * 0.08, oz / ol * 0.08
        for y0, y1, w in ((9.0, 11.0, 0.35), (17.0, 19.5, 0.6)):
            tx, tz = (bx - ax) / math.hypot(bx - ax, bz - az) * w, (bz - az) / math.hypot(bx - ax, bz - az) * w
            m.solid("window", [(mx - tx, y0, mz - tz), (mx + tx, y0, mz + tz), (mx + tx + ox, y0, mz + tz + oz), (mx - tx + ox, y0, mz - tz + oz),
                               (mx - tx, y1, mz - tz), (mx + tx, y1, mz + tz), (mx + tx + ox, y1, mz + tz + oz), (mx - tx + ox, y1, mz - tz + oz)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def kapell_deck_line(asset_id=KAPELL_ID, path=None):
    """The walkway's line in the finished model's axes: mirrored, then moved as finish() moved the model."""
    sx, sz = SHIFTS[asset_id]
    return [(round(-x - sx, 2) + 0.0, KAP_DECK + 0.05, round(z - sz, 2) + 0.0) for x, z in path or KAP_PATH]


KAP_UNDER = KAP_DECK - 1.15       # the underside: the yokes' cross beams under the deck (1.0 m down, 0.3 m deep)


def kapell_clearance(asset_id=KAPELL_ID):
    """[clearance]: the Wasserturm a solid (its outline's box, 35 m), the deck's underside along the walkway's bent line
    (points [x, z, underside]), as wide as the roof, deep to its ridge; the river under it stays open."""
    sx, sz = SHIFTS[asset_id]
    xs = [x for x, _ in KAP_TOWER]
    zs = [z for _, z in KAP_TOWER]
    cx, cz = (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2
    tower = (round(-cx - sx, 2) + 0.0, round(cz - sz, 2) + 0.0, round((max(xs) - min(xs)) / 2, 2), round((max(zs) - min(zs)) / 2, 2),
             KAP_TOWER_H)
    deck = [(x, z, KAP_UNDER) for x, _, z in kapell_deck_line(asset_id)]
    return clearance_table([tower], deck, KAP_HALF, KAP_DECK + KAP_RIDGE - KAP_UNDER)


KAP_LAT, KAP_LON = origin_at(lambda m: (kapell_real(m), finish(m, KAPELL_ID)), KAPELL_ID, KAP_REF[0], KAP_REF[1], 0.0)
KAP_ATTRACTION = "\n".join([
    "# A public footbridge, open day and night and free; the Wasserturm is rarely open (German Wikipedia), so it is not counted. "
    "The capacity and the stay are estimates.",
    "[attraction]", 'kind = "landmark"', 'points = "auto"', "capacity = 6000", "open = 0.0", "close = 24.0", 'days = "daily"',
    "stay = 20", "outdoor = true", ""]) + "\n"


@landmark(
    KAPELL_ID, "Kapellbrücke and Wasserturm",
    "Lucerne's covered wooden footbridge across the Reuss where it leaves the lake, built about 1365: 204.7 m with its end roofs, "
    "bent twice on its way from the south bank to the Kapellplatz, with triangular paintings under its roof, most of them burnt in "
    "the fire of August 1993 after which the bridge was rebuilt in 1994. It passes the Wasserturm, an octagonal stone tower 35 m "
    "high standing in the river, older than the bridge, once a prison, treasury and archive.",
    "Kapellbrücke",
    dict(latitude=KAP_LAT, longitude=KAP_LON, heading_deg=0.0, osm="way/396669328"),
    storeys=1, jobs=0, basement_levels=0, depth_m=4.0)
def kapellbruecke(m):
    kapell_real(m)
    finish(m, KAPELL_ID)
    EXTRA[KAPELL_ID] = (deck_table("path", kapell_deck_line(), network="path", preset="core.footpath") + "\n" + kapell_clearance()
                        + "\n" + KAP_ATTRACTION)


KAPELL_1993_ID = "kapellbruecke-1993"
KAP93_LAT, KAP93_LON = origin_at(lambda m: (kapell_real(m, burnt=True), finish(m, KAPELL_1993_ID)), KAPELL_1993_ID, KAP_REF[0], KAP_REF[1], 0.0)


@landmark(
    KAPELL_1993_ID, "Kapellbrücke after the fire (1993)",
    "What the fire of the night of 17 to 18 August 1993 left of Lucerne's covered bridge: the two bridge heads under their roofs, the "
    "Wasserturm, and between them charred piles in the Reuss. Most of the painted panels were lost. The bridge was rebuilt at once "
    "and opened again on 14 April 1994.",
    "Kapellbrücke",
    dict(latitude=KAP93_LAT, longitude=KAP93_LON, heading_deg=0.0, osm="way/396669328"),
    storeys=1, jobs=0, basement_levels=0, depth_m=4.0)
def kapellbruecke_1993(m):
    kapell_real(m, burnt=True)
    finish(m, KAPELL_1993_ID)
    south, north = [KAP_PATH[0], KAP_PATH[1], KAP_SOUTH_END], [KAP_NORTH_END, KAP_PATH[4]]
    EXTRA[KAPELL_1993_ID] = (
        deck_table("path-south", kapell_deck_line(KAPELL_1993_ID, south), network="path", preset="core.footpath", join="start") + "\n"
        + deck_table("path-north", kapell_deck_line(KAPELL_1993_ID, north), network="path", preset="core.footpath", join="end") + "\n"
        + kapell_clearance(KAPELL_1993_ID) + "\n"
        + KAP_ATTRACTION.replace("A public footbridge, open day and night and free; the Wasserturm is rarely open (German Wikipedia), so it is not counted.",
                                 "Seen from the quays: nobody crosses.").replace("capacity = 6000", "capacity = 2000"))


PACK["stages"][KAPELL_ID] = {
    "upgrade": 4.4,                                      # 3.4 million Swiss francs, 1994
    "earlier": [
        {"id": "kapellbruecke-1898", "pieces": [KAPELL_ID], "since": "1898", "price": 9, "name": "Kapellbrücke before the fire (1898)",
         "description": "The covered bridge of about 1365 at the length it has had since its last shortening, a few metres at the right bank "
                        "about 1898, with a triangular painting on each of its roof trusses. Most of it burnt in August 1993."},
        {"id": KAPELL_1993_ID, "pieces": [KAPELL_1993_ID], "since": "1993-08", "loss": True, "rebuild": 5}]}


# =============================================================================
# Grande Dixence Dam, Valais
# =============================================================================

DIXENCE_ID = "grande-dixence-dam"
DIX_REF = (46.0812, 7.403)        # the point the outline below is measured from, east and north in metres
DIX_CREST_Y = 2365.0              # the crest above the sea (Wikipedia)
DIX_H = 285.0                     # Wikipedia, OSM height=285
DIX_CREST_W = 15.0                # Wikipedia
# The dam's outline (OSM way 26306915), east and north of DIX_REF: its first 9 points and its last 76 run round the foot
# and the abutments; points 8 to 17 are the crest along its upstream face, from the west end to the east.
DIX_RING = [(-291.8, -27.0), (-305.0, -41.8), (-342.0, -75.7), (-340.2, -79.5), (-346.0, -86.3), (-351.0, -96.5), (-345.5, -101.6),
            (-340.0, -109.4), (-334.8, -105.5), (-275.4, -48.8), (-179.6, -46.4), (-168.1, -48.6), (-63.5, -63.3), (-28.9, -68.7),
            (-17.1, -70.7), (197.4, -102.2), (318.9, -105.3), (324.3, -105.4), (323.9, -97.4), (323.6, -95.2), (326.3, -92.5),
            (326.3, -81.2), (319.4, -81.7), (317.5, -87.5), (296.1, -81.1), (278.3, -77.6), (270.1, -66.6), (260.3, -63.4),
            (250.3, -61.4), (246.5, -57.1), (233.8, -52.0), (232.8, -45.8), (227.4, -43.2), (226.5, -39.2), (215.7, -35.0),
            (206.8, -35.4), (198.7, -34.6), (194.1, -28.8), (194.7, -21.6), (189.6, -18.7), (185.7, -17.4), (187.7, -0.4),
            (182.0, 1.4), (181.8, 8.8), (176.2, 11.3), (175.3, 16.7), (165.8, 27.8), (166.1, 38.3), (157.6, 40.0), (157.9, 49.7),
            (155.8, 59.6), (152.0, 62.2), (149.0, 66.9), (139.6, 69.4), (127.7, 72.0), (119.9, 74.0), (105.8, 78.8), (92.8, 88.7),
            (85.0, 99.4), (82.5, 106.5), (76.0, 112.5), (68.1, 114.8), (59.2, 114.8), (43.9, 110.6), (31.3, 98.6), (26.6, 95.3),
            (21.8, 86.7), (12.8, 80.9), (-3.1, 73.2), (-9.1, 79.4), (-11.9, 77.8), (-14.0, 68.5), (-28.1, 62.8), (-37.6, 63.2),
            (-87.4, 46.3), (-95.7, 37.8), (-109.1, 33.5), (-118.0, 32.2), (-127.1, 28.7), (-141.4, 23.3), (-157.3, 19.8),
            (-169.9, 18.4), (-180.3, 12.2), (-189.6, 8.0), (-207.0, 5.3), (-214.4, 3.1), (-224.1, -4.0), (-231.0, -10.8),
            (-242.5, -15.8), (-252.7, -19.1), (-260.3, -20.9), (-273.0, -22.0), (-282.3, -23.8)]
DIX_CREST = DIX_RING[8:18]
DIX_TOE = DIX_RING[17:] + DIX_RING[:9]
DIX_STEP = 10.0                   # the sections are cut every 10 m or less along the crest


def dix_stations():
    """Points along the crest (every vertex, and every DIX_STEP between) with the unit normal into the valley (left of the
    crest walked from west to east; the bisector at a vertex)."""
    seg_n = []
    for (ax, az), (bx, bz) in zip(DIX_CREST, DIX_CREST[1:]):
        ln = math.hypot(bx - ax, bz - az)
        seg_n.append((-(bz - az) / ln, (bx - ax) / ln))
    out = []
    for i, ((ax, az), (bx, bz)) in enumerate(zip(DIX_CREST, DIX_CREST[1:])):
        ln = math.hypot(bx - ax, bz - az)
        n = max(1, int(math.ceil(ln / DIX_STEP)))
        for k in range(n + (1 if i == len(seg_n) - 1 else 0)):
            t = k / n
            if k == 0 and i > 0:
                nx, nz = seg_n[i - 1][0] + seg_n[i][0], seg_n[i - 1][1] + seg_n[i][1]
                nl = math.hypot(nx, nz)
                normal = (nx / nl, nz / nl)
            else:
                normal = seg_n[i]
            out.append(((ax + (bx - ax) * t, az + (bz - az) * t), normal))
    return out


def dix_reach(p, n):
    """How far the ray from p along n runs inside the outline before it meets the foot (the outline's other side)."""
    best = None
    for (ax, az), (bx, bz) in zip(DIX_TOE, DIX_TOE[1:]):
        ex, ez = bx - ax, bz - az
        det = n[0] * (-ez) - n[1] * (-ex)
        if abs(det) < 1e-9:
            continue
        rx, rz = ax - p[0], az - p[1]
        t = (rx * (-ez) - rz * (-ex)) / det
        u = (n[0] * rz - n[1] * rx) / det
        if t > 0.5 and -1e-9 <= u <= 1 + 1e-9 and (best is None or t < best):
            best = t
    return best if best is not None else DIX_CREST_W


def dix_sections():
    """Each station's crest point, normal, base width and height: the base width is the outline's depth there, and the
    height follows from the 200 m base under the 285 m height, the downstream face's slope taken from the deepest section."""
    st = [(p, n, dix_reach(p, n)) for p, n in dix_stations()]
    slope = (max(w for _, _, w in st) - DIX_CREST_W) / DIX_H
    out = []
    for p, n, w in st:
        cw = min(DIX_CREST_W, w * 0.6)
        h = min(DIX_H, max(2.0, (w - cw) / slope))
        out.append((p, n, max(w, cw + 1.0), cw, h))
    return out


def dixence_real(m):
    """Drawn in real axes (+X east, +Z north) about DIX_REF, heights above the sea."""
    top = DIX_CREST_Y
    secs = dix_sections()
    for (pa, na, wa, ca, ha), (pb, nb, wb, cb, hb) in zip(secs, secs[1:]):
        def corners(p, n, w, c, h):
            return [(p[0], top - h, p[1]), (p[0], top, p[1]), (p[0] + n[0] * c, top, p[1] + n[1] * c),
                    (p[0] + n[0] * w, top - h, p[1] + n[1] * w)]
        q = corners(pa, na, wa, ca, ha) + corners(pb, nb, wb, cb, hb)
        m.solid("concrete", q, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        # The crest road's surface and its parapets, 1.1 m high on either side.
        for u0, u1, mat, y1 in ((0.0, 0.5, "concrete_light", top + 1.1), (ca - 0.5, ca, "concrete_light", top + 1.1),
                                (0.5, ca - 0.5, "asphalt", top + 0.05)):
            v0, v1 = u0 * cb / ca, u1 * cb / ca
            q = [(pa[0] + na[0] * u0, top, pa[1] + na[1] * u0), (pa[0] + na[0] * u1, top, pa[1] + na[1] * u1),
                 (pa[0] + na[0] * u1, y1, pa[1] + na[1] * u1), (pa[0] + na[0] * u0, y1, pa[1] + na[1] * u0),
                 (pb[0] + nb[0] * v0, top, pb[1] + nb[1] * v0), (pb[0] + nb[0] * v1, top, pb[1] + nb[1] * v1),
                 (pb[0] + nb[0] * v1, y1, pb[1] + nb[1] * v1), (pb[0] + nb[0] * v0, y1, pb[1] + nb[1] * v0)]
            m.solid(mat, q, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # Darker lift joints across the downstream face every 30 m of height (stylised), where the face is that tall.
    for (pa, na, wa, ca, ha), (pb, nb, wb, cb, hb) in zip(secs, secs[1:]):
        for drop in range(30, 285, 30):
            if drop >= min(ha, hb) - 1.0:
                continue
            fa = ca + (wa - ca) * drop / ha
            fb = cb + (wb - cb) * drop / hb
            y = top - drop
            q = [(pa[0] + na[0] * fa, y, pa[1] + na[1] * fa), (pa[0] + na[0] * (fa + 0.25), y - 0.6, pa[1] + na[1] * (fa + 0.25)),
                 (pb[0] + nb[0] * (fb + 0.25), y - 0.6, pb[1] + nb[1] * (fb + 0.25)), (pb[0] + nb[0] * fb, y, pb[1] + nb[1] * fb),
                 (pa[0] + na[0] * (fa - 0.3), y - 0.3, pa[1] + na[1] * (fa - 0.3)), (pb[0] + nb[0] * (fb - 0.3), y - 0.3, pb[1] + nb[1] * (fb - 0.3))]
            m.solid("concrete_dark", q, [(0, 1, 2, 3), (0, 4, 5, 3), (1, 4, 5, 2), (0, 1, 4), (3, 2, 5)])


DIX_LAT, DIX_LON = origin_at(lambda m: (dixence_real(m), finish(m, DIXENCE_ID)), DIXENCE_ID, DIX_REF[0], DIX_REF[1], 0.0)


@landmark(
    DIXENCE_ID, "Grande Dixence Dam",
    "The concrete gravity dam at the head of the Val des Dix in Valais, built from 1950 to 1961 by 3,000 workers: 285 m high, "
    "the tallest gravity dam in the world, its crest 700 m long and 15 m wide at 2,365 m above the sea, 200 m thick at its base, "
    "6 million cubic metres of concrete. It holds back the Lac des Dix, 400 million cubic metres fed by 100 km of tunnels, for "
    "the power stations of Fionnay, Nendaz and Bieudron. Visitors walk along its crest in summer.",
    "Barrage de la Grande Dixence",
    dict(latitude=DIX_LAT, longitude=DIX_LON, heading_deg=0.0, osm="way/26306915"),
    structure=dict(datum="sea"),
    storeys=1, jobs=30, basement_levels=0, depth_m=8.0)
def grande_dixence(m):
    dixence_real(m)
    finish(m, DIXENCE_ID)


attraction(DIXENCE_ID, "landmark", 1500, 9, 18, "daily", 0, 120, outdoor=True,
           note="The crest walk and the information pavilion (OSM node 8923297655: 09:00 to 18:00 every day, free) in summer; the "
                "dam's guided tours are paid and are not counted. The capacity and the stay are estimates. Visits are summer only: the access "
                "road closes for the winter and reopens in early June (visit-grande-dixence.ch, read 8 December 2026), but "
                "[attraction] has no season, so it is open every day of the year in the game.")


def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_central_europe.py")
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
        text = f.read().replace("europe_city.py", "landmarks_central_europe.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
