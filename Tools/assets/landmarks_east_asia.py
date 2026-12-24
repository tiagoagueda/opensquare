#!/usr/bin/env python3
"""Generates the base game's landmarks of East Asia (China, Hong Kong and South Korea).

    python3 Tools/assets/landmarks_east_asia.py [--list]

core.landmarks-east-asia: unique landmarks that stand for real structures in East Asia outside Japan (which has its own pack,
core.landmarks-jp), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a map
made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entries 162, 165, 166, 168, 169, 171 and 173). Built as landmarks_north_europe.py is; the models are original
and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources, read on 8 December 2026 (entries 166, 168, 169 and 173 on 23 December 2026): Wikidata (through the query service) for heights and dates; OpenStreetMap (the API) for the
geometry (positions, outlines, lengths) and the roads and railways on the bridge. A figure marked "Estimated" is in neither;
structural detail (spans, piers, bands) is stylised. Names are the usual English (romanised) ones; the Chinese and Korean ones come
later as the assets' own translations (#821).

- Oriental Pearl Tower, Lujiazui, Shanghai (East China Architectural Design & Research Institute; rights: a firm's design, see
  LANDMARKS_WORLD.md "Rights"). Wikidata: 468 m (OSM's mast, way 524270641, ends at 468 m too); Wikidata's only date is an
  inception of 1998, so the description gives no year. OSM: way 40778038 (the tower's base, 88.8 by 101.8 m, a triangle with rounded
  corners; it tags television and radio, communication:television and communication:radio, and the opening hours 08:00 to
  21:30), and its 3D parts, whose heights OSM marks "estimated" (note:height): three columns 9.4 m across, 9.2 m from the axis, to
  275 m (ways 520990194 to 520990196); three inclined legs 7 by 6.1 m from feet 54.5 m out, bearing 22, 138 and 262 degrees, to
  the axis at 80 to 92 m (ways 524195839, 524195845, 524195878 and those above them); the lower sphere 48.7 m across, 72 to 120.9 m,
  its red glass band 89.9 to 103 m (ways 524195888, 524195899); six small spheres 20.7 by 24.1 m between 118.6 and 238.7 m (ways
  524195879 to 524195884); the middle sphere, 39.5 m across, 252.9 to 297.1 m (ways 525617218 to 524195914); the top sphere 340.4
  to 355 m (way 524270644); the mast 9.4 m across from 275 m, 5.3 m from 347.7 m and 3.2 m from 406.2 m to the 468 m (ways
  524270641 to 524270643). The origin is the parts' common centre; the heading is the first leg's bearing, 22 degrees. The legs'
  real bearings are not 120 degrees apart, so the model is drawn in real axes and mirrored. Estimated: the base's height (8 m),
  the antenna's height for broadcasting (450 m), the ranges (game-design values), the ticket and the visitors. RIGHTS: a firm's
  design of 1994; the model is the spheres, columns and legs of the published overall dimensions, plain, not a replica; the owner
  must do the rights check before release.
- Nanjing Yangtze River Bridge, Nanjing (1968). Wikidata: 6 772 m, longest span 160 m, opened 30 September 1968 (Wikidata gives
  no height). A steel truss
  over the Yangtze carries a road on top and a railway inside. OSM: way 756599299 (the river bridge's outline, 1 672 m along its
  middle line, 23 to 24.5 m wide); the railway, the Beijing-Shanghai line (Jinghu), two tracks drawn as one way each,
  railway=rail, usage=main, gauge 1435, electrified=contact_line, 25 000 V 50 Hz, maxspeed 140, passenger_lines 2: ways
  385362711 and 385362712 (the north approach, 3 234 m, bridge=yes), 385361535 and 385361536 (the river bridge, 2 128 and 2 145 m)
  and 385361532 and 385361533 (the south approach, 1 439 and 1 422 m), every one tagged the same from end to end; the bridge's
  rail is 6 802 m along their middle line (Wikidata: 6 772 m). The road, highway=trunk, motorroad=yes, foot=yes, two lanes
  each way, oneway: ways 313911853 (1 956 m) and 313911856 (1 915 m) over the rail from 1 011 m north-west of the outline's middle
  to 945 m south-east of it; there they leave the railway on curved approach viaducts of their own (ways 313911854, 153998211,
  27797260 and 60211595 at the north end, 313911855, 81370525, 158968776 and 81354419 at the south end: two lanes each way where
  tagged; 153998211 and 60211595 carry no lane count). The alignment is the middle line between the two tracks (points every 50
  to 200 m along them); the chainage runs from the north (Pukou) end to the south (Nanjing) end, bearing 121 degrees. Built here:
  the double-deck stretch alone (1 956 m, the road on top, the railway under it), where OSM's road ways ride on the railway. The
  approaches are not built: the railway's approach viaducts (1 617 + 1 789 m on the Pukou bank, 1 440 m on the Nanjing bank) and
  the road's own curved approach viaducts are left to ordinary viaducts snapped to the deck's ends in the game (#925); the
  alignment keeps the railway's whole line so the stretch stands where it does. OSM maps no piers, so the spans are Wikidata's:
  estimated, ten of 160 m centred on the outline. Also estimated: the truss's depth (16 m from the road to the lower chord) and its
  width (14 m between the trusses), the road's width (the outline's, 23.7 m, with footways 3 m wide inside the parapets), the
  levels (the rail 30 m above the sea on the double-deck stretch, the road 15 m above the rail), the river piers, the lamps and the
  lane width (3.5 m). The two bridgehead towers at each end of the river bridge are not drawn.
- N Seoul Tower, Namsan, Seoul (1980; rights: no designer recorded, see LANDMARKS_WORLD.md "Rights"). Wikidata: 236.83 m (the
  height used; OSM's shaft, way 370286010, is tagged 236.7 m), opened 1980. OSM: relation 16474080 (the base building, 63.1 by 68.9 m, and the opening hours, 10:00 to 23:00) and its 3D parts: the
  shaft 5.6 m across (way 370286010, to 236.7 m with a pyramidal top from 112 m), the observatory's glass drum 23.5 m across from 88
  to 100 m (way 1214950323) and the drum 16.9 m across from 100 to 112 m (way 1214950322). The origin is the shaft's centre, heading 0
  (north). Broadcasting: OSM tags none. The tower's operator, YTN (seoulytn.ytn.co.kr/en/intro/index, read 8 December 2026),
  says it carried the antennas of KBS, MBC, SBS, TBS and Gugak FM until analogue television ended in 2012 and "continues to serve
  as a transmission tower for KBS, SBS and terrestrial DMB operators"; ko.wikipedia "N서울타워" (read 8 December 2026, its
  tables uncited) lists two FM stations on it, Kookbang FM (the armed forces' station, 96.7 MHz, 2 kW) and Gugak FM (99.1 MHz,
  5 kW), and OhmyNews (1 October 2010) describes KBS's Namsan transmitting station in the tower with the armed forces' FM and DMB
  transmitters. So [broadcast] declares television (3 channels: KBS 1TV, KBS 2TV and SBS) and FM radio (2 stations). No
  regulator's register (the RRA's or the KCC's) was found that could be read, so no ERP is given. Estimated: the
  antennas' height (230 m, on the mast), the ranges (TV 50 km and FM 40 km, conservative: Seoul's main transmitters are
  elsewhere, Namsan is one site of several); and the base building's height (10 m, as its hull), the shape above 112 m (a
  concrete top to 150 m, then the banded mast), the ticket and the visitors. RIGHTS: the designer is not recorded
  and the tower is from 1980; the model is a plain shaft, drums and mast from the published overall dimensions, not a replica; the
  owner must do the rights check before release.
- Hall of Prayer for Good Harvests, Temple of Heaven, Beijing (1420, rebuilt after the fire of 1889). Wikidata Q125445 (the whole
  temple): no height. OSM way 43921139: the hall, an outline 28.7 m across, height 38 (used), start_date 1420, its opening hours
  (summer's, 08:00 to 17:30, closed on Mondays; the model keeps them all year); the axis, 177.8 degrees, is the precinct walls' (ways
  43921128 and 43921131). OSM maps no terrace: its three tiers, 91, 80 and 68 m across and 5.6 m high, are visitbeijing.com.cn's
  (article 48BMl7OxIpo); the hall's 24.2 m across its walls is english.beijing.gov.cn's (which gives 38.2 m of height). Its 38 m are
  taken to the finial's top from the ground, the terrace included. Estimated: the eaves' levels and widths above the lowest one (OSM's
  outline), the flights of steps' widths and runs, the ticket and the visitors. Stylised: the painted beams, the lattices, the tile
  rolls, the name board, left blank.
- Tiananmen, Beijing. Wikidata Q83973: 32 m high (used), 66 m long. OSM relations 8847696 and 8847697: the platform, 117.7 by 38.8 m
  and 13 m high, with crossings of its outline at five passages; the building parts on it: the columned lower storey, 54.5 by 25.6 m
  (way 637830318), the lower roof, 64.5 by 35.6 m, from 21 to 24 m (ways 637830317, 637830305, 637830311, 637830304), the upper
  one, 54.5 by 25.6 m, from 27 to 29 m (ways 637830229, 637830191, 637830205, 637830181) and its ridge at 35 m (way 637830242), and two small
  guard rooms, 14.3 by 8.6 m (ways 637830905 and 637830906). The parts' heights above the platform are scaled so the top is
  Wikidata's 32 m. All is drawn about the outline's middle: OSM's gatehouse stands 1.1 m and its passages 3.4 m to one side of it.
  Estimated: the passages' sizes, the hours, ticket and visitors. Stylised: the colonnade, lanterns, tile rolls and the ridge's ends;
  the portrait, the two slogans, the emblem and the flags are left out.
- Sungnyemun (Namdaemun), Seoul (1390s, burnt 2008, restored 2013). Wikidata Q465345: no height. OSM relation 10647050: the gate's
  outline, 34.0 by 21.2 m (drawn as the paved apron); way 767663123: the roof, 30.3 by 16.7 m. The heights are two Korean papers':
  20.3 m from the base's foot to the upper storey's top, the stone base 8.08 to 8.36 m high, the lower floor 173 m2 with five bays by two
  (koreascience.kr, CFKO200934939671192, 2009), and the base 29.4 by 11.9 m (a paper of 2008 on the fire, which gives it 6.7 m); the ridge,
  16.6 m since the restoration, is ancient-history-sites.com's. Estimated: the arch's size (as wide as high), the upper floor's plan and
  its roof's (27.2 by 15.2 m), the hours and visitors. The stretches of city wall beside it are not built.
- Tsing Ma Bridge, Hong Kong (1997). Wikidata Q16396: towers 206 m, 2 160 m long, main span 1 377 m, opened 22 May 1997. OSM way
  635348630 (the outline, 2 179 m along its axis, about 34.3 m wide along the main span; the deck is drawn 41 m wide, as
  en.wikipedia and Structurae give it, and narrower between the towers' legs and at the Tsing Yi anchorage), ways 916956799 and
  916956800 (the pylons, 53.8 by 16 m, height 206, 1 378 m apart). The upper deck: ways 1184210809, 1184210810, 384528534, 1184210808 and
  517711052, highway=motorway, three lanes each way, maxspeed 80, foot=no. The covered lower deck: the Lantau and Airport
  Railway, ways 517711049 and 517711050, railway=subway, one track each, 4.6 m apart, gauge 1432, contact_line 1 500 V DC; and two
  roads of one lane, maxspeed 50, way 517711051 (one way, to Lantau) and way 517711048 (oneway=reversible), for maintenance and
  high winds. The Highways Department's factsheet (hyd.gov.hk, e_Tsing_Ma_Bridge.pdf) gives the spans from the west: 63, 76.5 and 355.5 m
  on Ma Wan, 1 377 m, four of 72 m on Tsing Yi, and the railway's 135 km/h. Its drawing hangs the 355.5 m Ma Wan side span and the main span
  from the cables and stands the Tsing Yi spans on piers (en.wikipedia says the same of Tsing Yi). The hangers are 18 m apart (a Taylor &
  Francis chapter). One straight piece, abutment to abutment. OSM's upper roads fork into the Tsing Yi interchange's slip roads over
  the last 150 m; the model keeps three lanes each way to the end. OSM tags no hours for the reversible road: the deck takes those the map
  importer gives such a road (12:00 to 20:00 the other way). The game opens the lower roads to everybody. Estimated: the levels (the road
  69.7 m above the sea at mid-span for 62 m of clearance, falling 6 m to the towers), the deck's depth (7.7 m), the lanes'
  width (3.5 m), the cables' planes and sag, the cross beams, piers and anchorages, the lamps.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord, lane_lines, lerp_table, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_east_asia.py"

PACK_ID = "core.landmarks-east-asia"
PACK = dict(
    name="Landmarks of East Asia",
    description="Unique landmarks of China, Hong Kong and South Korea at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of East Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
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


def attraction(capacity, open_h, close_h, ticket, stay, outdoor=False, days="daily"):
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {num(open_h) if open_h != int(open_h) else int(open_h)}",
        f"close = {num(close_h) if close_h != int(close_h) else int(close_h)}",
        f"days = {quote(days)}",
    ] + ([f"ticket = {ticket}"] if ticket else []) + [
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

def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def banded(m, y0, y1, r0, r1, bands, seg=12):
    """A mast in alternate aviation red and white bands, red at both ends, tapering from r0 to r1."""
    for k in range(bands):
        ya = y0 + (y1 - y0) * k / bands
        yb = y0 + (y1 - y0) * (k + 1) / bands
        ra = r0 + (r1 - r0) * k / bands
        rb = r0 + (r1 - r0) * (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "trim_white", 0, 0, ra, rb, ya, yb, seg=seg)


def clean(v):
    return round(v, 4) + 0.0


def rot(cx, cz, bearing_deg, x, z):
    """The point (x, z) of a frame whose +Z points along the bearing (degrees clockwise from +Z), its origin at (cx, cz)."""
    a = math.radians(bearing_deg)
    return (clean(cx + x * math.cos(a) + z * math.sin(a)), clean(cz - x * math.sin(a) + z * math.cos(a)))


def obox(m, mat, cx, cz, bearing_deg, x0, x1, y0, y1, z0, z1):
    """A box in a frame turned to the bearing about (cx, cz)."""
    c = [rot(cx, cz, bearing_deg, x, z) for x, z in ((x0, z0), (x1, z0), (x1, z1), (x0, z1))]
    m.solid(mat, [(x, y0, z) for x, z in c] + [(x, y1, z) for x, z in c],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def lathe(m, profile, seg, cx=0.0, cz=0.0):
    """A surface of revolution without inner caps: profile [(r, y, material of the band up to the next point)], going up the outside."""
    ring = [(math.sin(2 * math.pi * (k + 0.5) / seg), math.cos(2 * math.pi * (k + 0.5) / seg)) for k in range(seg)]
    for (r0, y0, mat), (r1, y1, _) in zip(profile, profile[1:]):
        for k in range(seg):
            (s0, c0), (s1, c1) = ring[k], ring[(k + 1) % seg]
            pts = [(cx + r0 * s0, y0, cz + r0 * c0), (cx + r0 * s1, y0, cz + r0 * c1), (cx + r1 * s1, y1, cz + r1 * c1),
                   (cx + r1 * s0, y1, cz + r1 * c0)]
            if r0 < 1e-6:
                pts = pts[1:]
            elif r1 < 1e-6:
                pts = pts[:3]
            rm, sm, cm = (r0 + r1) / 2, (s0 + s1) / 2, (c0 + c1) / 2
            dr, dy = r1 - r0, y1 - y0                      # the outside is to the right of the way up: (dy, -dr)
            m.face(mat, pts, (cx + (rm - dy) * sm, (y0 + y1) / 2 + dr, cz + (rm - dy) * cm))


def arched_block(m, mat, x0, x1, y0, y1, z0, z1, arches, steps=8):
    """A block with arched passages right through it along Z: arches [(cx, half width, springing, crown)], in x order."""
    at = x0
    for cx, hw, spring, crown in arches:
        m.box(mat, at, cx - hw, y0, y1, z0, z1)
        for k in range(steps):
            a0, a1 = math.pi * k / steps, math.pi * (k + 1) / steps
            xa, ya = cx - hw * math.cos(a0), spring + (crown - spring) * math.sin(a0)
            xb, yb = cx - hw * math.cos(a1), spring + (crown - spring) * math.sin(a1)
            m.solid(mat, [(xa, ya, z0), (xb, yb, z0), (xb, y1, z0), (xa, y1, z0), (xa, ya, z1), (xb, yb, z1), (xb, y1, z1), (xa, y1, z1)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (2, 3, 7, 6)])
        at = cx + hw
    m.box(mat, at, x1, y0, y1, z0, z1)


def arch_trim(m, mat, cx, hw, spring, crown, w, z0, z1, y0=0.0, steps=8):
    """The stone ring round an arch's mouth, w wide, from z0 to z1."""
    for s in (-1, 1):
        xa, xb = sorted((cx + s * hw, cx + s * (hw + w)))
        m.box(mat, xa, xb, y0, spring, z0, z1)
    for k in range(steps):
        p = []
        for a in (math.pi * k / steps, math.pi * (k + 1) / steps):
            p.append((cx - hw * math.cos(a), spring + (crown - spring) * math.sin(a)))
            p.append((cx - (hw + w) * math.cos(a), spring + (crown - spring + w) * math.sin(a)))
        q = [p[0], p[2], p[3], p[1]]
        m.solid(mat, [(x, y, z0) for x, y in q] + [(x, y, z1) for x, y in q],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# Tiled roofs of East Asia: concave slopes whose eaves lift at the corners. A tier is a list of rings (half width, half depth,
# height, corner lift), from the eave up; a ring's points go round its rectangle, `n` a side.

def eave_y(t, y, lift):
    return y + lift * t * t * t * t


def ring_points(hw, hd, y, lift, n):
    p = []
    for k in range(n):
        t = -1 + 2 * k / n
        p.append((hw * t, eave_y(t, y, lift), hd))
    for k in range(n):
        t = -1 + 2 * k / n
        p.append((hw, eave_y(t, y, lift), -hd * t))
    for k in range(n):
        t = -1 + 2 * k / n
        p.append((-hw * t, eave_y(t, y, lift), -hd))
    for k in range(n):
        t = -1 + 2 * k / n
        p.append((-hw, eave_y(t, y, lift), hd * t))
    return p


def loft(m, mat, ra, rb, inner):
    """The surface between two rings of as many points, facing away from the point `inner`; faces of no area are left out."""
    def tri(a, b, c):
        u, v = [b[i] - a[i] for i in range(3)], [c[i] - a[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        if math.sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]) > 1e-4:
            m.face(mat, [a, b, c], inner)
    k = len(ra)
    for i in range(k):
        j = (i + 1) % k
        tri(ra[i], ra[j], rb[j])
        tri(ra[i], rb[j], rb[i])


def slope(e, t, y0, y1, steps=4, lift=0.0, sag=0.45):
    """The rings of a tier from the eave e (hw, hd) to the top t (hw, hd): the concave slope of a tiled roof."""
    out = []
    for k in range(steps + 1):
        f = k / steps
        out.append((e[0] + (t[0] - e[0]) * f, e[1] + (t[1] - e[1]) * f, y0 + (y1 - y0) * ((1 - sag) * f + sag * f * f), lift * (1 - f) * (1 - f)))
    return out


def rib(m, mat, pts, along_x, w=0.16, h=0.13):
    """A tile roll up the slope through pts: two faces a stretch; along_x: the roll's width lies along X."""
    for a, b in zip(pts, pts[1:]):
        for s in (-1, 1):
            d = (s * w, 0.0) if along_x else (0.0, s * w)
            foot = [(p[0] + d[0], p[1] - 0.02, p[2] + d[1]) for p in (a, b)]
            crest = [(p[0], p[1] + h, p[2]) for p in (a, b)]
            m.face(mat, [foot[0], foot[1], crest[1], crest[0]], ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - 5.0, (a[2] + b[2]) / 2))


