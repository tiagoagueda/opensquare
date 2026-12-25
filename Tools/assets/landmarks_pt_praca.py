"""The Praça do Comércio, Lisbon, as a site of six buildings for core.landmarks-portugal (#1682).

Part of Tools/assets/landmarks_portugal.py, which calls register() with its own globals. It was one model (#897) whose
wings stood on estimates; each building is now an asset of its own, drawn on its OpenStreetMap outline, in one frame:
the point 38.7076025, -9.1364842 (the middle of the square's outline, way 677181958), +Z to the Tagus (162.8 degrees)
and +X a right angle clockwise from it, to the west. Each piece is moved to the middle of its own bounds, mirrored for
the game and located there (Kit.finish, Kit.origin_at), so together they stand as the real ones do.

- The square with the statue of King José I (the main piece, under the site's old id): the paved island between the
  streets, x -67..67, z -62..79, with the lozenges of its paving (OSM's footways), and the statue (way 663318739, 14 m
  square with its railing) at z 9. The streets round the island (OSM: the trams and Rua do Arsenal's line along the
  north, a street down each side, Avenida Ribeira das Naus on the quay) are left to the map and to the player: the old
  model paved over them.
- Arco da Rua Augusta (way 41683195, 20.6 x 16.5 m, and the stone bay on each side of it, 7.1 m, whose wider pillar
  OSM has at x 17): Santos de Carvalho's design of 1759, finished in 1873 to Veríssimo José da Costa's (en.wikipedia);
  six columns "some 11 m high", Célestin Anatole Calmels's Glory crowning Genius and Valour on top, 7 m tall, Vítor
  Bastos's figures of Viriato, Vasco da Gama, Pombal and Nuno Álvares Pereira over the columns and the rivers Tagus and
  Douro lying over the side bays. The viewpoint on its roof opened in August 2013. Heights are read off a
  Wikimedia Commons photograph taken level with it from the river (29 December 2021), scaled by the arcade's
  4.55 m bays: 31 m to the terrace, 39 m to the head of Glory. The old model's 30 m had the figures inside it.
- North wing, two buildings (way 96313048 and relation 3282309): x 17.4..65.4 each side, z -125..-93.5, 17 m (OSM
  height), ten bays of arcade. Rua do Ouro and Rua da Prata pass beyond their ends; the corner blocks past those streets
  are not part of it. Both have a notch at the back, not drawn.
- West and east wings (way 96315896 and relations 275363 and 1388355), each with its riverside tower (ways 96315907 and
  96313047, 28 m): 28 bays of arcade from z -80 to 52, the tower from there to z 76, 23.5 m square. The buildings behind
  them run deeper than the 16 m drawn here, which ends where the towers do.

Facades from Wikimedia Commons photographs: a stone arcade, yellow walls with stone frames, balconies on the first
floor, small windows under the cornice, a balustrade, tiled roofs; the towers and the arch all stone. The levels between
OSM's heights, the roofs' pitch and the backs of the buildings are estimates.

Visitors: the square is free and never shuts; the arch's viewpoint sells a ticket (3.50 euros in a 2026 visitors' guide;
daily, 10 to 19) and holds few people at a time, so its 700 a day is an estimate, taken out of the
30 000 the one model had. A site is one attraction in the game, on the terms of the piece with the most points: the
arch, which is the paid one. The wings are ministries, cafes and a post of the tourist board: no attraction of their own.
"""

import math

from landmark_kit import poly_prism

SQUARE = "praca-do-comercio"
ARCH = "praca-do-comercio-arco-da-rua-augusta"
NORTH_WEST = "praca-do-comercio-ala-norte-poente"
NORTH_EAST = "praca-do-comercio-ala-norte-nascente"
WEST = "praca-do-comercio-ala-poente"
EAST = "praca-do-comercio-ala-nascente"

AT = (38.7076025, -9.1364842, 162.8)     # the frame's origin and the way +Z faces

STONE, TRIM, WALL, TILE = "concrete_light", "trim_white", "render_ochre", "terracotta"
FLOOR = 0.25                             # the paving's level
PITCH, PILLAR = 4.55, 1.35               # the arcade's bays and pillars (OSM's pillars stand 4.55 m apart)
SPRING, CROWN = 5.6, 7.2                 # its arches
STRING, EAVES, RAIL = 8.0, 17.0, 18.3    # the course over the arcade, the cornice, the balustrade's top


