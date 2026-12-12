#!/usr/bin/env python3
"""Generates the base game's landmarks of Australia.

    python3 Tools/assets/landmarks_au.py [--list]

core.landmarks-au: unique landmarks that stand for real structures in Australia, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 254,
255 and 260). One pack for the country, one generator, built as landmarks_north_europe.py is; the models are original and
stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026: OpenStreetMap through its API (outlines, the ways on the bridge and their tags, building
parts) and Wikidata through its query service. Nothing is from memory. OSM gives the geometry (lengths, widths, positions,
outlines) and Wikidata the heights; where Wikidata has no height OSM's is kept, and where the two disagree it is noted below. "Estimated" marks a figure neither source gives;
"stylised" a shape or a structural detail (spans, panels, storeys) drawn to look right, not measured.

- Sydney Harbour Bridge (Wikidata Q54495; OSM relation 3178788, the bridge's outline in three parts). Wikidata: 1 149 m long,
  48.8 m wide, an arch of one span of 503 m, 134 m high, opened 1932. The width used is the OSM outline's, 51.7 m (Wikidata's
  48.8 m is not used); the arch's span is Wikidata's, as OSM does not map the arch's bearings. The outline's middle part (way
  205149952) is 541.6 by 51.7 m along a bearing of 27.4 degrees: that is the heading (+Z from the south shore towards the north shore) and its middle
  the point the model is drawn about. The outline's south part runs 847.3 m south of that point and the north part begins
  301.6 m north of it: 1 148.9 m between them, Wikidata's length, so the model runs from the south end to the north abutment.
  The north part of the outline beyond it (way 1218239429) is the approach viaduct curving west to the north shore: not built,
  left for issue #925, which builds approaches in the game by snapping ordinary viaducts to the deck's ends.
  The pylons (OSM ways 382401361 and 156584774, 89 m; their towers, ways 142518160 to 142518163, 10.2 by 25.3 m from 59 m to
  89 m) stand at 268.1 to 296.6 m south and 269.4 to 297.5 m north of the middle.
  What the deck carries, read along every OSM way on the bridge from end to end: the Bradfield Highway, motorway, 4 lanes
  northbound (ways 171978153, 1530532878, 1530532875, 1530530701) and 2 southbound (388949144, 1530532877, 1530532874,
  1530530699), maxspeed 70; on its east side the Cahill Expressway, motorway, 2 lanes southbound (64624495, 1530532873,
  1530532876, 142518145; in the middle of the bridge mapped as two one-lane ways side by side, 142518144 tagged 1 lane and
  1452495983 untagged, between ways of 2 lanes at both ends), maxspeed 70: 8 lanes in all, 4 each way. The railway on the west
  side, two one-way tracks (Down Shore 142518151, maxspeed 60; Up Shore 142518159, maxspeed 50), gauge 1435 mm, electrified,
  contact line, 1500 V, frequency 0 (1.5 kV DC), usage main (the game's heavy rail, as its OSM import reads it). The Harbour
  Bridge Cycleway (142518156, 169914141, two-way) along the west edge and the Cahill Walk footway (142518149, 1579152742) along
  the east edge. The rail's limit is the lower of its two, 50 km/h.
  Estimated: the road's level (59 m at the pylons, taken from the towers' OSM min_height of 59 m, the top of the pylon base the
  deck crosses; 61 m at the middle; 45 m at the south end, the pylons' 59 m less a 2.5 per cent fall over the south approach);
  the arch (its two planes 34 m apart, its bearings 2 m above the water, 18 m deep at the crown and 62 m at the ends, 28
  panels); the deck's depth (5 m over the arch span, 8 m on the approach); the south approach's spans (five of 110 m) and its
  piers; the cross section (west to east: cycleway, railway, the highway's six lanes, the expressway's two, footway, as OSM
  orders them; their widths stylised within the 51.7 m); the lamps every 40 m; the two beacons at the crown.
- Sydney Opera House (Wikidata Q45178; OSM relation 9596872; rights: Jorn Utzon died 2008, Peter Hall 1995). Wikidata: 67 m
  high, opened 1973, a maximum capacity of 5 738; OSM: 5 levels, the outline 170 by 114 m with its long axis on a bearing of
  13.3 degrees, the forecourt's broad steps on the south side towards the city (heading 193.3), glazed ends of the two halls
  at the north. Estimated: the podium's height (10 m, OSM's own note on the outline reads "base ~10? meters height"), the
  shells (three per hall, the tallest at 67 m, the western hall's 90 per cent of the eastern's; two small ones at the south-west),
  the steps. RIGHTS: Utzon's building is protected architecture whose rights may still run; the model is plain white sails on
  a podium within the published overall dimensions, not a replica; the owner must do the rights check before release.
  Drawn in real axes and mirrored (the halls are off the axis), like the Aqueduct of Segovia.
- Flinders Street Station, Melbourne (Wikidata Q260986, which names a way since deleted; OSM way 271939456, the station
  building, building=train_station, 4 levels, 20 m, tan). The outline is 309.1 by 30.9 m along a bearing of 69.8 degrees;
  the building faces Flinders Street to the north-north-west (heading 339.8). Its parts: the dome at the east end (way
  271939464, 17.8 m across, from 20 to 30 m), a tower of 35 m (way 306665754), two parts of 5 levels and 24 m (ways 405462644
  and 405462645). Wikidata: opened 1854 (the first station), 13 platform tracks; it gives no height, so OSM's heights are kept. Stylised: the arcades, windows, cornices and
  the dome's shape; the outline simplified to three blocks. Drawn in real axes and mirrored.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh, _mean  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-au"
PACK = dict(
    name="Landmarks of Australia",
    description="Unique landmarks of Australia at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Australia, placed once per map, at their real place on real maps.",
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
# Sydney Harbour Bridge (1932)
# =============================================================================

SHB_ID = "sydney-harbour-bridge"
SHB_LAT, SHB_LON, SHB_HEADING = -33.8522875, 151.2106749, 27.4     # the middle of the outline's arch part (way 205149952)
SHB_Z0, SHB_Z1 = -847.4, 301.6                                    # the south end and the north abutment: 1 149 m (OSM; Wikidata agrees)
SHB_PYLON_S, SHB_PYLON_N = (-296.6, -268.1), (269.4, 297.5)       # the pylons' OSM outlines along the axis
SHB_PYLON_TOP, SHB_TOWER_FOOT = 89.0, 59.0                        # OSM: the pylons 89 m, their towers from 59 m
SHB_P = 282.9                                                     # half the distance between the pylons' middles
SHB_ROAD_SOUTH, SHB_ROAD_PYLON, SHB_ROAD_CROWN = 45.0, 59.0, 61.0  # the road's level (estimates, see the docstring)
SHB_HALF = 25.85                                                  # 51.7 m wide (the OSM outline; Wikidata 48.8 m)
SHB_ARCH_X = 17.0                                                 # the arch's planes (estimate)
SHB_BEARING = 251.5                                               # the arch's span, 503 m (Wikidata), about the middle
SHB_TOP = 134.0                                                   # Wikidata
SHB_CROWN_DEPTH, SHB_END_TOP, SHB_FOOT = 18.0, 64.0, 2.0          # the arch truss (estimates)
SHB_PANELS = 28
SHB_SOUTH_SPANS = 5                                               # the south approach (estimate)
SHB_UNDER_ARCH, SHB_UNDER_APPROACH = 5.0, 8.0                     # the deck's depth under the road (estimates)
SHB_CHORD = 2.6
# The cross section, real axes (x east of the axis), west to east as OSM orders the ways.
SHB_CYCLE_X, SHB_RAIL_X, SHB_ROAD_X, SHB_CAHILL_X, SHB_FOOT_X = -21.0, -12.75, -0.6, 11.4, 21.0
SHB_TRACKS = (-14.55, -10.95)


def shb_road(z):
    """The road's level at z: rising from the south end to the south pylon, a crest between the pylons, level beyond."""
    if z < -SHB_P:
        return SHB_ROAD_SOUTH + (SHB_ROAD_PYLON - SHB_ROAD_SOUTH) * (z - SHB_Z0) / (-SHB_P - SHB_Z0)
    if z > SHB_P:
        return SHB_ROAD_PYLON
    return SHB_ROAD_CROWN - (SHB_ROAD_CROWN - SHB_ROAD_PYLON) * (z / SHB_P) ** 2


