"""The wild animals in fresh and salt water, and the birds that live on it, for core.wildlife (issue #1690). Not a generator: wildlife.py imports ASSETS.
Conventions, moving parts and their names: wildlife.py.

A model that swims, floats or wades has the water's surface at y = 0, so a wader's feet are below it, on the bottom of
the shallows. A model that stands or lies ashore has the ground at y = 0 and the habitat "land". A fish hangs just
under the surface, a shark's fin and a whale's back break it."""

import math

import lowpoly
from wildlife_parts import animal

lowpoly.MATERIALS.update({
    "ww_black": (0.07, 0.07, 0.08, 0.0, 0.6),
    "ww_eye": (0.04, 0.04, 0.04, 0.0, 0.3),
    "ww_white": (0.93, 0.93, 0.90, 0.0, 0.8),
    "ww_ivory": (0.90, 0.86, 0.74, 0.0, 0.9),
    "ww_ivory_dark": (0.78, 0.72, 0.58, 0.0, 0.9),
    "ww_orange": (0.90, 0.45, 0.12, 0.0, 0.6),
    "ww_yellow": (0.92, 0.74, 0.22, 0.0, 0.6),
    "ww_drake_green": (0.05, 0.30, 0.18, 0.1, 0.4),
    "ww_drake_brown": (0.33, 0.20, 0.13, 0.0, 0.9),
    "ww_drake_back": (0.47, 0.41, 0.34, 0.0, 0.9),
    "ww_drake_grey": (0.74, 0.73, 0.70, 0.0, 0.9),
    "ww_drake_blue": (0.16, 0.26, 0.62, 0.1, 0.5),
    "ww_heron_grey": (0.48, 0.53, 0.58, 0.0, 0.9),
    "ww_heron_pale": (0.80, 0.81, 0.80, 0.0, 0.9),
    "ww_heron_leg": (0.50, 0.44, 0.30, 0.0, 0.8),
    "ww_flamingo": (0.95, 0.62, 0.62, 0.0, 0.9),
    "ww_flamingo_deep": (0.90, 0.38, 0.42, 0.0, 0.8),
    "ww_otter": (0.35, 0.24, 0.16, 0.0, 0.7),
    "ww_otter_pale": (0.66, 0.55, 0.43, 0.0, 0.8),
    "ww_beaver": (0.40, 0.25, 0.14, 0.0, 0.9),
    "ww_beaver_tail": (0.18, 0.16, 0.15, 0.0, 0.8),
    "ww_platypus": (0.29, 0.20, 0.14, 0.0, 0.8),
    "ww_platypus_bill": (0.30, 0.33, 0.37, 0.0, 0.7),
    "ww_carp_back": (0.38, 0.32, 0.14, 0.0, 0.5),
    "ww_carp": (0.68, 0.54, 0.24, 0.1, 0.45),
    "ww_carp_belly": (0.86, 0.77, 0.52, 0.0, 0.5),
    "ww_carp_fin": (0.52, 0.33, 0.18, 0.0, 0.6),
    "ww_fish_green": (0.26, 0.34, 0.24, 0.1, 0.5),
    "ww_fish_red": (0.76, 0.26, 0.14, 0.0, 0.6),
    "ww_silver": (0.76, 0.79, 0.80, 0.3, 0.35),
    "ww_silver_belly": (0.90, 0.91, 0.90, 0.2, 0.4),
    "ww_salmon_back": (0.24, 0.31, 0.38, 0.2, 0.4),
    "ww_sea_blue": (0.10, 0.22, 0.42, 0.2, 0.4),
    "ww_croc_back": (0.29, 0.29, 0.19, 0.0, 0.9),
    "ww_croc": (0.50, 0.47, 0.30, 0.0, 0.9),
    "ww_croc_belly": (0.74, 0.70, 0.52, 0.0, 0.9),
    "ww_gator_back": (0.13, 0.14, 0.13, 0.0, 0.8),
    "ww_gator": (0.22, 0.24, 0.21, 0.0, 0.8),
    "ww_gator_belly": (0.66, 0.64, 0.50, 0.0, 0.9),
    "ww_hippo": (0.36, 0.29, 0.30, 0.0, 0.6),
    "ww_hippo_pink": (0.68, 0.48, 0.45, 0.0, 0.7),
    "ww_boto": (0.88, 0.60, 0.62, 0.0, 0.5),
    "ww_boto_back": (0.70, 0.50, 0.55, 0.0, 0.5),
    "ww_dolphin_back": (0.27, 0.32, 0.38, 0.0, 0.4),
    "ww_dolphin": (0.47, 0.53, 0.59, 0.0, 0.4),
    "ww_dolphin_belly": (0.82, 0.83, 0.83, 0.0, 0.5),
    "ww_saddle": (0.50, 0.52, 0.55, 0.0, 0.5),
    "ww_humpback": (0.16, 0.18, 0.21, 0.0, 0.5),
    "ww_humpback_throat": (0.56, 0.57, 0.57, 0.0, 0.6),
    "ww_sperm": (0.32, 0.31, 0.31, 0.0, 0.6),
    "ww_sperm_dark": (0.24, 0.23, 0.24, 0.0, 0.6),
    "ww_sperm_jaw": (0.72, 0.70, 0.67, 0.0, 0.6),
    "ww_seal": (0.50, 0.49, 0.46, 0.0, 0.6),
    "ww_seal_belly": (0.74, 0.71, 0.64, 0.0, 0.7),
    "ww_seal_spot": (0.25, 0.24, 0.23, 0.0, 0.6),
    "ww_sealion": (0.33, 0.22, 0.15, 0.0, 0.5),
    "ww_sealion_dark": (0.20, 0.14, 0.11, 0.0, 0.5),
    "ww_turtle_shell": (0.36, 0.31, 0.16, 0.0, 0.6),
    "ww_turtle_rim": (0.52, 0.42, 0.20, 0.0, 0.6),
    "ww_turtle_skin": (0.42, 0.47, 0.32, 0.0, 0.8),
    "ww_turtle_belly": (0.86, 0.81, 0.60, 0.0, 0.8),
    "ww_shark": (0.41, 0.46, 0.50, 0.0, 0.6),
    "ww_shark_dark": (0.32, 0.36, 0.40, 0.0, 0.6),
    "ww_manta": (0.12, 0.14, 0.18, 0.0, 0.6),
    "ww_jelly": (0.90, 0.80, 0.74, 0.0, 0.3),
    "ww_jelly_band": (0.68, 0.40, 0.30, 0.0, 0.4),
    "ww_jelly_arm": (0.94, 0.86, 0.80, 0.0, 0.4),
})

ASSETS = []
SIDES = (("l", 1), ("r", -1))
ROOT = (False, True)   # loft's caps for a part whose first ring lies inside the body


def wild(*args, **kwargs):
    return animal(ASSETS, *args, **kwargs)


# ---- shapes ----------------------------------------------------------------------------------------------------------

def skin_at(skin, s):
    """The material of a face whose direction has the height s (1 the back, 0 the side, -1 the belly).
    skin: one material, (back, side, belly) or (spine, back, side, lower side, belly)."""
    if isinstance(skin, str):
        return skin
    if len(skin) == 3:
        return skin[0] if s > 0.5 else skin[2] if s < -0.5 else skin[1]
    return skin[0] if s > 0.9 else skin[1] if s > 0.3 else skin[4] if s < -0.9 else skin[3] if s < -0.3 else skin[2]


def loft(m, skin, rings, seg=8, bend=False, x=0.0, caps=(True, True)):
    """One skin over elliptical rings (z, y, half width, half height), without inner walls: a body, a neck or a leg.

    skin: see skin_at, or a list with one for each stretch between two rings. A ring of width 0 is a point.
    caps: whether the first and the last ring are closed; one that lies inside another part need not be.
    bend: the rings stand square to the path, not to Z; run it from the rear or the root forwards, so the back of a
    body, or the nape of a neck, is the upper side. "level": they lie level, for a leg that stands."""
    n = len(rings)
    loops = []
    for i, (z, y, rx, ry) in enumerate(rings):
        up = (1.0, 0.0)
        if bend == "level":
            up = (0.0, 1.0)
        elif bend:
            p, q = rings[max(0, i - 1)], rings[min(n - 1, i + 1)]
            dz, dy = q[0] - p[0], q[1] - p[1]
            d = math.sqrt(dz * dz + dy * dy)
            up = (dz / d, -dy / d)
        if rx <= 1e-6:
            loops.append([(x, y, z)])
            continue
        loop = []
        for k in range(seg):
            a = 2 * math.pi * (k + 0.5) / seg
            h = ry * math.sin(a)
            loop.append((x + rx * math.cos(a), y + h * up[0], z + h * up[1]))
        loops.append(loop)
    for i in range(n - 1):
        a, b = loops[i], loops[i + 1]
        s = skin[i] if isinstance(skin, list) else skin
        centre = (x, (rings[i][1] + rings[i + 1][1]) / 2, (rings[i][0] + rings[i + 1][0]) / 2)
        for k in range(seg):
            j = (k + 1) % seg
            mat = skin_at(s, math.sin(2 * math.pi * (k + 1) / seg))
            if len(a) == 1:
                m.face(mat, [a[0], b[k], b[j]], centre)
            elif len(b) == 1:
                m.face(mat, [a[k], a[j], b[0]], centre)
            else:
                m.face(mat, [a[k], a[j], b[j], b[k]], centre)
    for closed, end, near, s in ((caps[0], 0, 1, 0), (caps[1], n - 1, n - 2, n - 2)):
        if closed and len(loops[end]) > 1:
            centre = (x, (rings[end][1] + rings[near][1]) / 2, (rings[end][0] + rings[near][0]) / 2)
            m.face(skin_at(skin[s] if isinstance(skin, list) else skin, 0.0), loops[end], centre)


