"""Buildings and street furniture of core.region-europe-extra (wave 15, #1453).

Imported by region_europe.py (no main of its own). What Europe's own packs lack, from the east to the
north: housing at every height from the log house to the panel tower, commercial, office, industrial
and farm buildings of the east, the services its towns place (an Orthodox church, a timber church, a
panel school, a polyclinic, an ice rink, a house of culture) and the street furniture around them.

Generic, drawn from a type, never from one real building: no star, hammer and sickle, flag or
lettering. Every growable fits some plot of every zone group it lists under the default ruleset,
checked with the game's fit test as europe_city.py does; towers wait for the high-rise zones.
"""

from europe_starter import door, sills

ASSETS = []
FLAT = 90.0   # gross floor area of one home, m2 (the game's own figure is 85)
SMALL_FLAT = 62.0   # panel blocks of small flats


def asset(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=None, basement_levels=1, depth_m=None,
          footing=None, icon=None, centred=False, placement="", available=None, discontinued=None, countries=(), real_height=False,
          props_menu=False):
    """Registers a builder. props_menu: only the props menu puts it up (#1476)."""
    def wrap(fn):
        ASSETS.append(dict(id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
                           households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
                           depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing, icon=icon,
                           centred=centred, recentre=not centred, footing_at=None, placement=placement, available=available,
                           discontinued=discontinued, countries=tuple(countries), props_menu=props_menu, build=fn, tower=real_height))
        return fn
    return wrap


POST_SOVIET = ("RU", "UA", "BY", "MD", "KZ", "UZ", "KG", "TJ", "TM", "GE", "AM", "AZ", "EE", "LV", "LT")
EAST = POST_SOVIET + ("PL", "CZ", "SK", "HU", "RO", "BG", "RS", "HR", "SI", "BA", "ME", "MK", "AL")
BALKANS = ("RS", "HR", "BA", "ME", "MK", "AL", "BG", "SI", "RO", "GR")
CENTRAL_ASIA = ("KZ", "UZ", "KG", "TJ", "TM")
CAUCASUS = ("GE", "AM", "AZ")
NORDIC = ("SE", "NO", "DK", "FI", "IS")
BALTIC_SEA = ("DE", "NL", "DK", "SE", "NO", "EE", "LV", "LT", "PL")


def homes(w, d, n, per=FLAT):
    return max(1, round(w * d * n / per))


def sloped(m, mat, w, d, y, rise, along="z", hip=0.0, over=0.4):
    m.gable_roof(mat, -w / 2 - over, w / 2 + over, -d / 2 - over, d / 2 + over, y, rise, along=along, hip=hip)


def cap(m, w, d, y, mat="concrete_dark", parapet=0.6):
    m.cbox(mat, 0, 0, w + 0.2, d + 0.2, y, y + parapet)


def lift_rooms(m, xs, y, size=(4.0, 3.5), h=2.8, mat="concrete_dark"):
    for x in xs:
        m.cbox(mat, x, 0, size[0], size[1], y, y + h)


def panel_joints(m, w, d, n, st, mat="concrete_dark", every=3.0):
    """The seams of prefabricated panels on the two long sides: one vertical line every few metres and a line at each floor."""
    hw, hd = w / 2, d / 2
    for side in ("front", "back"):
        x = -hw + every
        while x < hw - 0.1:
            m.facade_box(mat, side, hw, hd, x - 0.03, x + 0.03, 0.0, n * st, 0.03)
            x += every
        for i in range(1, n):
            m.facade_box(mat, side, hw, hd, -hw, hw, i * st - 0.03, i * st + 0.03, 0.03)


def loggias(m, w, d, n, st, xs, mat="blue_paint", side="front", width=2.6):
    """A stack of balconies or loggias at each x, every floor above the ground, with a coloured infill panel."""
    hw, hd = w / 2, d / 2
    for x in xs:
        for i in range(1, n):
            y = i * st
            m.facade_box("concrete_light", side, hw, hd, x - width / 2, x + width / 2, y, y + 0.15, 1.3)
            m.facade_box(mat, side, hw, hd, x - width / 2, x + width / 2, y + 0.15, y + 1.1, 1.3)


def entrance_canopies(m, w, d, xs, side="front", mat="concrete_dark"):
    hw, hd = w / 2, d / 2
    for x in xs:
        door(m, side, hw, hd, x, 1.6, 2.4, "door")
        m.facade_box(mat, side, hw, hd, x - 1.4, x + 1.4, 2.5, 2.7, 1.6)


def panel_block(m, w, d, n, st, wall, trim="concrete_dark", roof=None, entrances=3, loggia="blue_paint", gable=0.0, glass_stair=True,
                rooms=True):
    """A prefabricated panel block: walls of panels with seams, a window in every bay, a stack of loggias over each
    entrance, a canopy over each entrance, a flat roof with lift rooms or a low pitched one."""
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox(wall, 0, 0, w, d, 0.0, top)
    panel_joints(m, w, d, n, st, "concrete" if wall != "concrete" else "concrete_dark")
    spacing = w / (entrances * 3)
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, sills(0, st, n), 1.3, 1.4, spacing, margin=1.2, frame="trim_white")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, [st * i + 0.9 for i in range(1, n, 2)], 1.0, 1.2, 3.0, margin=2.5, frame="trim_white")
    ex = [-hw + w * (k + 0.5) / entrances for k in range(entrances)]
    entrance_canopies(m, w, d, ex)
    loggias(m, w, d, n, st, [x + 2.2 for x in ex], mat=loggia)
    if gable:
        sloped(m, roof or "slate", w, d, top, gable, along="x", over=0.3)
    else:
        cap(m, w, d, top)
        if rooms:
            lift_rooms(m, [-hw + w * 0.25, hw - w * 0.25], top + 0.6, size=(4.0, 3.0), h=2.4)


# =============================================================================
# Low-density housing
# =============================================================================

@asset("izba-log-house", "Log house", "A traditional log house with a gable to the street, carved and painted window frames, a small porch and a shingled roof, as in villages from Karelia to the Urals.",
       "residential", storeys=2, households=1, zones=["residential"], available="1700", countries=POST_SOVIET + ("FI", "PL"))
def izba(m):
    w, d = 8.6, 11.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 0.0, 0.6)                                     # stone footing
    m.cbox("timber", 0, 0, w, d, 0.6, 3.4)
    for k in range(6):                                                                         # log ends at the corners
        y = 0.9 + k * 0.45
        for sx in (-1, 1):
            m.box("timber_dark", sx * hw - 0.12, sx * hw + 0.12, y, y + 0.14, hd - 0.12, hd + 0.18)
            m.box("timber_dark", sx * hw - 0.12, sx * hw + 0.12, y, y + 0.14, -hd - 0.18, -hd + 0.12)
    sloped(m, "timber_dark", w, d, 3.4, 2.6, along="z", over=0.5)
    m.windows("window", "front", hw, hd, [1.1, 3.4 + 0.3], 1.0, 1.2, 2.6, margin=1.0, frame="shutter_blue", shutters="shutter_blue")
    m.windows("window", "left", hw, hd, [1.3], 1.0, 1.2, 3.0, margin=1.5, frame="shutter_blue", shutters="shutter_blue")
    m.windows("window", "right", hw, hd, [1.3], 1.0, 1.2, 3.0, margin=1.5, frame="shutter_blue", shutters="shutter_blue")
    m.box("timber", hw - 2.4, hw - 0.4, 0.2, 2.6, hd, hd + 1.6)                                    # a porch
    m.gable_roof("timber_dark", hw - 2.8, hw, hd - 0.1, hd + 1.9, 2.6, 1.0, along="z")
    m.box("door", hw - 1.9, hw - 0.9, 0.2, 2.2, hd + 1.55, hd + 1.65)
    m.cbox("concrete_dark", 2.0, -2.0, 0.9, 0.9, 5.5, 7.4)                                         # the stove's chimney


@asset("dacha", "Dacha", "A small wooden summer house with a glazed veranda and a tin roof, in a garden of apple trees and vegetables.",
       "residential", storeys=1, households=1, zones=["residential"], available="1930", countries=POST_SOVIET + ("PL", "CZ", "SK"))
def dacha(m):
    w, d = 7.0, 9.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, 0.0, 0.4)
    m.cbox("shutter_green", 0, 0, w, d, 0.4, 3.0)
    sloped(m, "zinc", w, d, 3.0, 1.6, along="x", over=0.4)
    m.box("glass", -hw + 0.4, hw - 0.4, 0.8, 2.6, hd, hd + 2.0)                                    # the glazed veranda
    m.box("trim_white", -hw + 0.3, hw - 0.3, 0.4, 0.8, hd, hd + 2.05)
    m.box("trim_white", -hw + 0.3, hw - 0.3, 2.6, 2.75, hd - 0.1, hd + 2.1)
    for x in (-hw + 0.4, 0.0, hw - 0.4):
        m.box("trim_white", x - 0.05, x + 0.05, 0.4, 2.7, hd + 1.95, hd + 2.05)
    m.windows("window", "left", hw, hd, [1.1], 0.9, 1.1, 3.0, margin=1.5, frame="trim_white")
    m.windows("window", "right", hw, hd, [1.1], 0.9, 1.1, 3.0, margin=1.5, frame="trim_white")
    m.cbox("brick_red", 1.5, -2.0, 0.7, 0.7, 3.8, 4.8)


@asset("polish-cube-house", "Cube house", "A two-storey cube house under a hipped roof with a garage in its ground floor, the family home of the 1960s to the 1980s across Central and Eastern Europe.",
       "residential", storeys=2, households=1, zones=["residential"], available="1960", countries=("PL", "CZ", "SK", "HU", "UA", "LT", "RO"))
