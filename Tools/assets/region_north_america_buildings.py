"""The buildings and street furniture of core.region-north-america (#965, #779): a helper of region_north_america.py.

Generic types from the United States and Canada, none a copy of a real
building: houses from the Queen Anne to the 1990s two-storey, row and
apartment types, towers at real height, the roadside commercial strip, Main
Street, offices from the Art Deco skyscraper to the mirrored-glass office
park, mills, warehouses and grain elevators, the region's public buildings,
farms, and the street and railway furniture the game places (cobra-head
lamps, timber poles, the signal tower).

ASSETS lists them in europe_city.py's asset dict form (id, name, type, zones,
storeys, households, jobs, ...; build(m) draws the model), DATES their years,
and NA_ZONES the zones of core.rules-north-america, in europe_workplaces.py's
form, for the fit test. Front faces +Z; true 1:1 scale. Original work, MIT.
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from europe_starter import sills  # noqa: E402
from europe_workplaces import parked_cars  # noqa: E402

ASSETS = []
DATES = {}

# core.rules-north-america/rulesets/north-america.lua, in europe_workplaces.ZONES' form: max height, floor area
# ratio, site coverage, setbacks (front, side, rear), plot frontage and depth ranges, use shares (min, max),
# parking (per home, per 100 m2 of housing, shops, offices, industry). Keep the two in step.
NA_ZONES = {
    "na_single_family": dict(group="residential", h=11, far=0.5, cov=0.4, set=(6, 2, 7), plot=(15, 30, 30, 45),
                             uses=dict(housing=(0.85, 1), shops=(0, 0.15), offices=(0, 0.1)), park=(2, 0, 4, 3, 0)),
    "na_townhouse": dict(group="residential", h=16, far=1.4, cov=0.65, set=(3, 0, 5), plot=(7, 16, 20, 35),
                         uses=dict(housing=(0.7, 1), shops=(0, 0.3), offices=(0, 0.15)), park=(1, 0, 3, 2, 0)),
    "na_garden_apartments": dict(group="residential", h=15, far=1.0, cov=0.4, set=(6, 4, 6), plot=(30, 80, 35, 60),
                                 uses=dict(housing=(0.9, 1), shops=(0, 0.1), offices=(0, 0.05)), park=(1.5, 0, 3, 2, 0)),
    "na_apartments": dict(group="residential", h=45, far=3.5, cov=0.6, set=(3, 3, 6), plot=(25, 60, 30, 55),
                          uses=dict(housing=(0.7, 1), shops=(0, 0.3), offices=(0, 0.2)), park=(1.2, 0, 3, 2, 0)),
    "residential_tower": dict(group="residential", h=200, far=12, cov=0.6, set=(3, 6, 6), plot=(30, 60, 35, 60),
                              uses=dict(housing=(0.7, 1), shops=(0, 0.3), offices=(0, 0.2)), park=(0.4, 0, 1, 0.5, 0)),
    "na_main_street": dict(group="mixed", h=25, far=3.0, cov=0.9, set=(0, 0, 3), plot=(6, 25, 20, 40),
                           uses=dict(housing=(0, 0.9), shops=(0, 0.6), offices=(0, 0.6)), park=(0.5, 0, 1, 1, 0)),
    "na_highway_commercial": dict(group="commercial", h=15, far=0.5, cov=0.5, set=(12, 3, 6), plot=(30, 140, 40, 130),
                                  uses=dict(shops=(0, 1), offices=(0, 0.5), housing=(0, 0.1)), park=(1, 0, 4, 3, 0)),
    "na_general_commercial": dict(group="commercial", h=30, far=2.0, cov=0.6, set=(3, 0, 3), plot=(15, 50, 25, 50),
                                  uses=dict(shops=(0, 1), offices=(0, 1), housing=(0, 0.2)), park=(1, 0, 3, 2, 0)),
    "business_district": dict(group="commercial", h=350, far=15, cov=0.7, set=(0, 0, 3), plot=(30, 70, 30, 70),
                              uses=dict(offices=(0, 1), shops=(0, 1), housing=(0, 0.5)), park=(0.3, 0, 0.2, 0.2, 0)),
    "na_light_industry": dict(group="industrial", h=20, far=1.0, cov=0.6, set=(10, 5, 5), plot=(30, 150, 40, 120),
                              uses=dict(industry=(0.6, 1), offices=(0, 0.3), shops=(0, 0.1)), park=(0, 0, 3, 2, 0.5)),
    "na_heavy_industry": dict(group="industrial", h=50, far=0.8, cov=0.6, set=(15, 10, 10), plot=(50, 150, 60, 150),
                              uses=dict(industry=(0.9, 1), offices=(0, 0.1)), park=(0, 0, 0, 2, 0.3)),
    "agricultural": dict(group="agricultural", h=10, far=0.05, cov=0.05, set=(10, 10, 10), plot=(40, 100, 80, 200),
                         uses=dict(farming=(0.6, 1), housing=(0, 0.4)), park=(2, 0, 0, 0, 0)),
}


def na(id, name, description, type, *, years, storeys=1, households=0, jobs=0, visitors=0, zones=None, basement_levels=1,
       depth_m=None, footing=None, icon=None, centred=False, recentre=True, props_menu=False):
    """Registers a builder: the asset dict of europe_city.py, and its years (available, discontinued or None)."""
    def wrap(fn):
        ASSETS.append(dict(
            id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
            households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
            depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5,
            footing=footing, icon=icon, centred=centred, recentre=recentre, footing_at=None, props_menu=props_menu,
            build=fn))
        DATES[id] = years
        return fn
    return wrap


# =============================================================================
# Shared parts
# =============================================================================

def block(m, mat, w, d, y0, y1, cx=0.0, cz=0.0):
    m.box(mat, cx - w / 2, cx + w / 2, y0, y1, cz - d / 2, cz + d / 2)


def all_windows(m, hw, hd, levels, width, height, spacing, sides=("front", "back", "left", "right"), **k):
    for side in sides:
        m.windows("window", side, hw, hd, levels, width, height, spacing, **k)


def front_door(m, hw, hd, x, width=1.0, height=2.2, mat="door", side="front", y0=0.0):
    m.facade_box(mat, side, hw, hd, x - width / 2, x + width / 2, y0, y0 + height, 0.08)


def garage_doors(m, hw, hd, xs, width=2.6, height=2.2, mat="paint_white", side="front"):
    for x in xs:
        m.facade_box(mat, side, hw, hd, x - width / 2, x + width / 2, 0.0, height, 0.06)
        for k in range(1, 4):  # panel lines
            y = height * k / 4
            m.facade_box("paint_grey", side, hw, hd, x - width / 2, x + width / 2, y - 0.02, y + 0.02, 0.07)


def porch(m, x0, x1, z0, z1, y, roof="na_shingle", posts=4, post="trim_white", floor="timber", rail=True, pitch=0.6):
    """A front porch: a deck a step up, posts, a shed roof sloping away from the wall at z0."""
    m.box(floor, x0, x1, 0.0, 0.5, z0, z1)
    for i in range(posts):
        x = x0 + 0.15 + (x1 - x0 - 0.3) * i / max(1, posts - 1)
        m.box(post, x - 0.1, x + 0.1, 0.5, y, z1 - 0.3, z1 - 0.1)
    if rail:
        m.box(post, x0, x1, 1.3, 1.38, z1 - 0.25, z1 - 0.15)
    m.taper(roof, x1 - x0 + 0.3, x1 - x0 + 0.3, y, y + 0.12, z0, z1 + 0.3, z0, z1 + 0.3, cx=(x0 + x1) / 2)
    m.taper(roof, x1 - x0 + 0.3, x1 - x0 + 0.3, y + 0.12, y + pitch, z0, z0 + 0.3, z0, z0 + 0.3, cx=(x0 + x1) / 2)


def flat_roof(m, w, d, top, mat="concrete_dark", parapet=0.6, cx=0.0, cz=0.0):
    m.box(mat, cx - w / 2 - 0.1, cx + w / 2 + 0.1, top, top + parapet, cz - d / 2 - 0.1, cz + d / 2 + 0.1)


def cornice(m, w, d, y, mat="paint_white", out=0.5, h=0.6, cx=0.0, cz=0.0, sides="all"):
    if sides == "front":
        m.box(mat, cx - w / 2 - 0.05, cx + w / 2 + 0.05, y, y + h, cz + d / 2 - 0.1, cz + d / 2 + out)
    else:
        m.box(mat, cx - w / 2 - out, cx + w / 2 + out, y, y + h, cz - d / 2 - out, cz + d / 2 + out)


def bands(m, w, d, y0, storey, n, mat, h=0.9, cx=0.0, cz=0.0, proud=0.04):
    """A spandrel band round a block at every storey (a curtain wall's floor lines)."""
    for i in range(n):
        y = y0 + i * storey
        m.box(mat, cx - w / 2 - proud, cx + w / 2 + proud, y, y + h, cz - d / 2 - proud, cz + d / 2 + proud)


def mullions(m, w, d, y0, y1, every, mat, cx=0.0, cz=0.0, proud=0.06, t=0.12):
    """Vertical fins along each face of a block."""
    for sx in (-1, 1):
        z = cz + sx * (d / 2 + proud / 2)
        n = int(w // every)
        for i in range(n + 1):
            x = cx - w / 2 + i * w / n
            m.box(mat, x - t / 2, x + t / 2, y0, y1, z - proud / 2, z + proud / 2)
        x = cx + sx * (w / 2 + proud / 2)
        n = int(d // every)
        for i in range(n + 1):
            z2 = cz - d / 2 + i * d / n
            m.box(mat, x - proud / 2, x + proud / 2, y0, y1, z2 - t / 2, z2 + t / 2)


def window_bands(m, w, d, y0, storey, n, sill=0.8, height=1.8, mat="window", cx=0.0, cz=0.0, proud=0.03):
    """A band of glass round a block at each storey, its piers drawn over it by mullions(): a tall building's
    windows in a few triangles."""
    for i in range(n):
        y = y0 + i * storey + sill
        m.box(mat, cx - w / 2 - proud, cx + w / 2 + proud, y, y + height, cz - d / 2 - proud, cz + d / 2 + proud)


def rooftop_units(m, w, d, top, count=3, cx=0.0, cz=0.0):
    """Rooftop air handlers on a flat roof."""
    for i in range(count):
        x = cx - w / 2 + (i + 1) * w / (count + 1)
        m.box("paint_silver", x - 1.2, x + 1.2, top, top + 1.4, cz - 0.9, cz + 0.9)


def water_tank(m, x, z, y, r=2.2, h=4.0):
    """A timber rooftop water tank on a steel stand, with a conical cap."""
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("iron", x + sx * r * 0.6 - 0.08, x + sx * r * 0.6 + 0.08, y, y + 2.5, z + sz * r * 0.6 - 0.08, z + sz * r * 0.6 + 0.08)
    m.frustum("timber", x, z, r, r * 0.95, y + 2.5, y + 2.5 + h, seg=10)
    m.frustum("iron", x, z, r * 1.05, 0.1, y + 2.5 + h, y + 3.5 + h, seg=10)


def chimney(m, x, z, w, y0, y1, mat="brick_red"):
    m.box(mat, x - w / 2, x + w / 2, y0, y1, z - w / 2, z + w / 2)


def lawn(m, w, d, cx=0.0, cz=0.0):
    m.box("na_lawn", cx - w / 2, cx + w / 2, 0.0, 0.03, cz - d / 2, cz + d / 2)


def driveway(m, x0, x1, z0, z1):
    m.box("concrete_light", x0, x1, 0.0, 0.04, z0, z1)


def pole_sign(m, x, z, h, w=3.0, sh=1.6, mat="na_sign_board"):
    """A roadside pole sign, blank: two steel posts and a lit box."""
    for sx in (-1, 1):
        m.box("paint_grey", x + sx * w * 0.3 - 0.12, x + sx * w * 0.3 + 0.12, 0.0, h - sh, z - 0.12, z + 0.12)
    m.box(mat, x - w / 2, x + w / 2, h - sh, h, z - 0.3, z + 0.3)
    m.box("na_sign_red", x - w / 2 - 0.05, x + w / 2 + 0.05, h - sh - 0.15, h - sh, z - 0.32, z + 0.32)


def flagpole(m, x, z, h=10.0):
    m.frustum("paint_silver", x, z, 0.08, 0.04, 0.0, h, seg=6)
    m.box("na_sign_blue", x + 0.05, x + 1.6, h - 1.2, h - 0.3, z - 0.01, z + 0.01)  # a plain flag, no country's design


def siding_lines(m, w, d, y0, y1, mat, every=0.6, cx=0.0, cz=0.0):
    """Lap siding: shallow shadow lines round a timber house."""
    y = y0 + every
    while y < y1 - 0.05:
        m.box(mat, cx - w / 2 - 0.015, cx + w / 2 + 0.015, y - 0.02, y + 0.02, cz - d / 2 - 0.015, cz + d / 2 + 0.015)
        y += every


def fire_escape(m, hw, hd, x0, x1, levels, side="front"):
    """Iron balconies and ladders down a facade."""
    for y in levels:
        m.facade_box("iron", side, hw, hd, x0, x1, y - 0.1, y, 1.0)
        m.facade_box("iron", side, hw, hd, x0, x1, y + 0.9, y + 0.95, 1.0)
        m.facade_box("iron", side, hw, hd, x0 + 0.3, x0 + 0.4, y - 2.9 if y > 4 else y, y, 0.9)


# =============================================================================
# Homes, low density
# =============================================================================

@na("na-ranch-house", "Ranch house",
    "A long single-storey ranch house under a low hipped roof: a picture window, a brick planter and an attached two-car garage.",
    "residential", years=("1948", None), storeys=1, households=1, zones=["residential"])
def ranch_house(m):
    w, d, h = 19.0, 11.0, 2.8
    hw, hd = w / 2, d / 2
    block(m, "na_siding_beige", 13.0, d, 0.0, h, cx=-3.0)
    block(m, "na_siding_beige", 6.0, 7.0, 0.0, h, cx=6.5, cz=2.0)  # the garage
    m.box("brick_red", -hw, 3.5, 0.0, 0.9, hd - 0.05, hd + 0.05)  # brick wainscot
    m.gable_roof("na_shingle", -hw - 0.6, 3.5 + 0.6, -hd - 0.6, hd + 0.6, h, 2.2, along="x", hip=3.0)
    m.gable_roof("na_shingle", 3.5, hw + 0.4, -1.5 - 0.4, hd + 0.4, h, 1.6, along="x", hip=1.0)
    m.box("window", -5.6, -2.0, 0.9, 2.3, hd, hd + 0.06)  # the picture window
    m.box("brick_red", -5.8, -1.8, 0.0, 0.7, hd, hd + 0.6)  # planter
    for x in (-8.3, 1.2):
        m.box("window", x - 0.7, x + 0.7, 1.0, 2.2, hd, hd + 0.06)
    front_door(m, hw, hd, -0.6)
    garage_doors(m, hw, hd, [6.5], width=4.8)
    m.windows("window", "back", hw, hd, [1.0], 1.2, 1.2, 3.2)
    chimney(m, -6.5, -1.0, 0.9, 2.0, 5.2)
    driveway(m, 4.0, 9.0, hd, hd + 0.01)


@na("na-colonial-house", "Colonial revival house",
    "A two-storey centre-hall colonial revival house: symmetrical sash windows with shutters, a columned portico and a side-gabled roof.",
    "residential", years=("1920", None), storeys=2, households=1, zones=["residential"])
def colonial_house(m):
    w, d, st = 13.0, 9.0, 2.9
    hw, hd = w / 2, d / 2
    block(m, "na_siding_white", w, d, 0.0, 2 * st)
    siding_lines(m, w, d, 0.3, 2 * st, "paint_silver", every=0.5)
    m.gable_roof("na_shingle", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 2 * st, 3.0, along="x")
    m.windows("window", "front", hw, hd, sills(0, st, 2), 0.95, 1.5, 2.6, frame="trim_white", shutters="paint_black")
    m.windows("window", "back", hw, hd, sills(0, st, 2), 0.95, 1.5, 3.0, frame="trim_white")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 2), 0.95, 1.5, 4.0, frame="trim_white")
    front_door(m, hw, hd, 0.0, 1.1, 2.3, mat="paint_black")
    m.box("trim_white", -1.4, 1.4, 0.0, 0.3, hd, hd + 1.8)  # the portico's steps
    for x in (-1.2, 1.2):
        m.frustum("trim_white", x, hd + 1.5, 0.14, 0.12, 0.3, st, seg=8)
    m.gable_roof("trim_white", -1.6, 1.6, hd, hd + 1.8, st, 0.9, along="z")
    for x in (-hw + 0.6, hw - 0.6):
        chimney(m, x, 0.0, 0.8, 2 * st + 1.0, 2 * st + 4.2)


@na("na-craftsman-bungalow", "Craftsman bungalow",
    "A one-and-a-half-storey craftsman bungalow: a low front gable with exposed rafters, and a deep porch on tapered columns over stone piers.",
    "residential", years=("1905", "1935"), storeys=1, households=1, zones=["residential"])
def craftsman_bungalow(m):
    w, d, h = 10.0, 15.0, 3.0
    hw, hd = w / 2, d / 2
    block(m, "na_siding_sage", w, 12.0, 0.0, h, cz=-1.5)
    siding_lines(m, w, 12.0, 0.3, h, "timber_dark", every=0.45, cz=-1.5)
    m.gable_roof("na_shingle_brown", -hw - 0.8, hw + 0.8, -hd - 0.3, hd - 2.5, h, 3.6, along="z")
    m.box("na_siding_sage", -hw + 0.3, hw - 0.3, h, h + 0.15, hd - 3.0, hd - 2.9)
    m.box("window", -1.0, 1.0, h + 0.6, h + 1.8, hd - 3.0, hd - 2.94)  # the attic window in the gable
    porch(m, -hw, hw, hd - 3.0, hd, h - 0.3, roof="na_shingle_brown", posts=3, post="trim_white")
    for x in (-hw + 0.3, 0.0, hw - 0.3):
        m.box("stone_masonry", x - 0.35, x + 0.35, 0.5, 1.4, hd - 0.55, hd + 0.15)  # the piers under the columns
    for x in (-2.8, 2.8):
        m.box("window", x - 0.9, x + 0.9, 0.9, 2.3, hd - 2.99, hd - 2.93)
    m.box("door", -0.5, 0.5, 0.5, 2.6, hd - 2.99, hd - 2.92)
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, 6.0, [0.9], 1.0, 1.3, 2.8)
    chimney(m, hw - 0.3, -3.0, 0.8, 0.0, h + 3.8, mat="stone_masonry")