def shb_under(z):
    return SHB_UNDER_APPROACH if z < SHB_PYLON_S[0] else SHB_UNDER_ARCH


def shb_top_chord(z):
    u = z / SHB_BEARING
    return SHB_TOP - (SHB_TOP - SHB_END_TOP) * u * u


def shb_bottom_chord(z):
    u = z / SHB_BEARING
    crown = SHB_TOP - SHB_CROWN_DEPTH
    return crown - (crown - SHB_FOOT) * u * u


def shb_south_piers():
    span = (SHB_PYLON_S[0] - SHB_Z0) / SHB_SOUTH_SPANS
    return [SHB_Z0 + span * k for k in range(SHB_SOUTH_SPANS + 1)]


def shb_strip(m, za, zb):
    """The deck's running surfaces between za and zb, on the road's grade."""
    ya, yb = shb_road(za), shb_road(zb)

    def layer(mat, x0, x1, d0, d1):
        deckbox(m, mat, x0, x1, za, ya + d0, ya + d1, zb, yb + d0, yb + d1)

    layer("concrete_dark", -SHB_HALF, SHB_HALF, -1.6, -0.9)                  # the deck slab
    layer("brick_red", -22.5, -19.5, -0.9, 0.2)                              # the cycleway
    layer("concrete", -19.5, -15.9, -0.9, -0.1)
    layer("concrete_dark", -15.9, -9.6, -0.9, -0.5)                          # the railway's bed
    layer("gravel", -15.6, -9.9, -0.5, -0.25)
    for t in SHB_TRACKS:
        for r in (-0.72, 0.72):
            layer("iron", t + r - 0.05, t + r + 0.05, -0.25, 0.0)
    layer("concrete_light", -9.6, -9.2, -0.9, 0.9)                           # barrier
    layer("asphalt", -9.2, 8.0, -0.9, 0.0)                                   # the Bradfield Highway, six lanes
    layer("concrete_light", 8.0, 8.4, -0.9, 0.9)                             # barrier
    layer("asphalt", 8.4, 14.4, -0.9, 0.0)                                   # the Cahill Expressway, two lanes
    layer("concrete", 14.4, 19.5, -0.9, -0.1)
    layer("paving", 19.5, 22.5, -0.9, 0.2)                                   # the footway
    for s in (-1, 1):
        x0, x1 = sorted((s * 22.5, s * SHB_HALF))
        layer("concrete_light", x0, x1, -0.9, 0.6)
        x0, x1 = sorted((s * (SHB_HALF - 0.15), s * SHB_HALF))
        layer("fence", x0, x1, 0.6, 2.4)