def cube_house(m):
    w, d = 10.0, 10.0
    hw, hd = w / 2, d / 2
    m.cbox("render_cream", 0, 0, w, d, 0.0, 6.2)
    m.cbox("trim_white", 0, 0, w + 0.1, d + 0.1, 3.0, 3.15)
    m.pyramid_roof("roof_red", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 6.2, 2.6)
    m.facade_box("door", "front", hw, hd, -hw + 0.8, -hw + 3.6, 0.0, 2.4, 0.06)                     # garage door
    door(m, "front", hw, hd, 2.4, 1.1, 2.2, "door")
    m.windows("window", "front", hw, hd, [3.9], 1.5, 1.3, 3.0, margin=1.0, frame="trim_white")
    m.windows("window", "front", hw, hd, [1.0], 1.2, 1.1, 3.2, margin=hw - 0.6, frame="trim_white")
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, [1.0, 3.9], 1.2, 1.2, 3.2, margin=1.5, frame="trim_white")
    m.facade_box("concrete_dark", "front", hw, hd, 2.6 - 1.4, 2.6 + 1.4, 2.5, 2.65, 1.2)


@asset("balkan-house", "Unfinished-look house", "A two-storey family house of brick and render on a ground floor of columns, its roof terrace waiting for a third storey with the reinforcing bars still standing.",
       "residential", storeys=2, households=2, zones=["residential"], available="1965", countries=BALKANS + ("TR",))