@na("na-cape-cod", "Cape Cod house",
    "A one-and-a-half-storey Cape Cod: a steep side-gabled roof with two dormers, a central door and shingled walls.",
    "residential", years=("1935", "1960"), storeys=2, households=1, zones=["residential"])
def cape_cod(m):
    w, d, h = 10.0, 8.0, 2.7
    hw, hd = w / 2, d / 2
    block(m, "na_siding_grey", w, d, 0.0, h)
    m.gable_roof("na_shingle", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, h, 4.3, along="x")
    for x in (-2.4, 2.4):  # dormers
        m.box("trim_white", x - 0.9, x + 0.9, h + 0.6, h + 2.3, 0.6, hd - 0.4)
        m.gable_roof("na_shingle", x - 1.1, x + 1.1, 0.4, hd - 0.2, h + 2.3, 0.7, along="z")
        m.box("window", x - 0.5, x + 0.5, h + 0.9, h + 2.0, hd - 0.4, hd - 0.34)
    m.windows("window", "front", hw, hd, [0.9], 0.9, 1.3, 2.0, frame="trim_white", shutters="paint_navy")
    m.box("na_siding_grey", -0.8, 0.8, 0.0, 2.4, hd - 0.02, hd + 0.02)
    front_door(m, hw, hd, 0.0, 1.0, 2.2, mat="red_paint")
    m.windows("window", "back", hw, hd, [0.9], 1.0, 1.2, 3.0)
    chimney(m, 0.0, -0.5, 0.9, h, h + 5.0)


@na("na-queen-anne-house", "Queen Anne house",
    "A Victorian Queen Anne house: a round corner turret, a wraparound porch, bay windows and painted trim in three colours.",
    "residential", years=("1880", "1910"), storeys=2, households=1, zones=["residential"])
def queen_anne(m):
    d, st = 14.0, 3.0
    hd = d / 2
    block(m, "na_siding_rose", 10.0, 11.0, 0.0, 2 * st, cx=-1.0, cz=-1.5)
    siding_lines(m, 10.0, 11.0, 0.4, 2 * st, "paint_white", every=0.55, cx=-1.0, cz=-1.5)
    m.gable_roof("slate", -6.4, 4.4, -7.4, 4.4, 2 * st, 4.0, along="z")
    m.gable_roof("slate", -6.4, 2.0, -3.0, 3.0, 2 * st, 4.0, along="x")
    m.frustum("na_siding_butter", 3.8, 3.6, 2.2, 2.2, 0.0, 2 * st + 1.0, seg=8)  # the corner turret
    m.frustum("slate", 3.8, 3.6, 2.5, 0.05, 2 * st + 1.0, 2 * st + 4.8, seg=8)
    m.box("window", -5.0, -2.0, 0.9, 2.6, 4.0, 4.6)  # the bay
    porch(m, -6.0, 6.0, 4.0, hd, st - 0.3, roof="slate", posts=6, post="paint_white", rail=True)
    for y in sills(0, st, 2):
        m.box("window", -1.4, -0.2, y, y + 1.7, 4.0, 4.06)
        m.box("window", 3.0, 4.6, y, y + 1.6, 5.75, 5.82)
    front_door(m, 5.0, 4.0, 1.0, 1.1, 2.4, mat="paint_teal", y0=0.5)
    for side in ("left", "back"):
        m.windows("window", side, 6.0, 7.0, sills(0, st, 2), 0.9, 1.6, 3.0, frame="paint_white")
    chimney(m, -4.0, -4.0, 0.8, 2 * st, 2 * st + 4.6)


@na("na-suburban-house", "Suburban house",
    "A two-storey house of the 1990s in vinyl siding, its two-car garage to the street, a gabled entry and a hipped roof.",
    "residential", years=("1990", None), storeys=2, households=1, zones=["residential"])
def suburban_house(m):
    w, d, st = 15.0, 13.0, 2.9
    hw, hd = w / 2, d / 2
    block(m, "na_siding_beige", 9.0, 11.0, 0.0, 2 * st, cx=-3.0, cz=-1.0)
    block(m, "na_siding_beige", 6.0, 7.0, 0.0, st, cx=4.5, cz=3.0)  # the garage, forward
    m.gable_roof("na_shingle_brown", -7.9, 1.9, -6.9, 4.9, 2 * st, 2.8, along="x", hip=2.0)
    m.gable_roof("na_shingle_brown", 1.3, hw + 0.3, -0.7, hd + 0.3, st, 2.2, along="z")
    garage_doors(m, hw, hd, [4.5], width=4.9)
    m.box("na_siding_white", -2.5, -0.5, 0.0, 2 * st - 0.4, 4.5, 4.9)  # the tall entry
    m.gable_roof("na_shingle_brown", -2.7, -0.3, 4.5, 5.2, 2 * st - 0.4, 1.2, along="z")
    m.box("door", -1.9, -1.1, 0.0, 2.3, 4.9, 4.95)
    m.box("window", -2.0, -1.0, 3.2, 4.8, 4.9, 4.95)
    for x in (-6.0, -4.0):
        for y in sills(0, st, 2):
            m.box("window", x - 0.5, x + 0.5, y, y + 1.4, 4.5, 4.56)
    m.windows("window", "back", hw, hd, sills(0, st, 2), 1.0, 1.4, 3.0)
    driveway(m, 2.0, 7.0, hd, hd + 0.01)
    lawn(m, 7.0, 2.0, cx=-4.0, cz=hd - 1.0)


@na("na-mobile-home", "Single-wide mobile home",
    "A single-wide manufactured home on blocks, in white and blue siding with a skirt and wooden steps to its door.",
    "residential", years=("1960", None), storeys=1, households=1, zones=["residential"], basement_levels=0, depth_m=0.6)
def mobile_home(m):
    w, d = 4.3, 22.0
    m.box("paint_grey", -w / 2 + 0.05, w / 2 - 0.05, 0.0, 0.7, -d / 2, d / 2)  # skirt
    m.box("paint_white", -w / 2, w / 2, 0.7, 3.4, -d / 2, d / 2)
    m.box("na_siding_blue", -w / 2 - 0.01, w / 2 + 0.01, 0.7, 1.4, -d / 2 - 0.01, d / 2 + 0.01)
    m.gable_roof("paint_silver", -w / 2 - 0.1, w / 2 + 0.1, -d / 2 - 0.1, d / 2 + 0.1, 3.4, 0.4, along="z")
    m.windows("window", "right", w / 2, d / 2, [1.6], 1.2, 1.0, 3.2)
    m.windows("window", "left", w / 2, d / 2, [1.6], 1.2, 1.0, 4.0)
    m.box("door", w / 2, w / 2 + 0.05, 0.7, 2.7, 3.0, 3.9)
    m.box("timber", w / 2, w / 2 + 1.2, 0.0, 0.7, 2.8, 4.1)  # steps
    m.box("window", -0.6, 0.6, 1.6, 2.6, d / 2, d / 2 + 0.05)


# =============================================================================
# Homes, medium density
# =============================================================================

@na("na-brownstone", "Brownstone",
    "A four-storey brownstone row house: a high stoop to the parlour floor, tall windows with stone hoods and a heavy cornice; built in rows.",
    "residential", years=("1860", "1910"), storeys=4, households=3, zones=["residential"])
def brownstone(m):
    w, d, st = 8.0, 15.0, 3.4
    hw, hd = w / 2, d / 2
    h = 4 * st + 0.6
    block(m, "na_brownstone", w, d, 0.0, h)
    m.box("na_brownstone", -hw, hw, 0.0, 1.8, hd, hd + 0.02)
    for y in [1.8 + 0.6] + [1.8 + st * k + 0.6 for k in range(1, 4)]:
        for x in (-2.6, -0.4, 2.0):
            if y < 3 and x == 2.0:
                continue
            m.box("window", x - 0.55, x + 0.55, y, y + 2.0, hd, hd + 0.06)
            m.box("na_greystone", x - 0.75, x + 0.75, y + 2.0, y + 2.3, hd, hd + 0.15)  # hoods
    for k in range(9):  # the stoop
        m.box("na_brownstone", 1.2, 2.8, 0.0, 0.2 * (k + 1), hd + 3.6 - k * 0.4, hd + 4.0 - k * 0.4)
    m.box("iron", 1.15, 1.2, 0.0, 2.8, hd, hd + 4.0)
    m.box("iron", 2.8, 2.85, 0.0, 2.8, hd, hd + 4.0)
    m.box("door", 1.4, 2.6, 1.8, 4.6, hd, hd + 0.08)
    m.box("window", -3.0, -0.2, 0.3, 1.3, hd, hd + 0.06)  # the garden-level windows
    cornice(m, w, d, h - 0.6, mat="paint_black", out=0.6, h=0.8, sides="front")
    m.windows("window", "back", hw, hd, [0.9 + st * k for k in range(4)], 1.0, 1.8, 2.4)
    flat_roof(m, w, d, h, mat="concrete_dark", parapet=0.3)


