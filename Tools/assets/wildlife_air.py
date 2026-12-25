"""The wild animals in the air, for core.wildlife (issue #1690). Not a generator: wildlife.py imports ASSETS.
Conventions, moving parts and their names: wildlife.py.

All of a bird is made of lofts: rings of points joined into closed tubes. Lengths are metres from the middle of the
body (a flyer) or from the ground between the feet (a standing bird), also for what hangs in a moving part."""

import math

import lowpoly
from wildlife_parts import animal

lowpoly.MATERIALS.update({
    "wa_white": (0.93, 0.92, 0.89, 0.0, 0.85),
    "wa_cream": (0.88, 0.80, 0.64, 0.0, 0.9),
    "wa_silver": (0.60, 0.59, 0.57, 0.0, 0.85),
    "wa_grey": (0.56, 0.60, 0.65, 0.0, 0.85),
    "wa_slate": (0.34, 0.37, 0.42, 0.0, 0.85),
    "wa_black": (0.06, 0.06, 0.07, 0.0, 0.7),
    "wa_soot": (0.13, 0.12, 0.13, 0.0, 0.8),
    "wa_brown": (0.27, 0.18, 0.11, 0.0, 0.9),
    "wa_umber": (0.16, 0.11, 0.08, 0.0, 0.9),
    "wa_tawny": (0.55, 0.39, 0.23, 0.0, 0.9),
    "wa_fawn": (0.72, 0.58, 0.40, 0.0, 0.9),
    "wa_gold": (0.74, 0.52, 0.22, 0.0, 0.9),
    "wa_chestnut": (0.55, 0.25, 0.12, 0.0, 0.9),
    "wa_goose": (0.47, 0.42, 0.37, 0.0, 0.9),
    "wa_navy": (0.05, 0.08, 0.21, 0.0, 0.6),
    "wa_sheen": (0.20, 0.38, 0.34, 0.0, 0.5),
    "wa_red": (0.78, 0.09, 0.07, 0.0, 0.7),
    "wa_coral": (0.85, 0.25, 0.12, 0.0, 0.7),
    "wa_orange": (0.95, 0.50, 0.08, 0.0, 0.6),
    "wa_yellow": (0.95, 0.76, 0.12, 0.0, 0.7),
    "wa_pink": (0.80, 0.55, 0.50, 0.0, 0.8),
    "wa_blue": (0.08, 0.28, 0.72, 0.0, 0.6),
    "wa_peacock": (0.03, 0.22, 0.60, 0.0, 0.45),
    "wa_teal": (0.12, 0.45, 0.48, 0.0, 0.7),
    "wa_green": (0.36, 0.66, 0.18, 0.0, 0.8),
    "wa_moss": (0.20, 0.42, 0.15, 0.0, 0.8),
    "wa_train": (0.10, 0.36, 0.20, 0.0, 0.5),
    "wa_bronze": (0.42, 0.40, 0.14, 0.0, 0.5),
})

ASSETS = []
SIDES = (("l", 1), ("r", -1))


def wild(*args, **kwargs):
    return animal(ASSETS, *args, **kwargs)


# ---------------------------------------------------------------- parts

def loft(m, rings, mats, at=(0, 0, 0), caps=(True, True)):
    """Joins rings (lists of as many points each; one point: it ends there) into a tube. mats: one entry for each
    stretch between two rings, a material or a list of them, one for each side of the ring."""
    rings = [[tuple(p[i] - at[i] for i in range(3)) for p in ring] for ring in rings]

    def face(mat, pts, centre):
        if len(pts) == 4:   # two triangles, unless it is flat: a bent quad would be shaded wrongly
            n = lowpoly._norm(lowpoly._cross(lowpoly._sub(pts[1], pts[0]), lowpoly._sub(pts[2], pts[0])))
            if abs(lowpoly._dot(n, lowpoly._sub(pts[3], pts[0]))) > 1e-4:
                m.face(mat, [pts[0], pts[1], pts[2]], centre)
                m.face(mat, [pts[0], pts[2], pts[3]], centre)
                return
        m.face(mat, pts, centre)

    for k, (a, b) in enumerate(zip(rings, rings[1:])):
        centre = lowpoly._mean(a + b)
        seg = max(len(a), len(b))
        mat = [mats[k]] * seg if isinstance(mats[k], str) else mats[k]
        for i in range(seg):
            j = (i + 1) % seg
            if len(a) == 1:
                face(mat[i], [a[0], b[i], b[j]], centre)
            elif len(b) == 1:
                face(mat[i], [a[i], a[j], b[0]], centre)
            else:
                face(mat[i], [a[i], a[j], b[j], b[i]], centre)
        for ring, wanted in ((a, k == 0 and caps[0]), (b, k == len(rings) - 2 and caps[1])):
            if wanted and len(ring) > 2:
                face(mat[0], ring, centre)


def ring(z, y, rx, ry, tilt=0, seg=6):
    """A ring across the body at (y, z). tilt: how far the body points up there, degrees. No size: a point."""
    if rx == 0:
        return [(0.0, y, z)]
    out = []
    for i in range(seg):
        a = 2 * math.pi * (i + (0 if seg == 4 else 0.25 if seg == 3 else 0.5)) / seg
        up, c = ry * math.sin(a), math.cos(math.radians(tilt))
        out.append((rx * math.cos(a), y + up * c, z - up * math.sin(math.radians(tilt))))
    return out


def tint(mat, seg):
    """The materials round a ring from one, or from (back, side, belly)."""
    if isinstance(mat, str):
        return mat
    first = 0 if seg == 4 else 0.25 if seg == 3 else 0.5
    out = []
    for i in range(seg):
        s = math.sin(2 * math.pi * (i + first + 0.5) / seg)
        out.append(mat[0] if s > 0.4 else mat[2] if s < -0.4 else mat[1])
    return out


def hull(m, rings, mats, at=None, seg=6, caps=None):
    """A body, neck, head or bill from rings (z, y, half width, half height[, tilt]). mats: one for each stretch, or
    one for all. at: the origin of the moving part m; its first ring is then inside the body or head, and left open."""
    caps = caps or (at is None, True)
    if isinstance(mats, str):
        mats = [mats] * (len(rings) - 1)
    loft(m, [ring(*r, seg=seg) for r in rings], [tint(t, seg) for t in mats], at or (0, 0, 0), caps)


def eyes(m, x, y, z, r, mat="wa_black", at=(0, 0, 0)):
    """An eye on either side of the head: x is the head's half width there."""
    for _, s in SIDES:
        base = [(s * (x - r * 0.4), y + r, z), (s * (x - r * 0.4), y - r * 0.6, z + r), (s * (x - r * 0.4), y - r * 0.6, z - r)]
        loft(m, [base, [(s * (x + r * 0.3), y, z)]], [mat], at, caps=(False, False))


def wings(m, shoulder, ribs, wrist, mats, split=0.4, thick=0.05, fingers=(), finger_mat="wa_black"):
    """Spread wings. ribs: (x, front edge z, back edge z[, height over the shoulder]) from inside the body outwards; equal edges: a point.
    wrist: which rib is the wrist, where wingtip-l and -r start. mats: for each stretch a material, or (upper front,
    upper back, under front, under back). split: where front changes to back. fingers: the spread feathers off the
    last rib, (front z, back z, tip x, tip z)."""
    flat = all(isinstance(t, str) or t[2] == t[3] for t in mats)   # one colour below: no ridge there

    def pts(rib, s):
        x, front, back = rib[:3]
        y = shoulder[1] + (rib[3] if len(rib) > 3 else 0.0)
        chord = front - back
        if chord < 1e-6:
            return [(s * x, y, front)]
        t, mid = chord * thick, front - chord * split
        if flat:
            return [(s * x, y, front), (s * x, y + t * 1.5, mid), (s * x, y, back)]
        return [(s * x, y, front), (s * x, y + t, mid), (s * x, y, back), (s * x, y - t, mid)]

    def sides(mat):
        return mat if isinstance(mat, str) else [mat[0], mat[1], mat[3], mat[2]][:3 if flat else 4]

    for side, s in SIDES:
        at = (s * shoulder[0], shoulder[1], shoulder[2])
        w = m.child("wing-" + side, at)
        loft(w, [pts(r, s) for r in ribs[:wrist + 1]], [sides(t) for t in mats[:wrist]], at, caps=(False, True))
        hinge = ribs[wrist]
        joint = (s * hinge[0], shoulder[1] + (hinge[3] if len(hinge) > 3 else 0.0), hinge[1])
        tip = w.child("wingtip-" + side, tuple(joint[i] - at[i] for i in range(3)))
        # The outer wing shares the wrist's edges and starts at a point inside the inner one, which fills the crack
        # that opens above or below when it bends.
        chord = hinge[1] - hinge[2]
        inside = [(joint[0] - s * chord * 0.12, joint[1] + (chord * thick * 0.7 if flat else 0.0), hinge[1] - chord * split)]
        loft(tip, [inside] + [pts(r, s) for r in ribs[wrist:]], [sides(mats[wrist])] + [sides(t) for t in mats[wrist:]], joint)
        last = ribs[-1]
        y = shoulder[1] + (last[3] if len(last) > 3 else 0.0)
        for f0, f1, x, z in fingers:
            x0, t = last[0] - 0.03 * (last[1] - last[2]), (f0 - f1) * 0.12
            low = y - (0.0 if flat else t)
            loft(tip, [[(s * x0, low, f0), (s * x0, y + t, (f0 + f1) / 2), (s * x0, low, f1)], [(s * x, y, z)]],
                 [finger_mat], joint, caps=(False, False))


