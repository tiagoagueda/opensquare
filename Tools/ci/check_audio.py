#!/usr/bin/env python3
"""Checks the base sounds: where each file comes from and under which licence, and that the generated ones are
those of the committed scripts (issues #1036 and #1934; docs/CI.md).

    python3 Tools/ci/check_audio.py

Every sound file of core.audio has an entry in Tools/audio/sources.json with its SHA-256, author and licence
(CC0, public domain or CC BY only), and the package's CREDITS.md names the file and the author. The hashes are
also right on a checkout with Git LFS pointers.

synth.py needs numpy and ffmpeg, and its output depends on their versions, so CI does not run it. A full run
writes Tools/audio/synth.sha256 instead: the SHA-256 of the script (line endings as LF) and the number of files
it wrote; loop_recordings.py writes its own hash there. This check, in plain Python, fails when a script changed
without a new run. Some sounds have several versions: the list names the one in use, the stamp the one that was
made, and the two must agree (#1932, #1933).
"""

import fnmatch
import hashlib
import json
import os
import re
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.path.insert(0, os.path.join(REPO, "Tools", "audio"))
import sources  # noqa: E402

SYNTH = os.path.join(REPO, "Tools", "audio", "synth.py")
LOOPS = os.path.join(REPO, "Tools", "audio", "loop_recordings.py")
STAMP = os.path.join(REPO, "Tools", "audio", "synth.sha256")

ORIGINS = ("synth", "recording", "download")
LICENCE = re.compile(r"CC0 1\.0|Public domain|CC BY [1-4]\.[05]")
OUTSIDE_FIELDS = ("page", "checked")


def source_hash(path=SYNTH):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read().replace(b"\r\n", b"\n")).hexdigest()


def covered(name, patterns):
    """Whether a path is one of the patterns; "*" stays within one folder."""
    parts = name.split("/")
    for pattern in patterns:
        wanted = pattern.split("/")
        if len(wanted) == len(parts) and all(fnmatch.fnmatchcase(p, w) for p, w in zip(parts, wanted)):
            return True
    return False


def list_problems(files, folder=sources.SOUNDS):
    """What is wrong between the list, the files and the package's CREDITS.md."""
    try:
        with open(os.path.join(folder, "CREDITS.md"), encoding="utf-8") as f:
            credits = f.read()
    except OSError:
        return ["core.audio has no CREDITS.md"]
    patterns = re.findall(r"`([^`\n]+)`", credits)
    present = sources.sound_files(folder)
    found = ["%s: listed in Tools/audio/sources.json, but the file is gone" % n for n in sorted(set(files) - set(present))]
    for name in present:
        if not covered(name, patterns):
            found.append("%s: CREDITS.md neither names it nor covers it with a pattern" % name)
        entry = files.get(name)
        if entry is None:
            found.append("%s: no entry in Tools/audio/sources.json" % name)
            continue
        if sources.sha256_of(os.path.join(folder, name)) != entry.get("sha256"):
            found.append("%s: not the file that is listed (another SHA-256)" % name)
        origin, licence, author = entry.get("origin"), entry.get("licence"), entry.get("author")
        if origin not in ORIGINS:
            found.append("%s: origin must be one of %s" % (name, ", ".join(ORIGINS)))
        if not licence:
            found.append("%s: no licence" % name)
        elif not LICENCE.fullmatch(licence):
            found.append("%s: licence '%s' is not CC0, public domain or CC BY" % (name, licence))
        if not author:
            found.append("%s: no author" % name)
        elif author not in credits:
            found.append("%s: CREDITS.md does not name %s" % (name, author))
        if origin != "synth":
            need = OUTSIDE_FIELDS + (("original_sha256",) if origin == "recording" else ())
            found += ["%s: no %s" % (name, field) for field in need if not entry.get(field)]
    return found


def stamp_problems(files, stamp_path=STAMP, synth=SYNTH, loops=LOOPS):
    """What is out of date between the scripts and the sounds they made."""
    try:
        with open(stamp_path, encoding="utf-8") as f:
            stamp = json.load(f)
    except OSError:
        return ["Tools/audio/synth.sha256 is missing"]
    found = []
    if stamp.get("synth.py") != source_hash(synth):
        found.append("Tools/audio/synth.py changed since the sounds were made")
    count = sum(1 for e in files.values() if e.get("origin") == "synth")
    if stamp.get("sounds") != count:
        found.append("sources.json has %d synthesised files, the stamp says %s" % (count, stamp.get("sounds")))
    if stamp.get("recipes", {}) != sources.recipes(files):
        found.append("sources.json names other versions (recipe) than the ones that were made; use synth.py --use")
    if stamp.get("loop_recordings.py") != source_hash(loops):
        found.append("Tools/audio/loop_recordings.py changed since the loops were made")
    return found


def problems(list_path=sources.LIST, folder=sources.SOUNDS, stamp_path=STAMP, synth=SYNTH, loops=LOOPS):
    try:
        files = sources.load(list_path)
    except (OSError, ValueError, KeyError):
        return ["Tools/audio/sources.json is missing or cannot be read"]
    return list_problems(files, folder) + stamp_problems(files, stamp_path, synth, loops)


def main():
    found = problems()
    for line in found:
        print(line)
    if found:
        print("A changed sound: python Tools/audio/sources.py --update. A new one: add it to Tools/audio/sources.json "
              "and CREDITS.md. A changed script: run it again and commit Tools/audio/synth.sha256 (docs/CI.md).")
        return 1
    print("The sounds in core.audio are listed with their licences, and the scripts match them.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
