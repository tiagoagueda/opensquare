#!/usr/bin/env python3
"""Generates the base game's landmarks of the Caucasus.

    python3 Tools/assets/landmarks_caucasus.py [--list]

core.landmarks-caucasus: unique landmarks that stand for real structures in Georgia, Azerbaijan and Armenia, each placeable
once per map ([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it
where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the
list (entries 319, 322, 325 and 327, issue #918). One pack for the region, one generator, built as landmarks_north_europe.py
and landmarks_sub_saharan_africa.py are (their helpers are copied here, not imported: importing a generator would build its
whole pack); the models are original and stylised, true to the scale of the figures below, never traced from drawings or
photographs. Names are the romanised English ones (decided 8 December 2026, #918); the native-script names come later as the
assets' translations (#821).

Figures and where they come from (decided 8 December 2026, #918): OpenStreetMap (the API, read on 8 December 2026) for the
geometry, every position, heading and outline, and Wikidata (SPARQL, read on 8 December 2026) for heights; where Wikidata
has no height, OSM's is used and said so. A figure marked "Estimated" is in neither and is a stylised guess; every
structural detail (lattice bays, storeys, drums, roofs, windows) is stylised. Each model is drawn in real-world axes about a
point of its OSM object and mirrored for the game (to_game_axes; the game negates glTF's X).

- Tbilisi TV Broadcasting Tower, Mtatsminda, Tbilisi (1972; rights: designer not recorded, less than 70 years old). Wikidata
  Q1407344: 274.5 m, opened 1972. OSM: the building relation 15394645 (type=building, height 274.5, ele 719.2, operator
  Georgian Teleradio Center, "TVR Center", access private, lit yes, communication:television, :radio and :mobile_phone yes)
  and its outline way 437940450 (the osm reference, 69 by 63 m with the buildings at its foot); its building:parts give the
  shape. The lattice stands on a triangle (way 1218304159, sides 28.1, 26.3 and 26.3 m) and rises straight to 70 m; above it
  (way 1218304160, a skillion from 70 to 155 m) its two western legs lean in to the eastern one, which is vertical. Two
  pairs of struts rise from the west (ways 1218304163 and 1218304164, 0 to 35 m, and 1218304161, 35 to 70 m) to the western
  legs at 70 m. A metal column 9.8 m across (way 1021675582, to 154.5 m) stands on the eastern leg, a drum 19.2 m across from
  137 to 155 m (way 1021675581) round it, and the mast 4.3 m across from 154.5 m to the top, its last 15 m a pyramid (way
  1218304162). Two low buildings (ways 437940448 and 437940449, 5 m with gabled roofs 2 m high) stand at its foot. The origin
  is the mast's axis, heading 0 (north). Stylised: the lattice's bays and bracing, the column drawn as a lattice, the struts
  as single members, the mast's red and white bands. [broadcast]: the Georgian National Communications Commission's DVB-T2
  study (J. Kanervisto Consulting and Digita for the EBRD, "Digital Broadcasting Switchover, Implementation Support, Technical
  Requirements", 16 April 2014, comcom.ge/uploads/other/1/1171.pdf) plans the Tbilisi site with antennas at 130 m and an ERP
  of 11.54 kW (40.6 dBW) per multiplex, with two multiplexes on air (the State MUX on channel 23 and MUX 1) and seven planned
  after the analogue switch-off (channels 23, 46, 21, 38, 28, 26 and 48); the operator's own page (tvrcenter.ge/en/istoria,
  read 8 December 2026) says the tower carries DVB-T2, FM, MMDS, cellular and trunking systems and that its FM network
  carries Radio 1 (ARKHI). Declared: antenna height 130 m and TV ERP 11.54 kW (the 2014 plan), two TV multiplexes (the two
  the plan has on air; the seven after switch-off are not confirmed on air). Estimated (no source): the TV range (50 km), the
  number of FM stations (one: Radio 1, the only one named) and their range (40 km); no FM power is declared. Mobile is not
  declared: OSM says the tower carries it, but no operator is named. No [attraction]: OSM marks it private. RIGHTS: designer
  not recorded and less than 70 years old; the model is a stylised mass from the published overall dimensions, not a replica;
  the owner must do the rights check before release.
- Svetitskhoveli Cathedral, Mtskheta (1010 by OSM's start_date; Wikidata Q1152972 gives inception 1001). Wikidata has no
  height: OSM's 49 m (way 20593299) is used. OSM way 20593299: the outline, a body 54 by 27.4 m whose long sides bear 91 and
  271 degrees, with a porch 8.8 by 11.7 m on the west end, where the main entrance is (node 4685050285): heading 271.3 (the
  west front, +Z). Georgian Orthodox, open 08:00 to 22:00 every day (OSM opening_hours). Estimated: the walls' height (16 m),
  the porch's (8 m), the cross of gabled roofs, the crossing's place along the nave (the middle of the body, at the side
  doors, nodes 4685050282 and 12078966058), the drum (5 m in radius, to 38 m) and its conical roof to 47 m, the cross above
  it to the 49 m. [attraction] landmark with OSM's hours; its capacity and stay are estimates, no ticket.
- Maiden Tower, Baku (12th century; Wikidata Q842822: 29.5 m, inception 1200). OSM way 299418016 (historic=castle,
  building:levels 9, roof flat): a round tower (a circle fitted to its 14 arc nodes) with a buttress on its east-south-east
  side, reaching 10.8 to 12.2 m out, 5.8 m wide where it meets the tower and 3 m at its end. Heading 0 (north); asymmetric, drawn in real axes and mirrored. Nine storeys
  (OSM). Estimated: the buttress's height (27 m), the crown (the top 1.2 m, a little proud of the wall), the slit windows and
  the door. [attraction] landmark: no source gives its opening; its capacity and stay are estimates.
- Etchmiadzin Cathedral, Vagharshapat (Wikidata Q1294648: 27 m high, 29 m long, 23 m wide, inception 303; OSM way 133909119,
  name:en "Echmiadzin Cathedral", a World Heritage Site, Armenian Apostolic). OSM's outline is 56 m long along bearings 98.4
  and 278.4 and 35 m across: a cross 23.7 m wide (Wikidata's 23 m) with apses on its north, south and east sides and a
  projection 7.5 by 11.9 m on the west, where the main entrance is (node 11059008874): heading 278.4 (+Z the west front).
  OSM's length includes buildings joined to the cathedral (Wikidata's 29 m is the cathedral; the outline is used, as decided).
  The model's top is Wikidata's 27 m, the cross on the central dome. Estimated: the walls' height (12 m), the gabled roofs of
  the cross, the crossing's place (between the north and south apses), the drum (4.2 m in radius, 15 to 22.5 m) and its cone,
  the belfry over the west projection (to 25 m, an open stage and a small rotunda). [attraction] landmark: no hours in OSM;
  capacity and stay estimated.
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
SCRIPT = "landmarks_caucasus.py"

PACK_ID = "core.landmarks-caucasus"
PACK = dict(
    name="Landmarks of the Caucasus",
    description="Unique landmarks of Georgia, Azerbaijan and Armenia at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the Caucasus, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

RIGHTS_NOTE = " The model is a stylised mass from the published overall dimensions, not a replica."

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=2.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def attraction(kind, capacity, stay, outdoor, hours=None):
    """[attraction]; hours (open, close) only where a source gives them, every day."""
    lines = ["[attraction]", f"kind = {quote(kind)}", 'points = "auto"', f"capacity = {capacity}"]
    if hours:
        lines += [f"open = {hours[0]}", f"close = {hours[1]}", 'days = "daily"']
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
    return "\n".join(lines)


# ---- places on the globe ------------------------------------------------------------------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def real_xz(origin, heading, lat, lon):
    """A place's x (to the right) and z (forward along the heading) from origin (lat, lon), metres, real axes."""
    e, n = offset(origin, (lat, lon))
    h = math.radians(heading)
    return round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)


