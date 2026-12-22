"""The buildings, street furniture and signs of the Middle East pack (wave 15, #972): helpers and models for
region_middle_east.py, which writes them. Not a generator itself (no main), so check_generated.py does not run it.

Low-poly models after the region's own forms: flat roofs with parapets and water tanks, courtyards, domes and
minarets, rawshan balconies, arcaded souks, glass towers with sun screens. Original designs, no real building.
Front faces +Z, as everywhere; models are symmetric where they can be, since the game mirrors glTF X.
"""

import math

from lowpoly import MATERIALS, Mesh
from europe_starter import door as door_box, sills

PACK = []   # every building, prop and sign: dicts for europe_city.asset_toml, plus `available`, `countries`, `build`


def reg(id, name, description, type, *, storeys=1, households=0, jobs=0, visitors=0, zones=None, basement_levels=1, depth_m=None,
        footing=None, icon=None, centred=False, available="1980", discontinued=None, countries=None, tall=False, props_menu=False):
    """Registers a builder. `tall` marks a tower at real height, for the high-rise zones (it fits no plot of today's zones)."""
    def wrap(fn):
        PACK.append(dict(
            id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys, households=households,
            jobs=jobs, visitors=visitors, basement_levels=basement_levels,
            depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing, icon=icon, centred=centred,
            recentre=not centred, footing_at=None, available=available, discontinued=discontinued, countries=countries, tall=tall,
            props_menu=props_menu, build=fn))
        return fn
    return wrap


# ---------------------------------------------------------------- parts

def win_all(m, hw, hd, rows, w=1.1, h=1.5, spacing=3.2, frame="trim_white", sides=("front", "back", "left", "right"), margin=1.2, mat="window"):
    for s in sides:
        m.windows(mat, s, hw, hd, rows, w, h, spacing, margin=margin, frame=frame)


def parapet(m, w, d, y, mat="me_stucco", h=0.9, t=0.25):
    hw, hd = w / 2, d / 2
    m.box(mat, -hw, hw, y, y + h, hd - t, hd)
    m.box(mat, -hw, hw, y, y + h, -hd, -hd + t)
    m.box(mat, -hw, -hw + t, y, y + h, -hd + t, hd - t)
    m.box(mat, hw - t, hw, y, y + h, -hd + t, hd - t)


def tank(m, x, z, y, r=0.8, h=1.3):
    """A black plastic water tank on the roof, on a stand."""
    m.box("concrete", x - r, x + r, y, y + 0.3, z - r, z + r)
    m.frustum("paint_black", x, z, r, r * 0.9, y + 0.3, y + 0.3 + h, seg=10)


def tanks(m, y, xs, zs, r=0.8, h=1.3):
    for x in xs:
        for z in zs:
            tank(m, x, z, y, r, h)


def dome(m, cx, cz, y, r, mat, rise=None, seg=14):
    m.ellipsoid(mat, cx, y, cz, r, rise or r * 0.95, r, seg=seg, rings=6)


def drum(m, cx, cz, y0, y1, r, mat, seg=14):
    m.frustum(mat, cx, cz, r, r, y0, y1, seg=seg)


def minaret(m, x, z, y0, h, r, mat, cap, trim="me_gold", sq=False):
    """A minaret: a shaft with a balcony two thirds up, a lantern and a pointed cap with a finial."""
    if sq:   # the square Maghrebi shaft
        m.box(mat, x - r, x + r, y0, y0 + h * 0.8, z - r, z + r)
        m.box(trim, x - r - 0.2, x + r + 0.2, y0 + h * 0.8, y0 + h * 0.83, z - r - 0.2, z + r + 0.2)
        m.box(mat, x - r * 0.6, x + r * 0.6, y0 + h * 0.83, y0 + h * 0.93, z - r * 0.6, z + r * 0.6)
        m.pyramid_roof(cap, x - r * 0.7, x + r * 0.7, z - r * 0.7, z + r * 0.7, y0 + h * 0.93, h * 0.07)
        return
    m.frustum(mat, x, z, r, r * 0.8, y0, y0 + h * 0.66, seg=10)
    m.frustum(trim, x, z, r * 1.5, r * 1.5, y0 + h * 0.66, y0 + h * 0.69, seg=10)
    m.frustum(mat, x, z, r * 0.7, r * 0.6, y0 + h * 0.69, y0 + h * 0.86, seg=10)
    m.frustum(trim, x, z, r * 1.0, r * 1.0, y0 + h * 0.86, y0 + h * 0.88, seg=10)
    m.frustum(cap, x, z, r * 0.85, 0.0, y0 + h * 0.88, y0 + h, seg=10)
    m.frustum(trim, x, z, 0.05, 0.02, y0 + h, y0 + h + 1.2, seg=6)


def arch_door(m, side, hw, hd, c, w=1.6, h=2.6, mat="door"):
    m.facade_box(mat, side, hw, hd, c - w / 2, c + w / 2, 0.0, h, 0.1)
    m.facade_box("trim_white", side, hw, hd, c - w / 2 - 0.15, c + w / 2 + 0.15, h, h + 0.2, 0.12)


def balcony_row(m, side, hw, hd, rows, xs, w=2.0, depth=1.1, slab="concrete_light", rail="iron"):
    for y in rows:
        for c in xs:
            m.facade_box(slab, side, hw, hd, c - w / 2, c + w / 2, y, y + 0.15, depth)
            m.facade_box(rail, side, hw, hd, c - w / 2, c + w / 2, y + 0.15, y + 1.05, depth - 0.02, back=depth - 0.06)


def rawshan(m, side, hw, hd, y, c, w=1.5, h=2.0, depth=0.9, mat="timber_dark", lattice="timber"):
    """A latticed timber oriel, the Hejazi and Cairene bay."""
    m.facade_box(mat, side, hw, hd, c - w / 2, c + w / 2, y, y + h, depth)
    m.facade_box(lattice, side, hw, hd, c - w / 2 + 0.12, c + w / 2 - 0.12, y + 0.3, y + h - 0.3, depth + 0.03)
    m.facade_box(mat, side, hw, hd, c - w / 2 - 0.1, c + w / 2 + 0.1, y + h, y + h + 0.14, depth + 0.1)


def awning(m, side, hw, hd, y, a0, a1, mat, depth=1.4):
    m.facade_box(mat, side, hw, hd, a0, a1, y, y + 0.12, depth)
    m.facade_box(mat, side, hw, hd, a0, a1, y - 0.5, y - 0.38, depth, back=depth - 0.04)


def storey_rows(first, step, n, sill=1.0):
    return [first + i * step + sill for i in range(n)]


def sun_screen(m, side, hw, hd, y0, y1, a0, a1, mat="me_stone", n=6, t=0.18, depth=0.6):
    """Vertical fins in front of a glazed facade."""
    for i in range(n + 1):
        c = a0 + (a1 - a0) * i / n
        m.facade_box(mat, side, hw, hd, c - t / 2, c + t / 2, y0, y1, depth)


def glass_tower(m, w, d, storeys, st, glass="me_glass_blue", frame="aluminium", base_h=0.0, band_every=4, seg_taper=0.0):
    """A glazed tower: a slab, a band of spandrel every `band_every` floors, a plant top."""
    h = storeys * st
    m.cbox(glass, 0, 0, w, d, base_h, base_h + h)
    for k in range(0, storeys, band_every):
        y = base_h + k * st
        m.cbox(frame, 0, 0, w + 0.2, d + 0.2, y, y + 0.35)
    for sx in (-1, 1):
        m.box(frame, sx * w / 2 - 0.2, sx * w / 2 + 0.2, base_h, base_h + h, -d / 2 - 0.1, d / 2 + 0.1)
    return base_h + h


def crown(m, w, d, y, mat="me_gold", spire=0.0):
    m.cbox(mat, 0, 0, w * 0.72, d * 0.72, y, y + 3.0)
    m.cbox("aluminium", 0, 0, w * 0.5, d * 0.5, y + 3.0, y + 6.0)
    if spire:
        m.frustum("steel", 0, 0, 0.5, 0.06, y + 6.0, y + 6.0 + spire, seg=8)
        m.frustum("beacon_red", 0, 0, 0.12, 0.12, y + 6.0 + spire - 0.4, y + 6.0 + spire, seg=6)


