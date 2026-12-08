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
- St Peter's Basilica, Vatican City: 220 m long, 150 m wide, 136.6 m to the top of the dome, 21,095 square metres
  outside (Wikipedia). OSM way 244159210 (147 points, 217 by 157 m: its long axis bears 89 degrees, the facade east) gives
  the middle (41.9021616, 12.4537133). From memory, approximate: the facade 114.7 m wide and 45.5 m high with 8
  columns and 13 statues, the dome 42 m across on a 16-bay drum, the nave 60 m across with its chapels, the roof
  levels. The position of the crossing (138 m from the facade) and of the transept, the lantern's shape and the
  four small domes are stylised. St Peter's Square and the colonnades are not drawn.
- Florence Cathedral (Santa Maria del Fiore): 153 m long, 38 m wide and 90 m across the crossing, the dome's base 52 m
  up and 44 m across (inner), 114.5 m to the top of the cross, the neo-Gothic facade of 1876 to 1887 in white, green and
  red marble (Wikipedia). OSM way 43768260 (40 points, 97 by 156 m, axis 91 degrees, the facade west) gives the middle.
  Giotto's Campanile (way 251650632, 14.6 by 14.3 m, 84.7 m: memory) and the Baptistery (way 166821303, 33.8 by 37.7 m
  across flats and corners, about 31 m: memory) are placed where their outlines are. Stylised or from memory: the
  nave's roof levels, the tribunes' size, the dome's outer profile (a pointed octagonal dome of 8 ribs), the lantern's
  height, the marble bands, the facade's gables.
- Parthenon and the Acropolis, Athens: the Parthenon is 69.5 by 30.9 m (Wikipedia, "overall"; 73 by 34 m with the
  steps), 13.72 m high, 8 columns by 17, a cella of 29.8 by 19.2 m. OSM way 910010406 (4 corners, 72.5 by 33.8 m) gives
  its place and its axis, bearing 77 degrees, +Z its east front; its column diameter (1.9 m), height (10.43 m) and
  the pediment (3.4 m) are from memory. The rock's outline is OSM relation 4423249 (ele=156), 337 by 136 m and about
  30,000 square metres, simplified to 62 points (2.5 m) and drawn as a flat platform with a 4.5 m wall; the
  rock's height above the city (about 70 m) is left to the map's terrain. The Erechtheion (way 910010334, 27.7 by
  24.1 m, axis 86 degrees) and the Temple of Athena Nike (relation 12352554, 8.5 by 5.7 m) are placed on their outlines
  and drawn simply from memory (columns, porches, the Caryatids as six posts). The Propylaea have no outline in OSM: they
  are placed by hand beside their information board (node 9783999252) and are NOT verified; their size is from memory.
  Not drawn: the Odeon, the Old Museum, the Arrephorion, the Brauronion and the later ruins. The Parthenon is shown as it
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
from lowpoly import Mesh  # noqa: E402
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


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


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


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


# =============================================================================
# Real axes, the game's axes and the origin
# =============================================================================
#
# Each model is drawn in real-world axes about the OSM object's point (+Z the heading, +X a right angle
# clockwise from it), mirrored for the game (which negates glTF's X) and moved so that the middle of its
# bounds is on its origin; its [location] is the OSM point moved by the same offset (origin_at).

def mirror_x(m):
    """Mirrors a model's X: its positions and normals, and the winding of its triangles."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]


SHIFTS = {}


def finish(m, light_id):
    """Real axes to the game's, then the middle of the bounds on the origin. Records the shift
    (in the game's axes) for the location."""
    mirror_x(m)
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]
    lo, hi = m.bounds()
    sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
    pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
    SHIFTS[light_id] = (sx, sz)


