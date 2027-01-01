"""Wild and planted trees, shrubs and other plants of Asia, the Middle East and Africa, for core.nature (issue #964).

Not a generator: nature.py imports ASSETS (the plants), and BIOMES (the general species each climate gains, by role).
A species that belongs to one part of the world carries regions=[...] and is not named in BIOMES, which know only the
climate. Conventions as in nature.py.
"""

import math

import lowpoly
from nature_parts import plant, blobs, Rand

lowpoly.MATERIALS.update({
    # Leaves.
    "ne_mangrove": (0.16, 0.34, 0.14, 0.0, 0.85),
    "ne_bamboo": (0.38, 0.52, 0.18, 0.0, 0.9),
    "ne_banana": (0.30, 0.52, 0.16, 0.0, 0.8),
    "ne_oleander": (0.22, 0.34, 0.18, 0.0, 0.9),
    "ne_thorn": (0.42, 0.44, 0.26, 0.0, 1.0),
    "ne_tussock": (0.70, 0.60, 0.34, 0.0, 1.0),
    "ne_tussock_green": (0.52, 0.52, 0.28, 0.0, 1.0),
    "ne_ginkgo": (0.38, 0.52, 0.20, 0.0, 0.9),
    "ne_ginkgo_autumn": (0.93, 0.74, 0.12, 0.0, 0.9),
    "ne_maple": (0.34, 0.50, 0.18, 0.0, 0.9),
    "ne_maple_autumn": (0.72, 0.13, 0.08, 0.0, 0.9),
    "ne_sugi": (0.17, 0.30, 0.16, 0.0, 0.95),
    "ne_willow": (0.46, 0.58, 0.24, 0.0, 0.9),
    "ne_camphor": (0.26, 0.44, 0.14, 0.0, 0.8),
    "ne_camphor_young": (0.46, 0.56, 0.20, 0.0, 0.8),
    "ne_azalea": (0.20, 0.36, 0.14, 0.0, 0.9),
    "ne_banyan": (0.16, 0.36, 0.13, 0.0, 0.85),
    "ne_neem": (0.34, 0.48, 0.20, 0.0, 0.9),
    "ne_mango": (0.11, 0.28, 0.11, 0.0, 0.85),
    "ne_gulmohar": (0.34, 0.50, 0.18, 0.0, 0.9),
    "ne_teak": (0.32, 0.44, 0.18, 0.0, 0.9),
    "ne_hibiscus": (0.17, 0.36, 0.13, 0.0, 0.85),
    "ne_frangipani": (0.24, 0.44, 0.17, 0.0, 0.85),
    "ne_dipterocarp": (0.18, 0.36, 0.15, 0.0, 0.9),
    "ne_sugar_palm": (0.28, 0.42, 0.20, 0.0, 0.85),
    "ne_palm_dry": (0.50, 0.40, 0.24, 0.0, 0.95),
    "ne_cedar": (0.17, 0.30, 0.22, 0.0, 0.95),
    "ne_ghaf": (0.36, 0.44, 0.26, 0.0, 0.95),
    "ne_pomegranate": (0.28, 0.44, 0.16, 0.0, 0.85),
    "ne_fever": (0.42, 0.54, 0.22, 0.0, 0.95),
    "ne_euphorbia": (0.26, 0.42, 0.20, 0.0, 0.85),
    "ne_quiver": (0.46, 0.56, 0.46, 0.0, 0.85),
    "ne_protea": (0.34, 0.44, 0.26, 0.0, 0.9),
    "ne_papyrus": (0.40, 0.56, 0.22, 0.0, 0.9),
    # Flowers and fruit.
    "ne_flower_pink": (0.90, 0.42, 0.56, 0.0, 0.8),
    "ne_flower_magenta": (0.82, 0.22, 0.50, 0.0, 0.8),
    "ne_flower_flame": (0.88, 0.20, 0.07, 0.0, 0.8),
    "ne_flower_red": (0.80, 0.08, 0.10, 0.0, 0.8),
    "ne_flower_yellow": (0.94, 0.78, 0.24, 0.0, 0.8),
    "ne_flower_white": (0.94, 0.92, 0.84, 0.0, 0.8),
    "ne_flower_cream": (0.82, 0.78, 0.60, 0.0, 0.9),
    "ne_fruit_mango": (0.90, 0.58, 0.16, 0.0, 0.7),
    "ne_fruit_pomegranate": (0.74, 0.16, 0.12, 0.0, 0.7),
    "ne_fruit_palmyra": (0.16, 0.10, 0.10, 0.0, 0.8),
    # Bark and stems.
    "ne_bark": (0.34, 0.27, 0.20, 0.0, 0.95),
    "ne_bark_dark": (0.22, 0.18, 0.15, 0.0, 0.95),
    "ne_bark_grey": (0.50, 0.47, 0.42, 0.0, 0.95),
    "ne_bark_pale": (0.68, 0.64, 0.56, 0.0, 0.9),
    "ne_bark_sugi": (0.46, 0.26, 0.17, 0.0, 0.95),
    "ne_bark_fever": (0.66, 0.68, 0.26, 0.0, 0.9),
    "ne_bark_quiver": (0.74, 0.62, 0.42, 0.0, 0.9),
    "ne_culm": (0.52, 0.58, 0.22, 0.0, 0.8),
    "ne_banana_stem": (0.46, 0.46, 0.24, 0.0, 0.9),
    "ne_thorn_wood": (0.48, 0.40, 0.31, 0.0, 1.0),
})

ASSETS = []

# climate -> role -> ids of ASSETS that grow wild there, whatever the region.
BIOMES = {
    "mediterranean": {"shrubs": ["wild-oleander"]},
    "subtropical": {"broadleaves": ["wild-bamboo"]},
    "tropical": {"broadleaves": ["wild-bamboo"], "shrubs": ["wild-banana"],
                 "reeds": ["wild-mangrove"]},  # in the marshes; a lone tree would stand on dry hills
    "savanna": {"shrubs": ["wild-thorn-bush"]},
    "desert": {"shrubs": ["wild-desert-tussock"]},
}


def prop(*args, **kwargs):
    return plant(ASSETS, *args, **kwargs)


def regional(region, *args, **kwargs):
    """A species of one part of the world, which people plant too."""
    return prop(*args, regions=[region], props_menu=True, **kwargs)


# ---------------------------------------------------------------- parts

def add(a, b, k=1.0):
    return (a[0] + b[0] * k, a[1] + b[1] * k, a[2] + b[2] * k)


def polar(centre, angle, radius, y):
    """The point at a height y, radius away from centre (x, ..., z) across the ground."""
    return (centre[0] + math.cos(angle) * radius, y, centre[2] + math.sin(angle) * radius)


