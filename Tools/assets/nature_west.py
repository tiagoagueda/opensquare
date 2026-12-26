"""Wild and planted trees, shrubs and other plants of the Americas, Oceania and the cold north, for core.nature (issue #964).

Not a generator: nature.py imports ASSETS (the plants), and BIOMES (the general species each climate gains, by role).
A species that belongs to one part of the world carries regions=[...] and is not named in BIOMES, which know only the
climate. Conventions as in nature.py.
"""

import math

import lowpoly
from nature_parts import plant, Rand

lowpoly.MATERIALS.update({
    # Needles and leaves.
    "nw_larch": (0.32, 0.46, 0.20, 0.0, 0.95),
    "nw_larch_gold": (0.80, 0.58, 0.14, 0.0, 0.95),
    "nw_fir": (0.12, 0.25, 0.20, 0.0, 0.95),
    "nw_douglas": (0.16, 0.29, 0.17, 0.0, 0.95),
    "nw_sequoia": (0.22, 0.34, 0.18, 0.0, 0.95),
    "nw_hazel": (0.34, 0.48, 0.18, 0.0, 0.9),
    "nw_bilberry": (0.28, 0.42, 0.18, 0.0, 0.95),
    "nw_bilberry_red": (0.48, 0.24, 0.16, 0.0, 0.95),
    "nw_bilberry_fruit": (0.14, 0.16, 0.34, 0.0, 0.8),
    "nw_grass": (0.52, 0.54, 0.26, 0.0, 0.95),
    "nw_grass_dry": (0.70, 0.60, 0.36, 0.0, 0.95),
    "nw_maple": (0.24, 0.42, 0.15, 0.0, 0.9),
    "nw_maple_red": (0.70, 0.20, 0.07, 0.0, 0.9),
    "nw_maple_orange": (0.78, 0.33, 0.08, 0.0, 0.9),
    "nw_aspen": (0.40, 0.54, 0.26, 0.0, 0.9),
    "nw_aspen_gold": (0.88, 0.68, 0.12, 0.0, 0.9),
    "nw_live_oak": (0.20, 0.31, 0.14, 0.0, 0.95),
    "nw_moss": (0.52, 0.55, 0.46, 0.0, 1.0),
    "nw_joshua": (0.36, 0.44, 0.24, 0.0, 0.9),
    "nw_sage": (0.52, 0.58, 0.48, 0.0, 1.0),
    "nw_sage_spike": (0.64, 0.64, 0.42, 0.0, 1.0),
    "nw_ipe": (0.94, 0.74, 0.06, 0.0, 0.9),
    "nw_ipe_deep": (0.84, 0.60, 0.05, 0.0, 0.9),
    "nw_kapok": (0.20, 0.38, 0.15, 0.0, 0.9),
    "nw_araucaria": (0.13, 0.27, 0.14, 0.0, 0.95),
    "nw_agave": (0.42, 0.55, 0.50, 0.0, 0.8),
    "nw_bougainvillea": (0.22, 0.38, 0.14, 0.0, 0.9),
    "nw_bougainvillea_flower": (0.80, 0.10, 0.42, 0.0, 0.85),
    "nw_banksia": (0.28, 0.38, 0.22, 0.0, 0.95),
    "nw_banksia_flower": (0.86, 0.56, 0.12, 0.0, 0.95),
    "nw_ghost_gum": (0.38, 0.48, 0.24, 0.0, 0.9),
    "nw_grass_tree": (0.36, 0.48, 0.26, 0.0, 0.9),
    "nw_fern": (0.24, 0.44, 0.14, 0.0, 0.9),
    "nw_fern_young": (0.42, 0.56, 0.20, 0.0, 0.9),
    "nw_bottlebrush": (0.30, 0.42, 0.22, 0.0, 0.95),
    "nw_bottlebrush_flower": (0.80, 0.08, 0.08, 0.0, 0.9),
    # Cactus flesh and fruit.
    "nw_saguaro": (0.32, 0.44, 0.24, 0.0, 0.85),
    "nw_saguaro_flower": (0.92, 0.90, 0.78, 0.0, 0.9),
    "nw_pear": (0.40, 0.54, 0.32, 0.0, 0.85),
    "nw_pear_fruit": (0.72, 0.16, 0.24, 0.0, 0.8),
    # Bark.
    "nw_bark": (0.34, 0.26, 0.19, 0.0, 0.95),
    "nw_bark_larch": (0.42, 0.30, 0.23, 0.0, 0.95),
    "nw_bark_grey": (0.52, 0.50, 0.46, 0.0, 0.9),
    "nw_bark_sequoia": (0.58, 0.29, 0.17, 0.0, 0.95),
    "nw_bark_aspen": (0.84, 0.84, 0.75, 0.0, 0.9),
    "nw_bark_scar": (0.16, 0.15, 0.14, 0.0, 0.95),
    "nw_bark_joshua": (0.44, 0.36, 0.26, 0.0, 1.0),
    "nw_bark_kapok": (0.60, 0.58, 0.50, 0.0, 0.9),
    "nw_bark_ghost": (0.93, 0.91, 0.86, 0.0, 0.8),
    "nw_bark_black": (0.14, 0.12, 0.10, 0.0, 1.0),
    "nw_bark_fern": (0.26, 0.18, 0.12, 0.0, 1.0),
})

ASSETS = []

# climate -> role -> ids of ASSETS that grow wild there, whatever the region.
BIOMES = {
    "boreal": {"conifers": ["wild-larch", "wild-silver-fir"], "shrubs": ["wild-bilberry"]},
    "temperate": {"conifers": ["wild-silver-fir"], "shrubs": ["wild-hazel", "wild-tall-grass"]},
    "savanna": {"shrubs": ["wild-tall-grass"]},
}

NA, LA, OC = ["north-america"], ["latin-america"], ["oceania"]