@na("na-triple-decker", "Three-decker",
    "A New England three-decker: three flats stacked one per floor in a timber house, with porches stacked across the front and a flat roof.",
    "residential", years=("1890", "1930"), storeys=3, households=3, zones=["residential"])
def triple_decker(m):
    w, d, st = 8.5, 17.0, 3.1
    hw, hd = w / 2, d / 2
    h = 3 * st + 0.5
    block(m, "na_siding_butter", w, 15.0, 0.0, h, cz=-1.0)
    siding_lines(m, w, 15.0, 0.4, h, "trim_white", every=0.5, cz=-1.0)
    for k in range(3):  # the stacked porches
        y = 0.5 + k * st
        m.box("timber", -hw, hw, y - 0.2, y, hd - 2.0, hd)
        m.box("trim_white", -hw, hw, y + 0.95, y + 1.05, hd - 0.15, hd)
        for x in (-hw + 0.15, 0.0, hw - 0.15):
            m.box("trim_white", x - 0.1, x + 0.1, y, y + st - 0.2, hd - 0.25, hd - 0.05)
    m.box("na_siding_butter", -hw, hw, 3 * st + 0.3, h, hd - 2.0, hd)
    cornice(m, w, d, h, mat="trim_white", out=0.4, h=0.4)
    for y in sills(0.5, st, 3):
        m.box("window", -2.5, -1.3, y, y + 1.6, 6.5, 6.56)
        m.box("door", 1.0, 2.0, y - 0.9, y + 1.3, 6.5, 6.56)
    for side in ("left", "right"):
        m.windows("window", side, hw, 8.5, sills(0.5, st, 3), 0.9, 1.5, 2.6, margin=1.5)
    m.box("timber", -1.0, 1.0, 0.0, 0.5, hd, hd + 1.2)


@na("na-garden-apartments", "Garden apartments",
    "Three-storey brick walk-up apartments of the post-war years in two wings round a lawn, with flat roofs and plain entrances.",
    "residential", years=("1945", "1975"), storeys=3, households=24, zones=["residential"])
def garden_apartments(m):
    d, st = 18.0, 3.0
    h = 3 * st
    for cx in (-11.0, 11.0):
        block(m, "brick_red", 8.0, d, 0.0, h, cx=cx)
        flat_roof(m, 8.0, d, h, mat="concrete_dark", parapet=0.5, cx=cx)
    block(m, "brick_red", 14.0, 8.0, 0.0, h, cz=-5.0)
    flat_roof(m, 14.0, 8.0, h, mat="concrete_dark", parapet=0.5, cz=-5.0)
    lawn(m, 14.0, 9.0, cz=4.5)
    for cx in (-11.0, 11.0):
        for y in sills(0, st, 3):
            for z in (-6.0, -2.0, 2.0, 6.0):
                for sx in (-1, 1):
                    x = cx + sx * 4.0
                    m.box("window", min(x, x + sx * 0.06), max(x, x + sx * 0.06), y, y + 1.3, z - 0.6, z + 0.6)
            for x in (cx - 2.0, cx + 2.0):
                m.box("window", x - 0.6, x + 0.6, y, y + 1.3, d / 2, d / 2 + 0.06)
        m.box("trim_white", cx - 1.0, cx + 1.0, 0.0, 2.6, -9.06, -9.0)
    for y in sills(0, st, 3):
        for x in (-4.5, -1.5, 1.5, 4.5):
            m.box("window", x - 0.6, x + 0.6, y, y + 1.3, -1.0, -0.94)
            m.box("window", x - 0.6, x + 0.6, y, y + 1.3, -9.06, -9.0)
    for x in (-3.0, 3.0):
        m.box("trim_white", x - 0.9, x + 0.9, 0.0, 2.5, -0.98, -0.9)
        m.box("trim_white", x - 1.2, x + 1.2, 2.5, 2.7, -0.98, 0.2)


@na("na-townhouse-row", "Townhouse row",
    "Four three-storey townhouses of the 1990s and later, each with a garage at the front, siding above and a gable over each bay.",
    "residential", years=("1995", None), storeys=3, households=4, zones=["residential"])
def townhouse_row(m):
    w, d, st = 24.0, 12.0, 3.0
    hw, hd = w / 2, d / 2
    mats = ("na_siding_grey", "na_siding_beige", "na_siding_sage", "na_siding_beige")
    for i in range(4):
        x0 = -hw + i * 6.0
        block(m, mats[i], 6.0, d, 0.0, 3 * st, cx=x0 + 3.0)
        m.gable_roof("na_shingle", x0, x0 + 6.0, -hd - 0.3, hd + 0.3, 3 * st, 2.0, along="z")
        m.box("concrete_light", x0 + 0.5, x0 + 3.5, 0.0, 2.2, hd, hd + 0.06)  # garage door
        m.box("door", x0 + 4.3, x0 + 5.3, 0.0, 2.2, hd, hd + 0.08)
        for y in sills(0, st, 3)[1:]:
            m.box("window", x0 + 0.8, x0 + 5.2, y, y + 1.4, hd, hd + 0.06)
        m.windows("window", "back", hw, hd, sills(0, st, 3), 1.2, 1.4, 3.0)
    driveway(m, -hw, hw, hd, hd + 0.01)


# =============================================================================
# Apartments and towers
# =============================================================================

@na("na-courtyard-apartments", "Courtyard apartments",
    "A six-storey pre-war brick apartment building in a U round an entrance court, with stone trim, a cornice and a water tank on the roof.",
    "residential", years=("1905", "1940"), storeys=6, households=70, zones=["residential"])
def courtyard_apartments(m):
    d, st = 30.0, 3.2
    h = 6 * st + 0.8
    for cx in (-16.0, 16.0):
        block(m, "brick_brown", 13.0, d, 0.0, h, cx=cx)
        cornice(m, 13.0, d, h, mat="na_limestone", out=0.4, h=0.6, cx=cx)
    block(m, "brick_brown", 19.0, 12.0, 0.0, h, cz=-9.0)
    cornice(m, 19.0, 12.0, h, mat="na_limestone", out=0.4, h=0.6, cz=-9.0)
    for y in sills(0, st, 6):
        for cx in (-16.0, 16.0):
            for x in (cx - 4.5, cx - 1.5, cx + 1.5, cx + 4.5):
                m.box("window", x - 0.55, x + 0.55, y, y + 1.6, d / 2, d / 2 + 0.06)
                m.box("window", x - 0.55, x + 0.55, y, y + 1.6, -d / 2 - 0.06, -d / 2)
            for z in range(-12, 15, 3):
                for sx in (-1, 1):
                    x = cx + sx * 6.5
                    m.box("window", min(x, x + sx * 0.06), max(x, x + sx * 0.06), y, y + 1.6, z - 0.55, z + 0.55)
        for x in range(-8, 9, 3):
            m.box("window", x - 0.55, x + 0.55, y, y + 1.6, -3.06, -3.0)
            m.box("window", x - 0.55, x + 0.55, y, y + 1.6, -d / 2 - 0.06, -d / 2)
    m.box("na_limestone", -2.0, 2.0, 0.0, 3.6, -3.1, -2.9)
    m.box("door", -1.0, 1.0, 0.0, 2.8, -2.92, -2.86)
    lawn(m, 19.0, 18.0, cz=6.0)
    water_tank(m, 16.0, -8.0, h + 0.6)


@na("na-midrise-condo", "Mid-rise condominium",
    "A twelve-storey condominium of brick and glass with stacked balconies, shops in its base and a parking garage below.",
    "residential", years=("2000", None), storeys=12, households=110, jobs=10, zones=["residential"], basement_levels=2)
def midrise_condo(m):
    w, d, st = 34.0, 22.0, 3.2
    hw, hd = w / 2, d / 2
    h = 12 * st + 0.6
    block(m, "glass", w, d, 0.0, 4.2)
    block(m, "na_brick_tan", w, d, 4.2, h)
    for k in range(1, 12):  # stacked balconies on the front
        y = 4.2 + (k - 1) * st + 0.0
        for x in (-12.0, -4.0, 4.0, 12.0):
            m.box("concrete_light", x - 2.2, x + 2.2, y + st - 0.15, y + st, hd, hd + 1.6)
            m.box("glass", x - 2.2, x + 2.2, y + st, y + st + 1.0, hd + 1.55, hd + 1.6)
    m.windows("window", "front", hw, hd, [4.2 + k * st + 0.4 for k in range(11)], 2.6, 2.2, 4.0)
    m.windows("window", "back", hw, hd, [4.2 + k * st + 0.5 for k in range(11)], 1.6, 1.8, 3.2)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, [4.2 + k * st + 0.5 for k in range(11)], 1.6, 1.8, 3.2)
    flat_roof(m, w, d, h, mat="concrete_dark", parapet=0.6)
    rooftop_units(m, w, d, h, count=3)


@na("na-tower-in-park", "Tower in the park",
    "A fourteen-storey cross-plan brick public housing tower of the 1950s, standing on lawns with plain steel windows.",
    "residential", years=("1950", "1975"), storeys=14, households=130, zones=["residential"])
def tower_in_park(m):
    st = 2.9
    h = 14 * st + 1.6
    block(m, "brick_red", 26.0, 11.0, 0.0, h)
    block(m, "brick_red", 11.0, 26.0, 0.0, h)
    for w, d in ((26.0, 11.0), (11.0, 26.0)):
        window_bands(m, w, d, 0.0, st, 14, sill=0.9, height=1.4)
        mullions(m, w, d, 0.0, 14 * st, 2.2, "brick_red", proud=0.08, t=0.9)
    flat_roof(m, 26.0, 11.0, h, parapet=0.4)
    flat_roof(m, 11.0, 26.0, h, parapet=0.4)
    m.box("brick_red", -2.0, 2.0, h, h + 2.6, -2.0, 2.0)  # the lift motor room
    lawn(m, 28.0, 28.0)


@na("na-glass-condo-tower", "Glass condominium tower",
    "A slender 38-storey glass point tower of flats on a podium of townhouses, the tall, thin type of the West Coast's downtowns.",
    "residential", years=("1990", None), storeys=38, households=280, jobs=8, zones=["residential"], basement_levels=4)
def glass_condo_tower(m):
    w, st = 28.0, 3.0
    t = 22.0
    block(m, "na_brick_tan", w, w, 0.0, 9.0)  # the townhouse podium
    m.windows("window", "front", w / 2, w / 2, [0.9, 3.9, 6.6], 1.6, 1.8, 3.0)
    m.windows("window", "back", w / 2, w / 2, [0.9, 3.9, 6.6], 1.6, 1.8, 3.0)
    flat_roof(m, w, w, 9.0, mat="concrete_light", parapet=0.3)
    top = 9.0 + 36 * st
    block(m, "na_curtain", t, t, 9.0, top)
    bands(m, t, t, 9.0 + st - 0.25, st, 36, "concrete_light", h=0.25, proud=0.6)  # the balcony slabs
    m.box("na_curtain", -t / 2 + 2.0, t / 2 - 2.0, top, top + 6.0, -t / 2 + 2.0, t / 2 - 2.0)
    flat_roof(m, t - 4.0, t - 4.0, top + 6.0, parapet=1.0)


@na("na-prewar-tower", "Pre-war apartment tower",
    "A 22-storey brick apartment tower of the 1920s and 1930s, its upper floors set back in steps under the zoning rules of the day, with a water tank on top.",
    "residential", years=("1920", "1940"), storeys=22, households=160, zones=["residential"], basement_levels=2)
def prewar_tower(m):
    st = 3.2
    tiers = ((32.0, 28.0, 15), (24.0, 22.0, 4), (16.0, 14.0, 3))
    y = 0.0
    for w, d, n in tiers:
        block(m, "brick_brown", w, d, y, y + n * st)
        window_bands(m, w, d, y, st, n, sill=0.8, height=1.7)
        mullions(m, w, d, y, y + n * st, 2.4, "brick_brown", proud=0.08, t=1.2)
        m.box("na_limestone", -w / 2 - 0.2, w / 2 + 0.2, y + n * st - 0.5, y + n * st + 0.3, -d / 2 - 0.2, d / 2 + 0.2)
        y += n * st
    m.box("na_limestone", -16.2, 16.2, 0.0, 4.0, -14.2, 14.2)  # the stone base
    m.box("door", -1.5, 1.5, 0.0, 3.2, 14.2, 14.3)
    water_tank(m, 0.0, 0.0, y + 0.3, r=2.6, h=4.2)


@na("na-concrete-rental-tower", "Concrete rental tower",
    "A 30-storey concrete slab tower of rental flats from the 1960s and 1970s, with a full-width balcony grid on its long faces.",
    "residential", years=("1965", "1985"), storeys=30, households=290, zones=["residential"], basement_levels=3)
def concrete_rental_tower(m):
    w, d, st = 40.0, 18.0, 2.9
    hw, hd = w / 2, d / 2
    h = 30 * st
    block(m, "concrete_light", w, d, 0.0, h)
    window_bands(m, w, d, 0.0, st, 30, sill=0.5, height=1.9)
    for k in range(1, 30):  # balcony slabs and their railings
        y = k * st
        for sz in (-1, 1):
            m.box("concrete", -hw + 0.5, hw - 0.5, y - 0.18, y, *sorted((sz * hd, sz * (hd + 1.5))))
            m.box("concrete_light", -hw + 0.5, hw - 0.5, y, y + 1.0, *sorted((sz * (hd + 1.4), sz * (hd + 1.5))))
    for k in range(1, 10):  # the dividing walls between balconies
        x = -hw + k * w / 10
        for sz in (-1, 1):
            m.box("concrete", x - 0.1, x + 0.1, st, h, *sorted((sz * hd, sz * (hd + 1.5))))
    for sx in (-1, 1):  # the end walls, blank but for a column of windows by the stair
        m.box("concrete_light", *sorted((sx * hw, sx * (hw + 0.05))), 0.0, h, -hd + 0.05, hd - 0.05)
    m.box("concrete_dark", -4.0, 4.0, h, h + 3.0, -3.0, 3.0)


