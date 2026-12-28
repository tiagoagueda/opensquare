#!/usr/bin/env python3
"""Generates the base game's landmarks of the Mediterranean: Italy, the Vatican, Greece and Turkey.

    python3 Tools/assets/landmarks_mediterranean.py [--list]

core.landmarks-mediterranean: unique landmarks that stand for real structures, each placeable once per map
([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it
where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS.md
(entries 46, 49, 59, 60, 61, 64, 70, 71 and 72). The models are original, stylised and true to the scale of the
figures below, never traced from drawings or photographs. Patterned on landmarks_spain.py.

Figures and where they come from (Wikipedia's English articles and, for the Rion-Antirion Bridge, the French one, and the
OpenStreetMap outlines, all read on 6 December 2026; a figure marked "memory" is from memory and approximate). Positions
and outlines come from OpenStreetMap: the objects were found with Photon (photon.komoot.io, an OSM geocoder) because
Nominatim answered every request with HTTP 629 that day, then read from OSM's own API (/api/0.6/<way or relation>/full);
Nominatim's results are kept for the four it did answer (the Colosseum, St Peter's, Pisa and Florence). The middle of an
outline's bounds is the origin; the minimum-area rectangle of the outline gives its axis.

- Colosseum, Rome (Flavian Amphitheatre, AD 72 to 80): an ellipse 189 by 156 m (Wikipedia: "about 189 m long and 156 m
  wide"), the outer wall 48 m high, three arcaded storeys (Doric, Ionic, Corinthian) and an attic, 80 arches a level, an
  arena 83 by 48 m (one of Wikipedia's two figures; the other is 87 by 55 m), some 50,000 seats. OSM relation 1834818
  (the archaeological site, 136 points) gives the middle (41.8902603, 12.4923737) and the long axis, bearing 82 degrees,
  drawn along the model's Z; its outline is 169 by 149 m, smaller than the ellipse (it is the site's line inside the
  walls), so the true figures are used. The storeys' heights (10.6, 11.9, 11.9 and 13.6 m: they add to 48 m), the
  inner ring (17 m inside the outer wall), the cavea's slope and the hypogeum's walls are stylised or from memory. As
  today, the outer wall stands in full only on the north side, steps down round the ends and is gone on the south,
  where the inner ring shows: that is why the model is only about 143 m across.
- Leaning Tower of Pisa (1173 to 1372): 55.86 m on the low side and 56.67 m on the high side, outer diameter 15.484 m at
  the base, inner 7.368 m, 8 storeys, a lean of about 3.97 degrees and about 3.9 m of displacement at the top (all
  Wikipedia, after the stabilisation of 1990 to 2001). OSM relation 12982355 (24 points, 16.4 m across) gives the
  base's middle. The model is built on a tilted axis: every storey is a drum perpendicular to it, so the lean is
  exactly 3.97 degrees (the top is 56.8 sin 3.97 = 3.93 m off the base's middle); the real tower is slightly banana-shaped
  (each storey was corrected as it was built), which is not drawn. The storeys' heights (base 8.6 m, six loggias of
  5.9 m, belfry about 9 m under a roof) and the column counts (15 blind arches, 30 columns a loggia: memory) are
  stylised. It leans south, so +Z faces south (heading 180): the lean is towards the front.
- The rest of Pisa's Piazza dei Miracoli (issue #1682; OSM and the pages named here read on 25 December 2026). The cathedral (way 22945163,
  the facade west): begun in 1063, consecrated in 1118 (Wikipedia), the outline 100 m long with its steps and 72 m across the transept,
  the elliptical dome over the crossing. The Baptistery (way 22945162; the dome's ring, way 252318285, gives its middle): 107.24 m round
  and 54.86 m high, 1152 to 1363, the dome covered half in tiles, towards the sea, and half in lead (opapisa.it and the Italian Wikipedia).
  The Camposanto (relation 154289, bearing 185.7): begun in 1277, finished in 1464, 43 blind arches along the south wall, the Dal
  Pozzo chapel of 1594 at the east end with its dome (Italian Wikipedia); its lead roof is the one put back after the fire of 27 July 1944.
  Estimated: the roofs' levels, the cathedral's dome (51 m to its cross) and the walls of the Camposanto (about 13 m), the counts of small
  arches, the windows.
- St Peter's Basilica, Vatican City: 220 m long, 150 m wide, 136.6 m to the top of the dome, 21,095 square metres
  outside (Wikipedia). OSM way 244159210 (147 points, 217 by 157 m: its long axis bears 89 degrees, the facade east) gives
  the middle (41.9021616, 12.4537133). From memory, approximate: the facade 114.7 m wide and 45.5 m high with 8
  columns and 13 statues, the roof levels. The body follows the outline since issue #1682 (three apses, the block round the crossing with
  its cut corners, the nave with its chapels: the first model had a plain cross), and the dome vatican.va's figures (the drum 58.9 m
  across its buttresses, 41.5 m inside; the first was a third too slim). The lantern's shape and the two small domes are stylised.
- St Peter's Square (1656 to 1667; read on 25 December 2026): 284 columns and 88 pillars in four rows, 140 saints (vatican.va), the
  columns 13 m high (stpetersbasilica.info), the obelisk 25.5 m, 41 m to its cross, set up in 1586, the fountains of 1613 and 1675 (the
  English Wikipedia). OSM has every column (building:part ways): circles fitted to them give each side's middle, the rows'
  radii (66.0, 71.75, 78.4 and 84.2 m) and the 3.66 degrees between columns; the corridors follow ways 255907697 and 149958437. Drawn: 136
  columns a side in the curve and those of the three fronts of each arm, seventy saints a side. Estimated: the entablature's and the
  roofs' heights, the corridors' (16.7 m), the lines in the paving. The real square falls about 6 m from the steps to the obelisk's level
  (the Italian Wikipedia: 3 percent); here it is flat, as the game's pad is.
- Florence Cathedral (Santa Maria del Fiore): 153 m long, 38 m wide and 90 m across the crossing, the dome's base 52 m
  up and 44 m across (inner), 114.5 m to the top of the cross, the neo-Gothic facade of 1876 to 1887 in white, green and
  red marble (Wikipedia). OSM way 43768260 (40 points, 97 by 156 m, axis 91 degrees, the facade west) gives the middle.
  Giotto's Campanile (way 251650632, 14.6 by 14.3 m, 84.7 m high; 1334 to 1359, 414 steps: Wikipedia) and the Baptistery (way
  166821303, 33.8 by 37.7 m across flats and corners, its lantern of 1150: Wikipedia, which no longer holds with a consecration in
  1059; its height, 38 m with the lantern, is from memory) are pieces of their own on their outlines. Stylised or from memory: the
  nave's roof levels, the tribunes' size, the dome's outer profile (a pointed octagonal dome of 8 ribs), the lantern's
  height, the marble bands, the facade's gables.
- Parthenon and the Acropolis, Athens: the Parthenon is 69.5 by 30.9 m (Wikipedia, "overall"; 73 by 34 m with the
  steps), 13.72 m high, 8 columns by 17, a cella of 29.8 by 19.2 m. OSM way 910010406 (4 corners, 72.5 by 33.8 m) gives
  its place and its axis, bearing 77 degrees, +Z its east front; its column diameter (1.9 m), height (10.43 m) and
  the pediment (3.4 m) are from memory. The rock's outline is OSM relation 4423249 (ele=156), 337 by 136 m and about
  30,000 square metres, simplified to 62 points (2.5 m) and drawn as a flat platform with a 4.5 m wall; the
  rock's height above the city (about 70 m) is left to the map's terrain. The Erechtheion (way 910010334, 27.7 by
  24.1 m, axis 86 degrees), the Temple of Athena Nike (relation 12352554, 8.5 by 5.7 m) and the Propylaea (relation 12352555) are pieces
  of their own on their outlines, drawn anew for issue #1682 from the walls and columns mapped in OSM (read on 25 December 2026; the first
  model had the Propylaea 10 m too far south under a whole roof, and terracotta on the Erechtheion, which has no roof). The
  Propylaea: the west front 18.12 m wide, Doric columns 8.81 m and Ionic ones 10.29 m high (Dooge, The Acropolis of Athens, 1908), the
  picture gallery 10.75 by 9 m (worldhistory.org). The walls' piece carries the Beule Gate, 23 m wide with a middle 7 m wide and high
  between towers that stand 5 m out (Wikipedia; the towers' height is an estimate), and the pedestal of Agrippa, 8.9 m high
  (historica.unibo.it). Estimated: the heights of the Erechtheion and of the Nike temple, and all floor levels: on the real rock they differ
  by metres, here all stand on one level. Not drawn: the Odeon, the Old Museum, the Arrephorion, the Brauronion, the later ruins, and the
  scaffolding of the restoration that has gone on since 1975, too small a change for stages of its own. The Parthenon is shown as it
  stands, without its roof and cella partition, and with the middle of its long sides fallen (1687).
- Hagia Sophia, Istanbul (532 to 537; a mosque since 2020): 82 by 73 m, 55 m high inside (55.6 m), the dome 31 to
  33 m across on pendentives (Wikipedia); four minarets of about 60 m (memory). OSM way 109862851 is the whole complex with
  its Ottoman additions (134 by 132 m; its sides bear 124 and 34 degrees); its middle (41.0085113, 28.9799976) is the
  origin, and the apse (a bump at the south-east end, bearing 124) fixes the axis: +Z is the entrance end, heading 304.
  The nave's axis, 24 m to the right of the origin, is read from where the outline's main block lies; the narthex and the apse
  make the building about 100 m long. The model is stylised from memory: the aisles' and nave's heights, the buttresses,
  the exedrae, the narthex, the 40 windows of the dome (a count from memory) and the minarets' positions. The tombs and
  the other Ottoman buildings round it are not drawn.
- Milan Cathedral (Duomo di Milano): 158.6 by 92 m, the nave about 45 m, the spire with the Madonnina 108.5 m, 135 spires
  (Wikipedia). OSM relation 18017026 (184 points, 156.6 by 89.2 m, the facade west) gives the middle and the axis. From
  memory: five aisles and their roof levels, the transept's width (89 m), the tiburio, the facade's width (59 m) and stepped
  gables, the position of the six facade buttresses. The pinnacles drawn (about 130) stand where the buttresses and
  roof lines would put them, not on the real ones.
- Ponte Vecchio, Florence (1345): 95 m (docs/LANDMARKS.md), three segmental arches of 27, 30 and 27 m with a rise of 3.5
  to 4.4 m (Wikipedia). OSM relation 5342094 (50 points, 107.4 by 29.4 m, axis 25 degrees, Oltrarno to the north bank)
  gives the middle. Stylised or estimated: the street's level (9 m above the river bed), the piers' widths (5 m), the shops
  (bays of 4.6 m, two storeys, hipped roofs: the real ones vary), the backshops on brackets and the Vasari Corridor
  above the east (upstream) shops, its size (4.6 by 3.8 m) and level; the three large windows of 1939 at the middle. A
  pedestrian bridge: one [deck-path] (core.footpath), no datum.
- Rion-Antirion Bridge (Charilaos Trikoupis Bridge, 2004): 2,883 m, the cable-stayed deck 2,252 m in 5 spans (286 + 560 +
  560 + 560 + 286 m) on four pylons 160 m above the sea (they rise 115 m above their piers) carrying 368 stays in a
  fan, the deck 27.2 m wide with two lanes each way, the approach viaducts 392 m (Rio) and 239 m (Antirrio), piers on
  circular bases 90 m across with an upper inverted pyramid 38 m square (French Wikipedia; the English article says
  2,880 m and 28 m). OSM way 1313119980 is a closed outline 2,892 m long with its ends (bearing 337 from the Rio end to the
  Antirrio end, height=52): its two ends fix the axis, the middle is the origin of the whole. The deck is kept at 52 m (OSM's
  height tag is the navigation clearance; the real deck is not level) along the cable-stayed part and falls at 6 percent
  (an estimate) to 28.5 m at Rio and 37.6 m at Antirrio; the piers' height (30 m), the legs' shape (four legs meeting in
  a mast above the deck) and the stays' fan are stylised or estimated. The road is OSM's (ways 8875307 and 87883383, read
  8 December 2026): the A5 motorway, two lanes each way, maxspeed 80 (60 on the short ends at the toll side, not declared). Split into three pieces (Rio side 958
  m, middle 1,120 m, Antirrio side 805 m), cut in the middle of a main span so that their lines meet end to end; each
  piece's [location] is its own middle, on the bridge's axis, and all three carry the same heading.

Attractions ([attraction]) are estimates in every case (hours, tickets, capacities and stays are not read from the
operators' pages), except that Hagia Sophia's hours (daily 09:00 to 19:30) are OSM's opening_hours tag.

Sites (issue #1682): Pisa's square, St Peter's, Florence's cathedral square and the Acropolis are each several assets and one blueprint
(PACK["sites"], landmark_blueprints.py). The old asset's id stays on the main building. Their pieces' own places come from site_at.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north: the Colosseum's is the bearing of its
long axis (82, along Z); the tower of Pisa's is south (180, the way it leans); St Peter's faces east, along its axis (89);
Florence Cathedral faces west (271); the Parthenon's is its axis, front east (77), and the Acropolis follows it;
Hagia Sophia's is its entrance end (304); Milan Cathedral faces west (270); the Ponte Vecchio runs along 25; the three Rion
pieces along the bridge, from Rio to Antirrio (336.6).

X mirror: the game negates glTF's X (docs/ASSETS.md). Everything here but the Rion pieces is drawn in real axes (+X a right
angle clockwise from +Z) about the OSM point, mirrored by finish() and then moved so that the middle of its bounds is on its
origin; its [location] is the OSM point moved by the same offset (origin_at), and the Ponte Vecchio's deck line is mirrored
and shifted with it (game_point). The Rion pieces are symmetric about x = 0 and need no mirror. Each model was looked at
from several sides in a WebGL view with X mirrored back.

Original work, MIT like the rest of the repository. Writes Assets/StreamingAssets/Packages/core.landmarks-mediterranean/
the same way as landmarks_spain.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import GAME_PER_DEGREE, Kit, coord, game_origin, poly_prism, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-mediterranean"
PACK = dict(
    name="Mediterranean landmarks",
    description="Unique landmarks of Italy, the Vatican, Greece and Turkey at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Italy, the Vatican, Greece and Turkey, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}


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


# =============================================================================
# Real axes, the game's axes and the origin
# =============================================================================
#
# Each model is drawn in real-world axes about the OSM object's point (+Z the heading, +X a right angle
# clockwise from it), mirrored for the game (which negates glTF's X) and moved so that the middle of its
# bounds is on its origin; its [location] is the OSM point moved by the same offset (origin_at).

SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish = KIT.finish


def origin_at(build, light_id, lat, lon, heading):
    """landmark_kit's origin_at for this file's *_real builders, which draw in real axes only: it finishes them."""
    return KIT.origin_at(build, light_id, lat, lon, heading, finish_build=True)


def game_point(light_id, x_real, y, z):
    """A point in real axes (x right of the heading) as the finished model's axes have it."""
    sx, sz = SHIFTS[light_id]
    return (round(-x_real - sx, 3) + 0.0, y, round(z - sz, 3) + 0.0)


def local(origin, heading, lat, lon):
    """A place (lat, lon) in real axes about origin: (x to the right of the heading, z along it), metres."""
    per_degree = math.pi / 180 * 6371000.0
    e = (lon - origin[1]) * per_degree * math.cos(math.radians(origin[0]))
    n = (lat - origin[0]) * per_degree
    h = math.radians(heading)
    return (e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h))


def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees about Y (+ turns +X towards -Z)."""
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    poly_prism(m, mat, [(cx + u * c + v * s, cz - u * s + v * c) for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd))], y0, y1)


def sloped(m, mat, pts, y0, ytop):
    """A convex polygon prism whose top is given per corner: ytop is a list, one height per corner."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, ytop[i], z) for i, (x, z) in enumerate(pts)]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def ring_of(m, mat, n, cx, cz, r, make):
    """Calls make(angle, x, z) at n points round a circle."""
    for i in range(n):
        a = 2 * math.pi * i / n
        make(a, cx + r * math.sin(a), cz + r * math.cos(a))