def prop(*args, **kwargs):
    return plant(ASSETS, *args, **kwargs)


# ---------------------------------------------------------------- shapes

def around(cx, y, cz, r, a):
    """The point r metres from (cx, cz) towards the angle a, at height y."""
    return (cx + math.cos(a) * r, y, cz + math.sin(a) * r)


def tier(m, mat, y0, y1, r, n=6, turn=0.0, cx=0.0, cz=0.0, notch=0.6, seed=0):
    """A whorl of drooping conifer boughs: a cone with a star for its rim, hollow below. 4n triangles."""
    h = y1 - y0
    q = Rand(seed) if seed else None
    rim = []
    for i in range(2 * n):
        a = turn + math.pi * i / n
        k = q.range(0.82, 1.12) if q else 1.0
        rim.append(around(cx, y0, cz, r * k, a) if i % 2 == 0 else around(cx, y0 + 0.2 * h, cz, r * notch, a))
    top, under, centre = (cx, y1, cz), (cx, y0 + 0.25 * h, cz), (cx, y0 + 0.45 * h, cz)
    for i in range(2 * n):
        b, c = rim[i], rim[(i + 1) % (2 * n)]
        m.face(mat, [b, c, top], centre)
        m.face(mat, [b, c, under], centre)


def lump(m, mat, x, y, z, rx, ry, rz, seed, seg=6, under=1.0):
    """An uneven leaf mass around (x, y, z), its underside flattened by under. 4 seg triangles."""
    q = Rand(seed)
    turn = q.range(0, math.pi)
    rings = []
    for level, wide, shift in ((0.58, 0.80, 0.0), (-0.35 * under, 0.96, 0.5)):
        ring = []
        for i in range(seg):
            a, k = turn + 2 * math.pi * (i + shift) / seg, wide * q.range(0.88, 1.1)
            ring.append((x + math.cos(a) * rx * k, y + ry * (level + q.range(-0.08, 0.08)), z + math.sin(a) * rz * k))
        rings.append(ring)
    hi, lo = rings
    top, bottom, centre = (x, y + ry, z), (x, y - ry * under, z), (x, y, z)
    for i in range(seg):
        j = (i + 1) % seg
        for f in ((top, hi[i], hi[j]), (hi[i], hi[j], lo[i]), (hi[j], lo[i], lo[j]), (lo[i], lo[j], bottom)):
            m.face(mat, list(f), centre)


def lumps(m, mat, spots, seed, seg=6, under=1.0):
    for i, s in enumerate(spots):
        lump(m, mat, *s, seed=seed + i, seg=seg, under=under)


def spike(m, mat, a, b, r):
    """A thin three-sided spike from a (r wide) to a point at b. 4 triangles."""
    m.tube(mat, a, b, r, 0.0, seg=3)


def leaf(m, mat, path, widths, ridge):
    """A long leaf along path, pointed at both ends, widths wide at the points between; its middle rib stands ridge
    above its edges (a gutter when negative). 6 triangles with one point between, 12 with two."""
    dx, dz = path[-1][0] - path[0][0], path[-1][2] - path[0][2]
    d = math.hypot(dx, dz)
    sx, sz = (-dz / d, dx / d) if d > 1e-6 else (1.0, 0.0)
    cuts = [((p[0] - sx * w / 2, p[1], p[2] - sz * w / 2), (p[0], p[1] + ridge, p[2]), (p[0] + sx * w / 2, p[1], p[2] + sz * w / 2))
            for p, w in zip(path[1:-1], widths)]
    for tip, cut in ((path[0], cuts[0]), (path[-1], cuts[-1])):
        centre = lowpoly._mean((tip,) + cut)
        for i in range(3):
            m.face(mat, [tip, cut[i], cut[(i + 1) % 3]], centre)
    for c, e in zip(cuts, cuts[1:]):
        centre = lowpoly._mean(c + e)
        for i in range(3):
            j = (i + 1) % 3
            m.face(mat, [c[i], c[j], e[j]], centre)
            m.face(mat, [c[i], e[j], e[i]], centre)


def bare(m, bark, base, count, length, rise, radius, seed, twigs=3):
    """Bare limbs from a point on the trunk for a winter look, with twigs along their outer halves (nature_parts.limbs
    with finer, cheaper twigs). 8 triangles a limb and 4 a twig."""
    q = Rand(seed)
    for i in range(count):
        a = 2 * math.pi * i / count + q.range(-0.3, 0.3)
        tip = around(base[0], base[1] + rise * q.range(0.85, 1.15), base[2], length * q.range(0.85, 1.1), a)
        m.tube(bark, base, tip, radius, radius * 0.4, seg=3)
        for k in range(twigs):
            t = 1.0 - 0.45 * k / twigs
            start = tuple(base[j] + (tip[j] - base[j]) * t for j in range(3))
            b = a + (0.0 if k == 0 else 0.9 if k % 2 else -0.9) + q.range(-0.25, 0.25)
            spike(m, bark, start, around(start[0], start[1] + rise * 0.42, start[2], length * 0.38, b), radius * 0.42)


def on(spot, a, up, k=1.0):
    """The point k times as far out as the skin of a lump's ellipsoid, at the angle a and the height angle up."""
    x, y, z, rx, ry, rz = spot
    c = math.cos(up) * k
    return (x + rx * c * math.cos(a), y + ry * math.sin(up) * k, z + rz * c * math.sin(a))


def fin(m, mat, a, inner, outer, height, thick):
    """A buttress: a thin upright wedge running from the trunk down to the ground at the angle a. 4 triangles."""
    sx, sz = -math.sin(a) * thick / 2, math.cos(a) * thick / 2
    x, _, z = around(0, 0, 0, inner, a)
    p = [around(0, -0.1, 0, outer, a), (x + sx, -0.1, z + sz), (x - sx, -0.1, z - sz), around(0, height, 0, inner * 0.6, a)]
    m.solid(mat, p, [(0, 1, 2), (0, 1, 3), (0, 2, 3), (1, 2, 3)])