def fin(m, mat, a, b, c, d=None, t=0.02, t1=0.0):
    """A flat fin, flipper or feather: its root from a (front) to b (rear), t thick, its tip from c to d (d None: a
    point), t1 thick. mat: a material, or (upper side, underside)."""
    d = c if d is None else d
    n = lowpoly._norm(lowpoly._cross(lowpoly._sub(b, a), lowpoly._sub(c, a)))
    if n[1] < 0:
        n = (-n[0], -n[1], -n[2])
    upper, under = (mat, mat) if isinstance(mat, str) else mat

    def off(p, k):
        return (p[0] + n[0] * k, p[1] + n[1] * k, p[2] + n[2] * k)

    a0, a1, b0, b1 = off(a, t / 2), off(a, -t / 2), off(b, t / 2), off(b, -t / 2)
    c0, c1, d0, d1 = off(c, t1 / 2), off(c, -t1 / 2), off(d, t1 / 2), off(d, -t1 / 2)
    centre = lowpoly._mean([a, b, c, d])
    point = c == d
    m.face(upper, [a0, b0, c0] if point else [a0, b0, d0, c0], centre)
    m.face(under, [a1, b1, c1] if point else [a1, b1, d1, c1], centre)
    m.face(upper, [a0, a1, c1, c0] if t1 else [a0, a1, c0], centre)
    m.face(upper, [b0, b1, d1, d0] if t1 else [b0, b1, d0], centre)
    if t1 and not point:
        m.face(upper, [c0, c1, d1, d0], centre)


def flip(s, *points):
    """The points on the animal's left, or mirrored to its right (s = -1)."""
    return [(s * p[0], p[1], p[2]) for p in points]


def fins(m, mat, a, b, c, d=None, t=0.02, t1=0.0):
    """A fin on the left and its mirror image."""
    for _, s in SIDES:
        q = flip(s, a, b, c, c if d is None else d)
        fin(m, mat, q[0], q[1], q[2], q[3], t, t1)


def studs(m, mat, x, y, z, r, out, rz=None):
    """A low diamond on both flanks, its middle out beyond x: an eye, a patch, a spot. Its base lies inside the body."""
    rz = r if rz is None else rz
    for s in (1, -1):
        base = [(s * x, y + r, z), (s * x, y, z + rz), (s * x, y - r, z), (s * x, y, z - rz)]
        tip = (s * (x + out), y, z)
        for k in range(4):
            m.face(mat, [base[k], base[(k + 1) % 4], tip], (s * (x - out), y, z))


def bumps(m, mat, x, y, z, r, up):
    """A pointed bump on top, left and right (one, when x is 0): an ear, a nostril, a crocodile's brow. Its base lies inside the body."""
    for s in ((1, -1) if x else (1,)):
        base = [(s * x + r, y, z + r), (s * x - r, y, z + r), (s * x - r, y, z - r), (s * x + r, y, z - r)]
        for k in range(4):
            m.face(mat, [base[k], base[(k + 1) % 4], (s * x, y + up, z)], (s * x, y, z))


def limb(m, name, s, at, skin, rings, seg=4, bend="level"):
    """A leg hung from its joint: rings (z, y, half width, half depth) from the joint down, about the joint."""
    c = m.child(name, (s * at[0], at[1], at[2]))
    loft(c, skin, rings, seg, bend=bend, caps=ROOT)
    return c


def legs(m, front, hind, skin, front_rings, hind_rings, seg=4, bend="level"):
    for side, s in SIDES:
        limb(m, "arm-" + side, s, front, skin, front_rings, seg, bend)
        limb(m, "leg-" + side, s, hind, skin, hind_rings, seg, bend)


# ---- fish ------------------------------------------------------------------------------------------------------------

GIRTH = ((0.0, 0.0), (0.06, 0.42), (0.18, 0.80), (0.38, 1.0), (0.58, 0.82), (0.74, 0.48))   # along the body, of the most


def caudal(c, mat, z, h, span, back, notch, t, low=1.0, tip=0.25):
    """The upright tail fin of a fish: two lobes from the stalk (h half high) at z. low: the lower lobe's share."""
    for up, k in ((1, 1.0), (-1, low)):
        fin(c, mat, (0.0, up * h, z), (0.0, 0.0, z - notch), (0.0, up * span * k, z - back * (0.4 + 0.6 * k)),
            (0.0, up * span * k * (1 - tip * 0.4), z - back * (0.4 + 0.6 * k) - tip * notch), t)


def fish(m, skin, fin_mat, length, deep, wide, y, girth=GIRTH, stalk=0.22, span=0.13, fork=0.05, seg=8, tail_mat=None):
    """A fish with its nose at length / 2, the middle of its body at y: deep and wide are half its greatest height and
    width. Its tail-fin joins where girth ends. Returns the tail-fin."""
    loft(m, skin, [(length * (0.5 - t), y, wide * g, deep * g) for t, g in girth], seg)
    t, g = girth[-1]
    c = m.child("tail-fin", (0.0, y, length * (0.5 - t)))
    end = length * (0.9 - t)
    loft(c, skin, [(deep * g * 0.5, 0.0, wide * g * 0.6, deep * g * 0.6), (0.0, 0.0, wide * g * 0.96, deep * g * 0.96),
                   (-end, 0.0, wide * stalk * 0.6, deep * stalk), (-end * 0.93 - fork * length * 1.05, 0.0, 0, 0)], seg, caps=ROOT)
    caudal(c, tail_mat or fin_mat, -end * 0.93, deep * stalk, span * length, 0.1 * length, fork * length, wide * 0.16)
    return c


def little_fish(m, skin, fin_mat, x, y, z, length, deep, wide):
    """One fish of a school, a couple of dozen triangles, with its own tail-fin."""
    joint = z - 0.18 * length
    loft(m, skin, [(joint, y, wide * 0.45, deep * 0.5), (z + 0.18 * length, y, wide, deep), (z + 0.5 * length, y, 0, 0)], 4, x=x)
    c = m.child("tail-fin", (x, y, joint))
    loft(c, skin, [(0.0, 0.0, wide * 0.42, deep * 0.46), (-0.22 * length, 0.0, 0, 0)], 4, caps=ROOT)
    for up in (1, -1):
        fin(c, fin_mat, (0.0, 0.0, -0.12 * length), (0.0, 0.0, -0.24 * length), (0.0, up * deep * 0.95, -0.32 * length), t=wide * 0.3)


# ---- whales and dolphins -----------------------------------------------------------------------------------------------

def tail_stock(m, skin, at, joint, end, span, chord, mat, sweep=0.5, notch=0.25):
    """A whale's fluke: the tail stock from its root at (y, z), joint the (half width, half height) of the body there,
    to end (z, y, half width, half height) behind it, and the two level flukes, span from tip to tip."""
    c = m.child("fluke", (0.0, at[0], at[1]))
    z, y, w, h = end
    loft(c, skin, [(joint[1] * 0.6, 0.0, joint[0] * 0.6, joint[1] * 0.6), (0.0, 0.0, joint[0] * 0.97, joint[1] * 0.97),
                   (z * 0.55, y * 0.55, joint[0] * 0.35 + w * 0.5, joint[1] * 0.45 + h * 0.5), (z, y, w, h),
                   (z - chord * 0.55, y, 0, 0)], 8, caps=ROOT)
    fins(c, mat, (0.0, y, z + chord * 0.25), (0.0, y, z - chord * (1.0 - notch)), (span / 2, y, z - chord * (0.25 + sweep)),
         (span / 2 * 0.93, y, z - chord * (0.42 + sweep)), t=h * 1.1)
    return c


def flippers(m, mat, at, out, front, rear, tip, tip_rear, t):
    """The two flippers at (x, y, z), each flat from its root (front and rear z) to its tip."""
    for side, s in SIDES:
        c = m.child("flipper-" + side, (s * at[0], at[1], at[2]))
        q = flip(s, (-out, 0.0, front), (-out, 0.0, rear), tip, tip_rear)
        fin(c, mat, q[0], q[1], q[2], q[3], t)


# ---- floating birds ----------------------------------------------------------------------------------------------------

def folded_wings(m, skin, x, rings, seg=6):
    for _, s in SIDES:
        loft(m, skin, rings, seg, x=s * x)


# ---- fresh water, everywhere -------------------------------------------------------------------------------------------

@wild("animal-mallard", "Mallard",
      "A mallard drake on the water: a green head, a white collar, a brown breast and pale grey flanks, 0.5 m long.",
      ["fresh-water"], ["boreal", "temperate", "mediterranean", "subtropical"], ["river", "lake", "marsh", "city"], (2, 8), 0.5)
def mallard(m):
    flank = ("ww_drake_back", "ww_drake_grey", "ww_drake_grey")
    loft(m, ["ww_black", flank, flank, "ww_drake_brown", "ww_drake_brown"],
         [(-0.23, 0.075, 0, 0), (-0.16, 0.05, 0.06, 0.05), (-0.05, 0.03, 0.095, 0.08), (0.07, 0.03, 0.095, 0.085),
          (0.14, 0.045, 0.065, 0.065), (0.18, 0.055, 0, 0)])
    fin(m, "ww_white", (0.035, 0.07, -0.18), (-0.035, 0.07, -0.18), (0.03, 0.1, -0.29), (-0.03, 0.1, -0.29), t=0.02)
    studs(m, "ww_drake_blue", 0.083, 0.055, -0.09, 0.022, 0.012, 0.045)
    h = m.child("head", (0.0, 0.08, 0.12))
    loft(h, ["ww_drake_brown", "ww_white", "ww_drake_green", "ww_drake_green", "ww_drake_green"],
         [(-0.01, -0.04, 0.045, 0.045), (0.015, 0.03, 0.03, 0.032), (0.018, 0.045, 0.029, 0.031), (0.022, 0.085, 0.036, 0.042),
          (0.024, 0.115, 0.032, 0.036), (0.02, 0.14, 0, 0)], 8, bend=True)
    loft(h, "ww_yellow", [(0.045, 0.1, 0.018, 0.018), (0.115, 0.088, 0.018, 0.006)], 4)
    studs(h, "ww_eye", 0.028, 0.11, 0.045, 0.007, 0.007)


@wild("animal-mute-swan", "Mute swan",
      "A mute swan on the water: white, with its wings arched over its back, a long curved neck and an orange bill, 1.2 m long.",
      ["fresh-water"], ["boreal", "temperate", "mediterranean"], ["river", "lake", "marsh", "city"], (1, 4), 0.6,
      regions=["europe", "north-america", "middle-east", "east-asia", "oceania"])
