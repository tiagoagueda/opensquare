"""The Mosteiro dos Jerónimos, Lisbon, as a site of three buildings for core.landmarks-portugal (#1682).

Part of Tools/assets/landmarks_portugal.py, which calls register() with its own globals. It was one model (#897); each
building is now an asset of its own, redrawn on its OpenStreetMap outline (relation 3258300 and its parts), in one frame:
the point 38.6978358, -9.2066452 (the middle of the monastery's outline), +Z out of the south front (162 degrees), +X a
right angle clockwise from it, to the west. Each piece is moved to the middle of its own bounds, mirrored for the game
and located there (Kit.finish, Kit.origin_at), so together they stand as the real ones do.

- Church of Santa Maria de Belém (relation 11318402), the main piece under the site's old id: the tower on the south-west
  corner with its octagonal belfry and dome, the nave's south wall with its cresting, pinnacles and João de Castilho's
  south portal (1516-1518; 32 m high and 12 m wide, Wikipedia), the transept with the chapel that stands out from it to
  the south (x -108..-122.5, z 65), Jerónimo de Ruão's plain chancel (1571) and the porch at the west door (relation
  11318514). The portal is in the middle of the nave's wall, x -91, between two tall windows, as every photograph has it:
  the old model had put it on the transept's chapel, and a lantern over the crossing that is not there.
- The cloister (relation 11318401's east part, x -40..-126, z -34..24): two storeys of arcade round a garden with its
  corners cut (41 x 42 m, OSM), under tiled roofs. The old model had it 17 m too far east and square, with a west range
  of its own beside it that does not exist. The buildings that go on north of it (relations 11317878 and 11317879) are
  not part of the landmark, as before.
- The west wing (x -43..148): the monks' dormitory, 22 bays of glazed arches under a floor of round-headed windows,
  rebuilt in the 19th century with a taller middle, and a pair of slender spired turrets at each end; behind it the ranges
  round the court. It holds the Museu de Marinha and the Museu Nacional de Arqueologia. The old model's copper dome at the
  west end is not there: the dome in the photographs is the planetarium's, across the street.

Heights are read off Wikimedia Commons photographs taken from the Padrão dos Descobrimentos, level with the front
("Panorama of Jerónimos Monastery (edited)"), scaled by the 186 m between the two pairs of turrets in OSM: the wing's
cornice 17 m and ridge 21 m, its middle 27 m, the turrets 36 m, the church's wall 27 m and its cresting 29 m, the belfry's
finial 47 m, the chapel 18 m, the chancel 23.5 m. The backs of the buildings, the court's ranges (15 m) and the roofs'
pitch are estimates.

Visitors: the 3 000 a day of the one model are shared out (an estimate): the church, which is free, 1 000; the cloister,
18 euros, closed on Mondays, 1 700; the Museu de Marinha, 8 euros, daily, 300 (a 2026 visitors' guide, Visit Lisboa).
A site is one attraction in the game, on the terms of the piece with the most points: the cloister.
"""

import math

from landmark_kit import poly_prism
from landmarks_pt_praca import Front

CHURCH = "mosteiro-dos-jeronimos"
CLOISTER = "mosteiro-dos-jeronimos-claustro"
WING = "mosteiro-dos-jeronimos-ala-dos-museus"

AT = (38.6978358, -9.2066452, 162.0)

STONE, TRIM, SHADE, TILE = "render_cream", "concrete_light", "concrete", "terracotta"


# -----------------------------------------------------------------------------
# Helpers
# -----------------------------------------------------------------------------

def pinnacle(m, x, z, y0, y1, w):
    """A square shaft from y0 with a tall point on it, y1 at its tip."""
    ys = y0 + (y1 - y0) * 0.45
    m.cbox(TRIM, x, z, w, w, y0, ys)
    m.cbox(TRIM, x, z, w * 1.35, w * 1.35, ys, ys + w * 0.25)
    m.pyramid_roof(TRIM, x - w * 0.5, x + w * 0.5, z - w * 0.5, z + w * 0.5, ys + w * 0.25, y1 - ys - w * 0.25)


def arched(f, c, w, y0, y1, frame=0.35, proud=0.22, mullions=0, glass="window", seg=6):
    """A round-headed window or door of width w about u = c, from y0 to the crown y1: its stone frame and its pane."""
    def outline(r, low, spring):
        return [(c - r, low), (c + r, low)] + [(c + r * math.cos(math.pi * i / seg), spring + r * math.sin(math.pi * i / seg)) for i in range(seg + 1)]
    r = w / 2
    spring = y1 - r
    f.poly(TRIM, outline(r + frame, y0 - 0.25, spring), -0.05, proud)
    pts = outline(r, y0, spring)
    f.m.face(glass, [f.at(u, y, proud + 0.07) for u, y in pts], f.at(c, spring, proud - 1.0))
    for k in range(mullions):
        u = c - r + w * (k + 1) / (mullions + 1)
        top = spring + math.sqrt(max(0.0, r * r - (u - c) ** 2))
        f.box(TRIM, u - 0.09, u + 0.09, y0, top, proud, proud + 0.16)


def cresting(f, u0, u1, y, h=1.5, pitch=1.7):
    """The openwork along the top of a wall: a low parapet and a row of points."""
    f.box(TRIM, u0, u1, y, y + h * 0.4, -0.6, 0.15)
    n = max(1, round((u1 - u0) / pitch))
    for k in range(n):
        c = u0 + (u1 - u0) * (k + 0.5) / n
        w = pitch * 0.34
        f.poly(TRIM, [(c - w, y + h * 0.4), (c + w, y + h * 0.4), (c + w * 0.8, y + h * 0.75), (c, y + h), (c - w * 0.8, y + h * 0.75)], -0.35, -0.1)


