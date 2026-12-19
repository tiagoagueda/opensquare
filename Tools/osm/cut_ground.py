#!/usr/bin/env python3
"""Cuts the ground under a height fixture from a local Copernicus GLO-30 tile (issue #1254).

The height fixtures of the Unity-free tests (DotNet/OpenSquare.Pure.Tests/Fixtures/Heights) are an OSM
clip cut by cut_clips.py and the surface model's heights over the same box, a little wider, as the game
reads them for a real map. Each box in Tools/osm/height_clips.tsv becomes <name>.ground:

    # comment lines
    south west step_lat step_lon rows cols
    rows of heights in metres, south to north, each west to east

    uv run -q --no-project --python 3.11 --with tifffile --with imagecodecs --with numpy \\
        python Tools/osm/cut_ground.py --tiles C:/path/to/Cache/copernicus
    ... --only steep-a1-alverca

It reads the tiles already on disk (the game's own cache) only; it never downloads anything. The same
tiles give the same bytes.
"""

from __future__ import annotations

import argparse
import csv
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BOXES = Path(__file__).with_name("height_clips.tsv")
OUT = ROOT / "DotNet" / "OpenSquare.Pure.Tests" / "Fixtures" / "Heights"
METRES_PER_DEGREE = 111_320.0  # OsmStreetNetwork.MetresPerDegree
MARGIN_M = 100.0  # past the clip's box, so its edge pieces' ground is read between cells


def tile_name(lat: int, lon: int) -> str:
    ns = f"N{lat:02d}" if lat >= 0 else f"S{-lat:02d}"
    ew = f"E{lon:03d}" if lon >= 0 else f"W{-lon:03d}"
    return f"Copernicus_DSM_COG_10_{ns}_00_{ew}_00_DEM.tif"


def cut(row: dict[str, str], tiles: Path, out: Path) -> None:
    import numpy as np
    import tifffile

    lat, lon, half = float(row["lat"]), float(row["lon"]), float(row["half_m"]) + MARGIN_M
    dlat = half / METRES_PER_DEGREE
    dlon = half / (METRES_PER_DEGREE * math.cos(math.radians(lat)))
    south, north, west, east = lat - dlat, lat + dlat, lon - dlon, lon + dlon
    tlat, tlon = math.floor(south), math.floor(west)
    if math.floor(north) != tlat or math.floor(east) != tlon:
        sys.exit(f"cut_ground: {row['name']} spans two tiles")
    path = tiles / tile_name(tlat, tlon)
    if not path.exists():
        sys.exit(f"cut_ground: {path} is not on disk (this tool never downloads)")
    with tifffile.TiffFile(path) as tif:
        page = tif.pages[0]
        heights = page.asarray()
        rows_all, cols_all = heights.shape
        # Each pixel's value is at its north-west corner's place: rows from the tile's north edge, columns from its west.
        step_lat, step_lon = 1.0 / rows_all, 1.0 / cols_all
    j0 = max(0, math.floor((tlat + 1 - north) / step_lat))
    j1 = min(rows_all - 1, math.ceil((tlat + 1 - south) / step_lat))
    i0 = max(0, math.floor((west - tlon) / step_lon))
    i1 = min(cols_all - 1, math.ceil((east - tlon) / step_lon))
    block = np.asarray(heights[j0 : j1 + 1, i0 : i1 + 1], dtype=np.float64)[::-1]  # south to north
    rows, cols = block.shape
    grid_south = tlat + 1 - j1 * step_lat
    grid_west = tlon + i0 * step_lon
    lines = [
        f"# {row['name']}: Copernicus GLO-30 surface heights, metres, from {path.name} (read locally by Tools/osm/cut_ground.py).",
        "# south west step_lat step_lon rows cols; then rows south to north, each west to east.",
        f"{grid_south:.9f} {grid_west:.9f} {step_lat:.12f} {step_lon:.12f} {rows} {cols}",
    ]
    for r in range(rows):
        lines.append(" ".join(f"{v:.2f}" for v in block[r]))
    target = out / f"{row['name']}.ground"
    target.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"{target.name}: {rows} x {cols} heights, {target.stat().st_size // 1024} KB")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--tiles", required=True, type=Path, help="a folder of Copernicus GLO-30 tiles already on disk")
    ap.add_argument("--boxes", type=Path, default=BOXES)
    ap.add_argument("--out", type=Path, default=OUT)
    ap.add_argument("--only", action="append", default=[], help="cut only this box (repeatable)")
    args = ap.parse_args()
    with args.boxes.open(encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader((line for line in f if not line.startswith("#")), delimiter="\t"))
    args.out.mkdir(parents=True, exist_ok=True)
    for row in rows:
        if args.only and row["name"] not in args.only:
            continue
        cut(row, args.tiles, args.out)


if __name__ == "__main__":
    main()