def frame(axis):
    """Two unit vectors square to an axis and to each other: the first level with the ground."""
    n = math.sqrt(math.fsum(c * c for c in axis))
    x, y, z = (c / n for c in axis)
    flat = math.sqrt(x * x + z * z)
    u = (-z / flat, 0.0, x / flat) if flat > 1e-6 else (1.0, 0.0, 0.0)
    v = (y * u[2] - z * u[1], z * u[0] - x * u[2], x * u[1] - y * u[0])
    return u, (v if v[1] >= 0 else (-v[0], -v[1], -v[2]))


def bough(m, mat, points, radii, seg=4, cap=False):
    """A bent stem through points, radii thick at each, without the end caps nobody sees: it starts inside something
    (or the ground) or in a tip of radius 0, and ends so too. cap closes the end of a trunk that forks."""
    u, v = frame(tuple(points[-1][i] - points[0][i] for i in range(3)))
    rings = []
    for p, r in zip(points, radii):
        if r <= 1e-6:
            rings.append([p])
            continue
        ring = []
        for i in range(seg):
            t = 2 * math.pi * (i + 0.5) / seg
            ring.append(add(add(p, u, math.cos(t) * r), v, math.sin(t) * r))
        rings.append(ring)
    for lo, hi, a, b in zip(rings, rings[1:], points, points[1:]):
        mid = tuple((a[i] + b[i]) / 2 for i in range(3))
        for i in range(seg):
            j = (i + 1) % seg
            m.face(mat, [lo[0], hi[j], hi[i]] if len(lo) == 1 else [lo[i], lo[j], hi[0]] if len(hi) == 1 else [lo[i], lo[j], hi[j], hi[i]], mid)
    if cap:
        m.face(mat, rings[-1], points[-2])


def leaf(m, mat, a, b, width, belly=0.25, at=0.5):
    """A long leaf or spray from a to b, pointed at both ends: a ridge above, width across at the part at, four
    triangles."""
    axis = tuple(b[i] - a[i] for i in range(3))
    u, v = frame(axis)
    low = add(add(a, axis, at), v, -width * belly)
    m.solid(mat, [a, b, add(low, u, width / 2), add(low, u, -width / 2)], [(0, 1, 2), (0, 1, 3), (0, 2, 3), (1, 2, 3)])


def frond(m, mat, base, mid, tip, width):
    """A leaf that arches over mid: six triangles."""
    u, _ = frame((tip[0] - base[0], 0.0, tip[2] - base[2]))
    left, right = add(mid, u, width / 2), add(mid, u, -width / 2)
    low = (mid[0], mid[1] - width * 0.3, mid[2])
    left, right = (left[0], low[1], left[2]), (right[0], low[1], right[2])
    for end in (base, tip):
        m.solid(mat, [end, mid, left, right], [(0, 1, 2), (0, 1, 3), (0, 2, 3)])


def spindle(m, mat, a, b, radius, at=0.4, seg=5):
    """A leafy mass along a bough from a to b, thickest at the part at, pointed at both ends."""
    axis = tuple(b[i] - a[i] for i in range(3))
    u, v = frame(axis)
    mid = add(a, axis, at)
    ring = []
    for i in range(seg):
        t = 2 * math.pi * (i + 0.5) / seg
        ring.append(add(add(mid, u, math.cos(t) * radius), v, math.sin(t) * radius))
    faces = [(i, (i + 1) % seg, seg) for i in range(seg)] + [(i, (i + 1) % seg, seg + 1) for i in range(seg)]
    m.solid(mat, ring + [a, b], faces)


def pads(m, mat, spots, seg=7):
    """Flat tiers of leaves: [(x, y, z, rx, ry, rz)]."""
    blobs(m, mat, spots, seg=seg, rings=2)


def dots(m, mat, spots, size, squash=1.0):
    """Flowers or fruit, each eight triangles, half sunk in what carries them: [(x, y, z)]."""
    for x, y, z in spots:
        m.ellipsoid(mat, x, y, z, size, size * squash, size, seg=4, rings=2)


MOUND = ((0.0, 0.84), (0.42, 1.0), (0.80, 0.70), (1.0, 0.0))  # (part of the height, part of the radius)


def mound(m, mat, x, z, radius, height, seg=6):
    """A rounded bush sitting on the ground: thirty triangles for six sides."""
    bough(m, mat, [(x, height * h, z) for h, _ in MOUND], [radius * r for _, r in MOUND], seg=seg)


def skin(x, z, radius, height, angle, part, sink=0.05):
    """The point on a mound at an angle round it and a part of its height, drawn in by sink."""
    for (h0, r0), (h1, r1) in zip(MOUND, MOUND[1:]):
        if part <= h1:
            r = r0 + (r1 - r0) * (part - h0) / (h1 - h0)
            return polar((x, 0.0, z), angle, radius * r * (0.95 - sink), height * part)
    raise ValueError(part)


def on(blob, angle, up, sink=0.0):
    """The point on an ellipsoid (x, y, z, rx, ry, rz) at an angle round it and an angle up from its waist, for
    flowers; drawn in by sink, since the flat faces run inside the true curve."""
    x, y, z, rx, ry, rz = blob
    k = 1.0 - sink
    return (x + rx * k * math.cos(up) * math.cos(angle), y + ry * k * math.sin(up), z + rz * k * math.cos(up) * math.sin(angle))


def bare(m, bark, base, angle, lean, length, radius, r, depth):
    """A bare bough with its twigs, for winter looks: each ends in a point and carries two or three thinner ones."""
    d = (math.cos(angle) * math.sin(lean), math.cos(lean), math.sin(angle) * math.sin(lean))
    tip = add(base, d, length)
    bough(m, bark, [base, tip], [radius, 0.0], seg=3)
    if depth == 0:
        return
    for k in range(3):
        start = add(base, d, length * (0.35 + 0.2 * k))
        side = angle + (0.9 if k % 2 else -0.9) + r.range(-0.3, 0.3)
        bare(m, bark, start, side, min(1.35, lean + r.range(-0.1, 0.35)), length * (0.55 - 0.08 * k), radius * 0.5, r, depth - 1)


# ---------------------------------------------------------------- general, by climate