# ---------------------------------------------------------------- general: the cold and the temperate woods

def larch(m, season):
    m.frustum("nw_bark_larch", 0, 0, 0.36, 0.0, 0.0, 25.0, seg=5)
    if season == "winter":
        q = Rand(31)
        for k in range(9):
            y = 5.0 + 2.1 * k
            r = 4.0 * (1.0 - (y - 5.0) / 22.0)
            for i in range(5):
                a = 1.1 * k + 2 * math.pi / 5 * i + q.range(-0.25, 0.25)
                spike(m, "nw_bark_larch", (0, y, 0), around(0, y - 0.12 * r, 0, r * q.range(0.8, 1.1), a), 0.13)
        return
    mat = "nw_larch" if season == "summer" else "nw_larch_gold"
    for k, (r, y0, y1) in enumerate(((4.0, 4.4, 8.4), (3.7, 7.6, 11.6), (3.1, 10.9, 14.8), (2.5, 14.1, 18.2), (1.8, 17.4, 21.6), (1.1, 20.8, 25.6))):
        tier(m, mat, y0, y1, r, n=6, turn=0.5 * k, notch=0.42, seed=21 + k)


@prop("wild-larch", "Larch", "A slender larch with airy tiers of soft, light green needles, of northern and mountain forests. About 26 m, in summer.", "tree-pine", 1.0, (1.4, 1.4))
def larch_summer(m):
    larch(m, "summer")


@prop("wild-larch-autumn", "Larch in autumn", "A slender larch, its needles turned gold before they fall. About 26 m.", "tree-pine", 1.0, (1.4, 1.4), "autumn", "wild-larch")
def larch_autumn(m):
    larch(m, "autumn")


@prop("wild-larch-winter", "Larch in winter", "A slender larch, a conifer that stands bare in winter. About 25 m.", "tree-pine", 1.0, (1.4, 1.4), "winter", "wild-larch")
def larch_winter(m):
    larch(m, "winter")


@prop("wild-silver-fir", "Silver fir", "A tall, dense fir on a straight grey trunk, its old crown flattened at the top like a nest. About 40 m.", "tree-pine", 1.2, (1.4, 1.4))
def silver_fir(m):
    m.frustum("nw_bark_grey", 0, 0, 0.60, 0.22, 0.0, 36.0, seg=6)
    for k, (r, y0, y1) in enumerate(((4.6, 7.0, 15.5), (4.4, 12.5, 21.0), (4.0, 18.0, 26.5), (3.5, 23.5, 31.5))):
        tier(m, "nw_fir", y0, y1, r, n=7, turn=0.45 * k, notch=0.74, seed=41 + k)
    tier(m, "nw_fir", 28.5, 38.5, 3.1, n=7, turn=1.8, notch=0.76, seed=45)
    m.frustum("nw_fir", 0, 0, 2.5, 1.1, 33.0, 38.6, seg=7)  # the nest: the leader stops, the side shoots catch up
    m.frustum("nw_fir", 0, 0, 1.1, 0.0, 38.6, 39.6, seg=7)


@prop("wild-hazel", "Hazel", "A hazel bush of many stems rising from one root, in the light at the edge of the woods. About 4.5 m.", "sprout", 0.4, (1.5, 1.5))
def hazel(m):
    q = Rand(53)
    for i in range(5):
        a = 2 * math.pi * i / 5 + q.range(-0.2, 0.2)
        m.tube("nw_bark", around(0, 0, 0, 0.22, a), around(0, 2.2, 0, 1.05, a), 0.07, 0.04, seg=3)
    lumps(m, "nw_hazel", [(0.1, 3.4, 0.0, 1.6, 1.3, 1.5), (1.2, 2.3, 0.6, 1.2, 1.3, 1.1), (-1.1, 2.5, 0.7, 1.2, 1.3, 1.1), (-0.1, 2.2, -1.2, 1.3, 1.3, 1.1)], 54, seg=5)


@prop("wild-bilberry", "Bilberry", "A low mat of bilberry bushes with dark blue fruit, on the floor of northern woods. About 0.5 m.", "sprout", 0.2, (0.8, 0.8))
def bilberry(m):
    spots = [(0.0, 0.22, 0.0, 0.42, 0.28, 0.38), (0.45, 0.14, 0.22, 0.32, 0.23, 0.30), (-0.42, 0.14, 0.18, 0.32, 0.24, 0.30), (0.08, 0.13, -0.42, 0.34, 0.21, 0.28)]
    lumps(m, "nw_bilberry", spots, 61, seg=5, under=0.9)
    lump(m, "nw_bilberry_red", -0.44, 0.12, -0.26, 0.24, 0.20, 0.24, 66, seg=5, under=0.9)
    for x, y, z in ((0.18, 0.40, 0.12), (0.52, 0.31, 0.30), (-0.46, 0.33, 0.28)):
        m.ellipsoid("nw_bilberry_fruit", x, y, z, 0.035, 0.03, 0.035, seg=3, rings=2)


@prop("wild-tall-grass", "Tall grass", "A clump of tall, arching grass with dry seed heads, of meadows and savannas. About 1.8 m.", "sprout", 0.2, (0.8, 0.8))
def tall_grass(m):
    q = Rand(71)
    for i in range(12):
        a = 2.4 * i
        out, h = q.range(0.35, 0.95), q.range(0.8, 1.35)
        leaf(m, "nw_grass", [around(0, 0, 0, 0.05, a), around(0, h * 0.78, 0, out * 0.45, a), around(0, h, 0, out, a)], [0.12], 0.03)
    for i in range(6):
        a = 1.0 + 2.4 * i
        top = around(0, q.range(1.4, 1.6), 0, q.range(0.2, 0.45), a)
        spike(m, "nw_grass_dry", (0, 0, 0), top, 0.02)
        m.tube("nw_grass_dry", (top[0] * 0.84, top[1] * 0.84, top[2] * 0.84), (top[0] * 1.15, top[1] * 1.13, top[2] * 1.15), 0.05, 0.0, seg=3)