def balkan_house(m):
    w, d = 10.0, 10.0
    hw, hd = w / 2, d / 2
    m.cbox("brick_red", 0, 0, w - 0.4, d - 0.4, 0.0, 3.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("concrete", sx * (hw - 0.2), sz * (hd - 0.2), 0.5, 0.5, 0.0, 6.4)
    m.cbox("render_cream", 0, 0, w - 0.4, d - 0.4, 3.1, 6.2)
    m.cbox("concrete", 0, 0, w, d, 6.2, 6.5)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("iron", (sx * (hw - 0.2), 6.5, sz * (hd - 0.2)), (sx * (hw - 0.2), 7.9, sz * (hd - 0.2)), 0.03)
    door(m, "front", hw, hd, 0.0, 1.2, 2.3, "door")
    m.windows("window", "front", hw, hd, [1.0, 4.0], 1.3, 1.3, 3.2, margin=1.5, frame="trim_white")
    for side in ("left", "right", "back"):
        m.windows("window", side, hw, hd, [4.0], 1.2, 1.3, 3.5, margin=1.5, frame="trim_white")
    m.facade_box("concrete", "front", hw, hd, -hw + 1.0, hw - 1.0, 3.0, 3.15, 1.4)                  # the balcony slab, its rail
    m.facade_box("paint_black", "front", hw, hd, -hw + 1.0, hw - 1.0, 3.15, 4.0, 1.4)


@asset("central-asian-courtyard-house", "Courtyard house", "A single-storey adobe house with a flat roof and a carved timber porch, built round a walled courtyard with a vine.",
       "residential", storeys=1, households=1, zones=["residential"], available="1800", countries=CENTRAL_ASIA + ("AZ", "AM"))
def courtyard_house(m):
    w, d = 13.0, 12.0
    hw, hd = w / 2, d / 2
    m.cbox("render_ochre", 0, -2.5, w - 3.0, 5.0, 0.0, 3.6)                                         # the house, at the back of the plot
    cap(m, w - 3.0, 5.0, 3.6, mat="render_ochre", parapet=0.4)
    for sx in (-1, 1):                                                                           # the courtyard walls
        m.box("render_ochre", sx * hw - 0.15, sx * hw + 0.15, 0.0, 2.2, -hd + 0.5, hd)
    m.box("render_ochre", -hw, hw, 0.0, 2.2, hd - 0.3, hd)
    m.box("door", -1.0, 1.0, 0.0, 2.0, hd - 0.31, hd + 0.01)
    for x in (-3.0, -1.0, 1.0, 3.0):                                                             # the porch columns and its flat roof
        m.box("timber_dark", x - 0.12, x + 0.12, 0.0, 3.0, 0.05, 0.29)
    m.box("timber", -3.5, 3.5, 3.0, 3.25, -0.2, 0.5)
    for x in (-4.5, -2.0, 2.0, 4.5):
        m.box("window", x - 0.5, x + 0.5, 1.0, 2.2, -0.06, 0.02)
    m.ellipsoid("leaf_green", -4.5, 2.7, 3.5, 1.6, 0.8, 1.6, seg=8, rings=3)                         # the vine arbour
    m.cbox("timber_dark", -4.5, 3.5, 3.2, 3.2, 2.0, 2.1)


@asset("family-house", "Family house", "A two-storey family house with a gable roof and a garage wing, as built on the edge of towns from Prague to Stockholm.",
       "residential", storeys=2, households=1, zones=["residential"], available="1965")
def family_house(m):
    w, d = 12.0, 9.5
    hw, hd = w / 2, d / 2
    m.cbox("render_cream", 0, 0, w, d, 0.0, 5.6)
    sloped(m, "roof_red", w, d, 5.6, 2.8, along="x", over=0.5)
    m.box("render_grey", hw - 3.2, hw, 0.0, 2.8, -hd, hd)                                          # the garage wing, flat roofed
    m.box("concrete_dark", hw - 3.3, hw + 0.1, 2.8, 3.0, -hd - 0.1, hd + 0.1)
    m.facade_box("door", "front", hw, hd, hw - 3.0, hw - 0.4, 0.0, 2.2, 0.06)
    door(m, "front", hw, hd, -2.0, 1.1, 2.2, "door")
    m.windows("window", "front", hw, hd, [1.0, 3.6], 1.4, 1.3, 3.0, margin=1.2, frame="trim_white")
    for side in ("back", "left"):
        m.windows("window", side, hw, hd, [1.0, 3.6], 1.3, 1.3, 3.2, margin=1.5, frame="trim_white")


# =============================================================================
# Medium density
# =============================================================================

@asset("sandstone-tenement", "Sandstone tenement", "A four-storey tenement of red sandstone with bay windows, chimney stacks and a common stair, the flats of Scottish and northern English towns.",
       "residential", storeys=4, households=12, jobs=4, zones=["residential", "mixed"], placement="middle", available="1860", discontinued="1914",
       countries=("GB", "IE"))
def tenement(m):
    w, d, st = 14.0, 15.0, 3.3
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("brick_red", 0, 0, w, d, 0.0, top)
    m.cbox("trim_white", 0, 0, w + 0.1, d + 0.1, 0.0, 0.5)
    for i in range(1, 4):
        m.facade_box("trim_white", "front", hw, hd, -hw, hw, i * st - 0.1, i * st + 0.1, 0.1)
    m.facade_box("trim_white", "front", hw, hd, -hw, hw, top - 0.4, top + 0.2, 0.3)                 # the cornice
    sloped(m, "slate", w, d, top + 0.2, 2.2, along="x", over=0.1)
    m.windows("window", "front", hw, hd, [sills(0, st, 4)[1], sills(0, st, 4)[2], sills(0, st, 4)[3]], 1.2, 1.9, 2.6, margin=1.0, frame="trim_white")
    for i in (1, 2, 3):                                                                          # bays
        m.facade_box("brick_red", "front", hw, hd, -3.0, 3.0, i * st + 0.2, i * st + 3.0, 0.9)
        m.facade_box("window", "front", hw, hd, -2.4, 2.4, i * st + 0.7, i * st + 2.4, 0.95)
    door(m, "front", hw, hd, 0.0, 1.5, 2.6, "door")
    m.windows("window", "front", hw, hd, [1.0], 1.3, 1.5, 3.4, margin=1.0, frame="trim_white")
    m.windows("window", "back", hw, hd, sills(0, st, 4), 1.2, 1.5, 3.0, margin=1.0)
    for x in (-4.0, 4.0):
        m.cbox("brick_brown", x, -3.0, 1.0, 1.0, top + 1.5, top + 3.6)                             # chimney stacks


@asset("zinshaus", "Rented town block", "A five-storey rendered apartment block with a rusticated ground floor, pilasters, a cornice and a hipped slate roof, the rented house of the towns of the old Habsburg lands.",
       "residential", storeys=5, households=12, jobs=6, zones=["residential", "mixed"], placement="middle", available="1860", discontinued="1914",
       countries=("AT", "CZ", "SK", "HU", "PL", "SI", "HR", "RS", "DE", "UA"))
def zinshaus(m):
    w, d, st = 14.0, 18.0, 3.4
    hw, hd = w / 2, d / 2
    top = 5 * st
    m.cbox("render_grey", 0, 0, w, d, 0.0, st)
    m.cbox("render_pink", 0, 0, w, d, st, top)
    for x in (-hw + 0.3, -2.3, 2.3, hw - 0.3):                                                    # pilasters
        m.facade_box("trim_white", "front", hw, hd, x - 0.3, x + 0.3, st, top, 0.15)
    for i in range(2, 6):
        m.facade_box("trim_white", "front", hw, hd, -hw, hw, (i - 1) * st + 0.9 - 0.15, (i - 1) * st + 0.9, 0.12)
    m.facade_box("trim_white", "front", hw, hd, -hw, hw, top - 0.5, top + 0.15, 0.4)
    m.mansard("slate", -hw - 0.2, hw + 0.2, -hd - 0.2, hd + 0.2, top + 0.15, 1.9, 1.6)
    m.windows("window", "front", hw, hd, [st + 0.9 + i * st for i in range(4)], 1.2, 1.9, 3.4, margin=1.4, frame="trim_white")
    door(m, "front", hw, hd, 0.0, 1.8, 2.8, "door")
    m.facade_box("glass", "front", hw, hd, -5.2, -2.0, 0.4, 2.6, 0.06)                              # shop windows
    m.facade_box("glass", "front", hw, hd, 2.0, 5.2, 0.4, 2.6, 0.06)
    m.facade_box("awning_green", "front", hw, hd, -5.4, -1.8, 2.6, 2.9, 1.0)
    m.windows("window", "back", hw, hd, sills(0, st, 5), 1.2, 1.7, 3.2, margin=1.2)


@asset("brick-flats", "Brick flats", "A four-storey brick block of flats with a pitched roof, glazed balconies and two stair towers, the courtyard flats of Danish and Swedish towns.",
       "residential", storeys=4, households=22, jobs=6, zones=["residential", "mixed"], available="1900", countries=("DK", "SE", "NO", "DE", "NL"))
def brick_flats(m):
    w, d, st = 18.0, 12.0, 3.2
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("brick_red", 0, 0, w, d, 0.0, top)
    sloped(m, "slate", w, d, top, 3.2, along="x", over=0.4)
    for x in (-4.5, 4.5):                                                                         # the stair towers
        m.cbox("brick_red", x, hd - 0.4, 3.0, 1.2, 0.0, top + 0.8)
        m.facade_box("glass", "front", hw, hd, x - 0.8, x + 0.8, 0.8, top, 0.9)
        door(m, "front", hw, hd, x, 1.2, 2.3, "door")
    m.windows("window", "front", hw, hd, sills(0, st, 4)[1:], 1.4, 1.5, 2.8, margin=1.2, frame="trim_white")
    m.windows("window", "back", hw, hd, sills(0, st, 4), 1.4, 1.5, 3.0, margin=1.2, frame="trim_white")
    for x in (-8.0, 0.0, 8.0):
        for i in range(1, 4):
            m.facade_box("concrete_light", "back", hw, hd, x - 1.4, x + 1.4, i * st, i * st + 0.12, 1.4)
            m.facade_box("glass", "back", hw, hd, x - 1.4, x + 1.4, i * st + 0.12, i * st + 1.1, 1.4)
    m.cbox("brick_brown", -3.0, -2.5, 0.9, 0.9, top + 1.5, top + 4.2)
    m.cbox("brick_brown", 3.0, -2.5, 0.9, 0.9, top + 1.5, top + 4.2)


@asset("gallery-flats", "Gallery-access flats", "A four-storey brick block of flats entered from open galleries along its back, with stair towers and a flat roof, as built for the post-war towns of the Low Countries.",
       "residential", storeys=4, households=16, zones=["residential"], available="1950", countries=("NL", "BE", "DE", "DK"))
def gallery_flats(m):
    w, d, st = 30.0, 10.0, 3.0
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("brick_brown", 0, 0, w, d, 0.0, top)
    cap(m, w, d, top, mat="concrete", parapet=0.4)
    m.windows("window", "front", hw, hd, sills(0, st, 4), 1.6, 1.5, 3.0, margin=1.2, frame="concrete_light")
    for i in range(1, 4):                                                                         # the galleries along the back
        m.facade_box("concrete_light", "back", hw, hd, -hw, hw, i * st, i * st + 0.15, 1.4)
        m.facade_box("concrete", "back", hw, hd, -hw, hw, i * st + 0.15, i * st + 1.1, 1.4)
    m.windows("window", "back", hw, hd, sills(0, st, 4), 0.9, 1.2, 3.0, margin=1.2)
    for x in (-hw + 2.0, 0.0, hw - 2.0):
        m.cbox("concrete_light", x, -hd - 0.8, 2.6, 2.6, 0.0, top + 0.6)
        door(m, "back", hw, hd, x, 1.2, 2.3, "door")


@asset("balcony-house", "House with wooden balconies", "A three-storey house of stone with wooden glazed balconies hung over the street and a low roof, the old town houses of the Caucasus.",
       "residential", storeys=3, households=6, jobs=3, zones=["mixed"], placement="middle", available="1800", countries=CAUCASUS + ("TR",))
def balcony_house(m):
    w, d, st = 12.0, 13.0, 3.4
    hw, hd = w / 2, d / 2
    m.cbox("stone_masonry", 0, 0, w, d, 0.0, st)
    m.cbox("render_ochre", 0, 0, w, d, st, 3 * st)
    sloped(m, "terracotta", w, d, 3 * st, 1.3, along="x", over=0.5)
    for i, y in enumerate((st, 2 * st)):                                                         # the wooden balconies
        m.facade_box("timber", "front", hw, hd, -hw + 0.6, hw - 0.6, y + 0.3, y + 0.45, 1.5)
        m.facade_box("glass", "front", hw, hd, -hw + 0.8, hw - 0.8, y + 0.45, y + 2.4, 1.4)
        for x in range(-5, 6, 2):
            m.facade_box("timber_dark", "front", hw, hd, x * 1.0 - 0.07, x * 1.0 + 0.07, y + 0.45, y + 2.45, 1.45)
        m.facade_box("timber", "front", hw, hd, -hw + 0.6, hw - 0.6, y + 2.4, y + 2.55, 1.5)
        m.facade_box("timber_dark", "front", hw, hd, -hw + 0.6, hw - 0.6, y + 0.05, y + 0.3, 1.55)
    m.facade_box("door", "front", hw, hd, -1.0, 1.0, 0.0, 2.5, 0.08)
    m.windows("window", "front", hw, hd, [1.1], 1.0, 1.4, 3.4, margin=1.2, frame="trim_white")
    m.windows("window", "back", hw, hd, sills(0, st, 3), 1.1, 1.5, 3.4, margin=1.2)


# =============================================================================
# High density
# =============================================================================

PANEL_COUNTRIES = EAST + ("DE",)


@asset("five-storey-panel-block", "Five-storey panel block", "A five-storey prefabricated panel block with four entrances and a low pitched roof, the flats built by the million from the late 1950s.",
       "residential", storeys=5, households=homes(36, 11, 5), zones=["residential"], available="1958", discontinued="1985", countries=PANEL_COUNTRIES)
def panel5(m):
    panel_block(m, 36.0, 11.0, 5, 2.8, "concrete_light", entrances=4, loggia="shutter_blue", gable=1.4, roof="slate")


@asset("twelve-storey-panel-block", "Twelve-storey panel block", "A twelve-storey prefabricated panel block of four sections, with a loggia stack at every entrance, built for the new districts of the 1970s and 1980s.",
       "residential", storeys=12, households=homes(38, 12.5, 12, FLAT), zones=["residential"], available="1970", discontinued="1995", countries=PANEL_COUNTRIES)
def panel12(m):
    panel_block(m, 38.0, 12.5, 12, 2.8, "render_cream", entrances=4, loggia="livery_orange")


@asset("sixteen-storey-panel-tower", "Sixteen-storey panel tower", "A sixteen-storey prefabricated tower of two sections with a stack of loggias at each end, the tall block of the 1980s districts.",
       "residential", storeys=16, households=homes(27, 14, 16, FLAT), zones=["residential"], available="1975", discontinued="1995", countries=PANEL_COUNTRIES)
def panel16(m):
    panel_block(m, 27.0, 14.0, 16, 2.8, "concrete_light", entrances=2, loggia="paint_teal", rooms=True)


@asset("eleven-storey-slab", "Eleven-storey slab", "An eleven-storey prefabricated slab with green and yellow bands and balconies over each stair, the large-panel blocks of East Germany and Poland.",
       "residential", storeys=11, households=homes(38, 12, 11, FLAT), zones=["residential"], available="1972", discontinued="1990", countries=("DE", "PL", "CZ", "SK", "HU", "LT", "LV", "EE"))
def slab11(m):
    w, d, st, n = 38.0, 12.0, 2.8, 11
    panel_block(m, w, d, n, st, "concrete_light", entrances=3, loggia="livery_lime")
    for i in range(1, n, 3):
        m.facade_box("yellow_paint", "front", w / 2, d / 2, -w / 2, w / 2, i * st + 1.6, i * st + 1.9, 0.05)


@asset("stepped-masonry-block", "Stepped masonry block", "An eight-storey masonry apartment block with a central tower, columns, cornices and shops in the ground floor, the grand block of 1950s city avenues.",
       "residential", storeys=8, households=homes(38, 20, 8, FLAT), jobs=14, zones=["residential"], available="1948", discontinued="1960", countries=POST_SOVIET + ("PL", "RO", "BG", "DE"))
def stepped_block(m):
    w, d, st, n = 38.0, 20.0, 3.5, 8
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("render_ochre", 0, 0, w, d, 0.0, st)
    m.cbox("render_cream", 0, 0, w, d, st, top)
    for x in range(-16, 17, 4):                                                                   # the columns over the shops
        m.facade_box("trim_white", "front", hw, hd, x - 0.35, x + 0.35, st, top - 1.0, 0.25)
    for i in range(1, n):
        m.facade_box("trim_white", "front", hw, hd, -hw, hw, i * st - 0.08, i * st + 0.08, 0.15)
    m.facade_box("trim_white", "front", hw, hd, -hw, hw, top - 0.9, top + 0.3, 0.6)
    m.windows("window", "front", hw, hd, [st + 0.9 + i * st for i in range(n - 1)], 1.2, 1.9, 3.8, margin=1.5, frame="trim_white")
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.2, 1.8, 3.8, margin=1.5, frame="trim_white")
    m.facade_box("glass", "front", hw, hd, -hw + 1.0, hw - 1.0, 0.4, 2.8, 0.06)
    door(m, "front", hw, hd, 0.0, 2.4, 3.0, "glass")
    m.cbox("render_cream", 0, 0, 12.0, 12.0, top, top + 7.0)                                       # the central tower, in two steps
    m.cbox("render_ochre", 0, 0, 8.0, 8.0, top + 7.0, top + 11.0)
    m.cbox("trim_white", 0, 0, 8.4, 8.4, top + 10.5, top + 11.0)
    m.frustum("copper_green", 0, 0, 3.4, 0.2, top + 11.0, top + 17.0, seg=4)
    for sx in (-1, 1):
        m.cbox("render_cream", sx * 15.0, 0, 6.0, 8.0, top, top + 3.5)
        m.pyramid_roof("copper_green", sx * 15.0 - 3.2, sx * 15.0 + 3.2, -4.2, 4.2, top + 3.5, 2.4)


