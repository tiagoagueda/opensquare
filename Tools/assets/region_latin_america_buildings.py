"""The buildings and street furniture of core.region-latin-america (wave 15, issue #968).

Imported by region_latin_america.py, which writes the pack; it has no main of its own.
Generic buildings in the manner of the region's own: the self-built casa de laje with its
rebar and water tank, the colonial courtyard house, informal hillside housing, Mexican
azoteas, Brazilian pilotis blocks, Andean adobe, Caribbean timber verandas, colonial churches
with twin towers, plazas and mercados. None copies a real building, and none carries a real
name or text. Sizes follow the default ruleset's zones (the same fit test as europe_city.py).
"""

import math as _m
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS  # noqa: E402
from europe_starter import sills  # noqa: E402

MATERIALS.update({
    "lw_turquoise": (0.30, 0.70, 0.68, 0.0, 0.9),
    "lw_yellow": (0.93, 0.80, 0.30, 0.0, 0.9),
    "lw_blue": (0.30, 0.48, 0.75, 0.0, 0.9),
    "lw_green": (0.50, 0.74, 0.42, 0.0, 0.9),
    "lw_orange": (0.90, 0.55, 0.25, 0.0, 0.9),
    "lw_magenta": (0.80, 0.30, 0.55, 0.0, 0.9),
    "lw_salmon": (0.90, 0.58, 0.48, 0.0, 0.9),
    "lw_adobe": (0.66, 0.50, 0.34, 0.0, 0.95),
    "lw_ochre": (0.88, 0.66, 0.30, 0.0, 0.9),
    "lw_cobalt": (0.16, 0.30, 0.62, 0.0, 0.8),
    "tank_black": (0.08, 0.08, 0.10, 0.0, 0.7),
    "tank_blue": (0.22, 0.42, 0.72, 0.0, 0.6),
    "plaza_stone": (0.74, 0.69, 0.58, 0.0, 0.95),
    "glass_blue": (0.36, 0.54, 0.70, 0.5, 0.1),
    "glass_green": (0.34, 0.58, 0.54, 0.5, 0.1),
    "corrugated": (0.60, 0.62, 0.62, 0.5, 0.6),
    "corrugated_red": (0.58, 0.30, 0.24, 0.3, 0.6),
    "thatch": (0.62, 0.52, 0.30, 0.0, 1.0),
})

BUILDINGS = []


def building(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=(), available="1900", discontinued=None,
             basement_levels=1, tower=False, icon=None, countries=(), transport=0, depth_m=None, footing=None, centred=False,
             props_menu=False):
    """Registers a builder. tower: a model for the default ruleset's high-rise zones (residential_tower, business_district).
    props_menu: only the props menu puts it up (#1476)."""
    def wrap(fn):
        BUILDINGS.append(dict(id=id, name=name, description=description, type=type, storeys=storeys, households=households, jobs=jobs,
                              visitors=visitors, zones=list(zones), available=available, discontinued=discontinued,
                              basement_levels=basement_levels, tower=tower, icon=icon, countries=list(countries), transport=transport,
                              depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing, centred=centred,
                              props_menu=props_menu, build=fn))
        return fn
    return wrap


# =============================================================================
# Parts
# =============================================================================

def tinaco(m, x, y, z, mat="tank_black", r=0.62, h=1.2):
    """A rooftop water tank: the black round tinaco of Mexico."""
    m.frustum(mat, x, z, r, r, y, y + h, seg=10)
    m.frustum(mat, x, z, r, r * 0.45, y + h, y + h + 0.25, seg=10)


def caixa(m, x, y, z, w=2.0, d=2.0):
    """A blue or white box water tank on legs, as on Brazilian roofs."""
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("iron", x + sx * (w / 2 - 0.08) - 0.05, x + sx * (w / 2 - 0.08) + 0.05, y, y + 0.6, z + sz * (d / 2 - 0.08) - 0.05, z + sz * (d / 2 - 0.08) + 0.05)
    m.cbox("tank_blue", x, z, w, d, y + 0.6, y + 1.8)


def rebar(m, x0, x1, z0, z1, y, n=4, h=0.9):
    """Reinforcing bars standing out of a slab roof, where the next storey will go."""
    for i in range(n):
        t = i / max(1, n - 1)
        for z in (z0, z1):
            m.box("iron", x0 + (x1 - x0) * t - 0.03, x0 + (x1 - x0) * t + 0.03, y, y + h, z - 0.03, z + 0.03)
        if 0 < i < n - 1:
            continue
        for x in (x0, x1):
            m.box("iron", x - 0.03, x + 0.03, y, y + h, z0 + (z1 - z0) * t - 0.03, z0 + (z1 - z0) * t + 0.03)


def tile_hip(m, x0, x1, z0, z1, y, rise, mat="terracotta", eave=0.5):
    m.gable_roof(mat, x0 - eave, x1 + eave, z0 - eave, z1 + eave, y, rise, along="x", hip=rise * 1.2)


def door_at(m, side, hw, hd, centre, width=1.1, height=2.3, mat="door"):
    m.facade_box(mat, side, hw, hd, centre - width / 2, centre + width / 2, 0.0, height, 0.08)


def front_awning(m, hw, hd, x0, x1, y, mat, depth=1.4):
    m.box(mat, x0, x1, y - 0.2, y, hd, hd + depth)
    m.box(mat, x0, x1, y - 0.2, y + 0.05, hd + depth - 0.05, hd + depth)


def balcony_row(m, hw, hd, st, floors, x0, x1, depth=1.2, rail="iron", slab="concrete_light", side="front", height=1.0):
    for i in floors:
        y = i * st
        m.facade_box(slab, side, hw, hd, x0, x1, y - 0.1, y + 0.08, depth)
        m.facade_box(rail, side, hw, hd, x0, x1, y + 0.08, y + 0.08 + height, depth, back=depth - 0.06)


def windows_all(m, hw, hd, ground, st, n, ww, wh, spacing, frame=None, shutters=None, sides=("front", "back", "left", "right"), margin=1.0, mat="window"):
    for side in sides:
        m.windows(mat, side, hw, hd, sills(ground, st, n), ww, wh, spacing, margin=margin, frame=frame, shutters=shutters)


def flat_roof(m, w, d, top, parapet=0.5, mat="concrete_dark"):
    m.cbox(mat, 0, 0, w + 0.2, d + 0.2, top, top + parapet)


def box_building(m, w, d, st, n, wall, ground=0.0, roof=None):
    top = ground + n * st
    m.cbox(wall, 0, 0, w, d, ground, top)
    return top


# =============================================================================
# Homes: low density
# =============================================================================

@building("casa-de-laje", "Self-built slab house",
          "A two-storey house of painted brick under a flat concrete slab, with reinforcing bars standing out of the roof for the storey to come and a blue water tank on legs, as built by their families across Brazil and Peru.",
          "residential", storeys=2, households=2, zones=["residential"], available="1950")
def casa_de_laje(m):
    w, d, st = 7.0, 10.0, 2.8
    hw, hd = w / 2, d / 2
    m.cbox("lw_salmon", 0, 0, w, d, 0.0, st)
    m.cbox("brick_red", 0, 0, w, d, st, 2 * st)
    m.cbox("concrete_light", 0, 0, w + 0.3, d + 0.3, 2 * st, 2 * st + 0.25)
    rebar(m, -hw + 0.2, hw - 0.2, -hd + 0.2, hd - 0.2, 2 * st + 0.25, n=4)
    caixa(m, 1.5, 2 * st + 0.25, -2.5)
    m.box("iron", -hw + 0.3, 1.0, 0.0, 2.2, hd - 0.02, hd + 0.06)  # garage shutter
    door_at(m, "front", hw, hd, 2.0, 0.9, 2.2)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.2, 1.2, 2.4, margin=0.8, frame="trim_white")
    m.facade_box("iron", "front", hw, hd, -hw + 0.3, -hw + 3.5, st + 0.1, st + 1.1, 1.0, back=0.9)  # balcony rail
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, sills(0, st, 2), 1.0, 1.1, 3.0, margin=1.0)


@building("casa-colonial-patio", "Colonial courtyard house",
          "A single-storey house of thick whitewashed walls round a courtyard, with a tiled roof, a covered corridor on the patio and a heavy blue door to the street, the casona of Mexico, Colombia and Peru.",
          "residential", storeys=1, households=1, zones=["residential"], available="1700")
def casa_colonial_patio(m):
    w, d, h = 12.0, 16.0, 4.0
    hw, hd = w / 2, d / 2
    wing = 3.6
    m.box("whitewash", -hw, hw, 0.0, h, hd - wing, hd)       # street wing
    m.box("whitewash", -hw, hw, 0.0, h, -hd, -hd + wing)     # back wing
    m.box("whitewash", -hw, -hw + wing, 0.0, h, -hd, hd)
    m.box("whitewash", hw - wing, hw, 0.0, h, -hd, hd)
    m.cbox("plaza_stone", 0, 0, w - 2 * wing, d - 2 * wing, 0.0, 0.1)    # the patio floor
    m.cbox("lw_green", 0, 0, 1.2, 1.2, 0.1, 0.5)                          # a planter
    for x0, x1, z0, z1 in ((-hw, hw, hd - wing, hd), (-hw, hw, -hd, -hd + wing), (-hw, -hw + wing, -hd, hd), (hw - wing, hw, -hd, hd)):
        m.box("terracotta", x0 - 0.35, x1 + 0.35, h, h + 0.3, z0 - 0.35, z1 + 0.35)
    m.gable_roof("terracotta", -hw - 0.4, hw + 0.4, hd - wing - 0.4, hd + 0.5, h, 1.5, along="x")
    m.gable_roof("terracotta", -hw - 0.4, hw + 0.4, -hd - 0.5, -hd + wing + 0.4, h, 1.5, along="x")
    m.gable_roof("terracotta", -hw - 0.5, -hw + wing + 0.4, -hd + wing, hd - wing, h, 1.4, along="z")
    m.gable_roof("terracotta", hw - wing - 0.4, hw + 0.5, -hd + wing, hd - wing, h, 1.4, along="z")
    door_at(m, "front", hw, hd, 0.0, 1.8, 2.8, "shutter_blue")
    for c in (-3.8, 3.8):
        m.facade_box("window", "front", hw, hd, c - 0.6, c + 0.6, 1.0, 2.8, 0.05)
        m.facade_box("iron", "front", hw, hd, c - 0.7, c + 0.7, 0.9, 2.9, 0.12, back=0.06)  # window grille
    for k in range(5):                                                       # posts of the corridor round the patio
        z = -hd + wing + 0.5 + k * (d - 2 * wing - 1.0) / 4
        for x in (-hw + wing, hw - wing):
            m.box("timber", x - 0.1, x + 0.1, 0.0, 2.6, z - 0.1, z + 0.1)


@building("casa-de-concreto", "Concrete family house with a roof terrace",
          "A two-storey house of painted concrete block with a flat roof terrace, a black round water tank, a security gate and a brightly coloured front, as built across Mexico and Central America.",
          "residential", storeys=2, households=1, zones=["residential"], available="1960", countries=["MX", "GT", "SV", "HN", "NI", "CR", "PA"])
def casa_de_concreto(m):
    w, d, st = 8.0, 11.0, 3.0
    hw, hd = w / 2, d / 2
    m.cbox("lw_magenta", 0, 0, w, d, 0.0, st)
    m.cbox("lw_yellow", 0, 0, w, d, st, 2 * st)
    flat_roof(m, w, d, 2 * st, 0.6, "concrete_light")
    tinaco(m, 2.0, 2 * st, -3.0)
    m.box("concrete_dark", -hw + 0.5, -hw + 3.0, 2 * st, 2 * st + 2.4, -hd + 1.0, -hd + 3.5)   # the stair head
    m.box("iron", -hw + 0.3, hw - 0.3, 0.0, 2.2, hd, hd + 0.06)  # security gate
    for k in range(10):
        x = -hw + 0.5 + k * (w - 1.0) / 9
        m.box("iron", x - 0.02, x + 0.02, 0.0, 2.2, hd + 0.06, hd + 0.1)
    door_at(m, "front", hw, hd, 0.0, 1.0, 2.2, "shutter_blue")
    m.windows("window", "front", hw, hd, [st + 0.9], 1.4, 1.3, 3.2, margin=1.0, frame="trim_white")
    m.facade_box("trim_white", "front", hw, hd, -hw + 0.2, hw - 0.2, st - 0.1, st + 0.1, 0.5)
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, sills(0, st, 2), 1.0, 1.2, 3.2, margin=1.0)