def tile_ribs(m, mat, rings, pitch, w=0.16, h=0.13):
    """Rolls of tiles straight up each of a tier's four slopes, from the eave to the top or the hip."""
    for along_x in (True, False):
        side = 0 if along_x else 1
        half = rings[0][side]
        n = int((half - 0.3) / pitch)
        for i in range(-n, n + 1):
            c = i * pitch
            for s in (-1, 1):
                pts = []
                for r0, r1 in zip(rings, rings[1:] + [None]):
                    if abs(c) > r0[side]:
                        break
                    y = eave_y(c / r0[side] if r0[side] > 0 else 0.0, r0[2], r0[3])
                    pts.append((c, y, s * r0[1 - side]))
                    if r1 and abs(c) > r1[side]:
                        f = (r0[side] - abs(c)) / (r0[side] - r1[side])
                        pts.append((c, r0[2] + r0[3] + (r1[2] + r1[3] - r0[2] - r0[3]) * f, s * (r0[1 - side] + (r1[1 - side] - r0[1 - side]) * f)))
                if not along_x:
                    pts = [(z, y, x) for x, y, z in pts]
                rib(m, mat, pts, along_x, w, h)


def tiled_tier(m, rings, wall, tile, roll, ridge, soffit, fascia, pitch=1.2, n=8, thick=0.35, hip=0.45, soffit_y=None):
    """One tier of a tiled roof: its slopes, tile rolls and hip ridges, the eaves' edge and the soffit in to the wall (hw, hd)."""
    pts = [ring_points(*r, n) for r in rings]
    low = (0.0, rings[0][2] - 60.0, 0.0)
    for a, b in zip(pts, pts[1:]):
        loft(m, tile, a, b, low)
    tile_ribs(m, roll, rings, pitch)
    hw, hd, y, lift = rings[0]
    under = ring_points(hw - 0.05, hd - 0.05, y - thick, lift, n)
    loft(m, fascia, under, pts[0], (0.0, y, 0.0))
    top = soffit_y if soffit_y is not None else y + 0.1
    loft(m, soffit, under, ring_points(wall[0], wall[1], top, 0.0, n), (0.0, y + 60.0, 0.0))
    for sx in (-1, 1):
        for sz in (-1, 1):
            for r0, r1 in zip(rings, rings[1:]):
                m.beam(ridge, (sx * r0[0], r0[2] + r0[3] + 0.1, sz * r0[1]), (sx * r1[0], r1[2] + r1[3] + 0.1, sz * r1[1]), hip)


# =============================================================================
# Oriental Pearl Tower, Shanghai (rights: model stylised from published overall dimensions only)
# =============================================================================

PEARL_ID = "oriental-pearl-tower"
PEARL_H = 468.0
PEARL_LAT, PEARL_LON = 31.2418923, 121.4952609      # the 3D parts' common centre (way 40778038's area)
PEARL_HEADING = 22.0                                # the first leg's bearing
# East and north metres from the centre (OSM ways named in the docstring): the legs' feet and tops, the columns.
PEARL_FEET = [(20.4, 50.6), (36.5, -40.5), (-54.1, -7.7)]
PEARL_LEG_TOPS = [(2.6, 6.7), (4.8, -5.3), (-7.3, -0.8)]
PEARL_COLUMNS = [(-5.6, 7.3), (9.0, 1.7), (-3.4, -8.5)]
# The base (way 40778038): the convex hull of its outline, east and north metres from the centre.
PEARL_BASE = [(-57.8, -8.4), (-57.5, -9.3), (-56.8, -10.1), (-56.0, -10.7), (36.2, -43.9), (37.2, -44.0), (38.2, -43.8),
              (39.1, -43.2), (39.7, -42.4), (40.0, -41.4), (40.0, -40.4), (23.7, 51.3), (23.5, 52.3), (22.9, 53.2), (22.2, 53.8),
              (21.2, 54.2), (20.2, 54.2), (19.3, 53.9), (18.4, 53.3), (-56.8, -5.6), (-57.5, -6.4), (-57.8, -7.4)]
PEARL_BASE_H = 8.0