def origin_at(build, light_id, lat, lon, heading):
    """The location of the finished model's origin: the OSM point (lat, lon) moved by the shift
    finish() took off, forward along the heading and to its right (the real x, the mirror of the model's)."""
    saved = LIGHTS.pop(light_id, None)
    m = Mesh()
    build(m)
    finish(m, light_id)
    LIGHTS.pop(light_id, None)
    if saved is not None:
        LIGHTS[light_id] = saved
    sx, sz = SHIFTS[light_id]
    h = math.radians(heading)
    forward = (math.sin(h), math.cos(h))
    right = (math.cos(h), -math.sin(h))
    east = forward[0] * sz + right[0] * (-sx)
    north = forward[1] * sz + right[1] * (-sx)
    per_degree = math.pi / 180 * 6371000.0
    return (lat + north / per_degree, lon + east / (per_degree * math.cos(math.radians(lat))))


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


def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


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
        x, y, z = r * math.cos(a), r * math.sin(a), h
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


def peters_real(m):
    stone, trim, roof = "render_cream", "concrete_light", "zinc"
    # the nave: 60 m across with its chapels, from the crossing to the facade; the transept and the apse arm
    m.box(stone, -30.0, 30.0, 0.0, 44.0, PZ + 35.0, 101.0)
    m.gable_roof(roof, -30.0, 30.0, PZ + 35.0, 101.0, 44.0, 5.0, along="z")
    m.box(stone, -75.0, 75.0, 0.0, 44.0, PZ - 35.0, PZ + 35.0)
    m.gable_roof(roof, -75.0, 75.0, PZ - 35.0, PZ + 35.0, 44.0, 5.0, along="x")
    m.box(stone, -29.0, 29.0, 0.0, 44.0, -80.0, PZ - 35.0)
    m.gable_roof(roof, -29.0, 29.0, -80.0, PZ - 35.0, 44.0, 5.0, along="z")
    m.frustum(stone, 0.0, -80.0, 29.0, 29.0, 0.0, 44.0, seg=16)                # the apse, to z = -109
    m.frustum(roof, 0.0, -80.0, 29.0, 4.0, 44.0, 49.0, seg=16)
    # pilasters round the body and the transept's pedimented ends
    for k in range(10):
        z = 12.0 + 9.2 * k
        for sx in (-1, 1):
            m.box(trim, sx * 30.0 - 0.6 if sx < 0 else 30.0 - 0.6, sx * 30.0 + 0.6 if sx < 0 else 30.0 + 0.6, 0.0, 44.0, z - 0.7, z + 0.7)
    for sx in (-1, 1):
        for k in range(4):
            zk = PZ - 21.0 + 14.0 * k
            m.box(trim, sx * 75.0 - 0.6 if sx < 0 else 75.0 - 0.6, sx * 75.0 + 0.6 if sx < 0 else 75.0 + 0.6, 0.0, 44.0, zk - 0.8, zk + 0.8)
    # the facade, 114.7 m wide and 45.5 m high: a podium, 8 columns and 4 pilasters, entablature, attic with its balustrade
    zf = 101.0
    m.box(stone, -57.4, 57.4, 0.0, 46.0, zf, zf + 5.0)
    for i in range(12):
        x = -52.8 + 9.6 * i
        if 2 <= i <= 9:
            m.tube(trim, (x, 4.0, zf + 6.4), (x, 31.0, zf + 6.4), 1.5, 1.35, seg=8)
            m.box(trim, x - 1.9, x + 1.9, 31.0, 32.6, zf + 4.5, zf + 8.3)
        else:
            m.box(trim, x - 1.3, x + 1.3, 4.0, 31.5, zf + 5.0, zf + 6.0)
    m.box(trim, -58.4, 58.4, 4.0, 5.0, zf + 5.0, zf + 9.0)                     # the podium
    m.box(trim, -58.4, 58.4, 31.5, 36.5, zf + 4.0, zf + 7.8)                    # the entablature
    for row in (9.0, 21.0):                                                      # loggia openings and windows
        for i in range(11):
            x = -48.0 + 9.6 * i
            m.box("window", x - 1.7, x + 1.7, row, row + 8.0 if row < 15 else row + 6.0, zf + 5.0, zf + 5.15)
    m.box(stone, -57.4, 57.4, 36.5, 46.0, zf, zf + 3.5)
    for i in range(23):
        x = -55.0 + 5.0 * i
        m.box("window", x - 0.9, x + 0.9, 38.5, 43.0, zf + 3.5, zf + 3.65)
    m.box(trim, -58.0, 58.0, 46.0, 47.4, zf - 0.3, zf + 4.2)                    # the balustrade
    m.gable_roof(trim, -20.0, 20.0, zf + 4.0, zf + 7.8, 36.5, 4.6, along="z")              # the central pediment
    for i in range(13):                                                          # Christ, the Baptist and eleven apostles
        x = -57.0 + 9.5 * i
        m.beam("trim_white", (x, 47.4, zf + 2.0), (x, 52.9, zf + 2.0), 1.2)
    for k in range(4):                                                           # the steps
        m.box("concrete_light", -50.0 - k * 0.0, 50.0, 0.0, 0.5 * (4 - k), zf + 9.0 + k * 1.1, zf + 10.1 + k * 1.1)
    # the four small domes round the crossing
    for sx in (-1, 1):
        for sz in (-1, 1):
            cx, cz = sx * 34.0, PZ + sz * 34.0
            m.frustum(stone, cx, cz, 7.5, 7.5, 44.0, 52.0, seg=12)
            m.frustum("zinc", cx, cz, 8.0, 0.8, 52.0, 59.0, seg=12)
    # the dome: drum 42 m across with 16 pairs of buttress columns, the ribbed dome and its lantern
    m.frustum(stone, PX, PZ, 21.0, 21.0, 44.0, 88.0, seg=16)
    for i in range(16):
        a = 2 * math.pi * (i + 0.5) / 16
        for da in (-0.09, 0.09):
            m.tube(trim, (PX + 21.2 * math.cos(a + da), 44.0, PZ + 21.2 * math.sin(a + da)),
                   (PX + 21.2 * math.cos(a + da), 85.0, PZ + 21.2 * math.sin(a + da)), 0.8, 0.7, seg=6)
        wa = a
        m.box("window", PX + 21.0 * math.cos(wa) - 0.6, PX + 21.0 * math.cos(wa) + 0.6, 62.0, 78.0, PZ + 21.0 * math.sin(wa) - 0.6, PZ + 21.0 * math.sin(wa) + 0.6)
    m.frustum(trim, PX, PZ, 22.2, 22.2, 85.0, 88.0, seg=16)
    top = lantern_dome(m, roof, trim, PX, PZ, 88.0, 21.0, 29.0, 5.0, 6, 16, power=2.1)
    m.frustum(stone, PX, PZ, 5.2, 5.2, top, top + 10.0, seg=16)                  # the lantern
    for i in range(16):
        a = 2 * math.pi * (i + 0.5) / 16
        m.tube(trim, (PX + 5.4 * math.cos(a), top, PZ + 5.4 * math.sin(a)), (PX + 5.4 * math.cos(a), top + 10.0, PZ + 5.4 * math.sin(a)), 0.3, 0.3, seg=4)
    m.frustum(trim, PX, PZ, 6.0, 6.0, top + 10.0, top + 11.0, seg=16)
    m.frustum(roof, PX, PZ, 5.0, 0.5, top + 11.0, top + 14.2, seg=16)
    m.ellipsoid("light_warm", PX, top + 14.9, PZ, 0.9, 0.9, 0.9, seg=6, rings=3)
    m.beam("steel", (PX, top + 15.5, PZ), (PX, PETER_H, PZ), 0.45)
    m.beam("steel", (PX - 1.2, PETER_H - 1.5, PZ), (PX + 1.2, PETER_H - 1.5, PZ), 0.4)


