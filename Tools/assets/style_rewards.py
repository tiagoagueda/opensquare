#!/usr/bin/env python3
"""Generates the base game's rewards for a city's playing style (issue #659).

    python3 Tools/assets/style_rewards.py [--root FOLDER] [--list]

core.style-rewards: what the achievements of the three playing styles unlock
(core.achievements, docs/ACHIEVEMENTS.md "Playing styles"): for each style, a
landmark and three pieces for its streets and squares. They look good and do
nothing better than what is open to everyone, so a player without them
misses no tool.

  transit    interchange-hall (landmark), tram-monument, wheelset-sculpture,
             platform-clock
  green      great-glasshouse (landmark), flower-clock, insect-hotel,
             rain-garden
  walkable   lookout-spiral (landmark), compass-paving, pergola-walk,
             chess-tables

Original, generic designs of no country: no words, numerals, marks or logos.
Real sizes and materials: glulam and steel, white-painted iron and glass,
weathering steel, granite. The clocks' hands stand evenly to either side of
the hour (the game mirrors a model's X, and a mirrored clock must still read
as one).

Conventions: centred on the bounds, standing on y = 0, front +Z. The props are
props; the landmarks are landmarks. Writes
Assets/StreamingAssets/Packages/core.style-rewards/ like the other generators:
true 1:1 metric scale, sizes measured from the model, the same bytes on every
run. Original work, MIT like the rest of the repository.
"""

import argparse
import math
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from lowpoly import Mesh, write_glb  # noqa: E402
from europe_starter import REPO, write_metas  # noqa: E402
import landmark_blueprints  # noqa: E402
from europe_city import asset_toml  # noqa: E402
from europe_parks import bench, centre, strip  # noqa: E402  (and its park materials)

lowpoly.MATERIALS.update({
    "corten": (0.44, 0.23, 0.13, 0.3, 0.85),
    "glulam": (0.70, 0.52, 0.33, 0.0, 0.7),
    "iron_white": (0.90, 0.91, 0.89, 0.2, 0.45),
    "petal_red": (0.78, 0.16, 0.18, 0.0, 0.85),
    "petal_yellow": (0.94, 0.78, 0.20, 0.0, 0.85),
    "petal_violet": (0.48, 0.32, 0.62, 0.0, 0.85),
    "petal_white": (0.95, 0.94, 0.90, 0.0, 0.85),
    "bamboo_end": (0.80, 0.66, 0.40, 0.0, 0.85),
    "rail_steel": (0.40, 0.36, 0.33, 0.7, 0.45),
})

PACK_ID = "core.style-rewards"
VERSION = "1.0.0"
SCRIPT = "Tools/assets/style_rewards.py"
PACK = dict(
    name="Playing-style rewards",
    description="A landmark and three street pieces for each playing style, opened by the achievements of transit, green and walkable cities.",
    comment="Rewards of the transit, green and walkable achievements: an interchange hall, a glasshouse, a lookout and nine street pieces.",
    assets=[])


def asset(id, name, description, type="prop", icon="landmark", storeys=1, jobs=0, visitors=0, depth_m=0.3, footing=None):
    """Registers a builder fn(m)."""
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type=type, zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=visitors, basement_levels=0, depth_m=depth_m,
            footing=footing, centred=True, icon=icon, props_menu=type == "prop", build=fn))
        return fn
    return wrap


# ---------------------------------------------------------------- helpers

def on_circle(r, turn):
    """The (x, z) at radius r and a share of a turn, from +Z round towards +X."""
    a = 2 * math.pi * turn
    return r * math.sin(a), r * math.cos(a)


def arch_points(half, spring, rise, seg):
    """Points (x, y) of an arch from -half to +half, springing at `spring`, half an ellipse of height `rise`."""
    pts = []
    for i in range(seg + 1):
        a = math.pi * i / seg
        pts.append((-half * math.cos(a), spring + rise * math.sin(a)))
    return pts


def vault(m, mat, pts, z0, z1, thick):
    """A curved shell along Z over the points of an arch: one slab a step."""
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        p = [(xa, ya, z0), (xb, yb, z0), (xb, yb, z1), (xa, ya, z1),
             (xa, ya + thick, z0), (xb, yb + thick, z0), (xb, yb + thick, z1), (xa, ya + thick, z1)]
        m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def rib(m, mat, pts, z, t):
    """An arch rib at z through the points."""
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        m.beam(mat, (xa, ya, z), (xb, yb, z), t)