@building("casa-criolla-caribe", "Raised timber house with a veranda",
          "A timber house raised on posts with a deep veranda, louvred shutters, a hipped roof of corrugated metal and pastel boards, the casa criolla of the Caribbean coasts and islands.",
          "residential", storeys=1, households=1, zones=["residential"], available="1880", countries=["CU", "DO", "JM", "TT", "BB", "PR", "HT", "CO", "VE", "PA"])
def casa_criolla_caribe(m):
    w, d, h, lift = 8.0, 10.0, 3.2, 0.9
    hw, hd = w / 2, d / 2
    for sx in (-1, 1):
        for z in (-hd + 0.4, 0.0, hd - 0.4):
            m.box("concrete", sx * (hw - 0.4) - 0.15, sx * (hw - 0.4) + 0.15, 0.0, lift, z - 0.15, z + 0.15)
    m.cbox("lw_turquoise", 0, 0, w, d - 2.6, lift, lift + h)            # the house body, the veranda in front
    m.cbox("timber_dark", 0, 0, w, d, lift - 0.1, lift + 0.05)           # floor deck
    m.box("trim_white", -hw, hw, lift, lift + 0.2, hd - 2.6, hd)
    for x in (-hw + 0.2, -hw + 2.8, 0.0, hw - 2.8, hw - 0.2):
        m.box("trim_white", x - 0.1, x + 0.1, lift, lift + h, hd - 0.25, hd - 0.05)  # veranda posts
    m.box("trim_white", -hw, hw, lift + h - 0.3, lift + h, hd - 0.3, hd)
    m.gable_roof("corrugated_red", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, lift + h, 2.0, along="x", hip=2.0)
    m.box("shutter_green", -0.6, 0.6, lift, lift + 2.2, hd - 2.65, hd - 2.55)
    for c in (-2.4, 2.4):
        m.box("shutter_green", c - 0.5, c + 0.5, lift + 0.9, lift + 2.2, hd - 2.65, hd - 2.55)
    m.box("trim_white", -0.8, 0.8, 0.0, lift, hd - 0.4, hd + 0.9)         # steps
    for side in ("left", "right", "back"):
        m.windows("shutter_green", side, hw, hd - 1.3, [lift + 0.9], 0.9, 1.3, 3.0, margin=1.0)


@building("casa-andina", "Adobe house of the highlands",
          "A single-storey house of adobe bricks with a pitched roof of corrugated metal weighed down with stones, a small timber door and deep-set windows, the house of the Andean villages.",
          "residential", storeys=1, households=1, zones=["residential"], available="1700", countries=["PE", "BO", "EC", "CO", "AR", "CL"])
def casa_andina(m):
    w, d, h = 8.0, 10.0, 3.2
    hw, hd = w / 2, d / 2
    m.cbox("lw_adobe", 0, 0, w, d, 0.0, h)
    m.box("concrete_dark", -hw - 0.05, hw + 0.05, 0.0, 0.5, -hd - 0.05, hd + 0.05)  # stone plinth
    m.gable_roof("corrugated", -hw - 0.4, hw + 0.4, -hd - 0.6, hd + 0.6, h, 1.8, along="x")
    for k in range(6):
        x = -hw + 0.8 + k * (w - 1.6) / 5
        m.box("stone_masonry", x - 0.25, x + 0.25, h + 0.9 - abs(k - 2.5) * 0.15, h + 1.0 - abs(k - 2.5) * 0.15, hd + 0.2, hd + 0.5)  # weights on the roof
    door_at(m, "front", hw, hd, -1.2, 1.0, 1.9, "timber_dark")
    m.windows("timber_dark", "front", hw, hd, [1.1], 0.7, 0.8, 3.0, margin=1.8)
    m.cbox("lw_adobe", 0, hd + 1.0, w - 1.6, 0.2, 0.0, 1.2)   # a low yard wall
    for side in ("left", "right"):
        m.windows("timber_dark", side, hw, hd, [1.1], 0.6, 0.7, 3.0, margin=1.5)


# =============================================================================
# Homes: medium density
# =============================================================================

@building("informal-cluster", "Hillside self-built cluster",
          "A stepped cluster of self-built brick and concrete houses of three and four storeys, packed wall to wall on a slope, in mixed colours with rebar, water tanks and laundry on the roofs, as in the hill districts of Rio, Caracas and Medellín.",
          "residential", storeys=4, households=10, zones=["residential"], available="1950", basement_levels=0)
def informal_cluster(m):
    cols = ["lw_orange", "brick_red", "lw_blue", "lw_yellow", "lw_green", "lw_salmon", "lw_turquoise"]
    k = 0
    for ix, x in enumerate((-4.7, 0.0, 4.7)):
        for iz, z in enumerate((-4.2, 0.0, 4.2)):
            n = 2 + ((ix * 2 + iz * 3) % 3)   # 2 to 4 storeys, stepping down the slope toward the front
            n = min(4, n + (1 if iz == 0 else 0))
            m.cbox(cols[k % len(cols)], x, z, 4.5, 3.9, 0.0, n * 2.7)
            m.cbox("concrete_light", x, z, 4.7, 4.1, n * 2.7, n * 2.7 + 0.2)
            if k % 2 == 0:
                caixa(m, x, n * 2.7 + 0.2, z, 1.4, 1.4)
            elif k % 3 == 0:
                rebar(m, x - 1.8, x + 1.8, z - 1.5, z + 1.5, n * 2.7 + 0.2, n=3, h=0.7)
            else:
                tinaco(m, x, n * 2.7 + 0.2, z, r=0.5, h=0.9)
            if iz == 2:
                m.box("window", x - 1.5, x - 0.3, 0.9, 2.0, z + 1.95, z + 2.0)
                m.box("window", x + 0.3, x + 1.5, 0.9, 2.0, z + 1.95, z + 2.0)
                m.box("door", x - 0.4, x + 0.4, 0.0, 2.1, z + 1.95, z + 2.0)
            k += 1
    m.box("concrete_dark", -7.4, 7.4, 0.0, 0.2, -6.5, 6.5)


@building("cortico-tenement", "Courtyard tenement",
          "Three storeys of one-room homes along open galleries round a long courtyard with shared taps and a stair, the cortiço and conventillo of Rio, São Paulo and Buenos Aires.",
          "residential", storeys=3, households=14, zones=["residential"], available="1880", basement_levels=0)
def cortico_tenement(m):
    w, d, st = 12.0, 18.0, 3.1
    hw, hd = w / 2, d / 2
    m.box("lw_ochre", -hw, hw, 0.0, 3 * st, hd - 3.5, hd)   # street range
    m.box("render_cream", -hw, -hw + 3.5, 0.0, 3 * st, -hd, hd - 3.5)
    m.box("render_cream", hw - 3.5, hw, 0.0, 3 * st, -hd, hd - 3.5)
    m.box("render_pink", -hw, hw, 0.0, 3 * st, -hd, -hd + 3.5)
    m.cbox("gravel", 0, 0, w - 7.0, d - 7.0, 0.0, 0.08)
    for i in (1, 2):
        y = i * st
        m.box("timber", -hw + 3.5, -hw + 4.6, y - 0.1, y + 0.1, -hd + 3.5, hd - 3.5)
        m.box("timber", hw - 4.6, hw - 3.5, y - 0.1, y + 0.1, -hd + 3.5, hd - 3.5)
        m.box("iron", -hw + 4.5, -hw + 4.58, y + 0.1, y + 1.0, -hd + 3.5, hd - 3.5)
        m.box("iron", hw - 4.58, hw - 4.5, y + 0.1, y + 1.0, -hd + 3.5, hd - 3.5)
    m.gable_roof("corrugated_red", -hw - 0.3, hw + 0.3, hd - 3.5, hd + 0.4, 3 * st, 1.2, along="x")
    m.gable_roof("corrugated_red", -hw - 0.3, hw + 0.3, -hd - 0.4, -hd + 3.5, 3 * st, 1.2, along="x")
    m.gable_roof("corrugated_red", -hw - 0.3, -hw + 3.5, -hd + 3.5, hd - 3.5, 3 * st, 1.2, along="z")
    m.gable_roof("corrugated_red", hw - 3.5, hw + 0.3, -hd + 3.5, hd - 3.5, 3 * st, 1.2, along="z")
    m.windows("window", "front", hw, hd, sills(0, st, 3), 1.1, 1.5, 3.0, margin=1.2, shutters="shutter_green")
    door_at(m, "front", hw, hd, 0.0, 1.6, 2.6, "door")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 3), 1.0, 1.4, 3.2, margin=1.5)


@building("sobrados-colonial", "Row of colonial townhouses",
          "A row of three-storey painted townhouses with tiled eaves, iron balconies and tall shuttered windows over shops, the sobrados of old Salvador, Cartagena and Montevideo.",
          "residential", storeys=3, households=6, jobs=4, zones=["mixed"], available="1750")
def sobrados_colonial(m):
    unit, d, st = 5.0, 12.0, 3.6
    w = 3 * unit
    hw, hd = w / 2, d / 2
    cols = ["lw_yellow", "lw_blue", "lw_salmon"]
    for i, c in enumerate(cols):
        cx = -hw + unit * (i + 0.5)
        m.cbox(c, cx, 0, unit - 0.04, d, 0.0, 3 * st)
        m.box("trim_white", cx - unit / 2 + 0.2, cx + unit / 2 - 0.2, 3 * st - 0.35, 3 * st, hd, hd + 0.3)
        door_at(m, "front", hw, hd, cx + 1.2, 1.2, 2.6, "shutter_blue")
        m.box("shutter_blue", cx - 1.7, cx + 0.3, 0.3, 2.6, hd - 0.02, hd + 0.05)
        for f in (1, 2):
            y = f * st
            m.box("window", cx - 1.4, cx - 0.2, y + 0.7, y + 2.6, hd - 0.02, hd + 0.05)
            m.box("window", cx + 0.2, cx + 1.4, y + 0.7, y + 2.6, hd - 0.02, hd + 0.05)
            m.box("iron", cx - 1.8, cx + 1.8, y, y + 0.1, hd, hd + 0.8)
            m.box("iron", cx - 1.8, cx + 1.8, y + 0.1, y + 1.0, hd + 0.76, hd + 0.8)
        m.gable_roof("terracotta", cx - unit / 2, cx + unit / 2, -hd - 0.3, hd + 0.9, 3 * st, 1.6, along="x", hip=1.0)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 3), 1.0, 1.5, 3.4, margin=1.5)


@building("brick-walkup", "Exposed-brick apartment block",
          "A five-storey apartment block of bare red brick with concrete balconies, flat roof and rooftop water tanks, the walk-up that fills the hillsides of Medellín, Bogotá and Quito.",
          "residential", storeys=5, households=15, zones=["residential"], available="1965", countries=["CO", "EC", "VE", "PE", "BO"])
def brick_walkup(m):
    w, d, st, n = 14.0, 16.0, 2.9, 5
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("brick_red", 0, 0, w, d, 0.0, top)
    m.cbox("concrete_light", 0, 0, w + 0.2, d + 0.2, top, top + 0.4)
    m.box("concrete_light", -hw, hw, 0.0, 0.3, hd - 0.02, hd + 0.05)
    for f in range(1, n):
        m.facade_box("concrete_light", "front", hw, hd, -hw + 0.8, hw - 0.8, f * st - 0.12, f * st + 0.1, 1.1)
        m.facade_box("iron", "front", hw, hd, -hw + 0.8, hw - 0.8, f * st + 0.1, f * st + 1.0, 1.1, back=1.06)
    windows_all(m, hw, hd, 0.0, st, n, 1.4, 1.3, 3.2, frame="concrete_light", sides=("front", "back", "left", "right"))
    door_at(m, "front", hw, hd, 0.0, 1.4, 2.4, "iron")
    caixa(m, -3.0, top + 0.4, -2.0)
    tinaco(m, 3.0, top + 0.4, 2.0)
    m.box("brick_red", 3.5, 6.0, top + 0.4, top + 2.8, -6.0, -3.5)  # stair head


# =============================================================================
# Homes: high density and high-rise
# =============================================================================