# =============================================================================
# Commercial, low and medium
# =============================================================================

@na("na-strip-mall", "Strip mall",
    "A single-storey row of six shops behind a parking lot, under a continuous canopy with blank sign boards.",
    "commercial", years=("1955", None), storeys=1, jobs=30, visitors=120, zones=["commercial"], basement_levels=0, depth_m=0.8)
def strip_mall(m):
    w, d, h = 60.0, 18.0, 5.0
    block(m, "na_stucco", w, d, 0.0, h)
    m.box("na_stucco", -w / 2, w / 2, h, h + 1.2, d / 2 - 0.3, d / 2)  # the parapet hiding the roof
    m.box("canopy_white", -w / 2, w / 2, 3.2, 3.5, d / 2, d / 2 + 2.5)
    for k in range(10):
        x = -w / 2 + 0.3 + k * (w - 0.6) / 9
        m.box("paint_white", x - 0.15, x + 0.15, 0.0, 3.2, d / 2 + 2.2, d / 2 + 2.5)
    for i in range(6):
        x0 = -w / 2 + i * 10.0
        m.box("glass", x0 + 0.6, x0 + 9.4, 0.0, 3.0, d / 2, d / 2 + 0.06)
        m.box("door", x0 + 4.4, x0 + 5.6, 0.0, 2.4, d / 2 + 0.06, d / 2 + 0.1)
        m.box("na_sign_board", x0 + 1.5, x0 + 8.5, 3.6, 4.6, d / 2 + 0.05, d / 2 + 0.2)
    flat_roof(m, w, d, h, mat="concrete_dark", parapet=0.2)
    rooftop_units(m, w, d - 4.0, h + 0.2, count=4)


@na("na-gas-station", "Gas station",
    "A gas station: four pump islands under a flat canopy and a small convenience store behind them.",
    "commercial", years=("1950", None), storeys=1, jobs=8, visitors=40, zones=["commercial"], basement_levels=1, depth_m=4.0)
def gas_station(m):
    block(m, "na_stucco", 18.0, 10.0, 0.0, 4.5, cz=-7.5)
    m.box("glass", -7.0, 7.0, 0.0, 3.0, -2.5, -2.44)
    m.box("door", -1.0, 1.0, 0.0, 2.4, -2.44, -2.4)
    m.box("na_sign_red", -9.0, 9.0, 4.0, 4.6, -2.5, -2.3)
    flat_roof(m, 18.0, 10.0, 4.5, parapet=0.4, cz=-7.5)
    m.box("asphalt", -15.0, 15.0, 0.0, 0.03, -2.5, 12.5)
    m.box("canopy_white", -12.0, 12.0, 5.0, 5.9, 0.5, 11.5)
    m.box("na_sign_red", -12.05, 12.05, 5.3, 5.6, 0.45, 11.55)
    for x in (-7.5, -2.5, 2.5, 7.5):
        m.box("concrete_light", x - 0.6, x + 0.6, 0.0, 0.25, 2.0, 10.0)
        for z in (4.0, 8.0):
            m.box("paint_white", x - 0.35, x + 0.35, 0.25, 1.9, z - 0.3, z + 0.3)  # pumps
            m.box("na_sign_blue", x - 0.36, x + 0.36, 1.4, 1.7, z - 0.31, z + 0.31)
        m.box("paint_silver", x - 0.2, x + 0.2, 0.25, 5.0, 6.0 - 0.2, 6.0 + 0.2)
    pole_sign(m, 13.5, 11.5, 9.0, w=3.0, sh=2.4)


@na("na-diner", "Stainless diner",
    "A stainless-steel diner built like a railroad dining car, with a long counter, booths along its windows and a neon-edged sign.",
    "commercial", years=("1935", None), storeys=1, jobs=10, visitors=60, zones=["commercial"], basement_levels=0, depth_m=0.8)
def diner(m):
    L, D = 18.0, 7.0
    m.box("concrete_light", -L / 2, L / 2, 0.0, 0.8, -D / 2, D / 2)
    m.box("livery_stainless", -L / 2, L / 2, 0.8, 1.6, -D / 2, D / 2)
    m.box("glass", -L / 2 + 0.3, L / 2 - 0.3, 1.6, 2.6, -D / 2 - 0.02, D / 2 + 0.02)
    m.box("livery_stainless", -L / 2, L / 2, 2.6, 3.4, -D / 2, D / 2)
    for k in range(1, 15):
        x = -L / 2 + 0.3 + k * (L - 0.6) / 15
        m.box("livery_stainless", x - 0.06, x + 0.06, 1.6, 2.6, -D / 2 - 0.03, D / 2 + 0.03)
    for y in (1.0, 1.2, 1.4):
        m.box("na_sign_red", -L / 2 - 0.02, L / 2 + 0.02, y, y + 0.05, -D / 2 - 0.02, D / 2 + 0.02)
    m.gable_roof("paint_silver", -L / 2 - 0.2, L / 2 + 0.2, -D / 2 - 0.2, D / 2 + 0.2, 3.4, 0.8, along="x")
    m.box("livery_stainless", -2.0, 2.0, 0.0, 3.0, D / 2, D / 2 + 2.0)  # the vestibule
    m.box("glass", -1.0, 1.0, 0.8, 2.8, D / 2 + 2.0, D / 2 + 2.04)
    for k in range(4):
        m.box("concrete_light", -1.5, 1.5, 0.0, 0.2 * (k + 1), D / 2 + 3.0 - k * 0.3, D / 2 + 3.3 - k * 0.3)
    m.box("na_sign_red", -4.0, 4.0, 4.3, 5.2, -0.1, 0.1)  # the roof sign, blank
    m.box("paint_silver", -0.1, 0.1, 3.9, 4.3, -0.1, 0.1)
    m.box("asphalt", -L / 2 - 1.0, L / 2 + 1.0, 0.0, 0.03, D / 2, D / 2 + 3.5)


@na("na-drive-through", "Drive-through restaurant",
    "A fast-food restaurant with a drive-through lane round it, a menu board, a mansard canopy and a tall blank pole sign.",
    "commercial", years=("1955", None), storeys=1, jobs=25, visitors=80, zones=["commercial"], basement_levels=0, depth_m=0.8)
def drive_through(m):
    w, d, h = 16.0, 11.0, 4.2
    block(m, "na_brick_tan", w, d, 0.0, h, cx=-1.0, cz=-1.0)
    m.mansard("na_sign_red", -9.5, 7.5, -7.0, 5.0, h, 1.6, 1.0)
    m.box("glass", -8.0, 6.0, 0.4, 2.8, 4.5, 4.56)
    m.box("door", 3.6, 5.0, 0.0, 2.4, 4.56, 4.6)
    m.box("glass", 7.0, 7.06, 1.0, 2.0, -3.0, -1.6)  # the pick-up window
    m.box("asphalt", -10.0, 10.0, 0.0, 0.03, -7.0, 7.0)
    m.box("paint_black", 8.8, 9.2, 0.0, 2.0, 2.0, 4.0)  # the menu board
    m.box("na_sign_board", 8.75, 8.8, 0.8, 2.0, 2.1, 3.9)
    pole_sign(m, -8.5, 6.0, 12.0, w=3.0, sh=2.2)
    rooftop_units(m, 8.0, 4.0, h + 1.6, count=1, cx=-1.0, cz=-1.0)


@na("na-motel", "Motel",
    "A two-storey roadside motel in an L, its room doors opening onto outside walkways and a balcony, the office at the corner and parking in front.",
    "commercial", years=("1950", None), storeys=2, jobs=12, visitors=60, zones=["commercial"], basement_levels=0, depth_m=0.8)
def motel(m):
    st = 2.9
    h = 2 * st
    block(m, "na_stucco", 36.0, 9.0, 0.0, h, cx=2.0, cz=-2.5)
    block(m, "na_stucco", 9.0, 14.0, 0.0, h, cx=-16.0, cz=0.0)
    m.box("concrete_light", -11.5, 20.0, st - 0.2, st, 2.0, 4.0)  # the balcony walkway
    m.box("iron", -11.5, 20.0, st + 0.9, st + 1.0, 3.9, 4.0)
    for x in range(-10, 20, 4):
        m.box("paint_white", x - 0.1, x + 0.1, 0.0, st, 3.8, 4.0)
        for y in (0.0, st):
            m.box("paint_teal", x + 0.4, x + 1.3, y, y + 2.1, 2.0, 2.05)
            m.box("window", x + 1.8, x + 3.4, y + 0.9, y + 2.0, 2.0, 2.05)
    m.box("glass", -19.0, -13.0, 0.0, 2.8, 7.0, 7.06)  # the office
    flat_roof(m, 36.0, 9.0, h, parapet=0.4, cx=2.0, cz=-2.5)
    flat_roof(m, 9.0, 14.0, h, parapet=0.4, cx=-16.0)
    m.box("asphalt", -11.5, 20.0, 0.0, 0.03, 4.0, 7.0)
    pole_sign(m, -19.0, 9.0, 7.0, w=2.0, sh=2.5, mat="na_turquoise")


@na("na-supermarket", "Suburban supermarket",
    "A suburban supermarket: a long low box with a glazed entrance under a tall front parapet, trolley bays and loading docks behind.",
    "commercial", years=("1950", None), storeys=1, jobs=90, visitors=400, zones=["commercial"], basement_levels=0, depth_m=0.8)
def supermarket(m):
    w, d, h = 60.0, 45.0, 7.0
    block(m, "na_tilt_up", w, d, 0.0, h)
    m.box("na_brick_tan", -w / 2, w / 2, 0.0, h + 2.5, d / 2 - 0.4, d / 2)
    m.box("glass", -12.0, 12.0, 0.0, 4.0, d / 2, d / 2 + 0.06)
    m.box("canopy_white", -14.0, 14.0, 4.0, 4.4, d / 2, d / 2 + 3.0)
    m.box("na_sign_board", -9.0, 9.0, 5.2, 8.4, d / 2, d / 2 + 0.15)
    for x in (-20.0, -10.0, 10.0, 20.0):
        m.box("paint_grey", x - 3.0, x + 3.0, 0.0, 4.5, -d / 2 - 0.06, -d / 2)
    flat_roof(m, w, d, h, parapet=0.4)
    rooftop_units(m, w, d, h + 0.4, count=5)


@na("na-car-dealership", "Car dealership",
    "A glass showroom for new cars with service bays behind, and the lot in front lined with cars under flags.",
    "commercial", years=("1950", None), storeys=1, jobs=45, visitors=60, zones=["commercial"], basement_levels=0, depth_m=0.8)
def car_dealership(m):
    block(m, "glass", 24.0, 14.0, 0.0, 7.0, cx=-6.0, cz=-2.0)
    m.box("paint_silver", -18.0, 6.0, 7.0, 8.0, -9.0, 5.0)
    m.box("na_sign_board", -12.0, 0.0, 7.0, 8.0, 5.0, 5.12)
    block(m, "na_metal_tan", 14.0, 20.0, 0.0, 6.5, cx=12.0, cz=-5.0)
    for z in (-12.0, -7.0, -2.0):
        m.box("paint_grey", 19.0, 19.06, 0.0, 4.5, z - 1.8, z + 1.8)
    m.box("asphalt", -20.0, 5.0, 0.0, 0.03, 5.0, 15.0)
    parked_cars(m, -17.0, 9.0, 8, dx=2.8)
    parked_cars(m, -17.0, 13.2, 8, dx=2.8)
    for x in (-19.0, -10.0, 0.0):
        flagpole(m, x, 14.8, 8.0)


@na("na-big-box-store", "Big-box store",
    "A windowless big-box store of tilt-up concrete, a tall entrance vestibule in the middle of its front, garden centre fencing at one end.",
    "commercial", years=("1985", None), storeys=1, jobs=250, visitors=900, zones=["commercial"], basement_levels=0, depth_m=0.8)
def big_box_store(m):
    w, d, h = 100.0, 72.0, 9.0
    hw, hd = w / 2, d / 2
    block(m, "na_tilt_up", w, d, 0.0, h)
    for k in range(1, 11):
        x = -hw + k * w / 11
        m.box("concrete", x - 0.15, x + 0.15, 0.0, h, hd, hd + 0.05)
    m.box("na_metal_blue", -10.0, 10.0, 0.0, h + 3.0, hd, hd + 4.0)  # the vestibule
    m.box("glass", -7.0, 7.0, 0.0, 4.5, hd + 4.0, hd + 4.06)
    m.box("na_sign_board", -8.0, 8.0, h - 1.0, h + 2.5, hd + 4.0, hd + 4.15)
    m.box("fence", hw - 18.0, hw - 0.05, 0.0, 4.0, hd - 0.05, hd)
    for x in (-36.0, -22.0, 22.0):
        m.box("paint_grey", x - 2.0, x + 2.0, 0.0, 4.0, -hd - 0.06, -hd)
    flat_roof(m, w, d, h, parapet=0.6)
    rooftop_units(m, w, d, h, count=8)


# =============================================================================
# Offices
# =============================================================================

@na("na-office-park", "Suburban office building",
    "A three-storey suburban office building wrapped in mirrored glass, set among lawns and its parking lot.",
    "office", years=("1975", None), storeys=3, jobs=250, zones=["commercial"], basement_levels=0, depth_m=0.8)
