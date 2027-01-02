#!/usr/bin/env python3
"""Generates the base game's landmarks of Oceania beyond Australia.

    python3 Tools/assets/landmarks_oceania.py [--list]

core.landmarks-oceania: unique landmarks that stand for real structures in Oceania outside Australia (which has its own
pack, landmarks_au.py), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]),
so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 264, 265 and 267 in New Zealand, 330 in Tonga, 331 in Fiji
and 335 in New Caledonia). One pack for the
region, one generator, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of
the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026 (the station's and the two cathedrals' on 23 December 2026): OpenStreetMap through its API (outlines, building parts, the ways on the bridge and their
tags, the seamarks under it) and Wikidata through its query service. Nothing is from memory. OSM gives the geometry (lengths,
spans, positions, outlines) and Wikidata the heights; where Wikidata has no height OSM's is kept, and where the two disagree it
is noted below. The Sky Tower's broadcasting is from the regulator's register (see its entry). "Estimated" marks a figure no
source gives; "stylised" a shape or a structural detail.

- Sky Tower, Auckland (Wikidata Q722125; OSM relation 19745928, man_made=tower, height 328, tower:type communication;
  rights: designer not recorded in Wikidata (OSM names the architects Craig Craig Moller), 1997). Wikidata: 328 m, opened
  1997, 4 lifts. Its OSM building parts (relation 9692605) give the whole profile, used as drawn: the shaft 182 m high and
  12.1 m across (way 329588156's base, way 329588158), eight legs to 80 m (ways 1173346610 to 1173346617), a collar from 35
  to 45 m, the pod's levels from 159 m to 198 m (10.5 to 16.5 m in radius), the walkway ring at 194 to 195 m (the outer ring,
  way 697464067, 40.1 m across), the cone from 198 to 242 m, the skydeck at 220 m and rings at 224 and 235 m, the mast to
  290 m (4.1 m across), 310 m (2.5 m) and 328 m (1.1 m). The mast's parts are tagged communication:radio and
  communication:television; the hours (09:30 to 20:00, to 22:00 Friday to Sunday) are OSM's.
  Broadcasting, from New Zealand's Radio Spectrum Management (RSM): its licence database (Spectrum Search Lite, prism.mdb,
  the register's data as frozen in December 2022, https://www.rsm.govt.nz/assets/Uploads/documents/prism/prism.zip) lists at
  the Sky Tower (RSM locations 15565 and 42955) 22 FM sound broadcasting licences, 88.6 to 106.2 MHz (NZME, MediaWorks, RNZ,
  bFM, Rhema, Ngāti Whātua, Waipareira, the National Pacific Radio Trust, Planet FM), their antennas 263 m up (one at 290 m),
  16 of them at 47 dBW e.i.r.p. (50 kW, 30.6 kW ERP) and the rest at 39 to 43 dBW; and 6 UHF digital TV licences, 530 to 610 MHz
  (TVNZ, Sky, Discovery, Kordia twice, Māori Television), antennas 298 m up, each 27 dBW e.i.r.p. (0.5 kW, 0.31 kW ERP). RSM's
  Digital Television Channel Usage Table of November 2024 (https://rsm.govt.nz/assets/Uploads/documents/digital-television-
  channel-usage-table.pdf) shows the Sky Tower ("Skytower") with five of those multiplexes and Sky's channel (DTV30) held by the
  Crown: 5 TV multiplexes. So: antenna_height_m 298 (the highest transmitting antennas), radio 22 stations at 30.6 kW ERP, TV
  5 multiplexes at 0.31 kW ERP. The radio range, 80 km, is the radio horizon of the FM antennas (263 m) for a 10 m aerial
  (4.12 x (sqrt 263 + sqrt 10)): with 30 kW ERP FM reaches its horizon; it is derived, not published. Estimated: the TV range
  (30 km, a conservative value for 0.31 kW ERP; Auckland's main TV transmitter is Waiatarua). No mobile service: the register
  lists none on the tower (mobile networks are licensed by area, not by site), so none is declared. Also estimated: the legs'
  section; the beacons; the ticket, capacity and stay. Symmetric, no mirror. RIGHTS: a 1997 design whose rights may still run; the
  model is plain drums, a cone and a mast at the published overall dimensions, not a replica; the owner must do the rights
  check before release.
- Auckland Harbour Bridge (Wikidata Q758638; OSM way 302049182, bridge=cantilever, bridge:structure=truss; relation 14186
  lists the ways on it). Wikidata: 1 020 m long, nine spans, the longest 243.8 m, opened 1959. OSM: the ways tagged bridge
  run 1 101.4 m (the middle carriageway's ends, bearing 27.84 degrees from the south end at Westhaven to the north end at
  Northcote: the heading, +Z to the north; the outline, way 302049182, is 1 607 m with the land at the north end); the
  model is the ways' length. Read along every way on it from end to end: three carriageways of the Auckland Northern
  Motorway (SH 1), maxspeed 80 throughout: the middle one 4 lanes, two-way, 1 forward, 1 backward and 2 reversible, opened
  1959-05-30, maxheight 4.8 m (ways 623894433, 1278463571, 1278463575, 1278463578, 1278461703, 1278461706); the west one 2
  lanes one-way northbound and the east one 2 lanes one-way southbound, both start_date 1969 (77452184, 1278463573,
  1278463574, 1278463577, 1278461704, 1278461705; 1278461707, 1278461702, 1278463579, 1278463576, 1278463572, 77452175,
  617694087). The middle carriageway's incline tags (5, 3 and 1 per cent rising to a crest over the main span, then 1, 3
  and 5 per cent falling) give the road's profile. The seamarks under the bridge (LINZ chart and Waka Kotahi's signs) give
  each span's clearance above high water (MHWS): from the south 2.3, 4.9, 8.3, 12.1 and 16.1 m, the main span 37.7 m at its
  piers and 39 m in the middle, 17.9 m north of it; the signs' pairs at each pier place the piers (at -478.1, -396.9,
  -295.0, -176.6, -49.0, 141.5, 383.2 and 455.6 m from the middle along the axis; the first and the last from their span's
  middle, where a seamark stands): nine spans, Wikidata's count, the main one 241.7 m. A seamark (node 9228863398) puts a
  light 49 m up on the highest point of the middle of the bridge, with an aviation light there.
  Estimated: the road's level at the crest (43.5 m: the main span's 37.7 m at its piers, a deck of about 3 m, and the
  incline), so the ends lie at 6.2 m (south) and 32.5 m (north); the through truss's top chord over the main span (46.5 m
  at the piers to 48.5 m in the middle, under the 49 m light); the deck trusses (from the road down to each span's
  clearance) and the clip-ons' box girders (3 m); the southernmost span's clearance (1 m) and the northernmost's (17.9 m,
  as its neighbour); the piers; the cross section (the carriageways 12.7 m apart, as the OSM ways are; lanes 3.4 m); the
  lamps every 40 m (OSM: lit). The game has no reversible lanes yet: the middle carriageway is two lanes each way, and its
  real configuration (1 + 1 and 2 reversible, moved by the barrier transfer machines) waits for issue #926. Lengths and
  spans are OSM's: the model and the description give 1 101 m and a main span of 242 m (Wikidata's 1 020 m and 243.8 m are
  not used). Drawn in real axes and mirrored (the clip-ons run opposite ways).
  Two stages (#1682). It opened on 30 May 1959 with four lanes and no footway, to save money; the two box girders of two lanes
  each, made in Japan (the "Nippon clip-ons") and held by brackets on the piers (Te Ara), opened on 23 September 1969 (NZ History;
  Wikipedia has 22 September) and cost 7.4 million New Zealand dollars (NZTA, "Auckland Harbour Bridge: history"). The earlier stage is
  the same truss, road and spans with the four lanes alone: their deck ends where today's middle one does. Estimated: its piers'
  width (18 m) and the speed limit (as today's).
- Haʻamonga ʻa Maui, Tongatapu, Tonga (about 1300; Wikidata Q1433433, "a stone trilithon"; OSM way 687265667,
  historic=archaeological_site, wikidata Q1433433). Wikidata: 5.2 m high, 5.8 m long, inception 1300. The OSM outline is a
  rectangle 10.2 by 5.3 m, its long sides on a bearing of 128.6 degrees, its middle (-21.1365896, -175.0480804) the origin: it
  maps the site round the stones, not the stones, so the trilithon is Wikidata's 5.8 m long and stands in the middle of the
  outline, which is drawn as the ground pad. The lintel is taken to run along the outline's long axis, so the front faces
  bearing 38.6 (north-east; which face is the front is an estimate, and the model is the same from both). Estimated: the two
  uprights' section (1.5 by 1.4 m) and the gap between them (2.8 m), the lintel's depth (0.6 m) and thickness (1.2 m), the
  uprights' slight taper, how the lintel sits on them, the stone's colour (a pale grey). No rights: about 700 years old. Symmetric, no
  mirror. Its [attraction] (open site, free) has estimated hours, capacity and stay.
- Dunedin Railway Station (opened 1906; Wikidata Q800694, no height; OSM way 88748723, building=train_station,
  building:levels 3, height 8). OSM: an outline of 21 corners, 123.4 by 23.6 m, its long front facing bearing 313.4 (north-west,
  over Anzac Square: the heading), with the tower's corner at the south-west end, the carriage porch, the octagonal turret
  and the narrower wing beyond it: every part drawn stands on that outline; the origin is the middle of the model's bounds. Not
  symmetric: drawn in real axes and mirrored. OSM's 8 m is drawn as the ridge of the narrow north-east wing. Published:
  the clock tower 37 m (Wikipedia, "Dunedin railway station"; the same article gives the dark basalt with pale Oamaru stone
  facings, pink granite pillars, terracotta tiles and copper-domed cupolas); the clock 55 ft and the turret's finial 79 ft above
  the ground ("Progress", 2 April 1906, Papers Past, written before the station was finished). Estimated: the eaves (10.4 m)
  and ridge (15.6 m) of the main block, the great gable (25 m), the porch, the dormers' and arches' number, the
  cupolas. The verandahs over the platforms are not part of OSM's outline and are not drawn. No rights: George Troup's
  design of 1906. Its attraction's hours, capacity and stay are estimated (free).
- Sacred Heart Cathedral, Suva, Fiji (1902; Wikidata Q18416905, no height). Wikidata puts it at -18.1416, 178.442, in a
  suburb 1.7 km east of the city centre, where OSM has plain houses and no church; the cathedral stands on Pratt Street in the centre
  (Wikipedia, "Sacred Heart Cathedral, Suva"), and there OSM has way 720329965 (building=cathedral, denomination=catholic, name
  "Sacred Heart Cathedral", description "Grade A Historical Building"): that is the one drawn and placed. OSM: 40.1 by 26.3 m,
  the towers' front 19 m wide, its long axis at bearing 76.1, so the front faces bearing 256.1, to Pratt Street (the
  heading); the origin is the middle of the model's bounds. Not symmetric: drawn in real axes and mirrored. Published:
  sandstone from Sydney, two towers finished in 1939, a statue of Christ on the front gable, concrete steps curving round the
  south-west corner (Fiji Times, "Stones of faith: the Sacred Heart Cathedral"). Estimated: every height (the towers 21 m, the
  nave's walls 11 m and ridge 15.5 m, the aisles 6.5 m), the roof's grey metal, the round-arched doors and windows. The
  steps stand 2.8 m out of OSM's outline. The crypt is not drawn. Its attraction is estimated (free).
- Noumea Cathedral, Saint-Joseph, New Caledonia (begun 1887; Wikidata Q2942368, no height). OSM way 37794199
  (building=cathedral, name "Cathédrale Saint-Joseph"): a cross 72 by 38 m on a long axis at bearing 57.8, the two towers'
  front, 19.2 m wide, facing bearing 237.8 over the harbour (the heading); the origin is the middle of the model's bounds. Not
  symmetric: drawn in real axes and mirrored. Published (the city museum's leaflet "brochure culte", noumea.nc): 56 m
  long, the nave 12 m wide, the transept 36 m, the walls 9 m, the building 15.5 m high (the ridge here), the towers
  25.75 m with stone balustrades on top; towers, buttresses and window frames of cut stone, the other walls rubble under
  lime. OSM's length is kept: it takes in the sacristies and the chapel round the choir. Estimated: the choir's ring (5 m), the
  windows, the portal and the rose, the colours of the walls and of the red metal roof. Its attraction is estimated (free).
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, lerp_table, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-oceania"
PACK = dict(
    name="Landmarks of Oceania",
    description="Unique landmarks of Oceania beyond Australia (New Zealand, Tonga, Fiji and New Caledonia) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Oceania beyond Australia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
RIGHTS_NOTE = "The model is a stylised mass from the published overall dimensions, not a replica."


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


def lamp(light_id, m, x, y, z, h=6.0):
    """A street lamp: a post, a warm head and its light."""
    m.box("steel", x - 0.1, x + 0.1, y, y + h, z - 0.1, z + 0.1)
    m.box("light_warm", x - 0.3, x + 0.3, y + h, y + h + 0.4, z - 0.3, z + 0.3)
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y + h + 0.2, 2), round(z, 2) + 0.0))


def attraction(asset_id, kind, capacity, open_h, close_h, days, ticket, stay, outdoor=False, note=None):
    """The [attraction] table (docs/ASSETS.md, Roles)."""
    lines = ([f"# {note}"] if note else []) + ["[attraction]", f'kind = "{kind}"', 'points = "auto"', f"capacity = {capacity}",
                                              f"open = {num(open_h)}", f"close = {num(close_h)}", f'days = "{days}"']
    if ticket:
        lines.append(f"ticket = {num(ticket)}")
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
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


# ---- places on the globe, real axes and the game's (as landmarks_north_europe.py) ----------------------------------

def at_game(light_id, x, z):
    """A point drawn in real axes (x to the right, z forward) in the finished model's axes: mirrored and recentred."""
    sx, sz = SHIFTS[light_id]
    return (-x - sx + 0.0, z - sz)


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# Sky Tower, Auckland (1997; rights: stylised from the published overall dimensions only)
# =============================================================================