@building("pilotis-block", "Apartment slab on pilotis",
          "A twelve-storey slab of apartments with concrete sun-breakers, raised on open columns so the ground floor is a shaded plaza, the modernist apartment block of Brazil's cities.",
          "residential", storeys=12, households=72, zones=["residential"], basement_levels=2, available="1955")
def pilotis_block(m):
    w, d, st, n = 38.0, 13.0, 3.0, 12
    hw, hd = w / 2, d / 2
    ground = 4.0
    top = ground + n * st
    for x in [-hw + 1.5 + k * (w - 3.0) / 6 for k in range(7)]:
        for z in (-hd + 1.5, hd - 1.5):
            m.box("concrete_light", x - 0.4, x + 0.4, 0.0, ground, z - 0.4, z + 0.4)
    m.cbox("concrete_dark", 0, 0, 8.0, 5.0, 0.0, ground)
    m.cbox("concrete_light", 0, 0, w, d, ground, top)
    m.cbox("lw_blue", 0, 0, w + 0.1, d + 0.1, ground, ground + st)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, top, top + 0.5)
    for f in range(n):
        y = ground + f * st
        for k in range(10):   # recessed windows with a deep fixed sun-breaker over each pair
            cx = -hw + 2.0 + k * (w - 4.0) / 9
            m.box("window", cx - 1.2, cx + 1.2, y + 0.8, y + 2.3, hd - 0.02, hd + 0.05)
            m.box("concrete_light", cx - 1.5, cx + 1.5, y + 2.4, y + 2.6, hd, hd + 0.9)
            m.box("window", cx - 1.2, cx + 1.2, y + 0.8, y + 2.3, -hd - 0.05, -hd + 0.02)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(ground, st, n)[::2], 1.0, 1.2, 3.0, margin=2.0)
    caixa(m, -8.0, top + 0.5, 0.0, 3.0, 3.0)
    m.cbox("concrete_dark", 8.0, 0, 5.0, 5.0, top + 0.5, top + 3.0)


@building("multifamiliar-slab", "Multi-family housing slab",
          "A thirteen-storey slab of identical flats with continuous balcony strips and a coloured end wall, one of the great housing estates that Mexico City and Caracas built in the middle of the twentieth century.",
          "residential", storeys=13, households=70, zones=["residential"], basement_levels=2, available="1950", discontinued="1990")
def multifamiliar_slab(m):
    w, d, st, n = 36.0, 13.0, 2.8, 13
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    m.cbox("lw_orange", -hw + 1.0, 0, 2.0, d + 0.1, 0.0, top)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, top, top + 0.4)
    for f in range(1, n):
        y = f * st
        m.facade_box("concrete", "front", hw, hd, -hw + 2.0, hw, y - 0.1, y + 0.1, 1.3)
        m.facade_box("lw_yellow", "front", hw, hd, -hw + 2.0, hw, y + 0.1, y + 0.95, 1.3, back=1.22)
        m.facade_box("concrete", "back", hw, hd, -hw + 2.0, hw, y - 0.1, y + 0.1, 1.0)
    m.windows("window", "front", hw, hd, sills(0, st, n), 1.6, 1.3, 3.0, margin=3.0)
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.4, 1.3, 3.0, margin=2.0)
    m.box("concrete_dark", -hw + 2.0, hw - 2.0, 0.0, 3.0, hd, hd + 0.05)  # shops along the street
    m.box("glass", -hw + 3.0, hw - 3.0, 0.4, 2.8, hd - 0.02, hd + 0.08)
    m.cbox("concrete_dark", 6.0, 0, 6.0, 5.0, top + 0.4, top + 3.2)
    for x in (-12.0, -2.0, 14.0):
        tinaco(m, x, top + 0.4, 0.0, r=0.9, h=1.4)


@building("deco-renta-block", "Stepped apartment block",
          "A ten-storey block of flats of rendered stone with setbacks, a cornice on every step and a shop front below, the rental apartment building of Buenos Aires, Montevideo and Santiago.",
          "residential", storeys=10, households=40, jobs=8, visitors=20, zones=["residential"], basement_levels=1, available="1925")
def deco_renta_block(m):
    w, d, st = 22.0, 20.0, 3.0
    hw, hd = w / 2, d / 2
    ground = 4.2
    m.cbox("render_cream", 0, 0, w, d, 0.0, ground)
    m.cbox("render_ochre", 0, 0, w, d, ground, ground + 6 * st)
    m.cbox("render_ochre", 0, 0, w - 4.0, d - 4.0, ground + 6 * st, ground + 8 * st + 1.0)
    m.cbox("render_cream", 0, 0, w - 8.0, d - 8.0, ground + 8 * st + 1.0, ground + 9 * st + 2.0)
    for y, ww, dd in ((ground + 6 * st, w, d), (ground + 8 * st + 1.0, w - 4.0, d - 4.0), (ground + 9 * st + 2.0, w - 8.0, d - 8.0)):
        m.cbox("trim_white", 0, 0, ww + 0.5, dd + 0.5, y, y + 0.35)
    m.cbox("copper_green", 0, 0, w - 10.0, d - 10.0, ground + 9 * st + 2.0, ground + 9 * st + 4.0)
    m.box("glass", -hw + 1.0, hw - 1.0, 0.3, 3.6, hd - 0.02, hd + 0.06)
    m.box("trim_white", -hw, hw, ground - 0.3, ground, hd, hd + 0.4)
    for side in ("front", "back", "left", "right"):
        m.windows("window", side, hw, hd, sills(ground, st, 6, 0.8), 1.2, 1.9, 3.2, margin=1.2, frame="trim_white")
    for f in (1, 3, 5):
        y = ground + f * st
        m.facade_box("iron", "front", hw, hd, -hw + 3.0, hw - 3.0, y, y + 0.9, 0.6, back=0.55)


@building("torre-residencial", "Residential tower",
          "A thirty-storey tower of apartments with balconies on every floor, a glazed lobby and a pool terrace on the roof of its podium, the skyline of São Paulo, Bogotá and Mexico City's new districts.",
          "residential", storeys=30, households=210, zones=["residential"], basement_levels=3, tower=True, available="1990")
def torre_residencial(m):
    w, d, st, n = 30.0, 30.0, 3.1, 30
    hw, hd = w / 2, d / 2
    pod = 9.0
    m.cbox("concrete_light", 0, 0, w + 6.0, d + 6.0, 0.0, pod)
    m.box("glass_blue", -hw - 2.0, hw + 2.0, 0.4, 5.0, hd + 3.0 - 0.02, hd + 3.06)
    top = pod + n * st
    m.cbox("render_cream", 0, 0, w - 4.0, d - 4.0, pod, top)
    for sx in (-1, 1):
        m.cbox("lw_blue", sx * (hw - 4.0), 0, 4.0, d - 4.0, pod, top)
    for f in range(n):
        y = pod + f * st
        for side in ("front", "back"):
            m.facade_box("glass_blue", side, hw - 2.0, hd - 2.0, -9.0, 9.0, y + 0.6, y + 2.5, 0.05)
            m.facade_box("concrete_light", side, hw - 2.0, hd - 2.0, -9.5, 9.5, y - 0.1, y + 0.1, 1.5)
            m.facade_box("glass", side, hw - 2.0, hd - 2.0, -9.5, 9.5, y + 0.1, y + 1.1, 1.5, back=1.45)
    m.cbox("concrete_dark", 0, 0, w - 2.0, d - 2.0, top, top + 0.8)
    m.cbox("concrete_dark", 0, 0, 10.0, 10.0, top + 0.8, top + 4.0)
    m.cbox("beacon_red", 0, 0, 0.5, 0.5, top + 4.0, top + 4.5)
    m.cbox("water", 0, hd + 1.0, 14.0, 6.0, pod, pod + 0.3)


@building("torre-costera", "Waterfront tower",
          "A forty-storey slender tower of apartments with wrapped balconies and a crown of lights, the glass towers that line the shores of Panama City, Punta del Este and Cartagena.",
          "residential", storeys=40, households=170, zones=["residential"], basement_levels=4, tower=True, available="2000", countries=["PA", "UY", "CO", "DO", "BR"])
def torre_costera(m):
    w, d, st, n = 26.0, 26.0, 3.2, 40
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, st * 2)
    m.cbox("glass_blue", 0, 0, w - 2.0, d - 2.0, st * 2, top)
    for f in range(2, n):
        y = f * st
        for side in ("front", "back", "left", "right"):
            m.facade_box("concrete_light", side, hw - 1.0, hd - 1.0, -hw + 3.0, hw - 3.0, y - 0.12, y + 0.1, 1.3)
            m.facade_box("glass", side, hw - 1.0, hd - 1.0, -hw + 3.0, hw - 3.0, y + 0.1, y + 1.0, 1.3, back=1.26)
    for sx in (-1, 1):
        m.box("concrete_light", sx * (hw - 1.0) - 0.4, sx * (hw - 1.0) + 0.4, st * 2, top, -hd + 1.0, hd - 1.0)
    m.cbox("concrete_dark", 0, 0, w - 4.0, d - 4.0, top, top + 3.0)
    m.cbox("light_warm", 0, 0, w - 4.0, d - 4.0, top + 3.0, top + 3.4)
    m.cbox("steel", 0, 0, 0.6, 0.6, top + 3.4, top + 9.0)


@building("edificio-ondulado", "Serpentine apartment tower",
          "A thirty-two-storey slab bent in a wave on plan, its curved balconies in horizontal bands of concrete and a shopping gallery at its foot, a landmark type of the modernist cities of Brazil.",
          "residential", storeys=32, households=200, jobs=40, visitors=100, zones=["residential"], basement_levels=3, tower=True, available="1955")
def edificio_ondulado(m):
    st, n = 3.0, 32
    top = n * st
    segs = [(-18.0, 0.0), (-9.0, 4.0), (0.0, 5.0), (9.0, 4.0), (18.0, 0.0)]
    m.cbox("concrete_light", 0, 8.0, 46.0, 14.0, 0.0, 5.0)    # the gallery at its foot
    for (x0, z0), (x1, z1) in zip(segs, segs[1:]):
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        m.cbox("concrete_light", cx, cz, 9.6, 12.0, 5.0, top)
        for f in range(1, n):
            y = 5.0 + f * st - 5.0
            if y < 6:
                continue
            m.box("concrete_dark", cx - 4.9, cx + 4.9, y - 0.1, y + 0.1, cz + 6.0, cz + 7.3)
            m.box("lw_orange", cx - 4.9, cx + 4.9, y + 0.1, y + 0.9, cz + 7.2, cz + 7.3)
            m.box("window", cx - 4.0, cx + 4.0, y + 0.7, y + 2.2, cz + 5.98, cz + 6.05)
    m.cbox("concrete_dark", 0, 3.0, 46.0, 12.0, top, top + 0.6)
    m.box("glass", -22.0, 22.0, 0.4, 4.0, 15.0, 15.06)


# =============================================================================
# Commerce
# =============================================================================

@building("tiendas-toldos", "Row of neighbourhood shops",
          "A row of five small shops under a single flat roof, each with a coloured awning, a roller shutter and a painted wall, the tiendas and lojas of a neighbourhood street.",
          "commercial", storeys=1, jobs=14, visitors=70, zones=["commercial"], available="1930", basement_levels=0)
def tiendas_toldos(m):
    w, d, h = 20.0, 12.0, 4.2
    hw, hd = w / 2, d / 2
    cols = ["lw_yellow", "lw_blue", "lw_salmon", "lw_green", "lw_turquoise"]
    aw = ["awning_red", "awning_green", "awning_blue", "awning_red", "awning_green"]
    for i in range(5):
        cx = -hw + 2.0 + 4.0 * i
        m.cbox(cols[i], cx, 0, 3.96, d, 0.0, h)
        front_awning(m, hw, hd, cx - 1.9, cx + 1.9, 3.0, aw[i], depth=1.5)
        m.box("iron", cx - 1.5, cx + 1.5, 0.0, 2.6, hd, hd + 0.06)
        m.box("glass", cx - 1.2, cx + 1.2, 0.8, 2.4, hd - 0.02, hd + 0.04)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, h, h + 0.5)
    m.box("poster", -hw + 1.0, -hw + 3.0, h - 1.8, h - 0.4, hd, hd + 0.06)   # a painted wall sign, no text