class Frame:
    """A small building drawn in its own axes (u across, v along its front axis), turned deg degrees clockwise and placed at (cx, cz)."""

    def __init__(self, m, cx, cz, deg=0.0):
        self.m, self.cx, self.cz = m, cx, cz
        self.c, self.s = math.cos(math.radians(deg)), math.sin(math.radians(deg))

    def pt(self, u, v):
        return (self.cx + u * self.c + v * self.s, self.cz - u * self.s + v * self.c)

    def box(self, mat, u0, u1, y0, y1, v0, v1):
        poly_prism(self.m, mat, [self.pt(u0, v0), self.pt(u1, v0), self.pt(u1, v1), self.pt(u0, v1)], y0, y1)

    def col(self, mat, u, v, r0, r1, y0, y1, seg=8):
        x, z = self.pt(u, v)
        self.m.frustum(mat, x, z, r0, r1, y0, y1, seg=seg)

    def gable(self, mat, u0, u1, v0, v1, y, rise, along="v"):
        """A pitched roof whose ridge runs along v (the front axis) or along u."""
        base = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
        if along == "v":
            uc = (u0 + u1) / 2
            top = [(uc, v0), (uc, v1)]
            faces = [(0, 1, 2, 3), (0, 3, 5, 4), (1, 2, 5, 4), (0, 1, 4), (3, 2, 5)]
        else:
            vc = (v0 + v1) / 2
            top = [(u0, vc), (u1, vc)]
            faces = [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)]
        pts = [(self.pt(u, v)[0], y, self.pt(u, v)[1]) for u, v in base] + [(self.pt(u, v)[0], y + rise, self.pt(u, v)[1]) for u, v in top]
        self.m.solid(mat, pts, faces)

    def slab(self, mat, pts, v0, v1):
        """A convex polygon in the wall's plane, its (u, y) corners in order, from v0 to v1: a gable, a stone of an arch, a raking cornice."""
        n = len(pts)
        p = []
        for v in (v0, v1):
            for u, y in pts:
                x, z = self.pt(u, v)
                p.append((x, y, z))
        self.m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def wall_frame(m, a, b, inside):
    """A Frame on the wall from a to b, (x, z) points: u along it from its middle, v out of it, away from `inside`; and its half length."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    nx, nz = dz, -dx
    cx, cz = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
    if nx * (cx - inside[0]) + nz * (cz - inside[1]) < 0:
        nx, nz = -nx, -nz
    return Frame(m, cx, cz, math.degrees(math.atan2(nx, nz))), math.hypot(dx, dz) / 2


def arcade(f, u0, u1, n, y0, spring, mat, d=0.35, w=0.7, seg=4, v=0.0, last=True):
    """n round arches on posts w wide from u0 to u1, standing d out of the wall at v; the arches spring at `spring`.
    last=False leaves out the last post, for a wall that turns a corner into the next arcade."""
    step = (u1 - u0) / n
    for i in range(n + 1 if last else n):
        u = u0 + step * i
        f.box(mat, u - w / 2, u + w / 2, y0, spring, v - 0.05, v + d)
    ri, ro = step / 2 - w / 2, step / 2
    for i in range(n):
        uc = u0 + step * (i + 0.5)
        for k in range(seg):
            a0, a1 = math.pi * k / seg, math.pi * (k + 1) / seg
            f.slab(mat, [(uc + r * math.cos(a), spring + r * math.sin(a)) for r, a in ((ri, a0), (ro, a0), (ro, a1), (ri, a1))], v - 0.05, v + d)


def site_at(build, light_id, lat, lon, heading):
    """origin_at for a building of a site, drawn about a point it shares with its neighbours: the way from that point to the
    building's own middle is laid out in the game's metres, so the pieces stand in the game exactly as they are drawn."""
    return game_origin((lat, lon), origin_at(build, light_id, lat, lon, heading))


# =============================================================================
# Colosseum
# =============================================================================

COLOSSEUM_ID = "colosseum"
COL_OSM = (41.8902603, 12.4923737)     # relation 1834818
COL_HEADING = 82.0
COL_A, COL_B = 94.5, 78.0              # semi-axes: 189 by 156 m, the long axis along the model's Z
COL_TIERS = (0.0, 10.6, 22.5, 34.4, 48.0)


def ell(a, b, t, k=1.0, grow=0.0):
    """Point on the ellipse (semi-axes a along Z, b along X) at angle t, scaled by k, pushed out by grow."""
    x, z = b * math.sin(t), a * math.cos(t)
    nx, nz = x / b ** 2, z / a ** 2
    d = math.hypot(nx, nz)
    return (k * x + grow * nx / d, k * z + grow * nz / d)


def ell_ring(m, mat, a, b, g0, g1, y0, y1, n):
    """A hollow elliptical wall between offsets g0 and g1 (m, outwards positive) from the ellipse a, b, in n wedges."""
    for i in range(n):
        t0, t1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        poly_prism(m, mat, [ell(a, b, t0, 1.0, g1), ell(a, b, t1, 1.0, g1), ell(a, b, t1, 1.0, g0), ell(a, b, t0, 1.0, g0)], y0, y1)


def standing_tiers(a, b, t, north):
    """How many tiers of the outer wall stand at angle t: all four on the north side, none on the south."""
    x, z = ell(a, b, t, 1.0, 0.0)
    nx, nz = x / b ** 2, z / a ** 2
    d = math.hypot(nx, nz)
    northness = (nx * north[0] + nz * north[1]) / d
    return 4 if northness > 0.30 else 3 if northness > 0.05 else 2 if northness > -0.20 else 0


def colosseum_real(m):
    a, b = COL_A, COL_B
    h = math.radians(COL_HEADING)
    north = (math.sin(-h), math.cos(h))        # world north in the model's (x, z)
    n_bays = 80
    # The arena (83 by 48 m) and the hypogeum's walls under where its floor was.
    m.frustum("gravel", 0, 0, 24.0, 24.0, 0.0, 0.3, seg=48, rz0=41.5, rz1=41.5)
    for i in range(-8, 9):
        z = i * 4.6
        half = 24.0 * math.sqrt(max(0.0, 1.0 - (z / 41.5) ** 2)) - 0.5
        if half > 2:
            m.box("concrete_dark", -half, half, 0.3, 1.5, z - 0.3, z + 0.3)
    for x in (-8.0, -3.0, 3.0, 8.0):
        zz = 41.5 * math.sqrt(1.0 - (x / 24.0) ** 2) - 0.8
        m.box("concrete_dark", x - 0.3, x + 0.3, 0.3, 1.5, -zz, zz)
    # The seating (cavea): 60 wedges rising from the podium to the inner ring.
    ai, bi = a - 17.0, b - 17.0
    ns = 48
    for i in range(ns):
        t0, t1 = 2 * math.pi * i / ns, 2 * math.pi * (i + 1) / ns
        pts = [ell(41.5, 24.0, t0, 1.0, 5.0), ell(41.5, 24.0, t1, 1.0, 5.0), ell(ai, bi, t1, 1.0, -2.0), ell(ai, bi, t0, 1.0, -2.0)]
        sloped(m, "concrete", pts, 0.0, [5.5, 5.5, 25.0, 25.0])
    # The ruined ground between the inner and the outer wall.
    for i in range(n_bays):
        t0, t1 = 2 * math.pi * i / n_bays, 2 * math.pi * (i + 1) / n_bays
        if standing_tiers(a, b, (t0 + t1) / 2, north) == 0:
            continue
        pts = [ell(ai, bi, t0, 1.0, -2.0), ell(ai, bi, t1, 1.0, -2.0), ell(a, b, t1, 1.0, -1.0), ell(a, b, t0, 1.0, -1.0)]
        poly_prism(m, "concrete_dark", pts, 0.0, 22.0)
    # The inner wall: two arcaded storeys all round, 3 above in a ring of 40 bays.
    ell_ring(m, "window", ai, bi, 0.4, 1.0, 0.0, 34.4, 64)
    for tier in range(3):
        y0, y1 = COL_TIERS[tier], COL_TIERS[tier + 1]
        for i in range(40):
            t = 2 * math.pi * i / 40
            x, z = ell(ai, bi, t, 1.0, 1.4)
            obox(m, "render_cream", x, z, 1.0, 0.8, math.degrees(math.atan2(x / bi ** 2, z / ai ** 2)), y0, y1 - 1.4)
        ell_ring(m, "render_cream", ai, bi, 0.0, 1.8, y1 - 1.4, y1, 64)
    # The outer wall: four tiers, standing in full only on the north side, a stepped break round to the south.
    for i in range(n_bays):
        t = 2 * math.pi * (i + 0.5) / n_bays
        x, z = ell(a, b, t, 1.0, 0.0)
        nx, nz = x / b ** 2, z / a ** 2
        d = math.hypot(nx, nz)
        nx, nz = nx / d, nz / d
        northness = nx * north[0] + nz * north[1]
        tiers = 4 if northness > 0.30 else 3 if northness > 0.05 else 2 if northness > -0.20 else 0
        # a pier either side of the bay's arch, drawn as one block turned to the wall
        ang = math.degrees(math.atan2(nx, nz))
        for tier in range(tiers):
            y0, y1 = COL_TIERS[tier], COL_TIERS[tier + 1]
            top = y1 - (1.6 if tier < 3 else 0.0)
            ox, oz = x + nx * 0.4, z + nz * 0.4
            # the pier between this bay and the next: at the bay's boundary angle
            tb = 2 * math.pi * (i + 1) / n_bays
            px, pz = ell(a, b, tb, 1.0, 0.4)
            pang = math.degrees(math.atan2(px / b ** 2, pz / a ** 2))
            if tier < 3:
                obox(m, "render_cream", px, pz, 1.35, 1.0, pang, y0, top)
            else:
                # the attic: a solid wall with a small window on every second bay
                obox(m, "render_cream", ox, oz, 3.5, 1.0, ang, y0 + 1.0, y1)
                if i % 2 == 0:
                    obox(m, "window", ox + nx * 0.9, oz + nz * 0.9, 0.7, 0.2, ang, y0 + 4.0, y0 + 8.5)
    # The bands (entablatures) at the top of each tier, and the attic's cornice, as far as the walls stand.
    for tier in range(4):
        y1 = COL_TIERS[tier + 1]
        for i in range(n_bays):
            t0, t1 = 2 * math.pi * i / n_bays, 2 * math.pi * (i + 1) / n_bays
            tm = (t0 + t1) / 2
            x, z = ell(a, b, tm, 1.0, 0.0)
            nx, nz = x / b ** 2, z / a ** 2
            d = math.hypot(nx, nz)
            northness = (nx * north[0] + nz * north[1]) / d
            tiers = 4 if northness > 0.30 else 3 if northness > 0.05 else 2 if northness > -0.20 else 0
            if tier >= tiers:
                continue
            y0b = y1 - (1.6 if tier < 3 else 1.2)
            pts = [ell(a, b, t0, 1.0, 0.6), ell(a, b, t1, 1.0, 0.6), ell(a, b, t1, 1.0, -1.0), ell(a, b, t0, 1.0, -1.0)]
            poly_prism(m, "render_cream", pts, y0b, y1)
    # The dark openings: one recessed ring of the arches in each tier, behind the piers, as far as the walls stand.
    for tier in range(3):
        y0, y1 = COL_TIERS[tier], COL_TIERS[tier + 1] - 1.6
        for i in range(n_bays):
            t0, t1 = 2 * math.pi * (i + 0.12) / n_bays, 2 * math.pi * (i + 0.88) / n_bays
            tm = (t0 + t1) / 2
            x, z = ell(a, b, tm, 1.0, 0.0)
            nx, nz = x / b ** 2, z / a ** 2
            d = math.hypot(nx, nz)
            northness = (nx * north[0] + nz * north[1]) / d
            tiers = 4 if northness > 0.30 else 3 if northness > 0.05 else 2 if northness > -0.20 else 0
            if tier >= tiers:
                continue
            pts = [ell(a, b, t0, 1.0, -0.6), ell(a, b, t1, 1.0, -0.6), ell(a, b, t1, 1.0, -1.1), ell(a, b, t0, 1.0, -1.1)]
            poly_prism(m, "window", pts, y0, y1 - 1.2)


COL_LAT, COL_LON = origin_at(lambda m: colosseum_real(m), COLOSSEUM_ID, COL_OSM[0], COL_OSM[1], COL_HEADING)


@landmark(
    COLOSSEUM_ID, "Colosseum",
    "The Flavian Amphitheatre of Rome, opened in AD 80: an ellipse 189 by 156 m with an outer wall 48 m high in three arcaded "
    "storeys (Doric, Ionic, Corinthian) under an attic, 80 arches a level, seating some 50,000 round an arena 83 by 48 m. As today, "
    "the outer wall stands in full on its north side and has fallen away on the south, where the inner ring shows. Open to visitors.",
    "Colosseo",
    dict(latitude=COL_LAT, longitude=COL_LON, heading_deg=COL_HEADING, osm="relation/1834818"),
    storeys=4, jobs=150, basement_levels=0, depth_m=6.0, recentre=False)
def colosseum(m):
    colosseum_real(m)
    finish(m, COLOSSEUM_ID)


# =============================================================================
# Leaning Tower of Pisa
# =============================================================================

PISA_ID = "leaning-tower-of-pisa"
PISA_OSM = (43.7230066, 10.3966324)    # relation 12982355 (the tower's base ring, 16.4 m across)
PISA_HEADING = 180.0                   # +Z faces south, the way it leans
PISA_LEAN = math.radians(3.97)         # Wikipedia, 2026 state after the 1990s to 2001 stabilisation
PISA_L = 56.8                          # the axis' length, ground to top of the belfry roof


def pisa_real(m):
    """The tower drawn on its own tilted axis: every storey is a drum perpendicular to it, as the stack leans."""
    c, s = math.cos(PISA_LEAN), math.sin(PISA_LEAN)

    def P(h, r=0.0, a=0.0):
        """The point at distance h along the leaning axis and r, at angle a, round it (a = 0 along +X)."""
        x, y = r * math.cos(a), r * math.sin(a)
        return (x, h * c - y * s, h * s + y * c)

    def drum(mat, h0, h1, r0, r1, seg=28):
        m.tube(mat, P(h0), P(h1), r0, r1, seg=seg)

    def post(mat, h0, h1, r, a, t, seg=4):
        m.beam(mat, P(h0, r, a), P(h1, r, a), t)

    # the plinth the tower stands on (steps, flat on the ground)
    m.frustum("paving", 0.0, 0.0, 9.2, 9.2, 0.0, 0.35, seg=28)
    m.frustum("concrete_light", 0.0, 0.0, 8.5, 8.5, 0.35, 0.7, seg=28)
    # ground storey: a blind arcade of 15 columns and arches (stone, with the door on the front)
    drum("trim_white", -1.5, 8.6, 7.74, 7.74)
    for k in range(15):
        a = 2 * math.pi * (k + 0.5) / 15
        post("concrete_light", 0.0, 7.4, 7.82, a, 0.7)
        a2 = a + math.pi / 15
        post("window", 0.6, 5.6, 7.78, a2, 1.4)
    drum("concrete_light", 7.4, 8.6, 7.95, 7.95)
    # the six loggias: 30 columns each in front of a dark inner wall
    h = 8.6
    for k in range(6):
        h0, h1 = h, h + 5.9
        drum("window", h0, h1, 6.7, 6.7, seg=24)
        for j in range(30):
            a = 2 * math.pi * (j + 0.5) / 30
            m.tube("trim_white", P(h0 + 0.5, 7.25, a), P(h1 - 0.6, 7.25, a), 0.26, 0.26, seg=5)
        drum("concrete_light", h0, h0 + 0.5, 7.9, 7.9)
        drum("concrete_light", h1 - 0.6, h1, 7.95, 7.95)
        h = h1
    # the belfry: a narrower drum with its bell openings, a cornice and the roof
    drum("trim_white", h, h + 8.6, 6.3, 6.3, seg=24)
    for j in range(12):
        a = 2 * math.pi * (j + 0.5) / 12
        post("window", h + 2.6, h + 7.2, 6.35, a, 0.9)
    drum("concrete_light", h + 8.6, h + 9.4, 7.0, 7.0)
    drum("terracotta", h + 9.4, PISA_L - 1.6, 5.0, 4.2, seg=24)
    drum("terracotta", PISA_L - 1.6, PISA_L, 4.2, 0.4, seg=24)


PISA_LAT, PISA_LON = origin_at(pisa_real, PISA_ID, PISA_OSM[0], PISA_OSM[1], PISA_HEADING)


@landmark(
    PISA_ID, "Leaning Tower of Pisa",
    "The campanile of Pisa's cathedral, begun in 1173 and leaning 3.97 degrees to the south ever since the soft ground gave way "
    "under it: 8 storeys of white marble, a blind arcade, six loggias of 30 columns and a bell chamber, 55.9 m on its low side and "
    "56.7 m on its high side, 15.5 m across at the foot. The model leans as the real tower does (3.9 m at the top). Open to visitors.",
    "Torre pendente di Pisa",
    dict(latitude=PISA_LAT, longitude=PISA_LON, heading_deg=PISA_HEADING, osm="relation/12982355"),
    storeys=8, jobs=15, basement_levels=0, depth_m=4.0, recentre=False)
def pisa(m):
    pisa_real(m)
    finish(m, PISA_ID)


# ---- The rest of the Piazza dei Miracoli: the cathedral, the Baptistery and the Camposanto ----

LEAD = "zinc"


def pisan_wall(m, a, b, inside, bays, door=None):
    """A two-tier outer wall of the cathedral from a to b: tall blind arches below, pilasters under a straight cornice above, grey
    bands in the white marble. door: the bay with a door."""
    f, half = wall_frame(m, a, b, inside)
    for k in range(6):
        f.box("render_grey", -half, half, 1.6 + 1.75 * k, 1.9 + 1.75 * k, -0.05, 0.07)
    for k in range(4):
        f.box("render_grey", -half, half, 13.2 + 1.5 * k, 13.45 + 1.5 * k, -0.05, 0.07)
    f.box("concrete_light", -half - 0.4, half + 0.4, 0.0, 0.8, -0.05, 0.55)
    arcade(f, -half, half, bays, 0.8, 8.3, "concrete_light", d=0.4)
    f.box("concrete_light", -half - 0.5, half + 0.5, 11.2, 11.8, -0.05, 0.65)
    step = 2 * half / bays
    for i in range(bays + 1):
        u = -half + step * i
        f.box("concrete_light", u - 0.35, u + 0.35, 11.8, 18.7, -0.05, 0.4)
    f.box("concrete_light", -half - 0.5, half + 0.5, 18.7, 19.5, -0.05, 0.65)
    for i in range(bays):
        u = -half + step * (i + 0.5)
        if i == door:
            f.box("door", u - 1.2, u + 1.2, 0.8, 5.6, 0.0, 0.2)
        elif i % 2 == 0:
            f.box("window", u - 0.45, u + 0.45, 4.6, 7.9, 0.0, 0.15)
        else:
            f.box("window", u - 0.45, u + 0.45, 13.6, 16.8, 0.0, 0.15)


def pisa_cathedral_real(m):
    """Santa Maria Assunta: a nave with double aisles, a transept with aisles and an apse at either end, the elliptical dome over
    the crossing. +Z is the facade (west), x = 0 the nave's axis."""
    white, trim, dark = "trim_white", "concrete_light", "window"
    zf, ze = 48.2, -39.0                                   # the body behind the facade, and its east end
    tz0, tz1, tx = -28.2, -3.3, 32.3                       # the transept
    m.box("paving", -19.6, 19.6, 0.0, 0.35, ze - 1.4, 51.6)                              # the marble steps round it
    for sx in (-1, 1):
        m.box("paving", min(sx * 19.6, sx * 33.7), max(sx * 19.6, sx * 33.7), 0.0, 0.35, tz0 - 1.4, tz1 + 1.4)
    # the aisles and their lean-to roofs, the nave and the transept above them
    m.box(white, -18.2, 18.2, 0.0, 19.5, ze, zf)
    m.box(white, -tx, tx, 0.0, 19.4, tz0, tz1)
    m.box(white, -8.6, 8.6, 19.5, 29.4, ze, zf)
    m.gable_roof(LEAD, -9.1, 9.1, ze - 0.3, zf, 29.4, 4.2, along="z")
    m.box(white, -tx, tx, 19.4, 26.6, -21.2, -9.2)
    m.gable_roof(LEAD, -tx - 0.3, tx + 0.3, -21.7, -8.7, 26.6, 3.4, along="x")
    for sx in (-1, 1):
        sloped(m, LEAD, [(sx * 8.5, ze - 0.3), (sx * 18.8, ze - 0.3), (sx * 18.8, zf), (sx * 8.5, zf)], 19.5, [23.4, 20.0, 20.0, 23.4])
        for za, zb in ((-9.3, tz1 + 0.6), (-21.1, tz0 - 0.6)):
            sloped(m, LEAD, [(sx * 8.5, za), (sx * (tx + 0.3), za), (sx * (tx + 0.3), zb), (sx * 8.5, zb)], 19.4, [22.9, 22.9, 19.9, 19.9])
    # the outer walls
    mid = (0.0, -15.0)
    for sx in (-1, 1):
        pisan_wall(m, (sx * 18.2, tz1), (sx * 18.2, zf), mid, 12)
        pisan_wall(m, (sx * 18.2, ze), (sx * 18.2, tz0), mid, 3)
        pisan_wall(m, (sx * tx, tz0), (sx * tx, tz1), mid, 6)
        pisan_wall(m, (sx * 18.2, tz1), (sx * tx, tz1), mid, 3)
        # the door of San Ranieri is in the south transept's east side, towards the tower
        pisan_wall(m, (sx * 18.2, tz0), (sx * tx, tz0), mid, 3, door=0 if sx < 0 else None)
        pisan_wall(m, (sx * 8.0, ze), (sx * 18.2, ze), mid, 2)
        # the clerestory: small blind arches with a window in every second one
        for za, zb, n in ((-8.6, zf, 16), (ze, -21.8, 5)):
            f, half = wall_frame(m, (sx * 8.6, za), (sx * 8.6, zb), (0.0, (za + zb) / 2))
            arcade(f, -half, half, n, 23.4, 26.8, trim, d=0.25, w=0.45, seg=3)
            f.box(trim, -half, half, 28.8, 29.4, -0.05, 0.4)
            for i in range(0, n, 2):
                u = -half + 2 * half * (i + 0.5) / n
                f.box(dark, u - 0.4, u + 0.4, 24.2, 27.2, 0.0, 0.12)
        for zw in (-9.2, -21.2):
            f, half = wall_frame(m, (sx * 8.6, zw), (sx * tx, zw), (sx * 20.0, -15.2))
            arcade(f, -half, half, 7, 22.8, 24.4, trim, d=0.25, w=0.45, seg=3)
            f.box(trim, -half, half, 26.1, 26.6, -0.05, 0.4)
        # the transept's end over its little apse
        f, half = wall_frame(m, (sx * tx, -21.2), (sx * tx, -9.2), mid)
        arcade(f, -half, half, 4, 20.0, 23.8, trim, d=0.3, w=0.45, seg=3)
        f.box(trim, -half - 0.3, half + 0.3, 26.0, 26.6, -0.05, 0.4)
        ax = sx * 30.3
        m.frustum(white, ax, -15.2, 5.4, 5.4, 0.0, 13.6, seg=16)
        m.frustum(trim, ax, -15.2, 5.8, 5.8, 13.6, 14.2, seg=16)
        m.frustum(LEAD, ax, -15.2, 5.7, 0.4, 14.2, 18.0, seg=16)
        for i in range(-3, 4):
            a = math.pi / 8 * i
            m.cbox(trim, ax + sx * 5.5 * math.cos(a), -15.2 + 5.5 * math.sin(a), 0.45, 0.45, 0.35, 13.6)
    # the main apse: blind arches below, two open galleries above
    ca, r = -41.0, 8.4
    m.frustum(white, 0.0, ca, r, r, 0.0, 12.0, seg=20)
    m.frustum(trim, 0.0, ca, r + 0.5, r + 0.5, 11.4, 12.1, seg=20)
    m.frustum(dark, 0.0, ca, r - 1.0, r - 1.0, 12.0, 21.0, seg=20)
    for y in (16.0, 20.6):
        m.frustum(trim, 0.0, ca, r + 0.3, r + 0.3, y, y + 0.7, seg=20)
    m.frustum(LEAD, 0.0, ca, r + 0.2, 0.6, 21.3, 26.0, seg=20)
    for i in range(11):
        a = math.pi * i / 10
        m.cbox(trim, r * math.cos(a), ca - r * math.sin(a), 0.6, 0.6, 0.35, 11.4)
    for y0, y1 in ((12.0, 16.0), (16.7, 20.6)):
        for i in range(19):
            a = math.pi * i / 18
            m.frustum(white, (r - 0.2) * math.cos(a), ca - (r - 0.2) * math.sin(a), 0.2, 0.2, y0, y1, seg=5)
    f, half = wall_frame(m, (-8.6, ze), (8.6, ze), mid)
    arcade(f, -half, half, 6, 26.0, 27.6, trim, d=0.25, w=0.4, seg=3)
    # the elliptical dome, longer along the nave, on its drum with the Gothic crown of small arches and gables
    cx, cz, rx, rz = 0.4, -15.2, 7.0, 9.3
    m.frustum(white, cx, cz, rx + 0.6, rx + 0.2, 26.0, 33.6, seg=24, rz0=rz + 0.6, rz1=rz + 0.2)
    m.frustum(trim, cx, cz, rx + 0.9, rx + 0.9, 33.6, 34.1, seg=24, rz0=rz + 0.9, rz1=rz + 0.9)
    m.frustum(dark, cx, cz, rx, rx, 34.1, 37.0, seg=24, rz0=rz, rz1=rz)
    m.frustum(trim, cx, cz, rx + 0.8, rx + 0.8, 37.0, 37.5, seg=24, rz0=rz + 0.8, rz1=rz + 0.8)
    for i in range(24):
        a = 2 * math.pi * i / 24
        x, z = cx + (rx + 0.5) * math.sin(a), cz + (rz + 0.5) * math.cos(a)
        m.frustum(white, x, z, 0.24, 0.24, 34.1, 37.0, seg=5)
        m.frustum(trim, x, z, 0.75, 0.0, 37.5, 39.4 if i % 2 else 40.4, seg=4)
    prev = (1.0, 36.8)
    for k in range(1, 8):
        t = k / 7
        now = (math.sqrt(1 - t ** 2.2) if k < 7 else 0.09, 36.8 + 10.2 * t)
        m.frustum(LEAD, cx, cz, rx * prev[0], rx * now[0], prev[1], now[1], seg=24, rz0=rz * prev[0], rz1=rz * now[0])
        prev = now
    m.frustum(trim, cx, cz, 0.8, 0.5, 46.9, 48.4, seg=8)
    m.ellipsoid("yellow_paint", cx, 48.9, cz, 0.55, 0.55, 0.55, seg=6, rings=4)
    m.beam("steel", (cx, 49.3, cz), (cx, 51.2, cz), 0.2)
    m.beam("steel", (cx - 0.6, 50.6, cz), (cx + 0.6, 50.6, cz), 0.18)
    # the facade: seven blind arches and three doors, then four galleries of small columns, the second and the last cut by the roofs
    f = Frame(m, 0.0, 49.6, 0.0)
    f.box(white, -18.5, 18.5, 0.0, 12.4, -1.5, 0.0)
    f.box(trim, -19.0, 19.0, 12.4, 13.2, -1.5, 0.7)
    arcade(f, -18.2, 18.2, 7, 0.35, 8.6, trim, d=0.55, w=0.9, seg=6)
    for k in range(6):
        f.box("render_grey", -18.5, 18.5, 1.9 + 1.75 * k, 2.2 + 1.75 * k, -0.05, 0.07)
    for u, w, h in ((0.0, 1.7, 7.6), (-10.4, 1.25, 6.0), (10.4, 1.25, 6.0)):
        f.box("door", u - w, u + w, 0.35, h, 0.0, 0.25)
    for u in (-5.2, 5.2, -15.6, 15.6):
        f.slab("render_sage", [(u, 6.6), (u + 1.0, 7.8), (u, 9.0), (u - 1.0, 7.8)], 0.0, 0.2)
    f.box(dark, -18.3, 18.3, 13.2, 18.6, -1.5, -0.9)
    arcade(f, -18.2, 18.2, 18, 13.2, 17.4, white, d=0.35, w=0.34, seg=3, v=0.1)
    f.box(trim, -18.9, 18.9, 18.4, 19.2, -1.5, 0.6)

    def gallery(half, y0, top, n):
        """A gallery whose columns reach up to a sloping cornice: top(u) is its underside."""
        for i in range(n + 1):
            u = -half + 2 * half * i / n
            if top(u) - y0 > 0.7:
                f.col(white, u, 0.25, 0.2, 0.18, y0, top(u) + 0.1, seg=5)

    def shoulder(u):
        return 23.4 if abs(u) <= 9.2 else 23.4 - (abs(u) - 9.2) * 0.42

    def gable(u):
        return 34.0 - abs(u) * 0.47

    f.slab(dark, [(-18.2, 19.2), (18.2, 19.2), (18.2, shoulder(18.2)), (9.2, 23.4), (-9.2, 23.4), (-18.2, shoulder(18.2))], -1.5, -0.9)
    gallery(18.0, 19.2, shoulder, 18)
    f.box(trim, -9.4, 9.4, 23.4, 24.1, -1.5, 0.6)
    f.box(dark, -8.7, 8.7, 24.1, 29.0, -1.5, -0.9)
    arcade(f, -9.0, 9.0, 8, 24.1, 27.6, white, d=0.35, w=0.34, seg=3, v=0.1)
    f.box(trim, -9.6, 9.6, 28.8, 29.5, -1.5, 0.6)
    f.slab(dark, [(-9.2, 29.5), (9.2, 29.5), (0.0, 34.0)], -1.5, -0.9)
    gallery(9.0, 29.5, gable, 8)
    for s in (-1, 1):
        f.slab(trim, [(s * 9.4, 23.4), (s * 9.4, 24.1), (s * 18.9, shoulder(18.9) + 0.7), (s * 18.9, shoulder(18.9))], -1.5, 0.6)
        f.box(white, min(s * 8.6, s * 9.4), max(s * 8.6, s * 9.4), 24.1, 28.8, -1.5, 0.05)
        f.slab(trim, [(0.0, 33.9), (0.0, 34.8), (s * 9.7, 30.2), (s * 9.7, 29.5)], -1.5, 0.6)
    f.box(trim, -0.6, 0.6, 34.4, 35.4, -1.0, 0.2)
    m.taper(white, 0.9, 0.5, 35.4, 37.4, 48.8, 49.6, 49.0, 49.4)                     # the Madonna on the gable
    m.ellipsoid(white, 0.0, 37.7, 49.2, 0.3, 0.35, 0.3, seg=6, rings=4)