def mute_swan(m):
    loft(m, "ww_white", [(-0.62, 0.2, 0, 0), (-0.45, 0.12, 0.12, 0.1), (-0.18, 0.07, 0.21, 0.18), (0.12, 0.06, 0.21, 0.18),
                         (0.32, 0.08, 0.14, 0.14), (0.42, 0.1, 0, 0)])
    folded_wings(m, "ww_white", 0.11, [(-0.6, 0.27, 0, 0), (-0.3, 0.24, 0.075, 0.13), (0.05, 0.2, 0.09, 0.13), (0.24, 0.16, 0, 0)])
    h = m.child("head", (0.0, 0.1, 0.3))
    loft(h, "ww_white", [(-0.06, -0.05, 0.09, 0.09), (0.07, 0.06, 0.07, 0.075), (0.08, 0.2, 0.048, 0.05), (0.0, 0.34, 0.038, 0.04),
                         (0.0, 0.48, 0.034, 0.036), (0.07, 0.56, 0.03, 0.034)], 6, bend=True)
    loft(h, ["ww_white", "ww_white", "ww_black", "ww_orange"],
         [(0.02, 0.55, 0, 0), (0.07, 0.565, 0.04, 0.046), (0.13, 0.55, 0.034, 0.038), (0.15, 0.54, 0.024, 0.028),
          (0.24, 0.5, 0.018, 0.008)], 6)
    bumps(h, "ww_black", 0.0, 0.565, 0.15, 0.012, 0.025)


@wild("animal-grey-heron", "Grey heron",
      "A grey heron standing in the shallows on long thin legs, its neck in an S, with a dagger of a bill and a black crest, 1 m tall.",
      ["fresh-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna"], ["river", "lake", "marsh", "shore"],
      (1, 2), 0.3, regions=["europe", "africa", "middle-east", "south-asia", "south-east-asia", "east-asia"])
def grey_heron(m):
    grey = ("ww_heron_grey", "ww_heron_grey", "ww_heron_pale")
    loft(m, ["ww_black", grey, grey, grey, grey],
         [(-0.34, 0.33, 0, 0), (-0.22, 0.375, 0.045, 0.04), (-0.08, 0.43, 0.08, 0.085), (0.06, 0.47, 0.08, 0.09),
          (0.15, 0.51, 0.045, 0.055), (0.18, 0.53, 0, 0)], 8)
    for side, s in SIDES:
        c = limb(m, "leg-" + side, s, (0.035, 0.4, -0.01), ["ww_heron_pale", "ww_heron_leg", "ww_heron_leg"],
                 [(0.0, 0.0, 0.03, 0.035), (0.01, -0.13, 0.012, 0.012), (-0.03, -0.3, 0.012, 0.012), (0.0, -0.545, 0.009, 0.009)], 4)
        fin(c, "ww_heron_leg", (-0.012, -0.545, -0.03), (0.012, -0.545, -0.03), (-0.04, -0.548, 0.075), (0.04, -0.548, 0.075), t=0.012)
    h = m.child("head", (0.0, 0.51, 0.13))
    loft(h, "ww_heron_pale", [(-0.02, -0.03, 0.045, 0.05), (0.08, 0.03, 0.034, 0.042), (0.085, 0.13, 0.024, 0.028),
                              (0.03, 0.22, 0.022, 0.024), (0.03, 0.3, 0.02, 0.022), (0.075, 0.345, 0.02, 0.024)], 6, bend=True)
    loft(h, ["ww_white", ("ww_black", "ww_white", "ww_white"), "ww_yellow"],
         [(0.03, 0.34, 0, 0), (0.08, 0.35, 0.027, 0.03), (0.14, 0.345, 0.015, 0.018), (0.29, 0.33, 0, 0)], 6)
    fin(h, "ww_black", (0.0, 0.375, 0.09), (0.0, 0.345, 0.06), (0.0, 0.335, -0.07), t=0.02)


def otter(m, swim):
    y = -0.055 if swim else 0.17
    skin = ("ww_otter", "ww_otter", "ww_otter_pale")
    loft(m, skin, [(-0.33, y - 0.01, 0.045, 0.045), (-0.22, y, 0.078, 0.078), (-0.02, y + 0.005, 0.068, 0.07),
                   (0.16, y, 0.072, 0.068), (0.28, y + 0.015, 0.05, 0.05), (0.33, y + 0.03, 0, 0)], 6)
    t = m.child("tail", (0.0, y - 0.01, -0.33))
    drop = 0.0 if swim else -0.09
    loft(t, "ww_otter", [(0.03, 0.0, 0.03, 0.03), (0.0, 0.0, 0.043, 0.043), (-0.2, drop, 0.026, 0.022), (-0.42, drop * 1.15, 0, 0)], 6, caps=ROOT)
    h = m.child("head", (0.0, y + 0.02, 0.26))
    up = 0.045 if swim else 0.03
    loft(h, [skin, skin, skin, "ww_seal_spot"],
         [(0.0, 0.0, 0.048, 0.048), (0.09, up, 0.055, 0.045), (0.145, up, 0.048, 0.038), (0.185, up - 0.005, 0.028, 0.022),
          (0.195, up, 0.01, 0.01)], 6, caps=ROOT)
    studs(h, "ww_eye", 0.036, up + 0.02, 0.148, 0.008, 0.006)
    bumps(h, "ww_otter", 0.042, up + 0.028, 0.085, 0.012, 0.022)
    if swim:
        front = [(0.0, 0.02, 0.022, 0.024), (-0.03, -0.06, 0.016, 0.018), (-0.06, -0.1, 0.026, 0.008)]
        hind = [(0.0, 0.02, 0.026, 0.03), (-0.05, -0.06, 0.016, 0.018), (-0.11, -0.09, 0.034, 0.008)]
        legs(m, (0.045, y - 0.03, 0.17), (0.05, y - 0.03, -0.22), "ww_otter", front, hind, bend=True)
    else:
        front = [(0.0, 0.03, 0.025, 0.03), (0.0, -0.09, 0.02, 0.02), (0.02, -0.135, 0.028, 0.03)]
        hind = [(0.0, 0.03, 0.028, 0.042), (-0.02, -0.09, 0.02, 0.02), (0.01, -0.135, 0.03, 0.034)]
        legs(m, (0.048, 0.15, 0.17), (0.05, 0.15, -0.22), "ww_otter", front, hind)


OTTER_LANDS = ["europe", "north-america", "latin-america", "africa", "middle-east", "south-asia", "south-east-asia", "east-asia"]


@wild("animal-otter", "Otter",
      "A river otter on the bank: a long, low brown body with a pale throat, a flat head, short legs and a thick tail, 1.2 m long.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical"], ["river", "lake", "marsh"], (1, 3), 0.8,
      regions=OTTER_LANDS)
def otter_bank(m):
    otter(m, False)


@wild("animal-otter-swimming", "Otter, swimming",
      "A river otter swimming at the surface, its head up and its thick tail trailing, 1.2 m long.",
      ["fresh-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical"], ["river", "lake", "marsh"], (1, 3), 1.2,
      regions=OTTER_LANDS, pose_of="animal-otter")
def otter_swimming(m):
    otter(m, True)


def beaver(m, swim):
    y = -0.1 if swim else 0.21
    flat = 0.75 if swim else 1.0
    loft(m, "ww_beaver", [(-0.36, y - 0.04, 0.07, 0.07), (-0.24, y, 0.15, 0.155 * flat), (-0.04, y + 0.01, 0.165, 0.18 * flat),
                          (0.16, y - 0.01, 0.125, 0.14 * flat), (0.28, y, 0.085, 0.09), (0.33, y, 0, 0)])
    t = m.child("fluke" if swim else "tail", (0.0, y - 0.05, -0.35))
    low = 0.0 if swim else -0.11
    loft(t, ["ww_beaver", "ww_beaver", "ww_beaver_tail", "ww_beaver_tail", "ww_beaver_tail"],
         [(0.05, 0.0, 0.05, 0.05), (0.0, 0.0, 0.065, 0.055), (-0.07, low * 0.6, 0.045, 0.028), (-0.14, low, 0.07, 0.016),
          (-0.28, low - 0.02, 0.075, 0.012), (-0.36, low - 0.025, 0.035, 0.008)], 4, caps=ROOT)
    h = m.child("head", (0.0, y + 0.02, 0.24))
    up = 0.035 if swim else 0.02
    loft(h, ["ww_beaver", "ww_beaver", "ww_beaver", "ww_beaver_tail"],
         [(0.0, 0.0, 0.085, 0.09), (0.09, up, 0.085, 0.085), (0.17, up - 0.005, 0.062, 0.06), (0.21, up - 0.01, 0.04, 0.042),
          (0.22, up, 0.018, 0.015)], 6, caps=ROOT)
    fin(h, "ww_orange", (0.015, up - 0.035, 0.205), (-0.015, up - 0.035, 0.205), (0.012, up - 0.075, 0.213), (-0.012, up - 0.075, 0.213),
        t=0.012, t1=0.006)
    studs(h, "ww_eye", 0.062, up + 0.028, 0.14, 0.009, 0.01)
    bumps(h, "ww_beaver_tail", 0.055, up + 0.05, 0.07, 0.022, 0.03)
    if swim:
        front = [(0.0, 0.03, 0.03, 0.03), (-0.02, -0.07, 0.022, 0.012)]
        hind = [(0.0, 0.03, 0.04, 0.05), (-0.05, -0.07, 0.025, 0.025), (-0.14, -0.1, 0.05, 0.008)]
        legs(m, (0.07, y - 0.07, 0.17), (0.09, y - 0.07, -0.2), "ww_beaver_tail", front, hind, bend=True)
    else:
        front = [(0.0, 0.04, 0.035, 0.04), (0.01, -0.12, 0.028, 0.035)]
        hind = [(0.0, 0.04, 0.045, 0.07), (0.0, -0.08, 0.035, 0.035), (0.04, -0.12, 0.045, 0.06)]
        legs(m, (0.08, 0.13, 0.17), (0.1, 0.13, -0.18), "ww_beaver", front, hind)