@building("pulperia-esquina", "Corner shop with a veranda",
          "A small corner shop with a covered veranda on two sides, a painted wall, a flat above and an awning, where the neighbourhood buys bread, drinks and credit for the phone.",
          "commercial", storeys=2, households=3, jobs=4, visitors=40, zones=["mixed"], available="1900", basement_levels=0)
def pulperia_esquina(m):
    w, d, st = 10.0, 10.0, 3.2
    hw, hd = w / 2, d / 2
    m.cbox("lw_yellow", 0, 0, w, d, 0.0, st)
    m.cbox("lw_salmon", 0, 0, w, d, st, 2 * st)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 2 * st, 2 * st + 0.4)
    m.box("awning_red", -hw, hw, 2.7, 2.9, hd, hd + 1.6)
    m.box("awning_red", hw, hw + 1.6, 2.7, 2.9, -hd, hd)
    for x in (-hw + 0.3, hw - 0.3, 0.0):
        m.box("timber", x - 0.08, x + 0.08, 0.0, 2.7, hd + 1.5, hd + 1.66)
    m.box("glass", -hw + 0.5, hw - 2.0, 0.8, 2.4, hd - 0.02, hd + 0.04)
    m.box("glass", hw - 0.02, hw + 0.04, 0.8, 2.4, -hd + 1.0, hd - 1.0)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.4, 1.3, 3.2, margin=1.0, shutters="shutter_green")
    m.windows("window", "right", hw, hd, [st + 0.9], 1.4, 1.3, 3.2, margin=1.0, shutters="shutter_green")
    m.box("poster", -hw + 0.3, -hw + 2.5, st + 1.8, st + 2.8, hd, hd + 0.04)


@building("gasolinera", "Roadside fuel station",
          "A fuel station with a wide canopy over four pumps, a small shop with a tyre counter and a tall price sign without lettering, found at every junction of the region's highways.",
          "commercial", storeys=1, jobs=14, visitors=140, zones=["commercial"], available="1930", basement_levels=0)
def gasolinera(m):
    w, d = 26.0, 18.0
    m.cbox("concrete", 0, 0, w, d, 0.0, 0.15)
    m.cbox("paint_white", -3.0, -2.0, 18.0, 10.0, 4.6, 5.3)
    m.cbox("red_paint", -3.0, -2.0, 18.4, 10.4, 5.0, 5.2)
    for x, z in ((-9.0, -6.0), (3.0, -6.0), (-9.0, 2.0), (3.0, 2.0)):
        m.box("steel", x - 0.2, x + 0.2, 0.0, 4.6, z - 0.2, z + 0.2)
    for x in (-6.0, 0.0):
        for z in (-4.0, 0.0):
            m.cbox("red_paint", x, z, 0.8, 0.6, 0.15, 1.6)
    m.cbox("lw_yellow", 8.5, 5.0, 8.0, 7.0, 0.15, 3.6)
    m.box("glass", 4.6, 12.4, 0.6, 2.6, 8.5 - 0.02, 8.55)
    m.box("concrete_dark", 4.2, 12.8, 3.6, 3.9, 1.0, 8.9)
    m.box("steel", 9.5, 9.8, 0.15, 8.0, -7.5, -7.2)       # price pole
    m.cbox("red_paint", 9.65, -7.35, 2.4, 0.5, 6.4, 8.0)


@building("borracharia", "Tyre and repair shed",
          "A shed open to the street with stacks of tyres, a jack on a ramp and a painted board, the neighbourhood tyre and repair workshop of the Brazilian borracharia and the Mexican llantera.",
          "commercial", storeys=1, jobs=7, visitors=25, zones=["commercial"], available="1950", basement_levels=0)
def borracharia(m):
    w, d, h = 14.0, 16.0, 5.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete", 0, 0, w, d, 0.0, 0.2)
    m.box("lw_orange", -hw, hw, 0.2, h, -hd, -hd + 0.3)
    m.box("lw_orange", -hw, -hw + 0.3, 0.2, h, -hd, hd)
    m.box("lw_orange", hw - 0.3, hw, 0.2, h, -hd, hd)
    m.gable_roof("corrugated", -hw - 0.3, hw + 0.3, -hd - 0.2, hd + 0.8, h, 1.4, along="x")
    for k in range(5):
        m.frustum("tyre", -hw + 1.2 + (k % 2) * 0.3, 2 - hd + 1.0, 0.45, 0.45, 0.2 + k * 0.3, 0.5 + k * 0.3, seg=8)
    m.box("paint_black", -3.0, 1.0, 0.2, 0.6, -2.0, 3.0)     # service ramp
    m.box("yellow_paint", hw - 3.5, hw - 0.5, 3.4, 4.4, hd - 0.02, hd + 0.05)


@building("centro-comercial", "Shopping centre",
          "A two-level shopping centre with a glazed entrance hall, a long blank wall of rendered concrete in strong colours, a parking deck on the roof and a tall sign pylon, the mall that anchors the suburbs of Mexico City, São Paulo and Bogotá.",
          "commercial", storeys=2, jobs=320, visitors=2200, zones=["commercial"], basement_levels=2, available="1985")
def centro_comercial(m):
    w, d, st = 34.0, 34.0, 7.0
    hw, hd = w / 2, d / 2
    m.cbox("lw_cobalt", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("concrete_light", 0, 0, w + 0.4, d + 0.4, 2 * st, 2 * st + 0.4)
    m.box("glass_blue", -8.0, 8.0, 0.4, 2 * st - 0.6, hd - 0.02, hd + 0.1)
    m.box("concrete_dark", -8.5, 8.5, 2 * st - 0.6, 2 * st - 0.2, hd, hd + 3.0)
    m.cbox("concrete", 0, 0, w - 4.0, d - 6.0, 2 * st + 0.4, 2 * st + 0.5)
    for k in range(5):
        m.box("concrete_dark", -hw + 3.0 + k * 6.5, -hw + 3.1 + k * 6.5, 2 * st + 0.5, 2 * st + 3.0, -hd + 3.0, hd - 3.0)
    m.box("steel", -hw + 1.0, -hw + 1.8, 0.0, 16.0, hd + 1.5, hd + 2.3)   # sign pylon
    m.cbox("red_paint", -hw + 1.4, hd + 1.9, 3.0, 0.4, 12.0, 16.0)
    for x in (-12.0, 12.0):
        m.box("lw_yellow", x - 2.5, x + 2.5, 0.4, 5.0, hd - 0.02, hd + 0.05)


@building("galeria-pasaje", "Shopping arcade",
          "A covered shopping passage between two streets, three storeys of shops, offices and flats along a glass-roofed gallery, the pasaje and galería of Buenos Aires, Santiago and Montevideo.",
          "commercial", storeys=3, households=10, jobs=70, visitors=300, zones=["mixed"], basement_levels=1, available="1910")
def galeria_pasaje(m):
    w, d, st = 17.0, 28.0, 4.2
    hw, hd = w / 2, d / 2
    m.cbox("render_cream", 0, 0, w, d, 0.0, 3 * st)
    m.cbox("trim_white", 0, 0, w + 0.3, d + 0.3, 3 * st, 3 * st + 0.5)
    m.box("iron", -2.5, 2.5, 0.0, 6.0, hd - 0.1, hd + 0.1)   # the arch
    m.cbox("window", 0, 0, 5.0, d - 0.4, 0.0, 5.0)
    m.cbox("glass", 0, 0, 5.6, d - 1.0, 3 * st + 0.5, 3 * st + 1.6)
    for k in range(5):
        m.cbox("iron", 0, -hd + 2.0 + k * 6.5, 5.7, 0.15, 3 * st + 0.5, 3 * st + 1.8)
    m.windows("window", "front", hw, hd, sills(0, st, 3, 1.2), 1.4, 1.9, 3.0, margin=1.0, frame="trim_white")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 3, 1.2), 1.4, 1.9, 3.4, margin=1.2, frame="trim_white")
    for f in (1, 2):
        m.facade_box("iron", "front", hw, hd, -hw + 2.0, hw - 2.0, f * st, f * st + 0.9, 0.5, back=0.46)


@building("supermercado", "Supermarket",
          "A single-storey supermarket with a deep entrance canopy, a high front wall for the sign, a loading dock behind and a car park, the neighbourhood supermercado of the region.",
          "commercial", storeys=1, jobs=45, visitors=800, zones=["commercial"], available="1960", basement_levels=0)
def supermercado(m):
    w, d, h = 30.0, 28.0, 7.0
    hw, hd = w / 2, d / 2
    m.cbox("lw_yellow", 0, 0, w, d, 0.0, h)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, h, h + 0.4)
    m.box("red_paint", -hw, hw, h - 2.2, h + 0.4, hd, hd + 0.1)   # sign board
    m.box("concrete_light", -6.0, 6.0, 4.0, 4.3, hd, hd + 4.5)
    for x in (-5.5, 5.5):
        m.box("steel", x - 0.15, x + 0.15, 0.0, 4.0, hd + 4.2, hd + 4.5)
    m.box("glass", -5.0, 5.0, 0.2, 3.6, hd - 0.02, hd + 0.05)
    m.box("concrete_dark", hw - 6.0, hw, 0.0, 1.3, -hd - 1.5, -hd)   # loading dock
    m.box("iron", hw - 5.5, hw - 0.5, 1.3, 3.4, -hd - 0.1, -hd + 0.05)


@building("oficinas-brise-soleil", "Office block with sun-breakers",
          "A six-storey office block of concrete with a deep grid of fixed sun-breakers over the glass, the climate-answering modernist offices of Rio, Brasília and Santiago.",
          "office", storeys=6, jobs=380, visitors=40, zones=["commercial"], available="1950")
def oficinas_brise_soleil(m):
    w, d, st, n = 26.0, 16.0, 3.7, 6
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("window", 0, 0, w - 0.5, d - 0.5, 0.0, top)
    for f in range(n + 1):
        y = f * st
        m.cbox("concrete_light", 0, 0, w + 0.2, d + 0.2, y - 0.1, y + 0.15)
        if f < n:
            for side in ("front", "back"):
                m.facade_box("concrete_light", side, hw, hd, -hw, hw, y, y + st, 1.0, back=0.95)
    for k in range(9):
        x = -hw + 0.5 + k * (w - 1.0) / 8
        m.box("concrete_light", x - 0.12, x + 0.12, 0.0, top, hd, hd + 1.0)
    m.box("concrete_dark", -2.5, 2.5, 0.0, 3.0, hd - 0.02, hd + 0.2)
    m.cbox("concrete_dark", 4.0, 0, 8.0, 6.0, top + 0.15, top + 2.6)


@building("oficinas-vidrio", "Glass office block",
          "A seven-storey office block with a mirrored glass skin, a recessed entrance and a rooftop plant, the speculative office building of every Latin American business district.",
          "office", storeys=7, jobs=520, visitors=60, zones=["commercial"], available="1985")
def oficinas_vidrio(m):
    w, d, st, n = 28.0, 20.0, 3.2, 7
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("glass_green", 0, 0, w, d, 0.0, top)
    for f in range(1, n):
        m.cbox("steel", 0, 0, w + 0.1, d + 0.1, f * st - 0.12, f * st + 0.12)
    for k in range(1, 7):
        x = -hw + k * w / 7
        m.box("steel", x - 0.08, x + 0.08, 0.0, top, hd, hd + 0.1)
    m.box("concrete_dark", -3.5, 3.5, 0.0, 4.0, hd - 0.1, hd + 0.2)
    m.cbox("concrete_dark", 0, 0, w, d, top, top + 0.5)
    m.cbox("steel", 0, 0, 10.0, 8.0, top + 0.5, top + 1.8)


@building("banco-sucursal", "Bank branch with a portico",
          "A two-storey bank branch of stone and glass with a columned portico, a clock and a flag, in the neoclassical manner of the region's town centres.",
          "office", storeys=2, jobs=45, visitors=140, zones=["commercial"], available="1900", basement_levels=1)
