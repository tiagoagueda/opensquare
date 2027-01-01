"""Three of Portugal's best-known monuments for core.landmarks-portugal (#897, docs/LANDMARKS.md nos. 51, 67, 68, 105).

Part of Tools/assets/landmarks_portugal.py, which calls register() with its own globals (the landmark
decorator, Mesh, to_game_axes, edge_box and the other helpers), so these models are written into the same pack
by the same run:

    python3 Tools/assets/landmarks_portugal.py [--list]

Method, as for the first ten landmarks of that pack: each building's plan is its OpenStreetMap outline, found
with Nominatim (the OSM ids below), cut into the model's own axes; heights are the figures found or, where no
source gives one, estimates read off photographs and marked "estimate" here. Every asset is drawn in real-world
axes (+Z is the front, which faces `heading_deg` clockwise from north; +X is a right angle clockwise from it,
the right-hand side of someone inside looking out of the front) and mirrored for the game, which negates glTF's
X, by to_game_axes, exactly as Belém Tower is. All stand on y = 0, their ground (no datum = "sea": none of them
is a bridge or a tower on the water). Stylised, original low-poly; no real drawings were copied.

- Mosteiro dos Jerónimos: a site of three buildings since #1682, in landmarks_pt_jeronimos.py with its own sources.
- Castelo de São Jorge (OSM way 83388539, Lisbon): the whole walled compound, 136 x 264 m on its axis. Its plan
  is OSM's: way 83388539 (the castle's wall, a broken line: its west and south course is the enclosure's wall,
  closed on the citadel's outline), way 1382432568 (the castle proper, the citadel, 80 x 78 m, at the north end)
  and way 168984058 (the museum of the Paço dos Condes de Santiago, 110 x 24 m, along the west wall). The origin
  and axis come from the enclosure's bounding box on the 185 degree axis (the main gate on the south tip, so
  the front faces south, to the Tagus). Figures: eleven towers on the citadel (the castle's own count; ten in
  the English Wikipedia article), the keep (Torre de Menagem) the tallest; 5.4 km, 77 towers for the whole
  Cerca Fernandina (Wikipedia), which is not drawn. Estimates: every height (enclosure wall 8.5 m, citadel wall
  11 m, towers 13 to 24 m), the towers' places (the corners of the outline that turn sharply; which one is the
  keep and the place of the gate on the south tip are not verified), the Praça de Armas (the open ground inside
  the main gate, with the statue of Afonso Henriques, whose place is not verified) and the buildings inside.
  The hill is the map's own terrain, so the model stands on the ground.
- Palácio Nacional da Pena (OSM way 612095421, Sintra): 116 x 59 m on the OSM outline with its irregular plan
  conditioned by the old chapel and the rock (Wikipedia); two storeys of grey stone on the rock, a yellow
  block with the clock tower (completed 1843), the red tower with its dome, the chapel in the north wing and the
  Arches Yard opposite it (Parques de Sintra, Wikipedia), the Queen's Terrace and the circuit of walls round the
  palace. The yellow, red and grey are the palace's and are stylised, as the task asks. The positions of the
  rooms in the outline are not given by any source found, so the layout is read from the plan and
  from photographs. Its orientation, 105 degrees (+X along the outline's long axis, +Z to the east-south-east), was
  rechecked against the outline on 8 December 2026: the outline's smallest enclosing rectangle is 116.5 by 59.4 m with
  its long sides bearing 15.2 and 195.2 degrees, so the 105 is within 0.2 degrees of it, and the plan below is the
  outline itself in that frame. Every height is an estimate. The wall circuit is the outline scaled out by a third; the
  Moorish gate and the Triton gateway are not drawn separately.
- Praça de Touros do Campo Pequeno (OSM relation 8872281, Lisbon; neo-Mudéjar, António José Dias da Silva, 1892;
  6 848 seats, Wikipedia): the red-brick round, its outline 79 m across the main ring and 104 x 108 m with the four
  pavilions that project from it (OSM), each with a domed round tower; the ring's wall and the arena's ring of
  seats, the roof's retractable cover not drawn. The front is the west side, towards the Avenida da República
  (OSM way 391115724 runs 130 m to the west); that this is the main door is not verified, the plan being near
  four-fold. The arena's diameter (46 m), the heights (a 22 m wall, 32 m to the domes) and the ring of
  seats are estimates; the number of arches is stylised.
"""

import math

# The materials: lowpoly.MATERIALS names only.
STONE = "render_cream"         # lioz and the pale limestone
STONE_LIGHT = "concrete_light"
STONE_DARK = "concrete"


# -----------------------------------------------------------------------------
# Helpers
# -----------------------------------------------------------------------------

def wbox(m, mat, ax, a0, a1, y0, y1, d0, d1):
    """A box: a0..a1 along axis `ax` ("x" or "z"), d0..d1 across it, y0..y1 up."""
    if ax == "x":
        m.box(mat, min(a0, a1), max(a0, a1), y0, y1, min(d0, d1), max(d0, d1))
    else:
        m.box(mat, min(d0, d1), max(d0, d1), y0, y1, min(a0, a1), max(a0, a1))


