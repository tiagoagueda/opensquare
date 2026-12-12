"""Six modern landmarks of Lisbon for core.landmarks-portugal (#897, docs/LANDMARKS.md nos. 81, 106, 107, 108, 109, 110).

Part of Tools/assets/landmarks_portugal.py, which calls register() with its own globals (the landmark decorator,
Mesh, TABLES, to_game_axes ...), so these models are written into the same pack by the same run:

    python3 Tools/assets/landmarks_portugal.py [--list]

Each is drawn in real-world axes (+X a right angle clockwise from +Z; +Z is the heading below) and mirrored for the
game with to_game_axes, as Belém Tower is, except the Gare do Oriente, which is symmetric across both axes. The
origin of each is the middle of the minimum rectangle round its OpenStreetMap outline (found with Nominatim; way ids
below), on the ground (no [structure] datum: none stands on or over water). The heading is where +Z points,
clockwise from north.

- Estádio da Luz (way 71229178; HOK Sport/Populous, Damon Lavelle; opened 25 October 2003): 68 100 seats (OSM,
  Wikipedia after the 2025 works; 65 000 before, Infopédia), pitch 105 x 68 m (Wikipedia), a roof of polycarbonate
  hung by tie-beams from four steel arches 43 m high (Wikipedia; StadiumDB). The plan is the OSM outline, an oval 205.8 x
  250.2 m (heading 336.0: its long axis, which the pitch follows; +Z to the north-north-west, the end the Eusébio statue
  does not mark, so the choice is arbitrary). Drawn: the oval wall, three red tiers (lower, middle, upper) with their
  concourses, the roof ring of translucent panels with its red ribs and rims, red columns round the facade, the four
  arches, the pitch, a plaza and a ring road round the stadium (the model's 238 x 282 m includes them). All heights
  (wall 33.5 m, roof edge 34 m, tier levels) and the places and spans of the arches are estimates, as are the
  ring road's width and offset; the 43 m is taken to be the arches' top above the ground. The eagle on the roof is
  not drawn.
- Gare do Oriente (way 1437052582 for the complex; Santiago Calatrava, 1998): the platforms level is a bridge of
  concrete arches 78 m (256 ft) wide, in five rows of twinned arches, and 260 m (853 ft) long, 19 m over the street, under steel and
  glass "tree" canopies on a 56 ft (17 m) grid (calatrava.com, Wikipedia, with the figures in feet converted). Eight
  tracks on four platforms (Wikipedia gives eight lines; the arrangement is an estimate). Heading 4.0, the
  long axis of the rectangle of the OSM outline, that is the part without the bus station's fingers, which are not
  drawn (the task leaves out the metro and bus levels). The origin is the middle of that rectangle (85 x 255 m
  in OSM, 78 x 260 m here from the architect's figures). The canopy's height (10.5 m over the platform), the trunks' and
  funnels' sizes, the number of bays across (four columns on the platform centres, not the 17 m grid) and the
  concourse and stair houses are estimates. RIGHTS: Calatrava's station is a recent work. The model is a repeating
  stylised funnel on a trunk, not a copy of its curves, ribs or any drawing, and takes from the work only the published
  plan size, the bridge deck and the canopy's rhythm (docs/LANDMARKS.md "Rights").
- Pavilhão de Portugal (relation 3266709; Álvaro Siza Vieira, engineer António Segadães Tavares, 1998): a
  prestressed concrete sheet 20 cm thick hanging in a catenary over the ceremonial square, 65 x 50 m, with at least
  10 m of clearance (the paper "Pavilhão de Portugal" on engexpor.com/core.ac.uk: 65 x 50 m; the 58 m in the
  task is not found), hung "like a sheet of paper between two bricks" (ulisboa.pt) over a plaza between the
  main building's wall (two floors, an inner courtyard) and a brick at the far end. The OSM outline (85.6 x 176.4
  m, heading 183.5, +Z towards the plaza) has exactly that: a tail 50.3 m wide and 61.4 m between the brick's
  inside faces, with 65 m with the overlap on each brick. The plaza's two sides are open. Heights are estimates, except the 10 m minimum
  clearance: the bricks 14.5 m, the main building 11 m, the canopy sagging 4.2 m at the middle; so are the facade
  rhythm and the courtyard. RIGHTS: a recent work of a known architect. The model is the bare volumes of OSM plan
  and the published sheet, a smooth catenary slab with no detail of its own invention copied; not a replica.
- MEO Arena, once Pavilhão Atlântico (way 821784762; Regino Cruz with SOM, 1998): about 20 000 for concerts
  (Wikipedia 20 100; the venue's page 12 500 in its Atlântico room), a roof on glulam girders 150 m long, the side
  ribs at most 114 m (arena.meo.pt), the floor 6.4 m below the street, the main facade facing south
  (Wikipedia) and a carrack-hulled roof. Plan from the OSM outline (232.4 x 150.4 m with the east hall): heading
  184.5, the south facade. Drawn: a low-slung dome over the oval hall (a paraboloid, flat-shaded), its glazed south
  wall, the lower hall to the east, the steps round it and the ridge's ventilation outlets. The height (eaves
  13.5 m, ridge 33 m above the street) is an estimate (OSM has height=20 for the stadium's wall; the arena's
  catwalks are 35 m up, and the floor 6.4 m down).
- Arquivo Nacional da Torre do Tombo (way 54753984; Arsénio Cordeiro, opened 1990): plan like an H, two large
  wings joined by a central body, fortress-like bases, plain cement walls with small square windows, a T-shaped
  buttress in the middle of each facade, eight gargoyles on the principal (south) and rear (north) facades; 21 m, six
  levels (OSM height=21, building:levels=6; Wikipedia says seven floors, 11 265 m2). The bounding plan is the OSM
  outline (92.4 x 141.4 m, heading 158.0, the south-south-east facade; its rear tab is in the outline), the wings
  31 m wide with a 30 m court between them being an estimate, as are the base height (6 m), the central body (17 m),
  the window grid and the buttresses' size. Asymmetric through the rear tab and mirrored.

- Oceanário de Lisboa (relation 3084517, type=building; Peter Chermayeff, Cambridge Seven Associates; opened 22 May
  1998 for Expo 98; the Edifício do Mar by Pedro Campos Costa added in April 2011, pt.wikipedia): built from the
  OpenStreetMap outlines of its parts (read 8 December 2026), as Tiago decided on 8 December 2026. Three parts:
  the main building over the water of the Doca dos Olivais (way 230062385, 77 x 77 m, its four corner roofs
  ways 1069604938 to 1069604941 and the central tank way 1016189633, 30 m across: the 1 000 m2, 5 000 m3, 7 m deep
  central tank of en.wikipedia, with four habitats round it), the buildings on land (way 230062384, 97 x 28 m, the
  support building; way 230062387, the Edifício do Mar, 35 x 36 m, with the reception, tickets, an auditorium and
  the temporary exhibitions, pt.wikipedia) and the covered walkway between them (way 34704812, bridge=covered,
  layer 1, 6.5 m wide and 140 m long: it runs along the west face of the support building and crosses the water,
  whose edge (way 40216017) it passes 37 m short of the main building). Heading 359.7, the outlines' common axis
  (their smallest rectangles bear 179.7 degrees), +Z north, from the land to the main building; the origin is the
  middle of the four outlines' bounds, on the quay 8 m from the water. Drawn in real axes and mirrored. Every height
  is an ESTIMATE until Tiago's photos and plans come: the main building's pier from 3.5 m below the quay (the water)
  to 1 m above it, its walls to 14 m with a blue band from 9 to 13 m, the central tank's drum to 21.5 m, the corner
  roofs as glass at 14 m; the walkway's floor at 6 m along the support building, then rising to 9 m where it enters
  the main building (the direction and amount of its incline are not known), 3 m high under its roof, on columns;
  the support building 12 m, the Edifício do Mar 9 m. Opening hours from OSM (Mo-Su 10:00-18:00); the ticket (25
  euros), the capacity (4 000 a day: about a million visitors a year, en.wikipedia), the stay and the jobs are
  estimates.

Original work, MIT like the rest of the repository; no real drawings were copied. Opening hours, tickets and capacities
of the [attraction] tables are from the sources above; estimates are marked in the comments by them.
"""