def banco_sucursal(m):
    w, d, st = 18.0, 22.0, 4.6
    hw, hd = w / 2, d / 2
    m.cbox("render_cream", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("trim_white", 0, 0, w + 0.4, d + 0.4, 2 * st, 2 * st + 0.5)
    m.box("trim_white", -5.0, 5.0, 2 * st, 2 * st + 2.0, hd, hd + 3.0)    # pediment block
    for x in (-4.5, -1.5, 1.5, 4.5):
        m.frustum("trim_white", x, hd + 2.5, 0.4, 0.4, 0.0, 2 * st, seg=8)
    m.box("trim_white", -5.2, 5.2, 2 * st - 0.5, 2 * st, hd - 0.2, hd + 3.0)
    m.box("glass", -3.0, 3.0, 0.2, 3.6, hd - 0.02, hd + 0.06)
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, sills(0, st, 2, 1.2), 1.3, 2.2, 3.4, margin=1.5, frame="trim_white")
    m.frustum("steel", 0.0, 0.0, 0.05, 0.05, 2 * st + 0.5, 2 * st + 5.5, seg=6)
    m.box("sign_blue", 0.05, 1.3, 2 * st + 4.0, 2 * st + 5.2, 0.0, 0.04)


@building("torre-corporativa", "Corporate tower",
          "A thirty-storey glass office tower on a stone podium, with a crown of mechanical floors, the headquarters tower of the region's financial districts.",
          "office", storeys=30, jobs=3200, visitors=300, zones=["commercial"], basement_levels=4, tower=True, available="1985")
def torre_corporativa(m):
    w, d, st, n = 40.0, 40.0, 4.0, 30
    pod = 10.0
    top = pod + n * st
    m.cbox("stone_masonry", 0, 0, w + 10.0, d + 10.0, 0.0, pod)
    m.box("glass_blue", -(w + 10.0) / 2 + 2.0, (w + 10.0) / 2 - 2.0, 0.4, 7.0, (d + 10.0) / 2 - 0.02, (d + 10.0) / 2 + 0.06)
    m.cbox("glass_blue", 0, 0, w, d, pod, top)
    for f in range(1, n):
        m.cbox("steel", 0, 0, w + 0.12, d + 0.12, pod + f * st - 0.1, pod + f * st + 0.1)
    for k in range(1, 8):
        for sz in (-1, 1):
            m.box("steel", -w / 2 + k * w / 8 - 0.1, -w / 2 + k * w / 8 + 0.1, pod, top, sz * d / 2 - (0.08 if sz < 0 else -0.08) - 0.1 + 0.1, sz * d / 2 + (0.1 if sz > 0 else -0.1))
    m.cbox("concrete_dark", 0, 0, w - 4.0, d - 4.0, top, top + 6.0)
    m.cbox("steel", 0, 0, 8.0, 8.0, top + 6.0, top + 9.0)
    m.cbox("steel", 0, 0, 0.8, 0.8, top + 9.0, top + 22.0)
    m.cbox("beacon_red", 0, 0, 0.5, 0.5, top + 22.0, top + 22.5)


@building("torre-reforma", "Tapered office tower",
          "A forty-storey office tower that narrows in setbacks to a pointed crown, with a lit spire, the tall tower of the avenues of Mexico City and Santiago.",
          "office", storeys=40, jobs=4200, visitors=350, zones=["commercial"], basement_levels=5, tower=True, available="2005", countries=["MX", "CL", "CO", "PE", "PA"])
def torre_reforma(m):
    st = 3.9
    tiers = [(38.0, 12), (32.0, 12), (26.0, 10), (18.0, 6)]
    y = 0.0
    for k, (w, n) in enumerate(tiers):
        m.cbox("glass_blue" if k % 2 == 0 else "glass_green", 0, 0, w, w, y, y + n * st)
        for f in range(1, n):
            m.cbox("steel", 0, 0, w + 0.1, w + 0.1, y + f * st - 0.1, y + f * st + 0.1)
        m.cbox("concrete_light", 0, 0, w + 1.0, w + 1.0, y + n * st, y + n * st + 0.6)
        y += n * st + 0.6
    m.pyramid_roof("steel", -4.5, 4.5, -4.5, 4.5, y, 12.0)
    m.cbox("steel", 0, 0, 0.5, 0.5, y + 12.0, y + 28.0)
    m.cbox("beacon_red", 0, 0, 0.5, 0.5, y + 28.0, y + 28.5)


# =============================================================================
# Mixed use
# =============================================================================

@building("mixed-portales", "Arcaded building with homes above",
          "A three-storey building with a covered arcade along the street, shops under it and homes above with balconies, the portales that shade the plazas of colonial towns from Mexico to Bolivia.",
          "commercial", storeys=3, households=6, jobs=14, visitors=80, zones=["mixed"], available="1700")
def mixed_portales(m):
    w, d, st = 16.0, 16.0, 3.8
    hw, hd = w / 2, d / 2
    m.cbox("lw_ochre", 0, 0, w, d - 3.0, 0.0, 3 * st)
    m.box("render_cream", -hw, hw, 3.6, 3 * st, hd - 3.0, hd)     # the floors over the arcade
    m.box("render_cream", -hw, hw, 0.0, 0.5, hd - 3.0, hd)
    for k in range(5):
        x = -hw + 1.5 + k * (w - 3.0) / 4
        m.box("render_cream", x - 0.45, x + 0.45, 0.0, 3.6, hd - 0.9, hd)   # arcade piers
    for k in range(4):
        x = -hw + 1.5 + (k + 0.5) * (w - 3.0) / 4
        m.box("render_cream", x - 1.2, x + 1.2, 3.0, 3.6, hd - 0.9, hd)     # arches' crowns
    m.box("glass", -hw + 0.5, hw - 0.5, 0.6, 2.8, hd - 3.02, hd - 2.96)
    for f in (1, 2):
        y = f * st
        for c in (-4.5, 0.0, 4.5):
            m.box("window", c - 0.7, c + 0.7, y + 0.6, y + 2.6, hd - 0.02, hd + 0.06)
            m.box("iron", c - 1.0, c + 1.0, y, y + 0.1, hd, hd + 0.6)
            m.box("iron", c - 1.0, c + 1.0, y + 0.1, y + 1.0, hd + 0.56, hd + 0.6)
    tile_hip(m, -hw, hw, -hd + 3.0, hd, 3 * st, 2.0, eave=0.4)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 3), 1.0, 1.6, 3.5, margin=1.5)


@building("mixed-shop-flats", "Shops with flats above",
          "A five-storey building of shops on the ground floor and flats above with balconies, a flat roof and a water tank, the edificio that fills the avenues of Bogotá and Lima.",
          "commercial", storeys=5, households=16, jobs=10, visitors=60, zones=["mixed"], available="1960")
def mixed_shop_flats(m):
    w, d, st, n = 14.0, 20.0, 3.0, 5
    hw, hd = w / 2, d / 2
    top = n * st + 0.8
    m.cbox("lw_salmon", 0, 0, w, d, 0.0, top)
    m.box("glass", -hw + 0.5, hw - 0.5, 0.3, 3.2, hd - 0.02, hd + 0.06)
    m.box("awning_blue", -hw + 0.4, hw - 0.4, 3.3, 3.5, hd, hd + 1.3)
    for f in range(1, n):
        y = f * st + 0.8
        m.facade_box("concrete_light", "front", hw, hd, -hw + 0.5, hw - 0.5, y - 0.12, y + 0.1, 1.2)
        m.facade_box("iron", "front", hw, hd, -hw + 0.5, hw - 0.5, y + 0.1, y + 1.0, 1.2, back=1.16)
        for c in (-3.5, 0.0, 3.5):
            m.facade_box("window", "front", hw, hd, c - 0.9, c + 0.9, y + 0.5, y + 2.2, 0.04)
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, sills(0.8, st, 4), 1.2, 1.4, 3.2, margin=1.5)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, top, top + 0.4)
    caixa(m, -2.5, top + 0.4, -3.0)


@building("mixed-copacabana", "Seafront apartment block with shops",
          "A ten-storey apartment block of narrow bays with striped balconies over a row of shops and a covered pavement, the seafront building of Copacabana and of every Brazilian beach town.",
          "commercial", storeys=10, households=20, jobs=20, visitors=100, zones=["mixed"], basement_levels=1, available="1950", countries=["BR", "UY", "AR", "CO"])
def mixed_copacabana(m):
    w, d, st, n = 16.0, 10.0, 3.1, 10
    hw, hd = w / 2, d / 2
    top = 4.0 + (n - 1) * st
    m.cbox("lw_yellow", 0, 0, w, d, 0.0, top)
    m.cbox("lw_turquoise", 0, 0, w + 0.1, d + 0.1, 0.0, 4.0)
    m.box("glass", -hw + 0.5, hw - 0.5, 0.3, 3.4, hd - 0.02, hd + 0.06)
    m.box("awning_red", -hw + 0.3, hw - 0.3, 3.5, 3.7, hd, hd + 1.8)
    for f in range(1, n):
        y = 4.0 + (f - 1) * st
        m.facade_box("concrete_light", "front", hw, hd, -hw, hw, y - 0.12, y + 0.1, 1.3)
        m.facade_box("trim_white", "front", hw, hd, -hw, hw, y + 0.1, y + 1.0, 1.3, back=1.24)
        for c in (-5.5, -1.8, 1.8, 5.5):
            m.facade_box("window", "front", hw, hd, c - 1.0, c + 1.0, y + 0.5, y + 2.4, 0.04)
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, sills(4.0, st, n - 1), 1.2, 1.5, 3.4, margin=1.5)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, top, top + 0.5)
    caixa(m, 3.0, top + 0.5, -2.0, 3.0, 3.0)


@building("mixed-casa-comercio", "Shophouse",
          "A narrow two-storey shophouse with a shop below behind a roll-up shutter and the family's rooms above under a flat slab roof with a water tank, the casa-comercio of every town.",
          "commercial", storeys=2, households=2, jobs=3, visitors=25, zones=["mixed"], available="1930", basement_levels=0)
def mixed_casa_comercio(m):
    w, d, st = 8.0, 15.0, 3.2
    hw, hd = w / 2, d / 2
    m.cbox("lw_blue", 0, 0, w, d, 0.0, st)
    m.cbox("lw_orange", 0, 0, w, d, st, 2 * st)
    m.cbox("concrete_light", 0, 0, w + 0.2, d + 0.2, 2 * st, 2 * st + 0.3)
    m.box("iron", -hw + 0.4, hw - 2.0, 0.0, 2.6, hd - 0.02, hd + 0.06)
    door_at(m, "front", hw, hd, hw - 1.0, 0.9, 2.2)
    m.box("awning_green", -hw + 0.3, hw - 1.8, 2.8, 3.0, hd, hd + 1.2)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.5, 1.3, 3.4, margin=1.0, shutters="shutter_green")
    tinaco(m, 0.0, 2 * st + 0.3, -3.5, "tank_blue", r=0.55, h=1.0)
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, sills(0, st, 2), 1.0, 1.1, 3.8, margin=1.5)


@building("mercado-municipal", "Municipal market",
          "A big market hall of brick and iron under a long arched roof with a clerestory, a tiled entrance gable and stalls along its aisles, the mercado municipal of Latin American towns.",
          "commercial", storeys=1, jobs=95, visitors=900, zones=["commercial"], available="1880", basement_levels=0)
def mercado_municipal(m):
    w, d, h = 32.0, 34.0, 9.0
    hw, hd = w / 2, d / 2
    m.cbox("lw_ochre", 0, 0, w, d, 0.0, 6.0)
    m.taper("corrugated", w + 1.0, w - 12.0, 6.0, h + 1.5, -hd - 0.4, hd + 0.4, -hd - 0.4, hd + 0.4)
    m.box("glass", -hw + 5.0, hw - 5.0, h - 0.2, h + 1.3, -hd + 1.0, hd - 1.0)
    for k in range(6):
        x = -hw + 2.5 + k * (w - 5.0) / 5
        m.box("concrete_light", x - 0.4, x + 0.4, 0.0, 6.0, hd, hd + 0.2)
        m.box("shutter_blue", x + 0.6, x + 2.6, 0.0, 3.8, hd, hd + 0.05)
    m.box("trim_white", -5.0, 5.0, 6.0, 11.5, hd - 0.05, hd + 0.5)
    m.gable_roof("terracotta", -5.0, 5.0, hd - 0.2, hd + 1.2, 11.0, 1.0, along="x")
    door_at(m, "front", hw, hd, 0.0, 4.0, 4.2, "iron")
    for sx in (-1, 1):
        m.box("lw_ochre", sx * hw - 0.2, sx * hw + 0.2, 6.0, h + 1.0, -hd, hd)