def ground_floor_shops(m, hw, hd, h=3.8, mat="glass", awn="awning_green", sides=("front",)):
    for s in sides:
        length = 2 * (hw if s in ("front", "back") else hd)
        n = max(2, int(length // 3.6))
        step = (length - 1.6) / n
        for i in range(n):
            c = -length / 2 + 0.8 + step * (i + 0.5)
            m.facade_box(mat, s, hw, hd, c - step / 2 + 0.25, c + step / 2 - 0.25, 0.3, 2.6, 0.08)
            m.facade_box(awn, s, hw, hd, c - step / 2 + 0.2, c + step / 2 - 0.2, 2.9, 3.0, 0.9)
            m.facade_box("trim_white", s, hw, hd, c - step / 2 + 0.25, c + step / 2 - 0.25, 3.05, 3.65, 0.1)  # blank signboard


# =============================================================================
# Homes, low density
# =============================================================================

@reg("courtyard-house", "Courtyard house",
     "A house of rooms round a walled yard with a palm and a fountain, flat-roofed, shuttered to the street: the hosh and dar of Cairo, Baghdad and Fez.",
     "residential", storeys=2, households=1, zones=["residential"], available="1500", basement_levels=1)
def courtyard_house(m):
    w, d = 11.0, 11.0
    hw, hd = w / 2, d / 2
    t = 3.0
    m.box("paving", -hw + t, hw - t, 0.0, 0.08, -hd + t, hd - t)
    # Front and back wings two storeys, side wings one, round a court.
    m.box("me_stucco", -hw, hw, 0.0, 6.4, hd - t, hd)
    m.box("me_sand", -hw, hw, 0.0, 6.4, -hd, -hd + t)
    m.box("me_sand", -hw, -hw + t, 0.0, 3.4, -hd + t, hd - t)
    m.box("me_sand", hw - t, hw, 0.0, 3.4, -hd + t, hd - t)
    parapet(m, w, t, 6.4, "me_stucco", 0.7)
    m.box("me_stucco", -hw, hw, 6.4, 7.1, -hd, -hd + 0.25)
    m.box("me_stucco", -hw, hw, 6.4, 7.1, hd - 0.25, hd)
    m.box("me_stucco", -hw, -hw + t, 3.4, 4.0, -hd + t, hd - t)
    m.box("me_stucco", hw - t, hw, 3.4, 4.0, -hd + t, hd - t)
    arch_door(m, "front", hw, hd, 0.0, 1.6, 2.6)
    for c in (-3.4, 3.4):
        m.windows("window", "front", hw, hd, [4.2], 1.0, 1.4, 20.0, margin=0.1)
    rawshan(m, "front", hw, hd, 3.6, -3.2, 1.6, 1.9)
    rawshan(m, "front", hw, hd, 3.6, 3.2, 1.6, 1.9)
    # The yard: a small fountain and a date palm.
    m.frustum("stone_masonry", 0, 0, 0.9, 0.9, 0.0, 0.4, seg=8)
    m.frustum("water", 0, 0, 0.75, 0.75, 0.4, 0.45, seg=8)
    m.frustum("me_trunk", 1.5, -0.5, 0.18, 0.12, 0.0, 3.4, seg=6)
    m.ellipsoid("me_palm", 1.5, 3.7, -0.5, 1.3, 0.5, 1.3, seg=8, rings=3)
    tanks(m, 6.4, [-3.0], [-3.8], 0.7, 1.1)


@reg("gulf-villa", "Gulf villa",
     "A two-storey flat-roofed villa behind a high wall: arched windows, a columned porch, a parapet with a cornice and a water tank on the roof, as in the suburbs of Riyadh and Doha.",
     "residential", storeys=2, households=1, zones=["residential"], available="1975")
def gulf_villa(m):
    w, d = 12.0, 11.0
    hw, hd = w / 2, d / 2
    m.cbox("me_sand", 0, 0, w, d, 0.0, 7.0)
    m.cbox("me_stucco", 0, 0, w + 0.3, d + 0.3, 7.0, 7.45)
    parapet(m, w + 0.3, d + 0.3, 7.45, "me_sand", 0.8, 0.3)
    win_all(m, hw, hd, [1.2, 4.6], w=1.0, h=1.6, spacing=3.0, frame="me_stucco", margin=1.0)
    # Columned entrance porch with an upper terrace.
    m.box("me_stucco", -1.9, 1.9, 0.0, 3.7, hd, hd + 1.8)
    for x in (-1.6, 1.6):
        m.box("trim_white", x - 0.18, x + 0.18, 0.0, 3.3, hd + 1.4, hd + 1.78)
    m.box("me_stucco", -2.1, 2.1, 3.3, 3.7, hd - 0.1, hd + 2.0)
    arch_door(m, "front", hw, hd, 0.0, 1.5, 2.5, "door")
    m.box("me_sand", -1.5, 1.5, 3.7, 4.5, hd + 0.4, hd + 1.9)
    tanks(m, 7.45, [-3.5, -2.0], [-2.0], 0.75, 1.2)
    m.box("me_stone", w / 2 - 2.0, w / 2 - 0.4, 7.45, 9.0, -hd + 0.6, -hd + 2.0)  # a roof room
    m.box("solar", -w / 2 + 1.0, -w / 2 + 3.4, 7.45, 7.9, 1.0, 3.0)


@reg("adobe-dome-house", "Adobe dome house",
     "A mud-brick house of vaulted rooms under domes with a ventilation tower, as built from Siwa to the Iranian plateau.",
     "residential", storeys=1, households=1, zones=["residential"], available="1000", basement_levels=0)
def adobe_dome_house(m):
    w, d = 9.0, 9.0
    hw, hd = w / 2, d / 2
    m.cbox("me_adobe", 0, 0, w, d, 0.0, 3.2)
    for x in (-2.2, 2.2):
        for z in (-2.2, 2.2):
            dome(m, x, z, 3.2, 2.0, "me_adobe", 1.5)
    dome(m, 0, 0, 3.2, 1.7, "me_adobe", 1.4)
    m.cbox("me_sand", 0, 0, 1.4, 1.4, 3.2, 6.2)  # the badgir (wind tower)
    for s in (-1, 1):
        m.box("paint_black", s * 0.3 - 0.12, s * 0.3 + 0.12, 5.0, 6.0, hd * 0 + 0.7, 0.73)
    m.pyramid_roof("me_sand", -0.8, 0.8, -0.8, 0.8, 6.2, 0.7)
    arch_door(m, "front", hw, hd, 0.0, 1.2, 2.2)
    for c in (-2.6, 2.6):
        m.facade_box("window", "front", hw, hd, c - 0.4, c + 0.4, 1.3, 2.3, 0.08)
    m.windows("window", "left", hw, hd, [1.4], 0.7, 1.0, 4.0, margin=1.5)
    m.windows("window", "right", hw, hd, [1.4], 0.7, 1.0, 4.0, margin=1.5)


@reg("riad", "Riad",
     "A three-storey Moroccan house round a tiled inner court, closed to the street, with a green-tiled eave and a roof terrace.",
     "residential", storeys=3, households=2, zones=["residential"], available="1400")
def riad(m):
    w, d = 10.0, 14.0
    hw, hd = w / 2, d / 2
    t = 3.0
    h = 9.6
    m.box("me_pink", -hw, hw, 0.0, h, hd - t, hd)
    m.box("me_pink", -hw, hw, 0.0, h, -hd, -hd + t)
    m.box("me_pink", -hw, -hw + t, 0.0, h, -hd + t, hd - t)
    m.box("me_pink", hw - t, hw, 0.0, h, -hd + t, hd - t)
    m.box("zinc", -hw + t, hw - t, 0.0, 0.1, -hd + t, hd - t)
    m.box("me_zellige", -hw - 0.4, hw + 0.4, h, h + 0.25, hd - 0.4, hd + 0.6)    # the green-tile eave
    m.box("me_zellige", -hw - 0.4, hw + 0.4, h, h + 0.25, -hd - 0.6, -hd + 0.4)
    m.box("me_zellige", -hw - 0.6, -hw + 0.4, h, h + 0.25, -hd + 0.4, hd - 0.4)
    m.box("me_zellige", hw - 0.4, hw + 0.6, h, h + 0.25, -hd + 0.4, hd - 0.4)
    arch_door(m, "front", hw, hd, 0.0, 1.5, 2.8)
    m.facade_box("me_gold", "front", hw, hd, -0.8, 0.8, 2.8, 3.0, 0.14)
    m.windows("window", "front", hw, hd, [4.2, 7.2], 0.8, 1.2, 3.0, margin=1.0, frame="trim_white")
    rawshan(m, "front", hw, hd, 3.6, 0.0, 1.8, 2.2, 0.8)
    m.frustum("water", 0, 0, 1.0, 1.0, 0.1, 0.35, seg=8)  # the court's basin
    m.box("me_stone", -hw + t, hw - t, 4.0, 4.15, -hd + t, -hd + t + 0.6)
    tanks(m, h + 0.25, [-2.8], [4.8], 0.7, 1.0)


# =============================================================================
# Homes, medium density
# =============================================================================

@reg("maghreb-apartments", "Maghreb apartment block",
     "A white five-storey block with arched balconies, shuttered windows and shops below, the colonial-era and art deco style of Casablanca, Algiers and Tunis.",
     "residential", storeys=5, households=10, jobs=4, zones=["residential", "mixed"], available="1925", countries=["MA", "DZ", "TN"])
def maghreb_apartments(m):
    w, d, st = 14.0, 16.0, 3.2
    hw, hd = w / 2, d / 2
    h = 5 * st
    m.cbox("whitewash", 0, 0, w, d, 0.0, h)
    m.box("me_blue_wash", -hw - 0.05, hw + 0.05, 0.0, 1.0, -hd - 0.05, hd + 0.05)
    m.cbox("trim_white", 0, 0, w + 0.4, d + 0.4, h, h + 0.4)
    parapet(m, w + 0.4, d + 0.4, h + 0.4, "whitewash", 0.7)
    for s in ("front", "back"):
        m.windows("window", s, hw, hd, [st + 1.0, 2 * st + 1.0, 3 * st + 1.0, 4 * st + 1.0], 1.0, 1.7, 3.2, margin=0.9, frame="trim_white", shutters="shutter_blue")
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, [st + 1.0, 2 * st + 1.0, 3 * st + 1.0, 4 * st + 1.0], 1.0, 1.7, 4.0, margin=1.5, frame="trim_white")
    balcony_row(m, "front", hw, hd, [st + 0.05, 3 * st + 0.05], [-3.8, 0.0, 3.8], w=2.2, depth=1.0, slab="whitewash", rail="iron")
    ground_floor_shops(m, hw, hd, awn="awning_blue")
    arch_door(m, "front", hw, hd, 0.0, 1.8, 2.6)
    tanks(m, h + 1.1, [-4.0, 4.0], [-4.0], 0.8, 1.2)


@reg("hejazi-rawshan-house", "Hejazi tower house",
     "A four-storey coral-stone merchant house with carved timber rawshan bays on every floor and white-framed windows, the old quarter of Jeddah.",
     "residential", storeys=4, households=5, zones=["residential"], available="1700", countries=["SA", "YE", "EG"])
def hejazi_house(m):
    w, d, st = 10.0, 12.0, 3.4
    hw, hd = w / 2, d / 2
    h = 4 * st
    m.cbox("me_stone", 0, 0, w, d, 0.0, h)
    m.cbox("me_stucco", 0, 0, w + 0.3, d + 0.3, h, h + 0.5)
    m.box("me_stucco", -hw, hw, h + 0.5, h + 1.3, hd - 0.3, hd)
    for k in range(1, 4):
        for s in ("front", "back"):
            rawshan(m, s, hw, hd, k * st + 0.5, -2.4, 1.7, 2.2, 0.9)
            rawshan(m, s, hw, hd, k * st + 0.5, 2.4, 1.7, 2.2, 0.9)
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, [1.5, st + 1.5, 2 * st + 1.5, 3 * st + 1.5], 0.9, 1.3, 3.5, margin=1.5, frame="trim_white")
    arch_door(m, "front", hw, hd, 0.0, 1.6, 2.7, "timber_dark")
    m.box("me_stucco", -hw, hw, h + 0.5, h + 0.9, -hd, -hd + 0.3)


@reg("tower-house", "Mud-brick tower house",
     "A tall narrow house of rammed earth with white-painted window frames and decorated top storey, whose family lives upwards, as in Sanaa and Shibam.",
     "residential", storeys=5, households=3, zones=["residential"], available="1200", countries=["YE", "SA", "OM"], basement_levels=0)
def tower_house(m):
    w, d, st = 8.0, 8.0, 3.4
    hw, hd = w / 2, d / 2
    h = 5 * st
    m.taper("me_adobe", w + 0.6, w - 0.2, 0.0, h, -d / 2 - 0.3, d / 2 + 0.3, -d / 2 + 0.1, d / 2 - 0.1)
    for s in ("front", "back", "left", "right"):
        for k in range(5):
            y = k * st + 1.2
            n = 2 if s in ("front", "back") else 2
            m.windows("window", s, hw, hd, [y], 0.8, 1.3, 3.2, margin=1.2, frame="whitewash")
    m.cbox("whitewash", 0, 0, w + 0.2, d + 0.2, h, h + 0.5)
    for c in (-3.0, -1.0, 1.0, 3.0):
        m.box("whitewash", c - 0.3, c + 0.3, h + 0.5, h + 1.2, hd - 0.3, hd)
        m.box("whitewash", c - 0.3, c + 0.3, h + 0.5, h + 1.2, -hd, -hd + 0.3)
    arch_door(m, "front", hw, hd, 0.0, 1.3, 2.4, "timber_dark")


@reg("cairo-block-medium", "Brick-frame apartment block",
     "A five-storey block of concrete frame and red brick infill with balconies, exposed columns and water tanks on the roof, the commonest flats of Cairo and Alexandria.",
     "residential", storeys=5, households=10, jobs=3, zones=["residential", "mixed"], available="1960")
def cairo_block_medium(m):
    w, d, st = 14.0, 17.0, 3.1
    hw, hd = w / 2, d / 2
    h = 5 * st
    m.cbox("me_brick", 0, 0, w, d, 0.0, h)
    for x in (-hw, -hw / 3, hw / 3, hw):
        m.box("concrete_light", x - 0.2, x + 0.2, 0.0, h + 0.4, hd - 0.2, hd + 0.2)
    m.cbox("concrete_light", 0, 0, w + 0.3, d + 0.3, h, h + 0.4)
    for k in range(5):
        y = k * st
        m.box("concrete_light", -hw, hw, y + st - 0.2, y + st, hd, hd + 0.2)
    balcony_row(m, "front", hw, hd, storey_rows(0, st, 4, 3.1 - 0.15), [-3.5, 3.5], w=2.8, depth=1.2)
    for s in ("front", "back"):
        m.windows("window", s, hw, hd, storey_rows(0, st, 5, 0.9), 1.2, 1.5, 3.6, margin=1.0, frame="trim_white")
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, storey_rows(0, st, 5, 0.9), 1.1, 1.4, 4.4, margin=1.5, frame="trim_white")
    ground_floor_shops(m, hw, hd, awn="awning_red")
    tanks(m, h + 0.4, [-4.0, -1.5, 1.5, 4.0], [-3.0], 0.75, 1.3)
    m.box("concrete_light", -1.0, 1.0, h + 0.4, h + 2.6, -1.0, 1.4)   # the stair head
    m.box("me_brick", -hw, hw, h + 0.4, h + 0.9, hd - 0.3, hd)


# =============================================================================
# Homes, high density
# =============================================================================

@reg("cairo-block-high", "Ten-storey apartment block",
     "A ten-storey block of flats with a long balcony on every floor, rooftop huts and water tanks, the dense housing of Cairo, Baghdad and Algiers.",
     "residential", storeys=10, households=32, zones=["residential"], available="1975")
def cairo_block_high(m):
    w, d, st = 17.0, 20.0, 3.1
    hw, hd = w / 2, d / 2
    h = 10 * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, h)
    m.box("me_sand", -hw, hw, 0.0, 3.4, -hd - 0.05, hd + 0.05)
    for x in (-hw / 2, hw / 2):
        m.box("me_brick", x - 2.5, x + 2.5, 3.4, h, hd, hd + 0.05)
    for k in range(10):
        m.box("concrete", -hw - 0.1, hw + 0.1, k * st + st - 0.2, k * st + st, -hd - 0.1, hd + 0.2)
    balcony_row(m, "front", hw, hd, [k * st + 0.1 for k in range(1, 10)], [-4.2, 0.0, 4.2], w=3.6, depth=1.3)
    for s in ("front", "back"):
        m.windows("window", s, hw, hd, storey_rows(0, st, 10, 1.0)[1:], 1.2, 1.5, 3.6, margin=1.0, frame="trim_white")
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, storey_rows(0, st, 10, 1.0)[1:], 1.2, 1.5, 4.4, margin=1.5, frame="trim_white")
    ground_floor_shops(m, hw, hd, awn="awning_red")
    tanks(m, h, [-5.0, -2.5, 0.0, 2.5, 5.0], [-4.0, 4.0], 0.8, 1.4)
    m.box("concrete_light", -1.2, 1.2, h, h + 2.7, -1.2, 1.2)


