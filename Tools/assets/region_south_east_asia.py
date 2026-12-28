#!/usr/bin/env python3
"""Generates core.region-south-east-asia: generic models inspired by the designs of South-East Asia (#970).

    python3 Tools/assets/region_south_east_asia.py [--out FOLDER] [--list]

The region pack of the ASEAN countries and Timor-Leste (docs/ASSETS.md, "Worldwide content"). Every model is
original and generic: it takes its shape, proportions and common colours from what people build and ride in
the region, with no operator's livery, logo or name. Every asset carries `regions = ["south-east-asia"]`,
and `countries = [...]` where a model is truly national (a Thai tuk-tuk, a Vietnamese tube house).

- Rail (20): metre-gauge (1000 mm) Thai, Malaysian, Vietnamese and Cambodian stock, 1067 mm Indonesian and
  Philippine stock, standard-gauge metro, light rail and high-speed trains, and freight locomotives and wagons.
  Built from country_vehicles.py's bodies, which this script imports.
- Trams (3), buses (8, the city and BRT ones for both road sides), road vehicles (25).
- Buildings (45): homes of every density, shops, offices, towers, mixed use, industry, services and farms,
  every growable checked against the default ruleset's zones as europe_city.py checks its own.
- Street (9): lamp, pole with wires, bus stop, bin, bench, food cart, shrine and two trees.
- Region kits (regions/<country>.toml), four name cultures (names/*.toml) and the service types
  (services/south-east-asia.lua), written by this script.

Figures are estimates of the usual kind of each vehicle, in the units of the existing packs. Deterministic;
original work, MIT like the rest of the repository.
"""

import argparse
import math
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, num, quote, region_lines as tag_lines, write_metas, door  # noqa: E402
import europe_vehicles as ev  # noqa: E402
import country_vehicles as cv  # noqa: E402
from region_calendars import calendar_lines  # noqa: E402
from europe_city import recentre  # noqa: E402

PACK_ID = "core.region-south-east-asia"
REGION = "south-east-asia"
VERSION = "1.0.0"
SCRIPT = "Tools/assets/region_south_east_asia.py"
DEFAULT_OUT = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", PACK_ID)
cv.ISO[REGION] = ""   # the rolling stock's axle limit is the default 25 t

MATERIALS.update({
    "sea_pink": (0.90, 0.72, 0.72, 0.0, 0.8), "sea_blue": (0.62, 0.78, 0.88, 0.0, 0.8),
    "sea_mint": (0.66, 0.82, 0.68, 0.0, 0.8), "sea_butter": (0.95, 0.88, 0.58, 0.0, 0.8),
    "sea_peach": (0.95, 0.78, 0.62, 0.0, 0.8), "sea_teal_wall": (0.22, 0.55, 0.55, 0.0, 0.8),
    "sea_tile": (0.78, 0.36, 0.15, 0.0, 0.8), "sea_tile_dark": (0.45, 0.25, 0.15, 0.0, 0.8),
    "sea_thatch": (0.66, 0.55, 0.30, 0.0, 1.0), "sea_tin": (0.62, 0.64, 0.66, 0.6, 0.5),
    "sea_tin_rust": (0.55, 0.35, 0.25, 0.4, 0.7), "sea_bamboo": (0.72, 0.62, 0.35, 0.0, 0.9),
    "sea_teak": (0.45, 0.30, 0.18, 0.0, 0.9), "sea_gold": (0.85, 0.68, 0.20, 0.7, 0.35),
    "sea_saffron": (0.90, 0.50, 0.10, 0.0, 0.7), "sea_maroon": (0.55, 0.20, 0.20, 0.0, 0.8),
    "sea_glass_blue": (0.30, 0.50, 0.62, 0.4, 0.15), "sea_glass_green": (0.28, 0.55, 0.50, 0.4, 0.15),
    "sea_vehicle_pink": (0.93, 0.45, 0.65, 0.2, 0.45), "sea_vehicle_sky": (0.40, 0.70, 0.92, 0.2, 0.45),
    "sea_vehicle_green": (0.18, 0.62, 0.30, 0.2, 0.45), "sea_vehicle_orange": (0.95, 0.50, 0.08, 0.2, 0.45),
    "sea_coconut": (0.34, 0.55, 0.22, 0.0, 0.9), "sea_rain_leaf": (0.20, 0.45, 0.20, 0.0, 0.9),
    "sea_rice": (0.80, 0.78, 0.45, 0.0, 1.0), "sea_water": (0.30, 0.42, 0.40, 0.0, 0.1),
})

# =============================================================================
# The registry of buildings and street furniture (everything that is not a vehicle)
# =============================================================================

ASSETS = []
# The towers (#1348 decisions, item 5) are within the high-rise zones' height, plots and coverage, but not their floor
# area ratio: the game counts a model's whole footprint, podium included, on every storey, which comes to 10.6 to 13.6
# (residential_tower allows 10) and 15.04 to 15.6 (business_district allows 15) on the largest plot. So none grows until
# it is slimmer or lower (#1475 found this: the check that stood here did not look at the ratio).
GROWS_NOWHERE = {"sea-condo-tower", "sea-twin-condo", "sea-skygarden-tower", "sea-office-tower", "sea-crown-tower"}


def asset(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=None, available="1950",
          basement_levels=1, depth_m=None, footing=None, icon=None, countries=None, centred=False, discontinued=None,
          props_menu=False):
    """Registers a builder. props_menu: only the props menu puts it up (#1476)."""
    def wrap(fn):
        ASSETS.append(dict(id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
                           households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
                           depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing,
                           icon=icon, countries=countries, centred=centred, available=available,
                           discontinued=discontinued, props_menu=props_menu, build=fn))
        return fn
    return wrap


def prop(id, name, description, **k):
    k.setdefault("basement_levels", 0)
    k.setdefault("depth_m", 1.0)
    k.setdefault("available", "1900")
    return asset(id, name, description, "prop", **k)


def region_lines(countries):
    return tag_lines([REGION], countries)


def footprint_of(a, lo, hi):
    if not a["footing"]:
        return [(lo[0], lo[2]), (hi[0], lo[2]), (hi[0], hi[2]), (lo[0], hi[2])]
    fw, fd = a["footing"]
    cx, cz = (0.0, 0.0) if a["centred"] else ((lo[0] + hi[0]) / 2, (lo[2] + hi[2]) / 2)
    return [(cx - fw / 2, cz - fd / 2), (cx + fw / 2, cz - fd / 2), (cx + fw / 2, cz + fd / 2), (cx - fw / 2, cz + fd / 2)]


def asset_toml(a, lo, hi):
    width, depth, height = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
    lines = [
        "# OpenSquare asset. Lengths in metres, model axes (+Y up, front faces +Z). See docs/ASSETS.md.",
        f"# Generated by {SCRIPT}: change the script, not this file.",
        f"id = {quote(a['id'])}",
        f"name = {quote(a['name'])}",
        f"description = {quote(a['description'])}",
        f"type = {quote(a['type'])}",
        "zones = [" + ", ".join(quote(z) for z in a["zones"]) + "]",
        'model = "model.glb"',
        'model_units = "m"',
        f"width_m = {num(width)}",
        f"depth_m = {num(depth)}",
        f"height_m = {num(height)}",
        f"storeys = {a['storeys']}",
    ] + ([f"icon = {quote(a['icon'])}"] if a["icon"] else []) + (
        ["props_menu = true"] if a["props_menu"] else []
    ) + region_lines(a["countries"]) + [
        f'available = "{a["available"]}"',
    ] + ([f'discontinued = "{a["discontinued"]}"'] if a["discontinued"] else []) + [
        "",
        "[capacity]",
        f"households = {a['households']}",
        f"jobs = {a['jobs']}",
        f"visitors = {a['visitors']}",
        "",
        "[underground]",
        f"basement_levels = {a['basement_levels']}",
        f"depth_m = {num(a['depth_m'])}",
        "footprint = [" + ", ".join(f"[{num(x)}, {num(z)}]" for x, z in footprint_of(a, lo, hi)) + "]",
        "",
    ]
    return "\n".join(lines)


# =============================================================================
# Shared parts of buildings
# =============================================================================

def aircon(m, side, hw, hd, xs, ys, mat="paint_white"):
    """Split air-conditioner units hung on a facade: the region's commonest sight on a wall."""
    for x in xs:
        for y in ys:
            m.facade_box(mat, side, hw, hd, x - 0.45, x + 0.45, y, y + 0.5, 0.45)


def board(m, side, hw, hd, x0, x1, y0, y1, mat="sea_vehicle_sky"):
    """A shop sign board without text."""
    m.facade_box(mat, side, hw, hd, x0, x1, y0, y1, 0.25)


def balconies(m, hw, hd, side, n, st, x0, x1, step, mat="concrete_light", rail="steel", first=1):
    """A balcony slab and rail for every bay of every storey from `first`."""
    k = int((x1 - x0) // step)
    for s in range(first, n):
        y = s * st
        for i in range(k):
            a = x0 + i * step + 0.3
            b = x0 + (i + 1) * step - 0.3
            m.facade_box(mat, side, hw, hd, a, b, y, y + 0.15, 1.3)
            m.facade_box(rail, side, hw, hd, a, b, y + 0.15, y + 1.05, 1.3, back=1.25)


def glass_block(m, w, d, n, st, wall="concrete_light", glass="sea_glass_blue", band=0.35):
    """A framed block of glazed floors: slab edges of `wall` between bands of glass."""
    top = n * st
    m.cbox(glass, 0, 0, w, d, 0.0, top)
    for i in range(1, n + 1):
        m.cbox(wall, 0, 0, w + 0.12, d + 0.12, i * st - band, i * st)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox(wall, sx * w / 2, sz * d / 2, 0.5, 0.5, 0.0, top)
    return top


def hip(m, mat, w, d, y, rise, over=0.5, ridge=None):
    """A hipped roof with eaves of `over` all round; the ridge runs along X."""
    hw, hd = w / 2 + over, d / 2 + over
    m.gable_roof(mat, -hw, hw, -hd, hd, y, rise, along="x", hip=min(hd, hw) * 0.9 if ridge is None else ridge)


def tin_gable(m, w, d, y, rise, over=0.6, along="x", mat="sea_tin"):
    hw, hd = w / 2 + over, d / 2 + over
    m.gable_roof(mat, -hw, hw, -hd, hd, y, rise, along=along)


def stairs_core(m, x, z, w, d, top, mat="concrete"):
    m.cbox(mat, x, z, w, d, 0.0, top)


def win(m, x, y, z, w=1.0, h=1.2, mat="window", back=False):
    """A window on the wall plane z (front, or the back when `back`)."""
    if back:
        m.box(mat, x - w / 2, x + w / 2, y, y + h, z - 0.06, z + 0.02)
    else:
        m.box(mat, x - w / 2, x + w / 2, y, y + h, z - 0.02, z + 0.06)


def grille(m, x, y, z, w, h, mat="paint_black"):
    """A security grille over a window or door: two frames and bars."""
    m.box(mat, x - w / 2, x + w / 2, y, y + 0.05, z, z + 0.12)
    m.box(mat, x - w / 2, x + w / 2, y + h - 0.05, y + h, z, z + 0.12)
    n = max(2, int(w / 0.25))
    for i in range(n + 1):
        xx = x - w / 2 + w * i / n
        m.box(mat, xx - 0.015, xx + 0.015, y, y + h, z, z + 0.1)


def post(m, x, z, y0, y1, t=0.2, mat="concrete"):
    m.cbox(mat, x, z, t, t, y0, y1)


def sawtooth(m, x0, x1, z0, z1, y, rise, mat="sea_tin", glass="glass"):
    pts = [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1), (x0, y + rise, z1), (x1, y + rise, z1)]
    m.solid(mat, pts, [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])
    m.box(glass, x0 + 0.3, x1 - 0.3, y + 0.1, y + rise - 0.1, z1, z1 + 0.05)


def tank(m, x, z, y, r=0.8, h=1.6, mat="sea_blue"):
    m.frustum(mat, x, z, r, r, y, y + h, seg=8)
    m.frustum("steel", x, z, r * 0.95, 0.1, y + h, y + h + 0.3, seg=8)


# =============================================================================
# Homes: low density
# =============================================================================

@asset("sea-stilt-house", "Stilt house",
       "A timber house on stilts with a steep roof, a deep veranda and a stair, as in the villages of Malaysia, Indonesia and Borneo: the space below keeps off floods and holds the family's tools and boat.",
       "residential", storeys=1, households=1, zones=["residential"], available="1800", basement_levels=0, icon="house")
def stilt_house(m):
    for x in (-3.4, 0.0, 3.4):
        for z in (-4.0, 0.0, 4.0):
            post(m, x, z, 0.0, 2.3, 0.3, "timber_dark")
    m.cbox("sea_teak", 0, 0, 8.0, 9.0, 2.2, 2.5)  # floor
    m.cbox("sea_bamboo", 0, -1.2, 7.0, 6.2, 2.5, 5.3)  # walls of woven bamboo and boards
    for x in (-2.0, 2.0):
        win(m, x, 3.3, 1.9, 1.1, 1.3, "window")
        m.box("sea_teak", x - 0.65, x + 0.65, 3.2, 3.3, 1.9, 2.0)
    m.box("door", -0.5, 0.5, 2.5, 4.5, 1.88, 1.96)
    for sx in (-3.7, 3.7):
        for z in (2.2, 4.2):
            post(m, sx, z, 2.5, 5.3, 0.18, "timber")  # veranda posts
    m.box("sea_teak", -3.8, 3.8, 3.5, 3.6, 4.2, 4.3)  # veranda rail (front)
    for i in range(4):
        m.box("sea_teak", -0.7, 0.7, 0.55 * i, 0.55 * i + 0.55, 4.55 - 0.1 * i, 4.5 - 0.1 * i + 0.1 - 0.0)  # stair
    tin_gable(m, 8.0, 9.0, 5.3, 2.9, 0.5, along="z", mat="sea_tin_rust")
    m.cbox("sea_teak", 0, 0, 0.3, 9.4, 8.0, 8.2)  # ridge finial board


@asset("sea-colonial-bungalow", "Colonial bungalow",
       "A single-storey bungalow on a raised plinth with a deep front veranda, louvred shutters and a hipped clay-tile roof, as built across the region in the colonial period and since.",
       "residential", storeys=1, households=1, zones=["residential"], available="1900", icon="house")
def colonial_bungalow(m):
    m.cbox("concrete_light", 0, 0, 11.6, 9.6, 0.0, 0.6)
    m.cbox("whitewash", 0, -0.8, 11.0, 7.4, 0.6, 3.9)
    for x in (-3.8, -1.3, 1.3, 3.8):
        win(m, x, 1.7, 2.9, 1.0, 1.7, "window")
        m.box("shutter_green", x - 0.95, x - 0.55, 1.7, 3.4, 2.9, 3.0)
        m.box("shutter_green", x + 0.55, x + 0.95, 1.7, 3.4, 2.9, 3.0)
    for x in (-5.2, -2.6, 0.0, 2.6, 5.2):
        post(m, x, 4.3, 0.6, 3.9, 0.3, "trim_white")  # veranda columns
    m.cbox("concrete_light", 0, 3.7, 11.6, 2.4, 3.8, 4.0)
    hip(m, "sea_tile", 11.0, 9.0, 3.95, 2.6, over=0.5)
    m.cbox("brick_red", 3.0, -2.0, 0.8, 0.8, 5.5, 7.4)  # chimney / vent stack


@asset("sea-semi-d", "Semi-detached house",
       "Two two-storey houses sharing a party wall under one tiled roof, each with a car porch, a grilled front and a small garden, the commonest suburban house of Malaysia and Singapore.",
       "residential", storeys=2, households=2, zones=["residential"], available="1965", countries=["MY", "SG", "BN", "ID", "TH"], icon="house")
def semi_d(m):
    w, d, st = 12.0, 11.0, 3.0
    for k, (sx, wall) in enumerate(((-1, "sea_peach"), (1, "sea_butter"))):
        c = sx * 3.0
        m.cbox(wall, c, 0, 6.0, d, 0.0, 2 * st)
        m.cbox("concrete_light", c + sx * 1.6, 3.6, 2.4, 3.8, 0.0, 0.25)  # carport slab
        m.cbox("concrete_light", c + sx * 1.6, 3.6, 2.6, 3.8, 3.0, 3.2)  # porch roof
        for y in (1.0, st + 1.0):
            win(m, c - sx * 1.2, y, d / 2, 1.2, 1.3, "window")
            grille(m, c - sx * 1.2, y, d / 2, 1.3, 1.4)
        door(m, "front", w / 2, d / 2, c - sx * 0.2, 1.0, 2.2, "door")
    m.cbox("concrete_light", 0, 0, 0.35, d + 0.4, 0.0, 2 * st + 0.3)  # party wall pilaster
    hip(m, "sea_tile", w, d, 2 * st, 2.3, over=0.4)


@asset("sea-bahay-na-bato", "Stone-and-timber house",
       "A two-storey house with a stone ground floor and a timber upper storey whose wall is a band of sliding sashes with translucent shell panes, under a steep hipped roof: the Filipino bahay na bato.",
       "residential", storeys=2, households=1, zones=["residential"], available="1850", countries=["PH"], icon="house")
def bahay_na_bato(m):
    w, d = 11.0, 9.6
    m.cbox("stone_masonry", 0, 0, w, d, 0.0, 2.6)
    for x in (-3.5, 0.0, 3.5):
        win(m, x, 0.8, d / 2, 0.9, 1.1, "window")
    m.box("door", -0.55, 0.55, 0.0, 2.2, d / 2 - 0.02, d / 2 + 0.06)
    m.cbox("timber", 0, 0, w + 0.4, d + 0.4, 2.6, 2.85)  # overhanging upper floor
    m.cbox("sea_teak", 0, 0, w + 0.2, d + 0.2, 2.85, 5.6)
    for side in ("front", "back"):
        m.windows("glass", side, w / 2 + 0.1, d / 2 + 0.1, [3.4], 1.4, 1.6, 1.8, margin=0.5, frame="timber_dark", proud=0.12)
    for side in ("left", "right"):
        m.windows("glass", side, w / 2 + 0.1, d / 2 + 0.1, [3.4], 1.4, 1.6, 1.8, margin=0.5, frame="timber_dark", proud=0.12)
    hip(m, "terracotta", w + 0.2, d + 0.2, 5.6, 3.3, over=0.5)


# =============================================================================
# Homes: medium density
# =============================================================================

@asset("sea-tube-house", "Tube house",
       "A tall, very narrow house four storeys high with a decorated balcony on every floor, a shop or garage below and a small terrace on the roof, as in the streets of Vietnam.",
       "residential", storeys=4, households=2, jobs=3, zones=["residential", "mixed"], available="1990", countries=["VN", "KH", "LA"], icon="house")
def tube_house(m):
    w, d, st = 4.5, 16.0, 3.3
    hw, hd = w / 2, d / 2
    m.cbox("sea_mint", 0, 0, w, d, 0.0, 4 * st)
    m.box("paint_grey", -hw + 0.2, hw - 0.2, 0.2, 2.6, hd, hd + 0.06)  # roller shutter
    m.box("sea_vehicle_sky", -hw + 0.1, hw - 0.1, 2.7, 3.2, hd, hd + 0.25)  # shop sign
    for s in range(1, 4):
        y = s * st
        m.box("concrete_light", -hw - 0.05, hw + 0.05, y, y + 0.2, hd - 0.05, hd + 1.1)  # balcony slab
        m.box("steel", -hw, hw, y + 0.2, y + 1.0, hd + 1.0, hd + 1.08)
        m.box("steel", -hw, -hw + 0.06, y + 0.2, y + 1.0, hd, hd + 1.08)
        m.box("steel", hw - 0.06, hw, y + 0.2, y + 1.0, hd, hd + 1.08)
        win(m, 0, y + 0.5, hd, 1.8, 2.0, "glass")
    m.box("sea_butter", -hw - 0.1, hw + 0.1, 4 * st - 0.1, 4 * st + 0.5, hd - 0.2, hd + 0.3)  # ornamental cornice
    m.gable_roof("sea_tile", -hw - 0.3, hw + 0.3, -hd * 0.3, hd * 0.1, 4 * st + 0.4, 1.1, along="x")  # roof-top cover
    tank(m, 0.0, -hd * 0.65, 4 * st, 0.7, 1.2)
    for sx in (-1, 1):
        m.cbox("concrete_light", sx * (hw - 0.05), 0, 0.12, d, 0.0, 4 * st + 0.4)


@asset("sea-link-terrace", "Link houses",
       "A row of three two-storey terrace houses, each with a grilled gate, a porch and a tiled roof, in the pastel colours of Malaysian and Singaporean suburbs.",
       "residential", storeys=2, households=3, zones=["residential"], available="1970", countries=["MY", "SG", "ID", "TH", "BN"], icon="house")
def link_terrace(m):
    unit, d, st = 5.0, 11.0, 3.1
    w = 3 * unit
    walls = ["sea_peach", "sea_mint", "sea_blue"]
    for i in range(3):
        c = -unit + i * unit
        m.cbox(walls[i], c, 0, unit, d, 0.0, 2 * st)
        for y in (1.0, st + 1.0):
            win(m, c + 1.0, y, d / 2, 1.3, 1.3, "window")
            grille(m, c + 1.0, y, d / 2, 1.4, 1.4)
        door(m, "front", w / 2, d / 2, c - 1.2, 1.0, 2.2, "door")
        m.cbox("concrete_light", c, d / 2 + 0.9, unit - 0.4, 1.8, st - 0.1, st + 0.1)  # porch roof
        m.box("paint_black", c - 2.3, c + 2.3, 0.0, 1.1, d / 2 + 1.8, d / 2 + 1.85)  # gate
    m.gable_roof("sea_tile", -w / 2 - 0.4, w / 2 + 0.4, -d / 2 - 0.5, d / 2 + 0.5, 2 * st, 2.0, along="x")