PISA_CATHEDRAL_ID = "pisa-cathedral"
PISA_CATHEDRAL_OSM = (43.7232851, 10.3957275)  # way 22945163, middle of the outline's bounds (99.4 by 71.4 m)
PISA_CATHEDRAL_HEADING = 270.0                 # the facade faces west to the Baptistery
PCA_LAT, PCA_LON = origin_at(pisa_cathedral_real, PISA_CATHEDRAL_ID, *PISA_CATHEDRAL_OSM, PISA_CATHEDRAL_HEADING)


@landmark(
    PISA_CATHEDRAL_ID, "Pisa Cathedral",
    "The cathedral of Santa Maria Assunta, begun in 1063 and consecrated in 1118, the model of the Pisan Romanesque: white marble "
    "banded with grey, blind arches all round, a nave and a transept with aisles, four galleries of small columns up the facade and "
    "an elliptical dome over the crossing. The Leaning Tower is its bell tower. Open to visitors.",
    "Cattedrale di Santa Maria Assunta",
    dict(latitude=PCA_LAT, longitude=PCA_LON, heading_deg=PISA_CATHEDRAL_HEADING, osm="way/22945163"),
    storeys=3, jobs=40, basement_levels=0, depth_m=4.0, recentre=False)
def pisa_cathedral(m):
    pisa_cathedral_real(m)
    finish(m, PISA_CATHEDRAL_ID)


def pisa_baptistery_real(m):
    """The Baptistery of San Giovanni: twenty sides, a blind arcade, a gallery under Gothic gables, windows under a second row of
    them, and the hemispherical dome out of which the older cone rises. +Z is its great door, east to the cathedral."""
    white, trim, dark = "trim_white", "concrete_light", "window"
    n = 20
    k = 1 / math.cos(math.pi / n)                          # from a side's distance to a corner's
    r1, r3 = 17.07, 15.9                                   # 107.24 m round the foot; the drum above the gallery

    def drum(mat, r, y0, y1):
        m.frustum(mat, 0.0, 0.0, r * k, r * k, y0, y1, seg=n)

    for i, r in enumerate((19.4, 18.7, 18.0)):
        drum("paving", r, 0.25 * i, 0.25 * (i + 1))
    drum(white, r1, 0.75, 11.0)
    drum(trim, r1 + 0.6, 11.0, 11.6)
    drum(dark, r3, 11.6, 16.0)
    drum(white, r3, 16.0, 31.4)
    drum(trim, r1 + 0.35, 16.0, 16.5)
    drum(trim, r3 + 0.35, 20.6, 21.1)
    drum(trim, r3 + 0.6, 31.4, 32.2)
    for i in range(n):
        deg = 360.0 * i / n
        a = math.radians(deg)
        f = Frame(m, r1 * math.sin(a), r1 * math.cos(a), deg)
        h = r1 * math.tan(math.pi / n)
        for y in (2.6, 4.6, 6.6, 8.6):
            f.box("render_grey", -h, h, y, y + 0.3, -0.05, 0.07)
        arcade(f, -h, h, 1, 0.75, 7.4, trim, d=0.45, w=0.8, seg=6, last=False)
        if i % 5 == 0:                                      # four doors, the great one to the east
            w, top = (1.6, 6.2) if i == 0 else (1.2, 5.0)
            f.box(white, -w - 0.7, w + 0.7, 0.75, top + 0.9, -0.05, 0.3)
            f.box("door", -w, w, 0.75, top, 0.2, 0.45)
        elif i % 5 in (2, 3):
            f.box(dark, -0.4, 0.4, 4.6, 7.6, 0.0, 0.15)
        # the gallery: three small arches a side (sixty in all), gables over them and pinnacles between
        arcade(f, -h, h, 3, 11.6, 14.9, white, d=0.3, w=0.32, seg=3, v=-0.1, last=False)
        f.slab(white, [(-1.75, 16.5), (1.75, 16.5), (0.0, 20.2)], -0.3, 0.1)
        f.slab(trim, [(-0.55, 17.0), (0.55, 17.0), (0.55, 18.0), (0.0, 18.8), (-0.55, 18.0)], 0.05, 0.2)
        f.col(white, -h, -0.1, 0.55, 0.45, 16.5, 19.6, seg=4)
        f.col(white, -h, -0.1, 0.55, 0.0, 19.6, 22.2, seg=4)
        # the drum: a two-light window a side under its own gable
        g = Frame(m, r3 * math.sin(a), r3 * math.cos(a), deg)
        hh = r3 * math.tan(math.pi / n)
        for u in (-0.62, 0.62):
            g.box(dark, u - 0.45, u + 0.45, 22.6, 26.8, 0.0, 0.12)
        g.slab(white, [(-1.7, 27.2), (1.7, 27.2), (0.0, 31.0)], -0.05, 0.35)
        g.box(trim, -hh - 0.3, -hh + 0.3, 21.1, 31.4, -0.1, 0.3)
        g.col(white, -hh, 0.1, 0.5, 0.0, 32.2, 34.6, seg=4)

    # the dome, red tiles towards the sea and lead towards the town, and the cone that stands out of it
    def skin(a):
        bearing = (math.degrees(a) + 90.0) % 360.0          # a from +Z (east) round by the south
        return LEAD if 38.0 < bearing < 187.0 else "terracotta"

    rings = [(15.7 * math.sqrt(1 - (y / 13.9) ** 2), 32.2 + y) for y in (0.0, 2.6, 5.2, 7.6, 9.6, 11.4, 12.9)] + [(4.0, 51.5)]
    seg = 36
    for (ra, ya), (rb, yb) in zip(rings, rings[1:]):
        for i in range(seg):
            a0, a1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
            m.face(skin((a0 + a1) / 2), [(ra * math.sin(a0), ya, ra * math.cos(a0)), (ra * math.sin(a1), ya, ra * math.cos(a1)),
                                         (rb * math.sin(a1), yb, rb * math.cos(a1)), (rb * math.sin(a0), yb, rb * math.cos(a0))], (0.0, ya - 6.0, 0.0))
    for i in range(12):
        a = 2 * math.pi * (i + 0.5) / 12
        for (ra, ya), (rb, yb) in zip(rings, rings[1:]):
            m.beam(trim, (ra * math.sin(a), ya, ra * math.cos(a)), (rb * math.sin(a), yb, rb * math.cos(a)), 0.4)
    m.frustum(trim, 0.0, 0.0, 4.4, 4.4, 51.4, 51.9, seg=12)
    m.frustum(LEAD, 0.0, 0.0, 3.7, 2.6, 51.9, 52.8, seg=12)
    m.frustum(LEAD, 0.0, 0.0, 2.6, 0.4, 52.8, 53.4, seg=12)
    m.taper("copper_green", 0.6, 0.35, 53.3, 54.5, -0.3, 0.3, -0.2, 0.2)             # St John the Baptist
    m.ellipsoid("copper_green", 0.0, 54.62, 0.0, 0.22, 0.24, 0.22, seg=6, rings=4)


PISA_BAPTISTERY_ID = "pisa-baptistery"
PISA_BAPTISTERY_OSM = (43.7232678, 10.3941964)  # way 252318285, the dome's ring, its middle (way 22945162 is the outline with the steps)
PISA_BAPTISTERY_HEADING = 90.0                  # its great door faces east, to the cathedral
PBA_LAT, PBA_LON = origin_at(pisa_baptistery_real, PISA_BAPTISTERY_ID, *PISA_BAPTISTERY_OSM, PISA_BAPTISTERY_HEADING)


@landmark(
    PISA_BAPTISTERY_ID, "Pisa Baptistery",
    "The Baptistery of San Giovanni, begun in 1152 and finished in 1363, the largest in Italy: 107 m round and 55 m high, "
    "Romanesque arches below, Gothic gables and pinnacles above, and a dome half in red tiles and half in lead, with the older "
    "cone standing out of it. Open to visitors.",
    "Battistero di San Giovanni",
    dict(latitude=PBA_LAT, longitude=PBA_LON, heading_deg=PISA_BAPTISTERY_HEADING, osm="way/22945162"),
    storeys=3, jobs=10, basement_levels=0, depth_m=4.0, recentre=False)
def pisa_baptistery(m):
    pisa_baptistery_real(m)
    finish(m, PISA_BAPTISTERY_ID)


# The Camposanto's outline (way 35667219) and its courtyard's (way 35667220), each to its four corners, in real axes about the
# outline's middle with +Z square to the south wall: from the south-west corner by the south-east round to the north-west.
CAMPO_OUTER = ((65.5, 22.3), (-62.9, 22.4), (-65.6, -21.5), (68.7, -21.8))
CAMPO_COURT = ((54.1, 10.3), (-51.3, 9.9), (-52.3, -10.1), (55.0, -9.6))


def camposanto_real(m):
    """The monumental cemetery: a long wall with blind arches round a cloister of traceried windows, a lead roof over its four walks
    and the domed Dal Pozzo chapel at the east end. +Z is the south wall, to the cathedral."""
    white, trim = "trim_white", "concrete_light"
    wall, eave, ridge = 12.4, 12.7, 15.6
    mid = (0.0, 0.0)

    def between(p, q, t):
        return (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t)

    for i in range(4):
        j = (i + 1) % 4
        o0, o1, c0, c1 = CAMPO_OUTER[i], CAMPO_OUTER[j], CAMPO_COURT[i], CAMPO_COURT[j]
        poly_prism(m, "paving", [o0, o1, c1, c0], 0.0, 0.5)                                        # the walk's floor
        poly_prism(m, white, [o0, o1, between(o1, c1, 0.09), between(o0, c0, 0.09)], 0.5, wall)     # the outer wall
        poly_prism(m, trim, [o0, o1, c1, c0], wall - 0.6, wall)                                    # the ceiling
        r0, r1 = between(o0, c0, 0.5), between(o1, c1, 0.5)
        for e0, e1 in ((between(c0, o0, 1.045), between(c1, o1, 1.045)), (between(o0, c0, 1.045), between(o1, c1, 1.045))):
            sloped(m, LEAD, [e0, e1, r1, r0], wall, [eave, eave, ridge, ridge])
        # the outer face: forty-three blind arches along the south side, as wide ones on the ends, pilasters on the north
        f, half = wall_frame(m, o0, o1, mid)
        f.box(trim, -half - 0.4, half + 0.4, 0.0, 0.9, -0.05, 0.45)
        f.box(trim, -half - 0.5, half + 0.5, wall - 0.7, wall, -0.05, 0.55)
        if i == 2:
            for p in range(23):
                u = -half + 2 * half * p / 22
                f.box(trim, u - 0.35, u + 0.35, 0.9, wall - 0.7, -0.05, 0.3)
        else:
            arcade(f, -half, half, 43 if i == 0 else 15, 0.9, 8.6, trim, d=0.35, w=0.55, seg=4)
        if i == 0:                                          # two doors, a Gothic tabernacle over the one towards the tower
            step = 2 * half / 43
            for x, main in ((-8 * step, True), (13 * step, False)):
                u = x if f.pt(1.0, 0.0)[0] > f.pt(0.0, 0.0)[0] else -x
                f.box("door", u - 1.15, u + 1.15, 0.5, 5.6 if main else 5.0, 0.0, 0.2)
                if main:
                    f.box(white, u - 2.3, u + 2.3, 9.4, 10.0, 0.0, 1.2)
                    for du in (-2.1, -0.7, 0.7, 2.1):
                        f.box(white, u + du - 0.15, u + du + 0.15, 10.0, 13.0, 0.8, 1.1)
                        f.col(white, u + du, 0.95, 0.3, 0.0, 13.4, 15.6, seg=4)
                    f.box(white, u - 2.3, u + 2.3, 13.0, 13.4, 0.0, 1.2)
                    for du in (-1.4, 0.0, 1.4):
                        f.slab(white, [(u + du - 0.6, 13.4), (u + du + 0.6, 13.4), (u + du, 15.0)], 0.8, 1.05)
                        f.box("render_grey", u + du - 0.3, u + du + 0.3, 10.0, 12.2, 0.4, 0.8)
        # the cloister's face: round arches with four lights each
        g, gh = wall_frame(m, c0, c1, ((c0[0] + c1[0]) / 2 + (o0[0] + o1[0] - c0[0] - c1[0]), (c0[1] + c1[1]) / 2 + (o0[1] + o1[1] - c0[1] - c1[1])))
        n = 24 if i % 2 == 0 else 5
        step = 2 * gh / n
        g.box(trim, -gh, gh, 0.5, 1.5, -0.7, 0.0)
        arcade(g, -gh, gh, n, 1.5, 8.2, white, d=0.6, w=0.8, seg=5, v=-0.6)
        g.box(white, -gh, gh, 8.15 + step / 2, wall - 0.6, -0.6, -0.02)
        for b in range(n):
            uc = -gh + step * (b + 0.5)
            for s in (-1, 1):                               # the spandrels
                g.slab(white, [(uc + s * step / 2, 8.2), (uc + s * step / 2, 8.2 + step / 2), (uc, 8.2 + step / 2), (uc + s * step * 0.345, 8.2 + step * 0.345)],
                       -0.55, -0.05)
            for q in (-1, 0, 1):
                g.box(white, uc + q * step * 0.2 - 0.07, uc + q * step * 0.2 + 0.07, 1.5, 7.4, -0.4, -0.2)
            g.box(white, uc - step / 2 + 0.3, uc + step / 2 - 0.3, 7.4, 8.0, -0.38, -0.22)
            for q in (-1, 1):
                ux = uc + q * step * 0.12
                g.slab(white, [(ux - 0.35, 8.0), (ux + 0.35, 8.0), (ux + 0.2, 9.0), (ux - 0.2, 9.0)], -0.38, -0.22)
    # the courtyard: three lawns between two paths
    s0, s1, n1, n0 = CAMPO_COURT
    poly_prism(m, "paving", [s0, s1, n1, n0], 0.0, 0.15)
    for t0, t1 in ((0.015, 0.155), (0.21, 0.60), (0.655, 0.985)):
        poly_prism(m, "grass", [between(between(s0, s1, t), between(n0, n1, t), w) for t, w in ((t0, 0.06), (t1, 0.06), (t1, 0.94), (t0, 0.94))], 0.15, 0.25)
    # the Dal Pozzo chapel of 1594, outside the east wall
    f = Frame(m, -69.0, 0.5, 0.0)
    f.box(white, -5.0, 5.2, 0.0, 11.6, -5.0, 5.0)
    f.box(trim, -5.4, 5.2, 11.6, 12.2, -5.4, 5.4)
    f.col(white, 0.0, 0.0, 4.4, 4.4, 12.2, 15.0, seg=12)
    f.col(trim, 0.0, 0.0, 4.8, 4.8, 15.0, 15.5, seg=12)
    for r0, r1, y0, y1 in ((4.4, 3.8, 15.5, 17.4), (3.8, 2.5, 17.4, 19.0), (2.5, 0.7, 19.0, 19.9)):
        f.col(LEAD, 0.0, 0.0, r0, r1, y0, y1, seg=12)
    f.col(white, 0.0, 0.0, 0.7, 0.6, 19.9, 21.3, seg=8)
    f.col(LEAD, 0.0, 0.0, 0.8, 0.0, 21.3, 22.4, seg=8)
    f.box("window", -0.7, 0.7, 4.6, 8.6, 5.0, 5.12)


CAMPOSANTO_ID = "camposanto-of-pisa"
CAMPOSANTO_OSM = (43.7240008, 10.394953)       # the middle of way 35667219's bounds
CAMPOSANTO_HEADING = 185.7                     # square to the long south wall, which faces the cathedral
PCS_LAT, PCS_LON = origin_at(camposanto_real, CAMPOSANTO_ID, *CAMPOSANTO_OSM, CAMPOSANTO_HEADING)


@landmark(
    CAMPOSANTO_ID, "Camposanto of Pisa",
    "Pisa's monumental cemetery, begun in 1277 and finished in 1464, the last building of the cathedral square: a plain white marble "
    "wall 128 m long with forty-three blind arches, and inside it a cloister of traceried Gothic windows round three lawns. Its lead "
    "roof melted over the frescoes in the fire of July 1944 and was built again. Open to visitors.",
    "Camposanto Monumentale",
    dict(latitude=PCS_LAT, longitude=PCS_LON, heading_deg=CAMPOSANTO_HEADING, osm="relation/154289"),
    storeys=1, jobs=10, basement_levels=0, depth_m=3.0, recentre=False)
def camposanto(m):
    camposanto_real(m)
    finish(m, CAMPOSANTO_ID)


# =============================================================================
# St Peter's Basilica
# =============================================================================

PETER_ID = "st-peters-basilica"
PETER_OSM = (41.9021616, 12.4537133)   # way 244159210, middle of the outline's bounds
PETER_HEADING = 89.0                   # the facade faces east to the square; the outline's long axis bears 89 degrees
PETER_H = 136.6
PX, PZ = 0.0, -29.0                    # the crossing, under the dome: 138 m from the facade, 80 from the apse


def lantern_dome(m, mat, rib_mat, cx, cz, y0, r, rise, y_top_r, layers, seg, ribs=True, power=2.0):
    """A pointed or round dome of stacked frusta from y0 (radius r) to its crown (radius y_top_r); returns the crown's height."""
    prev = (r, y0)
    pts = [prev]
    for k in range(1, layers + 1):
        t = k / layers
        rr = max(y_top_r, r * (1.0 - t ** power) ** 0.5)
        pts.append((rr, y0 + rise * t))
    for (r0, ya), (r1, yb) in zip(pts, pts[1:]):
        m.frustum(mat, cx, cz, r0, r1, ya, yb, seg=seg)
    if ribs:
        for i in range(seg):
            a = 2 * math.pi * (i + 0.5) / seg
            for (r0, ya), (r1, yb) in zip(pts, pts[1:]):
                m.beam(rib_mat, (cx + (r0 + 0.2) * math.cos(a), ya, cz + (r0 + 0.2) * math.sin(a)),
                       (cx + (r1 + 0.2) * math.cos(a), yb, cz + (r1 + 0.2) * math.sin(a)), 0.9)
    return y0 + rise


def lined(m, pts, y0, y1, step=6.6, grow=0.6, windows=True):
    """Giant pilasters, an entablature and windows between them along a wall's corners (x, z), given in order round the building."""
    trim = "concrete_light"
    for a, b in zip(pts, pts[1:]):
        f, half = wall_frame(m, a, b, (0.0, PZ))
        n = max(1, round(2 * half / step))
        for i in range(n + 1):
            u = -half + 2 * half * i / n
            f.box(trim, u - 0.9, u + 0.9, y0, y1 - 9.5, -0.05, grow)
        f.box(trim, -half - 0.3, half + 0.3, y1 - 9.5, y1 - 7.0, -0.05, grow + 0.5)
        f.box(trim, -half - 0.3, half + 0.3, y1 - 0.9, y1 + 0.3, -0.05, grow + 0.3)
        if windows:
            for i in range(n):
                u = -half + 2 * half * (i + 0.5) / n
                f.box("window", u - 0.9, u + 0.9, 9.0, 14.0, 0.0, 0.15)
                f.box("window", u - 0.9, u + 0.9, 21.0, 26.5, 0.0, 0.15)
                f.box("window", u - 0.9, u + 0.9, y1 - 5.6, y1 - 2.6, 0.0, 0.15)