@reg("tehran-slab", "Brick-faced apartment slab",
     "A ten-storey slab of flats clad in brick and stone, with a rooftop terrace and balconies, built along Iran's avenues and in new towns.",
     "residential", storeys=10, households=40, zones=["residential"], available="1965", countries=["IR", "IQ"])
def tehran_slab(m):
    w, d, st = 30.0, 13.0, 3.1
    hw, hd = w / 2, d / 2
    h = 10 * st
    m.cbox("me_brick", 0, 0, w, d, 0.0, h)
    m.box("me_stone", -hw, hw, 0.0, 3.4, -hd - 0.05, hd + 0.1)
    for x in (-hw + 0.2, 0.0, hw - 0.2):
        m.box("me_stone", x - 0.6, x + 0.6, 3.4, h, hd, hd + 0.1)
    m.cbox("concrete_light", 0, 0, w + 0.3, d + 0.3, h, h + 0.5)
    balcony_row(m, "front", hw, hd, [k * st + 0.1 for k in range(1, 10)], [-9.0, -3.0, 3.0, 9.0], w=3.0, depth=1.2, slab="me_stone")
    for s in ("front", "back"):
        m.windows("window", s, hw, hd, storey_rows(0, st, 10, 1.0)[1:], 1.2, 1.5, 3.0, margin=1.0, frame="trim_white")
    arch_door(m, "front", hw, hd, 0.0, 2.4, 3.0)
    m.cbox("me_stone", 0, 0, w * 0.4, d * 0.5, h + 0.5, h + 3.4)  # the machine room
    tanks(m, h + 0.5, [-11.0, -7.0, 7.0, 11.0], [-3.0], 0.8, 1.2)


@reg("gulf-apartments", "Fourteen-storey apartment block",
     "A fourteen-storey residential block with glazed balconies and sun-shade fins, a podium of parking and a rooftop pool, as built across Gulf cities.",
     "residential", storeys=14, households=70, zones=["residential"], available="1998")
def gulf_apartments(m):
    w, d, st = 22.0, 22.0, 3.2
    hw, hd = w / 2, d / 2
    base = 4.4
    m.cbox("concrete_light", 0, 0, w, d, 0.0, base)
    for s in ("front", "back"):
        m.windows("aluminium", s, hw, hd, [0.6, 2.6], 3.0, 1.0, 3.5, margin=0.8)
    h = base + 13 * st
    m.cbox("me_stucco", 0, 0, w - 2.0, d - 2.0, base, h)
    for s in ("front", "back", "left", "right"):
        m.windows("me_glass_blue", s, hw - 1.0, hd - 1.0, [base + k * st + 0.5 for k in range(13)], 2.0, 2.2, 3.0, margin=0.8, frame="aluminium")
    sun_screen(m, "front", hw - 1.0, hd - 1.0, base, h, -hw + 2.0, hw - 2.0, n=8)
    sun_screen(m, "back", hw - 1.0, hd - 1.0, base, h, -hw + 2.0, hw - 2.0, n=8)
    m.cbox("concrete", 0, 0, w - 1.4, d - 1.4, h, h + 0.5)
    m.box("water", -4, 4, h + 0.5, h + 0.62, -3, 3)
    tanks(m, h + 0.5, [-7.0, 7.0], [7.0], 0.8, 1.2)


# =============================================================================
# High-rise homes
# =============================================================================

@reg("gulf-tower-30", "Residential tower, 30 storeys",
     "A 100 m glazed residential tower with balconies and a plant crown, the skyline of new Gulf, Egyptian and Iraqi districts.",
     "residential", storeys=30, households=240, zones=["residential"], available="2002", tall=True)
def gulf_tower_30(m):
    w = d = 28.0
    base = 6.0
    m.cbox("concrete_light", 0, 0, w, d, 0.0, base)
    for s in ("front", "back", "left", "right"):
        m.windows("aluminium", s, w / 2, d / 2, [0.8, 3.2], 3.4, 1.4, 4.5, margin=0.8)
    top = glass_tower(m, w - 4.0, d - 4.0, 30, 3.3, "me_glass_blue", "aluminium", base_h=base, band_every=5)
    sun_screen(m, "front", (w - 4) / 2, (d - 4) / 2, base, top, -(w - 4) / 2 + 1, (w - 4) / 2 - 1, n=7, depth=0.7)
    crown(m, w - 4.0, d - 4.0, top, "me_stone", 0.0)


@reg("gulf-tower-45", "Residential tower, 45 storeys",
     "A 150 m glass residential tower with a stepped crown and a spire, taller than anything older in the city.",
     "residential", storeys=45, households=380, zones=["residential"], available="2008", tall=True)
def gulf_tower_45(m):
    w = d = 30.0
    base = 6.0
    m.cbox("concrete_light", 0, 0, w, d, 0.0, base)
    for s in ("front", "back", "left", "right"):
        m.windows("aluminium", s, w / 2, d / 2, [0.8, 3.2], 3.6, 1.4, 4.8, margin=0.8)
    top = glass_tower(m, w - 4.0, d - 4.0, 45, 3.3, "glass", "steel", base_h=base, band_every=5)
    # A stepped top: two setbacks.
    m.cbox("glass", 0, 0, w - 10, d - 10, top, top + 12.0)
    m.cbox("glass", 0, 0, w - 16, d - 16, top + 12.0, top + 22.0)
    crown(m, w - 16, d - 16, top + 22.0, "me_gold", 22.0)


@reg("curved-tower", "Curved residential tower",
     "A 125 m residential tower with a curved front, rows of stacked balconies and a sloping crown, in the manner of Gulf waterfronts.",
     "residential", storeys=38, households=300, zones=["residential"], available="2010", tall=True)
def curved_tower(m):
    w, d, st = 34.0, 26.0, 3.3
    base = 5.0
    m.cbox("concrete_light", 0, 0, w, d, 0.0, base)
    for s in ("front", "back"):
        m.windows("aluminium", s, w / 2, d / 2, [0.8, 2.8], 3.4, 1.2, 4.6, margin=0.8)
    h = 38 * st
    m.frustum("me_glass_blue", 0, 0, w / 2 - 2.0, w / 2 - 2.0, base, base + h, seg=18, rz0=d / 2 - 2.0, rz1=d / 2 - 2.0)
    for k in range(0, 38, 3):
        m.frustum("concrete_light", 0, 0, w / 2 - 1.2, w / 2 - 1.2, base + k * st, base + k * st + 0.4, seg=18, rz0=d / 2 - 1.2, rz1=d / 2 - 1.2)
    m.frustum("aluminium", 0, 0, w / 2 - 3.0, w / 2 - 6.0, base + h, base + h + 8.0, seg=18, rz0=d / 2 - 3.0, rz1=d / 2 - 6.0)
    m.frustum("steel", 0, 0, 0.4, 0.05, base + h + 8.0, base + h + 20.0, seg=6)


# =============================================================================
# Commercial
# =============================================================================

@reg("souk-arcade", "Souk arcade",
     "A covered market street of stalls under a long vaulted roof, with lanterns, awnings of every colour and goods spilling into the alley, the souk of every old city.",
     "commercial", storeys=1, jobs=60, visitors=420, zones=["commercial"], available="1000", basement_levels=0)
def souk_arcade(m):
    w, d = 18.0, 30.0
    hw, hd = w / 2, d / 2
    m.cbox("me_stone", 0, 0, w, d, 0.0, 4.4)
    # The vault: a barrel of stepped boxes along the alley, with skylights.
    m.gable_roof("me_sand", -hw, hw, -hd, hd, 4.4, 2.4, along="z")
    for z in (-10.0, -5.0, 0.0, 5.0, 10.0):
        m.box("glass", -0.5, 0.5, 6.7, 6.9, z - 0.6, z + 0.6)
    for sx in (-1, 1):
        n = 6
        for i in range(n):
            z = -hd + 2.5 + i * (d - 5.0) / (n - 1)
            c = (me_awnings[i % len(me_awnings)])
            m.box(c, sx * hw - (0.0 if sx > 0 else -1.2), sx * hw + (1.2 if sx > 0 else 0.0), 2.6, 2.75, z - 1.1, z + 1.1)
            m.box("window", sx * hw - 0.05 if sx > 0 else sx * hw - 0.02, sx * hw + 0.02 if sx > 0 else sx * hw + 0.05, 0.4, 2.4, z - 1.0, z + 1.0)
    m.box("me_stone", -2.2, 2.2, 0.0, 4.4, hd, hd + 0.4)
    m.facade_box("door", "front", hw, hd, -2.2, 2.2, 0.0, 3.8, 0.1)   # the gate
    m.facade_box("me_gold", "front", hw, hd, -2.6, 2.6, 3.8, 4.1, 0.2)
    for x in (-5.0, 5.0):
        m.frustum("light_warm", x, hd + 0.2, 0.15, 0.1, 3.6, 3.9, seg=6)


me_awnings = ["awning_red", "awning_green", "awning_blue", "yellow_paint", "me_taxi_red", "me_cairo_blue"]


@reg("shop-row", "Shopfront row",
     "A two-storey row of shops with a colourful awning each and flats above behind latticed windows, the high street of a Levantine or Egyptian town.",
     "commercial", storeys=2, households=4, jobs=30, visitors=250, zones=["mixed"], available="1930")