import math

from track_sleepers import sleepers_z

# -----------------------------------------------------------------------------
# Helpers (all in model axes: x, z on the ground, y up)
# -----------------------------------------------------------------------------

_BAND = ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7))


def _mean(pts):
    n = len(pts)
    return tuple(sum(p[i] for p in pts) / n for i in range(3))


def seg_prism(m, mat, a0, a1, b1, b0, ya0, ya1, yb0, yb1, faces=(1, 2, 4)):
    """One cell of a ring: edge A from a0 to a1, edge B from b0 to b1 (x, z points), bottoms at ya0/yb0, tops at
    ya1/yb1. Default faces: the top, the A side and the B side (0 bottom, 3 and 5 the ends)."""
    pts = [(a0[0], ya0, a0[1]), (a1[0], ya0, a1[1]), (b1[0], yb0, b1[1]), (b0[0], yb0, b0[1]),
           (a0[0], ya1, a0[1]), (a1[0], ya1, a1[1]), (b1[0], yb1, b1[1]), (b0[0], yb1, b0[1])]
    centre = _mean(pts)
    for k in faces:
        m.face(mat, [pts[i] for i in _BAND[k]], centre)


def ring_band(m, mat, A, B, ya0, ya1, yb0, yb1, faces=(1, 2, 4)):
    n = len(A)
    for i in range(n):
        j = (i + 1) % n
        seg_prism(m, mat, A[i], A[j], B[j], B[i], ya0, ya1, yb0, yb1, faces)


def quad(m, mat, pts, hint):
    """A single quad turned towards `hint` (a direction): windows, glazing."""
    c = _mean(pts)
    m.face(mat, pts, (c[0] - hint[0], c[1] - hint[1], c[2] - hint[2]))


def wall_quad(m, mat, p, q, y0, y1, out):
    """A vertical quad on the line p-q (x, z points), facing `out` (a direction in x, z)."""
    quad(m, mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], (out[0], 0.0, out[1]))


def radial(poly, th):
    """Distance from the origin to the polygon along the ray at angle th (x = cos, z = sin)."""
    dx, dz = math.cos(th), math.sin(th)
    best = None
    n = len(poly)
    for i in range(n):
        (x0, z0), (x1, z1) = poly[i], poly[(i + 1) % n]
        ex, ez = x1 - x0, z1 - z0
        den = dx * ez - dz * ex
        if abs(den) < 1e-12:
            continue
        t = (x0 * ez - z0 * ex) / den
        u = (x0 * dz - z0 * dx) / den
        if t > 0 and -1e-9 <= u <= 1 + 1e-9 and (best is None or t < best):
            best = t
    return best


def polar_ring(poly, n, cx=0.0, cz=0.0):
    """n points of the polygon at equal angles about (cx, cz)."""
    shifted = [(x - cx, z - cz) for x, z in poly]
    pts = []
    for k in range(n):
        th = 2 * math.pi * k / n
        r = radial(shifted, th)
        pts.append((cx + r * math.cos(th), cz + r * math.sin(th)))
    return pts


def lerp_ring(E, O, t):
    return [(e[0] + t * (o[0] - e[0]), e[1] + t * (o[1] - e[1])) for e, o in zip(E, O)]


def superellipse(a, b, n, power=3.0):
    pts = []
    for k in range(n):
        th = 2 * math.pi * k / n
        c, s = math.cos(th), math.sin(th)
        pts.append((a * math.copysign(abs(c) ** (2 / power), c), b * math.copysign(abs(s) ** (2 / power), s)))
    return pts


def offset_ring(P, d, cx=0.0, cz=0.0):
    out = []
    for x, z in P:
        r = math.hypot(x - cx, z - cz)
        out.append((x + (x - cx) / r * d, z + (z - cz) / r * d))
    return out


_G = {}          # landmarks_portugal.py's globals, set by register()


# -----------------------------------------------------------------------------
# Estádio da Luz
# -----------------------------------------------------------------------------

