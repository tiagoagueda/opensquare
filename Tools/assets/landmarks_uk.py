#!/usr/bin/env python3
"""Generates the base game's landmarks of the United Kingdom.

    python3 Tools/assets/landmarks_uk.py [--list]

core.landmarks-uk: unique landmarks that stand for real structures in the
United Kingdom, each placeable once per map ([landmark] unique) and carrying
its real-world position ([location]), so a map made from that place puts it
where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entry 37).

The first is Tower Bridge, London (#40), a combined bascule and suspension
bridge over the Thames by Sir Horace Jones and John Wolfe Barry, opened in
1894. Its figures, from the City of London's Tower Bridge pages, the ICE's
historic engineering record and the usual references (Britannica, Wikipedia):
286.5 m (940 ft) long with its shore abutments; two towers 65 m (213 ft) high
on piers in the river; a central span of 61 m (200 ft) clear between the
piers, closed by two bascule leaves that rise to about 86 degrees, with
8.6 m (28 ft) of headroom shut and 42.5 m (139 ft) open, under the two
high-level walkways that join the towers' upper storeys 44 m above high
water; side spans of 82.3 m (270 ft) from each pier to its shore abutment,
hung from curved lattice-girder chains; the towers clad in Cornish granite and
Portland stone over a steel frame, Victorian Gothic; the steelwork painted
blue and white since 1977 (the Queen's Silver Jubilee). It carries the A100,
two lanes, 20 mph (32 km/h), and footways on both sides. The river piers are
the Act's, 185 ft (56.4 m) from end to end of the cutwaters and 70 ft (21.3 m)
along the road (G. E. W. Cruttwell, "The Foundations of the River-Piers of the
Tower Bridge", ICE 1893), so their middles are 41.2 m from the bridge's; the
towers on them measure 20 by 10.5 m between their turrets, and the abutment
towers stand 138.7 m out (#1705). OpenStreetMap's pier and tower outlines
(ways 367652787, 367652791, 367652746 and 367654296) agree within half a
metre. The leaves turn 2.8 m inside the piers' faces and 1.3 m under the road
(really 13 ft 3 in, 4 m, inside: with this road's level such a leaf would
reach the walkways when raised). High water is taken as
3.3 m above the sea (mean high water springs at Tower Pier is about 3.3 m
above Ordnance Datum), and the model is drawn in heights above the sea
([structure] datum = "sea"), so the game stands it on the map's sea level.

Position: the middle of the opening, where the two bascule ways of the road
meet in OpenStreetMap (ways 153173958 and 97440715, tagged bridge=movable,
bridge:movable=bascule), 51.5055166 N, 0.0753637 W. Axis: 202.8 degrees from
the north bank to the south (clockwise from north), the bearing of the whole
road over the bridge from Tower Hill to Tooley Street (ways 24951423 to
153173959) and of the bascule ways alike, within 0.1 degree of each other and
within 2 degrees of the long axis of the bridge's outline (way 378541210). The
outline is no guide to the length: it takes in the approaches. The issue asks
for the axis to be checked against the pier foundations in the elevation
data, as for Ponte 25 de Abril; that check is still to do (no elevation model
of the Thames bed was at hand), so the axis rests on OpenStreetMap alone.

The bascules are moving parts: two nodes, bascule+z (the north leaf, hinged
at the north tower and reaching south, +Z) and bascule-z (the south one), each
with its origin on its hinge at road level and its counterweighted tail behind
it, driven by "bridge" (how open the movable bridge is, #39), and the asset's
[movable] table makes the game run it as a movable bridge: ships taller than
the headroom ask it to open, the traffic across it waits at barriers. The
model is symmetric about the road's centre line, so it needs no mirroring for
the game's negated X (unlike the Ponte 25 de Abril).

More landmarks (docs/LANDMARKS.md entries 73, 84, 85, 63, 21, 28, 38, 39, 74, 99 and 22). Positions and outlines are
OpenStreetMap geometry read on 6 December 2026 through the OSM API (api/0.6: Nominatim answered every request with HTTP 629
that day, so the objects were found by name in the API's map bboxes and their node coordinates used directly; origins are the
middles of the objects' bounds, as for Tower Bridge). Each model is drawn in real axes about its OSM point (+Z the heading, +X a
right angle clockwise from it), mirrored for the game's negated glTF X by to_game_axes, then moved so the middle of its bounds is
on its origin; its [location] is that point moved by the same offset (origin_at, as landmarks_spain.py). Everything stands on its
datum at y = 0 (the ground), the two bridges and the Thames Barrier on the sea ([structure] datum = "sea"). The Gherkin, BT Tower
and Emley Moor are round and need no mirroring, the Shard's faceted plan and the rest are mirrored like any asymmetric model.

- Palace of Westminster (relation 1567699 and its outer way 367642719; Charles Barry and Augustus Pugin, 1840 to 1876): the
  outline and its ten courtyards, simplified to 1 m, are raised in 2.5 m cells to a 20 m range (estimate); Westminster Hall is
  way 367642704 with a high roof; the Elizabeth Tower (way 123557148) is 96.3 m with a 12.2 m shaft, the Great Clock's dials 6.9 m
  across at 54.9 m (Wikipedia, Big Ben); the Victoria Tower (way 367642689) 98.5 m on the OSM's 25.8 m footprint, the central tower
  91 m between the chambers (Wikipedia, Palace of Westminster). Heading 97 degrees: the river front, facing east, +Z; the long
  axis (the outline's minimum rectangle, 273 by 102 m) runs at 7 degrees. The pinnacles, parapets and window bands are stylised.
- The Shard (way 226737912, the tower's part, and way 31110737; Renzo Piano, 2012): 309.6 m to the tip, floors 68 to 72 for the
  View from The Shard, the top deck at 244.3 m, a 66 m spire from floor 73 (Wikipedia). The plan is the convex hull of the
  OSM footprint (67 by 73 m, an estimate of the real base), narrowing in five stages to 26 per cent at the top deck and splitting
  into five shards round a steel mast. The facade is NOT reproduced: only these overall figures are used (rights: stylised, so the
  owner can do the rights check). Heading 0 (the plan carries its own turn).
- 30 St Mary Axe, the Gherkin (way 4959489; Foster and Partners, 2004): 180 m, 41 floors (Skanska, Wikipedia), widest 56.15 m at
  level 17 (a student compilation quoting the CTBUH, so approximate); 24.5 m radius at the foot (estimate) and a glass lens at the
  top; spiral dark glazing in six bands (the real spiral and its handedness are not copied). Round: heading 0.
- St Paul's Cathedral (way 369161987; Sir Christopher Wren, 1675 to 1710): the outline simplified to 0.6 m with the nave's axis
  at 264 degrees (the OSM nave walls run at 84/264, the +Z west front faces 264); 158 m long (518 ft), 111 m high (365 ft), dome
  34 m across (112 ft), colonnade and Stone Gallery at 53.4 m, Golden Gallery 85.4 m, west towers 65 m (212 ft, Wikipedia and a
  search of guidebooks). The crossing at 55 per cent of the length from the west (from the outline's transepts), the screen wall
  22 m and the nave roofs 30 m (estimates).
- BT Tower (way 5022282 and its building parts; the Post Office Tower, 1965): 177 m with 188.4 m to the aerial mast (OSM part
  heights; Wikipedia 177 and 189 m), shaft radius 9.5 m to 100 m, the 35 m microwave aerial section, floors and revolving restaurant
  144 to 166 m (OSM parts), the LED screen at 167 m. The dish and horn tiers are stylised. NO [broadcast]: the pages read say only
  that its microwave dishes (BT's backbone) were used and last removed in 2011, not what it carries now.
- Blackpool Tower (ways 213940301 and 99715340; 1894): 158.1 m (518 ft 9 in), the Tower Top deck at 120 m (Wikipedia), the three-storey
  Tower Buildings 23 m (OSM part) on the OSM footprint; four red lattice legs from 22.2 by 23.2 m (OSM) to a 9.6 by 9.6 m neck.
  Heading 266: the tower's faces (OSM), the front on the Promenade to the west. Lattice and mast tiers stylised.
- Forth Bridge (the straight run of ways 4074164 and 312411250; Fowler and Baker, 1890): drawn from W. Westhofen, "The Forth
  Bridge" (Engineering, 28 February 1890, text and plate III), and checked against the piers mapped in OpenStreetMap, which agree
  within 3 m (#1705). Main spans of 1,710 ft (521 m) are between the columns of two towers, not their middles, which are 582.9 m
  apart: two arms of 680 ft and a suspended girder of 350 ft. The columns of a tower stand 145 ft apart along the bridge
  (Inchgarvie 260 ft) on round piers 155 and 270 ft apart along it and 120 ft across, 55 ft wide at low water and 49 ft at the top,
  18 ft above high water. Towers 361 ft and rails 157 ft above high water, 151 ft of headway. The cantilever end piers are
  5,349.5 ft apart; from them girder viaducts of 168 ft spans (173 ft at both ends), ten in the south and five in the north, and
  four and three masonry arches: 8,295 ft 10 in in all. High water is taken at 3 m above the sea (estimate). The junctions of the
  cantilevers are scaled from plate III; lattice members are drawn solid and only the main bracing is drawn. Heading 345 degrees,
  from South Queensferry to Fife. Symmetric across the track. Carries a double-track railway (gauge 1435, not electrified,
  50 mph = 80 km/h per OSM).
- Humber Bridge (way 3996808, the carriageway, and the outline way 353065606; 1981): 2,220 m, main span 1,410 m, towers 155.5 m
  (Wikipedia) at 580 m south and 830 m north of the middle, which are the OSM outline's tower footprints (1,411 m apart); the side
  spans (530 m south, 280 m north) check against the total; the deck 28.5 m wide and the 30 m clearance above high water (from
  memory, so approximate); four lanes at 50 mph. OSM (way 3996808, read 8 December 2026): the A15, highway=trunk,
  expressway=yes, a dual carriageway of two lanes each way at 50 mph, no cycles on the carriageway: the deck is the
  expressway preset (core.expressway, two lanes each way round a median) at 80 km/h. Heading 357.1, +Z to Hessle. The anchorages' size, the cable sag and the
  hanger spacing (18 m) are estimates.
- Stonehenge (OSM ways with historic=stone, 58 of them, and way 37118074): each stone is its mapped outline, the circle centred on the
  least-squares fit of the 26 mapped stones of the sarsen ring (radius 15.5 m; Wikipedia: about 30 m across), heading 50.6 degrees: the
  bearing from that centre to the Heel Stone, the monument's axis towards the midsummer sunrise. Sarsens 4.11 m, lintels to 4.9 m,
  trilithons 6 to 7.3 m with the tallest at the south-west, bluestones 2 m (Wikipedia). Which stones are bluestones or trilithon
  uprights is from their distance and size, the Heel Stone's 4.7 m and the Station Stones' 1.2 m are from memory or estimates, outlines
  of upright stones are shrunk to 2.8 m, and the lintels (about seven on the west of the ring) are stylised, not a survey.
- Thames Barrier (OSM ways 4970572 to 4970600 for the nine piers and its ten gate lines; opened 1984): 520 m across, nine piers
  between a 61 m navigable span (four of them), two of about 30 m and four smaller (Wikipedia; the OSM gate lines measure 61 m,
  about 31 and about 33 m). The piers are the OSM outlines' rectangles (36 to 65 m long with the flow, 9 to 12 m wide); their
  foundations at -10 m, platforms at +7 m and the 18 m stainless steel shells are estimates. The gates are shown open, lowered into
  the river bed, so only piers and shells stand. The control building on the south bank (way 1105789079) is not drawn.
  Heading 174.6 degrees along the line from the north bank to the south.
- Emley Moor (way 476925020, Arqiva Tower; 1969 to 1971): 330 m (1,084 ft; Wikipedia also gives 319 m), a 275 m concrete tower and a
  55 m mast, the tower room at 274 m; the 17.6 m base is the OSM outline's, the taper and the head are estimates. [broadcast]:
  Wikipedia's tables (seven digital TV multiplexes at up to 174 kW, FM 106.2 MHz at 2.35 kW, four DAB multiplexes at 5 to 10 kW);
  the ranges are design values and no mobile service was verified, so none is declared.

Not verified: any elevation or foundation data (as for Tower Bridge), the exact axes of the Palace beyond its outline,
and every figure marked estimate above.

What the sources do not give (the towers' plan, the chains' depth, the lamp
spacing) is drawn in the usual stylised way, true to scale. Original work, MIT
like the rest of the repository; no real drawings were copied. Writes
Assets/StreamingAssets/Packages/core.landmarks-uk/ the same way as
europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
import release_hold  # noqa: E402
import generic_landmarks  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-uk"
PACK = dict(
    name="United Kingdom landmarks",
    description="Unique landmarks of the United Kingdom at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the United Kingdom, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Extra tables per asset id: lights, the movable span, animation.
LIGHTS = {}
EXTRA = {}


def landmark(id, name, description, real_name, location, structure=None, jobs=0, basement_levels=0, depth_m=8.0,
             broadcast=None, storeys=1):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, structure=structure, broadcast=broadcast))
        return fn
    return wrap


# =============================================================================
# Tower Bridge
# =============================================================================

HW = 3.3                    # high water above the sea
CLOSED = 8.6                # headroom under the bascules, shut, above high water
OPEN = 42.5                 # headroom under the walkways, above high water
LEAF_DEPTH = 1.6            # the bascules' depth at the tips
ROAD = HW + CLOSED + LEAF_DEPTH   # the road's surface, 13.5 m above the sea
OPENING = 61.0              # clear between the piers, 200 ft
PIER = 21.3                 # each pier along the road, 70 ft
PIER_HALF = 28.2            # and half its length across the bridge, 185 ft with its cutwaters
TOWER = 10.5                # each tower along the road
SIDE = 82.3                 # each side span, 270 ft from the pier to the abutment
HALF = 143.25               # the abutments' outer faces from the middle, 940 ft apart
DECK_HALF = 9.0             # the deck's half width: two lanes and footways
TOWER_TOP = HW + 65.0       # the pinnacles
LEAF_ANGLE = 86.0

FACE = OPENING / 2          # the piers' inner faces
HINGE = FACE + 2.8          # the bascules' hinges, inside them
HINGE_DOWN = 1.3            # and under the road, so that a raised leaf stays below the walkways
TOWER_C = FACE + PIER / 2   # the piers' and towers' centre lines
OUTER = FACE + PIER         # the piers' outer faces
SHORE = OUTER + SIDE        # the abutments' inner faces

STONE = "render_cream"
STEEL = "blue_paint"
WHITE = "paint_white"
ROADWAY = "concrete_dark"


def num2(v):
    return num(round(v, 2))


def gothic_tower(m, zc):
    """A main tower on its pier: four corner turrets with pyramid caps, the body
    between them above the road's archway, a steep roof."""
    # The pier: a long block across the river with pointed cutwaters up and down stream.
    pier_half_x, pier_half_z, point = PIER_HALF, PIER / 2, 9.0
    m.box(STONE, -pier_half_x + point, pier_half_x - point, -8.0, HW + 1.2, zc - pier_half_z, zc + pier_half_z)
    for side in (-1, 1):
        x0 = side * (pier_half_x - point)
        tip = side * pier_half_x
        pts = [(x0, -8.0, zc - pier_half_z), (x0, -8.0, zc + pier_half_z), (tip, -8.0, zc),
               (x0, HW + 1.2, zc - pier_half_z), (x0, HW + 1.2, zc + pier_half_z), (tip, HW + 1.2, zc)]
        m.solid(STONE, pts, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])

    base = HW + 1.2
    # The masonry that carries the road over the pier, open towards the river where the leaf's tail swings down.
    s, wall = (1 if zc > 0 else -1), DECK_HALF + 2.0
    m.box(STONE, -wall, wall, base, ROAD - 0.35, *sorted((s * (HINGE + 0.05), s * OUTER)))
    for sx in (-1, 1):
        m.box(STONE, *sorted((sx * (DECK_HALF + 0.3), sx * wall)), base, ROAD, *sorted((s * FACE, s * (HINGE + 0.05))))
    turret = 3.0
    tx = DECK_HALF + 0.75                       # turrets beside the road
    tz = TOWER / 2 - 0.25                       # at the tower's corners
    body_top = TOWER_TOP - 14.0
    for sx in (-1, 1):
        for sz in (-1, 1):
            cx, cz = sx * tx, zc + sz * tz
            m.cbox(STONE, cx, cz, turret, turret, base, body_top + 4.0)
            m.frustum(STONE, cx, cz, turret * 0.55, 0.2, body_top + 4.0, TOWER_TOP, seg=4)
            # Slit windows up each turret's river face.
            face = cx + sx * turret / 2
            for k in range(6):
                y = ROAD + 6.0 + k * 6.0
                m.box("window", min(face, face + sx * 0.06), max(face, face + sx * 0.06), y, y + 2.6, cz - 0.5, cz + 0.5)
    # The walls between the turrets on the river sides, down to the pier.
    for sx in (-1, 1):
        m.box(STONE, *sorted((sx * tx, sx * (tx + turret / 2 - 0.3))), base, body_top, zc - tz, zc + tz)
    # The body over the archway, and its roof.
    arch_top = ROAD + 7.5
    m.box(STONE, -tx, tx, arch_top, body_top, zc - TOWER / 2 + 0.5, zc + TOWER / 2 - 0.5)
    m.frustum("slate", 0.0, zc, tx * 0.9, 1.0, body_top, body_top + 9.0, seg=4, rz0=(TOWER / 2) * 0.9, rz1=0.8)
    # The archway's pointed head over the road, both faces.
    for sz in (-1, 1):
        z = zc + sz * (TOWER / 2 - 0.3)
        m.solid(STONE, [(-7.5, arch_top, z - 0.3), (7.5, arch_top, z - 0.3), (0.0, arch_top - 3.0, z - 0.3),
                        (-7.5, arch_top, z + 0.3), (7.5, arch_top, z + 0.3), (0.0, arch_top - 3.0, z + 0.3)],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The fixed deck over the pier, through the tower.
    deck(m, *sorted((s * HINGE, s * OUTER)), girders=False)


def deck(m, z0, z1, girders=True):
    """The road and footways between z0 and z1, on blue girders."""
    m.box(ROADWAY, -DECK_HALF + 2.5, DECK_HALF - 2.5, ROAD - 0.35, ROAD, z0, z1)
    m.box("concrete_light", -DECK_HALF, -DECK_HALF + 2.5, ROAD - 0.35, ROAD + 0.15, z0, z1)
    m.box("concrete_light", DECK_HALF - 2.5, DECK_HALF, ROAD - 0.35, ROAD + 0.15, z0, z1)
    if girders:
        for x in (-DECK_HALF + 0.4, -3.0, 3.0, DECK_HALF - 0.4):
            m.box(STEEL, x - 0.3, x + 0.3, ROAD - LEAF_DEPTH, ROAD - 0.35, z0, z1)


def parapet(m, z0, z1):
    for s in (-1, 1):
        x = s * (DECK_HALF - 0.1)
        m.box(STEEL, x - 0.1, x + 0.1, ROAD + 1.0, ROAD + 1.15, z0, z1)
        n = max(1, int(abs(z1 - z0) / 2.5))
        for k in range(n + 1):
            z = z0 + (z1 - z0) * k / n
            m.box(STEEL, x - 0.08, x + 0.08, ROAD + 0.15, ROAD + 1.0, z - 0.08, z + 0.08)


def lattice_girder(m, a0, a1, b0, b1, panels, chord=0.35, web=0.15, mat=STEEL, web_mat=WHITE):
    """A lattice girder between a bottom chord a0-a1 and a top chord b0-b1 (points), Warren webbing."""
    def lerp(p, q, t):
        return tuple(p[i] + (q[i] - p[i]) * t for i in range(3))
    m.beam(mat, a0, a1, chord)
    m.beam(mat, b0, b1, chord)
    for k in range(panels):
        t0, t1 = k / panels, (k + 1) / panels
        lo0, lo1, hi0, hi1 = lerp(a0, a1, t0), lerp(a0, a1, t1), lerp(b0, b1, t0), lerp(b0, b1, t1)
        m.beam(web_mat, lo0, hi1 if k % 2 == 0 else hi0, web)
        m.beam(web_mat, lo0 if k % 2 == 0 else lo1, hi1, web)
        m.beam(mat, lo0, hi0, web)


def walkways(m):
    """The two high-level walkways between the towers' upper storeys: lattice girders, floor and roof."""
    under = HW + OPEN
    depth = 3.4
    end = TOWER_C - TOWER / 2
    for s in (-1, 1):
        for x in (s * 5.0, s * 8.0):
            lattice_girder(m, (x, under, -end), (x, under, end), (x, under + depth, -end), (x, under + depth, end), 24)
        lo, hi = min(s * 5.0, s * 8.0), max(s * 5.0, s * 8.0)
        m.box(STEEL, lo, hi, under - 0.3, under, -end, end)
        m.box("glass", lo + 0.2, hi - 0.2, under + depth - 0.05, under + depth + 0.05, -end, end)
    # The ties across between the walkways at the towers.
    for z in (-end + 1.0, end - 1.0):
        m.box(STEEL, -8.0, 8.0, under + depth - 0.6, under + depth, z - 0.4, z + 0.4)


def chain_y(u):
    """The side spans' chain, from high on the main tower (u = 0) down to the shore tower (u = 1), sagging."""
    top, low, sag = HW + 40.0, ROAD + 9.0, 7.0
    return top + (low - top) * u - sag * 4 * u * (1 - u)


def side_span(m, s):
    """One side span (s = -1 north, +1 south): its deck, the curved lattice chains, hangers, lamps."""
    z0, z1 = s * OUTER, s * SHORE
    deck(m, min(z0, z1), max(z0, z1))
    parapet(m, min(z0, z1), max(z0, z1))
    z0, n = s * (TOWER_C + TOWER / 2), 18               # the chains start at the tower, 5.4 m inside the pier's face
    for x in (-(DECK_HALF + 0.4), DECK_HALF + 0.4):
        pts = [(x, chain_y(k / n), z0 + (z1 - z0) * k / n) for k in range(n + 1)]
        for k in range(n):
            a, b = pts[k], pts[k + 1]
            lattice_girder(m, (a[0], a[1] - 2.2, a[2]), (b[0], b[1] - 2.2, b[2]), a, b, 1, chord=0.4, web=0.16)
        # Hangers from the chain down to the deck's edge.
        for k in range(1, n):
            p = pts[k]
            if p[1] - 2.2 > ROAD + 1.0:
                m.beam(WHITE, (p[0], p[1] - 2.2, p[2]), (p[0], ROAD, p[2]), 0.12)
    for k in range(5):
        z = z0 + (z1 - z0) * (k + 0.5) / 5
        lamp(m, -(DECK_HALF - 0.4), z)
        lamp(m, DECK_HALF - 0.4, z)


def lamp(m, x, z):
    m.box(STEEL, x - 0.1, x + 0.1, ROAD + 0.15, ROAD + 4.4, z - 0.1, z + 0.1)
    m.box("light_warm", x - 0.25, x + 0.25, ROAD + 4.4, ROAD + 4.9, z - 0.25, z + 0.25)
    LIGHTS.setdefault("tower-bridge", []).append(("warm", round(x, 2) + 0.0, round(ROAD + 4.65, 2), round(z, 2) + 0.0))


def shore_tower(m, s):
    """The small tower on each abutment where the chains come down."""
    z0, z1 = s * SHORE, s * HALF
    zc = (z0 + z1) / 2
    for x in (-(DECK_HALF + 2.0), DECK_HALF + 2.0):
        m.cbox(STONE, x, zc, 4.0, HALF - SHORE, -2.0, ROAD + 14.0)
        m.frustum("slate", x, zc, 2.4, 0.2, ROAD + 14.0, ROAD + 19.0, seg=4, rz0=5.0, rz1=0.3)
    deck(m, min(z0, z1), max(z0, z1), girders=False)
    m.box(STONE, -DECK_HALF, DECK_HALF, -2.0, ROAD - 0.35, min(z0, z1), max(z0, z1))
    for x in (-(DECK_HALF - 0.4), DECK_HALF - 0.4):
        lamp(m, x, zc)


def leaf(m, toward):
    """One bascule leaf, drawn about its hinge (the node's origin, inside the pier's face and under the road),
    reaching `toward` (+1 along +Z, -1 along -Z) to the middle, its counterweighted tail behind it."""
    reach, up = HINGE - 0.05, HINGE_DOWN
    z0, z1 = sorted((0.0, toward * reach))
    m.box(ROADWAY, -DECK_HALF + 2.5, DECK_HALF - 2.5, up - 0.35, up, z0, z1)
    m.box("concrete_light", -DECK_HALF, -DECK_HALF + 2.5, up - 0.35, up + 0.15, z0, z1)
    m.box("concrete_light", DECK_HALF - 2.5, DECK_HALF, up - 0.35, up + 0.15, z0, z1)
    # Four main girders, deeper at the hinge (2.5 m) than at the tip.
    for x in (-DECK_HALF + 0.4, -3.0, 3.0, DECK_HALF - 0.4):
        hinge, tip = (0.0, toward * reach)
        top, low, end = up - 0.35, up - 2.5, up - LEAF_DEPTH
        pts = [(x - 0.3, top, hinge), (x + 0.3, top, hinge), (x + 0.3, top, tip), (x - 0.3, top, tip),
               (x - 0.3, low, hinge), (x + 0.3, low, hinge), (x + 0.3, end, tip), (x - 0.3, end, tip)]
        m.solid(STEEL, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # The parapets, rising with it.
    for s in (-1, 1):
        x = s * (DECK_HALF - 0.1)
        m.box(STEEL, x - 0.1, x + 0.1, up + 1.0, up + 1.15, z0, z1)
        for k in range(14):
            z = toward * reach * k / 13
            m.box(STEEL, x - 0.08, x + 0.08, up + 0.15, up + 1.0, z - 0.08, z + 0.08)
    # The tail and its counterweight, inside the pier's masonry; raised, they hang in the open chamber before it.
    t0, t1 = sorted((0.0, -toward * 7.6))
    m.box(STEEL, -DECK_HALF + 0.5, DECK_HALF - 0.5, up - 2.5, up - 0.4, t0, t1)
    w0, w1 = sorted((-toward * 4.6, -toward * 7.6))
    m.box("iron", -DECK_HALF + 1.0, DECK_HALF - 1.0, up - 3.9, up - 2.5, w0, w1)


@landmark(
    "tower-bridge", "Tower Bridge",
    "London's bascule and suspension bridge over the Thames by the Tower of London, opened in 1894: two Victorian Gothic "
    "towers 65 m high on piers in the river, their stone over a steel frame; between them two bascule leaves that rise "
    "to let ships through, under the high-level walkways 44 m above high water; side spans hung from curved lattice "
    "chains to the shore towers. The steelwork is painted blue and white. It carries two lanes at 20 mph and footways.",
    "Tower Bridge",
    dict(latitude=51.5055166, longitude=-0.0753637, heading_deg=202.8, elevation_m=0.0, osm="way/378541210"),
    structure=dict(road_speed_kmh=32, datum="sea"),
    jobs=40,
)
def tower_bridge(m):
    for s in (-1, 1):
        gothic_tower(m, s * TOWER_C)
        side_span(m, s)
        shore_tower(m, s)
    walkways(m)
    # The two bascules, each a moving part about its hinge (docs/ASSETS.md, "Moving parts"; #39).
    leaf(m.child("bascule+z", (0.0, ROAD - HINGE_DOWN, -HINGE)), +1)
    leaf(m.child("bascule-z", (0.0, ROAD - HINGE_DOWN, HINGE)), -1)


EXTRA["tower-bridge"] = "\n".join([
    "[movable]",
    'kind = "bascule"',
    f"span_m = {num(2 * HINGE)}",       # the road that moves: 61 m clear between the piers and 2.8 m over each
    f"width_m = {num(2 * DECK_HALF)}",
    f"closed_clearance_m = {num(CLOSED)}",
    f"open_clearance_m = {num(OPEN)}",
    f"motion = {num(LEAF_ANGLE)}",
    "warning_s = 120",
    "raise_s = 90",
    "lower_s = 90",
    f"centre = [0.0, {num(ROAD)}, 0.0]",
    "",
    "[animation]",
    'parts = ["bascule+z:bridge", "bascule-z:bridge"]',
    'degradation = ["ageing"]',
    "",
    # Its tourism role (#418), beside the road it carries ([structure]): the
    # Tower Bridge Exhibition (the towers, the glass-floored high-level
    # walkways, the Victorian engine rooms), open every day 09:30 to 18:00,
    # about 800,000 visitors a year; a ticket of about 16 euros (GBP 13.40).
    # Its draw is the landmark guess from its size ("auto").
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 3000",
    "open = 9.5",
    "close = 18",
    'days = "daily"',
    "ticket = 16",
    "stay = 90",
    "outdoor = false",
    "",
    # The exhibition's gift shop, in the south tower (#418: a business inside,
    # let by the City of London's Bridge House Estates, a municipal owner).
    "[commerce]",
    'kinds = ["shop"]',
    "floor_area_m2 = [120]",
    'owner = "municipal"',
    "",
])

# What keeps clear of it (#571, [clearance]): the two river piers, the towers
# on them and the two shore towers are solid; under the deck (its underside at
# the bascules' closed headroom above high water) a quay building may stand
# with the building clearance, and a bridge over it keeps clear of the
# high-level walkways (the deck's depth reaches over them).
UNDERSIDE = HW + CLOSED
EXTRA["tower-bridge"] += "\n".join([
    "[clearance]",
    "solids = [" + ", ".join(
        f"[0.0, {num2(s * TOWER_C)}, {num(PIER_HALF)}, {num2(PIER / 2)}, {num(HW + 1.2)}]" for s in (-1, 1)) + ", " + ", ".join(
        f"[0.0, {num2(s * TOWER_C)}, {num(DECK_HALF + 2.3)}, {num(TOWER / 2 + 1.3)}, {num(TOWER_TOP)}]" for s in (-1, 1)) + ", " + ", ".join(
        f"[0.0, {num2(s * (SHORE + HALF) / 2)}, {num(DECK_HALF + 4.0)}, {num2((HALF - SHORE) / 2)}, {num(ROAD + 14.0)}]" for s in (-1, 1)) + "]",
    f"deck = [[{num(-HALF)}, {num(UNDERSIDE)}], [{num(HALF)}, {num(UNDERSIDE)}]]",
    f"deck_half_width_m = {num(DECK_HALF)}",
    "deck_x = 0.0",
    f"deck_depth_m = {num(HW + OPEN + 4.0 - UNDERSIDE)}",
    "",
])

# What it carries by itself (#591, [deck-*]): the road, a lane each way at 20 mph
# ([structure]) with its footways, from one abutment to the other at the road's level.
# The high-level walkways are reached only by the towers' lifts and stairs (the
# exhibition), so they join no path network and are not declared.
EXTRA["tower-bridge"] += "\n".join([
    "",
    "[deck-road]",
    'network = "road"',
    'preset = "core.local-street"',
    f"line = [[0.0, {num(ROAD)}, {num(-HALF)}], [0.0, {num(ROAD)}, {num(HALF)}]]",
    "",
])


# =============================================================================
# Landmarks added after Tower Bridge (docs/LANDMARKS.md 73, 84, 85, 63, 21, 28...)
# =============================================================================
#
# Each is drawn in real-world axes about the OSM object's point (+Z the heading,
# +X a right angle clockwise from it), mirrored for the game's negated glTF X by
# to_game_axes, and then moved so that the middle of its bounds is on its origin
# (the game wants that of every model); its [location] is the OSM point moved by
# the same offset (origin_at), as landmarks_spain.py does.

SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes


# Not landmark_kit's beacon (a 1 m box standing on y, its light 0.5 m up): this one is a 0.8 m box
# centred on y with its light at y, and is kept so the UK's models and lights stay as they are.
def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red lamp in the model and its [lights] beacon (real axes)."""
    m.cbox("beacon_red", x, z, 0.8, 0.8, y - 0.4, y + 0.4)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def area2(ring):
    return sum(ring[i][0] * ring[(i + 1) % len(ring)][1] - ring[(i + 1) % len(ring)][0] * ring[i][1] for i in range(len(ring)))


def ear_clip(ring):
    """Triangles (point triples) of a simple polygon, counter-clockwise ones."""
    pts = list(ring) if area2(ring) > 0 else list(reversed(ring))
    tris = []

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    def inside(p, a, b, c):
        return cross(a, b, p) >= -1e-9 and cross(b, c, p) >= -1e-9 and cross(c, a, p) >= -1e-9

    guard = 0
    while len(pts) > 3 and guard < 10000:
        guard += 1
        for i in range(len(pts)):
            a, b, c = pts[i - 1], pts[i], pts[(i + 1) % len(pts)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(inside(p, a, b, c) for p in pts if p not in (a, b, c)):
                continue
            tris.append((a, b, c))
            del pts[i]
            break
        else:
            break
    if len(pts) == 3:
        tris.append(tuple(pts))
    return tris


def face_out(m, mat, pts, out):
    """A planar face turned to the side `out` (a vector) points to."""
    c = tuple(sum(p[i] for p in pts) / len(pts) - out[i] for i in range(3))
    m.face(mat, pts, c)


def ring_prism(m, mat, ring, y0, y1, roof=None, bottom=False):
    """A simple (maybe concave) polygon ring of (x, z) points from y0 to y1; its top is `roof` (default `mat`)."""
    ring = list(ring) if area2(ring) > 0 else list(reversed(ring))
    n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        dx, dz = b[0] - a[0], b[1] - a[1]
        if math.hypot(dx, dz) < 1e-6:
            continue
        face_out(m, mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], (dz, 0.0, -dx))
    for a, b, c in ear_clip(ring):
        face_out(m, roof or mat, [(a[0], y1, a[1]), (b[0], y1, b[1]), (c[0], y1, c[1])], (0.0, 1.0, 0.0))
        if bottom:
            face_out(m, mat, [(a[0], y0, a[1]), (b[0], y0, b[1]), (c[0], y0, c[1])], (0.0, -1.0, 0.0))


def scale_ring(ring, s, cx=0.0, cz=0.0):
    return [(cx + (x - cx) * s, cz + (z - cz) * s) for x, z in ring]


def loft(m, mat, lower, upper, y0, y1, cap=True):
    """The sides between two rings of equal length (x, z) at y0 and y1 (convex rings, same winding)."""
    n = len(lower)
    cx = sum(p[0] for p in lower) / n
    cz = sum(p[1] for p in lower) / n
    for i in range(n):
        j = (i + 1) % n
        pts = [(lower[i][0], y0, lower[i][1]), (lower[j][0], y0, lower[j][1]), (upper[j][0], y1, upper[j][1]), (upper[i][0], y1, upper[i][1])]
        mx = (lower[i][0] + lower[j][0]) / 2 - cx
        mz = (lower[i][1] + lower[j][1]) / 2 - cz
        face_out(m, mat, pts, (mx, 0.0, mz))
    if cap:
        cu = (sum(p[0] for p in upper) / n, y1, sum(p[1] for p in upper) / n)
        m.face(mat, [(p[0], y1, p[1]) for p in upper], (cu[0], y1 - 1.0, cu[2]))


def local_xz(lat, lon, lat0, lon0, heading):
    """A point's (x, z) in the real-axes frame of an OSM origin and heading."""
    per_degree = math.pi / 180 * 6371000.0
    e = (lon - lon0) * per_degree * math.cos(math.radians(lat0))
    n = (lat - lat0) * per_degree
    h = math.radians(heading)
    return (e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h))


def rect_cells(inside, x0, x1, z0, z1, step):
    """Greedy rectangles covering the cells (of `step` metres) whose centres are `inside`: runs along z, joined across x."""
    nx, nz = int(round((x1 - x0) / step)), int(round((z1 - z0) / step))
    runs = {}
    for i in range(nx):
        j = 0
        while j < nz:
            if inside(x0 + (i + 0.5) * step, z0 + (j + 0.5) * step):
                k = j
                while k < nz and inside(x0 + (i + 0.5) * step, z0 + (k + 0.5) * step):
                    k += 1
                runs.setdefault((j, k), []).append(i)
                j = k
            else:
                j += 1
    out = []
    for (j, k), cols in sorted(runs.items()):
        start = prev = cols[0]
        for i in cols[1:] + [None]:
            if i is not None and i == prev + 1:
                prev = i
                continue
            out.append((x0 + start * step, x0 + (prev + 1) * step, z0 + j * step, z0 + k * step))
            if i is not None:
                start = prev = i
    return out


def point_in_ring(x, z, ring):
    c = False
    n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]
        if (a[1] > z) != (b[1] > z) and x < a[0] + (z - a[1]) * (b[0] - a[0]) / (b[1] - a[1]):
            c = not c
    return c