def pearl_real(m):
    h = PEARL_HEADING
    base = [real_xz(e, n, h) for e, n in PEARL_BASE]
    poly_prism(m, "concrete_light", base, 0.0, PEARL_BASE_H - 1.0)
    poly_prism(m, "glass", [(x * 0.97, z * 0.97) for x, z in base], PEARL_BASE_H - 1.0, PEARL_BASE_H)
    # The three columns to the middle sphere and the three inclined legs to the lower sphere.
    for e, n in PEARL_COLUMNS:
        x, z = real_xz(e, n, h)
        m.frustum("concrete_light", x, z, 4.7, 4.7, 0.0, 275.0, seg=12)
    for (fe, fn), (te, tn) in zip(PEARL_FEET, PEARL_LEG_TOPS):
        fx, fz = real_xz(fe, fn, h)
        tx, tz = real_xz(te, tn, h)
        m.cbox("concrete", fx, fz, 8.0, 8.0, 0.0, 9.2)
        m.tube("concrete_light", (fx, 4.6, fz), (tx, 85.7, tz), 3.3, 3.3, seg=10)
    # The lower sphere (48.7 m across, 72 to 120.9 m) and its red glass band (89.9 to 103 m).
    m.ellipsoid("paint_silver", 0.0, 96.45, 0.0, 24.35, 24.45, 24.35, seg=20, rings=10)
    m.frustum("bridge_red", 0, 0, 24.5, 24.5, 89.9, 103.0, seg=20)
    # The six small spheres between the lower and the middle one.
    for y in (122.55, 144.95, 167.35, 189.85, 212.25, 234.75):
        m.ellipsoid("bridge_red", 0.0, y, 0.0, 11.2, 3.95, 11.2, seg=16, rings=5)
    # The middle sphere (39.5 m across, 252.9 to 297.1 m) and its band.
    m.ellipsoid("paint_silver", 0.0, 275.0, 0.0, 19.75, 22.1, 19.75, seg=20, rings=10)
    m.frustum("bridge_red", 0, 0, 19.9, 19.9, 263.5, 286.5, seg=20)
    # The mast: 9.4 m, 5.3 m and 3.2 m across, the top sphere on it.
    m.frustum("concrete_light", 0, 0, 4.7, 4.7, 275.0, 347.7, seg=12)
    m.frustum("paint_silver", 0, 0, 2.65, 2.65, 347.7, 406.2, seg=10)
    m.frustum("steel", 0, 0, 1.6, 0.6, 406.2, PEARL_H, seg=8)
    m.ellipsoid("paint_silver", 0.0, 347.7, 0.0, 7.3, 7.3, 7.3, seg=14, rings=7)
    m.frustum("bridge_red", 0, 0, 7.4, 7.4, 344.7, 350.8, seg=14)
    beacon(PEARL_ID, m, 0.0, PEARL_H - 1.0, 0.0)
    for y in (297.0, 406.0):
        for s in (-1, 1):
            beacon(PEARL_ID, m, s * (2.7 if y > 300 else 5.0), y, 0.0)


def pearl_build(m):
    pearl_real(m)
    finish(m, PEARL_ID)


PEARL_LAT2, PEARL_LON2 = origin_at(pearl_build, PEARL_ID, PEARL_LAT, PEARL_LON, PEARL_HEADING)


@landmark(
    PEARL_ID, "Oriental Pearl Tower",
    "Shanghai's television tower in Lujiazui on the Huangpu, 468 m: three columns and three inclined legs carry a sphere nearly 50 m "
    "across near the foot and another 40 m across at 275 m, with six small spheres between them and a small one high on the "
    "mast, all silver with bands of red glass; it broadcasts television and radio. Open to visitors. The model is a stylised mass "
    "from the published overall dimensions, not a replica.",
    "Oriental Pearl Tower",
    dict(latitude=PEARL_LAT2, longitude=PEARL_LON2, heading_deg=PEARL_HEADING, osm="way/40778038"),
    broadcast=dict(antenna_height_m=450.0, tv_range_km=70.0, radio_range_km=70.0),
    storeys=6, jobs=300, basement_levels=1, depth_m=8.0)
def oriental_pearl_tower(m):
    pearl_build(m)


EXTRA[PEARL_ID] = attraction(capacity=12000, open_h=8, close_h=21.5, ticket=25, stay=120)    # OSM's hours; ticket and visitors estimated


# =============================================================================
# N Seoul Tower, Namsan (rights: model stylised from published overall dimensions only)
# =============================================================================

SEOUL_ID = "n-seoul-tower"
SEOUL_H = 236.83
SEOUL_LAT, SEOUL_LON = 37.5511984, 126.9882223      # the shaft's centre (way 370286010)
SEOUL_HEADING = 0.0
# The base building (way 1214950317, relation 16474080's outline): its convex hull, east and north metres from the shaft.
SEOUL_BASE = [(-36.1, -0.5), (-27.0, -30.9), (31.3, -14.8), (35.7, -9.1), (32.1, 11.2), (11.6, 44.7), (5.5, 43.1), (-27.2, 34.4)]
SEOUL_BASE_H = 10.0


def seoul_real(m):
    base = [real_xz(e, n, SEOUL_HEADING) for e, n in SEOUL_BASE]
    poly_prism(m, "concrete_light", base, 0.0, 4.0)
    poly_prism(m, "glass", base, 4.0, SEOUL_BASE_H - 1.0)
    poly_prism(m, "concrete_light", base, SEOUL_BASE_H - 1.0, SEOUL_BASE_H)
    m.frustum("concrete_light", 0, 0, 2.8, 2.8, 0.0, 88.0, seg=16)                       # the shaft, 5.6 m across
    for k in range(4):                                                                   # four ribs up the shaft (stylised)
        a = math.pi / 2 * k
        m.box("concrete", 2.6 * math.cos(a) - 0.5, 2.6 * math.cos(a) + 0.5, SEOUL_BASE_H, 86.0, 2.6 * math.sin(a) - 0.5, 2.6 * math.sin(a) + 0.5)
    m.frustum("concrete", 0, 0, 2.8, 11.75, 82.0, 88.0, seg=16)
    m.frustum("glass", 0, 0, 11.75, 11.75, 88.0, 99.4, seg=16)                         # the observatory, 23.5 m across
    m.frustum("concrete_light", 0, 0, 12.0, 12.0, 99.4, 100.0, seg=16)
    m.frustum("glass", 0, 0, 8.45, 8.45, 100.0, 111.4, seg=16)                         # the drum above, 16.9 m across
    m.frustum("concrete_light", 0, 0, 8.7, 8.7, 111.4, 112.0, seg=16)
    m.frustum("concrete_light", 0, 0, 2.8, 1.9, 112.0, 150.0, seg=12)
    banded(m, 150.0, SEOUL_H - 1.0, 1.4, 0.35, 7)
    m.frustum("steel", 0, 0, 0.1, 0.0, SEOUL_H - 1.0, SEOUL_H, seg=6)
    beacon(SEOUL_ID, m, 0.0, SEOUL_H - 2.0, 0.0)
    for s in (-1, 1):
        beacon(SEOUL_ID, m, s * 2.0, 149.0, 0.0)


def seoul_build(m):
    seoul_real(m)
    finish(m, SEOUL_ID)


SEOUL_LAT2, SEOUL_LON2 = origin_at(seoul_build, SEOUL_ID, SEOUL_LAT, SEOUL_LON, SEOUL_HEADING)


@landmark(
    SEOUL_ID, "N Seoul Tower",
    "Seoul's communication and observation tower on the summit of Namsan, opened to the public in 1980, 236.83 m: a slender "
    "concrete shaft with the observatory's glass drums 88 to 112 m up and a mast above, over a plaza building at its foot. "
    "KBS and SBS television and two FM stations broadcast from it. Open to visitors. The model is a stylised mass from the "
    "published overall dimensions, not a replica.",
    "N Seoul Tower",
    dict(latitude=SEOUL_LAT2, longitude=SEOUL_LON2, heading_deg=SEOUL_HEADING, osm="relation/16474080"),
    broadcast=dict(antenna_height_m=230.0, tv_range_km=50.0, tv_channels=3, radio_range_km=40.0, radio_stations=2),
    storeys=4, jobs=150, basement_levels=1, depth_m=8.0)
def n_seoul_tower(m):
    seoul_build(m)


EXTRA[SEOUL_ID] = attraction(capacity=8000, open_h=10, close_h=23, ticket=15, stay=90)     # OSM's hours; ticket and visitors estimated


# =============================================================================
# Temple of Heaven, Beijing: the Hall of Prayer for Good Harvests (1420, rebuilt 1890)
# =============================================================================

HALL_ID = "hall-of-prayer-for-good-harvests"
HALL_H = 38.0                                      # OSM, way 43921139 (Wikidata has none)
HALL_HEADING = 177.8                               # the precinct walls' axis (ways 43921128, 43921131); the front is the south
HALL_LAT, HALL_LON = 39.8822511, 116.4066238       # the middle of the hall's outline
HALL_EAVE = 14.35                                  # the lowest eave's radius: OSM's outline, 28.7 m across
HALL_WALL = 12.1                                   # the hall's walls: 24.2 m across (english.beijing.gov.cn)
HALL_TERRACE = [(45.5, 0.0, 1.87), (40.0, 1.87, 3.74), (34.0, 3.74, 5.6)]    # radius, foot, top: visitbeijing.com.cn's 91, 80, 68 and 5.6 m
# The flights of steps on each tier: (bearing, sideways offset, width). Three on the south and north, one on the east and west.
HALL_STEPS = [(0.0, 0.0, 7.0), (0.0, 11.5, 4.0), (0.0, -11.5, 4.0), (90.0, 0.0, 4.5), (180.0, 0.0, 7.0), (180.0, 11.5, 4.0),
              (180.0, -11.5, 4.0), (270.0, 0.0, 4.5)]
HALL_RUN = 3.4                                     # each flight's length on the ground (estimate)