@prop("wild-mangrove", "Mangrove", "A mangrove standing over the mud and the tide on arching stilt roots, of warm muddy coasts. About 9 m.", "tree-deciduous", 0.8, (3.0, 3.0))
def mangrove(m):
    bough(m, "ne_bark", [(0, 1.3, 0), (0, 2.0, 0), (0.1, 6.0, 0)], [0.0, 0.26, 0.16], seg=5)
    r = Rand(3)
    for i in range(8):
        a = 2 * math.pi * i / 8 + r.range(-0.2, 0.2)
        reach = r.range(1.7, 2.5)
        start = (0.0, r.range(2.0, 3.2), 0.0)
        bough(m, "ne_bark", [start, polar(start, a, reach * 0.65, start[1] * 0.72), polar(start, a, reach, 0.0)], [0.10, 0.09, 0.07], seg=3)
    bough(m, "ne_bark", [(0, 4.0, 0), (1.7, 6.2, 0.7)], [0.12, 0.07], seg=3)
    bough(m, "ne_bark", [(0, 4.0, 0), (-1.6, 6.2, -0.8)], [0.12, 0.07], seg=3)
    m.ellipsoid("ne_mangrove", 0.0, 7.2, 0.0, 2.7, 1.8, 2.5, seg=6, rings=4)
    blobs(m, "ne_mangrove", [(1.8, 6.2, 0.8, 1.7, 1.1, 1.5), (-1.7, 6.3, -0.8, 1.7, 1.1, 1.6), (-0.4, 6.0, 1.6, 1.4, 0.9, 1.2)])


@prop("wild-bamboo", "Bamboo", "A clump of tall bamboo, its canes leaning out and nodding at the top under fine leaves, of warm wet lands. About 12 m.", "tree-deciduous", 0.5, (2.0, 2.0))
def bamboo(m):
    r = Rand(17)
    o = (0.0, 0.0, 0.0)
    for i in range(7):
        a = i * 2.4
        k = i / 6
        foot, h = 0.15 + 0.75 * k, 11.6 - 2.8 * k + r.range(-0.3, 0.3)
        p0, p1 = polar(o, a, foot, 0.0), polar(o, a, foot + 0.3 + 0.6 * k, h * 0.68)
        p2, p3 = polar(o, a, foot + 0.9 + 1.0 * k, h), polar(o, a, foot + 2.2 + 1.3 * k, h - 0.9)
        bough(m, "ne_culm", [p0, p1, p2], [0.10, 0.08, 0.03], seg=3)
        spindle(m, "ne_bamboo", p1, add(p2, (0.0, 0.25, 0.0)), 0.60, at=0.38, seg=4)  # the plume of leaves, and its nodding tip
        leaf(m, "ne_bamboo", add(p1, tuple(p2[c] - p1[c] for c in range(3)), 0.6), p3, 1.0, belly=0.35, at=0.45)
        for turn, t in ((1.3, -0.12), (-1.5, 0.15)):  # sprays below it
            q = add(p1, tuple((p2 if t > 0 else p1)[c] - (p1 if t > 0 else p0)[c] for c in range(3)), t)
            leaf(m, "ne_bamboo", q, polar(q, a + turn, 1.7, q[1] - 0.5), 0.9, belly=0.4, at=0.55)


@prop("wild-banana", "Wild banana", "A clump of wild banana with huge arching leaves, of the floor and edges of the rainforest. About 4 m.", "sprout", 0.3, (1.5, 1.5))
def banana(m):
    for x, z, h, n, turn in ((0.35, 0.2, 2.6, 6, 0.0), (-0.45, 0.3, 1.8, 5, 0.6), (0.0, -0.5, 1.2, 4, 0.2)):
        m.frustum("ne_banana_stem", x, z, 0.14, 0.08, 0.0, h, seg=4)
        for i in range(n):
            a = 2 * math.pi * i / n + turn
            top = (x, h - 0.08, z)
            lift = 0.9 if i % 2 else 1.3
            frond(m, "ne_banana", top, polar(top, a, h * 0.36, h + lift * h * 0.36), polar(top, a, h * 0.85, h - 0.1 + (0.0 if i % 2 else 0.35)), h * 0.34)


@prop("wild-oleander", "Oleander", "An oleander bush covered in pink flowers, of dry river beds and hot summers. About 3 m.", "sprout", 0.3, (1.5, 1.5))
def oleander(m):
    r = Rand(23)
    o = (0.0, 0.0, 0.0)
    for i in range(10):  # many stems from one foot, each a tall leafy mass with flowers at its end
        a = i * 2.4
        k = i / 9
        tip = polar(o, a, 0.15 + 1.05 * k, 2.95 - 0.95 * k + r.range(-0.15, 0.1))
        spindle(m, "ne_oleander", polar(o, a, 0.50 * k, 0.0), tip, 0.62, at=0.5)
        dots(m, "ne_flower_pink", [add(tip, (0.0, -0.22, 0.0))], 0.30, 0.8)


@prop("wild-thorn-bush", "Thorn bush", "A dry thorn bush, a tangle of pale spiny branches with few leaves, of the savanna. About 2 m.", "sprout", 0.3, (1.0, 1.0))
def thorn_bush(m):
    r = Rand(29)
    for i in range(9):
        a = 2 * math.pi * i / 9 + r.range(-0.25, 0.25)
        lean = 0.35 if i % 3 == 0 else r.range(0.75, 1.1)
        length = r.range(1.7, 2.1)
        bare(m, "ne_thorn_wood", (math.cos(a) * 0.06, 0.0, math.sin(a) * 0.06), a, lean, length, 0.05, r, 0 if i % 3 == 1 else 1)
        if i % 3 == 1:  # the few leaves, a thin tier over a bough
            k = length * 0.72
            pads(m, "ne_thorn", [(math.cos(a) * math.sin(lean) * k, math.cos(lean) * k, math.sin(a) * math.sin(lean) * k, 0.55, 0.18, 0.5)], seg=6)
    pads(m, "ne_thorn", [(0.1, 1.5, 0.1, 0.75, 0.22, 0.7)], seg=6)


@prop("wild-desert-tussock", "Desert grass", "A tussock of stiff, sun-bleached grass of sands and dry steppe. About 0.9 m.", "sprout", 0.2, (0.6, 0.6))
def desert_tussock(m):
    r = Rand(41)
    for i in range(22):
        a = 2 * math.pi * i * 0.382 + r.range(-0.2, 0.2)
        k = (i + 1) / 22
        foot = polar((0, 0, 0), a, 0.16 * k, 0.0)
        tip = polar((0, 0, 0), a, 0.12 + 0.62 * k * r.range(0.8, 1.1), 0.95 - 0.55 * k * k)
        leaf(m, "ne_tussock_green" if i % 4 == 0 else "ne_tussock", foot, tip, 0.09, belly=0.4, at=0.3)


# ---------------------------------------------------------------- East Asia

