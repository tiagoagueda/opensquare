"""The wild animals on land, for core.wildlife (issue #1690). Not a generator: wildlife.py imports ASSETS.
Conventions, moving parts and their names: wildlife.py.

How they are drawn: skins, closed surfaces through a row of rings. The trunk is one skin from the rump to the chest;
each leg, the neck with the head, and the tail are parts with their pivot inside the trunk, so they stay joined when
they swing. Everything is written in the animal's own coordinates, metres: a ring of the middle line is
(y, z, half width, half height), any other (x, y, z, half width, half height). Coats are painted on the faces."""

import math

import lowpoly
from lowpoly import _cross, _dot, _norm, _sub
from wildlife_parts import animal

lowpoly.MATERIALS.update({
    "wl_dark": (0.07, 0.06, 0.06, 0.0, 0.7),            # eyes, noses, hooves, black coats
    "wl_black": (0.13, 0.11, 0.10, 0.0, 0.95),
    "wl_white": (0.90, 0.88, 0.83, 0.0, 0.95),
    "wl_cream": (0.80, 0.70, 0.54, 0.0, 0.95),
    "wl_pink": (0.72, 0.48, 0.40, 0.0, 0.9),
    "wl_horn": (0.33, 0.27, 0.20, 0.0, 0.8),
    "wl_antler": (0.56, 0.44, 0.30, 0.0, 0.8),
    "wl_ivory": (0.88, 0.84, 0.72, 0.0, 0.6),
    "wl_red_deer": (0.46, 0.25, 0.13, 0.0, 0.95),
    "wl_red_deer_dark": (0.29, 0.17, 0.10, 0.0, 0.95),
    "wl_roe": (0.60, 0.33, 0.15, 0.0, 0.95),
    "wl_boar": (0.22, 0.18, 0.15, 0.0, 1.0),
    "wl_boar_light": (0.36, 0.30, 0.25, 0.0, 1.0),
    "wl_fox": (0.74, 0.32, 0.10, 0.0, 0.95),
    "wl_wolf": (0.42, 0.39, 0.35, 0.0, 0.95),
    "wl_wolf_dark": (0.26, 0.24, 0.23, 0.0, 0.95),
    "wl_wolf_light": (0.66, 0.60, 0.51, 0.0, 0.95),
    "wl_bear": (0.33, 0.20, 0.12, 0.0, 1.0),
    "wl_bear_dark": (0.22, 0.13, 0.08, 0.0, 1.0),
    "wl_bear_light": (0.50, 0.35, 0.22, 0.0, 1.0),
    "wl_hare": (0.55, 0.40, 0.25, 0.0, 0.95),
    "wl_ibex": (0.47, 0.38, 0.29, 0.0, 0.95),
    "wl_ibex_dark": (0.26, 0.20, 0.16, 0.0, 0.95),
    "wl_moose": (0.21, 0.14, 0.10, 0.0, 0.95),
    "wl_moose_leg": (0.52, 0.45, 0.38, 0.0, 0.95),
    "wl_bison": (0.41, 0.26, 0.15, 0.0, 1.0),
    "wl_bison_mane": (0.20, 0.12, 0.08, 0.0, 1.0),
    "wl_coyote": (0.58, 0.46, 0.32, 0.0, 0.95),
    "wl_coyote_back": (0.42, 0.35, 0.28, 0.0, 0.95),
    "wl_raccoon": (0.44, 0.41, 0.37, 0.0, 0.95),
    "wl_guanaco": (0.66, 0.41, 0.21, 0.0, 0.95),
    "wl_guanaco_face": (0.38, 0.35, 0.33, 0.0, 0.95),
    "wl_jaguar": (0.80, 0.55, 0.23, 0.0, 0.95),
    "wl_capybara": (0.49, 0.32, 0.18, 0.0, 0.95),
    "wl_capybara_dark": (0.33, 0.22, 0.14, 0.0, 0.95),
    "wl_anteater": (0.35, 0.31, 0.28, 0.0, 1.0),
    "wl_elephant": (0.43, 0.40, 0.37, 0.0, 0.95),
    "wl_elephant_asian": (0.37, 0.35, 0.35, 0.0, 0.95),
    "wl_giraffe": (0.86, 0.72, 0.48, 0.0, 0.95),
    "wl_giraffe_patch": (0.54, 0.29, 0.12, 0.0, 0.95),
    "wl_lion": (0.74, 0.54, 0.30, 0.0, 0.95),
    "wl_lion_mane": (0.40, 0.23, 0.11, 0.0, 1.0),
    "wl_rhino": (0.50, 0.48, 0.45, 0.0, 0.95),
    "wl_gazelle": (0.70, 0.45, 0.22, 0.0, 0.95),
    "wl_dromedary": (0.74, 0.56, 0.35, 0.0, 0.95),
    "wl_dromedary_dark": (0.52, 0.37, 0.22, 0.0, 1.0),
    "wl_oryx_leg": (0.30, 0.20, 0.14, 0.0, 0.95),
    "wl_tiger": (0.84, 0.42, 0.10, 0.0, 0.95),
    "wl_macaque": (0.52, 0.41, 0.27, 0.0, 0.95),
    "wl_kangaroo": (0.60, 0.33, 0.19, 0.0, 0.95),
    "wl_kangaroo_light": (0.78, 0.64, 0.50, 0.0, 0.95),
    "wl_emu": (0.29, 0.23, 0.18, 0.0, 1.0),
    "wl_emu_neck": (0.33, 0.42, 0.50, 0.0, 0.9),
    "wl_koala": (0.53, 0.52, 0.52, 0.0, 1.0),
    "wl_reindeer": (0.38, 0.31, 0.26, 0.0, 0.95),
    "wl_reindeer_neck": (0.80, 0.76, 0.69, 0.0, 0.95),
})

ASSETS = []


def wild(*args, **kwargs):
    return animal(ASSETS, *args, **kwargs)


# ---- the parts of an animal -------------------------------------------------

def _coat(paint, up):
    """The material of a face: paint is one name, or names from the back down: (back, side, belly), or
    (back, upper side, side, lower side, belly). up: how far the face looks up the ring, 1 to -1."""
    if isinstance(paint, str):
        return paint
    if len(paint) == 3:
        paint = (paint[0], paint[0], paint[1], paint[2], paint[2])
    return paint[0 if up > 0.9 else 1 if up > 0.3 else 2 if up > -0.3 else 3 if up > -0.9 else 4]


class Part:
    """A piece of an animal, drawn in the animal's coordinates whatever the pivot of its node."""

    def __init__(self, mesh, origin=(0.0, 0.0, 0.0)):
        self.mesh, self.origin = mesh, origin

    def _face(self, mat, points, centre, s):
        o = self.origin
        self.mesh.face(mat, [(s * p[0] - o[0], p[1] - o[1], p[2] - o[2]) for p in points],
                       (s * centre[0] - o[0], centre[1] - o[1], centre[2] - o[2]))

    def skin(self, paint, rings, seg=6, caps=(True, True), level=False, side=(1.0, 0.0, 0.0), sides=(1,)):
        """A surface through rings of seg corners (an even number for the middle line), across the path or, with
        level, flat. A ring of no width is a point. paint: one coat, or a list with one a band (the last repeats).
        caps: whether the ends are closed (no need inside another part). side: the way half widths are measured.
        sides: (1,) as written, (1, -1) with its mirror image. Returns the corners, for mark()."""
        rings = [(0.0,) + tuple(r) if len(r) == 4 else tuple(r) for r in rings]
        centres = [r[:3] for r in rings]
        turn = [2 * math.pi * (i + 0.5) / seg for i in range(seg)]
        most_c, most_s = max(abs(math.cos(t)) for t in turn), max(abs(math.sin(t)) for t in turn)
        steps = [_norm(_sub(b, a)) for a, b in zip(centres, centres[1:])]
        corners = []
        for i, (x, y, z, w, h) in enumerate(rings):
            if level:
                u, n = (1.0, 0.0, 0.0), (0.0, 0.0, 1.0)
            else:
                before, after = steps[max(0, i - 1)], steps[min(i, len(steps) - 1)]
                t = _norm(tuple(before[k] + after[k] for k in range(3)))
                along = _dot(side, t)
                u = _norm(tuple(side[k] - along * t[k] for k in range(3)))
                n = _cross(t, u)
            if w <= 1e-6:
                corners.append([(x, y, z)] * seg)
                continue
            corners.append([tuple((x, y, z)[k] + w * math.cos(t) / most_c * u[k] + h * math.sin(t) / most_s * n[k]
                                  for k in range(3)) for t in turn])
        paints = [paint] if isinstance(paint, (str, tuple)) else list(paint)
        for s in sides:
            for b in range(len(rings) - 1):
                coat = paints[min(b, len(paints) - 1)]
                centre = tuple((centres[b][k] + centres[b + 1][k]) / 2 for k in range(3))
                for i in range(seg):
                    j = (i + 1) % seg
                    a, c = corners[b], corners[b + 1]
                    points = [a[i], a[j], c[j], c[i]]
                    if rings[b][3] <= 1e-6:
                        points = [a[i], c[j], c[i]]
                    elif rings[b + 1][3] <= 1e-6:
                        points = [a[i], a[j], c[i]]
                    self._face(_coat(coat, math.sin(2 * math.pi * (i + 1) / seg)), points, centre, s)
            for end, inner, b in ((0, 1, 0), (-1, -2, len(rings) - 2)):
                if caps[end] and rings[end][3] > 1e-6:
                    self._face(_coat(paints[min(b, len(paints) - 1)], 0.0), corners[end], centres[inner], s)
        return corners

    def mark(self, mat, corners, band, face, shape, lift=0.012):
        """A flat marking on both flanks of a skin, lift proud of it. face: which face round the ring, counted from
        the upper left one (-1 is the flank below it). shape: its corners as (up the face, along the band), 0 to 1."""
        seg = len(corners[0])
        a, b = corners[band][face % seg], corners[band][(face + 1) % seg]
        d, c = corners[band + 1][face % seg], corners[band + 1][(face + 1) % seg]
        middle = tuple(math.fsum(p[k] for p in corners[band] + corners[band + 1]) / (2 * seg) for k in range(3))

        def at(u, v):
            return tuple((a[k] * (1 - u) + b[k] * u) * (1 - v) + (d[k] * (1 - u) + c[k] * u) * v for k in range(3))

        points = [at(u, v) for u, v in shape]
        n = _norm(_cross(_sub(points[1], points[0]), _sub(points[2], points[0])))
        if _dot(n, _sub(points[0], middle)) < 0:
            n = (-n[0], -n[1], -n[2])
        points = [tuple(p[k] + lift * n[k] for k in range(3)) for p in points]
        for s in (1, -1):
            self._face(mat, points, middle, s)

    def spike(self, mat, base, tip, w, h=None, seg=3, sides=(1, -1)):
        """A pair of pointed things, or one: a tine, an ear, an eye. w, h: the half width and depth of its root."""
        t = _norm(_sub(tip, base))
        side = (1.0, 0.0, 0.0) if abs(t[0]) < 0.75 else (0.0, 1.0, 0.0)
        self.skin(mat, [tuple(base) + (w, w if h is None else h), tuple(tip) + (0.0, 0.0)], seg, (False, False),
                  side=side, sides=sides)

    def ears(self, mat, base, tip, w, h=None):
        """A pair of pointed ears, flat to the front."""
        self.spike(mat, base, tip, w, w * 0.4 if h is None else h, seg=4)

    def round_ears(self, mat, base, tip, w):
        """A pair of blunt ears, flat to the front."""
        side = (1.0, 0.0, 0.0) if abs(tip[0] - base[0]) < abs(tip[1] - base[1]) else (0.0, 1.0, 0.0)
        self.skin(mat, [tuple(base) + (w, w * 0.5), tuple(tip) + (w * 0.7, w * 0.35)], 4, (False, True), side=side,
                  sides=(1, -1))

    def disc_ears(self, mat, centre, r, depth, inner=None):
        """A pair of round ears facing the front, their front face in the colour inner."""
        x, y, z = centre
        corners = self.skin(mat, [(x, y, z - depth / 2, r * 0.9, r * 0.9), (x, y, z + depth / 2, r, r)], 6, (True, False), sides=(1, -1))
        for s in (1, -1):
            self._face(inner or mat, corners[1], (x, y, z - depth), s)

    def eyes(self, x, y, z, r):
        """A pair of eyes at the sides of the head, half their depth proud of it at x."""
        self.spike("wl_dark", (x - r, y, z), (x + r * 0.6, y, z + r * 0.2), r)

    def horns(self, mat, points, seg=3, side=(0.0, 0.0, 1.0)):
        """A pair of curved horns or antler beams through points (x, y, z, radius); the last radius may be 0."""
        self.skin(mat, [p + (p[3],) if len(p) == 4 else p for p in points], seg, (False, True), side=side, sides=(1, -1))