PETER_LAT, PETER_LON = origin_at(peters_real, PETER_ID, PETER_OSM[0], PETER_OSM[1], PETER_HEADING)


@landmark(
    PETER_ID, "St Peter's Basilica",
    "The papal basilica of the Vatican, rebuilt from 1506 to 1626: 220 m long and 150 m across the transept, a facade 115 m wide "
    "and 45 m high with eight columns and thirteen statues, a nave of 60 m, and over the crossing Michelangelo's ribbed dome on a "
    "drum of 42 m, its lantern and cross at 136.6 m, the tallest dome in the world. St Peter's Square is not modelled. "
    "Open to visitors.",
    "Basilica di San Pietro in Vaticano",
    dict(latitude=PETER_LAT, longitude=PETER_LON, heading_deg=PETER_HEADING, osm="way/244159210"),
    storeys=6, jobs=200, basement_levels=0, depth_m=6.0, recentre=False)
def peters(m):
    peters_real(m)
    finish(m, PETER_ID)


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
    # the Campanile beside the south aisle and the Baptistery in front of the facade, where the OSM outlines put them
    cx, cz = local(FLO_OSM, FLO_HEADING, CAMPANILE[0], CAMPANILE[1])
    campanile(m, cx, cz)
    bx, bz = local(FLO_OSM, FLO_HEADING, BAPTISTERY[0], BAPTISTERY[1])
    baptistery(m, bx, bz)