def octagon(cx, cz, r):
    return [(cx + r * math.cos(math.pi * (2 * i + 1) / 8), cz + r * math.sin(math.pi * (2 * i + 1) / 8)) for i in range(8)]


def buttress(m, x, z0, z1, top, tip, w=1.5):
    """A pier against a south wall, stepped once, with its pinnacle."""
    m.box(STONE, x - w / 2, x + w / 2, 0.0, top * 0.62, z0, z1)
    m.box(STONE, x - w * 0.42, x + w * 0.42, top * 0.62, top, z0, z1 - 0.4)
    pinnacle(m, x, (z0 + z1) / 2 - 0.1, top, tip, w * 0.62)


def saint(m, x, z, y, h):
    """A figure under its canopy on the portal."""
    m.frustum(TRIM, x, z, h * 0.17, h * 0.1, y, y + h * 0.78, seg=6)
    m.ellipsoid(TRIM, x, y + h * 0.87, z, h * 0.08, h * 0.1, h * 0.08, seg=6, rings=4)
    m.frustum(TRIM, x, z, h * 0.22, 0.0, y + h * 1.05, y + h * 1.55, seg=6)


# -----------------------------------------------------------------------------
# The church
# -----------------------------------------------------------------------------

NAVE_N, NAVE_S = 24.3, 51.6
WALL = 27.0


def church(m, lights):
    south = Front(m, 0.0, NAVE_S, (-1.0, 0.0), (0.0, 1.0))          # u runs east: u = -x
    # The nave, between the west towers and the transept.
    m.box(STONE, -103.0, -63.5, 0.0, WALL, NAVE_N, NAVE_S)
    m.gable_roof(TILE, -104.0, -62.5, NAVE_N + 0.5, NAVE_S - 0.8, WALL, 2.6, along="x")
    south.box(TRIM, 63.5, 103.0, WALL - 0.6, WALL, 0.0, 0.35)
    cresting(south, 63.5, 103.0, WALL, 2.0)
    south.box(TRIM, 63.5, 103.0, 0.0, 1.2, 0.0, 0.3)
    for y0, y1 in ((5.0, 10.2), (15.4, 21.4)):
        arched(south, 69.5, 2.1, y0, y1, frame=0.5, mullions=1)
    for u in (79.6, 100.2):
        arched(south, u, 2.9, 7.6, 22.4, frame=0.8, proud=0.3, mullions=2)
    for x in (-64.4, -74.6):
        buttress(m, x, NAVE_S, NAVE_S + 1.7, WALL, 32.2)
    north = Front(m, 0.0, NAVE_N, (-1.0, 0.0), (0.0, -1.0))
    for u in (71.0, 81.0, 91.0):
        arched(north, u, 1.8, 19.4, 23.6)
    portal(m, south)
    west_front(m, lights)
    transept(m)
    porch(m)
    for x in (-86.0, -96.0):
        lights.append(("warm", x, 1.0, NAVE_S + 5.0))
    lights.append(("warm", -57.7, 1.0, 58.0))


def portal(m, south):
    """The south portal, x -91: a round doorway of two doors, Our Lady above it, tiers of saints in the piers at each side,
    a window, and the archangel's pinnacle over the cresting."""
    c = 91.0
    south.box(STONE, c - 6.0, c + 6.0, 0.0, 24.6, 0.0, 1.5)
    south.box(TRIM, c - 6.6, c + 6.6, 0.0, 0.6, 0.0, 3.4)
    for s in (-1, 1):
        u = c + s * 5.3
        m.box(STONE, -u - 0.95, -u + 0.95, 0.6, 27.6, NAVE_S, NAVE_S + 2.5)
        pinnacle(m, -u, NAVE_S + 1.3, 27.6, 33.6, 1.1)
        for y in (3.0, 9.6, 16.2):
            saint(m, -u, NAVE_S + 2.9, y, 2.9)
            m.cbox(TRIM, -u, NAVE_S + 2.8, 1.5, 1.0, y - 0.5, y)
        u = c + s * 3.6
        m.box(STONE, -u - 0.6, -u + 0.6, 10.6, 25.4, NAVE_S + 1.4, NAVE_S + 2.1)
        for y in (13.0, 18.4):
            saint(m, -u, NAVE_S + 2.4, y, 2.5)
        pinnacle(m, -u, NAVE_S + 1.7, 25.4, 29.4, 0.8)
    # The doorway: rings of carving stepping out, two doors and the pier between them with Prince Henry.
    for r0, r1, d in ((3.2, 3.7, 1.9), (3.7, 4.2, 2.3), (4.2, 4.6, 2.6)):
        south.ring(TRIM, c, r0, r1, 6.0, 1.4, d, seg=10)
        for s in (-1, 1):
            south.box(TRIM, *sorted((c + s * r0, c + s * r1)), 0.6, 6.0, 1.4, d)
    arched(south, c, 6.2, 0.7, 9.1, frame=0.1, proud=1.56, glass="concrete_dark", seg=10)
    for s in (-1, 1):
        arched(south, c + s * 1.45, 2.1, 0.7, 5.6, frame=0.2, proud=1.7, glass="door")
    south.box(TRIM, c - 0.32, c + 0.32, 0.6, 6.2, 1.5, 2.1)
    saint(m, -c, NAVE_S + 2.5, 3.0, 2.0)
    south.poly(TRIM, [(c - 2.6, 6.4), (c + 2.6, 6.4), (c + 1.6, 8.5), (c - 1.6, 8.5)], 1.6, 1.85)      # the tympanum
    saint(m, -c, NAVE_S + 2.6, 11.2, 3.0)                                                             # Our Lady of Belém
    arched(south, c, 2.5, 16.2, 21.8, frame=0.7, proud=1.8, mullions=1)
    m.box(STONE, -c - 0.7, -c + 0.7, 24.6, 28.6, NAVE_S + 0.2, NAVE_S + 1.6)
    saint(m, -c, NAVE_S + 1.9, 24.6, 2.2)
    pinnacle(m, -c, NAVE_S + 0.9, 28.6, 34.6, 1.2)
    m.box(TRIM, -c - 0.1, -c + 0.1, 34.4, 36.0, NAVE_S + 0.8, NAVE_S + 1.0)
    m.box(TRIM, -c - 0.55, -c + 0.55, 35.1, 35.35, NAVE_S + 0.8, NAVE_S + 1.0)