def ginkgo(m, season):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0, 9.0, 0), (0, 19.0, 0)], [0.50, 0.30, 0.0], seg=5)
    r = Rand(53)
    # Whorls of boughs that rise at a steep angle: (height, count, reach, rise).
    for w, (y, count, reach, rise) in enumerate(((4.0, 5, 4.6, 4.0), (8.0, 5, 3.9, 4.2), (12.0, 4, 2.7, 4.0))):
        for i in range(count):
            a = 2 * math.pi * i / count + w * 0.6 + r.range(-0.15, 0.15)
            base = (0.0, y + r.range(-0.4, 0.4), 0.0)
            tip = polar(base, a, reach, base[1] + rise)
            if season == "winter":
                bare(m, "ne_bark_grey", base, a, math.atan2(reach, rise), math.hypot(reach, rise), 0.16 - 0.03 * w, r, 1)
            else:
                mat = "ne_ginkgo" if season == "summer" else "ne_ginkgo_autumn"
                spindle(m, mat, base, add(tip, (0.0, 0.8, 0.0)), 1.75 - 0.25 * w, at=0.6)
    if season != "winter":
        spindle(m, "ne_ginkgo" if season == "summer" else "ne_ginkgo_autumn", (0, 11.0, 0), (0, 20.5, 0), 1.9, at=0.45, seg=6)


GINKGO = ("tree-deciduous", 1.2, (1.4, 1.4))


@regional("east-asia", "wild-ginkgo", "Ginkgo", "A ginkgo with steeply rising boughs and fan-shaped leaves, of temples, streets and hill woods. About 20 m, in summer leaf.", *GINKGO)
def ginkgo_summer(m):
    ginkgo(m, "summer")


@regional("east-asia", "wild-ginkgo-autumn", "Ginkgo in autumn", "A ginkgo with steeply rising boughs. About 20 m, its leaves turned bright yellow.", *GINKGO, "autumn", "wild-ginkgo")
def ginkgo_autumn(m):
    ginkgo(m, "autumn")


@regional("east-asia", "wild-ginkgo-winter", "Ginkgo in winter", "A ginkgo with steeply rising boughs, bare in winter. About 19 m.", *GINKGO, "winter", "wild-ginkgo")
def ginkgo_winter(m):
    ginkgo(m, "winter")


def japanese_maple(m, season):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0.15, 1.3, 0.05)], [0.20, 0.15], seg=5, cap=True)
    fork = (0.12, 1.15, 0.04)
    ends = [(0.3, 2.4, 3.3), (1.7, 2.3, 4.3), (3.2, 2.5, 3.5), (4.6, 2.2, 4.4), (5.6, 1.0, 5.1)]
    if season == "winter":
        r = Rand(59)
        for a, reach, y in ends:
            rise = y - fork[1]
            bare(m, "ne_bark_grey", fork, a, math.atan2(reach, rise), math.hypot(reach, rise) * 1.12, 0.10, r, 2 if reach > 2.35 else 1)
        return
    for a, reach, y in ends:
        bough(m, "ne_bark_grey", [fork, polar(fork, a, reach * 0.45, 1.15 + (y - 1.15) * 0.65), polar(fork, a, reach * 0.8, y)], [0.11, 0.08, 0.04], seg=3)
    mat = "ne_maple" if season == "summer" else "ne_maple_autumn"
    pads(m, mat, [(*polar(fork, a, reach * 0.72, y + 0.25), 1.75 - 0.05 * i, 0.55, 1.6) for i, (a, reach, y) in enumerate(ends)], seg=7)
    pads(m, mat, [(0.1, 4.6, 0.0, 2.1, 0.7, 2.0), (0.0, 5.45, 0.1, 1.2, 0.5, 1.2)], seg=7)


MAPLE = ("tree-deciduous", 0.6, (0.8, 0.8))


@regional("east-asia", "wild-japanese-maple", "Japanese maple", "A small, spreading maple with fine leaves in flat layers, of gardens and hill woods. About 6 m, in summer leaf.", *MAPLE)
def japanese_maple_summer(m):
    japanese_maple(m, "summer")


@regional("east-asia", "wild-japanese-maple-autumn", "Japanese maple in autumn", "A small, spreading maple with leaves in flat layers. About 6 m, turned deep red.", *MAPLE, "autumn", "wild-japanese-maple")
def japanese_maple_autumn(m):
    japanese_maple(m, "autumn")


@regional("east-asia", "wild-japanese-maple-winter", "Japanese maple in winter", "A small, spreading maple with a fine web of twigs, bare in winter. About 6 m.", *MAPLE, "winter", "wild-japanese-maple")
def japanese_maple_winter(m):
    japanese_maple(m, "winter")


@regional("east-asia", "wild-sugi", "Japanese cedar", "A sugi, a tall straight cedar with red-brown bark and billowing dark tufts, of mountain forests and shrine groves. About 32 m.", "tree-pine", 1.5, (1.6, 1.6))
def sugi(m):
    bough(m, "ne_bark_sugi", [(0, 0, 0), (0, 1.2, 0), (0, 28.0, 0)], [0.85, 0.60, 0.12], seg=6)
    spindle(m, "ne_sugi", (0, 8.5, 0), (0, 32.0, 0), 2.1, at=0.25, seg=6)
    r = Rand(61)
    for i in range(15):  # rounded tufts, turning up the trunk
        a = i * 2.4
        k = i / 14
        y = 8.6 + 18.6 * k
        spindle(m, "ne_sugi", (0.0, y - 0.6, 0.0), polar((0, 0, 0), a, 3.9 - 2.3 * k + r.range(-0.25, 0.25), y + 1.2), 1.85 - 0.75 * k, at=0.62)


@regional("east-asia", "wild-weeping-willow", "Weeping willow", "A weeping willow, its long thin boughs hanging to the ground like curtains, by ponds, canals and rivers. About 12 m.", "tree-deciduous", 1.0, (1.4, 1.4))
def weeping_willow(m):
    bough(m, "ne_bark", [(0, 0, 0), (0.1, 3.4, 0), (0.0, 8.0, 0.0)], [0.50, 0.38, 0.18], seg=5)
    for a in (0.5, 2.6, 4.7):
        bough(m, "ne_bark", [(0.1, 3.2, 0), polar((0, 0, 0), a, 2.6, 8.4)], [0.22, 0.10], seg=3)
    m.ellipsoid("ne_willow", 0.0, 9.4, 0.0, 4.0, 2.6, 3.9, seg=7, rings=4)
    r = Rand(67)
    for i in range(13):
        a = 2 * math.pi * i / 13
        outer = i % 2 == 0
        reach = 4.6 if outer else 3.5
        top = polar((0, 0, 0), a, reach * 0.42, 10.2 if outer else 9.4)
        shoulder = polar((0, 0, 0), a, reach, 8.0 if outer else 6.8)
        hem = polar((0, 0, 0), a, reach + 0.35, r.range(0.5, 2.2))
        u = (-math.sin(a), 0.0, math.cos(a))
        w = 1.05
        # A curtain: a wedge from the crown out to the shoulder, then straight down to a thin hem.
        left, right = add(shoulder, u, w), add(shoulder, u, -w)
        back = add(shoulder, (math.cos(a), 0.35, math.sin(a)), -1.0)
        m.solid("ne_willow", [top, left, right, back], [(0, 1, 2), (0, 1, 3), (0, 2, 3)])
        m.solid("ne_willow", [hem, left, right, back], [(0, 1, 2), (0, 1, 3), (0, 2, 3)])