def office_park(m):
    w, d, st = 44.0, 28.0, 4.0
    h = 3 * st
    block(m, "na_mirror", w, d, 0.0, h)
    bands(m, w, d, st - 0.5, st, 2, "concrete_light", h=0.8)
    m.box("concrete_light", -6.0, 6.0, 0.0, h + 1.0, d / 2, d / 2 + 2.0)  # the entrance
    m.box("glass", -4.0, 4.0, 0.0, 3.5, d / 2 + 2.0, d / 2 + 2.06)
    flat_roof(m, w, d, h, parapet=1.0)
    rooftop_units(m, w, d, h + 1.0, count=3)


@na("na-midcentury-office", "Mid-century office building",
    "A twelve-storey International Style office slab, a curtain wall of glass and dark spandrels on thin mullions, standing back on an open plaza.",
    "office", years=("1950", "1975"), storeys=12, jobs=600, zones=["commercial"], basement_levels=2)
def midcentury_office(m):
    w, d, st = 33.0, 22.0, 3.8
    h = 12 * st
    m.box("paving", -w / 2 - 2.0, w / 2 + 2.0, 0.0, 0.1, -d / 2, d / 2 + 2.0)
    block(m, "na_curtain_dark", w - 4.0, d - 4.0, 0.0, 4.5)  # the recessed lobby
    block(m, "na_curtain", w, d, 4.5, h)
    bands(m, w, d, 4.5 + st - 1.1, st, 11, "paint_black", h=1.1, proud=0.03)
    mullions(m, w, d, 4.5, h, 1.5, "paint_silver")
    for x in (-w / 2 + 0.4, -w / 4, 0.0, w / 4, w / 2 - 0.4):
        for z in (-d / 2 + 0.4, d / 2 - 0.4):
            m.box("paint_silver", x - 0.3, x + 0.3, 0.0, 4.5, z - 0.3, z + 0.3)  # pilotis
    flat_roof(m, w, d, h, mat="paint_black", parapet=0.8)
    m.box("paint_black", -5.0, 5.0, h, h + 3.5, -4.0, 4.0)


@na("na-art-deco-office", "Art Deco office building",
    "A sixteen-storey Art Deco office building of buff brick in setbacks, its piers running unbroken to a stepped top.",
    "office", years=("1925", "1940"), storeys=16, jobs=700, zones=["commercial"], basement_levels=2)
def art_deco_office(m):
    st = 3.6
    tiers = ((30.0, 28.0, 12), (22.0, 20.0, 3), (14.0, 12.0, 1))
    y = 0.0
    for w, d, n in tiers:
        block(m, "na_brick_tan", w, d, y, y + n * st)
        window_bands(m, w, d, y, st, n, sill=0.8, height=2.2)
        mullions(m, w, d, y, y + n * st, 2.0, "na_brick_tan", proud=0.25, t=0.5)
        m.box("na_terracotta", -w / 2 - 0.1, w / 2 + 0.1, y + n * st - 0.6, y + n * st, -d / 2 - 0.1, d / 2 + 0.1)
        y += n * st
    m.box("na_limestone", -15.2, 15.2, 0.0, 7.0, -14.2, 14.2)
    m.box("door", -2.0, 2.0, 0.0, 5.0, 14.2, 14.3)
    m.box("na_terracotta", -3.0, 3.0, y, y + 3.0, -3.0, 3.0)


@na("na-glass-skyscraper", "Glass skyscraper",
    "A 52-storey glass office tower about 240 m tall to the tip of its mast, its curtain wall rising sheer from a lobby to a crown of fins hiding the plant.",
    "office", years=("1985", None), storeys=52, jobs=4000, visitors=200, zones=["commercial"], basement_levels=4)
def glass_skyscraper(m):
    w, st = 34.0, 4.2
    h = 52 * st
    block(m, "glass", w - 2.0, w - 2.0, 0.0, 9.0)
    block(m, "na_curtain_dark", w, w, 9.0, h)
    bands(m, w, w, 9.0 + st - 0.35, st, 49, "na_curtain", h=0.35, proud=0.03)
    mullions(m, w, w, 9.0, h, 3.0, "paint_silver", proud=0.08, t=0.15)
    for k in range(12):  # the crown's fins
        a = 2 * math.pi * k / 12
        x, z = math.cos(a) * (w / 2 - 1.0), math.sin(a) * (w / 2 - 1.0)
        m.box("paint_silver", x - 0.4, x + 0.4, h, h + 18.0, z - 0.4, z + 0.4)
    m.box("paint_black", -w / 2 + 3.0, w / 2 - 3.0, h, h + 12.0, -w / 2 + 3.0, w / 2 - 3.0)
    m.frustum("paint_silver", 0, 0, 0.6, 0.15, h + 12.0, h + 22.0, seg=6)  # the mast


@na("na-art-deco-skyscraper", "Art Deco skyscraper",
    "A 45-storey Art Deco skyscraper about 190 m tall, rising in setbacks to a stepped crown of stainless steel and a spire.",
    "office", years=("1928", None), storeys=45, jobs=3000, visitors=150, zones=["commercial"], basement_levels=3)
def art_deco_skyscraper(m):
    st = 3.7
    tiers = ((34.0, 34.0, 20), (28.0, 28.0, 12), (22.0, 22.0, 8), (15.0, 15.0, 5))
    y = 0.0
    for w, d, n in tiers:
        block(m, "na_limestone", w, d, y, y + n * st)
        window_bands(m, w, d, y, st, n, sill=0.6, height=2.4)
        mullions(m, w, d, y, y + n * st, 1.8, "na_limestone", proud=0.3, t=0.55)
        m.box("na_terracotta", -w / 2 - 0.15, w / 2 + 0.15, y + n * st - 0.8, y + n * st, -d / 2 - 0.15, d / 2 + 0.15)
        y += n * st
    for k in range(4):  # the stepped stainless crown
        s = 13.0 - k * 3.0
        m.box("livery_stainless", -s / 2, s / 2, y + k * 3.5, y + (k + 1) * 3.5, -s / 2, s / 2)
    y += 14.0
    m.frustum("livery_stainless", 0, 0, 1.5, 0.05, y, y + 9.0, seg=8)  # the spire, in the tower's 190 m


# =============================================================================
# Mixed use
# =============================================================================

@na("na-main-street-block", "Main Street block",
    "A two-storey brick commercial block on Main Street: a shopfront with a transom and recessed door, offices or a flat above, a corbelled cornice; built in rows.",
    "residential", years=("1880", "1930"), storeys=2, households=2, jobs=8, zones=["mixed"])
def main_street_block(m):
    w, d = 12.0, 20.0
    hw, hd = w / 2, d / 2
    h = 8.4
    block(m, "brick_red", w, d, 0.0, h)
    m.box("glass", -hw + 0.4, hw - 0.4, 0.4, 3.0, hd, hd + 0.06)
    m.box("glass", -hw + 0.4, hw - 0.4, 3.2, 3.8, hd, hd + 0.06)  # the transom
    m.box("door", -0.7, 0.7, 0.0, 2.8, hd - 1.0, hd - 0.95)
    m.box("paint_black", -hw, hw, 0.0, 0.4, hd, hd + 0.08)
    m.box("awning_green", -hw + 0.2, hw - 0.2, 2.9, 3.0, hd, hd + 1.8)
    m.box("na_sign_board", -hw + 0.5, hw - 0.5, 4.0, 4.8, hd, hd + 0.1)
    for x in (-3.6, -1.2, 1.2, 3.6):
        m.box("window", x - 0.5, x + 0.5, 5.2, 7.2, hd, hd + 0.06)
        m.box("na_limestone", x - 0.6, x + 0.6, 7.2, 7.45, hd, hd + 0.12)
    cornice(m, w, d, h, mat="brick_red", out=0.5, h=0.8, sides="front")
    m.box("paint_black", -hw, hw, h + 0.8, h + 1.0, hd, hd + 0.55)
    m.windows("window", "back", hw, hd, [1.0, 5.2], 1.0, 1.6, 3.0)
    flat_roof(m, w, d, h, parapet=0.4)


@na("na-corner-tenement", "Corner tenement",
    "A five-storey brick walk-up on a corner: a corner store under flats, fire escapes zigzagging down the street front and a pressed-metal cornice.",
    "residential", years=("1880", "1920"), storeys=5, households=16, jobs=10, zones=["mixed"])
def corner_tenement(m):
    w, d, st = 15.0, 25.0, 3.2
    hw, hd = w / 2, d / 2
    h = 5 * st + 0.6
    block(m, "brick_brown", w, d, 0.0, h)
    m.box("glass", -hw + 0.5, hw - 0.5, 0.4, 3.0, hd, hd + 0.06)
    m.box("glass", hw, hw + 0.06, 0.4, 3.0, hd - 10.0, hd - 0.5)
    m.box("door", hw - 1.6, hw - 0.4, 0.0, 2.6, hd + 0.06, hd + 0.1)
    m.box("awning_red", -hw, hw, 2.9, 3.0, hd, hd + 1.6)
    m.windows("window", "front", hw, hd, sills(st, st, 4), 1.0, 1.7, 2.4, frame="na_limestone")
    m.windows("window", "right", hw, hd, sills(st, st, 4), 1.0, 1.7, 2.6, frame="na_limestone")
    m.windows("window", "back", hw, hd, sills(0, st, 5), 1.0, 1.6, 3.0)
    fire_escape(m, hw, hd, -6.0, -1.5, [st * k + 0.1 for k in range(1, 5)])
    cornice(m, w, d, h - 0.6, mat="paint_grey", out=0.7, h=0.9)


@na("na-podium-apartments", "Podium apartments",
    "A five-over-one: four storeys of timber-framed flats in mixed cladding over a concrete podium of shops and parking, the newest Main Street type.",
    "residential", years=("2005", None), storeys=5, households=24, jobs=15, zones=["mixed"], basement_levels=1)
def podium_apartments(m):
    w, d, st = 18.0, 26.0, 3.1
    hw, hd = w / 2, d / 2
    block(m, "concrete", w, d, 0.0, 4.6)
    m.box("glass", -hw + 0.5, hw - 0.5, 0.0, 3.6, hd, hd + 0.06)
    m.box("na_sign_board", -hw + 1.0, -hw + 9.0, 3.8, 4.4, hd, hd + 0.1)
    top = 4.6 + 4 * st
    mats = ("na_siding_grey", "paint_black", "na_woodgrain", "na_siding_white")
    for i in range(4):
        x0 = -hw + i * w / 4
        m.box(mats[i], x0, x0 + w / 4, 4.6, top, -hd, hd)
    m.windows("window", "front", hw, hd, sills(4.6, st, 4, sill=0.6), 1.8, 1.9, 3.0)
    m.windows("window", "back", hw, hd, sills(4.6, st, 4, sill=0.6), 1.8, 1.9, 3.0)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(4.6, st, 4, sill=0.6), 1.6, 1.9, 3.5)
    for k in range(4):
        y = 4.6 + k * st
        m.box("iron", -4.5, 4.5, y, y + 1.0, hd, hd + 1.2)
    flat_roof(m, w, d, top, mat="paint_black", parapet=0.8)


@na("na-cast-iron-loft", "Cast-iron loft building",
    "A six-storey loft building with a cast-iron front of columns and tall windows, shops at street level and lofts above.",
    "residential", years=("1860", "1900"), storeys=6, households=12, jobs=20, zones=["mixed"])
def cast_iron_loft(m):
    w, d, st = 15.0, 25.0, 3.6
    hw, hd = w / 2, d / 2
    h = 6 * st
    block(m, "brick_brown", w, d, 0.0, h)
    m.box("paint_white", -hw, hw, 0.0, h, hd - 0.05, hd + 0.05)
    for k in range(6):
        y = k * st
        m.box("glass" if k == 0 else "window", -hw + 0.4, hw - 0.4, y + 0.4, y + st - 0.5, hd + 0.05, hd + 0.1)
        for x in (-hw + 0.25, -hw / 3, hw / 3, hw - 0.25):
            m.box("paint_white", x - 0.25, x + 0.25, y, y + st, hd + 0.05, hd + 0.35)
        m.box("paint_white", -hw, hw, y + st - 0.5, y + st, hd + 0.05, hd + 0.3)
    cornice(m, w, d, h, mat="paint_white", out=0.7, h=1.0, sides="front")
    m.windows("window", "back", hw, hd, sills(0, st, 6), 1.2, 2.0, 2.8)
    flat_roof(m, w, d, h, parapet=0.3)


# =============================================================================
# Industry and logistics
# =============================================================================

@na("na-distribution-centre", "Distribution centre",
    "A tilt-up concrete warehouse with a row of dock doors along one side and trailer parking, a small office at a corner.",
    "industrial", years=("1980", None), storeys=1, jobs=120, zones=["industrial"], basement_levels=0, depth_m=0.8)
def distribution_centre(m):
    w, d, h = 110.0, 60.0, 12.0
    hw, hd = w / 2, d / 2
    block(m, "na_tilt_up", w, d, 0.0, h)
    for k in range(1, 14):
        x = -hw + k * w / 14
        m.box("concrete", x - 0.15, x + 0.15, 0.0, h, hd, hd + 0.05)
    for x in range(-48, 49, 6):  # dock doors
        m.box("paint_grey", x - 1.4, x + 1.4, 1.2, 4.2, -hd - 0.06, -hd)
        m.box("paint_black", x - 1.6, x + 1.6, 0.9, 4.5, -hd - 0.3, -hd - 0.06)
    m.box("glass", -hw + 3.0, -hw + 20.0, 0.0, 6.0, hd, hd + 0.08)
    m.box("na_metal_blue", -hw, hw, h - 1.2, h, hd, hd + 0.06)
    flat_roof(m, w, d, h, parapet=0.6)