def trunk(m, paint, rings, seg=8):
    """The trunk, from the rump to the chest: (part, corners)."""
    p = Part(m)
    return p, p.skin(paint, rings, seg)


def head(m, y, z):
    """The neck and head, pitching about (y, z): for grazers low in the chest, so the muzzle comes down to the grass."""
    return Part(m.child("head", (0.0, y, z)), (0.0, y, z))


def tail(m, y, z):
    return Part(m.child("tail", (0.0, y, z)), (0.0, y, z))


def tufted(m, coat, tuft, y, z, end_y, end_z, r):
    """A thin tail with a tuft, from its root (y, z) down to (end_y, end_z)."""
    def at(f, k):
        return (y + (end_y - y) * f, z + (end_z - z) * f, r * k, r * k)

    tail(m, y, z).skin([coat, tuft], [at(-0.06, 1.0), at(0.62, 0.8), at(0.80, 2.0), at(1.0, 0.0)], 4)


def split(rings, counts):
    """The rings with each band cut into so many: the stripes of a zebra."""
    out = [rings[0]]
    for a, b, n in zip(rings, rings[1:], counts):
        out += [tuple(p + (q - p) * k / n for p, q in zip(a, b)) for k in range(1, n + 1)]
    return out


def limbs(m, name, at, paint, rings, seg=4):
    """A pair of legs hanging from (x, y, z) either side; rings lie flat, the first inside the trunk, the last at
    y = 0. name: arm (front) or leg (hind)."""
    x, y, z = at
    for s, letter in ((1, "l"), (-1, "r")):
        o = (s * x, y, z)
        Part(m.child(f"{name}-{letter}", o), o).skin(paint, rings, seg, (False, True), level=True, sides=(s,))


def hoofed(m, fore, hind, paint):
    """Four legs of a hoofed animal. fore, hind: (x, y, z of the pivot, half width and depth of the shoulder or
    haunch, half thickness of the shin). paint: (upper, lower) coats, or (upper, lower, thigh)."""
    paint = (paint, paint) if isinstance(paint, str) else paint
    upper, lower, thigh = paint[0], paint[1], paint[-1] if len(paint) == 3 else paint[0]
    x, y, z, w, d, t = fore
    limbs(m, "arm", (x, y, z), [upper, lower],
          [(x, y * 1.10, z, w, d), (x, y * 0.46, z + 0.02 * y, t * 1.15, t * 1.35), (x, 0.0, z + 0.02 * y, t * 1.25, t * 1.5)])
    x, y, z, w, d, t = hind
    limbs(m, "leg", (x, y, z), [upper, thigh, lower],
          [(x, y * 1.10, z, w, d), (x, y * 0.72, z + 0.03 * y, w * 0.8, d * 0.62),
           (x, y * 0.47, z - 0.12 * y, t * 1.1, t * 1.6), (x, 0.0, z - 0.06 * y, t * 1.25, t * 1.5)])


def pawed(m, fore, hind, paint):
    """Four legs of an animal on paws; the arguments of hoofed()."""
    upper, lower = (paint, paint) if isinstance(paint, str) else paint
    x, y, z, w, d, t = fore
    limbs(m, "arm", (x, y, z), [upper, lower],
          [(x, y * 1.12, z, w, d), (x, y * 0.30, z, t * 1.05, t * 1.2), (x, 0.0, z + t * 0.7, t * 1.45, t * 2.0)])
    x, y, z, w, d, t = hind
    limbs(m, "leg", (x, y, z), [upper, upper, lower],
          [(x, y * 1.12, z, w, d), (x, y * 0.62, z + 0.08 * y, w * 0.8, d * 0.7),
           (x, y * 0.30, z - 0.16 * y, t, t * 1.3), (x, 0.0, z - 0.10 * y + t * 0.9, t * 1.45, t * 2.0)])


# ---- general: the north and more than one region ------------------------------

@wild("animal-red-deer-stag", "Red deer stag",
      "A grown red deer stag with a maned neck and branching antlers, 1.2 m at the shoulder and 2.2 m to the antlers' tips.",
      ["land"], ["boreal", "temperate", "mediterranean"], ["woods", "heath", "open"], (1, 3), 1.2,
      regions=["europe", "middle-east"])
def red_deer_stag(m):
    c, d = "wl_red_deer", "wl_red_deer_dark"
    trunk(m, ["wl_cream", (c, c, c, d, d)],
          [(1.02, -0.80, 0.07, 0.10), (1.00, -0.68, 0.15, 0.19), (0.96, -0.30, 0.19, 0.22), (0.93, 0.12, 0.20, 0.25),
           (0.95, 0.44, 0.17, 0.26), (1.02, 0.66, 0.09, 0.15)])
    hoofed(m, (0.10, 0.92, 0.42, 0.075, 0.14, 0.032), (0.10, 0.96, -0.50, 0.085, 0.18, 0.034), (c, d))
    h = head(m, 0.90, 0.56)
    h.skin(d, [(0.98, 0.44, 0.12, 0.20), (1.28, 0.70, 0.095, 0.16), (1.58, 0.84, 0.06, 0.09)])
    h.skin([c, c, d], [(1.61, 0.75, 0.05, 0.06), (1.59, 0.88, 0.075, 0.085), (1.51, 1.05, 0.05, 0.055),
                       (1.45, 1.18, 0.035, 0.04)])
    h.ears(c, (0.05, 1.63, 0.79), (0.22, 1.70, 0.72), 0.045)
    h.eyes(0.07, 1.60, 0.92, 0.018)
    h.horns("wl_antler", [(0.04, 1.64, 0.82, 0.036), (0.24, 1.86, 0.66, 0.032), (0.36, 2.08, 0.72, 0.026),
                          (0.30, 2.26, 0.86, 0.0)])
    for base, tip in (((0.07, 1.68, 0.80), (0.14, 1.76, 1.06)), ((0.24, 1.86, 0.66), (0.36, 1.98, 0.92)),
                      ((0.35, 2.05, 0.71), (0.48, 2.24, 0.62))):
        h.spike("wl_antler", base, tip, 0.024)
    tail(m, 1.10, -0.74).skin(c, [(1.10, -0.72, 0.04, 0.04), (0.93, -0.87, 0.0, 0.0)], 4)


@wild("animal-red-deer-hind", "Red deer hind",
      "A grown red deer hind, slender and without antlers, 1.1 m at the shoulder.",
      ["land"], ["boreal", "temperate", "mediterranean"], ["woods", "heath", "open"], (3, 12), 1.2,
      regions=["europe", "middle-east"])
def red_deer_hind(m):
    c = "wl_red_deer"
    trunk(m, ["wl_cream", (c, c, "wl_cream")],
          [(0.92, -0.71, 0.06, 0.09), (0.91, -0.60, 0.14, 0.17), (0.88, -0.26, 0.17, 0.19), (0.86, 0.12, 0.17, 0.21),
           (0.88, 0.40, 0.14, 0.20), (0.94, 0.58, 0.07, 0.11)], 6)
    hoofed(m, (0.085, 0.85, 0.37, 0.06, 0.11, 0.027), (0.085, 0.88, -0.44, 0.07, 0.155, 0.029), c)
    h = head(m, 0.80, 0.50)
    h.skin(c, [(0.90, 0.40, 0.08, 0.15), (1.18, 0.62, 0.055, 0.09), (1.42, 0.74, 0.045, 0.065)])
    h.skin([c, c, "wl_red_deer_dark"], [(1.45, 0.66, 0.045, 0.05), (1.43, 0.78, 0.065, 0.075),
                                        (1.36, 0.93, 0.042, 0.047), (1.31, 1.05, 0.03, 0.034)])
    h.ears(c, (0.045, 1.47, 0.69), (0.20, 1.58, 0.63), 0.05)
    h.eyes(0.06, 1.44, 0.82, 0.017)
    tail(m, 0.99, -0.65).skin(c, [(0.99, -0.63, 0.035, 0.035), (0.83, -0.77, 0.0, 0.0)], 4)