@regional("east-asia", "wild-camphor", "Camphor tree", "A great evergreen camphor tree, a wide billowing crown of glossy leaves on a stout forked trunk, often by shrines. About 19 m.", "tree-deciduous", 1.5, (2.6, 2.6))
def camphor(m):
    bough(m, "ne_bark", [(0, 0, 0), (0, 1.0, 0), (0, 4.4, 0)], [1.30, 0.90, 0.75], seg=6, cap=True)
    for a, reach, y in ((0.4, 4.6, 8.0), (2.5, 4.6, 8.4), (4.6, 4.4, 8.0)):
        bough(m, "ne_bark", [(0, 3.4, 0), polar((0, 0, 0), a, reach, y)], [0.52, 0.24], seg=4)
    r = Rand(69)
    low = [(*polar((0, 0, 0), 2 * math.pi * i / 4 + 0.4, 5.2, 9.0 + r.range(-0.6, 0.6)), 4.9, 3.0, 4.8) for i in range(4)]
    blobs(m, "ne_camphor", low + [(0.4, 14.0, 0.0, 6.0, 4.6, 5.8)])
    blobs(m, "ne_camphor_young", [(4.4, 13.0, -2.6, 3.4, 2.6, 3.2), (-3.4, 15.6, 2.0, 3.4, 2.8, 3.2)])


@regional("east-asia", "wild-azalea", "Clipped azalea", "Azalea bushes clipped into low round cushions and covered in flowers, of gardens and temple slopes. About 1 m.", "sprout", 0.2, (1.4, 1.2))
def azalea(m):
    for x, z, radius, height, spots in ((-0.40, 0.0, 0.92, 0.98, ((0.4, 0.50), (1.6, 0.42), (2.7, 0.52), (3.9, 0.44), (5.1, 0.50))),
                                        (0.72, 0.30, 0.64, 0.66, ((0.2, 0.44), (1.5, 0.52), (5.2, 0.44)))):
        mound(m, "ne_azalea", x, z, radius, height * 0.96, seg=7)
        bough(m, "ne_flower_magenta", [(x, height * h, z) for h in (0.60, 0.80, 1.0)], [radius * k for k in (0.78, 0.75, 0.0)], seg=7)
        dots(m, "ne_flower_magenta", [skin(x, z, radius, height, a, t) for a, t in spots], 0.14)


# ---------------------------------------------------------------- South Asia

@regional("south-asia", "wild-banyan", "Banyan", "A banyan, a very wide crown held up by the many aerial roots it lets down to the ground, of village squares and temples. About 17 m.", "tree-deciduous", 1.5, (3.5, 3.5))
def banyan(m):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0, 1.4, 0), (0, 6.0, 0)], [1.9, 1.2, 1.0], seg=5, cap=True)
    r = Rand(71)
    for i in range(5):  # boughs, and the pillars under them
        a = 2 * math.pi * i / 5 + 0.3
        bough(m, "ne_bark_grey", [(0, 4.4, 0), polar((0, 0, 0), a, 9.6, 8.8)], [0.60, 0.26], seg=3)
        for d in (4.0, 7.6) if i % 2 else (5.6, 9.2):
            b = a + r.range(-0.08, 0.08)
            bough(m, "ne_bark_grey", [polar((0, 0, 0), b, d + 0.3, 0.0), polar((0, 0, 0), a, d, 4.4 + 4.4 * d / 9.6)], [0.36, 0.20], seg=3)
    ring = [(*polar((0, 0, 0), 2 * math.pi * i / 5 + 0.3, 8.6, 10.2 + 0.6 * (i % 2)), 6.2, 2.9, 6.0) for i in range(5)]
    blobs(m, "ne_banyan", ring + [(0.0, 13.0, 0.0, 7.6, 4.0, 7.4)])


@regional("south-asia", "wild-neem", "Neem", "A neem with a rounded, feathery crown on a short dark trunk, the shade tree of dry plains and villages. About 15 m.", "tree-deciduous", 1.2, (1.4, 1.4))
def neem(m):
    bough(m, "ne_bark_dark", [(0, 0, 0), (0.1, 3.2, 0), (0, 9.0, 0)], [0.48, 0.36, 0.14], seg=5)
    for i in range(4):
        bough(m, "ne_bark_dark", [(0.1, 2.8, 0), polar((0, 0, 0), 2 * math.pi * i / 4 + 0.2, 3.4, 6.6)], [0.20, 0.08], seg=3)
    r = Rand(73)
    # Loose sprays that arch out and hang at the tips, all round and in three tiers.
    for w, (y, count, reach, drop, rad) in enumerate(((7.4, 6, 5.2, 1.6, 1.9), (9.8, 7, 6.0, 0.8, 2.0), (12.0, 5, 4.6, -0.2, 1.9))):
        for i in range(count):
            a = 2 * math.pi * i / count + 0.5 * w
            spindle(m, "ne_neem", polar((0, 0, 0), a, 0.3, y), polar((0, 0, 0), a, reach + r.range(-0.4, 0.3), y - drop), rad, at=0.6)
    spindle(m, "ne_neem", (0, 9.0, 0), (0, 15.0, 0), 2.6, at=0.7, seg=6)


@regional("south-asia", "wild-mango", "Mango tree", "A mango tree with a dense, dark dome of leaves and hanging bunches of golden fruit, of orchards and villages. About 14 m.", "tree-deciduous", 1.2, (1.6, 1.6))
def mango(m):
    bough(m, "ne_bark", [(0, 0, 0), (0, 4.0, 0)], [0.55, 0.42], seg=6)
    m.ellipsoid("ne_mango", 0, 8.8, 0, 5.4, 5.0, 5.3, seg=7, rings=4)
    r = Rand(77)
    low = [(*polar((0, 0, 0), 2 * math.pi * i / 5 + 0.3, 3.3, 7.0 + r.range(-0.4, 0.5)), 3.1, 3.3, 3.0) for i in range(5)]
    blobs(m, "ne_mango", low)
    dots(m, "ne_fruit_mango", [on(c, 2 * math.pi * i / 5 + 0.3 + turn, up, 0.1) for i, c in enumerate(low) for turn, up in ((0.45, -0.25), (-0.6, 0.25))][:9], 0.42, 1.4)