# The OSM outline (way 71229178) in the model's axes (+Z to the NNW, 336 degrees), simplified to 1.5 m.
LUZ_OUTLINE = [(-92.5, 48.3), (-102.0, 10.8), (-102.5, -19.7), (-99.3, -39.3), (-95.1, -54.7), (-82.3, -81.8), (-61.9, -104.7),
               (-48.4, -114.1), (-36.8, -119.7), (-14.5, -125.1), (13.5, -123.2), (29.2, -117.9), (43.0, -110.7), (65.9, -91.4),
               (83.8, -66.4), (92.3, -48.5), (101.8, -11.2), (102.5, 19.3), (99.5, 39.3), (95.2, 54.8), (82.2, 81.7), (61.9, 104.6),
               (48.2, 114.2), (36.8, 119.6), (14.3, 125.1), (-13.6, 123.2), (-29.3, 117.9), (-43.2, 110.5), (-66.0, 91.4), (-84.0, 66.3)]
# The bowl from the pitch out: (t, height, material); t 0 at the run-off, 1 at the outer wall. All estimates.
LUZ_TIERS = [(0.00, 0.8, "red_paint"), (0.26, 8.5, "red_paint"), (0.32, 9.0, "concrete_light"), (0.55, 21.0, "red_paint"),
             (0.60, 21.6, "concrete_light"), (0.86, 33.0, "red_paint"), (0.97, 33.5, "concrete_light")]
LUZ_WALL = 33.5
LUZ_ROOF_EDGE = 34.2          # the roof's top at its outer edge
LUZ_ROOF_LIP = 29.2           # and at its inner lip
LUZ_ARCH_TOP = 43.0           # the arches' crowns (Wikipedia: 43 m)
LUZ_N = 40


def estadio_da_luz(m):
    n = LUZ_N
    O = polar_ring(LUZ_OUTLINE, n)
    E = superellipse(43.0, 62.5, n)                       # the stands begin 9 m from the sides of the 105 x 68 m pitch
    m.box("grass", -43.0, 43.0, 0.0, 0.12, -62.5, 62.5)
    m.box("trim_white", -34.0, 34.0, 0.12, 0.16, -52.5, 52.5)
    m.box("grass", -33.6, 33.6, 0.16, 0.20, -52.1, 52.1)
    # The ground round it: a plaza and the ring road (widths estimated).
    ring_band(m, "paving", offset_ring(O, 9.0), O, 0.0, 0.1, 0.0, 0.1, faces=(1,))
    ring_band(m, "asphalt", offset_ring(O, 16.0), offset_ring(O, 9.0), 0.0, 0.14, 0.0, 0.14, faces=(1, 2))
    # The tiers, their concourses and gangways.
    for i, ((t0, y0, _), (t1, y1, mat)) in enumerate(zip(LUZ_TIERS, LUZ_TIERS[1:])):
        ring_band(m, mat, lerp_ring(E, O, t0), lerp_ring(E, O, t1), 0.0, y0, 0.0, y1, faces=(1, 2) if i == 0 else (1,))
    # The outer wall and the red columns leaning against it.
    ring_band(m, "concrete_light", O, lerp_ring(E, O, 0.97), 0.0, LUZ_WALL, 0.0, LUZ_WALL, faces=(1, 2))
    for k in range(n):
        ox, oz = offset_ring([O[k]], 1.2)[0]
        m.beam("red_paint", (ox, 0.0, oz), (O[k][0], LUZ_WALL, O[k][1]), 0.8)
    # The roof: translucent panels sloping down to the inner lip, red rims and ribs.
    outer, lip = lerp_ring(E, O, 1.04), lerp_ring(E, O, 0.40)
    ring_band(m, "glass", outer, lip, LUZ_ROOF_EDGE - 1.2, LUZ_ROOF_EDGE, LUZ_ROOF_LIP - 1.2, LUZ_ROOF_LIP, faces=(0, 1))
    ring_band(m, "red_paint", outer, lerp_ring(E, O, 1.01), LUZ_ROOF_EDGE - 1.6, LUZ_ROOF_EDGE + 0.5, LUZ_ROOF_EDGE - 1.6, LUZ_ROOF_EDGE + 0.5,
              faces=(1, 2, 4))
    ring_band(m, "red_paint", lerp_ring(E, O, 0.43), lip, LUZ_ROOF_LIP - 1.6, LUZ_ROOF_LIP + 0.5, LUZ_ROOF_LIP - 1.6, LUZ_ROOF_LIP + 0.5,
              faces=(1, 2, 4))
    for k in range(0, n, 2):
        m.beam("red_paint", (outer[k][0], LUZ_ROOF_EDGE + 0.4, outer[k][1]), (lip[k][0], LUZ_ROOF_LIP + 0.4, lip[k][1]), 0.6)
    # The four arches, two along the long sides and two across the ends, crowns 43 m up, hung to the roof by ties.
    for (x0, z0, x1, z1) in ((-78.0, -70.0, -78.0, 70.0), (78.0, -70.0, 78.0, 70.0), (-40.0, -105.0, 40.0, -105.0), (-40.0, 105.0, 40.0, 105.0)):
        base_y = 31.8
        pts = []
        for i in range(9):
            s = i / 8
            pts.append((x0 + (x1 - x0) * s, base_y + (LUZ_ARCH_TOP - base_y) * (1 - (2 * s - 1) ** 2), z0 + (z1 - z0) * s))
        for p, q in zip(pts, pts[1:]):
            m.beam("red_paint", p, q, 1.3)
        for i in (2, 4, 6):
            p = pts[i]
            m.beam("steel", p, (p[0], base_y - 0.5, p[2]), 0.35)
    _G["to_game_axes"](m, "estadio-da-luz")


# -----------------------------------------------------------------------------
# Gare do Oriente
# -----------------------------------------------------------------------------

ORIENTE = dict(width=78.0, length=260.0, deck=19.0, deck_thick=2.0, platform=0.9, tree_top=25.5, rim=31.5)


