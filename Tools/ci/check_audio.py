#!/usr/bin/env python3
"""Checks the base sounds: where each file comes from and under which licence, and that the generated ones are
those of the committed scripts (issues #1036 and #1934; docs/CI.md).

    python3 Tools/ci/check_audio.py

Every sound file of core.audio, and any other in Assets/StreamingAssets, has an entry in Tools/audio/sources.json
with its SHA-256, author and licence (CC0, public domain or CC BY only), and its package's CREDITS.md names the
file and the author and gives the same licence. The hashes are also right on a checkout with Git LFS pointers.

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
CREDITED = re.compile(r"CC0 1\.0|Public domain|(?:CC BY|Attribution) [1-4]\.[05]")
QUOTED = re.compile(r"`([^`\n]+)`")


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


def credited_licences(name, credits):
    """The licences CREDITS.md gives for a file: in the table row that names it, else in the text of its section.

    Where the file is named in full, sections that only cover it with a pattern do not count."""
    def given(text):
        return {m.replace("Attribution", "CC BY") for m in CREDITED.findall(text)}

    for names in (lambda text: name in QUOTED.findall(text), lambda text: covered(name, QUOTED.findall(text))):
        found = set()
        for section in re.split(r"(?m)^(?=## )", credits):
            if names(section):
                lines = section.split("\n")
                rows = [line for line in lines if line.startswith("|")]
                text = "\n".join(line for line in lines if not line.startswith("|"))
                found |= given("\n".join(r for r in rows if names(r))) or given(text)
        if found:
            return found
    return set()


def credits_of(path, root):
    """(the folder with the nearest CREDITS.md at or above a file, its text); (None, "") when there is none."""
    folder, root = os.path.dirname(os.path.abspath(path)), os.path.abspath(root)
    while True:
        try:
            with open(os.path.join(folder, "CREDITS.md"), encoding="utf-8") as f:
                return folder, f.read()
        except OSError:
            if folder == root or folder == os.path.dirname(folder):
                return None, ""
            folder = os.path.dirname(folder)


def list_problems(files, folder=sources.SOUNDS, root=sources.STREAMING):
    """What is wrong between the list, the files and the packages' CREDITS.md."""
    if not os.path.isfile(os.path.join(folder, "CREDITS.md")):
        return ["core.audio has no CREDITS.md"]
    present = sources.present_files(folder, root)
    found = ["%s: listed in Tools/audio/sources.json, but the file is gone" % n for n in sorted(set(files) - set(present))]
    for name, path in present.items():
        home, credits = credits_of(path, root)
        inside = os.path.relpath(path, home).replace(os.sep, "/") if home else name
        named = covered(inside, QUOTED.findall(credits))
        if not home:
            found.append("%s: its package has no CREDITS.md" % name)
        elif not named:
            found.append("%s: CREDITS.md neither names it nor covers it with a pattern" % name)
        entry = files.get(name)
        if entry is None:
            found.append("%s: no entry in Tools/audio/sources.json" % name)
            continue
        if sources.sha256_of(path) != entry.get("sha256"):
            found.append("%s: not the file that is listed (another SHA-256)" % name)
        origin, licence, author = entry.get("origin"), entry.get("licence"), entry.get("author")
        if origin not in ORIGINS:
            found.append("%s: origin must be one of %s" % (name, ", ".join(ORIGINS)))
        if not licence:
            found.append("%s: no licence" % name)
        elif not LICENCE.fullmatch(licence):
            found.append("%s: licence '%s' is not CC0, public domain or CC BY" % (name, licence))
        elif named and credited_licences(inside, credits) != {licence}:
            found.append("%s: the list says %s, CREDITS.md says %s" % (
                name, licence, " and ".join(sorted(credited_licences(inside, credits))) or "no licence"))
        if not author:
            found.append("%s: no author" % name)
        elif home and author not in credits:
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


def problems(list_path=sources.LIST, folder=sources.SOUNDS, stamp_path=STAMP, synth=SYNTH, loops=LOOPS,
             root=sources.STREAMING):
    try:
        files = sources.load(list_path)
    except (OSError, ValueError, KeyError):
        return ["Tools/audio/sources.json is missing or cannot be read"]
    return list_problems(files, folder, root) + stamp_problems(files, stamp_path, synth, loops)


def main():
    found = problems()
    for line in found:
        print(line)
    if found:
        print("A changed sound: python Tools/audio/sources.py --update. A new one: add it to Tools/audio/sources.json "
              "and its package's CREDITS.md. A changed script: run it again and commit Tools/audio/synth.sha256 (docs/CI.md).")
        return 1
    print("The sounds of the packages are listed with their licences, and the scripts match them.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