CAMPANILE = (43.7728498, 11.2556964)   # way 251650632: Giotto's Campanile, 14.6 by 14.3 m in the OSM outline
BAPTISTERY = (43.7731479, 11.2550303)  # way 166821303: the Baptistery of St John, 33.8 by 37.7 m (flats and corners)
CAMPANILE_H = 84.7                     # memory (Wikipedia), approximate


def campanile(m, cx, cz):
    """Giotto's bell tower: a square shaft 14.45 m a side in white, pink and green marble, five tiers (the second
    and third with hexagonal reliefs, the upper two with tall paired windows), the last with a cornice."""
    h0 = 0.0
    tiers = ((0.0, 14.0), (14.0, 26.0), (26.0, 38.5), (38.5, 62.0), (62.0, 80.0))
    w = 7.2
    m.box("whitewash", cx - w, cx + w, 0.0, 80.0, cz - w, cz + w)
    for k in range(18):
        m.box("render_pink" if k % 2 == 0 else "render_sage", cx - w - 0.1, cx + w + 0.1, 1.5 + k * 4.4, 2.6 + k * 4.4, cz - w - 0.1, cz + w + 0.1)
    for a, b in tiers[1:]:
        m.box("concrete_light", cx - w - 0.35, cx + w + 0.35, a, a + 0.7, cz - w - 0.35, cz + w + 0.35)
    for (a, b) in tiers[3:]:
        for side in range(4):
            for u in (-3.0, 3.0):
                hx, hz = (1.3, 0.3) if side < 2 else (0.3, 1.3)
                px, pz = ((u, w + 0.15), (u, -w - 0.15), (w + 0.15, u), (-w - 0.15, u))[side]
                m.box("window", cx + px - hx, cx + px + hx, a + 3.5, b - 3.0, cz + pz - hz, cz + pz + hz)
    for side in range(4):
        px, pz = ((0.0, w + 0.15), (0.0, -w - 0.15), (w + 0.15, 0.0), (-w - 0.15, 0.0))[side]
        hx, hz = (1.1, 0.3) if side < 2 else (0.3, 1.1)
        m.box("window", cx + px - hx, cx + px + hx, 14.0 + 3.0, 26.0 - 3.0, cz + pz - hz, cz + pz + hz)
    m.box("concrete_light", cx - w - 0.9, cx + w + 0.9, 80.0, CAMPANILE_H - 1.0, cz - w - 0.9, cz + w + 0.9)
    m.box("whitewash", cx - w - 0.5, cx + w + 0.5, CAMPANILE_H - 1.0, CAMPANILE_H, cz - w - 0.5, cz + w + 0.5)