@asset("sea-walkup-flats", "Walk-up flats",
       "A four-storey block of flats with open access corridors along the front, a stair tower, a flat roof with water tanks and laundry hung out to dry.",
       "residential", storeys=4, households=9, jobs=0, zones=["residential"], available="1965", icon="building")
def walkup_flats(m):
    w, d, st = 16.0, 12.0, 3.1
    hw, hd = w / 2, d / 2
    m.cbox("sea_butter", 0, 0, w, d, 0.0, 4 * st)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 4 * st, 4 * st + 0.5)
    for s in range(4):
        y = s * st
        m.box("concrete_light", -hw, hw, y, y + 0.2, hd, hd + 1.2)  # access corridor slab
        m.box("trim_white", -hw, hw, y + 0.2, y + 1.1, hd + 1.15, hd + 1.2)
        for x in (-5.0, -1.7, 1.7, 5.0):
            win(m, x, y + 1.0, hd, 1.1, 1.2, "window")
        for x in (-3.3, 0.0, 3.3):
            m.box("door", x - 0.5, x + 0.5, y + 0.2, y + 2.2, hd - 0.02, hd + 0.05)
        for i in range(4):  # laundry
            lx = -6.0 + i * 3.2
            m.box(("red_paint", "sea_vehicle_sky", "yellow_paint", "paint_white")[i], lx, lx + 0.9, y + 1.3, y + 2.1, hd + 1.1, hd + 1.12)
    stairs_core(m, hw - 1.0, hd + 0.6, 2.0, 2.4, 4 * st + 1.0, "concrete_light")
    for x in (-4.0, 0.5):
        tank(m, x, -1.5, 4 * st + 0.5, 0.8, 1.4)
    m.cbox("sea_tile", 0, 0, w - 1.0, d - 1.0, 4 * st + 0.5, 4 * st + 0.7)


@asset("sea-townhome", "Townhouse row",
       "Four three-storey townhouses in a row, each in its own colour with a balcony over the carport and a small tiled roof, as sold in the cities of Thailand.",
       "residential", storeys=3, households=4, zones=["residential"], available="1985", countries=["TH", "MY", "ID", "PH", "VN"], icon="house")
def townhome(m):
    unit, d, st = 3.5, 12.0, 3.1
    w = 4 * unit
    cols = ["sea_pink", "sea_butter", "sea_mint", "sea_blue"]
    for i in range(4):
        c = -1.5 * unit + i * unit
        m.cbox(cols[i], c, 0, unit, d, 0.0, 3 * st)
        m.box("paint_grey", c - 1.3, c + 1.3, 0.0, 2.2, d / 2, d / 2 + 0.05)  # carport shutter
        m.box("concrete_light", c - 1.6, c + 1.6, st, st + 0.15, d / 2, d / 2 + 1.2)
        m.box("steel", c - 1.6, c + 1.6, st + 0.15, st + 1.0, d / 2 + 1.12, d / 2 + 1.2)
        win(m, c, st + 0.9, d / 2, 1.6, 1.8, "glass")
        win(m, c, 2 * st + 0.9, d / 2, 1.4, 1.3, "window")
        m.gable_roof("sea_tile_dark", c - unit / 2, c + unit / 2, -d / 2 - 0.3, d / 2 + 0.3, 3 * st, 1.2, along="z")
    for sx in (-1, 1):
        m.cbox("concrete_light", sx * w / 2, 0, 0.15, d, 0.0, 3 * st + 1.2)


# =============================================================================
# Homes: high density
# =============================================================================

@asset("sea-slab-block", "Slab housing block",
       "A twelve-storey public-housing slab with open access galleries on the front, coloured stair-and-lift cores, an open ground floor for shops and gatherings and a tiled crown, as in the new towns of Singapore.",
       "residential", storeys=10, households=54, jobs=6, zones=["residential"], available="1975", countries=["SG", "MY", "ID", "TH"], icon="building-2")
def slab_block(m):
    w, d, st, n = 36.0, 13.0, 2.95, 10
    hw, hd = w / 2, d / 2
    for x in range(-18, 19, 6):
        post(m, x, hd - 0.6, 0.0, st, 0.5)
        post(m, x, -hd + 0.6, 0.0, st, 0.5)
    m.cbox("concrete_dark", 0, 0, w, d, 0.0, 0.2)
    for x in (-12.0, 12.0):
        m.cbox("sea_peach", x, 0, 3.0, 5.0, 0.0, st)  # lift lobbies, shops
    m.box("sea_vehicle_sky", -4.0, 4.0, 0.0, 2.6, hd - 2.0, hd - 1.2)  # a shop in the void deck
    m.cbox("sea_peach", 0, 0, w, d, st, n * st)
    for x in range(-18, 19, 12):
        m.cbox("sea_teal_wall", x, 0, 1.2, d + 0.1, st, n * st)  # colour stripes
    for s in range(1, n):
        y = s * st
        m.box("concrete_light", -hw, hw, y, y + 0.2, hd, hd + 1.4)  # gallery
        m.box("trim_white", -hw, hw, y + 0.2, y + 1.0, hd + 1.35, hd + 1.4)
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, [st + 1.0 + i * st for i in range(n - 1)], 1.0, 1.1, 3.0, margin=2.0)
    for x in (-12.0, 12.0):
        m.cbox("sea_teal_wall", x, 0, 4.0, 5.0, st, n * st + 2.0)  # lift cores stand above the slab
    m.gable_roof("sea_tile", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, n * st, 1.4, along="x")


@asset("sea-rusun-block", "Low-cost flats",
       "A six-storey block of low-cost flats on a central stair, with balcony galleries hung with laundry, a red-tiled gabled roof and a shop at the end, as in Indonesian and Philippine cities.",
       "residential", storeys=6, households=24, jobs=3, zones=["residential"], available="1980", countries=["ID", "PH", "MY", "VN"], icon="building-2")
def rusun_block(m):
    w, d, st, n = 30.0, 12.0, 3.0, 6
    hw, hd = w / 2, d / 2
    m.cbox("sea_mint", 0, 0, w, d, 0.0, n * st)
    m.cbox("sea_teal_wall", 0, 0, 3.2, d + 0.2, 0.0, n * st)  # the stair
    for s in range(n):
        y = s * st
        m.box("concrete_light", -hw, hw, y, y + 0.2, hd, hd + 1.5)
        m.box("steel", -hw, hw, y + 0.2, y + 1.05, hd + 1.44, hd + 1.5)
        for x in range(-12, 13, 4):
            if abs(x) > 2:
                win(m, x, y + 1.0, hd, 1.2, 1.2, "window")
        for i in range(6):
            lx = -13.0 + i * 4.3 + (0.4 if i > 2 else 0.0)
            m.box(("red_paint", "paint_white", "yellow_paint", "sea_vehicle_sky", "sea_pink", "sea_vehicle_green")[i], lx, lx + 1.0, y + 1.1, y + 2.0, hd + 1.4, hd + 1.42)
    m.box("sea_vehicle_orange", hw - 7.0, hw - 1.0, 2.6, 3.0, hd + 1.5, hd + 1.7)  # a shop sign over the ground floor
    m.gable_roof("sea_tile", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, n * st, 2.0, along="x")


@asset("sea-condo-mid", "Mid-rise condominium",
       "An eighteen-storey condominium with a balcony on every flat, a podium for parking, a rooftop pool deck and a pastel banded facade, as built around Bangkok and Kuala Lumpur.",
       "residential", storeys=17, households=64, jobs=6, zones=["residential"], available="1992", icon="building-2")
def condo_mid(m):
    w, d, st, n = 17.0, 17.0, 3.2, 17
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 2 * st)  # parking podium
    for y in (1.2, 2.6, 4.2, 5.6):
        m.box("paint_black", -hw + 1.0, hw - 1.0, y, y + 0.7, hd, hd + 0.04)
    m.cbox("sea_butter", 0, 0, w - 1.0, d - 1.0, 2 * st, n * st)
    for i in range(0, n, 3):
        m.cbox("sea_teal_wall", 0, 0, w - 0.9, d - 0.9, i * st + 2 * st, i * st + 2 * st + 0.9)
    for side in ("front", "back", "left", "right"):
        balconies(m, hw - 0.5, hd - 0.5, side, n, st, -hw + 1.5 if side in ("front", "back") else -hd + 1.5,
                  hw - 1.5 if side in ("front", "back") else hd - 1.5, 4.0, first=2)
        m.windows("window", side, hw - 0.5, hd - 0.5, [2 * st + 1.0 + i * st for i in range(n - 2)], 1.4, 1.7, 4.0, margin=1.5)
    m.cbox("sea_blue", 0, 0, w - 3.0, d - 3.0, n * st, n * st + 3.0)  # lift motor room and pool deck wall
    m.cbox("water", 0, 0, 6.0, 4.0, n * st - 0.02, n * st + 0.05)


# =============================================================================
# Homes: high-rise (grow in the high-rise zones, at real height)
# =============================================================================

def tower_glass(m, w, d, n, st, glass="sea_glass_blue", slab="concrete_light"):
    top = glass_block(m, w, d, n, st, wall=slab, glass=glass)
    return top


@asset("sea-condo-tower", "Residential tower",
       "A thirty-five-storey glazed residential tower on a podium with a swimming-pool deck, as rises over Bangkok, Jakarta, Manila and Kuala Lumpur.",
       "residential", storeys=35, households=230, jobs=12, zones=["residential"], available="2000", icon="building-2")
def condo_tower(m):
    w, d, st, n = 34.0, 34.0, 3.2, 35
    m.cbox("concrete_light", 0, 0, w + 10, d + 10, 0.0, 12.0)  # podium: parking and amenities
    for y in (1.5, 4.5, 7.5):
        m.box("paint_black", -w / 2 - 3.0, w / 2 + 3.0, y, y + 1.2, (d + 10) / 2, (d + 10) / 2 + 0.05)
    m.cbox("sea_blue", 0, (d + 10) / 4, w - 6.0, 10.0, 12.0, 12.4)  # pool deck
    m.cbox("water", 0, (d + 10) / 4, 12.0, 6.0, 12.0, 12.45)
    top = n * st
    m.cbox("sea_glass_green", 0, 0, w - 8.0, d - 8.0, 12.0, top)
    for i in range(4, n + 1):
        m.cbox("concrete_light", 0, 0, w - 7.9, d - 7.9, i * st - 0.3, i * st)
    for sx in (-1, 1):
        m.cbox("sea_butter", sx * (w / 2 - 4.0), 0, 2.0, d - 8.0, 12.0, top)
    m.cbox("concrete_light", 0, 0, w - 14.0, d - 14.0, top, top + 6.0)
    m.cbox("steel", 0, 0, 0.5, 0.5, top + 6.0, top + 16.0)  # mast


@asset("sea-twin-condo", "Twin residential towers",
       "Two forty-storey residential towers on one podium, one capped flat and one with a raked crown, linked by a sky bridge, as in the new districts of Singapore and Jakarta.",
       "residential", storeys=40, households=340, jobs=18, zones=["residential"], available="2005", icon="building-2")
def twin_condo(m):
    w, d, st, n = 24.0, 24.0, 3.2, 40
    m.cbox("concrete_light", 0, 0, 62.0, 30.0, 0.0, 8.0)
    for x in (-18.0, 18.0):
        m.cbox("sea_glass_blue", x, 0, w, d, 8.0, n * st)
        for i in range(3, n + 1):
            m.cbox("sea_peach", x, 0, w + 0.1, d + 0.1, i * st - 0.3, i * st)
    m.cbox("concrete_light", -18.0, 0, w - 4.0, d - 4.0, n * st, n * st + 3.0)
    m.taper("concrete_light", w - 2.0, w - 14.0, n * st, n * st + 12.0, -d / 2 + 1.0, d / 2 - 1.0, -2.0, 2.0, cx=18.0)
    m.box("concrete_light", -6.0, 6.0, 24 * st, 24 * st + 3.2, -4.0, 4.0)  # the sky bridge
    m.box("sea_glass_blue", -6.0, 6.0, 24 * st + 0.4, 24 * st + 2.8, -3.9, 3.9)


@asset("sea-skygarden-tower", "Sky-garden tower",
       "A forty-five-storey residential tower whose terraces, planted with trees every few floors, step across its glazed faces, in the manner of the green towers of Singapore.",
       "residential", storeys=45, households=420, jobs=10, zones=["residential"], available="2012", icon="building-2")
def skygarden_tower(m):
    w, d, st, n = 38.0, 38.0, 3.3, 45
    m.cbox("concrete_light", 0, 0, w + 6.0, d + 6.0, 0.0, 6.0)
    m.cbox("sea_glass_green", 0, 0, w, d, 6.0, n * st)
    for i in range(3, n + 1):
        m.cbox("concrete_light", 0, 0, w + 0.15, d + 0.15, i * st - 0.3, i * st)
    for i in range(8, n, 8):  # a sky garden every eight floors, on all four sides
        y = i * st
        m.cbox("concrete_light", 0, 0, w + 5.0, d + 5.0, y - 0.4, y)
        for sx in (-1, 1):
            m.cbox("leaf_green", sx * (w / 2 + 1.5), 0, 2.4, d - 6.0, y, y + 1.6)
            m.cbox("leaf_green", 0, sx * (d / 2 + 1.5), w - 6.0, 2.4, y, y + 1.6)
    m.cbox("leaf_green", 0, 0, w - 10.0, d - 10.0, n * st, n * st + 1.4)
    m.cbox("concrete_light", 0, 0, w - 18.0, d - 18.0, n * st, n * st + 5.0)


# =============================================================================
# Commercial
# =============================================================================

@asset("sea-kopitiam", "Coffee shop",
       "A corner coffee shop with a wide folding front open to the street, marble tables and stools on the pavement, shuttered windows above and a tiled roof, the old kopitiam of Malaysia, Singapore and Indonesia.",
       "commercial", storeys=2, households=2, jobs=12, visitors=60, zones=["mixed"], available="1930", countries=["MY", "SG", "ID", "BN"], icon="coffee")
def kopitiam(m):
    w, d, st = 10.0, 14.0, 3.7
    hw, hd = w / 2, d / 2
    m.cbox("sea_butter", 0, 0, w, d, 0.0, 2 * st)
    m.box("paint_black", -hw + 0.6, hw - 0.6, 0.2, 3.2, hd - 0.05, hd + 0.05)  # the open front
    for x in (-3.4, -1.1, 1.1, 3.4):
        m.box("timber", x - 0.5, x + 0.5, 0.2, 3.2, hd, hd + 0.08)  # folding shutters
    m.box("sea_teal_wall", -hw, hw, 3.25, 3.7, hd, hd + 0.25)
    for x in (-3.2, 0.0, 3.2):
        win(m, x, st + 0.9, hd, 1.0, 1.7, "window")
        m.box("shutter_green", x - 1.05, x - 0.55, st + 0.9, st + 2.6, hd, hd + 0.08)
        m.box("shutter_green", x + 0.55, x + 1.05, st + 0.9, st + 2.6, hd, hd + 0.08)
    for i in range(3):  # tables and stools on the pavement
        x = -3.2 + i * 3.2
        m.cbox("concrete_light", x, hd + 1.2, 1.0, 1.0, 0.6, 0.7)
        m.cbox("steel", x, hd + 1.2, 0.15, 0.15, 0.0, 0.6)
        for sz in (-0.7, 0.7):
            m.cbox("red_paint", x + sz, hd + 1.2, 0.35, 0.35, 0.0, 0.45)
    m.box("sea_vehicle_orange", -hw + 1.0, hw - 1.0, 2 * st - 0.9, 2 * st - 0.2, hd + 0.06, hd + 0.3)  # shop name board
    m.gable_roof("sea_tile", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 2 * st, 2.2, along="x", hip=0.0)


@asset("sea-wet-market", "Wet market",
       "A covered market hall open along its sides, with a high ridged tin roof for the heat, rows of stalls under coloured awnings and washable floors for fish, meat and produce.",
       "commercial", storeys=2, jobs=60, visitors=500, zones=["commercial"], available="1930", icon="shopping-basket")
def wet_market(m):
    w, d = 36.0, 24.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 0.25)
    for x in range(-16, 17, 4):
        for z in (-hd + 1.0, hd - 1.0, 0.0):
            post(m, x, z, 0.0, 6.0, 0.35, "steel")
    m.gable_roof("sea_tin", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 6.0, 3.2, along="x")
    m.cbox("glass", 0, 0, w - 2.0, 0.6, 9.0, 9.3)  # ridge ventilator
    cols = ["awning_red", "awning_green", "awning_blue", "yellow_paint", "sea_vehicle_orange", "sea_vehicle_pink"]
    for r, z in enumerate((-7.0, 0.0, 7.0)):
        for i in range(8):
            x = -15.5 + i * 4.4
            m.cbox("concrete_light", x, z, 3.0, 1.4, 0.25, 1.0)
            m.cbox(cols[(i + r) % 6], x, z, 3.4, 2.0, 2.6, 2.8)
            m.cbox("steel", x - 1.5, z - 0.9, 0.1, 0.1, 0.25, 2.6)
            m.cbox("steel", x + 1.5, z + 0.9, 0.1, 0.1, 0.25, 2.6)


@asset("sea-minimart", "Convenience store",
       "A small 24-hour convenience store on a street corner: a glazed front under a bright sign band, a canopy, and storage above.",
       "commercial", storeys=2, households=3, jobs=8, visitors=60, zones=["mixed"], available="1985", icon="store")
def minimart(m):
    w, d, st = 12.0, 16.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 2 * st)
    m.box("glass", -hw + 0.6, hw - 0.6, 0.3, 3.0, hd - 0.02, hd + 0.05)
    m.box("sea_vehicle_green", -hw, hw, 3.1, 3.9, hd, hd + 0.35)  # sign band without text
    m.box("sea_vehicle_orange", -hw, hw, 3.9, 4.1, hd, hd + 0.4)
    m.box("awning_blue", -hw, hw, 3.0, 3.1, hd, hd + 1.6)  # canopy
    for x in (-hw + 0.3, hw - 0.3):
        post(m, x, hd + 1.55, 0.0, 3.0, 0.12, "steel")
    for x in (-3.5, 0.0, 3.5):
        win(m, x, st + 0.8, hd, 1.4, 1.5, "window")
    aircon(m, "front", hw, hd, (-3.5, 3.5), (st + 2.4,))
    m.cbox("asphalt", 0, hd + 0.8, w, 1.6, 0.0, 0.03)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 2 * st, 2 * st + 0.4)


@asset("sea-hawker-centre", "Hawker centre",
       "A food centre of cooked-food stalls under one broad roof, with long shared tables and stools, bright awnings and ceiling fans, as in the cities of Singapore, Malaysia and Thailand.",
       "commercial", storeys=1, jobs=90, visitors=700, zones=["commercial"], available="1972", countries=["SG", "MY", "TH", "ID"], icon="utensils")
def hawker_centre(m):
    w, d = 36.0, 28.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 0.2)
    for x in range(-18, 19, 6):
        for z in (-hd + 2.0, 0.0, hd - 2.0):
            post(m, x, z, 0.0, 5.5, 0.4, "steel")
    m.gable_roof("sea_tin", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 5.5, 2.4, along="x")
    cols = ["awning_red", "yellow_paint", "awning_blue", "sea_vehicle_orange", "awning_green", "sea_vehicle_pink"]
    for i in range(7):  # the stalls along the back
        x = -15.0 + i * 5.0
        m.cbox("concrete_light", x, -hd + 1.2, 4.2, 2.4, 0.2, 2.6)
        m.cbox(cols[i % 6], x, -hd + 2.5, 4.4, 1.0, 2.4, 2.7)
        m.cbox("steel", x, -hd + 2.6, 3.8, 0.2, 0.2, 1.0)
    for r in range(3):  # long tables
        for i in range(4):
            x = -11.0 + i * 7.5
            z = -3.0 + r * 5.0
            m.cbox("sea_bamboo", x, z, 5.0, 1.1, 0.7, 0.8)
            m.cbox("paint_grey", x, z - 1.0, 5.0, 0.4, 0.0, 0.45)
            m.cbox("paint_grey", x, z + 1.0, 5.0, 0.4, 0.0, 0.45)
    for x in (-12.0, 0.0, 12.0):
        m.cbox("steel", x, 0, 0.06, 0.06, 4.6, 5.5)
        m.cbox("paint_black", x, 0, 1.4, 0.05, 4.6, 4.65)  # ceiling fan


@asset("sea-shopping-mall", "Shopping mall",
       "A three-storey shopping mall with a glazed entrance atrium, bands of shopfronts, big sign boards without text and a rooftop car park, a part of every city centre of the region.",
       "commercial", storeys=3, jobs=450, visitors=2500, zones=["commercial"], available="1990", icon="shopping-bag")
def shopping_mall(m):
    w, d, st = 36.0, 30.0, 6.2
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 3 * st)
    for i in range(3):
        y = i * st
        m.box("sea_glass_blue", -hw + 1.0, hw - 1.0, y + 1.0, y + 4.6, hd, hd + 0.06)
        m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, y + st - 0.4, y + st)
    m.box("sea_glass_blue", -5.0, 5.0, 0.0, 3 * st, hd, hd + 2.5)  # entrance atrium, glazed and projecting
    m.box("sea_vehicle_orange", -hw + 2.0, -hw + 12.0, 3 * st - 3.0, 3 * st - 1.2, hd, hd + 0.3)
    m.box("sea_vehicle_sky", hw - 12.0, hw - 2.0, 3 * st - 3.0, 3 * st - 1.2, hd, hd + 0.3)
    m.cbox("asphalt", 0, 0, w - 2.0, d - 2.0, 3 * st, 3 * st + 0.1)  # rooftop parking
    for x in range(-14, 15, 7):
        m.cbox("paint_white", x, 0, 0.1, d - 4.0, 3 * st + 0.1, 3 * st + 0.12)
    m.cbox("concrete_dark", 0, 0, w, d, 3 * st + 0.1, 3 * st + 0.8)
    m.cbox("steel", -hw + 1.0, 0, 0.3, 4.0, 3 * st + 0.8, 3 * st + 4.0)