def gare_do_oriente(m):
    o = ORIENTE
    hw, hl = o["width"] / 2, o["length"] / 2
    deck = o["deck"]
    # The bridge: a deck on five rows of twinned concrete legs.
    m.box("concrete", -hw, hw, deck - o["deck_thick"], deck, -hl, hl)
    for x in (-31.2, -15.6, 0.0, 15.6, 31.2):
        for k in range(9):
            z = -hl + 1.6 + (o["length"] - 3.2) * k / 8
            for s in (-1, 1):
                m.beam("concrete_light", (x + s * 3.4, 0.0, z), (x + s * 0.7, deck - o["deck_thick"], z), 1.5)
    # The concourse under the deck, with its glass hall.
    m.box("concrete_dark", -23.0, 23.0, 0.0, 0.4, -45.0, 45.0)
    m.box("glass", -22.0, 22.0, 0.4, 8.6, -44.0, 44.0)
    m.box("concrete_light", -23.0, 23.0, 8.6, 9.2, -45.0, 45.0)
    # Eight tracks on four platforms: track, platform, track.
    for c in (-29.25, -9.75, 9.75, 29.25):
        m.box("concrete_light", c - 4.0, c + 4.0, deck, deck + o["platform"], -hl + 1.0, hl - 1.0)
        for s in (-1, 1):
            tx = c + s * 5.75
            m.box("gravel", tx - 1.75, tx + 1.75, deck, deck + 0.25, -hl, hl)
            sleepers_z(m, tx, deck + 0.27, -hl, hl)                                          # #988
            for r in (-0.72, 0.72):
                m.box("iron", tx + r - 0.07, tx + r + 0.07, deck + 0.25, deck + 0.4, -hl, hl)
        # a stair and lift house on each platform at the middle
        m.box("glass", c - 2.5, c + 2.5, deck + o["platform"], deck + 4.5, -3.0, 3.0)
        m.box("steel", c - 2.8, c + 2.8, deck + 4.5, deck + 4.9, -3.3, 3.3)
    # The canopy: a "tree" on each platform every 16.25 m: a trunk, four forks and a glass funnel.
    bay = o["length"] / 16
    for c in (-29.25, -9.75, 9.75, 29.25):
        for k in range(16):
            z = -hl + bay * (k + 0.5)
            if abs(z) < 4.0:
                continue
            m.beam("steel", (c, deck + o["platform"], z), (c, o["tree_top"], z), 0.9)
            corners = [(c - 9.75, z - bay / 2), (c + 9.75, z - bay / 2), (c + 9.75, z + bay / 2), (c - 9.75, z + bay / 2)]
            for px, pz in corners:
                m.beam("steel", (c, o["tree_top"], z), (px, o["rim"], pz), 0.35)
            # the funnel's rim: a steel beam along its low-Z and low-X edges (its neighbours draw the others)
            m.beam("steel", (corners[0][0], o["rim"], corners[0][1]), (corners[1][0], o["rim"], corners[1][1]), 0.45)
            m.beam("steel", (corners[0][0], o["rim"], corners[0][1]), (corners[3][0], o["rim"], corners[3][1]), 0.45)
            pts = [(c, o["tree_top"] + 0.2, z)] + [(px, o["rim"], pz) for px, pz in corners]
            m.solid("glass", pts, [(0, 1, 2), (0, 2, 3), (0, 3, 4), (0, 4, 1), (1, 2, 3, 4)])


# -----------------------------------------------------------------------------
# Pavilhão de Portugal
# -----------------------------------------------------------------------------

PAV = dict(brick=14.5, main=11.0, low=10.3, thick=0.25, x0=-29.8, x1=20.5, z0=16.1, z1=77.5)


def pavilhao_de_portugal(m):
    p = PAV
    h = p["main"]
    wall = "whitewash"
    # The main building from the OSM plan (two floors) round its courtyard (12.8 x 15.3 m), as boxes.
    for x0, x1, z0, z1 in ((-42.8, -7.2, -88.0, -65.6), (4.4, 42.8, -86.0, -65.6), (-42.8, 26.6, -65.6, -38.5), (-42.8, -6.3, -38.5, -23.2),
                           (6.5, 26.6, -38.5, -23.2), (-42.8, 26.6, -23.2, 3.5)):
        m.box(wall, x0, x1, 0.0, h, z0, z1)
        m.box("concrete_light", x0, x1, h, h + 0.4, z0, z1)
    # The taller brick that holds the sheet's near edge, and the far brick.
    m.box("concrete_light", -31.6, 26.7, 0.0, p["brick"], 3.5, p["z0"])
    m.box("concrete_light", -31.0, 22.0, 0.0, p["brick"], p["z1"], 88.2)
    # The plaza's paving and its pair of low steps to the street.
    m.box("paving", p["x0"], p["x1"], 0.0, 0.12, p["z0"], p["z1"])
    for k in range(3):
        m.box("concrete_light", p["x0"] - 0.6 * (k + 1), p["x0"] - 0.6 * k, 0.0, 0.36 - 0.12 * k, p["z0"], p["z1"])
        m.box("concrete_light", p["x1"] + 0.6 * k, p["x1"] + 0.6 * (k + 1), 0.0, 0.36 - 0.12 * k, p["z0"], p["z1"])
    # The sheet: a catenary in Z from the top of one brick to the top of the other, 50 m across, 20 cm thick,
    # its ends resting 1.8 m on each brick.
    span = p["z1"] - p["z0"]
    sag = p["brick"] - p["low"]

    def y_at(z):
        s = (min(max(z, p["z0"]), p["z1"]) - p["z0"]) / span * 2 - 1
        return p["low"] + sag * (math.cosh(2.2 * s) - 1.0) / (math.cosh(2.2) - 1.0)

    n = 30
    for i in range(n):
        za = p["z0"] - 1.8 + (span + 3.6) * i / n
        zb = p["z0"] - 1.8 + (span + 3.6) * (i + 1) / n
        ya, yb = y_at(za), y_at(zb)
        pts = [(p["x0"], ya, za), (p["x1"], ya, za), (p["x1"], yb, zb), (p["x0"], yb, zb),
               (p["x0"], ya + p["thick"], za), (p["x1"], ya + p["thick"], za), (p["x1"], yb + p["thick"], zb), (p["x0"], yb + p["thick"], zb)]
        c = _mean(pts)
        for f in _BAND:
            m.face("concrete", [pts[i] for i in f], c)
    # Windows: two rows on the long walls.
    for y0 in (3.0, 7.0):
        for z in range(-84, 0, 6):
            wall_quad(m, "window", (-42.85, z), (-42.85, z + 3.0), y0, y0 + 2.2, (-1, 0))
        for z in range(-62, 0, 6):
            wall_quad(m, "window", (26.65, z), (26.65, z + 3.0), y0, y0 + 2.2, (1, 0))
        for x in range(-40, -8, 6):
            wall_quad(m, "window", (x, -88.05), (x + 3.0, -88.05), y0, y0 + 2.2, (0, -1))
    for y0 in (3.0, 7.0):
        for z in (-84.0, -78.0, -72.0, -68.0):
            wall_quad(m, "window", (42.85, z), (42.85, z + 3.0), y0, y0 + 2.2, (1, 0))
        for z in range(-36, -24, 6):
            wall_quad(m, "window", (-6.35, z), (-6.35, z + 3.0), y0, y0 + 2.2, (1, 0))
            wall_quad(m, "window", (6.55, z), (6.55, z + 3.0), y0, y0 + 2.2, (-1, 0))
        for x in (-4.0, 2.0):
            wall_quad(m, "window", (x, -38.55), (x + 3.0, -38.55), y0, y0 + 2.2, (0, 1))
            wall_quad(m, "window", (x, -23.15), (x + 3.0, -23.15), y0, y0 + 2.2, (0, -1))
    # Tall slit openings on the bricks' faces to the plaza.
    for x in range(-27, 20, 5):
        wall_quad(m, "window", (x, p["z0"] + 0.02), (x + 1.6, p["z0"] + 0.02), 1.0, 11.0, (0, 1))
        wall_quad(m, "window", (x, p["z1"] - 0.02), (x + 1.6, p["z1"] - 0.02), 1.0, 11.0, (0, -1))
    # The doors of the bricks onto the plaza.
    wall_quad(m, "door", (-2.0, p["z0"] + 0.02), (2.0, p["z0"] + 0.02), 0.0, 4.0, (0, 1))
    wall_quad(m, "door", (-2.0, p["z1"] - 0.02), (2.0, p["z1"] - 0.02), 0.0, 4.0, (0, -1))
    _G["to_game_axes"](m, "pavilhao-de-portugal")