@na("na-brick-mill", "Brick mill",
    "A four-storey red-brick mill of the industrial Northeast: long rows of big windows, a stair tower, a rooftop water tank and a tall chimney.",
    "industrial", years=("1880", "1930"), storeys=4, jobs=250, zones=["industrial"])
def brick_mill(m):
    w, d, st = 60.0, 22.0, 4.2
    hw, hd = w / 2, d / 2
    h = 4 * st
    block(m, "brick_red", w, d, 0.0, h)
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, sills(0, st, 4, sill=1.0), 1.8, 2.6, 3.0, margin=1.5)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 4, sill=1.0), 1.8, 2.6, 3.0)
    m.gable_roof("slate", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, h, 2.4, along="x")
    m.box("brick_red", -5.0, 0.0, 0.0, h + 6.0, hd, hd + 4.0)  # the stair tower
    m.pyramid_roof("slate", -5.3, 0.3, hd - 0.3, hd + 4.3, h + 6.0, 2.5)
    m.frustum("brick_red", hw - 5.0, -hd + 3.0, 1.6, 1.1, 0.0, 24.0, seg=8)  # the chimney
    water_tank(m, 15.0, 0.0, h + 1.0, r=2.4, h=4.0)


@na("na-metal-building", "Steel shop building",
    "A pre-engineered steel building for trades and light industry: ribbed metal walls, a low gable roof, roll-up doors and a small office door.",
    "industrial", years=("1960", None), storeys=1, jobs=15, zones=["industrial"], basement_levels=0, depth_m=0.8)
def metal_building(m):
    w, d, h = 30.0, 20.0, 5.5
    hw, hd = w / 2, d / 2
    block(m, "na_metal_tan", w, d, 0.0, h)
    for k in range(1, 30):
        x = -hw + k
        m.box("na_metal_tan", x - 0.05, x + 0.05, 0.0, h, hd, hd + 0.04)
    m.gable_roof("na_metal_blue", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, h, 1.3, along="x")
    for x in (-8.0, 0.0):
        m.box("paint_white", x - 2.2, x + 2.2, 0.0, 4.3, hd + 0.04, hd + 0.08)
    m.box("door", 8.0, 9.0, 0.0, 2.2, hd + 0.04, hd + 0.1)
    m.box("window", 10.0, 12.0, 1.0, 2.0, hd + 0.04, hd + 0.08)
    m.box("asphalt", -hw, hw, 0.0, 0.03, hd, hd + 8.0)


@na("na-grain-elevator", "Grain elevator",
    "A concrete grain elevator: a row of tall silos and the headhouse above them, with the spouts and a truck dump, the landmark of the prairies.",
    "industrial", years=("1910", None), storeys=6, jobs=12, zones=["industrial"])
def grain_elevator(m):
    h = 36.0
    for i in range(5):
        x = -12.0 + i * 6.0
        for z in (-3.0, 3.0):
            m.frustum("concrete_light", x, z, 3.0, 3.0, 0.0, h, seg=12)
    m.box("concrete_light", -15.0, 15.0, h, h + 1.0, -6.0, 6.0)
    m.box("concrete_light", -6.0, 3.0, h + 1.0, h + 9.0, -4.0, 4.0)  # headhouse
    m.windows("window", "front", 4.5, 4.0, [h + 3.0, h + 6.0], 1.0, 1.4, 2.5)
    m.box("concrete_light", 15.0, 22.0, 0.0, 9.0, -4.0, 4.0)  # the truck dump shed
    m.box("paint_grey", 16.0, 21.0, 0.0, 5.0, 4.0, 4.06)
    m.beam("steel", (18.0, 9.0, 0.0), (8.0, h + 1.0, 0.0), 0.8)  # the leg to the headhouse
    for x in (-12.0, 0.0, 12.0):
        m.beam("steel", (-1.5, h + 1.0, 0.0), (x, h + 0.5, -6.0), 0.15)


# =============================================================================
# Farm
# =============================================================================

@na("na-gambrel-barn", "Gambrel barn",
    "A red timber barn under a gambrel roof with white trim, a hay door high in the gable and a silo at its side.",
    "agricultural", years=("1880", None), storeys=1, jobs=2, zones=["agricultural"], basement_levels=0, depth_m=0.8)
def gambrel_barn(m):
    w, d, h = 18.0, 26.0, 4.0
    hw, hd = w / 2, d / 2
    block(m, "na_barn_red", w, d, 0.0, h, cz=-2.0)
    m.taper("na_barn_red", w, w - 6.0, h, h + 3.4, -hd - 2.0, hd - 2.0, -hd - 2.0, hd - 2.0)  # the gambrel's lower slopes, as gable ends
    m.taper("na_shingle", w + 0.6, w - 5.6, h, h + 3.4, -hd - 2.3, hd - 1.7, -hd - 2.3, hd - 1.7)
    m.gable_roof("na_shingle", -hw + 2.8, hw - 2.8, -hd - 2.3, hd - 1.7, h + 3.4, 1.6, along="z")
    m.box("trim_white", -2.5, 2.5, 0.0, 3.8, hd - 2.0, hd - 1.94)  # the big doors, with their white X braces
    m.beam("trim_white", (-2.4, 0.1, hd - 1.92), (2.4, 3.7, hd - 1.92), 0.12)
    m.beam("trim_white", (2.4, 0.1, hd - 1.92), (-2.4, 3.7, hd - 1.92), 0.12)
    m.box("na_barn_red", -2.3, 2.3, 0.1, 3.7, hd - 1.97, hd - 1.95)
    m.box("trim_white", -1.0, 1.0, h + 0.8, h + 2.6, hd - 2.0, hd - 1.94)
    m.frustum("concrete_light", hw + 3.2, -6.0, 2.6, 2.6, 0.0, 9.6, seg=10)  # the silo
    m.frustum("paint_silver", hw + 3.2, -6.0, 2.7, 0.3, 9.6, 9.8, seg=10)


@na("na-farmhouse", "Farmhouse",
    "A white two-storey I-house farmhouse, one room deep, with a porch across the front and a chimney at each gable end.",
    "agricultural", years=("1850", None), storeys=2, households=1, jobs=2, zones=["agricultural"])
def farmhouse(m):
    w, d, st = 14.0, 7.0, 2.9
    hw, hd = w / 2, d / 2
    block(m, "na_siding_white", w, d, 0.0, 2 * st)
    block(m, "na_siding_white", 5.0, 5.0, 0.0, st, cx=-3.0, cz=-5.5)  # the kitchen ell
    m.gable_roof("na_tin", -3.0 - 2.8, -3.0 + 2.8, -8.3, -3.0, st, 1.8, along="z")
    siding_lines(m, w, d, 0.4, 2 * st, "paint_silver", every=0.5)
    m.gable_roof("na_tin", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 2 * st, 2.6, along="x")
    porch(m, -hw + 0.5, hw - 0.5, hd, hd + 2.4, st - 0.2, roof="na_tin", posts=5)
    m.windows("window", "front", hw, hd, sills(0, st, 2), 0.9, 1.5, 2.8, frame="trim_white", shutters="paint_black")
    m.windows("window", "back", hw, hd, sills(0, st, 2), 0.9, 1.5, 3.2)
    front_door(m, hw, hd, 0.0, 1.0, 2.2, mat="door", y0=0.5)
    for x in (-hw + 0.5, hw - 0.5):
        chimney(m, x, 0.0, 0.9, 0.0, 2 * st + 3.5)


# =============================================================================
# Services: placed by the services of services/north-america.lua, never grown
# =============================================================================

@na("na-elementary-school", "Elementary school",
    "A one-storey brick elementary school of classroom wings round a gym, with a flagpole by its entrance and a playground behind.",
    "service", years=("1950", None), storeys=1, jobs=45, visitors=500)
def elementary_school(m):
    st = 4.0
    block(m, "brick_red", 70.0, 12.0, 0.0, st, cz=8.0)
    block(m, "brick_red", 12.0, 26.0, 0.0, st, cx=-29.0, cz=-11.0)
    block(m, "na_brick_tan", 24.0, 18.0, 0.0, 8.0, cx=8.0, cz=-7.0)  # the gym
    for cx, cz, w, d, top in ((0.0, 8.0, 70.0, 12.0, st), (-29.0, -11.0, 12.0, 26.0, st), (8.0, -7.0, 24.0, 18.0, 8.0)):
        flat_roof(m, w, d, top, parapet=0.4, cx=cx, cz=cz)
    for x in range(-32, 34, 4):
        m.box("window", x - 1.5, x + 1.5, 1.0, 3.2, 14.0, 14.06)
    m.box("glass", -4.0, 4.0, 0.0, 3.0, 14.06, 14.12)
    m.box("concrete_light", -6.0, 6.0, 3.0, 3.4, 14.0, 18.0)
    flagpole(m, 8.0, 18.0, 10.0)
    m.box("asphalt", -22.0, 0.0, 0.0, 0.03, -20.0, 0.0)  # the playground
    m.box("yellow_paint", -14.0, -8.0, 0.0, 2.5, -14.0, -12.0)


@na("na-high-school", "High school",
    "A two-storey brick high school with a gym, an auditorium with a fly tower, an entrance court and a running track behind.",
    "service", years=("1950", None), storeys=2, jobs=120, visitors=1500)
def high_school(m):
    st = 4.0
    block(m, "na_brick_tan", 90.0, 18.0, 0.0, 2 * st, cz=20.0)
    flat_roof(m, 90.0, 18.0, 2 * st, parapet=0.5, cz=20.0)
    for y in (1.0, 1.0 + st):
        for x in range(-42, 43, 4):
            m.box("window", x - 1.5, x + 1.5, y, y + 2.2, 29.0, 29.06)
    block(m, "brick_red", 36.0, 30.0, 0.0, 11.0, cx=-25.0, cz=-4.0)  # the gym
    flat_roof(m, 36.0, 30.0, 11.0, parapet=0.4, cx=-25.0, cz=-4.0)
    block(m, "brick_red", 30.0, 30.0, 0.0, 9.0, cx=20.0, cz=-4.0)  # the auditorium
    block(m, "brick_red", 16.0, 10.0, 9.0, 18.0, cx=20.0, cz=-14.0)  # its fly tower
    flat_roof(m, 30.0, 30.0, 9.0, parapet=0.4, cx=20.0, cz=-4.0)
    m.box("glass", -6.0, 6.0, 0.0, 6.0, 29.06, 29.12)
    m.box("concrete_light", -8.0, 8.0, 6.0, 6.4, 29.0, 33.0)
    m.box("asphalt", -45.0, 45.0, 0.0, 0.03, -37.0, -19.0)
    flagpole(m, 12.0, 34.0, 12.0)


@na("na-medical-clinic", "Medical clinic",
    "A single-storey medical office building of brick and tinted glass, a canopy over its drop-off and parking around it.",
    "service", years=("1960", None), storeys=1, jobs=40, visitors=150)
def medical_clinic(m):
    w, d, h = 35.0, 20.0, 4.5
    block(m, "na_brick_tan", w, d, 0.0, h)
    for x in range(-15, 16, 3):
        m.box("glass_dark", x - 1.0, x + 1.0, 0.8, 3.4, d / 2, d / 2 + 0.06)
    m.box("canopy_white", -5.0, 5.0, 3.4, 3.8, d / 2, d / 2 + 6.0)
    for x in (-4.5, 4.5):
        m.box("paint_white", x - 0.2, x + 0.2, 0.0, 3.4, d / 2 + 5.6, d / 2 + 6.0)
    m.box("na_sign_blue", -3.0, 3.0, 3.8, 4.4, d / 2 + 5.9, d / 2 + 6.0)
    flat_roof(m, w, d, h, parapet=0.5)
    rooftop_units(m, w, d, h + 0.5, count=2)


@na("na-hospital", "Hospital",
    "An eight-storey general hospital: a ward tower on a wide base, an ambulance canopy at the emergency entrance and a helipad on the roof.",
    "service", years=("1950", None), storeys=8, jobs=1200, visitors=600, basement_levels=2)
def hospital(m):
    st = 4.0
    block(m, "concrete_light", 80.0, 50.0, 0.0, 2 * st)
    flat_roof(m, 80.0, 50.0, 2 * st, parapet=0.5)
    block(m, "na_brick_tan", 60.0, 20.0, 2 * st, 8 * st, cz=-5.0)
    for y in [2 * st + k * st + 1.0 for k in range(6)]:
        m.box("window", -29.0, 29.0, y, y + 1.6, 5.0, 5.06)
        m.box("window", -29.0, 29.0, y, y + 1.6, -15.06, -15.0)
    m.windows("window", "front", 40.0, 25.0, [1.2, 1.2 + st], 2.0, 2.0, 4.0)
    flat_roof(m, 60.0, 20.0, 8 * st, parapet=0.6, cz=-5.0)
    m.frustum("concrete", 18.0, -5.0, 7.0, 7.0, 8 * st + 0.6, 8 * st + 1.0, seg=12)  # the helipad
    m.box("paint_white", 15.0, 21.0, 8 * st + 1.0, 8 * st + 1.02, -5.6, -4.4)
    m.box("paint_white", 15.0, 15.8, 8 * st + 1.0, 8 * st + 1.02, -8.0, -2.0)
    m.box("paint_white", 20.2, 21.0, 8 * st + 1.0, 8 * st + 1.02, -8.0, -2.0)
    m.box("canopy_white", 22.0, 38.0, 4.2, 4.8, 25.0, 33.0)  # the ambulance canopy
    m.box("red_paint", 22.0, 38.0, 4.8, 5.6, 32.9, 33.0)
    for x in (22.3, 37.7):
        m.box("paint_white", x - 0.2, x + 0.2, 0.0, 4.2, 32.5, 32.9)


@na("na-police-station", "Police station",
    "A two-storey brick police station with a flagpole at its steps, a sally port garage at the side and parking for its cruisers.",
    "service", years=("1950", None), storeys=2, jobs=80, visitors=20)