@regional("south-asia", "wild-gulmohar", "Flame tree", "A gulmohar or flame tree, a wide umbrella of feathery leaves under a blaze of red flowers. About 10 m.", "tree-deciduous", 1.0, (1.4, 1.4))
def gulmohar(m):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0.1, 2.6, 0)], [0.42, 0.30], seg=5, cap=True)
    r = Rand(79)
    for i in range(6):
        a = 2 * math.pi * i / 6 + r.range(-0.15, 0.15)
        y = 7.1 + 0.5 * (i % 2)
        end = polar((0, 0, 0), a, 4.6, y)
        bough(m, "ne_bark_grey", [(0.1, 2.3, 0), polar((0, 0, 0), a, 2.3, 5.6), end], [0.19, 0.14, 0.06], seg=3)
        pads(m, "ne_gulmohar", [(*end, 2.9, 0.65, 2.7)], seg=6)
        pads(m, "ne_flower_flame", [(end[0] * 0.95, y + 0.5, end[2] * 0.95, 2.3, 0.75, 2.1)], seg=6)
    bough(m, "ne_bark_grey", [(0.1, 2.4, 0), (0.0, 8.2, 0.0)], [0.16, 0.06], seg=3)
    pads(m, "ne_flower_flame", [(0.0, 8.5, 0.0, 3.4, 1.2, 3.2)], seg=6)


@regional("south-asia", "wild-teak", "Teak", "A teak with a tall straight trunk, very large leaves and cream sprays of flowers, of monsoon forests and plantations. About 28 m.", "tree-deciduous", 1.5, (1.8, 1.8))
def teak(m):
    bough(m, "ne_bark_pale", [(0, 0, 0), (0, 1.5, 0), (0, 22.0, 0)], [0.80, 0.50, 0.24], seg=6)
    r = Rand(83)
    for i in range(5):
        a = i * 2.4
        y = 15.0 + 1.5 * i
        bough(m, "ne_bark_pale", [(0, y - 1.8, 0), polar((0, 0, 0), a, 2.6, y)], [0.16, 0.08], seg=3)
        s = 2.9 - 0.1 * i
        m.ellipsoid("ne_teak", math.cos(a) * 2.6, y + 0.8, math.sin(a) * 2.6, s, 1.9, s, seg=6, rings=3)
    crown = (0.0, 24.2, 0.0, 3.8, 3.0, 3.6)
    blobs(m, "ne_teak", [crown])
    for i in range(5):
        p = on(crown, 2 * math.pi * i / 5, 0.85 + r.range(-0.1, 0.1), 0.12)
        spindle(m, "ne_flower_cream", p, add(p, (p[0] * 0.25, 1.4, p[2] * 0.25)), 0.55, at=0.4, seg=4)


@regional("south-asia", "wild-hibiscus", "Hibiscus", "A hibiscus bush with large red flowers and dark glossy leaves, of gardens and hedges. About 2.5 m.", "sprout", 0.3, (1.2, 1.2))
def hibiscus(m):
    masses = ((0.0, 0.0, 1.0, 2.45), (0.70, 0.40, 0.75, 1.65), (-0.70, -0.30, 0.78, 1.75))
    for mass in masses:
        mound(m, "ne_hibiscus", *mass)
    for c, a, t, tilt in ((0, 0.9, 0.80, 0.6), (0, 2.5, 0.72, 0.5), (0, 5.0, 0.78, 0.6), (1, 0.3, 0.72, 0.4), (1, 1.5, 0.50, 0.2), (2, 3.3, 0.74, 0.4), (2, 4.5, 0.50, 0.2)):
        base = skin(*masses[c], a, t)
        d = (math.cos(a) * math.cos(tilt), math.sin(tilt), math.sin(a) * math.cos(tilt))
        m.tube("ne_flower_red", base, add(base, d, 0.28), 0.0, 0.26, seg=5)
        bough(m, "ne_flower_yellow", [add(base, d, 0.24), add(base, d, 0.50)], [0.045, 0.0], seg=3)


# ---------------------------------------------------------------- South-East Asia

@regional("south-east-asia", "wild-frangipani", "Frangipani", "A frangipani, thick grey branches that fork again and again to tufts of leaves and scented white flowers. About 6 m.", "tree-deciduous", 0.6, (0.9, 0.9))
def frangipani(m):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0, 1.7, 0)], [0.24, 0.19], seg=5, cap=True)
    for i in range(3):
        a = 2 * math.pi * i / 3 + 0.3
        fork = polar((0, 0, 0), a, 1.2, 3.1 + 0.2 * i)
        bough(m, "ne_bark_grey", [(0, 1.5, 0), fork], [0.17, 0.13], seg=4)
        for k, turn in enumerate((-0.55, 0.55)):
            end = polar((0, 0, 0), a + turn, 2.2 - 0.5 * k, 4.3 + 0.3 * i + 0.4 * k)
            bough(m, "ne_bark_grey", [fork, end, (end[0], end[1] + 0.25, end[2])], [0.13, 0.10, 0.0], seg=3)
            for j in range(5):
                b = 2 * math.pi * j / 5 + 0.7 * k
                leaf(m, "ne_frangipani", (end[0], end[1] + 0.05, end[2]), polar(end, b, 1.25, end[1] + (0.65 if j % 2 else -0.05)), 0.95, belly=0.2, at=0.6)
            m.ellipsoid("ne_flower_white", end[0], end[1] + 0.42, end[2], 0.36, 0.30, 0.36, seg=4, rings=2)


@regional("south-east-asia", "wild-dipterocarp", "Dipterocarp", "A giant of the lowland rainforest, a clear pale trunk rising above all others to a crown like a cauliflower. About 50 m.", "tree-deciduous", 2.5, (3.6, 3.6))
def dipterocarp(m):
    bough(m, "ne_bark_pale", [(0, 0, 0), (0, 4.0, 0), (0, 44.0, 0)], [1.10, 0.85, 0.45], seg=7)
    for i in range(5):  # buttresses
        a = 2 * math.pi * i / 5
        foot, side = polar((0, 0, 0), a, 2.4, 0.0), (-math.sin(a) * 0.22, 0.0, math.cos(a) * 0.22)
        m.solid("ne_bark_pale", [foot, add((0, 0, 0), side), add((0, 0, 0), side, -1.0), (0.0, 5.0, 0.0)], [(0, 1, 3), (0, 2, 3), (0, 1, 2)])
    r = Rand(89)
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        y = 42.0 + r.range(-0.8, 0.8)
        end = polar((0, 0, 0), a, 6.0, y)
        bough(m, "ne_bark_pale", [(0, 34.5, 0), end], [0.42, 0.18], seg=4)
        m.ellipsoid("ne_dipterocarp", *end, 4.6, 2.8, 4.5, seg=6, rings=3)
    blobs(m, "ne_dipterocarp", [(0.4, 46.0, 0.3, 5.6, 4.0, 5.4)])