def row(m, mat, ax, a_from, step, count, width, y0, y1, d0, d1):
    """`count` boxes `width` wide, `step` apart from a_from (their first centre), along ax, across d0..d1."""
    for k in range(count):
        c = a_from + k * step
        wbox(m, mat, ax, c - width / 2, c + width / 2, y0, y1, d0, d1)


def wedge_roof(m, mat, x0, x1, y, rise, z0, z1):
    """A triangular prism, ridge along Z at the middle of x0..x1: a gable end for a portal or a pediment."""
    xm = (x0 + x1) / 2
    m.solid(mat, [(x0, y, z0), (x1, y, z0), (xm, y + rise, z0), (x0, y, z1), (x1, y, z1), (xm, y + rise, z1)],
            [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])


def pinnacle(m, mat, cx, cz, y0, y1, w, tip):
    """A square shaft with a pyramid on it: a pinnacle."""
    m.cbox(mat, cx, cz, w, w, y0, y1)
    m.pyramid_roof(mat, cx - w * 0.6, cx + w * 0.6, cz - w * 0.6, cz + w * 0.6, y1, tip)


def triangulate(pts):
    """Ear clipping of a simple polygon (x, z points): triples of indices, counter-clockwise."""
    n = len(pts)
    order = list(range(n))
    if sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) < 0:
        order.reverse()

    def cross(a, b, c):
        return (pts[b][0] - pts[a][0]) * (pts[c][1] - pts[a][1]) - (pts[b][1] - pts[a][1]) * (pts[c][0] - pts[a][0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = order[k - 1], order[k], order[(k + 1) % len(order)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(i not in (a, b, c) and cross(a, b, i) >= 0 and cross(b, c, i) >= 0 and cross(c, a, i) >= 0 for i in order):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            break
    if len(order) == 3:
        tris.append(tuple(order))
    return tris


def prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points) extruded from y0 to y1; its top (the `roof` material, else `mat`) by ear clipping."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        if dx == 0 and dz == 0:
            continue
        mx, mz = (p[0] + q[0]) / 2, (p[1] + q[1]) / 2
        length = math.hypot(dx, dz)
        # the left normal of a counter-clockwise polygon points inwards: the centre the face turns away from
        centre = (mx + sign * -dz / length, (y0 + y1) / 2, mz + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)
    for a, b, c in triangulate(pts):
        cx = (pts[a][0] + pts[b][0] + pts[c][0]) / 3
        cz = (pts[a][1] + pts[b][1] + pts[c][1]) / 3
        m.face(roof or mat, [(pts[k][0], y1, pts[k][1]) for k in (a, b, c)], (cx, y1 - 1.0, cz))


def annulus(m, mat, cx, cz, r0, r1, y0, y1, seg=24, rot=0.0):
    """A round wall: outer radius r1, inner r0, from y0 to y1 (sides and top)."""
    def p(r, i, y):
        a = rot + 2 * math.pi * i / seg
        return (cx + r * math.cos(a), y, cz + r * math.sin(a))

    for i in range(seg):
        j = i + 1
        m.face(mat, [p(r1, i, y0), p(r1, j, y0), p(r1, j, y1), p(r1, i, y1)], (cx, (y0 + y1) / 2, cz))
        m.face(mat, [p(r0, i, y0), p(r0, j, y0), p(r0, j, y1), p(r0, i, y1)], (cx + 2 * (p(r0, i, 0)[0] - cx) , (y0 + y1) / 2, cz + 2 * (p(r0, i, 0)[2] - cz)))
        m.face(mat, [p(r0, i, y1), p(r1, i, y1), p(r1, j, y1), p(r0, j, y1)], (cx, y1 - 1.0, cz))


def dome(m, mat, cx, cz, y, r, rise, seg=8, rings=3):
    """A dome: a half ellipsoid standing on y."""
    m.ellipsoid(mat, cx, y, cz, r, rise, r, seg=seg, rings=rings * 2)


def bulb(m, mat, cx, cz, y0, r, h, tip_mat=None, seg=8):
    """An onion dome: a swelling then a cone, with a small finial."""
    m.frustum(mat, cx, cz, r * 0.8, r, y0, y0 + h * 0.25, seg=seg)
    m.frustum(mat, cx, cz, r, r * 0.55, y0 + h * 0.25, y0 + h * 0.6, seg=seg)
    m.frustum(tip_mat or mat, cx, cz, r * 0.55, 0.0, y0 + h * 0.6, y0 + h, seg=seg)


def obox(m, mat, cx, cz, ang, len_r, len_t, y0, y1):
    """A box centred on (cx, cz) turned `ang` radians from +X towards +Z: len_r along that direction, len_t across it."""
    c, s = math.cos(ang), math.sin(ang)
    pts = []
    for y in (y0, y1):
        for sr, st in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            r, q = sr * len_r / 2, st * len_t / 2
            pts.append((cx + r * c - q * s, y, cz + r * s + q * c))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def orientation(pts):
    """+1 for a polygon whose left-hand normals point inwards (counter-clockwise in x, z), else -1."""
    n = len(pts)
    return 1.0 if sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) > 0 else -1.0


def slab(m, mat, p, q, y0, y1, s0, s1, inward, t0=0.0, t1=None):
    """A box along the wall p to q: s0..s1 metres in from it (negative: out), t0..t1 along it from p."""
    length = math.hypot(q[0] - p[0], q[1] - p[1])
    t1 = length if t1 is None else t1
    ux, uz = (q[0] - p[0]) / length, (q[1] - p[1]) / length
    nx, nz = -uz * inward, ux * inward
    pts = []
    for y in (y0, y1):
        for t, s in ((t0, s0), (t1, s0), (t1, s1), (t0, s1)):
            pts.append((p[0] + ux * t + nx * s, y, p[1] + uz * t + nz * s))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def curtain(m, mat, pts, y0, y1, thick, merlon=None, pitch=2.6, mw=1.2, mh=1.1, closed=True, inward=None):
    """A wall of `thick` metres along the polygon (or, closed=False, the line) `pts`, drawn inwards from it, with
    merlons on the outer half. `inward` is +1 where the left-hand side is in (the default for the polygon itself)."""
    inward = orientation(pts) if inward is None else inward
    n = len(pts)
    for i in range(n if closed else n - 1):
        p, q = pts[i], pts[(i + 1) % n]
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        if length < 0.01:
            continue
        slab(m, mat, p, q, y0, y1, 0.0, thick, inward, -thick * 0.5, length + thick * 0.5)
        if merlon:
            count = max(1, int(length / pitch))
            for k in range(count):
                c = length * (k + 0.5) / count
                slab(m, merlon, p, q, y1, y1 + mh, 0.0, thick * 0.45, inward, c - mw / 2, c + mw / 2)


def rot(points, quarter):
    """Points (x, z) turned by `quarter` right angles: (x, z) -> (z, -x) each time."""
    out = []
    for x, z in points:
        for _ in range(quarter % 4):
            x, z = z, -x
        out.append((x, z))
    return out


# -----------------------------------------------------------------------------
# The registration
# -----------------------------------------------------------------------------

def register(g):
    landmark = g["landmark"]
    to_game_axes = g["to_game_axes"]
    TABLES = g["TABLES"]
    ring_edges = g["ring_edges"]

    def attraction(asset_id, capacity, open_h=None, close_h=None, days=None, ticket=None, stay=45, outdoor=False):
        lines = ["[attraction]", 'kind = "landmark"', 'points = "auto"', f"capacity = {capacity}"]
        if open_h is not None:
            lines += [f"open = {open_h}", f"close = {close_h}"]
        if days:
            lines.append(f'days = "{days}"')
        if ticket is not None:
            lines.append(f"ticket = {ticket}")
        lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
        TABLES[asset_id] = "\n".join(lines)

    # Tourism roles (#418). Found: the castle's own site (9:00 to 21:00 from March to October, every day; Time Out has 9:00 to
    # 18:00 from November to February and a ticket of 8.50 euros, which may be out of date); the Pena palace's (Parques de
    # Sintra: palace 9:30 to 18:30, an adult's ticket 20 euros). No hours or tickets were found for the bullring (its
    # 6 848 seats are Wikipedia's), so it has only a capacity, which is an estimate, as are all the stays.

    # -------------------------------------------------------------------------
    # Castelo de São Jorge
    # -------------------------------------------------------------------------

    # From Nominatim: OSM way 83388539 (the castle's wall, a broken line: its west and south chain are used and
    # closed on the castle's own outline), way 1382432568 (the castle proper, 80 x 78 m) and way 168984058 (the
    # museum of the Paço dos Condes de Santiago, 110 x 24 m). Metres in the model's axes: +Z south, +X west-ish
    # (heading 185), from the middle of the enclosure's bounding box (136 x 264 m).
    COMPOUND = [(48.0, -118.7), (53.2, -93.4), (56.7, -79.9), (58.5, -60.0), (59.3, -39.0), (61.2, -39.0),
        (57.6, -18.8), (57.5, -9.2), (68.2, -7.6), (58.3, 53.1), (51.9, 51.6), (45.2, 74.7), (33.3, 81.8),
        (20.2, 88.1), (7.7, 102.7), (-2.4, 112.3), (-21.1, 132.2), (-29.2, 132.0), (-35.6, 122.5),
        (-37.4, 123.4), (-39.3, 123.2), (-40.4, 121.8), (-40.4, 119.5), (-38.8, 117.9), (-54.6, 96.4),
        (-52.1, 79.1), (-50.6, 67.7), (-49.1, 56.4), (-46.1, 53.4), (-41.8, 57.8), (-38.0, 54.4),
        (-36.5, 52.7), (-26.1, 41.7), (-42.3, 26.7), (-38.0, 22.0), (-44.0, 17.5), (-31.6, 4.9), (-7.9, 21.4),
        (6.5, -2.2), (-5.0, -12.6), (-3.8, -14.3), (-3.0, -15.4), (-1.5, -17.3), (-8.0, -22.8), (-15.0, -28.7),
        (-19.4, -31.0), (-26.6, -34.8), (-59.1, -60.6), (-68.2, -75.8), (-41.5, -64.1), (-36.4, -86.6),
        (-32.8, -119.8), (-32.6, -121.9), (-32.5, -123.7), (-32.1, -128.9), (-24.7, -128.3), (-25.1, -123.1),
        (-11.0, -126.1), (-3.9, -127.0), (-4.4, -131.4), (2.0, -132.2), (2.7, -127.2), (10.3, -127.4),
        (16.5, -127.6), (18.8, -131.6), (23.8, -129.0)]
    NCHAIN = 49          # the first points of COMPOUND are the enclosure's wall; the rest runs along the castle's own outline
    CITADEL = [(38.6, -56.6), (30.4, -55.8), (30.2, -58.6), (5.5, -55.4), (5.3, -54.2), (-4.7, -55.2),
        (-4.6, -56.4), (-8.3, -57.4), (-23.7, -61.2), (-24.0, -60.4), (-41.5, -64.1), (-36.4, -86.6),
        (-32.8, -119.8), (-32.6, -121.9), (-32.5, -123.7), (-32.1, -128.9), (-24.7, -128.3), (-25.1, -123.1),
        (-11.0, -126.1), (-3.9, -127.0), (-4.4, -131.4), (2.0, -132.2), (2.7, -127.2), (10.3, -127.4),
        (16.5, -127.6), (18.8, -131.6), (23.8, -129.0), (22.0, -125.5), (25.9, -120.3), (27.6, -118.1),
        (31.1, -113.6), (34.9, -114.4), (35.9, -110.2), (32.0, -109.3), (33.7, -94.8), (38.1, -95.0),
        (38.3, -90.6), (33.9, -90.5), (33.7, -81.2), (36.6, -81.2), (36.6, -76.1), (33.8, -76.1),
        (34.4, -65.4), (37.7, -65.7), (38.6, -56.6)]
    PACO = [(44.2, 55.7), (32.8, 55.0), (33.9, 35.0), (21.8, 34.3), (24.8, -17.7), (32.7, -17.3),
        (33.1, -24.1), (33.7, -33.4), (31.2, -51.5), (42.5, -54.1), (47.1, -32.6), (48.3, -32.5),
        (47.8, -24.3), (47.5, -17.5), (48.4, -17.5), (45.6, 31.6), (44.2, 55.7)]

    def turns(pts, closed, min_turn, min_gap):
        """Indices of the corners of pts that turn by at least min_turn degrees, no two nearer than min_gap metres."""
        picked = []
        n = len(pts)
        for i in range(n if closed else n - 2):
            j = i if closed else i + 1
            p0, p1, p2 = pts[(j - 1) % n], pts[j], pts[(j + 1) % n]
            a0 = math.atan2(p1[1] - p0[1], p1[0] - p0[0])
            a1 = math.atan2(p2[1] - p1[1], p2[0] - p1[0])
            turn = abs((math.degrees(a1 - a0) + 180.0) % 360.0 - 180.0)
            if turn >= min_turn and all(math.hypot(pts[j][0] - pts[k][0], pts[j][1] - pts[k][1]) >= min_gap for k in picked):
                picked.append(j)
        return picked

    def merlon_ring(m, mat, cx, cz, r, y, count, w=1.1, h=1.2):
        for k in range(count):
            a = 2 * math.pi * k / count
            obox(m, mat, cx + r * math.cos(a), cz + r * math.sin(a), a, 0.8, w, y, y + h)

    @landmark("castelo-de-sao-jorge", "São Jorge Castle",
              "The walled hilltop castle over Lisbon's Baixa: a Moorish fortress of the 11th century taken by King Afonso Henriques in 1147, later the royal palace, rebuilt in the 20th. The enclosure's curtain wall and towers round the Praça de Armas with the statue of the first king, the ruined Paço dos Condes de Santiago along the west wall and, at the north end, the citadel with its keep and ten more towers stand on the hill itself, the map's own ground. The main gate, on the south tip, is the front.",
              "Castelo de São Jorge",
              dict(latitude=38.7130815, longitude=-9.1335723, heading_deg=185.0, osm="way/83388539"),
              storeys=3, jobs=40, visitors=250, basement_levels=0, depth_m=3.0, icon="landmark")
    def castelo_de_sao_jorge(m):
        outer = COMPOUND
        prism(m, "gravel", outer, 0.0, 0.2, roof="gravel")                          # the ground inside the walls
        m.box("paving", -46.0, -4.0, 0.2, 0.35, 58.0, 108.0)                         # the Praça de Armas
        # the enclosure's wall: the chain, then its two links to the citadel, 8.5 m with merlons
        ring = outer[:NCHAIN + 1]
        way = orientation(outer)
        curtain(m, STONE, ring, 0.0, 8.5, 2.6, merlon=STONE, pitch=3.8, mw=1.3, mh=1.1, closed=False, inward=way)
        curtain(m, STONE, [outer[-1], outer[0]], 0.0, 8.5, 2.6, merlon=STONE, pitch=3.8, mw=1.3, mh=1.1, closed=False, inward=way)
        for j in turns(ring, False, 22.0, 24.0):
            x, z = ring[j]
            m.frustum(STONE, x, z, 3.6, 3.3, 0.0, 12.5, seg=8)
            m.frustum(STONE_LIGHT, x, z, 4.0, 4.0, 12.5, 13.3, seg=8)
            merlon_ring(m, STONE, x, z, 3.6, 13.3, 8)
            m.box("window", x - 0.4, x + 0.4, 6.0, 9.0, z + 3.2, z + 3.4)
        # the main gate: two round towers and an arch on the south tip, between (-21.1, 132.2) and (-29.2, 132.0)
        gx, gz = -25.2, 132.1
        m.box(STONE, gx - 4.2, gx + 4.2, 0.0, 11.0, gz - 3.0, gz + 1.0)
        m.box("window", gx - 1.6, gx + 1.6, 0.0, 6.0, gz + 1.0, gz + 1.12)
        for sx in (-1, 1):
            x = gx + sx * 6.0
            m.frustum(STONE, x, gz - 1.0, 3.6, 3.4, 0.0, 14.0, seg=8)
            m.frustum(STONE_LIGHT, x, gz - 1.0, 4.0, 4.0, 14.0, 14.8, seg=8)
            merlon_ring(m, STONE, x, gz - 1.0, 3.7, 14.8, 8)
        # the citadel: its own wall, 11 m, and eleven towers (the castle's own count, with the keep), the keep the tallest
        curtain(m, STONE, CITADEL, 0.0, 11.0, 3.0, merlon=STONE, pitch=3.4, mw=1.3, mh=1.2)
        picks = turns(CITADEL, True, 40.0, 11.0)
        for n_, j in enumerate(picks[:11]):
            x, z = CITADEL[j]
            h = 14.0 + (n_ % 3)
            if n_ == 0:
                h = 24.0                                                              # the Torre de Menagem
            m.cbox(STONE, x, z, 7.0, 7.0, 0.0, h)
            m.cbox(STONE_LIGHT, x, z, 8.0, 8.0, h, h + 0.8)
            for sx in (-1, 0, 1):
                for sz in (-1, 0, 1):
                    if sx or sz:
                        m.cbox(STONE, x + sx * 3.4, z + sz * 3.4, 1.2, 1.2, h + 0.8, h + 2.0)
            m.box("window", x - 0.5, x + 0.5, h - 7.0, h - 3.5, z + 3.5, z + 3.62)
        # inside the citadel: the keep's court and a hall
        m.box(STONE, -20.0, 10.0, 0.0, 9.0, -96.0, -84.0)
        m.gable_roof("terracotta", -20.5, 10.5, -96.5, -83.5, 9.0, 3.4, along="x", hip=1.5)
        row(m, "window", "x", -15.0, 6.0, 5, 1.8, 3.0, 6.5, -84.0, -83.88)
        # the Paço dos Condes de Santiago: two storeys along the west wall, half roofed, half a ruin
        prism(m, STONE, PACO, 0.0, 9.5, roof="terracotta")
        for z0, z1 in ((-50.0, -30.0), (-5.0, 15.0)):
            m.gable_roof("terracotta", 22.5, 33.0, z0, z1, 9.5, 3.4, along="z", hip=1.0)
        m.box(STONE, 36.0, 47.0, 9.5, 15.0, 30.0, 32.0)                              # a stump of the upper floor
        # the statue of Afonso Henriques on its plinth, with the first cannons, in the Praça de Armas
        sx, sz = -25.0, 84.0
        m.cbox(STONE_DARK, sx, sz, 4.2, 4.2, 0.35, 1.5)
        m.cbox(STONE, sx, sz, 3.0, 3.0, 1.5, 5.5)
        m.frustum("copper_green", sx, sz, 0.9, 0.5, 5.5, 8.7, seg=6)
        m.ellipsoid("copper_green", sx, 9.2, sz, 0.45, 0.5, 0.45, seg=6, rings=3)
        m.beam("copper_green", (sx + 0.6, 7.9, sz), (sx + 0.6, 10.1, sz + 1.0), 0.25)
        for x in (-36.0, -30.0, -18.0, -12.0):
            m.beam("iron", (x, 0.9, 101.0), (x, 1.3, 104.3), 0.45)
        # pines and olives
        for x, z, h in ((-40.0, 66.0, 9.0), (-14.0, 66.0, 7.5), (-8.0, 100.0, 8.5), (-42.0, 100.0, 7.0), (-34.0, 70.0, 6.5),
                        (18.0, -76.0, 7.0), (10.0, -110.0, 8.0)):
            m.frustum("bark", x, z, 0.35, 0.25, 0.0, h * 0.5, seg=6)
            m.ellipsoid("leaf_olive", x, h * 0.72, z, h * 0.32, h * 0.3, h * 0.32, seg=8, rings=4)
        to_game_axes(m, "castelo-de-sao-jorge")

    attraction("castelo-de-sao-jorge", 1500, 9.0, 21.0, "daily", 8.5, 90, True)

    # -------------------------------------------------------------------------
    # Palácio da Pena
    # -------------------------------------------------------------------------

    # OSM way 612095421 in the model's axes (105 degrees: +Z east-south-east), from the middle of its bounding box.
    PENA = [(22.7, -29.7), (24.2, -26.7), (32.1, -24.9), (37.1, -18.6), (44.9, -16.5), (45.7, -18.1), (47.3, -18.9),
            (49.4, -18.1), (50.1, -16.1), (49.4, -14.4), (47.7, -13.6), (50.5, -7.3), (52.5, -3.1), (54.3, -3.7),
            (57.0, -2.6), (57.9, -0.4), (57.0, 2.3), (55.4, 3.3), (56.8, 6.7), (57.8, 9.2), (38.3, 17.2), (39.6, 22.4),
            (37.4, 29.7), (28.9, 29.3), (25.3, 26.2), (24.6, 24.8), (20.0, 26.4), (12.9, 26.5), (13.0, 28.0), (10.4, 28.0),
            (10.2, 17.2), (10.1, 15.8), (-10.0, 15.4), (-11.9, 14.0), (-21.8, 29.2), (-26.7, 27.4), (-27.2, 25.9),
            (-34.2, 24.0), (-37.0, 25.4), (-41.7, 24.1), (-43.1, 21.6), (-50.8, 19.6), (-57.8, 17.7), (-55.7, 10.3),
            (-57.9, 7.0), (-57.2, 0.9), (-51.1, -2.2), (-49.2, -9.7), (-42.9, -17.2), (-34.6, -22.0), (-32.0, -27.6),
            (-27.8, -27.0), (-27.2, -23.2), (-25.9, -18.3), (-19.4, -22.1), (-11.9, -26.3), (16.3, -27.1)]

    def onion(m, mat, cx, cz, y0, r, h, tip="yellow_paint", seg=8):
        bulb(m, mat, cx, cz, y0, r, h, tip, seg)
        m.frustum(tip, cx, cz, 0.18, 0.0, y0 + h, y0 + h + 1.8, seg=4)

    def tower(m, mat, cx, cz, w, y0, y1, trim=STONE_LIGHT):
        m.cbox(mat, cx, cz, w, w, y0, y1)
        m.cbox(trim, cx, cz, w + 0.8, w + 0.8, y1, y1 + 0.8)
        for sx in (-1, 1):
            for sz in (-1, 1):
                m.cbox(trim, cx + sx * (w / 2 - 0.3), cz + sz * (w / 2 - 0.3), 0.9, 0.9, y1 + 0.8, y1 + 2.0)

    @landmark("palacio-da-pena", "Pena Palace",
              "The Romantic palace on the highest peak of the Serra de Sintra, built from 1838 by King Ferdinand II round a ruined convent: grey stone body, the yellow and red towers with their Moorish domes, the clock tower finished in 1843, the chapel in the north wing, the Arches Yard, the Queen's Terrace and the walls that circle it. The colours are stylised. The model stands on the peak, the map's own ground.",
              "Palácio Nacional da Pena",
              dict(latitude=38.7875818, longitude=-9.3904924, heading_deg=105.0, osm="way/612095421"),
              storeys=4, jobs=50, visitors=300, basement_levels=0, depth_m=3.0, icon="landmark")
    def palacio_da_pena(m):
        grey, yellow, red = "render_grey", "yellow_paint", "awning_red"
        prism(m, grey, PENA, 0.0, 11.0, roof=STONE_DARK)                             # the body on the rock
        # an upper floor on the west lobe (the old convent), grey, with the chapel on its north side
        prism(m, grey, [(-50.0, -3.0), (-44.0, -14.0), (-36.0, -20.0), (-29.0, -22.0), (-27.5, -4.0), (-27.5, 22.0), (-36.0, 22.0),
                        (-48.0, 17.0), (-55.0, 11.0), (-55.0, 1.0)], 11.0, 17.0, roof=STONE_DARK)
        for x, z in ((-31.0, -20.0), (-47.0, 14.0), (-31.0, 20.0)):
            tower(m, grey, x, z, 5.0, 17.0, 20.0)
        m.cbox("render_cream", -38.0, -24.5, 12.0, 6.0, 17.0, 26.0)                  # the chapel, a gabled nave
        m.gable_roof(STONE_DARK, -44.4, -31.6, -27.5, -21.5, 26.0, 3.0, along="x")
        m.cbox(grey, -33.0, -24.5, 3.6, 3.6, 26.0, 33.0)
        onion(m, yellow, -33.0, -24.5, 33.0, 2.2, 5.5)
        # the middle block with the clock tower (yellow), finished 1843
        prism(m, yellow, [(-11.0, -26.0), (10.0, -26.0), (10.0, 15.0), (-11.0, 14.5)], 11.0, 19.0, roof=yellow)
        m.cbox(yellow, 0.0, 4.0, 8.0, 8.0, 19.0, 33.0)
        m.box("window", -1.6, 1.6, 26.0, 30.0, 8.0, 8.12)                              # the clock face
        m.cbox(STONE_LIGHT, 0.0, 4.0, 9.2, 9.2, 33.0, 34.0)
        for sx in (-1, 1):
            for sz in (-1, 1):
                pinnacle(m, STONE_LIGHT, sx * 4.0, 4.0 + sz * 4.0, 34.0, 37.0, 1.4, 3.0)
        m.cbox(grey, 0.0, 4.0, 4.4, 4.4, 34.0, 38.0)
        m.frustum(red, 0.0, 4.0, 3.2, 0.0, 38.0, 46.0, seg=8)
        for y in (12.5, 16.0):
            row(m, "window", "x", -7.0, 4.6, 4, 1.8, y, y + 2.4, 15.0, 15.12)
        # a row of windows round the grey body
        way = orientation(PENA)
        for i, (p, q) in enumerate(ring_edges(PENA)):
            length = math.hypot(q[0] - p[0], q[1] - p[1])
            for k in range(int(length // 4.4)):
                c = (k + 0.5) * length / int(length // 4.4)
                slab(m, "window", p, q, 3.5, 7.5, -0.12, 0.0, way, c - 0.7, c + 0.7)
        # the east lobe: the red block and the round towers, the Queen's Terrace on its south
        prism(m, red, [(14.0, -28.0), (31.0, -24.0), (36.0, -18.0), (45.0, -16.0), (54.0, -2.0), (56.0, 8.0), (38.0, 16.0), (14.0, 15.0)],
              11.0, 21.0, roof=red)
        curtain(m, red, [(14.0, -28.0), (31.0, -24.0), (36.0, -18.0), (45.0, -16.0), (54.0, -2.0), (56.0, 8.0), (38.0, 16.0), (14.0, 15.0)],
                21.0, 21.6, 0.6, merlon=yellow, pitch=2.6, mw=1.1, mh=1.0)
        for x, z in ((15.0, -24.0), (33.0, -19.0), (50.0, -10.0), (45.0, 12.0), (15.0, 12.0)):
            tower(m, red, x, z, 4.4, 21.0, 24.0, trim=yellow)
        m.frustum(red, 48.3, -16.1, 2.4, 2.4, 11.0, 27.0, seg=8)
        onion(m, yellow, 48.3, -16.1, 27.0, 2.9, 6.0, tip=red)
        m.frustum(red, 55.0, -1.4, 2.7, 2.7, 11.0, 31.0, seg=8)
        onion(m, yellow, 55.0, -1.4, 31.0, 3.2, 7.0, tip=red)
        m.cbox(yellow, 36.0, -3.0, 12.0, 12.0, 21.0, 30.0)                            # the keep-like yellow tower
        m.frustum(grey, 36.0, -3.0, 4.6, 4.0, 30.0, 33.5, seg=8)
        onion(m, grey, 36.0, -3.0, 33.5, 4.4, 9.0, tip=yellow)
        # the Queen's Terrace: a stone deck with a balustrade over the south end, x 10..39, z 15..29
        m.box(STONE, 12.0, 38.0, 0.0, 11.5, 16.0, 29.0)
        m.box(STONE_LIGHT, 11.6, 38.4, 11.5, 12.0, 15.6, 29.4)
        for k in range(14):
            x = 12.6 + k * 1.95
            m.box(STONE_LIGHT, x - 0.2, x + 0.2, 12.0, 13.0, 28.9, 29.3)
            if k < 6:
                m.box(STONE_LIGHT, 38.0, 38.4, 12.0, 13.0, 16.2 + k * 2.1, 16.6 + k * 2.1)
        m.box(STONE_LIGHT, 11.6, 38.4, 13.0, 13.3, 28.9, 29.3)
        m.cbox(STONE_DARK, 25.0, 22.0, 1.4, 1.4, 12.0, 13.4)                          # the sundial cannon's pillar
        # the Arches Yard: a free wall of Moorish arches, opposite the chapel's side, x -11..10 at z 18..19.5
        m.box(yellow, -12.0, 10.0, 11.0, 17.0, 15.4, 16.6)
        for k in range(6):
            x = -9.0 + k * 3.6
            m.box("window", x - 1.0, x + 1.0, 11.5, 15.5, 16.6, 16.72)
            m.cbox(red, x + 1.8, 16.0, 0.5, 1.4, 11.0, 17.5)
        # the circuit of walls: the outline scaled out by a fifth, low, with merlons and small round towers
        ring = [(x * 1.22, z * 1.3) for x, z in PENA]
        curtain(m, STONE_DARK, ring, 0.0, 5.0, 1.8, merlon=STONE, pitch=3.4, mw=1.3, mh=1.0)
        for k in range(0, len(ring), 6):
            x, z = ring[k]
            m.frustum(STONE_DARK, x, z, 2.2, 2.2, 0.0, 7.0, seg=8)
            m.frustum(STONE, x, z, 2.6, 2.6, 7.0, 8.0, seg=8)
            m.frustum(red, x, z, 2.6, 0.0, 8.0, 11.0, seg=8)
        to_game_axes(m, "palacio-da-pena")

    attraction("palacio-da-pena", 2500, 9.5, 18.5, "daily", 20, 90, True)

    # -------------------------------------------------------------------------
    # Praça de Touros do Campo Pequeno
    # -------------------------------------------------------------------------

    RING_C = (0.2, -1.2)
    RING_OUT, RING_ARENA = 40.0, 23.0
    # the +Z pavilion (x, z), the others its quarter turns: a 17 x 13 m box, a big round tower on one outer corner, a small on the other
    PAV = dict(box=(-16.4, 0.5, 36.0, 49.0), big=(-0.1, 49.0, 4.7), small=(-17.4, 47.8, 2.7))

    @landmark("praca-de-touros-do-campo-pequeno", "Campo Pequeno Bullring",
              "Lisbon's neo-Mudéjar bullring of 1892: a round of red brick 80 m across, crowned with merlons and pierced by horseshoe-arched windows, four gate pavilions with domed round towers on its sides, the ring of seats round a sand arena inside. It seats 6,848 for a bullfight and is a concert hall, shops and museum as well. The front faces west, to the Avenida da República.",
              "Praça de Touros do Campo Pequeno",
              dict(latitude=38.7425782, longitude=-9.1452114, heading_deg=270.0, osm="relation/8872281"),
              storeys=4, jobs=60, visitors=250, basement_levels=1, depth_m=5.0, icon="landmark")
    def campo_pequeno(m):
        cx, cz = RING_C
        wall_h = 22.0
        seg = 32
        annulus(m, "brick_red", cx, cz, 35.5, RING_OUT, 0.0, wall_h, seg=seg, rot=math.pi / seg)
        annulus(m, "render_cream", cx, cz, 35.5, RING_OUT + 0.15, 15.0, 15.8, seg=seg, rot=math.pi / seg)
        annulus(m, "render_cream", cx, cz, 35.0, RING_OUT + 0.4, wall_h, wall_h + 0.8, seg=seg, rot=math.pi / seg)
        # the stepped seating, three rings, over a gallery roof
        for k, (r0, h) in enumerate(((27.0, 4.5), (30.5, 9.0), (34.0, 13.5))):
            annulus(m, "concrete", cx, cz, r0, 35.5, 0.0, h, seg=seg, rot=math.pi / seg)
            annulus(m, "concrete_light", cx, cz, r0, r0 + 0.3, h, h + 0.4, seg=seg, rot=math.pi / seg)
        # the arena and its barrier
        m.frustum("gravel", cx, cz, RING_ARENA + 3.8, RING_ARENA + 3.8, 0.0, 0.3, seg=seg)
        annulus(m, "red_paint", cx, cz, RING_ARENA + 3.3, RING_ARENA + 3.8, 0.0, 1.4, seg=seg, rot=math.pi / seg)
        # merlons round the top and horseshoe windows on the outer face: one of each to a segment
        for i in range(seg):
            a = math.pi / seg + 2 * math.pi * (i + 0.5) / seg
            ca, sa = math.cos(a), math.sin(a)
            obox(m, "brick_red", cx + (RING_OUT - 0.5) * ca, cz + (RING_OUT - 0.5) * sa, a, 0.9, 1.6, wall_h + 0.8, wall_h + 2.2)
            for y0, y1 in ((4.0, 10.0), (16.5, 20.5)):
                obox(m, "window", cx + (RING_OUT + 0.05) * ca, cz + (RING_OUT + 0.05) * sa, a, 0.15, 1.7, y0, y1)
        # the four gate pavilions, each with a big and a small round tower
        for quarter in range(4):
            (x0, x1, z0, z1), big, small = PAV["box"], PAV["big"], PAV["small"]
            corners = rot([(x0, z0), (x1, z1), (big[0], big[1]), (small[0], small[1])], quarter)
            (ax, az), (bx, bz), (gx, gz), (sx, sz) = corners
            lo_x, hi_x, lo_z, hi_z = min(ax, bx), max(ax, bx), min(az, bz), max(az, bz)
            m.box("brick_red", lo_x, hi_x, 0.0, wall_h + 1.0, lo_z, hi_z)
            m.box("render_cream", lo_x - 0.3, hi_x + 0.3, wall_h + 1.0, wall_h + 1.8, lo_z - 0.3, hi_z + 0.3)
            # the pavilion's gate: a dark horseshoe door on its outer face (the face towards +Z, turned with it)
            out_x, out_z = rot([(0.0, 1.0)], quarter)[0]
            mid_x, mid_z = (lo_x + hi_x) / 2, (lo_z + hi_z) / 2
            if out_z:
                fz = hi_z if out_z > 0 else lo_z
                m.box("window", mid_x - 3.0, mid_x + 3.0, 0.0, 9.5, min(fz, fz + 0.12 * out_z), max(fz, fz + 0.12 * out_z))
                m.box("render_cream", mid_x - 3.5, mid_x + 3.5, 9.5, 10.5, min(fz, fz + 0.3 * out_z), max(fz, fz + 0.3 * out_z))
            else:
                fx = hi_x if out_x > 0 else lo_x
                m.box("window", min(fx, fx + 0.12 * out_x), max(fx, fx + 0.12 * out_x), 0.0, 9.5, mid_z - 3.0, mid_z + 3.0)
                m.box("render_cream", min(fx, fx + 0.3 * out_x), max(fx, fx + 0.3 * out_x), 9.5, 10.5, mid_z - 3.5, mid_z + 3.5)
            for (tx, tz, r) in ((gx, gz, big[2]), (sx, sz, small[2])):
                m.frustum("brick_red", tx, tz, r, r * 0.92, 0.0, wall_h + 5.0, seg=10)
                m.frustum("render_cream", tx, tz, r + 0.3, r + 0.3, wall_h + 5.0, wall_h + 5.9, seg=10)
                bulb(m, "zinc", tx, tz, wall_h + 5.9, r * 1.12, 8.0 + r, "zinc", seg=10)
        to_game_axes(m, "praca-de-touros-do-campo-pequeno")

    attraction("praca-de-touros-do-campo-pequeno", 1500, stay=45, outdoor=False)