# -----------------------------------------------------------------------------
# MEO Arena
# -----------------------------------------------------------------------------

# The oval hall of the OSM outline (way 821784762) in the model's axes (+Z south, +X west), without the stair
# recesses; the lower east hall is MEO_HALL_EAST.
MEO_HALL = [(-57.0, 62.0), (-32.6, 71.9), (-6.9, 75.1), (5.0, 75.2), (37.1, 71.6), (56.0, 65.8), (74.1, 57.1), (94.0, 43.3), (103.2, 34.0),
            (112.3, 18.3), (116.0, 5.5), (115.9, -4.7), (111.3, -17.7), (98.7, -37.2), (87.1, -47.2), (70.2, -58.2), (57.8, -64.1),
            (46.8, -68.3), (27.7, -73.0), (7.2, -75.2), (-11.0, -75.1), (-30.4, -72.8), (-50.5, -66.3), (-56.3, -63.8)]
MEO_HALL_EAST = (-113.9, -56.5, -52.5, 49.9)
MEO = dict(eave=13.5, ridge=33.0, cx=30.0)


def meo_dome_y(x, z):
    k = MEO["ridge"] - MEO["eave"]
    cx = MEO["cx"]
    th = math.atan2(z, x - cx)
    r = math.hypot(x - cx, z) / radial([(px - cx, pz) for px, pz in MEO_HALL], th)
    return MEO["eave"] + k * (1.0 - min(r, 1.0) ** 2)


def meo_arena(m):
    cx, eave = MEO["cx"], MEO["eave"]
    n = 40
    H = polar_ring(MEO_HALL, n, cx, 0.0)
    # The steps all round, then the wall: concrete, with a glazed band on the south side.
    ring_band(m, "concrete_light", offset_ring(H, 3.0, cx, 0.0), offset_ring(H, 1.5, cx, 0.0), 0.0, 0.5, 0.0, 0.5, faces=(1, 2))
    ring_band(m, "concrete_light", offset_ring(H, 1.5, cx, 0.0), H, 0.0, 1.0, 0.0, 1.0, faces=(1, 2))
    for i in range(n):
        p, q = H[i], H[(i + 1) % n]
        mid = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2)
        out = (mid[0] - cx, mid[1])
        south = mid[1] > 15.0
        wall_quad(m, "concrete_light", p, q, 1.0, 3.0, out)
        wall_quad(m, "glass" if south else "concrete", p, q, 3.0, 11.0, out)
        wall_quad(m, "concrete_light", p, q, 11.0, eave, out)
    # The low-slung dome: a paraboloid from the eaves to the ridge, in rings.
    rs = (0.0, 0.2, 0.4, 0.55, 0.7, 0.82, 0.92, 1.0)

    def at(r, k):
        x, z = H[k % n]
        return (cx + (x - cx) * r, 0.0, z * r)

    k_dome = MEO["ridge"] - eave

    def pt(r, k):
        x, _, z = at(r, k)
        return (x, eave + k_dome * (1.0 - r * r), z)

    apex = pt(0.0, 0)
    for k in range(n):
        m.face("zinc", [apex, pt(rs[1], k + 1), pt(rs[1], k)], (apex[0], apex[1] - 1.0, apex[2]))
    for i in range(1, len(rs) - 1):
        for k in range(n):
            pts = [pt(rs[i], k), pt(rs[i], k + 1), pt(rs[i + 1], k + 1), pt(rs[i + 1], k)]
            c = _mean(pts)
            m.face("zinc", pts, (c[0], c[1] - 1.0, c[2]))
    # Ventilation outlets along the ridge.
    for x in (-5.0, 22.0, 50.0, 76.0):
        y = meo_dome_y(x, 0.0)
        m.box("steel", x - 2.0, x + 2.0, y - 0.3, y + 1.8, -1.2, 1.2)
    # The lower hall to the east and its glazing.
    x0, x1, z0, z1 = MEO_HALL_EAST
    m.box("concrete", x0, x1, 0.0, 9.0, z0, z1)
    m.box("zinc", x0 - 0.3, x1, 9.0, 9.5, z0 - 0.3, z1 + 0.3)
    for z in range(-48, 46, 8):
        wall_quad(m, "glass", (x0 - 0.02, z), (x0 - 0.02, z + 5.0), 2.5, 7.5, (-1, 0))
    for x in range(-110, -60, 9):
        wall_quad(m, "glass", (x, z1 + 0.02), (x + 6.0, z1 + 0.02), 2.5, 7.5, (0, 1))
    _G["to_game_axes"](m, "meo-arena")