def outline_xz(origin, heading, latlons):
    """An OSM outline (lat, lon nodes, the closing one left out) in real axes about origin."""
    return [real_xz(origin, heading, la, lo) for la, lo in latlons]


def centroid(latlons):
    return (sum(p[0] for p in latlons) / len(latlons), sum(p[1] for p in latlons) / len(latlons))


# ---- real axes and the game's -------------------------------------------------------------------------------------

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
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about,
    moved by the shift finish() took off, forward along the heading and to its right (the real x,
    the mirror of the model's)."""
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


# ---- shapes -------------------------------------------------------------------------------------------------------

def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def signed_area(pts):
    n = len(pts)
    return sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2


def ear_clip(pts):
    """Ear clipping of a simple polygon given counter-clockwise (x, z points): triples of points."""
    order = list(range(len(pts)))

    def cross(a, b, c):
        return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])

    def same(p, q):
        return abs(p[0] - q[0]) < 1e-9 and abs(p[1] - q[1]) < 1e-9

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = pts[order[k - 1]], pts[order[k]], pts[order[(k + 1) % len(order)]]
            if cross(a, b, c) <= 1e-9:
                continue
            blocked = False
            for i in order:
                p = pts[i]
                if same(p, a) or same(p, b) or same(p, c):
                    continue
                if cross(a, b, p) > -1e-9 and cross(b, c, p) > -1e-9 and cross(c, a, p) > -1e-9:
                    blocked = True
                    break
            if blocked:
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            raise ValueError("ear clipping found no ear: the outline is not simple")
    tris.append(tuple(pts[i] for i in order))
    return tris


