"""What the animals of core.wildlife are registered with: shared by wildlife_land.py, wildlife_water.py and
wildlife_air.py (issue #1690). Not a generator: it has no main and writes nothing."""

from lowpoly import Mesh

CLIMATES = ("boreal", "temperate", "mediterranean", "subtropical", "tropical", "savanna", "desert")
HABITATS = ("land", "fresh-water", "salt-water", "air")
COVERS = ("woods", "heath", "open", "marsh", "rock", "shore", "river", "lake", "sea", "city")
REGIONS = ("europe", "north-america", "latin-america", "africa", "middle-east", "south-asia", "south-east-asia",
           "east-asia", "oceania")


def _settled(p):
    return tuple(round(c, 12) for c in p)


class AnimalMesh(Mesh):
    """A mesh whose corners lose the last-bit noise of sin and cos before anything is worked out from them.

    The sizes of the animals are typed by hand, so a corner often lies exactly halfway between two of the 0.1 mm
    steps the writer rounds to (the giraffe's flank patches, at 0.11385 m). That bit then decided which way it went,
    and Windows and Linux wrote different files."""

    def child(self, name, origin, rotation=None):
        made = super().child(name, origin, rotation)
        made.__class__ = AnimalMesh
        return made

    def face(self, mat, points, centre):
        super().face(mat, [_settled(p) for p in points], _settled(centre))


def animal(assets, id, name, description, habitats, climates, covers, group, speed, regions=None, pose_of=None):
    """Registers a builder fn(m) of one animal in the list assets.

    habitats, climates, covers: where it lives, from the lists above. group: (fewest, most) seen together.
    speed: its unhurried pace, m/s. regions: the world regions it is native to, None for everywhere its climate is.
    pose_of: the id of the animal this is another pose of (a standing bird of a flying one)."""
    for given, known in ((habitats, HABITATS), (climates, CLIMATES), (covers, COVERS), (regions or [], REGIONS)):
        for g in given:
            if g not in known:
                raise ValueError(f"{id}: {g} is not one of {', '.join(known)}")
    if not id.startswith("animal-"):
        raise ValueError(f"{id}: an animal's id starts with animal-")

    def wrap(fn):
        assets.append(dict(
            id=id, name=name, description=description, type="prop", zones=[], storeys=1,
            households=0, jobs=0, visitors=0, basement_levels=0, depth_m=0.3, footing=(0.3, 0.3), centred=True,
            icon=None, build=fn, regions=regions,
            fauna=dict(habitats=habitats, climates=climates, covers=covers, group=group, speed=speed,
                       regions=regions or [], pose_of=pose_of)))
        return fn
    return wrap