@asset("gallery-tower", "Ten-storey gallery block", "A ten-storey block of flats reached by open galleries on its back, with end walls of brick and a shop floor at its foot, a mid-1960s favourite from Rotterdam to Copenhagen.",
       "residential", storeys=10, households=homes(34, 12, 10, FLAT), zones=["residential"], available="1962", discontinued="1985", countries=("NL", "BE", "DK", "SE", "DE"))
def gallery_tower(m):
    w, d, st, n = 34.0, 12.0, 2.9, 10
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    for sx in (-1, 1):
        m.box("brick_brown", sx * hw - 0.1, sx * hw + 0.1, 0.0, top, -hd, hd)
    cap(m, w, d, top)
    m.windows("window", "front", hw, hd, sills(0, st, n), 1.6, 1.5, 3.2, margin=1.2, frame="concrete")
    for i in range(1, n):
        m.facade_box("concrete", "back", hw, hd, -hw, hw, i * st, i * st + 0.15, 1.4)
        m.facade_box("concrete_dark", "back", hw, hd, -hw, hw, i * st + 0.15, i * st + 1.05, 1.4)
    for x in (-hw + 2.0, hw - 2.0):
        m.cbox("concrete", x, -hd - 0.8, 2.6, 2.6, 0.0, top + 0.8)
    m.windows("window", "back", hw, hd, sills(0, st, n), 0.9, 1.2, 3.2, margin=1.2)
    door(m, "back", hw, hd, 0.0, 2.0, 2.5, "glass")
    lift_rooms(m, [-8.0, 8.0], top + 0.6, size=(4.0, 3.0), h=2.2)


# =============================================================================
# High-rise, at real height (they grow in the high-rise zones the default ruleset gains)
# =============================================================================

def tower_floors(m, w, d, n, st, wall, window="glass", band="concrete_light", first=1):
    hw, hd = w / 2, d / 2
    for side in ("front", "back", "left", "right"):
        m.windows(window, side, hw, hd, sills(0, st, n)[first:], 2.0, 1.4, 3.0, margin=1.2, frame=None)
    for i in range(1, n):
        m.cbox(band, 0, 0, w + 0.1, d + 0.1, i * st - 0.06, i * st + 0.06)


@asset("residential-tower-19", "Nineteen-storey residential tower", "A slim nineteen-storey residential tower with a balcony on every flat and a setback crown, the new towers of the cities of the north and east.",
       "residential", storeys=19, households=homes(22, 22, 19, FLAT), zones=["residential"], available="2005", real_height=True)
def tower19(m):
    w, d, st, n = 22.0, 22.0, 2.95, 19
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("render_grey", 0, 0, w, d, 0.0, top)
    tower_floors(m, w, d, n, st, "render_grey", window="window")
    for side in ("front", "back"):
        for x in (-hw + 3.0, 0.0, hw - 3.0):
            for i in range(1, n):
                m.facade_box("concrete_light", side, hw, hd, x - 1.5, x + 1.5, i * st, i * st + 0.1, 1.5)
                m.facade_box("glass", side, hw, hd, x - 1.5, x + 1.5, i * st + 0.1, i * st + 1.0, 1.5)
    door(m, "front", hw, hd, 0.0, 2.6, 2.8, "glass")
    m.cbox("concrete_dark", 0, 0, 14.0, 14.0, top, top + 1.6)                                       # the crown
    m.cbox("concrete_light", 0, 0, 8.0, 8.0, top + 1.6, top + 3.0)


@asset("residential-tower-25", "Twenty-five-storey residential tower", "A twenty-five-storey residential tower of two stepped sections with a crown of loggias, the tall housing of the capitals of the east.",
       "residential", storeys=25, households=homes(26, 26, 25, FLAT), zones=["residential"], available="1975", countries=POST_SOVIET + ("PL",), real_height=True)
def tower25(m):
    w, d, st, n = 26.0, 26.0, 3.0, 25
    hw, hd = w / 2, d / 2
    split = 17 * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, split)
    m.cbox("concrete_light", 0, 0, w - 8.0, d - 8.0, split, n * st)
    tower_floors(m, w, d, 17, st, "concrete_light", window="window")
    m.windows("window", "front", hw - 4, hd - 4, sills(0, st, n)[17:], 1.8, 1.4, 3.0, margin=1.2)
    for side in ("front", "back", "left", "right"):
        m.windows("window", side, hw - 4, hd - 4, sills(0, st, n)[17:], 1.8, 1.4, 3.0, margin=1.2)
    for i in range(1, 17, 2):
        for x in (-hw + 3.0, hw - 3.0):
            m.facade_box("livery_orange", "front", hw, hd, x - 1.4, x + 1.4, i * st + 0.1, i * st + 1.1, 1.2)
    m.cbox("concrete_dark", 0, 0, 14.0, 14.0, n * st, n * st + 1.4)
    m.cbox("concrete", 0, 0, 7.0, 7.0, n * st + 1.4, n * st + 3.4)
    door(m, "front", hw, hd, 0.0, 3.0, 3.0, "glass")


@asset("glass-office-tower-30", "Thirty-storey glass tower", "A thirty-storey office tower in a glass and steel skin with a lower podium and a plant crown, the business-district tower of the capitals.",
       "office", storeys=30, jobs=2000, visitors=200, zones=["commercial"], available="1995", real_height=True)
def glass_tower(m):
    w, d, st, n = 36.0, 36.0, 3.9, 30
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_dark", 0, 0, w + 6.0, d + 6.0, 0.0, 8.0)                                         # the podium
    m.facade_box("glass", "front", hw + 3.0, hd + 3.0, -hw - 2.0, hw + 2.0, 0.4, 7.4, 0.08)
    m.cbox("steel", 0, 0, w, d, 8.0, top)
    for side in ("front", "back", "left", "right"):
        m.windows("glass", side, hw, hd, [8.4 + 3.9 * i for i in range(n - 2)], 33.0, 2.6, 34.0, margin=1.5, frame=None)
    for i in range(3, n, 4):                                                                      # mullion bands
        m.cbox("aluminium", 0, 0, w + 0.1, d + 0.1, i * st - 0.1, i * st + 0.1)
    for sx in (-1, 1):
        m.box("aluminium", sx * hw - 0.1, sx * hw + 0.1, 8.0, top, -hd, hd)
    m.cbox("steel", 0, 0, w - 8.0, d - 8.0, top, top + 5.0)
    m.cbox("paint_grey", 0, 0, 12.0, 12.0, top + 5.0, top + 9.0)
    m.beam("steel", (0, top + 9.0, 0), (0, top + 20.0, 0), 0.25)
    m.cbox("beacon_red", 0, 0, 0.6, 0.6, top + 19.8, top + 20.4)
    door(m, "front", hw + 3.0, hd + 3.0, 0.0, 4.0, 3.2, "glass")


# =============================================================================
# Commercial, mixed and office
# =============================================================================

@asset("shopping-centre", "Shopping centre", "A two-level shopping centre of long blank walls and a glazed entrance atrium under a barrel vault, with colour panels for the shops' blank signs.",
       "commercial", storeys=2, jobs=300, visitors=2000, zones=["commercial"], available="1975")
def shopping_centre(m):
    w, d = 34.0, 36.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 11.0)
    m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, 11.0, 11.6)
    for x, mat in ((-10.0, "blue_paint"), (0.0, "red_paint"), (10.0, "yellow_paint")):
        m.facade_box(mat, "front", hw, hd, x - 4.5, x + 4.5, 8.0, 10.6, 0.3)                       # blank sign panels
    m.facade_box("glass", "front", hw, hd, -hw + 2.0, hw - 2.0, 0.3, 5.5, 0.1)
    m.gable_roof("glass", -6.2, 6.2, -10.2, 10.2, 11.6, 2.0, along="z")                              # the vaulted atrium roof
    door(m, "front", hw, hd, 0.0, 6.0, 3.6, "glass")
    m.facade_box("concrete_dark", "front", hw, hd, -4.0, 4.0, 5.6, 5.9, 3.0)
    for x in (-hw + 6.0, hw - 6.0):
        door(m, "front", hw, hd, x, 3.0, 3.0, "glass")
    for x in range(-12, 13, 8):
        m.box("concrete", x - 0.4, x + 0.4, 0.0, 7.0, hd + 0.1, hd + 0.9)


@asset("department-store-1960s", "Concrete department store", "A three-storey department store of concrete with ribbon windows, two big blank sign boards on its roof and a columned entrance, the shop of every provincial centre in the 1960s.",
       "commercial", storeys=3, jobs=120, visitors=800, zones=["commercial"], available="1960", countries=EAST)