def hall_flight(m, r, y0, y1, bearing_deg, off, w):
    """A flight of nine steps from the edge of a tier (radius r) down to the one below, between sloping cheeks; the middle ones
    have the carved ramp between two runs of steps."""
    foot = math.sqrt(r * r - (abs(off) + w / 2) * (abs(off) + w / 2)) - 0.3
    z0 = math.sqrt(r * r - off * off)
    for k in range(9):
        obox(m, "concrete_light", 0, 0, bearing_deg, off - w / 2, off + w / 2, y0, y1 - (y1 - y0) * k / 9, foot if k == 0 else z0 + HALL_RUN * (k - 1) / 9,
             z0 + HALL_RUN * k / 9 if k else z0)
    for s in (-1, 1):
        xs = sorted((off + s * w / 2, off + s * (w / 2 + 0.35)))
        side = [(foot, y0), (foot, y1 + 1.0), (z0, y1 + 1.0), (z0 + HALL_RUN, y0 + 1.0), (z0 + HALL_RUN, y0)]
        p = [(rot(0, 0, bearing_deg, x, z), y) for x in xs for z, y in side]
        m.solid("trim_white", [(x, y, z) for (x, z), y in p],
                [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)])
    if w > 6.0:                                    # the carved marble ramp up the middle
        a = [(off - 1.1, z0 - 0.1), (off + 1.1, z0 - 0.1), (off + 1.1, z0 + HALL_RUN), (off - 1.1, z0 + HALL_RUN)]
        c = [rot(0, 0, bearing_deg, x, z) for x, z in a]
        m.solid("trim_white", [(x, y0, z) for x, z in c] + [(c[0][0], y1 + 0.1, c[0][1]), (c[1][0], y1 + 0.1, c[1][1]), (c[2][0], y0 + 0.12, c[2][1]),
                               (c[3][0], y0 + 0.12, c[3][1])],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def hall_balustrade(m, r, y):
    """The marble balustrade round a tier's edge, open at the flights: posts about 3 m apart and the panels between them."""
    gaps = []
    for b, off, w in HALL_STEPS:
        a0, a1 = (math.degrees(math.asin((off + s * (w / 2 + 0.2)) / r)) for s in (-1, 1))
        gaps.append((b + a0, b + a1))
    gaps.sort()
    for (_, a), (b, _) in zip(gaps, gaps[1:] + [(gaps[0][0] + 360.0, 0.0)]):
        n = max(1, int(round(math.radians(b - a) * r / 3.0)))
        for k in range(n + 1):
            at = a + (b - a) * k / n
            obox(m, "trim_white", 0, 0, at, -0.15, 0.15, y, y + 1.35, r - 0.45, r - 0.15)
            if k < n:
                half = math.radians((b - a) / n) * (r - 0.3) / 2 - 0.1
                obox(m, "whitewash", 0, 0, at + (b - a) / n / 2, -half, half, y, y + 0.95, r - 0.38, r - 0.22)


def hall_roof(m, eave, top, y0, y1, wall, seg=48, steps=5):
    """One of the three round roofs, blue tiles: the soffit from the wall out to the eave, its edge, the concave slope."""
    prof = [(wall, y0 - 0.15, "green_paint"), (eave - 0.1, y0 - 0.45, "yellow_paint"), (eave, y0, "paint_navy")]
    for k in range(1, steps + 1):
        f = k / steps
        prof.append((eave + (top - eave) * f, y0 + (y1 - y0) * (0.5 * f + 0.5 * f * f), "paint_navy"))
    lathe(m, prof, seg)
    for k in range(seg):                           # the rolls of tiles, at the slopes' folds
        a = 2 * math.pi * (k + 0.5) / seg
        for (r0, ya, _), (r1, yb, _) in zip(prof[2:], prof[3:]):
            w = min(0.14, 0.05 * r1)
            low = ((r0 + r1) / 2 * math.sin(a), ya - 5.0, (r0 + r1) / 2 * math.cos(a))
            crest = [(r * math.sin(a), y + 0.13, r * math.cos(a)) for r, y in ((r0, ya), (r1, yb))]
            for s in (-1, 1):
                foot = [(r * math.sin(a) + s * w * math.cos(a), y - 0.03, r * math.cos(a) - s * w * math.sin(a)) for r, y in ((r0, ya), (r1, yb))]
                m.face("awning_blue", [foot[0], foot[1], crest[1], crest[0]], low)


def hall_real(m):
    for r, y0, y1 in HALL_TERRACE:
        lathe(m, [(r, y0, "whitewash"), (r, y1 - 0.35, "trim_white"), (r + 0.25, y1 - 0.3, "trim_white"), (r + 0.25, y1, "paving"), (0.0, y1, "paving")], 72)
        hall_balustrade(m, r, y1)
        for b, off, w in HALL_STEPS:
            hall_flight(m, r, y0, y1, b, off, w)
    y = HALL_TERRACE[-1][2]
    m.frustum("concrete_light", 0, 0, HALL_WALL + 1.6, HALL_WALL + 1.6, y, y + 0.3, seg=48)      # the floor
    y += 0.3
    # The walls: twelve bays between red columns, each of four latticed leaves; painted beams over them.
    wall_top = 12.35
    lathe(m, [(HALL_WALL - 0.35, y, "falu_red"), (HALL_WALL - 0.35, 11.1, "blue_paint"), (HALL_WALL - 0.35, wall_top, "blue_paint")], 12)
    for k in range(12):
        b = 15.0 + 30.0 * k
        x, z = rot(0, 0, b, 0.0, HALL_WALL - 0.3)
        m.frustum("red_paint", x, z, 0.42, 0.42, y, 11.0, seg=8)
        obox(m, "yellow_paint", x, z, b, -0.5, 0.5, 11.0, 12.2, -0.4, 0.45)
        half = (HALL_WALL - 0.35) * math.sin(math.radians(15.0)) - 0.5
        face = (HALL_WALL - 0.35) * math.cos(math.radians(15.0))
        c = 30.0 * k
        obox(m, "red_paint", 0, 0, c, -half, half, y, 10.9, face - 0.3, face + 0.12)
        for j in range(4):
            x0 = -half + (2 * half) * j / 4 + 0.14
            x1 = -half + (2 * half) * (j + 1) / 4 - 0.14
            obox(m, "window", 0, 0, c, x0, x1, y + 1.75, 8.5, face, face + 0.2)
            obox(m, "yellow_paint", 0, 0, c, x0 + 0.1, x1 - 0.1, y + 0.45, y + 1.35, face, face + 0.18)
            obox(m, "window", 0, 0, c, x0, x1, 8.9, 10.6, face, face + 0.2)
            obox(m, "red_paint", 0, 0, c, (x0 + x1) / 2 - 0.05, (x0 + x1) / 2 + 0.05, y + 1.75, 10.6, face, face + 0.26)
        obox(m, "blue_paint", 0, 0, c, -half, half, 11.1, 12.2, face - 0.3, face + 0.3)
        obox(m, "green_paint", 0, 0, c, -half * 0.6, half * 0.6, 11.3, 12.0, face, face + 0.38)
        obox(m, "yellow_paint", 0, 0, c, -half, half, 10.9, 11.1, face - 0.3, face + 0.36)
    # The three roofs, each on its drum of painted beams.
    hall_roof(m, HALL_EAVE, 10.1, 12.6, 17.4, HALL_WALL - 0.35)
    for r, y0, y1 in ((9.9, 17.0, 19.4), (6.9, 23.6, 26.1)):
        lathe(m, [(r, y0, "falu_red"), (r, y0 + 1.0, "yellow_paint"), (r + 0.1, y0 + 1.1, "blue_paint"), (r + 0.1, y0 + 1.75, "green_paint"),
                  (r + 0.1, y1, "green_paint")], 24)
        for k in range(12):
            obox(m, "yellow_paint", 0, 0, 15.0 + 30.0 * k, -0.16, 0.16, y0, y1, r - 0.3, r + 0.22)
    hall_roof(m, 11.4, 7.1, 19.4, 24.0, 9.9)
    hall_roof(m, 8.5, 0.8, 26.1, 35.2, 6.9)
    # The gilded finial.
    lathe(m, [(1.35, 34.7, "yellow_paint"), (1.35, 35.3, "yellow_paint"), (0.8, 35.6, "yellow_paint"), (0.75, 35.9, "yellow_paint"),
              (1.25, 36.4, "yellow_paint"), (1.25, 36.8, "yellow_paint"), (0.7, 37.4, "yellow_paint"), (0.0, HALL_H, "yellow_paint")], 16)
    # The name board over the south door, blue and gold, between the two upper roofs.
    m.box("yellow_paint", -1.15, 1.15, 23.7, 26.3, 8.0, 8.25)
    m.box("sign_blue", -0.85, 0.85, 24.0, 26.0, 8.2, 8.32)


def hall_build(m):
    hall_real(m)
    finish(m, HALL_ID)


HALL_LAT2, HALL_LON2 = origin_at(hall_build, HALL_ID, HALL_LAT, HALL_LON, HALL_HEADING)


@landmark(
    HALL_ID, "Hall of Prayer for Good Harvests",
    "The great round hall of the Temple of Heaven in Beijing, where the emperors prayed for a good harvest: first built in 1420 and "
    "rebuilt after a fire of 1889, 38 m high, three round roofs of deep blue tiles one above the other under a gilded ball, on a "
    "terrace of white marble in three tiers. Red columns and painted beams carry it; no nail holds the timber. Open to visitors.",
    "Hall of Prayer for Good Harvests",
    dict(latitude=HALL_LAT2, longitude=HALL_LON2, heading_deg=HALL_HEADING, osm="way/43921139"),
    storeys=1, jobs=60, basement_levels=0, depth_m=4.0)
def hall_of_prayer(m):
    hall_build(m)


# OSM's hours, summer's: 08:00 to 17:30, Tuesday to Sunday; the ticket and the visitors are estimates.
EXTRA[HALL_ID] = attraction(capacity=20000, open_h=8, close_h=17.5, ticket=4, stay=60, outdoor=True, days="tue-sun")


# =============================================================================
# Tiananmen, Beijing: the Gate of Heavenly Peace
# =============================================================================

TAM_ID = "tiananmen"
TAM_H = 32.0                                       # Wikidata (OSM's building parts end at 35 m)
TAM_HEADING = 178.5                                # the building parts' axis; the front is the south, to the square
TAM_LAT, TAM_LON = 39.9073384, 116.3912652         # the middle of the platform's outline (relation 8847697)
TAM_HW, TAM_HD, TAM_BASE = 58.85, 19.4, 13.0       # the platform: 117.7 by 38.8 m and 13 m high (OSM)
# The five passages, from OSM's crossings of the outline: the middle one the largest (their sizes are estimates).
TAM_ARCHES = [(-24.6, 1.95, 2.5, 4.45), (-13.7, 2.2, 2.8, 5.0), (0.0, 2.65, 5.0, 7.65), (13.7, 2.2, 2.8, 5.0), (24.6, 1.95, 2.5, 4.45)]


def tam_y(osm):
    """A height of OSM's building parts above the platform, scaled so their 35 m top is Wikidata's 32 m."""
    return TAM_BASE + (osm - TAM_BASE) * (TAM_H - TAM_BASE) / (35.0 - TAM_BASE)


def tam_real(m):
    hw, hd, base = TAM_HW, TAM_HD, TAM_BASE
    # The red platform with its five passages right through, on a white marble foot.
    arched_block(m, "hull_red", -hw + 0.4, hw - 0.4, 0.0, base, -hd + 0.4, hd - 0.4, TAM_ARCHES, steps=10)
    edges = [-hw] + [v for cx, a, _, _ in TAM_ARCHES for v in (cx - a - 0.45, cx + a + 0.45)] + [hw]
    for x0, x1 in zip(edges[::2], edges[1::2]):
        for s in (-1, 1):
            z0, z1 = sorted((s * (hd - 0.5), s * hd))
            m.box("trim_white", x0, x1, 0.0, 1.3, z0, z1)
    for s in (-1, 1):
        x0, x1 = sorted((s * (hw - 0.5), s * hw))
        m.box("trim_white", x0, x1, 0.0, 1.3, -hd + 0.5, hd - 0.5)
        z0, z1 = sorted((s * (hd - 0.4), s * (hd - 0.2)))
        for cx, a, spring, crown in TAM_ARCHES:
            arch_trim(m, "concrete_light", cx, a, spring, crown, 0.45, z0, z1, steps=10)
    for cx, a, spring, crown in TAM_ARCHES:        # the floors and the red doors, standing open half way through
        m.box("paving", cx - a, cx + a, 0.0, 0.08, -hd + 0.4, hd - 0.4)
        for s in (-1, 1):
            x0, x1 = sorted((cx + s * (a - 0.2), cx + s * a))
            m.box("red_paint", x0, x1, 0.08, spring, -1.8, 0.2)
    # The parapet: a red wall under yellow tiles, a string of white below it.
    for x0, x1, z0, z1 in ((-hw + 0.4, hw - 0.4, hd - 1.0, hd - 0.4), (-hw + 0.4, hw - 0.4, -hd + 0.4, -hd + 1.0),
                           (-hw + 0.4, -hw + 1.0, -hd + 1.0, hd - 1.0), (hw - 1.0, hw - 0.4, -hd + 1.0, hd - 1.0)):
        m.box("hull_red", x0, x1, base, base + 1.0, z0, z1)
        m.box("yellow_paint", x0 - 0.25, x1 + 0.25, base + 1.0, base + 1.25, z0 - 0.25, z1 + 0.25)
        m.box("yellow_paint", x0 + 0.1, x1 - 0.1, base + 1.25, base + 1.45, z0 + 0.1, z1 - 0.1)
        m.box("trim_white", x0 - 0.12, x1 + 0.12, base - 0.5, base - 0.2, z0 - 0.12, z1 + 0.12)
    m.box("paving", -hw + 1.0, hw - 1.0, base, base + 0.06, -hd + 1.0, hd - 1.0)
    # The gatehouse's own marble terrace, with its balustrade.
    fl = base + 1.0
    m.box("trim_white", -30.8, 30.8, base, fl, -16.2, 16.2)
    for x0, x1, z0, z1 in ((-30.6, 30.6, 15.9, 16.05), (-30.6, 30.6, -16.05, -15.9), (-30.6, -30.45, -15.9, 15.9), (30.45, 30.6, -15.9, 15.9)):
        m.box("whitewash", x0, x1, fl, fl + 0.85, z0, z1)
    for k in range(21):
        for s in (-1, 1):
            m.cbox("trim_white", -30.5 + 3.05 * k, s * 15.97, 0.32, 0.32, fl, fl + 1.2)
    for k in range(1, 10):
        for s in (-1, 1):
            m.cbox("trim_white", s * 30.5, -16.0 + 3.2 * k, 0.32, 0.32, fl, fl + 1.2)
    # The lower storey: ten columns along the front and six along the sides (nine bays by five), the walls inside them.
    eave1, top1, eave2, sk2 = tam_y(21.0), tam_y(24.0), tam_y(27.0), tam_y(29.0)
    cx1, cz1 = 26.9, 12.5
    beam = eave1 - 1.5
    cols = [(-cx1 + 2 * cx1 * k / 9, s * cz1) for k in range(10) for s in (-1, 1)] + \
           [(s * cx1, -cz1 + 2 * cz1 * k / 5) for k in range(1, 5) for s in (-1, 1)]
    for x, z in cols:
        m.frustum("red_paint", x, z, 0.5, 0.45, fl, eave1, seg=8)
        m.cbox("concrete_light", x, z, 1.4, 1.4, fl, fl + 0.2)
    m.box("hull_red", -25.8, 25.8, fl, top1, -11.3, 11.3)
    for s in (-1, 1):                              # the latticed doors and windows of the nine bays
        for k in range(9):
            c = -cx1 + 2 * cx1 * (k + 0.5) / 9
            z0, z1 = sorted((s * 11.3, s * 11.45))
            for j in range(4):
                x = min(max(c - 2.1 + 1.4 * j, -25.1), 25.1)
                m.box("yellow_paint", x - 0.55, x + 0.55, fl + 0.3, fl + 1.2, z0, z1)
                m.box("window", x - 0.55, x + 0.55, fl + 1.5, beam - 0.3, z0, z1)
        for z0, z1 in ((s * cz1 - 0.3, s * cz1 + 0.3),):
            m.box("blue_paint", -cx1, cx1, beam + 0.25, beam + 1.0, z0, z1)
            m.box("yellow_paint", -cx1, cx1, beam, beam + 0.25, z0, z1)
            m.box("green_paint", -cx1, cx1, beam + 1.0, eave1 + 0.3, z0 - 0.1, z1 + 0.1)
        x0, x1 = s * cx1 - 0.3, s * cx1 + 0.3
        m.box("blue_paint", x0, x1, beam + 0.25, beam + 1.0, -cz1, cz1)
        m.box("yellow_paint", x0, x1, beam, beam + 0.25, -cz1, cz1)
        m.box("green_paint", x0 - 0.1, x1 + 0.1, beam + 1.0, eave1 + 0.3, -cz1, cz1)
    for k in range(9):                             # the red lanterns of the front
        if k != 4:
            x = -cx1 + 2 * cx1 * (k + 0.5) / 9
            m.ellipsoid("sign_red", x, beam - 1.35, 12.5, 1.0, 0.95, 1.0, seg=10, rings=6)
            m.frustum("yellow_paint", x, 12.5, 0.5, 0.5, beam - 0.5, beam, seg=8)
    # The two roofs of yellow tiles: a skirt all round, then the hipped and gabled roof over the upper storey.
    roof = dict(tile="yellow_paint", roll="paint_orange", ridge="render_ochre", soffit="green_paint", fascia="render_ochre")
    tiled_tier(m, slope((32.25, 17.8), (25.0, 10.5), eave1, top1, lift=0.8), (25.8, 11.3), soffit_y=eave1 + 0.6, **roof)
    m.box("hull_red", -24.25, 24.25, top1 - 1.0, eave2 + 0.6, -9.8, 9.8)
    for s in (-1, 1):
        for mat, y0, y1, out in (("yellow_paint", top1 + 0.05, top1 + 0.3, 0.2), ("blue_paint", top1 + 0.3, top1 + 1.1, 0.12),
                                 ("yellow_paint", top1 + 1.1, top1 + 1.3, 0.2), ("green_paint", top1 + 1.3, eave2 + 0.5, 0.3)):
            z0, z1 = sorted((s * 9.8, s * (9.8 + out)))
            m.box(mat, -24.25 - out, 24.25 + out, y0, y1, z0, z1)
            x0, x1 = sorted((s * 24.25, s * (24.25 + out)))
            m.box(mat, x0, x1, y0, y1, -9.8, 9.8)
    tiled_tier(m, slope((27.25, 12.8), (22.6, 8.1), eave2, sk2, steps=3, lift=0.9), (24.25, 9.8), soffit_y=eave2 + 0.45, **roof)
    # The upper roof's gabled part, to the ridge; its slopes go on from the skirt's.
    crest = TAM_H - 1.5
    lv = [(8.1 * (1 - k / 5), sk2 + (crest - sk2) * (0.72 * k / 5 + 0.28 * (k / 5) * (k / 5))) for k in range(6)]
    gx = 22.6
    for (d0, y0), (d1, y1) in zip(lv, lv[1:]):
        for s in (-1, 1):
            m.face("yellow_paint", [(-gx, y0, s * d0), (gx, y0, s * d0), (gx, y1, s * d1), (-gx, y1, s * d1)], (0.0, y0 - 30.0, 0.0))
            pts = [(-d0, y0), (d0, y0), (d1, y1), (-d1, y1)] if d1 > 1e-6 else [(-d0, y0), (d0, y0), (0.0, y1)]
            m.face("hull_red", [(s * (gx - 0.6), y, z) for z, y in pts], (0.0, y0, 0.0))
            for e in (-1, 1):
                m.beam("render_ochre", (e * gx, y0, s * d0), (e * gx, y1, s * d1), 0.6)
    n = int((gx - 0.6) / 1.2)
    for i in range(-n, n + 1):
        for s in (-1, 1):
            rib(m, "paint_orange", [(1.2 * i, y, s * d) for d, y in lv], True)
    m.box("render_ochre", -gx - 0.3, gx + 0.3, crest - 0.35, crest + 0.55, -0.35, 0.35)
    for s in (-1, 1):                              # the dragon heads at the ridge's ends, plain blocks
        x0, x1 = sorted((s * (gx - 1.0), s * (gx + 0.4)))
        m.box("yellow_paint", x0, x1, crest - 0.3, TAM_H - 0.4, -0.45, 0.45)
        x0, x1 = sorted((s * (gx - 1.0), s * (gx - 0.4)))
        m.box("yellow_paint", x0, x1, TAM_H - 0.4, TAM_H, -0.3, 0.3)
    # The two small guard rooms on the platform's north side (ways 637830905 and 637830906, 14.3 by 8.6 m), a metre in.
    for s in (-1, 1):
        c, z = s * 44.15, -11.2
        y0, y1, y2 = base + 0.06, tam_y(16.0), tam_y(19.0)
        m.cbox("hull_red", c, z, 7.0, 12.6, y0, y1)
        for k in range(3):
            x0, x1 = sorted((c - s * 3.5, c - s * 3.6))
            m.box("window", x0, x1, y0 + 0.6, y1 - 0.4, z - 4.9 + 3.8 * k, z - 2.7 + 3.8 * k)
        m.gable_roof("yellow_paint", c - 4.3, c + 4.3, z - 7.15, z + 7.15, y1 - 0.1, y2 - y1 - 0.2, along="z")
        m.box("render_ochre", c - 0.25, c + 0.25, y2 - 0.6, y2, z - 7.2, z + 7.2)


def tam_build(m):
    tam_real(m)
    finish(m, TAM_ID)


TAM_LAT2, TAM_LON2 = origin_at(tam_build, TAM_ID, TAM_LAT, TAM_LON, TAM_HEADING)


@landmark(
    TAM_ID, "Tiananmen",
    "The Gate of Heavenly Peace, the south gate of Beijing's Imperial City, first built in 1420 and rebuilt in 1651 and 1970: "
    "a red platform 118 m long and 13 m high with five arched passages, and on it a gatehouse of nine bays by five under two tiers "
    "of yellow-tiled roofs, 32 m to the ridge. Open to visitors.",
    "Tiananmen",
    dict(latitude=TAM_LAT2, longitude=TAM_LON2, heading_deg=TAM_HEADING, osm="relation/8847697"),
    storeys=2, jobs=80, basement_levels=0, depth_m=5.0)
def tiananmen(m):
    tam_build(m)


EXTRA[TAM_ID] = attraction(capacity=15000, open_h=8.5, close_h=17, ticket=2, stay=60)     # all estimates: OSM gives none


# =============================================================================
# Sungnyemun (Namdaemun), Seoul (1398, restored 2013)
# =============================================================================

SNM_ID = "sungnyemun"
SNM_H = 20.3                                       # the base's foot to the upper storey's ridge (a paper of 2009; no Wikidata or OSM height)
SNM_HEADING = 222.4                                # the outline's axis; the front is the south-west, outside the old city
SNM_LAT, SNM_LON = 37.5599887, 126.9753596         # the middle of the outline (relation 10647050)
SNM_PLOT = (17.0, 10.6)                            # the outline's half sizes: 34.0 by 21.2 m (OSM), the paved apron
SNM_BASE = (14.7, 5.95, 8.2)                       # the stone base: 29.4 by 11.9 m, 8.08 to 8.36 m high (the papers)
SNM_EAVE = (15.15, 8.35)                           # the lower roof: 30.3 by 16.7 m (OSM, way 767663123)
SNM_HALL = (10.2, 4.25)                            # the pavilion's lower floor: 173 m2, five bays by two
SNM_ARCH = (0.0, 2.6, 2.5, 5.2)                    # the passage, as wide as it is high (the papers' ratio; 5.2 m is an estimate)
SNM_RIDGE = 8.3                                    # half the upper ridge, 16.6 m since the restoration


def snm_walls(m, hw, hd, y0, y1, bays, low, boards):
    """One storey of the pavilion: red columns and beams between green boards or, upstairs, the red shutters of a watch-tower."""
    m.box("falu_red" if boards else "timber_dark", -hw + 0.25, hw - 0.25, y0, y1, -hd + 0.25, hd - 0.25)
    xs = [-hw + 2 * hw * k / bays for k in range(bays + 1)]
    for x in xs:
        for z in (-hd, hd):
            m.frustum("bridge_red", x, z, 0.28, 0.28, y0, y1, seg=8)
    for x in (-hw, hw):
        m.frustum("bridge_red", x, 0.0, 0.28, 0.28, y0, y1, seg=8)
    for s in (-1, 1):
        for x0, x1 in zip(xs, xs[1:]):
            z0, z1 = sorted((s * (hd - 0.25), s * (hd - 0.12)))
            if boards:                             # shutters, each with its dark round mark left out
                for j in range(2):
                    c = x0 + (x1 - x0) * (j + 0.5) / 2
                    m.box("render_pink", c - (x1 - x0) / 4 + 0.22, c + (x1 - x0) / 4 - 0.1, y0 + 0.5, y1 - 0.7, z0, z1)
            else:
                m.box("green_paint", x0 + 0.35, x1 - 0.35, y0 + low, y0 + low + 0.25, z0, z1)
                m.box("falu_red", x0 + 0.35, x1 - 0.35, y0, y0 + low, z0, z1)
        m.box("shutter_green", -hw - 0.3, hw + 0.3, y1 - 0.55, y1 - 0.1, s * hd - 0.2, s * hd + 0.2)
        m.box("shutter_green", s * hw - 0.2, s * hw + 0.2, y1 - 0.55, y1 - 0.1, -hd - 0.3, hd + 0.3)
        m.box("render_pink", -hw - 0.3, hw + 0.3, y1 - 0.1, y1 + 0.12, s * hd - 0.3, s * hd + 0.3)
        m.box("render_pink", s * hw - 0.3, s * hw + 0.3, y1 - 0.1, y1 + 0.12, -hd - 0.3, hd + 0.3)
        for k in range(2 * bays + 1):              # the bracket sets under the eaves
            x = -hw + hw * k / bays
            m.taper("shutter_green", 0.45, 0.9, y1 + 0.12, y1 + 0.9, s * hd - 0.2, s * hd + 0.2, s * hd - 0.6, s * hd + 0.6, cx=x)


def snm_real(m):
    px, pz = SNM_PLOT
    bx, bz, top = SNM_BASE
    m.box("paving", -px, px, 0.0, 0.12, -pz, pz)
    # The granite base: courses of blocks, each a little in from the one below, with the arched passage right through.
    courses = 6
    cx, a, spring, crown = SNM_ARCH
    for k in range(courses):
        y0, y1 = top * k / courses, top * (k + 1) / courses
        inset = 0.09 * k
        mat = "concrete" if k % 2 == 0 else "render_grey"
        x1, z1 = bx - inset, bz - inset
        if y0 >= crown + 0.4:
            m.box(mat, -x1, x1, y0, y1, -z1, z1)
            continue
        for s in (-1, 1):
            xa, xb = sorted((s * 3.6, s * x1))
            m.box(mat, xa, xb, y0, y1, -z1, z1)
    arch_top = top * 5 / courses
    zf = bz - 0.05
    arched_block(m, "render_grey", -3.6, 3.6, 0.0, arch_top, -zf, zf, [SNM_ARCH], steps=10)
    for s in (-1, 1):
        z0, z1 = sorted((s * zf, s * (zf + 0.12)))
        arch_trim(m, "stone_masonry", cx, a, spring, crown, 0.6, z0, z1, steps=10)
        x0, x1 = sorted((s * (a - 0.18), s * a))
        m.box("iron", x0, x1, 0.12, spring, -2.6, 0.0)                    # the iron-clad doors, open
    # The vertical joints of the blocks, thin dark lines (stylised).
    for k in range(courses):
        y0, y1 = top * k / courses, top * (k + 1) / courses
        z = bz - 0.09 * k
        for i in range(9):
            x = 4.6 + 1.25 * i + (0.6 if k % 2 else 0.0)
            if x < bx - 0.7:
                for sx in (-1, 1):
                    for s in (-1, 1):
                        z0, z1 = sorted((s * (z - 0.02), s * (z + 0.015)))
                        m.box("stone_masonry", sx * x - 0.03, sx * x + 0.03, y0 + 0.05, y1 - 0.05, z0, z1)
    # The brick parapet round the top, in lengths under grey tiles, with a small tiled gate at each end.
    tx, tz = bx - 0.5, bz - 0.5
    for s in (-1, 1):
        n = 9
        for k in range(n):
            x0, x1 = -tx + 2 * tx * k / n + 0.08, -tx + 2 * tx * (k + 1) / n - 0.08
            z0, z1 = sorted((s * (tz - 0.55), s * tz))
            m.box("brick_brown", x0, x1, top, top + 1.1, z0, z1)
            m.box("slate", x0 - 0.06, x1 + 0.06, top + 1.1, top + 1.3, z0 - 0.12, z1 + 0.12)
            m.box("window", (x0 + x1) / 2 - 0.14, (x0 + x1) / 2 + 0.14, top + 0.35, top + 0.75, z0 - 0.02, z1 + 0.02)
        for z0, z1 in ((-tz + 0.6, -1.1), (1.1, tz - 0.6)):
            x0, x1 = sorted((s * (tx - 0.55), s * tx))
            m.box("brick_brown", x0, x1, top, top + 1.1, z0, z1)
            m.box("slate", x0 - 0.12, x1 + 0.12, top + 1.1, top + 1.3, z0 - 0.06, z1 + 0.06)
        x0, x1 = sorted((s * (tx - 1.5), s * tx))
        m.box("falu_red", x0, x1, top, top + 2.2, -1.1, 1.1)
        m.box("timber_dark", x0 - 0.03, x1 + 0.03, top, top + 1.9, -0.75, 0.75)
        m.gable_roof("slate", x0 - 0.5, x1 + 0.5, -1.7, 1.7, top + 2.15, 0.9, along="x")
    # The pavilion: two storeys, five bays by two, under two tiled roofs; the lower floor stands on a low step.
    hx, hz = SNM_HALL
    m.box("concrete_light", -hx - 0.7, hx + 0.7, top, top + 0.3, -hz - 0.5, hz + 0.5)
    y1 = top + 3.55
    snm_walls(m, hx, hz, top + 0.3, y1, 5, 1.0, False)
    roof = dict(tile="slate", roll="concrete_dark", ridge="render_grey", soffit="shutter_green", fascia="render_pink")
    e1 = y1 + 0.55
    ux, uz = 9.0, 3.3
    t1 = e1 + 1.75
    tiled_tier(m, slope(SNM_EAVE, (ux + 0.15, uz + 0.15), e1, t1, lift=0.95, sag=0.3), (hx, hz), soffit_y=y1 + 0.8, pitch=0.75, thick=0.3, hip=0.42, **roof)
    y2 = t1 + 1.75
    snm_walls(m, ux, uz, t1 - 0.6, y2, 5, 0.6, True)
    e2 = y2 + 0.5
    crest = SNM_H - 0.75
    rings = slope((13.6, 7.6), (SNM_RIDGE, 0.0), e2, crest, steps=5, lift=1.0, sag=0.4)
    tiled_tier(m, rings, (ux, uz), soffit_y=y2 + 0.8, pitch=0.75, thick=0.3, hip=0.42, **roof)
    # The plastered ridge, with its end tiles.
    m.box("render_grey", -SNM_RIDGE - 0.2, SNM_RIDGE + 0.2, crest - 0.3, crest + 0.45, -0.24, 0.24)
    for s in (-1, 1):
        x0, x1 = sorted((s * (SNM_RIDGE - 0.6), s * (SNM_RIDGE + 0.35)))
        m.box("slate", x0, x1, crest - 0.2, SNM_H, -0.28, 0.28)
    # The name board, its writing set upright as the real one's is, left blank.
    m.box("trim_white", -0.75, 0.75, e2 - 1.55, e2 + 0.4, 5.2, 5.32)
    m.box("sign_black", -0.55, 0.55, e2 - 1.35, e2 + 0.2, 5.3, 5.38)
    m.box("timber_dark", -0.1, 0.1, e2 - 0.6, e2 - 0.3, 3.2, 5.25)


def snm_build(m):
    snm_real(m)
    finish(m, SNM_ID)


SNM_LAT2, SNM_LON2 = origin_at(snm_build, SNM_ID, SNM_LAT, SNM_LON, SNM_HEADING)


@landmark(
    SNM_ID, "Sungnyemun",
    "Seoul's great south gate, also called Namdaemun, built with the city wall in the 1390s, burnt in 2008 and restored in 2013: "
    "a granite base pierced by an arched passage and, on it, a timber pavilion of two storeys, five bays by two, painted red and green "
    "under two hipped roofs of grey tiles, 20 m high in all.",
    "Sungnyemun",
    dict(latitude=SNM_LAT2, longitude=SNM_LON2, heading_deg=SNM_HEADING, osm="relation/10647050"),
    storeys=2, jobs=10, basement_levels=0, depth_m=3.0)
def sungnyemun(m):
    snm_build(m)


EXTRA[SNM_ID] = attraction(capacity=5000, open_h=9, close_h=18, ticket=0, stay=30, outdoor=True, days="tue-sun")     # all estimates: OSM gives none


# =============================================================================
# Bridges in pieces (as landmarks_north_europe.py): the Nanjing Yangtze River Bridge and the Tsing Ma Bridge
# =============================================================================
#
# The bridge is long and bends at its north end. It is cut into pieces that join end to end, each on its own tangent plane. The
# alignment is the middle line between the railway's two tracks, a polyline with a chainage s in metres. A piece is the stretch
# [s0, s1]: its [location] is the middle of the chord between the stretch's ends (moved by the recentring shift), its heading the
# chord's bearing, +Z along the chord in the order of the chainage. Where the line bends inside the piece the model is drawn
# straight and then sheared sideways, x -> x + f(z), f being the line's distance from the chord; so a piece is asymmetric: drawn in
# real-world axes and mirrored for the game by finish().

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


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, depth_m=10.0):
    """One piece of a bridge: drawn about the chord's middle by build_real(m), bent, mirrored and recentred."""
    mid, heading, length, table = align.frame(s0, s1)
    f = lambda z: lerp_table(table, z)

    def full(m):
        build_real(m)
        bend(m, f, pid)
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-(x + f(z)) - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=depth_m, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck: (z, underside);
    decks: [(name, header lines, [(x, y, z) ...])]."""
    out = ["[clearance]"]
    out.append(f"solids = {rows([at(x, z) + (hx, hz, top) for x, z, hx, hz, top in solids])}")
    out.append(f"deck = {rows([at(0.0, z) + (y,) for z, y in deck])}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        out.append("line = " + rows([(at(x, z)[0], y, at(x, z)[1]) for x, y, z in pts]))
        out.append("")
    return "\n".join(out)


# ---- Nanjing Yangtze River Bridge (1968): Pukou (north) to Nanjing (south) -------------------------------------------

NJ_ID = "nanjing-yangtze-river-bridge"
# The middle line between the two tracks (OSM ways 385362711/385362712, 385361535/385361536 and 385361532/385361533), from the
# north approach's end to the south approach's: every 50 m along the north end's curve, then every 200 m.
NJ_PTS = [(32.1365512, 118.6987982), (32.1361552, 118.6992246), (32.1358080, 118.6995977), (32.1354670, 118.6999751),
          (32.1351471, 118.7003675), (32.1348343, 118.7007650), (32.1345441, 118.7011785), (32.1342672, 118.7016014),
          (32.1340126, 118.7020402), (32.1337603, 118.7024806), (32.1330628, 118.7038438), (32.1321441, 118.7056695),
          (32.1312271, 118.7074965), (32.1303123, 118.7093250), (32.1293924, 118.7111499), (32.1284671, 118.7129709),
          (32.1275574, 118.7148030), (32.1266324, 118.7166242), (32.1257136, 118.7184499), (32.1248001, 118.7202793),
          (32.1238825, 118.7221059), (32.1229640, 118.7239317), (32.1220430, 118.7257558), (32.1211173, 118.7275766),
          (32.1202471, 118.7293004),       # index 24: where the road ways 313911853/313911856 come onto the railway (north)
          (32.1201965, 118.7294008), (32.1192761, 118.7312253), (32.1183557, 118.7330498), (32.1174353, 118.7348743),
          (32.1165149, 118.7366988),
          (32.1155945, 118.7385233),       # index 30: the middle of the river bridge's outline (way 756599299)
          (32.1146741, 118.7403479), (32.1137537, 118.7421724), (32.1128333, 118.7439969), (32.1119128, 118.7458214),
          (32.1112456, 118.7471442),       # index 35: where the road leaves the railway (south)
          (32.1109900, 118.7476442), (32.1100875, 118.7494814), (32.1091655, 118.7513048), (32.1082438, 118.7531284),
          (32.1073292, 118.7549570), (32.1064063, 118.7567797), (32.1054793, 118.7585996), (32.1046246, 118.7602812)]
NJ_LINE = Alignment(NJ_PTS)
NJ_END = NJ_LINE.length                           # 6 802 m
NJ_D0, NJ_D1 = NJ_LINE.cum[24], NJ_LINE.cum[35]   # the double-deck stretch
NJ_C = NJ_LINE.cum[30]
NJ_SPAN = 160.0                                   # Wikidata's longest span; ten of them (stylised)
NJ_SPANS = [NJ_C - 5 * NJ_SPAN + NJ_SPAN * k for k in range(11)]
NJ_RAIL_MAIN, NJ_RAIL_END = 30.0, 10.0            # the rail above the sea (estimates; at the approaches' far ends, not built)
NJ_ROAD_OVER_RAIL = 15.0                          # (estimate)
NJ_DEPTH = 16.0                                   # the road to the truss's lower chord (estimate)
NJ_TRUSS_X = 7.0                                  # the trusses' planes either side of the axis (estimate)
NJ_HALF = 11.85                                   # the road deck 23.7 m wide (the outline)
NJ_LANE = 3.5
NJ_PROFILE = [(0.0, NJ_RAIL_END), (NJ_D0, NJ_RAIL_MAIN), (NJ_D1, NJ_RAIL_MAIN), (NJ_END, NJ_RAIL_END)]
JINGHU = ['network = "rail"', 'rail = "heavy"', "tracks = 2", 'electrification = "overhead"', 'power = "25kV 50Hz"', "gauge_mm = 1435"]
NJ_ROAD = ['network = "road"', 'preset = "core.expressway"', "lanes = [2, 2]", f"lane_width_m = {num(NJ_LANE)}"]
NJ_PATH = ['network = "path"', 'preset = "core.footpath"']


def nj_rail(t):
    return lerp_table(NJ_PROFILE, t)


def nj_road(t):
    return nj_rail(t) + NJ_ROAD_OVER_RAIL


def nj_steps(t0, t1, step):
    n = max(1, int(round((t1 - t0) / step)))
    return [t0 + (t1 - t0) * k / n for k in range(n + 1)]


NJ_TRACKS = (-2.25, 2.25)


def nj_tracks(m, a, b, tm, y_of, half):
    """The two tracks' bed on a floor from a to b: ballast and the rails (the sleepers: nj_sleepers)."""
    ya, yb = y_of(a), y_of(b)
    deckbox(m, "gravel", -half, half, a - tm, ya - 0.5, ya - 0.2, b - tm, yb - 0.5, yb - 0.2)
    for x in NJ_TRACKS:
        for r in (-0.7525, 0.7525):
            deckbox(m, "steel", x + r - 0.04, x + r + 0.04, a - tm, ya - 0.18, ya, b - tm, yb - 0.18, yb)


