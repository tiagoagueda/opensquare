"""Builds Assets/OpenSquare/Resources/Data/world_climate.bytes: the climate and the hazards of every place.

Sources, with the words that let the game pass them on (Assets/ThirdParty/CREDITS.md has the full citations):
  <raw>/cru_ts4.09.{1991.2000,2001.2010,2011.2020}.{tmp,dtr,pre,wet}.dat.nc.gz
      CRU TS 4.09, 0.5 degree land grid, https://crudata.uea.ac.uk/cru/data/hrg/cru_ts_4.09/ (later releases have another
      licence): "These datasets are made available under the Open Government Licence. You are free to use this dataset but
      you must acknowledge the source of the information. Please use the attribution Climatic Research Unit (University of
      East Anglia) and Met Office."
  <raw>/cop90.csv
      The mean height of the land of its cells: what fetch_elevation.py makes of the Copernicus DEM GLO-90,
      https://copernicus-dem-90m.s3.amazonaws.com/. Its licence (COP-DEM-GLO-90-F, "Global 90m Full, Free & Open") grants
      "reproduction", "distribution", "communication to the General Public" and "adaptation, modification and combination with
      other data and information", "worldwide and without limitation in time" and "free of charge", for two notices, which are
      in CREDITS.md: "produced using Copernicus WorldDEM-90 ..." and that the Copernicus organisations are not liable
  <raw>/power/{WS10M,WD10M}/0.<i>.<j>
      NASA POWER 10 (MERRA-2), 2001-2020 climatology of the wind at 10 m: the chunks of
      https://nasa-power.s3.amazonaws.com/merra2/temporal/power_merra2_climatology_temporal_utc.zarr
      https://nasa-power.s3.amazonaws.com/LICENSE.txt: "Attribution 4.0 International"; https://registry.opendata.aws/nasa-power/:
      "There are no restrictions on the use, access, and/or download of data from the NASA POWER Project. We request that you
      cite the NASA POWER Project when using the data provided from NASA POWER Project."
  <raw>/quakes_us/m5_*.csv
      Quakes of magnitude 5 and more, 1973-2025, as the USGS's National Earthquake Information Center published them
      (catalog=us), whatever other networks give for the same quake: two years at a time from
      https://earthquake.usgs.gov/fdsnws/event/1/query?format=csv&minmagnitude=5&catalog=us&orderby=time-asc&starttime=...
      https://www.usgs.gov/information-policies-and-instructions/copyrights-and-credits: "USGS-authored or produced data and
      information are considered to be in the U.S. Public Domain." The catalogue's other entries, ISC-GEM's among them, are not used.
  <raw>/quakes/noaa_significant.csv
      NCEI/WDS Global Significant Earthquake Database, NOAA, doi:10.7289/V5TD9V7K: year,latitude,longitude,depth,mag. Its record
      (gov.noaa.ngdc.mgg.hazards:G012153) names no licence; it says: "Access to this dataset is unrestricted"
  <raw>/tornado/1950-2025_actual_tornadoes.csv
      Storm Prediction Center, National Weather Service, https://www.spc.noaa.gov/wcm/
      https://www.weather.gov/disclaimer: "The information on National Weather Service (NWS) Web pages are in the public domain,
      unless specifically noted otherwise, and may be used without charge for any lawful purpose"
  <raw>/coastrp/COAST-RP.nc
      COAST-RP v2, Dullaart et al. (2022), https://doi.org/10.4121/13392314.v2: "Licence CC BY 4.0"
  The tornado counts of other countries (TORNADOES below) are figures from the publications named there.

Usage: python build_world_climate.py <raw folder> <tides_eot20.bytes> <output .bytes>
Needs numpy, netCDF4 and numcodecs. Everything is summed in whole numbers, so
every machine writes the same table (the deflated bytes may differ with the zlib used).

Format (deflate-compressed, little-endian): see Core/Sky/WorldClimate.cs, which reads it.
"""
import csv
import datetime as dt
import gzip
import hashlib
import math
import pathlib
import struct
import sys
import zlib

import netCDF4
import numpy as np
from numcodecs import Blosc