def clock_face(m, x, y, z, r, back=False):
    """A plain round clock face looking to +z (or -z): twelve marks and two hands, evenly to either side of the hour."""
    s = -1.0 if back else 1.0
    m.tube("light_warm", (x, y, z), (x, y, z + s * 0.06), r, r, seg=24)
    for i in range(12):
        dx, dy = on_circle(r * 0.86, i / 12.0)
        t = r * (0.10 if i % 3 == 0 else 0.06)
        m.box("paint_black", x + dx - t / 2, x + dx + t / 2, y + dy - t / 2, y + dy + t / 2, min(z + s * 0.05, z + s * 0.08), max(z + s * 0.05, z + s * 0.08))
    for turn, reach, t in ((-1.0 / 6.0, 0.52, 0.09), (1.0 / 6.0, 0.76, 0.06)):
        dx, dy = on_circle(r * reach, turn)
        m.beam("paint_black", (x, y, z + s * 0.09), (x + dx, y + dy, z + s * 0.09), r * t)


def shrub(m, x, z, r, h, leaf="leaf_green", y=0.0):
    m.ellipsoid(leaf, x, y + h / 2, z, r, h / 2, r, seg=7, rings=4)


# ---------------------------------------------------------------- transit

@asset("interchange-hall", "Interchange hall",
       "A great open hall where every line meets: a glass vault 60 m long on timber arches, a slim clock tower at its front and benches along its granite floor.",
       type="landmark", icon="train-front", storeys=3, jobs=30, visitors=2000, depth_m=2.5)