def shop_row(m):
    w, d, st = 19.2, 14.0, 4.0
    hw, hd = w / 2, d / 2
    m.cbox("me_stucco", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("me_sand", 0, 0, w + 0.2, d + 0.2, 2 * st, 2 * st + 0.5)
    for i in range(4):
        c = -hw + 2.4 + i * 4.8
        m.facade_box("glass", "front", hw, hd, c - 1.8, c + 1.8, 0.3, 2.8, 0.08)
        m.facade_box(me_awnings[i % len(me_awnings)], "front", hw, hd, c - 2.0, c + 2.0, 3.0, 3.12, 1.2)
        m.facade_box("trim_white", "front", hw, hd, c - 1.8, c + 1.8, 3.3, 3.8, 0.1)
        m.facade_box("window", "front", hw, hd, c - 0.7, c + 0.7, 5.0, 6.8, 0.08)
        m.facade_box("timber_dark", "front", hw, hd, c - 0.9, c + 0.9, 4.9, 5.0, 0.12)
        m.facade_box("timber", "front", hw, hd, c - 0.65, c + 0.65, 5.1, 6.7, 0.1)
    m.windows("window", "left", hw, hd, [5.0], 0.9, 1.5, 3.0, margin=1.5)
    m.windows("window", "right", hw, hd, [5.0], 0.9, 1.5, 3.0, margin=1.5)
    parapet(m, w + 0.2, d + 0.2, 2 * st + 0.5, "me_stucco", 0.7)
    tanks(m, 2 * st + 0.5, [-6.0, -2.0, 2.0, 6.0], [-3.0], 0.7, 1.1)


@reg("gulf-strip-mall", "Strip mall",
     "A single-storey strip of shops under one flat roof with a tall signboard parapet, shaded walkway and car park in front, the roadside retail of the Gulf and Iran.",
     "commercial", storeys=1, jobs=36, visitors=500, zones=["commercial"], available="1985", basement_levels=0)
def gulf_strip_mall(m):
    w, d = 30.0, 16.0
    hw, hd = w / 2, d / 2
    m.cbox("me_sand", 0, 0, w, d, 0.0, 5.0)
    m.box("me_stucco", -hw, hw, 0.0, 5.6, -hd, -hd + 0.3)
    m.box("me_stucco", -hw, hw, 5.0, 7.4, hd - 0.4, hd)                     # the signboard parapet
    for i in range(8):
        c = -hw + 2.0 + i * 3.6
        m.facade_box("glass", "front", hw, hd, c - 1.5, c + 1.5, 0.3, 3.4, 0.08)
        m.facade_box(me_awnings[i % len(me_awnings)], "front", hw, hd, c - 1.6, c + 1.6, 5.2, 7.0, 0.2)   # blank colour board
    m.box("concrete_light", -hw, hw, 3.9, 4.1, hd, hd + 3.0)              # the walkway roof
    for x in range(-13, 14, 5):
        m.box("concrete_light", x - 0.15, x + 0.15, 0.0, 3.9, hd + 2.7, hd + 2.9)
    m.box("asphalt", -hw, hw, 0.0, 0.03, hd + 3.0, hd + 3.0)
    tanks(m, 5.0, [-10.0, 10.0], [-3.0], 0.7, 1.0)


@reg("tea-house", "Tea house",
     "A corner café with chairs and low tables spilling onto the pavement under an awning, where men play backgammon and drink tea, the ahwa and the chaikhana.",
     "commercial", storeys=1, jobs=8, visitors=60, zones=["commercial"], available="1850", basement_levels=0)
def tea_house(m):
    w, d = 14.0, 14.0
    hw, hd = w / 2, d / 2
    m.cbox("me_blue_wash", 0, 0, w, d - 3.0, 0.0, 4.0)
    m.box("me_stucco", -hw, hw, 4.0, 4.4, -hd, hd - 3.0)
    m.facade_box("glass", "front", hw, hd - 3.0, -5.0, 5.0, 0.4, 2.8, 0.08)
    m.box(me_awnings[0], -hw, hw, 3.2, 3.3, hd - 3.0, hd + 0.2)
    for x in (-hw + 0.2, hw - 0.2):
        m.frustum("iron", x, hd - 0.1, 0.07, 0.07, 0.0, 3.2, seg=6)
    for i in range(3):
        for j in (-1, 1):
            x = -4.0 + i * 4.0
            m.cbox("timber", x, hd - 1.5, 0.8, 0.8, 0.5, 0.58)
            m.frustum("iron", x, hd - 1.5, 0.05, 0.05, 0.0, 0.5, seg=5)
            for dx in (-0.8, 0.8):
                m.cbox("timber_dark", x + dx, hd - 1.5 + j * 0.3, 0.4, 0.4, 0.0, 0.45)
    m.box("me_zellige", -0.7, 0.7, 4.4, 5.4, -hd + 0.5, -hd + 1.5)  # the sign board
    tanks(m, 4.4, [-3.0], [-1.0], 0.6, 1.0)


@reg("khan-bazaar", "Khan bazaar",
     "A two-storey inn and market round a courtyard with an arcaded gallery, a gateway and rooms above for merchants, the caravanserai of the old trade routes.",
     "commercial", storeys=2, jobs=90, visitors=380, zones=["commercial"], available="1200", countries=["EG", "IR", "IQ", "JO", "SA", "MA", "SY", "LB", "TR"], basement_levels=0)
def khan_bazaar(m):
    w, d, st = 30.0, 28.0, 4.2
    hw, hd = w / 2, d / 2
    t = 6.0
    m.box("me_sand", -hw, hw, 0.0, 2 * st, hd - t, hd)
    m.box("me_sand", -hw, hw, 0.0, 2 * st, -hd, -hd + t)
    m.box("me_sand", -hw, -hw + t, 0.0, 2 * st, -hd + t, hd - t)
    m.box("me_sand", hw - t, hw, 0.0, 2 * st, -hd + t, hd - t)
    m.box("paving", -hw + t, hw - t, 0.0, 0.05, -hd + t, hd - t)
    m.box("me_stone", -4.0, 4.0, 0.0, 2 * st + 1.6, hd - 0.2, hd + 0.8)     # the gateway
    m.facade_box("door", "front", hw, hd, -2.2, 2.2, 0.0, 4.2, 0.9)
    parapet(m, w, d, 2 * st, "me_stucco", 0.8)
    for i in range(6):
        c = -hw + 3.0 + i * 4.8
        for s in ("front", "back"):
            if s == "front" and abs(c) < 4.6:
                continue
            m.facade_box("window", s, hw, hd, c - 0.7, c + 0.7, st + 1.0, st + 2.6, 0.1)
            m.facade_box("me_stone", s, hw, hd, c - 1.2, c + 1.2, 0.0, 3.0, 0.15)
    for x in range(-8, 9, 4):
        m.box("me_stone", x - 0.2, x + 0.2, 0.0, 3.6, -hd + t - 0.8, -hd + t - 0.4)
    m.box("me_stone", -hw + t, hw - t, 3.6, 3.9, -hd + t - 0.9, -hd + t)
    tanks(m, 2 * st + 0.8, [-10.0, 10.0], [-10.0], 0.8, 1.1)


@reg("shopping-mall", "Shopping mall",
     "A three-storey air-conditioned mall in sand-coloured stone with a glass atrium dome and a porte-cochère, the Gulf's weekend destination.",
     "commercial", storeys=3, jobs=420, visitors=2200, zones=["commercial"], available="1995", basement_levels=2)
def shopping_mall(m):
    w, d, st = 34.0, 30.0, 5.6
    hw, hd = w / 2, d / 2
    h = 3 * st
    m.cbox("me_stone", 0, 0, w, d, 0.0, h)
    m.cbox("me_sand", 0, 0, w + 0.4, d + 0.4, h, h + 0.6)
    for k in range(3):
        m.box("me_glass_bronze", -hw + 1.0, hw - 1.0, k * st + 1.2, k * st + 3.6, hd, hd + 0.08)
    m.box("me_gold", -hw, hw, h - 0.4, h, hd, hd + 0.2)
    dome(m, 0, 0, h + 0.6, 7.5, "glass", 5.5)
    m.frustum("steel", 0, 0, 7.6, 7.6, h + 0.6, h + 1.0, seg=14)
    m.box("me_stone", -4.5, 4.5, 3.8, 4.2, hd, hd + 5.0)                    # the porte-cochere roof
    for x in (-4.0, 4.0):
        m.frustum("trim_white", x, hd + 4.4, 0.25, 0.25, 0.0, 3.8, seg=8)
    for s in ("left", "right", "back"):
        m.windows("me_glass_bronze", s, hw, hd, [1.0, 1.0 + st, 1.0 + 2 * st], 4.0, 2.5, 7.0, margin=2.0)
    tanks(m, h + 0.6, [-12.0, 12.0], [-12.0], 1.0, 1.4)


# --- offices ----------------------------------------------------------------

@reg("glass-office-block", "Glass office block",
     "A six-storey office block with a tinted glass curtain wall and a stone-clad entrance, the commercial street's standard business address.",
     "office", storeys=6, jobs=330, visitors=40, zones=["commercial"], available="1985")
def glass_office_block(m):
    w, d, st = 22.0, 22.0, 3.5
    hw, hd = w / 2, d / 2
    h = 6 * st
    m.cbox("me_glass_blue", 0, 0, w, d, 0.0, h)
    for k in range(6):
        m.cbox("aluminium", 0, 0, w + 0.15, d + 0.15, k * st + st - 0.35, k * st + st)
    for sx in (-1, 1):
        m.box("me_stone", sx * hw - 1.3 if sx > 0 else sx * hw, sx * hw if sx > 0 else sx * hw + 1.3, 0.0, h, -hd - 0.05, hd + 0.05)
    m.box("me_stone", -4.0, 4.0, 0.0, 4.6, hd, hd + 2.2)
    m.box("glass", -3.0, 3.0, 0.0, 3.8, hd + 0.0, hd + 0.05)
    m.cbox("me_stone", 0, 0, w + 0.3, d + 0.3, h, h + 0.6)
    m.cbox("aluminium", 0, 0, 6.0, 6.0, h + 0.6, h + 3.0)
    tanks(m, h + 0.6, [-7.0, 7.0], [-6.0], 0.8, 1.0)


@reg("bank-block", "Stone-clad bank block",
     "A six-storey headquarters clad in pale stone with a colonnade, a deep cornice and bronze windows, built for a bank or ministry.",
     "office", storeys=6, jobs=300, visitors=120, zones=["commercial"], available="1955")
def bank_block(m):
    w, d, st = 24.0, 22.0, 3.5
    hw, hd = w / 2, d / 2
    h = 6 * st
    m.cbox("me_stone", 0, 0, w, d, 0.0, h)
    m.cbox("concrete_light", 0, 0, w + 0.8, d + 0.8, h - 0.9, h + 0.5)
    for i in range(9):
        c = -hw + 2.0 + i * 2.5
        m.box("me_stucco", c - 0.35, c + 0.35, 0.0, 3 * st, hd, hd + 1.4)
    m.box("me_stucco", -hw + 1.0, hw - 1.0, 3 * st, 3 * st + 0.4, hd, hd + 1.6)
    for s in ("front",):
        m.windows("me_glass_bronze", s, hw, hd, [1.2, 1.2 + st, 1.2 + 2 * st, 1.2 + 3 * st, 1.2 + 4 * st], 1.4, 2.2, 2.5, margin=1.5, frame="trim_white")
    m.windows("me_glass_bronze", "left", hw, hd, [1.2 + k * st for k in range(5)], 1.4, 2.2, 3.5, margin=2, frame="trim_white")
    m.windows("me_glass_bronze", "right", hw, hd, [1.2 + k * st for k in range(5)], 1.4, 2.2, 3.5, margin=2, frame="trim_white")
    m.windows("me_glass_bronze", "back", hw, hd, [1.2 + k * st for k in range(5)], 1.4, 2.2, 3.0, margin=2, frame="trim_white")
    arch_door(m, "front", hw, hd, 0.0, 3.0, 3.6, "me_glass_bronze")
    m.cbox("me_stone", 0, 0, w * 0.5, d * 0.5, h + 0.5, h + 3.4)


@reg("business-bay-office", "Office tower, 18 storeys",
     "A 70 m glass office tower with vertical sun fins and a tiered crown, the first high-rise of a business bay.",
     "office", storeys=18, jobs=1200, visitors=100, zones=["commercial", "mixed"], available="2000", tall=True)
def business_bay_office(m):
    w = d = 30.0
    base = 6.4
    m.cbox("me_stone", 0, 0, w, d, 0.0, base)
    for s in ("front", "back", "left", "right"):
        m.windows("me_glass_bronze", s, w / 2, d / 2, [0.8, 3.2], 4.0, 2.0, 5.0, margin=1.5)
    top = glass_tower(m, w - 4.0, d - 4.0, 18, 3.6, "me_glass_blue", "aluminium", base_h=base, band_every=3)
    sun_screen(m, "front", (w - 4) / 2, (d - 4) / 2, base, top, -(w - 4) / 2 + 1, (w - 4) / 2 - 1, n=10, depth=0.9)
    sun_screen(m, "back", (w - 4) / 2, (d - 4) / 2, base, top, -(w - 4) / 2 + 1, (w - 4) / 2 - 1, n=10, depth=0.9)
    m.cbox("aluminium", 0, 0, w - 10, d - 10, top, top + 7.0)
    m.cbox("me_stone", 0, 0, w - 18, d - 18, top + 7.0, top + 11.0)


@reg("office-tower-35", "Office tower, 35 storeys",
     "A 140 m glass office tower on a stone plinth with a cut-away crown and a lit mast, the headquarters of a financial district.",
     "office", storeys=35, jobs=3400, visitors=300, zones=["commercial", "mixed"], available="2006", tall=True)
def office_tower_35(m):
    w = d = 36.0
    base = 8.0
    m.cbox("me_stone", 0, 0, w, d, 0.0, base)
    for s in ("front", "back", "left", "right"):
        m.windows("glass", s, w / 2, d / 2, [1.0, 4.0], 5.0, 2.4, 6.0, margin=1.5)
    top = glass_tower(m, w - 6.0, d - 6.0, 35, 3.8, "me_glass_blue", "steel", base_h=base, band_every=5)
    m.cbox("me_glass_blue", 0, 0, w - 16.0, d - 16.0, top, top + 8.0)
    crown(m, w - 20.0, d - 20.0, top + 8.0, "aluminium", 18.0)


@reg("skyscraper-60", "Skyscraper, 60 storeys",
     "A 240 m tapering glass skyscraper with setbacks, an observation floor and a spire: the sign that a city has arrived.",
     "office", storeys=60, jobs=5200, visitors=900, zones=["commercial", "mixed"], available="2012", tall=True, basement_levels=4)
def skyscraper_60(m):
    w = d = 44.0
    base = 10.0
    m.cbox("me_stone", 0, 0, w, d, 0.0, base)
    for s in ("front", "back", "left", "right"):
        m.windows("glass", s, w / 2, d / 2, [1.0, 5.0], 6.0, 3.0, 7.0, margin=2.0)
    y = base
    sizes = [(w - 8, 20), (w - 14, 16), (w - 20, 12), (w - 26, 8), (w - 32, 4)]
    for k, (s, floors) in enumerate(sizes):
        top = glass_tower(m, s, s, floors, 3.8, "me_glass_blue" if k % 2 == 0 else "glass", "steel", base_h=y, band_every=4)
        y = top
    crown(m, w - 36.0, w - 36.0, y, "me_gold", 40.0)


# =============================================================================
# Mixed use
# =============================================================================

@reg("mashrabiya-shop-flats", "Shops and flats with rawshans",
     "Six storeys of flats with latticed timber bays over a ground floor of shops, the mixed street of Cairo's old districts.",
     "residential", storeys=6, households=10, jobs=15, visitors=60, zones=["mixed"], available="1900", countries=["EG", "SA", "SY", "LB", "JO", "IQ"])
def mashrabiya_shop_flats(m):
    w, d, st = 14.0, 16.0, 3.4
    hw, hd = w / 2, d / 2
    h = 6 * st
    m.cbox("me_ochre", 0, 0, w, d, 0.0, h)
    m.cbox("me_stucco", 0, 0, w + 0.3, d + 0.3, h, h + 0.5)
    ground_floor_shops(m, hw, hd, awn="awning_red")
    for k in range(1, 6):
        rawshan(m, "front", hw, hd, k * st + 0.6, -3.2, 1.9, 2.0, 0.8)
        rawshan(m, "front", hw, hd, k * st + 0.6, 3.2, 1.9, 2.0, 0.8)
        m.facade_box("window", "front", hw, hd, -0.6, 0.6, k * st + 0.9, k * st + 2.4, 0.08)
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, [k * st + 1.0 for k in range(1, 6)], 1.0, 1.5, 3.6, margin=1.5, frame="trim_white")
    tanks(m, h + 0.5, [-4.0, 4.0], [-3.0], 0.7, 1.2)


