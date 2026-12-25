#!/usr/bin/env python3
"""How the ground lies under every located landmark, for Tools/assets/landmark_blueprints.py (issue #1656).

    uv run --no-project --with rasterio --with numpy python Tools/assets/survey/landmark_ground.py [--hills] [id ...]

Reads the Copernicus DEM GLO-30, as the game's maps do (30 m, buildings and trees included), at each landmark that has no
[structure]. Run by hand, from the repository: it needs the network, so the generators never run it; what it finds is
written into landmark_blueprints.py by hand (NO_PAD, HILLS).

Without --hills: what a flat pad would do. pad: its height, the median along the outline; steep: the 90th percentile of the
rise or fall along the outline over the band it fades in: above 2 the game makes no pad (GroundField.MaxLevelSlope).
With --hills: for shaped ground. floor: the median height under the landmark; band: the narrowest in which nine tenths of
the outline are met at STEEP metres a metre or less; lowest: the lowest ground inside the outline, near 0 where it would reach
the sea, which shaped ground refuses.
"""

import argparse
import concurrent.futures as cf
import glob
import math
import os
import sys
import tomllib

os.environ.setdefault("GDAL_DISABLE_READDIR_ON_OPEN", "EMPTY_DIR")
os.environ.setdefault("CPL_VSIL_CURL_ALLOWED_EXTENSIONS", ".tif")

import numpy as np  # noqa: E402
import rasterio  # noqa: E402
from rasterio.windows import from_bounds  # noqa: E402

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from landmark_blueprints import HILLS, PACKAGES, band_of  # noqa: E402

M = 111320.0
STEEP = 1.5
BANDS = (6, 8, 10, 12, 15, 20, 25, 30, 40, 50, 60, 80, 100, 120, 150, 200)


class Heights:
    """The heights round one landmark, at (x, z) in its own axes."""

    def __init__(self, t, reach):
        at = t["location"]
        self.lat, self.lon, self.h = at["latitude"], at["longitude"], math.radians(at.get("heading_deg", 0))
        n, e = math.floor(self.lat), math.floor(self.lon)
        name = f"Copernicus_DSM_COG_10_{'N' if n >= 0 else 'S'}{abs(n):02d}_00_{'E' if e >= 0 else 'W'}{abs(e):03d}_00_DEM"
        dn, de = reach / M + .0012, reach / (M * math.cos(math.radians(self.lat))) + .0012
        with rasterio.open(f"/vsicurl/https://copernicus-dem-30m.s3.amazonaws.com/{name}/{name}.tif") as r:
            win = from_bounds(self.lon - de, self.lat - dn, self.lon + de, self.lat + dn, r.transform).round_offsets().round_lengths()
            self.a = r.read(1, window=win, boundless=True, fill_value=0)
            self.t = r.window_transform(win)

    def at(self, x, z):
        e, n = x * math.cos(self.h) + z * math.sin(self.h), -x * math.sin(self.h) + z * math.cos(self.h)
        c, r = ~self.t * (self.lon + e / (M * math.cos(math.radians(self.lat))), self.lat + n / M)
        i, j = min(max(int(math.floor(r - .5)), 0), self.a.shape[0] - 2), min(max(int(math.floor(c - .5)), 0), self.a.shape[1] - 2)
        u, v = r - .5 - i, c - .5 - j
        a = self.a
        return float((1 - u) * (1 - v) * a[i, j] + (1 - u) * v * a[i, j + 1] + u * (1 - v) * a[i + 1, j] + u * v * a[i + 1, j + 1])

    def outline(self, w, d):
        pts = [(w * s, d * (2 * k / 32 - 1)) for s in (-1, 1) for k in range(33)] + [(w * (2 * k / 32 - 1), d * s) for s in (-1, 1) for k in range(33)]
        return np.array([self.at(*p) for p in pts])

    def under(self, w, d):
        return np.array([self.at(w * (2 * i / 14 - 1), d * (2 * j / 14 - 1)) for i in range(15) for j in range(15)])


def one(t):
    w, d = t["width_m"] / 2, t["depth_m"] / 2
    g = Heights(t, math.hypot(w, d) + BANDS[-1])
    band = band_of(t["width_m"], t["depth_m"])
    ring, under = g.outline(w + band, d + band), g.under(w, d)
    pad, floor = float(np.median(ring)), HILLS.get(t["id"], (float(np.median(under)), 0))[0]

    def away(b):
        return float(np.percentile(abs(g.outline(w + b, d + b) - floor), 90))

    hill = next((b for b in BANDS if away(b) <= STEEP * b), BANDS[-1])
    return dict(id=t["id"], w=t["width_m"], d=t["depth_m"], pad=pad, steep=float(np.percentile(abs(ring - pad), 90)) / band,
                floor=floor, low=float(under.min()), high=float(under.max()), band=band, hill=hill, away=away(hill),
                lowest=float(g.under(w + hill, d + hill).min()))


def safe(t):
    for _ in range(3):
        try:
            return one(t)
        except Exception as e:  # noqa: BLE001 - a tile that is not there, or the network
            why = str(e)[:90]
    return dict(id=t["id"], error=why)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--hills", action="store_true", help="the floor and band of shaped ground, of HILLS unless ids are given")
    ap.add_argument("ids", nargs="*")
    args = ap.parse_args()
    todo = []
    for path in sorted(glob.glob(os.path.join(PACKAGES, "*", "assets", "*", "asset.toml"))):
        with open(path, "rb") as f:
            t = tomllib.load(f)
        if "location" in t and "structure" not in t and (t["id"] in args.ids or not args.ids and (not args.hills or t["id"] in HILLS)):
            todo.append(t)
    with cf.ThreadPoolExecutor(16) as pool:
        found = list(pool.map(safe, todo))
    for r in sorted(found, key=lambda r: -r.get("steep", 1e9)):
        if "error" in r:
            print(f"{r['id']:40} {r['error']}")
            continue
        site = f"{r['id']:40} {r['w']:6.0f} x {r['d']:<6.0f} under it {r['low']:7.1f} to {r['high']:7.1f}"
        if args.hills:
            print(f"{site}  floor {r['floor']:7.1f}  band {r['hill']:4} ({r['away']:.0f} m away)  lowest {r['lowest']:.1f}")
        else:
            print(f"{site}  pad {r['pad']:7.1f}  band {r['band']:5}  steep {r['steep']:.2f}")


if __name__ == "__main__":
    main()