class Front:
    """A facade: u along it, y up, d out of it, from the point (x, z)."""

    def __init__(self, m, x, z, along, out):
        self.m, self.o, self.a, self.n = m, (x, z), along, out

    def at(self, u, y, d):
        return (self.o[0] + self.a[0] * u + self.n[0] * d, y, self.o[1] + self.a[1] * u + self.n[1] * d)

    def box(self, mat, u0, u1, y0, y1, d0, d1):
        p = [self.at(u, y, d) for y in (y0, y1) for u, d in ((u0, d0), (u1, d0), (u1, d1), (u0, d1))]
        self.m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])

    def pane(self, mat, u0, u1, y0, y1, d):
        """A flat face in the wall's plane, d out from it."""
        self.m.face(mat, [self.at(u0, y0, d), self.at(u1, y0, d), self.at(u1, y1, d), self.at(u0, y1, d)],
                    self.at((u0 + u1) / 2, (y0 + y1) / 2, d - 1.0))

    def poly(self, mat, pts, d0, d1):
        """A convex polygon of (u, y) points, from d0 out to d1."""
        n = len(pts)
        p = [self.at(u, y, d) for d in (d0, d1) for u, y in pts]
        self.m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])

    def arch(self, mat, u0, u1, c, r, spring, top, d0, d1, seg=6):
        """The wall over a round-headed opening of radius r about u = c, from the springing up to `top`, u0..u1 wide,
        from d0 to d1: its two faces and the vault under it. The piers below the springing are the caller's."""
        arc = [(c - r * math.cos(math.pi * i / seg), spring + r * math.sin(math.pi * i / seg)) for i in range(seg + 1)]
        for d, inside in ((d1, d1 - 1.0), (d0, d0 + 1.0)):
            for a, b in ((u0, c - r), (c + r, u1)):
                if b - a > 0.01:
                    self.m.face(mat, [self.at(a, spring, d), self.at(b, spring, d), self.at(b, top, d), self.at(a, top, d)],
                                self.at((a + b) / 2, (spring + top) / 2, inside))
            for (a, ya), (b, yb) in zip(arc, arc[1:]):
                self.m.face(mat, [self.at(a, ya, d), self.at(b, yb, d), self.at(b, top, d), self.at(a, top, d)],
                            self.at((a + b) / 2, (ya + top) / 2, inside))
        for (a, ya), (b, yb) in zip(arc, arc[1:]):
            um, ym = (a + b) / 2, (ya + yb) / 2
            self.m.face(mat, [self.at(a, ya, d0), self.at(b, yb, d0), self.at(b, yb, d1), self.at(a, ya, d1)],
                        self.at(um + (um - c), ym + (ym - spring), (d0 + d1) / 2))

    def ring(self, mat, c, r0, r1, spring, d0, d1, seg=8):
        """An archivolt: a half ring standing d0..d1 out of the wall."""
        for i in range(seg):
            a, b = math.pi * i / seg, math.pi * (i + 1) / seg
            self.poly(mat, [(c - r * math.cos(t), spring + r * math.sin(t)) for r, t in ((r0, a), (r1, a), (r1, b), (r0, b))], d0, d1)

    def window(self, c, y0, y1, w, balcony=False, frame=TRIM, pediment=False):
        self.box(frame, c - w / 2 - 0.3, c + w / 2 + 0.3, y0 - 0.1, y1 + 0.35, -0.05, 0.16)
        self.pane("window", c - w / 2, c + w / 2, y0, y1, 0.24)
        self.box(frame, c - 0.06, c + 0.06, y0, y1, 0.1, 0.3)
        if balcony:
            self.box(frame, c - w / 2 - 0.55, c + w / 2 + 0.55, y0 - 0.35, y0 - 0.1, 0.0, 0.75)
            self.box("iron", c - w / 2 - 0.5, c + w / 2 + 0.5, y0 - 0.1, y0 + 0.8, 0.62, 0.7)
        if pediment:
            self.poly(frame, [(c - w / 2 - 0.6, y1 + 0.5), (c + w / 2 + 0.6, y1 + 0.5), (c, y1 + 1.4)], 0.0, 0.4)


def arcaded(f, length, first, bays, depth):
    """A wing's building behind its front: the arcade of `bays` bays from u = first, the yellow floors over it, the
    cornice and the balustrade. depth: how far back it reaches."""
    end = first + bays * PITCH
    half = PILLAR / 2
    f.box(WALL, 0.0, length, FLOOR, STRING, -depth, -5.0)                         # the rooms behind the gallery
    f.box(WALL, 0.35, length - 0.35, STRING, EAVES, -depth + 0.1, 0.0)            # the floors over it
    f.box("paving", 0.0, length, 0.0, FLOOR, -depth, 0.0)
    f.box(STONE, 0.0, first + half, FLOOR, STRING, -5.0, 0.0)                     # the solid ends of the arcade
    f.box(STONE, end - half, length, FLOOR, STRING, -5.0, 0.0)
    for k in range(bays):
        u, c = first + k * PITCH, first + (k + 0.5) * PITCH
        if k:
            f.box(STONE, u - half, u + half, FLOOR, SPRING, -1.5, 0.0)
        a = u + half if k == 0 else u
        b = u + PITCH - half if k == bays - 1 else u + PITCH
        f.arch(STONE, a, b, c, (PITCH - PILLAR) / 2, SPRING, STRING, -1.5, 0.0)
        f.box("door" if k % 3 == 1 else "window", c - 1.2, c + 1.2, FLOOR, 5.4, -5.05, -4.88)
        f.window(c, 9.4, 12.6, 1.35, balcony=True)
        f.window(c, 14.0, 15.6, 1.2)
    f.box(TRIM, -0.1, length + 0.1, STRING, STRING + 0.45, -0.05, 0.25)           # the course over the arches
    for u in (0.0, length - 1.5):                                                 # the stone strips that close the front
        f.box(STONE, u, u + 1.5, STRING + 0.45, EAVES - 0.7, -0.6, 0.14)
    f.box(TRIM, -0.15, length + 0.15, EAVES - 0.7, EAVES, -depth - 0.1, 0.55)     # the cornice
    f.box(STONE, 0.0, length, EAVES, EAVES + 0.25, -0.4, 0.35)
    f.box(STONE, 0.0, length, RAIL - 0.25, RAIL, -0.35, 0.3)
    n = max(1, round(length / (PITCH / 2)))
    for k in range(n + 1):                                                        # the balustrade's posts
        u = 0.35 + (length - 0.7) * k / n
        f.box(STONE, u - 0.35, u + 0.35, EAVES + 0.25, RAIL - 0.25, -0.3, 0.25)