def west_front(m, lights):
    west = Front(m, -52.0, 0.0, (0.0, 1.0), (1.0, 0.0))             # u = z
    # The bell tower's square base on the south corner, the shorter north one, and the gable wall with the rose between.
    m.box(STONE, -64.0, -52.0, 0.0, 28.6, 41.6, 53.4)
    m.box(STONE, -64.0, -52.0, 0.0, WALL + 0.8, NAVE_N, 33.8)
    m.box(STONE, -64.0, -53.2, 0.0, WALL - 1.0, 33.8, 41.6)
    m.gable_roof(TILE, -64.0, -53.4, 33.8, 41.6, WALL - 1.0, 1.6, along="x")
    m.tube(TRIM, (-53.2, 20.0, 37.7), (-52.9, 20.0, 37.7), 2.7, 2.7, seg=14)
    m.tube("window", (-52.9, 20.0, 37.7), (-52.82, 20.0, 37.7), 2.1, 2.1, seg=14)
    for k in range(6):
        a = math.pi * k / 6
        m.beam(TRIM, (-52.8, 20.0 - 2.1 * math.sin(a), 37.7 - 2.1 * math.cos(a)), (-52.8, 20.0 + 2.1 * math.sin(a), 37.7 + 2.1 * math.cos(a)), 0.16)
    rows = Front(m, -53.2, 0.0, (0.0, 1.0), (1.0, 0.0))
    cresting(rows, 33.8, 41.6, WALL - 1.0, 1.8)
    base = Front(m, 0.0, 53.4, (-1.0, 0.0), (0.0, 1.0))
    for f, c in ((base, 58.0), (west, 47.5)):
        f.box(TRIM, c - 6.0, c + 6.0, 12.4, 12.9, 0.0, 0.3)
        arched(f, c, 2.0, 5.0, 10.0, frame=0.5, mullions=1)
        arched(f, c, 2.0, 16.4, 22.0, frame=0.5, mullions=1)
    arched(west, 29.0, 1.6, 17.0, 21.0)
    m.box(TRIM, -64.2, -51.8, 28.6, 29.2, 41.4, 53.6)
    for a, b, c, d in ((-64.0, -52.0, 53.0, 53.4), (-64.0, -52.0, 41.6, 42.0), (-64.0, -63.6, 42.0, 53.0), (-52.4, -52.0, 42.0, 53.0)):
        m.box(TRIM, a, b, 29.2, 30.4, c, d)
    for x in (-63.4, -52.6):
        for z in (42.2, 52.8):
            pinnacle(m, x, z, 30.4, 33.6, 0.9)
    # The north tower never rose above the church's roof: a crested top and four pinnacles.
    crown = Front(m, -52.0, 0.0, (0.0, 1.0), (1.0, 0.0))
    cresting(crown, NAVE_N, 33.8, WALL + 0.8, 1.6)
    cresting(Front(m, 0.0, NAVE_N, (-1.0, 0.0), (0.0, -1.0)), 52.0, 64.0, WALL + 0.8, 1.6)
    for x in (-63.2, -52.8):
        for z in (NAVE_N + 0.8, 33.0):
            pinnacle(m, x, z, WALL + 0.8, 33.0, 1.0)
    # The belfry and the dome of 1886.
    cx, cz = -58.0, 47.5
    poly_prism(m, STONE, octagon(cx, cz, 4.9), 29.2, 38.4)
    poly_prism(m, TRIM, octagon(cx, cz, 5.3), 31.6, 32.1)
    poly_prism(m, TRIM, octagon(cx, cz, 5.5), 38.4, 39.2)
    for i in range(8):
        a = math.pi * i / 4
        out, along = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
        r = 4.9 * math.cos(math.pi / 8)
        f = Front(m, cx + out[0] * r, cz + out[1] * r, along, out)
        if i % 2 == 0:
            arched(f, 0.0, 1.5, 32.6, 36.6, frame=0.3)
        else:
            m.ellipsoid(TRIM, cx + out[0] * r, 34.8, cz + out[1] * r, 0.55, 0.9, 0.55, seg=6, rings=4)
        b = a + math.pi / 8
        px, pz = cx + 5.0 * math.cos(b), cz + 5.0 * math.sin(b)
        pinnacle(m, px, pz, 39.2, 42.6, 0.55)
        m.beam(TRIM, (cx + 4.35 * math.cos(b), 40.6, cz + 4.35 * math.sin(b)), (cx + 2.6 * math.cos(b), 44.2, cz + 2.6 * math.sin(b)), 0.3)
    m.frustum(TRIM, cx, cz, 4.7, 4.6, 39.2, 40.2, seg=16)
    m.ellipsoid(TRIM, cx, 40.2, cz, 4.4, 5.0, 4.4, seg=16, rings=10)
    m.frustum(TRIM, cx, cz, 0.7, 0.4, 44.9, 46.0, seg=8)
    m.ellipsoid(TRIM, cx, 46.3, cz, 0.55, 0.55, 0.55, seg=8, rings=4)
    m.beam("iron", (cx, 46.8, cz), (cx, 48.2, cz), 0.12)