def nj_sleepers(m, t0, t1, tm, y_of):
    """Sleepers under both tracks from t0 to t1 (#988), on the ballast."""
    for x in NJ_TRACKS:
        sleepers(m, lambda t, a, x=x: (x + a, y_of(t) - 0.18, t - tm), t0, t1)


def nj_masts(m, t0, t1, tm, y_of, x_mast, reach):
    """Catenary masts every 50 m on both sides, with their cantilevers (the line is electrified, 25 kV)."""
    t = t0 + 25.0
    while t < t1:
        y = y_of(t)
        for s in (-1, 1):
            m.box("steel", s * x_mast - 0.15, s * x_mast + 0.15, y, y + 7.5, t - tm - 0.15, t - tm + 0.15)
            m.beam("steel", (s * x_mast, y + 7.0, t - tm), (s * (x_mast - reach + 2.25), y + 6.8, t - tm), 0.12)
        t += 50.0


def nj_trusses(m, x, ta, tb, tm, panels):
    """One side's truss over the span ta..tb: chords, verticals and diagonals (the real trusses are rhombic: stylised)."""
    top = lambda t: nj_road(t) - 1.0
    bot = lambda t: nj_road(t) - NJ_DEPTH
    za, zb = ta - tm, tb - tm
    m.beam("paint_grey", (x, top(ta), za), (x, top(tb), zb), 1.4)
    m.beam("paint_grey", (x, bot(ta), za), (x, bot(tb), zb), 1.4)
    ts = nj_steps(ta, tb, (tb - ta) / panels)
    for k, (a, b) in enumerate(zip(ts, ts[1:])):
        m.beam("paint_grey", (x, bot(a), a - tm), (x, top(a), a - tm), 0.9)
        if k % 2 == 0:
            m.beam("paint_grey", (x, bot(a), a - tm), (x, top(b), b - tm), 0.9)
        else:
            m.beam("paint_grey", (x, top(a), a - tm), (x, bot(b), b - tm), 0.9)
    m.beam("paint_grey", (x, bot(tb), zb), (x, top(tb), zb), 0.9)