# =============================================================================
# Industry
# =============================================================================

@building("galpon-logistico", "Steel warehouse",
          "A long steel-framed warehouse with a shallow gabled roof of corrugated sheet, a row of loading docks and a small office block, the galpón of the region's logistics parks.",
          "industrial", storeys=1, jobs=70, visitors=0, zones=["industrial"], available="1970", basement_levels=0)
def galpon_logistico(m):
    w, d, h = 36.0, 56.0, 9.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, h - 1.5)
    m.gable_roof("corrugated", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, h - 1.5, 1.8, along="z")
    m.box("lw_blue", -hw, hw, h - 4.0, h - 1.5, hd, hd + 0.05)
    for k in range(6):
        x = -hw + 4.0 + k * 5.5
        m.box("concrete_dark", x - 1.5, x + 1.5, 0.0, 1.4, -hd - 1.8, -hd)
        m.box("iron", x - 1.3, x + 1.3, 1.4, 4.4, -hd - 0.02, -hd + 0.05)
    m.cbox("lw_yellow", -hw + 3.0, hd + 2.0, 8.0, 4.0, 0.0, 3.6)
    m.box("glass", -hw - 0.5, -hw + 6.5, 0.8, 2.6, hd + 3.98, hd + 4.03)


@building("fabrica-maquila", "Assembly factory with a loading dock",
          "A wide two-storey assembly plant of concrete panels and steel sheet with ribbon windows, a loading dock, a gatehouse and a canteen annex, the maquiladora of northern Mexico and its cousins across Central America.",
          "industrial", storeys=2, jobs=260, visitors=0, zones=["industrial"], available="1970", basement_levels=0, countries=["MX", "GT", "SV", "HN", "NI", "CR", "DO"])
def fabrica_maquila(m):
    w, d, st = 44.0, 30.0, 5.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, 2 * st, 2 * st + 0.5)
    m.box("window", -hw + 2.0, hw - 2.0, 6.5, 8.5, hd - 0.02, hd + 0.05)
    m.box("window", -hw + 2.0, hw - 2.0, 1.5, 3.5, hd - 0.02, hd + 0.05)
    m.box("lw_blue", -hw, hw, 4.5, 5.2, hd, hd + 0.06)
    for k in range(4):
        x = -hw + 8.0 + k * 9.0
        m.box("concrete_dark", x - 1.8, x + 1.8, 0.0, 1.3, -hd - 2.0, -hd)
        m.box("iron", x - 1.6, x + 1.6, 1.3, 4.3, -hd - 0.02, -hd + 0.05)
    m.cbox("lw_yellow", -hw - 4.0, hd + 0.0, 6.0, 5.0, 0.0, 3.2)
    m.cbox("lw_salmon", hw + 4.0, 4.0, 8.0, 10.0, 0.0, 4.5)
    for x in (-10.0, 6.0):
        m.cbox("steel", x, -4.0, 2.4, 2.4, 2 * st + 0.5, 2 * st + 2.5)


@building("ingenio-azucarero", "Sugar mill",
          "A sugar mill with a long cane yard, a mill hall of brick and iron, a boiler house with a tall chimney, and a storage shed for the sacks, the ingenio that works the harvest in Brazil, Cuba, Colombia and Central America.",
          "industrial", storeys=2, jobs=300, visitors=0, zones=["industrial"], available="1860", basement_levels=0)
def ingenio_azucarero(m):
    m.cbox("brick_red", -8.0, -4.0, 30.0, 22.0, 0.0, 16.0)             # mill hall
    m.gable_roof("corrugated", -23.5, 7.5, -15.5, 7.5, 16.0, 3.5, along="x")
    m.cbox("concrete_light", 14.0, -6.0, 16.0, 16.0, 0.0, 12.0)          # boiler house
    m.cbox("brick_red", 14.0, 6.0, 8.0, 8.0, 0.0, 22.0)                  # chimney base
    m.frustum("brick_red", 14.0, 6.0, 2.2, 1.4, 22.0, 42.0, seg=10)
    m.frustum("iron", 14.0, 6.0, 1.5, 1.5, 42.0, 42.8, seg=10)
    m.cbox("corrugated", -4.0, 14.0, 44.0, 12.0, 0.0, 7.0)               # sack store
    m.gable_roof("corrugated", -26.0, 18.0, 8.0, 20.0, 7.0, 2.0, along="x")
    for k in range(5):
        m.box("timber", -26.0 + k * 3.0, -24.0 + k * 3.0, 0.0, 3.0 + (k % 2), -20.0, -16.0)  # stacked cane
    m.box("steel", -23.0, -8.0, 4.0, 6.0, -19.0, -17.0)                   # cane conveyor
    m.beam("steel", (-23.0, 4.0, -18.0), (-14.0, 15.0, -10.0), 0.9)
    for x in (-3.0, 4.0):
        m.frustum("steel", x, -4.0, 1.4, 1.4, 16.0, 20.0, seg=8)


@building("concentradora", "Ore concentrator",
          "A mineral processing plant of tall sheds, a crushing tower, conveyor galleries, ball mills and round thickener tanks beside a stockpile, as at the copper mines of Chile and Peru.",
          "industrial", storeys=3, jobs=420, visitors=0, zones=["industrial"], available="1920", basement_levels=0)
def concentradora(m):
    m.cbox("corrugated", -12.0, -4.0, 30.0, 26.0, 0.0, 20.0)
    m.gable_roof("corrugated", -27.5, 3.5, -17.5, 9.5, 20.0, 4.0, along="x")
    m.cbox("concrete_light", 14.0, -14.0, 14.0, 14.0, 0.0, 36.0)       # crushing tower
    m.box("steel", 8.0, 20.0, 36.0, 38.0, -20.0, -8.0)
    m.beam("steel", (-6.0, 20.0, 5.0), (12.0, 36.0, -10.0), 1.4)       # conveyor gallery
    m.beam("paint_grey", (-6.0, 20.5, 5.0), (12.0, 36.5, -10.0), 0.6)
    for x, z in ((12.0, 14.0), (28.0, 14.0)):
        m.frustum("concrete", x, z, 8.5, 8.5, 0.0, 5.0, seg=12)         # thickeners
        m.frustum("steel", x, z, 8.7, 0.8, 5.0, 6.2, seg=12)
    m.frustum("steel", -14.0, 16.0, 4.0, 4.0, 0.0, 9.0, seg=12)         # ball mill drum
    m.ellipsoid("rubber", 6.0, 5.0, 20.0, 12.0, 5.0, 10.0, seg=12, rings=4)   # stockpile
    m.frustum("steel", -26.0, 10.0, 0.9, 0.9, 20.0, 34.0, seg=8)


# =============================================================================
# Services
# =============================================================================

@building("escuela-primaria", "Primary school with an open court",
          "A one-storey school of classrooms along open walkways round a paved court with a roofed multi-use pitch and a flagpole, the escuela of every town, painted in its own colours.",
          "service", storeys=1, jobs=28, visitors=320, available="1920", basement_levels=0)
def escuela_primaria(m):
    w, d, h = 44.0, 30.0, 4.2
    hw, hd = w / 2, d / 2
    m.box("lw_yellow", -hw, hw, 0.0, h, hd - 8.0, hd)
    m.box("lw_yellow", -hw, -hw + 8.0, 0.0, h, -hd, hd - 8.0)
    m.box("lw_yellow", hw - 8.0, hw, 0.0, h, -hd, hd - 8.0)
    m.cbox("concrete", 0, -hd / 2 - 2.0, w - 16.0, hd - 3.0, 0.0, 0.1)
    m.gable_roof("corrugated_red", -hw - 0.5, hw + 0.5, hd - 8.5, hd + 1.0, h, 1.6, along="x")
    m.gable_roof("corrugated_red", -hw - 0.5, -hw + 8.5, -hd - 0.5, hd - 8.5, h, 1.6, along="z")
    m.gable_roof("corrugated_red", hw - 8.5, hw + 0.5, -hd - 0.5, hd - 8.5, h, 1.6, along="z")
    m.box("lw_blue", -hw, hw, 0.0, 1.0, hd, hd + 0.06)
    m.windows("window", "front", hw, hd, [1.2], 1.6, 1.4, 3.4, margin=2.0)
    m.cbox("iron", 0, -hd + 4.0, 14.0, 10.0, 5.2, 5.4)                   # the roofed pitch
    for x in (-7.0, 7.0):
        for z in (-hd + 0.6, -hd + 7.4):
            m.box("steel", x - 0.1, x + 0.1, 0.1, 5.2, z - 0.1, z + 0.1)
    m.frustum("steel", -hw + 3.0, hd - 10.0, 0.08, 0.05, 0.0, 8.0, seg=6)   # flagpole
    m.box("lw_blue", -hw + 3.0, -hw + 4.5, 6.2, 7.4, hd - 10.0, hd - 9.95)


@building("colegio-secundario", "Secondary school",
          "A three-storey secondary school of rendered concrete with a long ribbon of classroom windows, a covered entrance and a roof terrace, the colegio and liceo of the cities.",
          "service", storeys=3, jobs=70, visitors=900, available="1950", basement_levels=0)
def colegio_secundario(m):
    w, d, st = 48.0, 22.0, 3.8
    hw, hd = w / 2, d / 2
    m.cbox("lw_turquoise", 0, 0, w, d, 0.0, 3 * st)
    m.cbox("concrete_light", 0, 0, w + 0.2, d + 0.2, 3 * st, 3 * st + 0.4)
    m.box("concrete_light", -3.0, 3.0, 0.0, 4.6, hd, hd + 3.0)
    for f in range(3):
        m.box("window", -hw + 1.5, hw - 1.5, f * st + 1.0, f * st + 2.6, hd - 0.02, hd + 0.05)
        m.box("concrete_light", -hw, hw, f * st + 2.7, f * st + 2.85, hd, hd + 0.6)
    m.box("lw_cobalt", -hw, hw, 0.0, 1.0, hd, hd + 0.05)
    m.windows("window", "back", hw, hd, sills(0, st, 3, 1.0), 1.8, 1.6, 3.5, margin=2.0)
    m.cbox("concrete_dark", 10.0, 0, 8.0, 6.0, 3 * st + 0.4, 3 * st + 2.8)


@building("centro-de-salud", "Neighbourhood health centre",
          "A single-storey health centre with a covered drop-off, a waiting porch with benches, a pharmacy window and a green cross sign, the posto de saúde and centro de salud of the neighbourhoods.",
          "service", storeys=1, jobs=24, visitors=160, available="1960", basement_levels=0)
def centro_de_salud(m):
    w, d, h = 26.0, 16.0, 4.2
    hw, hd = w / 2, d / 2
    m.cbox("paint_white", 0, 0, w, d, 0.0, h)
    m.cbox("lw_turquoise", 0, 0, w + 0.1, d + 0.1, 0.0, 1.0)
    m.box("concrete_dark", -hw - 0.3, hw + 0.3, h, h + 0.3, -hd - 0.3, hd + 1.0)
    m.box("concrete_light", -6.0, 6.0, 3.6, 3.9, hd, hd + 4.0)
    for x in (-5.5, 5.5):
        m.box("steel", x - 0.15, x + 0.15, 0.0, 3.6, hd + 3.6, hd + 3.9)
    m.windows("window", "front", hw, hd, [1.1], 1.5, 1.4, 3.5, margin=1.5, frame="trim_white")
    m.box("glass", -2.5, 2.5, 0.2, 2.6, hd - 0.02, hd + 0.05)
    m.box("green_paint", 4.6, 6.2, 2.4, 3.2, hd + 0.05, hd + 0.1)
    m.box("green_paint", 5.1, 5.7, 1.9, 3.7, hd + 0.05, hd + 0.1)
    m.cbox("concrete_dark", 6.0, 0, 4.0, 4.0, h + 0.3, h + 1.5)


@building("hospital-regional", "Regional hospital",
          "A six-storey hospital of concrete and glass with a long ward block, a low emergency wing with an ambulance bay, a rooftop helipad and green sun-screens, the hospital regional of a provincial capital.",
          "service", storeys=6, jobs=1100, visitors=450, available="1960", basement_levels=1)