@asset("sea-business-hotel", "Business hotel",
       "A six-storey hotel with a drive-in porte-cochere, a long glazed lobby, balconied rooms and a rooftop pool, for city centres and airports.",
       "commercial", storeys=6, jobs=45, visitors=170, zones=["commercial"], available="1985", icon="hotel")
def business_hotel(m):
    w, d, st = 28.0, 13.0, 3.4
    hw, hd = w / 2, d / 2
    m.cbox("sea_butter", 0, 0, w, d, 0.0, 6 * st)
    m.box("sea_glass_blue", -hw + 4.0, hw - 4.0, 0.2, 3.6, hd, hd + 0.05)
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, [st + 1.0 + i * st for i in range(5)], 1.2, 1.5, 3.0, margin=1.5)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, [st + 1.0 + i * st for i in range(5)], 1.2, 1.5, 3.2, margin=2.0)
    for s in range(1, 6):
        m.box("concrete_light", -hw + 1.0, hw - 1.0, s * st, s * st + 0.15, hd, hd + 0.9)
    m.cbox("concrete_light", 0, hd + 2.0, 12.0, 4.0, 4.2, 4.5)  # porte-cochere
    for x in (-5.5, 5.5):
        post(m, x, hd + 3.6, 0.0, 4.2, 0.4)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 6 * st, 6 * st + 0.5)
    m.cbox("water", 6.0, 0, 8.0, 5.0, 6 * st + 0.1, 6 * st + 0.2)
    m.cbox("sea_vehicle_sky", 0, 0, 8.0, 0.4, 6 * st + 0.5, 6 * st + 2.0)


@asset("sea-electronics-plaza", "Electronics plaza",
       "A three-storey mall of small electronics and phone shops whose front is crowded with sign boards in every colour and a glass escalator tube rising across it, a staple of Bangkok, Hanoi and Manila.",
       "commercial", storeys=3, jobs=220, visitors=900, zones=["commercial"], available="1995", icon="smartphone")
def electronics_plaza(m):
    w, d, st = 30.0, 28.0, 5.2
    hw, hd = w / 2, d / 2
    m.cbox("render_grey", 0, 0, w, d, 0.0, 3 * st)
    cols = ["sea_vehicle_orange", "sea_vehicle_sky", "red_paint", "yellow_paint", "sea_vehicle_green", "sea_vehicle_pink", "blue_paint"]
    for s in range(3):
        for i in range(7):
            x = -12.5 + i * 4.2
            m.box(cols[(i + s * 2) % 7], x - 1.9, x + 1.9, s * st + 3.3, s * st + 4.9, hd, hd + 0.3)
            m.box("glass", x - 1.7, x + 1.7, s * st + 0.5, s * st + 3.1, hd, hd + 0.05)
    m.beam("sea_glass_blue", (-hw + 2.5, 0.5, hd + 0.6), (-hw + 8.5, 3 * st - 0.5, hd + 0.6), 1.6)  # escalator tube
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 3 * st, 3 * st + 0.5)
    aircon(m, "left", hw, hd, (-8.0, 0.0, 8.0), (4.0, 9.0, 14.0))


# =============================================================================
# Offices and towers
# =============================================================================

@asset("sea-office-block", "Office block",
       "A five-storey office building with sunshade fins on its glazed faces, a covered drop-off and a plant room on the roof.",
       "office", storeys=5, jobs=280, zones=["commercial"], available="1988", icon="building")
def office_block(m):
    w, d, st = 28.0, 20.0, 3.8
    hw, hd = w / 2, d / 2
    m.cbox("sea_glass_blue", 0, 0, w, d, 0.0, 5 * st)
    for i in range(1, 6):
        m.cbox("concrete_light", 0, 0, w + 0.2, d + 0.2, i * st - 0.4, i * st)
    for x in range(-12, 13, 3):
        for side in ("front", "back"):
            m.facade_box("concrete_light", side, hw, hd, x - 0.1, x + 0.1, 0.0, 5 * st, 0.8)
    m.cbox("concrete_light", 0, hd + 1.8, 10.0, 3.6, 3.5, 3.8)
    for x in (-4.5, 4.5):
        post(m, x, hd + 3.3, 0.0, 3.5, 0.3)
    m.cbox("concrete_dark", 0, 0, w - 8.0, d - 8.0, 5 * st, 5 * st + 2.4)


@asset("sea-science-park", "Science park offices",
       "A four-storey campus building of terraced floors with planted balconies and a glazed atrium, as in the technology parks of the region.",
       "office", storeys=4, jobs=300, zones=["commercial"], available="2000", icon="building")
def science_park(m):
    w, d, st = 36.0, 18.0, 3.9
    hd = d / 2
    for i in range(4):
        z0 = -hd + i * 1.6
        m.cbox("sea_glass_green", 0, (z0 + hd) / 2, w - i * 2.0, d - (z0 + hd), i * st, (i + 1) * st)
        m.cbox("concrete_light", 0, (z0 + hd) / 2, w - i * 2.0 + 0.1, d - (z0 + hd) + 0.1, (i + 1) * st - 0.35, (i + 1) * st)
    for i in range(1, 4):
        m.cbox("leaf_green", 0, hd - 1.0, w - i * 2.0 - 3.0, 1.2, i * st, i * st + 0.7)
    m.box("glass", -4.0, 4.0, 0.0, 4 * st, hd - 0.02, hd + 0.1)
    m.cbox("sea_blue", 0, -1.0, 12.0, 6.0, 4 * st, 4 * st + 1.0)
    m.cbox("solar", 8.0, -4.0, 8.0, 4.0, 4 * st + 1.0, 4 * st + 1.1)


@asset("sea-office-tower", "Office tower",
       "A forty-five-storey glass office tower with a setback crown and a mast, in the manner of the business districts of Jakarta, Bangkok and Singapore.",
       "office", storeys=45, jobs=3000, zones=["commercial"], available="1990", icon="building-2")
def office_tower(m):
    w, d, st, n = 40.0, 40.0, 4.0, 45
    m.cbox("concrete_light", 0, 0, w + 12.0, d + 12.0, 0.0, 10.0)  # podium
    for y in (2.0, 6.0):
        m.box("sea_glass_blue", -w / 2 - 5.0, w / 2 + 5.0, y, y + 2.4, (d + 12.0) / 2, (d + 12.0) / 2 + 0.05)
    glass_block(m, w, d, n, st, wall="aluminium")
    top = n * st
    m.cbox("concrete_light", 0, 0, w - 10.0, d - 10.0, top, top + 6.0)
    m.cbox("aluminium", 0, 0, w - 16.0, d - 16.0, top + 6.0, top + 10.0)
    m.cbox("steel", 0, 0, 0.6, 0.6, top + 10.0, top + 34.0)


@asset("sea-crown-tower", "Crown tower",
       "A fifty-five-storey tower whose upper floors step in tier after tier to a crown with a golden lantern, a skyline landmark of the region's capitals.",
       "office", storeys=55, jobs=4200, zones=["commercial"], available="1998", icon="building-2")
def crown_tower(m):
    w, d, st = 38.0, 38.0, 3.9
    m.cbox("concrete_light", 0, 0, w + 10.0, d + 10.0, 0.0, 12.0)
    glass_block(m, w, d, 40, st, wall="concrete_light", glass="sea_glass_green")
    y = 40 * st
    for s, h in ((0.80, 4), (0.62, 4), (0.46, 4), (0.32, 3)):
        m.cbox("sea_glass_green", 0, 0, w * s, d * s, y, y + h * st)
        for i in range(1, h + 1):
            m.cbox("concrete_light", 0, 0, w * s + 0.1, d * s + 0.1, y + i * st - 0.3, y + i * st)
        y += h * st
    m.pyramid_roof("sea_gold", -w * 0.16, w * 0.16, -d * 0.16, d * 0.16, y, 9.0)
    m.cbox("steel", 0, 0, 0.5, 0.5, y + 9.0, y + 30.0)


# =============================================================================
# Mixed use
# =============================================================================

@asset("sea-shophouse", "Shophouse",
       "A narrow three-storey shophouse with a covered five-foot way along the front, louvred shuttered windows, a decorated parapet and a tiled roof, the commonest building of old town centres from Penang to Hoi An.",
       "commercial", storeys=3, households=3, jobs=4, zones=["mixed"], available="1900", icon="store")
def shophouse(m):
    w, d, st = 6.0, 22.0, 3.7
    hw, hd = w / 2, d / 2
    m.cbox("sea_pink", 0, 0, w, d, 0.0, 3 * st)
    for x in (-hw + 0.3, hw - 0.3):
        post(m, x, hd + 1.4, 0.0, st, 0.35, "trim_white")  # five-foot way columns
    m.box("sea_pink", -hw, hw, st - 0.3, st + 0.4, hd, hd + 1.7)  # the arcade's roof slab
    m.box("paint_black", -hw + 0.5, hw - 0.5, 0.2, 2.9, hd - 0.05, hd + 0.05)
    m.box("sea_vehicle_orange", -hw + 0.3, hw - 0.3, 3.0, 3.4, hd + 1.7, hd + 1.85)  # a shop sign hung from the slab
    for s in (1, 2):
        y = s * st
        for x in (-1.5, 1.5):
            win(m, x, y + 0.4, hd, 1.1, 2.3, "window")
            m.box("shutter_green", x - 0.6, x - 0.05, y + 0.4, y + 2.7, hd, hd + 0.08)
            m.box("shutter_green", x + 0.05, x + 0.6, y + 0.4, y + 2.7, hd, hd + 0.08)
        m.box("trim_white", -hw, hw, y - 0.12, y + 0.1, hd, hd + 0.3)
    m.box("trim_white", -hw, hw, 3 * st, 3 * st + 1.0, hd - 0.2, hd + 0.2)  # decorated parapet
    m.gable_roof("sea_tile", -hw - 0.1, hw + 0.1, -hd - 0.3, hd, 3 * st, 1.7, along="z")


@asset("sea-ruko", "Shop-house block",
       "A three-storey block of four shop units with roller shutters, sign boards and air-conditioners over the pavement, and a flat roof with a parapet: the ruko of Indonesian towns.",
       "commercial", storeys=3, households=4, jobs=12, zones=["mixed"], available="1975", countries=["ID", "MY", "PH", "TH", "VN", "TL"], icon="store")
def ruko(m):
    w, d, st = 16.0, 16.0, 3.7
    hw, hd = w / 2, d / 2
    cols = ["sea_peach", "sea_mint", "sea_butter", "sea_blue"]
    for i in range(4):
        c = -6.0 + i * 4.0
        m.cbox(cols[i], c, 0, 4.0, d, 0.0, 3 * st)
        m.box("paint_grey", c - 1.7, c + 1.7, 0.1, 2.9, hd, hd + 0.06)
        m.box(("sea_vehicle_orange", "sea_vehicle_sky", "red_paint", "sea_vehicle_green")[i], c - 1.8, c + 1.8, 3.0, 3.6, hd, hd + 0.3)
        for s in (1, 2):
            win(m, c - 0.6, s * st + 0.7, hd, 1.0, 1.5, "window")
            aircon(m, "front", hw, hd, (c + 1.0,), (s * st + 1.0,))
    m.cbox("concrete_dark", 0, 0, w + 0.1, d + 0.1, 3 * st, 3 * st + 0.7)
    for x in (-5.0, 3.0):
        tank(m, x, -2.0, 3 * st + 0.7, 0.8, 1.2)


@asset("sea-tube-shop", "Tube shop-house",
       "A narrow four-storey shop-house with an open shop below and a balconied home above, its front hung with a colourful sign board.",
       "commercial", storeys=4, households=2, jobs=4, zones=["mixed"], available="1992", countries=["VN", "KH", "LA", "PH"], icon="store")
def tube_shop(m):
    w, d, st = 5.0, 18.0, 3.5
    hw, hd = w / 2, d / 2
    m.cbox("sea_butter", 0, 0, w, d, 0.0, 4 * st)
    m.box("glass", -hw + 0.3, hw - 0.3, 0.2, 2.9, hd, hd + 0.06)
    m.box("sea_vehicle_pink", -hw, hw, 3.0, 3.5, hd, hd + 0.4)
    for s in range(1, 4):
        y = s * st
        m.box("concrete_light", -hw, hw, y, y + 0.18, hd, hd + 1.0)
        m.box("sea_teal_wall", -hw, hw, y + 0.18, y + 1.0, hd + 0.94, hd + 1.0)
        win(m, 0, y + 0.5, hd, 2.0, 2.2, "glass")
    m.cbox("concrete_dark", 0, 0, w + 0.1, d + 0.1, 4 * st, 4 * st + 0.5)
    tank(m, 0.0, -hd * 0.5, 4 * st + 0.5, 0.7, 1.2)


@asset("sea-podium-flats", "Flats over shops",
       "A ten-storey block of flats with a shop podium below, a balcony for every home and a rooftop water tank, as in the mixed-use districts of the region's cities.",
       "residential", storeys=10, households=12, jobs=16, zones=["mixed"], available="1998", icon="building-2")
def podium_flats(m):
    w, d, st = 12.0, 12.0, 3.1
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, st + 0.6)
    for x in (-3.5, 0.0, 3.5):
        m.box("sea_vehicle_sky" if x else "sea_vehicle_orange", x - 1.6, x + 1.6, 3.2, 3.8, hd, hd + 0.3)
        m.box("glass", x - 1.6, x + 1.6, 0.2, 3.0, hd, hd + 0.05)
    m.cbox("sea_peach", 0, 0, w - 0.4, d - 0.4, st + 0.6, 10 * st + 0.6)
    for side in ("front", "back"):
        balconies(m, hw - 0.2, hd - 0.2, side, 10, st, -hw + 1.0, hw - 1.0, 3.0, first=1)
        m.windows("window", side, hw - 0.2, hd - 0.2, [st + 1.4 + i * st for i in range(9)], 1.2, 1.4, 3.0, margin=1.5)
    m.cbox("concrete_dark", 0, 0, w, d, 10 * st + 0.6, 10 * st + 1.1)
    tank(m, 2.0, -2.0, 10 * st + 1.1, 1.0, 1.6)


# =============================================================================
# Industry and logistics
# =============================================================================

@asset("sea-factory-shed", "Factory shed",
       "A long single-storey factory with saw-tooth roof lights, a loading bay and a small office block, the garment and food factory of every industrial estate in the region.",
       "industrial", storeys=1, jobs=90, zones=["industrial"], available="1960", icon="factory")
def factory_shed(m):
    w, d = 30.0, 40.0
    hw, hd = w / 2, d / 2
    m.cbox("sea_blue", 0, 0, w, d, 0.0, 6.0)
    for i in range(5):
        z0 = -hd + i * 8.0
        sawtooth(m, -hw, hw, z0, z0 + 8.0, 6.0, 3.0)
    m.cbox("concrete_light", -hw + 3.0, hd - 2.5, 6.0, 5.0, 0.0, 3.6)  # office
    m.box("glass", -hw + 0.5, -hw + 5.5, 1.0, 2.6, hd, hd + 0.05)
    for x in (2.0, 8.0):
        m.box("paint_grey", x - 1.8, x + 1.8, 0.0, 4.2, hd, hd + 0.08)  # roller doors
    m.cbox("concrete_dark", 5.0, hd - 1.0, 16.0, 2.0, 4.4, 4.6)  # loading canopy
    m.cbox("steel", -hw + 8.0, -hd + 4.0, 0.9, 0.9, 6.0, 10.0)  # a vent stack


@asset("sea-electronics-plant", "Electronics plant",
       "A clean two-storey assembly plant of white panels with a blue band, a loading dock, a gatehouse and chillers on the roof, as in the industrial parks of Penang, Batam and Thailand.",
       "industrial", storeys=2, jobs=380, zones=["industrial"], available="1985", icon="factory")
def electronics_plant(m):
    w, d, st = 36.0, 28.0, 6.0
    hw, hd = w / 2, d / 2
    m.cbox("paint_white", 0, 0, w, d, 0.0, 2 * st)
    m.box("sea_vehicle_sky", -hw, hw, st - 0.6, st + 0.6, hd, hd + 0.15)
    m.box("sea_vehicle_sky", -hw, hw, 2 * st - 1.2, 2 * st - 0.2, hd, hd + 0.15)
    m.box("sea_glass_blue", -hw + 2.0, -hw + 12.0, 1.2, 4.6, hd, hd + 0.1)
    for x in (4.0, 10.0, 16.0):
        m.box("paint_grey", x - 2.0, x + 2.0, 0.0, 4.0, hd, hd + 0.1)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 2 * st, 2 * st + 0.5)
    for x in (-10.0, -2.0, 6.0, 14.0):
        m.cbox("steel", x, -2.0, 4.0, 3.0, 2 * st + 0.5, 2 * st + 2.2)  # chillers
    m.cbox("concrete_light", -hw + 2.0, hd - 2.0, 4.0, 3.0, 0.0, 3.2)  # gatehouse


@asset("sea-logistics-warehouse", "Logistics warehouse",
       "A big metal-clad warehouse with a row of dock doors, a canopy for the lorries and rainwater tanks, serving the ports and markets of the region.",
       "industrial", storeys=1, jobs=70, zones=["industrial"], available="1980", icon="warehouse")
def logistics_warehouse(m):
    w, d = 44.0, 30.0
    hw, hd = w / 2, d / 2
    m.cbox("paint_silver", 0, 0, w, d, 0.0, 9.5)
    m.gable_roof("sea_tin", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 9.5, 1.8, along="x")
    for i in range(7):
        x = -18.0 + i * 6.0
        m.box("paint_orange", x - 1.4, x + 1.4, 0.0, 4.2, hd, hd + 0.1)
    m.cbox("concrete_light", 0, hd + 1.0, w, 2.0, 4.8, 5.0)
    for x in range(-20, 21, 8):
        post(m, x, hd + 1.8, 0.0, 4.8, 0.3, "steel")
    m.cbox("concrete_light", -hw + 2.0, hd - 2.0, 4.0, 4.0, 0.0, 3.6)
    for z in (-6.0, 6.0):
        tank(m, hw + 1.8, z, 0.0, 1.2, 3.0, "sea_vehicle_green")


@asset("sea-palm-oil-mill", "Palm-oil mill",
       "A mill that presses oil from the fruit bunches of the plantations: a ramp for the lorries, sterilizer cylinders, a press house, storage tanks and a tall boiler stack, the signature industry of Malaysia and Indonesia.",
       "industrial", storeys=2, jobs=140, zones=["industrial"], available="1960", countries=["MY", "ID", "TH", "PH"], icon="factory")
def palm_oil_mill(m):
    w, d = 36.0, 28.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", -4.0, 0, 24.0, 18.0, 0.0, 8.0)  # press house
    m.gable_roof("sea_tin", -16.5, 8.5, -9.5, 9.5, 8.0, 2.0, along="x")
    m.taper("concrete_light", 8.0, 8.0, 0.0, 3.0, -hd + 2.0, hd - 2.0, -hd + 2.0, hd - 2.0, cx=-hw + 4.0)  # the ramp
    for k in range(3):  # sterilizer cylinders
        m.tube("steel", (hw - 12.0, 2.2, -8.0 + k * 3.2), (hw - 2.0, 2.2, -8.0 + k * 3.2), 1.3, 1.3, seg=10)
    for x, z in ((hw - 4.0, 8.0), (hw - 9.0, 8.0)):
        m.frustum("sea_blue", x, z, 3.2, 3.2, 0.0, 8.0, seg=10)
        m.frustum("steel", x, z, 3.0, 0.2, 8.0, 9.5, seg=10)
    m.frustum("brick_red", -8.0, hd - 2.5, 1.1, 0.7, 0.0, 25.0, seg=10)  # boiler stack
    m.cbox("concrete_dark", -8.0, hd - 5.5, 6.0, 5.0, 0.0, 6.0)
    m.cbox("concrete_dark", -12.0, 3.0, 4.0, 6.0, 8.0, 12.0)  # kernel plant


# =============================================================================
# Services (placed from the services menu: zones = [])
# =============================================================================

@asset("sea-primary-school", "Primary school",
       "A two-storey primary school of classrooms along open corridors, a tiled roof, a covered assembly court and a flagpole, for about 400 pupils.",
       "service", storeys=2, jobs=36, visitors=400, available="1950", icon="school")
def primary_school(m):
    w, d, st = 48.0, 12.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("sea_butter", 0, 0, w, d, 0.0, 2 * st)
    for s in range(2):
        y = s * st
        m.box("concrete_light", -hw, hw, y, y + 0.2, hd, hd + 2.2)
        m.box("trim_white", -hw, hw, y + 0.2, y + 1.1, hd + 2.1, hd + 2.2)
        for x in range(-22, 23, 4):
            win(m, x, y + 1.0, hd, 2.0, 1.4, "window")
            post(m, x + 2.0, hd + 2.0, y, y + st, 0.2, "trim_white")
    m.gable_roof("sea_tile", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 2.6, 2 * st, 2.2, along="x")
    m.cbox("sea_butter", -hw + 6.0, -hd - 10.0, 12.0, 14.0, 0.0, 6.0)  # assembly court
    m.gable_roof("sea_tin", -hw, -hw + 12.0, -hd - 17.0, -hd - 3.0, 6.0, 2.0, along="x")
    m.cbox("steel", hw - 3.0, hd + 6.0, 0.15, 0.15, 0.0, 9.0)
    m.cbox("sea_vehicle_green", hw - 3.8, hd + 6.0, 1.2, 0.04, 8.0, 8.8)  # a flag


@asset("sea-secondary-school", "Secondary school",
       "A three-storey school around a central court, with corridor balconies, a tiled roof, a sports hall and a field, for about 900 pupils.",
       "service", storeys=3, jobs=75, visitors=900, available="1960", icon="school")
