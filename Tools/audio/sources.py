"""The list of the game's sounds, Tools/audio/sources.json: where each sound file of the packages comes from (issue #1934).

    python Tools/audio/sources.py --update

--update writes the SHA-256 of the files now in the package into the entries that are already there. It adds no
entry: a new file's origin, author and licence are written by hand. Tools/ci/check_audio.py checks the list.

For each file, by its path in core.audio, or for a sound file elsewhere in Assets/StreamingAssets by its path
there (Packages/core.x/sounds/a.ogg): "sha256", "origin" ("synth", made by synth.py; "recording", cut from a
download by loop_recordings.py; "download", taken as published), "author" and "licence" (CC0 1.0, Public domain or
CC BY). A file from outside also has "page", "checked" (the day the page was read), "archive" (a copy of the page
in a web archive) and "original_sha256" (of the downloaded file; empty for a download that was not compared).
"recipe" names the version of a sound that has several, when it is not the first; synth.py and loop_recordings.py
make the version named here, and write it with --use (#1932, #1933). "loudest" (the alerts only) is the level that
measure.py gives for the file without a gain; it goes when the file changes, so that it is measured again.

Standard library only.
"""

import json
import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.path.insert(0, os.path.join(REPO, "Tools", "ci"))
from check_third_party import sha256_of  # noqa: E402

LIST = os.path.join(REPO, "Tools", "audio", "sources.json")
STREAMING = os.path.join(REPO, "Assets", "StreamingAssets")
SOUNDS = os.path.join(STREAMING, "Packages", "core.audio")
EXTENSIONS = (".ogg", ".mp3", ".wav", ".flac", ".opus", ".m4a", ".aif", ".aiff")


def load(path=LIST):
    with open(path, encoding="utf-8") as f:
        return json.load(f)["files"]


def save(files, path=LIST):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"files": dict(sorted(files.items()))}, f, indent=1)
        f.write("\n")


FIRST = "first"


def recipe(name, path=LIST):
    """The version of a sound that the package holds."""
    return load(path).get(name, {}).get("recipe", FIRST)


def recipes(files):
    """{file: version} for the files that are not in their first version."""
    return {n: e["recipe"] for n, e in sorted(files.items()) if "recipe" in e}


def choose(name, version, path=LIST, folder=SOUNDS):
    """Lists the file now in the package as this version of the sound; one not listed yet is the synthesiser's."""
    files = load(path)
    entry = files.setdefault(name, {"sha256": "", "origin": "synth", "author": "OpenSquare", "licence": "CC0 1.0"})
    sha = sha256_of(os.path.join(folder, name))
    if entry["sha256"] != sha:
        entry.pop("loudest", None)
    entry["sha256"] = sha
    entry.pop("recipe", None)
    if version != FIRST:
        entry["recipe"] = version
    save(files, path)


def sound_files(folder=SOUNDS):
    """The paths, with "/", of the sound files in a folder."""
    found = []
    for directory, _, names in os.walk(folder):
        found += [os.path.relpath(os.path.join(directory, n), folder).replace(os.sep, "/")
                  for n in names if n.lower().endswith(EXTENSIONS)]
    return sorted(found)


def present_files(folder=SOUNDS, root=STREAMING):
    """{name in the list: path} of core.audio's sound files, and of any other below root."""
    found = {n: os.path.join(folder, n) for n in sound_files(folder)}
    inside = os.path.relpath(folder, root).replace(os.sep, "/") + "/"
    found.update((n, os.path.join(root, n)) for n in sound_files(root) if not n.startswith(inside))
    return found


def update(path=LIST, folder=SOUNDS, root=STREAMING):
    """Refreshes the hashes of the listed files; returns (changed, not listed, listed but gone)."""
    files = load(path)
    present = present_files(folder, root)
    changed = []
    for name, file in present.items():
        if name in files:
            sha = sha256_of(file)
            if files[name].get("sha256") != sha:
                files[name]["sha256"] = sha
                if files[name].pop("loudest", None) is not None:
                    print("%s: changed; write its 'loudest' again (Tools/audio/measure.py)" % name)
                changed.append(name)
    if changed:
        save(files, path)
    return changed, [n for n in present if n not in files], sorted(set(files) - set(present))


def original_problem(output, source, path=LIST):
    """Why the downloaded file at `source` is not the one `output` was made from; None when it is."""
    entry = load(path).get(output)
    if entry is None or not entry.get("original_sha256"):
        return "Tools/audio/sources.json has no original_sha256 for %s" % output
    if not os.path.isfile(source):
        return "%s is not there; download it from %s" % (source, entry.get("page"))
    if sha256_of(source) != entry["original_sha256"]:
        return "%s is not the file listed for %s (another SHA-256); see %s" % (source, output, entry.get("page"))
    return None


def main(args):
    if args != ["--update"]:
        sys.exit(__doc__)
    changed, unlisted, gone = update()
    for name in changed:
        print("%s: new hash" % name)
    for name in unlisted:
        print("%s: not listed; add its origin, author and licence to Tools/audio/sources.json" % name)
    for name in gone:
        print("%s: listed, but the file is gone; remove its entry" % name)
    return 1 if unlisted or gone else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
