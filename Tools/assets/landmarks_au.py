#!/usr/bin/env python3
"""Generates the base game's landmarks of Australia.

    python3 Tools/assets/landmarks_au.py [--list]

core.landmarks-au: unique landmarks that stand for real structures in Australia, each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See
docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 254,
255, 258, 260, 261 and 263). One pack for the country, one generator, built as landmarks_north_europe.py is; the models are original and
stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026 (entries 258, 261 and 263 on 23 December): OpenStreetMap through its API (outlines, the ways on the bridge and their tags, building
parts) and Wikidata through its query service, and the pages named below. No figure is from memory. OSM gives the geometry (lengths, widths, positions,
outlines) and Wikidata the heights; where Wikidata has no height OSM's is kept, and where the two disagree it is noted below. "Estimated" marks a figure neither source gives;
"stylised" a shape or a structural detail (spans, panels, storeys) drawn to look right, not measured.

- Sydney Harbour Bridge (Wikidata Q54495; OSM relation 3178788, the bridge's outline in three parts). Wikidata: 1 149 m long,
  48.8 m wide, an arch of one span of 503 m, 134 m high, opened 1932. The width used is the OSM outline's, 51.7 m (Wikidata's
  48.8 m is not used); the arch's span is Wikidata's, as OSM does not map the arch's bearings. The outline's middle part (way
  205149952) is 541.6 by 51.7 m along a bearing of 27.4 degrees: that is the heading (+Z from the south shore towards the north shore) and its middle
  the point the model is drawn about. The outline's south part runs 847.3 m south of that point, its north part (way 1218239429)
  curves west over Milsons Point.
  The approaches (#1705; railwaywondersoftheworld.com, "Crossing Sydney Harbour"): five steel spans on either side on granite-faced
  concrete piers, 170 ft each but for the southernmost, 238 ft "on account of an existing road crossing"; the south side straight, the
  north side curved; the deck rises 1 in 40 and 1 in 39; "the area covered by each pylon at ground level is 160 ft by 230 ft". The
  Institution of Structural Engineers' paper of 1930 has the same five spans and 3 770 ft in all (1 149 m) with the arch, which
  leaves 176 ft from each of the arch's hinges to the first span. So the piers stand 356.9, 408.7, 460.5 and 512.4 m either side of
  the middle, the southern spans end at 584.9 m and the northern ones at 564.2 m; the long span is then over George Street and
  Cumberland Street, as OSM has them, and the northern abutment just before Fitzroy Street. The 160 ft (48.8 m) are the whole
  abutment tower's foot, its middle part before and behind the pylons included; the pylons themselves are 28.5 m long as OSM
  draws them (93 ft in the design of 1925). The northern curve, 440 m of radius from the pylon on, is fitted to the outline (within
  1.5 m). From the southern spans' end to the south end the road runs on solid walls, with Argyle Street in an opening (OSM has it
  covered there, as the only street).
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
  deck crosses; 61 m at the middle; 45 m at the south end, the pylons' 59 m less the 1 in 40 of the south approach);
  the arch (its two planes 34 m apart, its bearings 2 m above the water, 18 m deep at the crown and 62 m at the ends, 28
  panels); the deck's depth (5 m over the arch span, 8 m with the approaches' trusses); the size of the approaches' piers (9.6 by
  6.6 m at the foot, two to a support, 30 m apart) and their trusses' six panels; the walls' width; the width of the
  northern spans, drawn as the rest (OSM: 42 m); the cross section (west to east: cycleway, railway, the highway's six lanes, the expressway's two, footway, as OSM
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
- Story Bridge, Brisbane (Wikidata Q914048: 777 m, opened 6 July 1940, no height; OSM way 507264554, man_made=bridge,
  bridge=cantilever). Built is the steel structure alone, the outline OSM tags as the cantilever: 444.4 by 27.1 m on a bearing of 358.7
  degrees, from Kangaroo Point (south) to Fortitude Valley (north), the heading. The approach viaduct south of it (way 502370129,
  about 549 m) and the ramps north of it are left for issue #925; Wikidata's 777 m takes in part of them. The Queensland Heritage Register
  (entry 600240, as a web search quotes it): a main span of 281.7 m, two cantilevers and a suspended span of 93.9 m each, trusses 47.34 m high over the main
  piers; its anchor spans of 82.1 m are 81.35 m here, to fit OSM's length. Wikipedia: 74 m high, 30.4 m of clearance at mid-span
  (Structurae agrees); so the trusses' feet are 26.66 m up. OSM: the Bradfield Highway, trunk, expressway=yes, one way of three
  lanes each way (575920451 north, on the west side; 1154158840 south), 9.1 m apart, maxspeed 60, lit; a cycleway on each side
  (438228781 west, 438228780 east), foot and bicycle designated, segregated=no: shared paths. Estimated: the road's level
  (34.6 m at mid-span, 31.6 m at the ends), the trusses' planes (21.2 m apart), the chords' curves, their depth away from the piers, the
  piers. Stylised: 38 panels, the bracing, the lamps, the railings.
- Royal Exhibition Building, Melbourne (Wikidata Q695935, 1879, no height; OSM way 4817059, 20 m high, and its parts). The outline is
  168.7 by 95.5 m, its long axis bearing 97.8 degrees; the front is the south entrance on the gardens: heading 187.8. OSM's parts:
  the dome (way 284244385, 45 to 67 m, 19.3 m across) and its base (284244384), the nave and the transepts (284815460, 284815786, 284821967,
  284816626; 30 m, gabled), the two south towers (284820982, 284821828; 35 m), the four corner pavilions (284815459, 284821669 to
  284821671; 30 m). The Victorian Heritage Database (as a web search quotes it) gives the dome 68 m (OSM's 67 m is used) and the fanlight 13 m across, which
  is used. OSM's 45 m is given to the drum; its base, the promenade, is drawn 31 m high: an estimate, as are the walls under the
  roofs (24.2 m). Stylised: the windows, pilasters and cornices, the mansards, the lantern.
- St Mary's Cathedral, Sydney (Wikidata Q971514: 74.6 m; OSM way 16749128). The outline is 109.4 m long on an axis bearing 6.6 degrees,
  its front the south end with the two spires: heading 186.6; 24.3 m wide, 37.5 m over the transepts, with the sacristies on the
  north-east. (Wikidata's 1838 is the first church on the site.) The cathedral's own site (quoted the same way) gives the central tower 46.3 m, the
  nave 24.3 m wide and its ceiling 22.5 m, all used. Estimated: the walls (21 m) and ridge (29 m) of the high roofs, the aisles (11 m), the nave's 11.2 m between its
  arcades, the front towers' shafts (45 m), the porches and the sacristies. Stylised: windows, buttresses, pinnacles, the steps.
  Two stages (#1682). The nave was finished in 1928, without the southern spires for want of money; they were built in June 2000 with
  a government grant for the millennium (the cathedral's own site, stmaryscathedral.org.au, "History of the Cathedral"; Wikipedia,
  "St Mary's Cathedral, Sydney"; the City of Sydney's archives have August 2000). So the earlier one is today's model with the two front
  towers cut off flat at the top of their shafts, under a plain parapet (stylised). Estimated: both prices and the spires' cost.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, poly_prism, rows  # noqa: E402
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
    lines = ([f"# {note}"] if note else []) + ["[attraction]", f'kind = "{kind}"', 'points = "auto"', f"capacity = {capacity}"]
    if open_h is not None:                                       # no hours known: left out
        lines += [f"open = {num(open_h)}", f"close = {num(close_h)}", f'days = "{days}"']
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
# Sydney Harbour Bridge (1932)
# =============================================================================

SHB_ID = "sydney-harbour-bridge"
SHB_LAT, SHB_LON, SHB_HEADING = -33.8522875, 151.2106749, 27.4     # the middle of the outline's arch part (way 205149952)
SHB_Z0 = -847.4                                                   # the south end, where the outline ends (OSM)
SHB_PYLON_S, SHB_PYLON_N = (-296.6, -268.1), (269.4, 297.5)       # the pylons' OSM outlines along the axis
SHB_PYLON_TOP, SHB_TOWER_FOOT = 89.0, 59.0                        # OSM: the pylons 89 m, their towers from 59 m
SHB_P = 282.9                                                     # half the distance between the pylons' middles
SHB_ROAD_SOUTH, SHB_ROAD_PYLON, SHB_ROAD_CROWN = 45.0, 59.0, 61.0  # the road's level (estimates, see the docstring)
SHB_FALL_NORTH = 1.0 / 39.0                                       # its fall over the north approach (published)
SHB_HALF = 25.85                                                  # 51.7 m wide (the OSM outline; Wikidata 48.8 m)
SHB_ARCH_X = 17.0                                                 # the arch's planes (estimate)
SHB_BEARING = 251.5                                               # the arch's span, 503 m (Wikidata), about the middle
SHB_TOP = 134.0                                                   # Wikidata
SHB_CROWN_DEPTH, SHB_END_TOP, SHB_FOOT = 18.0, 64.0, 2.0          # the arch truss (estimates)
SHB_PANELS = 28
# The approaches (#1705), chainages from the middle: five truss spans on either side of the abutment towers, 170 ft each but for the
# southernmost, 238 ft over George Street and Cumberland Street; with the arch they make the published 3 770 ft (1 149 m).
SHB_SPAN, SHB_END_SPAN = 51.816, 72.5424
SHB_TOWER = (256.3, 305.1)                                        # the abutment towers' lower part, 160 ft along the bridge
SHB_TOWER_HALF = 35.05                                            # and 230 ft across at the ground
SHB_PIERS = [SHB_TOWER[1] + SHB_SPAN * k for k in range(1, 5)]    # the piers, the same distances on both sides
SHB_ABUT_S = -(SHB_PIERS[-1] + SHB_END_SPAN)                      # the southern spans' end: solid walls from there to SHB_Z0
SHB_ABUT_N = SHB_PIERS[-1] + SHB_SPAN                             # the northern spans' end
SHB_Z1 = SHB_ABUT_N + 6.0                                         # the north end: the abutment's far face, before Fitzroy Street
SHB_ARGYLE = (-827.5, -801.5)                                     # the opening for Argyle Street and its footways (OSM)
SHB_WALL_HALF = 20.5                                              # the southern walls: the deck reaches over the paths beside them
SHB_BEND, SHB_RADIUS = SHB_PYLON_N[1], 440.0                      # the northern spans' curve to the west (fitted to the OSM outline)
SHB_TRUSS_X = 15.0                                                # the approach spans' two trusses, a pier under each (estimate)
SHB_PANELS_APPROACH = 6                                           # the panels of each truss
SHB_UNDER_ARCH, SHB_UNDER_APPROACH = 5.0, 8.0                     # the deck's depth under the road (estimates)
SHB_CHORD = 2.6
# The cross section, real axes (x east of the axis), west to east as OSM orders the ways.
SHB_CYCLE_X, SHB_RAIL_X, SHB_ROAD_X, SHB_CAHILL_X, SHB_FOOT_X = -21.0, -12.75, -0.6, 11.4, 21.0
SHB_TRACKS = (-14.55, -10.95)


def shb_road(z):
    """The road's level at z: rising from the south end to the south pylon, a crest between the pylons, falling beyond."""
    if z < -SHB_P:
        return SHB_ROAD_SOUTH + (SHB_ROAD_PYLON - SHB_ROAD_SOUTH) * (z - SHB_Z0) / (-SHB_P - SHB_Z0)
    if z > SHB_P:
        return SHB_ROAD_PYLON - (z - SHB_P) * SHB_FALL_NORTH
    return SHB_ROAD_CROWN - (SHB_ROAD_CROWN - SHB_ROAD_PYLON) * (z / SHB_P) ** 2


