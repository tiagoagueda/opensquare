"""Measures sound files as they are played, after encoding (issues #1932 and #1933).

    python Tools/audio/measure.py                       # the whole base package, with the [gain] of audio.toml
    python Tools/audio/measure.py <file or folder> ...  # any files, without a gain

One line per file, tab separated:
  LUFS      loudness of the whole file (ITU-R BS.1770); "-" for a sound shorter than 3 s
  range     loudness range in LU (EBU R 128); "-" for the same
  loudest   loudness of the loudest 0.4 s, with silence round a short sound: how loud it seems when it plays
  peak      true peak in dBFS, between the samples too
  step      loops (ambience/, no detail sounds): the jump from the last sample to the first, as a multiple of the
            file's own large steps (99.9 in 100 are smaller); above 1 it may click
  ends      loops: the change in level from the last 50 ms to the first, as a multiple of the file's own large
            changes (95 in 100 are smaller); above 1 it may be heard
LUFS, range and loudest include the gain, which is the last column. Needs numpy and ffmpeg.
"""
import os
import re
import subprocess
import sys
import tomllib

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sources  # noqa: E402
from synth import RATE, loudest  # noqa: E402


def decode(path):
    """The samples, channels x samples, at the file's own rate."""
    probe = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=sample_rate,channels",
                            "-of", "default=nk=1:nw=1", path], check=True, capture_output=True, text=True).stdout.split()
    raw = subprocess.run(["ffmpeg", "-v", "error", "-threads", "1", "-i", path, "-f", "f32le", "-"],
                         check=True, capture_output=True).stdout
    return np.frombuffer(raw, "<f4").reshape(-1, int(probe[1])).T.astype(np.float64), int(probe[0])


def at_rate(x, rate):
    """Resampled to the synthesiser's rate; a loudness needs no better filter than a straight line."""
    if rate == RATE:
        return x
    t = np.arange(int(x.shape[1] * RATE / rate)) * rate / RATE
    return np.vstack([np.interp(t, np.arange(x.shape[1]), ch) for ch in x])


def measure(path, loop=False):
    """(LUFS, range, loudest 0.4 s, true peak, step, ends), None for what does not apply."""
    x, rate = decode(path)
    log = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-threads", "1", "-i", path, "-af", "ebur128=peak=true",
                          "-f", "null", "-"], check=True, capture_output=True, text=True).stderr
    log = log[log.rindex("Summary:"):]
    whole, spread, top = (float(re.search(k + r":\s+(\S+)", log).group(1)) for k in ("I", "LRA", "Peak"))
    if x.shape[1] < 3 * rate:
        whole = spread = None
    step = ends = None
    if loop:
        jump = np.max(np.abs(x[:, 0] - x[:, -1]))
        step = jump / np.quantile(np.abs(np.diff(x, axis=1)), 0.999)
        n = rate // 20
        parts = x[:, :x.shape[1] // n * n].reshape(len(x), -1, n)
        db = 10 * np.log10(np.mean(parts ** 2, axis=(0, 2)) + 1e-12)
        last = 10 * np.log10(np.mean(x[:, -n:] ** 2) + 1e-12)
        ends = abs(last - db[0]) / np.quantile(np.abs(np.diff(db)), 0.95)
    return whole, spread, loudest(at_rate(x, rate)), top, step, ends


def gains(folder=sources.SOUNDS):
    """{file: gain} from audio.toml, for the sounds' ids and for music files."""
    with open(os.path.join(folder, "audio.toml"), "rb") as f:
        toml = tomllib.load(f)
    found = {}
    for name, gain in toml.get("gain", {}).items():
        files = toml["sounds"].get(name, name)
        found.update({f: gain for f in ([files] if isinstance(files, str) else files)})
    return found


def main(args):
    known = {} if args else gains()
    todo = []
    for root in args or [sources.SOUNDS]:
        todo += [(n, os.path.join(root, n)) for n in sources.sound_files(root)] if os.path.isdir(root) else [(root, root)]
    print("file\tLUFS\trange\tloudest\tpeak\tstep\tends\tgain")
    for name, path in todo:
        loop = "/ambience/" in os.path.abspath(path).replace(os.sep, "/") and "-detail-" not in name and not name.endswith("-detail.ogg")
        gain = known.get(name, 1)
        whole, spread, top, peak, step, ends = measure(path, loop)
        extra = 20 * np.log10(gain)
        cells = [whole and whole + extra, spread, top + extra, peak]
        print("\t".join([name] + ["-" if c is None else f"{c:.1f}" for c in cells]
                        + ["-" if c is None else f"{c:.2f}" for c in (step, ends)] + [str(gain)]), flush=True)


if __name__ == "__main__":
    main(sys.argv[1:])
