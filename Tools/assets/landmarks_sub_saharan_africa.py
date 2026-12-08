#!/usr/bin/env python3
"""Generates the base game's landmarks of sub-Saharan Africa.

    python3 Tools/assets/landmarks_sub_saharan_africa.py [--list]

core.landmarks-sub-saharan-africa: unique landmarks that stand for real structures in South Africa, Mozambique, Angola, Mali,
Zambia and Zimbabwe, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a
map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the list (entries 235, 239, 240, 243, 248 and 252, issue #918). One pack for the region, one
generator, built as landmarks_north_europe.py is (its helpers are copied here, not imported: importing that generator would
build its whole pack); the models are original and stylised, true to the scale of the figures below, never traced from
drawings or photographs.

Figures and where they come from: OpenStreetMap (the API, read on 8 December 2026) for every position, heading and outline,
and Wikidata (SPARQL, read on 8 December 2026) for heights and lengths. A figure marked "Estimated" is in neither and is a
stylised guess; every structural detail (spans, storeys, towers' sections, domes, pinnacles) is stylised.

- Hillbrow Tower, Johannesburg (1971; rights: not recorded, less than 70 years old). Wikidata Q1563940: 269 m, a transmitter
  mast owned by Telkom, opened 1971. OSM: node 764557028 (man_made=tower, tower:type=communication, height 270: the shaft's
  axis and the origin) and way 62930800 (building "Hillbrow Tower", old_name "J. G. Strijdom Tower"): a block 25 by 23 m south
  of the axis and an arc 6.7 m from it on the north, taken for the shaft's radius at the foot. The model is 269 m (Wikidata;
  OSM says 270). Estimated: the base block's height (8 m), the shaft's taper (6.7 m to 4.6 m at 178 m), the head (drums from
  178 to 212 m, 11.5 m in radius), the upper shaft, the steel mast's sections and the antenna from 226 m to the top. No source
  gives its services or whether it is open to visitors: no [broadcast], [attraction] none. RIGHTS: designer not recorded and
  less than 70 years old; the model is a stylised mass from the published overall dimensions, not a replica; the owner must do
  the rights check before release.
- Ponte Maputo-Katembe, Maputo (2018; rights: not recorded, less than 70 years old). Wikidata Q19275941: a suspension road
  bridge over Maputo Bay, 3 041 m long, main span 680 m, towers 141 m, opened 10 November 2018. OSM: the two one-way trunk
  carriageways, ways 378386159 (southbound, 3 241 m tagged as bridge) and 529725302 (northbound, 3 057 m), both maxspeed 60, no
  lanes tag, 9.5 m apart (centre to centre) all the way across. The alignment is their middle line (3 061 m, from the north
  end of the northbound way, where both are on the bridge, to the south end): it leaves Maputo bearing 124 degrees, turns
  through 212 to 196 over the first 930 m, runs straight across the water at 196 and bends to 203 and back to 187 in Katembe.
  The water is crossed between chainage 1 186 m (the river polygon, way 249631749) and 1 814 m (the coastline, way 3985167); the
  main span is centred on that stretch (chainage 1 500 m), which puts the towers at 1 160 and 1 840 m (estimate: OSM maps no
  tower). Seven pieces join end to end (see "Bridges in pieces" below): four on the Maputo side (the curve), the suspension
  bridge from anchorage to anchorage (930 to 2 070 m: the side spans of 230 m are estimated) and two on the Katembe side.
  Estimated: the lanes (two each way: OSM gives none; the deck is core.expressway, two carriageways with a median, which
  matches the 9.5 m between the OSM lines), the deck's level (8 m above the sea at both ends, 50 m at the towers, 52 m at mid
  span), the deck's width (24 m), the girder (a concrete box on the approaches, piers about 50 m apart; a steel box on the
  suspension bridge), the towers' portal shape, the cables' sag and the anchorages (30 by 34 m). RIGHTS: designer not recorded
  and less than 70 years old; the model is a stylised mass from the published overall dimensions, not a replica; the owner must
  do the rights check before release.
- Estação Central dos Caminhos de Ferro de Maputo (1910). Wikidata Q2672929: opened 19 March 1910 (inception 1895), Beaux-Arts,
  2 floors above ground, on Praça dos Trabalhadores, a terminus. OSM way 248970809 (name:pt as the real name; building:levels
  1, heritage A): the outline, a front building about 76 m long along bearing 214 degrees with three pavilions projecting
  towards the square (bearing 124: the heading, +Z towards the square) and a wing 124 by 19 m running north-west along the
  platforms. The origin is the outline's centre as OSM gives it. Two storeys, as Wikidata gives (OSM says one). Estimated: the
  heights (10 m to the cornice, the end pavilions 13 m, the central pavilion 16 m), the wing's height (8 m); stylised: the
  central dome (to 25 m), the arcade and window bays, the parapet.
- Fortaleza de São Miguel, Luanda (Wikidata Q1408988: a fortress, home of the Museum of the Armed Forces). OSM: the site way
  1124468591 ("Fortaleza de São Miguel", 183 by 301 m: the osm reference), the outer castle wall way 432595645 (the same ring),
  the fortress building, relation 10755449 (an outer ring way 776638420 and an inner ring way 776638421 a few metres inside
  it), the central building, way 432595647 (relation 6431074, 30 by 25 m), and the barracks along the south wall, way 776638432.
  The rampart is drawn as the solid between the outer wall and the building's inner ring, with a parapet on the outer edge;
  the courtyard inside it is open. Heading 0 (north); drawn in real axes and mirrored. Estimated: the rampart's height (9 m),
  the parapet (1.4 m), the central building's (8 m, with a hipped roof) and the barracks' (6 m) heights, the gate. Open to
  visitors as a museum (Wikidata's occupant): [attraction] museum; its capacity and stay are estimates, no hours or ticket.
- Grande Mosquée de Djenné, Djenné (1907). Wikidata Q683632: 16 m high, 75 m long and 75 m wide, adobe, Sudano-Sahelian, with
  minarets; OSM relation 11916275 (height 10): the outline (way 437123394, 60 by 58 m, its sides bearing 1 and 91 degrees) with
  the courtyard (way 875171600, 23 by 48 m) in its west half. The front is the east (the qibla wall with its towers): heading 91.
  The model stands on a square plinth 75 m a side (Wikidata's length and width; the OSM outline is the building on it), its walls
  10 m above the ground (OSM's height), the towers of the east front 16 m (Wikidata's). Estimated: the plinth's height (3 m)
  and its place (centred on the outline), the towers' sections and their conical tops, the pinnacles along the parapets and the
  rows of palm-wood beams (toron) in the walls. OSM tags it as an attraction: [attraction] landmark, outdoor; capacity and stay
  estimated.
- Victoria Falls Bridge, Victoria Falls and Livingstone (Ralph Freeman, 1905). Wikidata Q317323: a steel deck arch road-rail
  bridge over the Zambezi on the Zambia-Zimbabwe border, 198 m long, one span, 128 m of clearance, opened 12 September 1905.
  OSM: the outline way 1425593384 (202.4 m long, 7.4 m wide), the trunk road way 22083857 (lanes 1, maxspeed 60, not one way) and
  the railway way 28293625 (gauge 1067, electrified no, main line), both straight, bearing 324.46 degrees from the Zimbabwe end
  to the Zambia end (the heading), 0.9 m apart in OSM (the railway west of the road). The model's railway runs on the west half
  of the deck and the road on the east half (stylised: OSM draws them almost together). The model's heights are above the river
  (the ground at its origin, the gorge's floor): the deck's underside at 128 m. Estimated: the arch's span (156.5 m) and
  springing height (38 m), the depth of the trussed ribs (10 m at the crown), the deck's girder (2 m), the end piers (drawn to
  the river; on a real map they are in the gorge's walls). The road is one lane for both directions (OSM lanes 1, not one way):
  the game has no single shared lane, so the deck declares one narrow lane each way (2.5 m). OSM marks a viewpoint on it:
  [attraction] landmark, outdoor; capacity and stay estimated.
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
SCRIPT = "landmarks_sub_saharan_africa.py"

PACK_ID = "core.landmarks-sub-saharan-africa"
PACK = dict(
    name="Landmarks of sub-Saharan Africa",
    description="Unique landmarks of South Africa, Mozambique, Angola, Mali, Zambia and Zimbabwe at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of sub-Saharan Africa, placed once per map, at their real place on real maps.",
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


def lamp(light_id, m, x, y, z, height=9.0):
    """A street lamp on a post: its head glows and gives a warm halo."""
    m.box("steel", x - 0.12, x + 0.12, y, y + height, z - 0.12, z + 0.12)
    m.box("light_warm", x - 0.35, x + 0.35, y + height, y + height + 0.35, z - 0.35, z + 0.35)
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y + height + 0.15, 2), round(z, 2) + 0.0))


def attraction(kind, capacity, stay, outdoor):
    return "\n".join(["[attraction]", f"kind = {quote(kind)}", 'points = "auto"', f"capacity = {capacity}",
                      f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""])


# ---- places on the globe ------------------------------------------------------------------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    e, n = offset(a, b)
    return math.hypot(e, n)


def real_xz(origin, heading, lat, lon):
    """A place's x (to the right) and z (forward along the heading) from origin (lat, lon), metres, real axes."""
    e, n = offset(origin, (lat, lon))
    h = math.radians(heading)
    return round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)


