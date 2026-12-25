"""Wild and planted trees, shrubs and other plants of the Americas, Oceania and the cold north, for core.nature (issue #964).

Not a generator: nature.py imports ASSETS (the plants), and BIOMES (the general species each climate gains, by role).
A species that belongs to one part of the world carries regions=[...] and is not named in BIOMES, which know only the
climate. Conventions as in nature.py.
"""

import lowpoly
from nature_parts import plant, limbs, blobs, Rand  # noqa: F401

lowpoly.MATERIALS.update({
})

ASSETS = []

# climate -> role -> ids of ASSETS that grow wild there, whatever the region.
BIOMES = {}


def prop(*args, **kwargs):
    return plant(ASSETS, *args, **kwargs)
