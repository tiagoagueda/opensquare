#!/usr/bin/env python3
"""Warns when a benchmark's median is more than twice that of the last ten runs (issue #1040).

    python3 Tools/ci/bench_history.py <results folder> <this run's folder name>

The edit-mode step of .forgejo/workflows/unity.yml sets OPENSQUARE_BENCH_REPORT on pegasus, the reference
machine, for runs of `main`, so each such run leaves bench.csv in its folder of the runner's results folder
(one folder a run, named by the run number). This compares each benchmark in this run's bench.csv with the
median of the medians in the latest ten earlier folders that have one, and prints a WARNING line for each
that is more than twice as slow. At least three earlier runs are needed. It always exits 0: a warning is for
a person to look at, not a reason to stop a build (the benchmarks themselves fail only far over budget).
"""

import csv
import os
import statistics
import sys

FACTOR = 2.0
LAST = 10
LEAST = 3
FILE = "bench.csv"


def read(path):
    """Benchmark name -> median in ms. A name that appears twice (a rerun) keeps its last line."""
    found = {}
    with open(path, encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            try:
                found[row["name"]] = float(row["median_ms"])
            except (KeyError, TypeError, ValueError):
                continue
    return found


def earlier_runs(results, current):
    """Folders of runs before `current` that kept a report, newest first, at most LAST of them."""
    runs = []
    for name in os.listdir(results):
        if name.isdigit() and int(name) < int(current) and os.path.isfile(os.path.join(results, name, FILE)):
            runs.append(int(name))
    return [os.path.join(results, str(n), FILE) for n in sorted(runs, reverse=True)[:LAST]]


def warnings(now, before):
    """Warning lines for the benchmarks in `now` more than FACTOR times the median of `before` (a list of dicts)."""
    found = []
    for name, median in sorted(now.items()):
        history = [b[name] for b in before if name in b]
        if len(history) < LEAST:
            continue
        usual = statistics.median(history)
        if usual > 0 and median > FACTOR * usual:
            found.append("WARNING benchmark %s: median %.3f ms, %.1f times the median of the last %d runs (%.3f ms)"
                         % (name, median, median / usual, len(history), usual))
    return found


def main(argv):
    if len(argv) != 2:
        print(__doc__)
        return 64
    results, current = argv
    report = os.path.join(results, current, FILE)
    if not os.path.isfile(report):
        print("No benchmark report in this run.")
        return 0
    before = [read(p) for p in earlier_runs(results, current)]
    found = warnings(read(report), before)
    print("Benchmarks compared with %d earlier runs." % len(before))
    for line in found:
        print(line)
    if not found:
        print("No benchmark is more than %gx its recent median." % FACTOR)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