def shb_arch(m):
    """The two planes of the arch truss: chords, verticals, diagonals, the bracing between the planes, the hangers down to
    the deck where the lower chord is above it and the posts up to the deck where it is below."""
    step = 2 * SHB_BEARING / SHB_PANELS
    zs = [-SHB_BEARING + step * i for i in range(SHB_PANELS + 1)]
    h = SHB_CHORD / 2
    for s in (-1, 1):
        x = s * SHB_ARCH_X
        top = [(x, shb_top_chord(z) - h, z) for z in zs]
        bot = [(x, shb_bottom_chord(z) + h, z) for z in zs]
        for i in range(SHB_PANELS):
            m.beam("paint_grey", top[i], top[i + 1], SHB_CHORD)
            m.beam("paint_grey", bot[i], bot[i + 1], SHB_CHORD)
            if i < SHB_PANELS // 2:
                m.beam("paint_grey", bot[i], top[i + 1], 1.0)
            else:
                m.beam("paint_grey", top[i], bot[i + 1], 1.0)
        for i, z in enumerate(zs):
            m.beam("paint_grey", top[i], bot[i], 1.3)
            road = shb_road(z)
            if bot[i][1] - h > road + 1.0:                       # a hanger down to the deck
                m.beam("steel", (x, bot[i][1] - h, z), (x, road - 1.6, z), 0.7)
            elif bot[i][1] + h < road - SHB_UNDER_ARCH:          # a post up to the deck
                m.beam("paint_grey", (x, bot[i][1] + h, z), (x, road - SHB_UNDER_ARCH, z), 1.2)
    for i, z in enumerate(zs):                                   # bracing between the planes, clear of the traffic
        yt = shb_top_chord(z) - h
        if yt > shb_road(z) + 9.0:
            m.beam("paint_grey", (-SHB_ARCH_X, yt, z), (SHB_ARCH_X, yt, z), 1.0)
            if 0 < i < SHB_PANELS and i % 2 == 0:
                m.beam("paint_grey", (-SHB_ARCH_X, yt, z), (SHB_ARCH_X, shb_top_chord(zs[i + 1]) - h, zs[i + 1]), 0.7)
        yb = shb_bottom_chord(z) + h
        if yb > shb_road(z) + 9.0 or yb < shb_road(z) - SHB_UNDER_ARCH - 3.0:
            m.beam("paint_grey", (-SHB_ARCH_X, yb, z), (SHB_ARCH_X, yb, z), 1.0)
    # the bearings on their skewbacks
    for zb in (-SHB_BEARING, SHB_BEARING):
        for s in (-1, 1):
            m.box("concrete_light", s * SHB_ARCH_X - 4.0, s * SHB_ARCH_X + 4.0, -2.0, SHB_FOOT, zb - 5.0, zb + 5.0)
    for s in (-1, 1):
        beacon(SHB_ID, m, s * (SHB_ARCH_X + 2.0), SHB_TOP - 3.0, 0.0)