def hospital_regional(m):
    st = 3.8
    m.cbox("paint_white", 0, 0, 56.0, 18.0, 0.0, 6 * st)
    m.cbox("lw_turquoise", 0, 0, 56.2, 18.2, 3 * st, 3 * st + 0.5)
    m.cbox("paint_white", -16.0, 20.0, 24.0, 22.0, 0.0, 2 * st)           # emergency wing
    m.box("concrete_light", -26.0, -6.0, 5.6, 6.0, 26.0, 33.0)
    for x in (-24.0, -8.0):
        m.box("steel", x - 0.2, x + 0.2, 0.0, 5.6, 30.0, 30.3)
    m.box("red_paint", -22.0, -10.0, 2.0, 2.8, 31.0, 31.05)
    m.windows("window", "front", 28.0, 9.0, sills(0, st, 6, 1.0), 1.8, 1.7, 3.6, margin=1.5)
    for k in range(5):
        x = -24.0 + k * 12.0
        m.box("lw_green", x - 4.0, x + 4.0, 3.0, 6 * st - 0.2, 9.0, 9.4)
    m.cbox("concrete_dark", 0, 0, 56.0, 18.0, 6 * st, 6 * st + 0.4)
    m.frustum("concrete_light", 20.0, 0.0, 6.0, 6.0, 6 * st + 0.4, 6 * st + 0.6, seg=14)    # helipad
    m.box("yellow_paint", 19.0, 21.0, 6 * st + 0.62, 6 * st + 0.64, -3.0, 3.0)
    m.cbox("concrete_dark", -16.0, 0, 10.0, 6.0, 6 * st + 0.4, 6 * st + 2.8)


@building("comisaria", "Police station",
          "A two-storey police station of rendered concrete with a covered gate for patrol pickups, barred windows, a radio mast and a flag, the comisaría of the town.",
          "service", storeys=2, jobs=44, visitors=40, available="1950", basement_levels=1)