@wild("animal-beaver", "Beaver",
      "A beaver on the bank: a heavy, round-backed brown rodent with orange front teeth and a flat, dark, scaly tail, 1.2 m long.",
      ["land"], ["boreal", "temperate"], ["river", "lake", "marsh"], (1, 3), 0.4, regions=["europe", "north-america"])
def beaver_bank(m):
    beaver(m, False)


@wild("animal-beaver-swimming", "Beaver, swimming",
      "A beaver swimming with its head and back above the water and its flat tail behind, 1.2 m long.",
      ["fresh-water"], ["boreal", "temperate"], ["river", "lake", "marsh"], (1, 3), 0.8, regions=["europe", "north-america"],
      pose_of="animal-beaver")
def beaver_swimming(m):
    beaver(m, True)


@wild("animal-carp", "Carp",
      "A common carp: a deep, golden-brown fish with a long fin on its back, 0.65 m long.",
      ["fresh-water"], ["temperate", "mediterranean", "subtropical", "tropical"], ["river", "lake", "city"], (1, 6), 0.4)
def carp(m):
    fish(m, ("ww_carp_back", "ww_carp", "ww_carp_belly"), "ww_carp_fin", 0.65, 0.105, 0.062, -0.17,
         girth=((0.0, 0.0), (0.05, 0.4), (0.18, 0.8), (0.36, 1.0), (0.58, 0.8), (0.75, 0.46)), stalk=0.36, span=0.13, fork=0.05)
    fin(m, "ww_carp_fin", (0.0, -0.075, 0.1), (0.0, -0.105, -0.12), (0.0, -0.02, 0.06), (0.0, -0.055, -0.13), t=0.012)
    fin(m, "ww_carp_fin", (0.0, -0.24, -0.08), (0.0, -0.22, -0.14), (0.0, -0.29, -0.13), t=0.012)
    fins(m, "ww_carp_fin", (0.035, -0.23, 0.17), (0.035, -0.235, 0.11), (0.1, -0.27, 0.1), t=0.012)
    fins(m, "ww_carp_fin", (0.025, -0.255, 0.02), (0.025, -0.25, -0.03), (0.06, -0.3, -0.05), t=0.012)
    studs(m, "ww_eye", 0.036, -0.15, 0.235, 0.01, 0.008)


@wild("animal-river-fish-school", "School of small river fish",
      "Eight roach swimming together: small silver fish with dark green backs and red fins, 0.2 m long each, 1 m across.",
      ["fresh-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna"], ["river", "lake", "marsh", "city"],
      (1, 4), 0.4)
def river_fish_school(m):
    for x, y, z, k in ((0.0, -0.09, 0.42, 1.0), (0.2, -0.13, 0.22, 0.95), (-0.19, -0.11, 0.25, 1.05), (0.03, -0.2, 0.08, 1.0),
                       (0.38, -0.17, -0.02, 0.9), (-0.36, -0.16, -0.05, 0.95), (0.17, -0.1, -0.2, 1.05), (-0.14, -0.14, -0.28, 0.9)):
        little_fish(m, ("ww_fish_green", "ww_silver", "ww_silver_belly"), "ww_fish_red", x, y, z, 0.2 * k, 0.034 * k, 0.017 * k)


@wild("animal-salmon", "Salmon",
      "An Atlantic salmon: a slender silver fish with a blue-grey back, which lives in the sea and climbs rivers to spawn, 0.9 m long.",
      ["fresh-water", "salt-water"], ["boreal", "temperate"], ["river", "sea"], (2, 10), 0.9,
      regions=["europe", "north-america", "latin-america", "east-asia", "oceania"])
def salmon(m):
    fish(m, ("ww_salmon_back", "ww_silver", "ww_silver_belly"), "ww_salmon_back", 0.9, 0.1, 0.06, -0.16, stalk=0.32, span=0.1, fork=0.035)
    fin(m, "ww_salmon_back", (0.0, -0.07, 0.07), (0.0, -0.075, -0.04), (0.0, -0.005, 0.02), (0.0, -0.03, -0.05), t=0.012)
    fin(m, "ww_salmon_back", (0.0, -0.105, -0.17), (0.0, -0.12, -0.21), (0.0, -0.075, -0.225), t=0.01)
    fin(m, "ww_salmon_back", (0.0, -0.23, -0.12), (0.0, -0.215, -0.19), (0.0, -0.275, -0.19), t=0.012)
    fins(m, "ww_salmon_back", (0.03, -0.215, 0.26), (0.03, -0.22, 0.21), (0.085, -0.255, 0.17), t=0.012)
    fins(m, "ww_salmon_back", (0.025, -0.24, -0.01), (0.025, -0.235, -0.05), (0.06, -0.28, -0.08), t=0.012)
    studs(m, "ww_eye", 0.031, -0.145, 0.375, 0.01, 0.008)


# ---- salt water, everywhere --------------------------------------------------------------------------------------------