def nj_road_deck(m, a, b, tm):
    ya, yb = nj_road(a), nj_road(b)
    deckbox(m, "asphalt", -NJ_HALF, NJ_HALF, a - tm, ya - 0.9, ya, b - tm, yb - 0.9, yb)
    deckbox(m, "concrete_light", -0.5, 0.5, a - tm, ya, ya + 0.5, b - tm, yb, yb + 0.5)                       # the median
    for s in (-1, 1):
        x0, x1 = sorted((s * (NJ_HALF - 3.0), s * NJ_HALF))
        deckbox(m, "paving", x0, x1, a - tm, ya, ya + 0.25, b - tm, yb, yb + 0.25)                            # the footways
        x0, x1 = sorted((s * (NJ_HALF - 0.4), s * NJ_HALF))
        deckbox(m, "concrete_light", x0, x1, a - tm, ya + 0.25, ya + 1.3, b - tm, yb + 0.25, yb + 1.3)         # the parapets


def nj_lamps(m, t0, t1, tm, pid):
    t = t0 + 20.0
    while t < t1 - 5.0:
        y = nj_road(t) + 0.25
        for x in (-(NJ_HALF - 0.8), NJ_HALF - 0.8):
            m.box("steel", x - 0.12, x + 0.12, y, y + 7.0, t - tm - 0.12, t - tm + 0.12)
            m.box("light_warm", x - 0.35, x + 0.35, y + 7.0, y + 7.5, t - tm - 0.35, t - tm + 0.35)
            lamp_light(pid, x, y + 7.25, t - tm)
        t += 40.0