def baptistery(m, cx, cz):
    """The Baptistery of St John: an octagon 34 m across the flats, in white marble with green banding, with its pyramid roof and lantern."""
    R = 17.0 / math.cos(math.pi / 8)
    m.frustum("whitewash", cx, cz, R, R, 0.0, 21.0, seg=8)
    for y in (4.0, 9.0, 14.0):
        m.frustum("render_sage", cx, cz, R + 0.1, R + 0.1, y, y + 1.6, seg=8)
    m.frustum("concrete_light", cx, cz, R + 0.4, R + 0.4, 21.0, 22.0, seg=8)
    m.frustum("whitewash", cx, cz, R - 0.8, R - 0.8, 22.0, 26.0, seg=8)
    m.frustum("zinc", cx, cz, R, 2.4, 26.0, 33.0, seg=8)
    m.frustum("whitewash", cx, cz, 2.4, 2.4, 33.0, 36.0, seg=8)
    m.frustum("copper_green", cx, cz, 2.6, 0.3, 36.0, 38.5, seg=8)


FLO_LAT, FLO_LON = origin_at(florence_real, FLORENCE_ID, FLO_OSM[0], FLO_OSM[1], FLO_HEADING)


@landmark(
    FLORENCE_ID, "Florence Cathedral",
    "The cathedral of Santa Maria del Fiore in Florence, begun in 1296: 153 m long and 90 m across the transept, a nave 38 m wide "
    "under a polychrome marble skin of white, pink and green, the neo-Gothic facade of 1887, three apsed tribunes and, over the "
    "octagonal crossing, Brunelleschi's dome, 44 m across, with its lantern, ball and cross at 114.5 m. Giotto's Campanile (about 85 m) "
    "and the Baptistery of St John stand where they do. Open to visitors.",
    "Cattedrale di Santa Maria del Fiore",
    dict(latitude=FLO_LAT, longitude=FLO_LON, heading_deg=FLO_HEADING, osm="way/43768260"),
    storeys=5, jobs=120, basement_levels=0, depth_m=6.0, recentre=False)
def florence(m):
    florence_real(m)
    finish(m, FLORENCE_ID)


# =============================================================================
# Parthenon and the Acropolis
# =============================================================================

ACRO_ID = "parthenon-and-acropolis"
ACRO_OSM = (37.9717048, 23.7264289)    # relation 4423249, middle of the outline's bounds
ACRO_HEADING = 77.0                    # the Parthenon's axis (way 910010406, bearing 77): +Z is its east front
PARTHENON = (37.97150335, 23.72661765)   # way 910010406 (72.5 by 33.8 m with its steps)
ERECHTHEION = (37.97210115, 23.7264544)  # way 910010334 (27.7 by 24.1 m with its porches)
NIKE = (37.9715293, 23.7248881)          # relation 12352554 (8.5 by 5.7 m)
PROPYLAEA = (37.97165, 23.72525)         # NOT in OSM as an outline: placed beside the Propylaea's information board (node 9783999252)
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


def acropolis_real(m):
    # the rock's platform and its wall
    cxr = sum(p[0] for p in ACRO_RING) / len(ACRO_RING)
    czr = sum(p[1] for p in ACRO_RING) / len(ACRO_RING)
    n = len(ACRO_RING)
    for i in range(n):
        a, b = ACRO_RING[i], ACRO_RING[(i + 1) % n]
        poly_prism(m, "concrete", [(cxr, czr), a, b], 0.0, 0.6)
        wall_between(m, "concrete_dark", a, b, 2.2, 0.0, 4.5)
    # the Parthenon, the Erechtheion, the Temple of Athena Nike, the Propylaea
    px, pz = local(ACRO_OSM, ACRO_HEADING, *PARTHENON)
    parthenon(m, px, pz)
    ex, ez = local(ACRO_OSM, ACRO_HEADING, *ERECHTHEION)
    erechtheion(m, ex, ez)
    nx, nz = local(ACRO_OSM, ACRO_HEADING, *NIKE)
    nike(m, nx, nz)
    qx, qz = local(ACRO_OSM, ACRO_HEADING, *PROPYLAEA)
    propylaea(m, qx, qz)


