#!/usr/bin/env python3
"""Label each break of the network audit with the OSM data fault beside it (issue #1241).

    python Tools/osm/label_breaks.py breaks.tsv osm_defects.tsv [--within 10] [--out breaks_labelled.tsv]

breaks.tsv is the audit's (#1240): one row per break, a place in map metres and a cause. Columns are found by their header names,
so the audit may add or reorder others. Read: x and z (or place_x and place_z, or an x z pair named x_m, z_m), and cause when there is one.
osm_defects.tsv is motorway_check.py's, in the same map metres (the same --centre).
Each break gets three columns on the right:
    label           "OSM data" when a defect lies within --within metres of it, "import" when none does, "unplaced" with no x and z
    osm_defect      the nearest defect's kind
    osm_defect_ids  its OSM ids, and its distance in metres in osm_defect_m
"""

from __future__ import annotations

import argparse
import csv
import math
import sys
from collections import Counter, defaultdict

X_NAMES = ("x", "place_x", "x_m")
Z_NAMES = ("z", "place_z", "z_m")
ADDED = ("label", "osm_defect", "osm_defect_ids", "osm_defect_m")


def read_table(path: str):
    with open(path, encoding="utf-8", newline="") as f:
        rows = list(csv.reader(f, delimiter="\t"))
    return (rows[0], rows[1:]) if rows else ([], [])


def column(header, names):
    for n in names:
        if n in header:
            return header.index(n)
    return None


def number(row, i):
    try:
        return float(row[i]) if i is not None and i < len(row) else None
    except ValueError:
        return None


class Index:
    """A grid of defects, so each break looks only at its neighbours."""

    def __init__(self, defects, cell):
        self.cell = cell
        self.grid = defaultdict(list)
        for d in defects:
            self.grid[(math.floor(d[0] / cell), math.floor(d[1] / cell))].append(d)

    def nearest(self, x, z, within):
        best = None
        cx, cz = math.floor(x / self.cell), math.floor(z / self.cell)
        for i in (cx - 1, cx, cx + 1):
            for j in (cz - 1, cz, cz + 1):
                for d in self.grid.get((i, j), ()):
                    dist = math.hypot(d[0] - x, d[1] - z)
                    if dist <= within and (best is None or (dist, d[2], d[3]) < (best[0], best[1][2], best[1][3])):
                        best = (dist, d)
        return best


def label(breaks_path: str, defects_path: str, out: str, within: float):
    dh, drows = read_table(defects_path)
    kx, kz, kk, ki = (dh.index(c) for c in ("x", "z", "kind", "osm_ids"))
    defects = [(float(r[kx]), float(r[kz]), r[kk], r[ki]) for r in drows if len(r) > max(kx, kz, kk, ki)]
    index = Index(defects, max(within, 1.0))
    header, rows = read_table(breaks_path)
    ix, iz = column(header, X_NAMES), column(header, Z_NAMES)
    counts = Counter()
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(header + list(ADDED)) + "\n")
        for r in rows:
            x, z = number(r, ix), number(r, iz)
            if x is None or z is None:
                extra = ["unplaced", "", "", ""]
            else:
                hit = index.nearest(x, z, within)
                extra = ["import", "", "", ""] if hit is None else ["OSM data", hit[1][2], hit[1][3], "%.1f" % hit[0]]
            counts[extra[0]] += 1
            f.write("\t".join(r + [""] * (len(header) - len(r)) + extra) + "\n")
    return counts


def main(argv=None) -> int:
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    p.add_argument("breaks")
    p.add_argument("defects")
    p.add_argument("--within", type=float, default=10.0, help="metres between a break and a defect (default 10)")
    p.add_argument("--out", default=None, help="default: breaks_labelled.tsv beside breaks.tsv")
    a = p.parse_args(argv)
    out = a.out or a.breaks.rsplit(".", 1)[0] + "_labelled.tsv"
    counts = label(a.breaks, a.defects, out, a.within)
    for k in sorted(counts):
        print("%-10s %d" % (k, counts[k]))
    print("written to %s" % out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
