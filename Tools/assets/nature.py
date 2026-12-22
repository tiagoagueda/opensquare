#!/usr/bin/env python3
"""Generates the base game's pack of wild trees, shrubs, reeds and rocks.

    python3 Tools/assets/nature.py [--root FOLDER] [--list]

core.nature (issue #956): what grows wild on the land of any map, drawn by
the thousand over woods, heath, marsh and bare rock. Low-poly on purpose
(a few dozen to a hundred and fifty triangles a model), so a whole forest
draws: conifers (spruce, Scots pine, juniper), broadleaves of the
temperate woods (oak, beech, silver birch, each in summer, autumn and
winter), of warm and dry lands (holm oak, eucalyptus, laurel, an acacia
of the savanna) and of the tropics (a rainforest tree, a wild palm),
shrubs (heather and gorse, Mediterranean scrub, a desert saltbush), a
clump of reeds, and rocks (a boulder, a flat slab, an outcrop).

It also writes vegetation/*.toml, one file for each kind of climate (the
"biomes" of docs/MAPS.md, "Woods drawn"): where it grows, by annual mean
temperature and yearly rain, and which of these models stand for its
conifers, broadleaves, lone trees, shrubs, reeds and rocks. A region kit
may bring its own files with the same ids to replace them (#962).

Conventions
-----------
- Every model is a prop centred on its trunk, standing on y = 0, at true
  size for a grown tree (the game scales it down while young).
- Seasonal looks are separate models (wild-oak, wild-oak-autumn,
  wild-oak-winter), variants of the summer one; evergreens have one look.
- Universal: nothing here belongs to one country.

Writes Assets/StreamingAssets/Packages/core.nature/ like the other
generators: true 1:1 metric scale, sizes measured from the model, the same
bytes on every run. Original work, MIT like the rest of the repository.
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
from europe_city import asset_toml  # noqa: E402

lowpoly.MATERIALS.update({
    # Wild leaves and needles, real colours seen from a distance.
    "wild_spruce": (0.11, 0.24, 0.15, 0.0, 0.95),
    "wild_pine": (0.20, 0.32, 0.18, 0.0, 0.95),
    "wild_juniper": (0.22, 0.30, 0.22, 0.0, 0.95),
    "wild_oak": (0.24, 0.38, 0.15, 0.0, 0.9),
    "wild_beech": (0.30, 0.46, 0.17, 0.0, 0.9),
    "wild_birch": (0.38, 0.52, 0.22, 0.0, 0.9),
    "wild_holm": (0.20, 0.27, 0.16, 0.0, 0.95),
    "wild_eucalyptus": (0.36, 0.44, 0.34, 0.0, 0.9),
    "wild_laurel": (0.14, 0.30, 0.14, 0.0, 0.85),
    "wild_tropical": (0.12, 0.34, 0.12, 0.0, 0.85),
    "wild_palm": (0.26, 0.42, 0.18, 0.0, 0.85),
    "wild_acacia": (0.34, 0.42, 0.20, 0.0, 0.95),
    "wild_autumn_brown": (0.52, 0.32, 0.12, 0.0, 0.95),
    "wild_autumn_copper": (0.66, 0.34, 0.12, 0.0, 0.95),
    "wild_autumn_gold": (0.84, 0.66, 0.18, 0.0, 0.9),
    "wild_heather": (0.42, 0.30, 0.38, 0.0, 1.0),
    "wild_gorse": (0.36, 0.42, 0.16, 0.0, 1.0),
    "wild_gorse_flower": (0.86, 0.74, 0.16, 0.0, 0.9),
    "wild_scrub": (0.30, 0.36, 0.20, 0.0, 1.0),
    "wild_saltbush": (0.56, 0.58, 0.46, 0.0, 1.0),
    "wild_reed": (0.52, 0.54, 0.30, 0.0, 0.95),
    "wild_reed_head": (0.42, 0.32, 0.22, 0.0, 1.0),
    # Bark and stone.
    "wild_bark": (0.30, 0.24, 0.18, 0.0, 0.95),
    "wild_bark_pine": (0.48, 0.30, 0.20, 0.0, 0.95),
    "wild_bark_grey": (0.46, 0.45, 0.42, 0.0, 0.9),
    "wild_bark_birch": (0.86, 0.85, 0.80, 0.0, 0.9),
    "wild_bark_pale": (0.70, 0.66, 0.58, 0.0, 0.9),
    "wild_rock": (0.50, 0.49, 0.46, 0.0, 0.95),
    "wild_rock_dark": (0.36, 0.35, 0.34, 0.0, 0.95),
})

PACK_ID = "core.nature"
PACK = dict(
    name="Nature",
    description="Wild trees, shrubs, reeds and rocks for the woods, heath, marsh and bare rock of every map, in every climate.",
    comment="Nature: wild conifers and broadleaves (with their seasons), shrubs, reeds and rocks, and the biomes that use them.",
    assets=[])
VERSION = "1.0.0"
SCRIPT = "Tools/assets/nature.py"


def prop(id, name, description, icon, depth_m=0.5, footing=None, season=None, variant_of=None):
    """Registers a builder fn(m) for a wild plant or rock."""
    def wrap(fn):
        a = dict(id=id, name=name, description=description, type="prop", zones=[], storeys=1,
                 households=0, jobs=0, visitors=0, basement_levels=0, depth_m=depth_m,
                 footing=footing, centred=True, icon=icon, build=fn)
        if variant_of:
            a.update(season=season, variant_of=variant_of)
        PACK["assets"].append(a)
        return fn
    return wrap


class Rand:
    """A small deterministic generator, so every run draws the same plants."""

    def __init__(self, seed):
        self.x = (seed * 2654435761) & 0x7FFFFFFF or 1

    def next(self):
        self.x = (self.x * 1103515245 + 12345) & 0x7FFFFFFF
        return self.x / 0x80000000

    def range(self, lo, hi):
        return lo + (hi - lo) * self.next()


def limbs(m, bark, base, count, length, rise, radius, seed, twigs=0):
    """Bare limbs from a point on the trunk, for winter looks (and twigs off their ends)."""
    r = Rand(seed)
    for i in range(count):
        a = 2 * math.pi * i / count + r.range(-0.3, 0.3)
        tip = (base[0] + math.cos(a) * length, base[1] + rise * r.range(0.8, 1.2), base[2] + math.sin(a) * length)
        m.tube(bark, base, tip, radius, radius * 0.5, seg=4)
        for k in range(twigs):
            b = a + r.range(-0.7, 0.7)
            end = (tip[0] + math.cos(b) * length * 0.4, tip[1] + rise * 0.35, tip[2] + math.sin(b) * length * 0.4)
            m.beam(bark, tip, end, max(0.04, radius * 0.35))


def blobs(m, mat, spots, seg=6, rings=3):
    """Leaf masses: [(x, y, z, rx, ry, rz)]."""
    for x, y, z, rx, ry, rz in spots:
        m.ellipsoid(mat, x, y, z, rx, ry, rz, seg=seg, rings=rings)


# ---------------------------------------------------------------- conifers

@prop("wild-spruce", "Spruce", "A tall, dark, narrow spruce of the northern and mountain forests. About 20 m.", "tree-pine", 1.0, (1.0, 1.0))
def spruce(m):
    m.frustum("wild_bark", 0, 0, 0.28, 0.12, 0.0, 3.0, seg=5)
    for r0, y0, y1 in ((2.6, 1.5, 9.0), (2.0, 6.0, 14.0), (1.3, 11.0, 18.0), (0.7, 15.5, 20.0)):
        m.frustum("wild_spruce", 0, 0, r0, 0.0, y0, y1, seg=7)


@prop("wild-pine", "Scots pine", "A pine with a tall bare red-brown trunk and a flat, open crown, on poor and sandy ground. About 18 m.", "tree-pine", 1.0, (1.0, 1.0))
def pine(m):
    m.frustum("wild_bark_pine", 0, 0, 0.30, 0.16, 0.0, 13.0, seg=5)
    m.tube("wild_bark_pine", (0, 11.0, 0), (1.4, 13.2, 0.5), 0.12, 0.06, seg=4)
    blobs(m, "wild_pine", [(0.2, 15.2, 0.0, 3.2, 2.0, 3.0), (1.6, 13.6, 0.6, 1.8, 1.1, 1.6), (-1.2, 13.9, -0.8, 1.7, 1.1, 1.6)], seg=7)


@prop("wild-juniper", "Juniper", "A low, dense juniper of dry hills and high ground. About 5 m.", "tree-pine", 0.6, (0.8, 0.8))
def juniper(m):
    m.frustum("wild_bark", 0, 0, 0.14, 0.08, 0.0, 0.8, seg=4)
    m.ellipsoid("wild_juniper", 0, 2.7, 0, 1.3, 2.2, 1.3, seg=6, rings=4)


# ---------------------------------------------------------------- broadleaves of the temperate woods

def oak(m, season):
    m.frustum("wild_bark", 0, 0, 0.55, 0.38, 0.0, 4.5, seg=6)
    if season == "winter":
        limbs(m, "wild_bark", (0, 4.2, 0), 5, 4.5, 3.0, 0.24, 7, twigs=2)
        return
    m.tube("wild_bark", (0, 4.0, 0), (2.4, 7.0, 0.8), 0.22, 0.12, seg=4)
    m.tube("wild_bark", (0, 4.0, 0), (-2.0, 7.2, -1.2), 0.22, 0.12, seg=4)
    mat = "wild_oak" if season == "summer" else "wild_autumn_brown"
    blobs(m, mat, [(0.0, 10.0, 0.0, 5.0, 3.6, 4.8), (2.8, 8.4, 1.2, 3.0, 2.4, 2.8), (-2.6, 8.6, -1.4, 3.0, 2.4, 2.8)])


@prop("wild-oak", "Oak", "A broad oak with a spreading crown, of the temperate broadleaf woods. About 16 m, in summer leaf.", "tree-deciduous", 1.2, (1.5, 1.5))
def oak_summer(m):
    oak(m, "summer")


@prop("wild-oak-autumn", "Oak in autumn", "A broad oak with a spreading crown. About 16 m, its leaves turned brown.", "tree-deciduous", 1.2, (1.5, 1.5), "autumn", "wild-oak")
def oak_autumn(m):
    oak(m, "autumn")


@prop("wild-oak-winter", "Oak in winter", "A broad oak, bare in winter. About 16 m.", "tree-deciduous", 1.2, (1.5, 1.5), "winter", "wild-oak")
def oak_winter(m):
    oak(m, "winter")


def beech(m, season):
    m.frustum("wild_bark_grey", 0, 0, 0.42, 0.26, 0.0, 9.0, seg=6)
    if season == "winter":
        limbs(m, "wild_bark_grey", (0, 8.5, 0), 5, 3.4, 4.5, 0.18, 11, twigs=2)
        return
    mat = "wild_beech" if season == "summer" else "wild_autumn_copper"
    blobs(m, mat, [(0.0, 15.0, 0.0, 4.4, 5.6, 4.2), (1.8, 11.5, 0.8, 2.8, 2.4, 2.6), (-1.8, 11.8, -0.6, 2.8, 2.4, 2.6)])


@prop("wild-beech", "Beech", "A tall beech on a smooth grey trunk, its crown closing the woods overhead. About 22 m, in summer leaf.", "tree-deciduous", 1.2, (1.4, 1.4))
def beech_summer(m):
    beech(m, "summer")


@prop("wild-beech-autumn", "Beech in autumn", "A tall beech on a smooth grey trunk. About 22 m, its leaves turned copper.", "tree-deciduous", 1.2, (1.4, 1.4), "autumn", "wild-beech")
def beech_autumn(m):
    beech(m, "autumn")


@prop("wild-beech-winter", "Beech in winter", "A tall beech on a smooth grey trunk, bare in winter. About 22 m.", "tree-deciduous", 1.2, (1.4, 1.4), "winter", "wild-beech")
def beech_winter(m):
    beech(m, "winter")


def birch(m, season):
    m.frustum("wild_bark_birch", 0, 0, 0.18, 0.07, 0.0, 12.5, seg=5)
    if season == "winter":
        limbs(m, "wild_bark_birch", (0, 6.5, 0), 4, 1.8, 3.5, 0.08, 13, twigs=1)
        return
    mat = "wild_birch" if season == "summer" else "wild_autumn_gold"
    blobs(m, mat, [(0.0, 10.2, 0.0, 2.3, 3.6, 2.2), (0.9, 7.6, 0.4, 1.5, 1.8, 1.4)])


@prop("wild-birch", "Birch", "A slender white-barked birch, first to grow back on felled and burnt ground. About 14 m, in summer leaf.", "tree-deciduous", 1.0, (1.0, 1.0))
def birch_summer(m):
    birch(m, "summer")


@prop("wild-birch-autumn", "Birch in autumn", "A slender white-barked birch. About 14 m, its leaves turned gold.", "tree-deciduous", 1.0, (1.0, 1.0), "autumn", "wild-birch")
def birch_autumn(m):
    birch(m, "autumn")


@prop("wild-birch-winter", "Birch in winter", "A slender white-barked birch, bare in winter. About 14 m.", "tree-deciduous", 1.0, (1.0, 1.0), "winter", "wild-birch")
def birch_winter(m):
    birch(m, "winter")


# ---------------------------------------------------------------- warm, dry and tropical lands

@prop("wild-holm-oak", "Holm oak", "An evergreen oak with a dense, dark, rounded crown, of hot dry summers. About 12 m.", "tree-deciduous", 1.0, (1.4, 1.4))
def holm_oak(m):
    m.frustum("wild_bark", 0, 0, 0.45, 0.30, 0.0, 3.0, seg=6)
    blobs(m, "wild_holm", [(0.0, 7.0, 0.0, 4.4, 3.4, 4.2), (2.2, 5.4, 0.8, 2.4, 1.8, 2.2), (-2.0, 5.6, -1.0, 2.4, 1.8, 2.2)])


@prop("wild-eucalyptus", "Eucalyptus", "A tall eucalyptus on a pale, peeling trunk, its thin grey-green crown high up. About 28 m.", "tree-deciduous", 1.2, (1.2, 1.2))
def eucalyptus(m):
    m.frustum("wild_bark_pale", 0, 0, 0.40, 0.16, 0.0, 22.0, seg=5)
    blobs(m, "wild_eucalyptus", [(0.0, 24.0, 0.0, 2.8, 3.6, 2.6), (1.6, 20.0, 0.6, 1.8, 2.2, 1.6), (-1.4, 18.0, -0.8, 1.6, 2.0, 1.6)])


@prop("wild-laurel", "Laurel", "An evergreen laurel of the warm, misty woods of subtropical islands and hills. About 14 m.", "tree-deciduous", 1.0, (1.2, 1.2))
def laurel(m):
    m.frustum("wild_bark", 0, 0, 0.32, 0.20, 0.0, 4.0, seg=5)
    blobs(m, "wild_laurel", [(0.0, 9.5, 0.0, 3.4, 4.6, 3.2), (1.4, 6.4, 0.6, 2.2, 2.2, 2.0)])


@prop("wild-tropical-tree", "Rainforest tree", "A tall tree of the rainforest on buttress roots, its broad crown above the canopy. About 32 m.", "tree-deciduous", 1.5, (2.5, 2.5))
def tropical_tree(m):
    m.frustum("wild_bark_pale", 0, 0, 0.70, 0.40, 0.0, 22.0, seg=6)
    for i in range(4):  # buttress roots
        a = math.pi / 2 * i + 0.4
        m.beam("wild_bark_pale", (math.cos(a) * 2.0, 0.0, math.sin(a) * 2.0), (0.0, 3.5, 0.0), 0.28)
    blobs(m, "wild_tropical", [(0.0, 25.5, 0.0, 7.0, 3.4, 6.6), (4.2, 23.4, 2.0, 3.6, 2.2, 3.4), (-4.0, 23.6, -2.2, 3.6, 2.2, 3.4)])


@prop("wild-palm", "Wild palm", "A slender wild palm with a curving trunk and a head of long fronds, of tropical coasts and forests. About 16 m.", "tree-palm", 1.0, (1.0, 1.0))
def palm(m):
    m.tube("wild_bark_pale", (0, 0, 0), (0.8, 8.0, 0.0), 0.24, 0.20, seg=5)
    m.tube("wild_bark_pale", (0.8, 8.0, 0.0), (1.6, 15.0, 0.0), 0.20, 0.16, seg=5)
    top = (1.6, 15.2, 0.0)
    for i in range(8):
        a = 2 * math.pi * i / 8
        mid = (top[0] + math.cos(a) * 2.2, top[1] + 0.8, top[2] + math.sin(a) * 2.2)
        tip = (top[0] + math.cos(a) * 4.4, top[1] - 1.2, top[2] + math.sin(a) * 4.4)
        m.beam("wild_palm", top, mid, 0.5)
        m.beam("wild_palm", mid, tip, 0.4)


@prop("wild-acacia", "Acacia", "A thorny acacia with a flat, umbrella crown, of the savanna and dry lands. About 9 m.", "tree-deciduous", 1.0, (1.2, 1.2))
def acacia(m):
    m.frustum("wild_bark", 0, 0, 0.30, 0.20, 0.0, 3.0, seg=5)
    m.tube("wild_bark", (0, 2.8, 0), (2.2, 6.6, 0.6), 0.16, 0.10, seg=4)
    m.tube("wild_bark", (0, 2.8, 0), (-2.0, 6.8, -0.8), 0.16, 0.10, seg=4)
    blobs(m, "wild_acacia", [(0.0, 7.6, 0.0, 5.0, 0.9, 4.6), (2.6, 7.0, 1.0, 2.4, 0.6, 2.2)], seg=8)


# ---------------------------------------------------------------- shrubs, reeds and rocks

@prop("wild-heath-shrub", "Heather and gorse", "Low heather and a gorse bush in yellow flower, of heath and moor. About 1 m.", "sprout", 0.2, (1.0, 1.0))
def heath_shrub(m):
    blobs(m, "wild_heather", [(-0.6, 0.30, 0.3, 0.9, 0.35, 0.8), (0.7, 0.25, -0.4, 0.7, 0.30, 0.7)], seg=6, rings=3)
    m.ellipsoid("wild_gorse", 0.2, 0.6, 0.6, 0.7, 0.6, 0.6, seg=6, rings=3)
    m.ellipsoid("wild_gorse_flower", 0.2, 1.0, 0.6, 0.4, 0.25, 0.35, seg=5, rings=3)


@prop("wild-scrub", "Scrub", "Dense evergreen scrub of hot dry hills: rockrose, mastic and kermes oak. About 2 m.", "sprout", 0.3, (1.5, 1.5))
def scrub(m):
    blobs(m, "wild_scrub", [(0.0, 0.9, 0.0, 1.4, 0.9, 1.3), (1.1, 0.6, 0.6, 0.9, 0.6, 0.8), (-1.0, 0.6, -0.5, 0.8, 0.6, 0.9)], seg=6, rings=3)


@prop("wild-desert-shrub", "Desert shrub", "A low, grey saltbush of deserts and dry steppe. About 0.8 m.", "sprout", 0.2, (1.0, 1.0))
def desert_shrub(m):
    blobs(m, "wild_saltbush", [(0.0, 0.4, 0.0, 0.9, 0.4, 0.8), (0.6, 0.3, 0.5, 0.5, 0.3, 0.5)], seg=6, rings=3)


@prop("wild-reeds", "Reeds", "A clump of common reeds with brown plumes, at the edge of marshes, lakes and slow rivers. About 2.5 m.", "sprout", 0.3, (1.5, 1.5))
def reeds(m):
    r = Rand(91)
    for i in range(6):
        a, d = r.range(0, 2 * math.pi), r.range(0.0, 1.0)
        x, z = math.cos(a) * d, math.sin(a) * d
        h = r.range(1.8, 2.6)
        m.frustum("wild_reed", x, z, 0.06, 0.02, 0.0, h, seg=3)
        m.frustum("wild_reed_head", x, z, 0.08, 0.0, h - 0.1, h + 0.35, seg=3)


@prop("wild-boulder", "Boulder", "A weathered boulder on bare rock and scree. About 1.6 m.", "mountain", 0.3, (2.0, 2.0))
def boulder(m):
    m.ellipsoid("wild_rock", 0.0, 0.5, 0.0, 1.3, 1.1, 1.0, seg=6, rings=3)
    m.ellipsoid("wild_rock_dark", 0.9, 0.2, 0.6, 0.6, 0.5, 0.5, seg=5, rings=3)


@prop("wild-rock-slab", "Rock slab", "A flat slab of rock breaking through thin soil. About 0.6 m high.", "mountain", 0.3, (3.0, 3.0))
def rock_slab(m):
    m.ellipsoid("wild_rock", 0.0, 0.1, 0.0, 2.4, 0.5, 1.6, seg=6, rings=3)


@prop("wild-outcrop", "Outcrop", "A jagged outcrop of bare rock, on crags and high ground. About 4 m.", "mountain", 0.5, (4.0, 4.0))
def outcrop(m):
    m.frustum("wild_rock_dark", 0.0, 0.0, 2.2, 0.9, -0.3, 3.6, seg=5)
    m.frustum("wild_rock", 1.6, 1.0, 1.4, 0.5, -0.3, 2.4, seg=4)
    m.frustum("wild_rock", -1.4, -0.8, 1.2, 0.4, -0.3, 1.8, seg=4)


# ---------------------------------------------------------------- biomes

def full(*ids):
    return [f"{PACK_ID}/{i}" for i in ids]


ROCKS = full("wild-boulder", "wild-rock-slab", "wild-outcrop")

# (id, name, priority, annual mean °C, rain mm, conifers, broadleaves, lone, shrubs, reeds, rocks)
BIOMES = [
    ("boreal", "Boreal forest: spruce, pine and birch", 0, (-15.0, 5.0), (200, 3000),
     full("wild-spruce", "wild-pine"), full("wild-birch"), full("wild-birch", "wild-spruce"),
     full("wild-heath-shrub"), full("wild-reeds"), ROCKS),
    ("temperate", "Temperate broadleaf and mixed woods: oak, beech, birch and pine", 0, (5.0, 16.0), (450, 4000),
     full("wild-pine", "wild-spruce"), full("wild-oak", "wild-beech", "wild-birch"), full("wild-oak"),
     full("wild-heath-shrub"), full("wild-reeds"), ROCKS),
    ("mediterranean", "Mediterranean woods and scrub: holm oak, pine and eucalyptus", 5, (14.0, 19.0), (300, 1100),
     full("wild-pine", "wild-juniper"), full("wild-holm-oak", "wild-eucalyptus"), full("wild-holm-oak"),
     full("wild-scrub", "wild-heath-shrub"), full("wild-reeds"), ROCKS),
    ("subtropical", "Subtropical laurel woods", 5, (18.5, 23.0), (400, 3000),
     full("wild-pine"), full("wild-laurel", "wild-eucalyptus"), full("wild-laurel", "wild-palm"),
     full("wild-scrub"), full("wild-reeds"), ROCKS),
    ("tropical", "Tropical forest: rainforest trees and palms", 5, (23.0, 35.0), (1000, 8000),
     full("wild-pine"), full("wild-tropical-tree", "wild-palm"), full("wild-palm", "wild-tropical-tree"),
     full("wild-scrub"), full("wild-reeds"), ROCKS),
    ("savanna", "Savanna and dry woodland: acacia and scrub", 3, (20.0, 35.0), (250, 1000),
     full("wild-juniper"), full("wild-acacia"), full("wild-acacia"),
     full("wild-desert-shrub", "wild-scrub"), full("wild-reeds"), ROCKS),
    ("desert", "Desert and dry steppe: saltbush and a rare acacia", 20, (-5.0, 40.0), (0, 250),
     full("wild-juniper"), full("wild-acacia"), full("wild-acacia"),
     full("wild-desert-shrub"), full("wild-reeds"), ROCKS),
]


def num(x):
    return f"{x:.1f}" if isinstance(x, float) else str(x)


def biome_toml(b):
    bid, name, priority, annual, rain, conifers, broadleaves, lone, shrubs, reeds, rocks = b

    def lst(items):
        return "[" + ", ".join(f'"{i}"' for i in items) + "]"

    return "\n".join([
        "# The wild plants of one kind of climate (issue #956); see docs/MAPS.md, \"Woods drawn\".",
        f"# Generated by {SCRIPT}: change the script, not this file.",
        f'id = "{bid}"',
        f'name = "{name}"',
        f"priority = {priority}",
        f"annual = [{num(annual[0])}, {num(annual[1])}]",
        f"rain = [{rain[0]}, {rain[1]}]",
        f"conifers = {lst(conifers)}",
        f"broadleaves = {lst(broadleaves)}",
        f"lone = {lst(lone)}",
        f"shrubs = {lst(shrubs)}",
        f"reeds = {lst(reeds)}",
        f"rocks = {lst(rocks)}",
        "",
    ])


# ---------------------------------------------------------------- the package

def centre(m):
    """Moves the model across the ground so the middle of its bounds is on the origin."""
    lo, hi = m.bounds()
    dx, dz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - dx, 4), y, round(z - dz, 4)) for x, y, z in pos]
    return dx, dz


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
    veg_dir = os.path.join(out, "vegetation")
    os.makedirs(assets_dir, exist_ok=True)
    os.makedirs(veg_dir, exist_ok=True)
    wanted = {a["id"] for a in PACK["assets"]}
    if len(wanted) != len(PACK["assets"]):
        sys.exit(f"{PACK_ID}: duplicate asset ids")
    for b in BIOMES:
        for models in b[5:]:
            for model in models:
                if model.split("/", 1)[1] not in wanted:
                    sys.exit(f"{PACK_ID}: biome {b[0]} names {model}, which is not made here")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    biome_files = {b[0] + ".toml" for b in BIOMES}
    for entry in sorted(os.listdir(veg_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in biome_files:
            os.remove(os.path.join(veg_dir, entry))
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    for b in BIOMES:
        with open(os.path.join(veg_dir, b[0] + ".toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(biome_toml(b))
    for a, m in build_all():
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_toml(a, lo, hi, SCRIPT))
        if listing:
            print(f"{a['id']:22} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):5.2f} m  {m.triangles():5d} tris")
    write_metas(out)
    print(f"{len(PACK['assets'])} assets and {len(BIOMES)} biomes written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each model's size and triangles")
    args = ap.parse_args()
    write_pack(os.path.join(args.root, PACK_ID), args.list)


if __name__ == "__main__":
    main()