def revolve(m, mat_for, profile, seg, y_steps=None, cx=0.0, cz=0.0, twist=0.0):
    """A surface of revolution through (y, radius) profile points; mat_for(i, k) names the material of facet i of band k."""
    for k in range(len(profile) - 1):
        (ya, ra), (yb, rb) = profile[k], profile[k + 1]
        for i in range(seg):
            a0 = 2 * math.pi * (i + 0.5) / seg
            a1 = 2 * math.pi * (i + 1.5) / seg
            pts = [(cx + ra * math.cos(a0), ya, cz + ra * math.sin(a0)), (cx + ra * math.cos(a1), ya, cz + ra * math.sin(a1)),
                   (cx + rb * math.cos(a1), yb, cz + rb * math.sin(a1)), (cx + rb * math.cos(a0), yb, cz + rb * math.sin(a0))]
            am = (a0 + a1) / 2
            face_out(m, mat_for(i, k), pts, (math.cos(am), 0.0, math.sin(am)))
    ya, ra = profile[-1]
    if ra > 1e-6:
        m.face(mat_for(0, len(profile) - 1), [(cx + ra * math.cos(2 * math.pi * (i + 0.5) / seg), ya, cz + ra * math.sin(2 * math.pi * (i + 0.5) / seg)) for i in range(seg)],
               (cx, ya - 1.0, cz))