def fingers_of(count, x0, front, back, reach, sweep, fan=0.5):
    """count spread feathers off a wing's end from front to back: the middle ones reach furthest."""
    out, step = [], (front - back) / count
    for i in range(count):
        f0 = front - i * step
        u = (i + 0.5) / count
        length = reach * (1 - 1.3 * (u - 0.4) ** 2 - 0.25 * u)
        out.append((f0, f0 - step * 0.92, x0 + length, f0 - step / 2 - sweep * length - fan * step * (i - (count - 1) / 2)))
    return out


def tail(m, y, ribs, mats, at=None, spikes=(), spike_mat=None):
    """A flat tail. ribs: (half width, z of its corners, z of its middle, half thickness) from the root back. mats: for
    each stretch a material or (upper, under). spikes: streamers (x at the inside, x at the outside, z of the root,
    tip x, tip z), one on either side."""
    at = at or (0.0, y, ribs[0][2])
    t = m.child("tail", at)
    loft(t, [[(0.0, y + h, mid), (w, y, edge), (0.0, y - h, mid), (-w, y, edge)] for w, edge, mid, h in ribs],
         [k if isinstance(k, str) else [k[0], k[1], k[1], k[0]] for k in mats], at, caps=(False, True))
    for x0, x1, z, tx, tz in spikes:
        for _, s in SIDES:
            h = ribs[-1][3] * 0.6
            loft(t, [[(s * x0, y, z), (s * (x0 + x1) / 2, y + h, z), (s * x1, y, z), (s * (x0 + x1) / 2, y - h, z)],
                     [(s * tx, y, tz)]], [spike_mat], at, caps=(True, False))
    return t


def folded(m, shoulder, ribs, tip, mats):
    """Folded wings along the body. ribs: (z, top y, bottom y, half width of the bird over the wing) from the shoulder
    back; tip: (x, y, z). mats: for each stretch a material or (upper, lower)."""
    for side, s in SIDES:
        at = (s * shoulder[0], shoulder[1], shoulder[2])
        w = m.child("wing-" + side, at)
        rings = [[(s * x * 0.62, top, z), (s * x, top * 0.55 + low * 0.45, z), (s * x * 0.8, low, z)] for z, top, low, x in ribs]
        loft(w, rings + [[(s * tip[0], tip[1], tip[2])]], [k if isinstance(k, str) else [k[0], k[1], k[1]] for k in mats], at)


def legs(m, points, mats, foot=0.05, web=0.6):
    """Standing legs. points: (x, y, z, radius) from the hip to the ankle, a little over the ground; mats: one for
    each stretch, the last also the foot's. foot: its length; web: how wide it spreads."""
    for side, s in SIDES:
        at = (s * points[0][0], points[0][1], points[0][2])
        leg = m.child("leg-" + side, at)
        rings = []
        for x, y, z, r in points:
            rings.append([(s * (x + r * math.cos(a)), y, z + r * math.sin(a)) for a in (math.pi / 2, math.pi * 7 / 6, math.pi * 11 / 6)])
        loft(leg, rings, mats, at, caps=(True, False))
        x, y, z, r = points[-1]
        base = [(s * x, 0.0, z - foot * 0.35), (s * (x + foot * web), 0.0, z + foot * 0.8), (s * (x - foot * web), 0.0, z + foot * 0.8)]
        loft(leg, [base, [(s * x, y + r * 2, z)]], [mats[-1]], at)


# ---------------------------------------------------------------- everywhere

@wild("animal-gull", "Herring gull", "A herring gull in flight, white with grey wings and black wing tips. About 1.4 m across.",
      ["air"], ["boreal", "temperate", "mediterranean"], ["shore", "sea", "river", "lake", "city"], (1, 12), 10)
def gull(m):
    hull(m, [(-0.25, 0.012, 0.018, 0.012), (-0.13, 0.0, 0.055, 0.048), (0.03, -0.008, 0.075, 0.072), (0.15, 0.006, 0.05, 0.05)], "wa_white")
    at = (0, 0.008, 0.13)
    h = m.child("head", at)
    hull(h, [(0.12, 0.006, 0.047, 0.047), (0.205, 0.022, 0.042, 0.042), (0.25, 0.018, 0.022, 0.024)], "wa_white", at)
    hull(h, [(0.24, 0.016, 0.013, 0.018), (0.29, 0.013, 0.010, 0.014), (0.315, 0.0, 0, 0)], "wa_yellow", at, seg=4)
    tail(m, 0.01, [(0.03, -0.19, -0.19, 0.012), (0.085, -0.32, -0.335, 0.006)], ["wa_white"])
    g = ("wa_grey", "wa_grey", "wa_white", "wa_white")
    wings(m, (0.05, 0.03, 0.03), [(0.02, 0.11, -0.09), (0.30, 0.165, -0.045), (0.53, 0.085, -0.055), (0.70, -0.05, -0.05)], 1,
          [g, g, "wa_black"])


@wild("animal-gull-standing", "Herring gull, standing", "A herring gull standing with folded wings. About 0.45 m tall.",
      ["land"], ["boreal", "temperate", "mediterranean"], ["shore", "river", "lake", "city"], (1, 15), 0.6, pose_of="animal-gull")
def gull_standing(m):
    hull(m, [(-0.24, 0.205, 0.018, 0.014), (-0.13, 0.215, 0.055, 0.052, 6), (0.03, 0.235, 0.078, 0.080, 12), (0.14, 0.285, 0.050, 0.055, 40)], "wa_white")
    at = (0, 0.285, 0.12)
    h = m.child("head", at)
    hull(h, [(0.115, 0.275, 0.046, 0.05, 55), (0.155, 0.355, 0.038, 0.040, 60), (0.185, 0.395, 0.042, 0.040, 10), (0.225, 0.392, 0.02, 0.024)], "wa_white", at)
    hull(h, [(0.22, 0.39, 0.012, 0.018), (0.265, 0.385, 0.010, 0.014), (0.288, 0.370, 0, 0)], "wa_yellow", at, seg=4)
    eyes(h, 0.034, 0.403, 0.195, 0.009, at=at)
    tail(m, 0.205, [(0.03, -0.18, -0.18, 0.012), (0.045, -0.30, -0.31, 0.006)], ["wa_white"])
    folded(m, (0.05, 0.29, 0.09), [(0.115, 0.30, 0.235, 0.070), (-0.03, 0.305, 0.18, 0.092), (-0.20, 0.25, 0.19, 0.045)], (0.012, 0.225, -0.37),
           ["wa_grey", "wa_grey", "wa_black"])
    legs(m, [(0.035, 0.19, -0.01, 0.022), (0.035, 0.10, -0.015, 0.008), (0.035, 0.012, 0.0, 0.007)], ["wa_white", "wa_pink"], foot=0.06, web=0.5)