@wild("animal-roe-deer", "Roe deer",
      "A roebuck: a small deer with short forked antlers and a white rump, 70 cm at the shoulder.",
      ["land"], ["boreal", "temperate", "mediterranean"], ["woods", "heath", "open"], (1, 4), 1.0,
      regions=["europe", "middle-east"])
def roe_deer(m):
    c = "wl_roe"
    trunk(m, ["wl_white", (c, c, c, c, "wl_cream")],
          [(0.62, -0.46, 0.05, 0.08), (0.62, -0.38, 0.09, 0.12), (0.59, -0.06, 0.115, 0.13), (0.57, 0.24, 0.095, 0.13),
           (0.60, 0.38, 0.05, 0.08)])
    hoofed(m, (0.055, 0.54, 0.24, 0.04, 0.075, 0.017), (0.055, 0.60, -0.27, 0.048, 0.10, 0.018), c)
    h = head(m, 0.50, 0.31)
    h.skin(c, [(0.57, 0.25, 0.05, 0.09), (0.76, 0.38, 0.038, 0.055), (0.92, 0.44, 0.032, 0.042)])
    h.skin([c, c, "wl_dark"], [(0.94, 0.39, 0.03, 0.035), (0.93, 0.46, 0.043, 0.048), (0.885, 0.56, 0.027, 0.03),
                               (0.86, 0.62, 0.02, 0.022)])
    h.ears(c, (0.03, 0.955, 0.41), (0.11, 1.05, 0.38), 0.033)
    h.eyes(0.04, 0.94, 0.49, 0.012)
    h.horns("wl_horn", [(0.02, 0.96, 0.44, 0.014), (0.045, 1.08, 0.43, 0.010), (0.05, 1.19, 0.41, 0.0)])
    h.spike("wl_horn", (0.043, 1.06, 0.43), (0.055, 1.14, 0.50), 0.009)


@wild("animal-wild-boar", "Wild boar",
      "A grown wild boar with high bristly shoulders, a long wedge of a head and short tusks, 85 cm at the shoulder.",
      ["land"], ["temperate", "mediterranean", "subtropical", "tropical"], ["woods", "heath", "marsh"], (1, 8), 1.0,
      regions=["europe", "middle-east", "south-asia", "south-east-asia", "east-asia"])
def wild_boar(m):
    c, l = "wl_boar", "wl_boar_light"
    p, _ = trunk(m, [(c, c, l, c, c)],
                 [(0.56, -0.68, 0.07, 0.11), (0.55, -0.56, 0.15, 0.19), (0.54, -0.20, 0.18, 0.23),
                  (0.56, 0.18, 0.19, 0.27), (0.56, 0.42, 0.12, 0.17)])
    p.skin(c, [(0.70, -0.40, 0.015, 0.05), (0.82, 0.12, 0.03, 0.09), (0.72, 0.42, 0.02, 0.07)], 4)
    hoofed(m, (0.10, 0.46, 0.26, 0.065, 0.13, 0.032), (0.10, 0.50, -0.42, 0.075, 0.16, 0.034), c)
    h = head(m, 0.56, 0.34)
    h.skin([c, c, l, "wl_pink"], [(0.57, 0.24, 0.15, 0.22), (0.54, 0.54, 0.12, 0.155), (0.43, 0.74, 0.07, 0.085),
                                  (0.36, 0.92, 0.04, 0.045), (0.355, 0.935, 0.042, 0.047)])
    h.ears(c, (0.08, 0.64, 0.50), (0.14, 0.82, 0.47), 0.05)
    h.eyes(0.095, 0.54, 0.65, 0.014)
    h.spike("wl_ivory", (0.055, 0.38, 0.80), (0.085, 0.47, 0.83), 0.014)
    tail(m, 0.62, -0.68).skin(c, [(0.63, -0.65, 0.025, 0.025), (0.34, -0.76, 0.0, 0.0)], 4)


@wild("animal-red-fox", "Red fox",
      "A red fox with black stockings and a bushy tail tipped white, 38 cm at the shoulder and 1.2 m long with the tail.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical"], ["woods", "heath", "open", "city"], (1, 2), 1.3,
      regions=["europe", "north-america", "middle-east", "south-asia", "east-asia"])
def red_fox(m):
    c, w = "wl_fox", "wl_white"
    trunk(m, [c, (c, c, c), (c, c, w)],
          [(0.315, -0.30, 0.025, 0.035), (0.305, -0.24, 0.055, 0.065), (0.30, -0.04, 0.06, 0.065),
           (0.29, 0.14, 0.065, 0.085), (0.31, 0.25, 0.04, 0.055)], 6)
    pawed(m, (0.035, 0.27, 0.15, 0.025, 0.05, 0.013), (0.035, 0.29, -0.20, 0.03, 0.065, 0.014), (c, "wl_black"))
    h = head(m, 0.32, 0.18)
    h.skin((c, c, w), [(0.31, 0.15, 0.045, 0.065), (0.42, 0.29, 0.04, 0.05)])
    h.skin([(c, c, w), (c, c, w), (c, w, w)], [(0.44, 0.24, 0.035, 0.04), (0.43, 0.32, 0.055, 0.05),
                                               (0.405, 0.39, 0.026, 0.026), (0.39, 0.46, 0.012, 0.012)])
    h.ears("wl_black", (0.035, 0.455, 0.29), (0.05, 0.55, 0.28), 0.026)
    h.eyes(0.043, 0.435, 0.35, 0.008)
    tail(m, 0.33, -0.28).skin([c, c, w], [(0.33, -0.25, 0.02, 0.02), (0.29, -0.38, 0.05, 0.05), (0.21, -0.56, 0.055, 0.055),
                                          (0.17, -0.70, 0.0, 0.0)])


@wild("animal-grey-wolf", "Grey wolf",
      "A grey wolf, deep-chested on long legs with its tail hanging, 80 cm at the shoulder.",
      ["land"], ["boreal", "temperate", "mediterranean", "desert"], ["woods", "heath", "open"], (2, 8), 1.8,
      regions=["europe", "north-america", "middle-east", "south-asia", "east-asia"])
def grey_wolf(m):
    c, b, l = "wl_wolf", "wl_wolf_dark", "wl_wolf_light"
    trunk(m, [(b, c, l)],
          [(0.65, -0.55, 0.05, 0.07), (0.63, -0.45, 0.10, 0.13), (0.62, -0.12, 0.115, 0.135), (0.60, 0.22, 0.125, 0.18),
           (0.64, 0.44, 0.08, 0.12)])
    pawed(m, (0.07, 0.56, 0.24, 0.045, 0.09, 0.026), (0.065, 0.60, -0.38, 0.055, 0.12, 0.026), (c, l))
    h = head(m, 0.66, 0.30)
    h.skin((b, c, l), [(0.64, 0.24, 0.10, 0.15), (0.80, 0.52, 0.09, 0.115)])
    h.skin([(b, c, l), (c, l, l), (b, l, l)], [(0.84, 0.44, 0.07, 0.08), (0.82, 0.57, 0.095, 0.09), (0.78, 0.68, 0.045, 0.05),
                                               (0.75, 0.82, 0.025, 0.028)])
    h.ears(b, (0.055, 0.87, 0.51), (0.07, 1.00, 0.49), 0.035)
    h.eyes(0.077, 0.83, 0.61, 0.012)
    tail(m, 0.68, -0.52).skin([(b, c, c), (b, c, c), b], [(0.68, -0.47, 0.03, 0.03), (0.58, -0.62, 0.05, 0.05),
                                                          (0.36, -0.70, 0.045, 0.045), (0.24, -0.72, 0.0, 0.0)], 4)


@wild("animal-brown-bear", "Brown bear",
      "A brown bear with the hump of muscle over its shoulders, 1.1 m at the shoulder and 2.1 m long.",
      ["land"], ["boreal", "temperate"], ["woods", "heath", "rock", "river"], (1, 3), 1.2,
      regions=["europe", "north-america", "middle-east", "east-asia"])
def brown_bear(m):
    c, b, l = "wl_bear", "wl_bear_dark", "wl_bear_light"
    trunk(m, [(c, c, b)],
          [(0.74, -0.86, 0.14, 0.18), (0.72, -0.68, 0.28, 0.31), (0.68, -0.20, 0.33, 0.33), (0.72, 0.28, 0.31, 0.40),
           (0.75, 0.52, 0.26, 0.36), (0.74, 0.72, 0.17, 0.21)])
    pawed(m, (0.19, 0.62, 0.42, 0.12, 0.21, 0.075), (0.18, 0.64, -0.50, 0.14, 0.24, 0.075), (c, b))
    h = head(m, 0.78, 0.52)
    h.skin(c, [(0.78, 0.40, 0.21, 0.26), (0.84, 0.84, 0.15, 0.18)])
    h.skin([c, c, l], [(0.88, 0.72, 0.12, 0.13), (0.86, 0.92, 0.165, 0.16), (0.80, 1.06, 0.085, 0.085), (0.76, 1.22, 0.055, 0.06)])
    h.skin("wl_dark", [(0.785, 1.20, 0.035, 0.03), (0.775, 1.24, 0.03, 0.025)], 4, (False, True))
    h.disc_ears(b, (0.115, 1.00, 0.86), 0.055, 0.05)
    h.eyes(0.105, 0.87, 1.03, 0.016)


@wild("animal-hare", "Hare",
      "A hare on its long hind legs, with black-tipped ears, 50 cm long.",
      ["land"], ["boreal", "temperate", "mediterranean", "savanna"], ["open", "heath"], (1, 3), 1.0,
      regions=["europe", "north-america", "africa", "middle-east", "south-asia", "east-asia"])