ST_ID = "sky-tower"
ST_LAT, ST_LON = -36.8484658, 174.7621843          # the middle of the outer ring (way 697464067)
ST_H = 328.0                                       # Wikidata and OSM
# The OSM building parts (relation 9692605): (from, to, radius measured on the outline, material), metres.
ST_DRUMS = [
    (35.0, 45.0, 7.7, "concrete"),                # way 1173350302
    (159.0, 179.0, 10.5, "paint_grey"),           # way 1173346618, metal
    (165.0, 172.0, 10.65, "paint_black"),         # way 1173594510
    (179.0, 183.0, 11.8, "glass"),                # way 329588157, a bar
    (183.0, 187.0, 13.6, "glass"),                # way 1173272342, the main observation level
    (187.0, 194.0, 16.5, "glass"),                # way 697464068, a restaurant
    (194.0, 195.0, 20.0, "concrete_light"),       # relation 15909011, the walkway ring round the outside
    (194.0, 198.0, 16.0, "glass"),                # way 1173272341
    (220.0, 224.0, 6.7, "glass"),                 # way 1173272340, the skydeck
    (224.0, 225.0, 8.1, "concrete_light"),        # way 1173594512
    (235.0, 236.0, 5.6, "concrete_light"),        # way 1173594511
]


@landmark(
    ST_ID, "Sky Tower",
    "Auckland's observation and communication tower, opened in 1997, 328 m to the top of its mast: a concrete shaft 12 m across "
    "on eight legs carries a pod of observation levels, bars and restaurants from 159 m to 198 m, with an open walkway ring "
    "round it at 194 m and a skydeck at 220 m; the mast above carries the antennas of 22 FM stations and five "
    "digital TV multiplexes. Open to visitors. "
    + RIGHTS_NOTE,
    "Sky Tower",
    dict(latitude=ST_LAT, longitude=ST_LON, heading_deg=0.0, osm="relation/19745928"),
    broadcast=dict(antenna_height_m=298.0, tv_range_km=30.0, tv_erp_kw=0.31, tv_channels=5,
                   radio_range_km=80.0, radio_erp_kw=30.6, radio_stations=22),
    storeys=4, jobs=150, basement_levels=1, depth_m=8.0)
def sky_tower(m):
    LIGHTS.setdefault(ST_ID, []).clear()
    m.frustum("concrete_light", 0, 0, 6.05, 6.05, 0.0, 182.0, seg=20)            # the shaft (way 329588158, 182 m)
    for k in range(8):                                                             # the legs (ways 1173346610 to 617), to 80 m
        a = math.radians(45.0 * k)
        fx, fz, rx, rz = math.sin(a), math.cos(a), math.cos(a), -math.sin(a)
        p = []
        for r, y in ((5.5, 0.0), (8.0, 0.0), (5.5, 80.0)):
            for s in (-1, 1):
                p.append((fx * r + rx * s, y, fz * r + rz * s))
        m.solid("concrete", p, [(0, 2, 3, 1), (0, 1, 5, 4), (2, 3, 5, 4), (0, 2, 4), (1, 3, 5)])
    for y0, y1, r, mat in ST_DRUMS:
        m.frustum(mat, 0, 0, r, r, y0, y1, seg=24)
    for y in (183.0, 187.0, 194.0):                                                # floor plates between the glazed levels
        m.frustum("concrete_light", 0, 0, 13.8 if y < 187 else 16.7, 13.8 if y < 187 else 16.7, y - 0.4, y, seg=24)
    m.frustum("paint_grey", 0, 0, 11.0, 2.1, 198.0, 242.0, seg=24)                 # the cone (way 1173015678, 198 to 242 m)
    m.frustum("steel", 0, 0, 2.05, 2.05, 198.0, 290.0, seg=12)                     # the mast (ways 329588156, 1173272337, 1173272336)
    m.frustum("steel", 0, 0, 1.25, 1.25, 290.0, 310.0, seg=12)
    m.frustum("steel", 0, 0, 0.55, 0.35, 310.0, ST_H - 1.0, seg=8)
    beacon(ST_ID, m, 0.0, ST_H - 1.0, 0.0)
    for s in (-1, 1):
        beacon(ST_ID, m, s * 1.6, 289.0, 0.0)
        beacon(ST_ID, m, 0.0, 241.0, s * 2.6)


attraction(ST_ID, "landmark", 1500, 9.5, 20, "daily", 30, 75,
           note="Hours from OSM (09:30 to 20:00, to 22:00 Friday to Sunday); the ticket, the capacity and the stay are estimates.")


# =============================================================================
# Auckland Harbour Bridge (1959, clip-ons 1969)
# =============================================================================

AHB_ID = "auckland-harbour-bridge"
AHB_LAT, AHB_LON, AHB_HEADING = -36.8312662, 174.7452369, 27.84    # the middle carriageway's ends' midpoint; south to north
AHB_Z0, AHB_Z1 = -550.7, 550.7                                      # the ends of the ways tagged bridge (1 101.4 m)
AHB_PIERS = [-478.1, -396.9, -295.0, -176.6, -49.0, 141.5, 383.2, 455.6]
AHB_MAIN = (141.5, 383.2)
# Each span's posted clearance above high water (OSM seamarks), south to north; None for the main span (37.7 to 39.0 m).
AHB_SOFFITS = [1.0, 2.3, 4.9, 8.3, 12.1, 16.1, None, 17.9, 17.9]
AHB_MAIN_SOFFIT_END, AHB_MAIN_SOFFIT_MID = 37.7, 39.0
AHB_CREST_Z, AHB_CREST_Y = 262.4, 43.5                              # estimate: the road's level at its crest
AHB_GRADES = [(-550.7, 141.4, 0.05), (141.4, 218.0, 0.03), (218.0, 262.4, 0.01),
              (262.4, 310.4, -0.01), (310.4, 383.4, -0.03), (383.4, 550.7, -0.05)]    # OSM incline, rising northward
AHB_TOP_END, AHB_TOP_MID = 46.5, 48.5                               # the through truss's top chord: estimate, and the light at 49 m
AHB_MIDDLE_HALF, AHB_CLIP_X, AHB_CLIP_HALF = 6.8, 12.7, 3.7         # the carriageways: 4 lanes in the middle, 2 on each clip-on
AHB_EDGE = 16.8
AHB_TRUSS_X, AHB_DECK_TRUSS_X = 7.6, 6.0


def ahb_road_table():
    pts = {AHB_CREST_Z: AHB_CREST_Y}
    y = AHB_CREST_Y
    for z0, z1, g in reversed([g for g in AHB_GRADES if g[1] <= AHB_CREST_Z]):
        y -= g * (z1 - z0)
        pts[z0] = y
    y = AHB_CREST_Y
    for z0, z1, g in [g for g in AHB_GRADES if g[0] >= AHB_CREST_Z]:
        y += g * (z1 - z0)
        pts[z1] = y
    return sorted(pts.items())


AHB_ROAD = ahb_road_table()


def ahb_stations():
    """The deck lines' stations: the ends, the piers and the grade changes, none closer than 1 m to the one before."""
    out = []
    for z in sorted(set([AHB_Z0, AHB_Z1] + AHB_PIERS + [z for z, _ in AHB_ROAD])):
        if not out or z - out[-1] >= 1.0:
            out.append(z)
    return out


def ahb_road(z):
    return lerp_table(AHB_ROAD, z)


def ahb_spans():
    ends = [AHB_Z0] + AHB_PIERS + [AHB_Z1]
    return list(zip(ends, ends[1:], AHB_SOFFITS))


def ahb_soffit(z):
    for z0, z1, s in ahb_spans():
        if z0 <= z <= z1:
            if s is None:
                u = (z - (z0 + z1) / 2) / ((z1 - z0) / 2)
                return AHB_MAIN_SOFFIT_END + (AHB_MAIN_SOFFIT_MID - AHB_MAIN_SOFFIT_END) * (1 - u * u)
            return s
    return AHB_SOFFITS[-1]


def ahb_top(z):
    z0, z1 = AHB_MAIN
    u = (z - (z0 + z1) / 2) / ((z1 - z0) / 2)
    return AHB_TOP_MID - (AHB_TOP_MID - AHB_TOP_END) * u * u