@wild("animal-pigeon", "Feral pigeon", "A town pigeon in flight, grey with dark wing bars and a white rump. About 0.67 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["city"], (4, 30), 14)
def pigeon(m):
    hull(m, [(-0.13, 0.004, 0.018, 0.012), (-0.07, 0.0, 0.038, 0.034), (0.02, -0.006, 0.055, 0.056), (0.09, 0.004, 0.035, 0.038)],
         [("wa_white", "wa_grey", "wa_grey"), "wa_grey", ("wa_grey", "wa_grey", "wa_slate")])
    at = (0, 0.004, 0.075)
    h = m.child("head", at)
    hull(h, [(0.07, 0.003, 0.033, 0.036), (0.115, 0.018, 0.024, 0.025), (0.145, 0.022, 0.019, 0.018), (0.16, 0.017, 0.008, 0.008)],
         ["wa_sheen", "wa_slate", "wa_slate"], at)
    hull(h, [(0.157, 0.016, 0.006, 0.006), (0.180, 0.009, 0, 0)], "wa_black", at, seg=4)
    tail(m, 0.004, [(0.02, -0.10, -0.10, 0.007), (0.055, -0.175, -0.185, 0.005), (0.06, -0.20, -0.215, 0.004)], ["wa_grey", "wa_black"])
    inner = ("wa_grey", "wa_slate", "wa_white", "wa_white")
    wings(m, (0.035, 0.022, 0.03), [(0.015, 0.07, -0.06), (0.13, 0.095, -0.055), (0.22, 0.055, -0.045), (0.335, -0.06, -0.06)], 1,
          [inner, ("wa_grey", "wa_slate", "wa_white", "wa_white"), "wa_slate"], split=0.55)


@wild("animal-pigeon-standing", "Feral pigeon, standing", "A town pigeon standing with folded wings. About 0.24 m tall.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["city"], (3, 40), 0.4, pose_of="animal-pigeon")
def pigeon_standing(m):
    hull(m, [(-0.13, 0.085, 0.015, 0.012), (-0.06, 0.098, 0.038, 0.036, 10), (0.02, 0.118, 0.054, 0.056, 20), (0.065, 0.155, 0.034, 0.038, 50)],
         ["wa_grey", "wa_grey", ("wa_grey", "wa_grey", "wa_slate")])
    at = (0, 0.15, 0.055)
    h = m.child("head", at)
    hull(h, [(0.05, 0.145, 0.034, 0.038, 60), (0.070, 0.190, 0.022, 0.024, 70), (0.080, 0.218, 0.021, 0.020, 15), (0.103, 0.215, 0.009, 0.010)],
         ["wa_sheen", "wa_slate", "wa_slate"], at)
    hull(h, [(0.100, 0.213, 0.006, 0.006), (0.124, 0.206, 0, 0)], "wa_black", at, seg=4)
    eyes(h, 0.017, 0.221, 0.088, 0.005, "wa_coral", at)
    tail(m, 0.083, [(0.02, -0.10, -0.10, 0.008), (0.03, -0.17, -0.17, 0.006), (0.03, -0.20, -0.205, 0.004)], ["wa_grey", "wa_black"])
    folded(m, (0.035, 0.155, 0.05), [(0.055, 0.162, 0.115, 0.047), (-0.02, 0.150, 0.075, 0.063), (-0.075, 0.122, 0.078, 0.036)], (0.010, 0.092, -0.17),
           ["wa_grey", "wa_slate", "wa_slate"])
    legs(m, [(0.022, 0.08, 0.0, 0.016), (0.022, 0.045, -0.005, 0.006), (0.022, 0.008, 0.0, 0.005)], ["wa_grey", "wa_coral"], foot=0.035)


@wild("animal-crow", "Crow", "A crow in flight, all black with spread wing feathers and a rounded tail. About 0.95 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical"], ["open", "woods", "heath", "shore", "river", "city"], (1, 10), 10)
def crow(m):
    hull(m, [(-0.18, 0.008, 0.022, 0.014), (-0.09, 0.0, 0.05, 0.045), (0.03, -0.005, 0.066, 0.062), (0.12, 0.005, 0.045, 0.045)], "wa_black")
    at = (0, 0.007, 0.105)
    h = m.child("head", at)
    hull(h, [(0.10, 0.005, 0.043, 0.043), (0.17, 0.016, 0.038, 0.038), (0.205, 0.012, 0.018, 0.022)], "wa_black", at)
    hull(h, [(0.195, 0.010, 0.012, 0.018), (0.235, 0.008, 0.009, 0.013), (0.262, -0.004, 0, 0)], "wa_soot", at, seg=4)
    tail(m, 0.008, [(0.025, -0.14, -0.14, 0.01), (0.075, -0.255, -0.27, 0.007), (0.05, -0.275, -0.30, 0.004)], ["wa_black", "wa_black"])
    k = ("wa_black", "wa_black", "wa_black", "wa_soot")
    wings(m, (0.045, 0.025, 0.02), [(0.02, 0.09, -0.11), (0.21, 0.125, -0.09), (0.35, 0.085, -0.075)], 1, [k, k],
          fingers=fingers_of(4, 0.35, 0.085, -0.075, 0.135, 0.35))


@wild("animal-crow-standing", "Crow, standing", "A crow standing with folded wings, all black. About 0.36 m tall.",
      ["land"], ["boreal", "temperate", "mediterranean", "subtropical"], ["open", "heath", "shore", "river", "city"], (1, 12), 0.6, pose_of="animal-crow")
def crow_standing(m):
    hull(m, [(-0.17, 0.135, 0.022, 0.016), (-0.09, 0.158, 0.05, 0.046, 14), (0.02, 0.192, 0.066, 0.064, 24), (0.10, 0.248, 0.042, 0.046, 45)], "wa_black")
    at = (0, 0.24, 0.085)
    h = m.child("head", at)
    hull(h, [(0.08, 0.235, 0.044, 0.046, 50), (0.115, 0.295, 0.036, 0.040, 50), (0.145, 0.318, 0.038, 0.036, 10), (0.18, 0.313, 0.018, 0.022)], "wa_black", at)
    hull(h, [(0.172, 0.312, 0.012, 0.018), (0.215, 0.306, 0.009, 0.013), (0.240, 0.292, 0, 0)], "wa_soot", at, seg=4)
    eyes(h, 0.031, 0.325, 0.152, 0.007, "wa_slate", at)
    tail(m, 0.130, [(0.025, -0.14, -0.14, 0.01), (0.04, -0.27, -0.285, 0.006)], ["wa_black"])
    folded(m, (0.045, 0.25, 0.06), [(0.075, 0.262, 0.205, 0.055), (-0.04, 0.240, 0.135, 0.080), (-0.15, 0.180, 0.125, 0.042)], (0.012, 0.140, -0.27),
           ["wa_soot", "wa_soot", "wa_black"])
    legs(m, [(0.03, 0.15, -0.02, 0.028), (0.03, 0.075, -0.012, 0.009), (0.03, 0.010, -0.005, 0.008)], ["wa_black", "wa_soot"], foot=0.055, web=0.45)


@wild("animal-swallow", "Swallow", "A swallow in flight, blue-black above and cream below, with a red throat and long tail streamers. About 0.33 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna"], ["open", "marsh", "river", "lake", "city"], (2, 12), 9)
def swallow(m):
    b = ("wa_navy", "wa_navy", "wa_cream")
    hull(m, [(-0.05, 0.002, 0.008, 0.006), (-0.01, 0.0, 0.018, 0.016), (0.03, 0.001, 0.016, 0.015)], [b, b])
    at = (0, 0.002, 0.025)
    h = m.child("head", at)
    hull(h, [(0.024, 0.001, 0.0145, 0.0135), (0.045, 0.003, 0.012, 0.012), (0.056, 0.001, 0, 0)], [("wa_navy", "wa_navy", "wa_chestnut")] * 2, at)
    tail(m, 0.002, [(0.007, -0.04, -0.04, 0.004), (0.022, -0.072, -0.06, 0.003)], ["wa_navy"],
         spikes=[(0.010, 0.021, -0.066, 0.034, -0.13)], spike_mat="wa_navy")
    w = ("wa_navy", "wa_navy", "wa_cream", "wa_slate")
    wings(m, (0.012, 0.007, 0.012), [(0.004, 0.030, -0.028), (0.055, 0.036, -0.018), (0.105, 0.008, -0.024), (0.165, -0.050, -0.050)], 1,
          [w, w, ("wa_navy", "wa_navy", "wa_slate", "wa_slate")], split=0.45)


@wild("animal-bird-flock", "Flock of small birds", "Twelve small birds flying together, such as starlings or finches. About 5 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"],
      ["open", "woods", "heath", "marsh", "shore", "river", "lake", "city"], (1, 3), 11)
def bird_flock(m):
    spots = [(0.1, 0.0, 1.9), (-0.7, 0.35, 1.35), (0.95, -0.2, 1.2), (0.25, 0.5, 0.75), (-1.55, -0.1, 0.55), (1.75, 0.3, 0.35),
             (-0.6, -0.35, 0.15), (0.75, 0.05, -0.25), (-2.2, 0.25, -0.6), (-0.95, 0.45, -0.95), (2.3, -0.15, -0.9), (0.2, -0.1, -1.5)]
    for n, (x, y, z) in enumerate(spots):
        mat = "wa_soot" if n % 3 else "wa_brown"
        loft(m, [[(x, y + 0.004, z + 0.10)], [(x, y + 0.028, z + 0.02), (x - 0.026, y - 0.016, z + 0.02), (x + 0.026, y - 0.016, z + 0.02)],
                 [(x, y, z - 0.12)]], [mat, mat])
        for side, s in SIDES:
            w = m.child("wing-" + side, (x + s * 0.012, y + 0.008, z + 0.02))
            loft(w, [[(0.0, -0.002, 0.045), (0.0, 0.006, 0.0), (0.0, -0.002, -0.045)], [(s * 0.18, 0.0, -0.03)]], [mat], caps=(False, False))


@wild("animal-kestrel", "Kestrel", "A kestrel in flight, a small falcon with pointed wings, a chestnut back and a long tail with a black band. About 0.75 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical", "savanna", "desert"], ["open", "heath", "rock", "city"], (1, 2), 8)
def kestrel(m):
    b = ("wa_chestnut", "wa_chestnut", "wa_cream")
    hull(m, [(-0.12, 0.006, 0.016, 0.011), (-0.06, 0.0, 0.034, 0.031), (0.03, -0.004, 0.047, 0.045), (0.085, 0.004, 0.033, 0.033)], [b, b, b])
    at = (0, 0.006, 0.075)
    h = m.child("head", at)
    hull(h, [(0.07, 0.004, 0.032, 0.032), (0.115, 0.012, 0.030, 0.030), (0.142, 0.006, 0.013, 0.015)], [("wa_grey", "wa_grey", "wa_cream")] * 2, at)
    hull(h, [(0.137, 0.006, 0.009, 0.010), (0.158, -0.010, 0, 0)], "wa_slate", at, seg=4)
    tail(m, 0.006, [(0.017, -0.10, -0.10, 0.007), (0.040, -0.205, -0.21, 0.005), (0.036, -0.235, -0.25, 0.004)],
         [("wa_grey", "wa_silver"), "wa_black"])
    i = ("wa_chestnut", "wa_chestnut", "wa_cream", "wa_cream")
    wings(m, (0.03, 0.018, 0.025), [(0.012, 0.065, -0.055), (0.15, 0.090, -0.040), (0.255, 0.045, -0.040), (0.375, -0.070, -0.070)], 1,
          [i, ("wa_umber", "wa_umber", "wa_cream", "wa_cream"), ("wa_umber", "wa_umber", "wa_silver", "wa_silver")])