def hare(m):
    c, w = "wl_hare", "wl_white"
    trunk(m, [w, (c, c, c), (c, c, w)],
          [(0.17, -0.22, 0.03, 0.03), (0.18, -0.17, 0.065, 0.075), (0.185, -0.04, 0.065, 0.075), (0.175, 0.10, 0.05, 0.06),
           (0.19, 0.17, 0.03, 0.035)], 6)
    limbs(m, "arm", (0.03, 0.16, 0.10), c, [(0.03, 0.18, 0.10, 0.018, 0.03), (0.03, 0.02, 0.10, 0.009, 0.011),
                                            (0.03, 0.0, 0.115, 0.012, 0.028)])
    limbs(m, "leg", (0.05, 0.16, -0.11), c, [(0.05, 0.21, -0.11, 0.022, 0.055), (0.055, 0.12, -0.08, 0.026, 0.06),
                                             (0.055, 0.035, -0.17, 0.012, 0.018), (0.055, 0.0, -0.11, 0.015, 0.07)])
    h = head(m, 0.20, 0.12)
    h.skin(c, [(0.19, 0.10, 0.035, 0.045), (0.27, 0.18, 0.028, 0.032)])
    h.skin([c, (c, c, w)], [(0.29, 0.14, 0.022, 0.025), (0.285, 0.195, 0.037, 0.04), (0.26, 0.265, 0.018, 0.02)])
    h.skin([c, "wl_black"], [(0.015, 0.315, 0.165, 0.014, 0.008), (0.028, 0.39, 0.13, 0.018, 0.008), (0.032, 0.435, 0.115, 0.0, 0.0)], 4,
           (False, False), sides=(1, -1))
    h.eyes(0.033, 0.292, 0.215, 0.009)
    tail(m, 0.20, -0.20).skin(w, [(0.19, -0.18, 0.02, 0.02), (0.235, -0.26, 0.0, 0.0)], 4)


@wild("animal-ibex", "Ibex",
      "A male ibex: a stocky mountain goat with a beard and long ridged horns swept back in an arc, 90 cm at the shoulder.",
      ["land"], ["temperate", "mediterranean", "desert"], ["rock", "heath"], (2, 10), 0.9,
      regions=["europe", "middle-east", "south-asia"])
def ibex(m):
    c, d = "wl_ibex", "wl_ibex_dark"
    trunk(m, ["wl_cream", (c, c, c, d, "wl_cream")],
          [(0.70, -0.56, 0.07, 0.10), (0.70, -0.46, 0.13, 0.17), (0.67, -0.12, 0.17, 0.20), (0.67, 0.20, 0.16, 0.22),
           (0.71, 0.42, 0.10, 0.16)])
    hoofed(m, (0.085, 0.62, 0.24, 0.06, 0.11, 0.030), (0.085, 0.64, -0.33, 0.065, 0.14, 0.031), (c, d))
    h = head(m, 0.60, 0.34)
    h.skin(c, [(0.71, 0.22, 0.09, 0.16), (0.98, 0.50, 0.06, 0.09)])
    h.skin(c, [(1.02, 0.42, 0.05, 0.055), (1.00, 0.53, 0.065, 0.07), (0.92, 0.66, 0.045, 0.05), (0.87, 0.74, 0.03, 0.032)])
    h.ears(c, (0.05, 1.01, 0.46), (0.17, 1.03, 0.42), 0.03)
    h.eyes(0.06, 1.01, 0.58, 0.014)
    h.skin(d, [(0.87, 0.65, 0.022, 0.025), (0.76, 0.66, 0.0, 0.0)], 4, (False, False))
    h.horns("wl_horn", [(0.035, 1.04, 0.52, 0.030, 0.045), (0.07, 1.27, 0.47, 0.027, 0.040), (0.13, 1.40, 0.28, 0.022, 0.032),
                        (0.18, 1.40, 0.07, 0.015, 0.02), (0.20, 1.30, -0.10, 0.0, 0.0)], 4, side=(1.0, 0.0, 0.0))
    tail(m, 0.78, -0.53).skin(d, [(0.78, -0.51, 0.03, 0.025), (0.70, -0.65, 0.0, 0.0)], 4)


@wild("animal-moose", "Moose",
      "A bull moose, the largest deer: long pale legs, a drooping muzzle and broad palmed antlers, 2 m at the shoulder.",
      ["land"], ["boreal"], ["woods", "marsh", "lake", "river"], (1, 2), 1.1, regions=["europe", "north-america"])
def moose(m):
    c, l = "wl_moose", "wl_moose_leg"
    trunk(m, c, [(1.60, -1.10, 0.09, 0.13), (1.54, -0.92, 0.22, 0.28), (1.48, -0.35, 0.27, 0.33), (1.52, 0.18, 0.28, 0.40),
                 (1.60, 0.50, 0.23, 0.40), (1.55, 0.84, 0.13, 0.24)])
    hoofed(m, (0.15, 1.36, 0.48, 0.10, 0.20, 0.045), (0.15, 1.40, -0.70, 0.115, 0.25, 0.048), (c, l))
    h = head(m, 1.48, 0.70)
    h.skin(c, [(1.58, 0.50, 0.17, 0.27), (1.74, 1.00, 0.12, 0.18)])
    h.skin([c, c, l], [(1.82, 0.90, 0.09, 0.11), (1.78, 1.10, 0.11, 0.13), (1.60, 1.38, 0.07, 0.095), (1.42, 1.60, 0.085, 0.12)])
    h.skin(c, [(1.64, 1.04, 0.04, 0.07), (1.34, 1.08, 0.0, 0.0)], 4, (False, False))
    h.ears(c, (0.07, 1.88, 0.92), (0.26, 2.00, 0.80), 0.055)
    h.eyes(0.095, 1.80, 1.17, 0.02)
    a = "wl_antler"
    h.horns(a, [(0.05, 1.87, 1.00, 0.04, 0.035), (0.34, 1.96, 0.98, 0.05, 0.035), (0.56, 2.12, 0.92, 0.24, 0.03),
                (0.74, 2.36, 0.86, 0.17, 0.015)], 4)
    for base, tip in (((0.52, 2.08, 1.10), (0.50, 2.22, 1.36)), ((0.72, 2.32, 0.99), (0.78, 2.54, 1.10)),
                      ((0.73, 2.34, 0.86), (0.86, 2.60, 0.86)), ((0.72, 2.32, 0.73), (0.78, 2.50, 0.60))):
        h.spike(a, base, tip, 0.035)


@wild("animal-bison", "Bison",
      "An American bison: a great hump and dark shaggy forequarters, a low bearded head, 1.85 m at the hump.",
      ["land"], ["boreal", "temperate"], ["open", "heath"], (6, 40), 1.0, regions=["north-america"])
def bison(m):
    c, d = "wl_bison", "wl_bison_mane"
    trunk(m, [c, c, c, d],
          [(1.13, -1.25, 0.12, 0.18), (1.10, -1.08, 0.28, 0.32), (1.08, -0.40, 0.36, 0.38), (1.20, 0.18, 0.39, 0.52),
           (1.27, 0.60, 0.36, 0.58), (1.16, 1.02, 0.24, 0.37)])
    hoofed(m, (0.20, 0.80, 0.62, 0.16, 0.25, 0.055), (0.19, 0.86, -0.85, 0.14, 0.27, 0.055), (d, d))
    h = head(m, 0.98, 0.86)
    h.skin([d, d, d, "wl_dark"], [(1.12, 0.74, 0.25, 0.36), (1.10, 1.16, 0.23, 0.31), (0.86, 1.46, 0.14, 0.19),
                                  (0.72, 1.62, 0.10, 0.12), (0.70, 1.65, 0.07, 0.08)])
    h.skin(d, [(0.86, 1.28, 0.09, 0.16), (0.42, 1.34, 0.0, 0.0)], 4, (False, False))
    h.horns("wl_horn", [(0.17, 1.20, 1.18, 0.05), (0.34, 1.26, 1.20, 0.038), (0.36, 1.45, 1.20, 0.0)])
    h.eyes(0.175, 1.03, 1.35, 0.02)
    tufted(m, c, d, 1.26, -1.20, 0.66, -1.42, 0.028)


@wild("animal-coyote", "Coyote",
      "A coyote, leaner than a wolf, with large ears and a black-tipped tail, 60 cm at the shoulder.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical", "desert"], ["open", "heath", "woods", "city"], (1, 3), 1.6,
      regions=["north-america"])
def coyote(m):
    c, b, l = "wl_coyote", "wl_coyote_back", "wl_cream"
    trunk(m, [(b, c, l)],
          [(0.505, -0.41, 0.035, 0.05), (0.49, -0.33, 0.07, 0.09), (0.485, -0.08, 0.08, 0.09), (0.47, 0.17, 0.085, 0.125),
           (0.50, 0.33, 0.055, 0.085)], 6)
    pawed(m, (0.045, 0.43, 0.19, 0.03, 0.06, 0.017), (0.045, 0.46, -0.28, 0.038, 0.085, 0.017), (c, l))
    h = head(m, 0.51, 0.23)
    h.skin((b, c, l), [(0.49, 0.18, 0.065, 0.10), (0.64, 0.39, 0.052, 0.068)])
    h.skin([(c, c, l), (c, c, l), (c, l, l)], [(0.67, 0.33, 0.042, 0.05), (0.66, 0.42, 0.064, 0.06), (0.625, 0.505, 0.03, 0.032),
                                               (0.60, 0.61, 0.015, 0.017)])
    h.ears(c, (0.042, 0.69, 0.385), (0.065, 0.83, 0.37), 0.034)
    h.eyes(0.05, 0.665, 0.45, 0.009)
    tail(m, 0.52, -0.38).skin([(b, c, c), (b, c, c), "wl_black"],
                              [(0.525, -0.35, 0.022, 0.022), (0.43, -0.47, 0.042, 0.042), (0.25, -0.54, 0.042, 0.042),
                               (0.13, -0.56, 0.0, 0.0)], 4)


@wild("animal-raccoon", "Raccoon",
      "A raccoon with its black mask and ringed tail, 85 cm long with the tail.",
      ["land"], ["temperate", "mediterranean", "subtropical", "tropical"], ["woods", "marsh", "river", "city"], (1, 3), 0.7,
      regions=["north-america"])