def secondary_school(m):
    w, d, st = 56.0, 34.0, 3.8
    hw, hd = w / 2, d / 2
    for (cx, cz, ww, dd) in ((0, hd - 5.0, w, 10.0), (-hw + 5.0, 0, 10.0, d), (hw - 5.0, 0, 10.0, d)):
        m.cbox("sea_peach", cx, cz, ww, dd, 0.0, 3 * st)
        m.gable_roof("sea_tile", cx - ww / 2 - 0.3, cx + ww / 2 + 0.3, cz - dd / 2 - 0.3, cz + dd / 2 + 0.3, 3 * st, 1.8, along="x" if ww > dd else "z")
    for s in range(3):
        m.box("concrete_light", -hw + 10.0, hw - 10.0, s * st, s * st + 0.2, hd - 10.4, hd - 9.0)
        for x in range(-24, 25, 4):
            win(m, x, s * st + 1.0, hd, 2.2, 1.4, "window")
    m.cbox("concrete_light", 0, -hd + 8.0, 22.0, 14.0, 0.0, 8.5)  # sports hall
    m.gable_roof("sea_tin", -11.0, 11.0, -hd + 1.0, -hd + 15.0, 8.5, 2.5, along="x")
    m.cbox("grass", 0, 0, 30.0, 12.0, 0.0, 0.05)


@asset("sea-health-post", "Community health post",
       "A one-storey health post of consulting rooms opening onto a shaded waiting verandah, with a tiled roof and an ambulance bay, as in the districts of Indonesia and the Philippines.",
       "service", storeys=1, jobs=28, visitors=140, available="1970", icon="stethoscope")
def health_post(m):
    w, d = 30.0, 18.0
    hw, hd = w / 2, d / 2
    m.cbox("whitewash", 0, 0, w, d, 0.0, 3.8)
    m.box("sea_teal_wall", -hw, hw, 3.0, 3.8, hd, hd + 0.1)
    for x in range(-12, 13, 4):
        win(m, x, 1.0, hd, 1.6, 1.4, "window")
        post(m, x + 2.0, hd + 2.0, 0.0, 3.8, 0.2, "trim_white")
    m.cbox("concrete_light", 0, hd + 1.0, w, 2.0, 3.7, 3.9)
    m.gable_roof("sea_tile", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 2.4, 3.9, 2.4, along="x")
    m.box("red_paint", -1.0, 1.0, 3.9, 5.0, hd + 0.6, hd + 0.8)  # a red cross board without lettering
    m.box("paint_white", -0.15, 0.15, 3.95, 4.95, hd + 0.8, hd + 0.85)
    m.box("paint_white", -0.5, 0.5, 4.3, 4.6, hd + 0.8, hd + 0.85)


@asset("sea-hospital", "District hospital",
       "A six-storey hospital of two wards on a podium of clinics, with an entrance canopy, an ambulance bay and a rooftop helipad.",
       "service", storeys=6, jobs=900, visitors=300, available="1975", icon="hospital")
def hospital(m):
    st = 3.8
    m.cbox("whitewash", 0, 0, 62.0, 22.0, 0.0, 2 * st)  # podium of clinics
    for x in (-22.0, 22.0):
        m.cbox("sea_blue", x, -6.0, 14.0, 34.0, 2 * st, 6 * st)  # ward wings
        for s in range(2, 6):
            m.box("concrete_light", x - 7.0, x + 7.0, s * st, s * st + 0.2, 11.0, 12.0)
            for z in range(-20, 8, 4):
                win(m, x - 7.0, s * st + 1.0, z, 1.0, 1.4, "window")
    m.cbox("sea_blue", 0, 0, 14.0, 16.0, 2 * st, 4 * st)  # link block
    m.cbox("concrete_light", 0, 14.5, 12.0, 6.0, 4.5, 4.8)  # entrance canopy
    for x in (-5.0, 5.0):
        post(m, x, 17.0, 0.0, 4.5, 0.4)
    m.cbox("red_paint", 0, 11.2, 0.6, 0.2, 5.5, 7.5)
    m.cbox("paint_white", 0, 11.2, 2.0, 0.2, 6.2, 6.8)
    m.cbox("concrete_light", 22.0, -6.0, 12.0, 12.0, 6 * st, 6 * st + 0.4)  # helipad
    m.cbox("yellow_paint", 22.0, -6.0, 8.0, 0.8, 6 * st + 0.4, 6 * st + 0.45)
    m.cbox("yellow_paint", 22.0, -6.0, 0.8, 8.0, 6 * st + 0.4, 6 * st + 0.45)


@asset("sea-police-post", "Police station",
       "A two-storey police station with a tiled roof, a covered front and a flagpole, in pastel plaster.",
       "service", storeys=2, jobs=40, visitors=20, available="1960", icon="shield")