@wild("animal-black-kite", "Black kite", "A black kite soaring, dark brown with long angled wings and a shallow forked tail. About 1.5 m across.",
      ["air"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["open", "woods", "river", "lake", "city"], (1, 8), 8,
      regions=["europe", "africa", "middle-east", "south-asia", "south-east-asia", "east-asia", "oceania"])
def black_kite(m):
    hull(m, [(-0.19, 0.008, 0.022, 0.015), (-0.09, 0.0, 0.052, 0.046), (0.05, -0.005, 0.068, 0.062), (0.14, 0.004, 0.046, 0.045)],
         [("wa_brown", "wa_brown", "wa_chestnut")] * 2 + ["wa_brown"])
    at = (0, 0.006, 0.125)
    h = m.child("head", at)
    hull(h, [(0.12, 0.003, 0.043, 0.043), (0.18, 0.012, 0.037, 0.037), (0.215, 0.006, 0.017, 0.020)], "wa_goose", at)
    hull(h, [(0.207, 0.006, 0.011, 0.014), (0.222, 0.004, 0.009, 0.013), (0.240, -0.016, 0, 0)], ["wa_yellow", "wa_black"], at, seg=4)
    tail(m, 0.008, [(0.025, -0.14, -0.14, 0.010), (0.095, -0.345, -0.305, 0.005)], [("wa_tawny", "wa_goose")])
    i = ("wa_tawny", "wa_umber", "wa_brown", "wa_umber")
    wings(m, (0.045, 0.025, 0.05), [(0.02, 0.125, -0.085), (0.34, 0.185, -0.050), (0.56, 0.095, -0.060)], 1,
          [i, ("wa_brown", "wa_umber", "wa_brown", "wa_silver")], fingers=fingers_of(5, 0.56, 0.095, -0.060, 0.19, 0.45), finger_mat="wa_umber")


@wild("animal-barn-owl", "Barn owl", "A barn owl in flight, golden above and white below, with a pale heart-shaped face. About 0.9 m across.",
      ["air"], ["temperate", "mediterranean", "subtropical", "tropical", "savanna"], ["open", "marsh", "heath", "city"], (1, 1), 5)
def barn_owl(m):
    b = ("wa_gold", "wa_white", "wa_white")
    hull(m, [(-0.15, 0.005, 0.020, 0.014), (-0.07, 0.0, 0.048, 0.045), (0.03, -0.004, 0.064, 0.062), (0.10, 0.002, 0.052, 0.052)], [b, b, b])
    at = (0, 0.004, 0.085)
    h = m.child("head", at)
    hull(h, [(0.08, 0.002, 0.050, 0.050), (0.135, 0.008, 0.062, 0.058), (0.160, 0.006, 0.056, 0.053)], ["wa_gold", "wa_gold"], at, caps=(False, False))
    # The face: two shallow discs that meet in a ridge over the bill.
    hull(h, [(0.160, 0.006, 0.0555, 0.0525), (0.176, 0.0, 0.012, 0.030)], "wa_white", at)
    hull(h, [(0.172, 0.0, 0.007, 0.010), (0.188, -0.018, 0, 0)], "wa_pink", at, seg=4)
    for _, s in SIDES:
        loft(h, [[(s * 0.017, 0.020, 0.168), (s * 0.037, 0.018, 0.163), (s * 0.026, 0.002, 0.166)], [(s * 0.028, 0.014, 0.178)]], ["wa_black"], at, caps=(False, False))
    tail(m, 0.005, [(0.022, -0.11, -0.11, 0.010), (0.062, -0.185, -0.20, 0.006)], [("wa_gold", "wa_white")])
    w = ("wa_gold", "wa_fawn", "wa_white", "wa_white")
    wings(m, (0.042, 0.025, 0.02), [(0.015, 0.085, -0.095), (0.19, 0.115, -0.090), (0.33, 0.085, -0.080), (0.43, 0.010, -0.060), (0.452, -0.040, -0.040)], 1,
          [w, w, ("wa_fawn", "wa_fawn", "wa_white", "wa_white"), ("wa_fawn", "wa_fawn", "wa_white", "wa_white")])


@wild("animal-bat", "Bat", "A small brown bat in flight, with thin skin wings and upright ears. About 0.36 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert"], ["woods", "open", "river", "lake", "city"], (1, 8), 5)
def bat(m):
    hull(m, [(-0.045, 0.0, 0.006, 0.005), (-0.01, 0.0, 0.017, 0.015), (0.02, 0.001, 0.015, 0.014)], "wa_brown")
    bat_head(m, (0, 0.002, 0.016), 0.012, "wa_brown", "wa_umber")
    # The skin between the legs.
    tail(m, 0.0, [(0.010, -0.025, -0.03, 0.003), (0.022, -0.052, -0.040, 0.0015), (0.003, -0.066, -0.068, 0.001)], ["wa_umber", "wa_umber"])
    wings(m, (0.010, 0.004, 0.005), [(0.003, 0.022, -0.050), (0.040, 0.030, -0.030), (0.075, 0.046, -0.054), (0.112, 0.036, -0.030), (0.180, -0.036, -0.036)], 2,
          ["wa_umber"] * 4, thick=0.035, split=0.25)


def bat_head(m, at, r, fur, skin):
    """A bat's head of half width r with its snout and ears, on a neck at at."""
    h = m.child("head", at)
    x, y, z = at
    hull(h, [(z - r * 0.3, y, r * 1.1, r * 1.05), (z + r * 1.4, y + r * 0.35, r, r * 0.95), (z + r * 2.6, y, r * 0.45, r * 0.4)], fur, at)
    for _, s in SIDES:
        loft(h, [[(s * r * 0.25, y + r * 0.9, z + r * 1.2), (s * r * 0.95, y + r * 0.6, z + r * 1.2), (s * r * 0.6, y + r * 0.7, z + r * 0.6)],
                 [(s * r * 0.85, y + r * 2.2, z + r * 1.0)]], [skin], at, caps=(False, False))


@wild("animal-goose", "Wild goose", "A grey goose in flight, with its long neck held out, a white stern and an orange bill. About 1.65 m across.",
      ["air"], ["boreal", "temperate", "mediterranean"], ["open", "marsh", "river", "lake", "shore"], (5, 40), 16)
def goose(m):
    hull(m, [(-0.30, 0.012, 0.025, 0.018), (-0.17, 0.0, 0.080, 0.072), (0.02, -0.008, 0.108, 0.100), (0.17, 0.004, 0.060, 0.060)],
         ["wa_white", ("wa_goose", "wa_goose", "wa_silver"), "wa_goose"])
    at = (0, 0.008, 0.14)
    h = m.child("head", at)
    hull(h, [(0.13, 0.004, 0.060, 0.060), (0.24, 0.022, 0.036, 0.037), (0.38, 0.036, 0.030, 0.031), (0.425, 0.044, 0.034, 0.037), (0.475, 0.036, 0.018, 0.021)],
         "wa_goose", at)
    hull(h, [(0.462, 0.034, 0.016, 0.020), (0.530, 0.018, 0.009, 0.006)], "wa_orange", at, seg=4)
    tail(m, 0.012, [(0.03, -0.23, -0.23, 0.013), (0.095, -0.35, -0.365, 0.007), (0.08, -0.375, -0.395, 0.005)], ["wa_goose", "wa_white"])
    i = ("wa_grey", "wa_goose", "wa_silver", "wa_slate")
    wings(m, (0.07, 0.045, 0.06), [(0.03, 0.150, -0.120), (0.36, 0.180, -0.080), (0.60, 0.090, -0.070), (0.825, -0.110, -0.110)], 1,
          [i, ("wa_grey", "wa_umber", "wa_slate", "wa_slate"), "wa_umber"])


# ---------------------------------------------------------------- Europe, Africa, the Middle East

STORK = dict(climates=["temperate", "mediterranean", "savanna"], regions=["europe", "africa", "middle-east"])


@wild("animal-stork", "White stork", "A white stork in flight, white with black flight feathers, its red bill and long red legs held out. About 2 m across.",
      ["air"], STORK["climates"], ["open", "marsh", "river", "city"], (1, 20), 11, regions=STORK["regions"])
def stork(m):
    hull(m, [(-0.27, 0.010, 0.030, 0.022), (-0.14, 0.0, 0.080, 0.074), (0.04, -0.006, 0.096, 0.092), (0.18, 0.006, 0.052, 0.054)], "wa_white")
    trailing_legs(m, 0.028, -0.010, -0.20, -0.70, 0.014, "wa_coral")
    at = (0, 0.008, 0.155)
    h = m.child("head", at)
    hull(h, [(0.145, 0.005, 0.052, 0.054), (0.27, 0.004, 0.030, 0.032), (0.44, 0.010, 0.025, 0.027), (0.50, 0.016, 0.031, 0.033), (0.555, 0.010, 0.015, 0.017)],
         "wa_white", at)
    hull(h, [(0.54, 0.010, 0.013, 0.017), (0.73, -0.004, 0, 0)], "wa_coral", at, seg=4)
    tail(m, 0.010, [(0.03, -0.21, -0.21, 0.013), (0.095, -0.34, -0.365, 0.007)], ["wa_white"])
    i = ("wa_white", "wa_black", "wa_white", "wa_black")
    wings(m, (0.06, 0.045, 0.06), [(0.03, 0.160, -0.160), (0.44, 0.205, -0.125), (0.75, 0.120, -0.120)], 1, [i, i],
          fingers=fingers_of(5, 0.75, 0.120, -0.120, 0.26, 0.35))