def raccoon(m):
    c, k, w = "wl_raccoon", "wl_black", "wl_white"
    trunk(m, c, [(0.20, -0.25, 0.035, 0.045), (0.21, -0.18, 0.08, 0.09), (0.215, -0.02, 0.09, 0.10), (0.19, 0.14, 0.055, 0.065)], 6)
    pawed(m, (0.04, 0.15, 0.09, 0.022, 0.035, 0.012), (0.05, 0.17, -0.12, 0.03, 0.055, 0.013), (c, k))
    h = head(m, 0.195, 0.12)
    h.skin([c, (c, c, w), (c, c, k, w, w), (k, w, w)],
           [(0.19, 0.09, 0.045, 0.055), (0.24, 0.205, 0.068, 0.062), (0.235, 0.235, 0.064, 0.056), (0.22, 0.275, 0.035, 0.034),
            (0.205, 0.325, 0.014, 0.014)])
    h.ears(k, (0.045, 0.265, 0.195), (0.06, 0.325, 0.19), 0.024)
    tail(m, 0.21, -0.23).skin([c, k, c, k, c, k],
                              [(0.21, -0.20, 0.025, 0.025), (0.20, -0.28, 0.038, 0.038), (0.185, -0.32, 0.040, 0.040),
                               (0.165, -0.38, 0.040, 0.040), (0.145, -0.42, 0.038, 0.038), (0.12, -0.48, 0.034, 0.034),
                               (0.10, -0.54, 0.0, 0.0)], 4)


# ---- Latin America ------------------------------------------------------------

@wild("animal-guanaco", "Guanaco",
      "A guanaco, the wild llama of the Andes and Patagonia, its long neck held upright, 1.1 m at the shoulder.",
      ["land"], ["temperate", "mediterranean", "desert"], ["open", "heath", "rock"], (4, 16), 1.2, regions=["latin-america"])
def guanaco(m):
    c, w, f = "wl_guanaco", "wl_white", "wl_guanaco_face"
    trunk(m, [(c, c, c, w, w)],
          [(0.95, -0.56, 0.07, 0.10), (0.93, -0.45, 0.15, 0.17), (0.90, -0.10, 0.18, 0.20), (0.89, 0.22, 0.17, 0.22),
           (0.94, 0.42, 0.10, 0.15)])
    hoofed(m, (0.085, 0.82, 0.25, 0.055, 0.11, 0.026), (0.085, 0.86, -0.32, 0.06, 0.14, 0.028), (c, "wl_cream"))
    h = head(m, 0.82, 0.38)
    h.skin((c, c, w), [(0.92, 0.25, 0.10, 0.17), (1.26, 0.49, 0.06, 0.085), (1.62, 0.54, 0.048, 0.058)])
    h.skin(f, [(1.67, 0.47, 0.04, 0.05), (1.665, 0.57, 0.06, 0.065), (1.61, 0.70, 0.034, 0.04), (1.585, 0.78, 0.025, 0.028)])
    h.ears(f, (0.035, 1.70, 0.51), (0.055, 1.86, 0.49), 0.024)
    h.eyes(0.052, 1.67, 0.61, 0.013)
    tail(m, 1.01, -0.53).skin(c, [(1.01, -0.50, 0.05, 0.05), (0.84, -0.66, 0.0, 0.0)], 4)


@wild("animal-jaguar", "Jaguar",
      "A jaguar, the stocky spotted cat of the rainforest and its rivers, 72 cm at the shoulder.",
      ["land"], ["subtropical", "tropical", "savanna"], ["woods", "marsh", "river"], (1, 1), 1.1, regions=["latin-america"])
def jaguar(m):
    c, w, k = "wl_jaguar", "wl_white", "wl_black"
    p, skin = trunk(m, [(c, c, c, c, w)],
                    [(0.58, -0.62, 0.06, 0.08), (0.56, -0.50, 0.13, 0.15), (0.54, -0.08, 0.15, 0.15), (0.54, 0.32, 0.15, 0.18),
                     (0.56, 0.52, 0.10, 0.13)])
    for band, face, u, v in ((1, 0, 0.35, 0.18), (1, 0, 0.70, 0.60), (1, -1, 0.75, 0.75), (1, -1, 0.25, 0.42), (2, 0, 0.30, 0.10),
                             (2, 0, 0.65, 0.48), (2, -1, 0.70, 0.35), (2, 0, 0.30, 0.82), (2, -1, 0.25, 0.08)):
        p.mark(k, skin, band, face, [(u - 0.27, v), (u, v - 0.13), (u + 0.27, v), (u, v + 0.13)], 0.008)
    pawed(m, (0.09, 0.48, 0.32, 0.06, 0.11, 0.036), (0.085, 0.50, -0.42, 0.065, 0.14, 0.036), c)
    h = head(m, 0.58, 0.38)
    h.skin((c, c, w), [(0.56, 0.30, 0.12, 0.15), (0.66, 0.62, 0.10, 0.12)])
    h.skin([(c, c, w), (c, c, w), (c, w, w)], [(0.70, 0.55, 0.08, 0.085), (0.70, 0.68, 0.115, 0.105), (0.655, 0.79, 0.07, 0.07),
                                               (0.63, 0.86, 0.048, 0.05)])
    h.round_ears(k, (0.07, 0.74, 0.64), (0.10, 0.83, 0.62), 0.04)
    h.eyes(0.085, 0.71, 0.745, 0.013)
    tail(m, 0.60, -0.58).skin([c, k, c, k], split([(0.61, -0.54, 0.035, 0.035), (0.36, -0.80, 0.032, 0.032), (0.20, -1.04, 0.032, 0.032),
                                                   (0.24, -1.20, 0.024, 0.024)], (1, 2, 1)), 4)


@wild("animal-capybara", "Capybara",
      "A capybara, the largest rodent: a barrel on short legs with a blunt muzzle and no tail, 55 cm at the shoulder.",
      ["land"], ["subtropical", "tropical", "savanna"], ["marsh", "river", "lake", "shore"], (4, 14), 0.7,
      regions=["latin-america"])
def capybara(m):
    c, d = "wl_capybara", "wl_capybara_dark"
    trunk(m, c, [(0.36, -0.56, 0.11, 0.13), (0.36, -0.42, 0.19, 0.20), (0.35, -0.02, 0.21, 0.21), (0.36, 0.28, 0.17, 0.19),
                 (0.38, 0.42, 0.11, 0.13)])
    pawed(m, (0.10, 0.27, 0.24, 0.05, 0.09, 0.028), (0.11, 0.28, -0.32, 0.06, 0.12, 0.030), (c, d))
    h = head(m, 0.40, 0.32)
    h.skin([c, c, d], [(0.39, 0.22, 0.14, 0.16), (0.49, 0.46, 0.10, 0.125), (0.50, 0.64, 0.10, 0.115), (0.47, 0.77, 0.08, 0.10)])
    h.round_ears(d, (0.07, 0.55, 0.49), (0.085, 0.65, 0.46), 0.030)
    h.eyes(0.095, 0.56, 0.60, 0.014)


@wild("animal-giant-anteater", "Giant anteater",
      "A giant anteater with a tube of a snout, a black shoulder stripe and a huge brush of a tail, 2.3 m long.",
      ["land"], ["subtropical", "tropical", "savanna"], ["open", "heath", "woods"], (1, 1), 0.7, regions=["latin-america"])
def giant_anteater(m):
    c, w, k = "wl_anteater", "wl_white", "wl_black"
    p, skin = trunk(m, [c, c, c, (c, c, k, k, k)],
                    [(0.50, -0.50, 0.05, 0.09), (0.50, -0.36, 0.11, 0.16), (0.49, -0.02, 0.12, 0.165), (0.50, 0.30, 0.12, 0.165),
                     (0.50, 0.48, 0.08, 0.11)])
    p.mark(k, skin, 2, -1, [(0.0, 1.0), (0.45, 0.50), (1.0, 0.25), (1.0, 1.0)])
    p.mark(k, skin, 2, 0, [(0.0, 0.25), (0.0, 1.0), (0.75, 0.0)])
    p.mark(w, skin, 2, 0, [(0.0, 1.0), (0.75, 0.0), (1.0, 0.0), (0.25, 1.0)])
    p.mark(w, skin, 3, 0, [(0.0, 0.0), (0.25, 0.0), (0.12, 1.0), (0.0, 1.0)])
    pawed(m, (0.075, 0.40, 0.26, 0.05, 0.085, 0.036), (0.07, 0.42, -0.30, 0.055, 0.12, 0.036), (c, c))
    h = head(m, 0.51, 0.36)
    h.skin([(c, k, k), c, c], [(0.50, 0.30, 0.09, 0.12), (0.49, 0.60, 0.055, 0.065), (0.43, 0.80, 0.035, 0.04), (0.31, 1.08, 0.018, 0.02)])
    h.round_ears(k, (0.040, 0.515, 0.58), (0.065, 0.58, 0.56), 0.022)
    h.eyes(0.045, 0.485, 0.70, 0.010)
    tail(m, 0.52, -0.44).skin(c, [(0.52, -0.38, 0.035, 0.06), (0.49, -0.62, 0.05, 0.20), (0.40, -0.92, 0.05, 0.26),
                                  (0.26, -1.22, 0.0, 0.0)])


# ---- Africa ---------------------------------------------------------------------

@wild("animal-african-elephant", "African elephant",
      "An African elephant with fan-wide ears, long tusks and a dipped back, 3.1 m at the shoulder.",
      ["land"], ["savanna", "tropical"], ["open", "heath", "woods", "river"], (3, 14), 1.4, regions=["africa"])