def police_post(m):
    w, d, st = 20.0, 14.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("sea_blue", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("concrete_light", 0, hd + 1.0, w - 2.0, 2.0, st - 0.1, st + 0.1)
    for x in range(-8, 9, 4):
        post(m, x, hd + 1.8, 0.0, st, 0.25, "trim_white")
        win(m, x, st + 1.0, hd, 1.4, 1.4, "window")
        win(m, x, 1.0, hd, 1.4, 1.4, "window")
    m.box("sea_vehicle_sky", -3.0, 3.0, 2 * st - 1.0, 2 * st - 0.2, hd, hd + 0.2)
    hip(m, "sea_tile", w, d, 2 * st, 2.2, over=0.5)
    m.cbox("steel", hw + 2.0, hd, 0.12, 0.12, 0.0, 8.0)


@asset("sea-fire-station", "Fire station",
       "A fire station with three engine bays, a tiled hip roof, crew quarters above and a hose-drying tower.",
       "service", storeys=3, jobs=44, available="1970", icon="flame")
def fire_station(m):
    w, d, st = 24.0, 18.0, 4.2
    hw, hd = w / 2, d / 2
    m.cbox("sea_peach", 0, 0, w, d, 0.0, 2 * st)
    for x in (-6.5, 0.0, 6.5):
        m.box("red_paint", x - 2.4, x + 2.4, 0.0, 4.0, hd, hd + 0.1)
    for x in range(-9, 10, 4):
        win(m, x, st + 1.2, hd, 1.4, 1.5, "window")
    hip(m, "sea_tile", w, d, 2 * st, 2.4, over=0.5)
    m.cbox("sea_peach", hw + 2.0, -hd + 2.0, 3.6, 3.6, 0.0, 17.0)
    m.pyramid_roof("sea_tile", hw + 0.1, hw + 3.9, -hd + 0.2, -hd + 3.8, 17.0, 2.0)


@asset("sea-wat", "Buddhist temple",
       "A temple compound with a tall prayer hall whose roof rises in tiers of orange and green tile to gilded finials, a white-and-gold bell-shaped stupa and a low wall, as in Thailand, Laos, Cambodia and Myanmar.",
       "service", storeys=2, jobs=8, visitors=500, available="1700", countries=["TH", "LA", "KH", "MM"], icon="landmark")
def wat(m):
    m.cbox("concrete_light", 0, 0, 30.0, 40.0, 0.0, 0.5)
    m.cbox("whitewash", -3.0, -3.0, 12.0, 20.0, 0.5, 6.5)  # the prayer hall on a plinth
    for x in (-8.5, 2.5):
        for z in range(-12, 7, 4):
            post(m, x, z, 0.5, 6.5, 0.35, "sea_maroon")
    m.box("door", -3.7, -2.3, 0.5, 4.0, 7.0, 7.1)
    for k in range(3):  # three nested tiers of roof
        s = 1.0 - k * 0.12
        y = 6.5 + k * 2.2
        m.gable_roof("sea_saffron" if k % 2 == 0 else "sea_vehicle_green", -3.0 - 8.0 * s, -3.0 + 8.0 * s,
                     -3.0 - 13.0 * s, -3.0 + 13.0 * s, y, 3.2, along="z")
        m.box("sea_gold", -3.0 - 0.2, -3.0 + 0.2, y + 3.2, y + 3.8, -3.0 - 13.0 * s - 0.2, -3.0 - 13.0 * s + 0.4)
        m.box("sea_gold", -3.0 - 0.2, -3.0 + 0.2, y + 3.2, y + 3.8, -3.0 + 13.0 * s - 0.4, -3.0 + 13.0 * s + 0.2)
    m.frustum("whitewash", 9.0, 12.0, 3.4, 3.2, 0.5, 2.5, seg=8)  # the stupa
    m.frustum("whitewash", 9.0, 12.0, 3.0, 1.2, 2.5, 9.5, seg=10)
    m.frustum("sea_gold", 9.0, 12.0, 1.2, 0.3, 9.5, 14.0, seg=10)
    m.frustum("sea_gold", 9.0, 12.0, 0.3, 0.0, 14.0, 16.0, seg=8)
    m.cbox("sea_butter", -9.0, 14.0, 10.0, 6.0, 0.5, 4.0)  # the monks' quarters
    m.gable_roof("sea_tile", -14.2, -3.8, 10.8, 17.2, 4.0, 1.8, along="x")
    m.cbox("sea_teak", 10.0, -12.0, 3.0, 3.0, 0.5, 6.0)  # a bell tower
    m.pyramid_roof("sea_saffron", 8.4, 11.6, -13.6, -10.4, 6.0, 2.0)
    for sx in (-1, 1):  # the wall
        m.cbox("whitewash", sx * 14.8, 0, 0.4, 39.0, 0.5, 1.8)
    m.cbox("whitewash", 0, -19.5, 30.0, 0.4, 0.5, 1.8)
    m.cbox("whitewash", -9.0, 19.5, 12.0, 0.4, 0.5, 1.8)
    m.cbox("whitewash", 9.0, 19.5, 12.0, 0.4, 0.5, 1.8)


@asset("sea-masjid", "Mosque",
       "A community mosque with a prayer hall under a pyramidal roof of three tiers in the Nusantara manner, a slender minaret, a covered courtyard and an ablution pool, as in Indonesia, Malaysia and Brunei.",
       "service", storeys=5, jobs=8, visitors=650, available="1900", countries=["ID", "MY", "BN", "SG", "PH", "TH"], icon="moon-star")
def masjid(m):
    m.cbox("concrete_light", 0, 0, 34.0, 40.0, 0.0, 0.5)
    m.cbox("whitewash", 0, -4.0, 20.0, 20.0, 0.5, 7.0)
    for x in range(-8, 9, 4):
        m.box("sea_glass_green", x - 1.0, x + 1.0, 1.5, 5.5, 6.05, 6.1)
    tiers = ((1.0, 3.0), (0.62, 2.8), (0.30, 2.6))
    y = 7.0
    for k, (s, h) in enumerate(tiers):  # three-tier pyramidal roof
        m.pyramid_roof("sea_vehicle_green" if k != 1 else "sea_teal_wall", -10.6 * s - 0.4, 10.6 * s + 0.4,
                       -4.0 - 10.6 * s - 0.4, -4.0 + 10.6 * s + 0.4, y, h)
        if k < 2:
            side = 20.0 * tiers[k + 1][0] + 1.0
            m.cbox("whitewash", 0, -4.0, side, side, y + h - 0.1, y + h + 1.4)
            y += h + 1.3
        else:
            y += h
    m.cbox("sea_gold", 0, -4.0, 0.3, 0.3, y, y + 2.5)
    for x in range(-12, 13, 4):  # arcaded courtyard front
        post(m, x, 12.0, 0.5, 4.0, 0.5, "whitewash")
    m.cbox("concrete_light", 0, 12.0, 26.0, 3.0, 4.0, 4.3)
    m.cbox("sea_vehicle_green", 0, 12.0, 26.0, 3.0, 4.3, 4.6)
    m.cbox("whitewash", 12.0, -14.0, 3.0, 3.0, 0.5, 26.0)  # minaret
    m.cbox("sea_vehicle_green", 12.0, -14.0, 3.6, 3.6, 21.0, 22.0)
    m.pyramid_roof("sea_vehicle_green", 10.4, 13.6, -15.6, -12.4, 26.0, 3.5)
    m.cbox("water", -9.0, 10.0, 5.0, 4.0, 0.5, 0.65)  # ablution pool


@asset("sea-church", "Catholic church",
       "A church with a baroque stone-coloured front under a pediment and a square bell tower beside it, a long nave and a tiled roof, as in the old Spanish-built towns of the Philippines.",
       "service", storeys=4, jobs=4, visitors=500, available="1700", countries=["PH", "TL"], icon="church")
def church(m):
    m.cbox("sea_butter", 0, 0, 14.0, 34.0, 0.0, 9.0)  # nave
    m.gable_roof("sea_tile", -7.4, 7.4, -17.4, 17.4, 9.0, 3.0, along="z")
    m.cbox("sea_butter", 0, 17.0, 16.0, 4.0, 0.0, 12.0)  # the front
    m.box("trim_white", -8.0, 8.0, 12.0, 12.5, 15.0, 19.2)
    m.solid("sea_butter", [(-8.0, 12.5, 15.0), (8.0, 12.5, 15.0), (8.0, 12.5, 19.0), (-8.0, 12.5, 19.0), (0.0, 16.5, 19.0), (0.0, 16.5, 15.0)],
            [(0, 1, 2, 3), (0, 1, 5), (3, 2, 4), (0, 3, 4, 5), (1, 2, 4, 5)])
    m.box("door", -1.6, 1.6, 0.0, 5.0, 19.0, 19.1)
    for x in (-5.0, 5.0):
        m.box("window", x - 0.6, x + 0.6, 4.0, 7.5, 19.0, 19.1)
        m.box("trim_white", x - 0.9, x + 0.9, 4.0, 4.2, 19.0, 19.2)
    m.cbox("sea_butter", 12.0, 14.0, 6.0, 6.0, 0.0, 22.0)  # the bell tower
    m.box("paint_black", 10.5, 13.5, 17.0, 20.0, 17.0, 17.2)
    m.pyramid_roof("sea_tile", 8.4, 15.6, 10.9, 17.1, 22.0, 4.0)
    m.cbox("sea_gold", 12.0, 14.0, 0.3, 0.3, 26.0, 28.0)
    for x in (-8.0, 8.0):  # buttresses
        m.cbox("sea_butter", x, 0, 1.2, 1.6, 0.0, 7.0)


@asset("sea-town-hall", "Town hall",
       "A three-storey municipal building in the colonial manner with a central pavilion, an arcaded ground floor, a tiled hip roof and flagpoles in front.",
       "service", storeys=3, jobs=140, visitors=100, available="1930", icon="landmark")
def town_hall(m):
    w, d, st = 40.0, 22.0, 4.2
    hd = d / 2
    m.cbox("whitewash", 0, 0, w, d, 0.0, 3 * st)
    for x in range(-18, 19, 4):
        post(m, x, hd + 1.8, 0.0, st, 0.5, "trim_white")
    m.cbox("concrete_light", 0, hd + 1.8, w, 3.6, st - 0.2, st)
    for s in (1, 2):
        for x in range(-17, 18, 4):
            win(m, x, s * st + 1.0, hd, 1.2, 2.2, "window")
            m.box("shutter_green", x - 1.15, x - 0.65, s * st + 1.0, s * st + 3.2, hd, hd + 0.08)
            m.box("shutter_green", x + 0.65, x + 1.15, s * st + 1.0, s * st + 3.2, hd, hd + 0.08)
    m.cbox("whitewash", 0, hd, 12.0, 2.0, 0.0, 3 * st + 2.5)  # the pavilion
    m.pyramid_roof("sea_tile", -6.4, 6.4, hd - 1.4, hd + 1.4, 3 * st + 2.5, 2.4)
    hip(m, "sea_tile", w, d, 3 * st, 3.0, over=0.7)
    for x in (-6.0, 6.0):
        m.cbox("steel", x, hd + 6.0, 0.12, 0.12, 0.0, 8.0)


# =============================================================================
# Farms
# =============================================================================

@asset("sea-paddy-farmstead", "Rice farm",
       "A farmstead of a stilted timber house, a raised rice granary with a steep thatch roof and a concrete drying floor, among rice fields.",
       "agricultural", storeys=2, households=1, jobs=3, zones=["agricultural"], available="1800", countries=["TH", "VN", "KH", "LA", "ID", "MM", "PH", "MY"], icon="wheat")
def paddy_farmstead(m):
    for x in (-5.6, -2.4):
        for z in (-3.0, 0.0, 3.0):
            post(m, x, z, 0.0, 1.8, 0.25, "timber_dark")
    m.cbox("sea_teak", -4.0, 0, 5.6, 7.0, 1.8, 2.0)
    m.cbox("sea_bamboo", -4.0, 0, 5.0, 6.0, 2.0, 4.4)
    m.gable_roof("sea_thatch", -7.0, -1.0, -3.6, 3.6, 4.4, 2.2, along="z")
    for x, z in ((3.2, -3.0), (6.0, -3.0), (3.2, -0.2), (6.0, -0.2)):
        post(m, x, z, 0.0, 1.5, 0.2, "timber_dark")
    m.cbox("sea_bamboo", 4.6, -1.6, 3.6, 3.6, 1.5, 3.6)  # granary
    m.pyramid_roof("sea_thatch", 2.4, 6.8, -3.8, 0.6, 3.6, 2.2)
    m.cbox("sea_rice", 4.0, 4.5, 8.0, 3.8, 0.0, 0.1)  # the drying floor, spread with grain
    for i in range(4):
        m.cbox("sea_butter", 0.5 + i * 2.0, 4.5, 0.08, 3.4, 0.1, 0.2)


@asset("sea-plantation-lodge", "Plantation lodge",
       "A smallholder's timber house with a tin roof and a long drying shed hung with sheets of latex and racks of copra, for the rubber and coconut groves of the region.",
       "agricultural", storeys=2, households=1, jobs=4, zones=["agricultural"], available="1900", icon="trees")
def plantation_lodge(m):
    m.cbox("sea_teak", -3.0, 0, 7.0, 7.0, 0.0, 0.9)
    m.cbox("sea_bamboo", -3.0, 0, 6.6, 6.6, 0.9, 3.6)
    win(m, -3.0, 1.6, 3.3, 1.2, 1.2, "window")
    m.box("door", -4.8, -3.8, 0.9, 3.0, 3.3, 3.4)
    m.gable_roof("sea_tin_rust", -6.8, 0.8, -3.9, 3.9, 3.6, 2.0, along="x")
    for x in (3.0, 6.0, 9.0):
        for z in (-3.0, 3.0):
            post(m, x, z, 0.0, 3.0, 0.2, "timber")
    m.cbox("concrete_light", 6.0, 0, 8.0, 8.0, 0.0, 0.15)
    m.gable_roof("sea_tin", 1.6, 10.4, -4.4, 4.4, 3.0, 1.6, along="z")
    for i in range(6):  # sheets of latex on racks
        m.cbox("sea_butter", 3.0 + i * 1.2, 0, 0.04, 6.0, 1.0, 2.6)


# =============================================================================
# Street furniture and trees
# =============================================================================

@prop("sea-street-lamp", "Street lamp",
      "A galvanised pole with a long curved arm and a flat lantern, the commonest street light of the region's roads, here with a second small arm for a banner.",
      footing=(0.6, 0.6), centred=True, icon="lamp")
def street_lamp(m):
    m.frustum("steel", 0, 0, 0.18, 0.12, 0.0, 0.6, seg=8)
    m.frustum("steel", 0, 0, 0.09, 0.06, 0.6, 7.5, seg=8)
    m.beam("steel", (0, 7.4, 0), (0.0, 8.0, 0.9), 0.1)
    m.beam("steel", (0, 8.0, 0.9), (0.0, 8.0, 2.2), 0.1)
    m.box("paint_grey", -0.25, 0.25, 7.85, 8.0, 1.6, 2.7)
    m.box("light_warm", -0.2, 0.2, 7.8, 7.86, 1.7, 2.6)
    m.beam("steel", (0, 6.0, 0), (0.0, 6.0, -0.9), 0.06)


@prop("sea-utility-pole", "Pole with wires",
      "A concrete pole carrying crossarms, a transformer and a tangle of power and telephone cables, a fixture of every street in the region.",
      footing=(0.5, 0.5), centred=True, icon="zap")
def utility_pole(m):
    m.frustum("concrete", 0, 0, 0.2, 0.12, 0.0, 9.5, seg=8)
    for y, w in ((9.0, 2.4), (8.2, 1.8)):
        m.box("timber_dark", -w / 2, w / 2, y, y + 0.12, -0.08, 0.08)
        for x in (-w / 2 + 0.1, 0.0, w / 2 - 0.1):
            m.cbox("insulator", x, 0, 0.12, 0.12, y + 0.12, y + 0.35)
    for sx in (-0.5, 0.5):
        m.frustum("steel", sx, 0.55, 0.22, 0.22, 6.3, 7.6, seg=8)  # transformer cans
        m.beam("steel", (sx, 7.4, 0.1), (sx, 7.4, 0.55), 0.04)
    m.box("paint_black", -0.3, 0.3, 4.0, 4.6, 0.12, 0.3)  # a meter and junction box
    for z in (-0.3, 0.0, 0.3):  # drooping cables
        m.beam("paint_black", (-1.2, 9.2, z), (-0.4, 8.7, z), 0.03)
        m.beam("paint_black", (1.2, 9.2, z), (0.4, 8.7, z), 0.03)


@prop("sea-bus-stop", "Bus stop shelter",
      "A bench under a corrugated-tin roof on steel posts, open at the front, with a board for the route numbers.",
      footing=(3.6, 1.8), icon="bus", props_menu=True)
def bus_stop(m):
    for x in (-1.6, 1.6):
        for z in (-0.7, 0.7):
            m.cbox("steel", x, z, 0.1, 0.1, 0.0, 2.6)
    m.gable_roof("sea_tin", -1.9, 1.9, -1.0, 1.0, 2.6, 0.4, along="x")
    m.box("paint_grey", -1.6, 1.6, 0.9, 1.1, -0.65, -0.3)
    m.box("sea_vehicle_sky", -1.5, 1.5, 1.2, 2.3, -0.72, -0.68)
    m.box("sea_teak", -1.4, 1.4, 0.45, 0.55, -0.6, -0.25)


@prop("sea-waste-bin", "Street bin",
      "A round bin with a hinged lid on a short stand, painted in the city's colour.",
      footing=(0.6, 0.6), centred=True, icon="trash-2", props_menu=True)
def waste_bin(m):
    m.frustum("sea_vehicle_green", 0, 0, 0.28, 0.32, 0.25, 1.0, seg=8)
    m.frustum("paint_grey", 0, 0, 0.34, 0.34, 1.0, 1.08, seg=8)
    m.box("paint_black", -0.1, 0.1, 0.8, 0.95, 0.3, 0.34)
    m.cbox("steel", 0, 0, 0.1, 0.1, 0.0, 0.25)


@prop("sea-bench", "Street bench",
      "A concrete bench with a timber seat and a back, for a pavement or a plaza.",
      footing=(1.8, 0.6), icon="armchair", props_menu=True)
def bench(m):
    for x in (-0.8, 0.8):
        m.cbox("concrete_light", x, 0, 0.15, 0.5, 0.0, 0.45)
    m.box("sea_teak", -0.95, 0.95, 0.45, 0.52, -0.28, 0.28)
    m.box("sea_teak", -0.95, 0.95, 0.7, 0.9, -0.3, -0.26)


@prop("sea-food-cart", "Food cart",
      "A street-food cart on two wheels with a glass case, a gas burner, a bright umbrella and a few stools beside it.",
      footing=(2.6, 1.8), icon="soup", props_menu=True)
def food_cart(m):
    m.box("sea_teak", -1.0, 1.0, 0.7, 0.8, -0.5, 0.5)
    m.box("paint_silver", -1.0, 1.0, 0.8, 1.2, -0.5, 0.5)
    m.box("glass", -0.95, 0.95, 1.2, 1.7, -0.45, 0.45)
    m.box("paint_silver", -1.0, 1.0, 1.7, 1.78, -0.5, 0.5)
    for x in (-1.0, 1.0):
        m.tube("tyre", (x - 0.04, 0.35, 0.0), (x + 0.04, 0.35, 0.0), 0.35, 0.35, 10)
    for x, z in ((-0.9, -0.4), (0.9, -0.4), (-0.9, 0.4), (0.9, 0.4)):
        m.cbox("steel", x, z, 0.05, 0.05, 0.0, 0.7)
    m.cbox("steel", 0.0, 0.0, 0.06, 0.06, 1.78, 2.5)
    m.frustum("sea_vehicle_orange", 0, 0, 1.4, 0.1, 2.3, 2.7, seg=8)
    for x in (-0.7, 0.7):
        m.cbox("red_paint", x, 1.2, 0.35, 0.35, 0.0, 0.4)


@prop("sea-shrine", "Spirit house",
      "A small gilded house on a pillar by the roadside or a shopfront, with offerings of flowers and incense before it, a local fixture from Thailand to Indonesia.",
      footing=(1.6, 1.6), centred=True, icon="home", props_menu=True)
def shrine(m):
    m.cbox("concrete_light", 0, 0, 1.4, 1.4, 0.0, 0.25)
    m.cbox("concrete_light", 0, 0, 0.28, 0.28, 0.25, 1.7)
    m.cbox("sea_gold", 0, 0, 1.0, 1.0, 1.7, 1.78)
    m.cbox("sea_saffron", 0, 0, 0.8, 0.8, 1.78, 2.4)
    m.box("sea_teak", -0.15, 0.15, 1.8, 2.2, 0.38, 0.42)
    m.gable_roof("sea_gold", -0.6, 0.6, -0.6, 0.6, 2.4, 0.45, along="z")
    m.cbox("sea_gold", 0, 0, 0.05, 1.3, 2.85, 3.0)
    m.cbox("red_paint", -0.4, 0.75, 0.2, 0.2, 0.25, 0.6)
    m.cbox("yellow_paint", 0.4, 0.75, 0.2, 0.2, 0.25, 0.5)


@prop("sea-coconut-palm", "Coconut palm",
      "A tall, slightly leaning coconut palm with a crown of long fronds and a cluster of nuts, about 14 m.",
      footing=(1.2, 1.2), icon="palmtree", props_menu=True)
def coconut_palm(m):
    pts = [(0.0, 0.0), (0.25, 3.5), (0.55, 7.0), (0.95, 10.5), (1.35, 13.2)]
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        m.beam("bark_plane", (x0, y0, 0), (x1, y1, 0), 0.5 - 0.02 * y0)
    top = (pts[-1][0], pts[-1][1], 0.0)
    m.ellipsoid("sea_tile_dark", top[0], top[1] - 0.2, 0.0, 0.5, 0.35, 0.5, seg=6, rings=3)
    for i in range(10):
        a = 2 * math.pi * i / 10
        mid = (top[0] + 2.3 * math.cos(a), top[1] + 0.9, 2.3 * math.sin(a))
        tip = (top[0] + 4.6 * math.cos(a), top[1] - 0.8 - (0.6 if i % 2 else 0.0), 4.6 * math.sin(a))
        m.beam("sea_coconut", (top[0], top[1], 0.0), mid, 0.3)
        m.beam("sea_coconut", mid, tip, 0.22)


@prop("sea-rain-tree", "Rain tree",
      "A great spreading shade tree with a short trunk and a broad flat crown, the tree of avenues, markets and village squares across the region, about 16 m high and 22 m across.",
      footing=(1.4, 1.4), centred=True, icon="tree-deciduous", props_menu=True)
def rain_tree(m):
    m.frustum("bark", 0, 0, 0.9, 0.6, 0.0, 4.5, seg=8)
    for a in range(5):
        t = 2 * math.pi * a / 5
        m.beam("bark", (0.0, 4.0, 0.0), (3.8 * math.cos(t), 8.2, 3.8 * math.sin(t)), 0.5)
    for cx, cz, r, h in ((0, 0, 6.5, 2.4), (6.0, 1.0, 5.0, 2.0), (-5.5, -2.0, 5.2, 2.0), (1.0, -6.0, 5.0, 2.0), (-1.0, 6.0, 5.0, 2.0)):
        m.ellipsoid("sea_rain_leaf", cx, 10.5, cz, r, h, r, seg=8, rings=4)




# =============================================================================
# Vehicles. Rolling stock is drawn from country_vehicles.py's bodies, buses too; the road vehicles from
# europe_vehicles.py's parts. Every vehicle registers in country_vehicles.VEHICLES under REGION.
# =============================================================================

STANDARD, METRE, CAPE = cv.STANDARD, cv.METRE, cv.CAPE
AC25, DC15, DC750 = cv.AC25, cv.DC15, cv.DC750
BUFFERS, COUPLER = cv.BUFFERS, cv.COUPLER
VEHICLE_COUNTRIES = {}   # vehicle id -> ISO countries it is tied to, where it is truly national

MATERIALS.update({
    "livery_brown": MATERIALS.get("livery_brown", (0.36, 0.22, 0.14, 0.2, 0.5)),
})


def national(vid, *countries):
    VEHICLE_COUNTRIES[vid] = list(countries)


# --- Rail -----------------------------------------------------------------------------------------

# Metre-gauge intercity: a diesel-electric with its air-conditioned coaches, as on the main lines of Thailand,
# Malaysia and Vietnam.
cv.hauled(REGION, "sea-intercity-loco", "Intercity diesel locomotive, South-East Asia",
          "A six-axle diesel-electric locomotive for the metre-gauge main lines, hauling long-distance coaches at up to 120 km/h.",
          "sea-intercity-coach", "Air-conditioned coach, South-East Asia", "A 22 m air-conditioned seat coach for the metre-gauge main lines, in white with a blue band.",
          cars=9, speed=120, gauge=METRE, power=[], electric=False, kind="intercity", L_loco=19.5, W=2.7, H=3.75, loco_nose=0.8, kw=2200,
          loco_mass=82.0, loco_axles=6, per_km=3.6,
          loco_liv=dict(body="paint_navy", band="paint_orange", front="paint_orange"),
          coach_liv=dict(body="paint_white", band="paint_navy", roof="paint_grey"),
          L_coach=22.0, coach_H=3.75, coach_seats=64, loco_dates=("1985", None), coach_dates=("1985", None))
cv.emu(REGION, "sea-intercity-emu", "Intercity electric unit, South-East Asia",
       "A six-car metre-gauge electric unit for 25 kV lines, with a raked nose, at 160 km/h.",
       cars=6, speed=160, gauge=METRE, power=[AC25], kind="intercity", L=22.0, W=2.7, H=3.75, ends=("slope", "slope"), nose=2.5, doors=1,
       door_w=1.0, liv=dict(body="paint_white", band="red_paint", front="red_paint"), seats=62, standing=0, boarding=3.0, available="2010")
cv.high_speed(REGION, "sea-high-speed", "High-speed trainset, South-East Asia, 8 cars",
              "An eight-car 350 km/h high-speed multiple unit at 25 kV on standard gauge, in white with a red band.",
              cars=8, speed=350, gauge=STANDARD, power=[AC25], W=3.3, H=4.05, nose=9.0, L_end=27.2, L_mid=25.0, seats_end=40, seats_mid=90,
              liv=dict(body="paint_white", band="red_paint", nose="paint_grey"), kwh_car=3.5, available="2023")
cv.emu(REGION, "sea-commuter-emu-krl", "Commuter electric unit, Indonesian type",
       "A stainless-steel 20 m commuter car with four doors a side, in eight-car trains on 1067 mm track at 1.5 kV DC.",
       cars=8, speed=100, gauge=CAPE, power=[DC15], L=20.0, W=2.95, H=3.9, doors=4, door_w=1.3,
       liv=dict(body="livery_stainless", band="red_paint", front="livery_charcoal"), seats=54, standing=110, available="2000")
national("sea-commuter-emu-krl", "ID", "PH")
cv.emu(REGION, "sea-commuter-emu-km", "Commuter electric unit, metre gauge",
       "A six-car 25 kV commuter unit for metre-gauge suburban lines, three doors a side, with raked ends.",
       cars=6, speed=140, gauge=METRE, power=[AC25], L=22.0, W=2.7, H=3.8, doors=3, door_w=1.3, ends=("slope", "slope"), nose=2.0,
       liv=dict(body="paint_white", band="paint_navy", front="paint_navy"), seats=68, standing=110, available="1995")
cv.emu(REGION, "sea-regional-dmu", "Regional diesel railcar, metre gauge",
       "A two-car diesel railcar with a cab at each end for branch lines, with a green and white livery.",
       cars=2, speed=100, gauge=METRE, power=[], diesel=True, L=20.0, W=2.7, H=3.75, doors=2, door_w=1.0,
       liv=dict(body="paint_white", band="livery_lime", front="livery_lime"), seats=56, standing=64, available="1990")
cv.metro(REGION, "sea-metro-car", "Metro car, South-East Asia",
         "One 22 m car of a six-car metro train on standard gauge, 750 V from a third rail, with four doors a side.",
         cars=6, speed=90, gauge=STANDARD, power=[DC750], L=22.0, W=3.0, H=3.7, doors=4,
         liv=dict(body="livery_stainless", band="livery_turquoise", front="paint_white"), seats=44, standing=206, available="1999")
cv.metro(REGION, "sea-light-rail-car", "Light rail vehicle, South-East Asia",
         "A 26 m articulated light rail vehicle under 750 V wires, coupled in trains of three, on an elevated or street-level line.",
         cars=3, speed=80, gauge=STANDARD, power=[DC750], third_rail=False, kind="light_rail", L=26.0, W=2.65, H=3.7, doors=4,
         liv=dict(body="paint_white", band="paint_orange", front="paint_orange"), seats=58, standing=190, empty=42.0, gross=60.0, axles=6,
         turn=25.0, grade=6.0, price=3_500_000, available="1984", sections=([0.0], [[9.0, 0.0], [0.0, -9.0]]))

# Freight: Co-Co diesels for the metre and 1067 mm main lines, a 25 kV electric for the standard-gauge line to
# Laos, a metre-gauge shunter; and the wagons of the region's trade: containers, rice and cement, fuel and palm oil,
# aggregate and sugar cane.
SEA_BLUE = dict(body="paint_navy", band="yellow_paint", front="yellow_paint")
cv.freight_loco(REGION, "sea-freight-diesel", "Main-line diesel locomotive, metre gauge",
                "A six-axle diesel-electric locomotive for metre-gauge freight, 100 km/h.",
                cv.box_loco(17.0, 2.7, 3.8, SEA_BLUE, METRE, COUPLER, trucks=(3, 3), electric=False, r=0.46),
                speed=100, gauge=METRE, power=[], electric=False, kw=2200, mass=78.0, axles=6, per_km=3.8, train=(20, "sea-container-flat"),
                available="1980", price=3_000_000, grade=3.0, turn=60.0)
cv.freight_loco(REGION, "sea-freight-diesel-1067", "Main-line diesel locomotive, 1067 mm",
                "A four-axle diesel-electric locomotive for 1067 mm freight, 90 km/h.",
                cv.box_loco(15.0, 2.6, 3.7, dict(body="livery_dark_green", band="yellow_paint", front="yellow_paint"), CAPE, COUPLER, electric=False, r=0.46),
                speed=90, gauge=CAPE, power=[], electric=False, kw=1700, mass=62.0, axles=4, per_km=3.2, available="1985", price=2_400_000,
                grade=3.0, turn=60.0, max_units=2)
cv.freight_loco(REGION, "sea-freight-electric", "Electric freight locomotive, 25 kV",
                "A six-axle 25 kV electric locomotive for the standard-gauge freight lines, 120 km/h.",
                cv.box_loco(21.0, 3.1, 4.2, dict(body="livery_orange", band="paint_white", front="livery_orange"), STANDARD, COUPLER, trucks=(3, 3), nose=0.8, r=0.52),
                speed=120, gauge=STANDARD, power=[AC25], kw=7200, mass=138.0, axles=6, per_km=18.0, available="2021", price=4_800_000,
                grade=2.5, turn=90.0)
cv.freight_loco(REGION, "sea-shunter", "Shunting locomotive, metre gauge",
                "A four-axle diesel shunter for yards, ports and mills on metre-gauge track.",
                cv.shunter(10.0, 2.6, 3.7, dict(body="livery_orange", front="paint_black", band="paint_grey"), METRE, COUPLER, r=0.45),
                speed=60, gauge=METRE, power=[], electric=False, kw=700, mass=48.0, axles=4, per_km=2.0, available="1975", acc=0.3,
                price=1_400_000, max_units=2, turn=40.0)
SEA_BOXES = [(6.06, 2.59, cv.BOXES[1]), (6.06, 2.59, cv.BOXES[5])]
cv.wagon(REGION, "sea-container-flat", "Container flat wagon, metre gauge", "A four-axle 15 m flat wagon on metre gauge carrying two 20 ft containers, 90 km/h.",
         cv.flat_wagon(14.4, 2.6, 1.0, METRE, COUPLER, SEA_BOXES, r=0.4, inset=2.2, spacing=1.6),
         speed=90, gauge=METRE, tare=14.0, payload=36.0, kind="container", m3=66.0, loading=20, available="1985", units=40, price=90_000, turn=60.0)
cv.wagon(REGION, "sea-covered-wagon", "Covered wagon, metre gauge", "A four-axle metre-gauge covered wagon with sliding doors, for rice, sugar, cement bags and general goods.",
         cv.covered_wagon(12.0, 2.65, 1.1, 3.5, METRE, COUPLER, dict(body="livery_brown", roof="paint_grey"), panels=3, inset=2.2, r=0.4, spacing=1.6),
         speed=80, gauge=METRE, tare=14.0, payload=26.0, kind="general", m3=70.0, loading=40, available="1960", units=40, price=75_000, turn=60.0)
cv.wagon(REGION, "sea-tank-wagon", "Tank wagon, metre gauge", "A four-axle 40 cubic metre tank wagon on metre gauge for fuel and palm oil.",
         cv.tank_wagon(11.0, 2.65, 1.0, 1.15, METRE, COUPLER, dict(body="paint_grey", band="livery_orange", dome="paint_black"), inset=2.2, r=0.4, spacing=1.6),
         speed=80, gauge=METRE, tare=14.0, payload=34.0, kind="liquid", m3=40.0, loading=60, available="1965", units=40, price=90_000, turn=60.0)
cv.wagon(REGION, "sea-hopper-wagon", "Hopper wagon, metre gauge", "A four-axle metre-gauge hopper wagon for cement, clinker and aggregate, emptied through doors underneath.",
         cv.hopper_wagon(10.0, 2.65, 1.0, 3.3, METRE, COUPLER, dict(body="paint_grey", rim="paint_black"), chutes=2, inset=2.1, r=0.4, spacing=1.6),
         speed=80, gauge=METRE, tare=14.0, payload=36.0, kind="bulk", m3=44.0, loading=20, available="1965", units=40, price=80_000, turn=60.0)
cv.wagon(REGION, "sea-open-wagon", "Open wagon, metre gauge", "A four-axle metre-gauge open wagon with high sides, for coal, ore and aggregate.",
         cv.open_wagon(11.0, 2.65, 1.0, 2.0, METRE, COUPLER, dict(body="livery_brown"), stakes=5, inset=2.2, r=0.4, spacing=1.6),
         speed=80, gauge=METRE, tare=13.0, payload=36.0, kind="bulk", m3=44.0, loading=25, available="1960", units=40, price=70_000, turn=60.0)
cv.wagon(REGION, "sea-sugarcane-wagon", "Sugar-cane wagon, metre gauge", "A four-axle metre-gauge flat wagon with tall cage sides, piled with cut cane for the mills of Thailand, the Philippines and Java.",
         cv.stanchion_wagon(10.5, 2.65, 1.0, 2.2, 9.6, METRE, COUPLER, dict(body="livery_maroon"), pairs=5, stacks=3, inset=2.1, r=0.4, spacing=1.6),
         speed=60, gauge=METRE, tare=11.0, payload=30.0, kind="timber", m3=60.0, loading=40, available="1950", units=40, price=65_000, turn=60.0)
# Livestock (#1365): a typical wagon, every figure an estimate. No size or weight of a cattle wagon of the region was found that could
# be read again; it is drawn on the covered wagon's frame, cattle at 0.45 t and 1.6 m2 a head.
cv.wagon(REGION, "sea-cattle-wagon", "Cattle wagon, metre gauge", "A four-axle metre-gauge wagon with slatted teak sides under a roof for 16 cattle, 7 tonnes, from the plains to the city's market.",
         cv.livestock_wagon(12.0, 2.65, 1.0, 3.5, METRE, COUPLER, dict(body="sea_teak", frame="livery_maroon", roof="paint_grey"), pens=4, end=0.65, inset=2.2, r=0.4, spacing=1.6),
         speed=80, gauge=METRE, tare=14.0, payload=7.2, kind="livestock", m3=62.0, loading=30, available="1950", units=40, price=80_000, turn=60.0)

# --- Trams ----------------------------------------------------------------------------------------
cv.tram(REGION, "sea-tram", "Low-floor tram, South-East Asia", "A 26 m three-section low-floor tram, air-conditioned, 750 V on standard gauge.",
        sections=[8.5, 9.0, 8.5], hung=(1,), speed=70, gauge=STANDARD, liv=dict(body="paint_white", lower="livery_turquoise", front="livery_turquoise"),
        seats=48, standing=122, available="2018")
cv.tram(REGION, "sea-heritage-tram", "Heritage tram, South-East Asia",
        "A 12 m wooden-bodied two-axle tram with open platforms, a trolley pole and wooden seats, as ran in Bangkok, Manila and Jakarta until the 1960s, on metre gauge.",
        sections=[12.0], speed=40, gauge=METRE, W=2.3, H=3.3, power=("600V DC",), liv=dict(body="livery_cream", lower="livery_maroon", front="livery_maroon"),
        seats=40, standing=30, doors_per_section=2, available="1905", discontinued="1969", step_free=False, wheelchair=0)
cv.tram(REGION, "sea-metre-tram", "Metre-gauge tram, South-East Asia", "A 20 m two-section low-floor tram for metre-gauge street track, 750 V.",
        sections=[10.0, 10.0], speed=60, gauge=METRE, W=2.4, liv=dict(body="paint_white", lower="paint_orange", front="paint_orange"),
        seats=36, standing=84, available="2015")

# --- Buses ----------------------------------------------------------------------------------------
cv.both_sides(REGION, "sea-city-bus", "City bus, South-East Asia",
              "An 11 m air-conditioned city bus with a unit on its roof, in white with an orange band.",
              liv=dict(body="paint_white", lower="paint_orange"), L=11.0, available="1990", seats=32, standing=48)
cv.both_sides(REGION, "sea-brt-bus", "BRT bus, South-East Asia",
              "An 18 m articulated bus for bus rapid transit, with high floors and wide doors for station platforms.",
              liv=dict(body="paint_white", lower="paint_teal"), L=18.0, articulated=True, available="2005", seats=45, standing=115)


def minibus_body(m, L, W, H, paint, roof, sides_open=False, bench=True):
    hl = L / 2
    m.taper(paint, W, W - 0.05, 0.4, 1.0, -hl, hl, -hl + 0.05, hl - 0.1)
    m.taper(paint, W - 0.05, W - 0.2, 1.0, H, -hl, hl - 1.1, -hl + 0.05, hl - 1.5)
    m.taper("glass", W - 0.02, W - 0.16, 1.15, H - 0.2, -hl + 0.2, hl - 1.2, -hl + 0.3, hl - 1.55)
    m.taper("glass", W - 0.2, W - 0.34, 1.0, H - 0.25, hl - 1.2, hl - 0.4, hl - 1.5, hl - 0.8)  # windscreen
    m.box(roof, -W / 2 + 0.2, W / 2 - 0.2, H, H + 0.08, -hl + 0.1, hl - 1.5)
    m.box("trim_white", -W / 2 + 0.2, -W / 2 + 0.4, 0.55, 0.7, hl - 0.03, hl + 0.01)
    m.box("trim_white", W / 2 - 0.4, W / 2 - 0.2, 0.55, 0.7, hl - 0.03, hl + 0.01)
    m.box("red_paint", -W / 2 + 0.1, -W / 2 + 0.35, 0.65, 0.8, -hl - 0.01, -hl + 0.03)
    m.box("red_paint", W / 2 - 0.35, W / 2 - 0.1, 0.65, 0.8, -hl - 0.01, -hl + 0.03)


def angkot(m):
    L, W, H = 4.3, 1.7, 2.0
    minibus_body(m, L, W, H, "sea_vehicle_sky", "paint_white")
    m.box("sea_vehicle_orange", -W / 2 - 0.005, W / 2 + 0.005, 0.75, 0.95, -L / 2 + 0.2, L / 2 - 0.2)  # route-colour band
    ev.wheels(m, W, (-L / 2 + 0.9, L / 2 - 0.9), 0.31, 0.2)


def songthaew(m):
    L, W = 5.2, 1.8
    hl = L / 2
    m.taper("sea_vehicle_orange", W, W, 0.45, 1.05, -hl, hl, -hl + 0.05, hl - 0.1)  # the pickup's body
    m.taper("sea_vehicle_orange", W - 0.04, W - 0.2, 1.05, 1.7, hl - 2.0, hl - 0.4, hl - 2.2, hl - 0.8)  # the cab
    m.taper("glass", W - 0.1, W - 0.26, 1.1, 1.64, hl - 1.95, hl - 0.45, hl - 2.15, hl - 0.85)
    for sx in (-1, 1):  # the two benches along the back, under a roof on posts
        m.box("sea_teak", sx * (W / 2 - 0.4) - 0.2, sx * (W / 2 - 0.4) + 0.2, 1.1, 1.18, -hl + 0.1, hl - 2.1)
        for z in (-hl + 0.15, -0.3, hl - 2.3):
            m.box("steel", sx * (W / 2 - 0.05) - 0.025, sx * (W / 2 - 0.05) + 0.025, 1.05, 2.25, z - 0.025, z + 0.025)
    m.box("sea_vehicle_orange", -W / 2 + 0.03, W / 2 - 0.03, 2.25, 2.33, -hl + 0.05, hl - 2.0)
    m.box("paint_white", -W / 2 + 0.1, W / 2 - 0.1, 2.33, 2.36, -hl + 0.1, hl - 2.2)
    ev.wheels(m, W, (-hl + 1.0, hl - 0.9), 0.34, 0.22)


def jeepney(m):
    L, W, H = 6.0, 2.0, 2.4
    hl = L / 2
    m.taper("sea_vehicle_sky", W, W, 0.45, 1.1, -hl, hl, -hl + 0.05, hl - 0.1)
    m.taper("sea_vehicle_sky", W - 0.05, W - 0.1, 1.1, H, -hl, hl - 1.2, -hl + 0.05, hl - 1.3)
    for sx in (-1, 1):  # open sides with a bar and a blind rolled above
        m.box("glass", sx * (W / 2 - 0.05) - 0.02, sx * (W / 2 - 0.05) + 0.02, 1.35, 2.0, -hl + 0.3, hl - 1.6)
        m.box("yellow_paint", sx * (W / 2 - 0.02) - 0.03, sx * (W / 2 - 0.02) + 0.03, 1.1, 1.3, -hl + 0.1, hl - 1.3)
    m.taper("glass", W - 0.2, W - 0.3, 1.2, H - 0.2, hl - 1.3, hl - 0.75, hl - 1.3, hl - 0.95)
    m.box("yellow_paint", -W / 2, W / 2, 0.9, 1.0, hl - 0.05, hl + 0.2)  # chrome-and-colour front bumper
    m.box("red_paint", -W / 2, W / 2, 1.9, 2.1, hl - 1.25, hl - 0.8)   # sun visor
    for i in range(5):  # the painted stripes and horses: bright strips along the sides
        m.box(("red_paint", "yellow_paint", "sea_vehicle_green", "yellow_paint", "red_paint")[i], -W / 2 - 0.004, W / 2 + 0.004, 0.6 + i * 0.0, 0.6 + 0.1, -hl + 0.2 + i * 1.1, -hl + 0.2 + i * 1.1 + 0.9)
    m.box("sea_tin", -W / 2 + 0.1, W / 2 - 0.1, H, H + 0.06, -hl + 0.1, hl - 1.3)
    m.box("paint_black", -0.4, 0.4, 0.5, 1.2, -hl - 0.03, -hl + 0.02)  # the rear opening
    ev.wheels(m, W, (-hl + 1.1, hl - 1.0), 0.34, 0.22)


def passenger(vid, name, desc, role, speed, build, *, seats, standing, doors, kw, empty, gross, price, available="1990", per_km=0.2,
              fuel="diesel", co2=530, nox=0.3, pm=8, noise=75, boarding=3.0, countries=None, life_y=14, mdbf=20_000, turn=7.0, step_free=False, side=None):
    cv.add(REGION, vid, name, desc, role, speed, build, mode="road", gauge=0, seats=seats, standing=standing, crew=1, doors=doors,
           boarding=boarding, step_free=step_free, max_units=1, acc=1.2, brake=1.4, emergency=5.0, power_kw=kw, empty=empty, gross=gross,
           axles=2, turn=turn, grade=18.0, primary=fuel, per_km=per_km, range_km=600, co2=co2, nox=nox, pm=pm, noise=noise, price=price,
           life_y=life_y, life_km=700_000, residual=3, maint_km=0.2, maint_y=2_000, growth=5, mdbf=mdbf, age_share=0.4, available=available,
           side=side)
    if countries:
        national(vid, *countries)


passenger("sea-angkot", "Shared minibus, South-East Asia", "A 4.3 m shared minibus with a sliding door and benches along both sides, running its route for a fare, the angkot, bemo and songthaew-van of the region.",
          "bus", 70, angkot, seats=12, standing=2, doors=1, kw=70, empty=1.4, gross=2.2, price=16_000, per_km=0.1, fuel="petrol", co2=230, nox=0.1, pm=2,
          noise=72, available="1975", turn=5.0, countries=["ID", "TH", "KH", "LA", "TL"])
passenger("sea-songthaew", "Songthaew", "A pickup with two benches in the back under a roof and a step behind, the shared taxi of Thai and Lao towns.",
          "bus", 70, songthaew, seats=14, standing=2, doors=1, kw=80, empty=1.8, gross=2.8, price=22_000, per_km=0.11, co2=290, nox=0.15, pm=3,
          noise=74, available="1960", turn=5.5, countries=["TH", "LA", "KH", "MM"])
passenger("sea-jeepney", "Jeepney", "A long open-sided jeep with benches along both sides, a rear opening and a painted body, the shared bus of the Philippines.",
          "bus", 70, jeepney, seats=16, standing=2, doors=1, kw=75, empty=2.0, gross=3.0, price=20_000, per_km=0.12, co2=320, nox=0.2, pm=4,
          noise=76, available="1950", turn=6.0, countries=["PH"])


def long_coach(m):
    cv.bus(m, 12.5, dict(body="paint_white", lower="paint_navy"), side=-1, double=True, n_doors=1)


cv.add(REGION, "sea-coach", "Double-deck coach, South-East Asia", "A 12.5 m two-deck intercity coach with reclining seats and a luggage hold, for the long road routes between cities.",
       "coach", 100, long_coach, mode="road", gauge=0, seats=40, standing=0, wheelchair=0, crew=2, doors=1, boarding=4.0, step_free=False, max_units=1,
       acc=1.0, brake=1.2, emergency=5.0, power_kw=330, empty=16.5, gross=26.0, axles=3, turn=12.0, grade=15.0, primary="diesel", per_km=0.34,
       range_km=1500, co2=900, nox=0.5, pm=10, noise=76, price=320_000, life_y=15, life_km=1_500_000, residual=5, maint_km=0.2, maint_y=4_000,
       growth=5, mdbf=40_000, age_share=0.4, available="1995", side="right")


# --- Road vehicles: cars, taxis, two- and three-wheelers, vans, lorries and services -------------------

def road(vid, name, desc, role, speed, build, *, seats, standing=0, crew=1, cargo_t=0.0, cargo_m3=0.0, cargo_kind="", doors=2, boarding=5.0,
         kw, empty, gross, axles=2, turn=5.5, grade=30.0, fuel="petrol", per_km=0.06, range_km=700, co2=139, nox=0.05, pm=1, noise=72,
         price=15_000, life_y=12, life_km=200_000, maint_km=0.05, maint_y=450, mdbf=60_000, available="1990", acc=2.5, brake=3.0,
         emergency=8.5, loading=0.0, countries=None, wheelchair=0, residual=5, growth=6, age_share=0.5):
    cv.add(REGION, vid, name, desc, role, speed, build, mode="road", gauge=0, seats=seats, standing=standing, crew=crew, doors=doors,
           boarding=boarding, wheelchair=wheelchair, step_free=False, max_units=1, acc=acc, brake=brake, emergency=emergency, power_kw=kw,
           empty=empty, gross=gross, axles=axles, turn=turn, grade=grade, primary=fuel, per_km=per_km, range_km=range_km, co2=co2, nox=nox,
           pm=pm, noise=noise, price=price, life_y=life_y, life_km=life_km, residual=residual, maint_km=maint_km, maint_y=maint_y,
           growth=growth, mdbf=mdbf, age_share=age_share, available=available, cargo_t=cargo_t, cargo_m3=cargo_m3, cargo_kind=cargo_kind,
           loading=loading)
    if countries:
        national(vid, *countries)


def car_city(m):
    ev.car(m, 3.6, 1.6, 1.5, "sea_vehicle_sky", "hatch")


def car_hatch(m):
    ev.car(m, 4.0, 1.7, 1.5, "red_paint", "hatch")


def car_saloon(m):
    ev.car(m, 4.5, 1.75, 1.45, "paint_white", "saloon")


def car_suv(m):
    ev.car(m, 4.3, 1.8, 1.68, "paint_grey", "estate")
    m.box("paint_black", -0.9, 0.9, 0.25, 0.45, -2.0, 2.0)  # lower cladding
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.7 - 0.02, sx * 0.7 + 0.02, 1.68, 1.74, -1.2, 0.9)  # roof rails