def peters_real(m):
    stone, trim, roof = "render_cream", "concrete_light", "zinc"
    # the body as its outline has it (way 244159210): the nave with its chapels, the wide block round the crossing with its cut
    # corners, and the three apses of Michelangelo's plan to the north, the south and the west; all to one attic at 44 m
    m.box(stone, -37.5, 37.5, 0.0, 44.0, 45.0, 101.0)
    m.box(stone, -49.0, 49.0, 0.0, 44.0, 24.0, 47.5)
    block = [(-52.5, 24.0), (52.5, 24.0), (52.5, 4.0), (59.5, -8.5), (59.5, -49.5), (52.5, -62.0), (52.5, -83.0), (31.0, -83.0), (19.0, -94.0),
             (-19.0, -94.0), (-31.0, -83.0), (-52.5, -83.0), (-52.5, -62.0), (-59.5, -49.5), (-59.5, -8.5), (-52.5, 4.0)]
    m.box(stone, -52.5, 52.5, 0.0, 44.0, -83.0, 24.0)
    for sx in (-1, 1):
        poly_prism(m, stone, [(sx * 52.5, 4.0), (sx * 59.5, -8.5), (sx * 59.5, -49.5), (sx * 52.5, -62.0)], 0.0, 44.0)
    poly_prism(m, stone, [(-31.0, -83.0), (31.0, -83.0), (19.0, -94.0), (-19.0, -94.0)], 0.0, 44.0)
    apses = ((-59.5, PZ, 17.5), (59.5, PZ, 17.5), (0.0, -91.0, 18.0))
    for ax, az, r in apses:
        m.frustum(stone, ax, az, r, r, 0.0, 44.0, seg=24)
        m.frustum(trim, ax, az, r + 1.0, r + 1.0, 34.5, 37.0, seg=24)
        m.frustum(trim, ax, az, r + 0.8, r + 0.8, 43.1, 44.3, seg=24)
        m.frustum(roof, ax, az, r - 0.6, 3.0, 44.3, 49.0, seg=24)
        for i in range(9):
            a = math.pi * i / 8
            dx, dz = (math.sin(a) * (1 if ax > 0 else -1), math.cos(a)) if ax else (math.cos(a), -math.sin(a))
            f = Frame(m, ax + r * dx, az + r * dz, math.degrees(math.atan2(dx, dz)))
            if i % 2 == 0:
                f.box(trim, -1.0, 1.0, 0.0, 34.5, -0.4, 0.6)
            else:
                for y0, y1 in ((9.0, 14.0), (21.0, 26.5), (38.4, 41.4)):
                    f.box("window", -1.0, 1.0, y0, y1, -0.5, 0.2)
    for sx in (-1, 1):
        lined(m, [(sx * 37.5, 101.0), (sx * 37.5, 47.5), (sx * 49.0, 47.5), (sx * 49.0, 24.0), (sx * 52.5, 24.0), (sx * 52.5, 4.0), (sx * 59.5, -8.5),
                  (sx * 59.5, -12.0)], 0.0, 44.0)
        lined(m, [(sx * 59.5, -46.0), (sx * 59.5, -49.5), (sx * 52.5, -62.0), (sx * 52.5, -83.0), (sx * 31.0, -83.0), (sx * 19.0, -94.0)], 0.0, 44.0)
    # the roofs: a terrace over the chapels, the long roofs of the nave and the arms rising out of it
    m.box(roof, -36.5, 36.5, 44.0, 44.4, 45.0, 101.0)
    m.box(roof, -48.0, 48.0, 44.0, 44.4, 24.0, 46.5)
    poly_prism(m, roof, [(x * 0.985, z + (0.7 if z < -80 else 0.0)) for x, z in block[2:6] + block[12:]], 44.0, 44.4)
    m.box(roof, -51.5, 51.5, 44.0, 44.4, -82.0, 24.0)
    m.box(stone, -15.0, 15.0, 44.0, 47.5, PZ, 101.0)
    m.gable_roof(roof, -15.5, 15.5, PZ, 101.0, 47.5, 5.0, along="z")
    m.box(stone, -14.5, 14.5, 44.0, 47.5, -91.0, PZ)
    m.gable_roof(roof, -15.0, 15.0, -91.0, PZ, 47.5, 4.8, along="z")
    m.box(stone, -59.5, 59.5, 44.0, 47.5, PZ - 14.5, PZ + 14.5)
    m.gable_roof(roof, -59.5, 59.5, PZ - 15.0, PZ + 15.0, 47.5, 4.8, along="x")
    # the facade, 114.7 m wide and 45.5 m high: a podium, 8 columns and 4 pilasters, entablature, attic with its balustrade
    zf = 101.0
    m.box(stone, -57.4, 57.4, 0.0, 46.0, zf - 9.0, zf + 5.0)
    for i in range(12):
        x = -52.8 + 9.6 * i
        if 2 <= i <= 9:
            m.tube(trim, (x, 4.0, zf + 6.4), (x, 31.0, zf + 6.4), 1.5, 1.35, seg=8)
            m.box(trim, x - 1.9, x + 1.9, 31.0, 32.6, zf + 4.5, zf + 8.3)
        else:
            m.box(trim, x - 1.3, x + 1.3, 4.0, 31.5, zf + 5.0, zf + 6.0)
    m.box(trim, -58.4, 58.4, 4.0, 5.0, zf + 5.0, zf + 9.0)                     # the podium
    m.box(trim, -58.4, 58.4, 31.5, 36.5, zf + 4.0, zf + 7.8)                    # the entablature
    m.box(stone, -57.4, 57.4, 0.0, 4.0, zf + 5.0, zf + 8.6)
    for row in (9.0, 21.0):                                                      # loggia openings and windows
        for i in range(11):
            x = -48.0 + 9.6 * i
            m.box("window", x - 1.7, x + 1.7, row, row + 8.0 if row < 15 else row + 6.0, zf + 5.0, zf + 5.15)
    for i in range(23):
        x = -55.0 + 5.0 * i
        m.box("window", x - 0.9, x + 0.9, 38.5, 43.0, zf + 5.0, zf + 5.15)
    m.box(trim, -58.0, 58.0, 46.0, 47.4, zf + 2.6, zf + 5.8)                    # the balustrade
    m.gable_roof(trim, -20.0, 20.0, zf + 4.0, zf + 7.8, 36.5, 4.6, along="z")              # the central pediment
    for i in range(13):                                                          # Christ, the Baptist and eleven apostles
        x = -57.0 + 9.5 * i
        m.taper("trim_white", 1.7, 0.9, 47.4, 51.6, zf + 3.4, zf + 4.8, zf + 3.7, zf + 4.5, cx=x)
        m.ellipsoid("trim_white", x, 52.2, zf + 4.1, 0.55, 0.7, 0.55, seg=6, rings=4)
    for sx in (-1, 1):                                                           # the two clocks at the ends
        m.box(trim, sx * 52.0 - 4.0, sx * 52.0 + 4.0, 47.4, 48.2, zf + 2.6, zf + 5.6)
        m.box(trim, sx * 52.0 - 2.4, sx * 52.0 + 2.4, 48.2, 53.4, zf + 3.0, zf + 5.2)
        m.tube("trim_white", (sx * 52.0, 50.7, zf + 5.2), (sx * 52.0, 50.7, zf + 5.5), 1.9, 1.9, seg=12)
    for k in range(4):                                                           # the steps
        m.box("concrete_light", -50.0, 50.0, 0.0, 1.0 * (4 - k), zf + 8.6 + k * 1.2, zf + 9.8 + k * 1.2)
    # the two small domes beside the great one (the Gregorian and the Clementine chapels)
    for sx in (-1, 1):
        cx, cz = sx * 34.0, 14.0
        m.frustum(stone, cx, cz, 9.0, 9.0, 44.0, 46.5, seg=8)
        m.frustum(stone, cx, cz, 7.2, 7.2, 46.5, 54.0, seg=8)
        for i in range(8):
            a = 2 * math.pi * i / 8
            f = Frame(m, cx + 6.65 * math.sin(a), cz + 6.65 * math.cos(a), 45.0 * i)
            f.box("window", -1.0, 1.0, 47.8, 52.4, 0.0, 0.25)
        m.frustum(trim, cx, cz, 8.0, 8.0, 54.0, 54.9, seg=8)
        top = lantern_dome(m, roof, trim, cx, cz, 54.9, 7.0, 7.0, 1.4, 4, 8)
        m.frustum(stone, cx, cz, 1.6, 1.6, top, top + 3.4, seg=8)
        m.frustum(roof, cx, cz, 1.9, 0.1, top + 3.4, top + 5.6, seg=8)
    # the great dome: the drum with its sixteen pairs of columns on buttresses (58.9 m across them), the attic, the ribbed shell and
    # its lantern
    m.frustum(stone, PX, PZ, 29.5, 29.5, 44.0, 54.5, seg=32)
    m.frustum(trim, PX, PZ, 29.9, 29.9, 54.5, 55.3, seg=32)
    m.frustum(stone, PX, PZ, 24.6, 24.6, 55.3, 77.5, seg=32)
    for i in range(16):
        deg = 360.0 * (i + 0.5) / 16
        a = math.radians(deg)
        f = Frame(m, PX + 24.4 * math.sin(a), PZ + 24.4 * math.cos(a), deg)
        f.box(stone, -1.3, 1.3, 55.3, 69.6, 0.0, 3.6)
        for u in (-1.35, 1.35):
            f.col(trim, u, 3.9, 0.85, 0.75, 55.3, 69.6, seg=8)
        f.box(trim, -2.5, 2.5, 69.6, 72.0, 0.0, 5.0)
        f.box(trim, -0.9, 0.9, 72.0, 76.6, 0.0, 0.8)
        g = Frame(m, PX + 24.4 * math.sin(a + math.pi / 16), PZ + 24.4 * math.cos(a + math.pi / 16), deg + 11.25)
        g.box("window", -1.5, 1.5, 58.2, 66.0, 0.0, 0.5)
        g.slab(trim, [(-2.4, 66.6), (2.4, 66.6), (0.0, 68.4)], 0.0, 0.9)
    m.frustum(trim, PX, PZ, 25.6, 25.6, 70.0, 71.6, seg=32)
    m.frustum(trim, PX, PZ, 25.6, 25.6, 76.6, 78.0, seg=32)
    top = lantern_dome(m, roof, trim, PX, PZ, 78.0, 24.2, 40.0, 5.2, 9, 16, power=2.1)
    m.frustum(trim, PX, PZ, 6.6, 6.6, top - 0.6, top + 0.4, seg=16)
    m.frustum(stone, PX, PZ, 3.4, 3.4, top + 0.4, top + 8.0, seg=16)                  # the lantern
    for i in range(16):
        a = 2 * math.pi * (i + 0.5) / 16
        m.tube(trim, (PX + 4.4 * math.cos(a), top + 0.4, PZ + 4.4 * math.sin(a)), (PX + 4.4 * math.cos(a), top + 8.0, PZ + 4.4 * math.sin(a)), 0.38, 0.34, seg=5)
    m.frustum(trim, PX, PZ, 5.2, 5.2, top + 8.0, top + 9.0, seg=16)
    m.frustum(roof, PX, PZ, 3.6, 0.6, top + 9.0, top + 13.4, seg=16)
    m.ellipsoid("yellow_paint", PX, top + 14.4, PZ, 1.25, 1.25, 1.25, seg=8, rings=6)
    m.beam("steel", (PX, top + 15.4, PZ), (PX, PETER_H, PZ), 0.45)
    m.beam("steel", (PX - 1.2, PETER_H - 1.2, PZ), (PX + 1.2, PETER_H - 1.2, PZ), 0.4)


PETER_LAT, PETER_LON = site_at(peters_real, PETER_ID, PETER_OSM[0], PETER_OSM[1], PETER_HEADING)


@landmark(
    PETER_ID, "St Peter's Basilica",
    "The papal basilica of the Vatican, rebuilt from 1506 to 1626: 220 m long and 150 m across the transept, a facade 115 m wide "
    "and 45 m high with eight columns and thirteen statues, and over the crossing Michelangelo's ribbed dome on a drum of paired columns, "
    "41.5 m across inside, its lantern and cross at 136.6 m, the tallest dome in the world. Open to visitors.",
    "Basilica di San Pietro in Vaticano",
    dict(latitude=PETER_LAT, longitude=PETER_LON, heading_deg=PETER_HEADING, osm="way/244159210"),
    storeys=6, jobs=200, basement_levels=0, depth_m=6.0, recentre=False)
def peters(m):
    peters_real(m)
    finish(m, PETER_ID)


# ---- St Peter's Square ----
#
# Drawn in the basilica's axes, about its OSM point. The colonnades' columns are all in OpenStreetMap (building:part ways); the
# circles fitted to them give each side's middle and the radii of the four rows, 0.1 m off at the median column.

SQUARE_ROWS = (66.0, 71.75, 78.4, 84.2)
SQUARE_MIDDLE = {-1: (-35.5, 293.95), 1: (30.7, 294.5)}        # the north and the south half circle's middle (x, z)
SQUARE_STEP = 3.66                                             # degrees between two columns of a row
# The two straight arms to the facade: at the square's end and at the facade's, (outer x, inner x, z).
SQUARE_ARMS = {-1: ((-62.6, -52.2, 213.0), (-66.9, -55.5, 97.0)), 1: ((58.2, 47.6, 210.0), (75.0, 60.1, 97.0))}
OBELISK = (-3.5, 293.6)
FOUNTAINS = ((-63.3, 292.8), (56.4, 294.0))


def saint(m, x, y, z):
    """One of the hundred and forty saints on the balustrade, 3.1 m tall, on its block."""
    m.cbox("concrete_light", x, z, 1.2, 1.2, y, y + 0.7)
    m.taper("trim_white", 1.05, 0.6, y + 0.7, y + 3.3, z - 0.4, z + 0.4, z - 0.25, z + 0.25, cx=x)
    m.cbox("trim_white", x, z, 0.42, 0.42, y + 3.3, y + 3.8)


def colonnade_real(m, side):
    """One of Bernini's two arms: four rows of Tuscan columns round half the oval, a temple front in the middle and one at each end,
    and the straight closed corridor to the facade. side: -1 the north one, 1 the south one."""
    stone, trim, roof = "render_cream", "concrete_light", "terracotta"
    cx, cz = SQUARE_MIDDLE[side]
    r0, r3 = SQUARE_ROWS[0] - 1.5, SQUARE_ROWS[3] + 1.5

    def at(t, r):
        """The point at radius r and angle t, degrees from the front (+Z) round by the outside."""
        a = math.radians(t)
        return cx + side * r * math.sin(a), cz + r * math.cos(a)

    def arc(mat, ra, rb, y0, y1, t0, t1, n):
        for i in range(n):
            ta, tb = t0 + (t1 - t0) * i / n, t0 + (t1 - t0) * (i + 1) / n
            poly_prism(m, mat, [at(ta, ra), at(ta, rb), at(tb, rb), at(tb, ra)], y0, y1)

    first, last = 90.0 - 5.4 - 16 * SQUARE_STEP, 90.0 + 5.4 + 16 * SQUARE_STEP
    t0, t1 = first - 1.8, last + 1.8
    arc("paving", r0 - 1.2, r3 + 1.2, 0.0, 0.45, t0, t1, 36)
    for k in range(17):
        for s in (-1, 1):
            t = 90.0 + s * (5.4 + SQUARE_STEP * k)
            for j, r in enumerate(SQUARE_ROWS):
                x, z = at(t, r)
                d = 0.72 + 0.06 * j                           # the columns grow towards the outer rows
                m.frustum(stone, x, z, d, d * 0.84, 0.45, 13.0, seg=8)
                f = Frame(m, x, z, side * t)
                f.box(trim, -d - 0.12, d + 0.12, 13.0, 13.5, -d - 0.12, d + 0.12)
    arc(stone, r0, r3, 13.5, 16.0, t0, t1, 36)
    arc(trim, r0 - 0.6, r3 + 0.6, 16.0, 16.5, t0, t1, 36)
    for ra, rb in ((r0 - 0.1, r0 + 0.5), (r3 - 0.5, r3 + 0.1)):
        arc(trim, ra, rb, 16.5, 17.8, t0, t1, 36)
    rm = (r0 + r3) / 2
    for i in range(36):                                       # a low tiled roof behind the balustrades
        ta, tb = t0 + (t1 - t0) * i / 36, t0 + (t1 - t0) * (i + 1) / 36
        for re in (r0 + 0.5, r3 - 0.5):
            sloped(m, roof, [at(ta, re), at(tb, re), at(tb, rm), at(ta, rm)], 16.4, [16.7, 16.7, 18.6, 18.6])

    def front(t, half, ra, rb, inner_columns):
        """A temple front across the arm at angle t, `half` wide each way: taller, with a gable to the square and one outwards."""
        f = Frame(m, *at(t, 0.0), side * t)
        f.box("paving", -half - 0.8, half + 0.8, 0.0, 0.5, ra - 0.8, rb + 0.8)
        f.box(stone, -half, half, 13.4, 16.6, ra, rb)
        f.box(trim, -half - 0.7, half + 0.7, 16.6, 17.4, ra - 0.7, rb + 0.7)
        f.gable(stone, -half - 0.5, half + 0.5, ra - 0.4, rb + 0.4, 17.4, 3.4)
        f.gable(roof, -half - 0.9, half + 0.9, ra + 0.9, rb - 0.9, 17.5, 3.75)
        us = [half * q for q in ((-0.86, -0.34, 0.34, 0.86) if inner_columns else (-0.82, 0.0, 0.82))]
        for v in [ra + 1.2] + list(SQUARE_ROWS[1:3]) + [rb - 1.2]:
            for u in us:
                f.col(stone, u, v, 0.85, 0.72, 0.5, 12.9, seg=8)
                f.box(trim, u - 1.0, u + 1.0, 12.9, 13.4, v - 1.0, v + 1.0)

    front(90.0, 6.4, r0 - 2.6, r3 + 2.6, True)
    ends = (first - 7.2, last + 7.2)
    for t in ends:
        front(t, 6.8, r0 - 1.0, r3 + 1.0, False)
    # the corridor to the facade, windows between flat pilasters on both faces
    (oa, ia, za), (ob, ib, zb) = SQUARE_ARMS[side]
    quad = [(oa, za), (ia, za), (ib, zb), (ob, zb)]
    middle = (math.fsum(p[0] for p in quad) / 4, math.fsum(p[1] for p in quad) / 4)
    poly_prism(m, stone, quad, 0.0, 14.6)
    poly_prism(m, trim, quad, 14.6, 15.4, grow=0.6)
    ridge = [((oa + ia) / 2, za), ((ob + ib) / 2, zb)]
    for ea, eb in (((oa, za), (ob, zb)), ((ia, za), (ib, zb))):
        sloped(m, roof, [ea, eb, ridge[1], ridge[0]], 15.4, [15.7, 15.7, 17.6, 17.6])
        f, half = wall_frame(m, ea, eb, middle)
        f.box(trim, -half, half, 15.4, 16.7, -0.45, 0.1)
        for i in range(23):
            u = -half + 2 * half * (i + 0.5) / 23
            f.box(trim, u - 2.3, u - 1.5, 0.0, 14.6, -0.05, 0.35)
            f.box(trim, u + 1.5, u + 2.3, 0.0, 14.6, -0.05, 0.35)
            f.box("window", u - 0.9, u + 0.9, 5.0, 9.6, 0.0, 0.12)
    # the saints: over the columns of the inner row, on the three fronts and along the corridor, seventy a side
    spots = [at(90.0 + s * (5.4 + SQUARE_STEP * k), r0 + 0.2) + (17.8,) for k in range(17) for s in (-1, 1) if k > 0 or s < 0]
    f = Frame(m, *at(90.0, 0.0), side * 90.0)
    spots += [f.pt(u, r0 - 2.2) + (17.4,) for u in (-6.0, 6.0)] + [f.pt(0.0, r0 - 2.2) + (20.7,)]
    for t in ends:
        g = Frame(m, *at(t, 0.0), side * t)
        spots += [g.pt(u, r0 - 0.6) + (17.4,) for u in (-6.4, 6.4)] + [g.pt(0.0, r0 - 0.6) + (20.7,)]
    n = 70 - len(spots)
    f, half = wall_frame(m, (ia, za), (ib, zb), middle)
    for i in range(n):
        spots.append(f.pt(-half + 6.0 + (2 * half - 16.0) * i / (n - 1), -0.2) + (16.7,))
    for x, z, y in spots:
        saint(m, x, y, z)


def square_real(m):
    """The paved oval with its lines of travertine, the obelisk on Bernini's axis and the two fountains."""
    cobbles, line, stone = "concrete_dark", "concrete_light", "render_cream"
    inner = SQUARE_ROWS[0] - 2.8

    def side_x(side, z):
        """The paving's edge at z: the corridor's wall, then the colonnade's lowest step, then the open east side."""
        (_, ia, za), (_, ib, zb) = SQUARE_ARMS[side]
        cx, cz = SQUARE_MIDDLE[side]
        if z <= za:
            return ib + (ia - ib) * (z - zb) / (za - zb)
        dz = min(abs(z - cz), 60.0)
        return cx + side * math.sqrt(inner ** 2 - dz ** 2)

    zs = [106.0, 160.0, 209.9, 213.5, 234.0] + [234.0 + 120.0 * i / 16 for i in range(1, 17)] + [370.0, 380.0]
    edges = [(z, side_x(-1, z), side_x(1, z)) for z in zs]
    edges[-1] = (380.0, -44.0, 36.0)
    for (za, a0, a1), (zb, b0, b1) in zip(edges, edges[1:]):
        poly_prism(m, cobbles, [(a0, za), (a1, za), (b1, zb), (b0, zb)], 0.0, 0.12)
    ox, oz = OBELISK

    def rim(deg):
        """How far the paving's oval reaches from the obelisk along a direction, 12 m short of its edge."""
        a = math.radians(deg)
        side = 1 if math.sin(a) > 0 else -1
        cx, cz = SQUARE_MIDDLE[side]
        dx, dz = ox - cx, oz - cz
        b = dx * math.sin(a) + dz * math.cos(a)
        return -b + math.sqrt(b * b - dx * dx - dz * dz + inner ** 2) - 12.0

    def ring(ra, rb, n):
        for i in range(n):
            a0, a1 = 360.0 * i / n, 360.0 * (i + 1) / n
            pts = [(ox + r * math.sin(math.radians(a)), oz + r * math.cos(math.radians(a))) for a, r in ((a0, ra(a0)), (a0, rb(a0)), (a1, rb(a1)), (a1, ra(a1)))]
            poly_prism(m, line, pts, 0.12, 0.17)

    for deg in range(0, 360, 45):                             # eight spokes, those between the axes towards the oval's corners
        bearing = deg if deg % 90 == 0 else deg + (12 if deg in (45, 225) else -12)
        f = Frame(m, ox, oz, bearing)
        f.box(line, -1.2, 1.2, 0.12, 0.17, 24.0, rim(bearing))
    ring(lambda a: 21.5, lambda a: 24.0, 48)
    ring(rim, lambda a: rim(a) + 2.0, 64)
    f = Frame(m, 0.0, 0.0, 0.0)                                # and the way from the obelisk to the steps
    f.box(line, -9.7, -7.7, 0.12, 0.17, 115.0, 222.0)
    f.box(line, 0.7, 2.7, 0.12, 0.17, 115.0, 222.0)
    # the obelisk: 25.5 m of red granite, 41 m to its cross
    for i, w in enumerate((10.8, 9.4, 8.0)):
        m.cbox("concrete_light", ox, oz, w, w, 0.12 if i == 0 else 0.4 * i, 0.4 * (i + 1))
    m.cbox(stone, ox, oz, 5.2, 5.2, 1.2, 2.4)
    m.cbox(stone, ox, oz, 4.0, 4.0, 2.4, 7.2)
    m.cbox(stone, ox, oz, 5.0, 5.0, 7.2, 8.0)
    m.cbox(stone, ox, oz, 3.5, 3.5, 8.0, 9.7)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("copper_green", ox + sx * 1.25, oz + sz * 1.25, 0.7, 0.7, 9.7, 10.4)          # the bronze lions
    m.taper("render_pink", 2.7, 1.8, 10.3, 34.0, oz - 1.35, oz + 1.35, oz - 0.9, oz + 0.9, cx=ox)
    m.pyramid_roof("render_pink", ox - 0.9, ox + 0.9, oz - 0.9, oz + 0.9, 34.0, 1.8)
    m.frustum("copper_green", ox, oz, 0.7, 0.25, 35.4, 37.4, seg=6)
    m.ellipsoid("copper_green", ox, 38.0, oz, 0.6, 0.6, 0.6, seg=6, rings=4)
    m.beam("copper_green", (ox, 38.4, oz), (ox, 41.0, oz), 0.25)
    m.beam("copper_green", (ox - 0.7, 40.1, oz), (ox + 0.7, 40.1, oz), 0.22)
    # the fountains: Maderno's to the north, Bernini's twin of it to the south
    for x, z in FOUNTAINS:
        m.frustum("concrete_light", x, z, 6.6, 6.6, 0.12, 0.45, seg=16)
        m.frustum(stone, x, z, 5.2, 5.4, 0.45, 1.5, seg=16)
        m.frustum("water", x, z, 4.7, 4.7, 1.5, 1.56, seg=16)
        m.frustum(stone, x, z, 1.5, 1.0, 1.5, 4.6, seg=8)
        m.frustum(stone, x, z, 1.0, 3.3, 4.6, 5.7, seg=16)
        m.frustum("water", x, z, 3.0, 3.0, 5.7, 5.76, seg=16)
        m.frustum(stone, x, z, 0.7, 0.6, 5.7, 7.4, seg=8)
        m.frustum(stone, x, z, 2.0, 0.9, 7.4, 8.4, seg=12)                                       # the upturned bowl
        m.frustum("glass", x, z, 0.55, 0.12, 8.4, 11.2, seg=6)                                   # the jet
        for i in range(8):
            a = 2 * math.pi * i / 8
            m.beam("glass", (x + 1.7 * math.cos(a), 7.6, z + 1.7 * math.sin(a)), (x + 2.6 * math.cos(a), 5.8, z + 2.6 * math.sin(a)), 0.16)
    # eight candelabra round the obelisk and the way to it
    for x, z in [(ox + sx * 17.0, oz + sz * 17.0) for sx in (-1, 1) for sz in (-1, 1)] + [(ox + sx * 22.0, zl) for sx in (-1, 1) for zl in (150.0, 200.0)]:
        m.cbox(stone, x, z, 1.1, 1.1, 0.12, 1.4)
        m.frustum("iron", x, z, 0.16, 0.1, 1.4, 6.6, seg=6)
        m.beam("iron", (x - 0.9, 6.2, z), (x + 0.9, 6.2, z), 0.1)
        for dx, y in ((-0.9, 6.3), (0.0, 6.7), (0.9, 6.3)):
            m.ellipsoid("light_warm", x + dx, y + 0.3, z, 0.28, 0.34, 0.28, seg=6, rings=4)
        LIGHTS.setdefault(SQUARE_ID, []).append(("warm", round(x, 2), 6.8, round(z, 2)))