def plain(f, length, count, floors=((2.6, 5.4), (9.4, 12.2), (14.0, 15.6)), width=1.3):
    """The plainer sides and backs: rows of windows and a stone strip at each corner."""
    for k in range(count):
        c = length * (k + 0.5) / count
        for y0, y1 in floors:
            f.box("window", c - width / 2, c + width / 2, y0, y1, -0.05, 0.08)
            f.box(TRIM, c - width / 2 - 0.2, c + width / 2 + 0.2, y0 - 0.25, y0, -0.05, 0.14)
    for u in (0.0, length - 1.0):
        f.box(STONE, u, u + 1.0, FLOOR, EAVES - 0.7, -0.05, 0.1)


def trophy(m, x, z, y, h):
    """The carved arms and figures on the corners of the balustrades, as a small block and a finial."""
    m.cbox(STONE, x, z, 1.7, 1.7, y, y + h * 0.3)
    m.frustum(TRIM, x, z, 0.85, 0.55, y + h * 0.3, y + h * 0.72, seg=6)
    m.ellipsoid(TRIM, x, y + h * 0.82, z, 0.5, h * 0.18, 0.5, seg=6, rings=4)


def lamp(m, lights, x, z, height=9.0):
    m.frustum("iron", x, z, 0.28, 0.2, FLOOR, FLOOR + 1.4, seg=6)
    m.beam("iron", (x, FLOOR + 1.4, z), (x, height, z), 0.16)
    m.beam("iron", (x - 0.8, height - 0.5, z), (x + 0.8, height - 0.5, z), 0.1)
    for dx, y in ((-0.8, height - 0.35), (0.8, height - 0.35), (0.0, height + 0.1)):
        m.cbox("light_warm", x + dx, z, 0.4, 0.4, y, y + 0.6)
    lights.append(("warm", round(x, 2), round(height - 0.2, 2), round(z, 2)))


def parasol(m, x, z):
    m.beam("timber_dark", (x, FLOOR, z), (x, FLOOR + 2.3, z), 0.1)
    m.pyramid_roof("whitewash", x - 1.5, x + 1.5, z - 1.5, z + 1.5, FLOOR + 2.3, 0.7)
    m.cbox("timber", x, z, 1.6, 0.8, FLOOR + 0.65, FLOOR + 0.75)


# -----------------------------------------------------------------------------
# The pieces, in the site's frame
# -----------------------------------------------------------------------------

def paving(m, lights):
    x1, z0, z1 = 67.0, -62.0, 79.0
    m.box("paving", -x1, x1, 0.0, FLOOR, z0, z1)
    # The lozenges of the paving (OSM's footways over the square), x -62.5..62.5 by z -58..75.
    top, half, za, zb, step, slope = FLOOR + 0.07, 62.5, -58.0, 75.0, 15.62, 0.583
    for s in (-1, 1):
        for k in range(-10, 11):
            x_at = lambda z: (k + 0.5) * step + s * (z - za) * slope
            lo, hi = za, zb
            for edge in (-half, half):                                       # where the line leaves the frame
                z = za + s * (edge - (k + 0.5) * step) / slope
                if (edge > 0) == (s > 0):
                    hi = min(hi, z)
                else:
                    lo = max(lo, z)
            if hi - lo < 1.0:
                continue
            w = 0.42
            pts = [(x_at(lo) - w, lo), (x_at(lo) + w, lo), (x_at(hi) + w, hi), (x_at(hi) - w, hi)]
            m.face(TRIM, [(x, top, z) for x, z in pts], (0.0, top - 5.0, 0.0))
    for a, b, c, d in ((-half - 0.6, half + 0.6, za - 0.6, za + 0.6), (-half - 0.6, half + 0.6, zb - 0.6, zb + 0.6),
                       (-half - 0.6, -half + 0.6, za + 0.6, zb - 0.6), (half - 0.6, half + 0.6, za + 0.6, zb - 0.6)):
        m.box(STONE, a, b, FLOOR, top + 0.03, c, d)
    for x in (-55.0, -31.0, 31.0, 55.0):
        lamp(m, lights, x, 77.0)
    for x in (-32.5, 32.5):
        for z in (-19.8, 39.6):
            lamp(m, lights, x, z)