# ---------------------------------------------------------------- North America

@prop("wild-douglas-fir", "Douglas fir", "A giant conifer of the Pacific north-west, its long trunk bare below a deep, ragged crown. About 65 m.", "tree-pine", 1.5, (3.0, 3.0), regions=NA, props_menu=True)
def douglas_fir(m):
    m.frustum("nw_bark", 0, 0, 1.05, 0.10, 0.0, 62.0, seg=6)
    spike(m, "nw_bark", (0, 17.0, 0), (2.6, 16.2, 1.0), 0.14)
    spike(m, "nw_bark", (0, 14.0, 0), (-1.9, 13.4, 1.2), 0.12)
    for k, (r, y0, y1) in enumerate(((5.6, 19.0, 27.0), (6.4, 24.0, 33.5), (6.0, 30.5, 40.5), (5.2, 37.5, 47.0), (4.2, 44.0, 53.5), (3.1, 50.5, 59.5), (1.9, 56.5, 65.5))):
        tier(m, "nw_douglas", y0, y1, r, n=6, turn=0.55 * k, notch=0.55, seed=81 + k)


@prop("wild-giant-sequoia", "Giant sequoia", "The most massive of all trees, of the Sierra Nevada: a huge cinnamon-red trunk under a small, rounded crown. About 75 m.", "tree-pine", 2.0, (8.0, 8.0), regions=NA, props_menu=True)
def giant_sequoia(m):
    m.frustum("nw_bark_sequoia", 0, 0, 3.4, 2.6, 0.0, 18.0, seg=6)
    m.frustum("nw_bark_sequoia", 0, 0, 2.6, 0.9, 18.0, 60.0, seg=6)
    for i in range(7):  # the flared, fluted foot
        fin(m, "nw_bark_sequoia", 2 * math.pi * i / 7 + 0.3, 2.6, 4.9, 8.5, 2.4)
    spots = [(0.0, 65.5, 0.0, 6.2, 10.0, 5.8), (4.4, 58.0, 1.6, 5.4, 6.4, 5.0), (-4.2, 54.0, 2.8, 5.6, 6.4, 5.2), (-0.6, 50.0, -4.8, 5.8, 6.2, 5.2),
             (5.0, 46.5, 1.2, 5.4, 5.6, 5.0), (-3.6, 42.5, 3.4, 5.0, 4.8, 4.6), (-1.4, 37.0, -4.4, 4.2, 3.4, 3.8)]
    lumps(m, "nw_sequoia", spots, 91, seg=6, under=0.8)


def maple(m, season):
    if season == "winter":
        m.frustum("nw_bark_grey", 0, 0, 0.48, 0.32, 0.0, 6.0, seg=6)
        m.tube("nw_bark_grey", (0, 5.8, 0), (0.2, 17.0, 0.1), 0.30, 0.10, seg=4)
        bare(m, "nw_bark_grey", (0, 5.6, 0), 6, 4.4, 7.5, 0.21, 23, twigs=4)
        bare(m, "nw_bark_grey", (0.1, 11.5, 0), 4, 2.6, 6.5, 0.13, 19, twigs=3)
        return
    m.frustum("nw_bark_grey", 0, 0, 0.48, 0.26, 0.0, 12.5, seg=6)
    a, b = ("nw_maple", "nw_maple") if season == "summer" else ("nw_maple_red", "nw_maple_orange")
    lumps(m, a, [(0.2, 17.6, 0.0, 4.3, 6.2, 4.2), (-3.2, 11.8, -1.4, 3.9, 5.0, 3.8), (3.0, 11.0, 2.0, 3.8, 4.4, 3.6)], 101, seg=6, under=0.9)
    lumps(m, b, [(-1.6, 14.0, 2.6, 3.7, 5.0, 3.6), (2.6, 13.6, -2.4, 3.8, 5.2, 3.6)], 105, seg=6, under=0.9)


@prop("wild-sugar-maple", "Sugar maple", "A maple with a dense, oval crown, tapped for its syrup in the north-east of North America. About 24 m, in summer leaf.", "tree-deciduous", 1.2, (1.5, 1.5), regions=NA, props_menu=True)
def maple_summer(m):
    maple(m, "summer")


@prop("wild-sugar-maple-autumn", "Sugar maple in autumn", "A maple with a dense, oval crown, ablaze in red and orange. About 24 m.", "tree-deciduous", 1.2, (1.5, 1.5), "autumn", "wild-sugar-maple", regions=NA, props_menu=True)
def maple_autumn(m):
    maple(m, "autumn")


@prop("wild-sugar-maple-winter", "Sugar maple in winter", "A maple with steep, rising limbs, bare in winter. About 21 m.", "tree-deciduous", 1.2, (1.5, 1.5), "winter", "wild-sugar-maple", regions=NA, props_menu=True)
def maple_winter(m):
    maple(m, "winter")