def transept(m):
    m.box(STONE, -127.5, -103.0, 0.0, WALL, 21.6, 55.0)
    m.box(TRIM, -127.8, -102.7, WALL, WALL + 0.7, 21.3, 55.3)
    m.gable_roof(TILE, -127.8, -102.7, 21.3, 55.3, WALL + 0.7, 4.0, along="z", hip=7.0)
    # The chapel standing out to the south: plain walls, a round window, a low hipped roof.
    m.box(STONE, -122.5, -108.0, 0.0, 17.4, 55.0, 65.3)
    m.box(TRIM, -122.8, -107.7, 17.4, 18.0, 55.0, 65.6)
    m.gable_roof(TILE, -122.8, -107.7, 55.0, 65.6, 18.0, 2.6, along="z", hip=5.0)
    m.box(TRIM, -122.7, -107.8, 8.2, 8.6, 55.0, 65.5)
    m.tube(TRIM, (-115.2, 13.0, 65.3), (-115.2, 13.0, 65.55), 1.7, 1.7, seg=12)
    m.tube("window", (-115.2, 13.0, 65.55), (-115.2, 13.0, 65.63), 1.25, 1.25, seg=12)
    for x in (-105.5, -125.0):
        arched(Front(m, x, 55.0, (-1.0, 0.0), (0.0, 1.0)), 0.0, 1.6, 17.6, 23.0)
    # The chancel: a plain box of 1571 with two rows of square windows.
    m.box(STONE, -147.0, -127.5, 0.0, 23.5, 29.0, 45.6)
    m.box(TRIM, -147.4, -127.5, 23.5, 24.2, 28.6, 46.0)
    m.gable_roof(TILE, -147.4, -127.5, 28.6, 46.0, 24.2, 3.4, along="x", hip=4.5)
    m.box(TRIM, -147.25, -127.5, 11.6, 12.1, 28.75, 45.85)
    for z, out in ((45.6, 1.0), (29.0, -1.0)):
        f = Front(m, 0.0, z, (-1.0, 0.0), (0.0, out))
        for u in (132.0, 137.2, 142.4):
            for y0, y1 in ((6.6, 8.6), (16.0, 18.6)):
                f.box(TRIM, u - 1.0, u + 1.0, y0 - 0.3, y1 + 0.3, -0.05, 0.2)
                f.pane("window", u - 0.7, u + 0.7, y0, y1, 0.28)
    east = Front(m, -147.0, 0.0, (0.0, 1.0), (-1.0, 0.0))
    for u in (29.8, 44.8):
        east.box(TRIM, u - 0.8, u + 0.8, 0.0, 23.5, 0.0, 0.35)
    arched(east, 37.3, 2.2, 14.6, 19.6)


def porch(m):
    """The low porch between the church's west door and the dormitory: a wide arch, a balustrade, a tiled roof behind."""
    z0, z1 = 34.0, 44.6
    f = Front(m, -52.0, z1, (1.0, 0.0), (0.0, 1.0))
    f.box("paving", 0.0, 8.7, 0.0, 0.2, z0 - z1, 0.0)
    f.box(STONE, 0.0, 1.5, 0.2, 4.6, z0 - z1, 0.0)
    f.box(STONE, 7.2, 8.7, 0.2, 4.6, z0 - z1, 0.0)
    f.arch(STONE, 0.0, 8.7, 4.35, 2.85, 4.6, 10.2, z0 - z1, 0.0, seg=10)
    m.face(STONE, [(-52.0, 10.2, z0), (-43.3, 10.2, z0), (-43.3, 10.2, z1), (-52.0, 10.2, z1)], (-47.6, 5.0, 40.0))
    f.box(TRIM, 0.0, 8.7, 10.2, 10.6, -0.6, 0.25)
    f.box(TRIM, 0.0, 8.7, 11.4, 11.7, -0.4, 0.1)
    for k in range(9):
        f.box(TRIM, 0.05 + 1.04 * k, 0.4 + 1.04 * k, 10.6, 11.4, -0.35, 0.05)
    m.gable_roof(TILE, -52.0, -43.3, z0 - 0.2, z1 - 1.2, 10.2, 2.6, along="z", hip=2.0)


# -----------------------------------------------------------------------------
# The cloister
# -----------------------------------------------------------------------------

GARDEN = [(-60.3, -18.8), (-66.8, -25.4), (-94.7, -25.4), (-100.8, -19.8), (-100.8, 9.2), (-95.4, 15.7), (-66.6, 15.7), (-60.3, 9.9)]
BLOCK = (-126.0, -40.3, -34.0, 21.4)


def ring_quads(m, mat, a, b, ya, yb, below=5.0):
    """The sloping or level surface between two rings of eight corners, facing up."""
    for i in range(8):
        j = (i + 1) % 8
        pts = [(a[i][0], ya, a[i][1]), (a[j][0], ya, a[j][1]), (b[j][0], yb, b[j][1]), (b[i][0], yb, b[i][1])]
        m.face(mat, pts, (math.fsum(p[0] for p in pts) / 4, min(ya, yb) - below, math.fsum(p[2] for p in pts) / 4))


