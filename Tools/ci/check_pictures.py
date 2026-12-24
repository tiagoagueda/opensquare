#!/usr/bin/env python3
"""Checks that no HUD picture is older than the models it shows (issue #1036; docs/CI.md).

    python3 Tools/ci/check_pictures.py [--list]

Tools/assets/render_pictures.py needs Blender, so CI cannot render the pictures again. It does the next
best thing: the render records the hash of every model.glb each picture imported
(Tools/assets/pictures-sources.json), and this check, in plain Python, compares them with the models now in
the repository. It exits 1 and names the pictures to render again when a model changed; after rendering
them (blender -b --factory-startup --python Tools/assets/render_pictures.py -- --only KEY ...) commit the
pictures and the manifest together. It also fails when a picture's PNG is missing. --list prints every
picture and its models.
"""

import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.path.insert(0, os.path.join(REPO, "Tools", "assets"))
import asset_pictures  # noqa: E402
import pictures_sources  # noqa: E402

OUT = os.path.join(pictures_sources.PACKAGES, "core.pictures", "pictures")


def problems(manifest, packages=pictures_sources.PACKAGES, out=OUT):
    """Lines saying what is out of date; empty when every picture matches the models it shows."""
    found = ["%s: %s: render it again" % (key, why) for key, why in pictures_sources.stale(manifest, packages)]
    for key, e in sorted(manifest.get("pictures", {}).items()):
        if key.startswith("glyph/"):
            continue  # a glyph is made at several sizes, under names of their own
        own = key.startswith("asset/")
        path = pictures_sources.picture_path(key, packages) if own else os.path.join(out, *key.split("/")) + ".png"
        if not os.path.isfile(path):
            found.append("%s: the picture is missing: render it" % key)
        elif own and not _names_picture(os.path.join(os.path.dirname(path), "asset.toml")):
            found.append("%s: its asset.toml does not name the picture: run its generator" % key)
    return found


def _names_picture(toml):
    """Whether an asset.toml names picture.png as the asset's picture."""
    if not os.path.isfile(toml):
        return False
    with open(toml, encoding="utf-8") as f:
        return any(line.strip() == 'picture = "picture.png"' for line in f)


def unrendered(manifest):
    """Lines naming the assets that should ship a picture (Tools/assets/asset_pictures.py) and have none recorded."""
    return ["%s: never rendered: render it" % key for key in asset_pictures.keys() if key not in manifest.get("pictures", {})]


def main(argv):
    manifest = pictures_sources.load()
    if "--list" in argv:
        for key, e in sorted(manifest["pictures"].items()):
            print(key, ", ".join(e.get("models", {})) or "(no models)")
        return 0
    if not manifest["pictures"]:
        print("Tools/assets/pictures-sources.json lists no pictures: render them once with Blender (docs/ASSETS.md).")
        return 1
    found = problems(manifest) + unrendered(manifest)
    for line in found:
        print(line)
    if found:
        print("%d picture(s) are out of date: render them with Tools/assets/render_pictures.py "
              "and commit the PNGs with pictures-sources.json (docs/ASSETS.md)." % len(found))
        return 1
    print("Every picture matches the models it shows (%d pictures)." % len(manifest["pictures"]))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
