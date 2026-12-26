"""What the wild plants of core.nature are built from: shared by nature.py and the modules that add plants to it
(nature_west.py, nature_east.py). Not a generator: it has no main and writes nothing."""

import math


def plant(assets, id, name, description, icon, depth_m=0.5, footing=None, season=None, variant_of=None,
          regions=None, countries=None, props_menu=False):
    """Registers a builder fn(m) for a wild plant or rock in the list assets. regions and countries (#962) are for a
    species that belongs to one part of the world; props_menu marks one that people plant too."""
    def wrap(fn):
        a = dict(id=id, name=name, description=description, type="prop", zones=[], storeys=1,
                 households=0, jobs=0, visitors=0, basement_levels=0, depth_m=depth_m,
                 footing=footing, centred=True, icon=icon, build=fn)
        if variant_of:
            a.update(season=season, variant_of=variant_of)
        if regions:
            a["regions"] = regions
        if countries:
            a["countries"] = countries
        if props_menu:
            a["props_menu"] = True
        assets.append(a)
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