def comisaria(m):
    w, d, st = 24.0, 16.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("lw_blue", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("paint_white", 0, 0, w + 0.2, d + 0.2, 2 * st - 0.6, 2 * st)
    m.cbox("concrete_dark", 0, 0, w + 0.4, d + 0.4, 2 * st, 2 * st + 0.5)
    m.box("glass", -hw + 1.0, -hw + 6.0, 0.4, 2.8, hd - 0.02, hd + 0.05)
    m.box("concrete_light", hw - 8.0, hw - 1.0, 3.2, 3.5, hd, hd + 4.5)
    m.box("iron", hw - 7.5, hw - 1.5, 0.0, 3.2, hd - 0.02, hd + 0.05)
    for k in range(4):
        m.box("iron", -hw + 1.0 + k * 3.2, -hw + 1.1 + k * 3.2, st + 0.7, st + 2.4, hd, hd + 0.06)
        m.box("window", -hw + 0.8 + k * 3.2, -hw + 2.6 + k * 3.2, st + 0.8, st + 2.4, hd - 0.02, hd + 0.03)
    m.frustum("steel", -hw + 2.0, 0.0, 0.1, 0.07, 2 * st + 0.5, 2 * st + 12.0, seg=6)    # radio mast
    m.box("blue_paint", -hw - 0.2, hw + 0.2, st - 0.1, st + 0.1, hd, hd + 0.1)


@building("bomberos", "Fire station",
          "A fire station with wide bay doors for two engines, a tower for drying hoses and a training platform, painted red and white, the cuartel de bomberos of the region.",
          "service", storeys=2, jobs=36, visitors=0, available="1930", basement_levels=1)
def bomberos(m):
    w, d, st = 26.0, 20.0, 4.0
    hw, hd = w / 2, d / 2
    m.cbox("red_paint", 0, 0, w, d, 0.0, st + 3.0)
    m.cbox("paint_white", 0, 0, w + 0.1, d + 0.1, st + 3.0 - 0.6, st + 3.0)
    for x in (-5.0, 5.0):
        m.box("iron", x - 2.3, x + 2.3, 0.0, 3.7, hd - 0.02, hd + 0.06)
        m.box("yellow_paint", x - 2.3, x + 2.3, 3.7, 3.9, hd - 0.02, hd + 0.08)
    m.cbox("red_paint", hw - 3.0, hd - 3.0, 5.0, 5.0, st + 3.0, st + 14.0)           # hose tower
    m.cbox("paint_white", hw - 3.0, hd - 3.0, 5.2, 5.2, st + 14.0, st + 14.4)
    m.windows("window", "front", hw, hd, [st + 1.0], 1.4, 1.5, 3.2, margin=1.0)
    m.box("blue_paint", -hw, hw, st + 2.0, st + 2.4, hd, hd + 0.05)
    m.gable_roof("corrugated_red", -hw - 0.3, hw - 6.0, -hd - 0.3, hd + 0.3, st + 3.0, 1.2, along="x")


@building("iglesia-colonial", "Colonial church",
          "A stone church with a baroque front between two bell towers, a carved doorway, a whitewashed nave under a tiled roof and a small dome at the crossing, facing the plaza of a colonial town.",
          "service", storeys=1, jobs=3, visitors=450, available="1650", basement_levels=0)
def iglesia_colonial(m):
    w, d = 20.0, 46.0
    hw, hd = w / 2, d / 2
    nave_h = 12.0
    m.cbox("whitewash", 0, -3.0, w - 4.0, d - 8.0, 0.0, nave_h)
    m.gable_roof("terracotta", -hw + 1.7, hw - 1.7, -hd + 1.0, hd - 5.0, nave_h, 3.5, along="z")
    m.cbox("render_ochre", 0, hd - 2.0, w, 4.0, 0.0, 17.0)                   # the front
    for sx in (-1, 1):
        m.cbox("render_ochre", sx * (hw - 2.2), hd - 2.0, 4.4, 4.4, 17.0, 26.0)   # towers
        m.box("window", sx * (hw - 2.2) - 0.7, sx * (hw - 2.2) + 0.7, 19.0, 23.0, hd - 0.2, hd + 0.0)
        m.pyramid_roof("terracotta", sx * (hw - 2.2) - 2.5, sx * (hw - 2.2) + 2.5, hd - 4.5, hd + 0.5, 26.0, 4.0)
    m.box("render_cream", -3.5, 3.5, 17.0, 20.5, hd - 3.8, hd - 0.2)          # gable of the front
    m.gable_roof("render_cream", -4.0, 4.0, hd - 3.9, hd - 0.1, 20.5, 2.2, along="x")
    m.box("door", -1.4, 1.4, 0.0, 5.2, hd - 0.02, hd + 0.1)
    m.box("render_cream", -2.4, 2.4, 0.0, 7.0, hd - 0.05, hd + 0.15)
    m.ellipsoid("copper_green", 0, nave_h + 1.5, -hd + 14.0, 4.5, 3.5, 4.5, seg=10, rings=4)
    m.frustum("steel", 0, -hd + 14.0, 0.1, 0.1, nave_h + 5.0, nave_h + 7.0, seg=4)
    m.box("window", -hw + 1.5, -hw + 1.7, 5.0, 9.0, -8.0, -4.0)


@building("templo-evangelico", "Large evangelical temple",
          "A large hall of rendered concrete with a plain gabled front, a bright cross on a tall pylon, a covered porch, and a car park for the thousands who come on a Sunday, the new temples of Brazil, Guatemala and Chile.",
          "service", storeys=2, jobs=8, visitors=1200, available="1975", basement_levels=1)
def templo_evangelico(m):
    w, d, h = 26.0, 40.0, 11.0
    hw, hd = w / 2, d / 2
    m.cbox("paint_white", 0, 0, w, d, 0.0, h)
    m.gable_roof("corrugated", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, h, 3.5, along="z")
    m.box("lw_cobalt", -hw, hw, 0.0, 3.0, hd, hd + 0.08)
    m.box("glass_blue", -4.0, 4.0, 3.2, h + 2.5, hd, hd + 0.08)
    m.box("concrete_light", -6.0, 6.0, 3.9, 4.2, hd, hd + 5.0)
    for x in (-5.5, 5.5):
        m.box("steel", x - 0.2, x + 0.2, 0.0, 3.9, hd + 4.6, hd + 5.0)
    m.cbox("concrete_light", hw - 2.0, hd - 1.5, 3.0, 3.0, 0.0, 22.0)         # pylon
    m.box("light_warm", hw - 2.2, hw - 1.8, 16.0, 22.0, hd - 0.1, hd + 0.2)
    m.box("light_warm", hw - 3.4, hw - 0.6, 19.0, 19.5, hd - 0.1, hd + 0.2)
    m.windows("window", "left", hw, hd, [2.5], 1.2, 5.0, 4.5, margin=3.0)
    m.windows("window", "right", hw, hd, [2.5], 1.2, 5.0, 4.5, margin=3.0)


@building("alcaldia", "Town hall with a portico",
          "A two-storey town hall of whitewashed walls with a columned portico, a balcony over the door, a clock tower and a flag, facing the main plaza, the palacio municipal and alcaldía.",
          "service", storeys=2, jobs=140, visitors=250, available="1800", basement_levels=1)
def alcaldia(m):
    w, d, st = 36.0, 20.0, 5.0
    hw, hd = w / 2, d / 2
    m.cbox("whitewash", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("lw_yellow", 0, 0, w + 0.1, d + 0.1, 0.0, 1.0)
    m.cbox("render_cream", 0, 0, w + 0.4, d + 0.4, 2 * st, 2 * st + 0.6)
    for k in range(6):
        x = -9.0 + k * 3.6
        m.frustum("trim_white", x, hd + 2.2, 0.45, 0.4, 0.0, 2 * st, seg=8)
    m.box("trim_white", -10.5, 10.5, 2 * st - 0.6, 2 * st, hd - 0.2, hd + 2.6)
    m.gable_roof("terracotta", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 2 * st + 0.6, 2.2, along="x", hip=3.0)
    m.cbox("whitewash", 0, hd - 4.0, 6.0, 6.0, 2 * st + 0.6, 2 * st + 8.0)    # clock tower
    m.cbox("trim_white", 0, hd - 4.0, 6.4, 6.4, 2 * st + 8.0, 2 * st + 8.5)
    m.pyramid_roof("terracotta", -3.0, 3.0, hd - 7.0, hd - 1.0, 2 * st + 8.5, 3.5)
    m.box("light_warm", -0.8, 0.8, 2 * st + 3.8, 2 * st + 5.4, hd - 1.02, hd - 0.97)
    door_at(m, "front", hw, hd, 0.0, 2.4, 3.8, "door")
    for side in ("front", "left", "right", "back"):
        m.windows("window", side, hw, hd, [1.2, st + 1.2], 1.2, 2.4, 4.0, margin=1.5, shutters="shutter_green")
    m.frustum("steel", -hw + 3.0, 0.0, 0.07, 0.05, 2 * st + 0.6, 2 * st + 9.0, seg=6)


# =============================================================================
# Farms
# =============================================================================

@building("hacienda-casa-grande", "Hacienda main house",
          "A long single-storey main house of whitewashed walls with arcaded verandas on a courtyard, a tiled roof, a chapel bell gable and a drying patio, the casa grande of the haciendas and fincas.",
          "agricultural", storeys=1, households=1, jobs=8, zones=["agricultural"], available="1700", basement_levels=0)
def hacienda_casa_grande(m):
    w, d, h = 26.0, 16.0, 4.5
    hw, hd = w / 2, d / 2
    m.box("whitewash", -hw, hw, 0.0, h, hd - 5.0, hd)
    m.box("whitewash", -hw, -hw + 5.0, 0.0, h, -hd, hd - 5.0)
    m.box("whitewash", hw - 5.0, hw, 0.0, h, -hd, hd - 5.0)
    m.gable_roof("terracotta", -hw - 0.5, hw + 0.5, hd - 5.5, hd + 0.6, h, 1.8, along="x")
    m.gable_roof("terracotta", -hw - 0.5, -hw + 5.5, -hd, hd - 5.5, h, 1.8, along="z")
    m.gable_roof("terracotta", hw - 5.5, hw + 0.5, -hd, hd - 5.5, h, 1.8, along="z")
    for k in range(9):
        x = -hw + 1.5 + k * (w - 3.0) / 8
        m.box("timber", x - 0.1, x + 0.1, 0.0, 3.2, hd + 0.9, hd + 1.1)
    m.box("timber_dark", -hw, hw, 3.2, 3.5, hd + 0.9, hd + 1.1)
    m.box("terracotta", -hw - 0.2, hw + 0.2, 3.5, 3.7, hd, hd + 1.3)
    m.cbox("plaza_stone", 0, -hd + 8.0, w - 10.0, 6.0, 0.0, 0.1)
    m.box("whitewash", 6.0, 8.0, h, h + 3.0, hd - 0.2, hd - 0.0)    # bell gable
    m.pyramid_roof("terracotta", 5.8, 8.2, hd - 0.4, hd + 0.2, h + 3.0, 0.8)
    door_at(m, "front", hw, hd, 0.0, 1.6, 2.8, "shutter_blue")
    for c in (-8.0, -4.0, 4.0, 8.0):
        m.facade_box("window", "front", hw, hd, c - 0.6, c + 0.6, 1.0, 2.8, 0.05)


@building("estancia-corral", "Cattle estancia with corral",
          "A low ranch house with a veranda, a wooden corral and a loading chute, a steel windmill pumping water into a trough and a hay shed, the estancia of the pampas and the llanos.",
          "agricultural", storeys=1, households=1, jobs=6, zones=["agricultural"], available="1850", basement_levels=0)
def estancia_corral(m):
    d = 20.0
    hd = d / 2
    m.cbox("whitewash", -6.0, hd - 5.0, 12.0, 8.0, 0.0, 3.6)
    m.gable_roof("corrugated_red", -12.5, 0.5, hd - 9.5, hd - 0.5, 3.6, 2.0, along="x", hip=1.5)
    m.box("timber", -12.0, 0.0, 0.0, 0.2, hd - 0.5, hd + 2.0)
    for x in (-11.5, -6.0, -0.5):
        m.box("timber", x - 0.1, x + 0.1, 0.0, 2.6, hd + 1.8, hd + 2.0)
    m.box("corrugated_red", -12.5, 0.5, 2.6, 2.8, hd - 0.5, hd + 2.2)
    for y in (0.5, 1.0, 1.5):
        m.box("timber", 3.0, 11.8, y, y + 0.1, -hd, -hd + 0.1)
        m.box("timber", 3.0, 11.8, y, y + 0.1, 1.0, 1.1)
        m.box("timber", 3.0, 3.1, y, y + 0.1, -hd, 1.1)
        m.box("timber", 11.7, 11.8, y, y + 0.1, -hd, 1.1)
    for x in [3.0 + k * 1.4 for k in range(7)]:
        m.box("timber_dark", x - 0.08, x + 0.08, 0.0, 1.8, -hd - 0.08, -hd + 0.08)
        m.box("timber_dark", x - 0.08, x + 0.08, 0.0, 1.8, 0.95, 1.1)
    m.cbox("corrugated", -3.0, -hd + 3.0, 8.0, 5.0, 0.0, 3.0)         # hay shed
    m.gable_roof("corrugated", -7.5, 1.5, -hd + 0.2, -hd + 5.8, 3.0, 1.2, along="x")
    m.box("steel", -9.5, -9.3, 0.0, 7.5, -3.2, -3.0)                    # windmill tower and head
    m.beam("steel", (-9.4, 0.0, -3.1), (-9.4, 7.5, -3.1), 0.2)
    m.cbox("steel", -9.4, -3.1, 0.6, 0.6, 7.5, 7.9)
    for ang in range(6):
        a = _m.pi * ang / 3
        m.beam("aluminium", (-9.4, 7.7, -3.0), (-9.4 + 1.8 * _m.sin(a), 7.7 + 1.8 * _m.cos(a), -3.0), 0.12)
    m.cbox("concrete_dark", -7.0, -3.2, 2.5, 1.0, 0.0, 0.6)             # trough


# =============================================================================
# Street furniture
# =============================================================================

@building("lat-street-lamp", "Street lamp with two arms",
          "A steel post with two curved arms and lanterns, the paired lamps that line the avenues and plazas of the region.",
          "prop", icon="lamp", available="1920", basement_levels=0, depth_m=1.0, footing=(0.6, 0.6), centred=True)
def street_lamp(m):
    m.frustum("iron", 0, 0, 0.18, 0.12, 0.0, 0.6, seg=8)
    m.frustum("iron", 0, 0, 0.07, 0.05, 0.6, 5.2, seg=8)
    for sx in (-1, 1):
        m.beam("iron", (0, 5.0, 0), (sx * 0.9, 5.5, 0), 0.07)
        m.frustum("light_warm", sx * 0.95, 0, 0.18, 0.28, 5.15, 5.45, seg=6)
        m.frustum("iron", sx * 0.95, 0, 0.3, 0.0, 5.45, 5.65, seg=6)


@building("lat-pole-transformer", "Utility pole with a transformer and wires",
          "A concrete pole carrying a pole-mounted transformer, a crossarm of insulators, street lamp and a tangle of service cables, the typical distribution pole of the region.",
          "prop", available="1930", basement_levels=0, depth_m=1.2, footing=(0.5, 0.5), centred=True)
def pole_transformer(m):
    m.frustum("concrete_light", 0, 0, 0.17, 0.1, 0.0, 9.0, seg=8)
    m.box("timber_dark", -1.1, 1.1, 8.5, 8.7, -0.1, 0.1)
    for x in (-0.9, -0.3, 0.3, 0.9):
        m.frustum("insulator", x, 0, 0.06, 0.04, 8.7, 9.0, seg=6)
    m.frustum("steel", 0.45, 0.0, 0.3, 0.3, 6.6, 7.8, seg=10)            # the transformer drum
    m.frustum("paint_grey", 0.45, 0.0, 0.2, 0.0, 7.8, 8.0, seg=10)
    m.box("timber_dark", -0.8, 0.8, 6.0, 6.15, -0.1, 0.1)
    for k, x in enumerate((-0.7, -0.2, 0.25, 0.7)):
        m.beam("iron", (x, 6.1, 0.0), (x + 0.1, 3.6 - k * 0.2, 0.9), 0.025)
    m.box("paint_black", -0.1, 0.1, 3.2, 3.9, 0.17, 0.4)
    m.beam("iron", (0, 8.9, 0), (1.3, 8.7, 0), 0.05)
    m.frustum("light_warm", 1.3, 0, 0.15, 0.2, 8.45, 8.7, seg=6)


@building("lat-parada", "Bus stop with a shelter",
          "A roofed bus stop of painted steel on a concrete kerb with a bench, a route board and a bin, the parada of the region's streets, open at the sides for the breeze.",
          "prop", icon="bus", available="1950", basement_levels=0, depth_m=0.6, footing=(4.0, 1.6), transport=1, props_menu=True)
def parada(m):
    m.box("concrete_light", -2.0, 2.0, 0.0, 0.12, -0.8, 0.8)
    for x in (-1.8, 1.8):
        for z in (-0.6, 0.6):
            m.box("lw_cobalt", x - 0.05, x + 0.05, 0.12, 2.6, z - 0.05, z + 0.05)
    m.box("corrugated", -2.1, 2.1, 2.6, 2.75, -0.85, 0.85)
    m.box("lw_cobalt", -2.1, 2.1, 2.45, 2.6, -0.85, -0.7)
    m.box("timber", -1.5, 1.5, 0.45, 0.55, -0.55, -0.15)
    m.box("lw_cobalt", -1.5, 1.5, 0.12, 0.45, -0.55, -0.45)
    m.box("blue_paint", 2.0, 2.04, 1.0, 2.0, -0.4, 0.4)


@building("lat-basurero", "Litter bin",
          "A round steel drum bin on a short post with a flap and a painted band, the public basurero.",
          "prop", icon="trash-2", available="1950", basement_levels=0, depth_m=0.3, footing=(0.55, 0.55), centred=True, props_menu=True)
def basurero(m):
    m.frustum("lw_cobalt", 0, 0, 0.25, 0.28, 0.35, 0.95, seg=10)
    m.frustum("steel", 0, 0, 0.3, 0.28, 0.95, 1.05, seg=10)
    m.frustum("yellow_paint", 0, 0, 0.29, 0.285, 0.55, 0.7, seg=10)
    m.box("iron", -0.03, 0.03, 0.0, 0.35, -0.03, 0.03)
    m.box("iron", -0.3, 0.3, 0.0, 0.04, -0.3, 0.3)


@building("lat-banca", "Plaza bench",
          "A concrete bench with a timber seat and a tiled back, the banca of the plazas.",
          "prop", icon="armchair", available="1900", basement_levels=0, depth_m=0.3, footing=(1.9, 0.6), centred=True, props_menu=True)
def banca(m):
    for sx in (-1, 1):
        m.box("concrete_light", sx * 0.85 - 0.1, sx * 0.85 + 0.1, 0.0, 0.45, -0.25, 0.25)
    m.box("timber", -0.95, 0.95, 0.42, 0.5, -0.25, 0.25)
    m.box("lw_turquoise", -0.95, 0.95, 0.5, 0.95, -0.28, -0.2)
    m.box("lw_yellow", -0.95, 0.95, 0.68, 0.74, -0.28, -0.18)


@building("lat-puesto", "Vendor stall with an umbrella",
          "A street vendor's stall with a counter, a bright umbrella and a cart of crates, selling fruit, snacks and phone credit at corners and bus stops.",
          "prop", icon="store", available="1900", basement_levels=0, depth_m=0.4, footing=(2.6, 2.6), centred=True, props_menu=True)
def puesto(m):
    m.box("timber", -1.0, 1.0, 0.0, 0.9, -0.5, 0.5)
    m.box("lw_yellow", -1.05, 1.05, 0.9, 1.0, -0.55, 0.55)
    m.frustum("steel", 0.0, -0.6, 0.04, 0.04, 0.0, 2.6, seg=6)
    m.frustum("awning_red", 0.0, -0.1, 1.5, 0.15, 2.4, 2.9, seg=8)
    for x in (-0.6, 0.0, 0.6):
        m.box("lw_orange" if x else "lw_green", x - 0.2, x + 0.2, 1.0, 1.25, -0.25, 0.25)
    for sx in (-1, 1):
        m.frustum("tyre", sx * 1.05, 0.55, 0.3, 0.3, 0.0, 0.1, seg=8)
    m.box("timber_dark", -1.0, 1.0, 0.0, 0.1, 0.5, 0.9)


@building("lat-hydrant", "Pillar hydrant",
          "A short red pillar hydrant with two outlets and a cap, standing at the kerb.",
          "prop", available="1930", basement_levels=0, depth_m=0.4, footing=(0.5, 0.5), centred=True, props_menu=True)
def hydrant(m):
    m.frustum("red_paint", 0, 0, 0.16, 0.12, 0.0, 0.9, seg=8)
    m.frustum("red_paint", 0, 0, 0.15, 0.0, 0.9, 1.05, seg=8)
    m.box("red_paint", -0.3, 0.3, 0.55, 0.7, -0.07, 0.07)
    m.box("yellow_paint", -0.3, -0.24, 0.5, 0.75, -0.1, 0.1)
    m.box("yellow_paint", 0.24, 0.3, 0.5, 0.75, -0.1, 0.1)


@building("lat-glorieta", "Plaza bandstand",
          "An octagonal bandstand with an iron roof, slim columns, a railing and steps, the kiosco or glorieta at the heart of the plaza.",
          "prop", icon="music", available="1880", basement_levels=0, depth_m=0.8, footing=(7.0, 7.0), centred=True, props_menu=True)
def glorieta(m):
    m.frustum("concrete_light", 0, 0, 3.5, 3.5, 0.0, 1.0, seg=8)
    m.frustum("concrete", 0, 0, 3.9, 3.9, 0.0, 0.4, seg=8)
    for i in range(8):
        a = 2 * _m.pi * (i + 0.5) / 8
        x, z = 3.0 * _m.cos(a), 3.0 * _m.sin(a)
        m.box("iron", x - 0.1, x + 0.1, 1.0, 4.2, z - 0.1, z + 0.1)
        m.beam("iron", (x, 1.0, z), (3.0 * _m.cos(a + 2 * _m.pi / 8), 1.0, 3.0 * _m.sin(a + 2 * _m.pi / 8)), 0.06)
    m.frustum("copper_green", 0, 0, 4.4, 0.0, 4.2, 6.6, seg=8)
    m.frustum("iron", 0, 0, 0.12, 0.12, 6.6, 7.2, seg=6)