def univermag(m):
    w, d, st = 28.0, 24.0, 4.0
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    cap(m, w, d, top, parapet=0.8)
    for i in range(1, 3):
        m.facade_box("window", "front", hw, hd, -hw + 1.0, hw - 1.0, i * st + 1.2, i * st + 2.8, 0.06)
        m.facade_box("concrete", "front", hw, hd, -hw, hw, i * st, i * st + 0.5, 0.2)
    m.facade_box("glass", "front", hw, hd, -hw + 1.0, hw - 1.0, 0.4, 3.2, 0.08)
    for x in range(-8, 9, 4):                                                                   # the portico columns
        m.box("concrete", x - 0.4, x + 0.4, 0.0, 3.9, hd + 0.5, hd + 1.3)
    m.box("concrete_dark", -9.0, 9.0, 3.9, 4.4, hd + 0.3, hd + 1.5)
    for x in (-6.0, 6.0):                                                                         # blank sign boards on the roof
        m.box("red_paint" if x < 0 else "blue_paint", x - 4.5, x + 4.5, top + 0.8, top + 3.0, hd - 1.0, hd - 0.7)
        for sx in (-1, 1):
            m.box("iron", x + sx * 4.2 - 0.1, x + sx * 4.2 + 0.1, top + 0.8, top + 3.0, hd - 1.0, hd - 0.7)
    door(m, "front", hw, hd, 0.0, 3.0, 3.0, "glass")
    m.windows("window", "back", hw, hd, [st + 1.2, 2 * st + 1.2], 5.0, 1.6, 7.0, margin=2.0)


@asset("bazaar-market", "Covered bazaar", "A market of rows of stalls with coloured awnings round a covered hall with a barrel roof and a small dome, where traders sell cloth, fruit, bread and tools.",
       "commercial", storeys=1, jobs=150, visitors=1000, zones=["commercial"], available="1800", countries=CENTRAL_ASIA + CAUCASUS + BALKANS + ("TR", "CY"))
def bazaar(m):
    w, d = 34.0, 38.0
    hd = d / 2
    m.cbox("concrete_light", 0, 0, 14.0, d - 4.0, 0.0, 6.0)                                         # the hall
    m.gable_roof("zinc", -7.4, 7.4, -hd + 1.8, hd - 1.8, 6.0, 3.0, along="z")
    for z in (-6.0, 6.0):
        m.ellipsoid("copper_green", 0, 7.4, z, 2.4, 1.2, 2.4, seg=8, rings=4)
    m.facade_box("glass", "front", 7.0, hd - 2.0, -4.0, 4.0, 0.3, 4.5, 0.06)
    for sx in (-1, 1):                                                                             # the rows of stalls
        for k in range(8):
            z = -hd + 2.5 + k * 4.4
            awn = ("awning_red", "awning_green", "awning_blue", "yellow_paint")[(k + (0 if sx < 0 else 2)) % 4]
            m.box("timber", sx * 11.0 - 1.4, sx * 11.0 + 1.4, 0.0, 2.2, z - 1.7, z + 1.7)
            m.box(awn, sx * 11.0 - 2.2, sx * 11.0 + 2.2, 2.2, 2.45, z - 1.9, z + 1.9)
            m.box("poster", sx * 11.0 - 1.2, sx * 11.0 + 1.2, 0.0, 0.9, z - 1.5, z + 1.5)
    m.cbox("paving", 0, 0, w, d, 0.0, 0.05)


@asset("tourist-hotel-slab", "Six-storey hotel slab", "A six-storey slab hotel with a ground-floor lobby block, a balcony on every room and a flat roof, the big hotel of a resort or a capital's avenue.",
       "commercial", storeys=6, jobs=60, visitors=400, zones=["commercial"], available="1968", countries=EAST + ("TR", "GR"))
def hotel_slab(m):
    w, d, st, n = 28.0, 12.0, 3.3, 6
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    cap(m, w, d, top)
    m.cbox("concrete_dark", 0, 1.25, w + 2.0, d + 2.5, 0.0, 4.4)                                      # the lobby block, wider than the slab
    m.cbox("glass", 0, 1.3, 12.0, d + 2.6, 0.4, 3.6)
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, [st * i + 0.9 for i in range(2, n)], 1.4, 1.5, 3.6, margin=1.4, frame="concrete")
        for i in range(2, n):
            for x in range(-12, 13, 4):
                m.facade_box("concrete", side, hw, hd, x - 1.3, x + 1.3, i * st, i * st + 0.12, 1.2)
                m.facade_box("paint_grey", side, hw, hd, x - 1.3, x + 1.3, i * st + 0.12, i * st + 0.9, 1.2)
    lift_rooms(m, [0.0], top + 0.6, size=(6.0, 4.0), h=2.4)
    m.box("blue_paint", -8.0, 8.0, top + 1.2, top + 3.2, -0.1, 0.1)                                   # a blank roof sign


@asset("rynek-townhouse", "Market-square townhouse", "A narrow four-storey townhouse in a pastel colour with a curved baroque gable, an arched door and a shop below, one of the houses that line a market square.",
       "residential", storeys=4, households=3, jobs=3, visitors=10, zones=["residential", "mixed"], placement="middle", available="1600", countries=("PL", "CZ", "SK", "HU", "LT", "UA", "DE"))
def rynek(m):
    w, d, st = 7.5, 14.0, 3.6
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("render_sage", 0, 0, w, d, 0.0, top)
    m.cbox("render_pink", 0, hd - 0.15, w - 0.6, 0.4, st, top)
    m.windows("window", "front", hw, hd, [st + 0.9, 2 * st + 0.9, 3 * st + 0.9], 1.2, 1.7, 3.2, margin=0.8, frame="trim_white")
    m.facade_box("door", "front", hw, hd, -hw + 0.6, -hw + 2.2, 0.0, 2.6, 0.06)
    m.facade_box("glass", "front", hw, hd, 0.2, hw - 0.5, 0.5, 2.4, 0.06)
    for i in range(1, 4):
        m.facade_box("trim_white", "front", hw, hd, -hw, hw, i * st - 0.08, i * st + 0.08, 0.12)
    # The baroque gable: stepped curves over the roof, with a ball on top, and a pitched roof behind it.
    m.gable_roof("terracotta", -hw, hw, -hd, hd, top, 3.0, along="z")
    m.box("render_sage", -hw, hw, top, top + 1.0, hd - 0.4, hd + 0.06)
    m.box("render_sage", -hw + 0.7, hw - 0.7, top + 1.0, top + 1.9, hd - 0.4, hd + 0.06)
    m.box("render_sage", -hw + 1.4, hw - 1.4, top + 1.9, top + 2.7, hd - 0.4, hd + 0.06)
    m.ellipsoid("trim_white", 0, top + 3.1, hd - 0.2, 0.3, 0.3, 0.3, seg=6, rings=3)
    for sx in (-1, 1):
        m.ellipsoid("render_sage", sx * (hw - 0.4), top + 1.0, hd - 0.2, 0.45, 0.45, 0.2, seg=6, rings=3)


@asset("stepped-gable-house", "Stepped-gable house", "A narrow four-storey brick merchant's house with a stepped gable to the street and a hoist beam under the gable top, as along the old harbours of the Baltic and the North Sea.",
       "residential", storeys=4, households=2, jobs=8, zones=["residential", "mixed"], placement="middle", available="1450", countries=BALTIC_SEA)
def stepped_gable(m):
    w, d, st = 8.5, 15.0, 3.5
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("brick_red", 0, 0, w, d, 0.0, top)
    m.windows("window", "front", hw, hd, [1.0, st + 0.9, 2 * st + 0.9, 3 * st + 0.9], 1.1, 1.8, 2.6, margin=1.0, frame="trim_white")
    for i, (lo, hi) in enumerate(((0.0, 1.0), (1.0, 2.0), (2.0, 3.0))):                              # the stepped gable
        m.box("brick_red", -hw + 0.7 * (i + 1), hw - 0.7 * (i + 1), top + i * 1.1, top + (i + 1) * 1.1, hd - 0.4, hd + 0.06)
    m.gable_roof("roof_red", -hw, hw, -hd, hd, top, 3.2, along="z")
    m.beam("timber_dark", (0, top + 1.5, hd), (0, top + 1.5, hd + 1.2), 0.1)                         # the hoist beam
    m.box("timber_dark", -0.12, 0.12, top + 1.2, top + 1.5, hd + 0.9, hd + 1.1)
    door(m, "front", hw, hd, 0.0, 1.6, 2.6, "door")
    m.facade_box("trim_white", "front", hw, hd, -hw, hw, top - 0.1, top + 0.1, 0.1)
    m.windows("window", "back", hw, hd, sills(0, st, 4), 1.1, 1.6, 3.0, margin=1.0)


@asset("arcade-block", "Arcaded block", "A four-storey ochre block over an arcade of round arches with shuttered windows, the covered pavement of the towns of northern Italy.",
       "residential", storeys=4, households=8, jobs=10, zones=["residential", "mixed"], placement="middle", available="1700", countries=("IT", "SM", "CH", "SI", "HR"))
def arcade_block(m):
    w, d, st = 16.0, 16.0, 3.8
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.cbox("render_ochre", 0, 0, w, d, st, top)
    m.cbox("render_ochre", 0, 0, w, d, 0.0, st)
    for x in range(-8, 9, 4):                                                                     # the piers of the arcade
        m.box("render_cream", x - 0.4, x + 0.4, 0.0, 3.4, hd, hd + 1.8)
    m.box("render_cream", -hw, hw, 3.4, 3.8, hd, hd + 1.8)
    m.facade_box("glass", "front", hw, hd, -hw + 1.0, hw - 1.0, 0.4, 3.0, 0.05)
    m.windows("window", "front", hw, hd, [st + 0.9, 2 * st + 0.9, 3 * st + 0.9], 1.1, 1.9, 3.2, margin=1.4, frame="trim_white", shutters="shutter_green")
    m.gable_roof("terracotta", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, top, 2.2, along="x")
    m.windows("window", "back", hw, hd, sills(0, st, 4), 1.1, 1.6, 3.4, margin=1.4)


@asset("office-glass-6", "Six-storey office block", "A six-storey office block in a glass and aluminium skin with a recessed top floor, built in the 1990s on the edge of old town centres.",
       "office", storeys=6, jobs=180, visitors=30, zones=["commercial"], available="1990")