def statue(m, z=9.2):
    """Machado de Castro's King José I (1775) facing the river: a railing, a tall oval pedestal with a carved group on each
    side, and the bronze rider."""
    def octagon(r, c):
        return [(r, -c), (r, c), (c, r), (-c, r), (-r, c), (-r, -c), (-c, -r), (c, -r)]

    def ground(pts):
        return [(x, z + dz) for x, dz in pts]

    poly_prism(m, STONE, ground(octagon(7.4, 4.0)), FLOOR, FLOOR + 0.4)
    poly_prism(m, STONE, ground(octagon(6.7, 3.6)), FLOOR + 0.4, FLOOR + 0.8)
    y = FLOOR + 0.8
    posts = octagon(6.3, 3.4)
    for i, (px, pz) in enumerate(posts):
        qx, qz = posts[(i + 1) % 8]
        m.cbox(TRIM, px, z + pz, 0.8, 0.8, y, y + 1.7)
        m.ellipsoid(TRIM, px, y + 2.05, z + pz, 0.35, 0.4, 0.35, seg=6, rings=4)
        for h in (0.25, 1.35):
            m.beam("iron", (px, y + h, z + pz), (qx, y + h, z + qz), 0.1)
        n = int(math.hypot(qx - px, qz - pz) / 0.55)
        for k in range(1, n):
            t = k / n
            x, zz = px + (qx - px) * t, z + pz + (qz - pz) * t
            m.beam("iron", (x, y + 0.25, zz), (x, y + 1.45, zz), 0.07)
    m.frustum(STONE, 0.0, z, 3.3, 3.1, y, y + 1.5, seg=12, rz0=4.6, rz1=4.4)
    m.frustum(TRIM, 0.0, z, 2.35, 2.15, y + 1.5, 9.1, seg=12, rz0=3.5, rz1=3.3)
    m.frustum(STONE, 0.0, z, 2.3, 2.8, 9.1, 9.5, seg=12, rz0=3.4, rz1=3.9)
    m.frustum(STONE, 0.0, z, 2.8, 2.7, 9.5, 9.9, seg=12, rz0=3.9, rz1=3.8)
    # The king's arms and his minister's medallion, on the river side.
    m.ellipsoid(TRIM, 0.0, 7.3, z + 3.4, 1.0, 1.3, 0.4, seg=8, rings=4)
    m.ellipsoid("copper_green", 0.0, 5.0, z + 3.55, 0.7, 0.85, 0.25, seg=8, rings=4)
    # Triumph leads a horse on one side, Fame an elephant on the other.
    for s, body in ((1, 0.75), (-1, 1.0)):
        x = s * 3.2
        m.cbox(STONE, x, z, 2.4, 5.4, y, y + 0.9)
        m.ellipsoid(TRIM, x, y + 2.6, z - 0.5, 0.75 * body + 0.15, body, 1.6, seg=8, rings=4)
        m.beam(TRIM, (x, y + 2.8, z + 0.5), (x, y + 4.3 - (0.9 if s < 0 else 0.0), z + 1.4), 0.75 * body + 0.1)
        for dz in (-1.5, 0.4):
            m.beam(TRIM, (x, y + 0.9, z + dz), (x, y + 2.4, z + dz), 0.55 * body)
        m.frustum(TRIM, x + s * 0.2, z + 2.1, 0.55, 0.3, y + 0.9, y + 3.4, seg=6)
        m.ellipsoid(TRIM, x + s * 0.2, y + 3.75, z + 2.1, 0.28, 0.36, 0.28, seg=6, rings=4)
        m.beam(TRIM, (x + s * 0.2, y + 3.0, z + 2.1), (x + s * 0.4, y + 4.4, z + 2.9), 0.25)
    bronze = "copper_green"
    m.box(bronze, -0.9, 0.9, 9.9, 10.05, z - 2.4, z + 2.4)
    m.ellipsoid(bronze, 0.0, 12.5, z - 0.2, 0.8, 0.95, 2.0, seg=8, rings=6)
    m.beam(bronze, (0.0, 12.5, z + 1.1), (0.0, 14.2, z + 2.0), 1.05)
    m.beam(bronze, (0.0, 14.45, z + 1.7), (0.0, 13.6, z + 2.9), 0.62)
    for sx, z0, z1, y1 in ((-0.4, 1.2, 1.3, 10.0), (0.4, 1.2, 2.3, 10.7), (-0.4, -1.5, -1.9, 10.0), (0.4, -1.5, -1.3, 10.0)):
        m.beam(bronze, (sx, 12.1, z + z0), (sx, 11.2, z + z1), 0.42)
        m.beam(bronze, (sx, 11.2, z + z1), (sx, y1, z + z1 - 0.2), 0.3)
    m.beam(bronze, (0.0, 12.9, z - 2.0), (0.0, 10.9, z - 2.7), 0.42)
    m.taper(bronze, 1.5, 0.9, 12.6, 14.1, z - 1.9, z - 0.2, z - 0.7, z - 0.1)                 # the mantle
    m.frustum(bronze, 0.0, z + 0.1, 0.62, 0.55, 13.0, 14.9, seg=8)
    for s in (-1, 1):
        m.beam(bronze, (s * 0.75, 13.1, z + 0.2), (s * 0.95, 11.6, z + 0.6), 0.36)
    m.beam(bronze, (0.6, 14.6, z + 0.2), (1.0, 14.2, z + 1.2), 0.26)
    m.beam(bronze, (1.0, 14.0, z + 1.2), (1.1, 15.2, z + 1.5), 0.1)
    m.ellipsoid(bronze, 0.0, 15.3, z + 0.1, 0.34, 0.42, 0.36, seg=8, rings=4)
    m.ellipsoid(bronze, 0.0, 15.85, z - 0.05, 0.3, 0.4, 0.6, seg=6, rings=4)