def interchange_hall(m):
    half, length = 17.0, 60.0
    m.box("granite_light", -20.0, 20.0, 0.0, 0.3, -32.0, 37.0)
    pts = arch_points(half, 3.0, 12.5, 14)
    n = 11
    for i in range(n):
        z = -length / 2 + length * i / (n - 1)
        rib(m, "glulam", pts, z, 0.55)
        for s in (-1, 1):
            m.cbox("concrete_light", s * half, z, 1.3, 1.1, 0.3, 3.0)
    # Glass between the ribs, solar cells along the crown.
    outer = [(x * 1.02, y + 0.35) for x, y in pts]
    vault(m, "glass", outer[1:6], -length / 2 - 1.0, length / 2 + 1.0, 0.08)
    vault(m, "solar", outer[5:10], -length / 2 - 1.0, length / 2 + 1.0, 0.12)
    vault(m, "glass", outer[9:14], -length / 2 - 1.0, length / 2 + 1.0, 0.08)
    for x, y in (pts[3], pts[7], pts[11]):
        m.beam("steel", (x, y, -length / 2), (x, y, length / 2), 0.22)
    # Two island rows of benches and light posts.
    for s in (-1, 1):
        for k in range(5):
            z = -22.0 + k * 11.0
            m.cbox("granite_dark", s * 6.0, z, 0.7, 4.0, 0.3, 0.72)
            m.cbox("timber", s * 6.0, z, 0.8, 4.0, 0.72, 0.78)
            m.tube("steel", (s * 6.0, 0.3, z + 4.2), (s * 6.0, 4.6, z + 4.2), 0.07, 0.05, seg=8)
            m.ellipsoid("light_warm", s * 6.0, 4.8, z + 4.2, 0.24, 0.24, 0.24, seg=8, rings=5)
    # The clock tower at a front corner, clear of the vault.
    tx, tz, w = 17.5, 34.4, 3.4
    m.cbox("brick_brown", tx, tz, w, w, 0.3, 24.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("limestone", tx + sx * w / 2, tz + sz * w / 2, 0.5, 0.5, 0.3, 24.4)
    m.cbox("limestone", tx, tz, w + 0.9, w + 0.9, 24.0, 24.6)
    m.cbox("limestone", tx, tz, w, w, 24.6, 28.2)
    clock_face(m, tx, 26.4, tz + w / 2, 1.45)
    clock_face(m, tx, 26.4, tz - w / 2, 1.45, back=True)
    m.pyramid_roof("copper_green", tx - w / 2 - 0.4, tx + w / 2 + 0.4, tz - w / 2 - 0.4, tz + w / 2 + 0.4, 28.2, 3.6)


@asset("tram-monument", "Old tram on a plinth",
       "A small two-axle tram of a century ago, retired onto a length of its own track on a granite plinth among flowers.",
       icon="tram-front", depth_m=0.6)
def tram_monument(m):
    m.box("granite_dark", -2.2, 2.2, 0.0, 0.45, -5.2, 5.2)
    m.box("soil", -2.0, 2.0, 0.45, 0.5, -5.0, 5.0)
    for i in range(9):
        z = -4.4 + i * 1.1
        m.cbox("timber_dark", 0.0, z, 2.3, 0.24, 0.45, 0.6)
    for s in (-1, 1):
        m.box("rail_steel", s * 0.7525 - 0.035, s * 0.7525 + 0.035, 0.6, 0.76, -5.0, 5.0)
        for i in range(8):
            shrub(m, s * 1.75, -4.4 + i * 1.25, 0.24, 0.42, ("petal_red", "petal_yellow")[i % 2], y=0.45)
    y = 0.76
    for z in (-1.0, 1.0):
        for s in (-1, 1):
            m.wheel("iron", s * 0.74, y + 0.38, z, 0.38, 0.11, seg=14)
        m.tube("iron", (-0.8, y + 0.38, z), (0.8, y + 0.38, z), 0.06, 0.06, seg=8)
    m.box("iron", -0.62, 0.62, y + 0.42, y + 0.72, -1.7, 1.7)
    # The body: a saloon between two open platforms.
    m.box("paint_black", -1.0, 1.0, y + 0.72, y + 0.86, -3.7, 3.7)
    m.box("red_paint", -1.02, 1.02, y + 0.86, y + 1.62, -2.3, 2.3)
    m.box("trim_white", -1.03, 1.03, y + 1.62, y + 1.70, -2.32, 2.32)
    m.box("window", -0.97, 0.97, y + 1.70, y + 2.50, -2.24, 2.24)
    for i in range(6):
        z = -2.25 + i * 0.9
        for s in (-1, 1):
            m.cbox("trim_white", s * 0.98, z, 0.09, 0.10, y + 1.70, y + 2.50)
    m.box("trim_white", -1.02, 1.02, y + 2.50, y + 2.72, -2.3, 2.3)
    for f in (-1, 1):
        za, zb = sorted((f * 3.62, f * 3.70))
        m.box("red_paint", -0.85, 0.85, y + 0.86, y + 1.75, za, zb)
        for s in (-1, 1):
            m.beam("trim_white", (s * 0.85, y + 0.86, f * 3.6), (s * 0.85, y + 2.72, f * 3.6), 0.08)
        m.tube("light_warm", (0.0, y + 1.45, f * 3.70), (0.0, y + 1.45, f * 3.80), 0.13, 0.13, seg=12)
    m.box("concrete_light", -1.08, 1.08, y + 2.72, y + 2.84, -3.8, 3.8)
    m.box("trim_white", -0.55, 0.55, y + 2.84, y + 3.10, -2.2, 2.2)
    m.box("concrete_light", -0.62, 0.62, y + 3.10, y + 3.17, -2.3, 2.3)
    m.tube("iron", (0.0, y + 3.17, 0.4), (0.0, y + 4.0, -2.4), 0.035, 0.025, seg=6)  # the trolley pole, tied down


@asset("wheelset-sculpture", "Wheelset sculpture",
       "A railway wheelset stood on a granite block, its axle rising from a wheel laid flat, as a square's reminder of what built it.",
       icon="train-front", depth_m=0.5)
def wheelset_sculpture(m):
    m.cbox("granite_light", 0, 0, 1.9, 1.9, 0.0, 0.25)
    m.cbox("granite_dark", 0, 0, 1.5, 1.5, 0.25, 0.95)
    y = 0.95
    m.frustum("rail_steel", 0, 0, 0.52, 0.52, y, y + 0.04, seg=24)            # the flange
    m.frustum("rail_steel", 0, 0, 0.46, 0.45, y + 0.04, y + 0.17, seg=24)     # the tread
    m.frustum("corten", 0, 0, 0.17, 0.14, y + 0.17, y + 0.32, seg=16)
    m.frustum("corten", 0, 0, 0.09, 0.09, y + 0.32, y + 1.34, seg=14)
    m.frustum("corten", 0, 0, 0.14, 0.17, y + 1.34, y + 1.49, seg=16)
    m.frustum("rail_steel", 0, 0, 0.45, 0.46, y + 1.49, y + 1.62, seg=24)
    m.frustum("rail_steel", 0, 0, 0.52, 0.52, y + 1.62, y + 1.66, seg=24)
    m.frustum("steel", 0, 0, 0.08, 0.08, y + 1.66, y + 1.86, seg=14)


@asset("platform-clock", "Platform clock",
       "A two-faced lit clock on a cast-iron column, as platforms and squares have had since the railways set the time.",
       icon="clock", depth_m=0.8, footing=(0.6, 0.6))
def platform_clock(m):
    m.frustum("granite_dark", 0, 0, 0.34, 0.32, 0.0, 0.18, seg=8)
    m.frustum("green_paint", 0, 0, 0.21, 0.15, 0.18, 0.85, seg=8)
    m.frustum("gilt", 0, 0, 0.16, 0.16, 0.85, 0.91, seg=8)
    m.frustum("green_paint", 0, 0, 0.085, 0.06, 0.91, 3.35, seg=10)
    m.frustum("gilt", 0, 0, 0.10, 0.10, 3.35, 3.41, seg=8)
    m.tube("green_paint", (0, 3.86, -0.13), (0, 3.86, 0.13), 0.47, 0.47, seg=24)
    clock_face(m, 0.0, 3.86, 0.11, 0.41)
    clock_face(m, 0.0, 3.86, -0.11, 0.41, back=True)
    m.frustum("gilt", 0, 0, 0.07, 0.0, 4.32, 4.55, seg=8)


# ---------------------------------------------------------------- green

@asset("great-glasshouse", "Great glasshouse",
       "A palm house of white iron and curved glass on a stone base: a central dome between two long vaults, with full-grown palms inside.",
       type="landmark", icon="sprout", storeys=3, jobs=12, visitors=600, depth_m=2.0)
def great_glasshouse(m):
    m.box("limestone", -28.0, 28.0, 0.0, 0.5, -11.0, 11.0)
    m.box("soil", -26.8, 26.8, 0.5, 0.62, -7.2, 7.2)
    # Two vaults along X: built along Z, then turned a quarter.
    side = Mesh()
    pts = arch_points(7.5, 2.4, 7.0, 12)
    for z0, z1 in ((-27.0, -9.5), (9.5, 27.0)):
        vault(side, "glass", pts, z0, z1, 0.06)
        for i in range(8):
            rib(side, "iron_white", [(x * 1.01, y + 0.08) for x, y in pts], z0 + (z1 - z0) * i / 7.0, 0.13)
        for s in (-1, 1):
            side.box("limestone", s * 7.5 - 0.25, s * 7.5 + 0.25, 0.5, 1.3, z0, z1)
            side.box("glass", s * 7.5 - 0.04, s * 7.5 + 0.04, 1.3, 2.4, z0, z1)
        end = z0 if z0 < 0 else z1
        for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
            side.solid("glass", [(xa, 0.5, end - 0.03), (xb, 0.5, end - 0.03), (xb, yb, end - 0.03), (xa, ya, end - 0.03),
                                 (xa, 0.5, end + 0.03), (xb, 0.5, end + 0.03), (xb, yb, end + 0.03), (xa, ya, end + 0.03)],
                       [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
            side.beam("iron_white", (xb, 0.5, end), (xb, yb, end), 0.10)
        side.beam("iron_white", (0.0, 9.5, z0), (0.0, 9.5, z1), 0.24)
    for mat, (pos, nor, idx) in side.parts.items():
        p, n, i = m._part(mat)
        base = len(p)
        p.extend((z, y, 0.0 - x) for x, y, z in pos)     # a turn about Y keeps the winding
        n.extend((z, y, 0.0 - x) for x, y, z in nor)
        i.extend(base + k for k in idx)
    # The dome on its drum: rings of glass between sixteen ribs.
    seg = 16
    m.frustum("limestone", 0, 0, 10.0, 10.0, 0.5, 1.4, seg=seg)
    profile = [(9.8, 1.4), (9.8, 6.0), (9.2, 9.0), (7.4, 12.0), (4.6, 14.2), (1.7, 15.2)]
    for (r0, y0), (r1, y1) in zip(profile, profile[1:]):
        m.frustum("glass", 0, 0, r0, r1, y0, y1, seg=seg)
        for i in range(seg):
            xa, za = on_circle(r0 * 1.006, i / seg)
            xb, zb = on_circle(r1 * 1.006, i / seg)
            m.beam("iron_white", (xa, y0, za), (xb, y1, zb), 0.16)
    m.frustum("iron_white", 0, 0, 1.9, 1.9, 15.2, 15.5, seg=seg)
    m.frustum("glass", 0, 0, 1.5, 1.5, 15.5, 17.2, seg=8)
    m.frustum("iron_white", 0, 0, 1.8, 0.0, 17.2, 19.4, seg=8)
    # The porch at the front.
    m.box("limestone", -2.6, 2.6, 0.5, 4.2, 9.0, 11.0)
    m.box("window", -1.4, 1.4, 0.5, 3.2, 10.98, 11.06)
    m.gable_roof("iron_white", -2.9, 2.9, 8.8, 11.3, 4.2, 1.3, along="z")
    # Palms and beds inside, seen through the glass.
    for x, h in ((-22.0, 5.0), (-16.0, 6.0), (0.0, 10.0), (16.0, 6.0), (22.0, 5.0)):
        m.tube("bark_palm", (x, 0.6, 0.0), (x, h, 0.0), 0.20, 0.13, seg=7)
        for k in range(8):
            dx, dz = on_circle(h * 0.30, k / 8.0)
            m.beam("leaf_palm", (x, h, 0.0), (x + dx, h + 0.35, dz), 0.16)
            m.beam("leaf_palm", (x + dx, h + 0.35, dz), (x + dx * 1.7, h - 0.5, dz * 1.7), 0.11)
    for i in range(9):
        for s in (-1, 1):
            shrub(m, -24.0 + i * 6.0, s * 4.6, 1.1, 1.5, ("leaf_green", "leaf_dark", "leaf_light")[i % 3], y=0.6)


@asset("flower-clock", "Flower clock",
       "A clock laid out in flowers on a gentle slope, 6 m across, its two hands over beds of red, yellow and violet.",
       icon="flower-2", depth_m=0.5)
def flower_clock(m):
    # A wedge of lawn tilted to the front, the dial on it.
    d, w, low, high = 7.0, 7.6, 0.25, 2.0
    p = [(-w / 2, 0.0, -d / 2), (w / 2, 0.0, -d / 2), (w / 2, 0.0, d / 2), (-w / 2, 0.0, d / 2),
         (-w / 2, high, -d / 2), (w / 2, high, -d / 2), (w / 2, low, d / 2), (-w / 2, low, d / 2)]
    m.solid("grass", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    slope = (high - low) / d
    norm = math.sqrt(1.0 + slope * slope)
    up = (0.0, 1.0 / norm, slope / norm)

    def at(x, t, lift):
        """A point of the dial's plane: x across, t up the slope from its middle, lift metres off it."""
        z = -t / norm
        y = (high + low) / 2 + t * slope / norm
        return (x + up[0] * lift, y + up[1] * lift, z + up[2] * lift)

    m.tube("granite_light", at(0, 0, -0.05), at(0, 0, 0.10), 3.05, 3.05, seg=36)
    m.tube("petal_violet", at(0, 0, 0.05), at(0, 0, 0.22), 2.85, 2.80, seg=36)
    m.tube("leaf_light", at(0, 0, 0.10), at(0, 0, 0.26), 2.05, 2.00, seg=36)
    m.tube("petal_yellow", at(0, 0, 0.12), at(0, 0, 0.30), 0.75, 0.70, seg=20)
    for i in range(12):
        x, t = on_circle(2.43, i / 12.0)
        r = 0.30 if i % 3 == 0 else 0.19
        m.tube("petal_white" if i % 3 == 0 else "petal_red", at(x, t, 0.10), at(x, t, 0.36), r, r * 0.8, seg=10)
    for turn, reach, thick in ((-1.0 / 6.0, 1.45, 0.17), (1.0 / 6.0, 2.15, 0.12)):
        x, t = on_circle(reach, turn)
        m.beam("iron_white", at(0, 0, 0.48), at(x, t, 0.48), thick)
    m.tube("gilt", at(0, 0, 0.30), at(0, 0, 0.60), 0.13, 0.13, seg=12)


@asset("insect-hotel", "Insect hotel",
       "A timber frame of bored logs, bamboo, bricks and straw under a planted roof, where solitary bees and ladybirds nest.",
       icon="flower-2", depth_m=0.4)
def insect_hotel(m):
    for x in (-1.0, 0.0, 1.0):
        m.cbox("timber_dark", x, 0.0, 0.10, 0.42, 0.0, 2.1)
    m.box("timber_dark", -0.95, 0.95, 0.35, 2.1, -0.20, -0.17)       # the back
    shelves = (0.35, 0.95, 1.52, 2.1)
    for y in shelves:
        m.box("timber", -1.04, 1.04, y - 0.03, y + 0.03, -0.205, 0.205)   # just inside the posts
    for col, x0 in enumerate((-0.95, 0.05)):
        for row in range(3):
            y0, y1 = shelves[row] + 0.03, shelves[row + 1] - 0.03
            kind = (col + row) % 3
            if kind == 0:         # bamboo ends
                for i in range(9):
                    for k in range(int((y1 - y0) / 0.1)):
                        m.tube("bamboo_end", (x0 + 0.05 + i * 0.1, y0 + 0.05 + k * 0.1, -0.15), (x0 + 0.05 + i * 0.1, y0 + 0.05 + k * 0.1, 0.17), 0.045, 0.045, seg=6)
            elif kind == 1:       # bored logs
                for i in range(3):
                    x = x0 + 0.16 + i * 0.29
                    m.tube("bark", (x, (y0 + y1) / 2, -0.15), (x, (y0 + y1) / 2, 0.16), 0.14, 0.14, seg=10)
                    m.tube("timber", (x, (y0 + y1) / 2, 0.15), (x, (y0 + y1) / 2, 0.18), 0.12, 0.12, seg=10)
                    for k in range(5):
                        dx, dy = on_circle(0.07, k / 5.0)
                        m.tube("paint_black", (x + dx, (y0 + y1) / 2 + dy, 0.17), (x + dx, (y0 + y1) / 2 + dy, 0.186), 0.012, 0.012, seg=5)
            else:                 # bricks and straw
                m.box("wicker", x0, x0 + 0.9, y0, y1, -0.15, 0.12)
                for i in range(3):
                    m.cbox("brick_red", x0 + 0.15 + i * 0.3, 0.05, 0.22, 0.22, y0, y0 + 0.2)
    m.gable_roof("timber_dark", -1.3, 1.3, -0.42, 0.42, 2.13, 0.38)
    m.gable_roof("leaf_light", -1.26, 1.26, -0.36, 0.36, 2.20, 0.40)
    for i in range(6):
        shrub(m, -1.0 + i * 0.4, 0.42, 0.17, 0.40, ("petal_yellow", "petal_violet", "leaf_green")[i % 3])


@asset("rain-garden", "Rain garden",
       "A sunken bed of reeds, grasses and flowers that takes the street's rain, with a granite edge, stepping stones and a small footbridge.",
       icon="sprout", depth_m=1.0)
def rain_garden(m):
    hx, hz = 5.0, 2.0
    for s in (-1, 1):
        m.box("granite_light", -hx, hx, 0.0, 0.16, s * hz - 0.12, s * hz + 0.12)
        m.box("granite_light", s * hx - 0.12, s * hx + 0.12, 0.0, 0.16, -hz - 0.12, hz + 0.12)
    m.box("soil", -hx + 0.1, hx - 0.1, 0.0, 0.05, -hz + 0.1, hz - 0.1)
    m.ellipsoid("water", -2.3, 0.05, 0.0, 1.9, 0.03, 0.9, seg=14, rings=3)
    for i in range(7):
        x, z = on_circle(1.0, i / 7.0)
        m.ellipsoid("stone", -2.3 + x * 2.0, 0.07, z * 1.0, 0.18, 0.12, 0.15, seg=6, rings=4)
    for i in range(60):
        x = -4.6 + (i * 0.618034 % 1.0) * 9.2
        z = -1.65 + (i * 0.7548777 % 1.0) * 3.3
        if abs(x - 1.2) < 0.95 or (abs(x + 2.3) < 1.9 and abs(z) < 0.95):
            continue                                   # the bridge and the pool stay clear
        if i % 3 == 0:
            for k in range(5):
                dx, dz = on_circle(0.16, k / 5.0)
                m.beam("reed", (x + dx * 0.3, 0.05, z + dz * 0.3), (x + dx, 0.95 + 0.07 * k, z + dz), 0.035)
        else:
            shrub(m, x, z, 0.26, 0.42, ("leaf_light", "petal_violet", "petal_yellow", "leaf_green")[i % 4], y=0.05)
    # The footbridge across.
    for s in (-1, 1):
        m.box("corten", 1.2 + s * 0.62 - 0.03, 1.2 + s * 0.62 + 0.03, 0.10, 0.34, -hz - 0.3, hz + 0.3)
    for i in range(20):
        z = -hz - 0.2 + i * (2 * hz + 0.4) / 19.0
        m.cbox("timber", 1.2, z, 1.18, 0.17, 0.26, 0.31)


# ---------------------------------------------------------------- walkable

@asset("lookout-spiral", "Lookout spiral",
       "A walk into the sky: a ramp climbs in five easy turns round a slender steel lattice to a ring platform 28 m above the town.",
       type="landmark", icon="footprints", storeys=5, jobs=4, visitors=300, depth_m=4.0)
def lookout_spiral(m):
    m.frustum("granite_light", 0, 0, 15.0, 15.0, 0.0, 0.2, seg=40)
    turns, top, steps = 5, 28.0, 160
    r0, r1, half = 12.0, 8.7, 1.25        # it ends beside the platform, so nothing hangs over it

    def ramp(i):
        t = i / steps
        r = r0 + (r1 - r0) * t
        return t, r, 0.2 + (top - 0.2) * t

    def edge(i, r, y):
        x, z = on_circle(r, turns * i / steps)
        return (x, y, z)

    for i in range(steps):
        _, ra, ya = ramp(i)
        _, rb, yb = ramp(i + 1)
        p = [edge(i, ra - half, ya - 0.18), edge(i, ra + half, ya - 0.18), edge(i + 1, rb + half, yb - 0.18), edge(i + 1, rb - half, yb - 0.18),
             edge(i, ra - half, ya), edge(i, ra + half, ya), edge(i + 1, rb + half, yb), edge(i + 1, rb - half, yb)]
        m.solid("timber", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for side in (-1, 1):
            if side < 0 and i == steps - 1:
                continue                               # the way onto the platform
            m.beam("corten", edge(i, ra + side * half, ya + 1.1), edge(i + 1, rb + side * half, yb + 1.1), 0.07)
            m.beam("corten", edge(i, ra + side * half, ya - 0.1), edge(i + 1, rb + side * half, yb - 0.1), 0.16)
            if i % 2 == 0:
                m.beam("steel", edge(i, ra + side * half, ya), edge(i, ra + side * half, ya + 1.1), 0.04)
    # The lattice: eight legs leaning in, tied by rings.
    legs = 8

    def leg(k, y):
        x, z = on_circle(9.2 - 3.7 * y / top, k / legs)
        return (x, y, z)

    levels = [0.2 + (top - 0.4) * i / 7.0 for i in range(8)]
    for k in range(legs):
        m.beam("corten", leg(k, 0.2), leg(k, top), 0.34)
        for a, b in zip(levels, levels[1:]):
            m.beam("corten", leg(k, a), leg(k + 1, b), 0.12)
            m.beam("corten", leg(k + 1, a), leg(k, b), 0.12)
        for y in levels[1:]:
            m.beam("corten", leg(k, y), leg(k + 1, y), 0.18)
    # Brackets from the legs to the ramp, wherever it passes one; a rail across its upper end.
    for i in range(4, steps, steps // (turns * legs)):
        _, r, y = ramp(i)
        m.beam("corten", leg(i * turns * legs // steps, max(0.2, y - 1.2)), edge(i, r + half * 0.8, y - 0.26), 0.14)
    m.beam("corten", edge(steps, r1 - half, top + 1.1), edge(steps, r1 + half, top + 1.1), 0.07)
    # The platform and its railing.
    seg = 32
    m.frustum("steel", 0, 0, 7.0, 7.4, top - 0.35, top - 0.02, seg=seg)
    m.frustum("timber", 0, 0, 7.4, 7.4, top - 0.02, top + 0.06, seg=seg)
    for i in range(seg):
        # The ramp arrives at the gap, just left of the front.
        if i == seg - 1:
            continue
        xa, za = on_circle(7.3, i / seg)
        xb, zb = on_circle(7.3, (i + 1) / seg)
        m.beam("corten", (xa, top + 1.16, za), (xb, top + 1.16, zb), 0.08)
        m.beam("steel", (xa, top + 0.06, za), (xa, top + 1.16, za), 0.05)
    m.tube("steel", (0, top, 0), (0, top + 5.5, 0), 0.12, 0.05, seg=8)
    m.ellipsoid("beacon_red", 0, top + 5.6, 0, 0.14, 0.14, 0.14, seg=8, rings=5)


@asset("compass-paving", "Compass paving",
       "A round of paving 12 m across with a compass rose of pale and dark stone in warm granite, for the middle of a square.",
       icon="grid-3x3", depth_m=0.3)
def compass_paving(m):
    m.frustum("granite_dark", 0, 0, 6.0, 6.0, 0.0, 0.05, seg=48)
    m.frustum("paving", 0, 0, 5.6, 5.6, 0.0, 0.056, seg=48)
    m.frustum("basalt", 0, 0, 4.3, 4.3, 0.0, 0.060, seg=48)
    m.frustum("limestone", 0, 0, 4.1, 4.1, 0.0, 0.064, seg=48)

    def point(turn, reach, waist, y):
        """One ray of the rose: a dark and a pale half either side of its middle."""
        tip = on_circle(reach, turn)
        for s, mat in ((-1, "basalt"), (1, "granite_light")):
            w = on_circle(waist, turn + s / 16.0)
            pts = [(0.0, 0.0, 0.0), (w[0], 0.0, w[1]), (tip[0], 0.0, tip[1]), (0.0, y, 0.0), (w[0], y, w[1]), (tip[0], y, tip[1])]
            m.solid(mat, pts, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])

    for i in range(4):
        point(i / 4.0 + 0.125, 3.0, 0.9, 0.072)
    for i in range(4):
        point(i / 4.0, 5.3 if i == 0 else 4.0, 1.1, 0.080)
    m.frustum("gilt", 0, 0, 0.3, 0.3, 0.0, 0.090, seg=16)


@asset("pergola-walk", "Pergola walk",
       "Ten metres of shade over a path: timber beams on slim steel posts, climbing roses and two benches.",
       icon="footprints", depth_m=0.6)
def pergola_walk(m):
    m.box("paving", -2.2, 2.2, 0.0, 0.05, -5.0, 5.0)
    for i in range(5):
        z = -4.6 + i * 2.3
        for s in (-1, 1):
            m.cbox("concrete", s * 1.8, z, 0.34, 0.34, 0.0, 0.25)
            m.cbox("corten", s * 1.8, z, 0.12, 0.12, 0.25, 2.65)
            m.tube("bark", (s * 1.8 + s * 0.12, 0.1, z), (s * 1.8 + s * 0.05, 2.7, z + 0.1), 0.035, 0.02, seg=6)
            for k in range(3):
                shrub(m, s * (1.86 + 0.04 * k), z + 0.12 * (k - 1), 0.26, 0.62, ("leaf_green", "leaf_light", "leaf_dark")[(i + k) % 3], y=0.6 + 0.62 * k)
                m.ellipsoid("petal_white" if (i + k) % 2 else "petal_red", s * (2.08 + 0.02 * k), 1.0 + 0.62 * k, z + 0.10 * (k - 1), 0.08, 0.08, 0.08, seg=6, rings=4)
    for s in (-1, 1):
        m.box("glulam", s * 1.8 - 0.05, s * 1.8 + 0.05, 2.65, 2.87, -5.0, 5.0)
    for i in range(21):
        z = -4.8 + i * 0.48
        m.box("glulam", -2.2, 2.2, 2.87, 2.99, z - 0.03, z + 0.03)
    for i in range(12):
        shrub(m, -1.7 + (i * 0.618034 % 1.0) * 3.4, -4.5 + i * 0.82, 0.55, 0.26, ("leaf_green", "leaf_light")[i % 2], y=2.93)
    bench(m, -1.25, -1.15, yaw_z=True)
    bench(m, -1.25, 1.15, yaw_z=True)


@asset("chess-tables", "Chess tables",
       "Two stone tables with inlaid boards, four seats at each, for the long games of a square.",
       icon="users", depth_m=0.4)
def chess_tables(m):
    for tz in (-1.6, 1.6):
        m.frustum("granite_light", 0.0, tz, 0.28, 0.20, 0.0, 0.66, seg=10)
        m.cbox("granite_light", 0.0, tz, 0.95, 0.95, 0.66, 0.74)
        cell = 0.065
        for i in range(8):
            for k in range(8):
                x, z = (i - 3.5) * cell, tz + (k - 3.5) * cell
                m.cbox("basalt" if (i + k) % 2 else "limestone", x, z, cell, cell, 0.735, 0.746)
        for k in range(4):
            x, z = on_circle(0.95, k / 4.0)
            m.frustum("granite_dark", x, tz + z, 0.17, 0.21, 0.0, 0.44, seg=10)
    strip(m, "paving", (0.0, -3.0), (0.0, 3.0), 2.6, 0.0, 0.03)


# ---------------------------------------------------------------- writing

def manifest():
    return f"""# {PACK['comment']}
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = "{PACK['name']}"
description = "{PACK['description']}"
author = "OpenSquare"
version = "{VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets"]
category = "props"
"""


def build_all():
    built = []
    for a in PACK["assets"]:
        m = Mesh()
        a["build"](m)
        centre(m)
        built.append((a, m))
    return built


def write_pack(out, listing):
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {a["id"] for a in PACK["assets"]}
    if len(wanted) != len(PACK["assets"]):
        sys.exit(f"{PACK_ID}: duplicate asset ids")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    for a, m in build_all():
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_toml(a, lo, hi, SCRIPT))
        if listing:
            print(f"{a['id']:22} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):5.2f} m  {m.triangles():6d} tris")
    landmark_blueprints.write(out)
    write_metas(out)
    print(f"{len(PACK['assets'])} assets written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each model's size and triangles")
    args = ap.parse_args()
    write_pack(os.path.join(args.root, PACK_ID), args.list)


if __name__ == "__main__":
    main()