def trailing_legs(m, x, y, z0, z1, r, mat):
    """A flyer's long legs, held out behind."""
    for _, s in SIDES:
        a, c = r * 0.87, r * 0.5
        loft(m, [[(s * x, y + r, z0), (s * x - a, y - c, z0), (s * x + a, y - c, z0)], [(s * x, y - c, z1)]], [mat], caps=(False, False))


@wild("animal-stork-standing", "White stork, standing", "A white stork standing on long red legs, its black flight feathers folded over the tail. About 1.05 m tall.",
      ["land"], STORK["climates"], ["open", "marsh", "river", "city"], (1, 6), 0.8, regions=STORK["regions"], pose_of="animal-stork")
def stork_standing(m):
    hull(m, [(-0.29, 0.545, 0.028, 0.022), (-0.14, 0.590, 0.080, 0.074, 14), (0.04, 0.640, 0.094, 0.094, 20), (0.16, 0.720, 0.052, 0.060, 45)], "wa_white")
    at = (0, 0.70, 0.13)
    h = m.child("head", at)
    hull(h, [(0.125, 0.690, 0.056, 0.060, 45), (0.200, 0.800, 0.034, 0.038, 70), (0.190, 0.920, 0.027, 0.030, 85), (0.215, 0.985, 0.033, 0.034, 20), (0.270, 0.975, 0.016, 0.019)],
         "wa_white", at)
    hull(h, [(0.255, 0.977, 0.014, 0.019), (0.450, 0.930, 0, 0)], "wa_coral", at, seg=4)
    eyes(h, 0.026, 0.992, 0.228, 0.008, at=at)
    tail(m, 0.55, [(0.03, -0.21, -0.21, 0.014), (0.05, -0.36, -0.37, 0.008)], ["wa_white"])
    folded(m, (0.06, 0.70, 0.08), [(0.12, 0.735, 0.640, 0.078), (-0.06, 0.700, 0.560, 0.108), (-0.24, 0.620, 0.545, 0.072)], (0.010, 0.550, -0.43),
           ["wa_white", ("wa_white", "wa_black"), "wa_black"])
    legs(m, [(0.045, 0.575, -0.02, 0.030), (0.045, 0.440, -0.02, 0.011), (0.045, 0.015, 0.0, 0.010)], ["wa_white", "wa_coral"], foot=0.09, web=0.5)


def raptor(m, k, body, nape, bill):
    """The body, head and hooked bill of a big bird of prey; k: its size, 1 for an eagle of 2.1 m across."""
    hull(m, [(-0.27 * k, 0.010 * k, 0.030 * k, 0.022 * k), (-0.13 * k, 0.0, 0.080 * k, 0.072 * k), (0.06 * k, -0.006 * k, 0.105 * k, 0.095 * k), (0.21 * k, 0.006 * k, 0.066 * k, 0.066 * k)], body)
    at = (0, 0.008 * k, 0.19 * k)
    h = m.child("head", at)
    hull(h, [(0.18 * k, 0.006 * k, 0.061 * k, 0.061 * k), (0.285 * k, 0.018 * k, 0.050 * k, 0.050 * k), (0.330 * k, 0.012 * k, 0.026 * k, 0.030 * k)], nape, at)
    hull(h, [(0.318 * k, 0.012 * k, 0.016 * k, 0.024 * k), (0.350 * k, 0.010 * k, 0.013 * k, 0.021 * k), (0.380 * k, -0.026 * k, 0, 0)], bill, at, seg=4)
    return h


@wild("animal-golden-eagle", "Golden eagle", "A golden eagle soaring, dark brown with a golden neck and long spread wing feathers. About 2.1 m across.",
      ["air"], ["boreal", "temperate", "mediterranean", "desert"], ["rock", "heath", "open", "woods"], (1, 2), 12,
      regions=["europe", "north-america", "middle-east", "east-asia"])
def golden_eagle(m):
    raptor(m, 1.0, "wa_brown", ["wa_gold", "wa_tawny"], ["wa_yellow", "wa_soot"])
    tail(m, 0.010, [(0.035, -0.20, -0.20, 0.014), (0.120, -0.45, -0.47, 0.008), (0.090, -0.50, -0.53, 0.005)], [("wa_goose", "wa_goose"), "wa_umber"])
    i = ("wa_tawny", "wa_brown", "wa_brown", "wa_umber")
    wings(m, (0.07, 0.045, 0.09), [(0.03, 0.190, -0.110), (0.42, 0.255, -0.135), (0.78, 0.160, -0.075)], 1,
          [i, ("wa_brown", "wa_umber", "wa_brown", "wa_goose")], fingers=fingers_of(5, 0.78, 0.160, -0.075, 0.29, 0.25), finger_mat="wa_umber")


@wild("animal-griffon-vulture", "Griffon vulture", "A griffon vulture soaring, sandy with dark flight feathers, a very broad wing, a short tail and a pale head. About 2.6 m across.",
      ["air"], ["mediterranean", "subtropical", "savanna", "desert"], ["rock", "open", "heath"], (2, 12), 11,
      regions=["europe", "africa", "middle-east", "south-asia"])
def griffon(m):
    hull(m, [(-0.30, 0.012, 0.035, 0.025), (-0.15, 0.0, 0.105, 0.095), (0.08, -0.008, 0.135, 0.125), (0.212, 0.003, 0.078, 0.076)], [("wa_umber", "wa_tawny", "wa_tawny"), "wa_tawny", "wa_fawn"])
    at = (0, 0.004, 0.215)
    h = m.child("head", at)
    hull(h, [(0.200, 0.002, 0.095, 0.092), (0.275, 0.004, 0.036, 0.036), (0.375, 0.010, 0.034, 0.038), (0.415, 0.004, 0.020, 0.025)],
         ["wa_white", "wa_cream", "wa_cream"], at, caps=(True, True))
    hull(h, [(0.402, 0.004, 0.014, 0.021), (0.440, 0.0, 0.012, 0.019), (0.462, -0.032, 0, 0)], "wa_slate", at, seg=4)
    tail(m, 0.012, [(0.045, -0.23, -0.23, 0.016), (0.130, -0.38, -0.40, 0.009), (0.07, -0.41, -0.44, 0.005)], ["wa_umber", "wa_umber"])
    i = ("wa_fawn", "wa_umber", "wa_fawn", "wa_umber")
    wings(m, (0.085, 0.055, 0.08), [(0.04, 0.220, -0.190), (0.50, 0.300, -0.230), (0.96, 0.190, -0.160)], 1, [i, i], split=0.45,
          fingers=fingers_of(5, 0.96, 0.190, -0.160, 0.36, 0.2), finger_mat="wa_soot")


@wild("animal-fish-eagle", "African fish eagle", "An African fish eagle in flight, with a white head, breast and tail, chestnut shoulders and black wings. About 2.1 m across.",
      ["air"], ["savanna", "tropical", "subtropical"], ["river", "lake", "marsh", "shore"], (1, 2), 10, regions=["africa"])
def fish_eagle(m):
    raptor(m, 0.92, [("wa_black", "wa_chestnut", "wa_chestnut"), ("wa_black", "wa_chestnut", "wa_chestnut"), "wa_white"], "wa_white", ["wa_yellow", "wa_black"])
    tail(m, 0.010, [(0.035, -0.18, -0.18, 0.014), (0.120, -0.31, -0.33, 0.008), (0.075, -0.345, -0.375, 0.005)], ["wa_white", "wa_white"])
    i = ("wa_chestnut", "wa_black", "wa_chestnut", "wa_black")
    wings(m, (0.065, 0.042, 0.08), [(0.03, 0.190, -0.150), (0.42, 0.250, -0.150), (0.78, 0.165, -0.115)], 1, [i, "wa_black"],
          fingers=fingers_of(5, 0.78, 0.165, -0.115, 0.28, 0.25))


# ---------------------------------------------------------------- the Americas

@wild("animal-bald-eagle", "Bald eagle", "A bald eagle in flight, dark brown with a white head and tail and a heavy yellow bill. About 2.1 m across.",
      ["air"], ["boreal", "temperate", "subtropical"], ["river", "lake", "shore", "sea", "woods"], (1, 4), 12, regions=["north-america"])
def bald_eagle(m):
    raptor(m, 1.0, "wa_umber", "wa_white", "wa_yellow")
    tail(m, 0.010, [(0.035, -0.20, -0.20, 0.014), (0.120, -0.40, -0.42, 0.008), (0.085, -0.445, -0.475, 0.005)], ["wa_white", "wa_white"])
    i = ("wa_brown", "wa_umber", "wa_umber", "wa_brown")
    wings(m, (0.07, 0.045, 0.09), [(0.03, 0.190, -0.140), (0.44, 0.235, -0.135), (0.80, 0.180, -0.110)], 1, [i, i],
          fingers=fingers_of(5, 0.80, 0.180, -0.110, 0.27, 0.2), finger_mat="wa_umber")


@wild("animal-turkey-vulture", "Turkey vulture", "A turkey vulture soaring, black in front and silvery behind when seen from below, with a small red head. About 1.75 m across.",
      ["air"], ["temperate", "subtropical", "tropical", "savanna", "desert"], ["open", "woods", "heath", "rock", "river", "city"], (1, 8), 9,
      regions=["north-america", "latin-america"])