def office6(m):
    w, d, st, n = 20.0, 22.0, 3.8, 6
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_dark", 0, 0, w, d, 0.0, st)
    m.facade_box("glass", "front", hw, hd, -hw + 1.0, hw - 1.0, 0.4, st - 0.3, 0.06)
    m.cbox("aluminium", 0, 0, w, d, st, top - st)
    m.cbox("aluminium", 0, 0, w - 3.0, d - 3.0, top - st, top)
    for side in ("front", "back", "left", "right"):
        m.windows("glass", side, hw, hd, [st + 0.5 + i * st for i in range(n - 2)], 12.0 if side in ("front", "back") else 16.0, 2.4, 18.0, margin=1.0)
    for i in range(2, n - 1):
        m.cbox("steel", 0, 0, w + 0.08, d + 0.08, i * st - 0.05, i * st + 0.05)
    cap(m, w - 3.0, d - 3.0, top, mat="paint_grey", parapet=0.5)
    door(m, "front", hw, hd, 0.0, 2.4, 2.8, "glass")


# =============================================================================
# Industry and farms
# =============================================================================

@asset("heat-and-power-plant", "Heat and power plant", "A combined heat and power plant with a boiler hall, a turbine hall, twin stacks, two cooling towers and a coal conveyor, that warms a whole district through pipes.",
       "industrial", storeys=2, jobs=120, zones=["industrial"], available="1930", countries=POST_SOVIET + ("PL", "CZ", "SK", "HU", "RO", "BG", "FI", "SE", "DK", "NO", "DE"))
def chp_plant(m):
    m.box("concrete_light", -30.0, -2.0, 0.0, 28.0, -12.0, 14.0)                                      # the boiler hall
    m.gable_roof("zinc", -30.4, -1.6, -12.4, 14.4, 28.0, 2.5, along="z")
    m.box("concrete", 2.0, 30.0, 0.0, 18.0, -12.0, 8.0)                                               # the turbine hall
    m.gable_roof("zinc", 1.6, 30.4, -12.4, 8.4, 18.0, 2.0, along="x")
    for z in (-8.0, -2.0, 4.0, 10.0):
        m.box("window", -30.1, -29.9, 20.0, 26.0, z, z + 3.0)
    for z in (-8.0, -2.0, 4.0):
        m.box("window", 29.9, 30.1, 8.0, 14.0, z, z + 3.0)
    for x in (-26.0, -20.0):
        m.frustum("concrete", x, 20.0, 1.7, 1.4, 0.0, 44.0, seg=10)                                   # two stacks
        m.frustum("red_paint", x, 20.0, 1.45, 1.4, 38.0, 42.0, seg=10)
    for x in (12.0, 28.0):
        m.frustum("concrete_light", x, 28.0, 9.0, 6.0, 0.0, 34.0, seg=14)                            # two cooling towers
        m.frustum("concrete", x, 28.0, 6.2, 6.0, 34.0, 36.0, seg=14)
    m.beam("steel", (-31.0, 0.5, -14.0), (-14.0, 26.0, -14.0), 0.7)                                    # the coal conveyor
    m.beam("steel", (-31.0, 0.5, -14.4), (-14.0, 26.0, -14.4), 0.25)
    m.box("iron", -33.0, -29.0, 0.0, 6.0, -18.0, -14.0)
    for x in (4.0, 14.0, 24.0):
        m.box("steel", x - 2.0, x + 2.0, 0.0, 6.0, 8.2, 11.0)                                       # transformers
    m.beam("insulator", (6.0, 6.0, 9.6), (6.0, 10.0, 9.6), 0.15)


@asset("machine-works", "Machine works", "A long works of four parallel gabled bays with overhead cranes on rails, a boiler house with a tall chimney and a rail siding, where heavy machinery is built.",
       "industrial", storeys=1, jobs=200, zones=["industrial"], available="1880", countries=EAST)
def machine_works(m):
    for i in range(4):
        x0 = -40.0 + i * 20.0
        m.box("brick_red", x0, x0 + 20.0, 0.0, 12.0, -28.0, 28.0)
        m.gable_roof("zinc", x0 - 0.1, x0 + 20.1, -28.2, 28.2, 12.0, 3.0, along="z")
        m.box("window", x0 + 4.0, x0 + 16.0, 6.0, 9.0, 27.9, 28.1)
        for z in (-20.0, -8.0, 4.0, 16.0):
            m.box("window", x0, x0 + 0.1, 5.0, 9.0, z, z + 5.0)
    m.box("steel", -40.0, 40.0, 11.0, 11.4, 30.0, 30.4)
    for x in range(-40, 41, 10):
        m.box("steel", x - 0.2, x + 0.2, 0.0, 11.4, 29.9, 30.5)                                      # the crane portal's legs
    m.box("steel", -40.0, 40.0, 11.4, 11.8, 29.8, 30.6)
    m.cbox("brick_brown", 46.0, -20.0, 7.0, 8.0, 0.0, 12.0)                                         # the boiler house
    m.frustum("brick_brown", 46.0, -20.0, 1.7, 1.1, 12.0, 40.0, seg=10)
    m.frustum("paint_black", 46.0, -20.0, 1.2, 1.1, 38.0, 40.0, seg=10)


@asset("lock-up-garages", "Lock-up garages", "Three long rows of lock-up garages with metal doors and small workshops at the end, behind a fence, where neighbours keep cars and mend them.",
       "industrial", storeys=1, jobs=15, zones=["industrial"], available="1965", countries=POST_SOVIET + ("PL", "CZ", "SK", "HU", "RO", "BG"))
def garages(m):
    w, d = 38.0, 26.0
    for r, z in enumerate((-9.0, 0.0, 9.0)):
        m.box("concrete_light", -w / 2, w / 2, 0.0, 3.0, z - 2.6, z + 2.6)
        m.gable_roof("zinc", -w / 2 - 0.1, w / 2 + 0.1, z - 2.8, z + 2.8, 3.0, 0.6, along="x")
        for k in range(12):
            x = -w / 2 + 1.6 + k * 3.1
            mat = ("paint_navy", "livery_green", "livery_maroon", "paint_grey", "livery_orange")[(k + r) % 5]
            m.box(mat, x - 1.2, x + 1.2, 0.0, 2.4, z + 2.58, z + 2.66)
    m.box("fence", -w / 2, w / 2, 0.0, 1.8, -d / 2, -d / 2 + 0.1)
    m.box("fence", -w / 2, -w / 2 + 0.1, 0.0, 1.8, -d / 2, d / 2)
    m.box("fence", w / 2 - 0.1, w / 2, 0.0, 1.8, -d / 2, d / 2)
    m.box("concrete_dark", -w / 2, w / 2, 0.0, 0.05, -d / 2, d / 2)


@asset("collective-farm", "Collective farm", "A farm yard of long livestock sheds and a grain store in prefabricated concrete, with a silage trench, a water tower and the farm office, the big farm of the plains.",
       "agricultural", storeys=1, households=1, jobs=20, zones=["agricultural"], available="1950", countries=POST_SOVIET + ("PL", "CZ", "SK", "HU", "RO", "BG"))
def collective_farm(m):
    for z in (-10.0, 0.0):
        m.box("concrete_light", -13.0, 9.0, 0.0, 3.4, z - 3.0, z + 3.0)
        m.gable_roof("zinc", -13.2, 9.2, z - 3.2, z + 3.2, 3.4, 1.4, along="x")
    m.box("concrete", -13.0, -2.0, 0.0, 5.0, 8.0, 15.0)                                              # the grain store
    m.gable_roof("zinc", -13.2, -1.8, 7.8, 15.2, 5.0, 2.0, along="x")
    m.box("render_cream", 2.0, 9.0, 0.0, 3.4, 8.0, 14.0)                                             # the office
    m.gable_roof("roof_red", 1.8, 9.2, 7.8, 14.2, 3.4, 1.6, along="x")
    m.box("concrete_dark", 10.5, 13.5, 0.0, 1.4, -13.0, 10.0)                                        # the silage trench
    m.box("gravel", 10.7, 13.3, 0.9, 1.6, -12.8, 9.8)
    m.frustum("concrete", 11.5, 12.0, 0.6, 0.5, 0.0, 6.0, seg=8)                                       # the water tower
    m.frustum("steel", 11.5, 12.0, 2.2, 1.5, 6.0, 9.0, seg=10)
    m.frustum("steel", 11.5, 12.0, 1.5, 1.4, 9.0, 9.5, seg=10)


@asset("cross-roof-farm", "Cross-roof farm", "A farmhouse and its barn under one tall pyramid roof with a low hip, the farm of the Dutch and North German polders, with a gabled entrance to the threshing floor.",
       "agricultural", storeys=1, households=1, jobs=3, zones=["agricultural"], available="1600", countries=("NL", "BE", "DE", "DK"))
def stolp_farm(m):
    w, d = 22.0, 22.0
    hw, hd = w / 2, d / 2
    m.cbox("brick_red", 0, 0, w, d, 0.0, 3.8)
    m.pyramid_roof("roof_red", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 3.8, 5.6)
    m.cbox("timber_dark", 0, 0, 2.4, 2.4, 9.4, 9.9)
    m.box("timber_dark", -2.4, 2.4, 0.0, 3.2, hd, hd + 0.1)                                           # the threshing doors
    m.windows("window", "front", hw, hd, [1.2, 2.6], 1.0, 1.0, 4.0, margin=2.0, frame="trim_white")
    m.windows("window", "left", hw, hd, [1.2], 1.0, 1.0, 5.0, margin=2.5, frame="trim_white")
    m.windows("window", "right", hw, hd, [1.2], 1.0, 1.0, 5.0, margin=2.5, frame="trim_white")
    m.cbox("brick_brown", 5.0, 5.0, 0.9, 0.9, 7.0, 9.4)


