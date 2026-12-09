#!/usr/bin/env python3
"""Generates the base game's landmarks of Oceania beyond Australia.

    python3 Tools/assets/landmarks_oceania.py [--list]

core.landmarks-oceania: unique landmarks that stand for real structures in Oceania outside Australia (which has its own
pack, landmarks_au.py), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]),
so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 264 and 265 in New Zealand, 330 in Tonga). One pack for the
region, one generator, built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of
the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026: OpenStreetMap through its API (outlines, building parts, the ways on the bridge and their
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
- Haʻamonga ʻa Maui, Tongatapu, Tonga (about 1300; Wikidata Q1433433, "a stone trilithon"; OSM way 687265667,
  historic=archaeological_site, wikidata Q1433433). Wikidata: 5.2 m high, 5.8 m long, inception 1300. The OSM outline is a
  rectangle 10.2 by 5.3 m, its long sides on a bearing of 128.6 degrees, its middle (-21.1365896, -175.0480804) the origin: it
  maps the site round the stones, not the stones, so the trilithon is Wikidata's 5.8 m long and stands in the middle of the
  outline, which is drawn as the ground pad. The lintel is taken to run along the outline's long axis, so the front faces
  bearing 38.6 (north-east; which face is the front is an estimate, and the model is the same from both). Estimated: the two
  uprights' section (1.5 by 1.4 m) and the gap between them (2.8 m), the lintel's depth (0.6 m) and thickness (1.2 m), the
  uprights' slight taper, how the lintel sits on them, the stone's colour (a pale grey). No rights: about 700 years old. Symmetric, no
  mirror. Its [attraction] (open site, free) has estimated hours, capacity and stay.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh, _mean  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-oceania"
PACK = dict(
    name="Landmarks of Oceania",
    description="Unique landmarks of Oceania beyond Australia (so far New Zealand and Tonga) at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Oceania beyond Australia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R
RIGHTS_NOTE = "The model is a stylised mass from the published overall dimensions, not a replica."


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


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


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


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

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def to_game_axes(m, light_id):
    """Models drawn in real-world axes (+X a right angle clockwise from +Z) are mirrored for the game,
    which negates glTF's X: positions, normals, winding and the model's lights."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]


def finish(m, light_id):
    """Real axes to the game's, then the middle of the bounds on the origin; records the shift."""
    to_game_axes(m, light_id)
    lo, hi = m.bounds()
    sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
    SHIFTS[light_id] = (sx, sz)


