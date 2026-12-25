"""The assets that ship a picture of their own, and how each is seen (issue #1431). Plain Python: no Blender.

An asset listed here gets `picture = "picture.png"` in its asset.toml from its generator, and the picture itself
from Tools/assets/render_pictures.py (key asset/<package>/<asset>), so the game's menus and cards show it without
rendering the model first (docs/ASSETS.md, "Pictures"). pictures-sources.json keeps the hash of the model each one
shows, as for the HUD's pictures, so Tools/ci/check_pictures.py names the ones a changed model leaves behind.

A view is the camera's azimuth and elevation, degrees: from the front, turned towards the viewer's right. The models
are not mirrored (render_pictures.model(mirror=False)): glTF is right-handed and the game negates X into its own
left-handed axes, so what is on a vehicle's right in the model (-X) is on its right in the game. A camera at a negative
azimuth sees the front and the vehicle's right, the side ground vehicles are served from; a positive one sees the
left, where aircraft board and load.
"""

FILE = "picture.png"
KEY = "asset/"

FROM_LEFT = (35.0, 25.0)    # the front and the left (port) side
FROM_RIGHT = (-35.0, 25.0)  # the front and the right side: the service side of ground vehicles
FROM_REAR = (-145.0, 25.0)  # the back and the right side

# The ground vehicles that come with a battery version, and those without one (#1425).
_GSE_TWO = ("ambulift", "apron-bus", "baggage-tractor", "belt-loader", "catering-truck", "catering-truck-a380", "cleaning-van", "deicer",
            "follow-me", "fuel-truck", "gpu", "hold-loader", "hydrant-dispenser", "lav-truck", "main-deck-loader", "pca", "stairs",
            "tug-towbar", "tug-towbarless", "tug-towbarless-heavy", "water-truck")
_GSE_ONE = ("baggage-cart", "pallet-dolly", "uld-dolly")

VIEWS = {
    "core.europe-vehicles": {
        "wide-body-airliner": FROM_LEFT, "air-freighter": FROM_LEFT, "narrow-body-freighter": FROM_LEFT, "floatplane": FROM_LEFT,
        "light-aircraft": FROM_LEFT, "light-trainer": FROM_LEFT,
    },
    "core.vehicles-airport": {
        **{"gse-" + v + e: FROM_RIGHT for v in _GSE_TWO for e in ("", "-e")},
        **{"gse-" + v: FROM_RIGHT for v in _GSE_ONE},
    },
    "core.europe-airports": {a: FROM_LEFT for a in (
        "ils-localiser", "ils-glide-path", "papi", "approach-lights", "vor-beacon", "surveillance-radar", "ground-radar", "met-station",
        "rvr-sensor", "adsb-mlat-mast", "windsock-mast", "afis-hut", "control-tower-small", "remote-tower-mast",
        "airport-fire-station-small", "fuel-tank", "fuel-farm", "hydrant-pit", "bowser-bay", "cargo-shed", "cargo-shed-manual", "cargo-shed-automated", "terminal-pier",
        "terminal-pier-wide", "gse-chocks-cones", "gse-tail-stand")},
    # What an airport's cargo tools place, and the rooms of its sheds (#1421).
    "core.freight-parts": {a: FROM_LEFT for a in (
        "air-truck-dock", "air-uld-rack", "air-sort-hub", "air-mail-centre", "air-cargo-room", "air-dangerous-goods-room",
        "air-animal-centre", "air-vault", "air-bonded-zone")},
}


def keys():
    """asset/<package>/<asset> of every picture here, sorted."""
    return sorted(KEY + package + "/" + asset for package, assets in VIEWS.items() for asset in assets)


def view(key):
    """(package, asset, azimuth, elevation) of a key."""
    package, asset = key[len(KEY):].split("/", 1)
    return (package, asset) + VIEWS[package][asset]


def with_picture(toml, package, asset):
    """An asset.toml with its picture line after the model's, for the generators; unchanged for an asset that ships no picture."""
    if asset not in VIEWS.get(package, {}):
        return toml
    line = 'model_units = "m"\n'
    if toml.count(line) != 1:
        raise ValueError("%s/%s: no single model_units line to put the picture after" % (package, asset))
    return toml.replace(line, line + 'picture = "%s"\n' % FILE)
