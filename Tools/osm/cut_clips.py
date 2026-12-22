#!/usr/bin/env python3
"""Cuts small OSM XML clips of motorway and trunk junctions from a local extract (issue #1242).

The clips are the junction fixtures of the Unity-free tests
(DotNet/OpenSquare.Pure.Tests/Fixtures/Osm, read by OsmStreetNetwork.Load).
Each named box in Tools/osm/junction_clips.tsv becomes <name>.osm: every
motorway, trunk and link way with a node in the box, whole, and the nodes it
uses, with their tags. Nothing else: no other roads, no railways, no buildings.

    uv run -q --no-project --python 3.11 --with osmium python Tools/osm/cut_clips.py \
        --extract C:/path/to/portugal-2026-12-13.osm.pbf
    ... --only cloverleaf-a16-ic19-sintra     # just these boxes (repeat --only)
    ... --check                               # the clips on disk are what the extract gives
    ... --boxes Tools/osm/class_clips.tsv --out DotNet/OpenSquare.Pure.Tests/Fixtures/Classes --every-highway
                                              # every highway way, for the road-class filter's tests (#1238)

It reads a local .osm.pbf only (pyosmium); it never downloads anything. The
output is sorted by id with tags sorted by key, so cutting again from the
same extract gives the same bytes.
"""

from __future__ import annotations

import argparse
import csv
import math
import sys
from pathlib import Path
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
BOXES = Path(__file__).with_name("junction_clips.tsv")
OUT = ROOT / "DotNet" / "OpenSquare.Pure.Tests" / "Fixtures" / "Osm"

KINDS = ("motorway", "motorway_link", "trunk", "trunk_link")
METRES_PER_DEGREE = 111_320.0  # OsmStreetNetwork.MetresPerDegree
MAX_BYTES = 1_000_000  # a clip stays well under this


class Box:
    def __init__(self, row: dict[str, str]):
        self.name = row["name"]
        self.lat = float(row["lat"])
        self.lon = float(row["lon"])
        self.half = float(row["half_m"])
        self.what = row["what"]
        dlat = self.half / METRES_PER_DEGREE
        dlon = self.half / (METRES_PER_DEGREE * math.cos(math.radians(self.lat)))
        self.south, self.north = self.lat - dlat, self.lat + dlat
        self.west, self.east = self.lon - dlon, self.lon + dlon

    def holds(self, lat: float, lon: float) -> bool:
        return self.south <= lat <= self.north and self.west <= lon <= self.east


def read_boxes(path: Path) -> list[Box]:
    with path.open(encoding="utf-8", newline="") as f:
        rows = [r for r in csv.DictReader((line for line in f if not line.startswith("#")), delimiter="\t")]
    boxes = [Box(r) for r in rows]
    names = [b.name for b in boxes]
    if len(set(names)) != len(names):
        sys.exit("cut_clips: two boxes share a name")
    return boxes


def read_extract(extract: Path, boxes: list[Box], every: bool = False):
    """The motorway, trunk and link ways (every highway way with every) with a node in any box, and the nodes they use."""
    import osmium
    import osmium.filter as osm_filter

    ways = {}
    wanted = osm_filter.KeyFilter("highway") if every else osm_filter.TagFilter(*[("highway", k) for k in KINDS])
    for w in osmium.FileProcessor(str(extract), osmium.osm.WAY).with_filter(wanted):
        ways[w.id] = ([n.ref for n in w.nodes], {t.k: t.v for t in w.tags})
    need = {n for refs, _ in ways.values() for n in refs}
    nodes = {}
    for n in osmium.FileProcessor(str(extract), osmium.osm.NODE).with_filter(osm_filter.IdFilter(need)):
        if n.location.valid():
            nodes[n.id] = (n.location.lat, n.location.lon, {t.k: t.v for t in n.tags})
    return ways, nodes


def clip(box: Box, ways, nodes, source: str, every: bool = False) -> str:
    kept = sorted(i for i, (refs, _) in ways.items() if any(r in nodes and box.holds(nodes[r][0], nodes[r][1]) for r in refs))
    used = sorted({r for i in kept for r in ways[i][0] if r in nodes})
    lines = [
        "<?xml version='1.0' encoding='UTF-8'?>",
        "<!-- Map data (c) OpenStreetMap contributors, ODbL 1.0 (https://www.openstreetmap.org/copyright). -->",
        f"<!-- {box.name}: {box.what}. Cut by Tools/osm/cut_clips.py from {source}: {'every highway way' if every else 'motorway, trunk and link ways'}"
        f" with a node within {box.half:.0f} m of {box.lat:.5f}, {box.lon:.5f} (issue #1242). -->",
        '<osm version="0.6" generator="OpenSquare cut_clips.py">',
        f'  <bounds minlat="{box.south:.7f}" minlon="{box.west:.7f}" maxlat="{box.north:.7f}" maxlon="{box.east:.7f}"/>',
    ]
    for n in used:
        lat, lon, tags = nodes[n]
        head = f'  <node id="{n}" lat="{lat:.7f}" lon="{lon:.7f}"'
        if not tags:
            lines.append(head + "/>")
            continue
        lines.append(head + ">")
        lines.extend(f"    <tag k={quoteattr(k)} v={quoteattr(tags[k])}/>" for k in sorted(tags))
        lines.append("  </node>")
    for i in kept:
        refs, tags = ways[i]
        lines.append(f'  <way id="{i}">')
        lines.extend(f'    <nd ref="{r}"/>' for r in refs if r in nodes)
        lines.extend(f"    <tag k={quoteattr(k)} v={quoteattr(tags[k])}/>" for k in sorted(tags))
        lines.append("  </way>")
    lines.append("</osm>")
    return "\n".join(lines) + "\n"


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--extract", required=True, type=Path, help="a local .osm.pbf (never downloaded by this tool)")
    ap.add_argument("--boxes", type=Path, default=BOXES)
    ap.add_argument("--out", type=Path, default=OUT)
    ap.add_argument("--only", action="append", default=[], help="cut only this box (repeatable)")
    ap.add_argument("--check", action="store_true", help="fail when a clip on disk differs from a fresh cut")
    ap.add_argument("--every-highway", action="store_true", help="every highway way, not only motorway, trunk and links (class_clips.tsv)")
    args = ap.parse_args()

    boxes = read_boxes(args.boxes)
    if args.only:
        unknown = set(args.only) - {b.name for b in boxes}
        if unknown:
            sys.exit(f"cut_clips: no box named {', '.join(sorted(unknown))}")
        boxes = [b for b in boxes if b.name in args.only]
    ways, nodes = read_extract(args.extract, boxes, args.every_highway)
    args.out.mkdir(parents=True, exist_ok=True)
    stale = 0
    for box in boxes:
        text = clip(box, ways, nodes, args.extract.name, args.every_highway)
        size = len(text.encode("utf-8"))
        if size > MAX_BYTES:
            sys.exit(f"cut_clips: {box.name} is {size} bytes, over {MAX_BYTES}: make its box smaller")
        path = args.out / f"{box.name}.osm"
        if args.check:
            same = path.exists() and path.read_text(encoding="utf-8") == text
            stale += 0 if same else 1
            print(f"{'same ' if same else 'DIFFERS'} {path.name}")
            continue
        path.write_text(text, encoding="utf-8", newline="\n")
        print(f"{path.name}: {text.count('<way ')} ways, {text.count('<node ')} nodes, {size // 1024} KB")
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main())