def inset(pts, d):
    """The garden's outline pushed d metres out (d > 0) from the garden, corner by corner."""
    n = len(pts)
    out = []
    for i in range(n):
        p, q, r = pts[i - 1], pts[i], pts[(i + 1) % n]
        lines = []
        for a, b in ((p, q), (q, r)):
            dx, dz = b[0] - a[0], b[1] - a[1]
            length = math.hypot(dx, dz)
            nx, nz = dz / length, -dx / length
            if (a[0] + 80.5) * nx + (a[1] + 4.8) * nz < 0:
                nx, nz = -nx, -nz
            lines.append((nx, nz, nx * a[0] + nz * a[1] + d))
        (a1, b1, c1), (a2, b2, c2) = lines
        det = a1 * b2 - a2 * b1
        out.append(((c1 * b2 - c2 * b1) / det, (a1 * c2 - a2 * c1) / det))
    return out


def cloister(m, lights):
    x0, x1, z0, z1 = BLOCK
    e = 0.6
    outer = [(x1, z0 + e), (x1 - e, z0), (x0 + e, z0), (x0, z0 + e), (x0, z1 - e), (x0 + e, z1), (x1 - e, z1), (x1, z1 - e)]
    floor2, top = 8.6, 16.6
    wall = inset(GARDEN, 5.5)
    # The outer walls and the rooms' walls behind the galleries.
    for ring, facing in ((outer, 1.0), (wall, -1.0)):
        for i in range(8):
            p, q = ring[i], ring[(i + 1) % 8]
            mx, mz = (p[0] + q[0]) / 2, (p[1] + q[1]) / 2
            away = (-80.5, -4.8) if facing > 0 else (2 * mx + 80.5, 2 * mz + 4.8)
            m.face(STONE, [(p[0], 0.0, p[1]), (q[0], 0.0, q[1]), (q[0], top, q[1]), (p[0], top, p[1])], (away[0], top / 2, away[1]))
    # Floors: the lower walk, the upper one with its vault under it, the roof's edge.
    ring_quads(m, "paving", GARDEN, wall, 0.3, 0.3)
    ring_quads(m, "paving", GARDEN, wall, floor2, floor2)
    for y in (floor2 - 1.0, top - 0.6):                                                    # the vaults, seen from below
        for i in range(8):
            j = (i + 1) % 8
            pts = [(GARDEN[i][0], y, GARDEN[i][1]), (GARDEN[j][0], y, GARDEN[j][1]), (wall[j][0], y, wall[j][1]), (wall[i][0], y, wall[i][1])]
            m.face(SHADE, pts, (math.fsum(p[0] for p in pts) / 4, y + 5.0, math.fsum(p[2] for p in pts) / 4))
    eave = inset(GARDEN, 1.6)
    ridge = [((a[0] + b[0]) / 2, (a[1] + b[1]) / 2) for a, b in zip(inset(GARDEN, 1.6), outer)]
    ring_quads(m, STONE, inset(GARDEN, -0.2), eave, top + 0.2, top + 0.2)
    ring_quads(m, TILE, eave, ridge, top + 0.2, top + 3.4)
    ring_quads(m, TILE, ridge, outer, top + 3.4, top + 0.2)
    for i in range(8):
        p, q = outer[i], outer[(i + 1) % 8]
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        ux, uz = (q[0] - p[0]) / length, (q[1] - p[1]) / length
        nx, nz = (uz, -ux) if (p[0] + 80.5) * uz - (p[1] + 4.8) * ux > 0 else (-uz, ux)
        f = Front(m, p[0], p[1], (ux, uz), (nx, nz))
        f.box(TRIM, -0.2, length + 0.2, top - 0.5, top + 0.2, -0.3, 0.35)
        if length < 5.0:
            continue
        n = int(length / 7.0)
        for k in range(n):
            c = length * (k + 0.5) / n
            f.box(TRIM, c - 0.95, c + 0.95, 2.7, 5.9, -0.05, 0.18)
            f.pane("window", c - 0.65, c + 0.65, 3.0, 5.6, 0.26)
            arched(f, c, 1.7, 10.4, 14.4)
    # What closes the gap to the church's north wall.
    m.box(STONE, -102.9, -41.0, 0.0, 15.6, z1, NAVE_N - 0.05)
    m.box(TILE, -102.9, -41.0, 15.6, 15.9, z1 + 0.4, NAVE_N - 0.05)
    # The two storeys of arcade: wide round arches, each with its tracery of three openings, and piers with pinnacles.
    for i in range(8):
        p, q = GARDEN[i], GARDEN[(i + 1) % 8]
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        ux, uz = (q[0] - p[0]) / length, (q[1] - p[1]) / length
        nx, nz = -uz, ux
        if (-80.5 - p[0]) * nx + (-4.8 - p[1]) * nz < 0:
            nx, nz = -nx, -nz
        f = Front(m, p[0], p[1], (ux, uz), (nx, nz))
        n = 1 if length < 12.0 else 4
        w = length / n
        r = min(2.65, w / 2 - 1.0)
        f.box(STONE, 0.0, length, 0.0, 1.1, -1.1, 0.0)                                         # the sill the columns stand on
        f.box(TRIM, 0.0, length, floor2 - 0.9, floor2, -1.1, 0.35)
        f.box(STONE, 0.0, length, floor2, floor2 + 1.0, -1.1, 0.0)
        f.box(TRIM, 0.0, length, top - 0.3, top + 0.2, -1.1, 0.4)
        f.box(TRIM, 0.0, length, top + 0.2, top + 1.4, -0.5, 0.1)
        for k in range(n):
            u0, u1 = w * k, w * (k + 1)
            c = (u0 + u1) / 2
            for y0, spring, y1 in ((1.1, 4.3, floor2 - 0.9), (floor2 + 1.0, 12.8, top - 0.3)):
                f.box(STONE, u0, c - r, y0, spring, -1.1, 0.0)
                f.box(STONE, c + r, u1, y0, spring, -1.1, 0.0)
                f.arch(STONE, u0, u1, c, r, spring, y1, -1.1, 0.0)
                for s in (-1, 1):                                                              # the slender columns and small arches
                    f.box(TRIM, c + s * r * 0.36 - 0.13, c + s * r * 0.36 + 0.13, y0, spring + r * 0.55, -0.7, -0.4)
                f.ring(TRIM, c, r * 0.36 - 0.05, r * 0.36 + 0.22, spring + r * 0.5, -0.7, -0.4, seg=6)
                f.box(TRIM, c - r, c - r * 0.36, spring - 0.1, spring + 0.2, -0.7, -0.4)
                f.box(TRIM, c + r * 0.36, c + r, spring - 0.1, spring + 0.2, -0.7, -0.4)
        for k in range(n + 1 if n > 1 else 0):
            u = min(max(w * k, 0.3), length - 0.3)
            f.box(STONE, u - 0.55, u + 0.55, 0.0, floor2, 0.0, 0.95)
            f.box(TRIM, u - 0.42, u + 0.42, floor2, top + 0.6, 0.0, 0.7)
            a = f.at(u, 0.0, 0.35)
            pinnacle(m, a[0], a[2], top + 0.6, top + 4.6, 0.7)
    # The garden: four lawns in a cross of paths.
    poly_prism(m, "paving", GARDEN, 0.0, 0.2)
    cx, cz = -80.6, -4.9
    for sx in (-1, 1):
        for sz in (-1, 1):
            a, b = cx + sx * 1.8, cx + sx * 16.2
            c, d = cz + sz * 1.8, cz + sz * 16.8
            pts = [(a, c), (b, c), (b, d - sz * 5.5), (b - sx * 5.5, d), (a, d)]
            poly_prism(m, "leaf_dark", pts, 0.2, 0.45)
            poly_prism(m, "grass", pts, 0.2, 0.7, grow=-0.8)
    m.frustum(TRIM, cx, cz, 1.6, 1.8, 0.2, 0.8, seg=12)
    m.frustum("water", cx, cz, 1.4, 1.4, 0.8, 0.84, seg=12)
    lights.append(("warm", cx, 3.0, cz))