def aspen(m, season):
    # Two stems from one root, as aspens spread.
    for x, z, h, r, seed in ((-0.7, 0.0, 18.0, 0.20, 111), (0.9, 0.5, 13.5, 0.15, 121)):
        m.frustum("nw_bark_aspen", x, z, r, r * 0.35, 0.0, h * 0.88, seg=5)
        for k, a in ((0.10, 0.6), (0.17, 2.9), (0.25, 4.9), (0.33, 1.2)):  # dark scars of shed limbs
            y, rr = h * k, r * (1.0 - 0.65 * k / 0.88)
            m.solid("nw_bark_scar", [around(x, y, z, rr * 1.25, a), around(x, y + r * 0.3, z, rr * 1.05, a + 0.9), around(x, y + r * 0.3, z, rr * 1.05, a - 0.9), around(x, y + r * 1.8, z, rr * 0.85, a), around(x, y - r * 0.5, z, rr * 0.85, a)],
                    [(0, 1, 3), (0, 2, 3), (0, 1, 4), (0, 2, 4)])
        if season == "winter":
            bare(m, "nw_bark_aspen", (x, h * 0.45, z), 4, h * 0.10, h * 0.16, r * 0.42, seed, twigs=1)
            bare(m, "nw_bark_aspen", (x, h * 0.65, z), 4, h * 0.085, h * 0.17, r * 0.36, seed + 3, twigs=1)
            continue
        mat = "nw_aspen" if season == "summer" else "nw_aspen_gold"
        lumps(m, mat, [(x, h * 0.77, z, h * 0.125, h * 0.23, h * 0.12), (x + h * 0.035, h * 0.60, z + h * 0.03, h * 0.10, h * 0.16, h * 0.10)], seed, seg=6)


@prop("wild-aspen", "Quaking aspen", "Slim, pale stems with dark scars from one root, their round leaves trembling in the least wind. About 18 m, in summer leaf.", "tree-deciduous", 1.0, (2.4, 1.2), regions=NA, props_menu=True)
def aspen_summer(m):
    aspen(m, "summer")


@prop("wild-aspen-autumn", "Quaking aspen in autumn", "Slim, pale stems with dark scars from one root, their leaves turned bright gold. About 18 m.", "tree-deciduous", 1.0, (2.4, 1.2), "autumn", "wild-aspen", regions=NA, props_menu=True)
def aspen_autumn(m):
    aspen(m, "autumn")


@prop("wild-aspen-winter", "Quaking aspen in winter", "Slim, pale stems with dark scars from one root, bare in winter. About 16 m.", "tree-deciduous", 1.0, (2.4, 1.2), "winter", "wild-aspen", regions=NA, props_menu=True)
def aspen_winter(m):
    aspen(m, "winter")


@prop("wild-live-oak", "Live oak", "An evergreen oak of the American South, far wider than tall, its heavy limbs hung with grey moss. About 15 m high and 24 m wide.", "tree-deciduous", 1.5, (3.4, 3.4), regions=NA, props_menu=True)
def live_oak(m):
    m.frustum("nw_bark", 0, 0, 1.15, 0.85, 0.0, 2.8, seg=6)
    spots = [(0.0, 11.2, 0.0, 6.6, 3.8, 6.2)]
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        x, y, z = around(0, 7.6, 0, 7.4, a)
        m.tube("nw_bark", (0, 2.3, 0), (x, y, z), 0.50, 0.18, seg=4)
        spots.append((x, 8.4, z, 5.8, 3.0, 5.4))
    lumps(m, "nw_live_oak", spots, 131, seg=5, under=0.7)
    q = Rand(137)
    for i in range(12):
        a, d = 2 * math.pi * i / 12 + 0.1, q.range(6.4, 9.0)
        x, _, z = around(0, 0, 0, d, a)
        spike(m, "nw_moss", (x, 7.9, z), (x, q.range(3.4, 4.8), z), 0.42)


def ribbed(m, mat, x, z, r, y0, y1, ribs=8):
    """An upright cactus stem with ribs and a rounded head. 6 ribs triangles, and as many again."""
    n = 2 * ribs
    ring = [(r if i % 2 == 0 else r * 0.80, math.pi * i / ribs) for i in range(n)]
    low = [around(x, y0, z, rr * 0.85, a) for rr, a in ring]
    high = [around(x, y1 - r * 0.9, z, rr, a) for rr, a in ring]
    top, centre = (x, y1, z), (x, (y0 + y1) / 2, z)
    for i in range(n):
        j = (i + 1) % n
        m.face(mat, [low[i], low[j], high[j], high[i]], centre)
        m.face(mat, [high[i], high[j], top], centre)


@prop("wild-saguaro", "Saguaro", "A giant ribbed cactus of the Sonoran Desert, lifting its arms after some seventy years. About 11 m.", "sprout", 0.6, (0.9, 0.9), regions=NA, props_menu=True)
def saguaro(m):
    ribbed(m, "nw_saguaro", 0, 0, 0.36, 0.0, 11.0)
    for a, d, y, top in ((0.35, 1.25, 4.4, 8.6), (3.6, 1.15, 5.2, 9.2), (1.9, 0.95, 3.9, 6.4)):
        x, _, z = around(0, 0, 0, d, a)
        m.tube("nw_saguaro", (0, y, 0), (x, y + 0.75, z), 0.19, 0.24, seg=5)
        m.frustum("nw_saguaro", x, z, 0.19, 0.26, y + 0.55, top - 0.3, seg=6)
        m.frustum("nw_saguaro", x, z, 0.26, 0.0, top - 0.3, top, seg=6)
        m.frustum("nw_saguaro_flower", x, z, 0.09, 0.14, top - 0.12, top + 0.06, seg=3)
    m.frustum("nw_saguaro_flower", 0, 0, 0.12, 0.18, 10.86, 11.08, seg=3)