@asset("yurt-camp", "Yurt camp", "Five round felt tents with wooden doors, a corral of rails and a timber hut, where herders and their families spend the summer on the grass.",
       "agricultural", storeys=1, households=1, jobs=5, zones=["agricultural"], available="1000", countries=CENTRAL_ASIA)
def yurt_camp(m):
    for i, (x, z) in enumerate(((-6.0, -6.0), (0.0, -7.0), (6.0, -6.0), (-3.0, 1.0), (4.0, 1.0))):
        m.frustum("whitewash", x, z, 2.7, 2.7, 0.0, 1.6, seg=10)
        m.frustum("whitewash", x, z, 2.8, 0.7, 1.6, 3.0, seg=10)
        m.frustum("shutter_blue" if i % 2 else "awning_red", x, z, 0.75, 0.75, 3.0, 3.1, seg=8)
        m.box("timber_dark", x - 0.6, x + 0.6, 0.0, 1.5, z + 2.64, z + 2.8)
        m.frustum("shutter_blue" if i % 2 else "awning_red", x, z, 2.72, 2.72, 1.5, 1.7, seg=10)
    for k in range(16):                                                                              # the corral's rails
        a = k * 3.14159 * 2 / 16
        import math
        m.beam("timber", (7.5 + 3.0 * math.cos(a), 0.0, 6.0 + 3.0 * math.sin(a)), (7.5 + 3.0 * math.cos(a), 1.3, 6.0 + 3.0 * math.sin(a)), 0.07)
    m.cbox("timber_dark", -6.0, 7.0, 4.0, 3.0, 0.0, 2.6)
    m.gable_roof("timber", -8.1, -3.9, 5.4, 8.6, 2.6, 1.0, along="x")


# =============================================================================
# Services (placed through services/europe-extra.lua)
# =============================================================================

def onion(m, x, y, z, r, mat="yellow_paint"):
    m.ellipsoid(mat, x, y + r * 0.9, z, r, r * 1.3, r, seg=10, rings=5)
    m.frustum(mat, x, z, r * 0.1, 0.02, y + r * 2.0, y + r * 3.0, seg=6)
    m.box("iron", x - 0.04, x + 0.04, y + r * 2.9, y + r * 3.6, z - 0.04, z + 0.04)
    m.box("iron", x - 0.3 * r, x + 0.3 * r, y + r * 3.2, y + r * 3.28, z - 0.04, z + 0.04)


@asset("onion-dome-church", "Church with onion domes", "A cross-in-square church of whitewashed walls under five gilded onion domes, with a belfry and a tent roof over its porch.",
       "service", storeys=4, jobs=3, visitors=300, countries=POST_SOVIET + ("RS", "BG", "RO", "GR", "CY", "ME", "MK", "BA"), available="1100")
def orthodox_church(m):
    m.box("whitewash", -8.0, 8.0, 0.0, 10.0, -9.0, 9.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("whitewash", sx * 6.0 - 2.0, sx * 6.0 + 2.0, 0.0, 12.0, sz * 6.0 - 2.0, sz * 6.0 + 2.0)
    m.box("whitewash", -4.0, 4.0, 0.0, 13.0, -9.0, 9.0)
    m.box("whitewash", -9.0, 9.0, 0.0, 13.0, -4.0, 4.0)
    m.gable_roof("copper_green", -4.1, 4.1, -9.2, 9.2, 13.0, 3.0, along="z")
    m.cbox("whitewash", 0, 0, 7.0, 7.0, 13.0, 18.0)                                                   # the central drum
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("whitewash", sx * 6.0, sz * 6.0, 3.4, 3.4, 12.0, 15.0)
            onion(m, sx * 6.0, 15.0, sz * 6.0, 1.7)
    onion(m, 0.0, 18.0, 0.0, 3.0)
    for k in range(6):
        a = k * 3.14159 / 3
        import math
        m.box("window", 3.5 * math.cos(a) - 0.3, 3.5 * math.cos(a) + 0.3, 15.0, 17.0, 3.5 * math.sin(a) - 0.3, 3.5 * math.sin(a) + 0.3)
    m.cbox("whitewash", 0, 12.0, 4.0, 4.0, 0.0, 14.0)                                                 # the belfry
    m.frustum("copper_green", 0, 12.0, 2.8, 0.2, 14.0, 22.0, seg=4)
    m.box("window", -0.8, 0.8, 11.0, 13.0, 9.9, 10.1)
    m.box("door", -1.2, 1.2, 0.0, 3.2, -9.05, -8.95)
    m.box("trim_white", -2.0, 2.0, 3.2, 3.5, -9.5, -8.9)
    m.frustum("copper_green", 0, -10.5, 2.0, 0.2, 3.5, 7.5, seg=4)


@asset("timber-church", "Timber church", "A tiered timber church of logs and shingles, an octagonal drum under three stepped roofs and a small dome with a cross, as built in the forested hills.",
       "service", storeys=3, jobs=1, visitors=150, countries=("UA", "PL", "RO", "SK", "RU", "BY", "NO", "FI"), available="1500")
def timber_church(m):
    m.box("timber", -4.0, 4.0, 0.0, 6.0, -5.0, 5.0)
    m.gable_roof("timber_dark", -4.4, 4.4, -5.4, 5.4, 6.0, 2.4, along="z")
    m.frustum("timber", 0, 0, 3.0, 2.6, 6.0, 12.0, seg=8)
    m.frustum("timber_dark", 0, 0, 3.6, 3.0, 12.0, 13.0, seg=8)
    m.frustum("timber", 0, 0, 2.2, 2.0, 13.0, 17.0, seg=8)
    m.frustum("timber_dark", 0, 0, 2.7, 2.3, 17.0, 18.0, seg=8)
    m.frustum("timber_dark", 0, 0, 2.0, 0.5, 18.0, 21.0, seg=8)
    m.ellipsoid("timber_dark", 0, 22.2, 0, 1.0, 1.4, 1.0, seg=8, rings=4)
    m.box("iron", -0.05, 0.05, 23.0, 25.5, -0.05, 0.05)
    m.box("iron", -0.5, 0.5, 24.4, 24.5, -0.05, 0.05)
    m.cbox("timber", 0, -7.0, 3.0, 3.0, 0.0, 6.0)
    m.pyramid_roof("timber_dark", -1.7, 1.7, -8.7, -5.3, 6.0, 2.4)
    m.box("door", -0.6, 0.6, 0.0, 2.0, -8.6, -8.4)


@asset("panel-school", "Panel school", "A three-storey school of prefabricated panels in an H plan with a gym wing, wide classroom windows and a fenced yard, the standard design of thousands of neighbourhoods.",
       "service", storeys=3, jobs=60, visitors=700, countries=EAST, available="1960")
def panel_school(m):
    st = 3.6
    top = 3 * st
    m.box("concrete_light", -16.0, 16.0, 0.0, top, -6.0, 6.0)                                          # the main block
    for sx in (-1, 1):                                                                              # two wings, an H in plan
        m.box("concrete_light", 16.0 if sx > 0 else -22.0, 22.0 if sx > 0 else -16.0, 0.0, top, -16.0, 16.0)
        m.cbox("concrete_dark", sx * 19.0, 0, 6.4, 32.4, top, top + 0.5)
    m.cbox("concrete_dark", 0, 0, 32.4, 12.4, top, top + 0.5)
    m.box("concrete", -10.0, 10.0, 0.0, 7.0, -24.0, -6.0)                                              # the gym
    m.gable_roof("zinc", -10.3, 10.3, -24.3, -5.7, 7.0, 1.2, along="x")
    for side in ("front", "back"):
        m.windows("window", side, 16.0, 6.0, [0.9, st + 0.9, 2 * st + 0.9], 2.4, 1.8, 3.0, margin=1.5, frame="concrete")
    for sx in (-1, 1):
        for y in (0.9, st + 0.9, 2 * st + 0.9):
            for side, z in (("front", 16.0), ("back", -16.0)):
                for x in (17.8, 20.2):
                    c = sx * x
                    m.facade_box("window", side, 22.0, 16.0, c - 0.8, c + 0.8, y, y + 1.8, 0.06)
    door(m, "front", 16.0, 6.0, 0.0, 2.6, 2.6, "glass")
    m.box("fence", -22.0, 22.0, 0.0, 1.6, 17.0, 17.1)


@asset("polyclinic", "Polyclinic", "A five-storey prefabricated polyclinic with a canopy over its entrance and a ground-floor pharmacy, where a district's family doctors and specialists see patients under one roof.",
       "service", storeys=5, jobs=120, visitors=300, countries=EAST, available="1965")
def polyclinic(m):
    st = 3.4
    top = 5 * st
    m.cbox("concrete_light", 0, 0, 45.0, 15.0, 0.0, top)
    m.cbox("concrete_dark", 0, 0, 45.2, 15.2, top, top + 0.6)
    m.windows("window", "front", 22.5, 7.5, sills(0, st, 5)[1:], 1.8, 1.6, 3.6, margin=1.5, frame="concrete")
    m.windows("window", "back", 22.5, 7.5, sills(0, st, 5), 1.8, 1.6, 3.6, margin=1.5)
    for side in ("left", "right"):
        m.windows("window", side, 22.5, 7.5, sills(0, st, 5), 1.4, 1.5, 3.4, margin=1.5)
    m.facade_box("glass", "front", 22.5, 7.5, -4.0, 4.0, 0.3, 3.0, 0.1)
    m.facade_box("concrete_dark", "front", 22.5, 7.5, -5.0, 5.0, 3.2, 3.5, 3.0)
    m.box("trim_white", -1.0, 1.0, top + 0.6, top + 4.6, 7.5 - 0.1, 7.5 + 0.1)                              # the cross, blank of text
    m.box("red_paint", -2.0, 2.0, top + 2.0, top + 3.2, 7.4, 7.6)
    m.box("red_paint", -0.6, 0.6, top + 1.4, top + 3.8, 7.4, 7.6)
    m.box("awning_green", -11.0, -6.0, 2.4, 2.7, 7.5, 9.0)


@asset("ice-rink-arena", "Ice rink arena", "A covered ice rink with a long barrel roof, a glazed entrance hall, a floodlit car park and seats for three thousand, where the town plays ice hockey in the dark winter.",
       "service", storeys=2, jobs=25, visitors=3000, countries=("RU", "FI", "SE", "NO", "CZ", "SK", "LV", "BY", "DK", "DE"), available="1960")
def ice_rink(m):
    w, d = 60.0, 40.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 10.0)
    m.gable_roof("zinc", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 10.0, 5.0, along="x", hip=3.0)
    m.cbox("glass", 0, hd + 3.0, 22.0, 6.0, 0.0, 6.0)
    m.cbox("concrete_dark", 0, hd + 3.0, 22.6, 6.6, 6.0, 6.5)
    m.facade_box("window", "front", hw, hd, -hw + 3.0, hw - 3.0, 6.0, 8.5, 0.1)
    for x in (-24.0, -8.0, 8.0, 24.0):
        m.box("steel", x - 0.2, x + 0.2, 0.0, 14.0, hd + 6.5, hd + 6.9)
        m.box("light_warm", x - 0.8, x + 0.8, 13.6, 14.2, hd + 6.2, hd + 7.2)
    m.box("blue_paint", -9.0, 9.0, 7.0, 9.0, hd - 0.02, hd + 0.2)