def shb_pylon(m, z0, z1):
    """A pylon: its base up to the deck, and the two towers above it with an opening for the path through each."""
    road = shb_road((z0 + z1) / 2)
    m.box("concrete_light", -30.0, 30.0, -2.0, road - 1.6, z0, z1)
    for s in (-1, 1):
        for a, b in ((16.0, 18.8), (24.4, 25.5)):                           # the portal's walls either side of the path
            x0, x1 = sorted((s * a, s * b))
            m.box("concrete_light", x0, x1, road - 0.9, road + 7.0, z0, z1)
        x0, x1 = sorted((s * 16.0, s * 25.5))
        m.box("concrete_light", x0, x1, road + 7.0, SHB_PYLON_TOP - 3.0, z0, z1)
        x0, x1 = sorted((s * 15.6, s * 25.9))
        m.box("concrete", x0, x1, SHB_PYLON_TOP - 3.0, SHB_PYLON_TOP - 2.2, z0 - 0.4, z1 + 0.4)
        x0, x1 = sorted((s * 16.6, s * 24.9))
        m.box("concrete_light", x0, x1, SHB_PYLON_TOP - 2.2, SHB_PYLON_TOP, z0 + 1.0, z1 - 1.0)
        for zc in (z0 + 6.0, z1 - 6.0):                                     # tall openings in the towers' faces
            x0, x1 = sorted((s * 16.0 - s * 0.05, s * 25.5 + s * 0.05))
            m.box("concrete_dark", x0, x1, road + 14.0, road + 24.0, zc - 2.0, zc + 2.0)


def shb_approach(m):
    """The south approach: plate girders on piers between the south end and the south pylon."""
    piers = shb_south_piers()
    for za, zb in zip(piers, piers[1:]):
        n = 6
        for k in range(n):
            a, b = za + (zb - za) * k / n, za + (zb - za) * (k + 1) / n
            ya, yb = shb_road(a), shb_road(b)
            for xg in (-17.0, -6.0, 6.0, 17.0):
                deckbox(m, "paint_grey", xg - 0.5, xg + 0.5, a, ya - SHB_UNDER_APPROACH, ya - 1.6, b, yb - SHB_UNDER_APPROACH, yb - 1.6)
        for z in (za + 0.5, (za + zb) / 2, zb - 0.5):
            y = shb_road(z)
            m.box("paint_grey", -17.5, 17.5, y - 3.0, y - 1.6, z - 0.4, z + 0.4)
    for z in piers[1:-1]:
        y = shb_road(z) - SHB_UNDER_APPROACH
        m.box("concrete_light", -19.0, 19.0, -2.0, y, z - 3.5, z + 3.5)
        m.box("concrete", -20.0, 20.0, y - 1.5, y, z - 4.0, z + 4.0)
    m.box("concrete_light", -SHB_HALF, SHB_HALF, -2.0, shb_road(SHB_Z0) - 1.6, SHB_Z0, SHB_Z0 + 6.0)   # the south abutment