# -----------------------------------------------------------------------------
# Arquivo Nacional da Torre do Tombo
# -----------------------------------------------------------------------------

TOMBO = dict(height=21.0, base=6.0, central=17.0, xo=46.2, xi=15.2, z0=-57.0, z1=70.7)


def torre_do_tombo(m):
    t = TOMBO
    h, base = t["height"], t["base"]
    xo, xi, z0, z1 = t["xo"], t["xi"], t["z0"], t["z1"]
    # The two wings on their plinths, the central body and the rear tab.
    for sx in (-1, 1):
        a, b = sorted((sx * xo, sx * xi))
        m.box("concrete", a - 1.5, b + 1.5, 0.0, 1.0, z0 - 1.5, z1 + 1.5)
        m.box("concrete_dark", a - 0.8, b + 0.8, 1.0, base, z0 - 0.8, z1 + 0.8)
        m.box("whitewash", a, b, base, h, z0, z1)
        m.box("concrete_light", a - 0.4, b + 0.4, h, h + 0.6, z0 - 0.4, z1 + 0.4)
    m.box("concrete", -xi, xi, 0.0, 1.0, -14.0, 28.0)
    m.box("concrete_dark", -xi, xi, 1.0, base, -14.0, 28.0)
    m.box("whitewash", -xi, xi, base, t["central"], -14.0, 28.0)
    m.box("concrete_light", -xi, xi, t["central"], t["central"] + 0.5, -14.0, 28.0)
    m.box("concrete_dark", -1.4, 21.6, 0.0, base, -70.7, z0)
    m.box("whitewash", -1.4, 21.6, base, 12.0, -70.7, z0)
    m.box("concrete_light", -1.4, 21.6, 12.0, 12.5, -70.7, z0)
    # Small square windows, three rows, on the wings' long faces and the central body.
    for y0 in (9.5, 13.0, 16.5):
        for z in range(-54, 68, 6):
            for x, d in ((-xo - 0.02, -1), (-xi + 0.02, 1), (xi - 0.02, -1), (xo + 0.02, 1)):
                wall_quad_x(m, "window", x, z, z + 1.4, y0, y0 + 1.4, d)
        for z in range(-12, 26, 6):
            for x, d in ((-xi - 0.02, -1), (xi + 0.02, 1)):
                wall_quad_x(m, "window", x, z, z + 1.4, y0, y0 + 1.4, d)
    # A T-shaped buttress in the middle of each wing's end facades, and two gargoyles each.
    for sx in (-1, 1):
        cxm = sx * (xo + xi) / 2
        for zf, d in ((z1, 1), (z0, -1)):
            m.box("concrete_light", cxm - 1.2, cxm + 1.2, base, h, zf if d > 0 else zf - 1.3, zf + 1.3 if d > 0 else zf)
            m.box("concrete_light", cxm - 4.2, cxm + 4.2, h - 2.4, h, zf if d > 0 else zf - 1.3, zf + 1.3 if d > 0 else zf)
            for gx in (-2.8, 2.8):
                a = (cxm + gx, h - 5.0, zf + d * 0.2)
                b = (cxm + gx, h - 5.6, zf + d * 2.8)
                m.beam("concrete_dark", a, b, 0.7)
    # The entrance doors on the south facade.
    for sx in (-1, 1):
        cxm = sx * (xo + xi) / 2
        wall_quad(m, "door", (cxm - 1.6, z1 + 0.05), (cxm + 1.6, z1 + 0.05), base - 0.0, base + 3.6, (0, 1))
    _G["to_game_axes"](m, "arquivo-nacional-da-torre-do-tombo")


def wall_quad_x(m, mat, x, za, zb, y0, y1, d):
    """A quad on a wall of constant x, facing d (+1 or -1) along X."""
    quad(m, mat, [(x, y0, za), (x, y0, zb), (x, y1, zb), (x, y1, za)], (d, 0.0, 0.0))


# -----------------------------------------------------------------------------
# Oceanário de Lisboa
# -----------------------------------------------------------------------------

# The OSM outlines (relation 3084517's parts) in real axes (+Z 359.7 degrees, +X a right angle clockwise from it), about
# the middle of their bounds, rounded to 0.1 m, collinear points dropped.
OCEAN_MAIN = [(3.4, 45.1), (3.4, 49.9), (-3.4, 49.9), (-3.4, 45.0), (-7.7, 45.0), (-7.8, 46.0), (-7.8, 47.1), (-36.2, 47.1),
              (-36.2, 75.6), (-38.5, 75.6), (-38.5, 79.6), (-33.0, 79.6), (-32.9, 87.3), (-38.4, 87.3), (-38.4, 91.3), (-36.2, 91.3),
              (-36.2, 119.8), (-7.8, 119.8), (-7.8, 122.1), (-3.9, 122.1), (-3.9, 116.7), (3.9, 116.7), (3.9, 122.1), (7.9, 122.1),
              (7.8, 121.0), (7.8, 119.9), (36.2, 119.8), (36.1, 91.4), (38.4, 91.4), (38.4, 87.3), (33.1, 87.3), (33.1, 79.8),
              (38.5, 79.7), (38.5, 75.8), (36.1, 75.8), (36.1, 47.1), (8.0, 47.1), (8.0, 45.1)]
OCEAN_TANK = [(-13.4, 75.9), (-7.7, 70.2), (0.0, 68.3), (7.6, 70.5), (13.4, 75.6), (15.3, 83.6), (13.1, 91.1), (7.6, 96.8),
              (0.1, 98.9), (-7.7, 96.8), (-13.1, 91.2), (-15.2, 83.6)]