def outline_xz(origin, heading, latlons):
    """An OSM outline (lat, lon nodes, the closing one left out) in real axes about origin."""
    return [real_xz(origin, heading, la, lo) for la, lo in latlons]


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


def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees clockwise seen from above
    (+Z towards +X) about Y."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    pts = []
    for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)):
        pts.append((cx + u * c + v * s, cz - u * s + v * c))
    poly_prism(m, mat, pts, y0, y1)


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


def signed_area(pts):
    n = len(pts)
    return sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2


def ear_clip(pts):
    """Ear clipping of a simple polygon given counter-clockwise (x, z points; a polygon bridged to a hole may repeat points):
    triples of points. A point that coincides with a corner of the ear does not block it."""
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


def walls(m, mat, pts, y0, y1, outward=True):
    """The vertical faces of a closed outline (x, z), facing away from its inside (outward) or into it (a courtyard's)."""
    n = len(pts)
    sign = (1.0 if signed_area(pts) > 0 else -1.0) * (1.0 if outward else -1.0)
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)


def flat(m, mat, tris, y, up=True):
    for tri in tris:
        cx = sum(p[0] for p in tri) / 3
        cz = sum(p[1] for p in tri) / 3
        m.face(mat, [(p[0], y, p[1]) for p in tri], (cx, y - 1.0 if up else y + 1.0, cz))


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top."""
    walls(m, mat, pts, y0, y1)
    ccw = pts if signed_area(pts) > 0 else list(reversed(pts))
    flat(m, roof or mat, ear_clip(ccw), y1)


def ring_prism(m, mat, outer, inner, y0, y1, roof=None):
    """The solid between an outline and a hole inside it (a rampart round a courtyard), from y0 to y1."""
    walls(m, mat, outer, y0, y1)
    walls(m, mat, inner, y0, y1, outward=False)
    o = outer if signed_area(outer) > 0 else list(reversed(outer))
    h = inner if signed_area(inner) < 0 else list(reversed(inner))
    # Bridge the hole to the outline: the hole's point furthest along +x to the nearest outline point that sees it.
    j = max(range(len(h)), key=lambda i: (h[i][0], h[i][1]))
    hp = h[j]

    def crosses(a, b, c, d):
        def side(p, q, r):
            return (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])
        return side(a, b, c) * side(a, b, d) < -1e-9 and side(c, d, a) * side(c, d, b) < -1e-9

    edges = list(zip(o, o[1:] + o[:1])) + list(zip(h, h[1:] + h[:1]))
    best = None
    for i, op in enumerate(o):
        if any(crosses(hp, op, a, b) for a, b in edges):
            continue
        d = math.hypot(op[0] - hp[0], op[1] - hp[1])
        if best is None or d < best[0]:
            best = (d, i)
    i = best[1]
    poly = o[:i + 1] + h[j:] + h[:j + 1] + o[i:]
    flat(m, roof or mat, ear_clip(poly), y1)


# =============================================================================
# Hillbrow Tower, Johannesburg (1971; rights: stylised from published overall dimensions only)
# =============================================================================

HB_ID = "hillbrow-tower"
HB_H = 269.0                                  # Wikidata (OSM: 270)
HB_LAT, HB_LON = -26.1869911, 28.0492758      # node 764557028, the shaft's axis
HB_OUTLINE = [(-26.1869308, 28.0492845), (-26.1869418, 28.0493142), (-26.1869333, 28.0493923), (-26.1871121, 28.0494159),
              (-26.1871393, 28.0491672), (-26.1869605, 28.0491437), (-26.1869514, 28.0492269), (-26.1869348, 28.0492509)]
HB_R = 6.7                                    # the arc of way 62930800 round the axis


def hillbrow_real(m):
    base = outline_xz((HB_LAT, HB_LON), 0.0, HB_OUTLINE)
    outline_prism(m, "concrete_light", base, 0.0, 8.0, roof="concrete_dark")
    # the shaft, tapering, with the head's drums, the upper shaft and the steel mast
    m.frustum("concrete", 0, 0, HB_R, 4.6, 0.0, 178.0, seg=20)
    for y0, y1, r, mat in ((178.0, 184.0, 9.0, "concrete_light"), (184.0, 192.0, 11.5, "concrete"),
                           (192.0, 200.0, 11.5, "concrete_light"), (200.0, 206.0, 10.0, "concrete"),
                           (206.0, 212.0, 8.0, "concrete_light")):
        m.frustum(mat, 0, 0, r, r, y0, y1, seg=20)
    for y0, y1, r in ((185.0, 190.5, 11.55), (193.0, 198.5, 11.55), (201.0, 205.0, 10.05)):
        m.frustum("glass", 0, 0, r, r, y0, y1, seg=20)
    m.frustum("concrete", 0, 0, 4.4, 3.8, 212.0, 226.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 5.2, 5.2, 226.0, 227.0, seg=16)
    m.frustum("steel", 0, 0, 2.4, 1.6, 227.0, 250.0, seg=8)
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        m.beam("steel", (2.6 * math.cos(a), 227.0, 2.6 * math.sin(a)), (1.4 * math.cos(a), 250.0, 1.4 * math.sin(a)), 0.4)
    for k in range(6):
        y0 = 250.0 + k * (HB_H - 1.5 - 250.0) / 6
        y1 = 250.0 + (k + 1) * (HB_H - 1.5 - 250.0) / 6
        m.frustum("red_paint" if k % 2 == 0 else "paint_white", 0, 0, 0.9, 0.9, y0, y1, seg=8)
    m.frustum("steel", 0, 0, 0.3, 0.05, HB_H - 1.5, HB_H, seg=6)
    beacon(HB_ID, m, 0.0, HB_H - 1.5, 0.0)
    for y in (212.0, 250.0):
        beacon(HB_ID, m, 4.6 if y < 220 else 2.0, y, 0.0)
        beacon(HB_ID, m, -(4.6 if y < 220 else 2.0), y, 0.0)


def hillbrow_build(m):
    hillbrow_real(m)
    finish(m, HB_ID)


HB_LAT2, HB_LON2 = origin_at(hillbrow_build, HB_ID, HB_LAT, HB_LON, 0.0)


@landmark(
    HB_ID, "Hillbrow Tower",
    "Johannesburg's telecommunications tower in Hillbrow, opened in 1971 as the J. G. Strijdom Tower and owned by Telkom: a "
    "concrete shaft rising from a low block to a head of several drums and a steel mast, 269 m high." + RIGHTS_NOTE,
    "Hillbrow Tower",
    dict(latitude=HB_LAT2, longitude=HB_LON2, heading_deg=0.0, osm="node/764557028"),
    storeys=2, jobs=20, basement_levels=1, depth_m=8.0)
def hillbrow_tower(m):
    hillbrow_build(m)


EXTRA[HB_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Bridges in pieces: Ponte Maputo-Katembe
# =============================================================================
#
# As landmarks_north_europe.py's Oresund and Great Belt bridges: the bridge is cut into pieces that join end to end, each on
# its own tangent plane. The alignment is the middle line of the two OSM carriageways, a polyline with a chainage s in metres
# along it. A piece is the stretch [s0, s1]: its [location] is the middle of the chord between the stretch's ends (moved by the
# recentring shift), its heading the chord's bearing, +Z along the chord in the order of the chainage. Where the line bends
# inside the piece the model is drawn straight along the chord and sheared sideways, x -> x + f(z), f being the line's lateral
# distance from the chord: the deck, its lines, [clearance] and [lights] move with it. A piece is therefore asymmetric: drawn
# in real-world axes and mirrored for the game by finish(). The curve on the Maputo side turns 88 degrees in 600 m, so it is
# cut into pieces of 190 to 370 m, none turning more than 31 degrees (the deck narrows by cos 15 degrees at most at its ends).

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


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure):
    """One piece of a bridge: drawn about the chord's middle by build_real(m, scale), bent, mirrored and recentred. The
    chainage runs along the line; the chord is a little shorter where the line bends, so the piece is drawn with chainage
    scaled to the chord (scale = chord / stretch)."""
    mid, heading, length, table = align.frame(s0, s1)
    scale = length / (s1 - s0)
    f = lambda z: lerp_table(table, z)

    def full(m):
        build_real(m, scale)
        bend(m, f, pid)
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-(x + f(z)) - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at, scale)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck: (z, underside);
    decks: [(name, header lines, [(x, y, z) ...])]."""
    out = ["[clearance]"]
    sol = []
    for x, z, hx, hz, top in solids:
        gx, gz = at(x, z)
        sol.append((gx, gz, hx, hz, top))
    out.append(f"solids = {rows(sol)}")
    dk = []
    for z, y in deck:
        gx, gz = at(0.0, z)
        dk.append((gx, gz, y))
    out.append(f"deck = {rows(dk)}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        line = []
        for x, y, z in pts:
            gx, gz = at(x, z)
            line.append((gx, y, gz))
        out.append("line = " + rows(line))
        out.append("")
    return "\n".join(out)


# ---- Ponte Maputo-Katembe (2018): Maputo (north) to Katembe (south), 3 041 m ----------------------------------------
# The middle line of the OSM carriageways (ways 378386159 and 529725302), north to south.

KT_ID = "maputo-katembe-bridge"
KT_REAL = "Ponte Maputo-Katembe"
KT_PTS = [(-25.9605574, 32.5594122), (-25.9607809, 32.5597846), (-25.960951, 32.5600144), (-25.9611606, 32.5602611),
          (-25.961363, 32.5604611), (-25.9615585, 32.5606179), (-25.9617127, 32.5607234), (-25.9619135, 32.5608419),
          (-25.9621536, 32.560951), (-25.9623048, 32.5610151), (-25.9625872, 32.5610899), (-25.9628622, 32.5611288),
          (-25.9630805, 32.5611762), (-25.9634351, 32.5611806), (-25.9637231, 32.5611662), (-25.9639184, 32.5611239),
          (-25.9640777, 32.5610809), (-25.9642356, 32.5610241), (-25.9643716, 32.5609662), (-25.9645107, 32.5609039),
          (-25.9647022, 32.5607981), (-25.9648932, 32.5606875), (-25.9654728, 32.5602752), (-25.965653, 32.5601496),
          (-25.965884, 32.5599942), (-25.9661274, 32.559846), (-25.9663006, 32.5597566), (-25.9666438, 32.5595876),
          (-25.9668753, 32.559491), (-25.9670383, 32.5594281), (-25.967488, 32.5592654), (-25.9679217, 32.5591364),
          (-25.9694647, 32.5586347), (-25.9708722, 32.5581852), (-25.9728989, 32.5575313), (-25.9742803, 32.5570822),
          (-25.9753216, 32.5567407), (-25.976631, 32.556324), (-25.9769677, 32.5562172), (-25.9780797, 32.5558597),
          (-25.9786326, 32.5556686), (-25.9791992, 32.5554407), (-25.979773, 32.5551856), (-25.9806675, 32.5547963),
          (-25.9826647, 32.5538393), (-25.9828454, 32.5537596), (-25.9831685, 32.5536194), (-25.9835051, 32.5535019),
          (-25.9836769, 32.5534428), (-25.9839289, 32.5533611), (-25.9846649, 32.5531574), (-25.9851279, 32.5530585),
          (-25.986214, 32.5529061)]
KT_LINE = Alignment(KT_PTS)
KT_END = KT_LINE.length
KT_SHORE_N, KT_SHORE_S = 1186.0, 1814.0       # the line crosses the river polygon (way 249631749) and the coastline (way 3985167)
KT_MID = (KT_SHORE_N + KT_SHORE_S) / 2        # the main span's middle (estimate: centred on the water)
KT_MAIN = 680.0                               # Wikidata
KT_TOWERS = (KT_MID - KT_MAIN / 2, KT_MID + KT_MAIN / 2)
KT_SIDE = 230.0                               # tower to anchorage (estimate)
KT_A0, KT_A1 = KT_TOWERS[0] - KT_SIDE, KT_TOWERS[1] + KT_SIDE
KT_TOWER_H = 141.0                            # Wikidata
KT_ROAD = [(0.0, 8.0), (KT_TOWERS[0], 50.0), (KT_MID, 52.0), (KT_TOWERS[1], 50.0), (KT_END, 8.0)]   # estimates
KT_HALF = 12.0                                # deck 24 m wide (estimate)
KT_BOX = 3.2                                  # the approaches' box girder, road to soffit (estimate)
KT_STEEL = 3.0                                # the suspension bridge's steel box (estimate)
KT_LEG_X = 14.5                               # the towers' legs, outside the deck
KT_CUTS = [0.0, 190.0, 380.0, 560.0, KT_A0, KT_A1, 2560.0, KT_END]
KT_ROAD_DECK = ['network = "road"', 'preset = "core.expressway"', "lanes = [2, 2]", "lane_width_m = 3.5"]


def kt_road(t):
    return lerp_table(KT_ROAD, t)


def kt_steps(t0, t1, step):
    n = max(1, int(round((t1 - t0) / step)))
    return [t0 + (t1 - t0) * k / n for k in range(n + 1)]


def kt_deck_surface(m, ta, tb, tm, scale, girder, depth):
    """The road slab with its median barrier and parapets, and the girder under it, from chainage ta to tb."""
    za, zb = (ta - tm) * scale, (tb - tm) * scale
    ya, yb = kt_road(ta), kt_road(tb)
    deckbox(m, "asphalt", -KT_HALF, KT_HALF, za, ya - 0.6, ya, zb, yb - 0.6, yb)
    deckbox(m, "concrete_light", -0.4, 0.4, za, ya, ya + 0.9, zb, yb, yb + 0.9)
    for s in (-1, 1):
        x0, x1 = sorted((s * (KT_HALF - 0.4), s * KT_HALF))
        deckbox(m, "concrete_light", x0, x1, za, ya, ya + 1.1, zb, yb, yb + 1.1)
    w = 7.0 if girder == "concrete" else KT_HALF - 0.5
    deckbox(m, girder, -w, w, za, ya - depth, ya - 0.6, zb, yb - depth, yb - 0.6)


def kt_pier(m, t, tm, scale):
    z = (t - tm) * scale
    y1 = kt_road(t) - KT_BOX
    m.box("concrete", -4.5, 4.5, -6.0, y1 - 1.5, z - 1.4, z + 1.4)
    m.box("concrete_dark", -8.0, 8.0, y1 - 1.5, y1, z - 1.8, z + 1.8)


def kt_approach(pid, t0, t1, last):
    """A piece of the approach viaduct: the box girder on piers about 50 m apart (a pier at its start; the last piece also at
    its end, the abutment)."""
    piers = kt_steps(t0, t1, 50.0)

    def build(m, scale):
        tm = (t0 + t1) / 2
        cuts = kt_steps(t0, t1, 25.0)
        for ta, tb in zip(cuts, cuts[1:]):
            kt_deck_surface(m, ta, tb, tm, scale, "concrete", KT_BOX)
        for t in piers[:-1] + ([piers[-1]] if last else []):
            kt_pier(m, t, tm, scale)
        for t in piers[:-1]:
            tl = t + (piers[1] - piers[0]) / 2
            lamp(pid, m, 0.0, kt_road(tl) + 0.9, (tl - tm) * scale)
    return build, piers


def kt_cable(t):
    """The main cables' height at chainage t: a parabola over the main span, straight down to the anchorages over the side spans."""
    p0, p1 = KT_TOWERS
    saddle = KT_TOWER_H - 2.0
    if p0 <= t <= p1:
        u = (t - KT_MID) / (KT_MAIN / 2)
        low = kt_road(KT_MID) + 3.0
        return low + (saddle - low) * u * u
    if t < p0:
        u = (p0 - t) / (p0 - KT_A0 - 15.0)
        return saddle + (kt_road(KT_A0 + 15.0) + 4.0 - saddle) * min(u, 1.0)
    u = (t - p1) / (KT_A1 - 15.0 - p1)
    return saddle + (kt_road(KT_A1 - 15.0) + 4.0 - saddle) * min(u, 1.0)


def kt_suspension(m, scale):
    t0, t1 = KT_A0, KT_A1
    tm = (t0 + t1) / 2
    cuts = kt_steps(t0, t1, 40.0)
    for ta, tb in zip(cuts, cuts[1:]):
        kt_deck_surface(m, ta, tb, tm, scale, "paint_grey", KT_STEEL)
    # the main cables in two planes and the hangers every 20 m
    cx = KT_HALF + 0.8
    ts = sorted(set([KT_A0 + 15.0, KT_A1 - 15.0, KT_TOWERS[0], KT_TOWERS[1]]
                    + [KT_TOWERS[0] + KT_MAIN * k / 20 for k in range(1, 20)]))
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("steel", (s * cx, kt_cable(a), (a - tm) * scale), (s * cx, kt_cable(b), (b - tm) * scale), 0.45, 0.45, seg=5)
        t = KT_TOWERS[0] + 20.0
        while t < KT_TOWERS[1] - 10.0:
            m.beam("steel", (s * cx, kt_cable(t), (t - tm) * scale), (s * cx, kt_road(t) + 0.6, (t - tm) * scale), 0.16)
            t += 20.0
    # the towers: two legs leaning in, three cross beams; footings at the water
    for tp in KT_TOWERS:
        z = (tp - tm) * scale
        for s in (-1, 1):
            m.taper("concrete", 6.0, 4.0, -6.0, KT_TOWER_H, z - 4.0, z + 4.0, z - 2.6, z + 2.6, cx=s * (KT_LEG_X + 1.5), cx1=s * cx)
            beacon(KT_ID, m, s * cx, KT_TOWER_H - 1.0, z)
        for yb, h in ((kt_road(tp) - KT_STEEL - 4.0, 3.0), (100.0, 3.0), (KT_TOWER_H - 6.0, 5.0)):
            m.box("concrete", -cx, cx, yb, yb + h, z - 2.4, z + 2.4)
        m.box("concrete_dark", -KT_LEG_X - 7.0, KT_LEG_X + 7.0, -6.0, 3.0, z - 8.0, z + 8.0)
    # the anchorages at both ends of the side spans
    for ta, sign in ((t0, 1), (t1, -1)):
        zc = (ta + sign * 17.0 - tm) * scale
        m.box("concrete", -17.0, 17.0, -6.0, kt_road(ta) - 0.6, zc - 15.0, zc + 15.0)
        m.box("concrete_dark", -17.0, 17.0, kt_road(ta) - 0.6, kt_road(ta) + 1.4, zc - 15.0, zc + 15.0)
    t = KT_TOWERS[0] + 25.0
    while t < KT_TOWERS[1] - 20.0:
        lamp(KT_ID, m, 0.0, kt_road(t) + 0.9, (t - tm) * scale)
        t += 50.0


def kt_tables(t0, t1, piers, suspension, last):
    def tables(at, scale):
        tm = (t0 + t1) / 2
        if suspension:
            solids = []
            for tp in KT_TOWERS:
                for s in (-1, 1):
                    solids.append((s * (KT_LEG_X + 1.0), (tp - tm) * scale, 3.0, 4.0, KT_TOWER_H))
            for ta, sign in ((t0, 1), (t1, -1)):
                solids.append((0.0, (ta + sign * 17.0 - tm) * scale, 17.0, 15.0, kt_road(ta) + 1.4))
            ts = kt_steps(t0, t1, 40.0)
            depth = KT_STEEL
        else:
            stand = piers[:-1] + ([piers[-1]] if last else [])
            solids = [(0.0, (t - tm) * scale, 4.5, 1.4, kt_road(t) - KT_BOX) for t in stand]
            ts = piers if len(piers) > 2 else kt_steps(t0, t1, 25.0)
            depth = KT_BOX
        deck = [((t - tm) * scale, kt_road(t) - depth) for t in ts]
        line = [(0.0, kt_road(t), (t - tm) * scale) for t in kt_steps(t0, t1, 25.0)]
        return bridge_tables(at, solids, deck, KT_HALF, depth + 2.0, [("road", KT_ROAD_DECK, line)])
    return tables


KT_PIECES = [
    ("maputo-katembe-bridge-maputo-1", KT_CUTS[0], KT_CUTS[1]),
    ("maputo-katembe-bridge-maputo-2", KT_CUTS[1], KT_CUTS[2]),
    ("maputo-katembe-bridge-maputo-3", KT_CUTS[2], KT_CUTS[3]),
    ("maputo-katembe-bridge-maputo-4", KT_CUTS[3], KT_CUTS[4]),
    (KT_ID, KT_CUTS[4], KT_CUTS[5]),
    ("maputo-katembe-bridge-katembe-1", KT_CUTS[5], KT_CUTS[6]),
    ("maputo-katembe-bridge-katembe-2", KT_CUTS[6], KT_CUTS[7]),
]


def kt_register():
    names = {
        "maputo-katembe-bridge-maputo-1": "Maputo-Katembe Bridge, Maputo approach 1",
        "maputo-katembe-bridge-maputo-2": "Maputo-Katembe Bridge, Maputo approach 2",
        "maputo-katembe-bridge-maputo-3": "Maputo-Katembe Bridge, Maputo approach 3",
        "maputo-katembe-bridge-maputo-4": "Maputo-Katembe Bridge, Maputo approach 4",
        KT_ID: "Maputo-Katembe Bridge, suspension bridge",
        "maputo-katembe-bridge-katembe-1": "Maputo-Katembe Bridge, Katembe approach 1",
        "maputo-katembe-bridge-katembe-2": "Maputo-Katembe Bridge, Katembe approach 2",
    }
    for pid, t0, t1 in KT_PIECES:
        suspension = pid == KT_ID
        last = pid == KT_PIECES[-1][0]
        if suspension:
            build, piers = kt_suspension, []
            what = (f"the suspension bridge, {t1 - t0:.0f} m between its anchorages, with a main span of 680 m between two "
                    "towers 141 m high")
        else:
            build, piers = kt_approach(pid, t0, t1, last)
            what = f"an approach viaduct of {t1 - t0:.0f} m on piers about 50 m apart"
        register_piece(
            pid, names[pid],
            f"A stretch of the Maputo-Katembe Bridge over Maputo Bay, opened in 2018, 3 041 m in all (chainage {t0:.0f} to "
            f"{t1:.0f} m from the Maputo end): {what}. It carries the trunk road between Maputo and Katembe on two one-way "
            "carriageways. Joins its neighbours end to end." + RIGHTS_NOTE,
            KT_REAL, "way/378386159", KT_LINE, t0, t1, build, kt_tables(t0, t1, piers, suspension, last),
            dict(road_speed_kmh=60, datum="sea"))


kt_register()


# =============================================================================
# Estação Central dos Caminhos de Ferro de Maputo (1910)
# =============================================================================

ST_ID = "maputo-railway-station"
ST_LAT, ST_LON, ST_HEADING = -25.9708373, 32.5640784, 124.0
ST_OUTLINE = [(-25.9706435, 32.5645543), (-25.9708069, 32.5648249), (-25.9709138, 32.5647496), (-25.9708796, 32.5646992),
              (-25.9709904, 32.5646093), (-25.9710308, 32.5646699), (-25.9711557, 32.564581), (-25.9711119, 32.564515),
              (-25.9712473, 32.5644086), (-25.971282, 32.5644696), (-25.971373, 32.5643999), (-25.9711959, 32.5641305),
              (-25.9711319, 32.5641805), (-25.9711852, 32.5642733), (-25.9710856, 32.5643421), (-25.9704447, 32.5633318),
              (-25.9703015, 32.5634407), (-25.9709127, 32.5644795), (-25.9707812, 32.56457), (-25.9707253, 32.5644844)]
ST_EAVES = 10.0                        # two storeys (Wikidata) to the cornice (estimate)


def station_real(m):
    o = (ST_LAT, ST_LON)
    pts = outline_xz(o, ST_HEADING, ST_OUTLINE)
    # The wing along the platforms (the outline's corners 14 to 17) is lower: draw the whole outline at its height, then the
    # front building over it.
    outline_prism(m, "render_cream", pts, 0.0, 8.0, roof="concrete_dark")
    front = [p for i, p in enumerate(pts) if i not in (15, 16)]
    outline_prism(m, "render_cream", front, 0.0, ST_EAVES, roof="concrete_dark")
    # the cornice and parapet along the front building
    walls(m, "trim_white", front, ST_EAVES, ST_EAVES + 0.8)
    # windows of the two storeys along the recessed stretches of the front (corners 2-3... are the recesses' faces)
    for i0, i1 in ((3, 4), (7, 8)):
        (xa, za), (xb, zb) = pts[i0], pts[i1]
        x0, x1, zr = min(xa, xb), max(xa, xb), max(za, zb)
        for k in range(int((x1 - x0) // 4.0)):
            cx = x0 + 2.0 + 4.0 * k + ((x1 - x0) % 4.0) / 2
            m.box("window", cx - 0.8, cx + 0.8, 1.2, 4.2, zr, zr + 0.06)
            m.box("window", cx - 0.8, cx + 0.8, 6.0, 9.0, zr, zr + 0.06)
    # the three pavilions on the front (+z, towards the square): the outline's projecting bays (corners 1-2, 5-6 and
    # 9-10), taller than the rest (heights estimated)
    for (i0, i1, top) in ((1, 2, 13.0), (5, 6, 16.0), (9, 10, 13.0)):
        sel = pts[i0:i1 + 1]
        x0, x1 = min(p[0] for p in sel), max(p[0] for p in sel)
        z1 = max(p[1] for p in sel)
        m.box("render_cream", x0, x1, 0.0, top, z1 - 14.0, z1)
        m.box("trim_white", x0 - 0.3, x1 + 0.3, top, top + 0.8, z1 - 14.3, z1 + 0.3)
        for k in range(int((x1 - x0) // 4.0)):
            cx = x0 + 2.0 + 4.0 * k + ((x1 - x0) % 4.0) / 2
            m.box("window", cx - 0.8, cx + 0.8, 2.0, 5.0, z1, z1 + 0.06)
            m.box("window", cx - 0.8, cx + 0.8, 6.5, 9.5, z1, z1 + 0.06)
        if top == 16.0:
            cxm, czm = (x0 + x1) / 2, z1 - 7.0
            m.frustum("render_cream", cxm, czm, 5.5, 5.5, top + 0.8, top + 3.0, seg=16)
            m.ellipsoid("copper_green", cxm, top + 3.0, czm, 5.5, 5.5, 5.5, seg=16, rings=8)
            m.frustum("copper_green", cxm, czm, 0.8, 0.1, top + 8.0, top + 9.0, seg=8)
            m.box("door", cxm - 2.5, cxm + 2.5, 0.0, 6.0, z1, z1 + 0.08)


def station_build(m):
    station_real(m)
    finish(m, ST_ID)


ST_LAT2, ST_LON2 = origin_at(station_build, ST_ID, ST_LAT, ST_LON, ST_HEADING)


@landmark(
    ST_ID, "Maputo Railway Station",
    "Maputo's railway terminus on Praça dos Trabalhadores, opened in 1910 and run by Caminhos de Ferro de Moçambique: a "
    "Beaux-Arts building of two storeys with three pavilions on its front to the square and a long wing along the platforms. "
    "The Pretoria-Maputo, Goba and Limpopo railways end here; it is still in use.",
    "Estação Central dos Caminhos de Ferro de Maputo",
    dict(latitude=ST_LAT2, longitude=ST_LON2, heading_deg=ST_HEADING, osm="way/248970809"),
    storeys=2, jobs=60, basement_levels=0, depth_m=4.0)
def maputo_station(m):
    station_build(m)


EXTRA[ST_ID] = "\n".join(["[attraction]", "none = true", ""])


# =============================================================================
# Fortaleza de São Miguel, Luanda
# =============================================================================

FORT_ID = "fortaleza-de-sao-miguel"
FORT_LAT, FORT_LON = -8.8077552, 13.2232012    # node 7246710027 (tourism=attraction, the fortress's Wikidata id)
FORT_OUTER_WALL = [(-8.8092344, 13.2234004), (-8.8091947, 13.2236172), (-8.808726, 13.2238624), (-8.8083147, 13.2239302),
                   (-8.8081636, 13.2238246), (-8.8078622, 13.2238386), (-8.8075903, 13.2239136), (-8.807554, 13.2238613),
                   (-8.8074107, 13.2236606), (-8.8072734, 13.2237045), (-8.8072182, 13.2236575), (-8.8072083, 13.2233919),
                   (-8.8071685, 13.2233207), (-8.8070352, 13.2232024), (-8.8068726, 13.2231827), (-8.8068375, 13.2231654),
                   (-8.8066213, 13.2231845), (-8.8065951, 13.2231868), (-8.8065281, 13.2230068), (-8.8066018, 13.2228935),
                   (-8.8067456, 13.222843), (-8.8068029, 13.222781), (-8.8068175, 13.2227652), (-8.8068182, 13.2226696),
                   (-8.8068766, 13.222623), (-8.8068619, 13.2224507), (-8.8068923, 13.2223065), (-8.8069443, 13.2222646),
                   (-8.8070458, 13.2222633), (-8.807122, 13.2223309), (-8.8071848, 13.2224023), (-8.8073025, 13.2224873),
                   (-8.8075285, 13.2224932), (-8.8076486, 13.2225622), (-8.8077741, 13.2226179), (-8.8082834, 13.2227672),
                   (-8.8084979, 13.2227556), (-8.8087204, 13.2227748), (-8.8092351, 13.2231858)]
FORT_RING_IN = [(-8.807028, 13.2230442), (-8.8069053, 13.2227391), (-8.8069732, 13.222702), (-8.8069865, 13.222384),
                (-8.807268, 13.2226097), (-8.8075095, 13.2225903), (-8.8076728, 13.2227625), (-8.8083012, 13.2228973),
                (-8.8084152, 13.2228743), (-8.8086305, 13.2229068), (-8.8085611, 13.2231069), (-8.8084437, 13.2231118),
                (-8.8084546, 13.2236341), (-8.8085736, 13.2236364), (-8.8086489, 13.2238291), (-8.8084397, 13.2238487),
                (-8.8084193, 13.2238635), (-8.8083043, 13.2237774), (-8.8081598, 13.2236909), (-8.8078588, 13.2236895),
                (-8.8076392, 13.2238202), (-8.8075859, 13.2235449), (-8.8073861, 13.223417), (-8.807433, 13.2231451),
                (-8.8072824, 13.22293)]
FORT_HOUSE = [(-8.8075971, 13.2232965), (-8.8077025, 13.2230304), (-8.8079151, 13.2231166), (-8.8078097, 13.2233827)]
FORT_BARRACKS = [(-8.8083135, 13.223758), (-8.8084247, 13.2238349), (-8.8084213, 13.2236776), (-8.8083382, 13.2235566),
                 (-8.8083382, 13.2231655), (-8.8084221, 13.2230469), (-8.8084217, 13.2228986), (-8.8083168, 13.2229471),
                 (-8.8083159, 13.2230718), (-8.8082329, 13.223072), (-8.8082349, 13.2233291), (-8.8082351, 13.2233834),
                 (-8.8082347, 13.2236563), (-8.8083119, 13.223656)]
FORT_RAMPART = 9.0                              # estimate


def fort_real(m):
    o = (FORT_LAT, FORT_LON)
    outer = outline_xz(o, 0.0, FORT_OUTER_WALL)
    inner = outline_xz(o, 0.0, FORT_RING_IN)
    ring_prism(m, "render_ochre", outer, inner, 0.0, FORT_RAMPART, roof="gravel")
    # the parapet on the outer edge: a band of short wall pieces just inside it
    n = len(outer)
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        if length < 1.0:
            continue
        ang = math.degrees(math.atan2(xb - xa, zb - za))
        ux, uz = (xb - xa) / length, (zb - za) / length
        sign = 1.0 if signed_area(outer) > 0 else -1.0
        nx, nz = -uz * sign, ux * sign                 # towards the inside
        cx, cz = (xa + xb) / 2 + nx * 0.6, (za + zb) / 2 + nz * 0.6
        obox(m, "render_cream", cx, cz, 0.6, length / 2, ang, FORT_RAMPART, FORT_RAMPART + 1.4)
    # the central building (relation 6431074) with a hipped roof, and the barracks along the south wall
    house = outline_xz(o, 0.0, FORT_HOUSE)
    outline_prism(m, "whitewash", house, 0.0, 8.0)
    cx = sum(p[0] for p in house) / 4
    cz = sum(p[1] for p in house) / 4
    top = [(cx + (x - cx) * 0.35, cz + (z - cz) * 0.35) for x, z in house]
    m.solid("terracotta", [(x, 8.0, z) for x, z in house] + [(x, 12.0, z) for x, z in top],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    barracks = outline_xz(o, 0.0, FORT_BARRACKS)
    outline_prism(m, "whitewash", barracks, 0.0, 6.0, roof="terracotta")
    # the gate: a passage through the north rampart, marked by a portal on its face (stylised)
    gx, gz = max(outer, key=lambda p: p[1])
    m.box("render_cream", gx - 4.0, gx + 4.0, 0.0, FORT_RAMPART + 2.5, gz - 1.0, gz + 0.6)
    m.box("door", gx - 2.0, gx + 2.0, 0.0, 4.5, gz + 0.6, gz + 0.7)


def fort_build(m):
    fort_real(m)
    finish(m, FORT_ID)


FORT_LAT2, FORT_LON2 = origin_at(fort_build, FORT_ID, FORT_LAT, FORT_LON, 0.0)


@landmark(
    FORT_ID, "Fortress of São Miguel",
    "Luanda's Portuguese fortress: a ring of bastioned ramparts round a courtyard, with a central building and barracks "
    "inside. It houses the Museum of the Armed Forces.",
    "Fortaleza de São Miguel",
    dict(latitude=FORT_LAT2, longitude=FORT_LON2, heading_deg=0.0, osm="way/1124468591"),
    storeys=1, jobs=25, basement_levels=0, depth_m=4.0)
def fortaleza_de_sao_miguel(m):
    fort_build(m)


EXTRA[FORT_ID] = attraction("museum", 600, 75, True)


# =============================================================================
# Grande Mosquée de Djenné (1907)
# =============================================================================

DJ_ID = "great-mosque-of-djenne"
DJ_LAT, DJ_LON, DJ_HEADING = 13.9050989, -4.5554401, 91.0     # relation 11916275; the east front
DJ_OUTER = [(13.9048745, -4.5554284), (13.9048714, -4.5552427), (13.9049543, -4.5552412), (13.9049537, -4.5552034),
            (13.9050112, -4.5552024), (13.9050116, -4.5552269), (13.9050824, -4.5552256), (13.9050818, -4.55519),
            (13.9051356, -4.5551891), (13.905136, -4.5552106), (13.9052131, -4.5552093), (13.9052122, -4.5551605),
            (13.9052635, -4.5551596), (13.9052645, -4.5552152), (13.9053333, -4.5552139), (13.9053348, -4.5553053),
            (13.905352, -4.555305), (13.9053526, -4.5553435), (13.9053317, -4.5553438), (13.9053326, -4.5553994),
            (13.9053619, -4.5553989), (13.9053627, -4.555442), (13.9053308, -4.5554426), (13.9053354, -4.5557118),
            (13.9048399, -4.5557206), (13.904835, -4.5554291)]
DJ_COURT = [(13.9053062, -4.5556769), (13.9052981, -4.5554649), (13.9048689, -4.5554823), (13.904877, -4.5556943)]
DJ_PLINTH, DJ_HALF = 3.0, 37.5           # the plinth's height (estimate); 75 m a side (Wikidata)
DJ_WALL, DJ_H = 10.0, 16.0               # OSM height; Wikidata height


def djenne_real(m):
    o = (DJ_LAT, DJ_LON)
    outer = outline_xz(o, DJ_HEADING, DJ_OUTER)
    court = outline_xz(o, DJ_HEADING, DJ_COURT)
    xs, zs = [p[0] for p in outer], [p[1] for p in outer]
    mx, mz = (min(xs) + max(xs)) / 2, (min(zs) + max(zs)) / 2
    m.box("render_ochre", mx - DJ_HALF, mx + DJ_HALF, 0.0, DJ_PLINTH, mz - DJ_HALF, mz + DJ_HALF)
    ring_prism(m, "render_ochre", outer, court, DJ_PLINTH, DJ_WALL, roof="render_ochre")
    # the pinnacles along the outer parapet, every 3 m
    n = len(outer)
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        for k in range(int(length // 3.0)):
            f = (k + 0.5) / max(1, int(length // 3.0))
            px, pz = xa + (xb - xa) * f, za + (zb - za) * f
            m.frustum("render_ochre", px, pz, 0.45, 0.15, DJ_WALL, DJ_WALL + 1.6, seg=4)
    # the three towers of the east front (+z): the outline's projections, rising to 16 m with conical tops
    towers = []
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        if za > max(zs) - 5.0 and zb > max(zs) - 5.0 and abs(xb - xa) > 3.0:
            towers.append(((xa + xb) / 2, max(za, zb), abs(xb - xa)))
    for x, z, w in towers:
        m.taper("render_ochre", w + 1.0, w * 0.6, DJ_PLINTH, DJ_H - 2.5, z - 7.0, z, z - 6.0, z - 1.2, cx=x)
        m.frustum("render_ochre", x, z - 3.6, w * 0.3, 0.1, DJ_H - 2.5, DJ_H, seg=6)
        m.frustum("paint_white", x, z - 3.6, 0.12, 0.1, DJ_H - 0.2, DJ_H, seg=4)
        for y in (6.0, 9.0, 12.0):                     # toron: palm-wood beams through the tower's walls
            for dx in (-w * 0.3, 0.0, w * 0.3):
                m.box("timber", x + dx - 0.1, x + dx + 0.1, y - 0.1, y + 0.1, z - 0.2, z + 0.8)
    # toron along the long walls
    for i in range(n):
        (xa, za), (xb, zb) = outer[i], outer[(i + 1) % n]
        length = math.hypot(xb - xa, zb - za)
        if length < 10.0:
            continue
        ux, uz = (xb - xa) / length, (zb - za) / length
        sign = 1.0 if signed_area(outer) > 0 else -1.0
        nx, nz = uz * sign, -ux * sign
        for k in range(int(length // 4.0)):
            f = (k + 0.5) / int(length // 4.0)
            px, pz = xa + (xb - xa) * f, za + (zb - za) * f
            m.beam("timber", (px - nx * 0.2, 7.0, pz - nz * 0.2), (px + nx * 0.8, 7.0, pz + nz * 0.8), 0.2)


def djenne_build(m):
    djenne_real(m)
    finish(m, DJ_ID)


DJ_LAT2, DJ_LON2 = origin_at(djenne_build, DJ_ID, DJ_LAT, DJ_LON, DJ_HEADING)


@landmark(
    DJ_ID, "Great Mosque of Djenné",
    "The mosque of Djenné in Mali, built of adobe in 1906 and 1907 in the Sudano-Sahelian style, 75 m long and wide: its prayer "
    "hall and courtyard stand behind an east front of three tower-like minarets 16 m high, the walls bristling with palm-wood "
    "beams and crowned with pinnacles. Part of the Old Towns of Djenné World Heritage Site.",
    "Grande Mosquée de Djenné",
    dict(latitude=DJ_LAT2, longitude=DJ_LON2, heading_deg=DJ_HEADING, osm="relation/11916275"),
    storeys=1, jobs=10, basement_levels=0, depth_m=2.0)
def great_mosque_of_djenne(m):
    djenne_build(m)


EXTRA[DJ_ID] = attraction("landmark", 1500, 45, True)


# =============================================================================
# Victoria Falls Bridge (Ralph Freeman, 1905)
# =============================================================================

VF_ID = "victoria-falls-bridge"
VF_A, VF_B = (-17.9290267, 25.8577111), (-17.9275457, 25.8565992)     # the road's ends (way 22083857), Zimbabwe to Zambia
VF_HEADING = 324.46
VF_OUTLINE = [(-17.9275659, 25.8565695), (-17.9275507, 25.8565919), (-17.9275457, 25.8565992), (-17.9275286, 25.8566244),
              (-17.9290108, 25.8577345), (-17.9290267, 25.8577111), (-17.9290312, 25.8577044), (-17.9290481, 25.8576796)]
VF_CLEAR = 128.0                       # Wikidata: the deck's underside over the river
VF_GIRDER = 2.0                        # estimate
VF_ROAD = VF_CLEAR + VF_GIRDER
VF_SPAN = 156.5                        # the arch's span (estimate)
VF_SPRING = 38.0                       # the springings' height above the river (estimate)
VF_CROWN = VF_CLEAR - 10.0             # the ribs' lower chord at the crown (estimate)


def vf_frame():
    lat, lon = (VF_A[0] + VF_B[0]) / 2, (VF_A[1] + VF_B[1]) / 2
    pts = outline_xz((lat, lon), VF_HEADING, VF_OUTLINE)
    xs, zs = [p[0] for p in pts], [p[1] for p in pts]
    return (lat, lon), (min(xs) + max(xs)) / 2, (max(xs) - min(xs)) / 2, (max(zs) - min(zs)) / 2


VF_ORIGIN, VF_XC, VF_HALF, VF_HALF_LEN = vf_frame()
VF_RAIL_X = VF_XC - VF_HALF / 2          # the railway on the west half (OSM: 0.9 m west of the road)
VF_ROAD_X = VF_XC + VF_HALF / 2


def vf_arch(z):
    """The ribs' lower chord: a parabola from the springings to the crown."""
    u = z / (VF_SPAN / 2)
    return VF_CROWN - (VF_CROWN - VF_SPRING) * u * u


def vf_real(m):
    half, L = VF_HALF, VF_HALF_LEN
    xc = VF_XC
    # the deck: the girder, the ballast of the track, the road, the parapets
    m.box("paint_grey", xc - half, xc + half, VF_CLEAR, VF_ROAD - 0.3, -L, L)
    m.box("gravel", xc - half + 0.2, xc - 0.1, VF_ROAD - 0.3, VF_ROAD, -L, L)
    m.box("asphalt", xc - 0.1, xc + half - 0.2, VF_ROAD - 0.3, VF_ROAD, -L, L)
    for r in (-1, 1):
        x = VF_RAIL_X + r * 1.067 / 2
        m.box("steel", x - 0.05, x + 0.05, VF_ROAD, VF_ROAD + 0.15, -L, L)
    for s in (-1, 1):
        x0, x1 = sorted((xc + s * (half - 0.2), xc + s * half))
        m.box("paint_grey", x0, x1, VF_ROAD, VF_ROAD + 1.2, -L, L)
    # the arch: two trussed ribs, the lower chord a parabola, the upper chord under the deck, verticals and diagonals
    ribs = (xc - half + 0.6, xc + half - 0.6)
    n = 16
    zs = [-VF_SPAN / 2 + VF_SPAN * k / n for k in range(n + 1)]
    top = VF_CLEAR - 0.5
    for x in ribs:
        for za, zb in zip(zs, zs[1:]):
            m.beam("paint_grey", (x, vf_arch(za), za), (x, vf_arch(zb), zb), 1.4)       # the lower chord
            m.beam("paint_grey", (x, top, za), (x, top, zb), 1.0)                       # the upper chord, under the deck
            lo, hi = (za, zb) if za < 0 else (zb, za)                                   # diagonals rising towards the crown
            m.beam("paint_grey", (x, vf_arch(lo), lo), (x, top, hi), 0.6)
        for z in zs:
            m.beam("paint_grey", (x, vf_arch(z), z), (x, top, z), 0.7)                  # the verticals
    for z in zs:
        m.beam("paint_grey", (ribs[0], vf_arch(z), z), (ribs[1], vf_arch(z), z), 0.5)
    # the springings on the gorge's walls and the end piers (drawn down to the river: on a real map they stand in the rock),
    # and the abutments at the deck's ends
    for s in (-1, 1):
        z = s * VF_SPAN / 2
        m.box("concrete_dark", xc - half - 2.0, xc + half + 2.0, 0.0, VF_SPRING, z - 6.0, z + 6.0)
        zp = s * (VF_SPAN / 2 + (L - VF_SPAN / 2) / 2)
        for x in ribs:
            m.box("paint_grey", x - 0.6, x + 0.6, VF_SPRING, top, zp - 0.6, zp + 0.6)
            m.beam("paint_grey", (x, VF_SPRING, z), (x, top, zp), 0.5)
        m.box("concrete_dark", xc - half - 1.0, xc + half + 1.0, 0.0, VF_SPRING, zp - 3.0, zp + 3.0)
        z0, z1 = sorted((s * L, s * (L - 4.0)))
        m.box("concrete", xc - half - 1.0, xc + half + 1.0, 0.0, VF_CLEAR, z0, z1)


def vf_build(m):
    vf_real(m)
    finish(m, VF_ID)


VF_LAT2, VF_LON2 = origin_at(vf_build, VF_ID, VF_ORIGIN[0], VF_ORIGIN[1], VF_HEADING)


@landmark(
    VF_ID, "Victoria Falls Bridge",
    "The steel arch bridge over the Zambezi's gorge below the Victoria Falls, on the border between Zimbabwe and Zambia, opened in "
    "1905 (Ralph Freeman): 198 m long, a single arch with its deck 128 m above the river, carrying the railway between the two "
    "countries (1067 mm gauge, not electrified) and one lane of road for both directions, with a viewpoint.",
    "Victoria Falls Bridge",
    dict(latitude=VF_LAT2, longitude=VF_LON2, heading_deg=VF_HEADING, osm="way/1425593384"),
    structure=dict(road_speed_kmh=60),
    storeys=1, jobs=0, basement_levels=0, depth_m=4.0)
def victoria_falls_bridge(m):
    vf_build(m)


def vf_tables():
    sx, sz = SHIFTS[VF_ID]

    def at(x, z):
        return (-x - sx + 0.0, z - sz)

    L = VF_HALF_LEN
    solids = []
    for s in (-1, 1):
        gx, gz = at(VF_XC, s * VF_SPAN / 2)
        solids.append((gx, gz, VF_HALF + 2.0, 6.0, VF_SPRING))
        zp = s * (VF_SPAN / 2 + (L - VF_SPAN / 2) / 2)
        gx, gz = at(VF_XC, zp)
        solids.append((gx, gz, VF_HALF + 1.0, 3.0, VF_CLEAR - 0.5))
    deck = [(at(VF_XC, z)[1], VF_CLEAR) for z in (-L, 0.0, L)]
    gx0, _ = at(VF_XC, 0.0)
    rail = [(at(VF_RAIL_X, z)[0], VF_ROAD + 0.15, at(VF_RAIL_X, z)[1]) for z in (-L, L)]
    road = [(at(VF_ROAD_X, z)[0], VF_ROAD, at(VF_ROAD_X, z)[1]) for z in (-L, L)]
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(VF_HALF)}",
        f"deck_x = {num(gx0)}",
        f"deck_depth_m = {num(VF_ROAD - VF_CLEAR + 1.2)}",
        "",
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "none"',
        "gauge_mm = 1067",
        f"line = {rows(rail)}",
        "",
        "[deck-road]",
        'network = "road"',
        'preset = "core.trunk-road"',
        "lanes = [1, 1]",
        "lane_width_m = 2.5",
        f"line = {rows(road)}",
        "",
        attraction("landmark", 800, 30, True),
    ])


EXTRA[VF_ID] = vf_tables()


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