def african_elephant(m):
    c = "wl_elephant"
    trunk(m, c, [(2.25, -1.75, 0.25, 0.42), (2.20, -1.45, 0.66, 0.80), (2.00, -0.40, 0.84, 0.90), (2.12, 0.60, 0.80, 0.98),
                 (2.30, 1.15, 0.58, 0.80)])
    limbs(m, "arm", (0.44, 1.80, 0.92), c, [(0.44, 2.05, 0.92, 0.32, 0.42), (0.46, 0.90, 0.95, 0.20, 0.23), (0.46, 0.0, 1.0, 0.26, 0.29)], 6)
    limbs(m, "leg", (0.42, 1.80, -1.12), c, [(0.42, 2.05, -1.12, 0.32, 0.50), (0.44, 0.85, -1.16, 0.20, 0.25), (0.44, 0.0, -1.10, 0.25, 0.29)], 6)
    h = head(m, 2.50, 1.10)
    h.skin(c, [(2.42, 0.95, 0.42, 0.60), (2.72, 1.62, 0.46, 0.56), (2.50, 2.08, 0.32, 0.42), (1.80, 2.38, 0.18, 0.21),
               (0.95, 2.44, 0.12, 0.14), (0.35, 2.60, 0.07, 0.08)])
    h.skin(c, [(0.38, 2.72, 1.62, 0.45, 0.07), (0.88, 2.55, 1.25, 0.78, 0.05), (1.15, 2.60, 0.98, 0.48, 0.03)], 4, (False, True),
           side=(0.0, 1.0, 0.0), sides=(1, -1))
    h.horns("wl_ivory", [(0.20, 2.20, 2.02, 0.075), (0.30, 1.78, 2.50, 0.06), (0.26, 1.82, 3.00, 0.0)])
    h.eyes(0.40, 2.70, 1.92, 0.035)
    tufted(m, c, "wl_dark", 2.45, -1.72, 1.10, -1.95, 0.045)


@wild("animal-giraffe", "Giraffe",
      "A giraffe, the tallest animal, its coat a net of brown patches, 4.9 m to the top of the head.",
      ["land"], ["savanna"], ["open", "heath", "woods"], (2, 10), 1.3, regions=["africa"])
def giraffe(m):
    c, b = "wl_giraffe", "wl_giraffe_patch"
    p, skin = trunk(m, c, [(2.12, -0.98, 0.12, 0.16), (2.10, -0.82, 0.27, 0.32), (2.15, -0.25, 0.34, 0.42), (2.40, 0.32, 0.34, 0.52),
                           (2.58, 0.76, 0.17, 0.32)])
    for band in (1, 2, 3):
        p.mark(b, skin, band, 0, [(0.08, 0.06), (0.92, 0.10), (0.88, 0.92), (0.12, 0.94)], 0.02)
        p.mark(b, skin, band, -1, [(0.10, 0.06), (0.90, 0.10), (0.90, 0.92), (0.06, 0.94)], 0.02)
    hoofed(m, (0.17, 1.98, 0.46, 0.12, 0.26, 0.055), (0.17, 1.92, -0.66, 0.13, 0.27, 0.055), c)
    h = head(m, 2.66, 0.55)
    neck = h.skin(c, [(2.50, 0.38, 0.19, 0.36), (3.10, 0.88, 0.14, 0.23), (3.75, 1.24, 0.11, 0.17), (4.52, 1.56, 0.085, 0.12)])
    for band in (0, 1, 2):
        h.mark(b, neck, band, 0, [(0.10, 0.08), (0.92, 0.12), (0.88, 0.90), (0.10, 0.94)], 0.012)
        h.mark(b, neck, band, -1, [(0.08, 0.14), (0.90, 0.08), (0.92, 0.94), (0.10, 0.86)], 0.012)
    h.skin([c, c, "wl_cream"], [(4.66, 1.42, 0.08, 0.09), (4.64, 1.60, 0.115, 0.12), (4.46, 1.88, 0.07, 0.08), (4.34, 2.08, 0.05, 0.055)])
    h.ears(c, (0.08, 4.70, 1.48), (0.30, 4.76, 1.40), 0.06)
    h.horns("wl_dark", [(0.05, 4.70, 1.54, 0.03), (0.065, 4.94, 1.47, 0.03)])
    h.eyes(0.10, 4.64, 1.66, 0.022)
    tufted(m, c, "wl_dark", 2.28, -0.94, 1.10, -1.10, 0.03)


@wild("animal-zebra", "Zebra",
      "A plains zebra, striped black and white from the mane to the rump, 1.3 m at the shoulder.",
      ["land"], ["savanna"], ["open", "heath"], (5, 25), 1.3, regions=["africa"])
def zebra(m):
    w, k = "wl_white", "wl_black"
    trunk(m, [w, k, w, k, w, k, w, k, w],
          split([(0.99, -0.74, 0.07, 0.10), (0.98, -0.60, 0.17, 0.21), (0.94, -0.12, 0.21, 0.23), (0.95, 0.30, 0.19, 0.24),
                 (1.00, 0.54, 0.11, 0.17)], (1, 3, 3, 2)), 6)
    hoofed(m, (0.10, 0.88, 0.32, 0.065, 0.12, 0.030), (0.10, 0.92, -0.44, 0.075, 0.17, 0.032), (w, w, k))
    h = head(m, 0.87, 0.48)
    h.skin([w, k, w, k, w], split([(1.02, 0.34, 0.09, 0.18), (1.40, 0.76, 0.055, 0.105)], (5,)), 4)
    h.skin(k, [(1.17, 0.36, 0.018, 0.05), (1.40, 0.57, 0.022, 0.08), (1.53, 0.72, 0.015, 0.05)], 4)
    h.skin([w, w, k], [(1.46, 0.66, 0.055, 0.07), (1.43, 0.82, 0.078, 0.095), (1.24, 1.04, 0.048, 0.06), (1.13, 1.16, 0.045, 0.05)])
    h.ears(w, (0.045, 1.49, 0.72), (0.075, 1.66, 0.70), 0.032)
    h.eyes(0.07, 1.42, 0.88, 0.016)
    tufted(m, w, k, 1.09, -0.70, 0.55, -0.84, 0.024)


@wild("animal-lion", "Lion",
      "A male lion with a dark mane and a tufted tail, 1.1 m at the shoulder.",
      ["land"], ["savanna"], ["open", "heath"], (1, 6), 1.2, regions=["africa"])
def lion(m):
    c, d, l = "wl_lion", "wl_lion_mane", "wl_cream"
    trunk(m, [(c, c, c, c, l)],
          [(0.88, -0.82, 0.07, 0.10), (0.86, -0.66, 0.16, 0.19), (0.83, -0.12, 0.18, 0.19), (0.83, 0.36, 0.19, 0.25),
           (0.86, 0.62, 0.13, 0.18)])
    pawed(m, (0.115, 0.74, 0.40, 0.08, 0.14, 0.045), (0.105, 0.76, -0.55, 0.085, 0.19, 0.045), c)
    h = head(m, 0.92, 0.44)
    h.skin(d, [(0.88, 0.32, 0.18, 0.26), (0.96, 0.62, 0.26, 0.35), (1.06, 0.86, 0.18, 0.22)], 8)
    h.skin([c, c, l], [(1.07, 0.80, 0.12, 0.13), (1.07, 0.94, 0.145, 0.145), (0.99, 1.08, 0.085, 0.09), (0.96, 1.17, 0.06, 0.07)])
    h.round_ears(c, (0.12, 1.17, 0.84), (0.16, 1.26, 0.82), 0.045)
    h.eyes(0.115, 1.07, 1.01, 0.016)
    tufted(m, c, d, 0.93, -0.78, 0.28, -1.10, 0.028)


@wild("animal-rhinoceros", "Rhinoceros",
      "A white rhinoceros, its square-lipped head carried low, with a hump at the nape and two horns, 1.75 m at the shoulder.",
      ["land"], ["savanna"], ["open", "heath"], (1, 5), 1.1, regions=["africa"])
def rhinoceros(m):
    c = "wl_rhino"
    trunk(m, c, [(1.15, -1.42, 0.17, 0.25), (1.12, -1.18, 0.42, 0.47), (1.03, -0.35, 0.52, 0.54), (1.10, 0.40, 0.50, 0.58),
                 (1.24, 0.82, 0.39, 0.52), (1.15, 1.18, 0.27, 0.36)])
    limbs(m, "arm", (0.29, 0.85, 0.66), c, [(0.29, 1.00, 0.66, 0.20, 0.28), (0.30, 0.38, 0.68, 0.12, 0.14), (0.30, 0.0, 0.72, 0.16, 0.18)], 6)
    limbs(m, "leg", (0.28, 0.88, -0.86), c, [(0.28, 1.02, -0.86, 0.22, 0.34), (0.30, 0.42, -0.96, 0.12, 0.16), (0.30, 0.0, -0.88, 0.16, 0.19)], 6)
    h = head(m, 1.14, 0.98)
    h.skin(c, [(1.15, 0.84, 0.29, 0.40), (1.02, 1.42, 0.22, 0.28), (0.80, 1.76, 0.15, 0.19), (0.56, 2.12, 0.16, 0.15)])
    h.spike("wl_horn", (0.0, 0.66, 2.04), (0.0, 1.36, 2.20), 0.085, 0.11, 4, (1,))
    h.spike("wl_horn", (0.0, 0.90, 1.74), (0.0, 1.27, 1.78), 0.07, 0.10, 4, (1,))
    h.ears(c, (0.14, 1.22, 1.34), (0.21, 1.50, 1.30), 0.07, 0.05)
    h.eyes(0.165, 0.92, 1.66, 0.025)
    tail(m, 1.30, -1.40).skin(c, [(1.32, -1.35, 0.05, 0.05), (0.72, -1.52, 0.0, 0.0)], 4)


@wild("animal-gazelle", "Gazelle",
      "A gazelle of the savanna with ringed horns, a white belly and a black band along the flank, 62 cm at the shoulder.",
      ["land"], ["savanna"], ["open"], (6, 30), 1.3, regions=["africa"])