def police_station(m):
    w, d, st = 35.0, 25.0, 4.0
    hw, hd = w / 2, d / 2
    block(m, "brick_red", 25.0, d, 0.0, 2 * st, cx=-5.0)
    flat_roof(m, 25.0, d, 2 * st, parapet=0.6, cx=-5.0)
    for y in (1.0, 1.0 + st):
        for x in range(-15, 6, 3):
            m.box("window", x - 0.8, x + 0.8, y, y + 1.8, hd, hd + 0.06)
    m.box("na_limestone", -8.0, -2.0, 0.0, 2 * st + 0.6, hd, hd + 0.4)
    m.box("glass", -6.5, -3.5, 0.0, 3.0, hd + 0.4, hd + 0.46)
    m.box("na_sign_blue", -7.0, -3.0, 3.6, 4.4, hd + 0.4, hd + 0.5)
    block(m, "concrete", 10.0, 16.0, 0.0, 5.0, cx=12.5, cz=-4.5)  # the sally port
    m.box("paint_grey", 9.5, 15.5, 0.0, 4.2, 3.5, 3.56)
    flagpole(m, -12.0, hd + 3.0, 10.0)
    m.box("asphalt", 7.5, hw, 0.0, 0.03, 3.5, hd)


@na("na-fire-station", "Firehouse",
    "A brick firehouse with three tall engine bays, the crew's quarters upstairs and a hose-drying tower at the back.",
    "service", years=("1900", None), storeys=2, jobs=15, visitors=0)
def fire_station(m):
    w, d, st = 20.0, 20.0, 4.5
    hw, hd = w / 2, d / 2
    block(m, "brick_red", w, d, 0.0, 2 * st)
    for x in (-6.0, 0.0, 6.0):
        m.box("na_fire_red", x - 2.0, x + 2.0, 0.0, 4.0, hd, hd + 0.06)
        m.box("window", x - 1.8, x + 1.8, 2.8, 3.6, hd + 0.06, hd + 0.08)
        m.box("na_limestone", x - 2.3, x + 2.3, 4.0, 4.4, hd, hd + 0.15)
    m.windows("window", "front", hw, hd, [st + 1.0], 1.2, 1.9, 3.0)
    m.box("na_limestone", -hw, hw, 2 * st - 1.2, 2 * st - 0.4, hd, hd + 0.1)  # the name panel, blank
    cornice(m, w, d, 2 * st, mat="na_limestone", out=0.4, h=0.6)
    block(m, "brick_red", 4.0, 4.0, 0.0, 14.0, cx=6.0, cz=-hd - 2.0)  # the hose tower
    m.pyramid_roof("slate", 3.8, 8.2, -hd - 4.2, -hd + 0.2, 14.0, 1.6)
    m.box("concrete_light", -hw, hw, 0.0, 0.04, hd, hd + 6.0)


@na("na-steeple-church", "Steepled meeting house",
    "A white clapboard church of the New England kind: a gable front with a columned portico and a tall steeple of stacked stages and a spire.",
    "service", years=("1750", None), storeys=1, jobs=3, visitors=250)
def steeple_church(m):
    w, d, h = 14.0, 20.0, 8.0
    hw, hd = w / 2, d / 2
    block(m, "na_siding_white", w, d, 0.0, h, cz=-2.0)
    siding_lines(m, w, d, 0.4, h, "paint_silver", every=0.4, cz=-2.0)
    m.gable_roof("slate", -hw - 0.3, hw + 0.3, -hd - 2.3, hd - 1.7, h, 4.2, along="z")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, [2.0], 1.4, 4.0, 4.0, margin=2.0)
    m.box("trim_white", -4.0, 4.0, 0.0, 0.4, hd - 2.0, hd + 1.0)
    for x in (-3.4, -1.2, 1.2, 3.4):
        m.frustum("trim_white", x, hd + 0.4, 0.25, 0.22, 0.4, 6.6, seg=8)
    m.gable_roof("trim_white", -4.4, 4.4, hd - 2.0, hd + 1.0, 6.6, 2.2, along="z")
    m.box("door", -0.8, 0.8, 0.4, 3.4, hd - 2.0, hd - 1.94)
    s = 4.0  # the steeple
    m.box("na_siding_white", -s / 2, s / 2, h, h + 5.0, hd - 2.0 - s - 0.4, hd - 2.4)
    m.box("na_siding_white", -s / 2 + 0.5, s / 2 - 0.5, h + 5.0, h + 9.0, hd - 2.0 - s + 0.1, hd - 2.9)
    m.box("paint_black", -0.5, 0.5, h + 6.0, h + 8.0, hd - 2.88, hd - 2.85)  # the belfry's louvres
    m.frustum("na_siding_white", 0, hd - 2.4 - s / 2, 1.2, 1.2, h + 9.0, h + 11.0, seg=8)
    m.frustum("slate", 0, hd - 2.4 - s / 2, 1.3, 0.05, h + 11.0, h + 21.0, seg=8)


@na("na-suburban-church", "Suburban A-frame church",
    "A modern church of the 1950s and 1960s under one steep A-frame roof down to the ground, a wall of coloured glass at its front and a separate bell frame.",
    "service", years=("1955", None), storeys=1, jobs=3, visitors=300)
def suburban_church(m):
    w, d, h = 22.0, 30.0, 14.0
    m.gable_roof("na_shingle", -w / 2, w / 2, -d / 2, d / 2 - 3.0, 0.0, h, along="z")
    m.taper("glass", w - 1.0, 0.6, 0.0, h - 0.6, d / 2 - 3.0, d / 2 - 2.9, d / 2 - 3.0, d / 2 - 2.9)
    m.box("timber_dark", -0.15, 0.15, 0.0, h - 0.6, d / 2 - 2.95, d / 2 - 2.85)
    m.box("door", -1.5, 1.5, 0.0, 3.0, d / 2 - 2.9, d / 2 - 2.8)
    block(m, "na_brick_tan", 9.0, 16.0, 0.0, 4.0, cx=w / 2 + 4.5, cz=-6.0)  # the hall
    flat_roof(m, 9.0, 16.0, 4.0, parapet=0.3, cx=w / 2 + 4.5, cz=-6.0)
    for x in (-w / 2 - 3.5, -w / 2 - 1.5):  # the bell frame
        m.box("timber_dark", x - 0.15, x + 0.15, 0.0, 9.0, d / 2 - 1.0, d / 2 - 0.7)
    m.box("timber_dark", -w / 2 - 3.8, -w / 2 - 1.2, 8.6, 9.0, d / 2 - 1.0, d / 2 - 0.7)
    m.frustum("iron", -w / 2 - 2.5, d / 2 - 0.85, 0.4, 0.25, 7.6, 8.5, seg=8)


@na("na-farmers-market", "Farmers' market",
    "An open timber market shed: a long gabled roof on posts over rows of stalls, where farmers sell from the backs of their trucks on market days.",
    "service", years=("1900", None), storeys=1, jobs=40, visitors=400, basement_levels=0, depth_m=0.8)