def standing(m, x, z, y, h, s=0):
    """A stone figure h metres tall on y; s turns an arm out to that side."""
    m.frustum(TRIM, x, z, h * 0.15, h * 0.11, y, y + h * 0.55, seg=6)
    m.frustum(TRIM, x, z, h * 0.13, h * 0.09, y + h * 0.55, y + h * 0.85, seg=6)
    m.ellipsoid(TRIM, x, y + h * 0.92, z, h * 0.065, h * 0.08, h * 0.065, seg=6, rings=4)
    if s:
        m.beam(TRIM, (x, y + h * 0.78, z), (x + s * h * 0.3, y + h * 0.68, z + h * 0.05), h * 0.06)


def rua_augusta_arch(m, lights):
    front, back, deep = -91.3, -105.3, 14.0
    f = Front(m, 0.0, front, (1.0, 0.0), (0.0, 1.0))
    r = Front(m, 0.0, back, (-1.0, 0.0), (0.0, -1.0))
    m.box("paving", -4.0, 4.0, 0.0, FLOOR, back, -88.8)
    for s in (-1, 1):
        def part(a, b):
            return (a, b) if s > 0 else (-b, -a)
        f.box(STONE, *part(4.0, 10.3), 0.0, 17.0, -deep, 0.0)                    # the pier
        f.box(STONE, *part(4.0, 10.0), 0.0, 2.3, 0.0, 2.45)                      # the columns' plinth
        for u, d in ((4.95, 1.35), (6.95, 1.55), (9.1, 0.95)):
            x, z = s * u, front + d
            m.frustum(TRIM, x, z, 0.85, 0.7, 2.3, 2.9, seg=10)
            m.frustum(TRIM, x, z, 0.66, 0.55, 2.9, 12.4, seg=10)
            m.frustum(TRIM, x, z, 0.55, 0.9, 12.4, 13.5, seg=10)
        f.box(STONE, *part(3.8, 10.4), 13.5, 15.9, 0.0, 2.4)                     # the entablature over them
        f.box(TRIM, *part(3.5, 10.6), 15.9, 17.0, -deep - 0.3, 2.8)
        f.box(STONE, *part(4.0, 10.2), 17.0, 20.2, 0.0, 2.2)                     # the pedestals of the figures
        f.box(TRIM, *part(3.9, 10.3), 20.2, 20.5, 0.0, 2.3)
        f.box(STONE, *part(4.0, 9.4), 17.0, 18.0, -deep, 0.0)
        for u in (5.6, 8.6):
            standing(m, s * u, front + 1.1, 20.5, 5.0, 0)
        f.box(TRIM, *part(8.2, 9.6), 20.5, 29.4, -1.2, 0.35)                     # the attic's corner pilasters
        f.box(STONE, *part(6.5, 7.7), 25.9, 28.6, 0.0, 0.15)
        # The arms over the arch: a shield between two spread wings of carving.
        wing = [(1.0, 24.0), (3.9, 22.4), (5.4, 24.4), (4.9, 28.9), (1.0, 26.8)]
        f.poly(TRIM, [(s * u, y) for u, y in wing], 0.0, 0.35)
        for k in range(4):
            f.poly(STONE, [(s * u, y) for u, y in ((1.5, 24.3 + 0.6 * k), (4.8, 24.2 + 1.1 * k), (4.8, 24.6 + 1.1 * k), (1.5, 24.55 + 0.6 * k))], 0.35, 0.5)
        r.box(TRIM, *part(4.6, 5.8), 0.0, 16.0, 0.0, 0.35)                       # the plainer side, to Rua Augusta
        r.box(TRIM, *part(8.6, 9.8), 0.0, 16.0, 0.0, 0.35)
        for y0, y1 in ((3.0, 6.4), (9.4, 12.4)):
            r.window(s * 7.2, y0, y1, 1.4)
        r.box(TRIM, *part(8.2, 9.6), 17.0, 29.4, 0.0, 0.35)
        side_bay(m, s)
    f.arch(STONE, -9.4, 9.4, 0.0, 4.0, 18.0, 29.5, -deep, 0.0, seg=12)
    for s in (-1, 1):                                                            # the attic's ends
        m.face(STONE, [(s * 9.4, 17.0, back), (s * 9.4, 17.0, front), (s * 9.4, 29.5, front), (s * 9.4, 29.5, back)], (0.0, 23.0, (front + back) / 2))
    f.ring(TRIM, 0.0, 4.0, 4.75, 18.0, 0.0, 0.45, seg=10)
    r.ring(TRIM, 0.0, 4.0, 4.75, 18.0, 0.0, 0.3, seg=10)
    m.ellipsoid(TRIM, 0.0, 26.0, front + 0.35, 1.7, 2.1, 0.55, seg=10, rings=6)
    m.ellipsoid(TRIM, 0.0, 28.5, front + 0.45, 1.0, 0.8, 0.5, seg=8, rings=4)
    m.tube(TRIM, (0.0, 26.0, back), (0.0, 26.0, back - 0.4), 1.9, 1.9, seg=16)   # the clock, to Rua Augusta
    m.tube("sign_white", (0.0, 26.0, back - 0.4), (0.0, 26.0, back - 0.5), 1.5, 1.5, seg=16)
    m.box("sign_black", -0.08, 0.08, 26.0, 27.2, back - 0.6, back - 0.5)
    m.box("sign_black", 0.0, 0.85, 25.92, 26.08, back - 0.6, back - 0.5)
    m.box(STONE, -9.9, 9.9, 29.4, 30.1, back - 0.6, front + 0.7)                 # the cornice and the terrace behind its parapet
    m.box(TRIM, -10.4, 10.4, 30.1, 30.6, back - 1.0, front + 1.2)
    m.box("paving", -9.4, 9.4, 30.6, 30.7, back, front + 0.2)
    for a, b, c, d in ((-9.6, 9.6, back - 0.2, back + 0.3), (-9.6, 9.6, front, front + 0.5),
                       (-9.6, -9.1, back + 0.3, front), (9.1, 9.6, back + 0.3, front)):
        m.box(STONE, a, b, 30.6, 31.8, c, d)
    m.box("glass", 5.4, 7.6, 30.7, 33.0, back + 3.0, back + 5.4)                 # the stair and lift head
    m.box("steel", 5.3, 7.7, 33.0, 33.2, back + 2.9, back + 5.5)
    # Glory, 7 m tall with her plinth, crowning Genius and Valour.
    z = front - 1.6
    m.box(STONE, -4.6, 4.6, 30.6, 32.4, z - 1.6, z + 1.6)
    m.box(TRIM, -2.2, 2.2, 32.4, 33.6, z - 1.4, z + 1.5)
    m.frustum(TRIM, 0.0, z, 1.15, 0.75, 33.6, 36.6, seg=8)
    m.frustum(TRIM, 0.0, z, 0.75, 0.5, 36.6, 38.0, seg=8)
    m.ellipsoid(TRIM, 0.0, 38.5, z, 0.42, 0.5, 0.42, seg=8, rings=4)
    for s in (-1, 1):
        m.beam(TRIM, (s * 0.4, 37.6, z), (s * 2.3, 36.7, z + 0.4), 0.34)
        for k in range(8):                                                       # the wreath in each hand
            a, b = 2 * math.pi * k / 8, 2 * math.pi * (k + 1) / 8
            m.beam("green_paint", (s * 2.7 + 0.45 * math.cos(a), 36.7, z + 0.4 + 0.45 * math.sin(a)),
                   (s * 2.7 + 0.45 * math.cos(b), 36.7, z + 0.4 + 0.45 * math.sin(b)), 0.14)
        m.ellipsoid(TRIM, s * 3.3, 33.2, z + 0.2, 1.2, 0.9, 1.1, seg=8, rings=4)  # the two seated below her
        m.frustum(TRIM, s * 3.2, z, 0.75, 0.5, 33.2, 35.2, seg=6)
        m.ellipsoid(TRIM, s * 3.2, 35.6, z, 0.36, 0.44, 0.36, seg=6, rings=4)
        m.beam(TRIM, (s * 3.6, 33.2, z + 0.6), (s * 4.6, 32.5, z + 1.2), 0.5)
    m.beam("iron", (-3.6, 33.0, z - 0.6), (-4.6, 36.2, z - 0.6), 0.12)           # Valour's flags
    m.beam("iron", (-3.4, 33.0, z - 0.6), (-3.9, 36.6, z - 0.6), 0.12)
    for x in (-3.0, 3.0):
        lights.append(("warm", x, 1.0, front + 3.0))
    lights.append(("warm", 0.0, 32.0, front + 1.0))