def shb_under(z):
    return SHB_UNDER_ARCH if SHB_PYLON_S[0] <= z <= SHB_PYLON_N[1] else SHB_UNDER_APPROACH


def shb_turn(s):
    """How far the bridge has turned to the west at chainage s, radians: only the north approach does."""
    return max(0.0, s - SHB_BEND) / SHB_RADIUS


def shb_at(s, x=0.0):
    """The point x metres to the east of the bridge's middle at chainage s (which is z as far as the north pylon)."""
    if s <= SHB_BEND:
        return x, s
    a = shb_turn(s)
    return round((SHB_RADIUS + x) * math.cos(a) - SHB_RADIUS, 12), round(SHB_BEND + (SHB_RADIUS + x) * math.sin(a), 12)


def shb_deckbox(m, mat, x0, x1, sa, ya0, ya1, sb, yb0, yb1):
    """deckbox() along the bridge's line."""
    if sb <= SHB_BEND:
        deckbox(m, mat, x0, x1, sa, ya0, ya1, sb, yb0, yb1)
        return
    (ax0, az0), (ax1, az1), (bx0, bz0), (bx1, bz1) = shb_at(sa, x0), shb_at(sa, x1), shb_at(sb, x0), shb_at(sb, x1)
    p = [(ax0, ya0, az0), (ax1, ya0, az1), (bx1, yb0, bz1), (bx0, yb0, bz0),
         (ax0, ya1, az0), (ax1, ya1, az1), (bx1, yb1, bz1), (bx0, yb1, bz0)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def shb_block(m, mat, s, x, across, along, y0, y1, across1=None, along1=None):
    """An upright block square to the bridge's line, its middle x east of it at chainage s; across1 by along1 at its top."""
    c, n = math.cos(shb_turn(s)), math.sin(shb_turn(s))
    cx, cz = shb_at(s, x)
    p = []
    for y, w, d in ((y0, across, along), (y1, across if across1 is None else across1, along if along1 is None else along1)):
        for u, v in ((-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)):
            p.append((round(cx + u * c - v * n, 12), y, round(cz + u * n + v * c, 12)))
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def shb_top_chord(z):
    u = z / SHB_BEARING
    return SHB_TOP - (SHB_TOP - SHB_END_TOP) * u * u


def shb_bottom_chord(z):
    u = z / SHB_BEARING
    crown = SHB_TOP - SHB_CROWN_DEPTH
    return crown - (crown - SHB_FOOT) * u * u


def shb_strip(m, za, zb):
    """The deck's running surfaces between za and zb, on the road's grade."""
    ya, yb = shb_road(za), shb_road(zb)

    def layer(mat, x0, x1, d0, d1):
        shb_deckbox(m, mat, x0, x1, za, ya + d0, ya + d1, zb, yb + d0, yb + d1)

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
    """An abutment tower: its base up to the deck, wider at the ground, with the longer middle part that the approach spans end
    on, and the two pylons above the deck with an opening for the path through each."""
    road = shb_road((z0 + z1) / 2)
    m.taper("concrete_light", 2 * SHB_TOWER_HALF, 60.0, -2.0, road - 1.6, z0 - 2.0, z1 + 2.0, z0, z1)
    side = 1 if z0 > 0 else -1
    front, back = side * SHB_TOWER[0], side * SHB_TOWER[1]
    m.box("concrete", -20.0, 20.0, -2.0, shb_road(front) - SHB_UNDER_ARCH, *sorted((front, side * (SHB_P - 5.0))))
    m.box("concrete", -20.0, 20.0, -2.0, shb_road(back) - 1.7, *sorted((side * (SHB_P + 5.0), back)))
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


def shb_truss_span(m, sa, sb):
    """An approach span between chainages sa and sb: two trusses with level chords under the deck, straight from pier to pier,
    and the cross girders on them."""
    n = SHB_PANELS_APPROACH
    ss = [sa + (sb - sa) * k / n for k in range(n + 1)]
    for x in (-SHB_TRUSS_X, SHB_TRUSS_X):
        (xa, za), (xb, zb) = shb_at(sa, x), shb_at(sb, x)

        def at(k, down, inset=0.0):
            f = k / n + inset / (sb - sa)
            return xa + (xb - xa) * f, shb_road(ss[k]) - down, za + (zb - za) * f

        top, low = 2.5, SHB_UNDER_APPROACH - 0.5
        for k in range(n):
            m.beam("paint_grey", at(k, top), at(k + 1, top), 0.9)
            m.beam("paint_grey", at(k, low), at(k + 1, low), 0.9)
            m.beam("paint_grey", at(k, low if k % 2 else top), at(k + 1, top if k % 2 else low), 0.7)
        for k in range(n + 1):                                   # the posts; those at the ends stand on their own half of the pier
            inset = 0.5 if k == 0 else -0.5 if k == n else 0.0
            m.beam("paint_grey", at(k, top, inset), at(k, low, inset), 0.6)
    for k, s in enumerate(ss):
        y = shb_road(s)
        shb_block(m, "paint_grey", s + (0.5 if k == 0 else -0.5 if k == n else 0.0), 0.0, 2 * SHB_HALF - 3.0, 0.8, y - 2.6, y - 1.6)


# The solid ends: the southern approach's walls on either side of Argyle Street, and the northern spans' abutment.
SHB_WALLS = [(SHB_Z0, SHB_ARGYLE[0], SHB_WALL_HALF), (SHB_ARGYLE[1], SHB_ABUT_S, SHB_WALL_HALF), (SHB_ABUT_N, SHB_Z1, SHB_HALF)]


def shb_approaches(m):
    """The approaches: five truss spans on pairs of granite-faced piers on either side, those of the north side in a curve; beyond
    the southern ones solid walls as far as the bridge's end, open where Argyle Street passes under the deck."""
    for side, end in ((-1, SHB_ABUT_S), (1, SHB_ABUT_N)):
        line = [side * SHB_TOWER[1]] + [side * s for s in SHB_PIERS] + [end]
        for a, b in zip(line, line[1:]):
            shb_truss_span(m, *sorted((a, b)))
        for s in line[1:-1]:
            y = shb_road(s) - SHB_UNDER_APPROACH
            for x in (-SHB_TRUSS_X, SHB_TRUSS_X):
                shb_block(m, "concrete_light", s, x, 9.6, 6.6, -2.0, y - 1.5, 8.0, 5.0)
                shb_block(m, "concrete", s, x, 9.0, 6.0, y - 1.5, y)
    for s0, s1, half in SHB_WALLS:
        shb_deckbox(m, "concrete_light", -half, half, s0, -2.0, shb_road(s0) - 1.6, s1, -2.0, shb_road(s1) - 1.6)
    s0, s1 = SHB_ARGYLE                                          # the deck over Argyle Street
    shb_deckbox(m, "concrete", -SHB_WALL_HALF, SHB_WALL_HALF, s0, shb_road(s0) - 4.0, shb_road(s0) - 1.6,
                s1, shb_road(s1) - 4.0, shb_road(s1) - 1.6)


def shb_real(m):
    zs = sorted(set([SHB_Z0, SHB_ABUT_S] + [-s for s in SHB_PIERS] + [SHB_PYLON_S[0], SHB_PYLON_S[1], SHB_PYLON_N[0], SHB_PYLON_N[1]]
                    + SHB_PIERS + [SHB_ABUT_N, SHB_Z1] + [-SHB_P + k * 2 * SHB_P / 24 for k in range(25)]))
    cuts = []
    for a, b in zip(zs, zs[1:]):
        n = max(1, int(math.ceil((b - a) / (30.0 if b <= SHB_BEND else 18.0))))
        cuts += [a + (b - a) * k / n for k in range(n)]
    cuts.append(SHB_Z1)
    for za, zb in zip(cuts, cuts[1:]):
        shb_strip(m, za, zb)
        mid = (za + zb) / 2
        if SHB_PYLON_S[1] <= mid <= SHB_PYLON_N[0]:                                # the deck's box over the arch span
            ya, yb = shb_road(za), shb_road(zb)
            deckbox(m, "paint_grey", -20.0, 20.0, za, ya - SHB_UNDER_ARCH, ya - 1.6, zb, yb - SHB_UNDER_ARCH, yb - 1.6)
    for t in SHB_TRACKS:                                                        # the railway's sleepers (#988)
        sleepers(m, lambda s, a, t=t: (shb_at(s, t + a)[0], shb_road(s) - 0.23, shb_at(s, t + a)[1]), SHB_Z0, SHB_Z1)
    shb_approaches(m)
    shb_pylon(m, *SHB_PYLON_S)
    shb_pylon(m, *SHB_PYLON_N)
    shb_arch(m)
    z = SHB_Z0 + 20.0
    while z < SHB_Z1 - 5.0:
        if not (SHB_PYLON_S[0] - 2 < z < SHB_PYLON_S[1] + 2 or SHB_PYLON_N[0] - 2 < z < SHB_PYLON_N[1] + 2):
            for x in (-(SHB_HALF - 0.6), SHB_HALF - 0.6):
                lx, lz = shb_at(z, x)
                lamp(SHB_ID, m, lx, shb_road(z) + 0.6, lz)
        z += 40.0


def shb_build(m):
    shb_real(m)
    finish(m, SHB_ID)


SHB_LAT2, SHB_LON2 = origin_at(shb_build, SHB_ID, SHB_LAT, SHB_LON, SHB_HEADING)


@landmark(
    SHB_ID, "Sydney Harbour Bridge",
    "Sydney's arch bridge across the harbour, opened in 1932: 1 149 m long and 51.7 m wide, its arch spanning 503 m and "
    "rising 134 m above the water between pylons 89 m high, with five truss spans to either shore. It carries the Bradfield Highway (four lanes north, two south), "
    "two southbound lanes of the Cahill Expressway, a railway's two tracks (1.5 kV DC), a cycleway on its west side and a "
    "footway on its east.",
    "Sydney Harbour Bridge",
    dict(latitude=SHB_LAT2, longitude=SHB_LON2, heading_deg=SHB_HEADING, osm="relation/3178788"),
    structure=dict(road_speed_kmh=70, rail_speed_kmh=50, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def sydney_harbour_bridge(m):
    shb_build(m)


def shb_tables():
    at = lambda s, x=0.0: at_game(SHB_ID, *shb_at(s, x))
    curve = 24                                                   # the north approach's curve, in steps of 11 m
    zs = ([SHB_Z0, -SHB_P] + [k * SHB_P / 6 for k in range(-5, 6)] + [SHB_P]
          + [SHB_BEND + (SHB_Z1 - SHB_BEND) * k / curve for k in range(curve + 1)])
    text = ""
    for name, x, rise, keys in (
            ("road", SHB_ROAD_X, 0.0, dict(network="road", preset="core.trunk-road", lanes=[4, 2], lane_width_m=2.85)),
            ("cahill", SHB_CAHILL_X, 0.0, dict(network="road", preset="core.trunk-road", lanes=[0, 2], lane_width_m=3.0)),
            ("railway", SHB_RAIL_X, 0.0, dict(network="rail", rail="heavy", tracks=2, electrification="overhead",
                                               power="1.5kV DC", gauge_mm=1435)),
            ("cycleway", SHB_CYCLE_X, 0.2, dict(network="path", preset="core.cycle-track")),
            ("footway", SHB_FOOT_X, 0.2, dict(network="path", preset="core.footpath"))):
        line = [(at(z, x)[0], round(shb_road(z) + rise, 2), at(z, x)[1]) for z in zs]
        text += deck_table(name, line, **keys) + "\n"
    solids = []

    def block(s, x, half_across, half_along, top):               # its box square to the model where the bridge turns
        c, n = math.cos(shb_turn(s)), math.sin(shb_turn(s))
        solids.append((*at(s, x), half_across * c + half_along * n, half_across * n + half_along * c, top))

    for z0, z1 in (SHB_PYLON_S, SHB_PYLON_N):
        block((z0 + z1) / 2, 0.0, 30.0, (z1 - z0) / 2, SHB_PYLON_TOP)
    for side in (-1, 1):                                         # the towers' longer middle part
        block(side * (SHB_TOWER[0] + SHB_TOWER[1]) / 2, 0.0, 20.0, (SHB_TOWER[1] - SHB_TOWER[0]) / 2, SHB_ROAD_PYLON - SHB_UNDER_ARCH)
    for side in (-1, 1):
        for s in SHB_PIERS:
            for x in (-SHB_TRUSS_X, SHB_TRUSS_X):
                block(side * s, x, 4.8, 3.3, shb_road(side * s) - SHB_UNDER_APPROACH)
    for s0, s1, half in SHB_WALLS:
        block((s0 + s1) / 2, 0.0, half, (s1 - s0) / 2, min(shb_road(s0), shb_road(s1)) - 1.6)
    # the arch's feet, below the deck between the bearings and where the lower chord rises through it
    reach = SHB_BEARING * math.sqrt((SHB_TOP - SHB_CROWN_DEPTH - (SHB_ROAD_PYLON - SHB_UNDER_ARCH)) / (SHB_TOP - SHB_CROWN_DEPTH - SHB_FOOT))
    for sgn in (-1, 1):
        gx, gz = at(sgn * (SHB_BEARING + reach) / 2)
        solids.append((gx, gz, SHB_ARCH_X + 4.0, (SHB_BEARING - reach) / 2 + 5.0, SHB_ROAD_PYLON - SHB_UNDER_ARCH))
    deck = []
    z = SHB_Z0
    while z < SHB_Z1 - 1.0:
        deck.append((*at(z), shb_road(z) - shb_under(z)))
        z += 25.0
    deck.append((*at(SHB_Z1), shb_road(SHB_Z1) - SHB_UNDER_APPROACH))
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


# ---- walls and openings --------------------------------------------------------------------------------------------

def plate(m, mat, side, at, pts, proud=0.12, back=0.02):
    """A convex outline of (u, y) points standing on a wall that faces `side` ('+z', '-z', '+x' or '-x') in the plane `at`;
    u runs along x on the z walls and along z on the x walls."""
    s = 1.0 if side[0] == "+" else -1.0
    a, b = at - s * back, at + s * proud
    if side[1] == "z":
        p = [(u, y, a) for u, y in pts] + [(u, y, b) for u, y in pts]
    else:
        p = [(a, y, u) for u, y in pts] + [(b, y, u) for u, y in pts]
    n = len(pts)
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def slab(m, mat, side, at, u0, u1, y0, y1, proud=0.12):
    """A rectangle on a wall (see plate)."""
    plate(m, mat, side, at, [(u0, y0), (u1, y0), (u1, y1), (u0, y1)], proud)


def arch(c, w, y0, y1, pointed=False, n=6):
    """The outline of an arched opening w wide about c, its sill at y0 and its crown at y1: a round or a pointed head."""
    if pointed:
        ys = y1 - w * math.sqrt(3) / 2
        right = [(c - w / 2 + w * math.cos(math.pi / 3 * k / 3), ys + w * math.sin(math.pi / 3 * k / 3)) for k in range(4)]
        head = right + [(2 * c - x, y) for x, y in reversed(right[:-1])]
    else:
        ys = y1 - w / 2
        head = [(c + w / 2 * math.cos(math.pi * k / n), ys + w / 2 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    return [(c - w / 2, y0), (c + w / 2, y0)] + head


def opening(m, side, at, c, w, y0, y1, pointed=False, mat="window", trim=None, edge=0.35):
    """An arched window or door, on a wider surround of `trim`."""
    if trim:
        plate(m, trim, side, at, arch(c, w + 2 * edge, y0 - 0.02, y1 + edge, pointed), 0.12)
    plate(m, mat, side, at, arch(c, w, y0, y1, pointed), 0.2 if trim else 0.12)


def middles(u0, u1, n):
    """The middles of n equal bays between u0 and u1."""
    return [u0 + (u1 - u0) * (k + 0.5) / n for k in range(n)]


def square_spire(m, mat, x, z, half0, half1, y0, y1):
    """A pyramid or a tapering square stage with its sides on the axes."""
    m.frustum(mat, x, z, half0 * math.sqrt(2), half1 * math.sqrt(2), y0, y1, seg=4)


def round_pts(c, y, r, n=12):
    """A circle on a wall: a rose window, a clock's face."""
    return [(c + r * math.cos(2 * math.pi * k / n), y + r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def pinnacle(m, mat, x, z, half, y0, y1, y2):
    """A square shaft from y0 to y1 under a small pyramid to y2."""
    m.cbox(mat, x, z, 2 * half, 2 * half, y0, y1)
    square_spire(m, mat, x, z, half * 1.25, 0.05, y1, y2)


def gable_wall(m, mat, side, at, c, w, y0, y1, proud=0.3, back=0.3):
    """The triangle of a gable, w wide about c, from y0 up to its point at y1."""
    plate(m, mat, side, at, [(c - w / 2, y0), (c + w / 2, y0), (c, y1)], proud, back)


# =============================================================================
# Story Bridge, Brisbane (1940)
# =============================================================================

STB_ID = "story-bridge"
STB_LAT, STB_LON, STB_HEADING = -27.4637061, 153.0357455, 358.7    # the middle of the outline of the steel structure (OSM way 507264554)
STB_END = 222.2                                    # half its length: 444.4 m (OSM)
STB_PIER, STB_ARM = 140.85, 46.95                  # half the main span, 281.7 m, and the suspended span, 93.9 m (Queensland Heritage Register)
STB_TOP, STB_TRUSS = 74.0, 47.34                   # the height (Wikipedia) and the trusses' over the main piers (the register)
STB_CLEAR = 30.4                                   # the clearance at mid-span (Wikipedia, Structurae)
STB_ROAD_MID, STB_ROAD_END = 34.6, 31.6            # the road's level (estimates)
STB_X, STB_HALF = 10.6, 13.5                       # the trusses' planes (estimate); half the OSM outline's width, 27.1 m
STB_PATH = 12.1                                    # the paths outside the trusses (OSM: 11.2 and 12.1 m from the middle)
STB_LANE = 3.0                                     # OSM: the carriageways' lines 9.1 m apart, three lanes each
STB_STEEL = "paint_silver"


def stb_road(z):
    return STB_ROAD_MID - (STB_ROAD_MID - STB_ROAD_END) * (z / STB_END) ** 2


def stb_low(z):
    """The bottom chord's underside: level over the suspended span, dipping to the main piers, back up along the anchor arms."""
    z = abs(z)
    foot = STB_TOP - STB_TRUSS
    if z <= STB_ARM:
        return STB_CLEAR
    if z <= STB_PIER:
        return STB_CLEAR + (foot - STB_CLEAR) * ((z - STB_ARM) / (STB_PIER - STB_ARM)) ** 2
    end = STB_ROAD_END - (STB_ROAD_MID - STB_CLEAR)
    return end + (foot - end) * ((STB_END - z) / (STB_END - STB_PIER)) ** 2


def stb_high(z):
    """The top chord's top: a low arch over the suspended span, then sweeping up to the peaks over the main piers."""
    z = abs(z)
    if z <= STB_ARM:
        return stb_road(STB_ARM) + 11.0 + 4.5 * (1.0 - (z / STB_ARM) ** 2)
    if z <= STB_PIER:
        y0 = stb_road(STB_ARM) + 11.0
        return y0 + (STB_TOP - y0) * ((z - STB_ARM) / (STB_PIER - STB_ARM)) ** 1.6
    y0 = STB_ROAD_END + 10.0
    return y0 + (STB_TOP - y0) * ((STB_END - z) / (STB_END - STB_PIER)) ** 1.5


def stb_nodes():
    """The panel points: 7 panels to an anchor arm, 8 to a cantilever arm, 8 to the suspended span (stylised)."""
    side = [STB_ARM + (STB_PIER - STB_ARM) * k / 8 for k in range(8)] + [STB_PIER + (STB_END - STB_PIER) * k / 7 for k in range(8)]
    mid = [-STB_ARM + 2 * STB_ARM * k / 8 for k in range(1, 8)]
    return [-z for z in reversed(side)] + mid + side


def stb_truss(m):
    zs = stb_nodes()
    h = 0.65
    n = len(zs)
    peaks = [i for i, z in enumerate(zs) if abs(abs(z) - STB_PIER) < 0.01]
    for s in (-1, 1):
        x = s * STB_X
        low = [(x, stb_low(z) + h, z) for z in zs]
        top = [(x, stb_high(z) - h, z) for z in zs]
        low[0], low[-1] = (x, low[0][1], zs[0] + h), (x, low[-1][1], zs[-1] - h)
        top[0], top[-1] = (x, top[0][1], zs[0] + h), (x, top[-1][1], zs[-1] - h)
        for i in range(n - 1):
            m.beam(STB_STEEL, low[i], low[i + 1], 1.3)
            m.beam(STB_STEEL, top[i], top[i + 1], 1.3)
            near = min(abs(i - p) for p in peaks) if zs[i] < 0 else min(abs(i + 1 - p) for p in peaks)
            a, b = (low[i], top[i + 1]) if near % 2 == 0 else (top[i], low[i + 1])
            m.beam(STB_STEEL, a, b, 0.8)
            if min(top[i][1] - low[i][1], top[i + 1][1] - low[i + 1][1]) > 24.0:      # the tall panels are divided at mid-height
                c = tuple((a[j] + b[j]) / 2 for j in range(3))
                for e in (i, i + 1):
                    m.beam(STB_STEEL, c, (x, (low[e][1] + top[e][1]) / 2, zs[e]), 0.5)
        for i in range(n):
            if i in peaks:
                m.box(STB_STEEL, x - 1.1, x + 1.1, STB_TOP - STB_TRUSS, STB_TOP, zs[i] - 1.1, zs[i] + 1.1)
            else:
                m.beam(STB_STEEL, low[i], top[i], 0.8)
    for i, z in enumerate(zs):                                              # the bracing between the planes, over the traffic
        zz = min(max(z, zs[0] + h), zs[-1] - h)
        yt, road = stb_high(z) - h, stb_road(z)
        m.beam(STB_STEEL, (-STB_X, yt, zz), (STB_X, yt, zz), 0.7)
        if i + 1 < n:
            z1 = min(max(zs[i + 1], zs[0] + h), zs[-1] - h)
            y1 = stb_high(zs[i + 1]) - h
            m.beam(STB_STEEL, (-STB_X, yt, zz), (STB_X, y1, z1), 0.45)
            m.beam(STB_STEEL, (STB_X, yt, zz), (-STB_X, y1, z1), 0.45)
        yp = road + 7.2                                                     # the portals and the sway frames
        if yt - yp > 1.5:
            m.beam(STB_STEEL, (-STB_X, yp, zz), (STB_X, yp, zz), 0.7)
        levels = [yp]
        while yt - levels[-1] > 18.0:
            levels.append(levels[-1] + 13.0)
            m.beam(STB_STEEL, (-STB_X, levels[-1], zz), (STB_X, levels[-1], zz), 0.6)
        if i in peaks or i in (0, n - 1) or len(levels) > 1:
            for a, b in zip(levels, levels[1:] + [yt]):
                m.beam(STB_STEEL, (-STB_X, a, zz), (STB_X, b, zz), 0.45)
                m.beam(STB_STEEL, (STB_X, a, zz), (-STB_X, b, zz), 0.45)
        m.beam(STB_STEEL, (-STB_X, stb_low(z) + h, zz), (STB_X, stb_low(z) + h, zz), 0.8)
        # the floor beam, reaching out under the paths
        zb = min(max(z, -STB_END + 0.4), STB_END - 0.4)
        m.box(STB_STEEL, -STB_HALF + 0.2, STB_HALF - 0.2, road - 2.0, road - 0.55, zb - 0.35, zb + 0.35)


def stb_floor(m):
    zs = stb_nodes()
    for za, zb in zip(zs, zs[1:]):
        ya, yb = stb_road(za), stb_road(zb)

        def layer(mat, x0, x1, d0, d1):
            deckbox(m, mat, x0, x1, za, ya + d0, ya + d1, zb, yb + d0, yb + d1)

        layer("asphalt", -9.3, 9.3, -0.5, 0.0)
        layer("concrete_light", -0.25, 0.25, 0.0, 0.8)                       # the median barrier
        for lane in (-2, -1, 1, 2):                                         # the lane lines, one dash to a panel
            x = lane * STB_LANE                             # where the game drives them
            f0, f1 = 0.2, 0.55
            z0, z1 = za + (zb - za) * f0, za + (zb - za) * f1
            deckbox(m, "paint_white", x - 0.08, x + 0.08, z0, ya + (yb - ya) * f0 - 0.05, ya + (yb - ya) * f0 + 0.02,
                    z1, ya + (yb - ya) * f1 - 0.05, ya + (yb - ya) * f1 + 0.02)
        for x in (-8.0, -2.7, 2.7, 8.0):
            layer(STB_STEEL, x - 0.25, x + 0.25, -1.7, -0.5)                 # the stringers
        for s in (-1, 1):
            for mat, a, b, d0, d1 in (("concrete_light", 9.3, 9.65, -0.5, 1.0), ("paving", 11.3, STB_HALF - 0.1, -0.3, 0.15),
                                      ("fence", 11.3, 11.4, 1.35, 1.45), ("fence", 11.3, 11.4, 0.7, 0.76),
                                      (STB_STEEL, STB_HALF - 0.1, STB_HALF, -0.5, 0.35), ("fence", STB_HALF - 0.1, STB_HALF, 1.5, 1.6),
                                      ("fence", STB_HALF - 0.1, STB_HALF, 1.05, 1.11), ("fence", STB_HALF - 0.1, STB_HALF, 0.68, 0.74)):
                x0, x1 = sorted((s * a, s * b))
                layer(mat, x0, x1, d0, d1)
            for k in range(3):                                              # the railings' posts
                z = za + (zb - za) * (k + 0.5) / 3
                y = ya + (yb - ya) * (k + 0.5) / 3
                m.cbox("fence", s * (STB_HALF - 0.05), z, 0.1, 0.1, y + 0.3, y + 1.5)
                m.cbox("fence", s * 11.35, z, 0.1, 0.1, y + 0.1, y + 1.35)


def stb_real(m):
    stb_floor(m)
    stb_truss(m)
    foot = STB_TOP - STB_TRUSS
    for e in (-1, 1):
        z = e * STB_PIER
        for s in (-1, 1):                                                   # the main piers: two legs, a wall with an arch between them
            x = s * STB_X
            m.taper("concrete_light", 9.0, 6.4, -4.0, foot - 3.0, z - 6.0, z + 6.0, z - 4.2, z + 4.2, cx=x)
            m.cbox("concrete", x, z, 7.2, 9.4, foot - 3.0, foot - 1.6)
            m.cbox("steel", x, z, 2.6, 2.6, foot - 1.6, foot)
        m.box("concrete_light", -STB_X, STB_X, foot - 9.0, foot - 3.2, z - 2.6, z + 2.6)
        m.box("concrete_light", -STB_X - 6.0, STB_X + 6.0, -4.0, 2.5, z - 8.0, z + 8.0)
        z0, z1 = sorted((e * STB_END, e * (STB_END - 5.0)))                 # the anchor pier (south) and the cliff's abutment (north)
        low = stb_low(STB_END)
        for s in (-1, 1):
            m.cbox("concrete_light", s * STB_X, (z0 + z1) / 2, 5.6, 5.0, -4.0, low - 1.4)
        m.box("concrete_light", -STB_X, STB_X, low - 6.0, low - 1.6, z0 + 0.6, z1 - 0.6)
        m.box("concrete", -STB_HALF, STB_HALF, low - 1.4, low, z0, z1)
        if e > 0:
            m.box("concrete_light", -STB_X, STB_X, -4.0, low - 6.0, z0 + 0.8, z1 - 0.8)
    k = 0
    for z in stb_nodes()[1:-1:3]:
        s = 1 if k % 2 else -1
        lamp(STB_ID, m, s * 9.48, stb_road(z) + 1.0, z + 1.6, h=7.0)
        lamp(STB_ID, m, -s * 9.48, stb_road(z) + 1.0, z + 1.6, h=7.0)
        k += 1


def stb_build(m):
    stb_real(m)
    finish(m, STB_ID)


STB_LAT2, STB_LON2 = origin_at(stb_build, STB_ID, STB_LAT, STB_LON, STB_HEADING)


@landmark(
    STB_ID, "Story Bridge",
    "Brisbane's steel cantilever bridge over the river between Kangaroo Point and Fortitude Valley, opened in 1940: 444 m of "
    "trusses that sweep up to peaks 74 m high over the two main piers, with a main span of 282 m between them. It carries the "
    "Bradfield Highway, three lanes each way at 60 km/h, and a path for walking and cycling on either side. The approach "
    "viaducts are built from ordinary viaducts.",
    "Story Bridge",
    dict(latitude=STB_LAT2, longitude=STB_LON2, heading_deg=STB_HEADING, osm="way/507264554"),
    structure=dict(road_speed_kmh=60, datum="sea"),
    jobs=0, basement_levels=0, depth_m=10.0)
def story_bridge(m):
    stb_build(m)


def stb_tables():
    at = lambda x, z: at_game(STB_ID, x, z)
    zs = [STB_END * k / 8 for k in range(-8, 9)]
    text = ""
    for name, x, rise, keys in (
            ("road", 0.0, 0.0, dict(network="road", preset="core.trunk-road", lanes=[3, 3], lane_width_m=STB_LANE, speed_kmh=60)),
            ("path-west", -STB_PATH, 0.15, dict(network="path", preset="core.shared-path")),
            ("path-east", STB_PATH, 0.15, dict(network="path", preset="core.shared-path"))):
        text += deck_table(name, [(at(x, z)[0], round(stb_road(z) + rise, 2), at(x, z)[1]) for z in zs], **keys) + "\n"
    foot = STB_TOP - STB_TRUSS
    solids = []
    for e in (-1, 1):
        gx, gz = at(0.0, e * STB_PIER)
        solids.append((gx, gz, STB_X + 6.0, 8.0, round(foot, 2)))
        gx, gz = at(0.0, e * (STB_END - 2.5))
        solids.append((gx, gz, STB_HALF, 2.5, round(stb_low(STB_END), 2)))
    deck = [(at(0.0, z)[0], at(0.0, z)[1], round(stb_low(z), 2)) for z in stb_nodes()]
    text += "\n".join(["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(STB_HALF)}",
                       "deck_x = 0.0", f"deck_depth_m = {num(STB_TRUSS)}", ""]) + "\n"
    return text


EXTRA[STB_ID] = stb_tables()
attraction(STB_ID, "landmark", 1000, None, None, "daily", 0, 30, outdoor=True,
           note="OSM: the paths are open to all (access=yes), free; the capacity and the stay are estimates.")


# =============================================================================
# Royal Exhibition Building, Melbourne (1880)
# =============================================================================

REB_ID = "royal-exhibition-building"
REB_LAT, REB_LON, REB_HEADING = -37.8047463, 144.9714984, 187.8    # the dome's middle; the front, the south side, to the gardens (OSM)
REB_TOP, REB_DRUM_TOP, REB_RIDGE, REB_AISLE, REB_TOWER = 67.0, 45.0, 30.0, 20.0, 35.0    # OSM
REB_LEN, REB_NAVE, REB_SIDE = 77.0, 10.0, 25.3                     # OSM: half the hall's length, the nave's and the hall's half widths
REB_WALL = 24.2                                                    # estimate: the nave's walls
REB_PAVILION = (74.4, 29.0, 5.4)                                   # OSM: the corner pavilions' middles and half their side
REB_TOWERS = (10.9, 29.0, 3.8, 5.4)                                # OSM: the south towers' middles and half their sides


def reb_wall(m, side, at, cs, w):
    """The two storeys of the hall's long walls: a row of square-headed windows, a row of arched ones, pilasters, cornices."""
    for c in cs:
        slab(m, "trim_white", side, at, c - w * 0.27, c + w * 0.27, 2.8, 8.2, 0.12)
        slab(m, "window", side, at, c - w * 0.2, c + w * 0.2, 3.2, 7.8, 0.2)
        opening(m, side, at, c, w * 0.42, 10.8, 16.8, trim="trim_white", edge=0.4)
    for c in [cs[0] - w / 2] + [c + w / 2 for c in cs]:
        slab(m, "trim_white", side, at, c - 0.4, c + 0.4, 1.4, REB_AISLE - 1.0, 0.35)


def reb_mansard(m, x, z, hx, hz, y0, y1, top):
    """A tall mansard roof with an iron crest."""
    m.box("trim_white", x - hx - 0.6, x + hx + 0.6, y0 - 1.0, y0, z - hz - 0.6, z + hz + 0.6)
    m.mansard("slate", x - hx, x + hx, z - hz, z + hz, y0, y1 - y0, min(hx, hz) * 0.42)
    kx, kz = hx - min(hx, hz) * 0.42, hz - min(hx, hz) * 0.42
    m.box("iron", x - kx, x + kx, y1, y1 + 0.25, z - kz, z + kz)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("iron", x + sx * (kx - 0.1), z + sz * (kz - 0.1), 0.2, 0.2, y1 + 0.25, top)


def reb_dome(m):
    c8 = math.cos(math.pi / 8)
    for hx, hz in ((16.1, 11.2), (11.2, 16.1)):                    # the crossing's base (OSM's outline of it), the promenade round its top
        e = 0.0 if hx > hz else 0.02
        m.box("render_cream", -hx, hx, REB_AISLE - 2.0, 31.0 - e, -hz, hz)
        m.box("trim_white", -hx - 0.5, hx + 0.5, 31.0 - e, 31.8 - e, -hz - 0.5, hz + 0.5)
    for hx, hz in ((16.1, 11.2), (11.2, 16.1)):
        for s in (-1, 1):
            if hx > hz:
                x0, x1 = sorted((s * (hx - 0.1), s * (hx + 0.3)))
                m.box("trim_white", x0, x1, 31.8, 32.9, -hz, hz)
            else:
                z0, z1 = sorted((s * (hz - 0.1), s * (hz + 0.3)))
                m.box("trim_white", -hx, hx, 31.8, 32.9, z0, z1)
    d = 9.9                                                        # half the drum across its flats
    m.frustum("render_cream", 0.0, 0.0, d / c8, d / c8, 31.5, REB_DRUM_TOP - 1.4, seg=8)
    m.frustum("trim_white", 0.0, 0.0, (d + 0.4) / c8, (d + 0.4) / c8, 33.6, 34.2, seg=8)
    m.frustum("trim_white", 0.0, 0.0, (d + 0.9) / c8, (d + 0.9) / c8, REB_DRUM_TOP - 1.4, REB_DRUM_TOP, seg=8)
    for k in range(8):                                             # two arched windows on each side of the drum
        b = 2 * math.pi * k / 8
        u, v = (math.cos(b), math.sin(b)), (-math.sin(b), math.cos(b))
        for off in (-2.0, 2.0):
            for mat, w, y0, y1, e in (("trim_white", 2.9, 34.4, 42.4, 0.15), ("window", 2.1, 34.8, 42.0, 0.25)):
                pts = arch(off, w, y0, y1)
                p = [((d + t) * u[0] + a * v[0], y, (d + t) * u[1] + a * v[1]) for t in (-0.05, e) for a, y in pts]
                q = len(pts)
                m.solid(mat, p, [tuple(range(q)), tuple(range(q, 2 * q))] + [(i, (i + 1) % q, q + (i + 1) % q, q + i) for i in range(q)])
        ang = 2 * math.pi * (k + 0.5) / 8
        x, z = d / c8 * math.cos(ang), d / c8 * math.sin(ang)
        m.frustum("trim_white", x, z, 0.75, 0.75, 34.2, REB_DRUM_TOP - 1.4, seg=8)
    # The dome: eight sides, ribs, a lantern.
    steps, y0, y1, r1 = 7, REB_DRUM_TOP, 60.0, 1.9
    prof = []
    for k in range(steps + 1):
        phi = math.pi / 2 * k / steps
        prof.append((r1 + (9.6 / c8 - r1) * math.cos(phi), y0 + (y1 - y0) * math.sin(phi) ** 0.96))
    for (ra, ya), (rb, yb) in zip(prof, prof[1:]):
        m.frustum("slate", 0.0, 0.0, ra, rb, ya, yb, seg=8)
        for k in range(8):
            ang = 2 * math.pi * (k + 0.5) / 8
            m.beam("trim_white", (ra * math.cos(ang), ya, ra * math.sin(ang)), (rb * math.cos(ang), yb, rb * math.sin(ang)), 0.5)
    m.frustum("trim_white", 0.0, 0.0, 2.4, 2.4, y1 - 0.2, y1 + 0.5, seg=8)
    m.frustum("window", 0.0, 0.0, 1.4, 1.4, y1 + 0.5, y1 + 3.0, seg=8)
    for k in range(8):
        ang = 2 * math.pi * (k + 0.5) / 8
        m.cbox("trim_white", 1.5 * math.cos(ang), 1.5 * math.sin(ang), 0.35, 0.35, y1 + 0.5, y1 + 3.0)
    m.frustum("trim_white", 0.0, 0.0, 2.0, 2.0, y1 + 3.0, y1 + 3.4, seg=8)
    m.frustum("slate", 0.0, 0.0, 1.8, 0.2, y1 + 3.4, y1 + 5.0, seg=8)
    m.cbox("sign_yellow", 0.0, 0.0, 0.25, 0.25, y1 + 5.0, REB_TOP)


def reb_real(m):
    ln, nv, sd, wall = REB_LEN, REB_NAVE, REB_SIDE, REB_WALL
    # The hall: two-storeyed aisles, the nave above them, end to end.
    m.box("render_cream", -ln, ln, -0.8, REB_AISLE - 1.0, -sd, sd)
    m.box("concrete_light", -ln - 0.25, ln + 0.25, -0.8, 1.4, -sd - 0.25, sd + 0.25)
    m.box("trim_white", -ln - 0.5, ln + 0.5, 9.0, 9.7, -sd - 0.5, sd + 0.5)
    m.box("trim_white", -ln - 0.7, ln + 0.7, REB_AISLE - 1.0, REB_AISLE, -sd - 0.7, sd + 0.7)
    for s in (-1, 1):                                              # the aisles' lean-to roofs
        z0, z1 = s * nv, s * (sd - 0.6)
        m.solid("slate", [(-ln + 0.6, REB_AISLE, z1), (ln - 0.6, REB_AISLE, z1), (ln - 0.6, REB_AISLE, z0), (-ln + 0.6, REB_AISLE, z0),
                          (ln - 0.6, REB_AISLE + 1.6, z0), (-ln + 0.6, REB_AISLE + 1.6, z0)],
                [(0, 1, 2, 3), (0, 1, 4, 5), (3, 2, 4, 5), (0, 3, 5), (1, 2, 4)])
    m.box("render_cream", -82.4, 82.4, -0.8, wall, -nv, nv)
    m.box("trim_white", -82.8, 82.8, wall - 0.8, wall, -nv - 0.5, nv + 0.5)
    m.gable_roof("slate", -82.6, 82.6, -nv - 0.4, nv + 0.4, wall, REB_RIDGE - wall, along="x")
    for sz in (-1, 1):
        side = "+z" if sz > 0 else "-z"
        for sx in (-1, 1):
            for u0, u1 in ((15.6, 38.9), (46.3, 68.4)):            # four bays on each side of the small pavilion
                reb_wall(m, side, sz * sd, sorted(sx * c for c in middles(u0, u1, 4)), (u1 - u0) / 4)
            for c in [sx * (18.0 + 6.2 * k) for k in range(11)]:   # the clerestory
                m.box("window", c - 1.3, c + 1.3, 21.9 if abs(c) < 76.0 else 12.0, wall - 1.0, *sorted((sz * (nv - 0.05), sz * (nv + 0.12))))
            # the small pavilion in the middle of each half
            x0, x1 = sorted((sx * 39.4, sx * 45.8))
            z0, z1 = sorted((sz * (sd - 1.0), sz * (sd + 1.0)))
            m.box("render_cream", x0, x1, -0.8, REB_AISLE + 1.6, z0, z1)
            m.box("trim_white", x0 - 0.4, x1 + 0.4, REB_AISLE + 1.6, REB_AISLE + 2.3, z0 - 0.4, z1 + 0.4)
            gable_wall(m, "trim_white", side, sz * (sd + 1.0), sx * 42.6, 6.6, REB_AISLE + 2.3, REB_AISLE + 4.6, 0.3, 1.6)
            opening(m, side, sz * (sd + 1.0), sx * 42.6, 3.4, 0.4, 7.6, mat="door", trim="trim_white", edge=0.5)
            opening(m, side, sz * (sd + 1.0), sx * 42.6, 3.0, 10.6, 17.4, trim="trim_white", edge=0.5)
            # the corner pavilion under its mansard
            px, pz, ph = sx * REB_PAVILION[0], sz * REB_PAVILION[1], REB_PAVILION[2]
            m.cbox("render_cream", px, pz, 2 * ph, 2 * ph, -0.8, 23.0)
            m.cbox("concrete_light", px, pz, 2 * ph + 0.4, 2 * ph + 0.4, -0.8, 1.4)
            m.cbox("trim_white", px, pz, 2 * ph + 0.8, 2 * ph + 0.8, 9.0, 9.7)
            m.cbox("trim_white", px, pz, 2 * ph + 0.8, 2 * ph + 0.8, 18.8, 19.6)
            for sd2, at, c in ((side, pz + sz * ph, px), ("+x" if sx > 0 else "-x", px + sx * ph, pz)):
                opening(m, sd2, at, c, 3.2, 2.0, 7.8, trim="trim_white", edge=0.45)
                opening(m, sd2, at, c, 3.2, 10.8, 17.4, trim="trim_white", edge=0.45)
                for d in (-ph + 0.6, ph - 0.6):
                    slab(m, "trim_white", sd2, at, c + d - 0.5, c + d + 0.5, 1.4, 21.8, 0.35)
                plate(m, "window", sd2, at, round_pts(c, 20.8, 0.8), 0.15)
            reb_mansard(m, px, pz, ph, ph, 23.0, 29.0, REB_RIDGE)
    # The nave's ends: an arched window over a porch, a gable.
    for s in (-1, 1):
        side, at = ("+x" if s > 0 else "-x"), s * 82.4
        gable_wall(m, "render_cream", side, at, 0.0, 2 * nv + 1.6, wall, REB_RIDGE + 0.6, 0.35, 0.4)
        opening(m, side, at, 0.0, 9.0, 11.0, 21.4, trim="trim_white", edge=0.8)
        x0, x1 = sorted((s * 82.0, s * 84.4))
        m.box("render_cream", x0, x1, -0.8, 9.4, -9.6, 9.6)
        m.box("trim_white", x0, x1, 9.4, 10.2, -9.9, 9.9)
        for c in (-5.6, 0.0, 5.6):
            opening(m, side, s * 84.4, c, 3.0, 0.0, 6.8, mat="door", trim="trim_white", edge=0.45)
        for c in (-13.5, 13.5, -19.5, 19.5):
            slab(m, "window", side, s * ln, c - 1.2, c + 1.2, 3.2, 7.8, 0.15)
            opening(m, side, s * ln, c, 2.4, 10.8, 16.8, trim="trim_white", edge=0.4)
    # The south transept: the great fanlight between two towers, the main entrance.
    f = 33.2
    m.box("render_cream", -8.6, 8.6, -0.8, wall, nv - 1.0, f)
    m.gable_roof("slate", -8.8, 8.8, 0.0, f, wall, REB_RIDGE - wall, along="z")
    gable_wall(m, "render_cream", "+z", f, 0.0, 14.4, wall, REB_RIDGE - 0.2, 0.3, 0.4)
    slab(m, "trim_white", "+z", f, -7.1, 7.1, wall - 0.8, wall, 0.6)
    yc, r = 13.4, 6.5                                              # the fanlight, 13 m wide (Victorian Heritage Database)
    fan = lambda q: [(q * math.cos(math.pi * k / 14), yc + q * math.sin(math.pi * k / 14)) for k in range(15)]
    plate(m, "trim_white", "+z", f, fan(r + 0.55), 0.15)
    plate(m, "window", "+z", f, fan(r), 0.3)
    for k in range(1, 8):
        a = math.pi * k / 8
        m.beam("trim_white", (1.8 * math.cos(a), yc + 1.8 * math.sin(a), f + 0.32), (r * math.cos(a), yc + r * math.sin(a), f + 0.32), 0.28)
    arc = fan(3.9)
    for (xa, ya), (xb, yb) in zip(arc, arc[1:]):
        m.beam("trim_white", (xa, ya, f + 0.32), (xb, yb, f + 0.32), 0.25)
    slab(m, "trim_white", "+z", f, -7.1, 7.1, 12.4, 13.4, 0.5)
    for c in (-4.7, 0.0, 4.7):
        opening(m, "+z", f, c, 3.0, 0.4, 7.6, mat="door", trim="trim_white", edge=0.5)
        slab(m, "window", "+z", f, c - 1.2, c + 1.2, 9.4, 11.6, 0.15)
    for k in range(3):
        m.box("paving", -9.0, 9.0, -0.8, 0.4 - 0.13 * k, f + 0.6 * k - 0.05, f + 0.6 * (k + 1) + 1.2)
    tx, tz, hx, hz = REB_TOWERS
    for s in (-1, 1):
        x = s * tx
        m.box("render_cream", x - hx, x + hx, -0.8, 28.0, tz - hz, tz + hz)
        m.box("concrete_light", x - hx - 0.2, x + hx + 0.2, -0.8, 1.4, tz - hz - 0.2, tz + hz + 0.2)
        for y in (9.0, 18.8):
            m.box("trim_white", x - hx - 0.4, x + hx + 0.4, y, y + 0.8, tz - hz - 0.4, tz + hz + 0.4)
        for side, at, c, half in (("+z", tz + hz, x, hx), ("+x" if s > 0 else "-x", x + s * hx, tz, hz), ("-z", tz - hz, x, hx),
                                  ("-x" if s > 0 else "+x", x - s * hx, tz, hz)):
            if side in ("+z", "+x" if s > 0 else "-x"):
                opening(m, side, at, c, 2.6, 2.0, 7.8, trim="trim_white", edge=0.4)
                opening(m, side, at, c, 2.6, 10.8, 17.4, trim="trim_white", edge=0.4)
            opening(m, side, at, c, 2.6, 20.8, 26.2, trim="trim_white", edge=0.4)
            for d in (-half + 0.5, half - 0.5):
                slab(m, "trim_white", side, at, c + d - 0.4, c + d + 0.4, 1.4, 27.0, 0.3)
        reb_mansard(m, x, tz, hx, hz, 28.0, 33.6, REB_TOWER)
    # The north transept with its aisles.
    m.box("render_cream", -15.7, 15.7, -0.8, REB_AISLE - 1.0, -52.6, -sd + 1.0)
    m.box("trim_white", -16.2, 16.2, REB_AISLE - 1.0, REB_AISLE - 0.02, -53.1, -sd + 1.0)
    m.box("render_cream", -nv, nv, -0.8, wall, -60.6, -nv + 1.0)
    m.gable_roof("slate", -nv - 0.4, nv + 0.4, -60.8, 0.0, wall, REB_RIDGE - wall, along="z")
    gable_wall(m, "render_cream", "-z", -60.6, 0.0, 2 * nv + 1.6, wall, REB_RIDGE + 0.6, 0.35, 0.4)
    opening(m, "-z", -60.6, 0.0, 9.0, 11.0, 21.4, trim="trim_white", edge=0.8)
    for c in (-5.6, 0.0, 5.6):
        opening(m, "-z", -60.6, c, 3.0, 0.0, 6.8, mat="door", trim="trim_white", edge=0.45)
    for s in (-1, 1):
        reb_wall(m, "+x" if s > 0 else "-x", s * 15.7, middles(-52.0, -27.0, 5), 5.0)
    reb_dome(m)


def reb_build(m):
    reb_real(m)
    finish(m, REB_ID)


REB_LAT2, REB_LON2 = origin_at(reb_build, REB_ID, REB_LAT, REB_LON, REB_HEADING)


@landmark(
    REB_ID, "Royal Exhibition Building",
    "The great hall in Melbourne's Carlton Gardens, finished in 1880 for that year's international exhibition and the place where "
    "the first Parliament of Australia was opened in 1901: a long nave and transepts that cross under an eight-sided dome 67 m "
    "high, with a fanlight 13 m wide between the two towers of its southern entrance. A World Heritage site since 2004.",
    "Royal Exhibition Building",
    dict(latitude=REB_LAT2, longitude=REB_LON2, heading_deg=REB_HEADING, osm="way/4817059"),
    storeys=2, jobs=60, basement_levels=1, depth_m=6.0)
def royal_exhibition_building(m):
    reb_build(m)


attraction(REB_ID, "landmark", 5000, None, None, "daily", 0, 90,
           note="No hours in OSM; the capacity and the stay are estimates.")


# =============================================================================
# St Mary's Cathedral, Sydney (begun 1868; the spires of 2000)
# =============================================================================

SMC_ID = "st-marys-cathedral-sydney"
SMC_LAT, SMC_LON, SMC_HEADING = -33.8711128, 151.2133511, 186.6    # a point on the outline's axis; the front, the south end (OSM)
SMC_TOP = 74.6                                                     # Wikidata: the southern spires
SMC_TOWER = 46.3                                                   # the central tower (the cathedral's own site)
SMC_CEILING = 22.5                                                 # the nave's ceiling (the same); the walls and the ridge are estimates
SMC_WALL, SMC_RIDGE, SMC_AISLE = 21.0, 29.0, 11.0
SMC_NAVE, SMC_HALF = 5.6, 12.1                                     # half the nave (estimate) and half the church's width (OSM: 24.3 m)
SMC_FRONT, SMC_BACK = 68.6, -40.8                                  # OSM
SMC_CROSS, SMC_CROSS_HALF = 3.15, 11.15                            # OSM: the transepts' middle and half their depth, aisles and all
SMC_SPIRE_X, SMC_SPIRE_Z, SMC_SPIRE_H = 7.9, 64.2, 4.2             # the front towers (from the outline)
STONE, STONE_TRIM = "brick_yellow", "render_cream"


def smc_window(m, side, at, c, w, y0, y1):
    """A pointed window with its mullion."""
    opening(m, side, at, c, w, y0, y1, True, trim=STONE_TRIM, edge=0.3)
    slab(m, STONE_TRIM, side, at, c - 0.1, c + 0.1, y0, y1 - 0.3, 0.26)


def smc_front_tower(m, s, spires=True):
    x, z, h = s * SMC_SPIRE_X, SMC_SPIRE_Z, SMC_SPIRE_H
    top = 45.0
    m.cbox(STONE, x, z, 2 * h, 2 * h, -0.8, 31.0)
    m.cbox(STONE, x, z, 2 * h - 0.6, 2 * h - 0.6, 31.0, top)
    for y in (12.4, 21.6, 30.6, top - 0.8):
        m.cbox(STONE_TRIM, x, z, 2 * h + 0.5, 2 * h + 0.5, y, y + 0.6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox(STONE, x + sx * (h - 0.4), z + sz * (h - 0.4), 1.7, 1.7, -0.8, 30.8)
            m.cbox(STONE, x + sx * (h - 0.6), z + sz * (h - 0.6), 1.4, 1.4, 30.8, top)
            if spires:
                pinnacle(m, STONE, x + sx * (h - 0.6), z + sz * (h - 0.6), 0.6, top, top + 3.2, top + 8.4)
    for side, at, c in (("+z", z + h, x), ("-z", z - h, x), ("+x", x + h, z), ("-x", x - h, z)):
        inner = (side == "+x" and s < 0) or (side == "-x" and s > 0) or side == "-z"
        up = at - (0.3 if side[0] == "+" else -0.3)
        if side == "+z":
            opening(m, side, at, c, 3.0, 1.6, 8.4, True, "door", STONE_TRIM, 0.6)
            gable_wall(m, STONE_TRIM, side, at, c, 5.4, 9.0, 12.2, 0.12, 0.02)
        if not inner:
            smc_window(m, side, at, c, 2.6, 13.6, 20.8)
        if not inner or side == "-z":
            for d in (-1.2, 1.2):
                opening(m, side, at, c + d, 1.3, 23.6, 29.6, True, trim=STONE_TRIM, edge=0.25)
        for d in (-1.35, 1.35):                                    # the belfry
            opening(m, side, up, c + d, 1.7, 33.0, 43.0, True, trim=STONE_TRIM, edge=0.3)
        if spires:
            gable_wall(m, STONE_TRIM, side, up, c, 4.6, top - 0.2, top + 4.2, 0.2, 0.6)
    if not spires:                                                 # 1928 to 2000: a low parapet round a flat roof
        m.cbox("slate", x, z, 2 * h - 1.0, 2 * h - 1.0, top, top + 0.12)
        for e in (-1, 1):
            z0, z1 = sorted((z + e * (h - 0.75), z + e * (h - 0.3)))
            m.box(STONE, x - h + 0.3, x + h - 0.3, top - 0.2, top + 1.0, z0, z1)
            x0, x1 = sorted((x + e * (h - 0.75), x + e * (h - 0.3)))
            m.box(STONE, x0, x1, top - 0.2, top + 1.0, z - h + 0.75, z + h - 0.75)
            for f in (-1, 1):
                m.cbox(STONE, x + e * (h - 0.6), z + f * (h - 0.6), 1.3, 1.3, top, top + 1.5)
        return
    y1 = SMC_TOP - 1.6
    m.frustum(STONE, x, z, 4.1, 0.18, top - 0.1, y1, seg=8)
    for f in (0.34, 0.6, 0.8):
        r, y = 4.1 + (0.18 - 4.1) * f, top + (y1 - top) * f
        m.frustum(STONE_TRIM, x, z, r + 0.16, r + 0.06, y, y + 0.4, seg=8)
    m.cbox("iron", x, z, 0.16, 0.16, y1 - 0.2, SMC_TOP)
    m.box("iron", x - 0.55, x + 0.55, SMC_TOP - 0.7, SMC_TOP - 0.56, z - 0.08, z + 0.08)


def smc_arm(m, along, a0, a1, c, ends):
    """A high roofed arm (nave, choir or transept) between a0 and a1 along its axis, c its middle across; ends: which ends show."""
    n = SMC_NAVE
    if along == "z":
        m.box(STONE, c - n, c + n, -0.8, SMC_WALL, a0, a1)
        m.gable_roof("slate", c - n - 0.4, c + n + 0.4, a0, a1, SMC_WALL, SMC_RIDGE - SMC_WALL, along="z")
        for s in (-1, 1):
            x0, x1 = sorted((c + s * (n - 0.2), c + s * (n + 0.35)))
            m.box(STONE_TRIM, x0, x1, SMC_WALL - 0.4, SMC_WALL + 0.7, a0, a1)
    else:
        m.box(STONE, a0, a1, -0.8, SMC_WALL, c - n, c + n)
        m.gable_roof("slate", a0, a1, c - n - 0.4, c + n + 0.4, SMC_WALL, SMC_RIDGE - SMC_WALL, along="x")
        for s in (-1, 1):
            z0, z1 = sorted((c + s * (n - 0.2), c + s * (n + 0.35)))
            m.box(STONE_TRIM, a0, a1, SMC_WALL - 0.4, SMC_WALL + 0.7, z0, z1)
    for sgn in ends:
        side = ("+" if sgn > 0 else "-") + along
        gable_wall(m, STONE, side, a1 if sgn > 0 else a0, c, 2 * n + 1.6, SMC_WALL - 0.4, SMC_RIDGE + 1.2, 0.35, 0.5)


def smc_aisle(m, side, s, z0, z1, x_in, x_out):
    """A lean-to aisle against the nave or the choir, on the side s, with its windows, buttresses and the clerestory above."""
    a, b = s * x_in, s * x_out
    m.box(STONE, min(a, b), max(a, b), -0.8, SMC_AISLE, z0, z1)
    c, d = a, s * (x_out - 0.3)
    m.solid("slate", [(d, SMC_AISLE + 0.02, z0), (d, SMC_AISLE + 0.02, z1), (c, SMC_AISLE + 0.02, z1), (c, SMC_AISLE + 0.02, z0),
                      (c, SMC_AISLE + 3.2, z0), (c, SMC_AISLE + 3.2, z1)], [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])
    x0, x1 = sorted((s * (x_out - 0.35), s * (x_out + 0.2)))
    m.box(STONE_TRIM, x0, x1, SMC_AISLE - 0.4, SMC_AISLE + 0.8, z0, z1)
    count = max(2, int(round((z1 - z0) / 5.2)))
    cs = middles(z0, z1, count)
    step = cs[1] - cs[0]
    for zc in cs:
        smc_window(m, side, b, zc, 2.2, 3.0, 9.2)
        for e in (-0.95, 0.95):
            opening(m, side, s * SMC_NAVE, zc + e, 1.3, 15.2, 19.8, True, trim=STONE_TRIM, edge=0.22)
    for k in range(count + 1):
        zc = z0 + step * k
        zc = min(max(zc, z0 + 0.5), z1 - 0.5)
        x0, x1 = sorted((s * (x_out - 0.4), s * (x_out + 0.9)))
        m.box(STONE, x0, x1, -0.8, SMC_AISLE - 0.8, zc - 0.5, zc + 0.5)
        pinnacle(m, STONE, s * (x_out + 0.1), zc, 0.45, SMC_AISLE - 0.8, SMC_AISLE + 2.4, SMC_AISLE + 5.0)
        x0, x1 = sorted((s * (SMC_NAVE - 0.1), s * (SMC_NAVE + 0.45)))
        m.box(STONE, x0, x1, SMC_AISLE + 2.0, SMC_WALL, zc - 0.35, zc + 0.35)


def smc_real(m, spires=True):
    n, w, cz, ch = SMC_NAVE, SMC_HALF, SMC_CROSS, SMC_CROSS_HALF
    ends = (18.25, 19.25)                                          # OSM: the transepts reach 18.25 m east (left) and 19.25 m west
    smc_arm(m, "z", cz + 5.0, SMC_FRONT - 1.0, 0.0, (1,))
    smc_arm(m, "z", SMC_BACK, cz - 5.0, 0.0, (-1,))
    smc_arm(m, "x", -ends[0], ends[1], cz, (-1, 1))
    for s in (-1, 1):
        side = "+x" if s > 0 else "-x"
        smc_aisle(m, side, s, cz + ch - 0.1, 60.2, n, w)
        smc_aisle(m, side, s, SMC_BACK, cz - ch + 0.1, n, w)
        out = ends[1] if s > 0 else ends[0]
        for e in (-1, 1):                                          # the transepts' own aisles
            z0, z1 = sorted((cz + e * n, cz + e * ch))
            x0, x1 = sorted((s * (n - 0.4), s * (out - 0.4)))
            m.box(STONE, x0, x1, -0.8, SMC_AISLE, z0, z1)
            zi, zo = cz + e * n, cz + e * (ch - 0.3)
            m.solid("slate", [(x0, SMC_AISLE + 0.04, zo), (x1, SMC_AISLE + 0.04, zo), (x1, SMC_AISLE + 0.04, zi), (x0, SMC_AISLE + 0.04, zi),
                              (x0, SMC_AISLE + 3.4, zi), (x1, SMC_AISLE + 3.4, zi)],
                    [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])
            smc_window(m, side, s * (out - 0.4), cz + e * (n + ch) / 2, 2.2, 3.0, 9.2)
            for xc in (s * (n + 2.6), s * (n + 7.0)):
                opening(m, "+z" if e > 0 else "-z", cz + e * n, xc, 1.6, 15.2, 19.8, True, trim=STONE_TRIM, edge=0.25)
            pinnacle(m, STONE, s * (out - 0.6), cz + e * n, 1.0, -0.8, SMC_WALL + 3.0, SMC_WALL + 9.0)
            pinnacle(m, STONE, s * (out - 0.8), cz + e * (ch - 0.4), 0.6, -0.8, SMC_AISLE + 2.4, SMC_AISLE + 5.6)
        at = s * out                                               # the transept's end: a door, a rose window
        opening(m, side, at, cz, 3.4, 0.6, 7.6, True, "door", STONE_TRIM, 0.7)
        gable_wall(m, STONE_TRIM, side, at, cz, 5.8, 8.4, 11.4, 0.12, 0.02)
        plate(m, STONE_TRIM, side, at, round_pts(cz, 16.4, 3.7, 16), 0.15)
        plate(m, "window", side, at, round_pts(cz, 16.4, 3.2, 16), 0.25)
        for k in range(4):
            c, d = 3.2 * math.cos(math.pi * k / 4), 3.2 * math.sin(math.pi * k / 4)
            m.beam(STONE_TRIM, (at + s * 0.27, 16.4 - d, cz - c), (at + s * 0.27, 16.4 + d, cz + c), 0.22)
    # The central tower over the crossing, square, with corner turrets and a pierced parapet.
    h = 6.3
    m.cbox(STONE, 0.0, cz, 2 * h, 2 * h, SMC_WALL - 2.0, 39.0)
    m.cbox(STONE_TRIM, 0.0, cz, 2 * h + 0.6, 2 * h + 0.6, 29.6, 30.2)
    m.cbox(STONE_TRIM, 0.0, cz, 2 * h + 0.8, 2 * h + 0.8, 39.0, 39.7)
    for s in (-1, 1):
        x0, x1 = sorted((s * (h - 0.3), s * h))
        m.box(STONE, x0, x1, 39.7, 41.0, cz - h, cz + h)
        z0, z1 = sorted((cz + s * (h - 0.3), cz + s * h))
        m.box(STONE, -h + 0.3, h - 0.3, 39.7, 41.0, z0, z1)
        for e in (-1, 1):
            pinnacle(m, STONE, s * (h - 0.2), cz + e * (h - 0.2), 0.95, SMC_WALL - 2.0, 42.0, SMC_TOWER)
    for side, at, c in (("+z", cz + h, 0.0), ("-z", cz - h, 0.0), ("+x", h, cz), ("-x", -h, cz)):
        for d in (-2.6, 2.6):
            opening(m, side, at, c + d, 2.6, 31.0, 38.0, True, trim=STONE_TRIM, edge=0.35)
            slab(m, STONE_TRIM, side, at, c + d - 0.1, c + d + 0.1, 31.0, 37.6, 0.28)
    # The front between the towers: the middle door, the rose window, the gable; the broad steps before it.
    f = SMC_FRONT - 1.0
    opening(m, "+z", f, 0.0, 4.2, 1.6, 9.6, True, "door", STONE_TRIM, 0.7)
    gable_wall(m, STONE_TRIM, "+z", f, 0.0, 6.4, 9.6, 13.4, 0.12, 0.02)
    plate(m, STONE_TRIM, "+z", f, round_pts(0.0, 17.2, 3.4, 16), 0.15)
    plate(m, "window", "+z", f, round_pts(0.0, 17.2, 2.9, 16), 0.25)
    for k in range(6):
        c, d = 2.9 * math.cos(math.pi * k / 6), 2.9 * math.sin(math.pi * k / 6)
        m.beam(STONE_TRIM, (-c, 17.2 - d, f + 0.27), (c, 17.2 + d, f + 0.27), 0.2)
    for s in (-1, 1):
        smc_front_tower(m, s, spires)
    m.box("paving", -w - 0.4, w + 0.4, -0.8, 1.6, SMC_FRONT - 9.0, SMC_FRONT + 1.6)
    for k in range(8):
        m.box("paving", -w - 0.4, w + 0.4, -0.8, 1.6 * (7 - k) / 8, SMC_FRONT + 1.6 + 0.5 * k - 0.05, SMC_FRONT + 1.6 + 0.5 * (k + 1))
    # The north end: one great window over the high altar.
    opening(m, "-z", SMC_BACK, 0.0, 6.4, 6.4, 19.6, True, trim=STONE_TRIM, edge=0.6)
    for d in (-1.6, 0.0, 1.6):
        slab(m, STONE_TRIM, "-z", SMC_BACK, d - 0.12, d + 0.12, 6.4, 16.6 if d else 19.0, 0.3)
    for s in (-1, 1):
        smc_window(m, "-z", SMC_BACK, s * 8.8, 2.4, 3.0, 9.0)
        pinnacle(m, STONE, s * n, SMC_BACK + 0.2, 0.9, -0.8, SMC_WALL + 3.0, SMC_WALL + 9.0)
        pinnacle(m, STONE, s * (w - 0.4), SMC_BACK + 0.4, 0.6, -0.8, SMC_AISLE + 2.4, SMC_AISLE + 5.6)
    # The porches of the nave's sides, and the sacristies at the north-east (OSM's plan; heights estimated).
    for x0, x1, z0, z1, side in ((w - 0.5, 19.0, 37.7, 45.2, "+x"), (-19.1, -w + 0.5, 38.4, 46.0, "-x")):
        m.box(STONE, x0, x1, -0.8, 7.0, z0, z1)
        m.gable_roof("slate", x0, x1, z0 - 0.3, z1 + 0.3, 7.0, 4.0, along="x")
        at = x1 if side == "+x" else x0
        gable_wall(m, STONE, side, at, (z0 + z1) / 2, z1 - z0 + 0.8, 6.9, 11.8, 0.3, 0.3)
        opening(m, side, at + (0.3 if side == "+x" else -0.3), (z0 + z1) / 2, 3.0, 0.4, 6.4, True, "door", STONE_TRIM, 0.5)
    m.box(STONE, -18.4, -w + 0.2, -0.8, 8.0, -27.8, cz - ch + 0.2)
    m.box(STONE_TRIM, -18.4, -w + 0.2, 8.0, 8.5, -27.8, cz - ch + 0.2)
    m.box(STONE, -32.4, -18.1, -0.8, 9.0, -36.6, -8.1)
    m.gable_roof("slate", -32.8, -17.7, -37.0, -7.7, 9.0, 6.4, along="z")
    for sd2, at in (("+z", -8.1), ("-z", -36.6)):
        gable_wall(m, STONE, sd2, at, -25.25, 15.6, 8.9, 16.2, 0.45, 0.3)
        slab(m, STONE, sd2, at, -32.4, -18.1, -0.8, 8.9, 0.45)
        smc_window(m, sd2, at + (0.45 if sd2 == "+z" else -0.45), -25.25, 3.4, 3.4, 11.4)
    for zc in middles(-36.0, -8.7, 5):
        smc_window(m, "-x", -32.4, zc, 1.8, 2.4, 7.4)


def smc_build(m):
    smc_real(m)
    finish(m, SMC_ID)


SMC_LAT2, SMC_LON2 = origin_at(smc_build, SMC_ID, SMC_LAT, SMC_LON, SMC_HEADING)


@landmark(
    SMC_ID, "St Mary's Cathedral",
    "Sydney's Catholic cathedral beside Hyde Park, on the site of the city's first Catholic church, designed by William Wardell "
    "in the English Gothic style and built from 1868 in honey-coloured sandstone: twin southern towers whose spires, 74.6 m high, "
    "were added only in 2000, a square central tower and the greatest length of any church in Australia.",
    "St Mary's Cathedral",
    dict(latitude=SMC_LAT2, longitude=SMC_LON2, heading_deg=SMC_HEADING, osm="way/16749128"),
    storeys=1, jobs=40, basement_levels=1, depth_m=6.0)
def st_marys_cathedral(m):
    smc_build(m)


attraction(SMC_ID, "landmark", 3000, None, None, "daily", 0, 45,
           note="No hours in OSM; the capacity and the stay are estimates.")

SMC_1928 = SMC_ID + "-1928"


def smc_1928_build(m):
    smc_real(m, spires=False)
    finish(m, SMC_1928)


SMC_LAT3, SMC_LON3 = origin_at(smc_1928_build, SMC_1928, SMC_LAT, SMC_LON, SMC_HEADING)


@landmark(
    SMC_1928, "St Mary's Cathedral (1928)",
    "Sydney's Catholic cathedral beside Hyde Park as it stood from 1928, when its nave was finished, to 2000: built in "
    "honey-coloured sandstone to William Wardell's English Gothic design, but with its two southern towers cut off flat, as there was "
    "no money for their spires.",
    "St Mary's Cathedral",
    dict(latitude=SMC_LAT3, longitude=SMC_LON3, heading_deg=SMC_HEADING, osm="way/16749128"),
    storeys=1, jobs=40, basement_levels=1, depth_m=6.0)
def st_marys_cathedral_1928(m):
    smc_1928_build(m)


attraction(SMC_1928, "landmark", 3000, None, None, "daily", 0, 45,
           note="No hours in OSM; the capacity and the stay are estimates.")

PACK["stages"] = {SMC_ID: {"upgrade": 12, "earlier": [{"id": SMC_1928, "pieces": [SMC_1928], "since": "1928", "price": 248}]}}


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