@prop("wild-joshua-tree", "Joshua tree", "A tree yucca of the Mojave Desert, its shaggy, forking arms each ending in a ball of sharp leaves. About 8 m.", "tree-deciduous", 0.8, (0.9, 0.9), regions=NA, props_menu=True)
def joshua_tree(m):
    bark = "nw_bark_joshua"
    fork, left, right = (0.0, 2.7, 0.0), (-1.3, 4.3, 0.3), (1.2, 4.6, -0.3)
    m.tube(bark, (0, 0, 0), fork, 0.36, 0.28, seg=5)
    m.tube(bark, fork, left, 0.25, 0.20, seg=4)
    m.tube(bark, fork, right, 0.25, 0.20, seg=4)
    heads = ((left, (-2.6, 5.4, 0.9)), (left, (-1.2, 6.5, -0.6)), (right, (1.0, 7.2, 0.5)), (right, (2.4, 5.9, -1.3)), (fork, (0.3, 4.7, 1.5)))
    for i, (a, b) in enumerate(heads):
        m.tube(bark, a, b, 0.19, 0.17, seg=3)
        # A ball of bayonets: one up along the arm, the rest around it.
        d = lowpoly._norm(lowpoly._sub(b, a))
        tips = [(d[0] * 1.15, d[1] * 1.15, d[2] * 1.15)]
        for k in range(6):
            t = around(0, 0.55 if k % 2 else -0.18, 0, 0.88, 0.5 * i + math.pi / 3 * k)
            tips.append((t[0] + d[0] * 0.2, t[1] + d[1] * 0.2, t[2] + d[2] * 0.2))
        for t in tips:
            m.tube("nw_joshua", (b[0] - t[0] * 0.15, b[1] - t[1] * 0.15, b[2] - t[2] * 0.15), (b[0] + t[0], b[1] + t[1], b[2] + t[2]), 0.32, 0.0, seg=3)


@prop("wild-sagebrush", "Sagebrush", "A silver-grey, scented shrub that covers the cold dry plains of the American West. About 1.3 m.", "sprout", 0.3, (0.7, 0.7), regions=NA, props_menu=True)
def sagebrush(m):
    for i in range(4):
        a = math.pi / 2 * i + 0.5
        m.tube("nw_bark_grey", (0, 0, 0), around(0, 0.42, 0, 0.36, a), 0.06, 0.035, seg=3)
    spots = [(0.0, 0.74, 0.0, 0.54, 0.40, 0.52), (0.40, 0.48, 0.24, 0.46, 0.38, 0.42), (-0.40, 0.46, 0.26, 0.42, 0.38, 0.42), (-0.06, 0.46, -0.42, 0.48, 0.38, 0.38)]
    lumps(m, "nw_sage", spots, 151, seg=5)
    q = Rand(157)
    for i in range(7):
        a = 2.4 * i
        x, _, z = around(0, 0, 0, q.range(0.1, 0.55), a)
        spike(m, "nw_sage_spike", (x * 0.8, 0.64, z * 0.8), (x * 1.25, q.range(1.1, 1.35), z * 1.25), 0.04)


# ---------------------------------------------------------------- Latin America

@prop("wild-yellow-ipe", "Yellow ipê", "A tree of Brazil's dry woods and avenues that drops its leaves and stands covered in golden flowers. About 16 m.", "tree-deciduous", 1.0, (1.2, 1.2), regions=LA, props_menu=True)
def yellow_ipe(m):
    m.frustum("nw_bark_grey", 0, 0, 0.32, 0.22, 0.0, 5.0, seg=6)
    ends = ((3.0, 9.4, 0.8), (-2.8, 9.8, 1.4), (0.4, 9.2, -3.0), (0.2, 12.6, 0.2), (0.4, 9.8, 3.0))
    for e in ends:
        m.tube("nw_bark_grey", (0, 4.7, 0), e, 0.17, 0.07, seg=3)
    lumps(m, "nw_ipe", [(3.0, 10.3, 0.8, 2.9, 2.1, 2.6), (-2.8, 10.7, 1.4, 2.9, 2.1, 2.6), (0.2, 13.3, 0.0, 3.3, 2.6, 3.0)], 161, under=0.7)
    lumps(m, "nw_ipe_deep", [(0.4, 10.0, -3.0, 2.8, 2.0, 2.4), (0.4, 10.4, 3.0, 2.4, 1.8, 2.0)], 165, seg=6, under=0.7)


@prop("wild-kapok", "Kapok", "A giant ceiba of the rainforest, sacred to the Maya: a smooth grey column on tall buttresses, under a wide, flat crown. About 50 m.", "tree-deciduous", 2.0, (7.0, 7.0), regions=LA, props_menu=True)
def kapok(m):
    m.frustum("nw_bark_kapok", 0, 0, 1.35, 0.85, 0.0, 34.0, seg=7)
    for i in range(7):
        fin(m, "nw_bark_kapok", 2 * math.pi * i / 7 + 0.2, 1.2, 4.6 if i % 2 else 5.6, 7.5 if i % 2 else 9.5, 0.7)
    spots = [(0.0, 45.6, 0.0, 9.0, 4.6, 8.6)]
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.7
        x, y, z = around(0, 41.2, 0, 9.4, a)
        m.tube("nw_bark_kapok", (0, 33.0, 0), (x, y, z), 0.60, 0.25, seg=4)
        spots.append((x, 42.2, z, 6.6, 3.4, 6.2))
    m.tube("nw_bark_kapok", (0, 33.8, 0), (0, 44.0, 0), 0.80, 0.40, seg=4)
    lumps(m, "nw_kapok", spots, 171, seg=5, under=0.6)


@prop("wild-araucaria", "Araucaria", "The Paraná pine of the southern highlands of Brazil: a tall, bare trunk that ends in a candelabra of upswept arms. About 32 m.", "tree-pine", 1.2, (1.5, 1.5), regions=LA, props_menu=True)
def araucaria(m):
    m.frustum("nw_bark", 0, 0, 0.55, 0.28, 0.0, 30.5, seg=6)
    for n, base, r, end, size, turn in ((6, 24.0, 6.4, 29.6, 1.75, 0.2), (4, 27.0, 3.3, 30.8, 1.6, 0.6)):
        for i in range(n):
            a = turn + 2 * math.pi * i / n
            elbow, tip = around(0, base + 0.35 * (end - base), 0, r * 0.72, a), around(0, end + 0.3, 0, r, a)
            m.tube("nw_bark", (0, base, 0), elbow, 0.19, 0.13, seg=3)
            spike(m, "nw_bark", elbow, tip, 0.14)
            m.ellipsoid("nw_araucaria", tip[0], tip[1], tip[2], size, size * 0.55, size, seg=5, rings=2)
    m.ellipsoid("nw_araucaria", 0, 31.2, 0, 1.6, 0.85, 1.6, seg=5, rings=2)