def side_bay(m, s):
    """The stone bay between the arch and the yellow wing, x 10.3..17.4, with a river lying on top."""
    f = Front(m, s * 10.3, -93.5, (float(s), 0.0), (0.0, 1.0))
    w, depth = 7.1, 31.5
    a = (w - PITCH) / 2
    half = PILLAR / 2
    f.box("paving", 0.0, w, 0.0, FLOOR, -depth, 0.0)
    f.box(WALL, 0.0, w, FLOOR, EAVES, -depth, -5.0)
    f.box(STONE, 0.0, w, STRING, 19.3, -5.0, 0.0)
    f.box(STONE, 0.0, a + half, FLOOR, STRING, -5.0, 0.0)
    f.box(STONE, a + PITCH - half, w, FLOOR, STRING, -5.0, 0.0)
    f.arch(STONE, a + half, a + PITCH - half, w / 2, (PITCH - PILLAR) / 2, SPRING, STRING, -1.5, 0.0)
    f.box("window", w / 2 - 1.2, w / 2 + 1.2, FLOOR, 5.4, -5.05, -4.88)
    f.window(w / 2, 9.4, 12.6, 1.35, balcony=True)
    f.box(TRIM, 0.0, w, STRING, STRING + 0.45, 0.0, 0.25)
    for u in (0.9, w - 0.9):
        f.box(TRIM, u - 0.75, u + 0.75, STRING + 0.45, 13.5, 0.0, 0.3)
    f.box(TRIM, 0.0, w, 16.3, 17.0, -5.2, 0.6)
    f.box(TRIM, 0.0, w, 19.0, 19.4, -4.0, 0.3)
    m.gable_roof(TILE, *sorted((s * 10.3, s * 17.4)), -125.4, -98.5, EAVES, 2.6, along="z", hip=2.0)
    b = Front(m, s * 10.3, -125.0, (float(s), 0.0), (0.0, -1.0))
    plain(b, w, 2)
    plain(Front(m, s * 10.3, -125.0, (0.0, 1.0), (float(-s), 0.0)), 19.4, 5)      # on Rua Augusta
    # The Tagus and the Douro: an old man lying on a scroll, his head towards the arch.
    z = -95.2
    m.taper(TRIM, 5.4, 4.2, 19.4, 20.4, z - 1.1, z + 1.1, z - 0.9, z + 0.9, cx=s * 13.7, cx1=s * 13.3)
    m.beam(TRIM, (s * 12.2, 21.3, z), (s * 15.6, 20.6, z + 0.2), 0.9)
    m.beam(TRIM, (s * 12.6, 21.0, z), (s * 11.6, 22.8, z), 1.0)
    m.ellipsoid(TRIM, s * 11.5, 23.4, z, 0.45, 0.55, 0.45, seg=6, rings=4)
    m.beam(TRIM, (s * 11.9, 22.3, z + 0.4), (s * 13.2, 21.5, z + 0.9), 0.4)