@regional("south-east-asia", "wild-sugar-palm", "Sugar palm", "A sugar palm or palmyra, a round head of stiff fan leaves on a tall dark trunk, standing over rice fields. About 18 m.", "tree-palm", 1.2, (1.2, 1.2))
def sugar_palm(m):
    bough(m, "ne_bark_dark", [(0, 0, 0), (0, 0.9, 0), (0, 9.0, 0), (0, 15.6, 0)], [0.62, 0.42, 0.30, 0.0], seg=5)
    hub = (0.0, 14.9, 0.0)
    for w, (count, up) in enumerate(((6, -0.45), (6, 0.25), (4, 0.95))):
        for i in range(count):
            a = 2 * math.pi * i / count + 0.5 * w
            d = (math.cos(a) * math.cos(up), math.sin(up), math.sin(a) * math.cos(up))
            mat = "ne_palm_dry" if w == 0 and i % 3 == 0 else "ne_sugar_palm"
            heart = add(hub, d, 1.45)
            bough(m, mat, [hub, add(hub, d, 1.75)], [0.10, 0.0], seg=3)
            fan(m, mat, heart, d, 1.65, 0.75 if i % 2 else -0.75)
    dots(m, "ne_fruit_palmyra", [polar(hub, a, 0.46, 14.5) for a in (0.2, 2.3, 4.4)], 0.36)


def fan(m, mat, heart, d, size, roll):
    """A stiff fan leaf spread from its heart along d and rolled about it: a shallow dish, three triangles above and three below."""
    u, v = frame(d)
    u, v = add(add((0, 0, 0), u, math.cos(roll)), v, math.sin(roll)), add(add((0, 0, 0), v, math.cos(roll)), u, -math.sin(roll))
    back = add(heart, d, -0.12)
    rim = []
    for t in (-1.7, -0.57, 0.57, 1.7):
        p = add(add(heart, d, math.cos(t) * size), u, math.sin(t) * size)
        rim.append(add(p, v, 0.32 * size * abs(math.sin(t / 2))))
    low = add(add(heart, d, size * 0.3), v, -0.22)
    for p, q in zip(rim, rim[1:]):
        centre = tuple((p[i] + q[i] + back[i]) / 3 for i in range(3))
        m.face(mat, [back, p, q], add(centre, v, -1.0))
        m.face(mat, [low, p, q], add(centre, v, 1.0))
    for p in (rim[0], rim[-1]):
        m.face(mat, [back, low, p], add(heart, d, size * 0.2))


# ---------------------------------------------------------------- the Middle East

@regional("middle-east", "wild-lebanon-cedar", "Cedar of Lebanon", "An old cedar of Lebanon, dark leaves in wide flat tiers on level boughs, of snowy mountain slopes. About 24 m.", "tree-pine", 1.5, (2.4, 2.4))
def lebanon_cedar(m):
    bough(m, "ne_bark", [(0, 0, 0), (0, 1.2, 0), (0, 11.0, 0), (0, 22.4, 0)], [1.20, 0.90, 0.60, 0.15], seg=6)
    # (height, angle, reach, half width) of each tier.
    for y, a, reach, w in ((7.0, 0.3, 6.2, 5.0), (8.6, 2.5, 6.2, 5.2), (10.2, 4.5, 6.0, 5.0), (12.2, 1.3, 5.2, 5.0), (13.9, 3.4, 5.0, 4.8),
                           (15.6, 5.5, 4.2, 4.6), (17.6, 2.3, 3.2, 4.4), (19.3, 4.7, 2.4, 4.2)):
        end = polar((0, 0, 0), a, reach, y)
        bough(m, "ne_bark", [(0, y - 1.6, 0), end], [0.32, 0.14], seg=3)
        pads(m, "ne_cedar", [(end[0], y + 0.3, end[2], w, 0.85, w * 0.92)], seg=7)
    pads(m, "ne_cedar", [(0.5, 21.4, 0.0, 4.2, 0.9, 4.0), (-0.3, 22.6, 0.2, 2.4, 0.9, 2.2)], seg=7)


@regional("middle-east", "wild-ghaf", "Ghaf", "A ghaf, a hardy tree of the sands with a grey-green crown whose thin boughs hang low. About 9 m.", "tree-deciduous", 1.5, (1.2, 1.2))
def ghaf(m):
    for a, reach, y in ((0.4, 1.9, 5.8), (2.7, 1.8, 6.4), (4.6, 1.7, 5.6)):
        bough(m, "ne_bark", [polar((0, 0, 0), a, 0.12, 0.0), polar((0, 0, 0), a, 0.5, 2.0), polar((0, 0, 0), a, reach, y)], [0.26, 0.20, 0.09], seg=4)
    r = Rand(97)
    for w, (count, reach, top, rad) in enumerate(((9, 3.8, 6.6, 1.15), (6, 2.6, 8.0, 1.25))):  # hanging sprays, two rounds
        for i in range(count):
            a = 2 * math.pi * i / count + 0.35 * w + r.range(-0.15, 0.15)
            hem = r.range(2.0, 3.2) if w == 0 else r.range(4.2, 5.0)
            spindle(m, "ne_ghaf", polar((0, 0, 0), a, reach * 0.35, top), polar((0, 0, 0), a, reach + 0.2, hem), rad, at=0.42, seg=4)
    pads(m, "ne_ghaf", [(0.0, 7.7, 0.0, 1.8, 1.4, 1.8), (1.0, 6.3, 0.7, 2.0, 1.2, 1.9), (-1.1, 6.6, -0.5, 2.0, 1.2, 1.9)], seg=6)


@regional("middle-east", "wild-pomegranate", "Pomegranate", "A pomegranate bush of many thin stems, hung with red fruit, of orchards and dry valleys. About 3.5 m.", "sprout", 0.4, (1.2, 1.2))
def pomegranate(m):
    for a in (0.4, 2.5, 4.6):
        bough(m, "ne_bark_grey", [polar((0, 0, 0), a, 0.10, 0.0), polar((0, 0, 0), a, 0.65, 1.7)], [0.07, 0.04], seg=3)
    masses = [(0.0, 2.35, 0.0, 1.15, 1.15, 1.10), (0.75, 1.65, 0.45, 0.85, 0.85, 0.80), (-0.75, 1.75, 0.25, 0.85, 0.90, 0.85), (0.05, 1.65, -0.80, 0.85, 0.85, 0.75)]
    blobs(m, "ne_pomegranate", masses)
    dots(m, "ne_fruit_pomegranate", [on(masses[c], a, u, 0.12) for c, a, u in (
        (1, 0.0, -0.1), (1, 1.2, -0.45), (2, 2.3, -0.1), (2, 3.6, -0.4), (3, 4.3, -0.2), (3, 5.4, -0.45), (0, 1.5, 0.3), (0, 5.8, 0.5))], 0.17)


# ---------------------------------------------------------------- Africa

