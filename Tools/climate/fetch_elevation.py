"""Fetches the mean height of the land of every half-degree cell, for build_world_climate.py, from the Copernicus DEM GLO-90.

The public copy of the DEM, https://copernicus-dem-90m.s3.amazonaws.com/ (docs/MAPS.md), has a tile for every square degree
with land. Only the smallest overview in each is read (300 rows, some 370 m; an average of the full tile, as the bucket's
readme says), by two range requests: up to 5 GB pass, a list of 1.5 MB stays. Antarctica is left out: the climate has none.

Usage: python fetch_elevation.py <raw folder>/cop90.csv
It goes on where it stopped. Needs numpy.

Each line of the list: tile, then for its south-west, south-east, north-west and north-east quarter the sum of the heights in
centimetres, each times its row's weight (a thousand times the cosine of the latitude), and the sum of the weights. Heights
of exactly 0 are the sea and left out; land below the sea counts, and so do lakes, at their level.
"""
import concurrent.futures
import http.client
import math
import pathlib
import struct
import sys
import threading
import time
import zlib

import numpy as np

HOST = "copernicus-dem-90m.s3.amazonaws.com"
CONNECTIONS = 8
local = threading.local()


def get(path, span=None):
    for attempt in range(8):
        try:
            if getattr(local, "link", None) is None:
                local.link = http.client.HTTPSConnection(HOST, timeout=60)
            headers = {"User-Agent": "python"}
            if span:
                headers["Range"] = f"bytes={span[0]}-{span[1]}"
            local.link.request("GET", path, headers=headers)
            answer = local.link.getresponse()
            data = answer.read()
            if answer.status == (206 if span else 200) and (not span or len(data) == span[1] - span[0] + 1):
                return data
            error = f"{answer.status}, {len(data)} bytes"
        except (OSError, http.client.HTTPException) as e:
            error = repr(e)
        local.link = None
        time.sleep(2 ** attempt)
    raise IOError(f"{path}: {error}")


def smallest(head):
    """The tags of the last image of a little-endian TIFF whose tags all lie in its first bytes."""
    assert head[:4] == b"II*\0"
    at, tags = struct.unpack_from("<I", head, 4)[0], None
    while at:
        count, tags = struct.unpack_from("<H", head, at)[0], {}
        for i in range(count):
            tag, kind, n, value = struct.unpack_from("<HHII", head, at + 2 + 12 * i)
            tags[tag] = value & 0xFFFF if kind == 3 and n == 1 else value
        at = struct.unpack_from("<I", head, at + 2 + 12 * count)[0]
    return tags


def heights(name):
    """The smallest overview of a tile, metres, its first row the northernmost."""
    path = f"/{name}/{name}.tif"
    t = smallest(get(path, (0, 1023)))
    width, rows, stride = t[256], t[257], t[322]
    # 32-bit floats, deflated, the floating-point predictor, all in one block
    assert (t[258], t[339], t[317]) == (32, 3, 3) and t[259] in (8, 32946) and rows == 300 and width <= stride and rows <= t[323], (name, t)
    packed = get(path, (t[324], t[324] + t[325] - 1))
    data = zlib.decompressobj().decompress(packed, rows * stride * 4)
    planes = np.cumsum(np.frombuffer(data, np.uint8).reshape(rows, stride * 4), axis=1, dtype=np.uint8).reshape(rows, 4, stride)
    return np.ascontiguousarray(planes.transpose(0, 2, 1)[:, :width]).view(">f4")[:, :, 0].astype(np.float64)


def line(name):
    z = heights(name)
    assert np.isfinite(z).all() and z.min() > -600 and z.max() < 9000, (name, z.min(), z.max())
    parts = name.split("_")                                                # Copernicus_DSM_COG_30_N46_00_E008_00_DEM
    south = int(parts[4][1:]) * (1 if parts[4][0] == "N" else -1)
    rows, width = z.shape
    centimetres = np.rint(z * 100).astype(np.int64)
    weights = np.array([round(1000 * math.cos(math.radians(south + 1 - (r + 0.5) / rows))) for r in range(rows)], np.int64)[:, None]
    weights = np.where(z != 0, weights, 0)
    out = [name]
    for r in (slice(rows // 2, rows), slice(0, rows // 2)):
        for c in (slice(0, width // 2), slice(width // 2, width)):
            out += [str((centimetres * weights)[r, c].sum()), str(weights[r, c].sum())]
    return ",".join(out)


def main(output):
    output = pathlib.Path(output)
    names = [n for n in get("/tileList.txt").decode("ascii").split() if not (n.split("_")[4][0] == "S" and int(n.split("_")[4][1:]) > 60)]
    done = {}
    if output.exists():
        for text in output.read_text(encoding="ascii").splitlines():
            if text.count(",") == 8:
                done[text.split(",")[0]] = text
    print(len(names), "tiles,", len(done), "there already", flush=True)
    with open(output, "a", encoding="ascii", newline="\n") as file, concurrent.futures.ThreadPoolExecutor(CONNECTIONS) as pool:
        for i, text in enumerate(pool.map(line, [n for n in names if n not in done])):
            done[text.split(",")[0]] = text
            file.write(text + "\n")
            file.flush()
            if i % 1000 == 999:
                print(i + 1, flush=True)
    output.write_text("".join(done[n] + "\n" for n in sorted(names)), encoding="ascii", newline="\n")
    print("done", len(names), flush=True)


if __name__ == "__main__":
    main(*sys.argv[1:])