def wall_between(m, mat, a, b, t, y0, y1):
    """A wall t thick along the segment a to b (x, z points)."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = math.hypot(dx, dz)
    nx, nz = -dz / length * t / 2, dx / length * t / 2
    poly_prism(m, mat, [(a[0] + nx, a[1] + nz), (b[0] + nx, b[1] + nz), (b[0] - nx, b[1] - nz), (a[0] - nx, a[1] - nz)], y0, y1)


def erechtheion(m, cx, cz):
    """The Erechtheion (421 to 406 BC): the cella, the east porch of six Ionic columns, the large north porch, the Caryatids' porch."""
    f = Frame(m, cx, cz, 9.0)                 # its axis bears 86 degrees, the Parthenon's 77
    f.box(MARBLE, -6.4, 6.4, 0.0, 0.6, -12.7, 12.7)
    f.box("concrete_light", -5.8, 5.8, 0.6, 9.3, -11.7, 11.7)
    f.gable("terracotta", -6.0, 6.0, -12.0, 12.0, 9.3, 2.2, along="v")
    for i in range(6):                        # the east porch
        f.col(MARBLE, -4.6 + 9.2 * i / 5, 13.2, 0.5, 0.42, 0.6, 7.6)
    f.box(MARBLE, -5.4, 5.4, 7.6, 8.9, 12.7, 13.7)
    f.gable(MARBLE, -5.4, 5.4, 12.7, 13.7, 8.9, 1.6, along="v")
    f.box(MARBLE, -13.2, -5.8, 0.0, 0.6, -9.7, -0.5)        # the north porch, deeper than the others
    f.box("concrete_light", -13.0, -5.8, 0.6, 8.9, -9.4, -7.0)
    for i in range(4):
        f.col(MARBLE, -12.6, -9.0 + 8.0 * i / 3, 0.55, 0.45, 0.6, 8.0)
    for u in (-12.6, -6.4):
        f.col(MARBLE, u, -0.5, 0.55, 0.45, 0.6, 8.0)
    f.box(MARBLE, -13.4, -5.8, 8.0, 9.3, -9.9, -0.2)
    f.box(MARBLE, 5.8, 11.2, 0.0, 0.6, -10.5, -2.5)         # the Caryatids' porch to the south: six figures under a flat roof
    for i in range(6):
        f.col(MARBLE, 6.6 + 4.0 * (i % 2), -9.4 + 2.4 * (i // 2) * 1.0 + 0.0, 0.42, 0.42, 0.6, 3.4)
    f.box(MARBLE, 5.8, 11.2, 3.4, 4.5, -10.5, -2.5)


def nike(m, cx, cz):
    """The Temple of Athena Nike (about 420 BC): a small Ionic temple, four columns front and back."""
    f = Frame(m, cx, cz, 18.0)                # long axis bears 95 degrees, front to the east
    f.box(MARBLE, -2.9, 2.9, 0.0, 0.7, -4.4, 4.4)
    f.box("concrete_light", -2.2, 2.2, 0.7, 4.6, -2.6, 2.6)
    for sv in (-1, 1):
        for i in range(4):
            f.col(MARBLE, -2.2 + 4.4 * i / 3, sv * 3.6, 0.26, 0.22, 0.7, 4.6)
    f.box(MARBLE, -2.8, 2.8, 4.6, 5.5, -4.2, 4.2)
    f.gable(MARBLE, -2.8, 2.8, -4.2, 4.2, 5.5, 0.9, along="v")


def propylaea(m, cx, cz):
    """The Propylaea (437 to 432 BC): the gate building, its Doric front to the west, the north wing and the south wing (position estimated)."""
    f = Frame(m, cx, cz, 0.0)
    f.box(MARBLE, -9.0, 9.0, 0.0, 11.5, -12.0, 12.0)
    f.gable("concrete_light", -9.2, 9.2, -12.2, 12.2, 11.5, 3.2, along="v")
    f.box(MARBLE, -10.5, 10.5, 0.0, 1.2, -18.5, -12.0)
    for i in range(6):
        f.col(MARBLE, -8.0 + 16.0 * i / 5, -16.5, 0.85, 0.7, 1.2, 9.6)
    f.box(MARBLE, -9.5, 9.5, 9.6, 12.0, -17.5, -15.5)
    f.gable(MARBLE, -9.5, 9.5, -17.5, -15.5, 12.0, 2.8, along="v")
    f.box(MARBLE, -27.0, -9.0, 0.0, 9.5, -12.0, 0.0)                 # the north wing (the picture gallery)
    f.box(MARBLE, 9.0, 18.5, 0.0, 8.0, -12.0, -4.0)                  # the south wing, short
    for i in range(3):
        f.col(MARBLE, 12.0 + 3.0 * i, -13.5, 0.7, 0.6, 0.0, 6.6)
    for i in range(5):                                               # the five doors through the east wall
        f.box("window", -6.0 + 3.0 * i, -5.0 + 3.0 * i, 0.0, 6.0, 11.9, 12.2)


ACRO_LAT, ACRO_LON = origin_at(acropolis_real, ACRO_ID, ACRO_OSM[0], ACRO_OSM[1], ACRO_HEADING)


@landmark(
    ACRO_ID, "Parthenon and the Acropolis",
    "The Acropolis of Athens, the rock of the ancient city, with its monuments of the 5th century BC: the Parthenon (447 to 432 BC), "
    "69.5 by 30.9 m on its stylobate with 8 by 17 Doric columns, shown as it stands today with the middle of its long sides fallen "
    "and no roof; the Propylaea gate, the small Ionic temple of Athena Nike and the Erechtheion with its Caryatids' porch, inside the "
    "rock's wall. The rock's own height (about 70 m above the city) is left to the map's terrain. A World Heritage site, open to visitors.",
    "Ακρόπολη Αθηνών",
    dict(latitude=ACRO_LAT, longitude=ACRO_LON, heading_deg=ACRO_HEADING, osm="relation/4423249"),
    storeys=1, jobs=100, basement_levels=0, depth_m=3.0, recentre=False)
def acropolis(m):
    acropolis_real(m)
    finish(m, ACRO_ID)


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
    """The lat/lon of the point s_mid metres from the Rio end along the bridge (its middle is the middle of the two ends)."""
    d = s_mid - RION_TOTAL / 2
    h = math.radians(RION_HEADING)
    per = math.pi / 180 * 6371000.0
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


def attraction(light_id, kind, capacity, opening, closing, days, ticket, stay, outdoor, note):
    EXTRA[light_id] = EXTRA.get(light_id, "") + "\n".join([
        f"# {note}",
        "[attraction]",
        f'kind = "{kind}"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {opening}",
        f"close = {closing}",
        f'days = "{days}"',
        f"ticket = {ticket}",
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


EST = "Hours, ticket, capacity and stay are estimates, not read from the operator's pages."
attraction(COLOSSEUM_ID, "landmark", 20000, 8.5, 19, "daily", 18, 90, True, EST)
attraction(PISA_ID, "landmark", 3000, 9, 19, "daily", 20, 60, True, EST)
attraction(PETER_ID, "landmark", 20000, 7, 19, "daily", 0, 90, False, EST + " The basilica is free to enter.")
attraction(FLORENCE_ID, "landmark", 8000, 10, 17, "mon-sat", 30, 90, False, EST)
attraction(ACRO_ID, "landmark", 10000, 8, 20, "daily", 30, 150, True, EST)
attraction(HAGIA_ID, "landmark", 15000, 9, 19.5, "daily", 0, 60, False, "Hours are OSM's opening_hours (Mo-Su 09:00-19:30); the ticket, capacity and stay are estimates.")
attraction(MILAN_ID, "landmark", 12000, 9, 19, "daily", 5, 75, False, EST)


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