# -----------------------------------------------------------------------------
# The west wing
# -----------------------------------------------------------------------------

def turret(m, x, z):
    """One of the four slender octagonal turrets: a panelled shaft, an open belfry and a crocketed spire, 36 m."""
    poly_prism(m, STONE, octagon(x, z, 2.35), 0.0, 23.6)
    for y in (8.2, 16.8, 23.6):
        poly_prism(m, TRIM, octagon(x, z, 2.65), y, y + 0.5)
    poly_prism(m, STONE, octagon(x, z, 1.95), 24.1, 28.4)
    poly_prism(m, TRIM, octagon(x, z, 2.35), 28.4, 28.9)
    for i in range(8):
        a = math.pi * i / 4
        out, along = (math.cos(a), math.sin(a)), (-math.sin(a), math.cos(a))
        r = 1.95 * math.cos(math.pi / 8)
        f = Front(m, x + out[0] * r, z + out[1] * r, along, out)
        arched(f, 0.0, 0.7, 24.8, 27.6, frame=0.15, proud=0.1, seg=4)
        if i % 2 == 0:
            f = Front(m, x + out[0] * 2.35 * math.cos(math.pi / 8), z + out[1] * 2.35 * math.cos(math.pi / 8), along, out)
            arched(f, 0.0, 0.6, 18.4, 21.6, frame=0.15, proud=0.1, seg=4)
        b = a + math.pi / 8
        pinnacle(m, x + 2.05 * math.cos(b), z + 2.05 * math.sin(b), 28.9, 31.0, 0.35)
    m.frustum(TRIM, x, z, 1.7, 0.3, 28.9, 34.6, seg=8)
    m.ellipsoid(TRIM, x, 34.9, z, 0.45, 0.5, 0.45, seg=6, rings=4)
    m.beam("iron", (x, 35.3, z), (x, 36.4, z), 0.12)


def bay(f, c, w):
    """One bay of the dormitory: a wide glazed arch, a round-headed window over it."""
    arched(f, c, 5.0, 0.8, 6.9, frame=0.45, proud=0.25, mullions=3, seg=8)
    f.box(TRIM, c - 2.5, c + 2.5, 3.9, 4.15, 0.3, 0.45)
    arched(f, c, 2.3, 10.6, 14.9, frame=0.5, proud=0.25, mullions=1)
    f.box(TRIM, c - 1.7, c + 1.7, 9.9, 10.3, 0.0, 0.4)