def north_block(m, s):
    """x 17.4..65.4 on one side of the arch, z -125..-93.5: ten bays."""
    length, depth = 48.0, 31.5
    f = Front(m, s * 17.4, -93.5, (float(s), 0.0), (0.0, 1.0))
    arcaded(f, length, 0.6, 10, depth)
    m.gable_roof(TILE, *sorted((s * 17.2, s * 65.8)), -125.5, -94.2, EAVES, 6.0, along="x", hip=12.0)
    plain(Front(m, s * 65.4, -125.0, (0.0, 1.0), (float(s), 0.0)), depth - 5.0, 6)
    plain(Front(m, s * 17.4, -125.0, (float(s), 0.0), (0.0, -1.0)), length, 11)
    m.box("paving", *sorted((s * 17.4, s * 65.4)), 0.0, FLOOR, -93.5, -87.5)
    trophy(m, s * 64.4, -94.5, EAVES + 0.25, 3.6)
    trophy(m, s * 18.4, -94.5, EAVES + 0.25, 3.0)


def side_wing(m, lights, s):
    """x 96.5..112.5 on one side of the square, z -80..52, and the tower on the river, z 52..76."""
    length, depth = 132.0, 16.0
    f = Front(m, s * 96.5, -80.0, (0.0, 1.0), (float(-s), 0.0))
    arcaded(f, length, 3.6, 28, depth)
    m.gable_roof(TILE, *sorted((s * 97.2, s * 112.9)), -80.4, 52.0, EAVES, 4.6, along="z", hip=5.0)
    plain(Front(m, s * 112.5, -80.0, (0.0, 1.0), (float(s), 0.0)), length, 24)
    plain(Front(m, s * 97.5, -80.0, (float(s), 0.0), (0.0, -1.0)), depth - 1.0, 4)
    trophy(m, s * 97.6, -79.0, EAVES + 0.25, 3.6)
    tower(m, s)
    m.box("paving", *sorted((s * 77.0, s * 96.5)), 0.0, FLOOR, -80.0, 52.0)
    m.box("paving", *sorted((s * 77.0, s * 88.8)), 0.0, FLOOR, 52.0, 76.2)
    for z in (-64.7, -37.8, -10.0, 17.3, 44.8):
        lamp(m, lights, s * 80.0, z)
    for k in range(18):                                                      # the cafes under the arcade
        z = -60.0 + 5.4 * k
        if k % 6 != 5:
            parasol(m, s * 92.0, z)
            parasol(m, s * 88.4, z + 0.4)