OCEAN_ROOFS = [
    [(37.3, 91.4), (37.3, 121.0), (7.8, 121.0), (7.8, 99.3), (9.4, 99.2), (11.1, 98.7), (12.4, 97.9), (13.3, 97.2), (14.4, 96.2),
     (15.3, 94.7), (15.6, 93.5), (15.7, 92.7), (16.0, 91.4)],
    [(8.0, 46.1), (37.3, 46.2), (37.3, 75.8), (15.5, 75.8), (15.5, 74.5), (15.2, 73.1), (14.5, 71.6), (13.5, 70.2), (12.5, 69.3),
     (11.2, 68.5), (9.8, 68.0), (7.7, 67.6)],
    [(-15.7, 91.2), (-15.5, 93.0), (-15.2, 94.4), (-14.5, 95.7), (-13.5, 96.9), (-12.6, 97.8), (-11.4, 98.4), (-10.3, 98.9),
     (-9.3, 99.1), (-7.8, 99.3), (-7.8, 121.0), (-37.3, 120.9), (-37.4, 91.3)],
    [(-15.5, 75.6), (-37.3, 75.6), (-37.3, 46.0), (-7.8, 46.0), (-7.8, 67.7), (-9.4, 67.9), (-10.9, 68.4), (-12.2, 69.1),
     (-13.2, 70.0), (-14.2, 71.3), (-14.9, 72.4), (-15.2, 73.2), (-15.5, 74.2)],
]
OCEAN_LAND = [(15.8, -102.2), (16.2, -91.4), (12.3, -91.3), (12.6, -85.6), (3.2, -85.1), (3.2, -12.4), (5.3, -12.4), (5.5, -5.7),
              (18.1, -6.4), (18.2, -5.0), (22.0, -5.3), (21.5, -12.9), (30.8, -13.3), (24.8, -102.7)]
OCEAN_MAR = [(2.9, -92.7), (5.7, -92.9), (6.1, -85.3), (10.1, -85.5), (9.7, -93.1), (15.6, -93.5), (14.7, -106.0), (27.5, -110.0),
             (26.8, -122.1), (-7.4, -119.9), (-7.6, -101.4)]
# The walkway (way 34704812): x -3.2 to 3.3, from the land end (z -90.2) to the main building (z 45.0).
OCEAN = dict(water=-3.5, pier=1.0, band=9.0, top=14.0, tank_top=21.5, walk_z0=-90.2, walk_bend=-12.4, walk_z1=45.0,
             walk_low=6.0, walk_high=9.0, walk_h=3.0, walk_x0=-3.2, walk_x1=3.3, edge=7.7, land=12.0, mar=9.0)