def ahb_strip(m, za, zb, clip=True):
    ya, yb = ahb_road(za), ahb_road(zb)

    def layer(mat, x0, x1, d0, d1):
        deckbox(m, mat, x0, x1, za, ya + d0, ya + d1, zb, yb + d0, yb + d1)

    layer("concrete_dark", -AHB_MIDDLE_HALF - 0.6, AHB_MIDDLE_HALF + 0.6, -1.4, -0.8)
    layer("asphalt", -AHB_MIDDLE_HALF, AHB_MIDDLE_HALF, -0.8, 0.0)
    for s in (-1, 1):
        if not clip:                                       # 1959: the four lanes alone, a parapet at each edge
            x0, x1 = sorted((s * AHB_MIDDLE_HALF, s * (AHB_MIDDLE_HALF + 0.6)))
            layer("concrete_light", x0, x1, -0.8, 1.0)
            continue
        x0, x1 = sorted((s * (AHB_CLIP_X - AHB_CLIP_HALF - 0.4), s * AHB_EDGE))
        layer("concrete_dark", x0, x1, -1.4, -0.8)
        x0, x1 = sorted((s * (AHB_CLIP_X - AHB_CLIP_HALF), s * (AHB_CLIP_X + AHB_CLIP_HALF)))
        layer("asphalt", x0, x1, -0.8, 0.0)
        for a, b in ((AHB_MIDDLE_HALF, AHB_MIDDLE_HALF + 0.6), (AHB_CLIP_X - AHB_CLIP_HALF - 0.4, AHB_CLIP_X - AHB_CLIP_HALF),
                     (AHB_CLIP_X + AHB_CLIP_HALF, AHB_EDGE)):
            x0, x1 = sorted((s * a, s * b))
            layer("concrete_light", x0, x1, -0.8, 1.0)


def ahb_deck_truss(m, za, zb, clip=True):
    """The deck truss under the middle carriageway over one span: chords, Warren diagonals, end posts, cross frames; and
    the clip-ons' box girders either side."""
    top = lambda z: ahb_road(z) - 1.8
    bot = lambda z: ahb_soffit(z) + 0.5
    panels = max(2, int(round((zb - za) / 15.0)))
    deep = min(top(z) - bot(z) for z in (za + 0.6, (za + zb) / 2, zb - 0.6)) > 2.0
    zz = [za + 0.6 + (zb - za - 1.2) * k / panels for k in range(panels + 1)]
    for x in (-AHB_DECK_TRUSS_X, AHB_DECK_TRUSS_X):
        if not deep:
            for a, b in zip(zz, zz[1:]):
                deckbox(m, "paint_grey", x - 0.4, x + 0.4, a, ahb_soffit(a), ahb_road(a) - 1.4, b, ahb_soffit(b), ahb_road(b) - 1.4)
            continue
        for k, (a, b) in enumerate(zip(zz, zz[1:])):
            m.beam("paint_grey", (x, top(a), a), (x, top(b), b), 1.0)
            m.beam("paint_grey", (x, bot(a), a), (x, bot(b), b), 1.0)
            if k % 2 == 0:
                m.beam("paint_grey", (x, bot(a), a), (x, top(b), b), 0.8)
            else:
                m.beam("paint_grey", (x, top(a), a), (x, bot(b), b), 0.8)
        for z in (zz[0], zz[-1]):
            m.beam("paint_grey", (x, bot(z), z), (x, top(z), z), 1.2)
    if deep:
        for z in zz:
            m.beam("paint_grey", (-AHB_DECK_TRUSS_X, bot(z), z), (AHB_DECK_TRUSS_X, bot(z), z), 0.6)
    if not clip:
        return
    for s in (-1, 1):                                  # the clip-ons' box girders
        x0, x1 = sorted((s * (AHB_CLIP_X - 3.2), s * (AHB_CLIP_X + 3.2)))
        n = max(1, int(round((zb - za) / 20.0)))
        for k in range(n):
            a, b = za + (zb - za) * k / n, za + (zb - za) * (k + 1) / n
            da = min(3.0, ahb_road(a) - 1.4 - ahb_soffit(a))
            db = min(3.0, ahb_road(b) - 1.4 - ahb_soffit(b))
            deckbox(m, "paint_silver", x0, x1, a, ahb_road(a) - 1.4 - max(0.6, da), ahb_road(a) - 1.4,
                    b, ahb_road(b) - 1.4 - max(0.6, db), ahb_road(b) - 1.4)


def ahb_through_truss(m, light_id=AHB_ID):
    """The main span's through truss over the middle carriageway: its top chord rises to the middle, braced overhead
    clear of the traffic (OSM: maxheight 4.8 m on the middle carriageway)."""
    z0, z1 = AHB_MAIN
    panels = 16
    zz = [z0 + (z1 - z0) * k / panels for k in range(panels + 1)]
    for x in (-AHB_TRUSS_X, AHB_TRUSS_X):
        for k, (a, b) in enumerate(zip(zz, zz[1:])):
            m.beam("paint_grey", (x, ahb_top(a) - 0.5, a), (x, ahb_top(b) - 0.5, b), 1.0)
            m.beam("paint_grey", (x, ahb_road(a) - 0.9, a), (x, ahb_road(b) - 0.9, b), 1.0)
            if k < panels // 2:
                m.beam("paint_grey", (x, ahb_road(a) - 0.9, a), (x, ahb_top(b) - 0.5, b), 0.7)
            else:
                m.beam("paint_grey", (x, ahb_top(a) - 0.5, a), (x, ahb_road(b) - 0.9, b), 0.7)
        for z in zz:
            m.beam("paint_grey", (x, ahb_road(z) - 0.9, z), (x, ahb_top(z) - 0.5, z), 0.7)
    for k, z in enumerate(zz):
        m.beam("paint_grey", (-AHB_TRUSS_X, ahb_top(z) - 0.5, z), (AHB_TRUSS_X, ahb_top(z) - 0.5, z), 0.6)
        if k < panels and k % 2 == 0:
            m.beam("paint_grey", (-AHB_TRUSS_X, ahb_top(z) - 0.5, z), (AHB_TRUSS_X, ahb_top(zz[k + 1]) - 0.5, zz[k + 1]), 0.4)
    zc = (z0 + z1) / 2
    beacon(light_id, m, 0.0, AHB_TOP_MID - 0.5, zc)      # the aviation light on the highest point of the middle (OSM seamark, 49 m)


def ahb_real(m, light_id=AHB_ID, clip=True):
    edge, pier = (AHB_EDGE, 18.0) if clip else (AHB_MIDDLE_HALF + 0.6, 9.0)
    cuts = ahb_stations()
    strips = []
    for a, b in zip(cuts, cuts[1:]):
        n = max(1, int(math.ceil((b - a) / 25.0)))
        strips += [(a + (b - a) * k / n, a + (b - a) * (k + 1) / n) for k in range(n)]
    for a, b in strips:
        ahb_strip(m, a, b, clip)
    for za, zb, _ in ahb_spans():
        ahb_deck_truss(m, za, zb, clip)
    ahb_through_truss(m, light_id)
    for i, z in enumerate(AHB_PIERS):
        main = z in AHB_MAIN
        hz = 5.0 if main else 3.0
        top = min(ahb_soffit(z - 1.0), ahb_soffit(z + 1.0))
        m.box("concrete", -pier, pier, -6.0, top, z - hz, z + hz)
        m.box("concrete_dark", -pier - 1.0, pier + 1.0, -6.0, 1.5, z - hz - 1.0, z + hz + 1.0)
        if main:                                           # the cantilever's posts up to the deck over the pier
            for x in (-AHB_TRUSS_X, AHB_TRUSS_X):
                m.box("paint_grey", x - 0.8, x + 0.8, top, ahb_road(z) - 0.9, z - 1.0, z + 1.0)
    m.box("concrete", -edge, edge, -2.0, ahb_road(AHB_Z0) - 1.4, AHB_Z0, AHB_Z0 + 6.0)
    m.box("concrete", -edge, edge, ahb_road(AHB_Z1) - 14.0, ahb_road(AHB_Z1) - 1.4, AHB_Z1 - 6.0, AHB_Z1)
    z = AHB_Z0 + 20.0
    while z < AHB_Z1 - 10.0:
        for x in (-(edge - 0.2), edge - 0.2):
            lamp(light_id, m, x, ahb_road(z) + 1.0, z)
        z += 40.0


def ahb_build(m):
    ahb_real(m)
    finish(m, AHB_ID)


AHB_LAT2, AHB_LON2 = origin_at(ahb_build, AHB_ID, AHB_LAT, AHB_LON, AHB_HEADING)