def car_mpv(m):
    ev.car(m, 4.4, 1.7, 1.7, "paint_silver", "estate")


def car_taxi(m):
    ev.car(m, 4.5, 1.75, 1.45, "sea_vehicle_pink", "saloon", roof="sea_vehicle_sky")
    m.box("paint_black", -0.3, 0.3, 1.45, 1.62, -0.4, -0.1)
    m.box("yellow_paint", -0.25, 0.25, 1.5, 1.58, -0.38, -0.12)


def car_police(m):
    ev.car(m, 4.5, 1.75, 1.5, "paint_white", "saloon")
    for sx in (-1, 1):
        m.box("blue_paint", sx * 0.875 - 0.02, sx * 0.875 + 0.02, 0.5, 0.75, -2.0, 2.0)
    m.box("blue_paint", -0.6, 0.0, 1.5, 1.62, -0.15, 0.15)
    m.box("red_paint", 0.0, 0.6, 1.5, 1.62, -0.15, 0.15)


def pickup(m):
    L, W = 5.3, 1.85
    hl = L / 2
    paint = "paint_white"
    m.taper(paint, W, W, 0.4, 0.98, -hl, hl, -hl + 0.05, hl - 0.15)
    m.taper("glass", W - 0.1, W - 0.28, 0.98, 1.72, -0.5, 1.15, -0.25, 0.65)
    m.taper(paint, W - 0.28, W - 0.32, 1.72, 1.78, -0.25, 0.65, -0.2, 0.6)
    for sx in (-1, 1):  # the open bed: sides and a tailgate
        m.box(paint, sx * (W / 2 - 0.03) - 0.03, sx * (W / 2 - 0.03) + 0.03, 0.98, 1.4, -hl, -0.6)
    m.box(paint, -W / 2, W / 2, 0.98, 1.38, -hl, -hl + 0.06)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.97, 1.0, -hl + 0.06, -0.6)
    m.box("trim_white", -W / 2 + 0.1, -W / 2 + 0.35, 0.6, 0.74, hl - 0.03, hl + 0.01)
    m.box("trim_white", W / 2 - 0.35, W / 2 - 0.1, 0.6, 0.74, hl - 0.03, hl + 0.01)
    m.box("red_paint", -W / 2 + 0.05, -W / 2 + 0.3, 0.8, 0.95, -hl - 0.01, -hl + 0.04)
    m.box("red_paint", W / 2 - 0.3, W / 2 - 0.05, 0.8, 0.95, -hl - 0.01, -hl + 0.04)
    ev.wheels(m, W, (-hl + 1.0, hl - 1.0), 0.37, 0.23)


def motorbike(m):
    r = 0.28
    for z in (-0.6, 0.62):
        ev.spin_wheel(m, "tyre", 0, r, z, r, 0.1, seg=12)
    m.taper("red_paint", 0.3, 0.26, 0.4, 0.75, -0.35, 0.3, -0.3, 0.25)  # the step-through body
    m.box("paint_black", -0.13, 0.13, 0.78, 0.86, -0.6, 0.0)  # seat
    m.box("paint_black", -0.1, 0.1, 0.4, 0.75, 0.0, 0.4)  # the engine under the leg shield
    m.taper("red_paint", 0.34, 0.26, 0.5, 1.0, 0.4, 0.5, 0.45, 0.55)  # leg shield
    m.beam("steel", (0, r, 0.62), (0, 1.0, 0.5), 0.05)
    m.beam("paint_black", (-0.34, 1.02, 0.5), (0.34, 1.02, 0.5), 0.03)
    m.box("paint_silver", -0.1, 0.1, 0.9, 1.05, 0.52, 0.6)  # headlamp
    m.box("steel", -0.14, 0.14, 0.82, 0.86, -0.85, -0.55)  # rear rack
    m.box("paint_black", -0.25, 0.25, 0.86, 1.1, -0.95, -0.6)  # delivery box


def scooter(m):
    r = 0.25
    for z in (-0.6, 0.62):
        ev.spin_wheel(m, "tyre", 0, r, z, r, 0.11, seg=12)
    m.taper("sea_vehicle_sky", 0.34, 0.3, 0.3, 0.85, -0.75, -0.1, -0.7, -0.15)  # rear cowl
    m.box("paint_black", -0.13, 0.13, 0.85, 0.93, -0.65, 0.0)
    m.box("sea_vehicle_sky", -0.15, 0.15, 0.27, 0.35, -0.1, 0.45)  # floor board
    m.taper("sea_vehicle_sky", 0.36, 0.28, 0.35, 1.05, 0.4, 0.55, 0.45, 0.58)  # leg shield
    m.beam("steel", (0, r, 0.62), (0, 1.0, 0.55), 0.05)
    m.beam("paint_black", (-0.36, 1.05, 0.55), (0.36, 1.05, 0.55), 0.03)
    m.box("paint_silver", -0.1, 0.1, 0.95, 1.08, 0.55, 0.62)


def tuk_tuk(m):
    W = 1.4
    m.taper("sea_vehicle_green", W, W - 0.1, 0.28, 0.65, -1.45, 1.0, -1.4, 0.95)
    m.taper("sea_vehicle_green", 0.7, 0.5, 0.65, 1.2, 0.55, 1.35, 0.65, 1.3)
    m.beam("steel", (0, 0.28, 1.3), (0, 1.15, 0.85), 0.05)
    m.beam("paint_black", (-0.36, 1.18, 0.85), (0.36, 1.18, 0.85), 0.03)
    ev.spin_wheel(m, "tyre", 0, 0.28, 1.3, 0.28, 0.13, seg=10)
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.62, 0.28, -0.85, 0.28, 0.13, seg=10)
    m.box("paint_black", -0.55, 0.55, 0.65, 0.88, -1.35, -0.2)  # passenger bench
    m.box("paint_black", -0.55, 0.55, 0.88, 1.35, -1.4, -1.3)
    m.box("paint_black", -0.2, 0.2, 0.65, 0.88, 0.45, 0.85)  # driver's seat
    for sx in (-0.62, 0.62):
        for z in (-1.4, 0.35):
            m.cbox("steel", sx, z, 0.05, 0.05, 0.65, 1.78)
    m.box("yellow_paint", -0.72, 0.72, 1.76, 1.84, -1.55, 0.5)  # the canopy
    m.box("sea_vehicle_green", -0.72, 0.72, 1.7, 1.76, -1.55, 0.5)
    m.box("light_warm", -0.1, 0.1, 0.9, 1.05, 1.34, 1.38)


def bajaj(m):
    W = 1.3
    m.taper("sea_vehicle_orange", W, W - 0.05, 0.3, 0.75, -1.4, 0.7, -1.35, 0.65)
    m.taper("glass", W - 0.1, W - 0.3, 0.75, 1.55, -1.2, 0.55, -1.05, 0.4)
    m.taper("sea_vehicle_orange", W - 0.3, W - 0.32, 1.55, 1.62, -1.05, 0.4, -1.0, 0.35)
    m.taper("sea_vehicle_orange", 0.6, 0.5, 0.45, 1.1, 0.6, 1.35, 0.65, 1.3)
    ev.spin_wheel(m, "tyre", 0, 0.25, 1.25, 0.25, 0.12, seg=10)
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.58, 0.25, -0.8, 0.25, 0.12, seg=10)
    m.box("light_warm", -0.1, 0.1, 0.9, 1.0, 1.34, 1.38)
    m.box("paint_black", -0.55, 0.55, 0.45, 0.58, -1.2, 0.2)


def sidecar_trike(m):
    motorbike(m)
    ev.spin_wheel(m, "tyre", -1.05, 0.28, -0.1, 0.28, 0.1, seg=12)  # the sidecar's wheel, on the right
    m.taper("sea_vehicle_orange", 0.8, 0.7, 0.4, 0.95, -1.0, 0.8, -0.95, 0.7, cx=-1.0)
    m.taper("glass", 0.7, 0.6, 0.95, 1.55, -0.7, 0.5, -0.5, 0.3, cx=-1.0)
    m.box("sea_vehicle_orange", -1.42, -0.58, 1.55, 1.62, -0.75, 0.55)
    m.beam("steel", (-0.15, 0.55, 0.1), (-0.6, 0.55, 0.1), 0.04)
    m.beam("steel", (-0.15, 0.55, -0.4), (-0.6, 0.55, -0.4), 0.04)


def cyclo(m):
    r = 0.34
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.52, r, 0.55, r, 0.05, seg=12)
    ev.spin_wheel(m, "tyre", 0, r, -1.0, r, 0.05, seg=12)
    m.box("sea_vehicle_green", -0.45, 0.45, 0.5, 0.58, -0.1, 1.15)  # the passenger seat, in front
    m.box("sea_vehicle_green", -0.45, 0.45, 0.58, 1.0, 1.1, 1.18)
    m.taper("sea_vehicle_orange", 0.9, 0.4, 0.9, 1.55, 0.05, 1.2, 0.05, 0.9)  # folding hood
    m.beam("steel", (0, r, -1.0), (0, 0.95, -0.55), 0.04)
    m.beam("steel", (0, 0.95, -0.55), (0, 0.5, 0.0), 0.04)
    m.box("paint_black", -0.1, 0.1, 0.95, 1.0, -0.8, -0.4)  # the rider's saddle behind
    m.beam("paint_black", (-0.35, 1.05, -0.5), (0.35, 1.05, -0.5), 0.03)


def van_body(m, L, W, H, paint, belt=0.4, bonnet=0.9, wheel=0.3):
    hl = L / 2
    m.taper(paint, W, W - 0.06, belt, H, -hl, hl - bonnet, -hl + 0.03, hl - bonnet - 0.4)
    m.taper(paint, W, W - 0.08, belt, belt + 0.55, hl - bonnet, hl, hl - bonnet, hl - 0.1)
    m.taper("glass", W - 0.1, W - 0.2, belt + 0.55, H - 0.25, hl - bonnet - 0.1, hl - bonnet + 0.5, hl - bonnet - 0.4, hl - bonnet + 0.1)
    m.box("trim_white", -W / 2 + 0.1, -W / 2 + 0.3, 0.5, 0.62, hl - 0.03, hl + 0.01)
    m.box("trim_white", W / 2 - 0.3, W / 2 - 0.1, 0.5, 0.62, hl - 0.03, hl + 0.01)
    m.box("red_paint", -W / 2 + 0.05, -W / 2 + 0.25, 0.55, 0.7, -hl - 0.01, -hl + 0.03)
    m.box("red_paint", W / 2 - 0.25, W / 2 - 0.05, 0.55, 0.7, -hl - 0.01, -hl + 0.03)
    ev.wheels(m, W, (-hl + 0.9, hl - 0.8), wheel, 0.2)


def panel_van(m):
    van_body(m, 4.8, 1.7, 2.0, "paint_white", wheel=0.31)


def light_van(m):
    van_body(m, 3.4, 1.4, 1.9, "paint_silver", belt=0.38, bonnet=0.5, wheel=0.26)


def truck_cab(m, W, z0, z1, H, paint, low=0.55):
    ev.cab(m, W, z0, z1, H, paint, low=low)


def box_lorry(m):
    L, W = 6.5, 2.2
    hl = L / 2
    truck_cab(m, W, hl - 1.9, hl, 2.4, "paint_white", low=0.5)
    m.box("paint_grey", -0.5, 0.5, 0.5, 0.85, -hl + 0.2, hl - 1.9)
    m.box("sea_vehicle_sky", -W / 2, W / 2, 0.9, 3.1, -hl, hl - 2.0)
    m.box("paint_white", -W / 2 + 0.03, W / 2 - 0.03, 3.1, 3.14, -hl, hl - 2.0)
    ev.wheels(m, W, (-hl + 1.2, hl - 1.1), 0.42, 0.26)