# =============================================================================
# Palace of Westminster and the Elizabeth Tower (docs/LANDMARKS.md 73)
# =============================================================================

PAL_ID = "palace-of-westminster"
PAL_OSM = (51.4993872, -0.1245662)      # the middle of the bounds of relation 1567699
PAL_HEADING = 97.0                      # the river front (east) faces 97: the palace's long axis is 7 degrees
PAL_BASE = 20.0                         # the main range's parapet above the ground (estimate)
STONE_P = "render_cream"                # Anston limestone, sand coloured
ROOF_P = "slate"
# The OSM outline (outer ring of relation 1567699 and its ten courtyards) and Westminster Hall (way 367642704),
# simplified to 1 m, in the real frame: x to the right of the heading (south), z forward (the river, east),
# metres from the relation's middle.
PAL_OUTER = [(-77.6, -44.4), (-73.1, -45.4), (-73.3, -48.3), (-85.7, -45.8), (-86.6, -40.9), (-85.3, -36.4), (-86.4, -35.7), (-85.2, -35.1), (-86.2, -30.7), (-84.8, -26.1), (-86.4, -26.2), (-87.4, -23.1), (-137.9, -23.2), (-138.0, -13.0), (-131.2, -11.9), (-132.2, 47.5), (-115.1, 46.3), (-102.7, 47.7), (-101.9, 36.1), (-43.1, 36.2), (-37.5, 37.3), (-36.1, 36.3), (-35.0, 37.5), (-31.1, 36.3), (-29.8, 37.3), (-29.2, 36.3), (26.8, 37.0), (27.4, 36.0), (38.0, 37.5), (39.8, 36.1), (41.1, 37.2), (41.7, 36.1), (105.0, 35.8), (105.4, 47.4), (114.3, 47.5), (114.9, 46.2), (135.0, 46.8), (135.1, 35.6), (133.7, 35.0), (133.5, -28.8), (131.4, -30.4), (116.4, -30.3), (115.7, -28.6), (113.1, -28.6), (112.0, -30.2), (113.6, -32.7), (113.6, -47.7), (112.2, -49.9), (67.6, -49.4), (64.5, -50.2), (64.5, -54.5), (58.5, -54.6), (55.2, -53.6), (56.1, -50.2), (52.1, -49.3), (11.3, -49.9), (8.9, -48.7), (7.4, -44.1), (11.3, -42.4), (12.1, -36.9), (20.4, -35.7), (20.4, -21.9), (12.4, -21.8), (12.4, -25.0), (7.0, -25.0), (-9.4, -24.2), (-9.5, -21.7), (-26.4, -21.6), (-26.7, -26.7), (-36.3, -25.9), (-36.6, -29.7), (-43.1, -29.1), (-43.3, -23.5), (-57.6, -23.4), (-58.9, -26.3), (-61.5, -26.3), (-62.8, -23.4), (-78.0, -23.4), (-78.0, -25.2), (-76.6, -25.3), (-77.1, -34.3), (-51.4, -36.0), (-51.6, -37.9), (-47.8, -38.1), (-48.2, -44.5), (-52.1, -44.3), (-52.2, -46.2)]
PAL_INNERS = [
    [(123.1, 32.6), (123.1, 37.6), (114.8, 37.6), (114.9, 32.5)],
    [(-114.0, 29.2), (-114.0, 35.6), (-120.2, 35.5), (-120.1, 29.1)],
    [(-88.8, -8.6), (-88.8, 21.4), (-122.8, 21.3), (-122.6, -8.7)],
    [(90.2, 5.3), (88.9, 5.3), (89.0, -2.9), (98.6, -1.9), (107.6, -3.0), (111.8, -1.5), (113.7, -3.1), (117.2, -3.1), (118.7, -1.0), (120.8, -1.0), (122.3, -3.1), (125.9, -3.1), (125.8, 21.3), (89.3, 21.1)],
    [(44.4, 13.4), (78.2, 13.4), (78.3, 0.6), (44.4, 0.5)],
    [(12.4, 10.7), (12.4, 0.3), (29.1, 0.2), (29.1, 10.7)],
    [(-26.5, 10.9), (-26.5, 0.1), (-9.3, 0.2), (-9.3, 11.0)],
    [(-41.7, 13.6), (-78.3, 13.3), (-78.3, 1.8), (-62.6, 2.0), (-61.4, 4.4), (-59.0, 4.4), (-57.6, 2.0), (-41.6, 2.0)],
    [(88.5, -18.6), (88.6, -33.6), (106.6, -33.6), (106.5, -18.7)],
    [(45.2, -22.3), (71.6, -22.0), (71.7, -33.6), (45.2, -33.5)],
]
PAL_HALL = [(-86.2, -52.8), (-87.0, -67.3), (-89.7, -67.1), (-90.1, -74.4), (-85.3, -74.7), (-83.3, -75.6), (-81.2, -72.6), (-8.7, -76.5), (-7.4, -52.2), (-79.9, -47.9), (-79.8, -46.1), (-88.5, -45.7), (-88.9, -52.7)]
PAL_ELIZABETH = (-145.0, -18.3)         # way 123557148, at the north end, 15 m square with its buttresses
PAL_VICTORIA = (123.8, -40.1)           # way 367642689, at the south-west corner, 25.8 m square
PAL_CENTRAL = (0.2, -10.8)              # the middle of the Commons and Lords chambers (ways 502435941 and 502435942)


def elizabeth_tower(m, cx, cz):
    """The clock tower: 12.2 m square, 96.3 m, the dials 54.9 m up, 6.9 m across."""
    w = 6.1
    m.box(STONE_P, cx - w - 0.6, cx + w + 0.6, 0.0, 6.0, cz - w - 0.6, cz + w + 0.6)               # the plinth
    m.box(STONE_P, cx - w, cx + w, 6.0, 47.0, cz - w, cz + w)                                       # the shaft
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("concrete_light", cx + sx * (w - 0.1), cz + sz * (w - 0.1), 2.0, 2.0, 6.0, 49.0)  # corner buttresses
    for y in (14.0, 22.0, 30.0, 38.0):                                                               # the shaft's windows, each face
        for sgn in (-1, 1):
            m.box("window", cx - 1.0, cx + 1.0, y, y + 3.2, cz + sgn * (w + 0.05) - 0.05, cz + sgn * (w + 0.05) + 0.05)
            m.box("window", cx + sgn * (w + 0.05) - 0.05, cx + sgn * (w + 0.05) + 0.05, y, y + 3.2, cz - 1.0, cz + 1.0)
    m.box(STONE_P, cx - w - 0.9, cx + w + 0.9, 47.0, 62.5, cz - w - 0.9, cz + w + 0.9)               # the clock stage
    for sgn in (-1, 1):                                                                                # the four dials
        for axis in (0, 1):
            if axis == 0:
                c0, c1 = (cx, 54.9, cz + sgn * (w + 1.0)), (cx, 54.9, cz + sgn * (w + 1.25))
            else:
                c0, c1 = (cx + sgn * (w + 1.0), 54.9, cz), (cx + sgn * (w + 1.25), 54.9, cz)
            m.tube("yellow_paint", c0, c1, 3.9, 3.9, seg=16)
            m.tube("trim_white", c0, (c1[0] + (c1[0] - c0[0]), c1[1], c1[2] + (c1[2] - c0[2])), 3.45, 3.45, seg=16)
            # the hands: two thin dark bars
            if axis == 0:
                m.box("iron", cx - 0.12, cx + 0.12, 54.9, 58.2, cz + sgn * (w + 1.6) - 0.05, cz + sgn * (w + 1.6) + 0.05)
                m.box("iron", cx, cx + 2.0, 54.7, 54.95, cz + sgn * (w + 1.6) - 0.05, cz + sgn * (w + 1.6) + 0.05)
            else:
                m.box("iron", cx + sgn * (w + 1.6) - 0.05, cx + sgn * (w + 1.6) + 0.05, 54.9, 58.2, cz - 0.12, cz + 0.12)
                m.box("iron", cx + sgn * (w + 1.6) - 0.05, cx + sgn * (w + 1.6) + 0.05, 54.7, 54.95, cz, cz + 2.0)
    m.box("concrete_light", cx - w - 1.1, cx + w + 1.1, 62.5, 64.0, cz - w - 1.1, cz + w + 1.1)       # the cornice
    m.box(STONE_P, cx - w, cx + w, 64.0, 74.0, cz - w, cz + w)                                       # the belfry
    for sgn in (-1, 1):
        m.box("iron", cx - 2.6, cx + 2.6, 66.0, 72.0, cz + sgn * (w + 0.05) - 0.05, cz + sgn * (w + 0.05) + 0.05)
        m.box("iron", cx + sgn * (w + 0.05) - 0.05, cx + sgn * (w + 0.05) + 0.05, 66.0, 72.0, cz - 2.6, cz + 2.6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("concrete_light", cx + sx * (w - 0.1), cz + sz * (w - 0.1), 1.8, 1.8, 64.0, 74.0)
            m.frustum("concrete_light", cx + sx * (w - 0.1), cz + sz * (w - 0.1), 1.2, 0.1, 74.0, 79.0, seg=4)   # the corner pinnacles
    m.frustum(ROOF_P, cx, cz, w * 1.42, 0.7, 74.0, 90.0, seg=4)                                      # the spire
    m.frustum(ROOF_P, cx, cz, w * 1.42 + 0.01, w * 1.38, 74.0, 76.0, seg=4)
    m.beam("yellow_paint", (cx, 89.5, cz), (cx, 96.3, cz), 0.6)                                       # the finial


def victoria_tower(m, cx, cz):
    """The south tower: 25.8 m square (OSM), 98.5 m, with turrets at the corners and a flagstaff."""
    w = 12.9
    m.box(STONE_P, cx - w, cx + w, 0.0, 66.0, cz - w, cz + w)
    for y in (24.0, 36.0, 48.0, 58.0):
        for sgn in (-1, 1):
            m.box("window", cx - 2.0, cx + 2.0, y, y + 4.0, cz + sgn * (w + 0.05) - 0.05, cz + sgn * (w + 0.05) + 0.05)
            m.box("window", cx + sgn * (w + 0.05) - 0.05, cx + sgn * (w + 0.05) + 0.05, y, y + 4.0, cz - 2.0, cz + 2.0)
    m.box("door", cx - 4.0, cx + 4.0, 0.0, 14.0, cz - w - 0.1, cz - w + 0.1)                          # the Royal Entrance arch, west
    m.box("concrete_light", cx - w - 0.4, cx + w + 0.4, 66.0, 68.0, cz - w - 0.4, cz + w + 0.4)
    m.box(STONE_P, cx - w + 1.5, cx + w - 1.5, 68.0, 84.0, cz - w + 1.5, cz + w - 1.5)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox(STONE_P, cx + sx * (w - 1.2), cz + sz * (w - 1.2), 3.2, 3.2, 66.0, 86.0)
            m.frustum("concrete_light", cx + sx * (w - 1.2), cz + sz * (w - 1.2), 2.4, 0.1, 86.0, 92.0, seg=4)
    m.frustum(ROOF_P, cx, cz, (w - 3.0) * 1.42, 3.0, 84.0, 92.0, seg=4)
    m.beam("steel", (cx, 92.0, cz), (cx, 98.5, cz), 0.5)


def central_tower(m, cx, cz):
    m.frustum(STONE_P, cx, cz, 8.5, 8.0, PAL_BASE, 58.0, seg=8)
    for k in range(4):
        y = 30.0 + 7.0 * k
        m.frustum("window", cx, cz, 8.3, 8.2, y, y + 3.0, seg=8)
    m.frustum("concrete_light", cx, cz, 8.8, 8.8, 58.0, 59.5, seg=8)
    m.frustum(ROOF_P, cx, cz, 6.8, 0.5, 59.5, 91.0, seg=8)


def palace_real(m):
    outer = PAL_OUTER
    # The main range, from a grid over the outline less its courtyards (2.5 m cells), flat slate roofs behind the parapets.
    def inside(x, z):
        return point_in_ring(x, z, outer) and not any(point_in_ring(x, z, r) for r in PAL_INNERS)
    for x0, x1, z0, z1 in rect_cells(inside, -140.0, 137.5, -57.5, 50.0, 2.5):
        m.box(STONE_P, x0, x1, 0.0, PAL_BASE, z0, z1)
    # Paving in the courtyards.
    for r in PAL_INNERS:
        ring_prism(m, "paving", r, 0.0, 0.15)
    # Window bands on the straight faces of the outline, two levels (outward normal: (dz, -dx) of a counter-clockwise ring).
    sign = 1.0 if area2(outer) > 0 else -1.0
    n = len(outer)
    for i in range(n):
        a, b = outer[i], outer[(i + 1) % n]
        dx, dz = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dz)
        if length < 9.0:
            continue
        nx, nz = sign * dz / length, -sign * dx / length
        if abs(nz) > 0.9:                  # a face looking along Z
            zz = (a[1] + b[1]) / 2
            lo, hi = sorted((a[0], b[0]))
            for y in (5.5, 12.0):
                m.box("window", lo + 1.0, hi - 1.0, y, y + 4.0, min(zz, zz + nz * 0.1), max(zz, zz + nz * 0.1))
        elif abs(nx) > 0.9:                # a face looking along X
            xx = (a[0] + b[0]) / 2
            lo, hi = sorted((a[1], b[1]))
            for y in (5.5, 12.0):
                m.box("window", min(xx, xx + nx * 0.1), max(xx, xx + nx * 0.1), y, y + 4.0, lo + 1.0, hi - 1.0)
    # Westminster Hall: the walls from its OSM outline, the high roof of its hammerbeam hall.
    ring_prism(m, STONE_P, PAL_HALL, 0.0, 19.0, roof=ROOF_P)
    m.gable_roof(ROOF_P, -89.0, -7.2, -76.0, -52.0, 19.0, 8.0, along="x")
    elizabeth_tower(m, *PAL_ELIZABETH)
    victoria_tower(m, *PAL_VICTORIA)
    central_tower(m, *PAL_CENTRAL)
    # Pinnacled turrets along the river front (east, +Z) and the corners.
    for k in range(13):
        x = -124.0 + 20.0 * k
        m.cbox("concrete_light", x, 45.8, 2.2, 2.2, PAL_BASE, PAL_BASE + 5.0)
        m.frustum("concrete_light", x, 45.8, 1.6, 0.1, PAL_BASE + 5.0, PAL_BASE + 9.0, seg=4)
    beacon(PAL_ID, m, PAL_ELIZABETH[0], 96.0, PAL_ELIZABETH[1])


PAL_LAT, PAL_LON = origin_at(lambda m: (palace_real(m), finish(m, PAL_ID)), PAL_ID, PAL_OSM[0], PAL_OSM[1], PAL_HEADING)


@landmark(
    PAL_ID, "Palace of Westminster",
    "The Houses of Parliament on the Thames: Charles Barry and Augustus Pugin's Gothic Revival palace of 1840 to 1876 around "
    "the medieval Westminster Hall, 273 m along the river with its eleven courtyards, the Elizabeth Tower (Big Ben) of 96 m at "
    "the north end with the Great Clock's four dials, the 98.5 m Victoria Tower at the south-west corner and the 91 m central "
    "tower between the Commons and Lords chambers. Open to visitors on tours.",
    "Palace of Westminster",
    dict(latitude=PAL_LAT, longitude=PAL_LON, heading_deg=PAL_HEADING, osm="relation/1567699"),
    storeys=4, jobs=3000, depth_m=10.0)
def palace(m):
    palace_real(m)
    finish(m, PAL_ID)


# =============================================================================
# The Shard (docs/LANDMARKS.md 84)
# =============================================================================