@asset("house-of-culture", "House of culture", "A concrete hall of culture with a columned portico, a flat roof, a big auditorium behind and a foyer, where a town holds concerts, plays, dances and meetings.",
       "service", storeys=3, jobs=40, visitors=600, countries=EAST, available="1955")
def house_of_culture(m):
    w, d = 44.0, 30.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 12.0)
    m.cbox("concrete_light", 0, -6.0, 26.0, 18.0, 12.0, 18.0)                                          # the fly tower of the auditorium
    m.cbox("concrete_dark", 0, 0, w + 0.4, d + 0.4, 12.0, 12.6)
    m.cbox("concrete_dark", 0, -6.0, 26.4, 18.4, 18.0, 18.6)
    for x in range(-16, 17, 4):                                                                     # the portico
        m.box("concrete_light", x - 0.5, x + 0.5, 0.0, 11.5, hd + 1.0, hd + 2.0)
    m.box("concrete_dark", -18.0, 18.0, 11.5, 12.6, hd + 0.8, hd + 2.2)
    m.facade_box("glass", "front", hw, hd, -14.0, 14.0, 0.3, 8.0, 0.1)
    door(m, "front", hw, hd, 0.0, 5.0, 4.0, "glass")
    m.windows("window", "left", hw, hd, [2.0, 7.0], 1.6, 3.0, 5.0, margin=2.5)
    m.windows("window", "right", hw, hd, [2.0, 7.0], 1.6, 3.0, 5.0, margin=2.5)
    m.box("paint_grey", -6.0, 6.0, 12.6, 14.6, hd - 0.2, hd + 0.0)                                       # a blank sign board


# =============================================================================
# Street furniture
# =============================================================================

@asset("concrete-bus-shelter", "Concrete bus shelter", "A bus shelter of two concrete slabs and a curved roof with a bench, painted in bright bands, the stop of every road in the east.",
       "prop", basement_levels=0, depth_m=1.0, footing=(4.4, 1.6), icon="bus", countries=EAST, available="1960", props_menu=True)
def concrete_shelter(m):
    for sx in (-1, 1):
        m.box("concrete_light", sx * 2.0 - 0.1, sx * 2.0 + 0.1, 0.0, 2.4, -0.7, 0.7)
    m.box("livery_light_blue", -2.1, 2.1, 2.4, 2.7, -0.9, 0.9)
    m.box("concrete_light", -2.0, 2.0, 0.0, 2.4, -0.75, -0.65)
    m.box("timber", -1.8, 1.8, 0.4, 0.5, -0.5, -0.1)
    m.box("livery_orange", -2.0, -1.8, 0.0, 1.0, -0.7, 0.7)


@asset("glazed-wind-shelter", "Glazed wind shelter", "A glazed bus shelter with a heated bench, closed on three sides against the wind and snow.",
       "prop", basement_levels=0, depth_m=1.0, footing=(3.8, 1.8), icon="bus", countries=NORDIC + ("EE", "LV", "LT", "RU", "CA"), available="1990", props_menu=True)
def wind_shelter(m):
    m.box("glass", -1.8, 1.8, 0.3, 2.3, -0.8, -0.74)
    for sx in (-1, 1):
        m.box("glass", sx * 1.8 - 0.03, sx * 1.8 + 0.03, 0.3, 2.3, -0.8, 0.8)
        m.box("steel", sx * 1.8 - 0.05, sx * 1.8 + 0.05, 0.0, 2.45, -0.85, -0.75)
        m.box("steel", sx * 1.8 - 0.05, sx * 1.8 + 0.05, 0.0, 2.45, 0.75, 0.85)
    m.box("steel", -1.9, 1.9, 2.3, 2.5, -0.9, 0.9)
    m.box("timber", -1.5, 1.5, 0.45, 0.55, -0.6, -0.1)
    m.box("light_warm", -1.0, 1.0, 2.2, 2.28, -0.3, 0.3)


@asset("concrete-lamp-post", "Concrete lamp post", "A tapered concrete lamp post with a long curved arm and a lantern, as along the avenues and housing estates of the east.",
       "prop", basement_levels=0, depth_m=1.0, footing=(0.6, 0.6), icon="lamp-floor", centred=True, countries=EAST, available="1955", props_menu=True)
def concrete_lamp(m):
    m.frustum("concrete", 0, 0, 0.22, 0.12, 0.0, 8.0, seg=8)
    m.beam("concrete", (0, 7.9, 0), (0, 8.6, 0.4), 0.09)
    m.beam("iron", (0, 8.6, 0.4), (0, 8.6, 1.3), 0.06)
    m.box("paint_grey", -0.2, 0.2, 8.4, 8.55, 1.0, 1.9)
    m.box("light_warm", -0.15, 0.15, 8.36, 8.4, 1.1, 1.8)


@asset("courtyard-play-frame", "Courtyard play frame", "A steel frame of bars to climb on with a slide and a swing, painted in bright colours, in the courtyard of a block of flats.",
       "prop", basement_levels=0, depth_m=0.5, footing=(5.0, 3.0), countries=EAST, available="1960", props_menu=True)
def play_frame(m):
    for x in (-2.0, 2.0):
        for z in (-1.0, 1.0):
            m.beam("livery_orange", (x, 0.0, z), (x, 2.2, z), 0.05)
    m.beam("livery_orange", (-2.0, 2.2, -1.0), (2.0, 2.2, -1.0), 0.05)
    m.beam("livery_orange", (-2.0, 2.2, 1.0), (2.0, 2.2, 1.0), 0.05)
    for y in (0.8, 1.5):
        m.beam("blue_paint", (-2.0, y, 0.0), (2.0, y, 0.0), 0.04)
    m.beam("steel", (1.0, 2.2, -1.0), (1.0, 0.7, -1.0), 0.015)
    m.beam("steel", (1.4, 2.2, -1.0), (1.4, 0.7, -1.0), 0.015)
    m.box("rubber", 0.95, 1.45, 0.65, 0.72, -1.15, -0.85)
    m.beam("blue_paint", (-2.0, 2.0, 1.0), (-2.0, 0.15, 2.3), 0.3)                                  # the slide
    m.box("yellow_paint", -2.3, -1.7, 2.0, 2.2, 1.2, 2.2)


@asset("wayside-cross", "Wayside cross", "A tall timber cross under a small shingle roof beside a road or a field, put up to mark a place or a vow.",
       "prop", basement_levels=0, depth_m=0.8, footing=(0.8, 0.8), centred=True, countries=("PL", "UA", "SK", "CZ", "HU", "RO", "LT", "AT", "DE", "IT", "BY", "SI", "HR", "RU"), available="1500", props_menu=True)
def wayside_cross(m):
    m.box("timber_dark", -0.1, 0.1, 0.0, 3.2, -0.1, 0.1)
    m.box("timber_dark", -0.5, 0.5, 2.4, 2.6, -0.08, 0.08)
    m.gable_roof("timber", -0.6, 0.6, -0.4, 0.4, 3.2, 0.5, along="x")
    m.cbox("stone_masonry", 0, 0, 0.7, 0.7, 0.0, 0.3)


@asset("bike-shelter", "Bicycle shelter", "A covered rack for twenty bicycles with a curved roof, at a station or a school.",
       "prop", basement_levels=0, depth_m=0.5, footing=(5.2, 2.2), icon="bike", countries=("NL", "DK", "DE", "BE", "SE", "NO", "FI", "CH", "AT", "PL", "CZ"), available="1990", props_menu=True)
def bike_shelter(m):
    for x in (-2.4, 0.0, 2.4):
        m.box("steel", x - 0.04, x + 0.04, 0.0, 2.2, -1.0, -0.92)
        m.box("steel", x - 0.04, x + 0.04, 0.0, 2.0, 0.92, 1.0)
    m.taper("zinc", 5.2, 5.2, 2.0, 2.3, -1.2, 1.2, -1.0, 1.0)
    for k in range(10):
        x = -2.3 + k * 0.5
        m.box("steel", x - 0.02, x + 0.02, 0.0, 0.7, -0.6, -0.55)
        m.beam("steel", (x, 0.0, -0.6), (x, 0.7, -0.1), 0.02)