@landmark(
    AHB_ID, "Auckland Harbour Bridge",
    "Auckland's cantilever truss bridge across the Waitemata Harbour between Westhaven and Northcote, opened in 1959: 1 101 m "
    "long in nine spans, the longest 242 m with 39 m of clearance above high water. It carries the Auckland Northern "
    "Motorway (SH 1) on three carriageways: four lanes in the middle, two of them reversible, and on each side two lanes "
    "added in 1969, northbound on the west and southbound on the east.",
    "Auckland Harbour Bridge",
    dict(latitude=AHB_LAT2, longitude=AHB_LON2, heading_deg=AHB_HEADING, osm="way/302049182"),
    structure=dict(road_speed_kmh=80, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def auckland_harbour_bridge(m):
    ahb_build(m)


def ahb_tables(light_id=AHB_ID, clip=True):
    at = lambda x, z: at_game(light_id, x, z)
    edge, pier = (AHB_EDGE, 19.0) if clip else (AHB_MIDDLE_HALF + 0.6, 10.0)
    zs = ahb_stations()
    text = ""
    for name, x, lanes in (("west", -AHB_CLIP_X, [2, 0]), ("middle", 0.0, [2, 2]), ("east", AHB_CLIP_X, [0, 2])):
        line = [(at(x, z)[0], round(ahb_road(z), 2), at(x, z)[1]) for z in zs]
        if not clip and name != "middle":
            continue
        # The middle carriageway's moveable barrier (issue #926): a northbound lane runs south into the city in the
        # morning, a southbound lane north out of it in the evening. Lanes are counted from the middle.
        controls = {"reversible": ["forward 1 06:00-10:00", "backward 1 15:00-19:00"], "reversible_by": "barrier"} if name == "middle" and clip else {}
        text += deck_table(name, line, network="road", preset="core.trunk-road", lanes=lanes, lane_width_m=3.4, **controls) + "\n"
    solids = []
    for z in AHB_PIERS:
        gx, gz = at(0.0, z)
        solids.append((gx, gz, pier, 6.0 if z in AHB_MAIN else 4.0, min(ahb_soffit(z - 1.0), ahb_soffit(z + 1.0))))
    for z in (AHB_Z0 + 3.0, AHB_Z1 - 3.0):
        gx, gz = at(0.0, z)
        solids.append((gx, gz, edge, 3.0, ahb_road(z) - 1.4))
    deck = []
    for za, zb, _ in ahb_spans():
        n = max(1, int(math.ceil((zb - za - 2.0) / 25.0)))
        for k in range(n + 1):
            z = za + 1.0 + (zb - za - 2.0) * k / n
            gx, gz = at(0.0, z)
            deck.append((gx, gz, ahb_soffit(z)))
    depth = max(ahb_road(z) - ahb_soffit(z) for z, _ in [(p[1] + SHIFTS[light_id][1], 0) for p in deck]) + 6.0
    text += "\n".join(["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(edge)}",
                       "deck_x = 0.0", f"deck_depth_m = {num(math.ceil(depth))}", ""]) + "\n"
    return text


EXTRA[AHB_ID] = ahb_tables()

AHB_1959 = AHB_ID + "-1959"


def ahb_1959_build(m):
    ahb_real(m, AHB_1959, clip=False)
    finish(m, AHB_1959)


AHB_LAT3, AHB_LON3 = origin_at(ahb_1959_build, AHB_1959, AHB_LAT, AHB_LON, AHB_HEADING)


@landmark(
    AHB_1959, "Auckland Harbour Bridge (1959)",
    "Auckland's cantilever truss bridge across the Waitemata Harbour between Westhaven and Northcote as it opened in May 1959: "
    "1 101 m long in nine spans, the longest 242 m with 39 m of clearance above high water, and only four lanes wide, "
    "without a footway, to save money. Ten years later four more lanes had to be hung on its sides.",
    "Auckland Harbour Bridge",
    dict(latitude=AHB_LAT3, longitude=AHB_LON3, heading_deg=AHB_HEADING, osm="way/302049182"),
    structure=dict(road_speed_kmh=80, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def auckland_harbour_bridge_1959(m):
    ahb_1959_build(m)


EXTRA[AHB_1959] = ahb_tables(AHB_1959, clip=False)

# The upgrade: 7.4 million New Zealand dollars of 1969, brought to 2025 as the 1959 bridge's cost is in landmark_figures.py.
PACK["stages"] = {AHB_ID: {"upgrade": 75, "earlier": [{"id": AHB_1959, "pieces": [AHB_1959], "since": "1959-05", "price": 210}]}}



# =============================================================================
# Haʻamonga ʻa Maui, Tongatapu (about 1300)
# =============================================================================

HM_ID = "haamonga-a-maui"
HM_LAT, HM_LON = -21.1365896, -175.0480804       # the middle of the OSM outline (way 687265667)
HM_HEADING = 38.6                                 # square to the outline's long axis (bearing 128.6); the front an estimate
HM_H, HM_L = 5.2, 5.8                             # Wikidata: height and length
HM_PAD = (10.2, 5.3)                              # the OSM outline: along the lintel, across it
HM_LEG_X, HM_LEG_Z = 1.5, 1.4                     # estimated: each upright's section
HM_LINTEL_D, HM_LINTEL_T = 0.6, 1.2               # estimated: the lintel's depth and thickness


@landmark(
    HM_ID, "Haʻamonga ʻa Maui",
    "The stone trilithon on Tongatapu, Tonga, raised about 1300: two upright stones carrying a lintel across their tops, "
    "5.2 m high and 5.8 m long. An open historic site.",
    "Haʻamonga ʻa Maui",
    dict(latitude=HM_LAT, longitude=HM_LON, heading_deg=HM_HEADING, osm="way/687265667"),
    storeys=1, jobs=0, basement_levels=0, depth_m=1.0)
def haamonga_a_maui(m):
    """Symmetric about both axes (+X along the lintel, +Z the front); no mirror. Height and length Wikidata's, the pad the OSM
    outline; the stones' sections are estimates."""
    m.cbox("grass", 0.0, 0.0, HM_PAD[0], HM_PAD[1], -0.2, 0.05)              # the site, as OSM outlines it
    top = HM_H - HM_LINTEL_D + 0.15                                          # the uprights run a little into the lintel
    for s in (-1, 1):
        cx = s * (HM_L / 2 - HM_LEG_X / 2)
        m.taper("render_grey", HM_LEG_X, HM_LEG_X - 0.2, -0.5, top, -HM_LEG_Z / 2, HM_LEG_Z / 2,
                -HM_LEG_Z / 2 + 0.1, HM_LEG_Z / 2 - 0.1, cx=cx)
    m.box("render_grey", -HM_L / 2, HM_L / 2, HM_H - HM_LINTEL_D, HM_H, -HM_LINTEL_T / 2, HM_LINTEL_T / 2)


attraction(HM_ID, "landmark", 300, 8, 18, "daily", 0, 30, outdoor=True,
           note="An open site, free to visit; the hours, the capacity and the stay are estimates.")


# =============================================================================
# Walls, arches and gables for the station and the two cathedrals
# =============================================================================

def on_wall(m, mat, fr, pts, d0, d1):
    """A convex (u, y) polygon on a wall, from d0 to d1 metres out of its face. fr: (x, z, ux, uz, nx, nz), a point on the
    face, the direction u runs along it and its outward normal."""
    x, z, ux, uz, nx, nz = fr
    n = len(pts)
    p = [(x + ux * u + nx * d, y, z + uz * u + nz * d) for d in (d0, d1) for u, y in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def wall_box(m, mat, fr, u0, u1, y0, y1, d0=-0.05, d1=0.1):
    on_wall(m, mat, fr, [(u0, y0), (u1, y0), (u1, y1), (u0, y1)], d0, d1)


def front(z, x=0.0):
    return (x, z, 1, 0, 0, 1)


def back(z, x=0.0):
    return (x, z, 1, 0, 0, -1)


def side(x, s, z=0.0):
    """The face at x that looks to +X (s = 1) or -X (s = -1); u runs along z."""
    return (x, z, 0, 1, s, 0)


def arch_shape(u, y0, w, h, seg=6, pointed=False):
    """An opening w wide and h high, its foot at y0: round-headed, or a Gothic point 0.9 of the width high."""
    if pointed:
        r, k = w / 2, 0.9 * w
        s = y0 + h - k
        return [(u - r, y0), (u + r, y0), (u + r, s), (u + r * 0.86, s + k * 0.4), (u + r * 0.5, s + k * 0.76), (u, s + k),
                (u - r * 0.5, s + k * 0.76), (u - r * 0.86, s + k * 0.4), (u - r, s)]
    r = w / 2
    return [(u - r, y0), (u + r, y0)] + [(u + r * math.cos(math.pi * k / seg), y0 + h - r + r * math.sin(math.pi * k / seg))
                                         for k in range(seg + 1)]


def opening(m, fr, u, y0, w, h, mat="window", trim=None, frame=0.3, pointed=False, seg=6, d=0.1):
    """A window or a door drawn proud of the wall, in a frame of another stone when trim names one."""
    if trim:
        on_wall(m, trim, fr, arch_shape(u, y0 - (frame if y0 > 0.5 else 0.0), w + 2 * frame, h + frame + (frame if y0 > 0.5 else 0.0), seg, pointed),
                -0.05, d)
        d += 0.05
    on_wall(m, mat, fr, arch_shape(u, y0, w, h, seg, pointed), -0.05, d)


def open_arch(m, mat, fr, u0, u1, pier, y0, spring, y1, thick, seg=4):
    """One bay of an open arcade: half a pier each side and the wall over a round arch, up to y1."""
    a, b = u0 + pier / 2, u1 - pier / 2
    wall_box(m, mat, fr, u0, a, y0, y1, -thick, 0.0)
    wall_box(m, mat, fr, b, u1, y0, y1, -thick, 0.0)
    c, r = (a + b) / 2, (b - a) / 2
    curve = [(c - r * math.cos(math.pi * k / seg), spring + r * math.sin(math.pi * k / seg)) for k in range(seg + 1)]
    for p, q in zip(curve, curve[1:]):
        on_wall(m, mat, fr, [p, q, (q[0], y1), (p[0], y1)], -thick, 0.0)


def quoins(m, mat, x, z, sx, sz, y0, y1, step=1.0, size=0.9, proud=0.12):
    """Pale blocks up an outer corner at (x, z) that looks to sx and sz, every other course."""
    n = int((y1 - y0) // step)
    for k in range(0, n, 2):
        xs = sorted((x + sx * proud, x - sx * size))
        zs = sorted((z + sz * proud, z - sz * size))
        m.box(mat, xs[0], xs[1], y0 + k * step, y0 + (k + 1) * step, zs[0], zs[1])


def balustrade(m, mat, fr, u0, u1, y, h=1.0, step=1.2, t=0.35):
    """Posts under a rail along a wall's edge."""
    wall_box(m, mat, fr, u0, u1, y + h - 0.22, y + h, -t, 0.0)
    wall_box(m, mat, fr, u0, u1, y, y + 0.15, -t, 0.0)
    n = max(2, int(round((u1 - u0) / step)))
    for k in range(n + 1):
        u = u0 + 0.12 + (u1 - u0 - 0.24) * k / n
        wall_box(m, mat, fr, u - 0.12, u + 0.12, y + 0.15, y + h - 0.22, -t + 0.06, -0.06)


def cupola_dome(m, mat, cx, cz, y, r, h, seg=8, rings=4):
    """The upper half of an ellipsoid standing at y."""
    p = []
    for g in range(rings):
        phi = math.pi / 2 * g / rings
        for i in range(seg):
            a = 2 * math.pi * (i + 0.5) / seg
            p.append((cx + r * math.cos(phi) * math.cos(a), y + h * math.sin(phi), cz + r * math.cos(phi) * math.sin(a)))
    p.append((cx, y + h, cz))
    faces = [tuple(range(seg))]
    for g in range(rings - 1):
        faces += [(g * seg + i, g * seg + (i + 1) % seg, (g + 1) * seg + (i + 1) % seg, (g + 1) * seg + i) for i in range(seg)]
    faces += [((rings - 1) * seg + i, (rings - 1) * seg + (i + 1) % seg, rings * seg) for i in range(seg)]
    m.solid(mat, p, faces)


def prism(m, mat, pts, y0, y1):
    """An upright prism on a convex plan (x, z)."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def cone_roof(m, mat, pts, y, apex):
    """A pointed roof over a convex plan (x, z), up to the apex (x, y, z)."""
    n = len(pts)
    m.solid(mat, [(x, y, z) for x, z in pts] + [apex], [tuple(range(n))] + [(i, (i + 1) % n, n) for i in range(n)])


# =============================================================================
# Dunedin Railway Station (1906)
# =============================================================================

DN_ID = "dunedin-railway-station"
DN_LAT, DN_LON, DN_HEADING = -45.875278, 170.508889, 313.4          # the plan is drawn about this point; the front's bearing
DN_H = 37.0                                                          # published: the clock tower
# Metres right (real x, bearing 43.4) and forward (z, bearing 313.4) of that point (OSM way 88748723).
DN_BACK = -12.7
DN_MAIN = (-45.0, 34.4)                                              # the main block, behind the arcade
DN_ARCADE_Z, DN_WALL_Z = 4.6, 1.4                                    # the arcade's face; the wall behind it (estimated)
DN_TOWER = (-51.9, -44.9, -2.0, 5.0)                                 # the outline's south-west corner; its size estimated
DN_PORCH = (-15.1, -3.8, 10.8)                                       # the carriage porch: x0, x1, its face
DN_BAY = (22.3, 28.6, 5.9)                                           # the gabled bay by the turret
DN_TURRET = (31.7, 4.1, 3.35)                                        # the octagonal turret
DN_WING = (34.4, 71.4, -3.0)                                         # the narrow wing
DN_FLOOR, DN_EAVE, DN_RIDGE = 5.2, 10.4, 15.6                        # estimated
DN_WING_RIDGE = 8.0                                                  # OSM: height


def dn_gable(m, x, z, w, y0, y1, depth, roof=True, window=True):
    """A stone dormer with a stepped Flemish gable, its face at z looking forward, and its little roof behind."""
    fr = front(z, x)
    h = y1 - y0
    wall_box(m, "slate", fr, -w / 2, w / 2, y0, y0 + h * 0.55, -0.7, 0.0)
    wall_box(m, "render_cream", fr, -w / 2 - 0.15, w / 2 + 0.15, y0 + h * 0.5, y0 + h * 0.6, -0.75, 0.12)
    wall_box(m, "render_cream", fr, -w * 0.36, w * 0.36, y0 + h * 0.6, y0 + h * 0.76, -0.7, 0.02)
    on_wall(m, "render_cream", fr, [(-w * 0.27, y0 + h * 0.76), (w * 0.27, y0 + h * 0.76), (0.0, y1)], -0.7, 0.06)
    for s in (-1, 1):
        wall_box(m, "render_cream", fr, *sorted((s * (w / 2 + 0.06), s * (w / 2 - 0.35))), y0, y0 + h * 0.5, -0.73, 0.1)
        m.pyramid_roof("render_cream", x + s * w / 2 - 0.2, x + s * w / 2 + 0.2, z - 0.5, z - 0.1, y0 + h * 0.6, h * 0.22)
    if window:
        opening(m, fr, 0.0, y0 + h * 0.08, w * 0.4, h * 0.38, trim="render_cream", frame=0.18)
    if roof:
        m.gable_roof("terracotta", x - w * 0.4, x + w * 0.4, z - depth, z - 0.6, y0 + 0.1, h * 0.58, along="z")


def dn_cupola(m, x, z, y0, r, y1):
    """A small lantern on a ridge under a copper dome, to y1."""
    h = y1 - y0
    m.frustum("copper_green", x, z, r * 1.5, r * 1.1, y0, y0 + h * 0.25, seg=8)
    m.frustum("window", x, z, r * 0.75, r * 0.75, y0 + h * 0.25, y0 + h * 0.62, seg=8)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.cbox("falu_red", x + r * 0.9 * math.cos(a), z + r * 0.9 * math.sin(a), r * 0.22, r * 0.22, y0 + h * 0.25, y0 + h * 0.62)
    m.frustum("copper_green", x, z, r * 1.3, r * 1.2, y0 + h * 0.62, y0 + h * 0.67, seg=8)
    cupola_dome(m, "copper_green", x, z, y0 + h * 0.67, r * 1.05, h * 0.2)
    m.frustum("copper_green", x, z, 0.08, 0.0, y0 + h * 0.86, y1, seg=4)


def dn_real(m):
    dark, pale, roof, glass = "slate", "render_cream", "terracotta", "window"
    x0, x1 = DN_MAIN
    zb, zf, zw = DN_BACK, DN_ARCADE_Z, DN_WALL_Z
    # The main block: basalt walls, bands of pale stone, the long tiled roof.
    m.box(dark, x0 - 6.9, x1, 0.0, DN_EAVE - 0.6, zb, zw)
    m.box(pale, x0 - 7.0, x1 + 0.2, 0.0, 0.9, zb - 0.1, zw + 0.1)
    m.box(pale, x0 - 7.0, x1 + 0.2, DN_FLOOR + 0.2, DN_FLOOR + 0.6, zb - 0.1, zw + 0.1)
    m.box(pale, x0 - 7.3, x1 + 0.4, DN_EAVE - 0.6, DN_EAVE, zb - 0.4, zw + 0.4)
    m.gable_roof(roof, x0 - 7.0, x1, zb, zw, DN_EAVE, DN_RIDGE - DN_EAVE, along="x", hip=6.5)
    m.box(pale, x0 - 0.4, x1 - 6.6, DN_RIDGE - 0.25, DN_RIDGE + 0.1, (zb + zw) / 2 - 0.2, (zb + zw) / 2 + 0.2)
    # The arcade along the front, granite pillars under pale arches, a balcony on top.
    fr = front(zf)
    runs = ((x0, DN_PORCH[0], 8), (DN_PORCH[1], DN_BAY[0], 7))
    for a, b, n in runs:
        for k in range(n):
            u0, u1 = a + (b - a) * k / n, a + (b - a) * (k + 1) / n
            open_arch(m, pale, fr, u0, u1, 0.9, 2.4, 2.9, DN_FLOOR - 0.4, 0.9, seg=5)
            on_wall(m, dark, fr, [(u0 + 0.12, 3.9), (u0 + 0.75, 4.6), (u0 + 0.12, 4.6)], -0.05, 0.05)
            on_wall(m, dark, fr, [(u1 - 0.12, 3.9), (u1 - 0.12, 4.6), (u1 - 0.75, 4.6)], -0.05, 0.05)
            opening(m, front(zw), (u0 + u1) / 2, 0.9 if k % 3 else 0.1, 1.9, 3.0 if k % 3 else 3.8, mat=glass if k % 3 else "door", trim=pale)
            # The upper windows, two lights to a bay.
            opening(m, front(zw), (u0 + u1) / 2, 6.5, 2.0, 2.6, trim=pale, frame=0.4)
            wall_box(m, pale, front(zw), (u0 + u1) / 2 - 0.1, (u0 + u1) / 2 + 0.1, 6.5, 8.9, -0.05, 0.2)
        for k in range(n + 1):
            u = a + (b - a) * k / n
            u = min(max(u, a + 0.45), b - 0.45)
            m.cbox(pale, u, zf - 0.45, 1.0, 1.0, 0.0, 0.8)
            m.frustum("render_pink", u, zf - 0.45, 0.36, 0.32, 0.8, 2.1, seg=8)
            m.cbox(pale, u, zf - 0.45, 0.95, 1.0, 2.1, 2.4)
        m.box("concrete_light", a, b, DN_FLOOR - 0.4, DN_FLOOR, zw, zf + 0.15)
        m.box("paving", a, b, 0.0, 0.12, zw, zf - 0.05)
        balustrade(m, pale, front(zf + 0.1), a, b, DN_FLOOR, h=1.0, step=1.0)
    # The dormers along the eaves, their gables of pale stone.
    for x in (-39.6, -31.4, -23.2, 2.6, 9.6, 16.6):
        dn_gable(m, x, zw + 0.45, 3.6, DN_EAVE - 0.2, 14.6, 4.6)
    # The middle pavilion: the carriage porch, the great Flemish gable and the steep roof behind it.
    px0, px1, pz = DN_PORCH
    pm = (px0 + px1) / 2
    fr = front(pz)
    for u0, u1 in ((px0, px0 + 3.2), (px0 + 3.2, px1 - 3.2), (px1 - 3.2, px1)):
        open_arch(m, pale, fr, u0, u1, 1.0, 0.0, 2.6, 5.4, 1.0, seg=6)
    for s, x in ((-1, px0), (1, px1)):
        for z0 in (zf, zf + (pz - 1.0 - zf) / 2):
            open_arch(m, pale, side(x, s), z0, z0 + (pz - 1.0 - zf) / 2, 0.9, 0.0, 2.7, 5.4, 0.9, seg=5)
    m.box("concrete_light", px0, px1, 5.4, 5.9, zf - 0.2, pz + 0.2)
    m.box("paving", px0 + 0.05, px1 - 0.05, 0.0, 0.14, zf - 0.05, pz - 0.05)
    for x in (px0 + 0.3, px0 + 3.2, px1 - 3.2, px1 - 0.3):
        m.cbox(pale, x, pz - 0.35, 0.9, 1.0, 5.9, 7.3)
        m.pyramid_roof(pale, x - 0.45, x + 0.45, pz - 0.85, pz + 0.15, 7.3, 0.8)
    balustrade(m, pale, front(pz), px0 + 0.4, px1 - 0.4, 5.9, step=1.0)
    for s, x in ((-1, px0), (1, px1)):
        balustrade(m, pale, side(x, s), zf + 0.4, pz - 0.4, 5.9, step=1.0)
    gx0, gx1, gz = px0 - 0.9, px1 + 0.9, zf - 0.6
    m.box(dark, gx0, gx1, 0.0, 14.2, zb, gz)
    m.box(pale, gx0 - 0.25, gx1 + 0.25, 13.4, 14.2, zb - 0.2, gz + 0.3)
    m.box(pale, gx0 - 0.15, gx1 + 0.15, 9.8, 10.4, gz - 1.5, gz + 0.2)
    for s, x in ((-1, gx0), (1, gx1)):
        quoins(m, pale, x, gz, s, 1, 5.9, 13.4)
    m.gable_roof(roof, gx0, gx1, zb, gz - 0.5, 14.2, 7.6, along="z")
    fr = front(gz, pm)
    for u in (-4.6, 0.0, 4.6):
        opening(m, fr, u, 0.14, 2.4, 4.0, mat="door", trim=pale)
    opening(m, fr, 0.0, 6.6, 4.2, 5.2, trim=pale, frame=0.6, seg=8)
    for u in (-0.75, 0.75):
        wall_box(m, pale, fr, u - 0.12, u + 0.12, 6.6, 11.0, -0.05, 0.24)
    for u in (-4.7, 4.7):
        opening(m, fr, u, 6.8, 1.6, 2.8, trim=pale, frame=0.35)
        opening(m, fr, u, 11.0, 1.3, 1.8, trim=pale, frame=0.3)
    # The gable in three steps, pale at the edges, dark in the middle, a crest at the top.
    for w, y0, y1 in ((11.6, 14.2, 16.4), (8.6, 16.4, 19.0), (5.4, 19.0, 21.6)):
        wall_box(m, pale, fr, -w / 2, w / 2, y0, y1, -0.9, 0.0)
        wall_box(m, dark, fr, -w / 2 + 0.9, w / 2 - 0.9, y0 + 0.3, y1 - 0.3, -0.05, 0.08)
        wall_box(m, pale, fr, -w / 2 - 0.2, w / 2 + 0.2, y1 - 0.3, y1, -0.95, 0.2)
        for s in (-1, 1):
            m.pyramid_roof(pale, pm + s * w / 2 - 0.35, pm + s * w / 2 + 0.35, gz - 0.8, gz - 0.1, y1, 1.3)
    on_wall(m, pale, fr, [(-2.0, 21.6), (2.0, 21.6), (1.1, 23.4), (0.0, 24.1), (-1.1, 23.4)], -0.8, 0.05)
    m.cbox(pale, pm, gz - 0.4, 0.6, 0.6, 23.8, 25.0)
    opening(m, fr, 0.0, 16.9, 1.5, 1.7, trim=pale, frame=0.25, d=0.14)
    for s in (-1, 1):                                            # the little copper turrets beside the gable
        x = pm + s * 6.3
        m.frustum(pale, x, gz - 0.5, 0.75, 0.7, 14.2, 16.2, seg=8)
        cupola_dome(m, "copper_green", x, gz - 0.5, 16.2, 0.8, 0.9)
        m.frustum("copper_green", x, gz - 0.5, 0.08, 0.0, 17.0, 18.2, seg=4)
    dn_cupola(m, pm, -6.0, 21.2, 1.5, 28.4)
    for x in (-30.0, 13.0):
        dn_cupola(m, x, (zb + zw) / 2, DN_RIDGE - 0.3, 0.8, 19.2)
    # The gabled bay and the octagonal turret at the north-east end of the front.
    bx0, bx1, bz = DN_BAY
    m.box(dark, bx0, bx1, 0.0, DN_EAVE + 0.4, zw - 1.0, bz)
    for y0, y1 in ((0.0, 0.9), (DN_FLOOR, DN_FLOOR + 0.5), (DN_EAVE - 0.2, DN_EAVE + 0.48)):
        m.box(pale, bx0 - 0.15, bx1 + 0.15, y0, y1, zw - 1.06, bz + 0.15)
    quoins(m, pale, bx0, bz, -1, 1, 0.9, DN_EAVE - 0.2)
    dn_gable(m, (bx0 + bx1) / 2, bz, bx1 - bx0 - 0.4, DN_EAVE + 0.4, 16.6, 6.5)
    for y, h in ((1.4, 2.8), (6.4, 2.6)):
        opening(m, front(bz), (bx0 + bx1) / 2, y, 2.4, h, trim=pale, frame=0.45)
    tx, tz, tr = DN_TURRET
    m.box(dark, bx1, x1, 0.0, DN_EAVE - 0.1, zw - 1.0, tz)
    m.frustum(dark, tx, tz, tr, tr, 0.0, 12.0, seg=8)
    for y0, y1, r in ((0.0, 0.9, 0.12), (DN_FLOOR, DN_FLOOR + 0.5, 0.12), (8.8, 12.0, 0.08), (12.0, 12.6, 0.4)):
        m.frustum(pale, tx, tz, tr + r, tr + r, y0, y1, seg=8)
    ap = tr * math.cos(math.pi / 8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        c, s = math.cos(a), math.sin(a)
        if s < -0.3:
            continue
        fr = (tx + ap * c, tz + ap * s, -s, c, c, s)
        for y, h in ((1.4, 2.6), (6.1, 2.4), (9.4, 1.9)):
            opening(m, fr, 0.0, y, 1.1, h, trim=pale, frame=0.28, seg=4, d=0.16)
    m.frustum(roof, tx, tz, tr + 0.35, 0.15, 12.6, 21.6, seg=8)
    m.frustum("copper_green", tx, tz, 0.22, 0.0, 21.3, 24.1, seg=6)                    # the finial, 79 ft (published)
    # The narrow wing, one storey (OSM: 8 m).
    wx0, wx1, wz = DN_WING
    m.box(dark, wx0, wx1, 0.0, 4.6, zb, wz)
    m.box(pale, wx0, wx1 + 0.1, 0.0, 0.6, zb - 0.08, wz + 0.1)
    m.box(pale, wx0, wx1 + 0.25, 4.6, 5.0, zb - 0.2, wz + 0.25)
    m.gable_roof(roof, wx0, wx1 + 0.2, zb - 0.2, wz + 0.2, 5.0, DN_WING_RIDGE - 5.0, along="x", hip=3.5)
    for k in range(9):
        u = wx0 + (wx1 - wx0) * (k + 0.5) / 9
        opening(m, front(wz), u, 0.2 if k % 4 == 1 else 1.2, 1.7, 3.6 if k % 4 == 1 else 2.6, mat="door" if k % 4 == 1 else glass, trim=pale)
    # The platform side: doors and windows in pale frames.
    for k in range(24):
        u = -50.0 + 5.1 * k
        top = 2 if u < x1 - 1.0 else 1
        opening(m, back(zb), u, 0.2 if k % 3 == 1 else 1.2, 1.8, 3.6 if k % 3 == 1 else 2.6, mat="door" if k % 3 == 1 else glass, trim=pale)
        if top == 2:
            opening(m, back(zb), u, 6.5, 1.8, 2.4, trim=pale)
    # The clock tower: dark stone with pale quoins, the clock, a pale belfry stage with a balustrade, the copper-domed lantern.
    tx0, tx1, tz0, tz1 = DN_TOWER
    cx, cz, h = (tx0 + tx1) / 2, (tz0 + tz1) / 2, (tx1 - tx0) / 2
    m.box(dark, tx0, tx1, 0.0, 22.0, tz0, tz1)
    for y0, y1, g in ((0.0, 1.2, 0.2), (DN_FLOOR, DN_FLOOR + 0.6, 0.15), (DN_EAVE - 0.6, DN_EAVE, 0.25), (14.2, 14.7, 0.15), (19.2, 19.7, 0.15), (21.4, 22.0, 0.35)):
        m.cbox(pale, cx, cz, 2 * (h + g), 2 * (h + g), y0, y1)
    for sx in (-1, 1):
        for sz in (-1, 1):
            quoins(m, pale, cx + sx * h, cz + sz * h, sx, sz, 1.2, 21.4)
    m.cbox(pale, cx, cz, 6.4, 6.4, 22.0, 28.6)
    m.cbox(pale, cx, cz, 7.4, 7.4, 28.6, 29.3)
    m.cbox(pale, cx, cz, 4.4, 4.4, 29.3, 30.2)
    for sx, sz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        fr = (cx + sx * h, cz + sz * h, abs(sz), abs(sx), sx, sz)
        for y, hh in ((1.8, 2.6), (6.6, 2.4), (11.2, 2.2)):
            for u in (-1.3, 1.3):
                opening(m, fr, u, y, 0.9, hh, trim=pale, frame=0.28, seg=4)
        # The clock's face, 55 ft up (published), in a pale surround.
        wall_box(m, pale, fr, -1.9, 1.9, 14.9, 18.9, -0.05, 0.14)
        for r, mat, d in ((1.5, "iron", 0.2), (1.35, "trim_white", 0.25)):
            on_wall(m, mat, fr, [(r * math.cos(math.pi * j / 8), 16.8 + r * math.sin(math.pi * j / 8)) for j in range(16)], -0.05, d)
        wall_box(m, "iron", fr, -0.07, 0.07, 16.75, 17.95, 0.0, 0.3)
        wall_box(m, "iron", fr, 0.0, 0.8, 16.73, 16.87, 0.0, 0.3)
        fr = (cx + sx * 3.2, cz + sz * 3.2, abs(sz), abs(sx), sx, sz)
        for u in (-1.85, 0.0, 1.85):
            opening(m, fr, u, 23.0, 1.1, 4.2, seg=6)
        for u in (-2.75, -0.92, 0.92, 2.75):
            wall_box(m, pale, fr, u - 0.22, u + 0.22, 22.0, 28.6, -0.05, 0.25)
        balustrade(m, pale, (cx + sx * 3.7, cz + sz * 3.7, abs(sz), abs(sx), sx, sz), -3.7, 3.7, 29.3, h=1.1)
        for s in (-1, 1):
            if sx:
                m.frustum(pale, cx + sx * 3.4, cz + s * 3.4, 0.5, 0.4, 29.3, 30.9, seg=6)
                cupola_dome(m, pale, cx + sx * 3.4, cz + s * 3.4, 30.9, 0.45, 0.8, seg=6, rings=3)
    m.frustum(pale, cx, cz, 1.9, 1.8, 30.2, 33.4, seg=8)
    ap = 1.85 * math.cos(math.pi / 8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        c, s = math.cos(a), math.sin(a)
        opening(m, (cx + ap * c, cz + ap * s, -s, c, c, s), 0.0, 30.7, 0.75, 2.2, seg=4)
    m.frustum(pale, cx, cz, 2.3, 2.3, 33.4, 33.8, seg=8)
    cupola_dome(m, "copper_green", cx, cz, 33.8, 1.9, 1.7, seg=8, rings=4)
    m.frustum("copper_green", cx, cz, 0.25, 0.0, 35.3, DN_H, seg=6)


def dn_build(m):
    dn_real(m)
    finish(m, DN_ID)


DN_LAT2, DN_LON2 = origin_at(dn_build, DN_ID, DN_LAT, DN_LON, DN_HEADING)


@landmark(
    DN_ID, "Dunedin Railway Station",
    "Dunedin's railway station on Anzac Square, opened in 1906 to George Troup's design in the Flemish Renaissance style: dark "
    "basalt dressed in pale Oamaru stone, an arcade on pillars of pink granite along the front, roofs of terracotta tiles with "
    "copper cupolas, and a clock tower 37 m high at its southern corner.",
    "Dunedin Railway Station",
    dict(latitude=DN_LAT2, longitude=DN_LON2, heading_deg=DN_HEADING, osm="way/88748723"),
    storeys=3, jobs=40, basement_levels=0, depth_m=4.0)
def dunedin_railway_station(m):
    dn_build(m)


attraction(DN_ID, "landmark", 1500, 8, 17, "daily", 0, 45,
           note="Free to walk through; the hours, the capacity and the stay are estimates.")


# =============================================================================
# Sacred Heart Cathedral, Suva (1902, its towers 1939)
# =============================================================================

SV_ID = "sacred-heart-cathedral-suva"
SV_LAT, SV_LON, SV_HEADING = -18.13982, 178.4254, 256.1              # the plan is drawn about this point; the front's bearing
SV_H = 21.0                                                          # estimated: the towers' pinnacles
# Metres right (real x, bearing 346.1) and forward (z, bearing 256.1) of that point (OSM way 720329965).
SV_FRONT = (-11.8, 7.2, 22.9)                                        # the towers' front: x0, x1, z
SV_WIDE = (-14.0, 12.3, -17.2, 6.7)                                  # the wider part behind: x0, x1, z0, z1
SV_AXIS, SV_NAVE = -2.3, 5.2                                         # the nave's middle and half its width (estimated)
SV_TOWER = 5.6                                                       # estimated: a tower's side
SV_WALL, SV_RIDGE, SV_AISLE = 11.0, 15.5, 6.5                        # estimated


def sv_real(m):
    stone, trim, roof, glass = "brick_yellow", "render_cream", "zinc", "window"
    x0, x1, zf = SV_FRONT
    wx0, wx1, wz0, wz1 = SV_WIDE
    ax, hw, t = SV_AXIS, SV_NAVE, SV_TOWER
    # The nave, its clerestory over the aisles, and the roof.
    m.box(stone, ax - hw, ax + hw, 0.0, SV_WALL, wz0, zf - 1.2)
    m.box(trim, ax - hw - 0.15, ax + hw + 0.15, SV_WALL - 0.5, SV_WALL, wz0 - 0.12, zf - 1.4)
    m.gable_roof(roof, ax - hw - 0.4, ax + hw + 0.4, wz0 + 0.5, zf - 1.7, SV_WALL, SV_RIDGE - SV_WALL, along="z")
    # The aisles beside the nave, under lean-to roofs, and the wider part with the transept behind.
    for s, xo in ((-1, x0), (1, x1)):
        xi = ax + s * hw
        a, b = sorted((xi, xo))
        m.box(stone, a, b, 0.0, SV_AISLE - 0.4, wz1, zf - t)
        m.solid(roof, [(xi, SV_AISLE - 0.4, wz1), (xo + s * 0.3, SV_AISLE - 0.4, wz1), (xi, SV_AISLE + 1.9, wz1),
                       (xi, SV_AISLE - 0.4, zf - t), (xo + s * 0.3, SV_AISLE - 0.4, zf - t), (xi, SV_AISLE + 1.9, zf - t)],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (0, 2, 5, 3)])
        xo = wx0 if s < 0 else wx1
        a, b = sorted((xi, xo))
        m.box(stone, a, b, 0.0, SV_AISLE - 0.4, wz0, -2.6)
        m.solid(roof, [(xi, SV_AISLE - 0.4, wz0), (xo + s * 0.3, SV_AISLE - 0.4, wz0), (xi, SV_AISLE + 1.9, wz0),
                       (xi, SV_AISLE - 0.4, -2.6), (xo + s * 0.3, SV_AISLE - 0.4, -2.6), (xi, SV_AISLE + 1.9, -2.6)],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (0, 2, 5, 3)])
        # The windows of the aisles, the clerestory's pairs, and buttresses between them.
        n = 3
        for k in range(n):
            z = wz1 + (zf - t - wz1) * (k + 0.5) / n
            opening(m, side(x1 if s > 0 else x0, s), z, 1.6, 1.3, 3.4, trim=trim, frame=0.3)
        for k in range(4):
            z = wz0 + (-2.6 - wz0) * (k + 0.5) / 4
            opening(m, side(xo, s), z, 1.6, 1.3, 3.4, trim=trim, frame=0.3)
            m.box(trim, *sorted((xo - s * 0.1, xo + s * 0.45)), 0.0, 4.8, z - 2.05, z - 1.5)
        for k in range(8):
            z = wz0 + 1.8 + 4.3 * k
            if -2.6 < z < wz1 or z > zf - t - 0.5:
                continue
            opening(m, side(xi, s), z, 8.7, 1.1, 1.6, trim=trim, frame=0.2)
    m.box(stone, wx0, wx1, 0.0, 9.6, -2.6, wz1)
    m.box(trim, wx0 - 0.15, wx1 + 0.15, 9.2, 9.6, -2.8, wz1 + 0.15)
    m.gable_roof(roof, wx0 + 0.4, wx1 - 0.4, -2.9, wz1 + 0.3, 9.6, 4.6, along="x")
    for s, x in ((-1, wx0), (1, wx1)):                          # the transept's gables, a cross on each
        fr = side(x, s, (-2.6 + wz1) / 2)
        on_wall(m, stone, fr, [(-4.65, 9.6), (4.65, 9.6), (0.0, 14.6)], -0.6, 0.0)
        for q in (-1, 1):
            on_wall(m, trim, fr, [(q * 4.95, 9.6), (q * 4.3, 9.6), (0.0, 14.4), (0.0, 15.0)], -0.7, 0.12)
        for u in (-2.2, 0.0, 2.2):
            opening(m, fr, u, 2.0, 1.2, 5.0 if u == 0.0 else 4.2, trim=trim, frame=0.3)
        on_wall(m, trim, fr, [(1.0 * math.cos(math.pi * j / 6), 10.9 + 1.0 * math.sin(math.pi * j / 6)) for j in range(12)], -0.05, 0.1)
        on_wall(m, glass, fr, [(0.72 * math.cos(math.pi * j / 6), 10.9 + 0.72 * math.sin(math.pi * j / 6)) for j in range(12)], -0.05, 0.16)
    # The back wall: a gable and three tall windows.
    fr = back(wz0, ax)
    on_wall(m, stone, fr, [(-hw, SV_WALL), (hw, SV_WALL), (0.0, SV_RIDGE)], -0.6, 0.0)
    for u in (-2.8, 0.0, 2.8):
        opening(m, fr, u, 3.4, 1.4, 5.6, trim=trim, frame=0.3)
    # The front between the towers: three round-arched doors, a rose in a tall arch, the gable with the statue of Christ.
    gz = zf - 0.9
    gw = (x1 - x0) / 2 - t
    m.box(stone, ax - gw, ax + gw, 0.0, 12.5, gz - 1.4, gz)
    fr = front(gz, ax)
    on_wall(m, stone, fr, [(-gw, 12.5), (gw, 12.5), (0.0, 17.4)], -1.2, 0.0)
    for s in (-1, 1):
        on_wall(m, trim, fr, [(s * gw, 12.6), (s * gw, 13.2), (0.0, 18.0), (0.0, 17.3)], -1.3, 0.2)
    wall_box(m, trim, fr, -gw, gw, 6.1, 6.6, -0.1, 0.25)
    wall_box(m, trim, fr, -gw, gw, 12.2, 12.55, -0.1, 0.25)
    opening(m, fr, 0.0, 0.9, 2.8, 4.4, mat="door", trim=trim, frame=0.6, seg=8, d=0.3)
    opening(m, fr, 0.0, 7.0, 4.4, 4.9, mat=stone, trim=trim, frame=0.35, seg=8, d=0.12)
    for r, mat, d in ((1.75, trim, 0.25), (1.4, glass, 0.3)):
        on_wall(m, mat, fr, [(r * math.cos(math.pi * j / 8), 9.4 + r * math.sin(math.pi * j / 8)) for j in range(16)], -0.05, d)
    for j in range(4):
        a = math.pi * j / 4
        c, s = 1.4 * math.cos(a), 1.4 * math.sin(a)
        m.beam(trim, (ax - c, 9.4 - s, gz + 0.3), (ax + c, 9.4 + s, gz + 0.3), 0.14)
    opening(m, fr, 0.0, 13.4, 0.9, 1.9, trim=trim, frame=0.2)
    m.cbox(trim, ax, gz - 0.5, 1.0, 1.0, 17.4, 18.4)
    m.frustum("whitewash", ax, gz - 0.5, 0.42, 0.24, 18.4, 20.0, seg=8)
    m.ellipsoid("whitewash", ax, 20.25, gz - 0.5, 0.2, 0.26, 0.2, seg=6, rings=4)
    m.box("whitewash", ax - 0.75, ax + 0.75, 19.45, 19.65, gz - 0.6, gz - 0.35)
    # The two square towers: corner piers, a side door, a long window, paired belfry arches, a parapet with four pinnacles.
    for cx in (x0 + t / 2, x1 - t / 2):
        cz, h = zf - t / 2, t / 2
        m.cbox(stone, cx, cz, t - 0.3, t - 0.3, 0.0, 18.2)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.cbox(stone, cx + sx * (h - 0.45), cz + sz * (h - 0.45), 0.9, 0.9, 0.0, 18.2)
                m.cbox(trim, cx + sx * (h - 0.4), cz + sz * (h - 0.4), 0.8, 0.8, 18.6, 19.8)
                m.pyramid_roof(trim, cx + sx * (h - 0.4) - 0.45, cx + sx * (h - 0.4) + 0.45, cz + sz * (h - 0.4) - 0.45, cz + sz * (h - 0.4) + 0.45,
                               19.8, SV_H - 19.8)
        for y0, y1, g in ((0.0, 0.9, 0.15), (6.1, 6.6, 0.12), (12.2, 12.6, 0.12), (18.0, 18.6, 0.25)):
            m.cbox(trim, cx, cz, t + 2 * g, t + 2 * g, y0, y1)
        for sx, sz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            fr = (cx + sx * (h - 0.15), cz + sz * (h - 0.15), abs(sz), abs(sx), sx, sz)
            for u in (-0.95, 0.95):
                opening(m, fr, u, 13.4, 1.15, 3.7, trim=trim, frame=0.24)
            if sz < 0:
                continue
            opening(m, fr, 0.0, 7.6, 1.2, 3.4, trim=trim, frame=0.3)
            if sz > 0:
                opening(m, fr, 0.0, 0.9, 1.7, 3.6, mat="door", trim=trim, frame=0.45, d=0.18)
            else:
                opening(m, fr, 0.0, 1.8, 1.2, 3.2, trim=trim, frame=0.3)
            wall_box(m, trim, fr, -h + 0.9, h - 0.9, 18.6, 19.3, -0.35, 0.05)
        m.box(trim, cx - h + 0.9, cx + h - 0.9, 18.6, 19.3, cz - h + 0.1, cz - h + 0.5)
    # The steps to Pratt Street, curving round the south-west corner.
    for k in range(6):
        y0, y1, out = 0.14 * k, 0.14 * (k + 1), 2.8 - 0.42 * k
        m.box("concrete_light", x0, x1, y0, y1, zf - 0.4, zf + out)
        m.frustum("concrete_light", x0, zf, out, out, y0, y1, seg=20)
        m.box("concrete_light", x0 - out, x0 + 0.2, y0, y1, zf - 4.6, zf)


def sv_build(m):
    sv_real(m)
    finish(m, SV_ID)


SV_LAT2, SV_LON2 = origin_at(sv_build, SV_ID, SV_LAT, SV_LON, SV_HEADING)


@landmark(
    SV_ID, "Sacred Heart Cathedral, Suva",
    "The Catholic cathedral of Suva, Fiji, on Pratt Street in the middle of the city, blessed in 1902 and built of sandstone "
    "shipped from Sydney: a nave and transept behind a gabled front with a statue of Christ, between two square "
    "towers finished in 1939.",
    "Sacred Heart Cathedral",
    dict(latitude=SV_LAT2, longitude=SV_LON2, heading_deg=SV_HEADING, osm="way/720329965"),
    storeys=1, jobs=8, basement_levels=1, depth_m=4.0)
def sacred_heart_cathedral_suva(m):
    sv_build(m)


attraction(SV_ID, "landmark", 600, 8, 18, "daily", 0, 30,
           note="Free; the hours, the capacity and the stay are estimates.")


# =============================================================================
# Noumea Cathedral, Saint-Joseph (1887 to 1897)
# =============================================================================

NC_ID = "noumea-cathedral"
NC_LAT, NC_LON, NC_HEADING = -22.2728, 166.4446, 237.8               # the plan is drawn about this point; the front's bearing
NC_H = 25.75                                                         # published: the towers
NC_WALL, NC_RIDGE = 9.0, 15.5                                        # published: the walls and the building's height
# Metres right (real x, bearing 327.8) and forward (z, bearing 237.8) of that point (OSM way 37794199).
NC_FRONT = (-7.7, 11.5, 24.0, 31.0)                                  # the towers' front: x0, x1, z0, z1
NC_NAVE = (-4.3, 8.8)                                                # the nave's walls; its buttresses reach -5.3 and 9.8
NC_CROSS = (-17.4, 20.5, -14.9, -0.5)                                # the transept
NC_CHOIR = (-11.0, 15.4, -25.4, -14.9)                               # the choir with the rooms beside it
NC_RING = [(-10.8, -25.3), (-8.0, -32.8), (-1.7, -37.6), (6.4, -37.5), (12.6, -32.7), (15.2, -25.4)]     # round the apse
NC_CHAPEL = [(-1.6, -37.4), (-1.6, -38.6), (0.9, -40.6), (3.6, -40.7), (5.7, -39.3), (6.4, -37.4)]


def nc_buttress(m, x, z, sx, sz, h, out=1.1, w=0.9):
    """A stepped buttress of cut stone standing out of a wall at (x, z) towards sx or sz."""
    for y0, y1, o in ((0.0, h * 0.62, out), (h * 0.62, h, out * 0.55)):
        a = sorted((x - sx * 0.2, x + sx * o)) if sx else (x - w / 2, x + w / 2)
        b = sorted((z - sz * 0.2, z + sz * o)) if sz else (z - w / 2, z + w / 2)
        m.box("concrete_light", a[0], a[1], y0, y1, b[0], b[1])


def nc_gable(m, fr, half, stone):
    """A gable end over a wall: the triangle, its coping and a cross."""
    on_wall(m, "render_cream", fr, [(-half, NC_WALL), (half, NC_WALL), (0.0, NC_RIDGE + 0.2)], -0.7, 0.0)
    for s in (-1, 1):
        on_wall(m, stone, fr, [(s * (half + 0.3), NC_WALL - 0.2), (s * (half - 0.5), NC_WALL - 0.2), (0.0, NC_RIDGE), (0.0, NC_RIDGE + 0.8)], -0.8, 0.15)
    wall_box(m, stone, fr, -0.12, 0.12, NC_RIDGE + 0.6, NC_RIDGE + 2.4, -0.45, -0.2)
    wall_box(m, stone, fr, -0.55, 0.55, NC_RIDGE + 1.6, NC_RIDGE + 1.85, -0.45, -0.2)


def nc_real(m):
    wall_mat, stone, roof, glass = "render_cream", "concrete_light", "roof_red", "window"
    fx0, fx1, fz0, fz1 = NC_FRONT
    nx0, nx1 = NC_NAVE
    tx0, tx1, tz0, tz1 = NC_CROSS
    ax, half = (nx0 + nx1) / 2, (nx1 - nx0) / 2
    rise = NC_RIDGE - NC_WALL
    # The nave and choir under one roof, the transept across it.
    m.box(wall_mat, nx0, nx1, 0.0, NC_WALL, NC_CHOIR[2], fz0 + 1.0)
    m.gable_roof(roof, nx0 - 0.4, nx1 + 0.4, NC_CHOIR[2], fz0 + 2.0, NC_WALL, rise, along="z")
    m.box(wall_mat, tx0, tx1, 0.0, NC_WALL, tz0 + 0.8, tz1)
    m.gable_roof(roof, tx0 + 0.5, tx1 - 0.5, tz0 + 0.4, tz1 + 0.4, NC_WALL, rise, along="x")
    m.box(stone, nx0 - 0.1, nx1 + 0.1, 0.0, 0.9, tz1, fz0)
    m.box(stone, tx0 - 0.1, tx1 + 0.1, 0.0, 0.9, tz0 + 0.7, tz1 + 0.1)
    for s, x in ((-1, nx0), (1, nx1)):                                   # the nave's six bays
        for k in range(6):
            z = tz1 + 1.0 + (fz0 - tz1 - 1.6) * (k + 0.5) / 6
            opening(m, side(x, s), z, 2.4, 1.3, 5.0, trim=stone, frame=0.32, pointed=True)
        for k in range(7):
            nc_buttress(m, x, tz1 + 1.0 + (fz0 - tz1 - 1.6) * k / 6, s, 0, 7.8)
    tm, th = (tz0 + 0.8 + tz1) / 2, (tz1 - tz0 - 0.8) / 2
    for s, x in ((-1, tx0), (1, tx1)):                                   # the transept's ends
        fr = side(x, s, tm)
        nc_gable(m, fr, th, stone)
        opening(m, fr, 0.0, 3.2, 3.0, 7.2, trim=stone, frame=0.45, pointed=True)
        for u in (-1, 1):
            wall_box(m, stone, fr, u * 0.5 - 0.08, u * 0.5 + 0.08, 3.2, 8.4, -0.05, 0.22)
            opening(m, fr, u * 4.2, 3.2, 1.2, 4.4, trim=stone, frame=0.3, pointed=True)
        for z in (tz0 + 1.3, tz1 - 0.5):
            nc_buttress(m, x, z, s, 0, 8.4, out=0.8, w=1.1)
        for q, n in ((tz1, 1), (tz0 + 0.8, -1)):
            for f in (0.32, 0.72):
                xx = x + (ax - s * -half - x) * f
                if n > 0 or abs(xx - ax) > 14.0:
                    opening(m, (xx, q, 1, 0, 0, n), 0.0, 2.4, 1.2, 4.6, trim=stone, frame=0.3, pointed=True)
    # The rooms beside the choir, the apse and the low ring round it.
    cx0, cx1, cz0, cz1 = NC_CHOIR
    for a, b, s in ((cx0, nx0, -1), (nx1, cx1, 1)):
        m.box(wall_mat, a, b, 0.0, 5.0, cz0, cz1 + 1.0)
        xi, xo = (b, a - 0.3) if s < 0 else (a, b + 0.3)
        m.solid(roof, [(xi, 5.0, cz0), (xo, 5.0, cz0), (xi, 7.6, cz0), (xi, 5.0, cz1 + 1.0), (xo, 5.0, cz1 + 1.0), (xi, 7.6, cz1 + 1.0)],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (0, 2, 5, 3)])
        for z in (-17.8, -22.4):
            opening(m, side(a if s < 0 else b, s), z, 1.6, 1.1, 2.8, trim=stone, frame=0.25, pointed=True)
    prism(m, wall_mat, NC_RING, 0.0, 5.0)
    apse = [(ax + half * math.cos(math.pi * k / 6), cz0 - half * math.sin(math.pi * k / 6)) for k in range(7)]
    prism(m, wall_mat, apse, 0.0, NC_WALL)
    cone_roof(m, roof, [(ax + (x - ax) * 1.06, cz0 + (z - cz0) * 1.06) for x, z in apse], NC_WALL, (ax, NC_RIDGE, cz0))
    n = len(NC_RING)                                                     # the ring's lean-to roof up to the apse's wall
    inner = [(ax + half * 0.98 * math.cos(math.pi * (1 - k / (n - 1))), cz0 - half * 0.98 * math.sin(math.pi * (1 - k / (n - 1)))) for k in range(n)]
    for (p, q), (r, t) in zip(zip(NC_RING, NC_RING[1:]), zip(inner, inner[1:])):
        m.solid(roof, [(p[0], 5.0, p[1]), (q[0], 5.0, q[1]), (t[0], 5.0, t[1]), (r[0], 5.0, r[1]), (t[0], 7.2, t[1]), (r[0], 7.2, r[1])],
                [(0, 1, 2, 3), (0, 1, 4, 5), (3, 2, 4, 5), (0, 3, 5), (1, 2, 4)])
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        ux, uz = (q[0] - p[0]) / length, (q[1] - p[1]) / length
        nx, nz = (uz, -ux) if uz * (p[0] - ax) - ux * (p[1] - cz0) > 0 else (-uz, ux)
        if abs(ux) < 0.99:
            opening(m, (p[0], p[1], ux, uz, nx, nz), length / 2, 1.5, 1.2, 2.8, trim=stone, frame=0.25, pointed=True)
    prism(m, wall_mat, NC_CHAPEL, 0.0, 4.4)
    cone_roof(m, roof, NC_CHAPEL, 4.4, (2.4, 6.4, -37.6))
    # The front: two square towers of cut stone with a gable between them, the deep portal and the rose.
    w = 6.3
    gz = fz1 - 0.9
    ga, gb = fx0 + w, fx1 - w
    gm, gh = (ga + gb) / 2, (gb - ga) / 2
    fr = front(gz, gm)
    m.box(wall_mat, ga, gb, 0.0, 13.0, fz0, gz)
    on_wall(m, wall_mat, fr, [(-gh, 13.0), (gh, 13.0), (0.0, 17.6)], -1.0, 0.0)
    m.gable_roof(roof, ga, gb, fz0, gz - 0.8, 13.0, 3.4, along="z")
    for s in (-1, 1):
        on_wall(m, stone, fr, [(s * gh, 13.0), (s * gh, 13.7), (0.0, 18.3), (0.0, 17.5)], -1.1, 0.2)
    wall_box(m, stone, fr, -0.14, 0.14, 18.1, 20.2, -0.6, -0.3)
    wall_box(m, stone, fr, -0.6, 0.6, 19.2, 19.5, -0.6, -0.3)
    rings = ((5.6, 7.8), (4.7, 6.9), (3.8, 6.0), (2.9, 5.1))                      # the portal's arches, one within the other
    for i, (a, b) in enumerate(zip(rings, rings[1:])):
        outer, inner = arch_shape(0.0, 0.0, *a, pointed=True)[1:], arch_shape(0.0, 0.0, *b, pointed=True)[1:]
        outer.append((-a[0] / 2, 0.0))
        inner.append((-b[0] / 2, 0.0))
        for p, q, v, u in zip(outer, outer[1:], inner[1:], inner):
            on_wall(m, stone if i % 2 == 0 else "concrete", fr, [p, q, v, u], -0.05, 0.85 - 0.25 * i)
    on_wall(m, "door", fr, arch_shape(0.0, 0.0, 2.9, 5.1, pointed=True), -0.05, 0.12)
    for r, mat, d in ((1.75, stone, 0.2), (1.4, glass, 0.26)):
        on_wall(m, mat, fr, [(r * math.cos(math.pi * j / 8), 10.4 + r * math.sin(math.pi * j / 8)) for j in range(16)], -0.05, d)
    for j in range(4):
        c, s = 1.4 * math.cos(math.pi * j / 4), 1.4 * math.sin(math.pi * j / 4)
        m.beam(stone, (gm - c, 10.4 - s, gz + 0.26), (gm + c, 10.4 + s, gz + 0.26), 0.13)
    opening(m, fr, 0.0, 13.4, 0.8, 2.0, trim=stone, frame=0.2, pointed=True)
    for cx in (fx0 + w / 2, fx1 - w / 2):
        cz, h = fz1 - w / 2 - 0.35, w / 2
        m.cbox(stone, cx, cz, w - 0.9, w - 0.9, 0.0, 24.2)
        for sx in (-1, 1):                                               # the corner buttresses, in three steps
            for sz in (-1, 1):
                for y0, y1, g in ((0.0, 9.0, 1.5), (9.0, 17.0, 1.2), (17.0, 24.2, 0.95)):
                    m.cbox("concrete", cx + sx * (h - g / 2 - (1.5 - g) * 0.4), cz + sz * (h - g / 2 - (1.5 - g) * 0.4), g, g, y0, y1)
        for y0, y1, g in ((0.0, 1.0, 0.05), (8.7, 9.2, 0.02), (16.6, 17.1, -0.1), (23.7, 24.3, 0.0)):
            m.cbox("concrete", cx, cz, w + 2 * g, w + 2 * g, y0, y1)
        for sx, sz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            fr = (cx + sx * (h - 0.45), cz + sz * (h - 0.45), abs(sz), abs(sx), sx, sz)
            for u in (-0.85, 0.85):
                opening(m, fr, u, 17.9, 1.1, 5.0, trim="concrete", frame=0.18, pointed=True)
            if sz >= 0:
                opening(m, fr, 0.0, 10.4, 1.3, 5.0, trim="concrete", frame=0.3, pointed=True)
                opening(m, fr, 0.0, 2.4, 1.3, 5.0, trim="concrete", frame=0.3, pointed=True)
            balustrade(m, stone, (cx + sx * (h - 0.1), cz + sz * (h - 0.1), abs(sz), abs(sx), sx, sz), -h + 0.1, h - 0.1, 24.3, h=NC_H - 24.3 - 0.25, step=0.8)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.cbox(stone, cx + sx * (h - 0.35), cz + sz * (h - 0.35), 0.7, 0.7, 24.3, NC_H)
    # The flight of steps before the front, inside OSM's outline.
    for k in range(3):
        m.box("stone_masonry", ga, gb, 0.0, 0.18 * (3 - k), gz + 0.6 + 0.35 * k, gz + 0.95 + 0.35 * k)


def nc_build(m):
    nc_real(m)
    finish(m, NC_ID)


NC_LAT2, NC_LON2 = origin_at(nc_build, NC_ID, NC_LAT, NC_LON, NC_HEADING)


@landmark(
    NC_ID, "Noumea Cathedral",
    "Saint Joseph's Cathedral on the hill over Noumea's harbour, New Caledonia, built from 1887 to 1897 by convict labour: a "
    "Gothic cross of limewashed walls under a red roof, with two square towers of cut stone 25.75 m high on its front.",
    "Noumea Cathedral",
    dict(latitude=NC_LAT2, longitude=NC_LON2, heading_deg=NC_HEADING, osm="way/37794199"),
    storeys=1, jobs=8, basement_levels=0, depth_m=4.0)
def noumea_cathedral(m):
    nc_build(m)


attraction(NC_ID, "landmark", 700, 8, 18, "daily", 0, 30,
           note="Free; the hours, the capacity and the stay are estimates.")


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_oceania.py")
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
        text = f.read().replace("europe_city.py", "landmarks_oceania.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