@regional("africa", "wild-fever-tree", "Fever tree", "A fever tree with smooth yellow-green bark and a thin, open crown, by swamps, lakes and rivers. About 16 m.", "tree-deciduous", 1.2, (1.4, 1.4))
def fever_tree(m):
    bough(m, "ne_bark_fever", [(0, 0, 0), (0.1, 3.4, 0)], [0.42, 0.32], seg=5, cap=True)
    r = Rand(101)
    for i in range(5):
        a = 2 * math.pi * i / 5 + r.range(-0.15, 0.15)
        reach, y = (3.9, 11.0) if i % 2 else (3.0, 13.4)
        end = polar((0, 0, 0), a, reach, y)
        elbow = polar((0, 0, 0), a, reach * 0.38, 3.2 + (y - 3.2) * 0.52)
        bough(m, "ne_bark_fever", [(0.1, 3.0, 0), elbow, end], [0.24, 0.17, 0.07], seg=4)
        side = polar(elbow, a + 0.9, 2.2, elbow[1] + 2.4)
        bough(m, "ne_bark_fever", [elbow, side], [0.11, 0.05], seg=3)
        pads(m, "ne_fever", [(end[0], y + 0.4, end[2], 2.7, 0.95, 2.5), (side[0], side[1] + 0.2, side[2], 1.5, 0.55, 1.4)], seg=6)
    pads(m, "ne_fever", [(0.0, 14.5, 0.0, 2.7, 1.1, 2.6)], seg=6)


@regional("africa", "wild-candelabra-euphorbia", "Candelabra euphorbia", "A candelabra tree, a leafless euphorbia whose many fleshy green arms all curve upwards, of dry savanna and rocky hills. About 9 m.", "tree-deciduous", 0.8, (1.2, 1.2))
def candelabra_euphorbia(m):
    bough(m, "ne_bark_grey", [(0, 0, 0), (0, 3.3, 0)], [0.42, 0.34], seg=5, cap=True)
    o = (0.0, 0.0, 0.0)
    for i in range(8):
        a = 2 * math.pi * i / 8 + 0.1
        lift = 0.5 * (i % 2)
        bough(m, "ne_euphorbia", [(0, 2.8 + lift, 0), polar(o, a, 2.2, 4.3 + lift), polar(o, a, 2.9, 6.2 + lift), polar(o, a, 3.0, 7.7 + lift)], [0.16, 0.20, 0.20, 0.0], seg=4)
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.4
        bough(m, "ne_euphorbia", [(0, 3.1, 0), polar(o, a, 1.2, 5.4), polar(o, a, 1.45, 8.7)], [0.18, 0.21, 0.0], seg=4)
    bough(m, "ne_euphorbia", [(0, 3.0, 0), (0, 7.0, 0), (0, 9.1, 0)], [0.24, 0.21, 0.0], seg=4)


@regional("africa", "wild-quiver-tree", "Quiver tree", "A quiver tree, a giant aloe with a stout golden trunk and forking branches tipped with stiff blue-green leaves, of southern deserts. About 6 m.", "tree-deciduous", 0.8, (1.2, 1.2))
def quiver_tree(m):
    bough(m, "ne_bark_quiver", [(0, 0, 0), (0, 0.8, 0), (0, 2.8, 0)], [0.55, 0.38, 0.28], seg=5, cap=True)
    o = (0.0, 0.0, 0.0)
    ends = []
    for i in range(4):
        a = 2 * math.pi * i / 4 + 0.4
        fork = polar(o, a, 0.75, 3.9)
        bough(m, "ne_bark_quiver", [(0, 2.6, 0), fork], [0.22, 0.15], seg=3)
        for turn, reach, y in ((-0.45, 1.75, 4.6), (0.45, 1.25, 5.2)):
            end = polar(o, a + turn, reach, y)
            bough(m, "ne_bark_quiver", [fork, end], [0.13, 0.08], seg=3)
            ends.append(end)
    for n, end in enumerate(ends):
        out = math.atan2(end[2], end[0])
        for j in range(5):
            b = out + 2 * math.pi * j / 5
            leaf(m, "ne_quiver", add(end, (0.0, -0.08, 0.0)), polar(end, b, 0.80, end[1] + (0.30 if j % 2 else 0.62)), 0.32, belly=0.35, at=0.35)


@regional("africa", "wild-protea", "Protea", "A protea bush with leathery leaves and great pink flower heads like cups, of the southern heathlands. About 1.6 m.", "sprout", 0.3, (1.0, 1.0))
def protea(m):
    mound(m, "ne_protea", -0.05, -0.05, 0.78, 1.15)
    mound(m, "ne_protea", 0.45, 0.40, 0.52, 0.80)
    for x, z, lean, a, h in ((0.05, 0.0, 0.05, 0.0, 1.30), (0.35, 0.30, 0.35, 0.7, 1.12), (-0.35, 0.25, 0.4, 2.5, 1.10), (-0.15, -0.38, 0.4, 4.3, 1.12), (0.45, -0.20, 0.45, 5.8, 1.0)):
        d = (math.cos(a) * math.sin(lean), math.cos(lean), math.sin(a) * math.sin(lean))
        foot = (x, 0.5, z)
        neck = add(foot, d, h - 0.5)
        bough(m, "ne_protea", [foot, neck], [0.06, 0.05], seg=3)
        m.tube("ne_flower_pink", add(neck, d, -0.05), add(neck, d, 0.20), 0.05, 0.20, seg=6)
        m.tube("ne_flower_white", add(neck, d, 0.12), add(neck, d, 0.30), 0.13, 0.0, seg=5)


@regional("africa", "wild-papyrus", "Papyrus", "A clump of papyrus, tall bare green stems with mop heads of drooping rays, in the shallows of lakes and rivers. About 4 m.", "sprout", 0.3, (1.2, 1.2))
def papyrus(m):
    r = Rand(103)
    for i in range(7):
        a = 2.4 * i
        d = 0.75 * math.sqrt(i / 6)
        top = polar((0, 0, 0), a, d * 1.9 + 0.1, 3.7 - 1.0 * i / 6 + r.range(-0.15, 0.25))
        bough(m, "ne_papyrus", [polar((0, 0, 0), a, d, 0.0), top], [0.05, 0.035], seg=3)
        mop(m, "ne_papyrus", top, 0.62, a)


def mop(m, mat, top, size, turn):
    """The head of a papyrus stem: rays that rise from its end and droop, drawn as a star of seven points."""
    rim = []
    for j in range(14):
        point = j % 2 == 0
        rim.append(polar(top, turn + math.pi * j / 7, size if point else size * 0.36, top[1] + ((-0.24 if j % 4 else 0.10) if point else 0.12)))
    crest, root = (top[0], top[1] + 0.30, top[2]), (top[0], top[1] - 0.10, top[2])
    for j in range(14):
        p, q = rim[j], rim[(j + 1) % 14]
        x, y, z = ((p[c] + q[c]) / 2 for c in range(3))
        m.face(mat, [crest, p, q], (x, y - 1.0, z))
        m.face(mat, [root, p, q], (x, y + 1.0, z))