def wing(m, lights):
    z0, z1, wall = 33.6, 44.2, 17.0
    f = Front(m, 0.0, z1, (1.0, 0.0), (0.0, 1.0))
    m.box(STONE, -41.0, 145.2, 0.0, wall, z0, z1)
    for a, b in ((-41.0, 41.5), (62.5, 145.2)):
        f.box(TRIM, a, b, 0.0, 0.6, 0.0, 0.3)
        f.box(TRIM, a, b, 8.3, 8.8, 0.0, 0.35)
        f.box(TRIM, a, b, wall - 0.6, wall, 0.0, 0.5)
        cresting(f, a, b, wall, 1.2, pitch=2.4)
        m.gable_roof(TILE, a + 0.6, b - 0.6, z0 - 0.3, z1 - 0.7, wall, 4.4, along="x", hip=3.0)
        lo, hi = (a + 3.0, b) if a < 0 else (a, b - 3.0)
        n = 11
        w = (hi - lo) / n
        for k in range(n):
            bay(f, lo + w * (k + 0.5), w)
        for k in range(n + 1):
            u = min(max(lo + w * k, lo + 0.5), hi - 0.5)
            f.box(STONE, u - 0.45, u + 0.45, 0.0, wall - 0.6, 0.0, 0.75)
            pinnacle(m, u, z1 + 0.35, wall, 20.6, 0.55)
    middle(m)
    for x in (145.2, -40.9):
        turret(m, x, 33.6)
        turret(m, x, 44.2)
        s = 1.0 if x > 0 else -1.0
        m.box(STONE, *sorted((x, x + s * 1.4)), 0.0, wall + 1.6, 35.6, 42.2)
        end = Front(m, x + s * 1.4, 0.0, (0.0, 1.0), (s, 0.0))
        cresting(end, 35.6, 42.2, wall + 1.6, 1.2)
        arched(end, 38.9, 2.6, 10.6, 15.4, frame=0.5, mullions=1)
        if s > 0:
            arched(end, 38.9, 3.4, 0.6, 6.4, frame=0.5, glass="door")
    court(m)
    for x in (45.0, 59.0, 0.0, 104.0):
        lights.append(("warm", x, 3.0, 50.0))


def middle(m):
    """The middle of the front, x 41.5..62.5, 4.3 m out: four buttresses with spires, the door, three tall windows."""
    x0, x1, zf, top = 41.5, 62.5, 48.5, 25.0
    m.box(STONE, x0, x1, 0.0, top, 15.0, zf)
    m.gable_roof(TILE, x0 + 0.8, x1 - 0.8, 14.8, zf - 1.0, top, 4.2, along="z", hip=3.0)
    f = Front(m, 0.0, zf, (1.0, 0.0), (0.0, 1.0))
    f.box(TRIM, x0, x1, 8.8, 9.3, 0.0, 0.4)
    f.box(TRIM, x0, x1, top - 0.6, top, 0.0, 0.5)
    cresting(f, x0, x1, top, 2.0)
    for side, x, out in ((1.0, x1, (1.0, 0.0)), (-1.0, x0, (-1.0, 0.0))):
        g = Front(m, x, 0.0, (0.0, 1.0), out)
        g.box(TRIM, 15.0, zf, top - 0.6, top, 0.0, 0.4)
        cresting(g, 15.0, zf, top, 1.2, pitch=2.4)
        for z in (20.0, 26.0):
            arched(g, z, 1.8, 18.6, 23.0)
    for u, w in ((x0 + 0.9, 1.0), (47.4, 0.7), (56.6, 0.7), (x1 - 0.9, 1.0)):
        poly_prism(m, STONE, octagon(u, zf + 0.5, 1.15 * w + 0.15), 0.0, top + 1.0)
        for y in (9.0, 17.0, top + 1.0):
            poly_prism(m, TRIM, octagon(u, zf + 0.5, 1.15 * w + 0.4), y, y + 0.4)
        m.frustum(TRIM, u, zf + 0.5, 0.95 * w, 0.0, top + 1.4, top + 1.4 + 6.6 * w, seg=8)
    arched(f, 52.0, 5.2, 0.4, 7.6, frame=0.7, proud=0.4, glass="door", seg=10)
    f.box(TRIM, 51.85, 52.15, 0.4, 5.0, 0.4, 0.6)
    arched(f, 52.0, 3.4, 11.4, 20.6, frame=0.6, proud=0.3, mullions=2)
    for u in (49.0, 55.0):
        arched(f, u, 1.5, 11.4, 18.0, frame=0.35, proud=0.3)
    for u in (44.9, 59.1):
        arched(f, u, 1.7, 1.6, 6.4, frame=0.4)
        arched(f, u, 1.7, 11.4, 16.6, frame=0.4)
    f.box("paving", 47.0, 57.0, 0.0, 0.35, 0.0, 3.0)


