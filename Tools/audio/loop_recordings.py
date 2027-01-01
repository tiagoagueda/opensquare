"""Turns downloaded field recordings into the seamless ambience loops of core.audio.

The recordings themselves are not kept in the repository; CREDITS.md in the
package names each one with its author, source page and licence. To rebuild:
download the files listed in RECORDINGS into one folder, then run, from the
repository root (needs numpy and ffmpeg with libvorbis). A download that is not
the file of Tools/audio/sources.json (by SHA-256) is refused (issue #1934):

    python Tools/audio/loop_recordings.py <folder with the downloads>
    python Tools/audio/loop_recordings.py <folder with the downloads> --try FOLDER            # every other version
    python Tools/audio/loop_recordings.py <folder with the downloads> --use FILE=VERSION ...  # put one in the package

As in synth.py, a file may have another version (ALTERNATIVES); Tools/audio/sources.json names the one in use.

Each loop is a stretch of the recording, the quietest-varying one of its
length unless a start is given, with its end crossfaded into its start so it
repeats without a seam.
"""
import os
import subprocess
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
import sources  # noqa: E402
from synth import (OUT, RATE, candidate, encode, highpass, level, loudness, need_fresh_stamp, read_choices,  # noqa: E402
                   record, source_hash, spectrum_filter, write_stamp)

# output, source file, loop seconds, start seconds (None: pick the steadiest stretch), high-pass Hz, loudness dB RMS
RECORDINGS = [
    ("ambience/water-river.ogg", "433589_jackthemurray_stream-river-water-up-close.wav", 40, None, 80, -20),
    ("ambience/birds-dawn.ogg", "Dawn_chorus_at_Glencairnie_big_bungalow_Craigmore_DM.ogg", 45, None, 250, -21),
    ("ambience/birds-breeze.ogg", "Gentle_breeze_and_birds_singing.ogg", 28, 1.0, 150, -21),
    ("ambience/insects-pond.ogg", "Nature_sounds_ambience_in_a_Dordogne_pond.ogg", 45, None, 120, -22),
]

# Other versions, {path: (None, {version: the loop before levelling -> new one})}: the same stretch of the same
# recording, levelled by loudness as the ear weighs it, with its peaks turned down instead of cut off (#1933).
ALTERNATIVES = {
    "ambience/water-river.ogg": (None, {"level": lambda loop: level(loop, -17.5, loudness)}),
    "ambience/birds-dawn.ogg": (None, {"level": lambda loop: level(loop, -17.5, loudness)}),
    "ambience/birds-breeze.ogg": (None, {"level": lambda loop: level(loop, -17.5, loudness)}),
}

FADE = 3.0


def decode(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-ac", "2", "-ar", str(RATE), "-"],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, dtype="<f4").reshape(-1, 2).T.astype(np.float64)


def steadiest(x, length):
    """Start (in samples) of the stretch whose loudness varies least, so no loud event sits in the loop."""
    hop = RATE // 2
    frames = np.sqrt(np.array([np.mean(x[:, i:i + hop] ** 2) for i in range(0, x.shape[1] - hop, hop)]) + 1e-12)
    db = 20 * np.log10(frames)
    window = int((length + FADE) * 2)
    best, best_score = 0, None
    for s in range(0, len(db) - window):
        w = db[s:s + window]
        score = np.std(w) + 0.5 * max(0, np.max(w) - np.median(w) - 6)
        if best_score is None or score < best_score:
            best, best_score = s, score
    return best * hop


def make_loop(x, length):
    n, f = int(length * RATE), int(FADE * RATE)
    seg = x[:, : n + f]
    out = seg[:, :n].copy()
    k = np.linspace(0, np.pi / 2, f)
    out[:, :f] = seg[:, :f] * np.sin(k) + seg[:, n:n + f] * np.cos(k)
    return out


def cut(folder, output, source, length, start, hp):
    """The loop from a download, before it is levelled."""
    x = decode(os.path.join(folder, source))
    if x.shape[1] < (length + FADE) * RATE:
        sys.exit(f"{source} is shorter than {length + FADE} s")
    s = int(start * RATE) if start is not None else steadiest(x, length)
    print(f"  {output} from {source} at {s / RATE:.1f} s")
    return spectrum_filter(make_loop(x[:, s:], length), highpass(hp, 2))


def levelled(output, loop, recipe, rms):
    if recipe != sources.FIRST:
        return ALTERNATIVES[output][1][recipe](loop)
    gain = 10 ** (rms / 20) / (np.sqrt(np.mean(loop ** 2)) + 1e-12)
    return np.clip(loop * gain, -0.98, 0.98)


def main(folder, args):
    wrong = [p for p in (sources.original_problem(r[0], os.path.join(folder, r[1])) for r in RECORDINGS) if p]
    if wrong:
        sys.exit("\n".join(wrong))
    me = source_hash(__file__)
    chosen = None
    if args[:1] == ["--use"] and len(args) > 1:
        need_fresh_stamp("loop_recordings.py", me)
        need_fresh_stamp("synth.py", source_hash())
        chosen = read_choices(args[1:], ALTERNATIVES)
    elif args and not (args[0] == "--try" and len(args) == 2):
        sys.exit(__doc__)
    for output, source, length, start, hp, rms in RECORDINGS:
        package = os.path.join(OUT, output)
        if chosen is not None:
            todo = [(chosen[output], package)] if output in chosen else []
        elif args:
            todo = [(v, candidate(args[1], output, v)) for v in ALTERNATIVES.get(output, (None, {}))[1]]
        else:
            todo = [(sources.recipe(output), package)]
        if todo:
            loop = cut(folder, output, source, length, start, hp)
        for recipe, path in todo:
            encode(path, levelled(output, loop, recipe, rms), 4)
    if chosen is not None:
        record("loop_recordings.py", me, chosen)
    elif not args:
        write_stamp({"loop_recordings.py": me, "recipes": sources.recipes(sources.load())})


if __name__ == "__main__":
    if len(sys.argv) < 2 or not os.path.isdir(sys.argv[1]) or not os.path.isdir(OUT):
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2:])