SHARD_ID = "glass-spire-tower"      # was the-shard (generic since #917, see generic_landmarks.py)
SHARD_OSM = (51.5044684, -0.0865226)    # way 226737912 (the tower's part), the middle of its bounds
SHARD_H = 309.6                         # to the tip of the spire (Wikipedia; CTBUH gives 306 m to the highest occupied floor)
SHARD_GALLERY = 244.3                   # the View from The Shard's top level (the open-air deck), floor 72
# The OSM outline of the tower's footprint (way 226737912), metres east and north of its middle.
SHARD_PLAN = [(31.1, -4.9), (30.8, 1.9), (33.7, 8.6), (17.4, 23.1), (18.6, 26.3), (-1.0, 36.4), (-12.8, 26.1), (-24.6, 15.7),
              (-23.1, 12.9), (-28.1, 1.8), (-33.0, -9.3), (-33.7, -10.7), (-15.4, -22.9), (4.8, -36.4), (21.9, -25.5), (23.2, -24.1)]


def convex_hull(pts):
    pts = sorted(set(pts))
    if len(pts) < 3:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


def shard_real(m):
    base = convex_hull(SHARD_PLAN)           # counter-clockwise in (east, north)
    n = len(base)
    # The glass body: planes narrowing from the footprint to the top of the habitable floors, each stage a little more
    # than the last, broken by the three "fractures" where the shards' edges step in (the real tower's are open to the air).
    stages = [(0.0, 1.0), (62.0, 0.76), (124.0, 0.56), (186.0, 0.4), (SHARD_GALLERY, 0.26)]
    for (y0, s0), (y1, s1) in zip(stages, stages[1:]):
        lo, hi = scale_ring(base, s0), scale_ring(base, s1)
        # Alternate planes in two tones of glass, as the shards' facets catch the light differently.
        for i in range(n):
            j = (i + 1) % n
            quad = [(lo[i][0], y0, lo[i][1]), (lo[j][0], y0, lo[j][1]), (hi[j][0], y1, hi[j][1]), (hi[i][0], y1, hi[i][1])]
            out = ((lo[i][0] + lo[j][0]) / 2, 0.0, (lo[i][1] + lo[j][1]) / 2)
            face_out(m, "glass" if i % 3 else "zinc", quad, out)
        for i in range(n):
            m.beam("steel", (lo[i][0], y0, lo[i][1]), (hi[i][0], y1, hi[i][1]), 0.45)      # the corner mullions
        # The fractures: darker glazing between the stages, and floor lines every 14 m.
        loft(m, "window", scale_ring(base, s1 * 1.004), scale_ring(base, s1 * 1.004), y1 - 0.8, y1 + 0.8, cap=False)
        y = y0 + 14.0
        while y < y1 - 7.0:
            s = s0 + (s1 - s0) * (y - y0) / (y1 - y0) * 1.004
            loft(m, "window", scale_ring(base, s), scale_ring(base, s), y, y + 0.7, cap=False)
            y += 14.0
    # The five shards above the top deck: each its own sloping pyramid of edges, of different heights, round a steel mast.
    top = scale_ring(base, 0.26)
    k = len(top)
    tops = [262.0, 281.0, 292.0, 275.0, 268.0]
    cxs = sum(p[0] for p in top) / k
    czs = sum(p[1] for p in top) / k
    for g in range(5):
        a, b = g * k // 5, (g + 1) * k // 5
        apex = (cxs + (g - 2) * 0.9, tops[g], czs + ((g * 7) % 5 - 2) * 0.9)
        for i in range(a, b):
            p, q = top[i], top[(i + 1) % k]
            out = ((p[0] + q[0]) / 2 - cxs, 0.0, (p[1] + q[1]) / 2 - czs)
            face_out(m, "glass", [(p[0], SHARD_GALLERY, p[1]), (q[0], SHARD_GALLERY, q[1]), apex], out)
    m.tube("paint_silver", (cxs, 262.0, czs), (cxs, SHARD_H, czs), 1.4, 0.2, seg=6)      # the 66 m spire's mast, to the tip
    m.cbox("paint_silver", cxs, czs, 5.0, 5.0, SHARD_GALLERY - 1.0, SHARD_GALLERY + 0.3)
    # The open-air deck's rail on level 72, and the beacon at the tip.
    beacon(SHARD_ID, m, cxs, SHARD_H - 0.6, czs)


SHARD_LAT, SHARD_LON = origin_at(lambda m: (shard_real(m), finish(m, SHARD_ID)), SHARD_ID, SHARD_OSM[0], SHARD_OSM[1], 0.0)


@landmark(
    SHARD_ID, "Glass Spire Tower",
    "A glass spire tower of 95 floors (72 of them habitable) rising 309.6 m, its planes narrowing to five shards round a steel "
    "spire, with public galleries on floors 68 to 72, 244 m up. Drawn from its height and footprint only, in flat low-poly "
    "glass; no real facade is reproduced.",
    None,
    None,   # generic: stands for no real place (it was drawn from The Shard; its place was way/226737912)
    storeys=95, jobs=2500, depth_m=12.0)
def shard(m):
    shard_real(m)
    finish(m, SHARD_ID)


# =============================================================================
# 30 St Mary Axe, the Gherkin (docs/LANDMARKS.md 85)
# =============================================================================

GHERKIN_ID = "30-st-mary-axe"
GHERKIN_OSM = (51.5144752, -0.0803326)      # way 4959489, the middle of the bounds
GHERKIN_H = 180.0                           # Skanska, via Wikipedia (179.8 m to the tip)
GHERKIN_R = 28.08                           # the widest floor, 56.15 m across at level 17 (a student compilation, so approximate)


def gherkin_radius(y):
    """The radius at height y: about 24.5 m at the foot (estimate), widest 64 m up, then narrowing to the lens."""
    if y <= 64.0:
        return 24.5 + (GHERKIN_R - 24.5) * math.sin(math.pi / 2 * y / 64.0)
    t = (y - 64.0) / (GHERKIN_H - 64.0)
    return GHERKIN_R * math.sqrt(max(1.0 - 0.9 * t * t, 0.0))