def court(m):
    """The ranges behind the front, plainer and lower, round a court open to the sky."""
    h = 15.0
    m.box("paving", -11.0, 117.5, 0.0, 0.12, -50.0, 18.5)
    m.box("grass", 8.0, 98.0, 0.12, 0.2, -38.0, 4.0)

    def block(x0, x1, z0, z1, top, along, rise=3.2, hip=2.5):
        m.box(STONE, x0, x1, 0.0, top, z0, z1)
        m.box(TRIM, x0 - 0.2, x1 + 0.2, top - 0.5, top, z0 - 0.2, z1 + 0.2)
        m.gable_roof(TILE, x0 - 0.3, x1 + 0.3, z0 - 0.3, z1 + 0.3, top, rise, along=along, hip=hip)

    block(-25.0, 130.0, -62.0, -50.2, h, "x")                 # the north range and its middle
    block(41.0, 62.4, -66.0, -46.2, h + 2.0, "x", hip=4.0)
    block(117.4, 130.0, -50.2, 33.6, h, "z")                  # the west range
    block(103.2, 117.4, 17.8, 33.6, h - 0.6, "x", rise=3.0, hip=2.5)      # the deeper rooms behind the front
    block(28.0, 75.0, 18.5, 33.6, h - 0.6, "x", rise=3.0, hip=3.0)
    block(-25.0, -0.6, 18.0, 33.6, h - 0.6, "x", rise=3.0, hip=3.0)
    block(-28.0, -11.2, -45.7, 6.2, 11.0, "z", rise=2.8, hip=3.0)         # the east annexe
    m.box(STONE, -23.8, -13.6, 0.0, 9.5, 6.2, 18.0)
    m.box(TILE, -24.0, -13.4, 9.5, 9.8, 6.4, 18.0)
    m.box(STONE, -23.8, -13.6, 0.0, 9.5, -50.2, -45.7)
    m.box(TILE, -24.0, -13.4, 9.5, 9.8, -50.0, -45.9)

    def windows(x, z, along, out, u0, u1, floors, pitch=6.4):
        f = Front(m, x, z, along, out)
        n = max(1, int((u1 - u0) / pitch))
        for k in range(n):
            c = u0 + (u1 - u0) * (k + 0.5) / n
            for y0, y1 in floors:
                f.box(TRIM, c - 1.05, c + 1.05, y0 - 0.3, y1 + 0.3, -0.05, 0.15)
                f.pane("window", c - 0.75, c + 0.75, y0, y1, 0.23)

    two, low = ((2.6, 5.4), (9.0, 12.0)), ((2.4, 5.0),)
    for a, b in ((-25.0, 41.0), (62.4, 130.0)):
        windows(0.0, -62.0, (1.0, 0.0), (0.0, -1.0), a, b, two)
        windows(0.0, -50.2, (1.0, 0.0), (0.0, 1.0), max(a, -9.0), min(b, 116.0), two)
    windows(0.0, -66.0, (1.0, 0.0), (0.0, -1.0), 41.0, 62.4, two)
    windows(0.0, -46.2, (1.0, 0.0), (0.0, 1.0), 41.0, 62.4, two)
    windows(130.0, 0.0, (0.0, 1.0), (1.0, 0.0), -62.0, 32.0, two)
    windows(117.4, 0.0, (0.0, 1.0), (-1.0, 0.0), -48.0, 16.0, two)
    windows(0.0, 18.5, (1.0, 0.0), (0.0, -1.0), 28.0, 41.0, two)
    windows(0.0, 18.5, (1.0, 0.0), (0.0, -1.0), 63.0, 75.0, two)
    windows(-11.2, 0.0, (0.0, 1.0), (1.0, 0.0), -45.0, 6.0, low)
    windows(-28.0, 0.0, (0.0, 1.0), (-1.0, 0.0), -45.0, 6.0, low)
    windows(0.0, 33.6, (1.0, 0.0), (0.0, -1.0), 0.4, 27.0, two)
    windows(0.0, 33.6, (1.0, 0.0), (0.0, -1.0), 76.0, 102.0, two)


# -----------------------------------------------------------------------------
# The registration
# -----------------------------------------------------------------------------

def register(g):
    KIT, TABLES, LIGHTS = g["KIT"], g["TABLES"], g["LIGHTS"]

    def piece(asset_id, draw, name, description, real_name, osm, storeys, jobs, visitors, table):
        def build(m):
            lights = LIGHTS.setdefault(asset_id, [])
            lights.clear()
            draw(m, lights)
            KIT.finish(m, asset_id)
        lat, lon = KIT.origin_at(build, asset_id, *AT)
        g["landmark"](asset_id, name, description, real_name,
                      dict(latitude=lat, longitude=lon, heading_deg=AT[2], osm=osm),
                      storeys=storeys, jobs=jobs, visitors=visitors, basement_levels=0, depth_m=3.0, icon="landmark")(build)
        TABLES[asset_id] = "\n".join(["[attraction]", *table, ""])

    piece(CHURCH, church, "Church of Santa Maria de Belém",
          "The church of the Jerónimos Monastery, begun in 1501 for King Manuel I in pale lioz limestone: the south portal, 32 m of carved saints and pinnacles, the crested nave wall, the bell tower with its white dome and the plain chancel of 1571. Vasco da Gama and Luís de Camões lie inside.",
          "Igreja de Santa Maria de Belem", "relation/11318402", 5, 10, 100,
          ['kind = "landmark"', "points = 150", "capacity = 1000", "stay = 30", "outdoor = false"])
    piece(CLOISTER, cloister, "Jerónimos Monastery, cloister",
          "The cloister of the Jerónimos Monastery: two storeys of wide carved arches with slender columns in them, round a garden with its corners cut, the masterpiece of Portugal's Manueline style.",
          "Claustro do Mosteiro dos Jeronimos", "relation/11318401", 2, 30, 150,
          ['kind = "landmark"', "points = 240", "capacity = 1700", "open = 10.0", "close = 18.0", 'days = "tue-sun"', "ticket = 18", "stay = 75", "outdoor = false"])
    piece(WING, wing, "Jerónimos Monastery, museum wing",
          "The long west wing of the Jerónimos Monastery, once the monks' dormitory: 22 bays of glazed arches with round-headed windows above, a taller middle and a pair of spired turrets at each end, rebuilt in the 19th century. The Navy Museum and the National Museum of Archaeology are here.",
          "Ala dos museus do Mosteiro dos Jeronimos", "relation/3258300", 3, 20, 50,
          ['kind = "museum"', "points = 60", "capacity = 300", "open = 10.0", "close = 18.0", 'days = "daily"', "ticket = 8", "stay = 90", "outdoor = false"])

    g["SITES"][CHURCH] = {
        "name": "Jerónimos Monastery", "real_name": "Mosteiro dos Jerónimos", "main": CHURCH,
        "description": "Lisbon's great Manueline monastery at Belém, begun in 1501 for King Manuel I and built of pale lioz limestone over a century: the church of Santa Maria de Belém with its south portal and domed tower, the two-storey cloister behind it and the long west wing of the museums, which make a front of 300 m on the Praça do Império.",
        "pieces": [CHURCH, CLOISTER, WING], "ground": "pad"}