ROWS, COLS = 360, 720                   # the climate cells, half a degree, row 0 at 90 S
WIND_ROWS, WIND_COLS = 72, 144          # 2.5 degrees
HAZARD_ROWS, HAZARD_COLS = 180, 360     # a degree
DECADES = ["1991.2000", "2001.2010", "2011.2020"]
DAYS = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31]


def divide(a, b):
    """a / b, rounded half up, in whole numbers (b > 0)."""
    return (2 * a + b) // (2 * b)


def cru(raw, name):
    """The 1991-2020 monthly means of a CRU series, in tenths, and the cells that have them."""
    total, years = np.zeros((12, ROWS, COLS), np.int64), 0
    land = None
    for decade in DECADES:
        data = gzip.decompress((raw / f"cru_ts4.09.{decade}.{name}.dat.nc.gz").read_bytes())
        with netCDF4.Dataset("cru", memory=data) as d:
            d.set_auto_mask(False)
            values = d[name][:]
        known = values < 1e30
        here = known.all(axis=0)
        land = here if land is None else land & here
        tenths = np.rint(np.where(known, values, 0).astype(np.float64) * 10).astype(np.int64)
        total += tenths.reshape(-1, 12, ROWS, COLS).sum(axis=0)
        years += len(tenths) // 12
    assert years == 30, years
    return divide(total, years), land


def heights(raw, land):
    """The mean height of the land in each cell, metres, from the list fetch_elevation.py makes; 0 where the DEM has no land."""
    total, weight = np.zeros((ROWS, COLS), np.int64), np.zeros((ROWS, COLS), np.int64)
    for text in (raw / "cop90.csv").read_text(encoding="ascii").splitlines():
        name, *sums = text.split(",")
        parts = name.split("_")                                            # Copernicus_DSM_COG_30_N46_00_E008_00_DEM
        south = int(parts[4][1:]) * (1 if parts[4][0] == "N" else -1)
        west = int(parts[6][1:]) * (1 if parts[6][0] == "E" else -1)
        assert len(sums) == 8, text
        for k in range(4):                                                 # south-west, south-east, north-west, north-east
            r, c = (south + 90) * 2 + k // 2, (west + 180) * 2 % COLS + k % 2
            total[r, c], weight[r, c] = int(sums[2 * k]), int(sums[2 * k + 1])
    none = land & (weight == 0)
    print(none.sum(), "cells with a climate and no land in the DEM")
    assert none.sum() < 200, "the list of heights is not whole"
    return divide(total, np.maximum(weight, 1) * 100)


def wet_days(rain, days):
    """
    Days with 1 mm or more (hundredths), from CRU's days with 0.1 mm or more (tenths) and the month's rain (tenths of
    a mm). The rain of a wet day follows a gamma distribution of shape 1/2 (its share above x is erfc(sqrt(x / 2m)),
    m the mean): it gives Lisbon 11.5 days in January from CRU's 14, where the weather service counts 10.
    """
    share = [0] + [round(1000 * math.erfc(math.sqrt(10 / (2 * m))) / math.erfc(math.sqrt(1 / (2 * m)))) for m in range(1, 2001)]
    mean = np.clip(divide(rain * 10, np.maximum(days, 1)), 1, 2000)     # tenths of a mm a wet day
    return divide(np.array(share)[mean] * days, 100)


def root(value, scale):
    """The code c whose c * c / scale comes nearest to a value given as (numerator, denominator)."""
    top, bottom = value
    codes = np.arange(256, dtype=np.int64)
    # Halfway between two codes' values: (c*c + (c+1)*(c+1)) / (2 * scale).
    edges = codes[:-1] ** 2 + codes[1:] ** 2
    return np.searchsorted(edges * bottom, np.asarray(top, np.int64) * 2 * scale, "right")