def turkey_vulture(m):
    hull(m, [(-0.22, 0.010, 0.026, 0.018), (-0.11, 0.0, 0.066, 0.060), (0.05, -0.006, 0.084, 0.078), (0.17, 0.002, 0.050, 0.050)], "wa_umber")
    at = (0, 0.0, 0.15)
    h = m.child("head", at)
    hull(h, [(0.145, 0.001, 0.049, 0.049), (0.200, 0.002, 0.024, 0.026), (0.245, 0.004, 0.024, 0.027), (0.275, 0.0, 0.013, 0.016)], ["wa_umber", "wa_red", "wa_red"], at)
    hull(h, [(0.268, 0.0, 0.010, 0.013), (0.290, -0.002, 0.008, 0.012), (0.303, -0.018, 0, 0)], "wa_cream", at, seg=4)
    tail(m, 0.010, [(0.030, -0.16, -0.16, 0.012), (0.085, -0.37, -0.39, 0.007), (0.055, -0.41, -0.43, 0.004)], [("wa_umber", "wa_goose")] * 2)
    i = ("wa_umber", "wa_brown", "wa_soot", "wa_silver")
    wings(m, (0.055, 0.035, 0.05), [(0.025, 0.150, -0.110), (0.36, 0.195, -0.105, 0.02), (0.65, 0.120, -0.085, 0.05)], 1, [i, i], split=0.45,
          fingers=fingers_of(5, 0.65, 0.120, -0.085, 0.235, 0.25), finger_mat="wa_silver")


@wild("animal-condor", "Andean condor", "An Andean condor soaring, black with white panels on its huge wings, a white ruff and a bare head. About 3 m across.",
      ["air"], ["temperate", "mediterranean", "subtropical", "desert"], ["rock", "open", "heath", "shore"], (1, 4), 13, regions=["latin-america"])
def condor(m):
    hull(m, [(-0.36, 0.014, 0.045, 0.030), (-0.18, 0.0, 0.125, 0.115), (0.09, -0.010, 0.155, 0.145), (0.248, 0.0, 0.088, 0.088)], "wa_black")
    at = (0, 0.0, 0.245)
    h = m.child("head", at)
    hull(h, [(0.235, 0.0, 0.106, 0.105), (0.330, 0.0, 0.042, 0.042), (0.435, 0.008, 0.038, 0.044), (0.480, 0.002, 0.021, 0.027)],
         ["wa_white", "wa_pink", "wa_pink"], at, caps=(True, True))
    hull(h, [(0.466, 0.002, 0.015, 0.022), (0.510, 0.0, 0.013, 0.020), (0.535, -0.034, 0, 0)], "wa_cream", at, seg=4)
    tail(m, 0.014, [(0.055, -0.28, -0.28, 0.018), (0.140, -0.52, -0.54, 0.010), (0.09, -0.56, -0.59, 0.005)], ["wa_black", "wa_black"])
    i = ("wa_black", "wa_white", "wa_black", "wa_black")
    wings(m, (0.10, 0.065, 0.10), [(0.05, 0.250, -0.230), (0.60, 0.310, -0.240), (1.12, 0.220, -0.190)], 1,
          [i, ("wa_black", "wa_silver", "wa_black", "wa_soot")], fingers=fingers_of(5, 1.12, 0.220, -0.190, 0.41, 0.2))


@wild("animal-macaw", "Scarlet macaw", "A scarlet macaw in flight, red with yellow and blue wings and a very long pointed tail. About 1 m across.",
      ["air"], ["tropical"], ["woods", "river"], (2, 6), 12, regions=["latin-america"])
def macaw(m):
    hull(m, [(-0.17, 0.006, 0.022, 0.016), (-0.08, 0.0, 0.050, 0.046), (0.05, -0.004, 0.066, 0.062), (0.13, 0.004, 0.050, 0.050)], [("wa_blue", "wa_red", "wa_red"), "wa_red", "wa_red"])
    at = (0, 0.005, 0.115)
    h = m.child("head", at)
    hull(h, [(0.11, 0.003, 0.048, 0.048), (0.180, 0.014, 0.044, 0.046), (0.215, 0.012, 0.026, 0.032)], ["wa_red", ("wa_red", "wa_white", "wa_white")], at)
    hull(h, [(0.205, 0.014, 0.019, 0.030), (0.238, 0.008, 0.015, 0.026), (0.262, -0.036, 0, 0)], ["wa_cream", "wa_black"], at, seg=4)
    tail(m, 0.006, [(0.024, -0.12, -0.12, 0.012), (0.045, -0.28, -0.29, 0.008), (0.006, -0.62, -0.64, 0.003)], [("wa_red", "wa_red"), ("wa_red", "wa_coral")])
    wings(m, (0.045, 0.025, 0.03), [(0.02, 0.095, -0.095), (0.14, 0.115, -0.090), (0.23, 0.125, -0.080), (0.37, 0.070, -0.075), (0.50, -0.060, -0.060)], 2,
          [("wa_red", "wa_blue", "wa_red", "wa_coral"), ("wa_yellow", "wa_blue", "wa_red", "wa_coral"), ("wa_blue", "wa_blue", "wa_red", "wa_coral"), ("wa_blue", "wa_blue", "wa_coral", "wa_coral")])


@wild("animal-toucan", "Toucan", "A toco toucan in flight, black with a white throat and a huge orange bill. About 0.6 m across.",
      ["air"], ["tropical", "savanna"], ["woods", "open", "river"], (1, 5), 9, regions=["latin-america"])
def toucan(m):
    hull(m, [(-0.15, 0.006, 0.020, 0.015), (-0.07, 0.0, 0.048, 0.044), (0.04, -0.004, 0.060, 0.058), (0.10, 0.004, 0.044, 0.046)], [("wa_white", "wa_black", "wa_red"), "wa_black", "wa_black"])
    at = (0, 0.004, 0.09)
    h = m.child("head", at)
    hull(h, [(0.085, 0.003, 0.043, 0.045), (0.150, 0.014, 0.038, 0.042), (0.185, 0.010, 0.022, 0.032)], [("wa_black", "wa_white", "wa_white")] * 2, at)
    hull(h, [(0.172, 0.012, 0.022, 0.034), (0.270, 0.020, 0.018, 0.032), (0.345, 0.002, 0.012, 0.020), (0.385, -0.026, 0, 0)], ["wa_orange", "wa_orange", "wa_black"], at, seg=4)
    eyes(h, 0.034, 0.022, 0.150, 0.012, "wa_blue", at)
    tail(m, 0.006, [(0.022, -0.11, -0.11, 0.010), (0.042, -0.29, -0.295, 0.006)], ["wa_black"])
    wings(m, (0.04, 0.024, 0.02), [(0.018, 0.075, -0.090), (0.15, 0.090, -0.085), (0.25, 0.055, -0.070), (0.30, -0.015, -0.040)], 1,
          ["wa_black", ("wa_black", "wa_black", "wa_black", "wa_soot"), "wa_black"])


# ---------------------------------------------------------------- Asia

@wild("animal-crane", "Red-crowned crane", "A red-crowned crane in flight, white with black inner wing feathers, a black neck and long black legs. About 2.4 m across.",
      ["air"], ["boreal", "temperate"], ["marsh", "river", "open", "lake"], (2, 12), 13, regions=["east-asia"])
def crane(m):
    hull(m, [(-0.31, 0.010, 0.035, 0.025), (-0.16, 0.0, 0.092, 0.086), (0.05, -0.006, 0.110, 0.106), (0.21, 0.006, 0.055, 0.058)], "wa_white")
    trailing_legs(m, 0.032, -0.012, -0.24, -0.86, 0.017, "wa_soot")
    at = (0, 0.008, 0.185)
    h = m.child("head", at)
    hull(h, [(0.175, 0.005, 0.054, 0.057), (0.30, 0.004, 0.030, 0.032), (0.53, 0.012, 0.024, 0.026), (0.61, 0.018, 0.030, 0.032), (0.665, 0.012, 0.014, 0.016)],
         [("wa_white", "wa_soot", "wa_soot"), ("wa_white", "wa_soot", "wa_soot"), ("wa_white", "wa_white", "wa_soot"), ("wa_red", "wa_soot", "wa_soot")], at)
    hull(h, [(0.65, 0.012, 0.012, 0.014), (0.81, 0.002, 0, 0)], "wa_bronze", at, seg=4)
    tail(m, 0.010, [(0.035, -0.25, -0.25, 0.014), (0.105, -0.41, -0.43, 0.008)], ["wa_white"])
    i = ("wa_white", "wa_black", "wa_white", "wa_black")
    wings(m, (0.07, 0.05, 0.07), [(0.035, 0.180, -0.210), (0.52, 0.225, -0.150), (0.90, 0.130, -0.130)], 1, [i, "wa_white"],
          fingers=fingers_of(5, 0.90, 0.130, -0.130, 0.31, 0.35), finger_mat="wa_white")


@wild("animal-crane-standing", "Red-crowned crane, standing", "A red-crowned crane standing, white with a black neck, a red crown and a black bustle over the tail. About 1.5 m tall.",
      ["land"], ["boreal", "temperate"], ["marsh", "river", "open", "lake"], (2, 10), 0.8, regions=["east-asia"], pose_of="animal-crane")