def pad(m, x, y, z, a, tilt, w, h):
    """A cactus pad standing on (x, y, z), facing the angle a and leaning tilt along its own plane; returns its top."""
    ux, uz = math.cos(a), math.sin(a)
    outline = ((0.10, 0.0), (0.42, 0.34), (0.50, 0.68), (0.24, 0.98), (-0.24, 0.98), (-0.50, 0.68), (-0.42, 0.34), (-0.10, 0.0))
    s, c = math.sin(tilt), math.cos(tilt)

    def at(p, q, off=0.0):
        across, up = p * w * c + q * h * s, q * h * c - p * w * s
        return (x + ux * across - uz * off, y + up, z + uz * across + ux * off)
    rim = [at(p, q) for p, q in outline]
    centre = at(0.0, 0.56)
    for side in (0.05, -0.05):
        mid = at(0.0, 0.58, side)
        for i in range(8):
            m.face("nw_pear", [rim[i], rim[(i + 1) % 8], mid], centre)
    return at


@prop("wild-prickly-pear", "Prickly pear", "A cactus of flat, spiny pads growing one from the other, with red fruit along their edges. About 2 m.", "sprout", 0.3, (0.7, 0.7), regions=LA, props_menu=True)
def prickly_pear(m):
    m.frustum("nw_pear", 0, 0, 0.14, 0.10, 0.0, 0.35, seg=5)
    first = [pad(m, 0, 0.22, 0, 0.3, -0.15, 0.46, 0.62), pad(m, 0, 0.15, 0, 1.9, 0.75, 0.42, 0.58), pad(m, 0, 0.15, 0, 0.6, -0.95, 0.42, 0.56), pad(m, 0, 0.15, 0, 2.2, -0.8, 0.40, 0.54)]
    ends = []
    for at, p, q, a, tilt in ((first[0], -0.20, 0.92, 0.9, -0.45, ), (first[0], 0.22, 0.92, 0.1, 0.40), (first[1], 0.0, 0.93, 1.3, 0.25), (first[2], 0.0, 0.93, 0.2, -0.40)):
        ends.append(pad(m, *at(p, q), a, tilt, 0.40, 0.56))
    ends.append(pad(m, *ends[0](0.1, 0.92), 0.5, 0.15, 0.36, 0.50))
    ends.append(pad(m, *ends[1](0.0, 0.92), 0.7, 0.05, 0.36, 0.48))
    for at in ends[2:]:
        for p in (-0.22, 0.02, 0.22):
            a, b = at(p, 0.90), at(p * 1.2, 1.12)
            m.tube("nw_pear_fruit", a, b, 0.0, 0.05, seg=3)


@prop("wild-agave", "Agave", "A rosette of thick, blue-green, pointed leaves, of the dry highlands of Mexico, grown for fibre and spirits. About 1.5 m.", "sprout", 0.3, (1.0, 1.0), regions=LA, props_menu=True)
def agave(m):
    for n, out, h, w, turn in ((8, 1.15, 0.62, 0.26, 0.0), (7, 0.86, 1.08, 0.25, 0.4), (5, 0.42, 1.42, 0.20, 0.1)):
        for i in range(n):
            a = turn + 2 * math.pi * i / n
            leaf(m, "nw_agave", [around(0, 0.02, 0, 0.06, a), around(0, h * 0.44, 0, out * 0.52, a), around(0, h, 0, out, a)], [w], -0.07)
    m.frustum("nw_agave", 0, 0, 0.17, 0.0, 0.0, 1.5, seg=5)


@prop("wild-bougainvillea", "Bougainvillea", "A sprawling, thorny bush smothered in magenta bracts, from Brazil, now in warm gardens everywhere. About 3 m.", "sprout", 0.4, (1.4, 1.4), regions=LA, props_menu=True)
def bougainvillea(m):
    m.frustum("nw_bark", 0, 0, 0.14, 0.09, 0.0, 0.9, seg=5)
    lumps(m, "nw_bougainvillea", [(0.0, 1.25, 0.0, 1.30, 1.15, 1.20), (0.85, 0.65, 0.65, 0.85, 0.62, 0.80), (-0.75, 0.60, -0.75, 0.85, 0.58, 0.75)], 181, seg=5)
    flowers = [(-0.30, 2.25, 0.10, 0.95, 0.70, 0.85), (0.95, 1.65, -0.15, 0.80, 0.65, 0.75), (-1.05, 1.15, 0.50, 0.75, 0.65, 0.70), (0.05, 1.35, -1.00, 0.80, 0.60, 0.55), (0.25, 1.45, 1.05, 0.65, 0.55, 0.50),
               (1.50, 0.75, 0.75, 0.45, 0.36, 0.45)]
    lumps(m, "nw_bougainvillea_flower", flowers, 184, seg=5)


# ---------------------------------------------------------------- Oceania

@prop("wild-banksia", "Banksia", "An Australian bush with stiff, grey-green leaves and upright golden flower spikes. About 3 m.", "sprout", 0.4, (1.2, 1.2), regions=OC, props_menu=True)
def banksia(m):
    for a in (0.4, 2.5, 4.6):
        m.tube("nw_bark_grey", (0, 0, 0), around(0, 0.9, 0, 0.55, a), 0.10, 0.06, seg=3)
    spots = [(0.0, 1.75, 0.0, 1.10, 0.90, 1.05), (0.95, 1.10, 0.45, 0.85, 0.80, 0.80), (-0.85, 1.15, 0.55, 0.85, 0.80, 0.80), (-0.15, 1.05, -0.95, 0.90, 0.80, 0.75)]
    lumps(m, "nw_banksia", spots, 191, seg=5)
    for i, a, up in ((0, 0.6, 1.3), (0, 2.7, 0.85), (0, 5.4, 0.8), (1, 0.3, 0.9), (1, 1.5, 0.7), (2, 2.2, 0.9), (2, 3.6, 0.75), (3, 4.9, 0.85)):
        x, y, z = on(spots[i], a, up, 0.8)
        m.frustum("nw_banksia_flower", x, z, 0.085, 0.065, y, y + 0.50, seg=4)