def wind(raw):
    """Mean speed (quarters of a m/s) and direction (18 sectors) on the wind grid."""
    def read(name, scale):
        out = np.full((13, 361, 576), np.nan, np.float32)
        for i in range(13):
            for j in range(20):
                chunk = np.frombuffer(Blosc().decode((raw / "power" / name / f"0.{i}.{j}").read_bytes()), "<f4").reshape(13, 30, 30)
                part = out[:, i * 30:i * 30 + 30, j * 30:j * 30 + 30]
                part[...] = chunk[:, :part.shape[1], :part.shape[2]]
        return np.rint((out[:12].astype(np.float64) / scale + 1000) * 1000).astype(np.int64)   # as .zmetadata's filter says
    speed = read("WS10M", 100)                 # mm/s
    sector = divide(read("WD10M", 10), 1000) % 360
    assert speed.min() >= 0 and speed.max() < 50000
    east = np.array([round(1000 * math.sin(math.radians(a))) for a in range(360)])[sector]
    north = np.array([round(1000 * math.cos(math.radians(a))) for a in range(360)])[sector]
    ways = np.array([[round(1000 * math.sin(math.radians(a))), round(1000 * math.cos(math.radians(a)))] for a in range(0, 360, 20)])
    # The points of MERRA-2 are 0.5 by 0.625 degrees from 90 S, 180 W: 5 by 4 of them to a cell.
    def cells(v):
        return v[:, :360].reshape(12, WIND_ROWS, 5, WIND_COLS, 4).sum(axis=(2, 4))
    x, y = cells(speed * east), cells(speed * north)
    along = np.stack([x * e + y * n for e, n in ways])
    return np.minimum(divide(cells(speed), 20 * 250), 255), along.argmax(axis=0)


def unit(lat, lon):
    """Points on a globe of a million units' radius, in whole numbers."""
    p, q = np.radians(np.asarray(lat, float)), np.radians(np.asarray(lon, float))
    return np.rint(np.stack([np.cos(p) * np.cos(q), np.cos(p) * np.sin(q), np.sin(p)], axis=-1) * 1e6).astype(np.int64)


def chord(km):
    """The squared straight distance of two points km apart along the ground, on that globe."""
    return round((2e6 * math.sin(km / 6371 / 2)) ** 2)


def alone(points, size, day, counted):
    """The counted quakes that are not a larger one's foreshock or aftershock, by the windows of Gardner and Knopoff
    (1974), "Is the sequence of earthquakes in Southern California, with aftershocks removed, Poissonian?", BSSA 64."""
    order = np.nonzero(counted)[0]
    order = order[np.argsort(day[order], kind="stable")]
    p, s, d = points[order], size[order], day[order]
    left = np.ones(len(order), bool)
    for i in np.argsort(-s, kind="stable"):
        if not left[i]:
            continue
        m = s[i] / 10
        days = round(10 ** (0.032 * m + 2.7389 if m >= 6.5 else 0.5409 * m - 0.547))
        first, end = np.searchsorted(d, (d[i] - days, d[i] + days + 1))
        near = ((p[first:end] - p[i]) ** 2).sum(axis=1) <= chord(10 ** (0.1238 * m + 0.983))
        near[i - first] = False
        left[first:end] &= ~near
    out = np.zeros(len(size), bool)
    out[order[left]] = True
    print(len(order), "quakes,", int(left.sum()), "alone")
    return out