def gazelle(m):
    c, w, k = "wl_gazelle", "wl_white", "wl_black"
    p, skin = trunk(m, [w, (c, c, c, w, w)],
                    [(0.52, -0.38, 0.03, 0.05), (0.52, -0.31, 0.07, 0.09), (0.50, -0.05, 0.085, 0.10), (0.49, 0.18, 0.08, 0.11),
                     (0.52, 0.32, 0.05, 0.075)])
    p.mark(k, skin, 1, -1, [(0.0, 0.25), (0.55, 0.35), (0.65, 1.0), (0.0, 1.0)], 0.005)
    p.mark(k, skin, 2, -1, [(0.0, 0.0), (0.65, 0.0), (0.60, 0.95), (0.0, 0.95)], 0.005)
    hoofed(m, (0.042, 0.46, 0.20, 0.03, 0.06, 0.012), (0.042, 0.48, -0.23, 0.036, 0.08, 0.013), c)
    h = head(m, 0.44, 0.27)
    h.skin((c, c, w), [(0.50, 0.19, 0.045, 0.08), (0.78, 0.36, 0.026, 0.036)])
    h.skin([c, c, k], [(0.80, 0.31, 0.024, 0.03), (0.79, 0.39, 0.037, 0.04), (0.745, 0.48, 0.023, 0.026), (0.72, 0.54, 0.015, 0.018)])
    h.ears(c, (0.025, 0.81, 0.34), (0.10, 0.88, 0.31), 0.024)
    h.eyes(0.034, 0.795, 0.42, 0.010)
    h.horns("wl_horn", [(0.017, 0.82, 0.375, 0.013), (0.045, 0.97, 0.30, 0.011), (0.05, 1.11, 0.30, 0.0)])
    tail(m, 0.57, -0.36).skin(k, [(0.575, -0.34, 0.016, 0.016), (0.42, -0.43, 0.0, 0.0)], 4)


# ---- the Middle East --------------------------------------------------------------

@wild("animal-dromedary", "Dromedary",
      "A dromedary, the one-humped camel, wandering the desert on long legs, 1.8 m at the shoulder and 2.2 m at the hump.",
      ["land"], ["desert"], ["open", "rock", "heath"], (2, 12), 1.2, regions=["middle-east", "africa"])
def dromedary(m):
    c, d = "wl_dromedary", "wl_dromedary_dark"
    p, _ = trunk(m, c, [(1.45, -0.95, 0.08, 0.13), (1.46, -0.80, 0.20, 0.25), (1.42, -0.30, 0.28, 0.35), (1.44, 0.25, 0.29, 0.37),
                        (1.50, 0.62, 0.20, 0.30), (1.50, 0.82, 0.11, 0.17)])
    p.skin([c, c, d], [(0.0, 1.60, -0.12, 0.23, 0.62), (0.0, 1.92, -0.13, 0.18, 0.42), (0.0, 2.12, -0.15, 0.11, 0.22), (0.0, 2.20, -0.16, 0.04, 0.08)], 6, (False, True), level=True)
    hoofed(m, (0.15, 1.36, 0.46, 0.09, 0.17, 0.048), (0.15, 1.38, -0.62, 0.10, 0.22, 0.050), c)
    h = head(m, 1.42, 0.68)
    h.skin((c, c, d), [(1.47, 0.50, 0.13, 0.22), (1.32, 0.98, 0.095, 0.15), (1.50, 1.32, 0.075, 0.11), (1.96, 1.50, 0.06, 0.08)])
    h.skin(c, [(2.04, 1.41, 0.055, 0.065), (2.02, 1.55, 0.085, 0.09), (1.91, 1.76, 0.055, 0.065), (1.86, 1.92, 0.045, 0.055)])
    h.ears(c, (0.05, 2.07, 1.47), (0.10, 2.16, 1.43), 0.03)
    h.eyes(0.075, 2.03, 1.61, 0.017)
    tufted(m, c, d, 1.52, -0.92, 0.88, -1.06, 0.025)


@wild("animal-oryx", "Oryx",
      "An Arabian oryx, a white antelope with dark legs and long straight horns, 1 m at the shoulder.",
      ["land"], ["desert"], ["open", "heath"], (3, 12), 1.1, regions=["middle-east"])
def oryx(m):
    w, d = "wl_white", "wl_oryx_leg"
    trunk(m, w, [(0.80, -0.62, 0.06, 0.09), (0.79, -0.51, 0.14, 0.17), (0.75, -0.12, 0.18, 0.20), (0.76, 0.24, 0.17, 0.23),
                 (0.82, 0.46, 0.10, 0.16)])
    hoofed(m, (0.085, 0.70, 0.28, 0.055, 0.11, 0.025), (0.085, 0.74, -0.37, 0.06, 0.14, 0.026), (d, d))
    h = head(m, 0.69, 0.40)
    h.skin(w, [(0.81, 0.27, 0.09, 0.16), (1.10, 0.57, 0.052, 0.085)])
    h.skin([w, (d, w, w), w], [(1.14, 0.49, 0.045, 0.055), (1.12, 0.61, 0.062, 0.072), (1.01, 0.77, 0.040, 0.047), (0.95, 0.86, 0.030, 0.034)])
    h.ears(w, (0.045, 1.14, 0.53), (0.18, 1.19, 0.47), 0.035)
    h.eyes(0.055, 1.12, 0.66, 0.014)
    h.horns("wl_dark", [(0.03, 1.15, 0.57, 0.018), (0.06, 1.46, 0.42, 0.014), (0.085, 1.74, 0.24, 0.0)])
    tufted(m, w, d, 0.89, -0.59, 0.38, -0.72, 0.018)


# ---- Asia ---------------------------------------------------------------------------

@wild("animal-asian-elephant", "Asian elephant",
      "An Asian elephant with a domed head, small ears and an arched back, 2.7 m at the shoulder.",
      ["land"], ["subtropical", "tropical"], ["woods", "open", "river"], (3, 10), 1.3, regions=["south-asia", "south-east-asia"])
def asian_elephant(m):
    c = "wl_elephant_asian"
    trunk(m, c, [(1.80, -1.62, 0.24, 0.36), (1.80, -1.32, 0.60, 0.72), (1.88, -0.35, 0.78, 0.94), (1.88, 0.55, 0.72, 0.86),
                 (1.98, 1.02, 0.50, 0.68)])
    limbs(m, "arm", (0.38, 1.55, 0.80), c, [(0.38, 1.80, 0.80, 0.28, 0.37), (0.40, 0.78, 0.83, 0.18, 0.21), (0.40, 0.0, 0.88, 0.23, 0.26)], 6)
    limbs(m, "leg", (0.37, 1.50, -1.02), c, [(0.37, 1.75, -1.02, 0.28, 0.42), (0.39, 0.72, -1.06, 0.18, 0.22), (0.39, 0.0, -1.00, 0.22, 0.26)], 6)
    h = head(m, 2.12, 0.95)
    h.skin(c, [(2.08, 0.80, 0.36, 0.52), (2.32, 1.36, 0.38, 0.50), (2.12, 1.74, 0.27, 0.37), (1.50, 2.00, 0.16, 0.19),
               (0.78, 2.05, 0.105, 0.12), (0.28, 2.20, 0.06, 0.07)])
    h.skin(c, [(0.13, 2.45, 1.40, 0.18, 0.34), (0.13, 2.86, 1.34, 0.10, 0.17)], 5, (False, True), level=True, sides=(1, -1))
    h.skin(c, [(0.30, 2.30, 1.36, 0.32, 0.06), (0.72, 2.12, 1.02, 0.34, 0.025)], 4, (False, True),
           side=(0.0, 1.0, 0.0), sides=(1, -1))
    h.horns("wl_ivory", [(0.16, 1.80, 1.72, 0.05), (0.22, 1.48, 2.08, 0.04), (0.20, 1.50, 2.38, 0.0)])
    h.eyes(0.33, 2.25, 1.62, 0.03)
    tufted(m, c, "wl_dark", 2.00, -1.60, 0.85, -1.78, 0.04)


@wild("animal-tiger", "Tiger",
      "A tiger, orange with black stripes and a ringed tail, 95 cm at the shoulder and 2.7 m long with the tail.",
      ["land"], ["temperate", "subtropical", "tropical"], ["woods", "marsh", "river"], (1, 1), 1.2,
      regions=["south-asia", "south-east-asia", "east-asia"])
def tiger(m):
    c, w, k = "wl_tiger", "wl_white", "wl_black"
    p, skin = trunk(m, [(c, c, c, c, w)],
                    [(0.76, -0.82, 0.07, 0.10), (0.74, -0.67, 0.15, 0.19), (0.71, -0.12, 0.175, 0.18), (0.71, 0.40, 0.175, 0.225),
                     (0.74, 0.66, 0.12, 0.17)])
    for band, middles in ((1, (0.10, 0.42, 0.74)), (2, (0.06, 0.38, 0.70))):
        for v in middles:
            p.mark(k, skin, band, 0, [(1.0, v), (0.05, v + 0.02), (0.05, v + 0.13), (1.0, v + 0.09)], 0.008)
            p.mark(k, skin, band, -1, [(0.98, v), (0.05, v + 0.10), (0.98, v + 0.14)], 0.008)
    pawed(m, (0.105, 0.63, 0.42, 0.07, 0.13, 0.044), (0.10, 0.66, -0.56, 0.075, 0.18, 0.044), (c, c))
    h = head(m, 0.76, 0.48)
    h.skin((c, c, w), [(0.74, 0.40, 0.14, 0.18), (0.87, 0.78, 0.115, 0.14)])
    h.skin([(k, w, w), (c, w, w), w], [(0.91, 0.70, 0.10, 0.10), (0.91, 0.85, 0.14, 0.13), (0.85, 0.98, 0.08, 0.08), (0.82, 1.07, 0.058, 0.062)])
    h.round_ears(k, (0.085, 0.96, 0.80), (0.12, 1.08, 0.77), 0.045)
    h.eyes(0.105, 0.92, 0.93, 0.015)
    tail(m, 0.80, -0.78).skin([c, k, c, k], split([(0.82, -0.72, 0.045, 0.045), (0.46, -1.06, 0.040, 0.040), (0.24, -1.40, 0.038, 0.038),
                                                   (0.30, -1.62, 0.025, 0.025)], (1, 2, 1)), 4)


@wild("animal-giant-panda", "Giant panda",
      "A giant panda: white with black legs, shoulders, ears and eye patches, 80 cm at the shoulder.",
      ["land"], ["temperate", "subtropical"], ["woods"], (1, 1), 0.7, regions=["east-asia"])