@reg("fondouk-mixed", "Fondouk workshops and rooms",
     "A three-storey craftsmen's house round an inner court: workshops below, a gallery and rooms above, where the souk's trades live and work.",
     "residential", storeys=3, households=6, jobs=24, visitors=30, zones=["mixed"], available="1300", countries=["MA", "TN", "DZ", "EG", "SY"])
def fondouk(m):
    w, d, st = 15.0, 17.0, 3.8
    hw, hd = w / 2, d / 2
    t = 4.0
    h = 3 * st
    m.box("me_pink", -hw, hw, 0.0, h, hd - t, hd)
    m.box("me_pink", -hw, hw, 0.0, h, -hd, -hd + t)
    m.box("me_pink", -hw, -hw + t, 0.0, h, -hd + t, hd - t)
    m.box("me_pink", hw - t, hw, 0.0, h, -hd + t, hd - t)
    m.box("paving", -hw + t, hw - t, 0.0, 0.06, -hd + t, hd - t)
    m.box("timber_dark", -hw + t, hw - t, st, st + 0.2, -hd + t - 1.1, -hd + t)   # the gallery
    m.box("timber", -hw + t, hw - t, st + 0.2, st + 1.2, -hd + t - 0.15, -hd + t)
    m.box("me_zellige", -hw - 0.3, hw + 0.3, h, h + 0.25, hd - 0.3, hd + 0.5)
    arch_door(m, "front", hw, hd, 0.0, 2.2, 3.2, "timber_dark")
    for c in (-4.5, 4.5):
        m.facade_box("door", "front", hw, hd, c - 0.9, c + 0.9, 0.0, 2.4, 0.1)
    m.windows("window", "front", hw, hd, [st + 1.0, 2 * st + 1.0], 0.8, 1.3, 3.4, margin=1.0, frame="trim_white")
    m.windows("window", "left", hw, hd, [st + 1.0, 2 * st + 1.0], 0.8, 1.3, 4.0, margin=1.5)
    m.windows("window", "right", hw, hd, [st + 1.0, 2 * st + 1.0], 0.8, 1.3, 4.0, margin=1.5)
    tanks(m, h, [-4.0, 4.0], [5.0], 0.7, 1.0)


@reg("mixed-midrise", "Mixed-use midrise",
     "A six-storey block with shops and offices below and flats above behind recessed balconies, the town-centre infill of fast-growing cities.",
     "residential", storeys=6, households=22, jobs=25, visitors=80, zones=["mixed"], available="1990")
def mixed_midrise(m):
    w, d, st = 16.0, 18.0, 3.4
    hw, hd = w / 2, d / 2
    h = 6 * st
    m.cbox("me_stucco", 0, 0, w, d, 0.0, h)
    m.cbox("me_stone", 0, 0, w + 0.1, d + 0.1, 0.0, 2 * st)
    ground_floor_shops(m, hw, hd, h=3.8, awn="awning_blue")
    for k in range(2, 6):
        m.box("concrete_light", -hw, hw, k * st - 0.15, k * st + 0.05, hd, hd + 1.1)
        m.box("iron", -hw, hw, k * st + 0.05, k * st + 1.0, hd + 1.0, hd + 1.08)
        m.windows("window", "front", hw, hd, [k * st + 0.9], 1.4, 1.7, 3.2, margin=1.0, frame="trim_white")
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, [k * st + 1.0 for k in range(2, 6)], 1.1, 1.5, 3.5, margin=1.5, frame="trim_white")
    m.windows("glass", "front", hw, hd, [st + 0.8], 3.0, 1.8, 3.5, margin=1.0)
    m.cbox("concrete_light", 0, 0, w + 0.3, d + 0.3, h, h + 0.5)
    tanks(m, h + 0.5, [-5.0, 0.0, 5.0], [-5.0], 0.8, 1.3)


@reg("mixed-podium-tower", "Podium and tower",
     "A 90 m tower of flats and offices above a three-storey podium of shops, with a landscaped roof deck between them, the mixed-use landmark of a new centre.",
     "residential", storeys=26, households=110, jobs=260, visitors=300, zones=["mixed"], available="2005", tall=True)
def mixed_podium_tower(m):
    pw, pd_ = 28.0, 30.0
    base = 12.0
    m.cbox("me_stone", 0, 0, pw, pd_, 0.0, base)
    for s in ("front", "back"):
        m.windows("me_glass_bronze", s, pw / 2, pd_ / 2, [1.0, 5.0, 9.0], 3.4, 2.4, 4.5, margin=1.5)
    for s in ("left", "right"):
        m.windows("me_glass_bronze", s, pw / 2, pd_ / 2, [1.0, 5.0, 9.0], 3.4, 2.4, 5.0, margin=2.0)
    m.cbox("grass", 0, 0, pw - 1.0, pd_ - 1.0, base, base + 0.1)
    tw = 20.0
    top = glass_tower(m, tw, tw, 23, 3.3, "me_glass_blue", "aluminium", base_h=base + 0.1, band_every=4)
    crown(m, tw, tw, top, "me_stone", 0.0)


# =============================================================================
# Industry and logistics
# =============================================================================

@reg("workshop-row", "Workshop row",
     "A row of one-storey workshops under tin and concrete roofs with roller shutters, stacked tyres, welding and joinery, Cairo's and Algiers's back streets.",
     "industrial", storeys=1, jobs=48, zones=["industrial"], available="1950", basement_levels=0)
def workshop_row(m):
    w, d = 30.0, 14.0
    hw, hd = w / 2, d / 2
    m.cbox("me_sand", 0, 0, w, d, 0.0, 5.0)
    m.gable_roof("zinc", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 5.0, 1.4, along="x")
    for i in range(5):
        c = -hw + 3.0 + i * 6.0
        m.facade_box("paint_grey", "front", hw, hd, c - 2.0, c + 2.0, 0.0, 3.6, 0.08)
        m.facade_box(me_awnings[i % 5], "front", hw, hd, c - 2.3, c + 2.3, 3.7, 4.6, 0.2)
        m.cbox("tyre", c + 3.0, hd + 1.0, 1.0, 1.0, 0.0, 1.0) if i % 2 else m.cbox("me_rust", c + 2.6, hd + 1.0, 1.4, 0.8, 0.0, 0.5)
    for x in (-10.0, 0.0, 10.0):
        m.frustum("iron", x, -hd + 1.0, 0.25, 0.2, 5.0, 8.0, seg=6)


@reg("factory-hall", "Factory hall",
     "A long flat-roofed hall with clerestory lights, a loading dock, a tall silo and a chimney, the light-industrial estate of any growing city.",
     "industrial", storeys=1, jobs=170, zones=["industrial"], available="1960")
def factory_hall(m):
    w, d = 40.0, 28.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 9.0)
    m.cbox("me_sand", 0, 0, w + 0.2, d + 0.2, 9.0, 9.5)
    for z in (-6.0, 0.0, 6.0):
        m.box("me_glass_blue", -hw + 2, hw - 2, 9.5, 11.0, z - 1.2, z + 1.2)
    for i in range(3):
        c = -hw + 8.0 + i * 12.0
        m.facade_box("paint_grey", "front", hw, hd, c - 2.5, c + 2.5, 0.0, 5.0, 0.12)
        m.box("concrete", c - 3.0, c + 3.0, 0.0, 1.2, hd, hd + 6.0)
    m.windows("window", "front", hw, hd, [6.5], 3.0, 1.2, 4.0, margin=1.0)
    m.frustum("concrete", hw - 4.0, -hd + 4.0, 2.2, 2.0, 0.0, 18.0, seg=12)
    m.frustum("paint_silver", -hw + 4.0, -hd + 4.0, 1.4, 1.4, 0.0, 12.0, seg=10)
    m.frustum("brick_red", 0.0, -hd + 2.0, 0.7, 0.5, 9.5, 20.0, seg=8)


@reg("logistics-hub", "Logistics hub",
     "A free-zone warehouse with a long dock of roller doors on both sides, white steel cladding and a flat roof, the sheds behind a port or at the airport.",
     "industrial", storeys=1, jobs=130, zones=["industrial"], available="1990")
def logistics_hub(m):
    w, d = 62.0, 36.0
    hw, hd = w / 2, d / 2
    m.cbox("paint_white", 0, 0, w, d, 0.0, 12.0)
    m.cbox("me_cairo_blue", 0, 0, w + 0.1, d + 0.1, 11.0, 12.2)
    m.box("me_stucco", -hw, hw, 0.0, 1.0, -hd - 0.05, hd + 0.05)
    for i in range(12):
        c = -hw + 4.0 + i * 4.8
        for s in ("front", "back"):
            m.facade_box("paint_grey", s, hw, hd, c - 1.6, c + 1.6, 1.2, 5.2, 0.15)
    for i in range(0, 12, 2):
        c = -hw + 4.0 + i * 4.8
        m.box("concrete", c - 3.0, c + 3.0, 0.0, 1.2, hd, hd + 3.0)
    m.box("me_cairo_blue", -hw + 1.0, -hw + 14.0, 12.2, 14.2, hd - 4.0, hd - 3.9)   # a blank sign wall
    for x in range(-27, 28, 9):
        m.box("steel", x - 1.0, x + 1.0, 12.2, 12.8, -3.0, 3.0)


@reg("phosphate-works", "Phosphate works",
     "A processing plant with tall storage silos, enclosed conveyors, a dryer and a stack, loading trains and ships with phosphate rock, as at Khouribga and Aqaba.",
     "industrial", storeys=3, jobs=260, zones=["industrial"], available="1920", countries=["MA", "TN", "JO", "EG", "SA"])
def phosphate_works(m):
    w, d = 52.0, 42.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, 30.0, 18.0, 0.0, 14.0)
    m.cbox("me_phosphate", 0, 0, 30.0, 18.0, 14.0, 14.4)
    for i in range(4):
        x = -hw + 6.0 + i * 8.0
        m.frustum("paint_silver", x, hd - 8.0, 4.0, 4.0, 0.0, 26.0, seg=12)
        m.frustum("paint_grey", x, hd - 8.0, 4.0, 0.2, 26.0, 29.0, seg=12)
    m.beam("steel", (-hw + 6.0, 21.0, hd - 8.0), (-4.0, 22.0, 2.0), 1.2)
    m.beam("steel", (hw - 4.0, 18.0, hd - 8.0), (4.0, 22.0, 2.0), 1.2)
    m.frustum("brick_red", hw - 6.0, -hd + 5.0, 1.4, 0.9, 0.0, 34.0, seg=10)
    m.frustum("paint_grey", hw - 14.0, -hd + 6.0, 3.0, 3.0, 0.0, 9.0, seg=10)   # the dryer drum
    m.cbox("concrete", 0, -hd + 3.0, 22.0, 4.0, 0.0, 6.0)


# =============================================================================
# Farm buildings
# =============================================================================

@reg("palm-grove-shed", "Date-packing shed",
     "A flat-roofed packing shed and store among date palms, where the harvest is sorted and boxed, as in the oases and the Gulf.",
     "agricultural", storeys=1, households=1, jobs=8, zones=["agricultural"], available="1800", basement_levels=0)
def palm_grove_shed(m):
    w, d = 20.0, 12.0
    hw, hd = w / 2, d / 2
    m.cbox("me_adobe", 0, 0, w, d, 0.0, 4.0)
    m.cbox("me_sand", 0, 0, w + 0.3, d + 0.3, 4.0, 4.4)
    m.box("me_stone", -hw, hw, 0.0, 3.0, hd, hd + 0.04)
    for i in range(4):
        m.facade_box("door", "front", hw, hd, -8.0 + i * 5.0 - 1.2, -8.0 + i * 5.0 + 1.2, 0.0, 2.4, 0.1)
    for x, z in ((-hw - 2.5, 1.0), (-hw - 2.5, -4.0), (hw + 2.5, 2.0), (hw + 2.5, -3.0), (-5.0, -hd - 2.5), (4.0, -hd - 2.5)):
        m.frustum("me_trunk", x, z, 0.28, 0.2, 0.0, 6.4, seg=6)
        m.ellipsoid("me_palm", x, 6.8, z, 2.3, 0.7, 2.3, seg=8, rings=3)
    for x in (-4.0, 4.0):
        m.cbox("wicker", x, hd + 1.6, 1.4, 0.9, 0.0, 0.6)