def quakes(raw):
    """
    The shaking a place should expect (hundredths of g), the largest magnitude (tenths) and the usual depth (km).

    The counts are the USGS's own quakes; the large old ones, for the largest magnitude, are in NOAA's list alone.
    The game draws a region's quakes from one figure, the 475-year shaking on rock, as SeismicHazard.YearlyRate has it:
    2 * g ^ 1.5 quakes of magnitude 5 or more a year within 150 km. Here the quakes are counted and the figure follows.
    Foreshocks and aftershocks do not count (the game makes its own).
    Quiet lands had none in the catalogue's 53 years: 50 more years at the rate of the 500 km around stand in for them.
    """
    lat, lon, depth, size, recent, when = [], [], [], [], [], []
    for path in sorted((raw / "quakes_us").glob("m5_*.csv")) + [raw / "quakes" / "noaa_significant.csv"]:
        with open(path, encoding="utf-8", newline="") as f:
            for row in csv.DictReader(f):
                if row.get("type", "earthquake") != "earthquake":
                    continue        # nuclear tests, volcanoes, mines
                assert row.get("net", "us") == "us", "an entry the USGS only passes on"
                lat.append(float(row["latitude"]))
                lon.append(float(row["longitude"]))
                depth.append(round(float(row["depth"])) if row["depth"] else -1)
                size.append(round(float(row["mag"]) * 10))
                recent.append(path.name.startswith("m5_"))
                when.append(dt.date.fromisoformat(row["time"][:10]).toordinal() if "time" in row and row["time"] else 0)
    counted_years = {dt.date.fromordinal(d).year for d, r in zip(when, recent) if r}
    assert counted_years == set(range(1973, 2026)), "a year of the catalogue is missing"
    points, depth, size, recent = unit(lat, lon), np.array(depth), np.array(size), np.array(recent)
    counted = alone(points, size, np.array(when), recent & (size >= 50)) & (depth <= 200)
    years = 53
    near, wide, reach = chord(150), chord(500), chord(250)
    # Yearly rate in thousandths -> hundredths of g; at most one quake a year (0.63 g).
    shaking = [round(100 * (r / 2000) ** (2 / 3)) for r in range(1001)]
    out = np.zeros((3, HAZARD_ROWS, HAZARD_COLS), np.int64)
    for r in range(HAZARD_ROWS):
        band = np.nonzero(np.abs(points[:, 2] - unit(r - 89.5, 0)[2]) < 80_000)[0]
        p, d, s, n = points[band], depth[band], size[band], counted[band]
        centres = unit(np.full(HAZARD_COLS, r - 89.5), np.arange(HAZARD_COLS) - 179.5)
        for c in range(HAZARD_COLS):
            far = ((p - centres[c]) ** 2).sum(axis=1)
            here, around = n & (far <= near), n & (far <= wide)
            # 500 km round holds 11.1 times the ground of 150 km.
            rate = divide(int(here.sum()) * 1000 * years * 111 + int(around.sum()) * 1000 * 50 * 10, years * 111 * (years + 50))
            out[0, r, c] = shaking[min(1000, rate)]
            large = s[far <= reach]
            out[1, r, c] = min(95, max(60, int(large.max()) if len(large) else 0) + 2)
            deep = np.sort(d[(here if here.sum() >= 5 else around) & (d >= 0)])
            out[2, r, c] = min(120, max(5, int(deep[len(deep) // 2]))) if len(deep) else 10
    return out


# Tornadoes a year on a million square kilometres, by box (south, north, west, east), where the United States' own
# record does not reach; the last match counts. A country's yearly number over its area, from Goliger and Milford (1998), "A review
# of worldwide occurrence of tornadoes", J. Wind Eng. Ind. Aerodyn. 74-76, 111-121, doi:10.1016/S0167-6105(98)00009-9, unless named.
TORNADOES = [
    (-90, 90, -180, 180, 1),            # reported now and then nearly everywhere; no count
    (35, 60, -11, 40, 30),              # Europe: 329 a year seen (Dotzek 2003, Atmos. Res. 67-68, 153-161, doi:10.1016/S0169-8095(03)00049-8)
    (60, 71, 4, 32, 10),                # Scandinavia: fewer than 10 a year in Sweden
    (49, 59, -8, 2, 50),                # United Kingdom: 12 a year
    (42, 56, -125, -60, 30),            # Canada: some 60 a year, nearly all in its south
    (-40, -20, -70, -50, 50),           # Argentina, region C, with Uruguay, Paraguay and southern Brazil
    (-39, -28, -66, -57, 100),          # region B
    (-34, -29, -65, -62, 200),          # region A
    (-35, -22, 16, 33, 3),              # South Africa: 3 a year
    (20, 27, 86, 93, 13),               # Bangladesh and its neighbours: 13 in seven years
    (20, 48, 105, 130, 20),             # eastern China: up to 100 a year in the whole country
    (30, 46, 129, 146, 54),             # Japan: 20.5 a year in 1961-1993 (Niino et al. 1997, J. Climate 10, 1730-1752)
    (-44, -10, 112, 154, 2),            # Australia: 29 a year, few inland
    (-39, -24, 145, 154, 10),           # its south-east and south-west
    (-36, -28, 114, 119, 10),
    (-48, -34, 166, 179, 63),           # New Zealand: 17 a year
]


def tornadoes(raw):
    """Codes c for c * c / 16 tornadoes a year on a million square kilometres."""
    count = np.zeros((HAZARD_ROWS + 2, HAZARD_COLS), np.int64)
    with open(raw / "tornado" / "1950-2025_actual_tornadoes.csv", encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            if 1996 <= int(row["yr"]) <= 2025 and float(row["slat"]) > 0:
                count[1 + math.floor(float(row["slat"]) + 90), math.floor(float(row["slon"]) + 180)] += 1
    around = sum(np.roll(count[1 + i:HAZARD_ROWS + 1 + i], j, 1) for i in (-1, 0, 1) for j in (-1, 0, 1))
    out = np.zeros((HAZARD_ROWS, HAZARD_COLS), np.int64)
    for r in range(HAZARD_ROWS):
        km2 = 9 * round(12364 * math.cos(math.radians(r - 89.5)))      # nine cells' ground
        lat = r - 89.5
        for c in range(HAZARD_COLS):
            lon = c - 179.5
            box = [b[4] for b in TORNADOES if b[0] <= lat <= b[1] and b[2] <= lon <= b[3]][-1]
            # Thirty years of records; at sea and across the border they thin out and the box takes over.
            rate = max(box * 1000, divide(int(around[r, c]) * 10 ** 9, 30 * km2))
            out[r, c] = root((rate, 1000), 16)
    return out


def read_tides(path):
    """The five amplitudes (mm) of the shipped tide table's points (Tools/tides)."""
    data = zlib.decompress(path.read_bytes(), -15)
    count = struct.unpack("<I", data[8:12])[0]
    t = np.frombuffer(data, np.dtype([("lat", "<i2"), ("lon", "<i2"), ("v", "<u2", 10)]), count, 12)
    return unit(t["lat"] / 100, t["lon"] / 100), t["v"][:, ::2].astype(np.int64)


def surges(raw, tides):
    """
    By half-degree cell with a coast, the Gumbel location and scale of the year's largest surge, cm. COAST-RP has the
    sea with its tide: a high spring tide comes off it (M2 + S2 and half of N2 + K1 + O1; it leaves Cuxhaven and Lisbon
    the surges their gauges are known for, see SurgeClimate.NorthSea and Atlantic). The scale is the rise from the
    2-year to the 250-year level. The two models' tides part by decimetres in narrow bays and at the head of long gulfs,
    so the location stays between 0.3 m, an enclosed sea's, and 0.3 m + 8 scales (gauges have 4 to 6: 0.45 m and 0.12 m in
    Iberia, 1.9 m and 0.35 m in the German Bight); and as the highest seas are as much tide as storm, which narrows
    their spread, no scale is under an enclosed sea's 0.08 m.
    """
    with netCDF4.Dataset(raw / "coastrp" / "COAST-RP.nc") as d:
        d.set_auto_mask(False)
        lat, lon = d["station_y_coordinate"][:], d["station_x_coordinate"][:]
        two, rare = (np.nan_to_num(np.asarray(d[f"storm_tide_rp_{y:04d}"][:], np.float64), nan=-1e3) for y in (2, 250))
    two, rare = np.rint(two * 1000).astype(np.int64), np.rint(rare * 1000).astype(np.int64)
    points, tide = tides
    high = (tide[:, 0] + tide[:, 1]) + (tide[:, 2] + tide[:, 3] + tide[:, 4]) // 2
    cells = {}
    for p, la, lo, a, b in zip(unit(lat, lon), lat, lon, two, rare):
        if a < -50000 or b < a:
            continue
        near = int(((points - p) ** 2).sum(axis=1).argmin())
        scale = max(80, divide(int(b - a) * 1000, 5153))              # mm; -ln(-ln(1 - 1/250)) + ln(-ln(1 - 1/2)) = 5.153
        place = min(300 + 8 * scale, max(300, int(a - high[near]) - divide(scale * 367, 1000)))
        key = min(ROWS - 1, math.floor((float(la) + 90) * 2)), math.floor((float(lo) + 180) * 2) % COLS
        cells.setdefault(key, []).append((place, scale))
    out = []
    for (r, c), found in sorted(cells.items()):
        place, scale = sorted(found)[len(found) // 2]
        out.append((r, c, min(65535, divide(place, 10)), min(65535, divide(scale, 10))))
    return out


def predicted(codes, land):
    """
    A series' codes less what the neighbours say, as bytes: the change from the month before, less the change the cell
    to the west (else to the south, else the land cell before) had; January itself for the first.
    """
    flat = np.concatenate((codes[:1], np.diff(codes, axis=0)))
    assert codes.min() >= 0 and codes.max() < 256 and np.abs(flat[1:]).max(initial=0) < 128
    out = np.zeros_like(flat)
    before = np.zeros(len(flat), np.int64)
    cells = []
    for r, c in zip(*np.nonzero(land)):
        west = flat[:, r, c - 1] if c > 0 and land[r, c - 1] else None
        south = flat[:, r - 1, c] if r > 0 and land[r - 1, c] else None
        if west is not None and south is not None:
            corner = flat[:, r - 1, c - 1] if land[r - 1, c - 1] else None
            if corner is None:
                guess = (west + south) >> 1
            else:
                guess = np.clip(west + south - corner, np.minimum(west, south), np.maximum(west, south))
        elif west is not None:
            guess = west
        else:
            guess = south if south is not None else before
        before = flat[:, r, c]
        cells.append(before - guess)
    out = np.array(cells).T
    return ((out + 128) % 256).astype(np.uint8).tobytes()


def main(raw, tides, output):
    raw = pathlib.Path(raw)
    mean, land = cru(raw, "tmp")
    span, l2 = cru(raw, "dtr")
    rain, l3 = cru(raw, "pre")
    days, l4 = cru(raw, "wet")
    land &= l2 & l3 & l4
    wet = np.minimum(wet_days(rain, days), np.array(DAYS)[:, None, None] * 100)
    height = heights(raw, land)
    print(land.sum(), "cells")

    out = bytearray(b"OSWC") + struct.pack("<I", 1)
    # The land, as runs of sea and land in turn along the rows from the south.
    row = land.ravel()
    edges = np.concatenate(([0], np.nonzero(row[1:] != row[:-1])[0] + 1, [len(row)]))
    runs = np.diff(edges)
    assert not row[0]
    out += struct.pack("<I", len(runs)) + runs.astype("<u4").tobytes()
    sizes = [("land", len(out))]

    def add(name, data):
        nonlocal out
        out += data
        sizes.append((name, len(zlib.compress(data, 9))))

    tens = np.where(land, divide(height + 500, 20), 0)                     # 20 m, from 500 m below the sea
    low = predicted((tens % 256)[None], land)
    add("height", low + predicted((tens // 256)[None], land))
    add("temperature", predicted(divide(mean, 5) + 120, land))             # half a degree, from -60
    add("range", predicted(divide(span, 10), land))                        # a degree
    add("rain", predicted(root((rain, 10), 8), land))                      # c * c / 8 mm
    add("wet days", predicted(root((wet, 100), 32), land))                 # c * c / 32 days
    speed, way = wind(raw)
    everywhere = np.ones((WIND_ROWS, WIND_COLS), bool)
    add("wind", predicted(speed, everywhere))
    add("wind from", way.astype(np.uint8).tobytes())
    everywhere = np.ones((HAZARD_ROWS, HAZARD_COLS), bool)
    for name, plane in zip(("shaking", "magnitude", "depth"), quakes(raw)):
        add(name, predicted(plane[None], everywhere))
    add("tornadoes", predicted(tornadoes(raw)[None], everywhere))
    coast = surges(raw, read_tides(pathlib.Path(tides)))
    add("surges", struct.pack("<I", len(coast)) + np.array(coast, "<u2").T.tobytes())
    data = zlib.compress(bytes(out), 9)[2:-4]  # raw deflate
    pathlib.Path(output).write_bytes(data)
    print(sizes, len(coast), "coast cells")
    print(f"{len(out)} bytes, {len(data)} deflated, sha256 of the table {hashlib.sha256(out).hexdigest()}")


if __name__ == "__main__":
    main(*sys.argv[1:4])