def tower(m, s):
    x0, x1, z0, z1, top = 89.0, 112.5, 52.0, 76.0, 26.2
    lo, hi = sorted((s * x0, s * x1))
    m.box(STONE, lo, hi, 0.0, top, z0, z1)
    m.box(TRIM, lo - 0.35, hi + 0.35, 7.3, 7.9, z0 - 0.3, z1 + 0.35)
    m.box(TRIM, lo - 0.3, hi + 0.3, 16.4, 16.9, z0 - 0.3, z1 + 0.3)
    m.box(TRIM, lo - 0.7, hi + 0.7, top - 0.7, top, z0 - 0.7, z1 + 0.7)
    for a, b, c, d in ((lo, hi, z0, z0 + 0.4), (lo, hi, z1 - 0.4, z1), (lo, lo + 0.4, z0 + 0.4, z1 - 0.4), (hi - 0.4, hi, z0 + 0.4, z1 - 0.4)):
        m.box(STONE, a, b, top, top + 0.3, c, d)
        m.box(STONE, a, b, top + 1.4, top + 1.7, c, d)
        n = max(1, round(max(b - a, d - c) / 2.0))
        for k in range(n + 1):
            t = 0.35 + (max(b - a, d - c) - 0.7) * k / n
            if b - a > d - c:
                m.box(STONE, a + t - 0.35, a + t + 0.35, top + 0.3, top + 1.4, c + 0.03, d - 0.03)
            else:
                m.box(STONE, a + 0.03, b - 0.03, top + 0.3, top + 1.4, c + t - 0.35, c + t + 0.35)
    m.box("concrete", lo + 0.4, hi - 0.4, top, top + 0.15, z0 + 0.4, z1 - 0.4)
    m.box(STONE, (lo + hi) / 2 - 3.0, (lo + hi) / 2 + 3.0, top + 0.15, top + 2.2, 61.0, 67.0)
    m.frustum("iron", (lo + hi) / 2, 64.0, 0.12, 0.06, top + 2.2, top + 10.0, seg=6)
    for x in (lo + 1.0, hi - 1.0):
        for z in (z0 + 1.0, z1 - 1.0):
            trophy(m, x, z, top + 1.7, 3.8)
    w, d = x1 - x0, z1 - z0
    faces = [(Front(m, s * x0, z0, (0.0, 1.0), (float(-s), 0.0)), d, True, 0.0),
             (Front(m, s * x1, z0, (0.0, 1.0), (float(s), 0.0)), d, False, 0.0),
             (Front(m, s * x0, z1, (float(s), 0.0), (0.0, 1.0)), w, True, 0.0),
             (Front(m, s * x0, z0, (float(s), 0.0), (0.0, -1.0)), w, False, 20.0)]
    for f, length, main, above in faces:
        for u in (0.0, length - 1.7):
            for y0, y1 in ((0.0, 7.3), (7.9, 16.4), (16.9, top - 0.7)):
                if y0 >= above - 4.0:
                    f.box(TRIM, u, u + 1.7, y0, y1, 0.0, 0.22)
        for k in range(4):
            c = length * (0.5 + (k - 1.5) * 0.225)
            if above <= 0.0:
                f.window(c, 1.9, 5.3, 1.6, frame=TRIM)
                f.window(c, 9.6, 13.6, 1.8, balcony=True, pediment=True)
            f.window(c, 18.9, 22.0, 1.7, balcony=main)
        if main:
            f.box(TRIM, length / 2 - 1.5, length / 2 + 1.5, 0.0, 6.2, 0.0, 0.3)                   # the door in the middle
            f.box("door", length / 2 - 1.0, length / 2 + 1.0, FLOOR, 5.0, 0.3, 0.4)
            f.box(TRIM, length / 2 - 2.6, length / 2 + 2.6, 7.9, 8.2, 0.35, 1.3)
            f.box(TRIM, length / 2 - 0.55, length / 2 + 0.55, 22.8, 25.0, 0.0, 0.2)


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
                      storeys=storeys, jobs=jobs, visitors=visitors, basement_levels=0, depth_m=2.0, icon="landmark")(build)
        TABLES[asset_id] = table

    def attraction(points, capacity, stay, outdoor, *hours):
        return "\n".join(["[attraction]", 'kind = "landmark"', f"points = {points}", f"capacity = {capacity}", *hours,
                          f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""])

    closed = "[attraction]\nnone = true\n"

    def square(m, lights):
        paving(m, lights)
        statue(m)

    piece(SQUARE, square, "Praça do Comércio",
          "Lisbon's great waterfront square, laid out after the earthquake of 1755 where the royal palace had stood: a paved field of lozenges open to the Tagus, with Machado de Castro's bronze statue of King José I on horseback in the middle, unveiled in 1775.",
          "Praca do Comercio", "way/677181958", 1, 4, 120, attraction(170, 29300, 40, True))
    piece(ARCH, rua_augusta_arch, "Rua Augusta Arch",
          "The triumphal arch between the Praça do Comércio and Rua Augusta, finished in 1873: six tall columns, the figures of Viriato, Vasco da Gama, Pombal and Nuno Álvares Pereira, the rivers Tagus and Douro at its sides and Glory on top, crowning Genius and Valour. A lift and a spiral stair lead to the viewpoint on its roof, open since 2013.",
          "Arco da Rua Augusta", "way/41683195", 6, 6, 20,
          attraction(200, 700, 30, True, "open = 10.0", "close = 19.0", 'days = "daily"', "ticket = 3.5"))
    for asset_id, s, side, real, osm in ((NORTH_WEST, 1, "west", "poente", "way/96313048"), (NORTH_EAST, -1, "east", "nascente", "relation/3282309")):
        piece(asset_id, lambda m, lights, s=s: north_block(m, s), f"Praça do Comércio, north wing ({side})",
              f"The part of the square's north wing {side} of the Rua Augusta Arch: ten bays of stone arcade under two yellow floors with balconies, a balustrade and a tiled roof, home to ministries and cafes.",
              f"Praca do Comercio, ala norte ({real})", osm, 3, 7, 10, closed)
    for asset_id, s, side, real, osm in ((WEST, 1, "west", "poente", "way/96315896"), (EAST, -1, "east", "nascente", "relation/275363")):
        piece(asset_id, lambda m, lights, s=s: side_wing(m, lights, s), f"Praça do Comércio, {side} wing",
              f"The long {side} wing of the square: 28 bays of stone arcade with cafes under it, two yellow floors above, and at the river end a square stone tower 28 m tall.",
              f"Praca do Comercio, ala {real} e torreao", osm, 3, 8, 20, closed)

    g["SITES"][SQUARE] = {
        "name": "Praça do Comércio and Rua Augusta Arch", "real_name": "Praça do Comércio e Arco da Rua Augusta", "main": SQUARE,
        "description": "Lisbon's great waterfront square, rebuilt after the earthquake of 1755: the paved square with the statue of King José I, the Rua Augusta Arch with its viewpoint, and the yellow arcaded wings on three sides, the two long ones ending in stone towers on the Tagus. Streets and trams run between the square and its wings.",
        "pieces": [SQUARE, ARCH, NORTH_WEST, NORTH_EAST, WEST, EAST], "ground": "pad"}