SQUARE_ID = "st-peters-square"
NORTH_ARM_ID = "st-peters-square-north-colonnade"
SOUTH_ARM_ID = "st-peters-square-south-colonnade"
SQ_LAT, SQ_LON = site_at(square_real, SQUARE_ID, *PETER_OSM, PETER_HEADING)


@landmark(
    SQUARE_ID, "St Peter's Square",
    "The square in front of the basilica, laid out by Bernini from 1656 to 1667: a paved oval between the two colonnades and a second "
    "court up to the steps. In its middle stands the obelisk brought from Egypt to Rome in antiquity and set up here in 1586, 25.5 m "
    "of red granite and 41 m to its cross, between Maderno's fountain and Bernini's. Open to all.",
    "Piazza San Pietro",
    dict(latitude=SQ_LAT, longitude=SQ_LON, heading_deg=PETER_HEADING, osm="relation/7012828"),
    storeys=1, jobs=10, basement_levels=0, depth_m=2.0, recentre=False)
def square(m):
    square_real(m)
    finish(m, SQUARE_ID)


ARM_TEXT = ("of St Peter's Square, by Gian Lorenzo Bernini, 1656 to 1667: four rows of Tuscan columns 13 m high round half the oval, seventy "
            "saints on the balustrade, a temple front in the middle and at either end, and the closed corridor to the basilica's facade. "
            "The two arms have 284 columns and 88 pillars between them.")


def arm(arm_id, side, name, real_name, which, osm):
    def real(m):
        colonnade_real(m, side)

    lat, lon = site_at(real, arm_id, *PETER_OSM, PETER_HEADING)

    def build(m):
        real(m)
        finish(m, arm_id)

    landmark(arm_id, name, f"The {which} colonnade {ARM_TEXT}", real_name,
             dict(latitude=lat, longitude=lon, heading_deg=PETER_HEADING, osm=osm),
             storeys=1, jobs=0, basement_levels=0, depth_m=4.0, recentre=False)(build)


arm(NORTH_ARM_ID, -1, "St Peter's Square, North Colonnade", "Colonnato di Piazza San Pietro, braccio di Costantino", "north", "way/255907697")
arm(SOUTH_ARM_ID, 1, "St Peter's Square, South Colonnade", "Colonnato di Piazza San Pietro, braccio di Carlo Magno", "south", "way/149958437")


# =============================================================================
# Florence Cathedral (Santa Maria del Fiore)
# =============================================================================

FLORENCE_ID = "florence-cathedral"
FLO_OSM = (43.7731166, 11.2565741)     # way 43768260, middle of the outline's bounds
FLO_HEADING = 271.0                    # the facade faces west to the Baptistery; the outline's long axis bears 91 degrees
FLO_H = 114.5
FZ = -24.0                             # the dome's centre along the axis (+Z to the facade)
STRIPES = ("whitewash", "render_pink", "whitewash", "render_sage")


def banded_wall(m, x0, x1, z0, z1, h, side, step=2.2):
    """Thin polychrome bands (pink and green marble) on the outer face of a wall: side 'x+' or 'x-' (the face's side)."""
    k = 0
    y = 1.1
    while y + step * 0.5 < h:
        mat = "render_pink" if k % 2 == 0 else "render_sage"
        if side == "x+":
            m.box(mat, x1 - 0.05, x1 + 0.12, y, y + step * 0.5, z0, z1)
        else:
            m.box(mat, x0 - 0.12, x0 + 0.05, y, y + step * 0.5, z0, z1)
        y += step
        k += 1