@reg("greenhouse-oasis", "Plastic tunnel greenhouses",
     "Rows of arched plastic-covered tunnels for vegetables and flowers on irrigated desert land, as in the Nile delta, Jordan's valley and Gulf farms.",
     "agricultural", storeys=1, jobs=10, zones=["agricultural"], available="1980", basement_levels=0)
def greenhouse_oasis(m):
    w, d = 30.0, 28.0
    for i in range(4):
        x = -11.0 + i * 7.4
        m.box("me_sand", x - 3.3, x + 3.3, 0.0, 0.05, -d / 2, d / 2)
        m.gable_roof("glass", x - 3.3, x + 3.3, -d / 2, d / 2, 0.05, 3.2, along="z")
        m.box("me_phosphate", x - 3.3, x + 3.3, 0.0, 1.0, -d / 2, -d / 2 + 0.05)
    m.frustum("me_dome_blue", w / 2 - 1.0, -d / 2 + 2.0, 1.4, 1.4, 0.0, 3.0, seg=10)


# =============================================================================
# Services
# =============================================================================

def school(m, w, d, storeys, st, court=True):
    hw, hd = w / 2, d / 2
    h = storeys * st
    t = 8.0
    m.box("me_sand", -hw, hw, 0.0, h, hd - t, hd)
    m.box("me_sand", -hw, -hw + t, 0.0, h, -hd, hd - t)
    m.box("me_sand", hw - t, hw, 0.0, h, -hd, hd - t)
    m.box("me_stucco", -hw - 0.2, hw + 0.2, h, h + 0.4, hd - t, hd + 0.2)
    m.box("me_stucco", -hw - 0.2, -hw + t, h, h + 0.4, -hd, hd - t)
    m.box("me_stucco", hw - t, hw + 0.2, h, h + 0.4, -hd, hd - t)
    m.box("paving", -hw + t, hw - t, 0.0, 0.05, -hd, hd - t)
    for k in range(storeys):
        m.windows("window", "front", hw, hd, [k * st + 1.0], 1.5, 1.6, 3.0, margin=1.0, frame="me_blue_wash")
    m.box("me_blue_wash", -hw, hw, 0.6, 1.2, hd, hd + 0.05)
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, [k * st + 1.0 for k in range(storeys)], 1.5, 1.6, 3.2, margin=1.5)
    arch_door(m, "front", hw, hd, 0.0, 3.0, 3.0)
    m.box("me_zellige", -2.0, 2.0, h + 0.4, h + 1.8, hd - 1.0, hd - 0.7)       # a blank name board
    m.frustum("iron", 0, -hd + 2.0, 0.06, 0.06, 0.0, 8.0, seg=5)
    m.box("me_cairo_blue", 0.05, 1.6, 6.0, 7.2, -hd + 2.0, -hd + 2.04)         # a flag


@reg("courtyard-primary-school", "Primary school (courtyard)",
     "A two-storey school of classrooms round a walled playground with a flagpole, sand-coloured with a blue-washed plinth.",
     "service", storeys=2, jobs=36, visitors=420, icon="backpack", available="1950")
def primary_school(m):
    school(m, 40.0, 30.0, 2, 3.6)


@reg("courtyard-secondary-school", "Secondary school (courtyard)",
     "A three-storey school of two wings round a paved court, with a hall, laboratories and a sports yard, a long flat roof and a gateway.",
     "service", storeys=3, jobs=90, visitors=950, icon="graduation-cap", available="1960")
def secondary_school(m):
    school(m, 56.0, 42.0, 3, 3.8)


@reg("flat-roofed-clinic", "Clinic (flat-roofed)",
     "A two-storey clinic with a covered drop-off, shaded entrance and ward windows with sun-breakers, a flat roof with tanks.",
     "service", storeys=2, jobs=50, visitors=180, icon="stethoscope", available="1975")