def giant_panda(m):
    w, k = "wl_white", "wl_black"
    trunk(m, [w, w, w, k], [(0.50, -0.64, 0.13, 0.16), (0.51, -0.47, 0.25, 0.27), (0.51, -0.02, 0.29, 0.29), (0.52, 0.26, 0.26, 0.29),
                            (0.55, 0.50, 0.17, 0.20)])
    pawed(m, (0.15, 0.43, 0.33, 0.10, 0.16, 0.062), (0.15, 0.42, -0.38, 0.11, 0.18, 0.062), k)
    h = head(m, 0.58, 0.36)
    h.skin(w, [(0.57, 0.28, 0.16, 0.19), (0.66, 0.58, 0.14, 0.16)])
    h.skin(w, [(0.69, 0.50, 0.14, 0.15), (0.70, 0.68, 0.195, 0.19), (0.645, 0.82, 0.10, 0.10), (0.62, 0.91, 0.065, 0.065)])
    h.skin(k, [(0.635, 0.90, 0.035, 0.028), (0.63, 0.925, 0.03, 0.022)], 4, (False, True))
    h.disc_ears(k, (0.15, 0.85, 0.62), 0.07, 0.05)
    h.spike(k, (0.09, 0.71, 0.74), (0.138, 0.715, 0.81), 0.055, 0.06, 4)
    tail(m, 0.55, -0.62).skin(w, [(0.56, -0.60, 0.06, 0.05), (0.47, -0.74, 0.0, 0.0)], 4)


@wild("animal-macaque", "Macaque",
      "A macaque, a sandy brown monkey with a pink face, on all fours, 45 cm at the shoulder.",
      ["land"], ["temperate", "subtropical", "tropical"], ["woods", "rock", "city"], (6, 25), 0.9,
      regions=["south-asia", "south-east-asia", "east-asia"])
def macaque(m):
    c, f = "wl_macaque", "wl_pink"
    trunk(m, [f, c], [(0.355, -0.235, 0.04, 0.05), (0.36, -0.19, 0.07, 0.08), (0.36, 0.02, 0.075, 0.085), (0.385, 0.17, 0.065, 0.08)], 6)
    pawed(m, (0.045, 0.34, 0.12, 0.028, 0.045, 0.017), (0.045, 0.34, -0.14, 0.035, 0.065, 0.018), c)
    h = head(m, 0.40, 0.14)
    h.skin(c, [(0.39, 0.11, 0.055, 0.065), (0.48, 0.23, 0.045, 0.055)])
    h.skin([c, c, f], [(0.505, 0.165, 0.045, 0.055), (0.515, 0.245, 0.068, 0.075), (0.49, 0.295, 0.050, 0.055), (0.465, 0.335, 0.032, 0.034)])
    h.round_ears(f, (0.055, 0.51, 0.235), (0.088, 0.525, 0.225), 0.022)
    h.eyes(0.049, 0.50, 0.300, 0.009)
    tail(m, 0.40, -0.21).skin(c, [(0.405, -0.18, 0.017, 0.017), (0.40, -0.31, 0.015, 0.015), (0.24, -0.40, 0.0, 0.0)], 4)


# ---- Oceania --------------------------------------------------------------------------

@wild("animal-kangaroo", "Kangaroo",
      "A red kangaroo upright on its long hind feet, propped on a heavy tail, 1.6 m to the ears.",
      ["land"], ["mediterranean", "subtropical", "savanna", "desert"], ["open", "heath", "woods"], (3, 15), 1.5, regions=["oceania"])
def kangaroo(m):
    c, l, k = "wl_kangaroo", "wl_kangaroo_light", "wl_black"
    trunk(m, [(c, c, c, l, l)],
          [(0.46, -0.32, 0.10, 0.10), (0.56, -0.18, 0.19, 0.20), (0.80, -0.03, 0.165, 0.175), (1.03, 0.10, 0.125, 0.13),
           (1.17, 0.18, 0.07, 0.08)])
    limbs(m, "leg", (0.15, 0.60, -0.10), [c, c, l],
          [(0.15, 0.74, -0.10, 0.075, 0.17), (0.175, 0.42, 0.06, 0.06, 0.12), (0.17, 0.10, -0.17, 0.032, 0.045), (0.17, 0.0, 0.06, 0.042, 0.25)])
    limbs(m, "arm", (0.10, 1.04, 0.15), [c, c, k],
          [(0.10, 1.10, 0.14, 0.032, 0.055), (0.115, 0.86, 0.20, 0.024, 0.032), (0.11, 0.75, 0.32, 0.018, 0.022), (0.105, 0.66, 0.37, 0.016, 0.018)])
    h = head(m, 1.13, 0.16)
    h.skin((c, c, l), [(1.08, 0.13, 0.07, 0.085), (1.33, 0.23, 0.045, 0.055)])
    h.skin([c, (c, c, l), k], [(1.37, 0.17, 0.04, 0.05), (1.365, 0.255, 0.058, 0.065), (1.295, 0.38, 0.034, 0.04), (1.26, 0.45, 0.024, 0.028)])
    h.ears(c, (0.035, 1.40, 0.21), (0.08, 1.62, 0.18), 0.04)
    h.eyes(0.05, 1.375, 0.295, 0.012)
    tail(m, 0.54, -0.22).skin(c, [(0.56, -0.16, 0.11, 0.13), (0.30, -0.50, 0.08, 0.09), (0.09, -0.86, 0.055, 0.06), (0.03, -1.30, 0.02, 0.02)])


@wild("animal-emu", "Emu",
      "An emu, a tall shaggy bird that cannot fly, with a bare bluish neck, 1.75 m tall.",
      ["land"], ["mediterranean", "subtropical", "savanna", "desert"], ["open", "heath", "woods"], (1, 6), 1.4, regions=["oceania"])
def emu(m):
    c, l = "wl_emu", "wl_horn"
    trunk(m, c, [(0.72, -0.55, 0.03, 0.05), (0.92, -0.36, 0.17, 0.20), (1.00, -0.04, 0.24, 0.25), (1.04, 0.24, 0.17, 0.20),
                 (1.10, 0.40, 0.07, 0.10)])
    limbs(m, "leg", (0.10, 0.90, -0.02), [c, l, l],
          [(0.10, 1.00, -0.02, 0.07, 0.13), (0.10, 0.50, -0.08, 0.028, 0.034), (0.10, 0.07, 0.00, 0.020, 0.026), (0.10, 0.0, 0.05, 0.055, 0.10)])
    h = head(m, 1.00, 0.34)
    h.skin([c, "wl_emu_neck"], [(1.06, 0.22, 0.09, 0.12), (1.30, 0.44, 0.050, 0.055), (1.66, 0.45, 0.032, 0.036)])
    h.skin([c, c, "wl_dark"], [(1.70, 0.40, 0.030, 0.036), (1.70, 0.47, 0.044, 0.050), (1.68, 0.53, 0.022, 0.022), (1.66, 0.62, 0.0, 0.0)])
    h.eyes(0.036, 1.705, 0.50, 0.010)


@wild("animal-koala", "Koala",
      "A koala walking between trees: grey, tailless, with round fluffy ears and a large black nose, 65 cm long.",
      ["land"], ["temperate", "mediterranean", "subtropical"], ["woods"], (1, 1), 0.4, regions=["oceania"])
def koala(m):
    c, w = "wl_koala", "wl_white"
    trunk(m, [w, (c, c, w)], [(0.21, -0.26, 0.07, 0.08), (0.23, -0.18, 0.125, 0.13), (0.23, 0.03, 0.125, 0.125), (0.24, 0.16, 0.08, 0.09)], 6)
    pawed(m, (0.075, 0.19, 0.09, 0.036, 0.05, 0.023), (0.08, 0.18, -0.13, 0.042, 0.065, 0.023), c)
    h = head(m, 0.25, 0.11)
    h.skin([c, (c, c, w)], [(0.24, 0.07, 0.075, 0.085), (0.31, 0.20, 0.10, 0.105), (0.31, 0.275, 0.09, 0.09), (0.295, 0.33, 0.055, 0.06)])
    h.skin("wl_dark", [(0.33, 0.31, 0.024, 0.040), (0.31, 0.352, 0.020, 0.030)], 4, (False, True))
    h.disc_ears(c, (0.115, 0.385, 0.20), 0.062, 0.045, w)
    h.eyes(0.086, 0.335, 0.285, 0.013)


# ---- the far north ----------------------------------------------------------------------

@wild("animal-reindeer", "Reindeer",
      "A reindeer, the caribou of North America, with a pale maned neck and long curved antlers, 1.1 m at the shoulder.",
      ["land"], ["boreal"], ["open", "heath", "woods"], (6, 40), 1.2, regions=["europe", "north-america"])
def reindeer(m):
    c, l, d = "wl_reindeer", "wl_reindeer_neck", "wl_ibex_dark"
    trunk(m, [l, (c, c, c, c, l)],
          [(0.92, -0.76, 0.06, 0.09), (0.91, -0.64, 0.15, 0.18), (0.87, -0.22, 0.185, 0.21), (0.86, 0.18, 0.18, 0.24),
           (0.91, 0.52, 0.10, 0.16)])
    hoofed(m, (0.095, 0.82, 0.32, 0.06, 0.12, 0.030), (0.095, 0.86, -0.48, 0.07, 0.155, 0.031), (c, d))
    h = head(m, 0.81, 0.45)
    h.skin(l, [(0.90, 0.31, 0.12, 0.19), (1.12, 0.70, 0.075, 0.14)])
    h.skin([c, c, d], [(1.18, 0.62, 0.05, 0.06), (1.16, 0.76, 0.068, 0.08), (1.05, 0.94, 0.047, 0.055), (0.99, 1.06, 0.038, 0.044)])
    h.ears(c, (0.045, 1.19, 0.65), (0.18, 1.24, 0.58), 0.035)
    h.eyes(0.06, 1.16, 0.81, 0.015)
    a = "wl_antler"
    h.horns(a, [(0.035, 1.21, 0.70, 0.028), (0.20, 1.46, 0.44, 0.026), (0.38, 1.80, 0.40, 0.022), (0.34, 2.06, 0.66, 0.0)])
    for base, tip in (((0.04, 1.23, 0.70), (0.05, 1.30, 1.04)), ((0.13, 1.35, 0.55), (0.26, 1.50, 0.82)), ((0.37, 1.78, 0.40), (0.44, 2.04, 0.42))):
        h.spike(a, base, tip, 0.026)
    tail(m, 0.99, -0.71).skin(l, [(1.00, -0.69, 0.035, 0.03), (0.86, -0.83, 0.0, 0.0)], 4)