def flatbed(m):
    L, W = 7.5, 2.4
    hl = L / 2
    truck_cab(m, W, hl - 2.1, hl, 2.8, "livery_dark_green", low=0.5)
    m.box("paint_grey", -0.55, 0.55, 0.55, 0.9, -hl + 0.2, hl - 2.1)
    m.box("sea_teak", -W / 2, W / 2, 0.95, 1.1, -hl, hl - 2.2)  # the timber deck
    for sx in (-1, 1):
        m.box("paint_grey", sx * (W / 2 - 0.03) - 0.03, sx * (W / 2 - 0.03) + 0.03, 1.1, 1.6, -hl, hl - 2.2)
    cv.goods_on_deck(m, [[("paint_white", -0.9, 0.9, 1.1, 2.0, z - 0.4, z + 0.4)] for z in (0.6, -0.8, -2.2)]  # sacks of rice, strapped (#944)
                     + [[("paint_white", -0.9, 0.9, 2.0, 2.2, -2.6, 1.0)]])
    m.box("sea_vehicle_orange", -W / 2, W / 2, 0.6, 0.8, hl - 2.15, hl - 2.05)
    ev.wheels(m, W, (-hl + 1.4, -hl + 2.7, hl - 1.2), 0.46, 0.28)


def cattle_lorry(m):
    """The region's ten-wheeled lorry with a tall teak cage open to the sky, a rack for fodder over its cab."""
    L, W = 10.5, 2.45
    hl = L / 2

    def racked(c, w, z0, z1, h):
        truck_cab(c, w, z0, z1, h, "sea_vehicle_sky", low=0.5)
        c.box("sea_vehicle_orange", -w / 2 + 0.05, w / 2 - 0.05, h, h + 0.1, z0, z1 - 0.3)
        for sx in (-1, 1):
            c.box("sea_vehicle_orange", *sorted((sx * (w / 2 - 0.05), sx * (w / 2 - 0.11))), h + 0.1, h + 0.4, z0, z1 - 0.3)

    ev.livestock_rigid(L=L, W=W, H=3.3, liv=dict(body="sea_teak", frame="livery_maroon", ramp="sea_teak"), pens=3, floor=1.1, cab_length=2.15, cab_height=2.75,
                       axles=(-hl + 1.7, -hl + 3.0, hl - 1.3), wheel=0.48, tyre=0.28, cab_build=racked, roof=False)(m)


def container_artic(m):
    L, W = 16.5, 2.5
    hl = L / 2
    tractor, trailer = ev.semi_trailer(m, hl)
    ev.cab(tractor, W, hl - 2.3, hl, 3.4, "sea_vehicle_orange")
    tractor.taper("sea_vehicle_orange", W - 0.2, W - 0.4, 3.4, 3.65, hl - 2.3, hl - 0.6, hl - 2.2, hl - 0.9)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    trailer.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 1.2, 1.4, -hl, hl - 3.0)
    node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
    node.box("blue_paint", -W / 2, W / 2, 1.4, 4.0, -hl + 0.3, -hl + 12.5)  # a 40 ft container
    for k in range(10):
        node.box("paint_navy", -W / 2 - 0.02, W / 2 + 0.02, 1.4, 4.0, -hl + 0.5 + k * 1.2, -hl + 0.6 + k * 1.2)
    ev.wheels(tractor, W, ev.TRACTOR_AXLES(hl), 0.5, 0.3)
    ev.wheels(trailer, W, ev.TRAILER_AXLES(hl), 0.5, 0.3)


def tanker(m):
    L, W = 9.5, 2.5
    hl = L / 2
    truck_cab(m, W, hl - 2.1, hl, 3.0, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.1)
    yc, r = 2.1, 1.1
    m.tube("sea_vehicle_orange", (0, yc, -hl + 0.45), (0, yc, hl - 2.5), r, r, seg=12)
    m.tube("paint_silver", (0, yc, -hl + 0.45), (0, yc, -hl + 0.1), r, r * 0.75, seg=12)
    m.tube("paint_silver", (0, yc, hl - 2.5), (0, yc, hl - 2.2), r, r * 0.75, seg=12)
    for z in (-2.4, -0.2, 1.8):
        m.box("paint_grey", -0.3, 0.3, yc + r, yc + r + 0.2, z - 0.3, z + 0.3)
    ev.wheels(m, W, (-hl + 1.8, -hl + 3.1, hl - 1.3), 0.5, 0.3)


def refuse(m):
    L, W = 8.0, 2.45
    hl = L / 2
    truck_cab(m, W, hl - 2.1, hl, 3.0, "sea_vehicle_green")
    m.taper("sea_vehicle_orange", W, W - 0.3, 0.9, 3.5, -hl + 1.3, hl - 2.2, -hl + 1.4, hl - 2.4)
    m.taper("paint_grey", W, W - 0.2, 0.6, 3.2, -hl, -hl + 1.4, -hl + 0.3, -hl + 1.4)
    ev.wheels(m, W, (-hl + 1.6, hl - 1.3), 0.46, 0.28)


def tow_truck(m):
    L, W = 7.0, 2.3
    hl = L / 2
    truck_cab(m, W, hl - 2.0, hl, 2.7, "yellow_paint", low=0.5)
    m.box("paint_grey", -0.55, 0.55, 0.55, 0.9, -hl + 0.2, hl - 2.0)
    m.taper("paint_grey", W - 0.3, W - 0.3, 0.95, 1.2, -hl, hl - 2.1, -hl + 0.05, hl - 2.1)  # the tilting bed, laid flat
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 1.2, 1.26, -hl + 0.1, hl - 2.2)
    m.beam("steel", (0, 1.3, hl - 2.2), (0, 3.0, hl - 2.5), 0.12)  # the winch mast
    m.box("sea_vehicle_orange", -0.4, 0.4, 3.0, 3.1, hl - 2.8, hl - 2.4)
    m.box("sea_vehicle_orange", -0.5, 0.5, 2.7, 2.8, hl - 1.9, hl - 1.6)  # roof light bar
    ev.wheels(m, W, (-hl + 1.3, hl - 1.1), 0.44, 0.27)


def fire_engine(m):
    L, W = 8.0, 2.45
    hl = L / 2
    truck_cab(m, W, hl - 2.6, hl, 3.0, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.7, 3.0, -hl, hl - 2.7)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.9, 2.7, -hl + 0.3, hl - 3.0)
    for x in (-0.45, 0.45):
        m.box("aluminium", x - 0.05, x + 0.05, 3.05, 3.15, -hl - 0.1, hl - 0.6)
    for z in range(8):
        zz = -hl + z * 0.75
        m.box("aluminium", -0.45, 0.45, 3.05, 3.12, zz - 0.03, zz + 0.03)
    m.box("blue_paint", -0.8, 0.8, 3.0, 3.12, hl - 0.9, hl - 0.6)
    ev.wheels(m, W, (-hl + 1.9, hl - 1.4), 0.5, 0.3)


def ambulance(m):
    L, W = 5.6, 2.0
    hl = L / 2
    van_body(m, L, W, 2.5, "paint_white", belt=0.45, bonnet=1.0, wheel=0.36)
    for sx in (-1, 1):
        m.box("sea_vehicle_green", sx * (W / 2) - 0.02, sx * (W / 2) + 0.02, 0.9, 1.2, -hl + 0.2, hl - 1.1)
        m.box("red_paint", sx * (W / 2) - 0.02, sx * (W / 2) + 0.02, 1.4, 1.9, -0.6, 0.4)
    m.box("blue_paint", -0.8, 0.8, 2.5, 2.6, hl - 2.4, hl - 2.1)


def hand_tractor(m):
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.5, 0.38, 0.4, 0.38, 0.14, seg=12)
    m.box("sea_vehicle_green", -0.3, 0.3, 0.35, 0.95, -0.1, 0.9)  # the engine
    m.box("paint_black", -0.1, 0.1, 0.95, 1.05, 0.0, 0.6)
    m.beam("paint_black", (0, 0.7, -0.1), (0, 1.15, -0.9), 0.05)  # handlebars
    m.beam("paint_black", (-0.4, 1.15, -0.95), (0.4, 1.15, -0.95), 0.04)
    m.beam("steel", (0, 0.4, 0.9), (0, 0.4, 1.7), 0.06)  # the hitch
    m.box("sea_teak", -0.65, 0.65, 0.5, 0.58, 1.6, 3.4)  # the trailer, with a bench and a canopy
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.62, 0.3, 2.9, 0.3, 0.12, seg=10)
        m.box("sea_teak", sx * 0.62 - 0.02, sx * 0.62 + 0.02, 0.58, 0.95, 1.6, 3.4)
    m.box("sea_teak", -0.6, 0.6, 0.58, 0.95, 3.38, 3.42)
    m.box("sea_tin", -0.8, 0.8, 2.05, 2.1, 1.7, 3.4)
    for sx in (-0.7, 0.7):
        for z in (1.8, 3.3):
            m.cbox("steel", sx, z, 0.05, 0.05, 0.58, 2.05)
    recentre(m)


road("sea-city-car", "City car", "A small 3.6 m city car, the cheap national-car type of Malaysia and Indonesia.", "car", 140, car_city, seats=4,
     kw=50, empty=0.85, gross=1.25, per_km=0.05, co2=115, price=9_500, available="1985", cargo_m3=0.2, turn=4.8)
road("sea-hatchback", "Hatchback", "A 4.0 m five-door hatchback, one of the commonest cars of the region.", "car", 170, car_hatch, seats=5,
     kw=66, empty=1.0, gross=1.5, per_km=0.058, co2=135, price=13_000, available="1995", cargo_m3=0.3, turn=5.0, doors=4)
road("sea-saloon", "Saloon car", "A 4.5 m four-door saloon with a boot, the car of taxi ranks and the middle class.", "car", 190, car_saloon, seats=5,
     kw=100, empty=1.2, gross=1.8, per_km=0.07, co2=165, price=19_000, available="1990", cargo_m3=0.45, turn=5.4, doors=4)
road("sea-suv", "Compact SUV", "A 4.3 m raised compact SUV with roof rails and plastic cladding, popular with growing city households.", "car", 190, car_suv,
     seats=5, kw=105, empty=1.3, gross=1.9, per_km=0.075, co2=175, price=24_000, available="2010", cargo_m3=0.5, turn=5.4, doors=4)
road("sea-pickup", "Pickup truck", "A 5.3 m double-cab pickup with an open bed, a farm and family vehicle from Thailand to the Philippines.", "van", 170, pickup,
     seats=5, cargo_t=1.0, cargo_m3=1.3, cargo_kind="general", fuel="diesel", kw=110, empty=1.9, gross=3.0, per_km=0.095, co2=250, nox=0.12, pm=3,
     price=26_000, available="1985", turn=6.0, doors=4, loading=10, maint_km=0.07, maint_y=600, mdbf=70_000)
road("sea-mpv", "People carrier", "A 4.4 m low-cost seven-seat people carrier, the family car and shared-ride workhorse of Indonesia.", "car", 160, car_mpv,
     seats=7, kw=78, empty=1.1, gross=1.9, per_km=0.07, co2=160, price=15_500, available="2003", cargo_m3=0.55, turn=5.2, doors=4)
road("sea-taxi", "Taxi", "A saloon in a two-tone taxi livery with a roof sign, for the ranks and the hails of the city.", "taxi", 160, car_taxi, seats=4,
     kw=90, empty=1.15, gross=1.75, per_km=0.065, co2=150, price=18_000, available="1960", cargo_m3=0.4, turn=5.4, doors=4, life_km=500_000, life_y=8)
road("sea-tuk-tuk", "Tuk-tuk", "A three-wheeled open taxi with a canopy and a bench for three, the little taxi of Bangkok and Phnom Penh.", "taxi", 60, tuk_tuk,
     seats=3, kw=7, empty=0.35, gross=0.65, per_km=0.035, co2=88, nox=0.1, pm=3, noise=84, price=4_500, available="1960", turn=3.2, doors=1, countries=["TH", "KH", "LA"],
     boarding=6.0, life_y=10, life_km=250_000, grade=15.0)
road("sea-bajaj", "Three-wheeler taxi", "A small closed three-wheeler with a front wheel and a bench for two, in orange, as in the lanes of Jakarta.", "taxi", 60, bajaj,
     seats=2, kw=6, empty=0.4, gross=0.65, per_km=0.03, co2=78, nox=0.12, pm=3, noise=82, price=4_000, available="1960", turn=3.2, doors=1, countries=["ID", "TL"],
     boarding=6.0, grade=12.0, life_y=10, life_km=250_000)
road("sea-sidecar-trike", "Sidecar tricycle", "A motorcycle with a roofed sidecar for four, the tricycle taxi of Filipino towns.", "taxi", 60, sidecar_trike,
     seats=4, kw=7, empty=0.3, gross=0.65, per_km=0.032, co2=82, nox=0.1, pm=3, noise=84, price=3_500, available="1950", turn=3.4, doors=1, countries=["PH"],
     boarding=6.0, grade=12.0, life_y=10, life_km=250_000)
road("sea-cyclo", "Cyclo", "A pedal trishaw with the passenger seat in front under a folding hood and the rider behind, still carrying people through the old quarters of Vietnam and Cambodia.", "taxi", 15, cyclo,
     seats=1, kw=0.0, empty=0.06, gross=0.2, fuel="none", per_km=0.0, range_km=0, co2=0, nox=0, pm=0, noise=45, price=450, available="1930", turn=4.0, doors=1,
     countries=["VN", "KH", "LA"], boarding=6.0, grade=6.0, life_y=15, life_km=60_000, acc=0.4, brake=1.2, emergency=3.0, maint_km=0.01, maint_y=40)
road("sea-motorbike", "Underbone motorbike", "A 110 cc step-through motorbike with a rear rack, the vehicle of most households of the region.", "motorcycle", 90, motorbike,
     seats=2, kw=6, empty=0.1, gross=0.28, per_km=0.022, co2=52, nox=0.08, pm=2, noise=76, price=1_400, available="1960", turn=2.8, doors=1, acc=2.5, brake=3.0,
     emergency=7.5, life_y=10, life_km=100_000, boarding=3.0, grade=25.0, maint_km=0.03, maint_y=120)
road("sea-scooter", "Scooter", "A 125 cc automatic scooter with a floor board and a leg shield, favoured in the cities.", "motorcycle", 100, scooter,
     seats=2, kw=8, empty=0.11, gross=0.3, per_km=0.026, co2=60, nox=0.07, pm=2, noise=74, price=1_900, available="1985", turn=2.8, doors=1, acc=2.8, brake=3.0,
     emergency=7.5, life_y=10, life_km=100_000, boarding=3.0, grade=25.0, maint_km=0.03, maint_y=140)
road("sea-panel-van", "Panel van", "A 4.8 m delivery van with a high roof for parcels and market goods.", "van", 130, panel_van, seats=2, cargo_t=1.0, cargo_m3=7.0,
     cargo_kind="parcels", fuel="diesel", kw=80, empty=1.7, gross=2.8, per_km=0.085, co2=225, nox=0.12, pm=3, price=22_000, available="1985", turn=5.8, loading=15,
     maint_km=0.06, maint_y=600)
road("sea-light-van", "Light van", "A 3.4 m small van-truck, the kind that carries goods to market stalls and shops down every narrow street.", "van", 100, light_van, seats=2,
     cargo_t=0.6, cargo_m3=3.2, cargo_kind="parcels", kw=40, empty=0.8, gross=1.4, per_km=0.06, co2=140, price=10_500, available="1980", turn=4.6, loading=10)
road("sea-box-lorry", "Box lorry", "A 6.5 m two-axle box lorry for deliveries, 8 tonnes.", "lorry", 90, box_lorry, seats=2, cargo_t=4.0, cargo_m3=24.0, cargo_kind="general",
     fuel="diesel", kw=130, empty=3.6, gross=8.0, per_km=0.16, co2=420, nox=0.3, pm=6, noise=78, price=45_000, available="1980", turn=8.0, loading=25,
     maint_km=0.09, maint_y=1_500)
road("sea-flatbed", "Flatbed lorry", "A three-axle flatbed lorry with a timber deck and side rails, hauling sacks, bricks and timber, 15 tonnes.", "lorry", 80, flatbed,
     seats=2, cargo_t=9.0, cargo_m3=30.0, cargo_kind="general", fuel="diesel", kw=190, empty=6.5, gross=15.5, axles=3, per_km=0.22, co2=580, nox=0.35, pm=8,
     noise=79, price=70_000, available="1975", turn=9.5, loading=30, maint_km=0.1, maint_y=2_000)
# Livestock (#1365), role "other" so that ordinary goods never ride in it: a typical one, every figure an estimate, cattle at 0.4 t.
road("sea-cattle-lorry", "Cattle lorry", "A three-axle lorry with a tall teak cage open to the sky for 14 cattle, 6 tonnes, a fodder rack over its cab and a ramp at its back.", "other", 80,
     cattle_lorry, seats=2, cargo_t=5.6, cargo_m3=40.0, cargo_kind="livestock", fuel="diesel", kw=180, empty=8.5, gross=15.5, axles=3, per_km=0.24, co2=635, nox=0.4,
     pm=9, noise=80, price=65_000, available="1975", turn=10.0, loading=20, maint_km=0.11, maint_y=2_000, acc=1.2, brake=2.0, emergency=6.0)
road("sea-container-artic", "Container lorry", "A tractor unit with a 40 ft container trailer at 16.5 m, the workhorse of every port road.", "lorry", 80, container_artic,
     seats=1, cargo_t=26.0, cargo_m3=67.0, cargo_kind="container", fuel="diesel", kw=300, empty=14.0, gross=40.0, axles=6, per_km=0.32, range_km=1500, co2=845,
     nox=0.5, pm=12, noise=80, price=120_000, available="1985", turn=12.5, loading=40, life_y=12, life_km=1_000_000, maint_km=0.11, maint_y=3_500, mdbf=90_000)
road("sea-tanker", "Tank lorry", "A three-axle rigid fuel tanker with a rounded tank and orange hazard plates, 22 tonnes.", "lorry", 80, tanker, seats=1, cargo_t=14.0,
     cargo_m3=16.0, cargo_kind="liquid", fuel="diesel", kw=240, empty=9.0, gross=23.0, axles=3, per_km=0.29, co2=770, nox=0.4, pm=11, noise=79, price=100_000,
     available="1975", turn=10.0, loading=40, maint_km=0.13, maint_y=3_000)
road("sea-refuse-truck", "Refuse lorry", "A two-axle refuse collection lorry in green with an orange body and a rear loader.", "refuse", 80, refuse, seats=3, cargo_t=5.0,
     cargo_m3=16.0, cargo_kind="refuse", fuel="diesel", kw=170, empty=9.0, gross=16.0, per_km=0.5, co2=1330, nox=0.4, pm=8, noise=80, price=150_000, available="1980",
     turn=8.5, loading=30, maint_km=0.8, maint_y=5_000, mdbf=10_000, life_y=10, life_km=250_000)
road("sea-tow-truck", "Tow truck", "A yellow recovery truck with a flatbed that tilts, a winch and a roof light bar.", "other", 90, tow_truck, seats=2, cargo_t=3.0, cargo_m3=0.0,
     fuel="diesel", kw=150, empty=5.0, gross=8.0, per_km=0.17, co2=450, nox=0.3, pm=6, noise=78, price=70_000, available="1985", turn=8.0, maint_km=0.1, maint_y=2_500)
road("sea-fire-engine", "Fire engine", "A red fire engine with a ladder on the roof, a pump and a crew cab for five.", "fire", 90, fire_engine, seats=5, cargo_m3=2.0, cargo_kind="water",
     fuel="diesel", kw=210, empty=9.5, gross=14.0, per_km=0.4, co2=1060, nox=0.6, pm=15, noise=82, price=300_000, available="1975", turn=9.0, loading=10, life_y=20,
     life_km=150_000, maint_km=1.0, maint_y=8_000, mdbf=15_000)
road("sea-police-car", "Police car", "A white saloon with a blue band and a light bar on the roof.", "police", 190, car_police, seats=4, kw=110, empty=1.25, gross=1.85, per_km=0.07,
     co2=180, nox=0.08, pm=2, price=28_000, available="1980", cargo_m3=0.4, turn=5.4, crew=2, doors=4, life_y=6, life_km=250_000, maint_km=0.08, maint_y=900)
road("sea-ambulance", "Ambulance", "A white van ambulance with a green stripe, a red cross and a blue roof light.", "ambulance", 120, ambulance, seats=2, wheelchair=1, crew=2,
     fuel="diesel", kw=100, empty=3.0, gross=4.2, per_km=0.12, co2=320, nox=0.2, pm=4, noise=76, price=100_000, available="1980", turn=6.4, boarding=25.0, doors=1,
     life_y=7, life_km=300_000, maint_km=0.15, maint_y=3_000, mdbf=30_000)
road("sea-hand-tractor", "Hand tractor with trailer", "A two-wheel walking tractor towing a small trailer with a bench and a tin canopy, the 'iron buffalo' of the paddy fields, also a village bus.", "other", 25,
     hand_tractor, seats=4, cargo_t=0.8, cargo_m3=1.2, cargo_kind="general", fuel="diesel", kw=8, empty=0.35, gross=1.3, per_km=0.07, co2=185, nox=0.4, pm=10, noise=86,
     price=2_800, available="1960", turn=3.5, doors=1, acc=0.5, brake=1.0, emergency=3.0, boarding=8.0, grade=15.0, life_y=15, life_km=60_000, loading=10)
def build_asset(a):
    m = Mesh()
    a["build"](m)
    if not a["centred"]:
        recentre(m)
    return m


def check_growth():
    """Every growable fits some plot of the default zones it lists, as europe_city.py checks its own."""
    import europe_city
    from europe_workplaces import ZONES
    refused = []
    for a in ASSETS:
        if a["type"] not in ("residential", "commercial", "office", "industrial", "agricultural"):
            continue
        m = build_asset(a)
        lo, hi = m.bounds()
        w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
        share = europe_city.growth(a, w, d, h)
        if a["id"] in GROWS_NOWHERE:
            if any(share.values()):
                refused.append(f"{a['id']}: grows now, so take it out of GROWS_NOWHERE")
            continue
        for group in a["zones"]:
            if not any(v > 0 for z, v in share.items() if ZONES[z]["group"] == group):
                refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, fits no plot of the '{group}' zones")
    if refused:
        sys.exit("\n".join(refused))