def nj_double_deck(m):
    """The double-deck stretch: the river trusses (ten spans of 160 m) and the two-level concrete viaducts at either end to where
    the road leaves the railway."""
    t0, t1 = NJ_D0, NJ_D1
    tm = (t0 + t1) / 2
    for ta, tb in zip(NJ_SPANS, NJ_SPANS[1:]):
        for s in (-1, 1):
            nj_trusses(m, s * NJ_TRUSS_X, ta, tb, tm, 10)
        for a, b in zip(nj_steps(ta, tb, 40.0), nj_steps(ta, tb, 40.0)[1:]):
            nj_road_deck(m, a, b, tm)
            ya, yb = nj_rail(a), nj_rail(b)
            deckbox(m, "concrete_dark", -NJ_TRUSS_X + 0.7, NJ_TRUSS_X - 0.7, a - tm, ya - 1.0, ya - 0.5, b - tm, yb - 1.0, yb - 0.5)
            nj_tracks(m, a, b, tm, nj_rail, 4.5)
        for t in nj_steps(ta, tb, 20.0)[:-1]:                     # the brackets under the road's cantilevers
            for s in (-1, 1):
                m.beam("paint_grey", (s * NJ_TRUSS_X, nj_road(t) - 4.0, t - tm), (s * (NJ_HALF - 0.5), nj_road(t) - 0.9, t - tm), 0.5)
    for t in NJ_SPANS:                                            # the river piers
        z = t - tm
        y1 = nj_road(t) - NJ_DEPTH
        m.box("concrete", -9.0, 9.0, -12.0, y1, z - 5.0, z + 5.0)
        m.box("concrete_light", -10.0, 10.0, y1 - 1.5, y1, z - 5.5, z + 5.5)
        m.box("concrete_dark", -12.0, 12.0, -12.0, 2.0, z - 8.0, z + 8.0)
    # The two-level viaducts at the ends: the railway's floor, the road's slab over it on portal frames every 20 m.
    for ta, tb in ((t0, NJ_SPANS[0]), (NJ_SPANS[-1], t1)):
        for a, b in zip(nj_steps(ta, tb, 40.0), nj_steps(ta, tb, 40.0)[1:]):
            nj_road_deck(m, a, b, tm)
            ya, yb = nj_road(a), nj_road(b)
            deckbox(m, "concrete", -NJ_HALF + 1.0, NJ_HALF - 1.0, a - tm, ya - 2.2, ya - 0.9, b - tm, yb - 2.2, yb - 0.9)
            ya, yb = nj_rail(a), nj_rail(b)
            deckbox(m, "concrete", -NJ_TRUSS_X, NJ_TRUSS_X, a - tm, ya - 2.5, ya - 0.5, b - tm, yb - 2.5, yb - 0.5)
            nj_tracks(m, a, b, tm, nj_rail, 4.5)
        for t in nj_steps(ta, tb, 20.0):
            z = t - tm
            for s in (-1, 1):
                m.box("concrete", s * NJ_TRUSS_X - 0.8, s * NJ_TRUSS_X + 0.8, -4.0, nj_road(t) - 2.2, z - 0.8, z + 0.8)
    nj_sleepers(m, t0, t1, tm, nj_rail)
    nj_lamps(m, t0, t1, tm, NJ_ID)
    nj_masts(m, t0, t1, tm, nj_rail, NJ_TRUSS_X - 1.2, NJ_TRUSS_X - 1.2)


def nj_tables_double(at):
    t0, t1 = NJ_D0, NJ_D1
    tm = (t0 + t1) / 2
    solids = [(0.0, t - tm, 10.0, 5.5, nj_road(t) - NJ_DEPTH) for t in NJ_SPANS]
    for ta, tb in ((t0, NJ_SPANS[0]), (NJ_SPANS[-1], t1)):
        for t in nj_steps(ta, tb, 20.0):
            if all(abs(t - s) > 6.0 for s in NJ_SPANS):
                for s in (-1, 1):
                    solids.append((s * NJ_TRUSS_X, t - tm, 0.8, 0.8, nj_rail(t) - 2.5))
    ts = sorted(set([t0, t1] + NJ_SPANS))
    deck = [(t - tm, nj_rail(t) - 2.5) for t in ts]
    road = [(0.0, nj_road(t), t - tm) for t in ts]
    rail = [(0.0, nj_rail(t), t - tm) for t in ts]
    decks = [("road", NJ_ROAD, road), ("rail", JINGHU, rail)]
    for name, x in (("path-northeast", -(NJ_HALF - 1.5)), ("path-southwest", NJ_HALF - 1.5)):
        decks.append((name, NJ_PATH, [(x, y + 0.25, z) for _, y, z in road]))
    return bridge_tables(at, solids, deck, NJ_HALF, NJ_ROAD_OVER_RAIL + 3.0, decks)


def nj_register():
    structure = dict(rail_speed_kmh=140, datum="sea")
    register_piece(
        NJ_ID, "Nanjing Yangtze River Bridge, double deck",
        "The double-deck heart of the Nanjing Yangtze River Bridge, 1968, the first bridge over the lower Yangtze built by China "
        f"itself ({NJ_D1 - NJ_D0:.0f} m): a steel truss of ten spans of 160 m over the river carries a road, two lanes each way with "
        "footways and lamps, on top, and the Beijing-Shanghai railway's two standard-gauge tracks, electrified at 25 kV 50 Hz, "
        "inside it. At both ends the road and the railway go on over approach viaducts of their own, which are not part of this model.",
        "Nanjing Yangtze River Bridge", "way/756599299", NJ_LINE, NJ_D0, NJ_D1, nj_double_deck, nj_tables_double, structure,
        depth_m=14.0)  # the river piers' footings go 12 m below the ground


nj_register()


# ---- Tsing Ma Bridge, Hong Kong (1997): Ma Wan (west) to Tsing Yi (east) ---------------------------------------------

TM_ID = "tsing-ma-bridge"
# The axis: the middle of the pylons (ways 916956799 and 916956800) carried to the outline's ends (way 635348630).
TM_LINE = Alignment([(22.3480176, 114.0628627), (22.3536493, 114.083159)])
TM_LEN = TM_LINE.length                            # 2 179 m
TM_P0, TM_P1 = 515.7, 1893.6                       # the towers' middles from the Ma Wan end (OSM): 1 378 m apart
TM_H = 206.0                                       # Wikidata, OSM and the Highways Department
# The spans beside the towers (the Highways Department's drawing): 355.5 and 76.5 m to piers on Ma Wan, four of 72 m on Tsing Yi.
TM_PIER_MW = [TM_P0 - 355.5 - 76.5, TM_P0 - 355.5]
TM_PIER_TY = [TM_P1 + 72.0 * k for k in (1, 2, 3)]
TM_HALF = 20.5                                     # half the deck's width, 41 m over its noses (Wikipedia, Structurae; OSM's outline has 34.3 m)
TM_NARROW = 17.4                                   # the same between the towers' legs and at the Tsing Yi anchorage (estimate)
TM_EDGE = 17.2                                     # half the upper road between its edges (estimate)
TM_DEPTH = 7.7                                     # the road to the deck's underside (estimate)
TM_MID_Y, TM_DROP = 69.7, 6.0                      # the road at mid-span, 62 m of clearance under it, and its fall to the towers (estimate)
TM_RAIL, TM_LOW = 6.2, 6.4                         # the rails and the lower roads under the upper road (estimates)
TM_TRACKS = (-2.3, 2.3)                            # the tracks 4.6 m apart (OSM)
TM_LOW_X = 7.3                                     # the lower roads either side of them (OSM)
TM_CABLE_X = 17.9                                  # the cables' planes, through the deck's edges, just outside the road (estimate)
TM_ANCH = (TM_LEN - 81.0, TM_LEN)                  # the Tsing Yi anchorage: where the outline widens, to its end
TM_LANE = 3.5


def tm_road(t):
    """The upper road's level: a parabola between the towers, straight on along its slope outside them."""
    mid, half = (TM_P0 + TM_P1) / 2, (TM_P1 - TM_P0) / 2
    d = abs(t - mid)
    if d <= half:
        return TM_MID_Y - TM_DROP * (d / half) * (d / half)
    return TM_MID_Y - TM_DROP - 2 * TM_DROP / half * (d - half)


def tm_cable(t):
    """The main cables: a parabola over the main span down to 4 m over the road, a flat curve over the hung Ma Wan side span to the
    pier at its end and on down to the anchorage under the deck, and straight to the Tsing Yi anchorage."""
    saddle = TM_H - 1.5
    if TM_P0 <= t <= TM_P1:
        u = (t - (TM_P0 + TM_P1) / 2) / ((TM_P1 - TM_P0) / 2)
        low = TM_MID_Y + 4.0
        return low + (saddle - low) * u * u
    if t > TM_P1:
        end = TM_LEN - 12.0
        return saddle + (tm_road(end) + 3.0 - saddle) * (t - TM_P1) / (end - TM_P1)
    pier = TM_PIER_MW[1]
    if t >= pier:
        u = (t - pier) / (TM_P0 - pier)
        foot = tm_road(pier) + 0.5
        return foot + (saddle - foot) * u - 4 * 8.7 * u * (1 - u)      # its sag: the main span's cable at this span's length
    return tm_road(pier) + 0.5 + (28.0 - tm_road(pier) - 0.5) * (pier - t) / (pier - 30.0)