def florence_real(m):
    white, pink, green, roof = "whitewash", "render_pink", "render_sage", "terracotta"
    # the nave (38 m across): a raised centre with a clerestory, an aisle each side, to the facade at z = 78
    m.box(white, -12.5, 12.5, 0.0, 43.0, -2.0, 78.0)
    m.gable_roof(roof, -12.8, 12.8, -2.0, 78.0, 43.0, 6.0, along="z")
    for sx in (-1, 1):
        x0, x1 = (12.5, 19.0) if sx > 0 else (-19.0, -12.5)
        m.box(white, x0, x1, 0.0, 29.0, -2.0, 78.0)
        m.gable_roof(roof, x0 - (0.3 if sx < 0 else 0.0), x1 + (0.3 if sx > 0 else 0.0), -2.0, 78.0, 29.0, 3.0, along="z")
        banded_wall(m, x0, x1, -2.0, 78.0, 29.0, "x+" if sx > 0 else "x-")
        for k in range(8):                                    # windows of the aisle and of the clerestory
            z = 6.0 + 9.0 * k
            xe = 19.0 if sx > 0 else -19.0
            m.box("window", min(xe, xe + 0.25 * sx), max(xe, xe + 0.25 * sx), 12.0, 24.0, z - 1.1, z + 1.1)
            xc = 12.5 if sx > 0 else -12.5
            m.box("window", min(xc, xc + 0.25 * sx), max(xc, xc + 0.25 * sx), 31.0, 40.0, z - 1.0, z + 1.0)
    # the three tribunes (apses): half-octagon and hexagon drums with conical roofs and small lanterns
    for tx, tz in ((-26.0, FZ), (26.0, FZ), (0.0, -59.0)):
        m.frustum(white, tx, tz, 19.0, 19.0, 0.0, 27.0, seg=6)
        for y in (3.0, 9.0, 15.0, 21.0):
            m.frustum(pink if (y // 6) % 2 == 0 else green, tx, tz, 19.15, 19.15, y, y + 2.0, seg=6)
        m.frustum(roof, tx, tz, 19.4, 3.0, 27.0, 36.0, seg=6)
        m.frustum(white, tx, tz, 2.4, 2.4, 36.0, 41.0, seg=6)
        m.frustum("copper_green", tx, tz, 3.0, 0.3, 41.0, 45.0, seg=6)
    # the octagon under the dome (55 m across the flats), its marble drum with round windows, the dome and the lantern
    R = 29.8
    m.frustum(white, 0.0, FZ, R, R, 0.0, 46.0, seg=8)
    for y in (3.0, 10.0, 17.0, 24.0, 31.0, 38.0):
        m.frustum(pink if (y // 7) % 2 == 0 else green, 0.0, FZ, R + 0.12, R + 0.12, y, y + 2.4, seg=8)
    m.frustum(white, 0.0, FZ, R, R, 46.0, 55.0, seg=8)
    for i in range(8):
        a = 2 * math.pi * i / 8                       # the middle of each flat face
        d = R * math.cos(math.pi / 8)
        m.tube("window", (d * math.cos(a), 50.5, FZ + d * math.sin(a)), ((d + 0.3) * math.cos(a), 50.5, FZ + (d + 0.3) * math.sin(a)), 2.0, 2.0, seg=8)
    m.frustum("concrete_light", 0.0, FZ, R + 0.5, R + 0.5, 54.6, 55.4, seg=8)
    prev = (R * 0.97, 55.0)
    pts = [prev]
    for k in range(1, 8):
        t = k / 8.0
        pts.append((max(5.6, R * 0.97 * (1.0 - t ** 1.9) ** 0.62), 55.0 + 35.5 * t))
    pts.append((6.0, 90.6))                           # and up to the lantern's foot
    for (r0, ya), (r1, yb) in zip(pts, pts[1:]):
        m.frustum(roof, 0.0, FZ, r0, r1, ya, yb, seg=8)
        for i in range(8):                            # the white ribs run up the corners of the octagon
            a = 2 * math.pi * (i + 0.5) / 8
            m.beam("trim_white", ((r0 + 0.15) * math.cos(a), ya, FZ + (r0 + 0.15) * math.sin(a)),
                   ((r1 + 0.15) * math.cos(a), yb, FZ + (r1 + 0.15) * math.sin(a)), 1.1)
    top = 90.5
    m.frustum("concrete_light", 0.0, FZ, 6.6, 6.6, top, top + 1.0, seg=8)
    m.frustum(white, 0.0, FZ, 5.0, 5.0, top + 1.0, top + 16.5, seg=8)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.tube("trim_white", (5.2 * math.cos(a), top + 1.0, FZ + 5.2 * math.sin(a)), (5.2 * math.cos(a), top + 16.5, FZ + 5.2 * math.sin(a)), 0.35, 0.35, seg=4)
    m.frustum("concrete_light", 0.0, FZ, 5.6, 5.6, top + 16.5, top + 17.3, seg=8)
    m.frustum(roof, 0.0, FZ, 4.4, 0.4, top + 17.3, top + 20.0, seg=8)
    m.ellipsoid("light_warm", 0.0, top + 20.6, FZ, 1.0, 1.0, 1.0, seg=6, rings=3)
    m.beam("steel", (0.0, top + 21.4, FZ), (0.0, FLO_H, FZ), 0.45)
    m.beam("steel", (-1.2, FLO_H - 1.4, FZ), (1.2, FLO_H - 1.4, FZ), 0.4)
    # the neo-Gothic facade of 1876 to 1887: white marble with pink and green bands, three portals, a rose window, gables
    zf = 78.0
    m.box(white, -20.0, 20.0, 0.0, 41.0, zf, zf + 1.6)
    for k in range(9):
        m.box(pink if k % 2 == 0 else green, -20.0, 20.0, 4.0 + k * 4.4, 4.0 + k * 4.4 + 1.4, zf + 1.6, zf + 1.85)
    for xp, wp, hp in ((0.0, 7.0, 15.0), (-12.8, 4.6, 10.0), (12.8, 4.6, 10.0)):
        m.box(white, xp - wp / 2 - 1.0, xp + wp / 2 + 1.0, 0.0, hp + 2.0, zf + 1.6, zf + 3.1)
        m.gable_roof(white, xp - wp / 2 - 1.0, xp + wp / 2 + 1.0, zf + 1.6, zf + 3.1, hp + 2.0, wp * 0.7, along="z")
        m.box("door", xp - wp / 2, xp + wp / 2, 0.0, hp, zf + 3.1, zf + 3.3)
    m.gable_roof(white, -10.0, 10.0, zf, zf + 1.6, 41.0, 12.0, along="z")
    m.gable_roof(white, -20.0, -10.0, zf, zf + 1.6, 41.0, 3.5, along="z")
    m.gable_roof(white, 10.0, 20.0, zf, zf + 1.6, 41.0, 3.5, along="z")
    m.tube("window", (0.0, 29.0, zf + 1.85), (0.0, 29.0, zf + 2.2), 3.4, 3.4, seg=12)
    for sx in (-1, 1):
        m.frustum(white, sx * 18.8, zf + 0.8, 0.9, 0.9, 41.0, 44.0, seg=4)
        m.frustum(white, sx * 18.8, zf + 0.8, 0.9, 0.0, 44.0, 47.0, seg=4)
    m.frustum(white, 0.0, zf + 0.8, 0.9, 0.9, 53.0, 55.0, seg=4)
    m.frustum(white, 0.0, zf + 0.8, 0.9, 0.0, 55.0, 58.0, seg=4)


FLO_LAT, FLO_LON = site_at(florence_real, FLORENCE_ID, FLO_OSM[0], FLO_OSM[1], FLO_HEADING)


@landmark(
    FLORENCE_ID, "Florence Cathedral",
    "The cathedral of Santa Maria del Fiore in Florence, begun in 1296: 153 m long and 90 m across the transept, a nave 38 m wide "
    "under a polychrome marble skin of white, pink and green, the neo-Gothic facade of 1887, three apsed tribunes and, over the "
    "octagonal crossing, Brunelleschi's dome, 44 m across, with its lantern, ball and cross at 114.5 m. Open to visitors.",
    "Cattedrale di Santa Maria del Fiore",
    dict(latitude=FLO_LAT, longitude=FLO_LON, heading_deg=FLO_HEADING, osm="way/43768260"),
    storeys=5, jobs=100, basement_levels=0, depth_m=6.0, recentre=False)
def florence(m):
    florence_real(m)
    finish(m, FLORENCE_ID)


CAMPANILE_ID = "giottos-campanile"
CAMPANILE_OSM = (43.7728498, 11.2556964)   # way 251650632, 14.6 by 14.3 m in the outline
CAMPANILE_H = 84.7                         # Wikipedia


def campanile_real(m):
    """Giotto's bell tower: a square shaft 14.45 m a side in white, pink and green marble with an octagonal buttress at each
    corner, five storeys (the relief panels and the statues' niches below, two storeys of paired windows, the last with one wide
    three-light window under its gable) and the wide terrace on brackets that ends it instead of a spire."""
    white, pink, green, trim = "whitewash", "render_pink", "render_sage", "concrete_light"
    storeys = (14.0, 26.0, 38.5, 51.5)
    w, wb, rb = 7.0, 6.2, 1.15                                               # the walls, the buttresses' middles and size
    corners = [(sx * wb, sz * wb) for sx in (-1, 1) for sz in (-1, 1)]
    m.box(white, -w, w, 0.0, 78.0, -w, w)
    for x, z in corners:
        m.frustum(white, x, z, rb, rb, 0.0, 78.0, seg=8)
    for k in range(17):
        mat, y = pink if k % 2 == 0 else green, 1.5 + k * 4.5
        m.box(mat, -w - 0.08, w + 0.08, y, y + 1.0, -w - 0.08, w + 0.08)
        for x, z in corners:
            m.frustum(mat, x, z, rb + 0.08, rb + 0.08, y, y + 1.0, seg=8)
    for a in storeys:
        m.box(trim, -w - 0.65, w + 0.65, a - 0.35, a + 0.45, -w - 0.65, w + 0.65)
    m.box(trim, -w - 0.65, w + 0.65, 0.0, 0.8, -w - 0.65, w + 0.65)
    for side in range(4):
        a = math.radians(90.0 * side)
        f = Frame(m, w * math.sin(a), w * math.cos(a), 90.0 * side)
        for i in range(7):                                                   # the reliefs: seven panels a side
            u = -4.2 + 1.4 * i
            f.box(green, u - 0.5, u + 0.5, 3.6, 5.0, 0.0, 0.14)
            f.box(pink, u - 0.5, u + 0.5, 8.2, 9.8, 0.0, 0.14)
        for i in range(4):                                                   # the niches of the prophets
            u = -3.75 + 2.5 * i
            f.box(green, u - 0.75, u + 0.75, 16.2, 21.4, 0.0, 0.16)
            f.box(trim, u - 0.28, u + 0.28, 16.6, 20.4, 0.1, 0.4)
        for y0, y1 in ((28.8, 35.0), (41.3, 47.6)):                          # two pairs of two-light windows
            for u in (-2.5, 2.5):
                f.box(trim, u - 1.45, u + 1.45, y0 - 0.5, y1 + 0.3, 0.0, 0.3)
                f.box("window", u - 1.0, u + 1.0, y0, y1, 0.0, 0.42)
                f.box(white, u - 0.13, u + 0.13, y0, y1, 0.3, 0.55)
                f.slab(white, [(u - 1.7, y1 + 0.3), (u + 1.7, y1 + 0.3), (u, y1 + 2.5)], 0.0, 0.35)
        f.box(trim, -3.1, 3.1, 55.0, 69.3, 0.0, 0.3)                         # the great three-light window of the bells
        f.box("window", -2.5, 2.5, 55.5, 69.0, 0.0, 0.42)
        for u in (-0.85, 0.85):
            f.box(white, u - 0.15, u + 0.15, 55.5, 69.0, 0.3, 0.55)
        f.slab(white, [(-3.7, 69.3), (3.7, 69.3), (0.0, 75.6)], 0.0, 0.35)
        f.slab(green, [(-1.5, 70.2), (1.5, 70.2), (0.0, 72.9)], 0.3, 0.45)
        for i in range(9):                                                   # the brackets under the terrace
            u = -7.0 + 14.0 * i / 8
            f.box(trim, u - 0.3, u + 0.3, 78.0, 80.6, -0.5, 1.2)
    m.box(white, -w, w, 78.0, 80.6, -w, w)
    m.box(trim, -8.5, 8.5, 80.6, 82.8, -8.5, 8.5)
    m.box(pink, -8.55, 8.55, 81.2, 81.9, -8.55, 8.55)
    for s in (-1, 1):                                                        # the parapet, open to the sky, and the low roof inside it
        m.box(white, s * 8.25 - 0.25, s * 8.25 + 0.25, 82.8, CAMPANILE_H, -8.5, 8.5)
        m.box(white, -8.0, 8.0, 82.8, CAMPANILE_H, s * 8.25 - 0.25, s * 8.25 + 0.25)
    m.pyramid_roof("terracotta", -6.2, 6.2, -6.2, 6.2, 82.8, 1.7)


CA_LAT, CA_LON = site_at(campanile_real, CAMPANILE_ID, *CAMPANILE_OSM, FLO_HEADING)


@landmark(
    CAMPANILE_ID, "Giotto's Campanile",
    "The bell tower of Florence Cathedral, begun by Giotto in 1334 and finished in 1359: a square shaft 85 m high and 14.5 m a side "
    "in white, pink and green marble, with an octagonal buttress at each corner, reliefs and statues below and three storeys of "
    "tall windows above. Visitors climb its 414 steps to the terrace.",
    "Campanile di Giotto",
    dict(latitude=CA_LAT, longitude=CA_LON, heading_deg=FLO_HEADING, osm="way/251650632"),
    storeys=5, jobs=10, basement_levels=0, depth_m=6.0, recentre=False)
def campanile(m):
    campanile_real(m)
    finish(m, CAMPANILE_ID)


FLO_BAPTISTERY_ID = "florence-baptistery"
FLO_BAPTISTERY_OSM = (43.7731479, 11.2550303)  # way 166821303: 33.8 by 37.7 m (flats and corners)
FLO_BAPTISTERY_HEADING = 91.0                  # the Gates of Paradise face the cathedral's facade


def florence_baptistery_real(m):
    """The Baptistery of St John: eight sides of white marble drawn over in green, 34 m across the flats: pilasters below, three round
    arches a side above them, a low attic, and the white marble pyramid with its lantern. Doors on three sides, the scarsella (the
    square chapel of the altar) on the fourth, west."""
    white, green, trim = "whitewash", "render_sage", "concrete_light"
    q = 1 / math.cos(math.pi / 8)
    half = 17.0 * math.tan(math.pi / 8)

    def drum(mat, r, y0, y1):
        m.frustum(mat, 0.0, 0.0, r * q, r * q, y0, y1, seg=8)

    drum(trim, 17.7, 0.0, 0.5)
    drum(white, 17.0, 0.5, 20.6)
    drum(trim, 17.55, 9.6, 10.4)
    drum(trim, 17.65, 20.6, 21.4)
    drum(white, 16.7, 21.4, 25.6)
    drum(trim, 17.4, 25.6, 26.3)
    for i in range(8):
        deg = 45.0 * i
        a = math.radians(deg)
        f = Frame(m, 17.0 * math.sin(a), 17.0 * math.cos(a), deg)
        for u in (-half + 0.55, half - 0.55):                                # the corner piers, striped
            f.box(white, u - 0.62, u + 0.62, 0.5, 20.6, -0.1, 0.3)
            for y in range(1, 20, 2):
                if y != 9:
                    f.box(green, u - 0.64, u + 0.64, y + 0.1, y + 0.9, -0.1, 0.34)
        if i == 4:                                                           # the west side is the chapel's
            continue
        inner = half - 1.17
        for u in (-inner / 3, inner / 3):
            f.box(green, u - 0.42, u + 0.42, 0.5, 9.6, -0.05, 0.28)
        for k in range(3):
            u = -inner + 2 * inner * (k + 0.5) / 3
            wide = inner / 3
            if k == 1 and i in (0, 2, 6):                                    # the bronze doors; the east pair is gilded
                f.box(trim, u - 1.6, u + 1.6, 0.5, 7.4, -0.05, 0.4)
                f.box("yellow_paint" if i == 0 else "copper_green", u - 1.2, u + 1.2, 0.5, 6.4, 0.3, 0.5)
                for v in (-0.6, 0.6):
                    for y in (1.0, 2.1, 3.2, 4.3, 5.4):
                        f.box("door", u + v - 0.4, u + v + 0.4, y, y + 0.14, 0.4, 0.54)
                f.box(trim, u - 1.75, u + 1.75, 7.4, 7.9, -0.05, 0.6)
            else:
                f.box(green, u - wide + 0.8, u + wide - 0.8, 1.6, 1.9, -0.05, 0.1)
                f.box(green, u - wide + 0.8, u + wide - 0.8, 7.8, 8.1, -0.05, 0.1)
                for s in (-1, 1):
                    f.box(green, u + s * (wide - 0.95) - 0.15, u + s * (wide - 0.95) + 0.15, 1.9, 7.8, -0.05, 0.1)
            f.box("window", u - 0.55, u + 0.55, 12.6, 15.6, 0.0, 0.2)
            f.slab(green, [(u - 0.95, 15.6), (u + 0.95, 15.6), (u, 16.7)], -0.05, 0.2)
            f.box(green, u - 0.9, u + 0.9, 11.7, 12.0, -0.05, 0.12)
            for s in (-1, 1):                                                # the attic's panels
                f.box(green, u + s * 0.95 - 0.1, u + s * 0.95 + 0.1, 22.2, 24.8, -0.4, -0.18)
            f.box(green, u - 1.05, u + 1.05, 22.0, 22.2, -0.4, -0.18)
            f.box(green, u - 1.05, u + 1.05, 24.8, 25.0, -0.4, -0.18)
        arcade(f, -inner, inner, 3, 10.4, 16.0, green, d=0.26, w=0.7, seg=6)
    # the scarsella, 13 m wide, striped, with its own flat top
    m.box(white, -6.6, 6.6, 0.0, 13.4, -20.7, -16.0)
    for y in range(1, 13, 2):
        m.box(green, -6.65, 6.65, y + 0.1, y + 0.7, -20.75, -16.0)
    m.box(trim, -6.95, 6.95, 13.4, 14.1, -21.05, -16.0)
    m.box("window", -0.6, 0.6, 6.0, 9.4, -20.85, -20.5)
    m.frustum(white, 0.0, 0.0, 17.2 * q, 2.6 * q, 26.3, 33.4, seg=8)         # the marble roof with its ribs
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.beam(trim, (17.0 * q * math.cos(a), 26.4, 17.0 * q * math.sin(a)), (2.6 * q * math.cos(a), 33.4, 2.6 * q * math.sin(a)), 0.5)
    m.frustum(trim, 0.0, 0.0, 2.9, 2.9, 33.3, 33.8, seg=8)
    m.frustum("window", 0.0, 0.0, 1.6, 1.6, 33.8, 36.3, seg=8)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.tube(white, (2.1 * math.cos(a), 33.8, 2.1 * math.sin(a)), (2.1 * math.cos(a), 36.3, 2.1 * math.sin(a)), 0.24, 0.22, seg=5)
    m.frustum(trim, 0.0, 0.0, 2.6, 2.6, 36.3, 36.7, seg=8)
    m.frustum(white, 0.0, 0.0, 2.4, 0.3, 36.7, 38.2, seg=8)
    m.ellipsoid("yellow_paint", 0.0, 38.4, 0.0, 0.32, 0.32, 0.32, seg=6, rings=4)


FBA_LAT, FBA_LON = site_at(florence_baptistery_real, FLO_BAPTISTERY_ID, *FLO_BAPTISTERY_OSM, FLO_BAPTISTERY_HEADING)


@landmark(
    FLO_BAPTISTERY_ID, "Florence Baptistery",
    "The Baptistery of St John in front of the cathedral, one of the oldest buildings of Florence, crowned with its lantern in 1150: an octagon of white and "
    "green marble under a white pyramid roof, with bronze doors on three sides. The gilded pair facing the cathedral is Ghiberti's, "
    "the Gates of Paradise. Open to visitors.",
    "Battistero di San Giovanni",
    dict(latitude=FBA_LAT, longitude=FBA_LON, heading_deg=FLO_BAPTISTERY_HEADING, osm="way/166821303"),
    storeys=2, jobs=10, basement_levels=0, depth_m=4.0, recentre=False)
def florence_baptistery(m):
    florence_baptistery_real(m)
    finish(m, FLO_BAPTISTERY_ID)


# =============================================================================
# Parthenon and the Acropolis
# =============================================================================

ACRO_ID = "parthenon-and-acropolis"
ACRO_OSM = (37.9717048, 23.7264289)    # relation 4423249, middle of the outline's bounds
ACRO_HEADING = 77.0                    # the Parthenon's axis (way 910010406, bearing 77): +Z is its east front
PARTHENON = (37.97150335, 23.72661765)   # way 910010406 (72.5 by 33.8 m with its steps)
ERECHTHEION = (37.97210115, 23.7264544)  # way 910010334 (27.7 by 24.1 m with its porches)
ERECHTHEION_HEADING = 86.0
NIKE = (37.9715293, 23.7248881)          # relation 12352554 (8.5 by 5.7 m)
NIKE_HEADING = 95.0
PROPYLAEA = (37.97165, 23.72525)         # the point its plan (relation 12352555) is drawn about below
# The outline of the rock (relation 4423249) in real axes about its middle, simplified to 2.5 m: (x, z) in metres.
ACRO_RING = [
    (-70.0, -8.1), (-76.6, -57.7), (-68.7, -61.0), (-66.1, -70.7), (-64.2, -93.7), (-67.9, -95.0), (-61.7, -102.3),
    (-59.8, -122.2), (-54.4, -122.3), (-53.1, -126.4), (-54.1, -141.5), (-40.6, -143.6), (-39.6, -162.5), (-30.8, -162.7),
    (-30.7, -157.4), (-23.5, -157.6), (-23.7, -162.9), (-16.4, -163.1), (-15.7, -139.6), (-6.0, -142.8), (-0.1, -124.4),
    (61.0, -25.8), (69.0, 4.2), (72.0, 3.8), (73.2, 16.6), (70.5, 16.9), (76.2, 39.1), (72.5, 39.7), (74.0, 51.5), (79.0, 53.5),
    (74.3, 54.2), (78.8, 68.4), (75.8, 68.7), (76.7, 77.8), (79.5, 77.6), (77.7, 88.0), (81.0, 89.3), (77.9, 90.0), (81.3, 99.1),
    (79.5, 106.2), (83.0, 108.8), (79.7, 109.2), (80.3, 115.4), (84.2, 115.1), (84.5, 118.7), (80.7, 119.1), (82.5, 135.9),
    (87.2, 135.9), (87.2, 139.9), (82.5, 139.9), (82.5, 152.5), (17.8, 139.5), (16.8, 143.9), (11.9, 142.9), (11.3, 134.1),
    (-0.4, 111.5), (-18.2, 99.1), (-26.0, 75.7), (-40.4, 61.9), (-53.7, 56.3), (-57.3, 17.2), (-68.9, 9.6)]
MARBLE = "render_cream"


def doric_front(f, count, u_span, v, y0, h, r0, r1, mat=MARBLE):
    """A row of Doric columns across u_span at distance v, with their square capitals."""
    for i in range(count):
        u = -u_span / 2 + u_span * i / (count - 1)
        f.col(mat, u, v, r0, r1, y0, y0 + h)
        f.box(mat, u - r0 * 1.15, u + r0 * 1.15, y0 + h, y0 + h + 0.4, v - r0 * 1.15, v + r0 * 1.15)


def parthenon(m, cx, cz):
    f = Frame(m, cx, cz, 0.0)
    # the platform: three steps, the stylobate 69.5 by 30.9 m (Wikipedia) at 1.5 m
    f.box(MARBLE, -17.0, 17.0, 0.0, 0.5, -36.5, 36.5)
    f.box(MARBLE, -16.2, 16.2, 0.5, 1.0, -35.65, 35.65)
    f.box(MARBLE, -15.45, 15.45, 1.0, 1.5, -34.75, 34.75)
    y0, h = 1.5, 10.43
    # the peristyle: 8 columns at each end and 17 along each side; the middle of the long sides fell in 1687
    ends = [-13.05 + 26.1 * i / 7 for i in range(8)]
    sides = [-34.75 + 1.0 + (69.5 - 2.0) * i / 16 for i in range(17)]
    fallen = {6, 7, 8, 9}
    for u in ends:
        for v in (-33.8, 33.8):
            f.col(MARBLE, u, v, 0.95, 0.72, y0, y0 + h)
            f.box(MARBLE, u - 1.1, u + 1.1, y0 + h, y0 + h + 0.4, v - 1.1, v + 1.1)
    for i, v in enumerate(sides):
        if i in (0, 16):
            continue
        for u in (-14.5, 14.5):
            if i in fallen:
                continue
            f.col(MARBLE, u, v, 0.95, 0.72, y0, y0 + h)
            f.box(MARBLE, u - 1.1, u + 1.1, y0 + h, y0 + h + 0.4, v - 1.1, v + 1.1)
    # the entablature: architrave and the triglyph frieze all round, a cornice above, broken over the fallen columns
    top = y0 + h + 0.4
    for u in (-14.5, 14.5):
        for k in range(16):
            va, vb = sides[k] - 0.0, sides[k + 1]
            if k in (6, 7, 8, 9):
                continue
            f.box(MARBLE, u - 1.0, u + 1.0, top, top + 1.35, va, vb)
            f.box("concrete_light", u - 0.9, u + 0.9, top + 1.35, top + 2.7, va, vb)
            f.box(MARBLE, u - 1.3, u + 1.3, top + 2.7, top + 3.3, va, vb)
    for v in (-33.8, 33.8):
        f.box(MARBLE, -14.5, 14.5, top, top + 1.35, v - 1.0, v + 1.0)
        f.box("concrete_light", -14.5, 14.5, top + 1.35, top + 2.7, v - 0.9, v + 0.9)
        for t in range(13):
            f.box(MARBLE, -14.0 + 28.0 * t / 12 - 0.2, -14.0 + 28.0 * t / 12 + 0.2, top + 1.35, top + 2.7, v - 1.0, v + 1.0)
        f.box(MARBLE, -14.5, 14.5, top + 2.7, top + 3.3, v - 1.3, v + 1.3)
    # the pediments (their sculptures are in the museums): a shallow triangle, 3.4 m high
    for v in (-33.8, 33.8):
        f.gable(MARBLE, -14.8, 14.8, v - 0.9, v + 0.9, top + 3.3, 3.4, along="v")
    # the cella, roofless: walls 19.2 m across and about 8.5 m high, the porches' columns at each end
    for u in (-8.6, 8.6):
        f.box("concrete_light", u - 0.6, u + 0.6, 1.5, 10.0, -24.5, 24.5)
    f.box("concrete_light", -8.6, 8.6, 1.5, 10.0, -25.1, -23.9)
    f.box("concrete_light", -8.6, 8.6, 1.5, 6.0, 23.9, 25.1)
    for sv in (-1, 1):
        for i in range(6):
            u = -10.0 + 20.0 * i / 5
            f.col(MARBLE, u, sv * 28.5, 0.85, 0.65, 1.5, 1.5 + 9.4)


def parthenon_real(m):
    parthenon(m, 0.0, 0.0)


def acropolis_walls_real(m):
    """The rock's flat top with the wall round it; the Beule Gate between its two towers at the foot of the way up, and the tall pedestal of
    Agrippa beside that way."""
    cxr = math.fsum(p[0] for p in ACRO_RING) / len(ACRO_RING)
    czr = math.fsum(p[1] for p in ACRO_RING) / len(ACRO_RING)
    n = len(ACRO_RING)
    for i in range(n):
        a, b = ACRO_RING[i], ACRO_RING[(i + 1) % n]
        poly_prism(m, "concrete", [(cxr, czr), a, b], 0.0, 0.6)
        wall_between(m, "concrete_dark", a, b, 2.2, 0.0, 4.5)
    # the gate, 23 m wide: two towers standing 5 m out and a middle 7 m wide and 7 m high with one door
    for x0, x1 in ((-41.0, -30.0), (-24.6, -15.2)):
        m.box(MARBLE, x0, x1, 0.0, 9.0, -164.3, -156.2)
        m.box("concrete_light", x0 - 0.25, x1 + 0.25, 9.0, 9.5, -164.55, -155.95)
    m.box(MARBLE, -30.0, -24.6, 0.0, 6.4, -158.8, -156.3)
    m.box("concrete_light", -30.0, -24.6, 6.4, 7.0, -159.1, -156.0)
    m.box("concrete_light", -28.7, -25.9, 0.0, 5.0, -159.0, -156.1)
    for z0, z1 in ((-159.08, -158.9), (-156.2, -156.02)):
        m.box("window", -28.25, -26.35, 0.0, 4.5, z0, z1)
    # the pedestal: a bluish pillar 8.9 m high on its steps, which carried a bronze chariot
    px, pz = local(ACRO_OSM, ACRO_HEADING, *PROPYLAEA)
    x, z = px - 22.0, pz - 31.8
    m.cbox(MARBLE, x, z, 5.6, 5.6, 0.0, 1.0)
    m.cbox(MARBLE, x, z, 4.8, 4.8, 1.0, 1.6)
    m.taper("concrete", 3.8, 3.5, 1.6, 9.2, z - 1.55, z + 1.55, z - 1.45, z + 1.45, cx=x)
    m.cbox(MARBLE, x, z, 4.2, 3.6, 9.2, 9.8)


def wall_between(m, mat, a, b, t, y0, y1):
    """A wall t thick along the segment a to b (x, z points)."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = math.hypot(dx, dz)
    nx, nz = -dz / length * t / 2, dx / length * t / 2
    poly_prism(m, mat, [(a[0] + nx, a[1] + nz), (b[0] + nx, b[1] + nz), (b[0] - nx, b[1] - nz), (a[0] - nx, a[1] - nz)], y0, y1)


def ionic(f, u, v, r, y0, y1):
    """An Ionic column: its base, its slender shaft and its scrolls, wider across than deep."""
    f.col(MARBLE, u, v, r * 1.4, r * 1.2, y0, y0 + r * 0.8, seg=8)
    f.col(MARBLE, u, v, r, r * 0.85, y0 + r * 0.8, y1 - r * 0.9, seg=8)
    f.box(MARBLE, u - r * 1.45, u + r * 1.45, y1 - r * 0.9, y1, v - r, v + r)


def erechtheion_real(m):
    """The Erechtheion about its outline's middle, X to the south and Z to the east: the body with its six columns to the east and
    four half columns high on the west wall, the deep north porch and the porch of the Caryatids. It has no roof today but the porches'."""
    f = Frame(m, 0.0, 0.0, 0.0)
    dark = "window"
    u0, u1, v0, v1 = -5.6, 7.8, -9.7, 11.6
    f.box(MARBLE, u0 - 0.5, u1 + 0.5, 0.0, 0.9, v0 - 0.5, 13.9)
    f.box(MARBLE, u0 - 0.2, u1 + 0.2, 0.9, 1.2, v0 - 0.2, 13.4)
    top = 7.9
    for u in (u0, u1 - 0.7):                                                    # the long walls and their frieze of dark stone
        f.box(MARBLE, u, u + 0.7, 1.2, top, v0, v1)
    f.box(MARBLE, u0, u1, 1.2, 3.6, v0, v0 + 0.7)                               # the west wall: a high base, half columns and windows
    f.box(MARBLE, u0, u1, 3.6, top, v0 + 0.25, v0 + 0.7)
    for i in range(5):
        u = u0 + 1.2 + 2.2 * i + 1.1
        if i < 4:
            f.col(MARBLE, u, v0 + 0.25, 0.36, 0.32, 3.6, top, seg=8)
        if 0 < i < 4:
            f.box(dark, u - 1.55, u - 0.65, 4.4, 6.8, v0 + 0.15, v0 + 0.3)
    f.box(MARBLE, u0 + 0.7, u1 - 0.7, 1.2, 6.4, v1 - 0.7, v1)                   # the east wall with its door
    f.box(dark, 0.3, 1.9, 1.2, 5.2, v1 - 0.05, v1 + 0.08)
    f.box(MARBLE, u0 + 0.7, u1 - 0.7, 1.2, 3.4, 2.4, 3.1)                       # what is left of the wall inside
    f.box("concrete", u0 + 0.7, u1 - 0.7, 1.2, 1.35, v0 + 0.7, v1 - 0.7)
    for i in range(6):
        ionic(f, u0 + 0.5 + (u1 - u0 - 1.0) * i / 5, 13.0, 0.35, 1.2, top)
    for a, b, c, d in ((u0, u0 + 0.7, v0, 13.4), (u1 - 0.7, u1, v0, 13.4), (u0 + 0.7, u1 - 0.7, 12.6, 13.4), (u0 + 0.7, u1 - 0.7, v0, v0 + 0.7)):
        f.box(MARBLE, a, b, top, top + 0.7, c, d)
        f.box("concrete_dark", a + 0.06, b - 0.06, top + 0.7, top + 1.3, c + 0.06, d - 0.06)
        f.box(MARBLE, a - 0.12, b + 0.12, top + 1.3, top + 1.6, c - 0.12, d + 0.12)
    # the north porch, lower down the slope and as tall as the house: four columns in front and one behind at each side
    f.box(MARBLE, -12.2, -6.1, 0.0, 0.75, -13.55, -0.7)
    for v in (-12.6, -8.75, -5.5, -1.65):
        ionic(f, -11.4, v, 0.42, 0.75, 8.2)
    for v in (-12.6, -1.65):
        ionic(f, -8.3, v, 0.42, 0.75, 8.2)
    f.box(MARBLE, -11.95, -5.6, 8.2, 8.9, -13.2, -1.05)
    f.box("concrete_dark", -11.85, -5.6, 8.9, 9.5, -13.1, -1.15)
    f.box(MARBLE, -12.2, -5.6, 9.5, 9.85, -13.45, -0.8)
    f.gable(MARBLE, -12.2, -5.6, -13.45, -0.8, 9.85, 1.5, along="u")
    f.box(dark, -5.72, -5.55, 0.9, 5.8, -8.3, -5.9)                             # its great door
    # the porch of the Caryatids: six maidens on a parapet under a flat roof, four in front and one behind at each end
    f.box(MARBLE, 7.8, 11.7, 0.0, 0.9, -9.7, -2.9)
    f.box(MARBLE, 7.8, 11.4, 0.9, 2.8, -9.4, -3.2)
    f.box(MARBLE, 7.8, 11.55, 2.8, 3.0, -9.55, -3.05)
    figures = [(10.95, -8.95 + 1.77 * i) for i in range(4)] + [(9.1, -8.95), (9.1, -3.64)]
    for u, v in figures:
        f.col("trim_white", u, v, 0.36, 0.25, 3.0, 4.35, seg=8)                 # the long folded dress
        f.col("trim_white", u, v, 0.26, 0.36, 4.35, 4.85, seg=8)                # the shoulders
        x, z = f.pt(u, v)
        m.ellipsoid("trim_white", x, 5.02, z, 0.19, 0.24, 0.19, seg=6, rings=4)
        f.col("trim_white", u, v, 0.24, 0.36, 5.18, 5.4, seg=8)
        f.box("trim_white", u - 0.4, u + 0.4, 5.4, 5.55, v - 0.4, v + 0.4)
    f.box(MARBLE, 7.8, 11.45, 5.55, 6.1, -9.5, -3.1)
    f.box(MARBLE, 7.8, 11.7, 6.1, 6.45, -9.75, -2.85)
    # the olive tree of Athena stands before the west wall
    m.frustum("bark", 2.0, -13.2, 0.22, 0.16, 0.0, 1.9, seg=6)
    m.ellipsoid("leaf_olive", 2.0, 3.1, -13.2, 1.7, 1.5, 1.7, seg=8, rings=5)


def nike_real(m):
    """The Temple of Athena Nike (about 420 BC): a small Ionic temple, four columns front and back, on the bastion beside the gate."""
    f = Frame(m, 0.0, 0.0, 0.0)
    f.box(MARBLE, -3.0, 3.0, 0.0, 0.85, -4.45, 4.45)
    f.box(MARBLE, -2.8, 2.8, 0.85, 1.1, -4.2, 4.2)
    f.box(MARBLE, -2.6, 2.6, 1.1, 1.35, -3.95, 3.95)
    for u in (-2.2, 1.7):
        f.box(MARBLE, u, u + 0.5, 1.35, 5.4, -2.2, 2.2)
    f.box(MARBLE, -1.7, 1.7, 1.35, 5.4, -2.2, -1.8)
    for u in (-0.75, 0.75):                                                     # the open front between two slim pillars
        f.box(MARBLE, u - 0.15, u + 0.15, 1.35, 5.4, 1.85, 2.15)
    for sv in (-1, 1):
        for i in range(4):
            ionic(f, -2.25 + 4.5 * i / 3, sv * 3.55, 0.27, 1.35, 5.4)
    f.box(MARBLE, -2.55, 2.55, 5.4, 5.9, -3.9, 3.9)
    f.box("concrete_light", -2.48, 2.48, 5.9, 6.35, -3.83, 3.83)
    for sv in (-1, 1):                                                          # the frieze's figures
        for i in range(9):
            u = -2.1 + 4.2 * i / 8
            f.box("trim_white", u - 0.13, u + 0.13, 5.94, 6.3, sv * 3.88 - 0.05, sv * 3.88 + 0.05)
    f.box(MARBLE, -2.8, 2.8, 6.35, 6.6, -4.15, 4.15)
    f.gable(MARBLE, -2.8, 2.8, -4.15, 4.15, 6.6, 0.75, along="v")


def propylaea_real(m):
    """The Propylaea (437 to 432 BC) on the plan in OpenStreetMap: the hall behind its six Doric columns, open to the sky, with two rows of
    Ionic ones along the way through it, the wall with five doors, the six columns to the east; the picture gallery on the north and
    the short south wing, both with three columns towards the way."""
    f = Frame(m, 0.0, 0.0, 0.0)
    pale, ax = "concrete_light", -9.4
    f.box(MARBLE, -20.9, 1.9, 0.0, 0.9, -18.4, 7.4)
    for i, (du, v) in enumerate(((10.9, -19.6), (10.6, -19.0))):                # the steps up from the west
        f.box(MARBLE, ax - du, ax + du, 0.0, 0.3 * (i + 1), v, -18.4)
    f.box("concrete", ax - 1.95, ax + 1.95, 0.9, 0.95, -18.4, 7.4)              # the ramp through the middle
    # the two fronts: columns, architrave, triglyphs and what is left of the cornice
    for v, y0, r in ((-16.7, 0.9, 0.78), (5.8, 1.9, 0.74)):
        for du in (2.9, 6.3, 9.6):
            for s in (-1, 1):
                f.col(MARBLE, ax + s * du, v, r, r * 0.78, y0, y0 + 8.4, seg=10)
                f.box(MARBLE, ax + s * du - r * 1.15, ax + s * du + r * 1.15, y0 + 8.4, y0 + 8.8, v - r * 1.15, v + r * 1.15)
        f.box(MARBLE, ax - 10.4, ax + 10.4, y0 + 8.8, y0 + 9.9, v - 0.75, v + 0.75)
        half = 10.4 if v > 0 else 7.5
        f.box(pale, ax - half, ax + half, y0 + 9.9, y0 + 11.0, v - 0.65, v + 0.65)
        for i in range(13):
            u = ax - half + 0.25 + (2 * half - 0.5) * i / 12
            f.box(MARBLE, u - 0.25, u + 0.25, y0 + 9.9, y0 + 11.0, v - 0.75, v + 0.75)
        f.box(MARBLE, ax - half, ax + half, y0 + 11.0, y0 + 11.4, v - 1.0, v + 1.0)
    f.box(MARBLE, -20.4, 1.4, 0.9, 1.9, -2.3, 7.4)                               # the eastern part stands five steps higher
    f.box("concrete", ax - 1.9, ax + 1.9, 1.9, 1.95, -2.3, 7.4)
    for u in (-20.4, 0.6):                                                       # the side walls
        f.box(MARBLE, u, u + 0.8, 0.9, 9.7, -14.6, 4.6)
        f.box(pale, u - 0.1, u + 0.9, 9.7, 10.3, -14.6, 4.6)
    # the inner rows: three Ionic columns a side, with a stretch of the marble ceiling put back over them
    for s in (-1, 1):
        for v in (-12.7, -9.0, -5.3):
            ionic(f, ax + s * 2.7, v, 0.5, 0.9, 11.2)
        f.box(MARBLE, ax + s * 2.7 - 0.5, ax + s * 2.7 + 0.5, 11.2, 12.0, -13.4, -1.2)
    f.box(MARBLE, ax - 3.4, ax + 3.4, 12.0, 12.5, -9.6, -1.4)
    for i in range(5):
        f.box(pale, ax - 3.1, ax + 3.1, 11.7, 12.0, -9.0 + 1.75 * i, -8.6 + 1.75 * i)
    # the wall of the five doors, the middle one the widest, drawn as the wall between them
    f.box(pale, -19.6, 0.6, 9.4, 10.4, -2.0, -0.8)
    doors = ((-7.35, 0.75, 5.4), (-4.15, 1.15, 7.0), (0.0, 1.95, 8.6), (4.15, 1.15, 7.0), (7.35, 0.75, 5.4))
    left = -19.6
    for du, half, h in doors:
        f.box(MARBLE, left, ax + du - half, 1.9, 9.4, -2.0, -0.8)
        f.box(MARBLE, ax + du - half, ax + du + half, 1.9 + h - 1.1, 9.4, -2.0, -0.8)
        left = ax + du + half
    f.box(MARBLE, left, 0.6, 1.9, 9.4, -2.0, -0.8)
    # the north wing: the picture gallery behind a porch of three columns that looks south across the way
    f.box(MARBLE, -37.3, -20.9, 0.0, 0.9, -24.7, -11.7)
    for a, b, c, d in ((-37.0, -36.2, -24.4, -12.0), (-36.2, -21.4, -24.4, -23.6), (-36.2, -21.4, -12.8, -12.0)):
        f.box(MARBLE, a, b, 0.9, 7.6, c, d)
    f.box(MARBLE, -26.4, -25.7, 0.9, 7.6, -23.6, -20.1)                           # the wall behind the porch, its door and two windows
    f.box(MARBLE, -26.4, -25.7, 0.9, 7.6, -16.9, -12.8)
    f.box(MARBLE, -26.4, -25.7, 5.6, 7.6, -20.1, -16.9)
    for v in (-21.3, -15.0):
        f.box("window", -26.5, -25.6, 3.4, 5.4, v - 0.4, v + 0.4)
    for v in (-21.0, -18.2, -15.4):
        f.col(MARBLE, -22.0, v, 0.52, 0.41, 0.9, 6.7, seg=8)
        f.box(MARBLE, -22.6, -21.4, 6.7, 7.0, v - 0.6, v + 0.6)
    f.box(MARBLE, -22.5, -21.5, 7.0, 7.6, -23.6, -12.8)
    for a, b, c, d in ((-37.2, -36.0, -24.6, -11.8), (-36.0, -21.3, -24.6, -23.4), (-36.0, -21.3, -13.0, -11.8), (-22.6, -21.3, -23.4, -13.0)):
        f.box(pale, a, b, 7.6, 8.7, c, d)
        f.box(MARBLE, a - 0.1, b + 0.1, 8.7, 9.0, c - 0.1, d + 0.1)
    # the south wing, cut short by the bastion of Athena Nike
    f.box(MARBLE, 1.9, 10.1, 0.0, 0.9, -22.6, -12.1)
    f.box(MARBLE, 2.4, 9.8, 0.9, 7.6, -13.0, -12.4)
    f.box(MARBLE, 9.1, 9.8, 0.9, 7.6, -20.2, -13.0)
    for v in (-20.9, -18.2, -15.5):
        f.col(MARBLE, 3.3, v, 0.52, 0.41, 0.9, 6.7, seg=8)
        f.box(MARBLE, 2.7, 3.9, 6.7, 7.0, v - 0.6, v + 0.6)
    f.box(MARBLE, 2.8, 3.8, 7.0, 7.6, -21.6, -13.0)
    f.box(pale, 2.7, 3.9, 7.6, 8.7, -21.7, -12.4)
    f.box(MARBLE, 2.6, 4.0, 8.7, 9.0, -21.8, -12.3)
    f.box(pale, 3.9, 9.9, 7.6, 8.2, -13.1, -12.3)


ACRO_LAT, ACRO_LON = site_at(parthenon_real, ACRO_ID, *PARTHENON, ACRO_HEADING)


@landmark(
    ACRO_ID, "Parthenon",
    "The temple of Athena on the Acropolis of Athens (447 to 432 BC): 69.5 by 30.9 m on its stylobate with 8 by 17 Doric columns, "
    "shown as it stands today, with the middle of its long sides fallen since the explosion of 1687 and no roof. "
    "A World Heritage site, open to visitors.",
    "Parthenonas",
    dict(latitude=ACRO_LAT, longitude=ACRO_LON, heading_deg=ACRO_HEADING, osm="way/910010406"),
    storeys=1, jobs=60, basement_levels=0, depth_m=3.0, recentre=False)
def acropolis(m):
    parthenon_real(m)
    finish(m, ACRO_ID)


PROPYLAEA_ID = "propylaea"
PRO_LAT, PRO_LON = site_at(propylaea_real, PROPYLAEA_ID, *PROPYLAEA, ACRO_HEADING)


@landmark(
    PROPYLAEA_ID, "Propylaea",
    "The monumental gate of the Acropolis, built by Mnesikles from 437 to 432 BC and never finished: six Doric columns to the "
    "west, a hall with two rows of Ionic ones, five doors, and the picture gallery on the north side. Open to visitors.",
    "Propylaia",
    dict(latitude=PRO_LAT, longitude=PRO_LON, heading_deg=ACRO_HEADING, osm="relation/12352555"),
    storeys=1, jobs=20, basement_levels=0, depth_m=3.0, recentre=False)
def propylaea(m):
    propylaea_real(m)
    finish(m, PROPYLAEA_ID)


NIKE_ID = "temple-of-athena-nike"
NIK_LAT, NIK_LON = site_at(nike_real, NIKE_ID, *NIKE, NIKE_HEADING)


@landmark(
    NIKE_ID, "Temple of Athena Nike",
    "The small Ionic temple of about 420 BC on the bastion beside the gate of the Acropolis, with four columns in front and four "
    "behind. The Ottomans took it down for its stone; it has been put together again three times since 1835. Open to visitors.",
    "Naos tis Athinas Nikis",
    dict(latitude=NIK_LAT, longitude=NIK_LON, heading_deg=NIKE_HEADING, osm="relation/12352554"),
    storeys=1, jobs=5, basement_levels=0, depth_m=2.0, recentre=False)
def nike(m):
    nike_real(m)
    finish(m, NIKE_ID)


ERECHTHEION_ID = "erechtheion"
ERE_LAT, ERE_LON = site_at(erechtheion_real, ERECHTHEION_ID, *ERECHTHEION, ERECHTHEION_HEADING)


@landmark(
    ERECHTHEION_ID, "Erechtheion",
    "The temple of Athena and Poseidon on the north side of the Acropolis (421 to 406 BC), with three porches of different shape: "
    "six Ionic columns to the east, the deep north porch, and to the south the six maidens who carry the roof, the Caryatids. "
    "Open to visitors.",
    "Erechtheio",
    dict(latitude=ERE_LAT, longitude=ERE_LON, heading_deg=ERECHTHEION_HEADING, osm="way/910010334"),
    storeys=1, jobs=15, basement_levels=0, depth_m=3.0, recentre=False)
def erechtheion(m):
    erechtheion_real(m)
    finish(m, ERECHTHEION_ID)


ACRO_WALLS_ID = "acropolis-walls"
WAL_LAT, WAL_LON = site_at(acropolis_walls_real, ACRO_WALLS_ID, *ACRO_OSM, ACRO_HEADING)


@landmark(
    ACRO_WALLS_ID, "Walls of the Acropolis",
    "The flat top of the rock of Athens, 320 m long, inside its ancient walls, with the Roman Beulé Gate at the foot of the way "
    "up and the tall pedestal of Agrippa beside it.",
    "Teichi tis Akropolis",
    dict(latitude=WAL_LAT, longitude=WAL_LON, heading_deg=ACRO_HEADING, osm="relation/4423249"),
    storeys=1, jobs=0, basement_levels=0, depth_m=3.0, recentre=False)
def acropolis_walls(m):
    acropolis_walls_real(m)
    finish(m, ACRO_WALLS_ID)


# =============================================================================
# Hagia Sophia
# =============================================================================

HAGIA_ID = "hagia-sophia"
HAGIA_OSM = (41.0085113, 28.9799976)   # way 109862851: the outline with the Ottoman additions, middle of its bounds
HAGIA_HEADING = 304.0                  # +Z is the entrance end (north-west); the apse (south-east) bears 124 degrees
HAX = 24.0                             # the nave's axis, in metres to the right of the origin (the outline's additions lie to the left)
HAGIA_H = 55.0


def minaret(m, cx, cz, h):
    m.box("render_ochre", cx - 2.7, cx + 2.7, 0.0, 9.0, cz - 2.7, cz + 2.7)
    m.frustum("concrete_light", cx, cz, 2.0, 1.55, 9.0, h * 0.76, seg=12)
    m.frustum("concrete_light", cx, cz, 2.6, 2.6, h * 0.76 - 0.4, h * 0.76 + 0.6, seg=12)
    m.frustum("concrete_light", cx, cz, 1.4, 1.2, h * 0.76 + 0.6, h - 7.0, seg=12)
    m.frustum("zinc", cx, cz, 1.7, 0.1, h - 7.0, h, seg=12)


def hagia_real(m):
    ax = HAX
    body, band, lead = "render_ochre", "render_pink", "zinc"
    m.box(body, ax - 27.0, ax + 27.0, 0.0, 24.0, -41.0, 41.0)                      # the aisles and galleries
    m.box(lead, ax - 27.2, ax + 27.2, 24.0, 24.6, -41.2, 41.2)
    for y in (6.0, 12.0, 18.0):
        for sx in (-1, 1):
            m.box(band, ax + sx * 27.0 - 0.1 if sx < 0 else ax + 26.9, ax + sx * 27.0 + 0.1 if sx < 0 else ax + 27.2, y, y + 1.2, -41.0, 41.0)
    for k in range(9):                                                              # windows in two rows each side
        z = -34.0 + 8.5 * k
        for sx in (-1, 1):
            xe = ax + sx * 27.0
            for y0 in (3.5, 13.0):
                m.box("window", min(xe, xe + 0.3 * sx), max(xe, xe + 0.3 * sx), y0, y0 + 5.0, z - 0.8, z + 0.8)
    m.box(body, ax - 16.5, ax + 16.5, 24.0, 40.0, -16.5, 16.5)                    # the nave's walls under the dome
    m.box(lead, ax - 16.7, ax + 16.7, 40.0, 40.6, -16.7, 16.7)
    for sz in (-1, 1):                                                              # the two semi-domes and their exedrae
        m.ellipsoid(lead, ax, 34.0, sz * 17.5, 15.0, 9.0, 15.0, seg=16, rings=5)
        m.frustum(body, ax, sz * 33.0, 9.0, 9.0, 0.0, 22.0, seg=12)
        m.frustum(lead, ax, sz * 33.0, 9.2, 2.0, 22.0, 30.0, seg=12)
    for sx in (-1, 1):                                                              # the great buttresses, 8 of them in pairs on each flank
        for sz in (-1, 1):
            m.taper(body, 9.5, 3.5, 0.0, 36.0, sz * 12.0 - 5.0, sz * 12.0 + 5.0, sz * 12.0 - 3.5, sz * 12.0 + 3.5, cx=ax + sx * 31.75, cx1=ax + sx * 29.0)
    m.frustum(body, ax, 0.0, 16.3, 16.3, 40.0, 44.5, seg=20)                       # the drum with its 40 windows
    for i in range(40):
        a = 2 * math.pi * (i + 0.25) / 40
        m.box("window", ax + 16.35 * math.cos(a) - 0.35, ax + 16.35 * math.cos(a) + 0.35, 41.0, 43.8, 16.35 * math.sin(a) - 0.35, 16.35 * math.sin(a) + 0.35)
    m.ellipsoid(lead, ax, 44.0, 0.0, 16.3, HAGIA_H - 44.0, 16.3, seg=20, rings=5)  # the dome, 55 m at the crown
    m.box(body, ax - 22.0, ax + 22.0, 0.0, 14.0, 41.0, 49.0)                       # the narthex
    m.gable_roof(lead, ax - 22.2, ax + 22.2, 41.0, 49.2, 14.0, 3.5, along="x")
    for i in range(9):
        m.box("door", ax - 18.0 + 4.5 * i, ax - 16.5 + 4.5 * i, 0.0, 6.0, 49.0, 49.2)
    m.frustum(body, ax, -41.0, 9.5, 9.5, 0.0, 22.0, seg=12)                        # the apse
    m.frustum(lead, ax, -41.0, 9.7, 1.5, 22.0, 29.0, seg=12)
    for sx in (-1, 1):                                                              # the four minarets
        minaret(m, ax + sx * 37.5, 42.0, 60.0)
        minaret(m, ax + sx * 37.5, -42.0, 60.0)


HAGIA_LAT, HAGIA_LON = origin_at(hagia_real, HAGIA_ID, HAGIA_OSM[0], HAGIA_OSM[1], HAGIA_HEADING)


@landmark(
    HAGIA_ID, "Hagia Sophia",
    "The great church of Constantinople, built by Justinian in 532 to 537 and a mosque since 1453: a nave 70 m long under a dome 31 m "
    "across rising to 55 m on pendentives, held by two semi-domes and great buttresses, the narthex and the apse, and the four "
    "Ottoman minarets about 60 m high. The Ottoman tombs, the baptistery and the other buildings that crowd its north-east side are "
    "not modelled. Open to visitors.",
    "Ayasofya",
    dict(latitude=HAGIA_LAT, longitude=HAGIA_LON, heading_deg=HAGIA_HEADING, osm="way/109862851"),
    storeys=4, jobs=150, basement_levels=0, depth_m=6.0, recentre=False)
def hagia(m):
    hagia_real(m)
    finish(m, HAGIA_ID)


# =============================================================================
# Milan Cathedral
# =============================================================================

MILAN_ID = "milan-cathedral"
MILAN_OSM = (45.4641844, 9.1916105)    # relation 18017026, middle of the outline's bounds (156.6 by 89.2 m)
MILAN_HEADING = 270.0                  # the facade faces west to the Piazza del Duomo; the apse is east
MILAN_H = 108.5
MCZ = -12.0                            # the crossing, along the axis (+Z to the facade)


def pinnacle(m, x, z, y, shaft, spire, r=0.9):
    """A square marble pinnacle: a shaft and a spire."""
    m.frustum("whitewash", x, z, r, r * 0.9, y, y + shaft, seg=4)
    m.frustum("concrete_light", x, z, r * 0.95, 0.0, y + shaft, y + shaft + spire, seg=4)


def milan_real(m):
    white, light, roof = "whitewash", "concrete_light", "whitewash"
    # nave (16 m), inner aisles and outer aisles: 59 m across, from the facade (z = 78.3) to the crossing
    zf, zc = 78.3, MCZ + 14.0
    for (x0, x1), wall, rise in (((-8.0, 8.0), 38.0, 7.0), ((8.0, 16.5), 28.0, 4.0), ((16.5, 29.5), 20.0, 3.0)):
        for sx in (-1, 1):
            a, b = (x0, x1) if sx > 0 else (-x1, -x0)
            if wall == 38.0 and sx < 0:
                continue
            xa, xb = (-8.0, 8.0) if wall == 38.0 else (a, b)
            m.box(white, xa, xb, 0.0, wall, zc, zf - 2.0)
            m.gable_roof(roof, xa, xb, zc, zf - 2.0, wall, rise, along="z")
    # the transept, 89 m across, and the apse with its polygonal east end
    m.box(white, -44.5, 44.5, 0.0, 34.0, MCZ - 14.0, MCZ + 14.0)
    m.gable_roof(roof, -44.5, 44.5, MCZ - 14.0, MCZ + 14.0, 34.0, 6.0, along="x")
    m.box(white, -16.0, 16.0, 0.0, 34.0, -62.0, MCZ - 14.0)
    m.gable_roof(roof, -16.0, 16.0, -62.0, MCZ - 14.0, 34.0, 5.0, along="z")
    m.frustum(white, 0.0, -62.0, 16.5, 16.5, 0.0, 34.0, seg=10)
    m.frustum(roof, 0.0, -62.0, 16.6, 4.0, 34.0, 42.0, seg=10)
    # the tall windows of the nave and aisles, the flying buttresses and the pinnacles along the flanks
    for k in range(10):
        z = zc + 3.5 + 7.2 * k
        if z > zf - 4.0:
            continue
        for sx in (-1, 1):
            m.box("window", min(sx * 8.0, sx * 8.25), max(sx * 8.0, sx * 8.25), 24.0, 36.0, z - 1.0, z + 1.0)
            m.box("window", min(sx * 29.5, sx * 29.75), max(sx * 29.5, sx * 29.75), 5.0, 17.0, z - 1.2, z + 1.2)
    for k in range(11):
        z = zc + 1.5 + 6.9 * k
        if z > zf - 3.0:
            continue
        for sx in (-1, 1):
            m.box(white, sx * 29.5 - 0.6 if sx < 0 else 29.0 + 0.0, sx * 29.5 + 0.6 if sx < 0 else 30.0 + 0.0, 0.0, 20.0, z - 0.8, z + 0.8)
            pinnacle(m, sx * 29.5, z, 20.0, 5.0, 4.5)
            m.beam(white, (sx * 29.5, 19.0, z), (sx * 16.5, 28.0, z), 1.1)
            m.box(white, sx * 16.5 - 0.7, sx * 16.5 + 0.7, 0.0, 28.0, z - 0.8, z + 0.8)
            pinnacle(m, sx * 16.5, z, 28.0, 6.0, 5.0)
            m.beam(white, (sx * 16.5, 30.0, z), (sx * 8.0, 37.0, z), 1.1)
            pinnacle(m, sx * 8.0, z, 38.0, 7.0, 6.0)
    for sx in (-1, 1):                                                          # the transept's and the apse's pinnacles
        for k in range(4):
            pinnacle(m, sx * 44.5, MCZ - 12.0 + 8.0 * k, 34.0, 5.0, 5.0)
    for k in range(7):                                                          # the apse
        a = math.pi * k / 6
        pinnacle(m, 16.0 * math.cos(a), -62.0 - 16.0 * math.sin(a), 34.0, 4.0, 4.5, 0.8)
    # the crossing's octagonal tiburio and the Guglia Maggiore carrying the Madonnina to 108.5 m
    m.frustum(light, 0.0, MCZ, 13.0, 13.0, 34.0, 58.0, seg=8)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.box("window", 13.1 * math.cos(a) - 0.5, 13.1 * math.cos(a) + 0.5, 40.0, 52.0, MCZ + 13.1 * math.sin(a) - 0.5, MCZ + 13.1 * math.sin(a) + 0.5)
        pinnacle(m, 13.0 * math.cos(a), MCZ + 13.0 * math.sin(a), 58.0, 6.0, 6.0, 1.1)
    m.frustum(white, 0.0, MCZ, 9.0, 8.0, 58.0, 70.0, seg=8)
    for i in range(8):
        a = 2 * math.pi * i / 8
        m.beam(white, (7.5 * math.cos(a), 70.0, MCZ + 7.5 * math.sin(a)), (3.6 * math.cos(a), 84.0, MCZ + 3.6 * math.sin(a)), 0.9)
    m.frustum(light, 0.0, MCZ, 6.5, 1.2, 70.0, 100.0, seg=8)
    m.frustum(light, 0.0, MCZ, 1.2, 0.3, 100.0, 104.3, seg=8)
    m.ellipsoid("yellow_paint", 0.0, 106.3, MCZ, 0.75, 2.2, 0.75, seg=6, rings=3)   # the Madonnina, 4.2 m, gilded
    m.frustum("yellow_paint", 0.0, MCZ, 0.3, 0.0, 108.0, MILAN_H, seg=4)
    # the facade: five bays under stepped gables, six buttresses with their pinnacles, five portals, the great windows
    m.box(white, -29.5, 29.5, 0.0, 36.0, zf - 2.0, zf)
    for (x0, x1, h, rise) in ((-8.0, 8.0, 46.0, 9.0), (-16.5, -8.0, 38.0, 6.0), (8.0, 16.5, 38.0, 6.0), (-29.5, -16.5, 30.0, 4.5), (16.5, 29.5, 30.0, 4.5)):
        m.box(white, x0, x1, 0.0, h, zf - 2.0, zf)
        m.gable_roof(light, x0, x1, zf - 2.0, zf, h, rise, along="z")
    for x, h in ((-29.0, 52.0), (-16.5, 56.0), (-8.0, 62.0), (8.0, 62.0), (16.5, 56.0), (29.0, 52.0)):
        m.box(white, x - 1.1, x + 1.1, 0.0, h - 12.0, zf - 2.0, zf + 1.6)
        pinnacle(m, x, zf - 0.2, h - 12.0, 8.0, 6.0, 1.3)
    for xp, wp, hp in ((0.0, 6.0, 14.0), (-12.2, 4.4, 10.0), (12.2, 4.4, 10.0), (-23.0, 4.0, 9.0), (23.0, 4.0, 9.0)):
        m.box("door", xp - wp / 2, xp + wp / 2, 0.0, hp, zf, zf + 0.25)
        m.pyramid_roof(light, xp - wp / 2 - 0.6, xp + wp / 2 + 0.6, zf, zf + 1.4, hp, wp * 0.7)
    for xw in (-12.2, 0.0, 12.2):
        m.box("window", xw - 1.4, xw + 1.4, 20.0, 40.0 if xw == 0.0 else 30.0, zf, zf + 0.2)
    # the many pinnacles along the roof lines (the cathedral has 135 spires): rows over the transept and the facade's flanks
    for k in range(10):
        x = -40.0 + 8.8 * k
        pinnacle(m, x, MCZ + 14.0, 40.0, 4.0, 4.0, 0.8)
        pinnacle(m, x, MCZ - 14.0, 40.0, 4.0, 4.0, 0.8)


MILAN_LAT, MILAN_LON = origin_at(milan_real, MILAN_ID, MILAN_OSM[0], MILAN_OSM[1], MILAN_HEADING)


@landmark(
    MILAN_ID, "Milan Cathedral",
    "The Duomo of Milan, begun in 1386 and finished in 1965: 158 m long and 92 m across the transept, five aisles in white marble, a "
    "facade of five bays between six buttresses, some 135 spires and pinnacles, and over the crossing the tiburio and the main spire "
    "carrying the gilded Madonnina at 108.5 m. Open to visitors, with the roof terraces.",
    "Duomo di Milano",
    dict(latitude=MILAN_LAT, longitude=MILAN_LON, heading_deg=MILAN_HEADING, osm="relation/18017026"),
    storeys=6, jobs=120, basement_levels=0, depth_m=6.0, recentre=False)
def milan(m):
    milan_real(m)
    finish(m, MILAN_ID)


# =============================================================================
# Ponte Vecchio
# =============================================================================

VECCHIO_ID = "ponte-vecchio"
VECCHIO_OSM = (43.768023, 11.2531475)  # relation 5342094, middle of the outline's bounds (107.4 by 29.4 m)
VECCHIO_HEADING = 25.0                 # the bridge's axis, from the Oltrarno to the north bank (the outline's long axis bears 25)
VL = 95.0                              # length, docs/LANDMARKS.md
VDECK = 9.0                            # the street above the river bed, estimated
VSPANS = ((-47.0, -20.0, 3.5), (-15.0, 15.0, 4.4), (20.0, 47.0, 3.5))   # the three arches: 27, 30 and 27 m (Wikipedia), rise in metres


def vecchio_real(m):
    spring = 3.0
    stone = "concrete"
    # the piers and the arches: filled spandrels above a segmental curve of 8 steps per arch
    for (z0, z1) in ((-47.5, -47.0), (-20.0, -15.0), (15.0, 20.0), (47.0, 47.5)):
        m.box("concrete_dark", -12.5, 12.5, 0.0, VDECK - 0.1, z0, z1)
    for z0, z1, rise in VSPANS:
        zc, half = (z0 + z1) / 2, (z1 - z0) / 2
        n = 10
        for k in range(n):
            za, zb = z0 + (z1 - z0) * k / n, z0 + (z1 - z0) * (k + 1) / n
            ya = spring + rise * (1 - ((za - zc) / half) ** 2)
            yb = spring + rise * (1 - ((zb - zc) / half) ** 2)
            p = [(-12.5, ya, za), (12.5, ya, za), (12.5, yb, zb), (-12.5, yb, zb),
                 (-12.5, VDECK - 0.1, za), (12.5, VDECK - 0.1, za), (12.5, VDECK - 0.1, zb), (-12.5, VDECK - 0.1, zb)]
            m.solid(stone, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("concrete_dark", -12.5, 12.5, 0.0, spring, z0 - 0.0, z0 + 0.01)
    # the street, 6 m wide between the two rows of shops
    m.box("paving", -2.9, 2.9, VDECK - 0.1, VDECK, -VL / 2, VL / 2)
    m.box("paving", -12.5, 12.5, VDECK - 0.1, VDECK - 0.05, -VL / 2, VL / 2)
    # the shops: bays of 4.6 m on both sides, two storeys of varying height under hipped tile roofs; the backshops hang out over the river
    mats = ("render_ochre", "render_cream", "render_pink", "whitewash", "render_ochre")
    zs = [-VL / 2 + 1.0 + 4.6 * k for k in range(20)]
    for sx in (-1, 1):
        for k, z in enumerate(zs):
            if abs(z + 2.3) < 7.0 and k in (9, 10):
                continue                                        # the open middle of the bridge, with its balcony
            h = 6.6 + ((k * 7 + (3 if sx > 0 else 0)) % 5) * 0.45
            x0, x1 = (2.9, 11.5) if sx > 0 else (-11.5, -2.9)
            m.box(mats[(k + (2 if sx > 0 else 0)) % 5], x0, x1, VDECK, VDECK + h, z, z + 4.5)
            m.gable_roof("terracotta", x0 - 0.2, x1 + 0.2, z - 0.2, z + 4.7, VDECK + h, 1.5, along="x", hip=1.0)
            fx = x0 if sx > 0 else x1
            m.box("window", min(fx, fx - 0.2 * sx), max(fx, fx - 0.2 * sx), VDECK + 1.3, VDECK + 3.7, z + 0.9, z + 3.6)
            m.box("window", min(fx, fx - 0.2 * sx), max(fx, fx - 0.2 * sx), VDECK + 4.5, VDECK + 6.0, z + 1.2, z + 3.3)
            if k % 2 == 0:
                bx0, bx1 = (11.5, 14.4) if sx > 0 else (-14.4, -11.5)
                m.box(mats[(k + 1) % 5], bx0, bx1, VDECK + 1.8, VDECK + h, z + 0.4, z + 4.1)
                m.beam("timber_dark", (sx * 11.3, VDECK + 1.2, z + 0.8), (sx * 14.0, VDECK + 1.8, z + 0.8), 0.5)
                m.beam("timber_dark", (sx * 11.3, VDECK + 1.2, z + 3.7), (sx * 14.0, VDECK + 1.8, z + 3.7), 0.5)
    # the Vasari Corridor, on the upstream (east) side above the shops, with the three large windows of 1939 at the middle
    m.box("render_ochre", 8.2, 12.8, VDECK + 8.2, VDECK + 12.0, -VL / 2, VL / 2)
    m.gable_roof("terracotta", 8.0, 13.0, -VL / 2, VL / 2, VDECK + 12.0, 1.1, along="z")
    for z in (-3.0, 0.0, 3.0):
        m.box("window", 12.8, 13.0, VDECK + 8.8, VDECK + 11.0, z - 1.0, z + 1.0)
    for k in range(10):
        z = -VL / 2 + 6.0 + 9.0 * k
        if abs(z) < 6.0:
            continue
        m.box("window", 12.8, 13.0, VDECK + 9.2, VDECK + 10.8, z - 0.5, z + 0.5)


VECCHIO_LAT, VECCHIO_LON = origin_at(vecchio_real, VECCHIO_ID, VECCHIO_OSM[0], VECCHIO_OSM[1], VECCHIO_HEADING)
VG_A = game_point(VECCHIO_ID, 0.0, VDECK, -VL / 2)
VG_B = game_point(VECCHIO_ID, 0.0, VDECK, 0.0)
VG_C = game_point(VECCHIO_ID, 0.0, VDECK, VL / 2)


@landmark(
    VECCHIO_ID, "Ponte Vecchio",
    "Florence's medieval bridge over the Arno, rebuilt in stone in 1345: three segmental arches of 27, 30 and 27 m, 95 m long, "
    "lined on both sides with goldsmiths' shops, their backshops hanging out over the river on timber brackets, and the Vasari "
    "Corridor running above the shops on the upstream side. A footway, closed to traffic.",
    "Ponte Vecchio",
    dict(latitude=VECCHIO_LAT, longitude=VECCHIO_LON, heading_deg=VECCHIO_HEADING, osm="relation/5342094"),
    storeys=3, jobs=40, basement_levels=0, depth_m=4.0, recentre=False)
def vecchio(m):
    vecchio_real(m)
    finish(m, VECCHIO_ID)


EXTRA[VECCHIO_ID] = "\n".join([
    # A footway between the Via Por Santa Maria and the Via Guicciardini: a shared path through the shops' street.
    "[deck-path]",
    'network = "path"',
    'preset = "core.footpath"',
    f"line = {rows([VG_A, VG_B, VG_C])}",
    "",
])


# =============================================================================
# Rion-Antirion Bridge (in three pieces)
# =============================================================================

RION_OSM_ID = "way/1313119980"
RION_RIO_END = (38.307879, 21.780229)         # the middle of the outline's south-east end (Rio, the Peloponnese)
RION_ANTIRRIO_END = (38.331754, 21.767115)    # the middle of its north-west end (Antirrio, the mainland)
RION_TOTAL = 2883.0                           # French Wikipedia (the OSM outline is 2,891 m with its ends)
RION_APP_S, RION_APP_N = 392.0, 239.0         # the approach viaducts, Rio and Antirrio sides
RION_PYLONS = (678.0, 1238.0, 1798.0, 2358.0)   # 392 + 286, then three spans of 560 m: 286 + 560 + 560 + 560 + 286 = 2,252 m
RION_DECK_HALF = 13.6                         # the deck is 27.2 m wide (Wikipedia infobox)
RION_DECK_Y = 52.0                            # OSM height=52 (clearance over the sea), kept along the cable-stayed deck
RION_ABUT_S, RION_ABUT_N = 28.5, 37.6         # the deck's level at the two abutments: a 6% grade down the approaches (estimated)
RION_PYLON_TOP = 160.0                        # French Wikipedia: 160 m above sea level
RION_PIER_TOP = 30.0
RION_GIRDER = 2.4


def rion_axis():
    per = math.pi / 180 * 6371000.0
    lat0 = (RION_RIO_END[0] + RION_ANTIRRIO_END[0]) / 2
    dn = (RION_ANTIRRIO_END[0] - RION_RIO_END[0]) * per
    de = (RION_ANTIRRIO_END[1] - RION_RIO_END[1]) * per * math.cos(math.radians(lat0))
    heading = math.degrees(math.atan2(de, dn)) % 360.0
    centre = ((RION_RIO_END[0] + RION_ANTIRRIO_END[0]) / 2, (RION_RIO_END[1] + RION_ANTIRRIO_END[1]) / 2)
    return heading, centre


RION_HEADING, RION_CENTRE = rion_axis()


def rion_deck_y(s):
    if s < RION_APP_S:
        return RION_ABUT_S + (RION_DECK_Y - RION_ABUT_S) * s / RION_APP_S
    if s > RION_TOTAL - RION_APP_N:
        return RION_DECK_Y + (RION_ABUT_N - RION_DECK_Y) * (s - (RION_TOTAL - RION_APP_N)) / RION_APP_N
    return RION_DECK_Y


def rion_place(s_mid):
    """The lat/lon of the point s_mid metres from the Rio end along the bridge (its middle is the middle of the two ends): in
    the game's metres and along the heading as the assets keep it, so that the pieces meet (#1594)."""
    d = s_mid - RION_TOTAL / 2
    h = math.radians(round(RION_HEADING, 2))
    per = GAME_PER_DEGREE
    return (RION_CENTRE[0] + d * math.cos(h) / per, RION_CENTRE[1] + d * math.sin(h) / (per * math.cos(math.radians(RION_CENTRE[0]))))


def rion_piece(m, light_id, s0, s1):
    """The part of the bridge from s0 to s1 metres from the Rio end, drawn along +Z about its middle."""
    mid = (s0 + s1) / 2
    w = RION_DECK_HALF

    def z(s):
        return s - mid

    # the deck: a box girder 2.4 m deep, flat on the cable-stayed part and in 40 m steps down the approaches
    cuts = sorted({s0, s1, RION_APP_S, RION_TOTAL - RION_APP_N} & set(x for x in (s0, s1, RION_APP_S, RION_TOTAL - RION_APP_N) if s0 <= x <= s1))
    pieces = []
    for a, b in zip(cuts, cuts[1:]):
        n = 1 if abs(rion_deck_y(a) - rion_deck_y(b)) < 1e-6 else max(1, int(math.ceil((b - a) / 40.0)))
        for k in range(n):
            pieces.append((a + (b - a) * k / n, a + (b - a) * (k + 1) / n))
    for a, b in pieces:
        ya, yb = rion_deck_y(a), rion_deck_y(b)
        za, zb = z(a), z(b)
        p = [(-w, ya - RION_GIRDER, za), (w, ya - RION_GIRDER, za), (w, yb - RION_GIRDER, zb), (-w, yb - RION_GIRDER, zb),
             (-w, ya, za), (w, ya, za), (w, yb, zb), (-w, yb, zb)]
        m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        q = [(-w + 0.4, ya + 0.02, za), (w - 0.4, ya + 0.02, za), (w - 0.4, yb + 0.02, zb), (-w + 0.4, yb + 0.02, zb),
             (-w + 0.4, ya + 0.12, za), (w - 0.4, ya + 0.12, za), (w - 0.4, yb + 0.12, zb), (-w + 0.4, yb + 0.12, zb)]
        m.solid("asphalt", q, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for sx in (-1, 1):                                                  # the parapets
            r = [(sx * (w - 0.5), ya, za), (sx * w, ya, za), (sx * w, yb, zb), (sx * (w - 0.5), yb, zb),
                 (sx * (w - 0.5), ya + 1.0, za), (sx * w, ya + 1.0, za), (sx * w, yb + 1.0, zb), (sx * (w - 0.5), yb + 1.0, zb)]
            m.solid("concrete_dark", r, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # the approach viaducts' piers every 48 m
    for s in [48.0 * k for k in range(1, 9)] + [RION_TOTAL - 48.0 * k for k in range(1, 6)]:
        if s0 < s < s1 and (s < RION_APP_S or s > RION_TOTAL - RION_APP_N):
            m.cbox("concrete", 0.0, z(s), 6.0, 4.0, 0.0, rion_deck_y(s) - RION_GIRDER)
    # the four pylons in the piece: pier, inverted pyramid, four legs meeting in a central mast, the fan of stays
    for sp in RION_PYLONS:
        if not (s0 < sp < s1):
            continue
        zp = z(sp)
        m.frustum("concrete_dark", 0.0, zp, 9.0, 9.0, 0.0, 8.0, seg=16)
        m.taper("concrete_light", 18.0, 38.0, 8.0, RION_PIER_TOP, zp - 9.0, zp + 9.0, zp - 19.0, zp + 19.0)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.tube("concrete_light", (sx * 22.0, RION_PIER_TOP - 1.0, zp + sz * 9.0), (sx * 2.4, 100.0, zp + sz * 1.4), 2.3, 1.5, seg=6)
        m.frustum("concrete_light", 0.0, zp, 3.2, 1.2, 95.0, RION_PYLON_TOP, seg=8)
        m.cbox("beacon_red", 0.0, zp, 1.0, 1.0, RION_PYLON_TOP, RION_PYLON_TOP + 1.0)
        LIGHTS.setdefault(light_id, []).append(("beacon", 0.0, RION_PYLON_TOP + 0.5, round(zp, 2) + 0.0))
        for k in range(23):                                                 # 23 stays each way, two to a pair: 92 a pylon (368 in all)
            ya = 100.0 + 52.0 * k / 22
            for sgn in (-1, 1):
                sd = sp + sgn * (12.0 + 12.0 * k)
                yd = rion_deck_y(sd) + 0.5
                for cx in (-1.1, 1.1):
                    m.beam("paint_silver", (cx * 0.8, ya, zp), (cx, yd, z(sd)), 0.35)
        m.beam("concrete_dark", (-RION_DECK_HALF + 0.5, 52.0 - RION_GIRDER - 6.0, zp), (RION_DECK_HALF - 0.5, 52.0 - RION_GIRDER - 6.0, zp), 2.0)
    # lamps along both sides every 48 m, off the pylons
    for s in [24.0 + 48.0 * k for k in range(60)]:
        if not (s0 < s < s1):
            continue
        if any(abs(s - sp) < 20.0 for sp in RION_PYLONS):
            continue
        for sx in (-1, 1):
            x, y = sx * (RION_DECK_HALF - 0.3), rion_deck_y(s)
            m.box("steel", x - 0.1, x + 0.1, y + 1.0, y + 9.0, z(s) - 0.1, z(s) + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, y + 9.0, y + 9.3, z(s) - 0.3, z(s) + 0.3)
            LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y + 9.15, 2), round(z(s), 2) + 0.0))


RION_PIECES = (
    ("rion-antirion-bridge-rio", "Rion–Antirion Bridge, Rio side", 0.0, 958.0,
     "the Rio (Peloponnese) end: the 392 m south approach viaduct rising at 6%, the first span of 286 m, the first pylon and half of the 560 m span after it"),
    ("rion-antirion-bridge-centre", "Rion–Antirion Bridge, middle", 958.0, 2078.0,
     "the middle: the second and third pylons and the three 560 m spans they carry, from the middle of the first main span to the middle of the third"),
    ("rion-antirion-bridge-antirrio", "Rion–Antirion Bridge, Antirrio side", 2078.0, RION_TOTAL,
     "the Antirrio (mainland) end: half of the last 560 m span, the fourth pylon, the last span of 286 m and the 239 m north approach viaduct"),
)


def rion_tables(light_id, s0, s1):
    mid = (s0 + s1) / 2
    solids = []
    for sp in RION_PYLONS:
        if s0 < sp < s1:
            solids.append((0.0, sp - mid, 19.0, 19.0, RION_PIER_TOP))
            for sx in (-1, 1):
                solids.append((sx * 20.0, sp - mid, 3.0, 8.0, 70.0))
    for s in [48.0 * k for k in range(1, 9)] + [RION_TOTAL - 48.0 * k for k in range(1, 6)]:
        if s0 < s < s1 and (s < RION_APP_S or s > RION_TOTAL - RION_APP_N):
            solids.append((0.0, s - mid, 3.0, 2.0, rion_deck_y(s) - RION_GIRDER))
    marks = sorted({s0, s1, RION_APP_S, RION_TOTAL - RION_APP_N} & {x for x in (s0, s1, RION_APP_S, RION_TOTAL - RION_APP_N) if s0 <= x <= s1})
    marks = sorted(set(marks) | {mid})
    deck = [(round(s - mid, 2), round(rion_deck_y(s) - RION_GIRDER, 2)) for s in marks]
    line = [(0.0, round(rion_deck_y(s), 2), round(s - mid, 2)) for s in marks]
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(RION_DECK_HALF)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(RION_GIRDER + 12.0)}",
        "",
        # Two lanes each way (Wikipedia: four lanes, an emergency lane and a footway on the real deck; only the lanes are declared).
        "[deck-road]",
        'network = "road"',
        'preset = "core.motorway"',
        "lanes = [2, 2]",
        "lane_width_m = 3.5",
        f"line = {rows(line)}",
        "",
    ])


for _id, _name, _s0, _s1, _what in RION_PIECES:
    _lat, _lon = rion_place((_s0 + _s1) / 2)

    def _make(_id=_id, _s0=_s0, _s1=_s1):
        def build(m):
            rion_piece(m, _id, _s0, _s1)
        return build

    landmark(
        _id, _name,
        f"The Rion-Antirion Bridge (Charilaos Trikoupis Bridge, 2004), which crosses the Gulf of Corinth's strait between the Peloponnese and "
        f"the mainland: 2,883 m with its approaches, a cable-stayed deck of 2,252 m in five spans (286, 560, 560, 560 and 286 m) on four "
        f"pylons 160 m above the sea with 368 stays, a deck 27.2 m wide carrying two lanes each way. This piece is {_what}. The three "
        f"pieces join end to end.",
        "Γέφυρα Ρίου–Αντιρρίου",
        dict(latitude=_lat, longitude=_lon, heading_deg=round(RION_HEADING, 2), osm=RION_OSM_ID),
        structure=dict(road_speed_kmh=80, datum="sea"),
        storeys=1, jobs=0, basement_levels=0, depth_m=10.0, recentre=False)(_make())
    EXTRA[_id] = rion_tables(_id, _s0, _s1)


def attraction(light_id, kind, capacity, opening, closing, days, ticket, stay, outdoor, note, points=None):
    """points: how much it draws; None leaves it to its size."""
    EXTRA[light_id] = EXTRA.get(light_id, "") + "\n".join([
        f"# {note}",
        "[attraction]",
        f'kind = "{kind}"',
        f"points = {points}" if points else 'points = "auto"',
        f"capacity = {capacity}",
        f"open = {opening}",
        f"close = {closing}",
        f'days = "{days}"',
        f"ticket = {ticket}",
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


def not_visited(light_id, note):
    """A piece nobody visits for itself. It says so, or the game would guess its visitors from its size, and a wall round a whole
    site would draw more than the temple inside it."""
    EXTRA[light_id] = EXTRA.get(light_id, "") + "\n".join([f"# {note}", "[attraction]", "none = true", ""])


EST = "Hours, ticket, capacity and stay are estimates, not read from the operator's pages."
# A site placed as one blueprint is one attraction in the game, at the piece that draws the most (TourismSystem.LeadUnit), so
# each site's main building has the points of the whole. The capacities of a site that was one model add up to what it had.
attraction(COLOSSEUM_ID, "landmark", 20000, 8.5, 19, "daily", 18, 90, True, EST)
attraction(PISA_ID, "landmark", 3000, 9, 19, "daily", 20, 60, True, EST, points=180)
attraction(PISA_CATHEDRAL_ID, "landmark", 8000, 10, 19, "daily", 0, 40, False, EST + " The cathedral is free to enter.")
attraction(PISA_BAPTISTERY_ID, "landmark", 3000, 9, 19, "daily", 8, 30, False, EST)
attraction(CAMPOSANTO_ID, "landmark", 2500, 9, 19, "daily", 8, 40, True, EST)
attraction(PETER_ID, "landmark", 20000, 7, 19, "daily", 0, 90, False, EST + " The basilica is free to enter.", points=250)
attraction(SQUARE_ID, "landmark", 10000, 0, 24, "daily", 0, 30, True, EST + " The square is open to all.")
not_visited(NORTH_ARM_ID, "Part of the square: its visitors are the square's.")
not_visited(SOUTH_ARM_ID, "Part of the square: its visitors are the square's.")
attraction(FLORENCE_ID, "landmark", 6000, 10, 17, "mon-sat", 30, 90, False, EST + " One ticket covers the dome, the campanile and the baptistery.", points=204)
attraction(CAMPANILE_ID, "landmark", 1000, 8.5, 19, "daily", 0, 45, False, EST + " Its ticket is the cathedral's.")
attraction(FLO_BAPTISTERY_ID, "landmark", 1000, 8.5, 19, "daily", 0, 30, False, EST + " Its ticket is the cathedral's.")
attraction(ACRO_ID, "landmark", 8000, 8, 20, "daily", 30, 150, True, EST + " One ticket covers the whole rock.", points=201)
attraction(PROPYLAEA_ID, "landmark", 800, 8, 20, "daily", 0, 15, True, EST + " Its ticket is the Parthenon's.")
attraction(NIKE_ID, "landmark", 400, 8, 20, "daily", 0, 15, True, EST + " Its ticket is the Parthenon's.")
attraction(ERECHTHEION_ID, "landmark", 800, 8, 20, "daily", 0, 20, True, EST + " Its ticket is the Parthenon's.")
not_visited(ACRO_WALLS_ID, "The visitors are the temples'.")
attraction(HAGIA_ID, "landmark", 15000, 9, 19.5, "daily", 0, 60, False, "Hours are OSM's opening_hours (Mo-Su 09:00-19:30); the ticket, capacity and stay are estimates.")
attraction(MILAN_ID, "landmark", 12000, 9, 19, "daily", 5, 75, False, EST)


# =============================================================================
# The sites of several buildings (landmark_blueprints.py)
# =============================================================================

PACK["sites"] = {
    PISA_ID: {
        "name": "Leaning Tower and Cathedral Square of Pisa", "real_name": "Piazza dei Miracoli",
        "main": PISA_ID,
        "description": "Pisa's cathedral square as one landmark: the Leaning Tower, the cathedral it is the bell tower of, the Baptistery in "
                       "front of the facade and the long marble wall of the Camposanto along the north side.",
        "pieces": [PISA_ID, PISA_CATHEDRAL_ID, PISA_BAPTISTERY_ID, CAMPOSANTO_ID],
        "ground": "pad"},
    PETER_ID: {
        "name": "St Peter's Basilica and Square", "real_name": "Basilica e Piazza San Pietro",
        "main": PETER_ID,
        "description": "The basilica of the Vatican with the square Bernini laid out before it: Michelangelo's dome over Maderno's facade, "
                       "the two colonnades with their hundred and forty saints round the oval, the obelisk and the two fountains.",
        "pieces": [PETER_ID, SQUARE_ID, NORTH_ARM_ID, SOUTH_ARM_ID],
        "ground": "pad"},
    FLORENCE_ID: {
        "name": "Florence Cathedral, Campanile and Baptistery", "real_name": "Cattedrale di Santa Maria del Fiore",
        "main": FLORENCE_ID,
        "description": "The cathedral square of Florence in white, green and pink marble: the cathedral under Brunelleschi's dome, Giotto's "
                       "Campanile beside its facade and the octagonal Baptistery with the Gates of Paradise in front of it.",
        "pieces": [FLORENCE_ID, CAMPANILE_ID, FLO_BAPTISTERY_ID],
        "ground": "pad"},
    ACRO_ID: {
        "name": "Parthenon and the Acropolis", "real_name": "Ακρόπολη Αθηνών",
        "main": ACRO_ID,
        "description": "The Acropolis of Athens, the rock of the ancient city, with its monuments of the 5th century BC: the Parthenon, the "
                       "Propylaea gate, the small Ionic temple of Athena Nike and the Erechtheion with its Caryatids, inside the rock's "
                       "walls. A World Heritage site, open to visitors.",
        "pieces": [ACRO_ID, PROPYLAEA_ID, NIKE_ID, ERECHTHEION_ID, ACRO_WALLS_ID],
        "ground": "hill"},
}


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_mediterranean.py")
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
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_mediterranean.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