def crane_standing(m):
    hull(m, [(-0.33, 0.760, 0.035, 0.030), (-0.16, 0.820, 0.092, 0.088, 12), (0.05, 0.870, 0.108, 0.108, 18), (0.19, 0.960, 0.056, 0.066, 45)], "wa_white")
    at = (0, 0.94, 0.16)
    h = m.child("head", at)
    hull(h, [(0.155, 0.930, 0.060, 0.066, 45), (0.245, 1.060, 0.034, 0.038, 72), (0.225, 1.340, 0.025, 0.028, 88), (0.255, 1.425, 0.032, 0.034, 20), (0.310, 1.415, 0.015, 0.018)],
         [("wa_white", "wa_soot", "wa_soot"), "wa_soot", ("wa_white", "wa_white", "wa_soot"), ("wa_red", "wa_soot", "wa_soot")], at)
    hull(h, [(0.295, 1.416, 0.013, 0.016), (0.460, 1.385, 0, 0)], "wa_bronze", at, seg=4)
    # The black inner feathers of the folded wings hang over the tail.
    tail(m, 0.775, [(0.055, -0.22, -0.22, 0.030), (0.085, -0.36, -0.36, 0.040), (0.045, -0.47, -0.49, 0.012)], ["wa_black", "wa_black"])
    folded(m, (0.07, 0.94, 0.09), [(0.14, 0.965, 0.870, 0.088), (-0.06, 0.930, 0.780, 0.122), (-0.27, 0.850, 0.760, 0.082)], (0.045, 0.720, -0.46),
           ["wa_white", "wa_white", "wa_black"])
    legs(m, [(0.05, 0.80, -0.02, 0.036), (0.05, 0.60, -0.025, 0.013), (0.05, 0.018, 0.0, 0.011)], ["wa_white", "wa_soot"], foot=0.11, web=0.5)


@wild("animal-peacock", "Peacock", "A peacock standing, blue-necked with a crest and a long green train of eyed feathers lying behind it. About 1.1 m tall and 2.2 m long.",
      ["land"], ["subtropical", "tropical", "savanna"], ["woods", "open", "river", "city"], (1, 5), 0.7, regions=["south-asia"])
def peacock(m):
    hull(m, [(-0.17, 0.500, 0.075, 0.065), (0.07, 0.525, 0.112, 0.110, 18), (0.18, 0.620, 0.066, 0.076, 48)],
         [("wa_train", "wa_peacock", "wa_peacock"), "wa_peacock"])
    at = (0, 0.60, 0.15)
    h = m.child("head", at)
    hull(h, [(0.145, 0.590, 0.070, 0.078, 48), (0.225, 0.740, 0.040, 0.045, 72), (0.225, 0.900, 0.028, 0.031, 85), (0.250, 0.965, 0.032, 0.034, 15), (0.295, 0.955, 0.016, 0.018)],
         ["wa_peacock", "wa_peacock", "wa_peacock", ("wa_peacock", "wa_white", "wa_peacock")], at)
    hull(h, [(0.285, 0.955, 0.011, 0.012), (0.325, 0.940, 0, 0)], "wa_silver", at, seg=4)
    loft(h, [[(0.0, 0.980, 0.262), (0.006, 0.980, 0.240), (-0.006, 0.980, 0.240)], [(0.006, 1.080, 0.250), (0.0, 1.085, 0.190), (-0.006, 1.080, 0.250)]],
         ["wa_peacock"], at, caps=(False, True))
    at = (0.0, 0.520, -0.16)
    t = m.child("tail", at)
    loft(t, [[(0.0, 0.575, -0.12), (0.085, 0.515, -0.12), (0.0, 0.465, -0.12), (-0.085, 0.515, -0.12)],
             [(0.0, 0.440, -0.60), (0.190, 0.350, -0.60), (0.0, 0.335, -0.60), (-0.190, 0.350, -0.60)],
             [(0.0, 0.135, -1.42), (0.240, 0.055, -1.42), (0.0, 0.060, -1.42), (-0.240, 0.055, -1.42)],
             [(0.0, 0.050, -1.80), (0.090, 0.025, -1.74), (0.0, 0.025, -1.80), (-0.090, 0.025, -1.74)]],
         [["wa_train", "wa_bronze", "wa_bronze", "wa_train"]] * 2 + ["wa_bronze"], at, caps=(False, True))
    # The eyes of the train: low blue pyramids on its upper faces.
    for u, z, r in ((0.50, -0.72, 0.045), (0.34, -0.97, 0.050), (0.70, -1.12, 0.050), (0.34, -1.30, 0.052)):
        f = (-0.60 - z) / 0.82
        for _, s in SIDES:
            def on(px, pz, lift=0.0):
                g = (-0.60 - pz) / 0.82
                w, top, edge = 0.190 + 0.05 * g, 0.440 - 0.305 * g, 0.350 - 0.295 * g
                return (s * px, top + (edge - top) * px / w + lift, pz)
            x = u * (0.190 + 0.05 * f)
            loft(t, [[on(x, z + r, 0.004), on(x + r, z - r * 0.6, 0.004), on(x - r, z - r * 0.6, 0.004)], [on(x, z, 0.022)]], ["wa_blue"], at, caps=(False, False))
    folded(m, (0.08, 0.60, 0.09), [(0.13, 0.630, 0.530, 0.098), (-0.05, 0.590, 0.440, 0.128)], (0.070, 0.480, -0.33), [("wa_fawn", "wa_tawny"), "wa_chestnut"])
    legs(m, [(0.055, 0.47, 0.0, 0.050), (0.055, 0.27, -0.03, 0.013), (0.055, 0.018, 0.0, 0.011)], ["wa_fawn", "wa_goose"], foot=0.10, web=0.45)


@wild("animal-parakeet", "Rose-ringed parakeet", "A green parakeet in flight, with a red bill, a dark ring round its neck and a long thin tail. About 0.46 m across.",
      ["air"], ["subtropical", "tropical", "savanna"], ["woods", "open", "city"], (3, 20), 12, regions=["south-asia", "africa"])
def parakeet(m):
    hull(m, [(-0.08, 0.003, 0.012, 0.009), (-0.03, 0.0, 0.025, 0.024), (0.025, -0.002, 0.031, 0.030), (0.062, 0.002, 0.022, 0.022)], "wa_green")
    at = (0, 0.002, 0.055)
    h = m.child("head", at)
    hull(h, [(0.052, 0.002, 0.023, 0.023), (0.066, 0.004, 0.0215, 0.0215), (0.074, 0.005, 0.021, 0.021), (0.092, 0.007, 0.019, 0.020), (0.106, 0.004, 0.009, 0.011)],
         ["wa_green", ("wa_pink", "wa_pink", "wa_black"), "wa_green", "wa_green"], at)
    hull(h, [(0.100, 0.005, 0.008, 0.012), (0.123, -0.013, 0, 0)], "wa_red", at, seg=4)
    tail(m, 0.003, [(0.012, -0.06, -0.06, 0.006), (0.018, -0.13, -0.135, 0.004), (0.004, -0.28, -0.30, 0.002)], ["wa_green", ("wa_teal", "wa_bronze")])
    wings(m, (0.02, 0.012, 0.015), [(0.008, 0.042, -0.042), (0.090, 0.056, -0.032), (0.160, 0.026, -0.032), (0.230, -0.050, -0.050)], 1,
          [("wa_green", "wa_green", "wa_green", "wa_slate"), ("wa_green", "wa_moss", "wa_green", "wa_slate"), ("wa_moss", "wa_moss", "wa_slate", "wa_slate")])


@wild("animal-hornbill", "Great hornbill", "A great hornbill in flight, black with white wing bands, a cream neck and a huge yellow bill with a casque. About 1.6 m across.",
      ["air"], ["tropical", "subtropical"], ["woods"], (1, 6), 10, regions=["south-east-asia", "south-asia"])
def hornbill(m):
    hull(m, [(-0.25, 0.008, 0.036, 0.030), (0.03, -0.006, 0.094, 0.088), (0.17, 0.004, 0.055, 0.056)], [("wa_black", "wa_black", "wa_white"), "wa_black"])
    at = (0, 0.006, 0.15)
    h = m.child("head", at)
    hull(h, [(0.145, 0.004, 0.053, 0.054), (0.290, 0.012, 0.040, 0.042), (0.355, 0.020, 0.042, 0.047), (0.405, 0.016, 0.024, 0.034)], ["wa_cream", "wa_cream", "wa_black"], at)
    hull(h, [(0.390, 0.010, 0.024, 0.036), (0.510, 0.000, 0.017, 0.027), (0.635, -0.060, 0, 0)], ["wa_yellow", "wa_yellow"], at, seg=4)
    hull(h, [(0.325, 0.060, 0, 0), (0.420, 0.062, 0.027, 0.026), (0.490, 0.036, 0.010, 0.010)], "wa_orange", at, seg=4)
    tail(m, 0.010, [(0.035, -0.20, -0.20, 0.014), (0.080, -0.42, -0.425, 0.010), (0.092, -0.50, -0.51, 0.007), (0.085, -0.57, -0.59, 0.005)], ["wa_white", "wa_black", "wa_white"])
    # Black, a white band along the middle, black, and white tips.
    i = ("wa_black", "wa_white", "wa_black", "wa_white")
    wings(m, (0.06, 0.04, 0.05), [(0.03, 0.140, -0.150), (0.38, 0.175, -0.150), (0.62, 0.115, -0.120)], 1, [i, "wa_black"], split=0.55,
          fingers=fingers_of(4, 0.62, 0.115, -0.120, 0.195, 0.3), finger_mat="wa_white")