@prop("wild-ghost-gum", "Ghost gum", "A eucalyptus of Australia's red centre, its smooth trunk and limbs a startling white. About 18 m.", "tree-deciduous", 1.0, (1.2, 1.2), regions=OC, props_menu=True)
def ghost_gum(m):
    bark = "nw_bark_ghost"
    knee, fork = (0.45, 4.2, 0.1), (0.0, 7.8, 0.0)
    m.tube(bark, (0, 0, 0), knee, 0.46, 0.36, seg=6)
    m.tube(bark, (knee[0], knee[1] - 0.12, knee[2]), fork, 0.36, 0.26, seg=6)
    ends = ((3.3, 12.2, 2.0), (-3.4, 12.6, 1.0), (-0.4, 12.0, -2.8), (0.5, 15.6, 0.3))
    for e in ends:
        m.tube(bark, (0, 7.6, 0), e, 0.20, 0.08, seg=4)
    m.tube(bark, knee, (2.8, 7.4, 1.5), 0.17, 0.07, seg=4)
    spots = [(3.2, 12.6, 2.0, 2.7, 1.6, 2.4), (-3.3, 13.0, 1.0, 2.7, 1.6, 2.4), (-0.4, 12.4, -2.8, 2.5, 1.5, 2.2), (0.5, 15.8, 0.3, 3.1, 2.1, 2.8), (2.8, 7.6, 1.5, 1.4, 0.9, 1.3)]
    lumps(m, "nw_ghost_gum", spots, 201, seg=5, under=0.6)


@prop("wild-grass-tree", "Grass tree", "A slow Australian plant with a blackened trunk, a great tuft of needle-thin leaves and a tall flower spear. About 4 m.", "tree-palm", 0.4, (0.7, 0.7), regions=OC, props_menu=True)
def grass_tree(m):
    m.frustum("nw_bark_black", 0, 0, 0.19, 0.16, 0.0, 1.5, seg=6)
    for n, out, up, end, turn in ((11, 0.95, 0.30, -0.55, 0.0), (9, 0.90, 0.62, 0.20, 0.3), (6, 0.55, 0.85, 0.80, 0.1)):
        for i in range(n):
            a = turn + 2 * math.pi * i / n
            leaf(m, "nw_grass_tree", [(0, 1.42, 0), around(0, 1.45 + up, 0, out * 0.6, a), around(0, 1.45 + end, 0, out, a)], [0.14], 0.05)
    m.tube("nw_bark_joshua", (0, 1.4, 0), (0.05, 2.7, 0), 0.035, 0.035, seg=3)
    m.tube("nw_bark_fern", (0.05, 2.6, 0), (0.09, 4.1, 0), 0.07, 0.0, seg=5)


@prop("wild-tree-fern", "Tree fern", "A fern on a dark, fibrous trunk, spreading an umbrella of long fronds in the wet gullies of Australia and New Zealand. About 6 m.", "tree-palm", 0.6, (0.7, 0.7), regions=OC, props_menu=True)
def tree_fern(m):
    m.frustum("nw_bark_fern", 0, 0, 0.26, 0.17, 0.0, 4.9, seg=6)
    for i in range(12):
        a = 2 * math.pi * i / 12
        d, y = (3.2, 4.3) if i % 2 else (2.9, 5.1)
        leaf(m, "nw_fern", [(0, 4.75, 0), around(0, y + 0.95, 0, d * 0.38, a), around(0, y + 0.75, 0, d * 0.72, a), around(0, y, 0, d, a)], [0.80, 0.72], 0.14)
    for i in range(4):  # young fronds, still upright
        a = 0.4 + math.pi / 2 * i
        leaf(m, "nw_fern_young", [(0, 4.8, 0), around(0, 5.8, 0, 0.30, a), around(0, 6.3, 0, 0.75, a)], [0.20], 0.08)


@prop("wild-bottlebrush", "Bottlebrush", "An Australian bush with drooping twigs that end in bright red, brush-like flowers. About 3.5 m.", "sprout", 0.4, (1.2, 1.2), regions=OC, props_menu=True)
def bottlebrush(m):
    for a in (0.2, 2.3, 4.4):
        m.tube("nw_bark", (0, 0, 0), around(0, 1.4, 0, 0.45, a), 0.09, 0.05, seg=3)
    spots = [(0.0, 2.45, 0.0, 1.00, 0.95, 0.95), (0.75, 1.55, 0.35, 0.85, 0.95, 0.80), (-0.70, 1.60, 0.40, 0.85, 0.95, 0.80), (0.0, 1.50, -0.75, 0.85, 0.90, 0.75)]
    lumps(m, "nw_bottlebrush", spots, 211, seg=5)
    for i, a, up in ((0, 0.2, 0.3), (0, 1.6, 0.2), (0, 2.9, 0.4), (0, 4.0, 0.3), (0, 5.2, 0.25), (1, -0.5, 0.2), (1, 0.4, -0.1), (1, 1.3, 0.2), (2, 1.9, 0.1), (2, 2.8, 0.2), (2, 3.7, 0.0), (3, 4.2, 0.1), (3, 5.3, 0.15)):
        # The brushes hang from the ends of the twigs.
        x, y, z = on(spots[i], a, up, 1.12)
        m.tube("nw_bottlebrush_flower", on(spots[i], a, up, 0.75), (x, y - 0.24, z), 0.08, 0.075, seg=3)