def shb_real(m):
    zs = sorted(set([SHB_Z0] + shb_south_piers() + [SHB_PYLON_S[1], SHB_PYLON_N[0], SHB_PYLON_N[1], SHB_Z1]
                    + [-SHB_P + k * 2 * SHB_P / 24 for k in range(25)]))
    cuts = []
    for a, b in zip(zs, zs[1:]):
        n = max(1, int(math.ceil((b - a) / 30.0)))
        cuts += [a + (b - a) * k / n for k in range(n)]
    cuts.append(SHB_Z1)
    for za, zb in zip(cuts, cuts[1:]):
        shb_strip(m, za, zb)
        mid = (za + zb) / 2
        if SHB_PYLON_S[1] <= mid <= SHB_PYLON_N[0] or mid >= SHB_PYLON_N[1]:      # the deck's box over the arch span
            ya, yb = shb_road(za), shb_road(zb)
            deckbox(m, "paint_grey", -20.0, 20.0, za, ya - SHB_UNDER_ARCH, ya - 1.6, zb, yb - SHB_UNDER_ARCH, yb - 1.6)
    for t in SHB_TRACKS:                                                        # the railway's sleepers (#988)
        sleepers(m, lambda s, a, t=t: (t + a, shb_road(s) - 0.23, s), SHB_Z0, SHB_Z1)
    shb_approach(m)
    shb_pylon(m, *SHB_PYLON_S)
    shb_pylon(m, *SHB_PYLON_N)
    m.box("concrete_light", -SHB_HALF, SHB_HALF, -2.0, shb_road(SHB_Z1) - 1.6, SHB_PYLON_N[1], SHB_Z1)   # the north abutment
    shb_arch(m)
    z = SHB_Z0 + 20.0
    while z < SHB_Z1 - 5.0:
        if not (SHB_PYLON_S[0] - 2 < z < SHB_PYLON_S[1] + 2 or SHB_PYLON_N[0] - 2 < z < SHB_PYLON_N[1] + 2):
            for x in (-(SHB_HALF - 0.6), SHB_HALF - 0.6):
                lamp(SHB_ID, m, x, shb_road(z) + 0.6, z)
        z += 40.0


def shb_build(m):
    shb_real(m)
    finish(m, SHB_ID)


SHB_LAT2, SHB_LON2 = origin_at(shb_build, SHB_ID, SHB_LAT, SHB_LON, SHB_HEADING)