def tm_band(m, mat, section, a, b, tm):
    """A length of the deck's edge cladding on both sides: section [(x, down from the road)] in order, convex."""
    n = len(section)
    for s in (-1, 1):
        p = [(s * x, tm_road(t) - d, t - tm) for t in (a, b) for x, d in section]
        m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def tm_deck(m, tm):
    narrow = [(TM_P0 - 9.0, TM_P0 + 9.0), (TM_P1 - 9.0, TM_P1 + 9.0), (TM_LEN - 47.0, TM_LEN)]
    ts = sorted(set(nj_steps(0.0, TM_P0, 40.0) + nj_steps(TM_P0, TM_P1, 40.0) + nj_steps(TM_P1, TM_LEN, 40.0) + [t for n in narrow for t in n]))
    for a, b in zip(ts, ts[1:]):
        half = TM_NARROW if any(n0 - 0.1 < a and b < n1 + 0.1 for n0, n1 in narrow) else TM_HALF
        def slab(mat, x0, x1, d0, d1):
            deckbox(m, mat, x0, x1, a - tm, tm_road(a) - d0, tm_road(a) - d1, b - tm, tm_road(b) - d0, tm_road(b) - d1)
        slab("asphalt", -TM_EDGE, TM_EDGE, 0.35, 0.0)
        slab("paint_grey", -TM_EDGE, TM_EDGE, 0.9, 0.35)
        slab("concrete_light", -0.5, 0.5, 0.0, -0.9)                                 # the median's barrier
        for s in (-1, 1):
            slab("steel", *sorted((s * (TM_EDGE - 0.3), s * (TM_EDGE - 0.1))), 0.0, -1.1)                  # the parapets
            slab("asphalt", *sorted((s * (TM_LOW_X - 2.4), s * (TM_LOW_X + 2.4))), TM_LOW + 0.3, TM_LOW)
        # The steel cladding, brought to a blunt nose for the wind, with the slot along it that lights the lower deck.
        tm_band(m, "aluminium", [(TM_EDGE, 0.0), (half, 1.7), (half, 2.1), (TM_EDGE, 2.4)], a, b, tm)
        tm_band(m, "aluminium", [(TM_EDGE - 0.5, 5.2), (half, 5.6), (half, 6.0), (TM_EDGE - 0.5, TM_DEPTH)], a, b, tm)
        slab("paint_grey", 0.5 - TM_EDGE, TM_EDGE - 0.5, TM_DEPTH, 6.9)                               # the lower floor
        slab("gravel", -4.5, 4.5, 6.9, TM_RAIL + 0.2)                                # the ballast, the rails
        for x in TM_TRACKS:
            for r in (-0.751, 0.751):
                slab("steel", x + r - 0.04, x + r + 0.04, TM_RAIL + 0.18, TM_RAIL)
            slab("iron", x - 0.04, x + 0.04, TM_RAIL - 4.95, TM_RAIL - 5.03)         # the overhead wire
    # The lanes where the game drives them, 2.5 m from the middle (core.motorway): solid edges and dashes; below, the edges of one lane.
    lane_lines(m, ts, tm_road, tm, [s * (2.5 + k * TM_LANE) for s in (-1, 1) for k in (0, 3)],
               [s * (2.5 + k * TM_LANE) for s in (-1, 1) for k in (1, 2)])
    lane_lines(m, ts, lambda t: tm_road(t) - TM_LOW, tm, [s * TM_LOW_X + e * TM_LANE / 2 for s in (-1, 1) for e in (-1, 1)], [])
    for x in TM_TRACKS:
        sleepers(m, lambda t, a, x=x: (x + a, tm_road(t) - TM_RAIL - 0.18, t - tm), 0.0, TM_LEN)
    n = int(round(TM_LEN / 18.0))
    for k in range(1, n):                          # the frames between the decks
        t = TM_LEN * k / n
        y = tm_road(t)
        for s in (-1, 1):
            m.cbox("paint_grey", s * (TM_EDGE - 0.3), t - tm, 0.45, 0.6, y - 5.5, y - 2.2)
            m.cbox("paint_grey", s * 4.75, t - tm, 0.35, 0.5, y - 6.95, y - 0.85)


def tm_cables(m, tm):
    ends = [30.0, TM_PIER_MW[1], TM_P0, TM_P1, TM_LEN - 12.0]
    ts = [30.0] + nj_steps(ends[1], ends[2], 40.0) + nj_steps(ends[2], ends[3], 40.0)[1:] + [ends[4]]
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("steel", (s * TM_CABLE_X, tm_cable(a), a - tm), (s * TM_CABLE_X, tm_cable(b), b - tm), 0.55, 0.55, seg=6)
        # The hangers every 18 m: over the main span and the Ma Wan side span; the Tsing Yi spans stand on piers and have none.
        for t0, t1, count in ((TM_P0, TM_P1, 76), (TM_PIER_MW[1], TM_P0, 19)):
            for k in range(1, count):
                t = t0 + (t1 - t0) * k / count
                if tm_cable(t) - tm_road(t) > 0.8:
                    m.beam("steel", (s * TM_CABLE_X, tm_cable(t), t - tm), (s * TM_CABLE_X, tm_road(t) - 0.6, t - tm), 0.2)


def tm_tower(m, tp, tm):
    """A portal tower: two concrete legs leaning in, 53.8 m over them at the foot (OSM), and four deep cross beams."""
    z = tp - tm
    lean = lambda y: 22.9 - 5.0 * y / TM_H           # a leg's middle
    for s in (-1, 1):
        m.taper("concrete_light", 8.0, 6.0, 0.0, TM_H - 2.0, z - 8.0, z + 8.0, z - 4.5, z + 4.5, cx=s * lean(0.0), cx1=s * lean(TM_H))
        m.box("concrete", s * TM_CABLE_X - 2.4, s * TM_CABLE_X + 2.4, TM_H - 2.0, TM_H, z - 4.0, z + 4.0)      # the saddle's housing
        beacon(TM_ID, m, s * TM_CABLE_X, TM_H - 1.0, z + 4.0, box=False)
        m.box("beacon_red", s * TM_CABLE_X - 0.4, s * TM_CABLE_X + 0.4, TM_H - 0.9, TM_H - 0.1, z + 3.9, z + 4.3)
    under = tm_road(tp) - TM_DEPTH
    for y0, y1 in ((under - 9.5, under - 1.0), (106.0, 113.0), (151.0, 158.0), (194.0, 201.0)):
        x = lean((y0 + y1) / 2) - 2.5
        half = 7.0 - 3.0 * y0 / TM_H
        m.box("concrete_light", -x, x, y0, y1, z - half + 0.8, z + half - 0.8)
        for s in (-1, 1):                          # the beams' sunk panels, on both faces
            z0, z1 = sorted((z + s * (half - 0.85), z + s * (half - 0.75)))
            m.box("concrete_dark", -x + 3.5, x - 3.5, y0 + 1.8, y1 - 1.8, z0, z1)
    m.box("concrete", -30.0, 30.0, -12.0, 4.0, z - 13.0, z + 13.0)
    m.box("stone_masonry", -33.0, 33.0, -12.0, 1.5, z - 16.0, z + 16.0)


def tm_pier(m, t, tm):
    y = tm_road(t) - TM_DEPTH
    for s in (-1, 1):
        m.taper("concrete_light", 5.0, 4.0, -8.0, y - 3.0, t - tm - 2.0, t - tm + 2.0, t - tm - 1.6, t - tm + 1.6, cx=s * 11.0)
    m.box("concrete_light", -14.5, 14.5, y - 3.0, y, t - tm - 2.0, t - tm + 2.0)


def tm_anchorages(m, tm):
    # Ma Wan: a block under the deck that takes the cables low down, and the abutment on it.
    y = tm_road(20.0) - TM_DEPTH - 0.6
    m.box("concrete", -24.0, 24.0, -8.0, 34.0, -tm, 62.0 - tm)
    m.box("concrete_light", -15.0, 15.0, 34.0, y, -tm, 20.5 - tm)
    m.box("concrete_dark", -24.5, 24.5, 33.0, 34.2, -tm, 62.5 - tm)
    # Tsing Yi: the abutment under the deck and the two shoulders beside it that hold the cables.
    a, b = TM_ANCH
    m.box("concrete", -15.0, 15.0, -8.0, tm_road(b) - TM_DEPTH - 0.1, b - 24.0 - tm, b - tm)
    for s in (-1, 1):
        x0, x1 = sorted((s * TM_NARROW, s * 24.0))
        m.taper("concrete", 6.6, 6.6, -8.0, tm_road(b) + 4.5, b - 46.0 - tm, b - tm, b - 26.0 - tm, b - tm, cx=(x0 + x1) / 2)
        x0, x1 = sorted((s * 11.0, s * 33.0))      # the wide cross wall at the outline's shoulders
        m.box("concrete_light", x0, x1, -8.0, tm_road(a) - TM_DEPTH - 0.1, a - tm, a + 9.0 - tm)


def tm_real(m):
    tm = TM_LEN / 2
    tm_deck(m, tm)
    tm_cables(m, tm)
    for tp in (TM_P0, TM_P1):
        tm_tower(m, tp, tm)
    for t in TM_PIER_MW + TM_PIER_TY[:2]:          # the third Tsing Yi pier is the cross wall's
        tm_pier(m, t, tm)
    tm_anchorages(m, tm)
    n = 44
    for k in range(n):                             # the lamps along both edges of the upper road
        t = TM_LEN * (k + 0.5) / n
        y = tm_road(t)
        for s in (-1, 1):
            m.box("steel", s * 16.65 - 0.1, s * 16.65 + 0.1, y, y + 10.0, t - tm - 0.1, t - tm + 0.1)
            m.box("light_warm", s * 15.9 - 0.75, s * 15.9 + 0.75, y + 10.0, y + 10.25, t - tm - 0.25, t - tm + 0.25)
            lamp_light(TM_ID, s * 15.7, y + 10.0, t - tm)


def tm_tables(at):
    tm = TM_LEN / 2
    solids = [(s * 21.9, tp - tm, 5.0, 8.0, TM_H) for tp in (TM_P0, TM_P1) for s in (-1, 1)]
    solids += [(s * 11.0, t - tm, 2.5, 2.0, tm_road(t) - TM_DEPTH) for t in TM_PIER_MW + TM_PIER_TY[:2] for s in (-1, 1)]
    a, b = TM_ANCH
    solids.append((0.0, 31.0 - tm, 24.0, 31.0, 34.0))
    solids += [(s * 22.0, a + 4.5 - tm, 11.0, 4.5, tm_road(a) - TM_DEPTH) for s in (-1, 1)]
    solids.append((0.0, b - 12.0 - tm, 24.0, 12.0, tm_road(b) - TM_DEPTH))
    ts = nj_steps(0.0, TM_P0, 90.0) + nj_steps(TM_P0, TM_P1, 90.0)[1:] + nj_steps(TM_P1, TM_LEN, 90.0)[1:]
    deck = [(t - tm, tm_road(t) - TM_DEPTH) for t in ts]
    line = lambda x, down, back=False: [(x, tm_road(t) - down, t - tm) for t in (reversed(ts) if back else ts)]
    # The rural road one way: its lane stays in the middle, where the one-way street's would be 1.1 m off it, beside a parking lane.
    low = ['network = "road"', 'preset = "core.rural-road"', "lanes = [1, 0]", f"lane_width_m = {num(TM_LANE)}", "speed_kmh = 50"]
    decks = [
        ("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [3, 3]", f"lane_width_m = {num(TM_LANE)}"], line(0.0, 0.0)),
        ("rail", ['network = "rail"', 'rail = "metro"', "tracks = 2", 'electrification = "overhead"', 'power = "1.5kV DC"', "gauge_mm = 1432"],
         line(0.0, TM_RAIL)),
        # The lower roads (ways 517711048 and 517711051): to Tsing Yi on the left, reversible with no hours tagged, so the hours the
        # map importer gives a road tagged oneway=reversible (LaneControlSpec.AfternoonWindow); to Lantau on the right.
        ("road-lower-eastbound", low + ['reversible = ["forward 1 12:00-20:00"]', 'reversible_by = "signals"'], line(-TM_LOW_X, TM_LOW)),
        ("road-lower-westbound", low, line(TM_LOW_X, TM_LOW, back=True)),
    ]
    return bridge_tables(at, solids, deck, TM_HALF, TM_DEPTH + 6.0, decks)


register_piece(
    TM_ID, "Tsing Ma Bridge",
    "Hong Kong's great suspension bridge on the way to its airport, opened in 1997: 2.2 km from Ma Wan to Tsing Yi with a main span of "
    "1 377 m between two concrete towers 206 m high, the longest carrying both road and rail when it opened. Three motorway lanes each "
    "way run on top; inside the covered lower deck are the two tracks of the Lantau and Airport Railway (1432 mm, 1.5 kV DC) and a sheltered road "
    "of one lane each way for high winds. The cables hold up the main span and the Ma Wan side span; the Tsing Yi spans stand on piers.",
    "Tsing Ma Bridge", "way/635348630", TM_LINE, 0.0, TM_LEN, tm_real, tm_tables,
    dict(road_speed_kmh=80, rail_speed_kmh=135, datum="sea"), depth_m=14.0)      # the footings go 12 m below the sea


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