def walls(m, mat, pts, y0, y1):
    """The vertical faces of a closed outline (x, z), facing away from its inside."""
    n = len(pts)
    sign = 1.0 if signed_area(pts) > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top."""
    walls(m, mat, pts, y0, y1)
    ccw = pts if signed_area(pts) > 0 else list(reversed(pts))
    for tri in ear_clip(ccw):
        cx = sum(p[0] for p in tri) / 3
        cz = sum(p[1] for p in tri) / 3
        m.face(roof or mat, [(p[0], y1, p[1]) for p in tri], (cx, y1 - 1.0, cz))


def gable_quad(m, mat, corners, y, rise):
    """A gabled roof over a quadrilateral (x, z corners in order), its ridge along the longer pair of sides."""
    a, b, c, d = corners
    if math.dist(a, b) < math.dist(b, c):
        a, b, c, d = b, c, d, a
    # a-b and c-d are the long sides: the ridge joins the middles of b-c and d-a
    r0 = ((d[0] + a[0]) / 2, (d[1] + a[1]) / 2)
    r1 = ((b[0] + c[0]) / 2, (b[1] + c[1]) / 2)
    p = [(a[0], y, a[1]), (b[0], y, b[1]), (c[0], y, c[1]), (d[0], y, d[1]), (r0[0], y + rise, r0[1]), (r1[0], y + rise, r1[1])]
    m.solid(mat, p, [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5)])


def tri_lattice(m, bottom, top, bays, leg=0.9, brace=0.3, mats=("steel", "steel")):
    """A lattice between two polygons of corners (x, y, z): the legs, a ring at every bay and a diagonal per face per bay."""
    n = len(bottom)

    def at(i, t):
        p, q = bottom[i % n], top[i % n]
        return tuple(p[k] + (q[k] - p[k]) * t for k in range(3))

    for i in range(n):
        m.beam(mats[0], at(i, 0.0), at(i, 1.0), leg)
    for b in range(bays + 1):
        t = b / bays
        for i in range(n):
            m.beam(mats[1], at(i, t), at(i + 1, t), brace)
    for b in range(bays):
        ta, tb = b / bays, (b + 1) / bays
        for i in range(n):
            if b % 2 == 0:
                m.beam(mats[1], at(i, ta), at(i + 1, tb), brace)
            else:
                m.beam(mats[1], at(i + 1, ta), at(i, tb), brace)


def ring_lattice(m, cx, cz, sides, y0, y1, r, bays, leg=0.5, brace=0.2, mat="steel"):
    """A round lattice column (sides legs on a circle) from y0 to y1."""
    def ring(y):
        return [(cx + r * math.cos(2 * math.pi * (i + 0.5) / sides), y, cz + r * math.sin(2 * math.pi * (i + 0.5) / sides))
                for i in range(sides)]
    tri_lattice(m, ring(y0), ring(y1), bays, leg, brace, (mat, mat))


def circle_fit(pts):
    """The circle through points (x, z) by least squares (Kasa): centre and radius."""
    sx = sz = sxx = szz = sxz = sxr = szr = sr = 0.0
    n = len(pts)
    for x, z in pts:
        r = x * x + z * z
        sx += x
        sz += z
        sxx += x * x
        szz += z * z
        sxz += x * z
        sxr += x * r
        szr += z * r
        sr += r
    # solve [sxx sxz sx; sxz szz sz; sx sz n] [a b c] = [sxr szr sr], x^2+z^2 = a x + b z + c
    mat = [[sxx, sxz, sx, sxr], [sxz, szz, sz, szr], [sx, sz, n, sr]]
    for i in range(3):
        piv = mat[i][i]
        for j in range(4):
            mat[i][j] /= piv
        for k in range(3):
            if k != i:
                f = mat[k][i]
                for j in range(4):
                    mat[k][j] -= f * mat[i][j]
    a, b, c = mat[0][3], mat[1][3], mat[2][3]
    cx, cz = a / 2, b / 2
    return cx, cz, math.sqrt(c + cx * cx + cz * cz)


def cross_on_top(m, x, z, y0, y1, mat="iron"):
    """A cross on a dome: its post and arm."""
    m.box(mat, x - 0.12, x + 0.12, y0, y1, z - 0.12, z + 0.12)
    arm = y0 + (y1 - y0) * 0.65
    m.box(mat, x - 0.6, x + 0.6, arm - 0.12, arm + 0.12, z - 0.12, z + 0.12)


# =============================================================================
# Tbilisi TV Broadcasting Tower (1972; rights: stylised from published overall dimensions only)
# =============================================================================

TB_ID = "tbilisi-tv-tower"
TB_H = 274.5                                   # Wikidata (OSM's height the same)
TB_AXIS = (41.6957384, 44.7852549)             # the mast's axis: the centre of way 1218304162
TB_A = (41.6956364, 44.7849678)                # the lattice's triangle (way 1218304159): south-west corner
TB_B = (41.6958866, 44.7850147)                # north-west corner
TB_C = (41.6957339, 44.7852563)                # east corner, under the mast
TB_N1, TB_M, TB_S3 = (41.695942, 44.7849193), (41.6957779, 44.7848923), (41.6956163, 44.784866)   # the struts at 35 m
TB_FEET_N = [(41.6960589, 44.7846401), (41.6960999, 44.7846702)]   # way 1218304164's feet
TB_FEET_S = [(41.6955725, 44.7846142), (41.6955322, 44.7846246)]   # way 1218304163's feet
TB_HOUSES = [
    [(41.6957403, 44.7846003), (41.6956636, 44.7848873), (41.6955362, 44.7848262), (41.6956129, 44.7845392)],   # way 437940448
    [(41.6959359, 44.7848676), (41.69587, 44.7852064), (41.6957408, 44.7851613), (41.6958066, 44.7848225)],     # way 437940449
]
TB_STRAIGHT = 70.0                             # way 1218304159's height
TB_WEDGE = 155.0                               # way 1218304160's top
TB_DRUM = (137.0, 155.0, 9.6)                  # way 1021675581
TB_COLUMN = (154.5, 4.9)                       # way 1021675582: its top and radius
TB_MAST = (154.5, TB_H - 15.0, 2.15)           # way 1218304162: the mast and its pyramid of 15 m


def tbilisi_real(m):
    o = TB_AXIS

    def p(ll, y):
        x, z = real_xz(o, 0.0, ll[0], ll[1])
        return (x, y, z)

    def mid(a, b):
        return ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)

    for house in TB_HOUSES:
        pts = outline_xz(o, 0.0, house)
        outline_prism(m, "render_cream", pts, 0.0, 3.0, roof="concrete_dark")
        gable_quad(m, "roof_red", pts, 3.0, 2.0)
    # the lattice: straight to 70 m on its triangle, then the western legs leaning in to the eastern one
    low = [p(TB_A, 0.0), p(TB_B, 0.0), p(TB_C, 0.0)]
    mid70 = [p(TB_A, TB_STRAIGHT), p(TB_B, TB_STRAIGHT), p(TB_C, TB_STRAIGHT)]
    cx, _, cz = p(TB_C, 0.0)
    top = [(cx + (q[0] - cx) * 0.12, TB_DRUM[0], cz + (q[2] - cz) * 0.12) for q in mid70[:2]] + [(cx, TB_DRUM[0], cz)]
    tri_lattice(m, low, mid70, 7, leg=1.0, brace=0.35)
    tri_lattice(m, mid70, top, 7, leg=1.0, brace=0.35)
    for q in low:
        m.cbox("concrete", q[0], q[2], 4.0, 4.0, 0.0, 1.2)
    # the column on the eastern leg and the drum round it
    ring_lattice(m, cx, cz, 6, 0.0, TB_DRUM[0], TB_COLUMN[1], 14)
    m.frustum("paint_grey", 0.0, 0.0, TB_DRUM[2], TB_DRUM[2], TB_DRUM[0], TB_DRUM[1], seg=16)
    m.frustum("paint_white", 0.0, 0.0, TB_DRUM[2] + 0.1, TB_DRUM[2] + 0.1, TB_DRUM[0] + 6.0, TB_DRUM[0] + 9.0, seg=16)
    # the struts from the west: the feet to the struts' heads at 35 m, and on to the western legs at 70 m
    heads = [p(mid(TB_N1, TB_M), 35.0), p(TB_M, 35.0), p(mid(TB_M, TB_S3), 35.0)]
    for foot in TB_FEET_N:
        f = p(foot, 0.0)
        m.beam("steel", f, heads[0], 1.0)
        m.beam("steel", f, heads[1], 0.6)
        m.cbox("concrete", f[0], f[2], 3.0, 3.0, 0.0, 1.2)
    for foot in TB_FEET_S:
        f = p(foot, 0.0)
        m.beam("steel", f, heads[2], 1.0)
        m.beam("steel", f, heads[1], 0.6)
        m.cbox("concrete", f[0], f[2], 3.0, 3.0, 0.0, 1.2)
    m.beam("steel", heads[0], heads[1], 0.5)
    m.beam("steel", heads[1], heads[2], 0.5)
    m.beam("steel", heads[0], mid70[1], 1.0)
    m.beam("steel", heads[2], mid70[0], 1.0)
    m.beam("steel", heads[1], mid70[0], 0.5)
    m.beam("steel", heads[1], mid70[1], 0.5)
    # the mast in red and white bands, and its pyramid
    y0, y1, r = TB_MAST
    for k in range(7):
        ya, yb = y0 + (y1 - y0) * k / 7, y0 + (y1 - y0) * (k + 1) / 7
        m.frustum("red_paint" if k % 2 == 0 else "paint_white", 0.0, 0.0, r, r, ya, yb, seg=10)
    m.frustum("red_paint", 0.0, 0.0, r, 0.0, y1, TB_H, seg=10)
    beacon(TB_ID, m, 0.0, TB_H - 6.0, 0.0)
    for s in (-1, 1):
        beacon(TB_ID, m, s * (r + 0.5), y1 - 1.0, 0.0)
        beacon(TB_ID, m, s * (TB_DRUM[2] + 0.5), TB_DRUM[1] - 1.0, 0.0)
    for q in mid70:
        beacon(TB_ID, m, q[0], TB_STRAIGHT, q[2])


def tbilisi_build(m):
    tbilisi_real(m)
    finish(m, TB_ID)


TB_LAT2, TB_LON2 = origin_at(tbilisi_build, TB_ID, TB_AXIS[0], TB_AXIS[1], 0.0)


@landmark(
    TB_ID, "Tbilisi TV Broadcasting Tower",
    "Tbilisi's television tower on Mtatsminda, opened in 1972 and run by the Georgian Teleradio Center: a steel lattice 274.5 m "
    "high whose western legs lean in to the eastern one above 70 m, braced by struts from the west, with a drum at 137 m and a "
    "mast to the top. It carries digital television, FM radio and mobile networks." + RIGHTS_NOTE,
    "Tbilisi TV Broadcasting Tower",
    dict(latitude=TB_LAT2, longitude=TB_LON2, heading_deg=0.0, osm="way/437940450"),
    broadcast=dict(antenna_height_m=130.0, tv_range_km=50.0, tv_erp_kw=11.54, tv_channels=2, radio_range_km=40.0,
                   radio_stations=1),
    storeys=1, jobs=15, basement_levels=0, depth_m=2.0)
def tbilisi_tv_tower(m):
    tbilisi_build(m)


EXTRA[TB_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Svetitskhoveli Cathedral, Mtskheta
# =============================================================================

SV_ID = "svetitskhoveli-cathedral"
SV_HEADING = 271.3
SV_OUTLINE = [(41.8421428, 44.7213614), (41.8421483, 44.7210455), (41.8421542, 44.7207085), (41.8422253, 44.7207108),
              (41.8422271, 44.7206043), (41.8422806, 44.720606), (41.8423315, 44.7206076), (41.8423296, 44.7207179),
              (41.8424005, 44.7207202), (41.8423949, 44.7210409), (41.8423892, 44.7213691), (41.8422661, 44.7213653)]
SV_O = centroid(SV_OUTLINE)
SV_H = 49.0                                    # OSM (Wikidata has none)
SV_EAVES, SV_PORCH = 16.0, 8.0                 # estimates
SV_DRUM_R, SV_DRUM_TOP, SV_CONE_TOP = 5.0, 38.0, 47.0     # estimates


def svetitskhoveli_real(m):
    pts = outline_xz(SV_O, SV_HEADING, SV_OUTLINE)
    body = [pts[i] for i in (0, 1, 2, 8, 9, 10, 11)]
    porch = [pts[i] for i in (3, 4, 6, 7)]
    outline_prism(m, "render_cream", pts, 0.0, SV_PORCH, roof="slate")
    outline_prism(m, "render_cream", body, 0.0, SV_EAVES, roof="slate")
    xs, zs = [q[0] for q in body], [q[1] for q in body]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    # the crossing: in the middle of the body, at the side doors (estimate)
    zc = (pts[1][1] + pts[9][1]) / 2
    m.gable_roof("slate", x0, x1, z0, z1, SV_EAVES, 6.0, along="z")
    m.box("render_cream", x0, x1, SV_EAVES, SV_EAVES + 2.0, zc - 7.0, zc + 7.0)
    m.gable_roof("slate", x0, x1, zc - 7.0, zc + 7.0, SV_EAVES + 2.0, 6.5, along="x")
    pz = [q[1] for q in porch]
    px = [q[0] for q in porch]
    m.gable_roof("slate", min(px), max(px), min(pz), max(pz), SV_PORCH, 3.0, along="z")
    # the drum on its square base, with windows, the conical roof and the cross
    m.box("render_cream", -6.0, 6.0, SV_EAVES + 2.0, SV_EAVES + 9.0, zc - 6.0, zc + 6.0)
    m.frustum("render_cream", 0.0, zc, SV_DRUM_R, SV_DRUM_R, SV_EAVES + 9.0, SV_DRUM_TOP, seg=12)
    for k in range(12):
        a = 2 * math.pi * (k + 0.5) / 12
        wx, wz = (SV_DRUM_R + 0.02) * math.cos(a), zc + (SV_DRUM_R + 0.02) * math.sin(a)
        m.cbox("window", wx, wz, 0.7, 0.7, 29.0, 34.0)
    m.frustum("slate", 0.0, zc, SV_DRUM_R + 0.4, 0.0, SV_DRUM_TOP, SV_CONE_TOP, seg=12)
    cross_on_top(m, 0.0, zc, SV_CONE_TOP - 0.3, SV_H)
    # the west door and the windows along the nave
    front = max(pz)
    m.box("door", -1.5, 1.5, 0.0, 4.5, front, front + 0.08)
    for side in (x0, x1):
        for k in range(6):
            z = z0 + 6.0 + k * (z1 - z0 - 12.0) / 5
            m.box("window", side - 0.05, side + 0.05, 9.0, 12.5, z - 0.6, z + 0.6)


def svetitskhoveli_build(m):
    svetitskhoveli_real(m)
    finish(m, SV_ID)


SV_LAT2, SV_LON2 = origin_at(svetitskhoveli_build, SV_ID, SV_O[0], SV_O[1], SV_HEADING)


@landmark(
    SV_ID, "Svetitskhoveli Cathedral",
    "The Georgian Orthodox cathedral of Mtskheta, built in the early 11th century: a long church 54 m by 27 m with a porch on "
    "its west front, its roofs crossing under a tall drum and conical dome 49 m high.",
    "Svetitskhoveli Cathedral",
    dict(latitude=SV_LAT2, longitude=SV_LON2, heading_deg=SV_HEADING, osm="way/20593299"),
    storeys=1, jobs=15, basement_levels=0, depth_m=2.0)
def svetitskhoveli_cathedral(m):
    svetitskhoveli_build(m)


EXTRA[SV_ID] = attraction("landmark", 800, 40, False, hours=(8, 22))


# =============================================================================
# Maiden Tower, Baku (12th century)
# =============================================================================

MT_ID = "maiden-tower"
MT_OUTLINE = [(40.3661711, 49.8371213), (40.3661401, 49.8371165), (40.3661103, 49.8371288), (40.3660869, 49.8371559),
              (40.3660739, 49.8371932), (40.3660736, 49.8372341), (40.366086, 49.8372717), (40.3661179, 49.8373028),
              (40.3660854, 49.8374232), (40.3661118, 49.8374303), (40.3661696, 49.8373085), (40.3661968, 49.8372884),
              (40.3662153, 49.8372556), (40.3662222, 49.8372156), (40.366216, 49.8371755), (40.3661979, 49.8371421)]
MT_ARC = [0, 1, 2, 3, 4, 5, 6, 7, 10, 11, 12, 13, 14, 15]   # the round tower's nodes (7 and 10 are where the buttress meets it)
MT_BUTTRESS = [7, 8, 9, 10]
MT_O = centroid(MT_OUTLINE)
MT_H = 29.5                                    # Wikidata
MT_BUTTRESS_H = 27.0                           # estimate


def maiden_real(m):
    pts = outline_xz(MT_O, 0.0, MT_OUTLINE)
    cx, cz, r = circle_fit([pts[i] for i in MT_ARC])
    m.frustum("render_ochre", cx, cz, r, r, 0.0, MT_H - 1.2, seg=28)
    m.frustum("render_ochre", cx, cz, r + 0.25, r + 0.25, MT_H - 1.2, MT_H, seg=28)
    # the buttress: the outline's four nodes (its inner side a chord of the tower)
    poly_prism(m, "render_ochre", [pts[i] for i in MT_BUTTRESS], 0.0, MT_BUTTRESS_H)
    # stylised slit windows round the tower and a door on its west side
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        for y in (6.0, 13.0, 20.0):
            if k % 2 == (int(y) // 7) % 2:
                m.cbox("window", cx + (r + 0.02) * math.cos(a), cz + (r + 0.02) * math.sin(a), 0.5, 0.5, y, y + 2.2)
    m.box("door", cx - r - 0.08, cx - r + 0.4, 0.0, 3.2, cz - 1.0, cz + 1.0)


def maiden_build(m):
    maiden_real(m)
    finish(m, MT_ID)


MT_LAT2, MT_LON2 = origin_at(maiden_build, MT_ID, MT_O[0], MT_O[1], 0.0)


@landmark(
    MT_ID, "Maiden Tower",
    "The 12th-century tower of Baku's Old City: a round tower 29.5 m high and about 16.7 m across, with a long buttress "
    "on its east side.",
    "Maiden Tower",
    dict(latitude=MT_LAT2, longitude=MT_LON2, heading_deg=0.0, osm="way/299418016"),
    storeys=9, jobs=8, basement_levels=0, depth_m=2.0)
def maiden_tower(m):
    maiden_build(m)


EXTRA[MT_ID] = attraction("landmark", 300, 45, False)


# =============================================================================
# Etchmiadzin Cathedral, Vagharshapat
# =============================================================================

EC_ID = "etchmiadzin-cathedral"
EC_HEADING = 278.4
EC_OUTLINE = [(40.1617536, 44.2908929), (40.1618326, 44.290908), (40.1618481, 44.2907695), (40.1618817, 44.2907759),
              (40.1619153, 44.2907824), (40.1618997, 44.290921), (40.1619646, 44.2909335), (40.1619543, 44.2910257),
              (40.1619876, 44.291033), (40.1619969, 44.2910542), (40.1619979, 44.2910842), (40.1619887, 44.2911128),
              (40.1619749, 44.2911291), (40.1619431, 44.2911247), (40.1619115, 44.2914063), (40.1618316, 44.2913909),
              (40.1618292, 44.2914123), (40.1618211, 44.291423), (40.1618118, 44.2914264), (40.1618, 44.2914268),
              (40.1617862, 44.2914217), (40.161779, 44.2914136), (40.1617738, 44.2914016), (40.1617762, 44.2913803),
              (40.1617005, 44.2913657), (40.1617307, 44.2910969), (40.1616955, 44.2910907), (40.1616862, 44.2910699),
              (40.1616855, 44.2910394), (40.1616911, 44.291007), (40.1617073, 44.2909878), (40.1617425, 44.2909922)]
EC_O = centroid(EC_OUTLINE)
EC_H = 27.0                                    # Wikidata
EC_EAVES = 12.0                                # estimate
EC_DRUM_R, EC_DRUM = 4.2, (15.0, 22.5)         # estimates
EC_CONE_TOP = 26.0                             # estimate; the cross to the 27 m
EC_BELFRY_TOP = 25.0                           # estimate


def etchmiadzin_real(m):
    pts = outline_xz(EC_O, EC_HEADING, EC_OUTLINE)
    outline_prism(m, "render_grey", pts, 0.0, EC_EAVES, roof="slate")
    # the cross's body (the outline's corners 0, 6, 13 and 24 in OSM's order bound it) and the side apses' middle
    xs = [pts[i][0] for i in (0, 6, 13, 24)]
    zs = [pts[i][1] for i in (0, 6, 13, 24)]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    apses_z = (pts[29][1] + pts[10][1]) / 2
    m.gable_roof("slate", x0, x1, z0, z1, EC_EAVES, 3.5, along="z")
    m.gable_roof("slate", x0, x1, apses_z - 4.5, apses_z + 4.5, EC_EAVES, 4.0, along="x")
    # the central drum on its square base, its cone and the cross
    m.box("render_grey", -4.6, 4.6, EC_EAVES + 2.0, EC_DRUM[0], apses_z - 4.6, apses_z + 4.6)
    m.frustum("render_grey", 0.0, apses_z, EC_DRUM_R, EC_DRUM_R, EC_DRUM[0], EC_DRUM[1], seg=12)
    for k in range(12):
        a = 2 * math.pi * (k + 0.5) / 12
        m.cbox("window", (EC_DRUM_R + 0.02) * math.cos(a), apses_z + (EC_DRUM_R + 0.02) * math.sin(a), 0.5, 0.5, 17.5, 20.5)
    m.frustum("slate", 0.0, apses_z, EC_DRUM_R + 0.4, 0.0, EC_DRUM[1], EC_CONE_TOP, seg=12)
    cross_on_top(m, 0.0, apses_z, EC_CONE_TOP - 0.3, EC_H)
    # the belfry over the west projection (the outline's corners 1 to 5): a stage of open arches and a small rotunda
    wx = [pts[i][0] for i in (1, 2, 4, 5)]
    wz = [pts[i][1] for i in (1, 2, 4, 5)]
    bx0, bx1, bz0, bz1 = min(wx), max(wx), min(wz), max(wz)
    m.box("render_grey", bx0, bx1, EC_EAVES, 15.0, bz0, bz1)
    for x in (bx0 + 0.6, bx1 - 0.6):
        for z in (bz0 + 0.6, bz1 - 0.6):
            m.cbox("render_grey", x, z, 1.2, 1.2, 15.0, 20.0)
    m.box("render_grey", bx0, bx1, 20.0, 21.0, bz0, bz1)
    bcx, bcz = (bx0 + bx1) / 2, (bz0 + bz1) / 2
    m.frustum("render_grey", bcx, bcz, 2.4, 2.4, 21.0, 23.0, seg=8)
    m.frustum("slate", bcx, bcz, 2.7, 0.0, 23.0, EC_BELFRY_TOP - 0.8, seg=8)
    cross_on_top(m, bcx, bcz, EC_BELFRY_TOP - 1.0, EC_BELFRY_TOP)
    m.box("door", bcx - 1.2, bcx + 1.2, 0.0, 4.0, bz1, bz1 + 0.08)


def etchmiadzin_build(m):
    etchmiadzin_real(m)
    finish(m, EC_ID)


EC_LAT2, EC_LON2 = origin_at(etchmiadzin_build, EC_ID, EC_O[0], EC_O[1], EC_HEADING)


@landmark(
    EC_ID, "Etchmiadzin Cathedral",
    "The mother cathedral of the Armenian Apostolic Church in Vagharshapat, founded in the early 4th century: a cross-shaped "
    "church with apses on three sides and a central drum and conical dome 27 m high, with a belfry over its west "
    "entrance. Part of a World Heritage Site.",
    "Etchmiadzin Cathedral",
    dict(latitude=EC_LAT2, longitude=EC_LON2, heading_deg=EC_HEADING, osm="way/133909119"),
    storeys=1, jobs=15, basement_levels=0, depth_m=2.0)
def etchmiadzin_cathedral(m):
    etchmiadzin_build(m)


EXTRA[EC_ID] = attraction("landmark", 600, 40, False)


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