def farmers_market(m):
    w, d = 40.0, 15.0
    m.box("concrete_light", -w / 2, w / 2, 0.0, 0.15, -d / 2, d / 2)
    for x in range(-19, 20, 4):
        for z in (-6.5, 6.5):
            m.box("timber_dark", x - 0.15, x + 0.15, 0.15, 4.0, z - 0.15, z + 0.15)
    m.gable_roof("na_barn_red", -w / 2 - 0.5, w / 2 + 0.5, -d / 2 - 0.6, d / 2 + 0.6, 4.0, 2.6, along="x")
    for x in range(-16, 17, 4):  # the stalls' tables, with produce
        for z in (-4.0, 4.0):
            m.box("timber", x - 1.4, x + 1.4, 0.15, 0.95, z - 0.6, z + 0.6)
            m.box("fruit_red" if (x // 4) % 2 else "leaf_light", x - 1.2, x + 1.2, 0.95, 1.15, z - 0.45, z + 0.45)


@na("na-city-hall", "City hall",
    "A neoclassical city hall of limestone: a columned portico up a flight of steps, wings either side and a dome on a drum over the rotunda.",
    "service", years=("1880", None), storeys=3, jobs=150, visitors=150, basement_levels=1)
def city_hall(m):
    w, d, st = 50.0, 30.0, 5.0
    hw, hd = w / 2, d / 2
    h = 3 * st
    block(m, "na_limestone", w, d, 0.0, h)
    for side in ("front", "back", "left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 3, sill=1.4), 1.4, 2.6, 3.4, margin=2.0)
    cornice(m, w, d, h, mat="na_limestone", out=0.6, h=1.0)
    m.box("na_limestone", -10.0, 10.0, 0.0, 1.8, hd, hd + 6.0)  # the steps
    for x in range(-8, 9, 2):
        m.frustum("na_limestone", x, hd + 4.5, 0.55, 0.5, 1.8, h - 0.5, seg=10)
    m.gable_roof("na_limestone", -9.6, 9.6, hd, hd + 5.6, h - 0.5, 3.0, along="z")
    m.frustum("na_limestone", 0, 0, 8.0, 8.0, h + 1.0, h + 7.0, seg=16)  # the drum
    for k in range(16):
        a = 2 * math.pi * (k + 0.5) / 16
        x, z = math.cos(a) * 8.1, math.sin(a) * 8.1
        m.box("window", x - 0.5, x + 0.5, h + 2.0, h + 5.5, z - 0.5, z + 0.5)
    m.ellipsoid("copper_green", 0, h + 7.0, 0, 8.2, 7.5, 8.2, seg=16, rings=6)
    m.frustum("na_limestone", 0, 0, 1.4, 1.2, h + 14.0, h + 16.0, seg=8)  # the lantern
    m.frustum("copper_green", 0, 0, 1.5, 0.1, h + 16.0, h + 17.5, seg=8)
    flagpole(m, 0.0, hd + 9.0, 12.0)


# =============================================================================
# Street and railway furniture
# =============================================================================

@na("na-cobra-head-lamp", "Cobra-head street light",
    "A 9 m aluminium davit pole whose arm curves out over the road to a cobra-head luminaire, on a concrete base.",
    "prop", years=("1955", None), basement_levels=0, depth_m=1.5, footing=(0.7, 0.7), centred=True, recentre=False,
    icon="lamp")
def cobra_head_lamp(m):
    # Drawn in the frame of the street light column it stands in for (StreetLampPresenter): the head at about 8 m,
    # 1.2 to 1.8 m out over the road (+Z).
    m.frustum("concrete_light", 0, 0, 0.3, 0.28, 0.0, 0.5, seg=8)
    m.frustum("aluminium", 0, 0, 0.12, 0.08, 0.5, 7.4, seg=8)
    pts = [(0, 7.4, 0.0), (0, 7.85, 0.25), (0, 8.05, 0.7), (0, 8.1, 1.25)]
    for a, b in zip(pts, pts[1:]):
        m.beam("aluminium", a, b, 0.06)
    m.taper("aluminium", 0.32, 0.22, 7.85, 8.12, 1.15, 1.95, 1.2, 1.85)  # the cobra head
    m.taper("glass", 0.28, 0.22, 7.82, 7.86, 1.25, 1.9, 1.3, 1.85)


@na("na-wood-pole", "Timber utility pole",
    "A 12 m creosoted timber pole with a crossarm and three pin insulators for the primary wires, a neutral and a telephone cable lower down.",
    "utility", years=("1890", None), basement_levels=0, depth_m=1.8, footing=(0.6, 0.6), centred=True, recentre=False)
def wood_pole(m):
    # In the distribution pole's frame (UtilityView): the three conductors at (-0.95, 9.7), (0, 10.25), (0.95, 9.7).
    m.frustum("na_pole_wood", 0, 0, 0.16, 0.12, 0.0, 10.6, seg=7)
    m.box("na_pole_wood", -1.15, 1.15, 9.3, 9.45, -0.06, 0.06)  # the crossarm
    for x in (-0.6, 0.6):
        m.beam("steel", (0, 8.6, 0.0), (x, 9.3, 0.0), 0.03)  # braces
    for x in (-0.95, 0.95):
        m.frustum("insulator", x, 0, 0.06, 0.04, 9.45, 9.7, seg=6)
    m.frustum("insulator", 0, 0, 0.06, 0.04, 10.0, 10.25, seg=6)  # the top pin
    m.box("steel", -0.03, 0.03, 9.85, 10.0, -0.03, 0.03)
    m.box("paint_black", -0.08, 0.08, 7.6, 7.8, 0.1, 0.26)  # the neutral's rack
    m.box("paint_black", -0.12, 0.12, 6.0, 6.4, 0.12, 0.28)  # the telephone cable's terminal


@na("na-transformer-pole", "Transformer pole",
    "A 12 m timber pole with a grey pole-top transformer can stepping the primary down to the houses' 120/240 V, beside its fuse cutout.",
    "utility", years=("1910", None), basement_levels=0, depth_m=1.8, footing=(0.6, 0.6), centred=True, recentre=False, props_menu=True)
def transformer_pole(m):
    wood_pole(m)
    m.frustum("paint_grey", 0, 0.45, 0.32, 0.32, 7.9, 9.0, seg=10)  # the can, hung on the street side
    m.frustum("paint_grey", 0, 0.45, 0.34, 0.2, 9.0, 9.1, seg=10)
    m.box("paint_grey", -0.05, 0.05, 8.2, 8.8, 0.08, 0.14)
    m.frustum("insulator", 0.15, 0.45, 0.04, 0.03, 9.1, 9.3, seg=6)
    m.beam("paint_black", (0.15, 9.3, 0.45), (0.95, 9.7, 0.0), 0.015)  # the drop from the primary


@na("na-h-frame-pole", "H-frame transmission structure",
    "A two-pole timber H-frame for a 69 to 138 kV subtransmission line, its crossarm braced in an X, three strings of insulators hanging from it.",
    "utility", years=("1920", None), basement_levels=0, depth_m=2.5, footing=(6.0, 1.0), centred=True, recentre=False, props_menu=True)
def h_frame_pole(m):
    for x in (-2.5, 2.5):
        m.frustum("na_pole_wood", x, 0, 0.2, 0.15, 0.0, 18.0, seg=7)
    m.box("na_pole_wood", -4.0, 4.0, 16.6, 16.9, -0.12, 0.12)
    m.beam("na_pole_wood", (-2.4, 11.0, 0.0), (2.4, 16.4, 0.0), 0.08)
    m.beam("na_pole_wood", (2.4, 11.0, 0.0), (-2.4, 16.4, 0.0), 0.08)
    for x in (-3.5, 0.0, 3.5):
        m.frustum("insulator", x, 0, 0.1, 0.1, 15.2, 16.6, seg=6)
    for x in (-1.5, 1.5):
        m.box("steel", x - 0.03, x + 0.03, 17.95, 18.4, -0.03, 0.03)  # the shield-wire pins


@na("na-fire-hydrant", "Fire hydrant",
    "A dry-barrel fire hydrant in red with a yellow bonnet, two hose outlets and a pumper nozzle.",
    "prop", years=("1870", None), basement_levels=0, depth_m=1.5, footing=(0.5, 0.5), centred=True, recentre=False, icon="flame", props_menu=True)
def fire_hydrant(m):
    m.frustum("na_hydrant_red", 0, 0, 0.2, 0.2, 0.0, 0.12, seg=8)
    m.frustum("na_hydrant_red", 0, 0, 0.13, 0.12, 0.12, 0.72, seg=8)
    m.frustum("na_signal_yellow", 0, 0, 0.16, 0.08, 0.72, 0.88, seg=8)
    m.frustum("na_signal_yellow", 0, 0, 0.04, 0.03, 0.88, 0.94, seg=5)
    m.tube("na_hydrant_red", (0, 0.5, 0.0), (0, 0.5, 0.24), 0.08, 0.08, seg=8)
    for x in (-1, 1):
        m.tube("na_hydrant_red", (0, 0.55, 0.0), (x * 0.2, 0.55, 0.0), 0.045, 0.045, seg=6)


@na("na-mailbox", "Street mailbox",
    "A blue steel collection box on four legs, with a rounded top and a pull-down chute.",
    "prop", years=("1900", None), basement_levels=0, depth_m=0.5, footing=(0.6, 0.6), centred=True, recentre=False, icon="mail", props_menu=True)
def mailbox(m):
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("na_mailbox_blue", sx * 0.22 - 0.02, sx * 0.22 + 0.02, 0.0, 0.25, sz * 0.22 - 0.02, sz * 0.22 + 0.02)
    m.box("na_mailbox_blue", -0.26, 0.26, 0.25, 1.05, -0.26, 0.26)
    m.tube("na_mailbox_blue", (-0.26, 1.05, 0.0), (0.26, 1.05, 0.0), 0.26, 0.26, seg=10)
    m.box("paint_silver", -0.15, 0.15, 0.95, 1.08, 0.26, 0.3)  # the chute
    m.box("paint_white", -0.18, 0.18, 0.55, 0.75, 0.26, 0.27)


@na("na-trash-can", "Litter bin",
    "A green steel litter bin with a domed lid on a short post.",
    "prop", years=("1950", None), basement_levels=0, depth_m=0.3, footing=(0.6, 0.6), centred=True, recentre=False, icon="trash-2", props_menu=True)
def trash_can(m):
    m.frustum("green_paint", 0, 0, 0.3, 0.3, 0.05, 0.95, seg=10)
    m.frustum("green_paint", 0, 0, 0.32, 0.2, 0.95, 1.1, seg=10)
    m.frustum("paint_black", 0, 0, 0.2, 0.2, 0.0, 0.05, seg=10)


@na("na-bus-stop-sign", "Bus stop sign",
    "A bus-stop flag on a steel pole with a timetable holder, a blue and white plate with a bus pictogram and no operator's name.",
    "prop", years=("1930", None), basement_levels=0, depth_m=0.8, footing=(0.3, 0.3), centred=True, recentre=False, icon="bus", props_menu=True)
def bus_stop_sign(m):
    m.frustum("steel", 0, 0, 0.04, 0.035, 0.0, 3.2, seg=6)
    m.box("na_sign_blue", 0.04, 0.5, 2.3, 3.1, -0.01, 0.01)
    m.box("paint_white", 0.1, 0.44, 2.4, 2.8, 0.01, 0.015)
    m.box("na_sign_blue", 0.16, 0.38, 2.47, 2.7, 0.015, 0.02)
    m.box("paint_silver", -0.12, 0.12, 1.3, 1.8, 0.04, 0.08)  # the timetable holder


@na("na-bus-bench", "Bus bench",
    "A concrete-legged bench at a bus stop, its tall back a blank advertising board.",
    "prop", years=("1950", None), basement_levels=0, depth_m=0.3, footing=(2.0, 0.6), centred=True, recentre=False, icon="armchair", props_menu=True)
def bus_bench(m):
    for x in (-0.85, 0.85):
        m.box("concrete_light", x - 0.1, x + 0.1, 0.0, 0.45, -0.25, 0.25)
        m.box("concrete_light", x - 0.1, x + 0.1, 0.45, 1.1, -0.3, -0.18)
    for z in (-0.15, 0.0, 0.15):
        m.box("timber", -1.0, 1.0, 0.45, 0.5, z - 0.06, z + 0.06)
    m.box("na_sign_board", -1.0, 1.0, 0.55, 1.1, -0.28, -0.22)


@na("na-mast-arm-signal", "Mast-arm traffic signal",
    "A steel signal pole with a 10 m mast arm reaching over the lanes, three yellow three-lamp heads hung from it and a street-name blade.",
    "prop", years=("1960", None), basement_levels=0, depth_m=2.0, footing=(0.8, 0.8), centred=True, recentre=False, icon="traffic-cone", props_menu=True)
def mast_arm_signal(m):
    m.frustum("concrete_light", 0, 0, 0.4, 0.38, 0.0, 0.4, seg=8)
    m.frustum("paint_silver", 0, 0, 0.18, 0.14, 0.4, 7.2, seg=8)
    m.beam("paint_silver", (0, 6.4, 0.0), (-10.0, 6.0, 0.0), 0.12)  # the arm reaches over the road to the left (-x)
    m.beam("paint_silver", (0, 7.0, 0.0), (-3.0, 6.3, 0.0), 0.05)  # its tie
    for x in (-3.0, -6.0, -9.0):
        m.box("na_signal_yellow", x - 0.18, x + 0.18, 4.9, 5.95, -0.15, 0.15)
        m.box("paint_black", x - 0.3, x + 0.3, 4.8, 6.05, -0.18, -0.15)  # backplate
        for y, mat in ((5.75, "sign_red"), (5.42, "sign_yellow"), (5.09, "sign_green")):
            m.box(mat, x - 0.12, x + 0.12, y - 0.12, y + 0.12, 0.15, 0.17)
    m.box("sign_green", -2.2, -0.6, 6.2, 6.5, -0.01, 0.01)  # the street-name blade, its name left blank
    m.box("na_signal_yellow", 0.15, 0.4, 1.0, 1.4, -0.1, 0.1)  # the push button for pedestrians


@na("na-hot-dog-cart", "Hot dog cart",
    "A street vendor's steel cart on two wheels under a striped umbrella.",
    "prop", years=("1900", None), basement_levels=0, depth_m=0.3, footing=(2.0, 1.0), centred=True, recentre=False, icon="utensils", props_menu=True)
def hot_dog_cart(m):
    m.box("livery_stainless", -0.9, 0.9, 0.5, 1.0, -0.4, 0.4)
    m.box("paint_silver", -0.9, 0.9, 1.0, 1.05, -0.4, 0.4)
    for x in (-0.5, 0.5):
        m.tube("tyre", (x, 0.25, -0.45), (x, 0.25, -0.38), 0.25, 0.25, seg=8)
    m.box("paint_grey", 0.9, 1.3, 0.85, 0.9, -0.03, 0.03)
    m.frustum("paint_silver", 0, 0, 0.03, 0.03, 1.05, 2.4, seg=5)
    m.frustum("awning_red", 0, 0, 1.1, 0.05, 2.1, 2.5, seg=8)


@na("na-newspaper-boxes", "Newspaper boxes",
    "A row of four coin-operated newspaper boxes in plain colours.",
    "prop", years=("1950", None), basement_levels=0, depth_m=0.3, footing=(2.2, 0.6), centred=True, recentre=False, icon="newspaper", props_menu=True)
def newspaper_boxes(m):
    for i, mat in enumerate(("blue_paint", "paint_white", "red_paint", "yellow_paint")):
        x = -0.825 + i * 0.55
        m.box("paint_grey", x - 0.22, x + 0.22, 0.0, 0.3, -0.2, 0.2)
        m.box(mat, x - 0.24, x + 0.24, 0.3, 1.15, -0.22, 0.22)
        m.box("glass", x - 0.18, x + 0.18, 0.8, 1.05, 0.22, 0.24)


@na("na-signal-tower", "Interlocking tower",
    "A two-storey interlocking tower beside the line: the lever room upstairs, glazed on three sides for the operators' view, an outside stair at the back.",
    "transport", years=("1890", None), storeys=2, jobs=3, depth_m=1.5, icon="train-front", props_menu=True, recentre=False)
def signal_tower(m):
    # In the signal box's frame (TrackEnds.SignalBox): an 8 by 5 m house, the track side at +Z.
    L, D = 8.0, 5.0
    m.box("brick_brown", -L / 2, L / 2, 0.0, 4.0, -D / 2, D / 2)
    m.box("na_siding_butter", -L / 2, L / 2, 4.0, 7.2, -D / 2, D / 2)
    m.box("glass", -L / 2 + 0.3, L / 2 - 0.3, 4.9, 6.9, D / 2, D / 2 + 0.04)
    for k in range(1, 6):
        x = -L / 2 + k * L / 6
        m.box("trim_white", x - 0.06, x + 0.06, 4.9, 6.9, D / 2 + 0.04, D / 2 + 0.08)
    for sx in (-1, 1):
        x = sx * L / 2
        m.box("glass", min(x, x + sx * 0.04), max(x, x + sx * 0.04), 4.9, 6.9, -D / 2 + 0.4, D / 2 - 0.3)
    m.gable_roof("na_shingle", -L / 2 - 0.6, L / 2 + 0.6, -D / 2 - 0.6, D / 2 + 0.6, 7.2, 1.6, along="x", hip=1.2)
    m.box("trim_white", -L / 2 - 0.05, L / 2 + 0.05, 4.0, 4.2, -D / 2 - 0.05, D / 2 + 0.05)
    m.box("window", -2.5, -1.5, 1.4, 2.8, D / 2, D / 2 + 0.05)
    m.box("window", 1.5, 2.5, 1.4, 2.8, D / 2, D / 2 + 0.05)
    steps = 16
    for i in range(steps):  # the outside stair up the back
        x0 = -L / 2 + 0.5 + i * 0.28
        m.box("timber_dark", x0, x0 + 0.3, 4.0 * (i + 1) / steps - 0.05, 4.0 * (i + 1) / steps, -D / 2 - 1.1, -D / 2)
    m.box("timber_dark", L / 2 - 3.0, L / 2 - 0.5, 3.95, 4.05, -D / 2 - 1.1, -D / 2)
    m.box("door", L / 2 - 2.2, L / 2 - 1.2, 4.05, 6.2, -D / 2 - 0.05, -D / 2)
    m.beam("timber_dark", (-L / 2 + 0.5, 1.0, -D / 2 - 1.1), (L / 2 - 0.5, 5.0, -D / 2 - 1.1), 0.06)
    chimney(m, -L / 2 + 0.8, -1.0, 0.6, 7.0, 9.6)


@na("na-crossbuck-signal", "Railroad crossing signal",
    "A railroad crossbuck on a mast with two pairs of red flashing lights, a bell and a striped gate arm across the road.",
    "prop", years=("1935", None), basement_levels=0, depth_m=1.5, footing=(0.8, 0.8), centred=True, recentre=False, icon="train-front", props_menu=True)
def crossbuck_signal(m):
    m.box("concrete_light", -0.4, 0.4, 0.0, 0.3, -0.4, 0.4)
    m.frustum("paint_silver", 0, 0, 0.1, 0.09, 0.3, 4.4, seg=8)
    for a in (1, -1):  # the crossbuck's two blades, white with black edges
        m.beam("paint_white", (-0.6, 4.0 - a * 0.33, 0.12), (0.6, 4.0 + a * 0.33, 0.12), 0.11)
    m.box("paint_black", -0.6, 0.6, 2.9, 3.0, 0.08, 0.12)
    for x in (-0.38, 0.38):
        m.box("paint_black", x - 0.2, x + 0.2, 2.55, 2.95, 0.1, 0.16)
        m.box("sign_red", x - 0.12, x + 0.12, 2.63, 2.87, 0.16, 0.19)
    m.frustum("paint_black", 0, 0, 0.12, 0.08, 4.4, 4.6, seg=6)  # the bell
    m.box("paint_silver", -0.2, 0.2, 0.8, 1.4, -0.2, 0.2)  # the gate mechanism
    m.box("paint_white", -0.05, 0.05, 1.05, 1.15, 0.2, 8.0)  # the gate arm, lowered across the road (+Z)
    for k in range(5):
        z = 0.8 + k * 1.5
        m.box("sign_red", -0.055, 0.055, 1.05, 1.15, z, z + 0.6)
