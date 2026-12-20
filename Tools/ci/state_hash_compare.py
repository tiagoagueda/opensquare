#!/usr/bin/env python3
"""Compares two traffic state-hash traces from two players (issue #981; docs/PERFORMANCE.md).

    python3 Tools/ci/state_hash_compare.py windows.txt linux.txt

A player started with `-osstatehashtrace <ticks> <file>` (TrafficStateTrace.cs)
writes one line a tick for each test grid:

    <grid> <tick> <agents> <hash> <place> <speed> <step> <turn> <admission>

The two files must be byte-identical. When they are not, this names the first
line that differs, and for a tick line the grid, the tick and the parts of the
step whose hashes differ (place and step: moving; speed: car following; turn:
requests; admission: junctions letting agents through), then the first
difference in every other grid. Traces written before the parts were added
(four columns) still compare; they name only the tick.

Exits 0 when the files are identical, 1 when they differ, 2 when one cannot be
read. Standard library only.
"""

import sys

# The parts after the whole hash, in the order TrafficStateTrace.PartNames writes them.
DEFAULT_PARTS = ("place", "speed", "step", "turn", "admission")

# The part of the step that writes each part of an agent's state.
STEP_PART = {
    "place": "moving",
    "speed": "car following",
    "step": "moving",
    "turn": "requests",
    "admission": "admission",
}


def part_names(lines):
    """The part names from the trace's `columns:` line, or the default ones."""
    for line in lines[:5]:
        if line.startswith("columns: "):
            words = line[len("columns: "):].split(" (")[0].split()
            if words[:4] == ["grid", "tick", "agents", "hash"]:
                return tuple(words[4:])
    return DEFAULT_PARTS


def tick_line(line):
    """(grid, tick, agents, hash, parts) of a tick line, or None for any other line."""
    words = line.split()
    if len(words) < 4 or not words[1].isdigit() or not words[2].isdigit():
        return None
    return words[0], int(words[1]), int(words[2]), words[3], words[4:]


def describe(a, b, names):
    """Says how two lines differ, in a sentence."""
    ta, tb = tick_line(a), tick_line(b)
    if ta is None or tb is None or ta[0] != tb[0] or ta[1] != tb[1]:
        return "the lines differ:\n  first:  " + a + "\n  second: " + b
    grid, tick = ta[0], ta[1]
    said = []
    if ta[2] != tb[2]:
        said.append("agents on the network %d against %d" % (ta[2], tb[2]))
    parts = [names[i] if i < len(names) else "part %d" % (i + 1)
             for i in range(max(len(ta[4]), len(tb[4])))
             if i >= len(ta[4]) or i >= len(tb[4]) or ta[4][i] != tb[4][i]]
    if parts:
        steps = []
        for p in parts:
            s = STEP_PART.get(p)
            if s and s not in steps:
                steps.append(s)
        said.append("these parts differ: " + ", ".join(parts)
                    + (" (written by: " + ", ".join(steps) + ")" if steps else ""))
    elif ta[3] != tb[3]:
        said.append("the hash differs (this trace has no parts)")
    return "grid %s, tick %d: %s" % (grid, tick, "; ".join(said) or "the lines differ")


def compare(first, second):
    """(identical, report lines) for two traces' text."""
    a, b = first.splitlines(), second.splitlines()
    if a == b and first == second:
        return True, ["The traces are identical (%d lines)." % len(a)]
    names = part_names(a)
    report = []
    seen_grids = set()
    for i in range(max(len(a), len(b))):
        la = a[i] if i < len(a) else None
        lb = b[i] if i < len(b) else None
        if la == lb:
            continue
        if la is None or lb is None:
            report.append("Line %d: the %s trace ends here." % (i + 1, "first" if la is None else "second"))
            break
        grid = (tick_line(la) or (la.split(" ", 1)[0],))[0]
        if not report:
            report.append("First difference, line %d: %s" % (i + 1, describe(la, lb, names)))
            seen_grids.add(grid)
        elif grid not in seen_grids and tick_line(la) is not None:
            report.append("First difference in grid %s, line %d: %s" % (grid, i + 1, describe(la, lb, names)))
            seen_grids.add(grid)
    if not report:
        report.append("The traces differ only in their line endings or final newline.")
    return False, report


def main(argv):
    if len(argv) != 3:
        print(__doc__.strip().splitlines()[2].strip())
        return 2
    texts = []
    for path in argv[1:]:
        try:
            with open(path, "r", encoding="utf-8", newline="") as f:
                texts.append(f.read())
        except (OSError, UnicodeDecodeError) as e:
            print("Cannot read %s: %s" % (path, e))
            return 2
    same, report = compare(texts[0], texts[1])
    for line in report:
        print(line)
    return 0 if same else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
