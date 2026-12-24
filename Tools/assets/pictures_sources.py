"""Which models each HUD picture shows, and the hash of each (issue #1036). Plain Python: no Blender.

Tools/assets/render_pictures.py (Blender) records, for every picture it renders, the models it imported
and the SHA-256 of each model.glb, in Tools/assets/pictures-sources.json. Tools/ci/check_pictures.py
compares those hashes with the models now in the repository and names the pictures to render again, so a
model that changes cannot leave a stale picture behind with CI green.

A model.glb that is a Git LFS pointer (a checkout without the LFS files) is hashed by the oid in the
pointer, which is the SHA-256 of the real file: both kinds of checkout give the same hash.
"""

import hashlib
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
PACKAGES = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")
MANIFEST = os.path.join(HERE, "pictures-sources.json")
VERSION = 1

_LFS_HEADER = b"version https://git-lfs.github.com/spec/v1"


def model_path(model, packages=PACKAGES):
    """The model.glb of 'package/asset' (the form the manifest names a model in)."""
    package, asset = model.split("/", 1)
    return os.path.join(packages, package, "assets", asset, "model.glb")


def picture_path(key, packages=PACKAGES):
    """Where a picture's PNG is: an asset's own (asset/<package>/<asset>, issue #1431) in the asset's folder, the HUD's in core.pictures."""
    if key.startswith("asset/"):
        _, package, asset = key.split("/", 2)
        return os.path.join(packages, package, "assets", asset, "picture.png")
    return os.path.join(packages, "core.pictures", "pictures", *key.split("/")) + ".png"


def file_hash(path):
    """SHA-256 of a file, or of the real file behind a Git LFS pointer; None when the file is missing."""
    if not os.path.isfile(path):
        return None
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(_LFS_HEADER):
        for line in data.decode("utf-8", "replace").splitlines():
            if line.startswith("oid sha256:"):
                return line[len("oid sha256:"):].strip()
    return hashlib.sha256(data).hexdigest()


def load(path=MANIFEST):
    if not os.path.isfile(path):
        return {"version": VERSION, "pictures": {}}
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def save(manifest, path=MANIFEST):
    manifest["version"] = VERSION
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=1, sort_keys=True)
        f.write("\n")


def entry(models, packages=PACKAGES):
    """The manifest entry of a picture that imported these 'package/asset' models."""
    return {"models": {m: file_hash(model_path(m, packages)) for m in sorted(set(models))}}


def stale(manifest, packages=PACKAGES):
    """(key, why) for each picture whose models changed, went missing or whose model files were never recorded."""
    found = []
    for key, e in sorted(manifest.get("pictures", {}).items()):
        for model, recorded in sorted(e.get("models", {}).items()):
            now = file_hash(model_path(model, packages))
            if now is None:
                found.append((key, "%s is gone" % model))
            elif now != recorded:
                found.append((key, "%s changed" % model))
    return found