def origin_at(build, light_id, lat, lon, heading):
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about, moved by the shift
    finish() took off, forward along the heading and to its right (the real x, the mirror of the model's)."""
    saved = LIGHTS.pop(light_id, None)
    build(Mesh())
    LIGHTS.pop(light_id, None)
    if saved is not None:
        LIGHTS[light_id] = saved
    sx, sz = SHIFTS[light_id]
    h = math.radians(heading)
    forward = (math.sin(h), math.cos(h))
    right = (math.cos(h), -math.sin(h))
    east = forward[0] * sz + right[0] * (-sx)
    north = forward[1] * sz + right[1] * (-sx)
    return move(lat, lon, east, north)


def at_game(light_id, x, z):
    """A point drawn in real axes (x to the right, z forward) in the finished model's axes: mirrored and recentred."""
    sx, sz = SHIFTS[light_id]
    return (-x - sx + 0.0, z - sz)


def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def lerp_table(table, t):
    """Piecewise linear value of a [(t, v), ...] table at t."""
    if t <= table[0][0]:
        return table[0][1]
    for (t0, v0), (t1, v1) in zip(table, table[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * (t - t0) / (t1 - t0)
    return table[-1][1]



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


def ahb_strip(m, za, zb):
    ya, yb = ahb_road(za), ahb_road(zb)

    def layer(mat, x0, x1, d0, d1):
        deckbox(m, mat, x0, x1, za, ya + d0, ya + d1, zb, yb + d0, yb + d1)

    layer("concrete_dark", -AHB_MIDDLE_HALF - 0.6, AHB_MIDDLE_HALF + 0.6, -1.4, -0.8)
    layer("asphalt", -AHB_MIDDLE_HALF, AHB_MIDDLE_HALF, -0.8, 0.0)
    for s in (-1, 1):
        x0, x1 = sorted((s * (AHB_CLIP_X - AHB_CLIP_HALF - 0.4), s * AHB_EDGE))
        layer("concrete_dark", x0, x1, -1.4, -0.8)
        x0, x1 = sorted((s * (AHB_CLIP_X - AHB_CLIP_HALF), s * (AHB_CLIP_X + AHB_CLIP_HALF)))
        layer("asphalt", x0, x1, -0.8, 0.0)
        for a, b in ((AHB_MIDDLE_HALF, AHB_MIDDLE_HALF + 0.6), (AHB_CLIP_X - AHB_CLIP_HALF - 0.4, AHB_CLIP_X - AHB_CLIP_HALF),
                     (AHB_CLIP_X + AHB_CLIP_HALF, AHB_EDGE)):
            x0, x1 = sorted((s * a, s * b))
            layer("concrete_light", x0, x1, -0.8, 1.0)


def ahb_deck_truss(m, za, zb):
    """The deck truss under the middle carriageway over one span: chords, Warren diagonals, end posts, cross frames; and
    the clip-ons' box girders either side."""
    top = lambda z: ahb_road(z) - 1.8
    bot = lambda z: ahb_soffit(z) + 0.5
    panels = max(2, int(round((zb - za) / 15.0)))
    step = (zb - za) / panels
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
    for s in (-1, 1):                                  # the clip-ons' box girders
        x0, x1 = sorted((s * (AHB_CLIP_X - 3.2), s * (AHB_CLIP_X + 3.2)))
        n = max(1, int(round((zb - za) / 20.0)))
        for k in range(n):
            a, b = za + (zb - za) * k / n, za + (zb - za) * (k + 1) / n
            da = min(3.0, ahb_road(a) - 1.4 - ahb_soffit(a))
            db = min(3.0, ahb_road(b) - 1.4 - ahb_soffit(b))
            deckbox(m, "paint_silver", x0, x1, a, ahb_road(a) - 1.4 - max(0.6, da), ahb_road(a) - 1.4,
                    b, ahb_road(b) - 1.4 - max(0.6, db), ahb_road(b) - 1.4)


def ahb_through_truss(m):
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
    beacon(AHB_ID, m, 0.0, AHB_TOP_MID - 0.5, zc)      # the aviation light on the highest point of the middle (OSM seamark, 49 m)


def ahb_real(m):
    cuts = ahb_stations()
    strips = []
    for a, b in zip(cuts, cuts[1:]):
        n = max(1, int(math.ceil((b - a) / 25.0)))
        strips += [(a + (b - a) * k / n, a + (b - a) * (k + 1) / n) for k in range(n)]
    for a, b in strips:
        ahb_strip(m, a, b)
    for za, zb, _ in ahb_spans():
        ahb_deck_truss(m, za, zb)
    ahb_through_truss(m)
    for i, z in enumerate(AHB_PIERS):
        main = z in AHB_MAIN
        hz = 5.0 if main else 3.0
        top = min(ahb_soffit(z - 1.0), ahb_soffit(z + 1.0))
        m.box("concrete", -18.0, 18.0, -6.0, top, z - hz, z + hz)
        m.box("concrete_dark", -19.0, 19.0, -6.0, 1.5, z - hz - 1.0, z + hz + 1.0)
        if main:                                           # the cantilever's posts up to the deck over the pier
            for x in (-AHB_TRUSS_X, AHB_TRUSS_X):
                m.box("paint_grey", x - 0.8, x + 0.8, top, ahb_road(z) - 0.9, z - 1.0, z + 1.0)
    m.box("concrete", -AHB_EDGE, AHB_EDGE, -2.0, ahb_road(AHB_Z0) - 1.4, AHB_Z0, AHB_Z0 + 6.0)
    m.box("concrete", -AHB_EDGE, AHB_EDGE, ahb_road(AHB_Z1) - 14.0, ahb_road(AHB_Z1) - 1.4, AHB_Z1 - 6.0, AHB_Z1)
    z = AHB_Z0 + 20.0
    while z < AHB_Z1 - 10.0:
        for x in (-(AHB_EDGE - 0.2), AHB_EDGE - 0.2):
            lamp(AHB_ID, m, x, ahb_road(z) + 1.0, z)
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


def ahb_tables():
    at = lambda x, z: at_game(AHB_ID, x, z)
    zs = ahb_stations()
    text = ""
    for name, x, lanes in (("west", -AHB_CLIP_X, [2, 0]), ("middle", 0.0, [2, 2]), ("east", AHB_CLIP_X, [0, 2])):
        line = [(at(x, z)[0], round(ahb_road(z), 2), at(x, z)[1]) for z in zs]
        # The middle carriageway's moveable barrier (issue #926): a northbound lane runs south into the city in the
        # morning, a southbound lane north out of it in the evening. Lanes are counted from the middle.
        controls = {"reversible": ["forward 1 06:00-10:00", "backward 1 15:00-19:00"], "reversible_by": "barrier"} if name == "middle" else {}
        text += deck_table(name, line, network="road", preset="core.motorway", lanes=lanes, lane_width_m=3.4, **controls) + "\n"
    solids = []
    for z in AHB_PIERS:
        gx, gz = at(0.0, z)
        solids.append((gx, gz, 19.0, 6.0 if z in AHB_MAIN else 4.0, min(ahb_soffit(z - 1.0), ahb_soffit(z + 1.0))))
    for z in (AHB_Z0 + 3.0, AHB_Z1 - 3.0):
        gx, gz = at(0.0, z)
        solids.append((gx, gz, AHB_EDGE, 3.0, ahb_road(z) - 1.4))
    deck = []
    for za, zb, _ in ahb_spans():
        n = max(1, int(math.ceil((zb - za - 2.0) / 25.0)))
        for k in range(n + 1):
            z = za + 1.0 + (zb - za - 2.0) * k / n
            gx, gz = at(0.0, z)
            deck.append((gx, gz, ahb_soffit(z)))
    depth = max(ahb_road(z) - ahb_soffit(z) for z, _ in [(p[1] + SHIFTS[AHB_ID][1], 0) for p in deck]) + 6.0
    text += "\n".join(["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(AHB_EDGE)}",
                       "deck_x = 0.0", f"deck_depth_m = {num(math.ceil(depth))}", ""]) + "\n"
    return text


EXTRA[AHB_ID] = ahb_tables()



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