def gherkin_real(m):
    ys = [0.0, 4.0] + [4.0 + 6.0 * k for k in range(1, 28)]
    ys = [y for y in ys if y < 168.0] + [168.0]
    profile = [(y, gherkin_radius(y)) for y in ys]
    # Six spiral bands of dark glazing wind up the tower between the glass of the light wells (one in four facets).
    revolve(m, lambda i, k: "window" if (i - k // 2) % 6 == 0 else "glass", profile, 36)
    # The lens: the glass cap, the only curved glass, 168 to 180 m.
    r0 = gherkin_radius(168.0)
    cap = [(168.0, r0), (172.0, r0 * 0.72), (176.0, r0 * 0.42), (GHERKIN_H - 1.0, r0 * 0.16)]
    revolve(m, lambda i, k: "glass", cap, 36)
    m.frustum("paint_silver", 0.0, 0.0, 0.6, 0.3, GHERKIN_H - 1.0, GHERKIN_H + 0.0, seg=6)
    # The plaza: a low podium ring and entrance canopy.
    m.frustum("concrete_light", 0.0, 0.0, 27.0, 27.0, 0.0, 0.5, seg=36)
    beacon(GHERKIN_ID, m, 0.0, GHERKIN_H + 0.2, 0.0)


GHERKIN_LAT, GHERKIN_LON = origin_at(lambda m: (gherkin_real(m), finish(m, GHERKIN_ID)), GHERKIN_ID, GHERKIN_OSM[0], GHERKIN_OSM[1], 0.0)


@landmark(
    GHERKIN_ID, "30 St Mary Axe (the Gherkin)",
    "The City of London's bullet-shaped office tower by Foster and Partners, built 2001 to 2004 for Swiss Re on the site of "
    "the Baltic Exchange: 180 m and 41 floors, round in plan and widest, about 56 m across, at level 17 and narrowing to a glass "
    "lens at the top, spiral glazing winding round its triangulated steel frame. Stylised from its published height and widest "
    "diameter and its OpenStreetMap footprint; the façade pattern is not reproduced.",
    "30 St Mary Axe",
    dict(latitude=GHERKIN_LAT, longitude=GHERKIN_LON, heading_deg=0.0, osm="way/4959489"),
    storeys=41, jobs=4000, depth_m=10.0)
def gherkin(m):
    gherkin_real(m)
    finish(m, GHERKIN_ID)


# =============================================================================
# St Paul's Cathedral (docs/LANDMARKS.md 63)
# =============================================================================

STP_ID = "st-pauls-cathedral"
STP_OSM = (51.5137849, -0.0984365)      # way 369161987 (the cathedral), the middle of its bounds
STP_HEADING = 264.0                     # the nave's axis, the west front facing 264 (the OSM walls of the nave run at 84/264)
STP_AXIS_X = -1.0                       # the axis in the model's frame (the outline is symmetric about it)
STP_CROSSING = -8.5                     # the crossing and the dome, along the axis (the transepts' middle)
STP_WALL = 22.0                         # the screen wall over the aisles (estimate)
STP_NAVE = 30.0                         # the nave and choir roofs (estimate; the vault is about 30 m)
STP_STONE = "concrete_light"            # Portland stone
# The OSM outline, simplified to 0.6 m, in the real frame (x to the right of the heading, z forward = west), metres
# from the middle of its bounds.
STP_PLAN = [(-23.6, 44.6), (-28.3, 45.2), (-28.3, 65.0), (-27.7, 65.0), (-28.3, 75.4), (-18.0, 74.7), (-18.0, 77.2),
    (16.1, 77.4), (16.1, 75.0), (26.3, 75.8), (26.3, 72.3), (25.7, 72.3), (26.1, 45.4), (25.5, 44.7), (18.8, 45.3),
    (18.0, 44.6), (17.6, 17.1), (24.1, 17.1), (24.7, 16.2), (24.1, 10.7), (24.8, 10.2), (35.3, 10.7), (35.9, 9.0),
    (36.8, 9.1), (36.1, 0.8), (36.9, 0.8), (37.0, -1.3), (40.9, -4.0), (42.3, -8.7), (41.3, -12.2), (37.0, -15.5),
    (37.0, -17.5), (36.2, -17.6), (37.0, -26.4), (35.3, -27.5), (24.5, -26.6), (23.8, -33.9), (18.1, -33.3), (17.4,
    -34.0), (17.5, -40.6), (18.4, -40.6), (18.4, -44.6), (17.7, -44.6), (18.2, -71.2), (16.6, -72.2), (9.0, -71.5),
    (4.9, -76.3), (5.3, -77.0), (2.3, -78.5), (-3.5, -77.9), (-3.9, -78.7), (-7.4, -76.8), (-7.1, -76.1), (-10.3,
    -71.4), (-14.3, -71.4), (-14.3, -72.1), (-20.1, -71.5), (-19.6, -33.9), (-20.3, -33.2), (-25.8, -33.8), (-26.5,
    -26.9), (-37.1, -27.5), (-38.6, -26.8), (-38.0, -18.0), (-38.9, -18.0), (-38.9, -16.0), (-42.7, -13.2), (-44.0,
    -10.4), (-43.1, -5.0), (-38.9, -1.7), (-38.9, 0.4), (-38.1, 0.4), (-38.4, 9.3), (-37.0, 9.9), (-37.0, 10.8),
    (-26.6, 9.9), (-25.9, 12.9), (-26.7, 12.9), (-26.6, 16.2), (-25.8, 17.0), (-20.5, 16.0), (-19.9, 16.8), (-19.7,
    33.7), (-20.3, 33.8), (-19.6, 44.5)]


def stp_column_ring(m, cx, cz, r, n, y0, y1, thick=0.55):
    for k in range(n):
        a = 2 * math.pi * k / n
        m.tube(STP_STONE, (cx + r * math.cos(a), y0, cz + r * math.sin(a)), (cx + r * math.cos(a), y1, cz + r * math.sin(a)), thick, thick, seg=5)


def stp_dome(m, cx, cz):
    """The dome over the crossing: the drum and its colonnade (the Stone Gallery at 53 m), the lead dome to the
    Golden Gallery at 85.4 m (34 m across, the outer shell), the lantern, ball and cross to 111 m."""
    m.frustum(STP_STONE, cx, cz, 22.0, 20.0, STP_NAVE, 36.0, seg=16)            # the base (an octagon in fact)
    stp_column_ring(m, cx, cz, 17.4, 32, 36.0, 49.5)                           # the colonnade of 32 columns
    m.frustum(STP_STONE, cx, cz, 18.6, 18.6, 49.5, 53.4, seg=32)               # the entablature and the Stone Gallery
    m.frustum(STP_STONE, cx, cz, 15.8, 15.2, 36.0, 62.0, seg=16)               # the drum behind it
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        m.frustum("window", cx + 15.5 * math.cos(a), cz + 15.5 * math.sin(a), 1.0, 1.0, 54.5, 60.0, seg=4)
    dome = [(62.0, 17.0), (65.0, 16.6), (69.0, 15.4), (73.0, 13.5), (77.0, 11.0), (81.0, 7.8), (85.4, 4.8)]
    revolve(m, lambda i, k: "zinc" if i % 2 else "slate", [(y, r) for y, r in dome], 16, cx=cx, cz=cz)
    m.frustum(STP_STONE, cx, cz, 5.6, 5.6, 85.4, 86.4, seg=16)                  # the Golden Gallery
    stp_column_ring(m, cx, cz, 4.2, 8, 86.4, 95.0, 0.5)                          # the lantern
    m.frustum(STP_STONE, cx, cz, 4.8, 3.6, 95.0, 97.5, seg=8)
    m.frustum("zinc", cx, cz, 3.4, 0.5, 97.5, 103.0, seg=8)                     # its cap
    m.ellipsoid("yellow_paint", cx, 104.0, cz, 1.4, 1.4, 1.4, seg=6, rings=3)   # the ball
    m.beam("yellow_paint", (cx, 105.0, cz), (cx, 111.0, cz), 0.5)               # the cross
    m.beam("yellow_paint", (cx - 1.5, 108.8, cz), (cx + 1.5, 108.8, cz), 0.5)


def stp_tower(m, cx, cz):
    """A west tower: 65 m, stone stages and a round lantern with a cupola."""
    m.box(STP_STONE, cx - 5.4, cx + 5.4, STP_WALL, 40.0, cz - 5.4, cz + 5.4)
    for sx in (-1, 1):
        m.box("window", cx + sx * 5.45 - 0.05, cx + sx * 5.45 + 0.05, 30.0, 36.0, cz - 1.0, cz + 1.0)
    m.box("concrete_light", cx - 5.8, cx + 5.8, 40.0, 41.5, cz - 5.8, cz + 5.8)
    stp_column_ring(m, cx, cz, 4.4, 12, 41.5, 52.0, 0.45)                      # the open colonnaded stage
    m.frustum("window", cx, cz, 3.6, 3.6, 41.5, 52.0, seg=8)
    m.frustum(STP_STONE, cx, cz, 5.0, 5.0, 52.0, 53.5, seg=12)
    m.frustum("zinc", cx, cz, 3.8, 1.2, 53.5, 62.0, seg=8)                     # the cupola
    m.beam("yellow_paint", (cx, 62.0, cz), (cx, 65.0, cz), 0.4)


def stp_real(m):
    ring = STP_PLAN
    ring_prism(m, STP_STONE, ring, 0.0, STP_WALL, roof="slate")
    x0 = STP_AXIS_X
    # The nave and choir rise over the aisles, the transepts across; low hipped roofs.
    for z0, z1 in ((16.0, 45.0), (-72.0, -34.0)):
        m.box(STP_STONE, x0 - 12.5, x0 + 12.5, STP_WALL, STP_NAVE, z0, z1)
        m.gable_roof("slate", x0 - 12.5, x0 + 12.5, z0, z1, STP_NAVE, 3.0, along="z")
    m.box(STP_STONE, x0 - 38.0, x0 + 37.0, STP_WALL, STP_NAVE, STP_CROSSING - 12.5, STP_CROSSING + 12.5)
    m.gable_roof("slate", x0 - 38.0, x0 + 37.0, STP_CROSSING - 12.5, STP_CROSSING + 12.5, STP_NAVE, 3.0, along="x")
    # The rows of tall windows along the screen wall, nave and choir.
    for sx in (-1, 1):
        for z0, z1 in ((20.0, 44.0), (-70.0, -36.0)):
            xs = x0 + sx * 19.9
            for k in range(int((z1 - z0) // 5)):
                z = z0 + 2.5 + 5.0 * k
                m.box("window", min(xs, xs + sx * 0.1), max(xs, xs + sx * 0.1), 4.0, 11.0, z - 1.0, z + 1.0)
                m.box("window", min(xs, xs + sx * 0.1), max(xs, xs + sx * 0.1), 13.0, 19.0, z - 1.0, z + 1.0)
    # The west front: the two-storey portico of paired columns, its pediment, the towers behind the corners.
    zf = 77.4
    for k in range(12):
        x = x0 - 11.0 + 2.0 * k
        m.tube(STP_STONE, (x, 0.0, zf + 1.2), (x, 12.0, zf + 1.2), 0.5, 0.5, seg=5)
    for k in range(8):
        x = x0 - 8.0 + 16.0 / 7 * k
        m.tube(STP_STONE, (x, 12.5, zf + 0.8), (x, 22.0, zf + 0.8), 0.45, 0.45, seg=5)
    m.box(STP_STONE, x0 - 12.0, x0 + 12.0, 12.0, 12.6, zf - 0.5, zf + 2.0)
    m.gable_roof(STP_STONE, x0 - 11.0, x0 + 11.0, zf - 0.5, zf + 2.0, 22.0, 4.2, along="z")
    m.box("door", x0 - 1.8, x0 + 1.8, 0.0, 6.0, zf - 0.1, zf + 0.1)
    stp_tower(m, -23.2, 70.5)
    stp_tower(m, 21.0, 70.5)
    # The transepts' semicircular porticoes, north and south.
    for sx in (-1, 1):
        m.frustum(STP_STONE, x0 + sx * 38.0, STP_CROSSING, 6.5, 6.5, 0.0, 14.0, seg=8)
        m.frustum("slate", x0 + sx * 38.0, STP_CROSSING, 6.8, 5.8, 14.0, 17.0, seg=8)
    stp_dome(m, x0, STP_CROSSING)
    beacon(STP_ID, m, x0, 111.5, STP_CROSSING)


STP_LAT, STP_LON = origin_at(lambda m: (stp_real(m), finish(m, STP_ID)), STP_ID, STP_OSM[0], STP_OSM[1], STP_HEADING)


@landmark(
    STP_ID, "St Paul's Cathedral",
    "Sir Christopher Wren's cathedral on Ludgate Hill, built 1675 to 1710: 158 m long, its great dome 34 m across over the "
    "crossing, the colonnade at 53 m, the Golden Gallery at 85 m and the ball and cross at 111 m, with the two west towers "
    "(65 m) and the two-storey west portico, in Portland stone. Open to visitors.",
    "St Paul's Cathedral",
    dict(latitude=STP_LAT, longitude=STP_LON, heading_deg=STP_HEADING, osm="way/369161987"),
    storeys=10, jobs=200, depth_m=10.0)
def st_pauls(m):
    stp_real(m)
    finish(m, STP_ID)


# =============================================================================
# BT Tower (docs/LANDMARKS.md 21)
# =============================================================================

BT_ID = "bt-tower"
BT_OSM = (51.5214424, -0.1388044)       # way 5022282, the middle of its bounds
BT_H = 188.4                            # to the top of the aerial mast (OSM way 331901552; Wikipedia: 177 m, 189 m with the aerials)


def bt_real(m):
    """From the OSM building parts of the tower (ways 5022282, 331901551-2, 331903528-31): the shaft 9.5 m in radius
    to 100 m, the aerial section (core 6.5 m) to 144 m, the floors and revolving restaurant 144 to 166 m, the
    cantilevered top 170 to 174 m, the mast to 188.4 m. The dishes and horns round the aerial section are stylised."""
    mat = "concrete_light"
    m.frustum("concrete", 0.0, 0.0, 12.0, 12.0, 0.0, 3.0, seg=24)                  # the base plinth (estimate)
    m.frustum(mat, 0.0, 0.0, 9.5, 9.5, 3.0, 100.0, seg=24)                          # the shaft (technical floors)
    for y in range(12, 96, 12):
        m.frustum("concrete", 0.0, 0.0, 9.55, 9.55, y, y + 0.6, seg=24)
    m.frustum("concrete", 0.0, 0.0, 9.9, 9.9, 100.0, 101.0, seg=24)
    m.frustum("paint_silver", 0.0, 0.0, 6.5, 6.5, 101.0, 144.0, seg=16)             # the aerial section's core
    # Horn aerials and dishes round the core, six tiers of eight, each tier turned half a step from the one below.
    for t in range(6):
        y = 104.0 + 7.0 * t
        for k in range(8):
            a = 2 * math.pi * (k + 0.5 * (t % 2)) / 8
            c, s = math.cos(a), math.sin(a)
            m.tube("aluminium", (6.2 * c, y, 6.2 * s), (9.6 * c, y + 0.4, 9.6 * s), 0.7, 2.0, seg=6)
    m.frustum("window", 0.0, 0.0, 9.5, 9.5, 144.0, 166.0, seg=24)                  # the suites, restaurant levels
    m.frustum("paint_silver", 0.0, 0.0, 10.1, 10.1, 152.0, 158.0, seg=24)           # the revolving restaurant
    m.frustum("paint_white", 0.0, 0.0, 9.45, 9.45, 160.0, 164.0, seg=24)            # the 360 degree LED screen band, 36th and 37th floors
    m.frustum(mat, 0.0, 0.0, 9.6, 8.0, 166.0, 170.0, seg=24)
    m.frustum("paint_silver", 0.0, 0.0, 8.0, 8.0, 170.0, 174.0, seg=12)             # the cantilevered top
    for k in range(4):
        a = math.pi / 2 * k + math.pi / 4
        m.tube("aluminium", (4.0 * math.cos(a), 172.0, 4.0 * math.sin(a)), (8.5 * math.cos(a), 172.5, 8.5 * math.sin(a)), 0.6, 1.8, seg=6)
    m.tube("paint_silver", (0.0, 174.0, 0.0), (0.0, BT_H, 0.0), 0.9, 0.25, seg=6)   # the aerial mast
    beacon(BT_ID, m, 0.0, BT_H - 0.3, 0.0)


BT_LAT, BT_LON = origin_at(lambda m: (bt_real(m), finish(m, BT_ID)), BT_ID, BT_OSM[0], BT_OSM[1], 0.0)


@landmark(
    BT_ID, "BT Tower",
    "The telecommunications tower in Fitzrovia, London, opened in 1965 as the Post Office Tower: a round concrete shaft of "
    "177 m, 189 m with its aerials, with a band of microwave dishes and horns about 100 to 144 m up, the suites and revolving "
    "restaurant floors above, and the 360 degree LED screen at 167 m. Built to carry the Post Office's microwave network, whose "
    "dishes it still partly holds; no broadcast service is declared. Stylised from its OpenStreetMap building parts.",
    "BT Tower",
    dict(latitude=BT_LAT, longitude=BT_LON, heading_deg=0.0, osm="way/5022282"),
    storeys=37, jobs=300, depth_m=12.0)
def bt_tower(m):
    bt_real(m)
    finish(m, BT_ID)


# =============================================================================
# Blackpool Tower (docs/LANDMARKS.md 28)
# =============================================================================

BL_ID = "blackpool-tower"
BL_OSM = (53.8158945, -3.0552393)       # way 213940301, the middle of its bounds
BL_HEADING = 266.0                      # the tower's own faces (OSM way 213940301), the front towards the Promenade, west
BL_H = 158.1                            # 518 ft 9 in (Wikipedia)
BL_DECK = 120.0                         # the Tower Top's viewing deck, 380 ft
BL_BUILDING = 23.0                      # the Tower Buildings' roof (OSM part min_height 23; three storeys)
# The Tower Buildings (OSM way 99715340) and the tower's legs' footprint (way 213940301), in the real frame
# (x to the right of the heading = north, z forward = west), metres from the tower's middle.
BL_PLAN = [(-41.9, 26.5), (-37.3, 30.8), (41.9, 29.5), (48.0, 22.9), (50.4, -13.5), (45.8, -20.4), (-36.5, -31.0), (-42.1, -26.1)]
BL_LEG_X, BL_LEG_Z = 11.1, 11.6


def bl_real(m):
    red = "bridge_red"
    ring_prism(m, "brick_red", BL_PLAN, 0.0, BL_BUILDING, roof="slate")
    # Two rows of windows along the street fronts of the building (its two long sides).
    n = len(BL_PLAN)
    sign = 1.0 if area2(BL_PLAN) > 0 else -1.0
    for i in range(n):
        a, b = BL_PLAN[i], BL_PLAN[(i + 1) % n]
        dx, dz = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dz)
        if length < 30.0:
            continue
        nx, nz = sign * dz / length, -sign * dx / length
        for y in (4.0, 12.5):
            p0 = (a[0] + dx * 0.04 + nx * 0.08, y, a[1] + dz * 0.04 + nz * 0.08)
            p1 = (a[0] + dx * 0.96 + nx * 0.08, y, a[1] + dz * 0.96 + nz * 0.08)
            face_out(m, "window", [p0, p1, (p1[0], y + 4.0, p1[2]), (p0[0], y + 4.0, p0[2])], (nx, 0.0, nz))
    y0 = BL_BUILDING
    top = 112.0
    k = (top - y0)
    def post(sx, sz, y):
        f = (y - y0) / k
        return (sx * (BL_LEG_X + (4.8 - BL_LEG_X) * f), y, sz * (BL_LEG_Z + (4.8 - BL_LEG_Z) * f))
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam(red, post(sx, sz, y0), post(sx, sz, top), 1.1)
    panels = 9
    ys = [y0 + k * i / panels for i in range(panels + 1)]
    for i, y in enumerate(ys):
        corners = [post(sx, sz, y) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        for c0, c1 in zip(corners, corners[1:] + corners[:1]):
            m.beam(red, c0, c1, 0.5)
        if i < panels:
            nxt = [post(sx, sz, ys[i + 1]) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            for j in range(4):
                a0, a1 = corners[j], corners[(j + 1) % 4]
                b0, b1 = nxt[j], nxt[(j + 1) % 4]
                m.beam(red, a0, b1, 0.3)
                m.beam(red, a1, b0, 0.3)
    # The Tower Top: the viewing deck boxes round the lattice at 114 to 124 m, the crown and the mast.
    m.box(red, -7.8, 7.8, 112.0, 114.0, -7.8, 7.8)
    m.box("glass", -7.1, 7.1, 114.0, 120.0, -7.1, 7.1)
    for sx in (-1, 1):
        m.box(red, sx * 7.1 - 0.3, sx * 7.1 + 0.3, 114.0, 120.0, -7.1, 7.1)
        m.box(red, -7.1, 7.1, 114.0, 120.0, sx * 7.1 - 0.3, sx * 7.1 + 0.3)
    m.box(red, -7.8, 7.8, 120.0, 124.0, -7.8, 7.8)
    m.box("glass", -6.6, 6.6, 124.0, 128.0, -6.6, 6.6)
    m.frustum(red, 0.0, 0.0, 6.0, 1.0, 128.0, 142.0, seg=4)
    for i, (a, b) in enumerate(((142.0, 148.0), (148.0, 153.0), (153.0, BL_H - 1.0))):
        m.tube("paint_white" if i % 2 else red, (0.0, a, 0.0), (0.0, b, 0.0), 0.9 - 0.2 * i, 0.9 - 0.2 * (i + 1) + 0.1, seg=6)
    m.beam("paint_white", (0.0, BL_H - 1.5, 0.0), (0.0, BL_H, 0.0), 0.25)
    beacon(BL_ID, m, 0.0, BL_H - 0.2, 0.0)


BL_LAT, BL_LON = origin_at(lambda m: (bl_real(m), finish(m, BL_ID)), BL_ID, BL_OSM[0], BL_OSM[1], BL_HEADING)


@landmark(
    BL_ID, "Blackpool Tower",
    "Blackpool's seaside landmark on the Promenade, opened in 1894 and modelled on the Eiffel Tower: a lattice of four legs "
    "painted red rising from the roof of the three-storey red brick Tower Buildings (the Ballroom and the Circus), to the Tower "
    "Top viewing deck 120 m up and a mast to 158 m. Drawn from its published height and its OpenStreetMap footprints.",
    "Blackpool Tower",
    dict(latitude=BL_LAT, longitude=BL_LON, heading_deg=BL_HEADING, osm="way/213940301"),
    storeys=40, jobs=500, depth_m=8.0)
def blackpool_tower(m):
    bl_real(m)
    finish(m, BL_ID)


# =============================================================================
# Bridges: the Forth Bridge and the Humber Bridge (docs/LANDMARKS.md 38 and 39)
# =============================================================================

def pts_text(points):
    return "[" + ", ".join("[" + ", ".join(num2(c) for c in p) + "]" for p in points) + "]"


def game_point(light_id, x, y, z):
    """A real-axes point (x, y, z) in the finished model's axes: mirrored, then moved by finish()'s shift."""
    sx, sz = SHIFTS[light_id]
    return (round(-x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0)


def game_solid(light_id, x, z, hx, hz, top):
    sx, sz = SHIFTS[light_id]
    return (round(-x - sx, 2) + 0.0, round(z - sz, 2) + 0.0, hx, hz, top)


# ----- The Forth Bridge -------------------------------------------------------

FB_ID = "forth-bridge"
FB_OSM = (55.9997033, -3.3882346)       # the middle of the straight run of ways 4074164 and 312411250, between their two tracks
FB_HEADING = 345.0                      # the bridge's bearing from South Queensferry to North Queensferry (+Z towards Fife)
FT = 0.3048
FB_HW = 3.0                             # high water above the sea (estimate: the tidal range at the bridge is about 6 m)
FB_RAIL = FB_HW + 157 * FT              # the rails, 157 ft above high water, with 151 ft of headway under them in mid-channel
FB_UNDER = FB_HW + 151 * FT
FB_TOP = FB_HW + 361 * FT               # the towers, 361 ft above high water
FB_FOOT = FB_HW + 25 * FT               # the centres of the bottom members at the towers; the top members' are 330 ft above
FB_HEAD = FB_FOOT + 330 * FT
FB_ARM = 680 * FT
FB_GIRDER = 350 * FT                    # the suspended girder between two arms
FB_SPAN = 2 * FB_ARM + FB_GIRDER        # 1,710 ft between the columns of two towers
FB_PIER_TOP = FB_HW + 18 * FT           # the round piers and the cutwaters
FB_GIRDER_FOOT = FB_HW + 130.5 * FT     # the tops of the viaducts' piers
FB_COLOUR = "terracotta"                # the red oxide paint
FB_STONE = "concrete_light"
# Each tower's middle, and from it to its columns and to its round piers (5 ft further out) along the bridge.
FB_INCHGARVIE = 147.0                   # the middle of its four piers in OpenStreetMap (ways 1459916659 to 1459916662)
FB_SIDE, FB_MIDDLE = (72.5 * FT, 77.5 * FT), (130.0 * FT, 135.0 * FT)
FB_STEP = FB_SPAN + FB_SIDE[0] + FB_MIDDLE[0]    # 582.9 m between the middles of two towers
FB_TOWERS = ((FB_INCHGARVIE - FB_STEP,) + FB_SIDE, (FB_INCHGARVIE,) + FB_MIDDLE, (FB_INCHGARVIE + FB_STEP,) + FB_SIDE)   # Queensferry, Inchgarvie, Fife
FB_PIER_X = 60 * FT                     # the round piers, 120 ft apart across the bridge
FB_END_PIERS = (FB_INCHGARVIE - 5349.5 / 2 * FT, FB_INCHGARVIE + 5349.5 / 2 * FT)    # the cantilever end piers
FB_ENDS = (FB_END_PIERS[0] - 1978 * FT, FB_END_PIERS[1] + (968 + 3.5 / 12) * FT)     # the ends of the masonry arches


def fb_supports(start, d, spans):
    """A girder viaduct's supports from a cantilever end pier outwards: spans of 168 ft, the first and the last 173 ft."""
    out = [start]
    for i in range(spans):
        out.append(out[-1] + d * (173 if i in (0, spans - 1) else 168) * FT)
    return out


FB_SOUTH = fb_supports(FB_END_PIERS[0], -1, 10)     # the end pier, piers 9 to 1 and the abutment
FB_NORTH = fb_supports(FB_END_PIERS[1], 1, 5)       # the end pier, piers 10 to 13 and the abutment
# The masonry between the arches (along z): four arches 66 ft apart in the south, three of 37, 31 and 46 ft in the north.
FB_SOUTH_ARCHES = [(FB_ENDS[0], -1263.8), (-1246.3, -1243.6), (-1226.2, -1223.5), (-1206.1, -1203.4), (-1186.0, -1178.3)]
FB_NORTH_ARCHES = [(1216.9, 1222.4), (1231.3, 1233.7), (1240.7, 1243.1), (1254.7, FB_ENDS[1])]
# A cantilever's junctions, scaled from Westhofen's plate III: how far along the arm, and the bottom member's height above high water.
FB_JUNCTIONS = ((0.0, 25), (0.275, 85), (0.484, 121), (0.654, 140), (0.79, 149), (0.905, 152), (1.0, 153))
FB_ARM_FOOT = FB_HW + 153 * FT          # the arms' ends: 34 ft high, 32 ft wide below and 22 ft above
FB_ARM_HEAD = FB_ARM_FOOT + 34 * FT
FB_WALK = FB_RAIL - 6.4                 # the foot of the railway's own girders inside the cantilevers


def between(p, q, t):
    return tuple(p[i] + (q[i] - p[i]) * t for i in range(3))


def bar(m, mat, a, b, t):
    """A square beam t thick from a to b, as Mesh.beam but without its ends, which are hidden in the joints."""
    length = math.dist(a, b)
    axis = tuple((b[i] - a[i]) / length for i in range(3))
    helper = (0.0, 1.0, 0.0) if abs(axis[1]) < 0.9 else (1.0, 0.0, 0.0)
    pipe(m, mat, a, b, t * math.sqrt(0.5), t * math.sqrt(0.5), 4, axis, helper)


def pipe(m, mat, a, b, r0, r1, seg, axis=None, helper=None):
    """A tube from a (radius r0) to b (radius r1) without its ends."""
    if axis is None:
        length = math.dist(a, b)
        axis = tuple((b[i] - a[i]) / length for i in range(3))
        helper = (0.0, 1.0, 0.0) if abs(axis[1]) < 0.9 else (1.0, 0.0, 0.0)

    def cross(p, q):
        return (p[1] * q[2] - p[2] * q[1], p[2] * q[0] - p[0] * q[2], p[0] * q[1] - p[1] * q[0])
    u = cross(axis, helper)
    n = math.sqrt(math.fsum(c * c for c in u))
    u = tuple(c / n for c in u)
    v = cross(axis, u)
    turns = [2 * math.pi * (i + 0.5) / seg for i in range(seg)]
    rings = [[tuple(round(end[k] + r * (math.cos(t) * u[k] + math.sin(t) * v[k]), 12) for k in range(3)) for t in turns] for end, r in ((a, r0), (b, r1))]
    middle = between(a, b, 0.5)
    for i in range(seg):
        j = (i + 1) % seg
        m.face(mat, [rings[0][i], rings[0][j], rings[1][j], rings[1][i]], middle)


def fb_arm(m, z0, d):
    """One cantilever from the columns at z0 towards d (+1 or -1): six bays, each with a tubular strut that rises
    outwards, a lattice tie that falls outwards and a vertical tie from where they cross to the bottom member. The bottom
    members are 120 ft apart at the tower and 32 ft at the end, the top members, straight, 33 ft and 22 ft."""
    def foot_at(s, u, h):
        return (s * (60 + (16 - 60) * u) * FT, FB_HW + h * FT, z0 + d * FB_ARM * u)

    def head_at(s, u):
        return (s * (16.5 + (11 - 16.5) * u) * FT, FB_HEAD + (FB_ARM_HEAD - FB_HEAD) * u, z0 + d * FB_ARM * u)
    for k, ((u0, h0), (u1, h1)) in enumerate(zip(FB_JUNCTIONS, FB_JUNCTIONS[1:])):
        sides = []
        for s in (-1, 1):
            b0, b1, t0, t1 = foot_at(s, u0, h0), foot_at(s, u1, h1), head_at(s, u0), head_at(s, u1)
            r = 1.83 - 0.18 * k                              # 12 ft tubes at the tower, tapering outwards
            pipe(m, FB_COLOUR, b0, b1, r, r - 0.18, 8)
            bar(m, FB_COLOUR, t0, t1, 2.6 - 0.2 * k)
            pipe(m, FB_COLOUR, b0, t1, 1.25 - 0.12 * k, 1.1 - 0.12 * k, 6)
            bar(m, FB_COLOUR, t0, b1, 1.7 - 0.17 * k)
            f = (t0[1] - b0[1]) / (t0[1] - b0[1] + t1[1] - b1[1])      # where the strut and the tie cross, seen from the side
            cross, below = between(b0, t1, f), between(b0, b1, f)
            bar(m, FB_COLOUR, cross, below, 1.0 - 0.1 * k)
            sides.append((b0, b1, t0, t1, cross, below))
        a, b = sides
        for i in (1, 3, 5):                                  # across, at the junctions and under the crossings
            bar(m, FB_COLOUR, a[i], b[i], 0.9 - 0.08 * k)
        bar(m, FB_COLOUR, a[0], b[5], 0.7)                   # the bracing between the bottom members
        bar(m, FB_COLOUR, b[0], a[5], 0.7)
        if k < 4:                                            # and between the struts, over the railway
            p, q = between(a[0], a[3], 0.62 + 0.05 * k), between(b[0], b[3], 0.62 + 0.05 * k)
            bar(m, FB_COLOUR, p, q, 0.6)
            bar(m, FB_COLOUR, p, b[3], 0.6)
            bar(m, FB_COLOUR, q, a[3], 0.6)
        if k < 2:                                            # the trestle under the railway at the bay's end
            for s, side in ((-1, a), (1, b)):
                bar(m, FB_COLOUR, side[1], (s * 2.44, FB_WALK, side[1][2]), 0.8)
        if k < 3:                                            # the cross-girder under it at the bay's middle
            f = min(1.0, max(0.0, (FB_WALK - a[5][1]) / (a[4][1] - a[5][1])))
            bar(m, FB_COLOUR, between(a[5], a[4], f), between(b[5], b[4], f), 0.9)


def fb_tower(m, z0, col, pier):
    """A tower: four round granite piers, and on them four 12 ft tubes, upright seen from the side and leaning in across
    the bridge, with the top and bottom members between them and tubes crossed in both sides."""
    def at(sx, y, z):
        f = (y - FB_FOOT) / (FB_HEAD - FB_FOOT)
        return (sx * (60 + (16.5 - 60) * f) * FT, y, z)
    for sz in (-1, 1):
        z = z0 + sz * col
        for sx in (-1, 1):
            zp = z0 + sz * pier
            # The caisson, the pier from low water (55 ft across to 49 ft) and its coping.
            revolve(m, lambda i, k: FB_STONE, [(-16.0, 10.0), (FB_HW - 18 * FT, 27.5 * FT), (FB_PIER_TOP - 1.4, 24.5 * FT),
                                               (FB_PIER_TOP - 1.0, 26 * FT), (FB_PIER_TOP, 26 * FT)], 12, cx=sx * FB_PIER_X, cz=zp)
            m.taper(FB_COLOUR, 5.2, 3.6, FB_PIER_TOP, FB_FOOT + 1.6, *sorted((z - sz * 4.0, z + sz * 7.0)),
                    *sorted((z - sz * 2.2, z + sz * 3.4)), cx=sx * FB_PIER_X)                                  # the skewback
            pipe(m, FB_COLOUR, at(sx, FB_FOOT, z), at(sx, FB_HEAD, z), 1.83, 1.83, 8)
        bar(m, FB_COLOUR, at(-1, FB_FOOT, z), at(1, FB_FOOT, z), 1.2)
        bar(m, FB_COLOUR, at(-1, FB_HEAD, z), at(1, FB_HEAD, z), 1.8)
        for y0, y1 in ((FB_FOOT, FB_WALK), (FB_RAIL + 8.0, 78.0), (78.0, FB_HEAD)):                            # across, clear of the trains
            bar(m, FB_COLOUR, at(-1, y0, z), at(1, y1, z), 0.8)
            bar(m, FB_COLOUR, at(1, y0, z), at(-1, y1, z), 0.8)
        for y in (FB_WALK, FB_RAIL + 8.0, 78.0):
            bar(m, FB_COLOUR, at(-1, y, z), at(1, y, z), 0.9)
    for sx in (-1, 1):
        za, zb = z0 - col, z0 + col
        pipe(m, FB_COLOUR, at(sx, FB_FOOT, za), at(sx, FB_FOOT, zb), 1.83, 1.83, 8)
        m.beam(FB_COLOUR, at(sx, FB_HEAD, za), at(sx, FB_HEAD, zb), 2 * (FB_TOP - FB_HEAD))
        pipe(m, FB_COLOUR, at(sx, FB_FOOT, za), at(sx, FB_HEAD, zb), 1.2, 1.2, 6)
        pipe(m, FB_COLOUR, at(sx, FB_FOOT, zb), at(sx, FB_HEAD, za), 1.2, 1.2, 6)
        middle = (FB_FOOT + FB_HEAD) / 2
        bar(m, FB_COLOUR, at(sx, middle, za), at(sx, middle, zb), 1.2)
        if col > 30:                                                     # Inchgarvie's middle support
            bar(m, FB_COLOUR, at(sx, FB_FOOT, z0), at(sx, FB_HEAD, z0), 1.5)
    if col > 30:
        bar(m, FB_COLOUR, at(-1, FB_WALK, z0), at(1, FB_WALK, z0), 0.9)
        bar(m, FB_COLOUR, at(-1, FB_HEAD, z0), at(1, FB_HEAD, z0), 1.5)


def fb_suspended(m, z0):
    """The girder hung between two arms, 350 ft in eight bays, its top a little arched."""
    def foot(s, k):
        return (s * 16 * FT, FB_ARM_FOOT, z0 + FB_GIRDER * k / 8)

    def head(s, k):
        return (s * 11 * FT, FB_ARM_HEAD + 3.0 * (1 - (k / 4 - 1) ** 2), z0 + FB_GIRDER * k / 8)
    for k in range(8):
        for s in (-1, 1):
            bar(m, FB_COLOUR, head(s, k), head(s, k + 1), 1.4)
            bar(m, FB_COLOUR, foot(s, k), head(s, k + 1), 0.7)
            bar(m, FB_COLOUR, head(s, k), foot(s, k + 1), 0.6)
        bar(m, FB_COLOUR, head(-1, k), head(1, k), 0.7)
    for s in (-1, 1):
        bar(m, FB_COLOUR, foot(s, 0), foot(s, 8), 1.2)
        for k in (0, 8):
            bar(m, FB_COLOUR, foot(s, k), head(s, k), 1.2)


def fb_viaduct_girders(m, z0, z1, foot, panels):
    """The two lattice girders under the railway, 16 ft apart, between two supports."""
    for x in (-8 * FT, 8 * FT):
        m.box(FB_COLOUR, x - 0.35, x + 0.35, foot, foot + 0.8, z0, z1)
        for k in range(panels):
            ya, yb = (foot + 0.4, FB_UNDER) if k % 2 == 0 else (FB_UNDER, foot + 0.4)
            bar(m, FB_COLOUR, (x, ya, z0 + (z1 - z0) * k / panels), (x, yb, z0 + (z1 - z0) * (k + 1) / panels), 0.45)


def fb_cutwater(m, z, hx0, hz0, hx1, hz1):
    """A pier's foot with rounded ends, 2 hx wide and 2 hz along the bridge, from the ground to 18 ft above high water."""
    def ring(hx, hz):
        half = [(hx - hz + hz * math.cos(t), hz * math.sin(t)) for t in (math.pi * (i - 3) / 6 for i in range(7))]
        return [(x, z + dz) for x, dz in half] + [(-x, z - dz) for x, dz in half]
    loft(m, FB_STONE, ring(hx0, hz0), ring(hx1, hz1), -9.0, FB_PIER_TOP)


def fb_end_pier(m, z, foot):
    """A cantilever end pier: a granite tower 210 ft above high water, with an archway for the trains."""
    floor, top = FB_RAIL - 0.9, FB_HW + 210 * FT
    spring, r, wide, deep, n = FB_RAIL + 6.6, 12 * FT, 26 * FT, 4.2, 8
    m.taper(FB_STONE, 66 * FT, 54 * FT, foot, floor, z - 7.0, z + 7.0, z - 4.6, z + 4.6)
    for s in (-1, 1):
        m.box(FB_STONE, *sorted((s * r, s * wide)), floor, top, z - deep, z + deep)
    arch = [(r * math.cos(math.pi * k / n), spring + r * math.sin(math.pi * k / n)) for k in range(n + 1)]
    for (xa, ya), (xb, yb) in zip(arch, arch[1:]):                       # the archway's soffit, and the walls over it
        face_out(m, FB_STONE, [(xa, ya, z - deep), (xb, yb, z - deep), (xb, yb, z + deep), (xa, ya, z + deep)], (-(xa + xb), 2 * spring - ya - yb, 0.0))
        for d in (-1, 1):
            face_out(m, FB_STONE, [(xa, ya, z + d * deep), (xb, yb, z + d * deep), (xb, top, z + d * deep), (xa, top, z + d * deep)], (0.0, 0.0, d))
    m.box(FB_STONE, -28.5 * FT, 28.5 * FT, top - 1.4, top, z - 4.9, z + 4.9)


def fb_arches(m, blocks, foot):
    """The masonry arches at the end of a viaduct: the blocks between them, and round arches that spring from their sides."""
    half, crown, top, n = 4.6, FB_RAIL - 2.6, FB_RAIL - 1.5, 10
    for z0, z1 in blocks:
        m.box(FB_STONE, -half, half, foot, top, z0, z1)
    for (_, z0), (z1, _) in zip(blocks, blocks[1:]):
        r, c = (z1 - z0) / 2, (z0 + z1) / 2
        arch = [(c - r * math.cos(math.pi * k / n), crown - r + r * math.sin(math.pi * k / n)) for k in range(n + 1)]
        for (za, ya), (zb, yb) in zip(arch, arch[1:]):
            face_out(m, FB_STONE, [(-half, ya, za), (half, ya, za), (half, yb, zb), (-half, yb, zb)], (0.0, 2 * (crown - r) - ya - yb - 1e-6, 2 * c - za - zb))
            for s in (-1, 1):
                face_out(m, FB_STONE, [(s * half, ya, za), (s * half, yb, zb), (s * half, top, zb), (s * half, top, za)], (s, 0.0, 0.0))


def fb_real(m):
    for z0, col, pier in FB_TOWERS:
        fb_tower(m, z0, col, pier)
        fb_arm(m, z0 - col, -1)
        fb_arm(m, z0 + col, 1)
        # The railway's own girders, from the third bay of one arm through the tower to that of the other.
        reach = col + FB_ARM * FB_JUNCTIONS[3][0]
        fb_viaduct_girders(m, z0 - reach, z0 + reach, FB_WALK, 2 * int(reach / 14.0))
    for z0, col, _ in FB_TOWERS[:2]:
        fb_suspended(m, z0 + col + FB_ARM)
    # The deck through the lot: two tracks on ballast over the floor, 4.6 m either side of the centre line.
    z_s, z_n = FB_ENDS
    m.box(FB_COLOUR, -4.6, 4.6, FB_UNDER, FB_RAIL - 0.9, z_s, z_n)
    m.box("gravel", -4.4, 4.4, FB_RAIL - 0.9, FB_RAIL - 0.1, z_s, z_n)
    for tx in (-2.0, 2.0):
        sleepers_z(m, tx, FB_RAIL - 0.08, z_s, z_n)                              # on sleepers (#988)
        for r in (-1, 1):
            m.box("steel", tx + r * 0.7175 - 0.07, tx + r * 0.7175 + 0.07, FB_RAIL - 0.1, FB_RAIL + 0.15, z_s, z_n)
    # The approach viaducts: lattice girders on granite piers, ten spans in the south and five in the north, then masonry arches.
    fb_cutwater(m, FB_SOUTH[0], 52.5 * FT, 26.5 * FT, 48.5 * FT, 24 * FT)
    fb_end_pier(m, FB_SOUTH[0], FB_PIER_TOP)
    fb_end_pier(m, FB_NORTH[0], 3.0)
    for supports, wet in ((FB_SOUTH, 7), (FB_NORTH, 0)):
        for za, zb in zip(supports, supports[1:]):
            fb_viaduct_girders(m, za, zb, FB_GIRDER_FOOT, 6)
        for i, z in enumerate(supports[1:-1]):
            foot = -2.0
            if i < wet:                                                          # piers 9 to 3 stand on cutwaters
                foot = FB_PIER_TOP
                fb_cutwater(m, z, 27 * FT, 11.75 * FT, 23.5 * FT, 9.5 * FT)
            wide = 1 + (FB_PIER_TOP - foot) / 137.0                              # the same batter carried down to the ground
            m.taper(FB_STONE, 35.5 * FT * wide, 25 * FT, foot, FB_GIRDER_FOOT - 0.9, z - 8 * FT * wide, z + 8 * FT * wide, z - 4.6 * FT, z + 4.6 * FT)
            m.box(FB_STONE, -13.5 * FT, 13.5 * FT, FB_GIRDER_FOOT - 0.9, FB_GIRDER_FOOT, z - 5.2 * FT, z + 5.2 * FT)
    fb_arches(m, FB_SOUTH_ARCHES, 33.0)
    fb_arches(m, FB_NORTH_ARCHES, 28.0)


FB_LAT, FB_LON = origin_at(lambda m: (fb_real(m), finish(m, FB_ID)), FB_ID, FB_OSM[0], FB_OSM[1], FB_HEADING)


@landmark(
    FB_ID, "Forth Bridge",
    "The railway bridge over the Firth of Forth between South and North Queensferry, opened in 1890: Sir John Fowler and Benjamin "
    "Baker's cantilever bridge of three towers, 110 m above high water, with two main spans of 521 m (two 207 m cantilever arms "
    "and a 107 m suspended girder each) and the double track 48 m above high water, red from end to end, with the approach "
    "viaducts and their masonry arches: 2.53 km in all. A World Heritage Site.",
    "Forth Bridge",
    dict(latitude=FB_LAT, longitude=FB_LON, heading_deg=FB_HEADING, osm="way/4074164"),
    structure=dict(rail_speed_kmh=80, datum="sea"),
    storeys=1, jobs=10, depth_m=16.0)
def forth_bridge(m):
    fb_real(m)
    finish(m, FB_ID)


def fb_tables():
    top = FB_RAIL
    z_s, z_n = FB_ENDS
    line = [game_point(FB_ID, 0.0, top, z) for z in (z_s, 0.0, z_n)]
    # Each tower's four piers (from Queensferry to Fife), as high as the columns on them; the two cantilever end piers;
    # the viaducts' piers from south to north; the masonry between the arches.
    solids = [game_solid(FB_ID, sx * FB_PIER_X, z0 + sz * pier, 8.4, 8.4, FB_TOP) for z0, _, pier in FB_TOWERS for sz in (-1, 1) for sx in (-1, 1)]
    solids += [game_solid(FB_ID, 0.0, FB_SOUTH[0], 14.8, 7.3, FB_HW + 210 * FT), game_solid(FB_ID, 0.0, FB_NORTH[0], 10.1, 7.0, FB_HW + 210 * FT)]
    solids += [game_solid(FB_ID, 0.0, z, *((7.6, 3.2) if k > 1 else (5.7, 2.6)), FB_GIRDER_FOOT) for k, z in enumerate(reversed(FB_SOUTH[1:-1]))]
    solids += [game_solid(FB_ID, 0.0, z, 5.7, 2.6, FB_GIRDER_FOOT) for z in FB_NORTH[1:-1]]
    solids += [game_solid(FB_ID, 0.0, (z0 + z1) / 2, 4.6, (z1 - z0) / 2, FB_UNDER) for z0, z1 in FB_SOUTH_ARCHES + FB_NORTH_ARCHES]
    deck = [(z_s, FB_RAIL - 2.6), (FB_SOUTH[-1], FB_RAIL - 2.6), (FB_SOUTH[-1] + 0.1, FB_GIRDER_FOOT), (FB_SOUTH[0], FB_GIRDER_FOOT),
            (FB_SOUTH[0] + 0.1, FB_UNDER), (FB_NORTH[0] - 0.1, FB_UNDER), (FB_NORTH[0], FB_GIRDER_FOOT), (FB_NORTH[-1] - 0.1, FB_GIRDER_FOOT),
            (FB_NORTH[-1], FB_RAIL - 2.6), (z_n, FB_RAIL - 2.6)]
    deck = [(game_point(FB_ID, 0.0, 0.0, z)[2], y) for z, y in deck]
    EXTRA[FB_ID] = "\n".join([
        "",
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 2",
        'electrification = "none"',
        "gauge_mm = 1435",
        "speed_kmh = 80",
        f"line = {pts_text(line)}",
        "",
        "[clearance]",
        "solids = [" + ", ".join("[" + ", ".join(num2(c) for c in s) + "]" for s in solids) + "]",
        "deck = " + pts_text(deck),
        "deck_half_width_m = 4.6",
        "deck_x = 0.0",
        f"deck_depth_m = {num2(FB_ARM_HEAD + 3.0 - FB_UNDER)}",
        "",
    ])


fb_tables()


# ----- The Humber Bridge ------------------------------------------------------

HB_ID = "humber-bridge"
HB_OSM = (53.7068526, -0.4499210)       # the middle of the OSM carriageway (way 3996808), Hessle to Barton, 2.21 km
HB_HEADING = 357.1                      # the road's bearing from Barton to Hessle (+Z towards the north bank)
HB_HW = 3.0                             # high water above the sea (estimate)
HB_DECK = HB_HW + 30.0                  # the deck's top, 30 m above high water (from memory: the clearance at mid-span)
HB_TOWER_TOP = HB_HW + 155.5            # the towers, 155.5 m (Wikipedia)
HB_ENDS = 1110.0                        # the 2,220 m bridge from its middle
HB_TOWERS = (-580.0, 830.0)             # 530 m side span (south), 1,410 m main span, 280 m side span (north); the OSM outline agrees
HB_LEG_X = 15.8                         # the legs' centres (the outline's 37.6 m across the foundations; an estimate)
HB_CABLE_X = 14.1                       # the cables, outside the carriageways (an estimate)
HB_HANGER = 18.0


def hb_cable_y(z):
    """The main cable's height at z: a parabola in the main span (sag from the tower tops to 2.6 m over the deck at
    mid-span), straight-ish chords with a lighter sag in the side spans down to the anchorages."""
    z_s, z_n = HB_TOWERS
    top = HB_TOWER_TOP - 2.0
    mid = HB_DECK + 2.6
    if z_s <= z <= z_n:
        u = (2 * z - (z_s + z_n)) / (z_n - z_s)
        return mid + (top - mid) * u * u
    anchor = HB_DECK + 9.0
    if z < z_s:
        f = (z - z_s) / (-HB_ENDS - z_s)
    else:
        f = (z - z_n) / (HB_ENDS - z_n)
    return top + (anchor - top) * f - 6.0 * 4 * f * (1 - f)


def hb_real(m):
    z_s, z_n = HB_TOWERS
    deck = HB_DECK
    road = "concrete_dark"
    # The box girder: streamlined, 28.5 m wide over everything (Wikipedia), 4.5 m deep (an estimate), with the two
    # carriageways, the central reserve and a footway-cycle track each side.
    m.taper("paint_silver", 20.0, 28.5, deck - 4.5, deck - 0.4, -HB_ENDS, HB_ENDS, -HB_ENDS, HB_ENDS)
    m.box(road, -11.0, 11.0, deck - 0.4, deck, -HB_ENDS, HB_ENDS)
    m.box("concrete_light", -0.7, 0.7, deck, deck + 0.35, -HB_ENDS, HB_ENDS)
    m.box("concrete_light", -14.2, -11.0, deck - 0.4, deck + 0.15, -HB_ENDS, HB_ENDS)
    m.box("concrete_light", 11.0, 14.2, deck - 0.4, deck + 0.15, -HB_ENDS, HB_ENDS)
    for s in (-1, 1):
        m.box("paint_silver", s * 14.0 - 0.1, s * 14.0 + 0.1, deck + 0.15, deck + 1.3, -HB_ENDS, HB_ENDS)
    # The towers: two hollow concrete legs each, 6 m square at the foot to 4.5 by 4.75 m at the top, with four cross-beams.
    for zt in HB_TOWERS:
        for sx in (-1, 1):
            m.taper("concrete_light", 6.0, 4.5, -8.0, HB_TOWER_TOP, zt - 3.0, zt + 3.0, zt - 2.375, zt + 2.375, cx=sx * HB_LEG_X)
        for y in (deck - 8.0, 60.0, 100.0, 136.0, HB_TOWER_TOP - 3.0):
            m.box("concrete_light", -HB_LEG_X, HB_LEG_X, y, y + 4.0, zt - 2.3, zt + 2.3)
        for sx in (-1, 1):
            m.box("paint_silver", sx * HB_CABLE_X - 0.9, sx * HB_CABLE_X + 0.9, HB_TOWER_TOP - 3.6, HB_TOWER_TOP - 1.6, zt - 2.4, zt + 2.4)   # the saddles
    # The main cables and their hangers: 0.55 m cables (an estimate), a hanger every 18 m to the girder's edge.
    for sx in (-1, 1):
        x = sx * HB_CABLE_X
        z = -HB_ENDS
        prev = (x, hb_cable_y(z), z)
        while z < HB_ENDS - 0.5:
            z = min(z + HB_HANGER, HB_ENDS)
            cur = (x, hb_cable_y(z), z)
            m.beam("paint_silver", prev, cur, 0.9)
            if abs(z - HB_ENDS) > 1.0 and abs(z - z_s) > 4 and abs(z - z_n) > 4:
                m.beam("steel", (x, cur[1], z), (x, deck + 0.3, z), 0.18)
            prev = cur
    # The anchorages and the abutments.
    for end in (-1, 1):
        z0, z1 = sorted((end * HB_ENDS, end * (HB_ENDS + 55.0)))
        m.box("concrete", -17.0, 17.0, 0.0, deck + 8.0, z0, z1)
    # Lamps along both carriageway edges, every 72 m.
    z = -HB_ENDS + 36.0
    while z < HB_ENDS:
        for sx in (-1, 1):
            x = sx * 11.4
            m.box("paint_silver", x - 0.1, x + 0.1, deck + 0.15, deck + 8.0, z - 0.1, z + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, deck + 8.0, deck + 8.5, z - 0.3, z + 0.3)
            LIGHTS.setdefault(HB_ID, []).append(("warm", round(x, 2), round(deck + 8.25, 2), round(z, 2) + 0.0))
        z += 72.0
    for zt in HB_TOWERS:
        for sx in (-1, 1):
            beacon(HB_ID, m, sx * HB_LEG_X, HB_TOWER_TOP + 0.6, zt)


HB_LAT, HB_LON = origin_at(lambda m: (hb_real(m), finish(m, HB_ID)), HB_ID, HB_OSM[0], HB_OSM[1], HB_HEADING)


@landmark(
    HB_ID, "Humber Bridge",
    "The suspension bridge over the Humber estuary between Hessle and Barton-upon-Humber, opened in 1981 and for 16 years the "
    "longest in the world: 2,220 m long with a main span of 1,410 m between two hollow concrete towers 155.5 m high and side "
    "spans of 530 m (south) and 280 m (north), a streamlined steel box girder 28.5 m wide carrying four lanes of the A15 at 50 mph "
    "and a footway and cycle track on each side.",
    "Humber Bridge",
    dict(latitude=HB_LAT, longitude=HB_LON, heading_deg=HB_HEADING, osm="way/3996808"),
    structure=dict(road_speed_kmh=80, datum="sea"),
    storeys=1, jobs=20, depth_m=12.0)
def humber_bridge(m):
    hb_real(m)
    finish(m, HB_ID)


def hb_tables():
    line = [game_point(HB_ID, 0.0, HB_DECK, -HB_ENDS), game_point(HB_ID, 0.0, HB_DECK, 0.0), game_point(HB_ID, 0.0, HB_DECK, HB_ENDS)]
    solids = [game_solid(HB_ID, 0.0, zt, HB_LEG_X + 3.0, 3.0, HB_TOWER_TOP) for zt in HB_TOWERS]
    solids += [game_solid(HB_ID, 0.0, end * (HB_ENDS + 27.5), 17.0, 27.5, HB_DECK + 8.0) for end in (-1, 1)]
    deck = [(game_point(HB_ID, 0.0, 0.0, z)[2], HB_DECK - 4.5) for z in (-HB_ENDS, HB_ENDS)]
    EXTRA[HB_ID] = "\n".join([
        "",
        "[deck-road]",
        'network = "road"',
        'preset = "core.expressway"',
        "lanes = [2, 2]",
        "speed_kmh = 80",
        f"line = {pts_text(line)}",
        "",
        "[clearance]",
        "solids = [" + ", ".join("[" + ", ".join(num2(c) for c in s) + "]" for s in solids) + "]",
        "deck = " + pts_text(deck),
        "deck_half_width_m = 14.25",
        "deck_x = 0.0",
        f"deck_depth_m = {num2(10.0)}",
        "",
    ])


hb_tables()


# =============================================================================
# Stonehenge (docs/LANDMARKS.md 74)
# =============================================================================

SH_ID = "stonehenge"
SH_OSM = (51.1788476, -1.8262231)       # the middle of the sarsen circle: the least-squares circle through the 26 mapped
                                        # circle stones (OSM ways 99207xxx), radius 15.5 m to their centres, 10 m west and 2 m
                                        # north of the middle of the site outline (way 37118074)
SH_HEADING = 50.6                       # the axis towards the Heel Stone (OSM way 133262440), 80 m from the middle, as bearing
SH_UPRIGHT = 4.11                       # the sarsen uprights, 13.5 ft (Wikipedia)
SH_LINTEL_TOP = 4.9                     # their lintels' tops, 16 ft (Wikipedia)
# Each stone's OSM outline (ways with historic=stone, 58 of them), in the real frame (x to the right of the heading,
# z towards the Heel Stone), metres from the circle's middle, with its class: S a sarsen of the circle, T a stone of the
# trilithon horseshoe, B a bluestone, L a stone lying down (the Altar Stone, the Slaughter Stone, a fallen sarsen),
# H the Heel Stone, X a Station Stone.
STONES = [
    ("B", [(-0.0, -10.0), (0.2, -9.0), (0.9, -8.8), (1.6, -9.7), (1.1, -10.7), (0.2, -10.7)]),
    ("B", [(-3.4, 3.1), (-3.0, 4.1), (-2.6, 5.1), (-3.3, 5.4), (-4.1, 3.4)]),
    ("B", [(-2.2, 5.2), (-2.3, 3.3), (-1.7, 3.2), (-1.4, 5.0)]),
    ("B", [(0.1, 5.7), (0.6, 5.5), (1.1, 5.4), (1.4, 5.9), (1.4, 6.4), (0.3, 6.6), (0.0, 6.1)]),
    ("B", [(-1.5, 6.0), (-2.2, 6.0), (-2.3, 6.5), (-2.2, 7.1), (-1.6, 7.1), (-1.3, 6.9), (-1.3, 6.4)]),
    ("B", [(-3.2, 5.7), (-4.0, 5.7), (-4.2, 6.1), (-4.2, 6.5), (-3.4, 6.6), (-3.2, 6.2)]),
    ("B", [(11.9, -0.5), (11.7, -0.0), (11.3, -0.0), (11.1, -0.4), (11.1, -0.7), (11.3, -0.9), (11.7, -0.9)]),
    ("B", [(-5.9, -10.3), (-6.3, -8.6), (-6.7, -8.2), (-7.0, -8.5), (-6.6, -10.1), (-6.3, -10.4)]),
    ("B", [(6.6, -6.3), (6.0, -6.5), (5.8, -6.8), (5.9, -7.3), (6.3, -7.4), (6.6, -7.2), (7.0, -7.0), (7.0, -6.5)]),
    ("H", [(-1.4, 81.0), (-1.4, 80.1), (-1.0, 79.3), (0.2, 79.0), (1.3, 79.6), (1.5, 81.2), (0.4, 82.0)]),
    ("L", [(-6.4, 16.0), (-6.5, 17.7), (-5.5, 18.2), (-3.6, 18.5), (-2.4, 18.6), (-1.0, 18.5), (0.3, 18.4), (2.0, 18.1), (3.2, 18.0), (4.3, 17.5), (5.4, 17.2), (5.6, 16.6), (5.4, 16.1), (4.8, 15.8), (3.8, 16.0), (2.6, 16.3), (1.7, 16.5), (0.9, 16.8), (-0.2, 16.9), (-1.4, 16.8), (-2.3, 16.6), (-3.6, 16.4), (-4.7, 16.1), (-5.5, 15.5)]),
    ("L", [(-0.5, 48.8), (-0.6, 46.4), (-0.1, 44.1), (0.9, 43.6), (1.7, 43.9), (1.7, 47.2), (1.1, 49.5), (0.7, 49.7)]),
    ("L", [(0.9, -1.1), (-0.3, -1.1), (-2.8, -0.8), (-3.0, 0.0), (-0.4, -0.4), (1.0, -0.5)]),
    ("S", [(-16.5, 0.7), (-16.6, 1.3), (-16.7, 1.8), (-16.6, 2.3), (-16.3, 2.7), (-16.0, 2.9), (-15.5, 3.0), (-15.2, 3.0), (-15.0, 2.6), (-14.9, 2.2), (-14.8, 1.6), (-14.9, 1.0), (-15.0, 0.6), (-15.5, 0.5), (-15.9, 0.5)]),
    ("S", [(-3.9, -12.5), (-2.6, -12.3), (-1.3, -12.6), (-0.6, -13.3), (-0.9, -14.2), (-1.9, -14.5), (-3.1, -14.4), (-3.9, -13.7)]),
    ("S", [(-16.2, 8.3), (-16.7, 7.4), (-17.4, 6.4), (-17.9, 5.7), (-17.6, 5.0), (-16.3, 5.4), (-15.4, 6.3), (-14.9, 7.3), (-15.0, 8.2), (-15.5, 8.6)]),
    ("S", [(-16.3, -0.7), (-16.2, -1.3), (-16.3, -2.3), (-16.2, -3.1), (-15.9, -3.7), (-15.5, -4.5), (-15.1, -5.2), (-14.6, -5.6), (-14.1, -5.5), (-13.8, -4.9), (-13.8, -3.8), (-14.1, -3.0), (-14.3, -2.2), (-14.4, -1.5), (-14.6, -1.0), (-15.1, -0.6), (-15.7, -0.4)]),
    ("S", [(-9.9, 15.2), (-9.0, 14.1), (-8.4, 14.0), (-7.4, 14.7), (-7.3, 15.4), (-8.3, 16.5), (-9.1, 16.4)]),
    ("S", [(8.7, 13.9), (8.9, 13.0), (9.6, 12.4), (10.6, 11.4), (11.7, 10.8), (12.2, 10.7), (12.7, 11.3), (12.6, 12.1), (11.7, 13.2), (10.7, 14.0), (9.7, 14.5), (8.9, 14.4)]),
    ("S", [(12.4, 9.6), (12.5, 8.4), (12.7, 7.4), (13.0, 6.4), (13.4, 5.6), (14.0, 4.7), (14.5, 4.3), (15.2, 4.6), (15.6, 5.7), (15.4, 6.7), (15.0, 7.9), (14.6, 9.0), (14.0, 9.6), (13.0, 9.9)]),
    ("S", [(17.6, -0.7), (18.6, -0.6), (19.0, -1.3), (18.4, -1.9), (17.5, -1.7), (17.3, -1.1)]),
    ("S", [(12.0, -3.8), (12.6, -2.6), (13.0, -2.1), (13.9, -2.2), (14.5, -3.0), (14.0, -4.3), (12.7, -4.9), (12.1, -4.5)]),
    ("S", [(-13.9, 10.6), (-13.3, 11.4), (-12.7, 12.1), (-12.2, 11.9), (-11.5, 11.5), (-11.7, 10.9), (-12.4, 10.0), (-13.1, 9.2), (-13.7, 9.4), (-14.0, 10.0)]),
    ("S", [(15.4, -1.2), (15.4, -0.2), (15.5, 0.6), (16.3, 0.2), (16.5, -0.6), (16.1, -1.7), (15.4, -2.0)]),
    ("S", [(9.5, -8.2), (11.0, -8.7), (12.4, -9.4), (13.4, -10.1), (13.4, -11.4), (12.9, -11.9), (11.7, -11.6), (10.5, -11.0), (9.3, -10.5), (8.6, -9.4), (9.0, -8.7)]),
    ("S", [(-12.2, 13.1), (-11.6, 13.9), (-11.2, 14.3), (-10.4, 14.1), (-9.7, 13.5), (-9.6, 12.7), (-10.5, 12.0), (-11.3, 12.0), (-11.9, 12.4)]),
    ("S", [(6.3, 16.6), (7.3, 16.5), (8.0, 15.9), (8.4, 15.5), (8.2, 14.9), (7.7, 14.4), (6.7, 14.8), (5.9, 15.4), (6.0, 16.1)]),
    ("S", [(16.8, 3.1), (17.4, 3.4), (18.2, 3.6), (18.8, 2.8), (18.5, 1.9), (17.8, 1.5), (16.9, 1.6), (16.6, 2.4)]),
    ("S", [(-12.9, -10.7), (-11.7, -11.2), (-11.3, -12.1), (-12.0, -13.1), (-13.1, -13.4), (-13.7, -12.3), (-14.1, -10.7), (-13.9, -10.0)]),
    ("S", [(-6.5, 12.6), (-6.7, 12.3), (-6.3, 12.1), (-5.8, 12.3), (-6.1, 12.7)]),
    ("S", [(-5.2, 13.6), (-5.3, 13.1), (-5.0, 12.9), (-4.7, 12.9), (-4.3, 13.3), (-4.6, 13.6), (-4.9, 13.8)]),
    ("S", [(-3.1, 13.3), (-3.3, 13.0), (-3.3, 12.7), (-3.0, 12.5), (-2.6, 12.7), (-2.5, 13.1), (-2.7, 13.3)]),
    ("S", [(-1.4, 14.1), (-1.8, 14.1), (-2.0, 13.7), (-2.0, 13.5), (-1.6, 13.3), (-1.3, 13.6), (-1.2, 13.9)]),
    ("S", [(1.1, 14.0), (0.7, 14.0), (0.6, 13.7), (0.9, 13.4), (1.4, 13.5), (1.6, 13.7), (1.4, 14.0)]),
    ("S", [(6.0, 12.6), (4.9, 11.3), (5.1, 11.0), (5.6, 10.8), (6.5, 12.2), (6.3, 12.5)]),
    ("S", [(4.7, 13.1), (4.6, 12.8), (4.7, 12.5), (5.2, 12.6), (5.3, 13.0), (5.0, 13.2)]),
    ("S", [(13.0, -5.9), (12.4, -6.7), (12.2, -7.4), (12.7, -7.7), (13.3, -7.7), (13.7, -7.0), (13.9, -6.4), (13.4, -6.1)]),
    ("S", [(-10.6, 6.4), (-10.9, 6.8), (-11.9, 7.3), (-12.5, 7.2), (-12.4, 6.8), (-11.8, 6.4), (-10.9, 6.1)]),
    ("T", [(4.6, -3.5), (4.4, -2.7), (4.6, -1.8), (5.0, -0.6), (5.2, 0.2), (5.6, 0.9), (6.1, 1.3), (6.9, 1.2), (7.5, 0.8), (8.1, 0.4), (8.3, -0.6), (8.1, -1.4), (7.9, -2.0), (7.9, -2.9), (7.8, -3.6), (7.2, -4.2), (6.6, -4.4), (5.7, -4.4), (5.1, -4.0)]),
    ("T", [(-3.2, -5.4), (-1.8, -5.1), (-0.9, -5.2), (-0.4, -5.9), (-0.6, -6.7), (-1.7, -6.9), (-3.0, -6.8), (-3.3, -6.3)]),
    ("T", [(-1.0, -1.7), (-1.0, -0.7), (-0.5, -0.2), (0.3, -0.2), (1.0, -1.2), (1.4, -1.9), (1.6, -3.3), (1.5, -3.6), (0.6, -3.9), (-0.2, -4.0), (-0.6, -3.6)]),
    ("T", [(-8.2, 0.7), (-8.2, -0.3), (-8.0, -1.3), (-7.7, -2.4), (-7.3, -3.1), (-6.8, -3.8), (-6.1, -4.3), (-5.5, -4.4), (-4.8, -4.2), (-4.6, -3.7), (-4.8, -2.8), (-5.1, -1.8), (-5.4, -1.0), (-5.5, -0.3), (-5.7, 0.3), (-6.2, 0.9), (-7.0, 1.0), (-7.7, 1.0)]),
    ("T", [(5.2, 4.7), (5.0, 6.0), (5.1, 6.6), (4.9, 7.3), (4.9, 8.1), (5.6, 8.7), (6.4, 8.8), (6.9, 8.8), (7.4, 8.3), (7.6, 7.4), (7.9, 6.4), (8.0, 5.4), (8.1, 4.5), (8.0, 3.9), (7.1, 3.4), (6.3, 3.5), (5.9, 3.9)]),
    ("T", [(2.4, -8.4), (2.7, -9.5), (3.1, -10.8), (3.1, -12.1), (3.5, -12.7), (3.8, -12.8), (4.6, -11.7), (5.0, -10.4), (4.9, -9.1), (4.5, -8.0), (3.8, -7.7), (2.9, -7.9)]),
    ("T", [(1.9, -5.2), (2.1, -6.5), (1.9, -7.8), (0.7, -8.2), (0.1, -7.7), (-0.2, -6.5), (-0.4, -5.2), (-0.2, -4.5), (0.6, -4.1), (1.7, -4.2)]),
    ("T", [(-8.4, 4.6), (-7.8, 4.8), (-7.0, 5.0), (-6.1, 5.3), (-4.3, 5.4), (-4.2, 4.7), (-4.3, 3.4), (-4.6, 3.1), (-5.5, 2.9), (-6.4, 2.8), (-7.3, 2.8), (-7.9, 2.9), (-8.4, 3.7)]),
    ("T", [(-9.0, 7.9), (-9.1, 6.9), (-8.8, 6.0), (-8.0, 5.5), (-7.5, 5.5), (-7.0, 5.9), (-6.8, 6.7), (-7.0, 7.4), (-7.2, 8.2), (-7.9, 8.3), (-8.6, 8.2)]),
    ("T", [(-2.1, -3.0), (-2.8, -1.7), (-3.3, -0.5), (-3.6, 0.4), (-3.0, 1.0), (-2.5, 0.8), (-2.2, 0.3), (-1.7, -0.7), (-1.3, -1.7), (-1.0, -2.1), (-0.8, -2.7), (-0.9, -3.3), (-1.6, -3.6)]),
    ("X", [(42.3, 20.9), (42.0, 21.2), (41.3, 21.2), (40.6, 21.0), (39.9, 20.7), (39.6, 20.3), (39.5, 19.8), (39.9, 19.4), (40.7, 19.2), (41.5, 19.5), (42.3, 20.0), (42.5, 20.5)]),
    ("X", [(-39.6, -14.6), (-39.9, -15.1), (-39.8, -15.5), (-39.6, -15.9), (-39.1, -16.1), (-38.8, -16.1), (-38.5, -15.8), (-38.5, -15.3), (-38.7, -14.9), (-39.3, -14.5)]),
]
SH_BLUESTONE = 2.0                      # about 6.6 ft (Wikipedia)
SH_HEEL = 4.7                           # the Heel Stone's height: about 16 ft, from memory (not in the sources read)
SH_STATION = 1.2                        # the Station Stones, estimate


def ring_size(ring):
    """The longest extent of a ring over twelve directions."""
    best = 0.0
    for d in range(0, 180, 15):
        a = math.radians(d)
        us = [x * math.cos(a) + z * math.sin(a) for x, z in ring]
        best = max(best, max(us) - min(us))
    return best


def shrink_to(ring, longest):
    """The outline scaled about its middle so that its longest extent is at most `longest`."""
    s = min(1.0, longest / max(ring_size(ring), 1e-6))
    cx = sum(p[0] for p in ring) / len(ring)
    cz = sum(p[1] for p in ring) / len(ring)
    return scale_ring(ring, s, cx, cz), (cx, cz)


def stonehenge_real(m):
    stone, lintel = "render_grey", "concrete"
    uprights = []
    trilithons = []
    for cls, ring in STONES:
        ring = [tuple(p) for p in ring]
        if cls == "S":
            r, c = shrink_to(ring, 2.8)
            ring_prism(m, stone, r, 0.0, SH_UPRIGHT, roof=lintel)
            uprights.append(c)
        elif cls == "T":
            r, c = shrink_to(ring, 2.8)
            bearing = math.degrees(math.atan2(c[0], c[1]))      # round the horseshoe from the axis (+Z), the tallest to the south-west
            h = 5.0 + 1.3 * (0.5 + 0.5 * math.cos(math.radians(bearing - 180.0)))      # uprights; with a 1 m lintel the pairs stand 6 to 7.3 m
            ring_prism(m, stone, r, 0.0, h, roof=lintel)
            trilithons.append((c, h))
        elif cls == "B":
            ring_prism(m, "render_sage", ring, 0.0, SH_BLUESTONE, roof="render_sage")
        elif cls == "H":
            ring_prism(m, stone, ring, 0.0, SH_HEEL, roof=lintel)
        elif cls == "X":
            ring_prism(m, stone, ring, 0.0, SH_STATION, roof=lintel)
        else:
            ring_prism(m, stone, ring, 0.0, 0.9, roof=lintel)
    # Lintels across neighbouring uprights of the circle, on the west side where the ring is most complete (about six
    # remain; which pairs is stylised): a block 3.2 m long, 1.0 m wide and 0.8 m thick on their tops.
    done = 0
    uprights.sort()
    for i, a in enumerate(uprights):
        for b in uprights[i + 1:]:
            d = math.hypot(b[0] - a[0], b[1] - a[1])
            mx, mz = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
            bearing = math.degrees(math.atan2(mx, mz)) % 360
            if 2.0 <= d <= 4.6 and 200.0 <= bearing <= 330.0 and done < 7:
                ang = math.atan2(b[0] - a[0], b[1] - a[1])
                dx, dz = math.sin(ang) * (d / 2 + 0.5), math.cos(ang) * (d / 2 + 0.5)
                px, pz = -math.cos(ang) * 0.5, math.sin(ang) * 0.5
                ring = [(mx - dx + px, mz - dz + pz), (mx + dx + px, mz + dz + pz), (mx + dx - px, mz + dz - pz), (mx - dx - px, mz - dz - pz)]
                ring_prism(m, lintel, ring, SH_UPRIGHT, SH_LINTEL_TOP)
                done += 1
    # The trilithons' lintels: a block across each pair of the horseshoe's stones that stand 2 to 4.2 m apart.
    pairs = set()
    for i, (a, ha) in enumerate(trilithons):
        near = sorted(((math.hypot(b[0] - a[0], b[1] - a[1]), j) for j, (b, hb) in enumerate(trilithons) if j != i))[:1]
        for d, j in near:
            if 2.0 <= d <= 4.2 and (j, i) not in pairs:
                pairs.add((i, j))
    for i, j in sorted(pairs):
        (a, ha), (b, hb) = trilithons[i], trilithons[j]
        h = min(ha, hb)
        mx, mz = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
        ang = math.atan2(b[0] - a[0], b[1] - a[1])
        dx, dz = math.sin(ang) * (math.hypot(b[0] - a[0], b[1] - a[1]) / 2 + 0.6), math.cos(ang) * (math.hypot(b[0] - a[0], b[1] - a[1]) / 2 + 0.6)
        px, pz = -math.cos(ang) * 0.6, math.sin(ang) * 0.6
        ring = [(mx - dx + px, mz - dz + pz), (mx + dx + px, mz + dz + pz), (mx + dx - px, mz + dz - pz), (mx - dx - px, mz - dz - pz)]
        ring_prism(m, lintel, ring, h, h + 1.0)


SH_LAT, SH_LON = origin_at(lambda m: (stonehenge_real(m), finish(m, SH_ID)), SH_ID, SH_OSM[0], SH_OSM[1], SH_HEADING)


@landmark(
    SH_ID, "Stonehenge",
    "The prehistoric stone circle on Salisbury Plain in Wiltshire, begun about 5,000 years ago: the outer ring of 30 sarsen "
    "uprights about 4.1 m high carrying lintels at 4.9 m, the horseshoe of five trilithons up to about 7.3 m, the smaller "
    "bluestones, the Altar Stone, the Slaughter Stone, the Heel Stone on the axis towards the midsummer sunrise and the Station "
    "Stones, inside a bank 110 m across (the bank is not drawn). Each stone stands where OpenStreetMap maps it; heights are from the published figures.",
    "Stonehenge",
    dict(latitude=SH_LAT, longitude=SH_LON, heading_deg=SH_HEADING, osm="way/37118074"),
    storeys=1, jobs=30, depth_m=4.0)
def stonehenge(m):
    stonehenge_real(m)
    finish(m, SH_ID)


# =============================================================================
# Thames Barrier (docs/LANDMARKS.md 99)
# =============================================================================

TB_ID = "thames-barrier"
TB_OSM = (51.4973462, 0.0371106)        # the middle of the barrier: between the ends of its first and last gates (OSM security_lock ways)
TB_HEADING = 174.6                      # along the barrier from the north bank to the south, the gates' line
TB_BED = -10.0                          # the piers' foundations, below the sea (estimate)
TB_PLATFORM = 7.0                       # the pier platforms, above the sea (estimate)
TB_SHELL = 18.0                         # the stainless steel shells' ridges (estimate)
# The nine piers (OSM ways 4970572-4970600, building=pier): centre (x, z), length across the river (x, with the flow),
# width along the barrier (z), in the real frame (x to the right of the heading, west; z towards the south bank).
TB_PIERS = [(14.4, -146.4, 50.5, 9.9), (11.0, -186.5, 36.7, 8.9), (11.1, -224.9, 36.4, 8.7), (10.6, -104.9, 63.9, 11.7),
            (9.8, -33.0, 65.1, 11.8), (10.1, 39.2, 65.3, 11.4), (9.9, 111.3, 65.0, 11.3), (10.8, 183.3, 63.7, 11.2),
            (14.7, 224.3, 50.0, 8.4)]


def thames_barrier_real(m):
    for cx, cz, length, width in sorted(TB_PIERS, key=lambda p: p[1]):
        x0, x1, z0, z1 = cx - length / 2, cx + length / 2, cz - width / 2, cz + width / 2
        m.box("concrete", x0, x1, TB_BED, TB_PLATFORM, z0, z1)
        # The gate recesses along the pier's sides and the machinery hall under the shell.
        m.box("concrete_dark", x0 + 3.0, x1 - 3.0, TB_PLATFORM, TB_PLATFORM + 3.0, z0 + 0.8, z1 - 0.8)
        # The stainless steel shell: a hipped ridge along the flow, as the real piers' roofs.
        m.gable_roof("zinc", x0 + 2.0, x1 - 2.0, z0 + 0.2, z1 - 0.2, TB_PLATFORM + 3.0, TB_SHELL - TB_PLATFORM - 3.0, along="x", hip=min(10.0, length * 0.2))
        # Windows of the machinery hall at each end.
        m.box("window", x0 + 3.0, x0 + 3.2, TB_PLATFORM + 0.6, TB_PLATFORM + 2.4, cz - 1.5, cz + 1.5)
    # The abutments on the two banks, where the first and last gates meet the river walls.
    for z in (-266.0, 266.0):
        m.box("concrete", -8.0, 40.0, TB_BED, TB_PLATFORM + 1.0, z - 4.0, z + 4.0)
    # The gates lie open in the river bed (below the water): no raised leaves are drawn.


TB_LAT, TB_LON = origin_at(lambda m: (thames_barrier_real(m), finish(m, TB_ID)), TB_ID, TB_OSM[0], TB_OSM[1], TB_HEADING)


@landmark(
    TB_ID, "Thames Barrier",
    "The flood barrier across the Thames at Woolwich, between Silvertown and New Charlton, built 1974 to 1982 and opened in "
    "1984: 520 m across, nine concrete piers with their stainless steel shells and ten rotating steel gates, four of them "
    "navigable spans of 61 m (20.1 m high, 3,700 tonnes each), two of about 30 m and four smaller. Shown with its gates open, "
    "lowered into the river bed: the piers and their shells stand in the water.",
    "Thames Barrier",
    dict(latitude=TB_LAT, longitude=TB_LON, heading_deg=TB_HEADING, osm="way/4970577"),
    structure=dict(datum="sea"),
    storeys=1, jobs=100, depth_m=12.0)
def thames_barrier(m):
    thames_barrier_real(m)
    finish(m, TB_ID)


# =============================================================================
# Emley Moor transmitting station (docs/LANDMARKS.md 22)
# =============================================================================

EM_ID = "emley-moor-transmitter"
EM_OSM = (53.6120648, -1.6644672)       # way 476925020 (Arqiva Tower), the middle of its bounds
EM_H = 330.0                            # 1,084 ft: 275 m of concrete and the mast (Wikipedia gives 319 and 330 m in two places)
EM_SHAFT = 275.0


def emley_real(m):
    """The concrete tower (1969 to 1971): a tapered shaft from the 17.6 m base of the OSM outline to the tower room at 274 m,
    then the 55 m steel mast. The taper, the flared head and the mast's tiers are stylised estimates."""
    m.frustum("concrete", 0.0, 0.0, 12.0, 12.0, 0.0, 4.0, seg=24)
    prof = [(4.0, 8.8), (40.0, 8.0), (100.0, 6.8), (160.0, 5.8), (215.0, 5.0), (245.0, 4.6)]
    revolve(m, lambda i, k: "concrete_light" if i % 6 else "concrete", prof, 24)
    # The tower room: the flared head of eight levels from 245 to 275 m.
    m.frustum("concrete_light", 0.0, 0.0, 4.6, 7.6, 245.0, 252.0, seg=24)
    m.frustum("window", 0.0, 0.0, 7.7, 7.7, 252.0, 256.0, seg=24)
    m.frustum("concrete_light", 0.0, 0.0, 8.0, 8.0, 256.0, 259.0, seg=24)
    m.frustum("window", 0.0, 0.0, 8.0, 8.0, 259.0, 263.0, seg=24)
    m.frustum("concrete_light", 0.0, 0.0, 8.0, 5.0, 263.0, 270.0, seg=24)
    m.frustum("concrete", 0.0, 0.0, 5.2, 5.2, 270.0, 275.0, seg=24)
    # The mast: a lattice of steel from 275 to 330 m, three antenna tiers and the aerial.
    m.tube("paint_white", (0.0, 275.0, 0.0), (0.0, 305.0, 0.0), 2.2, 1.6, seg=8)
    m.tube("paint_silver", (0.0, 305.0, 0.0), (0.0, 322.0, 0.0), 1.6, 0.9, seg=8)
    m.tube("paint_silver", (0.0, 322.0, 0.0), (0.0, EM_H - 0.5, 0.0), 0.9, 0.2, seg=6)
    for y0, y1 in ((282.0, 292.0), (296.0, 306.0), (310.0, 318.0)):
        for k in range(4):
            a = math.pi / 2 * k + math.pi / 4
            m.beam("aluminium", (2.0 * math.cos(a), y0, 2.0 * math.sin(a)), (3.2 * math.cos(a), y1, 3.2 * math.sin(a)), 0.5)
    beacon(EM_ID, m, 0.0, EM_H, 0.0)
    beacon(EM_ID, m, 0.0, 275.0, 5.4)


EM_LAT, EM_LON = origin_at(lambda m: (emley_real(m), finish(m, EM_ID)), EM_ID, EM_OSM[0], EM_OSM[1], 0.0)


@landmark(
    EM_ID, "Emley Moor transmitting station",
    "The Arqiva transmitter above Huddersfield in West Yorkshire, 330 m tall and the tallest freestanding structure in the "
    "United Kingdom: a tapered concrete tower of 1971 (275 m) with its tower room and a steel mast on top. It broadcasts "
    "digital television (seven multiplexes in the published table), FM and DAB radio to Yorkshire; its analogue television closed "
    "in 2011.",
    "Emley Moor transmitting station",
    dict(latitude=EM_LAT, longitude=EM_LON, heading_deg=0.0, osm="way/476925020"),
    # Wikipedia's tables: 7 digital TV multiplexes at 5 to 174 kW, FM 106.2 MHz at 2.35 kW, 4 DAB multiplexes at 5 to 10 kW.
    # The ranges are design values for open ground (the game cuts them to the radio horizon); the 6 radio services count
    # the FM station and the 4 DAB multiplexes and Capital Yorkshire, and no mobile service was verified.
    broadcast=dict(antenna_height_m=320.0, tv_range_km=90.0, tv_erp_kw=174.0, tv_channels=7,
                   radio_range_km=70.0, radio_erp_kw=10.0, radio_stations=6),
    storeys=1, jobs=20, depth_m=10.0)
def emley_moor(m):
    emley_real(m)
    finish(m, EM_ID)



# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_uk.py")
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
    b = a.get("broadcast")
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
    return text + "\n" + "\n".join(lines) + EXTRA.get(a["id"], "")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    # Lamps are collected while the models are built: start afresh for each run.
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_uk.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