@wild("animal-dolphin", "Bottlenose dolphin",
      "A bottlenose dolphin at the surface: grey with a pale belly, a short beak and a curved fin on its back, 3 m long.",
      ["salt-water"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea", "shore"], (3, 15), 2.0)
def dolphin(m):
    skin = ("ww_dolphin_back", "ww_dolphin", "ww_dolphin_belly")
    loft(m, skin, [(-0.62, -0.17, 0.12, 0.15), (-0.2, -0.16, 0.22, 0.23), (0.3, -0.16, 0.26, 0.265), (0.8, -0.17, 0.215, 0.22),
                   (1.08, -0.19, 0.135, 0.145), (1.18, -0.225, 0.075, 0.07), (1.4, -0.24, 0.04, 0.035), (1.45, -0.24, 0, 0)])
    fin(m, "ww_dolphin_back", (0.0, 0.06, 0.3), (0.0, 0.04, -0.12), (0.0, 0.34, -0.2), (0.0, 0.315, -0.25), t=0.06)
    tail_stock(m, skin, (-0.17, -0.62), (0.12, 0.15), (-0.62, 0.02, 0.035, 0.05), 0.75, 0.26, "ww_dolphin_back")
    flippers(m, "ww_dolphin_back", (0.17, -0.29, 0.68), 0.05, 0.1, -0.1, (0.3, -0.16, -0.24), (0.26, -0.15, -0.3), 0.045)
    studs(m, "ww_eye", 0.123, -0.2, 1.04, 0.018, 0.022)


@wild("animal-orca", "Orca",
      "A male orca at the surface: black with a white belly and eye patch, a grey saddle and a tall upright fin, 7 m long.",
      ["salt-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical"], ["sea"], (2, 8), 2.0)
def orca(m):
    skin = ("ww_black", "ww_black", "ww_white")
    loft(m, [skin, ("ww_saddle", "ww_black", "ww_white"), skin, skin, skin, skin],
         [(-1.6, -0.45, 0.36, 0.42), (-0.7, -0.42, 0.62, 0.7), (0.1, -0.4, 0.8, 0.86), (1.4, -0.42, 0.78, 0.82), (2.4, -0.46, 0.56, 0.58),
          (3.05, -0.5, 0.32, 0.32), (3.3, -0.52, 0, 0)])
    fin(m, "ww_black", (0.0, 0.36, 0.75), (0.0, 0.32, -0.3), (0.0, 2.05, -0.22), (0.0, 1.98, -0.4), t=0.2)
    tail_stock(m, ("ww_black", "ww_black", "ww_black"), (-0.45, -1.6), (0.36, 0.42), (-1.45, 0.05, 0.1, 0.15), 2.1, 0.7,
               ("ww_black", "ww_white"))
    flippers(m, "ww_black", (0.55, -0.85, 1.65), 0.15, 0.3, -0.35, (1.15, -0.55, -0.2), (0.85, -0.45, -0.8), 0.14)
    studs(m, "ww_white", 0.53, -0.27, 2.28, 0.13, 0.13, 0.36)
    studs(m, "ww_white", 0.6, -0.68, -0.35, 0.2, 0.12, 0.75)


@wild("animal-humpback-whale", "Humpback whale",
      "A humpback whale at the surface: nearly black, with a pale grooved throat and flippers a third as long as itself, 14 m long.",
      ["salt-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea"], (1, 3), 1.5)
def humpback_whale(m):
    plain = "ww_humpback"
    throat = ("ww_humpback", "ww_humpback", "ww_humpback", "ww_humpback_throat", "ww_humpback_throat")
    loft(m, [plain, plain, throat, throat, throat, throat, throat],
         [(-2.8, -0.75, 0.65, 0.75), (-1.3, -0.8, 1.15, 1.2), (0.4, -0.88, 1.45, 1.42), (2.4, -0.95, 1.5, 1.42), (4.2, -0.95, 1.28, 1.1),
          (5.9, -0.9, 0.9, 0.72), (6.9, -0.82, 0.45, 0.34), (7.15, -0.78, 0, 0)])
    fin(m, plain, (0.0, 0.3, -0.5), (0.0, 0.0, -1.7), (0.0, 0.66, -1.35), (0.0, 0.6, -1.55), t=0.3)
    tail_stock(m, plain, (-0.75, -2.8), (0.65, 0.75), (-3.1, 0.15, 0.16, 0.26), 4.5, 1.35, ("ww_humpback", "ww_white"), sweep=0.45)
    for side, s in SIDES:
        c = m.child("flipper-" + side, (s * 1.25, -1.45, 3.1))
        q = flip(s, (-0.3, 0.0, 0.5), (-0.3, 0.0, -0.55), (2.1, -0.5, 0.05), (2.0, -0.5, -0.85))
        fin(c, ("ww_humpback", "ww_white"), q[0], q[1], q[2], q[3], t=0.3, t1=0.2)
        q = flip(s, (2.02, -0.48, 0.08), (1.94, -0.48, -0.86), (4.0, -0.85, -1.25), (3.75, -0.82, -1.6))
        fin(c, ("ww_humpback", "ww_white"), q[0], q[1], q[2], q[3], t=0.2)
    bumps(m, plain, 0.0, -0.32, 6.2, 0.12, 0.2)
    bumps(m, plain, 0.3, -0.16, 5.4, 0.12, 0.2)
    bumps(m, plain, 0.0, 0.12, 4.0, 0.25, 0.22)
    studs(m, "ww_eye", 1.02, -0.95, 4.95, 0.08, 0.16)


@wild("animal-sperm-whale", "Sperm whale",
      "A sperm whale at the surface: grey-brown, with a huge square head, a thin lower jaw and a low hump far back, 16 m long.",
      ["salt-water"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea"], (1, 6), 1.4)
def sperm_whale(m):
    skin = ("ww_sperm", "ww_sperm", "ww_sperm_dark")
    loft(m, skin, [(-3.4, -0.75, 0.7, 0.8), (-1.6, -0.8, 1.2, 1.25), (0.8, -0.85, 1.45, 1.45), (2.8, -0.75, 1.25, 1.3),
                   (3.6, -0.6, 1.12, 1.18), (7.4, -0.55, 0.98, 1.12), (7.95, -0.5, 0.72, 0.85)])
    loft(m, "ww_sperm_jaw", [(2.9, -1.68, 0.36, 0.25), (4.2, -1.72, 0.3, 0.24), (6.7, -1.68, 0.17, 0.19), (6.98, -1.62, 0, 0)], 6)
    fin(m, "ww_sperm", (0.0, 0.3, -1.0), (0.0, -0.05, -2.9), (0.0, 0.8, -2.0), (0.0, 0.72, -2.25), t=0.7)
    tail_stock(m, skin, (-0.75, -3.4), (0.7, 0.8), (-3.5, 0.15, 0.18, 0.28), 4.2, 1.5, "ww_sperm_dark", sweep=0.4, notch=0.15)
    flippers(m, "ww_sperm_dark", (1.15, -1.6, 2.1), 0.25, 0.45, -0.45, (1.35, -0.6, -0.45), (1.1, -0.55, -0.95), 0.25)
    studs(m, "ww_eye", 1.13, -1.15, 3.35, 0.08, 0.12)


def seal_flippers(c, z, y, up):
    """A true seal's hind flippers, spread behind its short tail."""
    fins(c, "ww_seal_spot", (0.01, y, z + 0.06), (0.05, y, z + 0.06), (0.02, y + up, z - 0.24), (0.14, y + up, z - 0.22), t=0.035)


@wild("animal-harbour-seal", "Harbour seal",
      "A harbour seal lying on the shore, its head and hind flippers held up: spotted grey with a pale belly, 1.7 m long.",
      ["land"], ["boreal", "temperate"], ["shore", "rock"], (3, 20), 0.2, regions=["europe", "north-america", "east-asia"])
def harbour_seal(m):
    skin = ("ww_seal", "ww_seal", "ww_seal_belly")
    loft(m, skin, [(-0.55, 0.16, 0.1, 0.1), (-0.32, 0.18, 0.18, 0.165), (0.0, 0.2, 0.235, 0.2), (0.3, 0.215, 0.215, 0.2), (0.5, 0.27, 0.14, 0.16),
                   (0.6, 0.32, 0, 0)])
    t = m.child("fluke", (0.0, 0.16, -0.55))
    loft(t, "ww_seal", [(0.05, 0.0, 0.06, 0.06), (0.0, 0.0, 0.097, 0.097), (-0.13, 0.04, 0.06, 0.05), (-0.2, 0.07, 0, 0)], 6)
    seal_flippers(t, -0.12, 0.045, 0.13)
    h = m.child("head", (0.0, 0.29, 0.45))
    seal_head(h, 0.12)
    fins(m, "ww_seal_spot", (0.17, 0.16, 0.34), (0.17, 0.14, 0.2), (0.33, 0.015, 0.24), (0.3, 0.015, 0.12), t=0.035)
    seal_spots(m, 0.2, 1.09)


@wild("animal-harbour-seal-swimming", "Harbour seal, swimming",
      "A harbour seal swimming with its head above the water, driving itself with its hind flippers, 1.7 m long.",
      ["salt-water"], ["boreal", "temperate"], ["shore", "sea"], (1, 3), 1.2, regions=["europe", "north-america", "east-asia"],
      pose_of="animal-harbour-seal")
def harbour_seal_swimming(m):
    skin = ("ww_seal", "ww_seal", "ww_seal_belly")
    loft(m, skin, [(-0.55, -0.17, 0.095, 0.095), (-0.3, -0.17, 0.175, 0.17), (0.05, -0.17, 0.215, 0.205), (0.35, -0.15, 0.19, 0.185),
                   (0.53, -0.11, 0.13, 0.14), (0.62, -0.08, 0, 0)])
    t = m.child("fluke", (0.0, -0.17, -0.55))
    loft(t, "ww_seal", [(0.05, 0.0, 0.06, 0.06), (0.0, 0.0, 0.092, 0.092), (-0.14, 0.0, 0.055, 0.05), (-0.22, 0.0, 0, 0)], 6)
    seal_flippers(t, -0.13, 0.0, 0.0)
    h = m.child("head", (0.0, -0.09, 0.47))
    seal_head(h, 0.11)
    for side, s in SIDES:
        c = m.child("flipper-" + side, (s * 0.16, -0.24, 0.28))
        q = flip(s, (-0.03, 0.0, 0.06), (-0.03, 0.0, -0.06), (0.16, -0.06, -0.08), (0.12, -0.06, -0.16))
        fin(c, "ww_seal_spot", q[0], q[1], q[2], q[3], t=0.035)
    seal_spots(m, -0.17, 1.0)


def seal_head(h, up):
    """A round head on a short neck, with a blunt dog's muzzle."""
    skin = ("ww_seal", "ww_seal", "ww_seal_belly")
    loft(h, [skin, skin, skin, "ww_seal_belly", "ww_eye"],
         [(0.0, 0.0, 0.14, 0.145), (0.1, up * 0.6, 0.12, 0.125), (0.19, up, 0.1, 0.095), (0.26, up, 0.055, 0.055),
          (0.295, up - 0.01, 0.045, 0.036), (0.3, up + 0.01, 0.014, 0.012)], 8, caps=ROOT)
    studs(h, "ww_eye", 0.066, up + 0.032, 0.225, 0.016, 0.018)


def seal_spots(m, y, wide):
    for x, dy, z, r in ((0.194, 0.02, 0.0, 0.04), (0.19, -0.01, 0.2, 0.034), (0.172, 0.015, -0.18, 0.036)):
        studs(m, "ww_seal_spot", x * wide, y + dy, z, r, 0.02, r * 1.4)


@wild("animal-sea-turtle", "Sea turtle",
      "A green sea turtle at the surface: a smooth oval shell and long front flippers with which it flies through the water, 1.3 m long.",
      ["salt-water"], ["mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea", "shore"], (1, 3), 0.6)
def sea_turtle(m):
    shell = ("ww_turtle_rim", "ww_turtle_shell", "ww_turtle_rim", "ww_turtle_belly", "ww_turtle_belly")
    loft(m, shell, [(-0.52, -0.12, 0, 0), (-0.4, -0.115, 0.17, 0.06), (-0.12, -0.11, 0.36, 0.125), (0.18, -0.11, 0.4, 0.135),
                    (0.38, -0.115, 0.28, 0.095), (0.47, -0.12, 0.13, 0.06)])
    h = m.child("head", (0.0, -0.11, 0.42))
    skin = ("ww_turtle_skin", "ww_turtle_skin", "ww_turtle_belly")
    loft(h, skin, [(-0.05, 0.0, 0.06, 0.05), (0.1, 0.02, 0.06, 0.05), (0.17, 0.035, 0.075, 0.066), (0.25, 0.03, 0.055, 0.05), (0.31, 0.01, 0, 0)], 6)
    studs(h, "ww_eye", 0.057, 0.045, 0.225, 0.014, 0.012)
    for side, s in SIDES:
        c = m.child("flipper-" + side, (s * 0.24, -0.15, 0.3))
        q = flip(s, (-0.05, 0.0, 0.08), (-0.02, 0.0, -0.1), (0.3, -0.01, 0.1), (0.24, -0.01, -0.1))
        fin(c, "ww_turtle_skin", q[0], q[1], q[2], q[3], t=0.055, t1=0.035)
        q = flip(s, (0.29, -0.01, 0.1), (0.23, -0.01, -0.1), (0.58, -0.03, -0.18), (0.52, -0.03, -0.26))
        fin(c, "ww_turtle_skin", q[0], q[1], q[2], q[3], t=0.033)
        c = m.child("leg-" + side, (s * 0.17, -0.14, -0.33))
        q = flip(s, (0.07, 0.0, 0.03), (-0.05, 0.0, 0.0), (0.17, -0.02, -0.24), (0.06, -0.02, -0.28))
        fin(c, "ww_turtle_skin", q[0], q[1], q[2], q[3], t=0.045)


@wild("animal-shark", "Shark",
      "A great white shark cruising just under the surface, its back fin cutting the water: grey above and white below, 4.4 m long.",
      ["salt-water"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea"], (1, 1), 1.0)
def shark(m):
    y = -0.5
    skin = ("ww_shark", "ww_shark", "ww_white")
    loft(m, skin, [(-1.0, y, 0.2, 0.22), (-0.3, y, 0.35, 0.37), (0.5, y, 0.44, 0.46), (1.2, y, 0.39, 0.4), (1.75, y + 0.02, 0.26, 0.25),
                   (2.2, y + 0.04, 0, 0)])
    fin(m, "ww_shark", (0.0, y + 0.42, 0.75), (0.0, y + 0.36, 0.05), (0.0, y + 0.95, 0.08), (0.0, y + 0.9, -0.05), t=0.09)
    fin(m, "ww_shark", (0.0, y + 0.24, -0.75), (0.0, y + 0.2, -0.95), (0.0, y + 0.34, -0.99), t=0.04)
    fin(m, "ww_shark", (0.0, y - 0.24, -0.78), (0.0, y - 0.2, -0.95), (0.0, y - 0.35, -1.02), t=0.04)
    fins(m, ("ww_shark", "ww_white"), (0.3, y - 0.22, 1.05), (0.3, y - 0.22, 0.6), (1.1, y - 0.45, 0.35), (1.03, y - 0.44, 0.22), t=0.08)
    fins(m, ("ww_shark", "ww_white"), (0.12, y - 0.3, -0.35), (0.1, y - 0.26, -0.6), (0.28, y - 0.38, -0.68), t=0.05)
    c = m.child("tail-fin", (0.0, y, -1.0))
    loft(c, skin, [(0.12, 0.0, 0.12, 0.13), (0.0, 0.0, 0.194, 0.213), (-0.65, 0.02, 0.09, 0.08), (-0.85, 0.05, 0, 0)], 8)
    caudal(c, "ww_shark", -0.6, 0.08, 0.6, 0.52, 0.22, 0.07, low=0.75)
    studs(m, "ww_eye", 0.232, y + 0.08, 1.78, 0.03, 0.03)
    for z in (1.16, 1.24, 1.32):
        studs(m, "ww_shark_dark", 0.36 - (z - 1.16) * 0.18, y - 0.02, z, 0.13, 0.035, 0.02)


@wild("animal-manta-ray", "Manta ray",
      "A manta ray gliding under the surface on wide pointed wings: black above and white below, with two lobes at its mouth, 4.6 m across.",
      ["salt-water"], ["subtropical", "tropical", "savanna", "desert"], ["sea"], (1, 5), 1.2)
def manta_ray(m):
    y = -0.35
    both = ("ww_manta", "ww_white")
    loft(m, ("ww_manta", "ww_manta", "ww_white"),
         [(-1.0, y, 0.06, 0.05), (-0.6, y, 0.34, 0.12), (0.0, y, 0.56, 0.2), (0.6, y, 0.52, 0.2), (0.95, y, 0.42, 0.13)])
    fins(m, "ww_manta", (0.26, y, 0.85), (0.42, y, 0.85), (0.24, y - 0.05, 1.3), (0.34, y - 0.05, 1.28), t=0.07)
    fin(m, "ww_manta", (0.0, y + 0.06, -0.62), (0.0, y + 0.02, -0.88), (0.0, y + 0.18, -0.98), t=0.05)
    t = m.child("tail", (0.0, y, -0.96))
    loft(t, "ww_manta", [(0.04, 0.0, 0.035, 0.03), (-1.2, 0.0, 0, 0)], 4)
    studs(m, "ww_eye", 0.42, y + 0.01, 0.84, 0.03, 0.05)
    for side, s in SIDES:
        w = m.child("wing-" + side, (s * 0.42, y, 0.0))
        q = flip(s, (-0.1, 0.0, 0.78), (-0.1, 0.0, -0.72), (0.88, 0.0, 0.38), (0.88, 0.0, -0.5))
        fin(w, both, q[0], q[1], q[2], q[3], t=0.17, t1=0.09)
        c = w.child("wingtip-" + side, (s * 0.86, 0.0, 0.0))
        q = flip(s, (0.0, 0.0, 0.385), (0.0, 0.0, -0.5), (1.02, 0.0, -0.42), (0.95, 0.0, -0.55))
        fin(c, both, q[0], q[1], q[2], q[3], t=0.085)


@wild("animal-tuna", "Tuna",
      "A bluefin tuna: a heavy, spindle-shaped fish, dark blue above and silver below, with yellow finlets and a sickle tail, 2.2 m long.",
      ["salt-water"], ["temperate", "mediterranean", "subtropical", "tropical"], ["sea"], (3, 20), 2.0)
def tuna(m):
    y = -0.36
    c = fish(m, ("ww_sea_blue", "ww_silver", "ww_silver_belly"), "ww_sea_blue", 2.2, 0.29, 0.21, y,
             girth=((0.0, 0.0), (0.07, 0.42), (0.2, 0.83), (0.38, 1.0), (0.58, 0.75), (0.74, 0.38)), stalk=0.09, span=0.16, fork=0.03)
    fin(m, "ww_sea_blue", (0.0, y + 0.26, 0.4), (0.0, y + 0.26, 0.05), (0.0, y + 0.42, 0.28), t=0.03)
    fin(m, "ww_yellow", (0.0, y + 0.26, -0.03), (0.0, y + 0.2, -0.2), (0.0, y + 0.46, -0.28), t=0.03)
    fin(m, "ww_yellow", (0.0, y - 0.24, -0.08), (0.0, y - 0.18, -0.24), (0.0, y - 0.42, -0.32), t=0.03)
    fins(m, "ww_sea_blue", (0.18, y + 0.01, 0.55), (0.18, y - 0.05, 0.48), (0.26, y - 0.06, 0.05), t=0.025)
    for z, h in ((-0.33, 0.14), (-0.44, 0.115)):
        for up in (1, -1):
            fin(m, "ww_yellow", (0.0, y + up * (h - 0.02), z), (0.0, y + up * (h - 0.04), z - 0.05), (0.0, y + up * (h + 0.05), z - 0.08), t=0.02)
    for z, h in ((-0.06, 0.085), (-0.17, 0.06)):
        for up in (1, -1):
            fin(c, "ww_yellow", (0.0, up * (h - 0.02), z), (0.0, up * (h - 0.035), z - 0.05), (0.0, up * (h + 0.045), z - 0.08), t=0.02)
    studs(m, "ww_eye", 0.095, y + 0.03, 0.93, 0.03, 0.025)


@wild("animal-sardine-school", "School of sardines",
      "Nine sardines swimming together: slim silver fish with blue-green backs, 0.2 m long each, 1.2 m across.",
      ["salt-water"], ["temperate", "mediterranean", "subtropical", "tropical", "desert"], ["sea", "shore"], (3, 12), 0.7)
def sardine_school(m):
    for x, y, z, k in ((0.05, -0.12, 0.5, 1.0), (0.25, -0.18, 0.33, 0.95), (-0.2, -0.15, 0.3, 1.05), (0.02, -0.26, 0.17, 1.0),
                       (0.45, -0.22, 0.03, 0.95), (-0.45, -0.2, 0.0, 1.0), (0.2, -0.14, -0.12, 1.05), (-0.17, -0.25, -0.2, 0.95),
                       (0.05, -0.18, -0.42, 1.0)):
        little_fish(m, ("ww_sea_blue", "ww_silver", "ww_silver_belly"), "ww_salmon_back", x, y, z, 0.2 * k, 0.022 * k, 0.014 * k)


@wild("animal-jellyfish", "Jellyfish",
      "A compass jellyfish drifting under the surface: a pale bell with brown rays, four frilled arms and thin trailing tentacles, 0.35 m wide.",
      ["salt-water"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["sea", "shore"], (3, 25), 0.1)
def jellyfish(m):
    y, seg = -0.25, 8
    rings = ((0.0, 0.165), (0.06, 0.175), (0.13, 0.12), (0.165, 0.0))
    for i in range(len(rings) - 1):
        (h0, r0), (h1, r1) = rings[i], rings[i + 1]
        for k in range(seg):
            a, b = 2 * math.pi * (k + 0.5) / seg, 2 * math.pi * (k + 1.5) / seg
            p = [(r0 * math.cos(a), y + h0, r0 * math.sin(a)), (r0 * math.cos(b), y + h0, r0 * math.sin(b))]
            p += [(r1 * math.cos(b), y + h1, r1 * math.sin(b)), (r1 * math.cos(a), y + h1, r1 * math.sin(a))] if r1 else [(0.0, y + h1, 0.0)]
            m.face("ww_jelly_band" if i and k % 2 else "ww_jelly", p, (0.0, y + 0.05, 0.0))
    m.face("ww_jelly_band", [(0.165 * math.cos(2 * math.pi * (k + 0.5) / seg), y, 0.165 * math.sin(2 * math.pi * (k + 0.5) / seg)) for k in range(seg)],
           (0.0, y + 0.05, 0.0))
    c = m.child("fluke", (0.0, y + 0.03, 0.0))
    for sx, sz in ((1, 1), (-1, 1), (-1, -1), (1, -1)):
        fin(c, "ww_jelly_arm", (sx * 0.01, 0.0, sz * 0.01), (sx * 0.075, 0.0, sz * 0.075), (sx * 0.05, -0.55, sz * 0.05), t=0.03)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        x, z = 0.14 * math.cos(a), 0.14 * math.sin(a)
        c.tube("ww_jelly_band", (x, 0.0, z), (x * 1.1, -0.85 if k % 2 else -0.7, z * 1.1), 0.009, 0.0, 3)


# ---- fresh water, by region --------------------------------------------------------------------------------------------

def crocodile(m, skin, back, k, snout):
    """A crocodile floating with its back, brows and nostrils at the surface; k scales it, snout: the head's rings."""
    def z(rings):
        return [tuple(v * k for v in r) for r in rings]
    y = -0.14 * k
    loft(m, skin, z([(-0.55, -0.14, 0.22, 0.17), (-0.2, -0.15, 0.36, 0.21), (0.35, -0.15, 0.4, 0.22), (0.85, -0.14, 0.28, 0.18),
                     (1.1, -0.12, 0.2, 0.15)] + snout), 6)
    for _, s in SIDES:                                              # two keels of scutes along the back
        fin(m, back, (s * 0.12 * k, y + 0.16 * k, 0.75 * k), (s * 0.1 * k, y + 0.12 * k, -0.5 * k), (s * 0.12 * k, y + 0.24 * k, 0.55 * k),
            (s * 0.1 * k, y + 0.21 * k, -0.45 * k), t=0.07 * k)
    bumps(m, back, 0.1 * k, y + 0.1 * k, 1.3 * k, 0.045 * k, 0.09 * k)
    tail = m.child("tail-fin", (0.0, y, -0.55 * k))
    loft(tail, skin, z([(0.1, 0.0, 0.13, 0.1), (0.0, 0.0, 0.213, 0.165), (-0.75, 0.0, 0.1, 0.12), (-1.75, 0.02, 0, 0)]), 6, caps=ROOT)
    fin(tail, back, (0.0, 0.1 * k, -0.35 * k), (0.0, 0.03 * k, -1.7 * k), (0.0, 0.22 * k, -0.75 * k), (0.0, 0.07 * k, -1.73 * k), t=0.05 * k)
    for name, x, at in (("arm-", 0.3, 0.72), ("leg-", 0.27, -0.3)):
        for side, s in SIDES:
            c = m.child(name + side, (s * x * k, y - 0.06 * k, at * k))
            big = 1.0 if name == "arm-" else 1.25
            foot = (s * 0.24 * k * big, -0.2 * k * big, -0.04 * k)
            c.tube(back, (-s * 0.06 * k, 0.03 * k, 0.0), foot, 0.085 * k * big, 0.045 * k * big, 4)
            fin(c, back, (foot[0] + 0.03 * k, foot[1], foot[2] - 0.03 * k), (foot[0] - 0.03 * k, foot[1], foot[2] - 0.03 * k),
                (foot[0] + 0.09 * k, foot[1] - 0.01 * k, 0.17 * k), (foot[0] - 0.07 * k, foot[1] - 0.01 * k, 0.17 * k), t=0.04 * k)


@wild("animal-nile-crocodile", "Nile crocodile",
      "A Nile crocodile lying in wait at the surface: olive brown, with a long narrow snout and a keeled tail, 4.7 m long.",
      ["fresh-water"], ["subtropical", "tropical", "savanna", "desert"], ["river", "lake", "marsh"], (1, 6), 0.5, regions=["africa"])
def nile_crocodile(m):
    crocodile(m, ("ww_croc_back", "ww_croc", "ww_croc_belly"), "ww_croc_back", 1.1,
              [(1.3, -0.1, 0.21, 0.13), (1.48, -0.13, 0.13, 0.085), (1.78, -0.15, 0.075, 0.055), (1.9, -0.14, 0.085, 0.06), (1.96, -0.15, 0.05, 0.04)])


@wild("animal-alligator", "Alligator",
      "An American alligator floating at the surface: nearly black, with a broad rounded snout, 3.9 m long.",
      ["fresh-water"], ["subtropical", "tropical"], ["river", "lake", "marsh"], (1, 4), 0.5, regions=["north-america"])
def alligator(m):
    crocodile(m, ("ww_gator_back", "ww_gator", "ww_gator_belly"), "ww_gator_back", 0.93,
              [(1.3, -0.1, 0.22, 0.13), (1.5, -0.13, 0.18, 0.085), (1.75, -0.15, 0.165, 0.06), (1.87, -0.15, 0.11, 0.05)])


@wild("animal-hippopotamus", "Hippopotamus",
      "A hippopotamus standing half under water: a barrel of a body, a broad square muzzle and small ears, 3.6 m long.",
      ["fresh-water"], ["tropical", "savanna"], ["river", "lake", "marsh"], (3, 15), 0.8, regions=["africa"])
def hippopotamus(m):
    skin = ("ww_hippo", "ww_hippo", "ww_hippo_pink")
    loft(m, skin, [(-1.6, -0.22, 0, 0), (-1.45, -0.25, 0.4, 0.45), (-0.8, -0.3, 0.7, 0.68), (0.2, -0.3, 0.73, 0.7), (0.8, -0.22, 0.56, 0.58),
                   (1.1, -0.15, 0.4, 0.42)])
    t = m.child("tail", (0.0, 0.0, -1.5))
    fin(t, "ww_hippo", (0.05, 0.05, 0.05), (-0.05, 0.05, 0.05), (0.03, -0.38, -0.12), (-0.03, -0.38, -0.12), t=0.07, t1=0.03)
    h = m.child("head", (0.0, -0.08, 0.95))
    loft(h, [skin, skin, skin, ("ww_hippo", "ww_hippo_pink", "ww_hippo_pink")],
         [(0.0, 0.0, 0.38, 0.4), (0.35, 0.06, 0.31, 0.33), (0.66, -0.02, 0.23, 0.27), (0.88, -0.05, 0.35, 0.31), (1.12, -0.07, 0.28, 0.23)], 8, caps=ROOT)
    bumps(h, "ww_hippo_pink", 0.2, 0.28, 0.24, 0.075, 0.14)
    bumps(h, "ww_hippo", 0.15, 0.24, 0.48, 0.09, 0.1)
    studs(h, "ww_eye", 0.225, 0.13, 0.5, 0.03, 0.05)
    foot = [(0.0, 0.15, 0.19, 0.22), (0.0, -0.32, 0.14, 0.15), (0.02, -0.5, 0.16, 0.18)]
    legs(m, (0.42, -0.65, 0.55), (0.42, -0.65, -0.95), "ww_hippo", foot, foot)


@wild("animal-flamingo", "Flamingo",
      "A flamingo standing in the shallows: pink, on very long legs, with a long curved neck and a bent, black-tipped bill, 1.3 m tall.",
      ["fresh-water", "salt-water"], ["mediterranean", "subtropical", "tropical", "savanna", "desert"], ["lake", "marsh", "shore"], (8, 40), 0.3,
      regions=["latin-america", "africa", "europe", "middle-east", "south-asia"])
def flamingo(m):
    loft(m, ["ww_black", "ww_flamingo_deep", "ww_flamingo", "ww_flamingo", "ww_flamingo"],
         [(-0.34, 0.48, 0, 0), (-0.24, 0.51, 0.05, 0.05), (-0.09, 0.55, 0.095, 0.1), (0.06, 0.57, 0.095, 0.1), (0.15, 0.59, 0.05, 0.06), (0.19, 0.6, 0, 0)])
    for side, s in SIDES:
        c = limb(m, "leg-" + side, s, (0.04, 0.5, 0.0), ["ww_flamingo", "ww_flamingo_deep", "ww_flamingo_deep"],
                 [(0.0, 0.0, 0.032, 0.04), (0.015, -0.12, 0.013, 0.013), (-0.03, -0.36, 0.014, 0.014), (0.0, -0.695, 0.01, 0.01)], 4)
        fin(c, "ww_flamingo_deep", (-0.012, -0.695, -0.02), (0.012, -0.695, -0.02), (-0.045, -0.698, 0.08), (0.045, -0.698, 0.08), t=0.012)
    h = m.child("head", (0.0, 0.59, 0.14))
    loft(h, "ww_flamingo", [(-0.03, -0.02, 0.045, 0.05), (0.08, 0.03, 0.034, 0.038), (0.11, 0.15, 0.025, 0.027), (0.04, 0.28, 0.022, 0.024),
                            (0.0, 0.4, 0.021, 0.023), (0.03, 0.49, 0.021, 0.023), (0.085, 0.51, 0.022, 0.024)], 6, bend=True, caps=ROOT)
    loft(h, ["ww_flamingo", "ww_flamingo", "ww_ivory", "ww_black"],
         [(0.05, 0.505, 0.0, 0.0), (0.09, 0.505, 0.03, 0.033), (0.13, 0.485, 0.022, 0.024), (0.185, 0.45, 0.019, 0.022), (0.195, 0.38, 0, 0)], 6,
         bend=True)


@wild("animal-pelican", "Pelican",
      "A white pelican on the water: a heavy white body with black wing ends and a very long bill over a yellow pouch, 1.5 m long.",
      ["fresh-water", "salt-water"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna"], ["lake", "marsh", "river", "shore"],
      (3, 20), 0.6, regions=["africa", "europe", "middle-east", "south-asia", "north-america"])
def pelican(m):
    loft(m, "ww_white", [(-0.6, 0.16, 0, 0), (-0.45, 0.12, 0.12, 0.09), (-0.18, 0.08, 0.23, 0.18), (0.12, 0.08, 0.23, 0.19),
                         (0.32, 0.11, 0.15, 0.14), (0.42, 0.13, 0, 0)])
    folded_wings(m, ["ww_black", "ww_white", "ww_white"], 0.125,
                 [(-0.63, 0.19, 0, 0), (-0.36, 0.19, 0.085, 0.09), (0.05, 0.19, 0.105, 0.12), (0.26, 0.17, 0, 0)])
    h = m.child("head", (0.0, 0.14, 0.3))
    loft(h, "ww_white", [(-0.06, -0.04, 0.09, 0.09), (0.08, 0.05, 0.07, 0.075), (0.08, 0.2, 0.05, 0.052), (0.0, 0.32, 0.042, 0.045),
                         (0.02, 0.43, 0.04, 0.044), (0.09, 0.47, 0.04, 0.042)], 6, bend=True, caps=ROOT)
    loft(h, "ww_white", [(-0.02, 0.45, 0, 0), (0.08, 0.475, 0.048, 0.052), (0.18, 0.455, 0.032, 0.036)], 6)
    loft(h, ("ww_platypus_bill", "ww_yellow", "ww_yellow"),
         [(0.14, 0.44, 0.028, 0.03), (0.28, 0.375, 0.034, 0.055), (0.42, 0.33, 0.026, 0.035), (0.56, 0.3, 0.016, 0.01)], 6)
    fin(h, "ww_white", (0.0, 0.51, 0.06), (0.0, 0.46, 0.0), (0.0, 0.45, -0.08), t=0.03)
    studs(h, "ww_eye", 0.036, 0.475, 0.125, 0.01, 0.012)


@wild("animal-platypus", "Platypus",
      "A platypus swimming: a flat brown body, a broad soft bill, webbed front feet and a paddle of a tail, 0.5 m long.",
      ["fresh-water"], ["temperate", "subtropical", "tropical"], ["river", "lake"], (1, 1), 0.5, regions=["oceania"])
def platypus(m):
    y = -0.025
    skin = ("ww_platypus", "ww_platypus", "ww_otter_pale")
    loft(m, skin, [(-0.14, y, 0.035, 0.028), (-0.07, y, 0.065, 0.045), (0.05, y, 0.066, 0.046), (0.14, y, 0.045, 0.035), (0.2, y + 0.002, 0.034, 0.024)])
    loft(m, "ww_platypus_bill", [(0.185, y - 0.002, 0.034, 0.013), (0.23, y - 0.005, 0.036, 0.008), (0.265, y - 0.007, 0.03, 0.005)], 6)
    studs(m, "ww_eye", 0.033, y + 0.012, 0.175, 0.005, 0.008)
    t = m.child("tail", (0.0, y, -0.14))
    loft(t, "ww_platypus", [(0.02, 0.0, 0.025, 0.02), (0.0, 0.0, 0.033, 0.026), (-0.05, 0.0, 0.043, 0.014), (-0.1, 0.0, 0.036, 0.008),
                            (-0.13, 0.0, 0.018, 0.005)], 6, caps=ROOT)
    for side, s in SIDES:
        c = m.child("arm-" + side, (s * 0.045, y - 0.015, 0.1))
        q = flip(s, (0.0, 0.0, 0.018), (0.0, 0.0, -0.018), (0.075, -0.02, 0.03), (0.07, -0.02, -0.04))
        fin(c, "ww_platypus_bill", q[0], q[1], q[2], q[3], t=0.02, t1=0.005)
        c = m.child("leg-" + side, (s * 0.045, y - 0.015, -0.09))
        q = flip(s, (0.0, 0.0, 0.015), (-0.01, 0.0, -0.015), (0.05, -0.015, -0.03), (0.03, -0.015, -0.055))
        fin(c, "ww_platypus_bill", q[0], q[1], q[2], q[3], t=0.02, t1=0.005)


@wild("animal-river-dolphin", "Pink river dolphin",
      "An Amazon river dolphin at the surface: pink, with a long thin beak, a bulging forehead, a low ridge for a back fin and broad flippers, 2.4 m long.",
      ["fresh-water"], ["tropical", "savanna"], ["river", "lake"], (1, 4), 0.9, regions=["latin-america"])
def river_dolphin(m):
    skin = ("ww_boto_back", "ww_boto", "ww_boto")
    loft(m, skin, [(-0.5, -0.18, 0.12, 0.14), (-0.15, -0.17, 0.21, 0.21), (0.25, -0.17, 0.235, 0.23), (0.58, -0.17, 0.17, 0.17),
                   (0.68, -0.13, 0.145, 0.165), (0.82, -0.14, 0.115, 0.125), (0.88, -0.19, 0.05, 0.05), (1.22, -0.21, 0.025, 0.022), (1.24, -0.21, 0, 0)])
    fin(m, "ww_boto_back", (0.0, 0.0, 0.25), (0.0, -0.05, -0.35), (0.0, 0.09, -0.1), (0.0, 0.07, -0.18), t=0.09)
    tail_stock(m, skin, (-0.18, -0.5), (0.12, 0.14), (-0.45, 0.02, 0.035, 0.045), 0.62, 0.24, "ww_boto_back")
    flippers(m, "ww_boto_back", (0.16, -0.28, 0.42), 0.05, 0.11, -0.1, (0.33, -0.12, -0.05), (0.2, -0.1, -0.24), 0.04)
    studs(m, "ww_eye", 0.105, -0.15, 0.8, 0.011, 0.018)


# ---- salt water, by region ---------------------------------------------------------------------------------------------

@wild("animal-penguin", "Penguin",
      "A banded penguin standing on the shore: black back, white front with a black band, and narrow flippers for wings, 0.65 m tall.",
      ["land"], ["temperate", "mediterranean", "subtropical"], ["shore", "rock"], (4, 30), 0.5, regions=["oceania", "latin-america", "africa"])
def penguin(m):
    plain = ("ww_black", "ww_white", "ww_white")
    loft(m, [plain, plain, plain, "ww_black", "ww_white", "ww_black"],
         [(-0.03, 0.05, 0.06, 0.06), (-0.01, 0.13, 0.105, 0.105), (0.0, 0.27, 0.112, 0.105), (0.0, 0.4, 0.088, 0.08), (0.0, 0.435, 0.078, 0.07),
          (0.0, 0.475, 0.06, 0.055), (0.0, 0.52, 0.045, 0.045)], 8, bend=True)
    fin(m, "ww_black", (0.045, 0.1, -0.08), (-0.045, 0.1, -0.08), (0.02, 0.02, -0.17), (-0.02, 0.02, -0.17), t=0.04)
    h = m.child("head", (0.0, 0.5, 0.0))
    loft(h, ["ww_black", ("ww_black", "ww_white", "ww_black"), "ww_black"],
         [(-0.005, -0.02, 0.043, 0.043), (0.005, 0.06, 0.052, 0.058), (0.012, 0.115, 0.044, 0.05), (0.01, 0.15, 0, 0)], 8, bend=True, caps=ROOT)
    loft(h, "ww_sperm_dark", [(0.04, 0.085, 0.016, 0.02), (0.13, 0.072, 0, 0)], 4, caps=(False, False))
    for side, s in SIDES:
        w = m.child("wing-" + side, (s * 0.085, 0.42, 0.0))
        q = flip(s, (-0.01, 0.01, 0.04), (-0.01, 0.01, -0.035), (0.085, -0.23, -0.005), (0.08, -0.22, -0.045))
        fin(w, "ww_black", q[0], q[1], q[2], q[3], t=0.03)
        c = m.child("leg-" + side, (s * 0.05, 0.09, 0.0))
        loft(c, "ww_sperm_dark", [(0.0, 0.0, 0.028, 0.03), (0.0, -0.075, 0.022, 0.022)], 4, bend=True, caps=ROOT)
        fin(c, "ww_sperm_dark", (-0.022, -0.077, -0.025), (0.022, -0.077, -0.025), (-0.04, -0.08, 0.08), (0.04, -0.08, 0.08), t=0.02)


@wild("animal-sea-lion", "Sea lion",
      "A sea lion sitting up on its long front flippers on the shore: sleek and dark brown, with small ears, 1.8 m long and 1.2 m tall.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical"], ["shore", "rock", "city"], (3, 25), 0.6,
      regions=["north-america", "latin-america", "oceania"])
def sea_lion(m):
    brown = "ww_sealion"
    loft(m, brown, [(-0.85, 0.12, 0.07, 0.07), (-0.6, 0.2, 0.2, 0.19), (-0.15, 0.33, 0.27, 0.28), (0.25, 0.53, 0.26, 0.27), (0.46, 0.74, 0.18, 0.19),
                    (0.54, 0.86, 0.13, 0.14)], 8, bend=True)
    h = m.child("head", (0.0, 0.8, 0.5))
    loft(h, [brown, brown, brown, brown, "ww_sealion_dark"],
         [(0.0, 0.0, 0.135, 0.15), (0.07, 0.2, 0.105, 0.12), (0.16, 0.29, 0.095, 0.095), (0.28, 0.32, 0.06, 0.06), (0.38, 0.33, 0.045, 0.045),
          (0.395, 0.332, 0.025, 0.025)], 8, bend=True, caps=ROOT)
    studs(h, "ww_eye", 0.068, 0.335, 0.235, 0.014, 0.014)
    fins(h, "ww_sealion_dark", (0.08, 0.33, 0.13), (0.08, 0.29, 0.11), (0.125, 0.29, 0.06), t=0.02)
    for side, s in SIDES:
        c = m.child("arm-" + side, (s * 0.2, 0.42, 0.28))
        q = flip(s, (-0.03, 0.06, 0.14), (-0.03, 0.0, -0.13), (0.13, -0.34, 0.1), (0.11, -0.34, -0.08))
        fin(c, "ww_sealion_dark", q[0], q[1], q[2], q[3], t=0.1, t1=0.05)
        q = flip(s, (0.11, -0.35, 0.12), (0.09, -0.35, -0.08), (0.34, -0.41, 0.06), (0.26, -0.41, -0.12))
        fin(c, "ww_sealion_dark", q[0], q[1], q[2], q[3], t=0.05)
        c = m.child("leg-" + side, (s * 0.08, 0.12, -0.72))
        q = flip(s, (-0.02, 0.0, 0.07), (-0.05, 0.0, -0.08), (0.24, -0.09, 0.16), (0.27, -0.09, 0.03))
        fin(c, "ww_sealion_dark", q[0], q[1], q[2], q[3], t=0.08, t1=0.03)


@wild("animal-polar-bear", "Polar bear",
      "A polar bear walking on the ice: ivory white, with a long neck, a small flat head and broad paws, 2.8 m long and 1.4 m at the shoulder.",
      ["land"], ["boreal"], ["shore", "sea"], (1, 2), 1.2, regions=["north-america", "europe"])
def polar_bear(m):
    fur = ("ww_ivory", "ww_ivory", "ww_ivory_dark")
    loft(m, fur, [(-1.16, 0.95, 0, 0), (-1.02, 0.92, 0.27, 0.32), (-0.6, 0.93, 0.41, 0.47), (0.45, 0.91, 0.36, 0.45), (0.78, 0.97, 0.24, 0.31)])
    h = m.child("head", (0.0, 1.0, 0.62))
    loft(h, [fur, fur, fur, fur, "ww_ivory", "ww_black"],
         [(0.0, 0.0, 0.25, 0.3), (0.38, 0.06, 0.185, 0.22), (0.55, 0.13, 0.17, 0.175), (0.7, 0.13, 0.13, 0.135), (0.77, 0.095, 0.085, 0.09),
          (0.93, 0.08, 0.062, 0.062), (0.95, 0.095, 0.03, 0.028)], 6, caps=ROOT)
    bumps(h, "ww_ivory_dark", 0.11, 0.25, 0.52, 0.05, 0.065)
    studs(h, "ww_eye", 0.105, 0.15, 0.72, 0.016, 0.018)
    t = m.child("tail", (0.0, 1.06, -1.1))
    fin(t, "ww_ivory", (0.05, 0.05, 0.05), (-0.05, 0.05, 0.05), (0.02, -0.1, -0.09), (-0.02, -0.1, -0.09), t=0.08, t1=0.03)
    front = [(0.0, 0.1, 0.17, 0.25), (0.0, -0.7, 0.13, 0.14), (0.07, -0.83, 0.17, 0.23)]
    hind = [(0.06, 0.1, 0.14, 0.24), (0.05, -0.38, 0.15, 0.19), (-0.05, -0.7, 0.125, 0.14), (0.04, -0.83, 0.16, 0.24)]
    legs(m, (0.23, 0.83, 0.42), (0.25, 0.83, -0.74), "ww_ivory", front, hind)
