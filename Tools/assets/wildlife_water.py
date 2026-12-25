"""The wild animals in fresh and salt water, and the birds that live on it, for core.wildlife (issue #1690). Not a generator: wildlife.py imports ASSETS.
Conventions, moving parts and their names: wildlife.py."""

import lowpoly
from wildlife_parts import animal

lowpoly.MATERIALS.update({
})

ASSETS = []


def wild(*args, **kwargs):
    return animal(ASSETS, *args, **kwargs)