# =============================================================================
# The pack: manifest, region kits, name cultures, service types
# =============================================================================

def manifest():
    return (
        "# South-East Asia: homes, shophouses, towers, services, trains, trams, buses and road vehicles.\n"
        f"# Generated by {SCRIPT}; see docs/ASSETS.md.\n"
        f'id = "{PACK_ID}"\n'
        'name = "Region: South-East Asia"\n'
        'description = "Generic models inspired by the designs of South-East Asia: stilt houses, shophouses, tube houses and condominium towers, wats, mosques and wet markets, metre-gauge trains, metros, trams, minibuses, tuk-tuks and three-wheelers, motorbikes and pickups. No operator, brand or livery is copied."\n'
        'author = "OpenSquare"\n'
        f'version = "{VERSION}"\n'
        'game = ">=0.1"\n'
        'api = "1"\n'
        'kind = ["assets", "lua"]\n'
        'category = "buildings"\n'
        "# The service types of the region: schools, health, police, fire, places of worship and the town hall.\n"
        'services = ["services/south-east-asia.lua"]\n'
    )


# Kits: id, name, ISO code, culture, driving side, currency (code, symbol, format, units to the euro), centre line colour.
KITS = [
    ("th", "Thailand", "TH", "th", "left", ("THB", "฿", "{symbol}{amount}", 38.0), "yellow"),
    ("my", "Malaysia", "MY", "ms", "left", ("MYR", "RM", "{symbol}{amount}", 5.0), "white"),
    ("sg", "Singapore", "SG", "ms", "left", ("SGD", "S$", "{symbol}{amount}", 1.45), "white"),
    ("id", "Indonesia", "ID", "ms", "left", ("IDR", "Rp", "{symbol} {amount}", 18000.0), "yellow"),
    ("vn", "Vietnam", "VN", "vi", "right", ("VND", "₫", "{amount} {symbol}", 29000.0), "yellow"),
    ("ph", "Philippines", "PH", "fil", "right", ("PHP", "₱", "{symbol}{amount}", 64.0), "yellow"),
    ("kh", "Cambodia", "KH", "th", "right", ("KHR", "៛", "{amount} {symbol}", 4500.0), "yellow"),
    ("la", "Laos", "LA", "th", "right", ("LAK", "₭", "{amount} {symbol}", 24000.0), "yellow"),
    ("mm", "Myanmar", "MM", "", "right", ("MMK", "K", "{amount} {symbol}", 2300.0), "yellow"),
    ("bn", "Brunei", "BN", "ms", "left", ("BND", "B$", "{symbol}{amount}", 1.45), "white"),
    ("tl", "Timor-Leste", "TL", "", "left", ("USD", "$", "{symbol}{amount}", 1.1), "white"),
]
KIT_PACKAGES = ["core.europe-signs", "core.region-south-east-asia", "core.names"]
SPEED_LIMITS = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120]
RAIL_LIMITS = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140, 150, 160]
# The models the street furniture the game places by itself is drawn with (region kit [models]).
# `traffic` and the [models] table are the gating lane's kit keys (#1348 decisions 7 and 8).
GATING_KIT_KEYS = True
KIT_MODELS = {"lamp": f"{PACK_ID}/sea-street-lamp", "distribution_pole": f"{PACK_ID}/sea-utility-pole"}


def kit_manifest():
    return (
        "# Region kits for the countries of South-East Asia (issue #779): units, signs, markings, currency, driving side,\n"
        "# street furniture, building tradition and names. Data only.\n"
        f"# Generated by {SCRIPT}; see docs/ASSETS.md.\n"
        'id = "core.kit-south-east-asia"\n'
        'name = "Region kits: South-East Asia"\n'
        'description = "Kilometres an hour and round limit signs, the side each country drives on, lamps and poles of the region, tropical building tradition, local currencies and names for Thailand, Malaysia, Singapore, Indonesia, Vietnam, the Philippines, Cambodia, Laos, Myanmar, Brunei and Timor-Leste."\n'
        'author = "OpenSquare"\n'
        f'version = "{VERSION}"\n'
        'game = ">=0.1"\n'
        'api = "1"\n'
        'kind = ["lua"]\n'
        'category = "rules"\n'
    )


def kit_toml(kit):
    kid, name, iso, culture, side, (code, symbol, fmt, scale), centre = kit
    lines = [
        f"# {name} as a region kit (issue #779). Generated by {SCRIPT}: change the script, not this file.",
        f"id = {quote(kid)}",
        f"name = {quote(name)}",
        *calendar_lines(kid),
        f"countries = [{quote(iso)}]",
        'units = "metric"',
    ]
    if culture:
        lines.append(f"culture = {quote(culture)}                  # the names culture, in core.region-south-east-asia/names")
    lines += [
        'buildings = "SouthEastAsia"      # the building tradition generated buildings are drawn in',
        f'region = "{REGION}"       # the world region (#962): its assets grow and are offered here',
        f'picture = "{PACK_ID}/sea-shophouse"   # the picture of the region on the new-game page',
    ] + ([f"traffic = {quote(side)}                  # the side the traffic keeps, the new-game default for maps here"] if GATING_KIT_KEYS else []) + [
        "packages = [" + ", ".join(quote(p) for p in KIT_PACKAGES) + "]",
        "",
    ] + (["[models]                         # the street furniture the game places by itself"]
         + [f"{k} = {quote(v)}" for k, v in KIT_MODELS.items()] + [""] if GATING_KIT_KEYS else []) + [
        "[signs]",
        f"id = {quote(kid)}",
        'model_prefix = "core.europe-signs/speed-limit-"',
        "limits = [" + ", ".join(str(n) for n in SPEED_LIMITS) + "]",
        "lane_signs = false",
        "",
        "[rail_boards]",
        f"id = {quote(kid + '-rail')}",
        'model_prefix = "core.europe-signs/rail-speed-"',
        "limits = [" + ", ".join(str(n) for n in RAIL_LIMITS) + "]",
        "",
        "[markings]",
        f"centre_colour = {quote(centre)}",
        "dash_length = 3.0",
        "dash_gap = 6.0",
        "give_way_teeth = true",
        "",
        "[currency]",
        f"code = {quote(code)}",
        f"symbol = {quote(symbol)}",
        f"format = {quote(fmt)}",
        f"price_scale = {num(scale)}               # about this many {code} to the euro the game's prices are in",
        "",
    ]
    return "\n".join(lines)


CULTURES = {
    "th": dict(
        file="thai", title="Thai", order="{given} {family}", keep=False,
        person=["{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade} Co., Ltd.", "{place} {trade} Co., Ltd.", "{place} {family} {trade}", "{family} {trade}", "Siam {trade} Co., Ltd."],
        district=["{place}", "Ban {place}", "Ban {place}", "Talat {place}", "{place} {area}", "Soi {place}", "Nong {place}"],
        family=["Srisuk", "Chaiyasit", "Wongsawat", "Thongchai", "Rattanakul", "Prasert", "Boonmee", "Saetang", "Jaidee", "Kaewmanee",
                "Suwannarat", "Phromsuwan", "Charoenpol", "Sirikul", "Phanthong", "Narongsak"],
        given_m=["Somchai", "Anan", "Preecha", "Kittisak", "Suchart", "Narong", "Thanawat", "Prasit", "Chaiwat", "Wichai", "Somsak", "Ekkachai"],
        given_f=["Somying", "Malee", "Pranee", "Siriporn", "Kanda", "Nittaya", "Wipa", "Supaporn", "Ratana", "Jintana", "Mali", "Benjawan"],
        trade=["Trading", "Rice Mill", "Construction", "Transport", "Foods", "Electric", "Timber", "Hardware", "Textile", "Printing", "Pharmacy", "Agro"],
        place=["Bang Rak", "Nong Khai", "Khlong Toei", "Mae Rim", "Pak Nam", "Tha Chang", "Sam Phan", "Wang Thong", "Ban Pong", "Hat Yai", "Nakhon Sawan", "Doi Suthep"],
        area=["Market", "Old Town", "Riverside", "Station", "Heights", "Village"],
    ),
    "ms": dict(
        file="malay-indonesian", title="Malay and Indonesian", order="{given} {family}", keep=True,
        person=["{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade} Sdn Bhd", "{place} {trade} Sdn Bhd", "PT {place} {trade}", "CV {family} {trade}", "{family} & Sons {trade}", "{place} {family} {trade}"],
        district=["Kampung {place}", "Taman {place}", "Bandar {place}", "Kampung {place}", "{place} {area}", "Jalan {place}", "Desa {place}"],
        family=["Rahman", "Hassan", "Abdullah", "Ibrahim", "Ismail", "Yusof", "Hamid", "Saleh", "Wijaya", "Santoso", "Hidayat", "Pratama", "Kusuma", "Setiawan", "Lestari", "Nasution"],
        given_m=["Ahmad", "Muhammad", "Aziz", "Budi", "Hafiz", "Rizal", "Farid", "Agus", "Dedi", "Hakim", "Iskandar", "Zulkifli"],
        given_f=["Siti", "Nurul", "Aminah", "Dewi", "Fatimah", "Rahmah", "Sari", "Putri", "Aisyah", "Rohana", "Lina", "Yanti"],
        trade=["Trading", "Enterprise", "Construction", "Logistik", "Makanan", "Elektrik", "Furniture", "Plantation", "Textile", "Printing", "Farmasi", "Perikanan"],
        place=["Seri Indah", "Mawar", "Bukit Jaya", "Sungai Besar", "Kuala Baru", "Teluk Intan", "Pasir Putih", "Cempaka", "Melati", "Harapan", "Sentosa", "Dahlia"],
        area=["Baru", "Jaya", "Indah", "Utama", "Permai", "Selatan"],
    ),
    "vi": dict(
        file="vietnamese", title="Vietnamese", order="{family} {given}", keep=True,
        person=["{family} Van {given_m}", "{family} Thi {given_f}", "{family} {given_m}", "{family} {given_f}"],
        firm=["Cong ty {family} {trade}", "Cong ty {place} {trade}", "{family} {trade}", "{place} {trade} Co., Ltd.", "Xi nghiep {place} {trade}"],
        district=["Phuong {place}", "Pho {place}", "Xom {place}", "Khu {place}", "Thon {place}", "{place} {area}", "Duong {place}"],
        family=["Nguyen", "Tran", "Le", "Pham", "Hoang", "Phan", "Vu", "Dang", "Bui", "Do", "Ngo", "Duong", "Ly", "Truong", "Dinh", "Ha"],
        given_m=["Minh", "Hung", "Tuan", "Dung", "Long", "Nam", "Quang", "Thanh", "Khoa", "Bao", "Duc", "Hai"],
        given_f=["Lan", "Huong", "Mai", "Linh", "Hoa", "Thao", "Nga", "Trang", "Hanh", "Phuong", "Yen", "Thu"],
        trade=["Thuong Mai", "Xay Dung", "Van Tai", "Thuc Pham", "Dien Tu", "Go", "May Mac", "Nong San", "In An", "Duoc", "Co Khi", "Thuy San"],
        place=["Binh Minh", "Hoa Binh", "Tan Phu", "Phu My", "Thanh Xuan", "Hong Ha", "Cau Giay", "Tay Ho", "Long Bien", "Binh Duong", "Xuan Hoa", "Nam Dinh"],
        area=["Moi", "Cu", "Trung Tam", "Dong", "Tay", "Cho"],
    ),
    "fil": dict(
        file="filipino", title="Filipino", order="{given} {family}", keep=False,
        person=["{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade} Corp.", "{place} {trade} Inc.", "{family} & Sons {trade}", "{place} {family} {trade}", "{family} {trade} Enterprises"],
        district=["Barangay {place}", "{place}", "Barangay {place}", "Sitio {place}", "{place} {area}", "Poblacion {place}", "San {place}"],
        family=["Santos", "Reyes", "Cruz", "Bautista", "Garcia", "Mendoza", "Torres", "Villanueva", "Ramos", "Aquino", "Castillo", "Dela Cruz", "Navarro", "Pascual", "Domingo", "Flores"],
        given_m=["Jose", "Juan", "Mark", "Angelo", "Ramon", "Carlo", "Miguel", "Paolo", "Rodel", "Jun", "Noel", "Ferdinand"],
        given_f=["Maria", "Ana", "Rosario", "Liza", "Grace", "Joy", "Cristina", "Angelica", "Rowena", "Marites", "Lourdes", "Kristine"],
        trade=["Trading", "Hardware", "Bakery", "Construction", "Transport", "Foods", "Electric", "Lumber", "Fishing", "Printing", "Drugstore", "Agri"],
        place=["Mabini", "Bagong Silang", "Rizal", "Magsaysay", "Del Pilar", "Maligaya", "Pag-asa", "Santa Rosa", "Bagumbayan", "Luna", "Burgos", "Tandang Sora"],
        area=["Proper", "Heights", "Village", "Centro", "Norte", "Sur"],
    ),
}


def names_toml(culture):
    c = CULTURES[culture]

    def lst(items):
        return "[\n  " + ",\n  ".join(", ".join(quote(x) for x in items[i:i + 6]) for i in range(0, len(items), 6)) + ",\n]"

    def inline(items):
        return "[" + ", ".join(quote(x) for x in items) + "]"

    return "\n".join([
        f"# {c['title']} names (issue #970), in Latin letters. Invented pairings of common names, no one in particular.",
        f"# Generated by {SCRIPT}: change the script, not this file.",
        f"culture = {quote(culture)}",
        "",
        "person_order = [" + quote(c["order"]) + "]",
        f"spouses_keep_names = {'true' if c['keep'] else 'false'}",
        "",
        "[patterns]",
        f"person = {inline(c['person'])}",
        f"firm = {inline(c['firm'])}",
        f"district = {inline(c['district'])}",
        "",
        "[parts]",
    ] + [f"{k} = {lst(c[k])}" for k in ("family", "given_m", "given_f", "trade", "place", "area")] + [""])


SERVICES_LUA = '''-- Service types of South-East Asia (issue #970, wave 15): the pack's own schools, health post and hospital,
-- police post and fire station with the region's vehicles, wats, mosques, churches and the town hall.
-- Each type points at the pack's models; the game hides a type whose buildings are all out of the active
-- regions. Categories are declared again so this pack loads alone (the same id and name replace each other).
-- Amounts are euros (upkeep a month, build cost once), a little below the European ones.
local P = "core.region-south-east-asia/"

return {
  categories = {
    { id = "education.primary", name = "Primary schools", icon = "backpack" },
    { id = "education.secondary", name = "Secondary schools", icon = "graduation-cap" },
    { id = "health", name = "Healthcare", icon = "heart-pulse" },
    { id = "hospitals", name = "Hospitals", icon = "hospital" },
    { id = "police", name = "Police", icon = "shield" },
    { id = "fire", name = "Fire and rescue", icon = "flame" },
    { id = "civic", name = "Civic buildings", icon = "landmark" },
    { id = "worship", name = "Places of worship", icon = "users" },
  },
  services = {
    { id = "education.primary-sea", name = "Primary school", category = "education.primary",
      assets = { P .. "sea-primary-school" },
      demand = "primary_pupils", capacity = 400, staff = 22,
      upkeep = 36000, build_cost = 2400000,
      range = 1000,
      shelter = 300,
      effects = { school = 75, quality = 3 } },

    { id = "education.secondary-sea", name = "Secondary school", category = "education.secondary",
      assets = { P .. "sea-secondary-school" },
      demand = "secondary_pupils", capacity = 1100, staff = 70,
      upkeep = 120000, build_cost = 8000000,
      range = 2200,
      shelter = 500,
      effects = { school = 75, quality = 3 } },

    { id = "health.post-sea", name = "Community health post", category = "health",
      assets = { P .. "sea-health-post" },
      demand = "residents", capacity = 9000, staff = 24,
      upkeep = 70000, build_cost = 1500000,
      range = 2500, travel = "drive", minutes = 10,
      effects = { healthcare = 70, quality = 2 } },

    { id = "health.hospital-sea", name = "District hospital", category = "hospitals",
      assets = { P .. "sea-hospital" },
      demand = "residents", capacity = 120000, beds = 400, staff = 1300,
      upkeep = 3800000, build_cost = 60000000,
      range = 12000, travel = "drive", minutes = 20,
      effects = { healthcare = 30, quality = 2 },
      vehicles = { count = 6, kind = "ambulance", length = 5.6, speed = 120,
                   service_time = 180, asset = P .. "sea-ambulance" } },

    { id = "police.post-sea", name = "Police post", category = "police",
      assets = { P .. "sea-police-post" },
      demand = "residents", capacity = 6000, staff = 16,
      upkeep = 30000, build_cost = 700000,
      range = 1500, travel = "drive",
      effects = { safety = 55, quality = 1 },
      vehicles = { count = 3, kind = "police", length = 4.5, speed = 120,
                   service_time = 90, asset = P .. "sea-police-car" } },

    { id = "fire.station-sea", name = "Fire station", category = "fire",
      assets = { P .. "sea-fire-station" },
      demand = "residents", capacity = 50000, staff = 36,
      upkeep = 105000, build_cost = 2800000,
      range = 3500, travel = "drive",
      effects = { fire = 70, quality = 2 },
      vehicles = { count = 4, kind = "fire", length = 8.1, speed = 90,
                   service_time = 300, asset = P .. "sea-fire-engine" } },

    { id = "civic.town_hall-sea", name = "Town hall", category = "civic",
      assets = { P .. "sea-town-hall" },
      demand = "residents", capacity = 250000, staff = 100,
      upkeep = 320000, build_cost = 8000000,
      range = 20000, travel = "drive", minutes = 30,
      effects = { quality = 3 } },

    { id = "worship.wat-sea", name = "Buddhist temple", category = "worship",
      assets = { P .. "sea-wat" },
      demand = "residents", capacity = 7000, staff = 4,
      upkeep = 5000, build_cost = 1600000,
      range = 1800, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 3 } },

    { id = "worship.masjid-sea", name = "Mosque", category = "worship",
      assets = { P .. "sea-masjid" },
      demand = "residents", capacity = 6000, staff = 5,
      upkeep = 6000, build_cost = 1800000,
      range = 2000, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.church-sea", name = "Church", category = "worship",
      assets = { P .. "sea-church" },
      demand = "residents", capacity = 5000, staff = 3,
      upkeep = 5000, build_cost = 1500000,
      range = 1500, travel = "walk", minutes = 15,
      effects = { worship = 70, quality = 2 } },
  },
}
'''


# =============================================================================
# Writing
# =============================================================================

def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def vehicle_text(v, m, lo, hi):
    text = cv.vehicle_toml(v, lo, hi, ev.moving_parts(m), ev.sections_toml(m), regions=[REGION],
                           countries=VEHICLE_COUNTRIES.get(v["id"]))
    return text.replace("# Generated by Tools/assets/country_vehicles.py:", f"# Generated by {SCRIPT}:")


def prune(folder, wanted):
    if not os.path.isdir(folder):
        return
    for entry in sorted(os.listdir(folder)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(folder, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)


def vehicles():
    return [v for v in cv.VEHICLES if v["country"] == REGION]


def write_pack(out, listing):
    check_growth()
    vs = vehicles()
    ids = [a["id"] for a in ASSETS] + [v["id"] for v in vs]
    if len(set(ids)) != len(ids):
        sys.exit("duplicate asset ids: " + ", ".join(sorted({i for i in ids if ids.count(i) > 1})))
    wanted = set(ids)
    for v in vs:
        f = cv.figures(v)
        for car in list(f["formation"]) + ([f["middle"]] if f["middle"] else []):
            if car not in wanted:
                sys.exit(f"{v['id']}: car {car} is not in the pack")
    assets_dir = os.path.join(out, "assets")
    prune(assets_dir, wanted)
    write_text(os.path.join(out, "manifest.toml"), manifest())
    for a in ASSETS:
        m = build_asset(a)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        write_text(os.path.join(folder, "asset.toml"), asset_toml(a, lo, hi))
        if listing:
            print(f"{a['id']:28} {hi[0]-lo[0]:6.1f} w {hi[2]-lo[2]:6.1f} d {hi[1]-max(0, lo[1]):6.1f} h {m.triangles():6d} tris")
    for v in vs:
        m = Mesh()
        v["build"](m)
        ev.check_doors(v["id"], m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        write_text(os.path.join(folder, "asset.toml"), vehicle_text(v, m, lo, hi))
        if listing:
            print(f"{v['id']:28} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h {m.triangles():6d} tris")
    write_text(os.path.join(out, "services", "south-east-asia.lua"), SERVICES_LUA)
    prune(os.path.join(out, "names"), {c["file"] + ".toml" for c in CULTURES.values()})
    for c, text in write_names(None).items():
        write_text(os.path.join(out, "names", CULTURES[c]["file"] + ".toml"), text)
    write_metas(out)
    print(f"{len(ASSETS)} buildings and props and {len(vs)} vehicles written to {os.path.relpath(out, REPO)}")


def write_kits(packages):
    kit = os.path.join(packages, "core.kit-south-east-asia")
    prune(os.path.join(kit, "regions"), {k[0] + ".toml" for k in KITS})
    write_text(os.path.join(kit, "manifest.toml"), kit_manifest())
    for k in KITS:
        write_text(os.path.join(kit, "regions", k[0] + ".toml"), kit_toml(k))
    write_metas(kit)
    return kit


def write_names(packages):
    """The four cultures go in core.region-south-east-asia/names (a package's names/*.toml are read like core.names')."""
    return {c: names_toml(c) for c in CULTURES}


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=DEFAULT_OUT, help="folder the core.region-south-east-asia package goes in")
    ap.add_argument("--list", action="store_true", help="print each model's size and triangles")
    args = ap.parse_args()
    write_pack(args.out, args.list)
    write_kits(os.path.dirname(args.out))


if __name__ == "__main__":
    main()
