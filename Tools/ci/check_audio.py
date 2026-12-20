#!/usr/bin/env python3
"""Checks that the sounds were made by the committed Tools/audio/synth.py (issue #1036; docs/CI.md).

    python3 Tools/ci/check_audio.py

synth.py needs numpy and ffmpeg, and its output depends on their versions, so CI does not run it. A full run
of synth.py writes Tools/audio/synth.sha256 instead: the SHA-256 of the script (line endings as LF) and the
number of .ogg files in core.audio. This check, in plain Python, fails when the script changed, or sounds
were added or removed, without a new full run. Run python Tools/audio/synth.py and commit the stamp with the
sounds.
"""

import hashlib
import json
import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SYNTH = os.path.join(REPO, "Tools", "audio", "synth.py")
STAMP = os.path.join(REPO, "Tools", "audio", "synth.sha256")
SOUNDS = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", "core.audio")


def source_hash(path=SYNTH):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read().replace(b"\r\n", b"\n")).hexdigest()


def sound_count(folder=SOUNDS):
    return sum(1 for _, _, names in os.walk(folder) for n in names if n.endswith(".ogg"))


def problems(stamp_path=STAMP, synth=SYNTH, folder=SOUNDS):
    """What is out of date; empty when the stamp matches the script and the sounds."""
    try:
        with open(stamp_path, encoding="utf-8") as f:
            stamp = json.load(f)
    except OSError:
        return ["Tools/audio/synth.sha256 is missing"]
    found = []
    if stamp.get("synth.py") != source_hash(synth):
        found.append("Tools/audio/synth.py changed since the sounds were made")
    count = sound_count(folder)
    if stamp.get("sounds") != count:
        found.append("core.audio has %d .ogg files, the stamp says %s" % (count, stamp.get("sounds")))
    return found


def main():
    found = problems()
    for line in found:
        print(line)
    if found:
        print("Run python Tools/audio/synth.py from the repository root (numpy, ffmpeg with libvorbis) and commit "
              "the sounds with Tools/audio/synth.sha256 (docs/ASSETS.md).")
        return 1
    print("The sounds in core.audio were made by this version of synth.py.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