def window_bands(m, pts, bands, mat="window", margin=0.8, proud=0.05):
    """Window strips on every edge of a polygon longer than 4 m, just outside its walls."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 4.0:
            continue
        ux, uz = dx / length, dz / length
        out = (sign * uz, -sign * ux)                  # the right-hand normal of a counter-clockwise ring points out
        a = (p[0] + ux * margin + out[0] * proud, p[1] + uz * margin + out[1] * proud)
        b = (q[0] - ux * margin + out[0] * proud, q[1] - uz * margin + out[1] * proud)
        for y0, y1 in bands:
            wall_quad(m, mat, a, b, y0, y1, out)


def walk_piece(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections of the walkway: at za from ya0 to ya1, at zb from yb0 to yb1."""
    pts = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb), (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def ocean_walk_y(z):
    """The walkway's floor: level along the support building, then rising to the main building (estimates)."""
    o = OCEAN
    if z <= o["walk_bend"]:
        return o["walk_low"]
    return o["walk_low"] + (o["walk_high"] - o["walk_low"]) * (z - o["walk_bend"]) / (o["walk_z1"] - o["walk_bend"])


def oceanario(m):
    from landmarks_pt_monuments import prism
    o = OCEAN
    # The main building on its pier in the dock: the pier from the water, the walls, a blue band, the roof.
    prism(m, "concrete_dark", OCEAN_MAIN, o["water"], o["pier"])
    prism(m, "concrete_light", OCEAN_MAIN, o["pier"], o["band"])
    prism(m, "blue_paint", OCEAN_MAIN, o["band"], o["top"] - 1.0)
    prism(m, "trim_white", OCEAN_MAIN, o["top"] - 1.0, o["top"], roof="concrete")
    # The corner roofs over the four habitats, glass, and the central tank's drum rising through the middle.
    for roof in OCEAN_ROOFS:
        prism(m, "steel", roof, o["top"], o["top"] + 0.4, roof="glass")
    prism(m, "concrete_light", OCEAN_TANK, o["top"], 17.0)
    prism(m, "glass", OCEAN_TANK, 17.0, 20.0)
    prism(m, "trim_white", OCEAN_TANK, 20.0, o["tank_top"], roof="concrete")
    # The covered walkway: floor, glazed sides, roof; level along the support building, then rising over the water.
    x0, x1, h = o["walk_x0"], o["walk_x1"], o["walk_h"]
    cuts = [o["walk_z0"], o["walk_bend"], (o["walk_bend"] + o["walk_z1"]) / 2, o["walk_z1"]]
    for za, zb in zip(cuts, cuts[1:]):
        ya, yb = ocean_walk_y(za), ocean_walk_y(zb)
        walk_piece(m, "concrete", x0, x1, za, ya - 0.6, ya, zb, yb - 0.6, yb)
        walk_piece(m, "glass", x0, x0 + 0.15, za, ya, ya + h, zb, yb, yb + h)
        walk_piece(m, "glass", x1 - 0.15, x1, za, ya, ya + h, zb, yb, yb + h)
        walk_piece(m, "trim_white", x0 - 0.2, x1 + 0.2, za, ya + h, ya + h + 0.4, zb, yb + h, yb + h + 0.4)
    # Its columns: on the quay every 12 m, and two in the dock.
    for z in [o["walk_z0"] + 6.0 + 12.0 * k for k in range(7)] + [-1.0, 26.0]:
        foot = o["water"] if z > o["edge"] else 0.0
        m.box("concrete_light", -0.5, 0.5, foot, ocean_walk_y(z) - 0.6, z - 0.5, z + 0.5)
    # The support building and the Edifício do Mar on the quay, with window bands.
    prism(m, "concrete_light", OCEAN_LAND, 0.0, o["land"], roof="concrete")
    window_bands(m, OCEAN_LAND, [(1.0, 3.2), (4.8, 7.0), (8.6, 10.8)])
    prism(m, "whitewash", OCEAN_MAR, 0.0, o["mar"], roof="concrete")
    window_bands(m, OCEAN_MAR, [(0.6, 3.8)])
    _G["to_game_axes"](m, "oceanario-de-lisboa")


# -----------------------------------------------------------------------------
# Registration
# -----------------------------------------------------------------------------

def register(g):
    """Registers this module's assets with landmarks_portugal.py's landmark decorator, g["landmark"]."""
    _G.update(g)
    landmark, tables = g["landmark"], g["TABLES"]

    landmark("estadio-da-luz", "Estádio da Luz",
             "The Benfica stadium in Lisbon, opened in 2003 for Euro 2004 and holding 68 100: a steel-and-polycarbonate roof ring over three red tiers, "
             "hung from four red steel arches 43 m high, with red ribs and columns round its oval facade. The pitch is 105 by 68 m; a plaza and a ring road run round it.",
             "Estádio da Luz",
             dict(latitude=38.7526904, longitude=-9.1846893, heading_deg=336.0, osm="way/71229178"),
             storeys=6, jobs=300, visitors=0, basement_levels=0, depth_m=6.0, icon="landmark")(estadio_da_luz)
    tables["estadio-da-luz"] = "\n".join([
        "[attraction]", 'kind = "venue"', 'points = "auto"', "capacity = 68100", "open = 18.0", "close = 23.0",
        'days = "sat,sun"', "ticket = 40", "stay = 180", "outdoor = true", 'owner = "private"', ""])

    # Generic since #917 (generic_landmarks.py): drawn from Lisbon's Gare do Oriente (way/1437052582), no real place now.
    landmark("canopied-station", "Canopied Station",
             "A railway station of eight tracks on four platforms 19 m over the street, on a 78 by 260 m bridge of concrete arches, "
             "under a forest of steel-and-glass canopies, with a glazed concourse below.",
             None,
             None,
             storeys=3, jobs=80, visitors=0, basement_levels=0, depth_m=4.0, icon="landmark")(gare_do_oriente)

    landmark("pavilhao-de-portugal", "Portugal Pavilion",
             "Álvaro Siza Vieira's pavilion for Expo 98 at Parque das Nações: a two-storey building round a courtyard whose ceremonial plaza is covered by a 20 cm sheet of "
             "prestressed concrete, 65 by 50 m, hanging in a catenary between two blocks like a sheet of paper between two bricks, with at least 10 m of clearance. The plaza faces south.",
             "Pavilhão de Portugal",
             dict(latitude=38.7662636, longitude=-9.0950774, heading_deg=183.5, osm="relation/3266709"),
             storeys=2, jobs=20, visitors=20, basement_levels=0, depth_m=3.0, icon="landmark")(pavilhao_de_portugal)

    landmark("meo-arena", "MEO Arena",
             "The multi-purpose arena of Parque das Nações, built as the Pavilhão Atlântico for Expo 98 by Regino Cruz with SOM: a low-slung dome on glulam girders 150 m long, shaped like a ship's hull, "
             "over a main floor 6.4 m below the street, for about 20 000 people at a concert. Its glazed front faces south.",
             "MEO Arena",
             dict(latitude=38.7684694, longitude=-9.0938956, heading_deg=184.5, osm="way/821784762"),
             storeys=3, jobs=200, visitors=0, basement_levels=1, depth_m=8.0, icon="landmark")(meo_arena)
    tables["meo-arena"] = "\n".join([
        "[attraction]", 'kind = "venue"', 'points = "auto"', "capacity = 20000", "open = 19.0", "close = 23.5",
        'days = "daily"', "ticket = 45", "stay = 180", "outdoor = false", 'owner = "private"', ""])

    landmark("arquivo-nacional-da-torre-do-tombo", "Torre do Tombo National Archive",
             "Portugal's national archive in Lisbon's University City, opened in 1990 and designed by Arsénio Cordeiro: a white, fortress-like building in the plan of an H, two wings on heavy bases "
             "joined by a central body, with small square windows, a T-shaped buttress at the middle of each end and eight gargoyles. Its principal facade faces south-south-east.",
             "Arquivo Nacional da Torre do Tombo",
             dict(latitude=38.7547008, longitude=-9.1564706, heading_deg=158.0, osm="way/54753984"),
             storeys=6, jobs=150, visitors=0, basement_levels=1, depth_m=6.0, icon="landmark")(torre_do_tombo)
    landmark("oceanario-de-lisboa", "Lisbon Oceanarium",
             "Lisbon's aquarium at Parque das Nações, built for Expo 98 to Peter Chermayeff's design on a pier in the Doca dos Olivais: the main building over the water holds "
             "the central tank of 5 000 m3, the Global Ocean, with four habitats round it under glass roofs. A covered walkway crosses the water to the buildings on the quay, "
             "the support building and the Edifício do Mar of 2011 with the reception and the temporary exhibitions. Its main building lies to the north.",
             "Oceanário de Lisboa",
             dict(latitude=38.7627681, longitude=-9.0937120, heading_deg=359.7, osm="relation/3084517"),
             # Its pier stands in the dock from the water, 3.5 m below the quay: the depth tunnels must keep clear of.
             storeys=3, jobs=150, visitors=0, basement_levels=0, depth_m=-OCEAN["water"], icon="landmark")(oceanario)
    # Hours from OSM (relation 3084517: Mo-Su 10:00-18:00); the ticket, the capacity (about a million a year) and the stay are estimates.
    tables["oceanario-de-lisboa"] = "\n".join([
        "[attraction]", 'kind = "museum"', 'points = "auto"', "capacity = 4000", "open = 10.0", "close = 18.0",
        'days = "daily"', "ticket = 25", "stay = 150", "outdoor = false", ""])
