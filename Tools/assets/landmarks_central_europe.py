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
read on 6 December 2026. A figure marked "memory" is from memory and approximate; one marked "estimate" is mine. The
position of each is the middle of the smallest rectangle enclosing its OSM outline (or the OSM point), derived from the
geometry, never from memory. Nominatim answered every request with an error (HTTP 629 from its cache) all through the
session, so the geometry was read from the Overpass API instead (same OSM data), with the same User-Agent.

- Hungarian Parliament Building, Budapest (Imre Steindl, 1885 to 1904): 268 m long, 123 m wide (Wikipedia; the OSM
  relation 3199085 is 265.8 by 118.7 m, taken for the model: 266 by 118.6), 96 m high (the dome's spire), 691 rooms.
  The long axis bears 6 degrees (along the Danube) and the main front faces the river, east: heading 96. Stylised, not
  verified: the 16-sided drum and dome (drum 31 m across: memory), the wings' heights, the two chambers and corner towers'
  positions, the pinnacles, the steps. Symmetric about its centre line, so no X mirror.
- Prague Castle and St Vitus Cathedral (OSM ways 1568419131 and 1568419039): the outline's rectangle is 558.3 by 183.5 m,
  its long axis bearing 70.8 degrees, and the heading is that axis (+Z east), as for the Alhambra. The wall is the outline
  simplified to 28 points (Douglas-Peucker at 8 m), 11 m high, 3 m thick, with a tower at every second corner (stylised). St
  Vitus: the cathedral's outline is 125.3 by 59.5 m (Wikipedia: 124 by 60 m), its centre 77 m from the castle's middle to the
  west and 25 m to the north; the Main Tower 102.8 m and the two west towers about 82 m (Wikipedia). Everything else (nave 28 m
  wide, choir, apse, the transept's position, flying buttresses, the Old Royal Palace and the Vladislav Hall, St George's
  Basilica, the Theresian wings, the Matthias Gate, the Powder Tower and the east block) is a block in about its real
  place, sizes estimated; the real building heights are not in the sources. Drawn in real axes and mirrored (to_game_axes),
  then moved so the middle of its bounds is on the origin; the [location] is moved the same way (origin_at).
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
- Most SNP, Bratislava (1972): 430.8 m, a 303 m main span, a pylon 84.6 m above the ground (95 m above the mean Danube,
  Wikipedia and OSM way 378574918), a deck 21 m wide with four road lanes, the UFO 25.8 m across (the OSM outline). The
  bridge's axis, from the OSM lines of the Most SNP, bears 177.1 degrees to Petrzalka, where the pylon stands; the 303 m span
  lies on the Old Town side and 127.8 m beyond the pylon (the figures leave no other way to total 430.8 m). The middle of the
  bridge is 87.6 m north of the pylon, and the location is that point. Stylised: the pylon's legs and the single cable plane
  are drawn on the centre line (the real arrangement of the plane is not in the sources), the deck's level (13 m above the
  river), the girder's depth, the lower walkways, the piers and the saucer's profile. No road speed is declared (the
  avenue preset's applies).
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
  (the outline's width) with its eaves 2.3 m and its ridge 3.6 m above the walkway, the side walls and posts, the pile yokes
  every 8 m with three piles each, the triangular panels at each yoke (not 111), the tower's 23 m of wall under its 12 m
  roof, its plinth and windows. It carries a footpath (core.footpath) along the footway's line, with its two bends. Its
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
(177.1), the castle's long axis to the east (70.8), St Stephen's west front (305), the palace's front on Marszalkowska (249.9);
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


def attraction(asset_id, kind, capacity, open_h, close_h, days, ticket, stay, outdoor=False, none=False, note=None):
    """The [attraction] table (docs/ASSETS.md, Roles); `none` for a landmark closed to visitors."""
    lines = ([f"# {note}"] if note else []) + ["[attraction]"]
    if none:
        lines.append("none = true")
    else:
        lines += [f'kind = "{kind}"', 'points = "auto"', f"capacity = {capacity}", f"open = {num(open_h)}", f"close = {num(close_h)}",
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
# +Z runs south, over the Danube to Petrzalka (heading 177.1 degrees, from the OSM lines of the bridge); the pylon
# stands on the Petrzalka bank, so the 303 m main span lies at negative z and the 127.8 m beyond the pylon at positive z.
# Symmetric about its own centre line (the cable plane is drawn on that line), so no X mirror.

SNP_ID = "most-snp"
SNP_HEADING = 177.1
SNP_PYLON_LAT, SNP_PYLON_LON = 48.1368659, 17.1045856          # the UFO's OSM outline (way 378574918)
SNP_LEN, SNP_MAIN, SNP_BEYOND = 430.8, 303.0, 127.8          # Wikipedia: 430.8 m, main span 303 m; the rest lies beyond the pylon
SNP_ZP = (SNP_MAIN - SNP_BEYOND) / 2                          # the pylon, 87.6 m south of the middle
SNP_Z0, SNP_Z1 = SNP_ZP - SNP_MAIN, SNP_ZP + SNP_BEYOND       # the ends of the deck: -215.4 and +215.4
SNP_DECK = 13.0                                               # the roadway above the Danube (estimate)
SNP_BANK = 10.4                                               # the pylon is 95 m above the river and 84.6 m above its foot (Wikipedia, OSM)
SNP_TOP = 95.0
SNP_W = 21.0                                                  # Wikipedia


def snp_origin():
    """The middle of the bridge: SNP_ZP metres north of the pylon along the heading."""
    h = math.radians(SNP_HEADING)
    north, east = -SNP_ZP * math.cos(h), -SNP_ZP * math.sin(h)
    per_degree = math.pi / 180 * 6371000.0
    return (SNP_PYLON_LAT + north / per_degree, SNP_PYLON_LON + east / (per_degree * math.cos(math.radians(SNP_PYLON_LAT))))


SNP_LAT, SNP_LON = snp_origin()


@landmark(
    SNP_ID, "Most SNP (Bridge of the Slovak National Uprising)",
    "Bratislava's cable-stayed bridge over the Danube, opened in 1972: 430.8 m long with a main span of 303 m, a single inclined "
    "steel pylon on the Petrzalka bank 84.6 m above its foot and a flying-saucer restaurant and viewing deck on top (the \"UFO\"). "
    "Four road lanes on the upper deck, footways and cycle lanes below. Its front faces south, to Petrzalka.",
    "Most SNP",
    dict(latitude=SNP_LAT, longitude=SNP_LON, heading_deg=SNP_HEADING, osm="way/378574918"),
    storeys=1, jobs=30, basement_levels=0, depth_m=10.0)
def most_snp(m):
    lights = LIGHTS.setdefault(SNP_ID, [])
    lights.clear()
    hw = SNP_W / 2
    # The box girder deck, the roadway with its lanes, the parapets and the lower walkways slung each side.
    m.box("concrete_light", -hw + 1.0, hw - 1.0, SNP_DECK - 3.2, SNP_DECK - 0.4, SNP_Z0, SNP_Z1)
    m.box("asphalt", -hw, hw, SNP_DECK - 0.4, SNP_DECK, SNP_Z0, SNP_Z1)
    m.box("paint_white", -0.12, 0.12, SNP_DECK, SNP_DECK + 0.02, SNP_Z0, SNP_Z1)
    for s in (-1, 1):
        m.box("concrete_light", *sorted((s * (hw - 0.3), s * hw)), SNP_DECK, SNP_DECK + 1.0, SNP_Z0, SNP_Z1)
        m.box("paving", *sorted((s * (hw - 5.0), s * (hw + 0.5))), SNP_DECK - 3.9, SNP_DECK - 3.2, SNP_Z0 + 20.0, SNP_Z1 - 20.0)   # the lower level's walkway
        m.box("steel", *sorted((s * (hw - 3.0), s * (hw - 2.8))), SNP_DECK - 3.2, SNP_DECK - 0.4, SNP_Z0 + 20.0, SNP_Z1 - 20.0)
    # Piers: in the river's north bank, and along the Petrzalka approach.
    for z in (SNP_Z0 + 4.0, SNP_ZP + 55.0, SNP_ZP + 95.0, SNP_Z1 - 6.0):
        m.box("concrete", -hw + 2.0, hw - 2.0, 0.0, SNP_DECK - 3.2, z - 2.5, z + 2.5)
    # The pylon: two legs from the pier on the bank, leaning together to the top, the saucer above.
    zp = SNP_ZP
    m.box("concrete", -hw + 1.0, hw - 1.0, 0.0, SNP_BANK + 2.0, zp - 6.0, zp + 6.0)
    top_y = SNP_TOP - 14.0
    for s in (-1, 1):
        m.beam("paint_silver", (s * 8.0, SNP_BANK + 2.0, zp), (s * 1.6, top_y, zp - 4.0), 3.2)
    m.beam("paint_silver", (-8.0, SNP_BANK + 2.0, zp), (8.0, SNP_BANK + 2.0, zp), 2.4)
    m.box("paint_silver", -3.0, 3.0, top_y - 4.0, top_y + 1.0, zp - 6.5, zp - 1.5)
    # The UFO: a saucer 25.8 m across (the OSM outline), restaurant and viewing deck, on the pylon's top, to 95 m.
    cz = zp - 4.0
    m.frustum("concrete_dark", 0, cz, 5.0, 12.9, SNP_TOP - 14.0, SNP_TOP - 10.0, seg=16)
    m.frustum("glass", 0, cz, 12.9, 12.9, SNP_TOP - 10.0, SNP_TOP - 5.0, seg=16)
    m.frustum("concrete_light", 0, cz, 12.9, 9.0, SNP_TOP - 5.0, SNP_TOP - 2.5, seg=16)
    m.frustum("paint_silver", 0, cz, 9.0, 2.5, SNP_TOP - 2.5, SNP_TOP, seg=16)
    m.frustum("steel", 0, cz, 0.35, 0.0, SNP_TOP, SNP_TOP + 4.0, seg=6)
    # The cables: one plane from the pylon's top down to the deck's spine, 14 of them over the main span, 4 behind.
    for k in range(14):
        za = zp - 38.0 - k * 17.0
        m.beam("steel", (0.0, top_y - 0.5 - k * 0.5, zp - 4.0), (0.0, SNP_DECK + 0.4, za), 0.34)
    for k in range(4):
        zb = zp + 22.0 + k * 22.0
        m.beam("steel", (0.0, top_y - 0.5 - k * 0.5, zp - 4.0), (0.0, SNP_DECK + 0.4, zb), 0.34)
    m.box("steel", -0.4, 0.4, SNP_DECK, SNP_DECK + 0.7, SNP_Z0 + 4.0, SNP_Z1 - 4.0)
    beacon(SNP_ID, m, 0.0, SNP_TOP + 4.0, cz)
    for k in range(-10, 11):
        for s in (-1, 1):
            lamp(SNP_ID, m, s * (hw - 0.15), SNP_DECK + 1.0, k * 20.0, 6.0)


EXTRA[SNP_ID] = (
    deck_table("road", [(0.0, SNP_DECK, SNP_Z0), (0.0, SNP_DECK, SNP_Z1)], network="road", preset="core.avenue", lanes=[2, 2], lane_width_m=3.5)
    + "\n" + clearance_table([(0.0, SNP_ZP, 12.0, 6.0, SNP_TOP)], [(SNP_Z0, SNP_DECK - 3.2), (SNP_Z1, SNP_DECK - 3.2)], SNP_W / 2, 9.0))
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
# Drawn in real-world axes about the middle of the OSM outline's smallest enclosing rectangle (+Z along its long axis,
# to the east, the heading; +X a right angle clockwise from it, so the south side), mirrored for the game, then moved so
# the middle of its bounds is on its origin. Points below are (z, x) metres from that middle.

CASTLE_ID = "prague-castle"
CASTLE_HEADING = 70.8
CASTLE_OSM = (50.0908630, 14.4017330)
# The outer outline of the castle (OSM way 1568419131, 340 points), simplified to 28 with Douglas-Peucker at 8 m.
CASTLE_RING = [(259.0, 8.9), (59.6, 37.3), (-7.8, 61.8), (-22.5, 55.6), (-22.1, 64.7), (-36.9, 64.9), (-35.3, 44.4), (-127.2, 91.7),
               (-195.5, 68.3), (-261.7, 80.5), (-279.1, 1.0), (-244.8, -7.0), (-250.5, -66.1), (-260.5, -65.9), (-248.6, -91.6),
               (-97.6, -79.1), (-70.3, -91.7), (-62.4, -80.9), (-77.7, -70.0), (13.7, -76.0), (12.3, -57.7), (38.2, -52.1),
               (37.1, -77.1), (131.2, -62.2), (148.3, -79.2), (259.9, -68.8), (262.6, -16.2), (279.1, -16.9)]
VITUS_ZX = (-77.1, -25.1)                 # the cathedral's middle (OSM way 1568419039: 125.3 by 59.5 m, its axis 1.4 degrees from the castle's)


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


# =============================================================================
# Sagrada Família
# =============================================================================



def castle_real(m):
    wall, roof = "concrete_light", "slate"
    # The outer wall and its towers.
    n = len(CASTLE_RING)
    for i in range(n):
        (za, xa), (zb, xb) = CASTLE_RING[i], CASTLE_RING[(i + 1) % n]
        wall_between(m, "concrete", (xa, za), (xb, zb), 3.0, 0.0, 11.0)
        wall_between(m, "concrete_dark", (xa, za), (xb, zb), 3.6, 11.0, 12.0)
        if i % 2 == 0:
            m.frustum("concrete", xa, za, 5.0, 4.6, 0.0, 19.0, seg=8)
            m.frustum(roof, xa, za, 6.0, 0.0, 19.0, 28.0, seg=8)
    zc, xc = VITUS_ZX
    # St Vitus: the nave and aisles (28 m), the choir (24 m) and the apse at the east end, roofs of green copper.
    z_w, z_e = zc - 62.6, zc + 62.6
    m.box(wall, xc - 14.0, xc + 14.0, 0.0, 24.0, z_w, z_w + 80.0)
    m.gable_roof("copper_green", xc - 14.4, xc + 14.4, z_w, z_w + 80.0, 24.0, 14.0, along="z")
    m.box(wall, xc - 12.0, xc + 12.0, 0.0, 24.0, z_w + 80.0, z_e - 12.0)
    m.gable_roof("copper_green", xc - 12.4, xc + 12.4, z_w + 80.0, z_e - 12.0, 24.0, 12.0, along="z")
    m.frustum(wall, xc, z_e - 12.0, 12.0, 12.0, 0.0, 24.0, seg=10)
    m.frustum("copper_green", xc, z_e - 12.0, 12.4, 0.0, 24.0, 36.0, seg=10)
    zt = z_w + 80.0 - 14.0                                       # the transept
    m.box(wall, xc - 30.0, xc + 30.0, 0.0, 24.0, zt - 11.0, zt + 11.0)
    m.gable_roof("copper_green", xc - 30.4, xc + 30.4, zt - 11.4, zt + 11.4, 24.0, 12.0, along="x")
    for side in (-1, 1):                                          # flying buttresses and their piers
        for k in range(10):
            z = z_w + 6.0 + k * 11.0
            if abs(z - zt) < 13.0:
                continue
            x_in, x_out = xc + side * 14.0, xc + side * 21.0
            m.box("concrete", *sorted((x_out - 0.8, x_out + 0.8)), 0.0, 24.0, z - 0.8, z + 0.8)
            m.beam("concrete", (x_out, 21.0, z), (x_in, 27.0, z), 1.1)
            m.frustum("concrete", x_out, z, 0.7, 0.0, 24.0, 30.0, seg=4)
    # The west front: two Gothic towers (about 82 m) with spires, and the great window.
    for side in (-1, 1):
        x = xc + side * 9.0
        m.box(wall, x - 5.5, x + 5.5, 0.0, 56.0, z_w - 0.5, z_w + 11.0)
        m.box("concrete_dark", x - 4.5, x + 4.5, 56.0, 66.0, z_w + 0.5, z_w + 10.0)
        spire(m, "copper_green", x, z_w + 5.25, 5.0, 66.0, 82.0, seg=8, steps=3)
    m.box("window", xc - 3.0, xc + 3.0, 6.0, 34.0, z_w - 0.7, z_w - 0.45)
    # The Main Tower, 102.8 m, at the south transept, with its Baroque helm (gallery, onion, lantern).
    tx, tz = xc + 30.0 - 7.0, zt
    m.box(wall, tx - 7.0, tx + 7.0, 0.0, 56.0, tz - 7.0, tz + 7.0)
    m.box("concrete_dark", tx - 7.6, tx + 7.6, 56.0, 58.0, tz - 7.6, tz + 7.6)
    m.frustum(wall, tx, tz, 6.2, 5.6, 58.0, 70.0, seg=8)
    m.frustum("concrete_dark", tx, tz, 7.0, 7.0, 70.0, 72.0, seg=8)
    m.frustum("slate", tx, tz, 6.0, 8.0, 72.0, 80.0, seg=8)
    m.frustum("slate", tx, tz, 8.0, 3.0, 80.0, 94.0, seg=8)
    m.frustum("copper_green", tx, tz, 2.2, 1.6, 94.0, 98.0, seg=8)
    m.frustum("steel", tx, tz, 1.4, 0.0, 98.0, 102.8, seg=6)
    # The Old Royal Palace with the Vladislav Hall, east of the cathedral, and St George's Basilica beyond it.
    pz = z_e + 8.0
    m.box("render_cream", xc - 22.0, xc + 20.0, 0.0, 16.0, pz, pz + 66.0)
    m.gable_roof("terracotta", xc - 22.5, xc + 20.5, pz - 0.5, pz + 66.5, 16.0, 9.0, along="z")
    m.box("render_cream", xc + 20.0, xc + 40.0, 0.0, 22.0, pz + 20.0, pz + 40.0)
    m.pyramid_roof("terracotta", xc + 19.5, xc + 40.5, pz + 19.5, pz + 40.5, 22.0, 9.0)
    gz = pz + 82.0
    m.box("brick_red", xc - 8.0, xc + 8.0, 0.0, 17.0, gz, gz + 42.0)
    m.gable_roof("roof_red", xc - 8.4, xc + 8.4, gz, gz + 42.0, 17.0, 6.0, along="z")
    for side in (-1, 1):
        m.box("brick_red", xc + side * 5.0 - 2.5, xc + side * 5.0 + 2.5, 0.0, 30.0, gz - 0.5, gz + 5.0)
        m.pyramid_roof("terracotta", xc + side * 5.0 - 2.8, xc + side * 5.0 + 2.8, gz - 0.8, gz + 5.3, 30.0, 7.0)
    # The Theresian wings round the first and second courtyards at the west end, and the Matthias Gate.
    for side in (-1, 1):
        x0, x1 = sorted((side * 42.0, side * 60.0))
        m.box("render_cream", x0, x1, 0.0, 17.0, -255.0, -130.0)
        m.gable_roof(roof, x0 - 0.5, x1 + 0.5, -255.5, -129.5, 17.0, 6.0, along="z")
    m.box("render_cream", -42.0, 42.0, 0.0, 18.0, -145.0, -128.0)
    m.gable_roof(roof, -42.5, 42.5, -145.5, -127.5, 18.0, 6.0, along="x")
    m.box("concrete_light", -6.0, 6.0, 0.0, 13.0, -272.0, -266.0)
    m.box("concrete_light", -10.0, 10.0, 13.0, 16.0, -273.0, -265.0)
    # The garden-side South Gardens' wall and the Powder Tower and the Lobkowicz block at the east end.
    m.box("render_cream", xc + 40.0, xc + 58.0, 0.0, 14.0, 75.0, 140.0)
    m.gable_roof(roof, xc + 39.5, xc + 58.5, 74.5, 140.5, 14.0, 6.0, along="z")
    m.frustum("concrete", -50.0, 150.0, 6.5, 6.0, 0.0, 28.0, seg=10)
    m.frustum("copper_green", -50.0, 150.0, 7.0, 0.0, 28.0, 38.0, seg=10)


CASTLE_LAT, CASTLE_LON = origin_at(lambda m: (castle_real(m), finish(m, CASTLE_ID)), CASTLE_ID, CASTLE_OSM[0], CASTLE_OSM[1], CASTLE_HEADING)


@landmark(
    CASTLE_ID, "Prague Castle and St Vitus Cathedral",
    "The largest ancient castle complex in the world, on the hill above the Vltava, seat of Czech rulers for a thousand years: a "
    "walled ring 558 m by 184 m round three courtyards, the Gothic St Vitus Cathedral (124 m long, its Main Tower 102.8 m "
    "with the two west towers of about 82 m), the Old Royal Palace with the Vladislav Hall, St George's Basilica and the Theresian "
    "wings at the west gate. A stylised plan: the walls and towers are the OSM outline simplified; the other buildings are "
    "blocks in their places, not replicas.",
    "Prazsky hrad",
    dict(latitude=CASTLE_LAT, longitude=CASTLE_LON, heading_deg=CASTLE_HEADING, osm="way/1568419131"),
    storeys=4, jobs=400, basement_levels=0, depth_m=8.0)
def prague_castle(m):
    castle_real(m)
    finish(m, CASTLE_ID)


attraction(CASTLE_ID, "landmark", 10000, 9, 17, "daily", 14, 180,
           note="Estimates, not read from the castle's pages: a circuit ticket about 350 CZK (14 euros), 9:00 to 17:00 in winter.")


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
KAP_YOKE = 8.0                    # the pile yokes' spacing along the bridge (estimate)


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


# What the fire of 1993 left of the walkway: from the south bank to 22 m past the first bend, and the last 34 m to the
# Kapellplatz (the sources say the two bridge heads; the lengths are estimates).
KAP_SOUTH_END = kapell_point(1, 22.0)
KAP_NORTH_END = kapell_point(3, -34.0)


def kapell_ruin(m):
    """The burnt middle: charred pile yokes in the river, their cross beams, and what is left of the deck and the posts on some."""
    d, char = KAP_DECK, "paint_black"
    run = [KAP_SOUTH_END, KAP_PATH[2], KAP_PATH[3], KAP_NORTH_END]
    i = 0
    for a, b in zip(run, run[1:]):
        ln = math.hypot(b[0] - a[0], b[1] - a[1])
        fx, fz = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
        rx, rz = fz, -fx
        n = max(1, round(ln / KAP_YOKE))
        for k in range(1, n + 1):
            i += 1
            t = ln * k / n
            if b == KAP_NORTH_END and k == n:
                break
            cx, cz = a[0] + fx * t, a[1] + fz * t
            for j, u in enumerate((-1.2, 0.0, 1.2)):
                m.beam(char, (cx + rx * u, 0.0, cz + rz * u), (cx + rx * u, d - 0.6 - 0.35 * ((i * 5 + j * 3) % 4), cz + rz * u), 0.33)
            if i % 3:
                m.beam(char, (cx - rx * 1.5, d - 1.7, cz - rz * 1.5), (cx + rx * 1.5, d - 1.7, cz + rz * 1.5), 0.3)
            if i % 4 == 1:                                    # a stretch of the deck's beams, down in the water at one end
                tt = min(ln, t + 6.5)
                for u in (-0.9, 0.7):
                    m.beam(char, (cx + rx * u, d - 1.4, cz + rz * u), (a[0] + fx * tt + rx * u, 0.2, a[1] + fz * tt + rz * u), 0.28)
    # The two raw ends: charred deck beams, wall plates and ridge sticking out of the standing roofs.
    for (x, z), k, s in ((KAP_SOUTH_END, 1, 1.0), (KAP_NORTH_END, 3, -1.0)):
        (ax, az), (bx, bz) = KAP_PATH[k], KAP_PATH[k + 1]
        ln = math.hypot(bx - ax, bz - az)
        fx, fz = s * (bx - ax) / ln, s * (bz - az) / ln
        w = KAP_HALF - 0.4
        for u, y, out in ((-w, d - 0.3, 2.4), (0.0, d - 0.3, 1.6), (w, d - 0.3, 2.9), (-w, d + KAP_EAVE - 0.15, 1.3), (w, d + KAP_EAVE - 0.15, 2.0),
                          (0.0, d + KAP_RIDGE - 0.3, 1.5)):
            m.beam(char, (x - fx * 0.5 + fz * u, y, z - fz * 0.5 - fx * u), (x + fx * out + fz * u, y - 0.12 * out, z + fz * out - fx * u), 0.24)
        for u in (-w, w):                                     # the yoke under the end
            m.beam(char, (x + fz * u * 0.7, 0.0, z - fx * u * 0.7), (x + fz * u * 0.7, d - 0.5, z - fx * u * 0.7), 0.35)
        m.beam(char, (x + fz * w, d - 0.75, z - fx * w), (x - fz * w, d - 0.75, z + fx * w), 0.3)


def kapell_real(m, burnt=False):
    """Drawn in real axes (+X east, +Z north) about KAP_REF. burnt: as the fire of August 1993 left it."""
    d = KAP_DECK
    stretches = list(zip(KAP_PATH, KAP_PATH[1:]))
    if burnt:
        stretches = [stretches[0], (KAP_PATH[1], KAP_SOUTH_END), (KAP_NORTH_END, KAP_PATH[4])]
        kapell_ruin(m)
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
        # Posts carrying the roof, the pile yokes under the deck, and the triangular panels in the roof trusses.
        dx, dz = b[0] - a[0], b[1] - a[1]
        ln = math.hypot(dx, dz)
        fx, fz, rx, rz = dx / ln, dz / ln, dz / ln, -dx / ln
        n = max(1, int(ln / KAP_YOKE))
        for k in range(n + 1):
            t = ln * k / n
            cx, cz = a[0] + fx * t, a[1] + fz * t
            for s in (-1, 1):
                px, pz = cx + rx * s * (KAP_HALF - 0.38), cz + rz * s * (KAP_HALF - 0.38)
                m.beam("timber", (px, d + 1.0, pz), (px, d + KAP_EAVE - 0.3, pz), 0.18)
            if 0 < k < n or len(KAP_PATH) == 2:
                for u in (-1.2, 0.0, 1.2):
                    m.beam("timber_dark", (cx + rx * u, 0.0, cz + rz * u), (cx + rx * u, d - 0.6, cz + rz * u), 0.35)
                m.beam("timber_dark", (cx - rx * 1.5, d - 1.0, cz - rz * 1.5), (cx + rx * 1.5, d - 1.0, cz + rz * 1.5), 0.3)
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