def clinic(m):
    w, d, st = 30.0, 22.0, 3.8
    hw, hd = w / 2, d / 2
    m.cbox("me_stucco", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("me_sand", 0, 0, w + 0.3, d + 0.3, 2 * st, 2 * st + 0.5)
    m.box("me_cairo_blue", -hw, hw, 0.0, 1.0, hd, hd + 0.05)
    m.windows("window", "front", hw, hd, [1.4, 1.4 + st], 1.8, 1.6, 3.4, margin=1.5, frame="trim_white")
    for k in range(2):
        for i in range(8):
            c = -hw + 2.2 + i * 3.7
            m.facade_box("me_stone", "front", hw, hd, c - 1.2, c + 1.2, k * st + 3.3, k * st + 3.45, 1.0)
    m.box("me_stone", -4.0, 4.0, 3.9, 4.2, hd, hd + 6.0)
    for x in (-3.6, 3.6):
        m.box("trim_white", x - 0.2, x + 0.2, 0.0, 3.9, hd + 5.6, hd + 6.0)
    m.box("red_paint", -0.35, 0.35, 5.6, 6.9, hd + 0.05, hd + 0.2)
    m.box("red_paint", -1.05, 1.05, 6.0, 6.5, hd + 0.05, hd + 0.2)
    tanks(m, 2 * st + 0.5, [-9.0, 9.0], [-5.0], 0.8, 1.2)


@reg("wing-hospital", "Hospital (flat-roofed wings)",
     "A seven-storey hospital of a tower and two wings round a landscaped court, sun-breaker fins on the wards and a helipad on the roof.",
     "service", storeys=7, jobs=1500, visitors=420, icon="hospital", available="1975", basement_levels=2)
def hospital(m):
    w, d, st = 68.0, 54.0, 4.0
    hw, hd = w / 2, d / 2
    m.cbox("me_stucco", 0, 0, w, 22.0, 0.0, 3 * st)
    m.box("me_stucco", -hw, -hw + 14.0, 0.0, 3 * st, -hd, hd)
    m.box("me_stucco", hw - 14.0, hw, 0.0, 3 * st, -hd, hd)
    m.cbox("me_stone", 0, hd - 12.0, 30.0, 12.0, 0.0, 7 * st)
    for k in range(7):
        m.box("me_stone", -15.0, 15.0, k * st + 3.2, k * st + 3.4, hd - 6.0, hd + 0.8)
    for s in ("front",):
        m.windows("window", s, 15.0, hd - 6.0, [k * st + 1.1 for k in range(7)], 1.8, 1.5, 3.2, margin=1.0, frame="trim_white")
    m.box("me_cairo_blue", -hw, hw, 3 * st - 0.2, 3 * st, 0.0, 0.0)
    m.box("red_paint", -1.0, 1.0, 7 * st + 0.2, 7 * st + 3.2, hd - 6.5, hd - 5.9)
    m.box("red_paint", -2.0, 2.0, 7 * st + 1.0, 7 * st + 2.2, hd - 6.5, hd - 5.9)
    m.frustum("concrete_light", -10.0, 0.0, 6.0, 6.0, 3 * st, 3 * st + 0.4, seg=14)   # the helipad on the low wing
    m.frustum("yellow_paint", -10.0, 0.0, 4.5, 4.5, 3 * st + 0.4, 3 * st + 0.45, seg=14)
    m.box("paving", -hw + 14.0, hw - 14.0, 0.0, 0.05, -hd, hd - 24.0)
    tanks(m, 3 * st, [-26.0, 26.0], [-18.0, 18.0], 1.0, 1.4)


@reg("flat-roofed-police-station", "Police station (flat-roofed)",
     "A three-storey station with a barred ground floor, a flagpole and a flat roof with aerials, behind a low wall with a vehicle gate.",
     "service", storeys=3, jobs=70, visitors=60, icon="shield", available="1965")
def police_station(m):
    w, d, st = 26.0, 20.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("me_stucco", 0, 0, w, d, 0.0, 3 * st)
    m.cbox("me_sand", 0, 0, w + 0.3, d + 0.3, 3 * st, 3 * st + 0.5)
    m.box("me_green_police", -hw, hw, 0.0, 1.0, hd, hd + 0.05)
    m.windows("window", "front", hw, hd, [1.3, 1.3 + st, 1.3 + 2 * st], 1.4, 1.5, 3.4, margin=1.2, frame="trim_white")
    m.windows("window", "left", hw, hd, [1.3, 1.3 + st, 1.3 + 2 * st], 1.4, 1.5, 4.0, margin=1.5)
    m.windows("window", "right", hw, hd, [1.3, 1.3 + st, 1.3 + 2 * st], 1.4, 1.5, 4.0, margin=1.5)
    arch_door(m, "front", hw, hd, 0.0, 2.4, 3.0, "door")
    m.box("blue_paint", -2.0, 2.0, 3.4, 4.3, hd, hd + 0.1)
    m.frustum("steel", -hw + 2.0, -hd + 2.0, 0.1, 0.06, 3 * st + 0.5, 3 * st + 10.0, seg=6)
    m.frustum("steel", hw - 2.0, 0.0, 0.07, 0.05, 3 * st + 0.5, 3 * st + 6.0, seg=6)


@reg("flat-roofed-fire-station", "Fire station (flat-roofed)",
     "A two-storey fire station with three tall engine doors, a drill tower for hoses and a flat roof, painted white with a red band.",
     "service", storeys=2, jobs=45, visitors=30, icon="flame", available="1965")
def fire_station(m):
    w, d, st = 26.0, 22.0, 4.2
    hw, hd = w / 2, d / 2
    m.cbox("me_stucco", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("me_sand", 0, 0, w + 0.3, d + 0.3, 2 * st, 2 * st + 0.5)
    m.box("red_paint", -hw, hw, 2 * st - 1.3, 2 * st, hd, hd + 0.05)
    for c in (-7.5, 0.0, 7.5):
        m.facade_box("paint_grey", "front", hw, hd, c - 2.8, c + 2.8, 0.0, 4.4, 0.12)
        m.facade_box("red_paint", "front", hw, hd, c - 2.8, c + 2.8, 4.4, 4.7, 0.14)
    m.windows("window", "front", hw, hd, [st + 1.2], 1.6, 1.6, 4.0, margin=1.5, frame="trim_white")
    m.cbox("me_stucco", -hw + 2.5, -hd + 2.5, 5.0, 5.0, 2 * st + 0.5, 2 * st + 11.0)
    m.cbox("me_sand", -hw + 2.5, -hd + 2.5, 5.5, 5.5, 2 * st + 11.0, 2 * st + 11.5)
    tanks(m, 2 * st + 0.5, [5.0, 9.0], [-5.0], 0.8, 1.2)


@reg("mosque-large", "Friday mosque",
     "A large mosque with a central dome on a drum, four iwans, two tall minarets and an arcaded court with an ablution fountain, in blue and gold tile, after the Persian and Ottoman tradition.",
     "service", storeys=3, jobs=12, visitors=1800, icon="moon-star", available="1600", basement_levels=1)
def mosque_large(m):
    w, d = 46.0, 58.0
    hw, hd = w / 2, d / 2
    hall = 30.0
    # The prayer hall at the back, the court in front.
    m.box("me_stucco", -hw + 6.0, hw - 6.0, 0.0, 12.0, -hd, -hd + hall)
    m.box("me_stucco", -hw + 6.0, hw - 6.0, 12.0, 12.6, -hd - 0.3, -hd + hall + 0.3)
    drum(m, 0, -hd + hall / 2, 12.6, 20.0, 8.0, "me_dome_blue", 16)
    dome(m, 0, -hd + hall / 2, 20.0, 8.2, "me_dome_blue", 8.0, 16)
    m.frustum("me_gold", 0, -hd + hall / 2, 0.1, 0.05, 28.0, 31.0, seg=6)
    for sx in (-1, 1):
        dome(m, sx * 11.0, -hd + hall / 2, 12.6, 4.2, "me_dome_blue", 3.4, 10)
        dome(m, sx * 11.0, -hd + 5.0, 12.6, 3.0, "me_dome_blue", 2.4, 10)
    # The iwan (a tall arched portal) on the court side.
    m.box("me_zellige", -5.0, 5.0, 0.0, 16.0, -hd + hall, -hd + hall + 1.2)
    m.box("me_dome_blue", -3.6, 3.6, 0.0, 12.0, -hd + hall + 1.2, -hd + hall + 1.3)
    m.box("me_gold", -5.0, 5.0, 16.0, 16.4, -hd + hall, -hd + hall + 1.3)
    # The arcaded court.
    m.box("paving", -hw + 6.0, hw - 6.0, 0.0, 0.06, -hd + hall, hd)
    for sx in (-1, 1):
        m.box("me_stucco", sx * (hw - 6.0) - 2.0 if sx > 0 else sx * (hw - 6.0), sx * (hw - 6.0) if sx > 0 else sx * (hw - 6.0) + 2.0, 0.0, 5.5, -hd + hall, hd)
        for k in range(8):
            z = -hd + hall + 2.0 + k * (d - hall - 4.0) / 7.0
            m.box("window", sx * (hw - 6.0) - 0.1 if sx > 0 else sx * (hw - 6.0) - 0.0, sx * (hw - 6.0) + 0.0 if sx > 0 else sx * (hw - 6.0) + 0.1, 0.6, 3.4, z - 0.8, z + 0.8)
    m.box("me_stucco", -hw + 6.0, hw - 6.0, 0.0, 5.0, hd - 2.0, hd)
    m.facade_box("door", "front", hw - 6.0, hd, -2.2, 2.2, 0.0, 4.2, 0.1)
    m.frustum("stone_masonry", 0, 4.0, 2.2, 2.2, 0.0, 0.7, seg=8)
    m.frustum("water", 0, 4.0, 1.9, 1.9, 0.7, 0.75, seg=8)
    for sx in (-1, 1):
        minaret(m, sx * (hw - 3.0), -hd + 4.0, 0.0, 44.0, 1.6, "me_stucco", "me_dome_blue")


@reg("mosque-maghreb", "Maghrebi mosque",
     "A neighbourhood mosque with a square minaret in stone with a lantern, a green-tiled pyramid roof over the prayer hall and a whitewashed courtyard, the mosque of Morocco, Algeria and Tunisia.",
     "service", storeys=2, jobs=5, visitors=700, icon="moon-star", available="1200", countries=["MA", "DZ", "TN", "LY"], basement_levels=0)
def mosque_maghreb(m):
    w, d = 24.0, 32.0
    hw, hd = w / 2, d / 2
    m.box("whitewash", -hw, hw, 0.0, 7.0, -hd, -hd + 18.0)
    for i in range(3):
        x = -7.0 + i * 7.0
        m.pyramid_roof("me_zellige", x - 3.5, x + 3.5, -hd + 1.0, -hd + 17.0, 7.0, 3.6) if i == 1 else m.gable_roof("me_zellige", x - 3.5, x + 3.5, -hd + 1.0, -hd + 17.0, 7.0, 2.4, along="z")
    m.box("me_zellige", -hw - 0.3, hw + 0.3, 6.6, 7.0, -hd - 0.3, -hd + 18.3)
    m.box("paving", -hw, hw, 0.0, 0.05, -hd + 18.0, hd)
    m.box("whitewash", -hw, hw, 0.0, 3.0, hd - 0.4, hd)
    m.box("whitewash", -hw, -hw + 0.4, 0.0, 3.0, -hd + 18.0, hd)
    m.box("whitewash", hw - 0.4, hw, 0.0, 3.0, -hd + 18.0, hd)
    m.facade_box("door", "front", hw, hd, -1.8, 1.8, 0.0, 2.8, 0.1)
    m.facade_box("me_zellige", "front", hw, hd, -2.2, 2.2, 2.8, 3.1, 0.2)
    m.frustum("stone_masonry", 0, -hd + 22.0, 1.2, 1.2, 0.0, 0.6, seg=8)
    m.frustum("water", 0, -hd + 22.0, 1.0, 1.0, 0.6, 0.65, seg=8)
    m.windows("window", "right", hw, hd - 7.0, [2.4], 0.9, 2.2, 3.4, margin=2.0)
    minaret(m, hw - 2.5, hd - 1.5, 0.0, 28.0, 2.1, "me_stone", "me_zellige", sq=True)


@reg("church-eastern", "Eastern church",
     "A whitewashed church with a stepped dome, a freestanding bell tower and a pillared porch, as of the Coptic, Maronite and Orthodox communities.",
     "service", storeys=2, jobs=4, visitors=500, icon="church", available="1500", basement_levels=0)
def church_eastern(m):
    w, d = 20.0, 34.0
    hw, hd = w / 2, d / 2
    m.cbox("whitewash", 0, 0, w, d, 0.0, 9.0)
    m.cbox("me_stucco", 0, 0, w + 0.2, d + 0.2, 9.0, 9.4)
    dome(m, 0, -4.0, 9.4, 5.0, "whitewash", 4.6)
    drum(m, 0, -4.0, 9.4, 10.8, 5.0, "whitewash")
    for dz in (-4.0, 6.0):
        dome(m, 0, dz, 9.4, 2.4, "whitewash", 2.4, 10)
        m.frustum("me_gold", 0, dz, 0.05, 0.03, 12.0, 13.8, seg=4)
    m.box("me_gold", -0.06, 0.06, 13.0, 15.0, -4.0 - 0.06, -4.0 + 0.06)   # the cross
    m.box("me_gold", -0.8, 0.8, 14.0, 14.12, -4.06, -3.94)
    m.facade_box("door", "front", hw, hd, -1.4, 1.4, 0.0, 3.6, 0.1)
    for x in (-2.5, 2.5):
        m.frustum("trim_white", x, hd + 1.2, 0.3, 0.3, 0.0, 4.0, seg=8)
    m.box("me_stucco", -3.2, 3.2, 4.0, 4.4, hd, hd + 1.6)
    m.windows("window", "left", hw, hd, [3.0], 0.8, 2.6, 4.0, margin=2.0, frame="trim_white")
    m.windows("window", "right", hw, hd, [3.0], 0.8, 2.6, 4.0, margin=2.0, frame="trim_white")
    # The belfry beside the front, in the bounds of the plan.
    m.cbox("whitewash", hw - 2.0, hd - 3.0, 3.6, 3.6, 0.0, 14.0)
    m.pyramid_roof("me_dome_blue", hw - 3.8, hw - 0.2, hd - 4.8, hd - 1.2, 14.0, 3.0)
    for s in (-1, 1):
        m.box("window", hw - 2.0 - 0.8, hw - 2.0 + 0.8, 10.0, 12.6, hd - 1.15 + 0.0, hd - 1.1)


@reg("governorate-building", "Governorate building",
     "A four-storey seat of the governor or mayor in pale stone with a colonnaded front, a clock tower and a flagpole, the civic centre of an Arab provincial capital.",
     "service", storeys=4, jobs=120, visitors=250, icon="landmark", available="1930", basement_levels=1)
def town_hall(m):
    w, d, st = 40.0, 24.0, 4.4
    hw, hd = w / 2, d / 2
    m.cbox("me_stone", 0, 0, w, d, 0.0, 4 * st)
    m.cbox("concrete_light", 0, 0, w + 0.6, d + 0.6, 4 * st, 4 * st + 0.7)
    for i in range(10):
        c = -hw + 2.2 + i * 4.0
        m.box("me_stucco", c - 0.4, c + 0.4, 0.0, 2 * st, hd, hd + 1.8)
        m.facade_box("window", "front", hw, hd, c + 0.6 + 0.0, c + 2.8, 1.0, 3.4, 0.1) if i < 9 else None
    m.box("me_stucco", -hw + 1.0, hw - 1.0, 2 * st, 2 * st + 0.4, hd, hd + 2.0)
    m.windows("window", "front", hw, hd, [2 * st + 1.2, 3 * st + 1.2], 1.4, 2.0, 4.0, margin=2.0, frame="trim_white")
    m.windows("window", "left", hw, hd, [1.4 + k * st for k in range(4)], 1.2, 2.0, 4.0, margin=2.0)
    m.windows("window", "right", hw, hd, [1.4 + k * st for k in range(4)], 1.2, 2.0, 4.0, margin=2.0)
    arch_door(m, "front", hw, hd + 1.8, 0.0, 3.4, 3.8)
    m.cbox("me_stone", 0, 0, 7.0, 7.0, 4 * st + 0.7, 4 * st + 11.0)
    m.pyramid_roof("me_zellige", -3.5, 3.5, -3.5, 3.5, 4 * st + 11.0, 4.0)
    for s in ("front", "back"):
        m.box("trim_white", -1.2, 1.2, 4 * st + 6.0, 4 * st + 8.4, 3.5 if s == "front" else -3.55, 3.55 if s == "front" else -3.5)
    m.frustum("steel", hw - 3.0, 0.0, 0.07, 0.05, 4 * st + 0.7, 4 * st + 9.0, seg=6)
    tanks(m, 4 * st + 0.7, [-14.0, 14.0], [-6.0], 0.8, 1.2)


# =============================================================================
# Street furniture
# =============================================================================

def prop(id, name, description, icon, *, footing=(0.8, 0.8), available="1960", props_menu=False, **kw):
    return reg(id, name, description, "prop", icon=icon, footing=footing, centred=True, basement_levels=0, depth_m=0.8,
               available=available, props_menu=props_menu, **kw)


@prop("street-lamp-gulf", "Decorative street lamp",
      "A 9 m fluted steel column with a pair of curved arms and lanterns, along the boulevards and corniches of Gulf and Egyptian cities.", "lamp-floor", available="1980")
def street_lamp_gulf(m):
    m.frustum("me_stone", 0, 0, 0.3, 0.22, 0.0, 0.7, seg=8)
    m.frustum("iron", 0, 0, 0.14, 0.09, 0.7, 8.6, seg=10)
    m.frustum("me_gold", 0, 0, 0.2, 0.2, 3.0, 3.2, seg=10)
    for s in (-1, 1):
        m.beam("iron", (0, 8.5, 0), (s * 1.3, 9.2, 0), 0.07)
        m.beam("iron", (s * 1.3, 9.2, 0), (s * 1.9, 8.9, 0), 0.07)
        m.frustum("light_warm", s * 1.9, 0, 0.3, 0.22, 8.55, 8.95, seg=8)
        m.frustum("iron", s * 1.9, 0, 0.34, 0.3, 8.95, 9.05, seg=8)
    m.frustum("light_warm", 0, 0, 0.25, 0.2, 8.6, 9.0, seg=8)


@prop("street-lamp-lantern", "Wrought-iron lantern",
      "A 3.6 m iron post with a pierced Moroccan-style lantern, lighting the lanes of old quarters and plazas.", "lamp", footing=(0.5, 0.5), available="1800")
def street_lamp_lantern(m):
    m.frustum("iron", 0, 0, 0.18, 0.12, 0.0, 0.5, seg=8)
    m.frustum("iron", 0, 0, 0.06, 0.05, 0.5, 2.9, seg=8)
    m.beam("iron", (0, 2.4, 0), (0.0, 2.9, 0.0), 0.05)
    m.frustum("iron", 0, 0, 0.1, 0.34, 2.9, 3.0, seg=8)
    m.frustum("light_warm", 0, 0, 0.26, 0.26, 3.0, 3.5, seg=8)
    for a in range(4):
        x, z = 0.27 * math.cos(math.pi / 4 + a * math.pi / 2), 0.27 * math.sin(math.pi / 4 + a * math.pi / 2)
        m.frustum("iron", x, z, 0.03, 0.03, 3.0, 3.5, seg=4)
    m.frustum("iron", 0, 0, 0.3, 0.0, 3.5, 3.85, seg=8)


@prop("pole-transformer", "Pole with transformer",
      "A 10 m concrete pole carrying a crossarm of insulators and a pole-mounted transformer, the overhead distribution of most of the region's streets.", "zap",
      footing=(0.6, 0.6), available="1950")
def pole_transformer(m):
    m.frustum("concrete", 0, 0, 0.22, 0.14, 0.0, 10.0, seg=8)
    m.box("timber_dark", -1.2, 1.2, 9.5, 9.7, -0.08, 0.08)
    for x in (-1.0, 0.0, 1.0):
        m.frustum("insulator", x, 0, 0.07, 0.05, 9.7, 10.05, seg=6)
    m.frustum("paint_grey", 0.5, 0.0, 0.42, 0.4, 6.7, 8.3, seg=10)
    m.frustum("paint_black", 0.5, 0.0, 0.28, 0.26, 8.3, 8.5, seg=8)
    for x in (0.3, 0.7):
        m.frustum("insulator", x, 0.0, 0.05, 0.03, 8.5, 8.8, seg=6)
    m.box("paint_grey", -0.3, 0.3, 5.0, 6.0, 0.2, 0.5)
    m.beam("iron", (0.0, 6.0, 0.3), (0.0, 9.0, 0.2), 0.04)


@prop("bus-stop-ac", "Air-conditioned bus shelter",
      "A closed glass shelter with an air-conditioning unit on the roof, a bench and a lit timetable board, as at the busy stops of Gulf cities.", "bus", footing=(4.0, 1.8),
      available="2005")
def bus_stop_ac(m):
    m.box("me_stone", -2.0, 2.0, 0.0, 0.1, -0.9, 0.9)
    for x in (-2.0, 2.0):
        for z in (-0.9, 0.9):
            m.box("aluminium", x - 0.05, x + 0.05, 0.1, 2.6, z - 0.05, z + 0.05)
    m.box("glass", -1.95, 1.95, 0.4, 2.5, -0.9, -0.86)
    m.box("glass", -2.0, -1.96, 0.4, 2.5, -0.85, 0.85)
    m.box("glass", 1.96, 2.0, 0.4, 2.5, -0.85, 0.85)
    m.box("me_cairo_blue", -2.1, 2.1, 2.6, 2.85, -1.0, 1.0)
    m.box("paint_silver", -0.7, 0.7, 2.85, 3.3, -0.4, 0.4)    # the cooling unit
    m.box("paint_black", -1.0, 1.0, 0.45, 0.55, -0.7, -0.2)    # bench
    m.box("poster", 1.1, 1.8, 0.8, 2.2, -0.84, -0.8)
    m.box("paint_black", -1.1, 1.1, 0.0, 0.45, -0.55, -0.45)


@prop("litter-bin-me", "Street bin",
      "A plain galvanised bin on a short post, the kind a municipality empties each morning.", "trash-2", footing=(0.5, 0.5), available="1960")
def litter_bin(m):
    m.frustum("green_paint", 0, 0, 0.28, 0.26, 0.0, 0.95, seg=10)
    m.frustum("steel", 0, 0, 0.3, 0.3, 0.95, 1.0, seg=10)
    m.box("paint_black", -0.1, 0.1, 0.7, 0.85, 0.24, 0.28)


@prop("stone-bench", "Stone bench",
      "A bench of two stone slabs on carved ends under a tree's shade, where neighbours sit in the evening.", "armchair", footing=(2.0, 0.7), available="1000")
def stone_bench(m):
    for x in (-0.8, 0.8):
        m.box("me_stone", x - 0.1, x + 0.1, 0.0, 0.45, -0.3, 0.3)
    m.box("me_stone", -1.0, 1.0, 0.45, 0.58, -0.3, 0.3)
    m.box("me_stone", -1.0, 1.0, 0.58, 1.0, -0.32, -0.22)


@prop("vendor-stall", "Street vendor's stall",
      "A cart with a parasol and crates of fruit, tea or bread, the shop of a street corner.", "store", footing=(2.4, 1.6), available="1000")
def vendor_stall(m):
    m.box("timber", -1.0, 1.0, 0.7, 0.85, -0.6, 0.6)
    for x in (-0.9, 0.9):
        m.box("timber_dark", x - 0.05, x + 0.05, 0.0, 0.7, -0.5, -0.4)
        m.box("timber_dark", x - 0.05, x + 0.05, 0.0, 0.7, 0.4, 0.5)
    for x in (-0.9, 0.9):
        m.tube("paint_black", (x - 0.05, 0.35, 0.0), (x + 0.05, 0.35, 0.0), 0.35, 0.35, 10)
    m.frustum("iron", 0, 0, 0.04, 0.04, 0.85, 3.0, seg=5)
    m.frustum("me_taxi_red", 0, 0, 1.6, 0.1, 2.6, 3.1, seg=8)
    for i, c in enumerate(("awning_green", "yellow_paint", "red_paint")):
        m.box(c, -0.9 + i * 0.65, -0.35 + i * 0.65, 0.85, 1.15, -0.45, 0.45)


@prop("sabil", "Public water fountain",
      "A small stone pavilion with a domed roof, grilled windows and taps, where passers-by drink free water, the sabil of Cairo and Istanbul.", "droplet",
      footing=(3.0, 3.0), available="1500")
def sabil(m):
    m.box("me_stone", -1.4, 1.4, 0.0, 0.5, -1.4, 1.4)
    m.box("me_stucco", -1.2, 1.2, 0.5, 3.0, -1.2, 1.2)
    for x in (-0.5, 0.5):
        m.box("iron", x - 0.3, x + 0.3, 1.2, 2.5, 1.2, 1.26)
    m.box("me_cairo_blue", -1.0, 1.0, 0.5, 1.0, 1.2, 1.3)
    for x in (-0.6, 0.6):
        m.beam("steel", (x, 1.1, 1.25), (x, 1.1, 1.5), 0.06)
    m.box("me_stone", -1.35, 1.35, 3.0, 3.25, -1.35, 1.35)
    dome(m, 0, 0, 3.25, 1.2, "me_zellige", 1.1, 10)
    m.frustum("me_gold", 0, 0, 0.05, 0.03, 4.3, 4.9, seg=4)
    m.box("me_stone", -1.2, 1.2, 0.0, 0.2, 1.4, 2.0)


@prop("hydrant-me", "Street hydrant",
      "A red hydrant with a round cap and two outlets, standing at the kerb.", "flame", footing=(0.5, 0.5), available="1950")
def hydrant(m):
    m.frustum("red_paint", 0, 0, 0.14, 0.12, 0.0, 0.7, seg=10)
    m.frustum("red_paint", 0, 0, 0.18, 0.12, 0.7, 0.85, seg=10)
    m.frustum("steel", 0, 0, 0.06, 0.06, 0.85, 0.95, seg=8)
    for s in (-1, 1):
        m.tube("steel", (s * 0.1, 0.45, 0), (s * 0.28, 0.45, 0), 0.07, 0.07, 8)


@prop("tamarisk", "Tamarisk",
      "A feathery desert tree of fine grey-green foliage and a twisted trunk, planted for shade and windbreaks along canals, roads and farms from Morocco to Iran. About 6 m.",
      "trees", footing=(1.0, 1.0), available="1000", props_menu=True)
def tamarisk(m):
    m.frustum("me_trunk", 0, 0, 0.25, 0.14, 0.0, 2.2, seg=7)
    m.beam("bark", (0, 1.6, 0), (-0.9, 3.2, 0.2), 0.14)
    m.beam("bark", (0, 1.9, 0), (0.9, 3.5, -0.2), 0.14)
    m.beam("bark", (0, 2.1, 0), (0.1, 4.0, 0.5), 0.12)
    for x, y, z, rx, ry, rz in ((-1.0, 3.6, 0.2, 1.6, 1.0, 1.5), (1.0, 3.9, -0.2, 1.7, 1.1, 1.5), (0.1, 4.8, 0.5, 1.6, 1.1, 1.5),
                                (0.0, 3.3, 1.0, 1.4, 0.8, 1.2), (-0.2, 3.8, -1.1, 1.3, 0.9, 1.2)):
        m.ellipsoid("leaf_olive", x, y, z, rx, ry, rz, seg=8, rings=4)


# =============================================================================
# Arabic signs: the stop sign and text plates (decision 9 of wave 15)
# =============================================================================
#
# Letters are drawn from straight strokes as europe_signs.py draws its digits and
# letters: each plate shows the word in a bold, simple naskh-like hand, joined by a
# baseline the way Arabic is written, with its dots. Right to left: the first
# letter is the rightmost.

import europe_signs as es  # noqa: E402


def _dot(f, mat, x, y, r, layer):
    f.plate(mat, es.shift(es.ngon(r, 8), x, y), layer)


def arabic(f, mat, letters, h, layer, x=0.0, y=0.0):
    """A word from simple letter forms, rightmost first, centred on (x, y). Each letter is (kind, dots):
    kind "tooth" a short upright stroke, "bowl" a round-bottomed letter under the line, "loop" a round head
    above the line, "tail" a long descending stroke, "bar" a tall stroke (alif and lam); dots 0, 1 or 2 above
    ("a") or below ("b") the letter. A letter is `h` high at most and h * 0.55 wide."""
    t = h * 0.14
    step = h * 0.62
    n = len(letters)
    x0 = x + step * (n - 1) / 2   # the first letter on the right
    base = y - h * 0.1
    left, right = x0 - step * (n - 1) - step * 0.5, x0 + step * 0.5
    f.plate(mat, es.rect(left, base - t / 2, right, base + t / 2), layer)   # the joining line
    for i, (kind, dots) in enumerate(letters):
        cx = x0 - i * step
        if kind == "tooth":
            f.plate(mat, es.rect(cx - t / 2, base, cx + t / 2, base + h * 0.3), layer)
        elif kind == "bar":
            f.plate(mat, es.rect(cx - t / 2, base, cx + t / 2, base + h * 0.7), layer)
        elif kind == "bowl":
            f.ring(mat, h * 0.28, h * 0.28 - t, layer, 180.0, 360.0, seg=16, cx=cx, cy=base + h * 0.02)
        elif kind == "loop":
            f.ring(mat, h * 0.2, h * 0.2 - t, layer, 0.0, 360.0, seg=16, cx=cx, cy=base + h * 0.2)
        elif kind == "tail":
            f.plate(mat, es.rect(cx - t / 2, base - h * 0.35, cx + t / 2, base + h * 0.3), layer)
            f.ring(mat, h * 0.22, h * 0.22 - t, layer, 180.0, 300.0, seg=12, cx=cx - h * 0.2, cy=base - h * 0.35)
        top = base + (h * 0.78 if kind in ("bar",) else h * 0.5)
        if kind == "loop":
            top = base + h * 0.55
        for d in range(dots if isinstance(dots, int) else 0):
            off = (d - (dots - 1) / 2) * h * 0.17
            _dot(f, mat, cx + off, top, h * 0.07, layer)


STOP_AR = [("loop", 0), ("bowl", 2)]   # fa and qaf, read right to left as qaf then fa; drawn qaf first (rightmost)


def _plate_sign(m, w, h, fill, border="sign_white", radius_cut=0.0):
    cy = es.CLEARANCE + h / 2
    es.mount(m, es.CLEARANCE + h)
    es.clamps(m, cy - h * 0.3, cy + h * 0.3)
    f = es.Face(m, cy)
    f.back(es.rect(-w / 2, -h / 2, w / 2, h / 2))
    f.plate(border, es.rect(-w / 2, -h / 2, w / 2, h / 2), 1)
    f.plate(fill, es.rect(-w / 2 + 0.03, -h / 2 + 0.03, w / 2 - 0.03, h / 2 - 0.03), 2)
    return f


def sign(id, name, description, build):
    PACK.append(dict(id=id, name=name, description=description, type="prop", zones=[], storeys=1, households=0, jobs=0, visitors=0,
                     basement_levels=0, depth_m=0.8, footing=(0.3, 0.3), centred=True, recentre=False, footing_at=None, icon="signpost",
                     available="1960", discontinued=None, countries=None, tall=False, props_menu=False, build=build))


def _stop(m):
    cy = es.CLEARANCE + es.DISC / 2
    es.mount(m, es.CLEARANCE + es.DISC)
    es.clamps(m, cy - es.DISC * 0.3, cy + es.DISC * 0.3)
    f = es.Face(m, cy)
    f.back(es.octagon(es.DISC))
    f.plate("sign_white", es.octagon(es.DISC), 1)
    f.plate("sign_red", es.octagon(es.DISC - 0.03), 2)
    arabic(f, "sign_white", [("bowl", 2), ("loop", 1)], 0.22, 3)


sign("sign-stop-ar", "Stop sign (Arabic)",
     "The red octagon with the Arabic word for stop in white: stop at the line, then give way.", _stop)


def _school(m):
    f = _plate_sign(m, 0.9, 0.45, "sign_blue")
    arabic(f, "sign_white", [("bar", 0), ("bowl", 1), ("loop", 0), ("tooth", 1), ("tooth", 0)], 0.22, 3)


sign("sign-school-ar", "School plate (Arabic)", "A blue plate with the Arabic word for school in white, for the road outside a school.", _school)


def _hospital(m):
    f = _plate_sign(m, 0.9, 0.45, "sign_blue")
    arabic(f, "sign_white", [("tooth", 1), ("loop", 0), ("bowl", 2), ("tooth", 0), ("bar", 0), ("tooth", 2)], 0.2, 3)


sign("sign-hospital-ar", "Hospital plate (Arabic)", "A blue plate with the Arabic word for hospital in white, pointing to a hospital's entrance.", _hospital)


def _exit(m):
    f = _plate_sign(m, 1.0, 0.5, "sign_green")
    arabic(f, "sign_white", [("bowl", 1), ("bowl", 1), ("tail", 0), ("tooth", 1)], 0.2, 3, x=0.0, y=0.08)
    f.arrow("sign_white", -0.1, -0.12, 0.2, -0.12, 0.05, 0.1, 3)


sign("sign-exit-ar", "Exit plate (Arabic)", "A green motorway plate with the Arabic word for exit and an arrow in white.", _exit)