@landmark(
    SHB_ID, "Sydney Harbour Bridge",
    "Sydney's arch bridge across the harbour, opened in 1932: 1 149 m long and 51.7 m wide, its arch spanning 503 m and "
    "rising 134 m above the water between pylons 89 m high. It carries the Bradfield Highway (four lanes north, two south), "
    "two southbound lanes of the Cahill Expressway, a railway's two tracks (1.5 kV DC), a cycleway on its west side and a "
    "footway on its east.",
    "Sydney Harbour Bridge",
    dict(latitude=SHB_LAT2, longitude=SHB_LON2, heading_deg=SHB_HEADING, osm="relation/3178788"),
    structure=dict(road_speed_kmh=70, rail_speed_kmh=50, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def sydney_harbour_bridge(m):
    shb_build(m)


def shb_tables():
    at = lambda x, z: at_game(SHB_ID, x, z)
    zs = [SHB_Z0, -SHB_P] + [k * SHB_P / 6 for k in range(-5, 6)] + [SHB_P, SHB_Z1]
    text = ""
    for name, x, rise, keys in (
            ("road", SHB_ROAD_X, 0.0, dict(network="road", preset="core.motorway", lanes=[4, 2], lane_width_m=2.9)),
            ("cahill", SHB_CAHILL_X, 0.0, dict(network="road", preset="core.motorway", lanes=[0, 2], lane_width_m=3.0)),
            ("railway", SHB_RAIL_X, 0.0, dict(network="rail", rail="heavy", tracks=2, electrification="overhead",
                                               power="1.5kV DC", gauge_mm=1435)),
            ("cycleway", SHB_CYCLE_X, 0.2, dict(network="path", preset="core.cycle-track")),
            ("footway", SHB_FOOT_X, 0.2, dict(network="path", preset="core.footpath"))):
        line = [(at(x, z)[0], round(shb_road(z) + rise, 2), at(x, z)[1]) for z in zs]
        text += deck_table(name, line, **keys) + "\n"
    solids = []
    for z0, z1 in (SHB_PYLON_S, SHB_PYLON_N):
        gx, gz = at(0.0, (z0 + z1) / 2)
        solids.append((gx, gz, 30.0, (z1 - z0) / 2, SHB_PYLON_TOP))
    for z in shb_south_piers()[1:-1]:
        gx, gz = at(0.0, z)
        solids.append((gx, gz, 20.0, 4.0, shb_road(z) - SHB_UNDER_APPROACH))
    gx, gz = at(0.0, SHB_Z0 + 3.0)
    solids.append((gx, gz, SHB_HALF, 3.0, shb_road(SHB_Z0) - 1.6))
    # the arch's feet, below the deck between the bearings and where the lower chord rises through it
    reach = SHB_BEARING * math.sqrt((SHB_TOP - SHB_CROWN_DEPTH - (SHB_ROAD_PYLON - SHB_UNDER_ARCH)) / (SHB_TOP - SHB_CROWN_DEPTH - SHB_FOOT))
    for sgn in (-1, 1):
        gx, gz = at(0.0, sgn * (SHB_BEARING + reach) / 2)
        solids.append((gx, gz, SHB_ARCH_X + 4.0, (SHB_BEARING - reach) / 2 + 5.0, SHB_ROAD_PYLON - SHB_UNDER_ARCH))
    deck = []
    z = SHB_Z0
    while z < SHB_Z1:
        gx, gz = at(0.0, z)
        deck.append((gx, gz, shb_road(z) - shb_under(z)))
        z += 25.0
    gx, gz = at(0.0, SHB_Z1)
    deck.append((gx, gz, shb_road(SHB_Z1) - SHB_UNDER_ARCH))
    text += "\n".join(["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(SHB_HALF)}",
                       "deck_x = 0.0", f"deck_depth_m = {num(SHB_UNDER_APPROACH + 7.0)}", ""]) + "\n"
    return text


EXTRA[SHB_ID] = shb_tables()
attraction(SHB_ID, "landmark", 2000, 0, 24, "daily", 0, 45, outdoor=True,
           note="OSM tags the bridge tourism=attraction; its footway and cycleway are open to all (OSM), free; the capacity and the "
                "stay are estimates.")


# =============================================================================
# Sydney Opera House (Jorn Utzon, 1973; rights: stylised from the published overall dimensions only)
# =============================================================================

OH_ID = "sydney-opera-house"
OH_LAT, OH_LON, OH_HEADING = -33.8571033, 151.2151204, 193.3      # the outline's middle; the front to the city
OH_PODIUM = 10.0                                                   # estimate (OSM: "base ~10? meters height")
OH_TOP = 67.0                                                      # Wikidata
# The OSM outline cut into convex pieces, in the frame of its long axis (x to the east of it, z along it to the north), metres.
OH_OUTLINE = [
    [(-45.6, -70.0), (7.4, -70.0), (7.4, 20.8), (-45.5, 20.8)],
    [(-45.5, 20.8), (7.4, 20.8), (7.4, 51.4), (3.3, 66.0), (-3.6, 84.0), (-22.6, 85.0), (-35.5, 82.8), (-47.0, 78.6),
     (-57.1, 73.4), (-57.0, 54.3), (-52.1, 35.4)],
    [(7.4, -70.0), (40.5, -70.0), (40.5, -61.6), (7.4, -61.6)],
    [(7.4, -61.6), (50.3, -61.6), (51.0, 22.8), (7.4, 22.8)],
    [(7.4, 22.8), (51.0, 22.8), (57.1, 37.9), (57.0, 67.4), (52.9, 70.3), (44.4, 73.3), (33.9, 75.2), (27.4, 75.1), (19.7, 73.9),
     (7.4, 51.4)],
]
# The shells (stylised): hall axis x, back z, tip z, top, width, in the outline's frame.
OH_HALLS = [(33.0, 40.0, 1.0), (-26.0, 34.0, 0.9)]
OH_SHELLS = [(5.0, 72.0, OH_TOP), (-22.0, 40.0, 52.0), (12.0, -40.0, 40.0)]
OH_SMALL = [(-24.0, 18.0, -50.0, -80.0, 22.0), (-24.0, 14.0, -58.0, -40.0, 15.0)]


def oh_xz(x, z):
    """The outline's frame (x east of the long axis, z to the north) to the model's real axes (front to the south)."""
    return (-x, -z)


def shell(m, cx, zb, zt, top, width, base, steps=6, arcs=6):
    """A sail: a vaulted shell rising from its back edge on the podium (zb) to its tip (zt, top). Each cross section is a
    pointed arch from foot to foot over the ridge; the shell narrows from its full width at the back to 0.56 of it at the
    front, where a glazed wall fills the last arch under the tip."""
    def section(t):
        z = zb + (zt - zb) * t
        y = base + (top - base) * math.sin(t * math.pi / 2)
        w = width / 2 * (1.0 - 0.44 * t)
        half = arcs // 2
        side = [(cx - w * (1 - k / half), base + (y - base) * (k / half) ** 0.6, z) for k in range(half + 1)]
        return side + [(2 * cx - x, yy, zz) for x, yy, zz in reversed(side[:-1])]

    centre = (cx, base - 1.0, (zb + zt) / 2)
    rings = [section(i / steps) for i in range(steps + 1)]
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(arcs):
            m.face("paint_white", [r0[k], r1[k], r1[k + 1]], centre)
            m.face("paint_white", [r0[k], r1[k + 1], r0[k + 1]], centre)
    front = rings[-1]
    m.face("glass", front, (cx, base, zb))


def opera_real(m):
    for piece in OH_OUTLINE:
        poly_prism(m, "paving", [oh_xz(x, z) for x, z in piece], 0.0, OH_PODIUM)
    # the broad steps up from the forecourt on the south side (the model's front), within the outline's last 15 m
    x0, x1 = sorted((oh_xz(-45.6, 0.0)[0], oh_xz(40.5, 0.0)[0]))
    front = oh_xz(0.0, -85.0)[1]
    for k in range(5):
        m.box("paving", x0, x1, 0.0, OH_PODIUM * (k + 1) / 5, front - 3.0 * (k + 1), front - 3.0 * k)
    for cx, width, scale in OH_HALLS:
        for zb, zt, top in OH_SHELLS:
            x, b = oh_xz(cx, zb)
            _, t = oh_xz(cx, zt)
            shell(m, x, b, t, OH_PODIUM + (top - OH_PODIUM) * scale, width * (0.9 if top < OH_TOP else 1.0), OH_PODIUM)
    for cx, width, zb, zt, top in OH_SMALL:
        x, b = oh_xz(cx, zb)
        _, t = oh_xz(cx, zt)
        shell(m, x, b, t, top, width, OH_PODIUM)


def opera_build(m):
    opera_real(m)
    finish(m, OH_ID)


OH_LAT2, OH_LON2 = origin_at(opera_build, OH_ID, OH_LAT, OH_LON, OH_HEADING)


@landmark(
    OH_ID, "Sydney Opera House",
    "Sydney's performing arts centre on the harbour, opened in 1973 to the design of Jorn Utzon: a podium with broad steps "
    "up from the city, under white shell roofs that rise 67 m, over halls and theatres seating 5 738 in all. "
    + RIGHTS_NOTE,
    "Sydney Opera House",
    dict(latitude=OH_LAT2, longitude=OH_LON2, heading_deg=OH_HEADING, osm="relation/9596872"),
    storeys=5, jobs=600, basement_levels=1, depth_m=8.0)
def sydney_opera_house(m):
    opera_build(m)


attraction(OH_ID, "venue", 5738, 9, 23, "daily", 40, 150,
           note="Wikidata's maximum capacity, 5 738; the hours, the ticket (a seat) and the stay are estimates.")


# =============================================================================
# Flinders Street Station, Melbourne
# =============================================================================

FSS_ID = "flinders-street-station"
FSS_LAT, FSS_LON, FSS_HEADING = -37.818283, 144.965636, 339.8      # the outline's middle; the front to Flinders Street
FSS_H, FSS_PART_H, FSS_TOWER_H, FSS_DOME_H = 20.0, 24.0, 35.0, 30.0   # OSM heights
# Real axes: x along the building towards the east (bearing 69.8), z to the street (bearing 339.8).
FSS_WEST = (-154.5, -51.5, 2.7, 15.2)        # x0, x1, z0, z1
FSS_MIDDLE = (-51.5, 106.4, 4.9, 15.3)
FSS_EAST = [(106.4, -15.3), (154.5, -15.3), (154.5, 1.0), (138.0, 15.5), (106.4, 15.5)]
FSS_PARTS = [(-67.9, -27.4, 6.7, 15.1), (34.1, 64.0, 6.7, 14.9)]
FSS_TOWER = (-57.0, -46.8, 7.3, 14.2)
FSS_DOME = (141.2, 0.3, 8.9)


def fss_front(m, x0, x1, z, y0, y1, bay=6.0):
    """A street front: an arcade of dark openings at the foot, rows of arched windows above, cornices."""
    n = max(1, int((x1 - x0) / bay))
    w = (x1 - x0) / n
    for k in range(n):
        cx = x0 + w * (k + 0.5)
        m.box("concrete_dark", cx - w * 0.32, cx + w * 0.32, 0.0, 4.2, z - 0.02, z + 0.08)
        for y in range(1, int((y1 - 6.0) / 4.6) + 1):
            yy = 4.6 * y + 1.2
            if yy + 2.6 < y1 - 1.0:
                m.box("window", cx - w * 0.18, cx + w * 0.18, yy, yy + 2.6, z - 0.02, z + 0.08)
                m.box("trim_white", cx - w * 0.22, cx + w * 0.22, yy + 2.6, yy + 3.0, z - 0.02, z + 0.14)
    for y in (4.8, y1 - 1.2):
        m.box("trim_white", x0, x1, y, y + 0.6, z - 0.02, z + 0.3)


def fss_real(m):
    for x0, x1, z0, z1 in (FSS_WEST, FSS_MIDDLE):
        m.box("render_ochre", x0, x1, 0.0, FSS_H, z0, z1)
        m.box("trim_white", x0, x1, FSS_H - 0.6, FSS_H, z0 - 0.2, z1 + 0.2)
        fss_front(m, x0, x1, z1, 0.0, FSS_H)
    poly_prism(m, "render_ochre", FSS_EAST, 0.0, FSS_H)
    poly_prism(m, "trim_white", FSS_EAST, FSS_H - 0.6, FSS_H)
    fss_front(m, 106.4, 136.0, 15.5, 0.0, FSS_H)
    for x0, x1, z0, z1 in FSS_PARTS:
        m.box("render_ochre", x0, x1, FSS_H, FSS_PART_H, z0, z1)
        m.box("trim_white", x0 - 0.2, x1 + 0.2, FSS_PART_H - 0.5, FSS_PART_H, z0 - 0.2, z1 + 0.2)
    # the tower: a clock on its street face, a cornice and a parapet to its 35 m
    x0, x1, z0, z1 = FSS_TOWER
    m.box("render_ochre", x0, x1, FSS_PART_H, FSS_TOWER_H - 1.0, z0, z1)
    m.box("trim_white", x0 - 0.3, x1 + 0.3, FSS_TOWER_H - 1.0, FSS_TOWER_H, z0 - 0.3, z1 + 0.3)
    cx = (x0 + x1) / 2
    m.box("sign_white", cx - 1.8, cx + 1.8, 28.0, 31.6, z1, z1 + 0.15)
    m.box("sign_black", cx - 0.1, cx + 0.1, 29.8, 31.2, z1 + 0.15, z1 + 0.2)
    for k in range(4):
        wx = x0 + (x1 - x0) * (k + 0.5) / 4
        m.box("window", wx - 0.6, wx + 0.6, FSS_PART_H + 0.8, 27.0, z1 - 0.02, z1 + 0.08)
    # the dome over the east corner, on a drum, with a lantern
    dx, dz, r = FSS_DOME
    m.frustum("render_ochre", dx, dz, r, r, FSS_H, FSS_H + 1.2, seg=16)
    rings = [(0.0, 1.0), (0.35, 0.94), (0.6, 0.8), (0.8, 0.6), (0.92, 0.38), (1.0, 0.0)]
    hd = FSS_DOME_H - FSS_H - 1.2 - 1.6
    for (a, ra), (b, rb) in zip(rings, rings[1:]):
        m.frustum("copper_green", dx, dz, r * ra, max(r * rb, 0.9) if rb > 0 else 0.9, FSS_H + 1.2 + hd * a, FSS_H + 1.2 + hd * b, seg=16)
    m.frustum("copper_green", dx, dz, 0.9, 0.0, FSS_DOME_H - 1.6, FSS_DOME_H, seg=8)


def fss_build(m):
    fss_real(m)
    finish(m, FSS_ID)


FSS_LAT2, FSS_LON2 = origin_at(fss_build, FSS_ID, FSS_LAT, FSS_LON, FSS_HEADING)


@landmark(
    FSS_ID, "Flinders Street Station",
    "Melbourne's central railway station on Flinders Street, by the Yarra, where the city's first station opened in 1854: a "
    "building 309 m long of four floors and 20 m along the street, with a tower of 35 m and a green dome at its east end, "
    "beside 13 platform tracks.",
    "Flinders Street Station",
    dict(latitude=FSS_LAT2, longitude=FSS_LON2, heading_deg=FSS_HEADING, osm="way/271939456"),
    storeys=4, jobs=250, basement_levels=0, depth_m=4.0)
def flinders_street_station(m):
    fss_build(m)


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_au.py")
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
        text = f.read().replace("europe_city.py", "landmarks_au.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