@wild("animal-fruit-bat", "Fruit bat", "A fruit bat in flight, a big bat with black skin wings, a golden mantle and a fox-like face. About 1.2 m across.",
      ["air"], ["tropical", "subtropical", "savanna"], ["woods", "river", "city"], (4, 30), 7, regions=["south-east-asia", "oceania", "south-asia"])
def fruit_bat(m):
    hull(m, [(-0.13, 0.0, 0.025, 0.018), (-0.03, 0.0, 0.052, 0.045), (0.07, 0.002, 0.048, 0.044), (0.11, 0.004, 0.034, 0.034)], ["wa_umber", ("wa_umber", "wa_umber", "wa_brown"), "wa_gold"])
    bat_head(m, (0, 0.006, 0.105), 0.029, ["wa_gold", "wa_brown"], "wa_umber")
    # The hind feet, held out behind the skin.
    for _, s in SIDES:
        loft(m, [[(s * 0.010, 0.006, -0.11), (s * 0.026, 0.0, -0.11), (s * 0.010, -0.008, -0.11)], [(s * 0.034, 0.0, -0.20)]], ["wa_umber"], caps=(False, False))
    wings(m, (0.035, 0.014, 0.02), [(0.012, 0.070, -0.155), (0.13, 0.095, -0.105), (0.26, 0.150, -0.150), (0.42, 0.105, -0.090), (0.60, -0.120, -0.120)], 2,
          ["wa_soot"] * 4, thick=0.03, split=0.2)


# ---------------------------------------------------------------- Oceania and the warm seas

COCKATOO = ["temperate", "subtropical", "tropical", "savanna"]


@wild("animal-cockatoo", "Sulphur-crested cockatoo", "A sulphur-crested cockatoo in flight, white with a yellow crest, a yellow wash under the wings and a dark bill. About 1 m across.",
      ["air"], COCKATOO, ["woods", "open", "river", "city"], (2, 20), 10, regions=["oceania"])
def cockatoo(m):
    hull(m, [(-0.16, 0.006, 0.022, 0.016), (-0.08, 0.0, 0.052, 0.048), (0.05, -0.004, 0.068, 0.064), (0.12, 0.004, 0.050, 0.050)], "wa_white")
    at = (0, 0.005, 0.105)
    h = m.child("head", at)
    hull(h, [(0.10, 0.003, 0.048, 0.048), (0.165, 0.014, 0.044, 0.046), (0.200, 0.010, 0.022, 0.028)], "wa_white", at)
    hull(h, [(0.190, 0.010, 0.017, 0.026), (0.230, -0.026, 0, 0)], "wa_slate", at, seg=4)
    crest(h, at, (0.050, 0.185), (0.056, 0.130), (0.078, 0.045))
    tail(m, 0.006, [(0.024, -0.12, -0.12, 0.012), (0.070, -0.27, -0.28, 0.006)], [("wa_white", "wa_yellow")])
    i = ("wa_white", "wa_white", "wa_white", "wa_yellow")
    wings(m, (0.045, 0.028, 0.03), [(0.02, 0.095, -0.105), (0.22, 0.125, -0.105), (0.38, 0.085, -0.080), (0.50, -0.020, -0.045)], 1, [i, i, "wa_white"])


def crest(h, at, front, root, tip):
    """A crest of feathers over the crown: (y, z) of its front, its root behind and its tip."""
    loft(h, [[(0.0, front[0], front[1]), (0.013, root[0] - 0.012, root[1]), (-0.013, root[0] - 0.012, root[1])], [(0.0, tip[0], tip[1])]], ["wa_yellow"], at, caps=(True, False))


@wild("animal-cockatoo-standing", "Sulphur-crested cockatoo, standing", "A sulphur-crested cockatoo standing, white with a yellow crest and a dark bill. About 0.42 m tall.",
      ["land"], COCKATOO, ["open", "river", "city"], (1, 20), 0.4, regions=["oceania"], pose_of="animal-cockatoo")
def cockatoo_standing(m):
    hull(m, [(-0.13, 0.068, 0.022, 0.018, 35), (-0.06, 0.118, 0.056, 0.054, 40), (0.01, 0.198, 0.068, 0.066, 50), (0.035, 0.273, 0.050, 0.052, 68)], "wa_white")
    at = (0, 0.263, 0.03)
    h = m.child("head", at)
    hull(h, [(0.030, 0.258, 0.0505, 0.0525, 68), (0.045, 0.328, 0.044, 0.046, 50), (0.090, 0.336, 0.030, 0.034, 5)], "wa_white", at)
    hull(h, [(0.080, 0.338, 0.018, 0.028), (0.108, 0.326, 0.013, 0.020), (0.106, 0.293, 0, 0)], "wa_slate", at, seg=4)
    eyes(h, 0.035, 0.350, 0.066, 0.008, at=at)
    crest(h, at, (0.366, 0.072), (0.370, 0.020), (0.418, -0.060))
    tail(m, 0.070, [(0.022, -0.11, -0.11, 0.009), (0.040, -0.24, -0.25, 0.006)], [("wa_white", "wa_yellow")])
    folded(m, (0.045, 0.258, 0.02), [(0.045, 0.268, 0.193, 0.060), (-0.02, 0.228, 0.108, 0.078)], (0.016, 0.070, -0.20), ["wa_white", "wa_white"])
    legs(m, [(0.032, 0.100, 0.0, 0.028), (0.032, 0.042, 0.005, 0.012), (0.032, 0.012, 0.005, 0.010)], ["wa_white", "wa_slate"], foot=0.05)


@wild("animal-ibis", "Australian white ibis", "An Australian white ibis standing, white with a bare black head, a long curved bill and black plumes over the tail. About 0.65 m tall.",
      ["land"], ["temperate", "subtropical", "tropical", "savanna"], ["marsh", "open", "river", "lake", "shore", "city"], (1, 15), 0.7, regions=["oceania"])
def ibis(m):
    hull(m, [(-0.21, 0.335, 0.024, 0.020), (-0.10, 0.360, 0.062, 0.058, 10), (0.04, 0.390, 0.076, 0.074, 18), (0.13, 0.450, 0.040, 0.046, 45)], "wa_white")
    at = (0, 0.435, 0.11)
    h = m.child("head", at)
    hull(h, [(0.105, 0.430, 0.042, 0.048, 45), (0.170, 0.510, 0.024, 0.027, 62), (0.185, 0.590, 0.020, 0.023, 70), (0.215, 0.625, 0.025, 0.026, 5), (0.255, 0.615, 0.013, 0.016, -15)],
         ["wa_white", "wa_black", "wa_black", "wa_black"], at)
    hull(h, [(0.245, 0.618, 0.011, 0.014, -15), (0.335, 0.575, 0.009, 0.010, -38), (0.385, 0.480, 0, 0)], "wa_soot", at, seg=4)
    tail(m, 0.340, [(0.040, -0.14, -0.14, 0.024), (0.055, -0.24, -0.25, 0.024), (0.020, -0.31, -0.32, 0.008)], ["wa_black", "wa_black"])
    folded(m, (0.05, 0.44, 0.07), [(0.10, 0.455, 0.385, 0.062), (-0.03, 0.430, 0.330, 0.086)], (0.030, 0.360, -0.23), ["wa_white", "wa_white"])
    legs(m, [(0.035, 0.35, -0.01, 0.026), (0.035, 0.225, -0.02, 0.010), (0.035, 0.012, 0.0, 0.008)], ["wa_white", "wa_soot"], foot=0.08, web=0.5)


@wild("animal-frigatebird", "Frigatebird", "A frigatebird gliding over a warm sea, black with long narrow angled wings, a deeply forked tail and a red throat. About 2.2 m across.",
      ["air"], ["tropical", "subtropical"], ["sea", "shore"], (1, 8), 10)
def frigatebird(m):
    hull(m, [(-0.22, 0.008, 0.024, 0.016), (-0.10, 0.0, 0.056, 0.050), (0.05, -0.005, 0.070, 0.066), (0.15, 0.004, 0.042, 0.042)], "wa_black")
    at = (0, 0.005, 0.13)
    h = m.child("head", at)
    hull(h, [(0.125, 0.004, 0.040, 0.040), (0.230, 0.012, 0.033, 0.034), (0.265, 0.008, 0.015, 0.018)], [("wa_black", "wa_red", "wa_red"), "wa_black"], at)
    hull(h, [(0.255, 0.008, 0.011, 0.014), (0.355, 0.002, 0.008, 0.009), (0.375, -0.018, 0, 0)], "wa_silver", at, seg=4)
    tail(m, 0.008, [(0.022, -0.16, -0.16, 0.011), (0.045, -0.30, -0.25, 0.007)], ["wa_black"], spikes=[(0.012, 0.043, -0.27, 0.120, -0.62)], spike_mat="wa_black")
    i = ("wa_black", "wa_soot", "wa_black", "wa_soot")
    wings(m, (0.05, 0.03, 0.05), [(0.02, 0.110, -0.060), (0.46, 0.270, 0.080), (0.72, 0.175, 0.030), (1.10, -0.130, -0.130)], 1, [i, i, "wa_black"], split=0.45)
