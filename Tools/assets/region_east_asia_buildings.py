"""Buildings and street furniture of core.region-east-asia (#969).

A helper module of region_east_asia.py, which writes the pack: homes from
the detached house of a Japanese suburb to the podium towers of Hong Kong,
shops, offices, mixed streets, works, farms, public services and the
furniture of an East Asian street. Every model is generic, drawn after the
common types of China, Japan, Korea, Taiwan, Mongolia, Hong Kong and Macau;
no real building, firm or brand.

Growables are sized for the default ruleset's zones and checked with the
game's own fitting test (europe_workplaces.fits) before anything is written.
Towers are drawn at their real height for the high-rise zones
(residential_tower, business_district, decisions.md item 5).
"""


from lowpoly import MATERIALS

# East Asian surfaces: glazed wall tile, kawara and giwa roof tile, Korean red
# brick, vermilion lacquer, hinoki, the blue glass of the towers.
MATERIALS.update({
    "ea_tile_white": (0.90, 0.89, 0.85, 0.0, 0.55),
    "ea_tile_beige": (0.80, 0.72, 0.58, 0.0, 0.6),
    "ea_kawara": (0.290, 0.306, 0.333, 0.0, 0.65),     # 0x4A4E55
    "ea_brick_kr": (0.60, 0.29, 0.21, 0.0, 0.9),
    "ea_vermilion": (0.84, 0.26, 0.12, 0.0, 0.6),
    "ea_hinoki": (0.80, 0.66, 0.47, 0.0, 0.85),
    "ea_plaster": (0.95, 0.94, 0.90, 0.0, 0.9),
    "ea_glass_blue": (0.30, 0.44, 0.56, 0.4, 0.15),
    "ea_glass_green": (0.30, 0.48, 0.46, 0.4, 0.15),
    "ea_siding": (0.74, 0.75, 0.72, 0.3, 0.6),
    "ea_board_red": (0.80, 0.16, 0.14, 0.0, 0.5),
    "ea_board_blue": (0.16, 0.34, 0.70, 0.0, 0.5),
    "ea_board_yellow": (0.95, 0.78, 0.15, 0.0, 0.5),
    "ea_board_green": (0.12, 0.55, 0.32, 0.0, 0.5),
    "ea_vinyl": (0.86, 0.90, 0.90, 0.0, 0.3),
    "ea_glazed_yellow": (0.86, 0.66, 0.20, 0.1, 0.4),
    "ea_dancheong": (0.22, 0.52, 0.44, 0.0, 0.6),
    "ea_tatami_green": (0.55, 0.62, 0.38, 0.0, 0.9),
})

EA = "east-asia"
ASSETS = []
GROWABLE = ("residential", "commercial", "office", "industrial", "agricultural")


def bld(id, name, description, type, storeys, zones=(), households=0, jobs=0, visitors=0, countries=(), available="1960",
        basement_levels=0, depth_m=None, icon=None, props_menu=False, footing=None, centred=False, transport=None):
    """Registers a model; fn(m) draws it, its front facing +Z, centred on the origin."""
    def wrap(fn):
        ASSETS.append(dict(
            id=id, name=name, description=description, type=type, zones=list(zones), storeys=storeys,
            households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
            depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5,
            footing=footing, centred=centred, icon=icon, props_menu=props_menu, countries=list(countries),
            available=available, transport=transport, recentre=False, build=fn))
        return fn
    return wrap


# =============================================================================
# Shared parts
# =============================================================================

def sills(ground, storey, count, sill=0.9):
    return [ground + i * storey + sill for i in range(count)]


def block(m, w, d, y0, y1, wall, levels, win="window", ww=1.4, wh=1.4, spacing=3.0, sides=("front", "back", "left", "right"), frame=None):
    """A box of walls with rows of windows on the sides named."""
    m.cbox(wall, 0, 0, w, d, y0, y1)
    for s in sides:
        m.windows(win, s, w / 2, d / 2, levels, ww, wh, spacing, frame=frame)


def parapet(m, w, d, top, mat="concrete_dark", h=0.6, cx=0.0, cz=0.0):
    m.cbox(mat, cx, cz, w + 0.2, d + 0.2, top, top + h)


def balconies(m, side, hw, hd, ys, a0, a1, depth=1.2, slab="concrete_light", rail="trim_white"):
    """A balcony slab and its solid front rail at each height, along a0..a1 of a face."""
    for y in ys:
        m.facade_box(slab, side, hw, hd, a0, a1, y - 0.15, y, depth)
        m.facade_box(rail, side, hw, hd, a0, a1, y, y + 1.05, depth, back=-(depth - 0.08))


def kawara(m, w, d, y, rise, over=0.6, hip=0.0, along="x", mat="ea_kawara"):
    """A tiled roof with eaves over a w x d box."""
    m.gable_roof(mat, -w / 2 - over, w / 2 + over, -d / 2 - over, d / 2 + over, y, rise, along=along, hip=hip)


def giwa_roof(m, x0, x1, z0, z1, y, rise, gable, along="x", ends=(True, True), mat="ea_kawara", wall="ea_plaster"):
    """A hip-and-gable roof over a rectangle, one pitch all round: a tiled skirt `gable` deep across each end, and above
    it a plastered gable under the ridge. ends: which ends (the lower coordinate's, the higher's) are finished; one that
    is not runs on square, into another roof."""
    half = ((z1 - z0) if along == "x" else (x1 - x0)) / 2
    a0, a1 = (x0, x1) if along == "x" else (z0, z1)
    c = (z0 + z1) / 2 if along == "x" else (x0 + x1) / 2
    knee = y + rise * gable / half      # where the skirt meets the gable
    inner = half - gable

    def at(a, yy, b):
        return (a, yy, c + b) if along == "x" else (c + b, yy, a)

    mid = at((a0 + a1) / 2, y + rise / 3, 0.0)
    m.face(mat, [at(a0, y, -half), at(a1, y, -half), at(a1, y, half), at(a0, y, half)], mid)     # the soffit
    g0, g1 = (a0 + gable if ends[0] else a0), (a1 - gable if ends[1] else a1)
    for s in (-1, 1):
        m.face(mat, [at(a0, y, s * half), at(a1, y, s * half), at(g1, knee, s * inner), at(g0, knee, s * inner)], mid)
        m.face(mat, [at(g0, knee, s * inner), at(g1, knee, s * inner), at(g1, y + rise, 0.0), at(g0, y + rise, 0.0)], mid)
    for end, a, g in ((ends[0], a0, g0), (ends[1], a1, g1)):
        if end:
            m.face(mat, [at(a, y, -half), at(a, y, half), at(g, knee, inner), at(g, knee, -inner)], mid)
            m.face(wall, [at(g, knee, -inner), at(g, knee, inner), at(g, y + rise, 0.0)], mid)


def signboard(m, side, hw, hd, a0, a1, y0, y1, mat="ea_board_red", proud=0.15):
    """A plain coloured shop sign (no lettering, no brand)."""
    m.facade_box(mat, side, hw, hd, a0, a1, y0, y1, proud)


def blade_signs(m, x, z, y0, n, mat_cycle=("ea_board_red", "ea_board_yellow", "ea_board_blue")):
    """A stack of vertical signs standing out from a corner, as on a busy street front."""
    for i in range(n):
        y = y0 + i * 2.4
        m.box(mat_cycle[i % len(mat_cycle)], x - 0.08, x + 0.08, y, y + 2.0, z, z + 0.8)


def water_tank(m, x, z, y):
    m.box("steel", x - 0.8, x + 0.8, y, y + 0.9, z - 0.8, z + 0.8)
    m.cbox("paint_silver", x, z, 1.6, 1.6, y + 0.9, y + 2.2)


def stair_head(m, x, z, y, w=3.0, d=3.0):
    m.cbox("concrete_light", x, z, w, d, y, y + 2.7)
    m.cbox("concrete_dark", x, z, w + 0.2, d + 0.2, y + 2.7, y + 2.9)


def ac_units(m, side, hw, hd, ys, xs):
    for y in ys:
        for x in xs:
            m.facade_box("paint_white", side, hw, hd, x - 0.4, x + 0.4, y, y + 0.6, 0.35)


def shopfront(m, side, hw, hd, a0, a1, h=2.8, mat="glass", awning=None):
    m.facade_box(mat, side, hw, hd, a0, a1, 0.1, h, 0.05)
    if awning:
        m.facade_box(awning, side, hw, hd, a0, a1, h + 0.1, h + 0.3, 1.2)


def curtain_tower(m, w, d, y0, n, st, glass="ea_glass_blue", frame="aluminium", cx=0.0, cz=0.0):
    """A curtain-walled shaft: a glass box with a floor band at every storey."""
    top = y0 + n * st
    m.cbox(glass, cx, cz, w, d, y0, top)
    for i in range(1, n):
        y = y0 + i * st
        m.cbox(frame, cx, cz, w + 0.08, d + 0.08, y - 0.25, y + 0.25)
    return top


def banded_tower(m, w, d, y0, n, st, wall, glass="window", cx=0.0, cz=0.0, bay=None):
    """A tower of flats: solid walls with a window band on each side at every storey."""
    top = y0 + n * st
    m.cbox(wall, cx, cz, w, d, y0, top)
    for i in range(n):
        y = y0 + i * st + 0.9
        m.cbox(glass, cx, cz, w + 0.06, d - 2.0, y, y + 1.4)
        m.cbox(glass, cx, cz, w - 2.0, d + 0.06, y, y + 1.4)
    return top


def cross_tower(m, arm, depth, y0, n, st, wall, glass="window"):
    """A cross-plan point tower: two banded slabs crossing at a lift core."""
    banded_tower(m, arm, depth, y0, n, st, wall, glass)
    return banded_tower(m, depth, arm, y0, n, st, wall, glass)


# =============================================================================
# Homes, low density
# =============================================================================

@bld("ea-house-jp", "Suburban family house",
     "A two-storey timber-framed family house in grey siding under a low hipped tile roof, with a car port and a balcony for the washing, as in the suburbs of Japan.",
     "residential", 2, ["residential"], households=1, countries=["JP"], available="1975")
def house_jp(m):
    w, d, st = 9.0, 8.0, 2.9
    hw, hd = w / 2, d / 2
    m.cbox("ea_siding", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("ea_tile_beige", 0, 0, w + 0.02, d + 0.02, 0.0, 0.5)
    kawara(m, w, d, 2 * st, 2.0, over=0.5, hip=2.0)
    m.windows("window", "front", hw, hd, [0.9, st + 0.9], 1.6, 1.2, 3.0, frame="trim_white")
    m.windows("window", "left", hw, hd, [st + 0.9], 1.0, 1.0, 3.0)
    m.windows("window", "right", hw, hd, [0.9, st + 0.9], 1.0, 1.0, 3.0)
    m.windows("window", "back", hw, hd, [0.9, st + 0.9], 1.2, 1.2, 3.0)
    m.facade_box("door", "front", hw, hd, 2.6, 3.6, 0.0, 2.2, 0.08)
    balconies(m, "front", hw, hd, [st + 0.1], -4.0, 0.5, depth=0.9, slab="aluminium", rail="aluminium")
    m.box("aluminium", -4.3, -1.3, 2.4, 2.5, hd + 0.2, hd + 4.8)    # the car port's roof
    for x in (-4.2, -1.4):
        m.box("aluminium", x - 0.05, x + 0.05, 0.0, 2.4, hd + 4.6, hd + 4.7)


@bld("ea-narrow-house", "Narrow three-storey house",
     "A three-storey house on a plot five metres wide, a garage under the living room and a roof terrace, as built on the small lots of Tokyo and Osaka.",
     "residential", 3, ["residential"], households=1, countries=["JP"], available="1990")
def narrow_house(m):
    w, d, st = 5.4, 9.5, 2.8
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_plaster", 0, 0, w, d, 0.0, top)
    m.facade_box("paint_grey", "front", hw, hd, -2.4, 0.4, 0.0, 2.3, 0.04)     # the garage door
    m.facade_box("door", "front", hw, hd, 1.0, 2.0, 0.0, 2.2, 0.08)
    m.windows("window", "front", hw, hd, [st + 0.6, 2 * st + 0.9], 3.6, 1.5, 4.0, margin=0.5, frame="paint_black")
    m.windows("window", "back", hw, hd, sills(0, st, 3), 1.2, 1.2, 3.0)
    m.windows("window", "right", hw, hd, [st + 1.6, 2 * st + 1.6], 0.6, 0.5, 3.0)
    m.cbox("paint_black", 0, 0, w + 0.1, d + 0.1, top, top + 0.15)
    m.box("ea_plaster", -hw, hw, top, top + 1.1, hd - 3.5, hd - 3.3)      # the terrace's parapet
    m.box("paint_black", -hw + 0.3, hw - 0.3, top + 1.0, top + 1.1, hd - 0.1, hd)
    m.cbox("ea_plaster", 0, -2.0, w, 5.5, top, top + 0.9)


@bld("ea-hanok", "Hanok",
     "A single-storey courtyard house of timber posts and white plaster under curving grey giwa tile, its wings in an L round a yard behind a tiled wall, as in Korea's old quarters.",
     "residential", 1, ["residential"], households=1, countries=["KR"], available="1900")
def hanok(m):
    m.box("stone_masonry", -7.0, 7.0, 0.0, 0.5, -6.0, -1.0)        # the stone plinths
    m.box("stone_masonry", -7.0, -2.0, 0.0, 0.5, -1.0, 5.0)
    m.box("ea_plaster", -6.7, 6.7, 0.5, 3.2, -5.7, -1.3)
    m.box("ea_plaster", -6.7, -2.3, 0.5, 3.2, -1.3, 4.7)
    for x in (-5.5, -3.0, -0.5, 2.0, 4.5):
        m.box("timber_dark", x - 0.12, x + 0.12, 0.5, 3.2, -1.36, -1.24)
        m.box("ea_hinoki", x + 0.3, x + 1.9, 0.9, 2.8, -1.32, -1.26)    # paper-screened doors
    for z in (0.5, 3.0):
        m.box("timber_dark", -2.36, -2.24, 0.5, 3.2, z - 0.12, z + 0.12)
    giwa_roof(m, -7.8, 7.8, -6.8, -0.2, 3.2, 2.0, 1.1)
    giwa_roof(m, -7.8, -1.2, -3.5, 5.8, 3.2, 2.0, 1.1, along="z", ends=(False, True))      # the wing's, run into the main roof
    m.box("ea_plaster", 6.5, 7.0, 0.0, 1.8, -1.0, 6.0)              # the yard wall, tiled on top
    m.box("ea_plaster", -2.0, 7.0, 0.0, 1.8, 5.5, 6.0)
    m.box("ea_kawara", -2.1, 7.1, 1.8, 2.1, 5.4, 6.1)
    m.box("ea_kawara", 6.4, 7.1, 1.8, 2.1, -1.0, 6.1)
    m.box("timber_dark", 2.0, 3.6, 0.0, 2.4, 5.45, 6.05)            # the gate


@bld("ea-village-house", "Village house",
     "A three-storey self-built village house in white tile with a flat roof terrace, balconies on the front and a roller shutter on the ground floor for the van and the harvest, as along China's country roads.",
     "residential", 3, ["residential"], households=2, countries=["CN"], available="1985")
def village_house(m):
    w, d, st = 10.0, 11.0, 3.0
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    m.facade_box("paint_grey", "front", hw, hd, -4.2, 0.6, 0.0, 2.6, 0.04)    # the roller shutter
    m.facade_box("door", "front", hw, hd, 1.6, 3.4, 0.0, 2.3, 0.08)
    for y in (st, 2 * st):
        balconies(m, "front", hw, hd, [y], -4.8, 4.8, depth=1.1, slab="ea_tile_white", rail="ea_tile_white")
        m.facade_box("window", "front", hw, hd, -3.8, 3.8, y + 0.5, y + 2.4, 0.04)
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, sills(0, st, 3)[1:], 1.4, 1.3, 3.2)
    m.cbox("ea_tile_white", 0, 0, w + 0.1, d + 0.1, top, top + 0.6)
    m.cbox("ea_vermilion", 0, hd - 0.3, w + 0.12, 0.3, 2.7, 3.0)        # a red tile band over the shop


@bld("ea-apaato", "Two-storey wooden flats",
     "Six small flats in a two-storey timber block clad in metal siding, an open steel stair and walkway along the front, as rented beside the railway lines of Japanese towns.",
     "residential", 2, ["residential"], households=6, countries=["JP"], available="1965")
def apaato(m):
    w, d, st = 13.0, 7.5, 2.7
    hw, hd = w / 2, d / 2
    m.cbox("ea_siding", 0, 0, w, d, 0.0, 2 * st)
    m.gable_roof("ea_kawara", -hw - 0.3, hw + 0.3, -hd - 0.4, hd + 0.4, 2 * st, 1.4, along="x")
    for i in range(3):
        x = -hw + 2.2 + i * 4.3
        for y in (0.0, st):
            m.facade_box("door", "front", hw, hd, x - 0.4, x + 0.4, y, y + 2.0, 0.06)
            m.facade_box("window", "front", hw, hd, x + 0.7, x + 2.0, y + 1.0, y + 1.9, 0.05)
    m.windows("window", "back", hw, hd, [0.9, st + 0.9], 1.6, 1.1, 4.3)
    out = hw + 1.05
    m.box("paint_grey", -hw, out, st - 0.15, st, hd, hd + 1.2)            # the upper walkway, on to the stair's head
    m.box("paint_grey", -hw, out, st + 0.9, st + 1.0, hd + 1.15, hd + 1.2)
    for i in range(7):
        x = -hw + i * (out - 0.06 + hw) / 6
        m.box("paint_grey", x, x + 0.06, 0.0, st + 0.9, hd + 1.14, hd + 1.2)
    m.box("paint_grey", out - 0.05, out, st + 0.9, st + 1.0, hd, hd + 1.2)
    steps, foot = 13, hd - 3.25                                            # the open stair up the end wall
    for i in range(1, steps):
        z = foot + 0.25 * i
        m.box("paint_grey", hw + 0.19, out - 0.04, st * i / steps - 0.04, st * i / steps, z, z + 0.27)
    for x in (hw + 0.19, out - 0.08):
        m.beam("paint_grey", (x, 0.05, foot + 0.12), (x, st - 0.1, hd), 0.12)
    m.beam("paint_grey", (out - 0.03, 0.95, foot + 0.2), (out - 0.03, st + 0.95, hd + 0.02), 0.06)      # its handrail
    for i in (1, 7):
        z = foot + 0.25 * i
        m.box("paint_grey", out - 0.05, out - 0.01, st * i / steps, st * i / steps + 0.92, z, z + 0.04)
    m.windows("window", "left", hw, hd, [0.9, st + 0.9], 1.0, 0.9, 3.0)


# =============================================================================
# Homes, medium density
# =============================================================================

@bld("ea-walkup", "Brick walk-up flats",
     "Five storeys of flats around a stair in white tile over grey render, with caged balconies and air conditioners outside, the block of every Chinese city's 1980s and 1990s estates.",
     "residential", 5, ["residential"], households=10, countries=["CN"], available="1980")
def walkup(m):
    w, d, st, n = 15.0, 11.0, 2.9, 5
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    m.cbox("render_grey", 0, 0, w + 0.02, d + 0.02, 0.0, 1.0)
    for y in sills(0, st, n)[1:]:
        for a0 in (-6.8, 1.8):
            m.facade_box("window", "front", hw, hd, a0, a0 + 5.0, y - 0.1, y + 1.5, 0.05)
            m.facade_box("steel", "front", hw, hd, a0 - 0.1, a0 + 5.1, y - 0.6, y + 2.0, 0.8, back=-0.7)   # the balcony cage
    m.windows("window", "front", hw, hd, sills(0, st, 1), 1.4, 1.3, 3.2)
    m.facade_box("door", "front", hw, hd, -0.8, 0.8, 0.0, 2.3, 0.08)
    m.windows("window", "front", hw, hd, sills(0, st, n)[1:], 0.8, 1.0, 20.0, margin=0.0, frame=None)   # the stair window
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.4, 1.3, 3.2)
    ac_units(m, "back", hw, hd, [y + 1.6 for y in sills(0, st, n)], (-5.0, 0.0, 5.0))
    m.windows("window", "left", hw, hd, sills(0, st, n), 1.0, 1.2, 4.0)
    m.windows("window", "right", hw, hd, sills(0, st, n), 1.0, 1.2, 4.0)
    parapet(m, w, d, top, "ea_tile_white", 0.8)
    water_tank(m, 4.0, -2.0, top)


@bld("ea-danchi-mid", "Danchi flats",
     "Four storeys of public housing flats in pale grey concrete, two stairs and balconies all along the south front, a wing of the danchi estates of post-war Japan.",
     "residential", 4, ["residential"], households=8, countries=["JP"], available="1960")
def danchi_mid(m):
    w, d, st, n = 16.0, 10.0, 2.7, 4
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    for y in sills(0, st, n):
        m.facade_box("window", "front", hw, hd, -7.4, 7.4, y - 0.2, y + 1.6, 0.04)
    balconies(m, "front", hw, hd, [i * st + 0.2 for i in range(n)], -7.8, 7.8, depth=1.1, slab="concrete_light", rail="concrete")
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.2, 1.0, 2.6)
    for x in (-4.0, 4.0):
        m.facade_box("concrete", "back", hw, hd, x - 1.3, x + 1.3, 0.0, top, 0.3)    # the stairs
        m.facade_box("door", "back", hw, hd, x - 0.6, x + 0.6, 0.0, 2.2, 0.34)
    m.cbox("concrete", 0, 0, w + 0.2, d + 0.2, top, top + 0.4)
    m.box("paint_grey", -1.0, 1.0, top, top + 1.4, -2.0, 0.0)


@bld("ea-mansion-small", "Small mansion block",
     "Four storeys of owner-occupied flats in beige tile with deep balconies and an entrance hall of glass, the small 'mansion' block of a Japanese suburb.",
     "residential", 4, ["residential"], households=8, countries=["JP"], available="1985", basement_levels=0)
def mansion_small(m):
    w, d, st, n = 12.0, 13.0, 3.0, 4
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_tile_beige", 0, 0, w, d, 0.0, top)
    m.facade_box("glass", "front", hw, hd, -1.5, 1.5, 0.0, 2.6, 0.05)
    for y in sills(0, st, n):
        m.facade_box("window", "front", hw, hd, -5.5, -2.0, y - 0.3, y + 1.7, 0.04)
        m.facade_box("window", "front", hw, hd, 2.0, 5.5, y - 0.3, y + 1.7, 0.04)
    balconies(m, "front", hw, hd, [i * st + 0.25 for i in range(1, n)], -5.9, 5.9, depth=1.6, slab="ea_tile_white", rail="glass")
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, sills(0, st, n), 1.2, 1.2, 3.2)
    parapet(m, w, d, top, "ea_tile_beige", 0.9)


@bld("ea-villa-kr", "Villa flats",
     "Four storeys of flats in red brick over a ground floor of parking on pillars, the 'villa' block that fills the side streets of Seoul.",
     "residential", 4, ["residential"], households=6, countries=["KR"], available="1990")
def villa_kr(m):
    w, d, st = 13.0, 12.0, 2.8
    hw, hd = w / 2, d / 2
    top = 4 * st
    for x in (-hw + 0.3, 0.0, hw - 0.3):
        for z in (-hd + 0.3, hd - 0.3):
            m.cbox("concrete", x, z, 0.5, 0.5, 0.0, st)               # the pilotis over the parking
    m.cbox("concrete_dark", 0, -hd + 2.5, w, 5.0, 0.0, st)             # the stair and entrance at the back
    m.cbox("ea_brick_kr", 0, 0, w, d, st, top)
    for s in ("front", "back", "left", "right"):
        m.windows("window", s, hw, hd, sills(st, st, 3), 1.4, 1.2, 3.0, frame="trim_white")
    m.gable_roof("ea_kawara", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, top, 1.4, along="x", hip=0.0)   # the tiled mansard band
    m.cbox("ea_brick_kr", 0, 0, w - 1.0, d - 3.0, top, top + 1.2)


# =============================================================================
# Homes, high density
# =============================================================================

@bld("ea-danchi-tall", "Tall danchi slab",
     "Eleven storeys of public housing in one long slab, open access galleries on the north side and balconies on the south, the high-rise danchi of the 1970s.",
     "residential", 11, ["residential"], households=66, countries=["JP"], available="1970", basement_levels=1)
def danchi_tall(m):
    w, d, st, n = 36.0, 11.0, 2.8, 11
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    for y in sills(0, st, n):
        m.facade_box("window", "front", hw, hd, -hw + 0.5, hw - 0.5, y - 0.3, y + 1.6, 0.04)
    balconies(m, "front", hw, hd, [i * st + 0.2 for i in range(1, n)], -hw + 0.3, hw - 0.3, depth=1.2, slab="concrete_light", rail="concrete")
    for i in range(1, n):
        y = i * st
        m.facade_box("concrete", "back", hw, hd, -hw, hw, y - 0.15, y, 1.4)        # the access galleries
        m.facade_box("concrete_light", "back", hw, hd, -hw, hw, y, y + 1.1, 1.4, back=-1.3)
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.0, 0.9, 3.0)
    m.cbox("concrete", -hw + 2.0, -hd - 1.8, 3.6, 3.6, 0.0, top + 2.5)        # the lift tower
    m.cbox("concrete", 0, 0, w + 0.2, d + 0.2, top, top + 0.5)


@bld("ea-apt-slab-kr", "Apartment slab",
     "Fifteen storeys of flats in one slab, its number painted on the end wall and glazed balconies all along the front, the 'apateu' of Korea's great estates.",
     "residential", 15, ["residential"], households=60, countries=["KR"], available="1980", basement_levels=1)
def apt_slab_kr(m):
    w, d, st, n = 30.0, 12.0, 2.8, 15
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_plaster", 0, 0, w, d, 0.0, top)
    for i in range(n):
        y = i * st
        m.facade_box("glass", "front", hw, hd, -hw + 0.4, hw - 0.4, y + 0.9, y + 2.5, 1.4)    # glazed-in balconies
        m.facade_box("ea_plaster", "front", hw, hd, -hw + 0.3, hw - 0.3, y, y + 0.9, 1.5)
    m.windows("window", "back", hw, hd, sills(0, st, n), 1.2, 1.0, 3.0)
    m.facade_box("ea_dancheong", "left", hw, hd, -2.5, 2.5, top - 8.0, top - 2.0, 0.05)   # a painted band where the block's number goes
    m.facade_box("ea_dancheong", "right", hw, hd, -2.5, 2.5, top - 8.0, top - 2.0, 0.05)
    for x in (-7.5, 7.5):
        m.cbox("concrete_light", x, -hd - 1.0, 3.0, 2.0, 0.0, top + 2.6)     # the lift and stair cores
    m.cbox("ea_kawara", 0, 0, w + 0.4, d + 0.4, top, top + 1.0)


@bld("ea-butterfly-block", "Twin-wing flats",
     "Sixteen storeys of flats in two wings either side of a lift core, beige tile and bay windows, the high-rise estate block of Chinese new towns.",
     "residential", 16, ["residential"], households=64, countries=["CN"], available="2000", basement_levels=2)
def butterfly_block(m):
    st, n = 2.9, 16
    top = n * st
    for x in (-7.5, 7.5):
        banded_tower(m, 12.0, 14.0, 0.0, n, st, "ea_tile_beige", cx=x)
        m.cbox("ea_tile_white", x, 0, 12.2, 14.2, top, top + 1.0)
    m.cbox("concrete_light", 0, -1.5, 3.2, 8.0, 0.0, top + 3.0)               # the core
    m.cbox("ea_tile_white", 0, 0, 27.2, 14.2, 0.0, 3.0)


# =============================================================================
# Homes, high-rise (residential_tower)
# =============================================================================

@bld("ea-podium-towers", "Podium tower of flats",
     "Thirty-six storeys of small flats in a cross-plan tower over a four-storey podium of shops, car park and a garden deck, the tower of a Hong Kong new town.",
     "residential", 40, ["residential"], households=240, jobs=60, countries=["HK", "MO", "CN"], available="1985", basement_levels=2)
def podium_towers(m):
    st, n = 2.9, 36
    m.cbox("concrete_light", 0, 0, 30.0, 28.0, 0.0, 14.0)
    m.cbox("glass", 0, 0, 30.06, 28.06, 0.5, 4.5)
    m.cbox("ea_dancheong", 0, 0, 30.4, 28.4, 14.0, 14.6)               # the podium garden
    top = cross_tower(m, 26.0, 11.0, 14.6, n, st, "ea_tile_beige")
    m.cbox("concrete_light", 0, 0, 10.0, 10.0, top, top + 4.0)


@bld("ea-tower-kr", "Tower of flats",
     "Thirty-five storeys of flats in a tower with glass corners and a lit crown, the newest blocks of Korea's cities.",
     "residential", 35, ["residential"], households=140, countries=["KR"], available="2000", basement_levels=3)
def tower_kr(m):
    st, n = 2.9, 35
    top = banded_tower(m, 24.0, 22.0, 0.0, n, st, "ea_plaster", glass="glass")
    m.cbox("glass", 0, 0, 24.06, 4.0, 0.0, top)
    m.cbox("ea_plaster", 0, 0, 20.0, 18.0, top, top + 5.0)
    m.cbox("light_warm", 0, 0, 20.06, 18.06, top + 4.0, top + 4.4)


@bld("ea-tower-cn", "Estate tower",
     "Thirty-three storeys of flats in a slender point block, beige tile and bay windows, built by the dozen in Chinese estates.",
     "residential", 33, ["residential"], households=132, countries=["CN"], available="2005", basement_levels=2)
def tower_cn(m):
    st, n = 2.95, 33
    top = cross_tower(m, 26.0, 14.0, 0.0, n, st, "ea_tile_beige")
    m.cbox("ea_tile_white", 0, 0, 12.0, 12.0, top, top + 6.0)
    m.pyramid_roof("ea_kawara", -6.5, 6.5, -6.5, 6.5, top + 6.0, 2.5)


# =============================================================================
# Shops and offices
# =============================================================================

@bld("ea-konbini", "Corner convenience store",
     "A single-storey convenience store open day and night, glass all along the front under a plain coloured band, its forecourt for a few cars and bicycles.",
     "commercial", 1, ["commercial"], jobs=8, visitors=60, available="1975")
def konbini(m):
    w, d, h = 20.0, 13.0, 4.5
    hw, hd = w / 2, d / 2
    m.cbox("ea_plaster", 0, 0, w, d, 0.0, h)
    shopfront(m, "front", hw, hd, -9.5, 9.5, 3.0)
    m.facade_box("paint_teal", "front", hw, hd, -hw, hw, 3.2, 4.1, 0.1, back=0.0)    # one plain band: no chain's stripes
    m.facade_box("glass", "left", hw, hd, 1.0, 6.0, 0.1, 2.8, 0.05)
    parapet(m, w, d, h, "ea_plaster", 0.3)
    m.box("steel", hw - 1.0, hw - 0.6, 0.0, 6.0, hd + 1.0, hd + 1.4)       # the pole sign, blank
    m.box("paint_teal", hw - 1.6, hw, 5.0, 7.0, hd + 0.9, hd + 1.5)


@bld("ea-roadside-restaurant", "Roadside restaurant",
     "A family restaurant beside a main road: one storey, a wide window, a pitched tile roof and a car park, its sign on a pole.",
     "commercial", 1, ["commercial"], jobs=20, visitors=120, available="1980")
def roadside_restaurant(m):
    w, d, h = 22.0, 16.0, 4.0
    hw, hd = w / 2, d / 2
    m.cbox("ea_tile_beige", 0, 0, w, d, 0.0, h)
    shopfront(m, "front", hw, hd, -10.0, 6.0, 3.0)
    m.facade_box("door", "front", hw, hd, 7.0, 9.0, 0.0, 2.4, 0.1)
    m.windows("window", "left", hw, hd, [0.9], 2.0, 1.8, 3.0)
    kawara(m, w, d, h, 2.4, over=0.8, hip=2.4, mat="roof_red")
    m.box("steel", -hw - 2.0, -hw - 1.6, 0.0, 8.0, hd, hd + 0.4)
    m.box("ea_board_yellow", -hw - 3.0, -hw - 0.6, 6.5, 8.5, hd - 0.1, hd + 0.5)


@bld("ea-amusement-hall", "Amusement hall",
     "A two-storey games and pachinko hall of blank walls behind a glittering front of coloured panels and lights, with parking on the roof.",
     "commercial", 2, ["commercial"], jobs=40, visitors=400, countries=["JP"], available="1980")
def amusement_hall(m):
    w, d, st = 30.0, 26.0, 5.0
    hw, hd = w / 2, d / 2
    top = 2 * st
    m.cbox("ea_siding", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -6.0, 6.0, 3.0)
    for i, mat in enumerate(("ea_board_red", "ea_board_yellow", "ea_board_blue", "ea_board_red", "ea_board_yellow")):
        x = -hw + i * 6.0
        m.facade_box(mat, "front", hw, hd, x, x + 6.0, 3.4, top + 1.5, 0.3, back=0.0)      # back=0: its ends must not share the side walls' plane
    m.facade_box("light_warm", "front", hw, hd, -hw, hw, 3.1, 3.4, 0.4, back=0.0)
    m.cbox("concrete_dark", 0, 0, w + 0.2, d + 0.2, top, top + 1.2)
    m.cbox("light_warm", 0, 0, w + 0.24, d + 0.24, top + 1.2, top + 1.4)


@bld("ea-petrol-station", "Petrol station",
     "A petrol station with its pumps hanging from a wide white canopy, a small shop and a car wash, as along the main roads of Japan and Taiwan.",
     "commercial", 1, ["commercial"], jobs=8, visitors=50, countries=["JP", "TW"], available="1970")
def petrol_station(m):
    w, d = 24.0, 20.0
    hw, hd = w / 2, d / 2
    m.box("ea_plaster", -hw, -hw + 9.0, 0.0, 4.0, -hd, -hd + 8.0)         # the shop
    m.box("glass", -hw + 0.5, -hw + 8.5, 0.2, 3.0, -hd + 7.98, -hd + 8.04)
    m.box("ea_siding", hw - 6.0, hw, 0.0, 4.5, -hd, -hd + 9.0)            # the car wash
    m.box("paint_black", hw - 5.0, hw - 1.0, 0.0, 3.8, -hd + 8.98, -hd + 9.04)
    for x in (-6.0, 0.0, 6.0):
        m.cbox("concrete_light", x, 3.0, 2.5, 1.2, 0.0, 0.3)
        m.cbox("paint_white", x, 3.0, 0.6, 0.6, 5.0, 6.0)                 # the pumps hang from the canopy
        m.cbox("steel", x, 3.0, 0.35, 0.35, 0.0, 6.2)
    m.cbox("paint_white", 0, 3.0, w, 14.0, 6.2, 7.2)
    m.cbox("ea_board_red", 0, 3.0, w + 0.06, 14.06, 6.6, 6.9)


@bld("ea-zakkyo", "Multi-tenant shop building",
     "Five narrow storeys of bars, clinics, cram schools and small shops one above another, a lift and a stair, signs stacked up the corner of the front.",
     "commercial", 5, ["commercial"], jobs=40, visitors=150, countries=["JP", "KR", "TW"], available="1970")
def zakkyo(m):
    w, d, st, n = 10.0, 16.0, 3.6, 5
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_tile_beige", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -4.5, 2.0, 3.0)
    m.facade_box("door", "front", hw, hd, 2.6, 4.2, 0.0, 2.4, 0.08)
    for i in range(1, n):
        y = i * st
        m.facade_box("window", "front", hw, hd, -4.3, 3.0, y + 0.6, y + 2.8, 0.05)
        signboard(m, "front", hw, hd, -4.3, 3.0, y + 0.0, y + 0.5, ("ea_board_red", "ea_board_blue", "ea_board_yellow", "ea_board_green")[i % 4])
    blade_signs(m, hw - 0.6, hd, 3.4, n - 1)
    m.windows("window", "left", hw, hd, sills(0, st, n)[1:], 1.0, 1.4, 4.0)
    parapet(m, w, d, top, "ea_tile_beige", 0.6)
    m.cbox("concrete_light", 1.5, -4.0, 3.0, 3.0, top, top + 2.6)


@bld("ea-department-store", "Department store",
     "Four tall storeys of a department store, windowless above a glazed ground floor, its bands of panels lit at night and a rooftop garden.",
     "commercial", 4, ["commercial"], jobs=300, visitors=2500, available="1960", basement_levels=2)
def department_store(m):
    w, d, st, n = 32.0, 28.0, 4.6, 4
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    m.cbox("glass", 0, 0, w + 0.06, d + 0.06, 0.4, 4.0)
    for y in (top * 0.45, top * 0.75):
        m.cbox("light_warm", 0, 0, w + 0.1, d + 0.1, y, y + 0.3)
    m.facade_box("ea_board_blue", "front", hw, hd, -3.0, 3.0, 5.5, top - 1.0, 0.2)
    parapet(m, w, d, top, "ea_tile_white", 1.0)
    m.cbox("grass", -6.0, 0, 14.0, 20.0, top, top + 0.3)
    m.cbox("concrete_light", 8.0, 4.0, 8.0, 8.0, top, top + 4.0)


@bld("ea-covered-market", "Covered market hall",
     "A market hall under a long steel roof, open at the ends, its stalls of fish, vegetables and cooked food in rows.",
     "commercial", 1, ["commercial"], jobs=50, visitors=600, available="1950")
def covered_market(m):
    w, d, h = 30.0, 24.0, 6.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 0.2)
    for x in (-hw + 0.3, -hw / 2, 0.0, hw / 2, hw - 0.3):
        for z in (-hd + 0.3, hd - 0.3):
            m.cbox("steel", x, z, 0.4, 0.4, 0.0, h)
    m.gable_roof("zinc", -hw - 0.5, hw + 0.5, -hd - 0.8, hd + 0.8, h, 2.5, along="x")
    m.box("ea_siding", -hw, hw, 2.6, h, -hd, -hd + 0.2)
    m.box("ea_siding", -hw, hw, 2.6, h, hd - 0.2, hd)
    for z in (-6.0, 0.0, 6.0):
        for x in (-10.0, -3.5, 3.0, 9.5):
            m.cbox("timber", x, z, 5.0, 2.0, 0.0, 0.9)
            m.cbox(("awning_red", "awning_blue", "awning_green")[int(abs(z)) % 3], x, z, 5.2, 2.4, 2.2, 2.3)


@bld("ea-office-small", "Small office building",
     "Five storeys of offices in grey tile with ribbon windows and a lift, a small firm's own building on a side street.",
     "office", 5, ["commercial"], jobs=90, available="1970", basement_levels=1)
def office_small(m):
    w, d, st, n = 16.0, 14.0, 3.6, 5
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("render_grey", 0, 0, w, d, 0.0, top)
    for i in range(n):
        y = i * st + 0.9
        m.cbox("window", 0, 0, w + 0.06, d - 1.4, y, y + 1.8)
        m.cbox("window", 0, 0, w - 1.4, d + 0.06, y, y + 1.8)
    m.facade_box("glass", "front", hw, hd, -2.0, 2.0, 0.0, 2.8, 0.1)
    parapet(m, w, d, top, "render_grey", 0.8)
    m.cbox("concrete_light", -4.0, -3.0, 3.5, 3.5, top, top + 2.8)


@bld("ea-office-mid", "Office block",
     "Six storeys of offices behind a blue-green curtain wall, a lobby of stone and glass, the office block of every East Asian business street.",
     "office", 6, ["commercial"], jobs=520, available="1985", basement_levels=2)
def office_mid(m):
    w, d, st, n = 30.0, 20.0, 3.6, 6
    hw, hd = w / 2, d / 2
    top = curtain_tower(m, w, d, 0.0, n, st, "ea_glass_green")
    m.facade_box("stone_masonry", "front", hw, hd, -hw, hw, 0.0, 4.0, 0.3, back=0.0)
    m.facade_box("glass", "front", hw, hd, -6.0, 6.0, 0.0, 3.6, 0.35)
    parapet(m, w, d, top, "aluminium", 0.8)
    m.cbox("concrete_light", 0, -3.0, 8.0, 6.0, top, top + 1.8)


@bld("ea-business-hotel", "Business hotel",
     "A slim hotel of six storeys of small rooms for travellers on business, a lobby and a restaurant on the ground floor, beside a station.",
     "commercial", 6, ["commercial"], jobs=35, visitors=180, countries=["JP", "KR", "CN", "TW"], available="1985", basement_levels=1)
def business_hotel(m):
    w, d, st, n = 13.0, 18.0, 3.1, 6
    hw, hd = w / 2, d / 2
    top = 3.8 + (n - 1) * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -6.0, 6.0, 3.2)
    for s in ("left", "right"):
        m.windows("window", s, hw, hd, sills(3.8, st, n - 1), 1.2, 1.3, 2.6)
    m.windows("window", "front", hw, hd, sills(3.8, st, n - 1), 1.2, 1.3, 2.6)
    m.facade_box("ea_board_blue", "front", hw, hd, hw - 1.6, hw - 0.4, 4.5, top - 1.0, 0.4)
    parapet(m, w, d, top, "ea_tile_white", 0.6)
    m.cbox("concrete_light", 0, -5.0, 5.0, 4.0, top, top + 2.8)


# =============================================================================
# Towers (business_district)
# =============================================================================

@bld("ea-office-tower", "Office tower",
     "Forty-five storeys of offices in a glass shaft that steps back as it rises to a spire, a skyline marker of Shanghai, Seoul, Taipei or Hong Kong.",
     "office", 45, ["commercial"], jobs=7000, countries=["CN", "KR", "TW", "HK", "JP"], available="1995", basement_levels=4)
def office_tower(m):
    st = 4.0
    m.cbox("stone_masonry", 0, 0, 38.0, 38.0, 0.0, 8.0)
    m.cbox("glass", 0, 0, 38.06, 38.06, 0.5, 6.5)
    y = curtain_tower(m, 36.0, 36.0, 8.0, 18, st)
    y = curtain_tower(m, 32.0, 32.0, y, 14, st)
    y = curtain_tower(m, 28.0, 28.0, y, 12, st)
    m.cbox("aluminium", 0, 0, 24.0, 24.0, y, y + 6.0)
    m.frustum("steel", 0, 0, 1.2, 0.2, y + 6.0, y + 30.0, seg=8)


@bld("ea-mall-tower", "Mall and office tower",
     "A tower of offices and a hotel rising twenty-six storeys from a six-storey shopping mall, glass bands and a crown lit at night.",
     "office", 32, ["commercial"], jobs=5200, visitors=8000, countries=["CN", "HK", "MO", "TW", "KR"], available="2005", basement_levels=4)
def mall_tower(m):
    m.cbox("ea_tile_white", 0, 0, 46.0, 40.0, 0.0, 30.0)
    for y in (4.0, 12.0, 20.0):
        m.cbox("glass", 0, 0, 46.06, 40.06, y, y + 4.0)
    m.facade_box("ea_board_red", "front", 23.0, 20.0, -8.0, 8.0, 22.0, 28.0, 0.3)
    top = curtain_tower(m, 28.0, 24.0, 30.0, 26, 4.0, "ea_glass_blue", cx=6.0, cz=-4.0)
    m.cbox("light_warm", 6.0, -4.0, 28.1, 24.1, top - 3.0, top - 2.0)
    m.cbox("aluminium", 6.0, -4.0, 20.0, 16.0, top, top + 8.0)


# =============================================================================
# Mixed use
# =============================================================================

@bld("ea-qilou", "Arcade shophouse",
     "A four-storey shophouse whose upper floors reach over the pavement on pillars, a covered arcade before the shop, as along the old streets of Taiwan, Guangzhou and Macau.",
     "residential", 4, ["mixed"], households=3, jobs=4, countries=["TW", "CN", "MO"], available="1920")
def qilou(m):
    w, d, st = 6.0, 16.0, 3.4
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.box("render_ochre", -hw, hw, 0.0, top, -hd, hd - 3.0)
    m.box("render_ochre", -hw, hw, st, top, hd - 3.0, hd)              # the floors over the arcade
    for x in (-hw + 0.3, hw - 0.3):
        m.box("render_cream", x - 0.3, x + 0.3, 0.0, st, hd - 0.6, hd)
    m.box("glass", -hw + 0.6, hw - 0.6, 0.2, 2.8, hd - 3.04, hd - 2.98)
    signboard(m, "front", hw, hd, -2.4, 2.4, st + 0.1, st + 0.8, "ea_board_red")
    m.windows("window", "front", hw, hd, sills(st, st, 3), 1.0, 1.8, 1.8, margin=0.6, frame="trim_white")
    m.box("render_cream", -hw, hw, top, top + 1.4, hd - 0.3, hd)       # the decorated parapet
    m.box("render_cream", -1.0, 1.0, top + 1.4, top + 2.2, hd - 0.3, hd)
    m.box("render_ochre", -hw, hw, top, top + 1.0, -hd, hd - 0.3)


@bld("ea-shop-house-jp", "Shop with a home above",
     "A three-storey house with a family shop on the ground floor behind a roller shutter and an awning, the home above, as in any Japanese shopping street.",
     "residential", 3, ["mixed"], households=1, jobs=3, countries=["JP"], available="1960")
def shop_house_jp(m):
    w, d, st = 7.0, 12.0, 2.9
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_siding", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -3.2, 3.2, 2.6, awning="awning_blue")
    signboard(m, "front", hw, hd, -3.4, 3.4, 3.1, 3.7, "ea_board_yellow")
    m.windows("window", "front", hw, hd, [st + 1.0, 2 * st + 0.9], 2.0, 1.2, 3.0, frame="aluminium")
    m.windows("window", "back", hw, hd, sills(0, st, 3), 1.2, 1.1, 3.0)
    kawara(m, w, d, top, 1.2, over=0.3, along="z")


@bld("ea-sangga", "Shops under flats",
     "Five storeys in red brick and render: shops and a café on the ground floor, a clinic and an academy over them and flats at the top, the 'sangga' of a Korean high street.",
     "residential", 5, ["mixed"], households=6, jobs=30, countries=["KR"], available="1985", basement_levels=1)
def sangga(m):
    w, d, st, n = 14.0, 16.0, 3.3, 5
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("ea_brick_kr", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -6.5, 6.5, 2.9)
    for i in (1, 2):
        y = i * st
        m.facade_box("window", "front", hw, hd, -6.3, 6.3, y + 0.6, y + 2.6, 0.05)
        signboard(m, "front", hw, hd, -6.3, 6.3, y + 0.0, y + 0.55, ("ea_board_blue", "ea_board_green")[i - 1])
    m.windows("window", "front", hw, hd, sills(0, st, n)[3:], 1.4, 1.3, 3.0, frame="trim_white")
    blade_signs(m, -hw + 0.6, hd, 3.3, 3, ("ea_board_red", "ea_board_yellow"))
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, sills(0, st, n)[1:], 1.2, 1.2, 3.2)
    parapet(m, w, d, top, "render_grey", 0.8)


@bld("ea-shops-under-flats", "Street block of shops and flats",
     "Seven storeys of flats in white tile over a ground floor of small shops behind roller shutters, the street front of a Chinese city's newer districts.",
     "residential", 7, ["mixed"], households=24, jobs=20, countries=["CN"], available="1990", basement_levels=1)
def shops_under_flats(m):
    w, d, st, n = 19.4, 13.0, 3.0, 7
    hw, hd = w / 2, d / 2
    top = 4.2 + (n - 1) * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    for i in range(5):
        x = -hw + 0.3 + i * 3.8
        mat = ("paint_grey", "glass", "paint_grey", "glass", "glass")[i]
        m.facade_box(mat, "front", hw, hd, x, x + 3.5, 0.1, 3.2, 0.05)
        signboard(m, "front", hw, hd, x, x + 3.5, 3.3, 4.0, ("ea_board_red", "ea_board_blue", "ea_board_yellow", "ea_board_green", "ea_board_red")[i])
    for y in sills(4.2, st, n - 1):
        for a0 in (-8.8, 1.0):
            m.facade_box("window", "front", hw, hd, a0, a0 + 7.5, y - 0.1, y + 1.5, 0.05)
            m.facade_box("steel", "front", hw, hd, a0 - 0.1, a0 + 7.6, y - 0.6, y + 2.0, 0.7, back=-0.6)
    m.windows("window", "back", hw, hd, sills(4.2, st, n - 1), 1.4, 1.3, 3.0)
    ac_units(m, "back", hw, hd, [y + 1.6 for y in sills(4.2, st, n - 1)], (-6.0, 0.0, 6.0))
    parapet(m, w, d, top, "ea_tile_white", 0.8)
    water_tank(m, -5.0, -2.0, top)


# =============================================================================
# Works
# =============================================================================

@bld("ea-machi-koba", "Neighbourhood workshop",
     "A two-storey family workshop of metal siding, a press and lathes behind wide doors on the ground floor and the family's office above, as tucked among the houses of Tokyo's east side.",
     "industrial", 2, ["industrial"], jobs=8, households=0, countries=["JP"], available="1955")
def machi_koba(m):
    w, d, st = 14.0, 14.0, 3.6
    hw, hd = w / 2, d / 2
    m.cbox("ea_siding", 0, 0, w, d, 0.0, 2 * st)
    m.gable_roof("zinc", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 2 * st, 1.2, along="z")
    m.facade_box("paint_grey", "front", hw, hd, -5.5, 0.5, 0.0, 3.2, 0.06)
    m.facade_box("door", "front", hw, hd, 2.5, 3.5, 0.0, 2.2, 0.08)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.6, 1.1, 3.0)
    m.windows("window", "left", hw, hd, [1.2, st + 0.9], 1.6, 1.0, 3.5)
    m.frustum("steel", hw - 1.0, -hd + 1.0, 0.2, 0.2, 2 * st, 2 * st + 3.0, seg=8)


@bld("ea-electronics-plant", "Electronics plant",
     "A three-storey plant for electronic parts, sealed white walls round clean rooms, a glass office end and plant on the roof.",
     "industrial", 3, ["industrial"], jobs=600, countries=["CN", "KR", "TW", "JP"], available="1980", basement_levels=0)
def electronics_plant(m):
    w, d, st = 48.0, 30.0, 5.0
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_plaster", 0, 0, w, d, 0.0, top)
    m.box("ea_glass_blue", -hw - 0.04, -hw + 10.0, 0.5, top - 0.5, hd - 0.02, hd + 0.06)
    for y in (st, 2 * st):
        m.cbox("ea_board_blue", 0, 0, w + 0.06, d + 0.06, y - 0.2, y + 0.2)
    m.facade_box("paint_grey", "back", hw, hd, -10.0, -4.0, 0.0, 4.5, 0.06)
    m.facade_box("paint_grey", "back", hw, hd, 4.0, 10.0, 0.0, 4.5, 0.06)
    parapet(m, w, d, top, "ea_plaster", 0.6)
    for x in (-12.0, -4.0, 4.0, 12.0):
        m.cbox("steel", x, 0, 5.0, 8.0, top, top + 2.5)
        m.frustum("paint_grey", x, 0, 1.2, 1.2, top + 2.5, top + 3.2, seg=8)


@bld("ea-logistics-centre", "Ramped logistics centre",
     "A three-storey distribution warehouse with a spiral ramp so lorries reach every floor, loading docks on each.",
     "industrial", 3, ["industrial"], jobs=220, countries=["JP", "CN", "KR"], available="1995", basement_levels=0)
def logistics_centre(m):
    w, d, st = 44.0, 32.0, 6.0
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_siding", 0, 0, w, d, 0.0, top)
    for y in (0.0, st, 2 * st):
        for x in (-16.0, -10.0, -4.0, 2.0, 8.0):
            m.facade_box("paint_grey", "front", hw, hd, x, x + 4.0, y + 0.3, y + 4.5, 0.06)
        m.facade_box("concrete", "front", hw, hd, -hw, hw - 8.0, y - 0.2, y + 0.3, 3.5)    # the dock decks
    m.frustum("concrete", hw - 4.0, hd + 1.0, 5.0, 5.0, 0.0, top, seg=12)      # the lorries' ramp
    parapet(m, w, d, top, "concrete_dark", 0.6)


@bld("ea-heavy-plant", "Steel and chemicals works",
     "A heavy works of long steel sheds, a tall stack, tanks and a gantry crane, in the coastal industrial belts from the Bohai to the Seto Inland Sea.",
     "industrial", 1, ["industrial"], jobs=900, countries=["CN", "KR", "JP", "TW"], available="1960", basement_levels=0)
def heavy_plant(m):
    m.box("ea_siding", -35.0, 15.0, 0.0, 20.0, -25.0, 5.0)
    m.gable_roof("zinc", -35.5, 15.5, -25.5, 5.5, 20.0, 3.0, along="x")
    m.box("concrete_light", -35.0, -10.0, 0.0, 10.0, 8.0, 25.0)
    m.box("window", -34.0, -11.0, 3.0, 8.0, 24.98, 25.04)
    for x, z in ((22.0, -16.0), (30.0, -16.0), (22.0, -6.0), (30.0, -6.0)):
        m.frustum("paint_silver", x, z, 3.8, 3.8, 0.0, 12.0, seg=12)
    m.frustum("concrete", 26.0, 15.0, 2.6, 1.6, 0.0, 44.0, seg=12)
    m.frustum("red_paint", 26.0, 15.0, 1.65, 1.6, 40.0, 42.0, seg=12)
    for x in (2.0, 12.0):
        m.box("yellow_paint", x - 0.4, x + 0.4, 0.0, 14.0, 6.0, 7.0)
        m.box("yellow_paint", x - 0.4, x + 0.4, 0.0, 14.0, 22.0, 23.0)
    m.box("yellow_paint", 1.6, 12.4, 14.0, 15.4, 6.0, 23.0)


# =============================================================================
# Farms
# =============================================================================

@bld("ea-farmhouse", "Farmhouse",
     "A large two-storey farmhouse under a heavy hipped tile roof, with a barn for the rice harvester and tools, as in the paddy country of Japan.",
     "agricultural", 2, ["agricultural"], households=1, jobs=3, countries=["JP"], available="1900")
def farmhouse(m):
    w, d, st = 14.0, 10.0, 3.0
    hw, hd = w / 2, d / 2
    m.cbox("ea_plaster", 0, 0, w, d, 0.0, 2 * st)
    m.cbox("timber_dark", 0, 0, w + 0.02, d + 0.02, 0.0, 1.0)
    kawara(m, w, d, 2 * st, 3.2, over=0.9, hip=3.0)
    m.facade_box("ea_hinoki", "front", hw, hd, -5.0, 2.0, 0.2, 2.4, 0.05)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.6, 1.1, 3.2, frame="timber_dark")
    m.windows("window", "back", hw, hd, [0.9, st + 0.9], 1.4, 1.1, 3.2)
    m.box("ea_siding", hw + 2.0, hw + 10.0, 0.0, 4.5, -hd, hd - 2.0)       # the barn
    m.gable_roof("zinc", hw + 1.7, hw + 10.3, -hd - 0.3, hd - 1.7, 4.5, 1.6, along="z")
    m.box("paint_grey", hw + 3.0, hw + 9.0, 0.0, 3.6, hd - 2.04, hd - 1.98)


@bld("ea-vinyl-greenhouses", "Plastic greenhouses",
     "Three long tunnels of plastic sheet over steel hoops, for strawberries, melons and vegetables all year round.",
     "agricultural", 1, ["agricultural"], jobs=4, available="1970")
def vinyl_greenhouses(m):
    for x in (-8.0, 0.0, 8.0):
        m.box("ea_vinyl", x - 3.5, x + 3.5, 0.0, 2.0, -15.0, 15.0)
        m.gable_roof("ea_vinyl", x - 3.5, x + 3.5, -15.0, 15.0, 2.0, 1.6, along="z")
        for z in (-15.02, 14.98):
            m.box("steel", x - 3.5, x + 3.5, 0.0, 0.1, z, z + 0.04)


# =============================================================================
# Public services
# =============================================================================

@bld("ea-primary-school", "Primary school",
     "A four-storey primary school in white concrete, classrooms in a row along the south front, a gym and a sand playground, as across East Asia.",
     "service", 4, jobs=40, visitors=600, available="1960")
def primary_school(m):
    w, d, st = 60.0, 14.0, 3.6
    hw, hd = w / 2, d / 2
    top = 4 * st
    m.box("concrete_light", -hw, hw, 0.0, top, -hd - 20.0, -20.0 + hd)
    for i in range(4):
        y = i * st + 0.9
        m.box("window", -hw + 1.0, hw - 1.0, y, y + 1.8, -20.0 + hd - 0.02, -20.0 + hd + 0.05)
    m.box("concrete", -hw, hw, top, top + 0.6, -hd - 20.0, -20.0 + hd)
    m.box("concrete_light", -3.0, 3.0, top, top + 3.0, -26.0, -24.0)          # the clock tower
    m.box("paint_white", -1.0, 1.0, top + 1.0, top + 2.6, -23.98, -23.92)
    m.box("ea_siding", hw - 22.0, hw, 0.0, 10.0, 0.0, 18.0)                   # the gym
    m.gable_roof("zinc", hw - 22.3, hw + 0.3, -0.3, 18.3, 10.0, 1.8, along="z")
    m.box("gravel", -hw, hw - 24.0, 0.0, 0.05, -2.0, 20.0)                     # the sand playground
    for x in (-hw + 2.0, hw - 26.0):
        m.box("steel", x - 0.05, x + 0.05, 0.0, 3.0, 9.0, 9.1)


@bld("ea-secondary-school", "Secondary school",
     "A five-storey secondary school of two classroom wings, a gym hall, a running track and a flag at the gate.",
     "service", 5, jobs=90, visitors=1000, available="1965")
def secondary_school(m):
    st = 3.7
    top = 5 * st
    m.box("ea_tile_white", -40.0, 40.0, 0.0, top, -30.0, -16.0)
    m.box("ea_tile_white", -40.0, -26.0, 0.0, top, -16.0, 14.0)
    for i in range(5):
        y = i * st + 0.9
        m.box("window", -39.0, 39.0, y, y + 1.8, -16.02, -15.95)
        m.box("window", -26.02, -25.95, y, y + 1.8, -15.0, 13.0)
    m.box("concrete", -40.0, 40.0, top, top + 0.6, -30.0, -16.0)
    m.box("concrete", -40.0, -26.0, top, top + 0.6, -16.0, 14.0)
    m.box("ea_siding", 10.0, 40.0, 0.0, 12.0, -14.0, 6.0)
    m.gable_roof("zinc", 9.7, 40.3, -14.3, 6.3, 12.0, 2.2, along="x")
    m.box("terracotta", -22.0, 40.0, 0.0, 0.05, 8.0, 30.0)                    # the track
    m.box("grass", -18.0, 36.0, 0.0, 0.07, 12.0, 26.0)
    m.frustum("steel", -36.0, 26.0, 0.06, 0.04, 0.0, 10.0, seg=6)
    m.box("red_paint", -36.0, -34.2, 8.6, 9.8, 25.98, 26.02)


@bld("ea-clinic", "Medical clinic",
     "A three-storey clinic of family doctors, a pharmacy on the ground floor and a green cross on the front.",
     "service", 3, jobs=25, visitors=200, available="1980")
def clinic(m):
    w, d, st = 14.0, 14.0, 3.4
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    shopfront(m, "front", hw, hd, -6.0, 6.0, 2.8)
    m.windows("window", "front", hw, hd, sills(0, st, 3)[1:], 2.0, 1.4, 3.2)
    for s in ("left", "right", "back"):
        m.windows("window", s, hw, hd, sills(0, st, 3), 1.4, 1.4, 3.2)
    m.facade_box("ea_board_green", "front", hw, hd, hw - 1.5, hw - 0.9, top - 2.4, top - 0.6, 0.2)
    m.facade_box("ea_board_green", "front", hw, hd, hw - 2.1, hw - 0.3, top - 1.8, top - 1.2, 0.2)
    parapet(m, w, d, top, "ea_tile_white", 0.6)


@bld("ea-hospital", "General hospital",
     "A general hospital: a ten-storey ward tower on a broad block of clinics and theatres, an emergency entrance and a helipad on the roof.",
     "service", 10, jobs=1800, visitors=3000, available="1975", basement_levels=2)
def hospital(m):
    m.cbox("ea_tile_white", 0, 0, 70.0, 44.0, 0.0, 16.0)
    for y in (1.0, 5.8, 10.6):
        m.cbox("window", 0, 0, 70.06, 44.06, y, y + 2.4)
    m.cbox("concrete", 0, 0, 70.4, 44.4, 16.0, 16.6)
    top = banded_tower(m, 50.0, 18.0, 16.6, 8, 3.6, "ea_tile_white", cz=-6.0)
    m.cbox("concrete", 0, -6.0, 50.4, 18.4, top, top + 0.6)
    m.cbox("paint_grey", 15.0, -6.0, 14.0, 14.0, top + 0.6, top + 1.0)          # the helipad
    m.cbox("sign_white", 15.0, -6.0, 6.0, 1.0, top + 1.0, top + 1.03)
    m.box("red_paint", -35.0, -20.0, 4.0, 4.6, 22.0, 28.0)                     # the emergency canopy
    for x in (-34.0, -21.0):
        m.box("steel", x - 0.15, x + 0.15, 0.0, 4.0, 27.5, 27.8)


@bld("ea-police-box", "Police box",
     "A two-storey neighbourhood police box at a street corner with a red lamp over the door, its officers walking or cycling the blocks around.",
     "service", 2, jobs=6, countries=["JP", "TW"], available="1960")
def police_box(m):
    w, d, st = 6.0, 6.0, 3.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 2 * st)
    m.facade_box("glass", "front", hw, hd, -2.5, 2.5, 0.1, 2.6, 0.05)
    m.windows("window", "right", hw, hd, [st + 0.9], 1.4, 1.0, 3.0)
    m.windows("window", "front", hw, hd, [st + 0.9], 1.4, 1.0, 3.0)
    m.gable_roof("ea_kawara", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 2 * st, 1.8, along="x", hip=2.6)
    m.cbox("beacon_red", 0, hd + 0.3, 0.4, 0.4, 2.9, 3.3)
    m.facade_box("sign_white", "front", hw, hd, -1.4, 1.4, 2.7, 3.1, 0.1)


@bld("ea-fire-station", "Fire station",
     "A fire station with three bays for its engines, offices and crew rooms above and a hose and training tower beside it.",
     "service", 3, jobs=40, available="1970")
def fire_station(m):
    w, d, st = 24.0, 18.0, 4.0
    hw, hd = w / 2, d / 2
    top = 3 * st
    m.cbox("ea_tile_white", 0, 0, w, d, 0.0, top)
    for x in (-8.0, 0.0, 8.0):
        m.facade_box("red_paint", "front", hw, hd, x - 3.2, x + 3.2, 0.0, 4.6, 0.06)
    m.windows("window", "front", hw, hd, [5.4, 5.4 + 3.4], 1.8, 1.4, 3.2)
    m.facade_box("red_paint", "front", hw, hd, -hw, hw, 4.7, 5.0, 0.1, back=0.0)
    parapet(m, w, d, top, "ea_tile_white", 0.8)
    m.cbox("concrete_light", hw + 2.5, -hd + 2.5, 4.0, 4.0, 0.0, 21.5)       # the hose tower
    m.cbox("red_paint", hw + 2.5, -hd + 2.5, 4.2, 4.2, 21.0, 22.0)
    for y in (6.0, 10.0, 14.0, 18.0):
        m.box("window", hw + 1.5, hw + 3.5, y, y + 1.4, -hd + 4.48, -hd + 4.56)


@bld("ea-shrine", "Neighbourhood shrine",
     "A small shrine in a grove behind a vermilion gate: a timber hall under a sweeping roof on a stone base, a water basin and a pair of guardian lanterns.",
     "service", 1, jobs=2, visitors=40, countries=["JP"], available="1900")
def shrine(m):
    m.cbox("gravel", 0, 0, 20.0, 28.0, 0.0, 0.05)
    m.cbox("stone_masonry", 0, -6.0, 10.0, 8.0, 0.0, 0.8)
    m.cbox("ea_hinoki", 0, -6.0, 8.0, 6.0, 0.8, 4.0)
    m.box("ea_vermilion", -3.98, 3.98, 0.8, 4.0, -3.02, -2.95)
    m.gable_roof("timber_dark", -5.6, 5.6, -10.4, -1.2, 4.0, 3.0, along="x")
    m.box("timber_dark", -5.6, 5.6, 6.9, 7.2, -5.9, -5.7)                    # the ridge
    for x in (-2.6, 2.6):                                                    # the torii
        m.frustum("ea_vermilion", x, 12.0, 0.22, 0.2, 0.0, 5.0, seg=8)
    m.box("ea_vermilion", -3.6, 3.6, 4.0, 4.4, 11.8, 12.2)
    m.box("paint_black", -4.2, 4.2, 5.0, 5.5, 11.75, 12.25)
    for x in (-3.0, 3.0):                                                    # the stone lanterns
        m.cbox("stone_masonry", x, 3.0, 0.6, 0.6, 0.0, 1.4)
        m.cbox("stone_masonry", x, 3.0, 1.0, 1.0, 1.4, 1.9)
        m.pyramid_roof("stone_masonry", x - 0.6, x + 0.6, 2.4, 3.6, 1.9, 0.5)
    m.cbox("stone_masonry", 5.5, 4.0, 2.0, 1.0, 0.0, 0.8)                    # the basin
    m.cbox("water", 5.5, 4.0, 1.8, 0.8, 0.8, 0.82)
    m.gable_roof("timber_dark", 4.0, 7.0, 3.2, 4.8, 2.2, 0.8, along="x")
    for x, z in ((-8.0, -11.0), (8.0, -11.0), (-8.0, 2.0), (8.0, 2.0)):
        m.frustum("bark", x, z, 0.35, 0.3, 0.0, 4.0, seg=6)
        m.ellipsoid("leaf_dark", x, 7.0, z, 3.0, 3.5, 3.0)


@bld("ea-temple", "Buddhist temple",
     "A Buddhist temple: a main hall of red columns under a sweeping tiled roof with upturned eaves, a gate hall, a bell and an incense burner in a paved court.",
     "service", 1, jobs=6, visitors=150, available="1900")
def temple(m):
    m.cbox("paving", 0, 0, 30.0, 40.0, 0.0, 0.05)
    m.cbox("stone_masonry", 0, -8.0, 22.0, 16.0, 0.0, 1.2)
    m.cbox("ea_plaster", 0, -8.0, 18.0, 12.0, 1.2, 7.0)
    for x in (-8.0, -4.0, 0.0, 4.0, 8.0):
        m.frustum("ea_vermilion", x, -1.6, 0.3, 0.3, 1.2, 7.0, seg=8)
    m.box("ea_dancheong", -9.1, 9.1, 6.2, 7.0, -14.2, -1.8)
    m.gable_roof("ea_kawara", -12.5, 12.5, -16.5, 0.5, 7.0, 5.0, along="x", hip=4.0)
    m.gable_roof("ea_kawara", -10.0, 10.0, -14.5, -1.5, 9.5, 4.5, along="x", hip=3.0)
    m.cbox("ea_plaster", 0, 16.0, 10.0, 5.0, 0.0, 5.0)                       # the gate hall
    m.box("ea_vermilion", -1.8, 1.8, 0.0, 3.6, 18.48, 18.56)
    m.gable_roof("ea_kawara", -6.5, 6.5, 12.5, 19.5, 5.0, 2.8, along="x", hip=2.0)
    m.cbox("iron", 0, 6.0, 1.6, 1.6, 0.0, 1.2)                               # the incense burner
    m.pyramid_roof("iron", -1.0, 1.0, 5.0, 7.0, 1.2, 0.8)
    for x in (-7.0, 7.0):
        m.ellipsoid("leaf_dark", x, 4.0, 8.0, 2.5, 3.0, 2.5)
        m.frustum("bark", x, 8.0, 0.3, 0.25, 0.0, 2.0, seg=6)


@bld("ea-ward-office", "Ward office",
     "A seven-storey civic building for a ward or district: council chamber, counters for residents on the ground floor and a plaza in front.",
     "service", 7, jobs=500, visitors=800, available="1970", basement_levels=1)
def ward_office(m):
    w, d, st, n = 44.0, 24.0, 3.9, 7
    hw, hd = w / 2, d / 2
    top = n * st
    m.cbox("concrete_light", 0, 0, w, d, 0.0, top)
    for i in range(n):
        y = i * st
        m.cbox("window", 0, 0, w + 0.06, d - 2.0, y + 0.9, y + 3.0)
        m.cbox("concrete", 0, 0, w + 1.2, d + 1.2, y + 3.4, y + 3.9)        # the sun-shading bands
    m.facade_box("glass", "front", hw, hd, -8.0, 8.0, 0.0, 4.0, 0.1)
    parapet(m, w, d, top, "concrete", 0.8)
    m.cbox("concrete_light", 0, -4.0, 12.0, 8.0, top, top + 4.0)
    m.box("paving", -hw, hw, 0.0, 0.05, hd, hd + 10.0)
    m.frustum("steel", -hw + 3.0, hd + 8.0, 0.06, 0.04, 0.0, 10.0, seg=6)


# =============================================================================
# Street furniture
# =============================================================================

@bld("ea-street-lamp", "Street light",
     "A slim 7 m steel street light with a curved arm and a flat LED head, on the streets from Sapporo to Shenzhen.",
     "prop", 1, available="1970", icon="lamp-floor", props_menu=True, footing=(0.6, 0.6), centred=True, depth_m=1.5)
def street_lamp(m):
    m.frustum("paint_grey", 0, 0, 0.13, 0.13, 0.0, 0.5, seg=8)
    m.frustum("paint_grey", 0, 0, 0.09, 0.06, 0.5, 6.8, seg=8)
    m.beam("paint_grey", (0, 6.7, 0), (0, 7.2, 0.6), 0.06)
    m.beam("paint_grey", (0, 7.2, 0.6), (0, 7.25, 1.3), 0.06)
    m.box("paint_grey", -0.14, 0.14, 7.15, 7.3, 1.1, 1.8)
    m.box("light_warm", -0.1, 0.1, 7.13, 7.16, 1.15, 1.75)


@bld("ea-utility-pole", "Concrete utility pole",
     "A 10 m concrete pole carrying power on a crossarm, telephone and fibre cables below, step bolts and a transformer drum, as on every East Asian back street.",
     "utility", 1, available="1950", footing=(0.6, 0.6), centred=True, depth_m=2.0)
def utility_pole(m):
    # Drawn in the distribution pole's frame (core.europe-starter), so the game's wires meet
    # its insulators: the crossarm along X, the outer insulators at x = -0.95 and 0.95.
    m.frustum("concrete_light", 0, 0, 0.17, 0.12, 0.0, 10.0, seg=8)
    m.box("paint_grey", -1.1, 1.1, 9.3, 9.45, -0.07, 0.07)                   # the crossarm, along X
    for x in (-0.95, 0.0, 0.95):
        y0 = 10.0 if x == 0.0 else 9.45
        m.frustum("insulator", x, 0, 0.06, 0.04, y0, y0 + 0.25, seg=6)
    m.frustum("paint_grey", 0.0, -0.45, 0.28, 0.28, 7.2, 8.3, seg=8)       # the transformer drum
    m.box("steel", -0.05, 0.05, 7.6, 7.7, -0.3, -0.1)
    for y in (6.0, 6.3, 6.6):                                                # the communications cables' clamps
        m.box("paint_black", -0.25, 0.25, y, y + 0.08, -0.18, 0.18)
    for i in range(8):                                                       # step bolts
        y = 2.2 + i * 0.45
        s = 1 if i % 2 else -1
        m.box("steel", s * 0.12, s * 0.35, y, y + 0.04, -0.02, 0.02)
    m.box("yellow_paint", -0.18, 0.18, 1.2, 2.0, 0.11, 0.17)


@bld("ea-bus-stop", "Bus shelter",
     "A bus shelter of a steel frame and glass with a bench and a timetable panel, its roof a thin canopy.",
     "prop", 1, available="1980", icon="bus", props_menu=True, footing=(4.2, 1.6), centred=True, depth_m=0.5, transport=dict(stop_bays=1))
def bus_stop(m):
    for x in (-1.9, 1.9):
        m.box("paint_grey", x - 0.05, x + 0.05, 0.0, 2.5, -0.65, -0.55)
        m.box("paint_grey", x - 0.05, x + 0.05, 0.0, 2.5, 0.55, 0.65)
    m.box("glass", -1.9, 1.9, 0.2, 2.3, -0.62, -0.58)
    m.box("glass", -1.92, -1.88, 0.2, 2.3, -0.55, 0.4)
    m.box("paint_grey", -2.1, 2.1, 2.5, 2.6, -0.8, 0.8)
    m.box("timber", -1.4, 1.4, 0.45, 0.5, -0.5, -0.15)
    m.box("ea_board_blue", 1.6, 1.8, 1.0, 2.2, 0.62, 0.7)                    # the timetable panel, blank
    m.frustum("steel", 2.3, 0.7, 0.04, 0.04, 0.0, 2.45, seg=6)
    m.cbox("ea_board_green", 2.3, 0.77, 0.5, 0.05, 2.0, 2.4)


@bld("ea-vending-machines", "Vending machines",
     "A row of three drinks vending machines lit day and night, a recycling bin for cans beside them.",
     "prop", 1, countries=["JP", "KR", "TW"], available="1975", icon="cup-soda", props_menu=True, footing=(3.4, 1.0), centred=True, depth_m=0.3)
def vending_machines(m):
    for i, mat in enumerate(("ea_board_red", "ea_board_blue", "paint_white")):
        x = -1.1 + i * 1.05
        m.box(mat, x - 0.5, x + 0.5, 0.0, 1.85, -0.4, 0.35)
        m.box("light_warm", x - 0.42, x + 0.42, 1.0, 1.7, 0.35, 0.37)
        m.box("paint_black", x - 0.3, x + 0.3, 0.1, 0.35, 0.35, 0.38)
    m.cbox("paint_teal", 1.5, 0.0, 0.5, 0.5, 0.0, 0.9)


@bld("ea-recycling-bins", "Recycling bins",
     "A row of four colour-coded bins for burnable rubbish, bottles, cans and plastic, under a small roof.",
     "prop", 1, available="2000", icon="recycle", props_menu=True, footing=(3.0, 1.0), centred=True, depth_m=0.3)
def recycling_bins(m):
    for i, mat in enumerate(("paint_grey", "green_paint", "ea_board_yellow", "blue_paint")):
        x = -1.05 + i * 0.7
        m.box(mat, x - 0.3, x + 0.3, 0.0, 1.1, -0.35, 0.35)
        m.box("paint_black", x - 0.12, x + 0.12, 0.85, 0.95, 0.35, 0.37)
    for x in (-1.45, 1.45):
        m.box("steel", x - 0.03, x + 0.03, 0.0, 1.9, -0.4, -0.34)
    m.box("ea_vinyl", -1.5, 1.5, 1.9, 1.95, -0.5, 0.45)


@bld("ea-bench", "Street bench",
     "A backless bench of slatted wood on concrete ends, for a bus stop or a pocket park.",
     "prop", 1, available="1970", icon="armchair", props_menu=True, footing=(1.8, 0.6), centred=True, depth_m=0.3)
def bench(m):
    for x in (-0.7, 0.7):
        m.box("concrete_light", x - 0.1, x + 0.1, 0.0, 0.42, -0.22, 0.22)
    for z in (-0.15, 0.0, 0.15):
        m.box("timber", -0.9, 0.9, 0.42, 0.46, z - 0.06, z + 0.06)


@bld("ea-street-stall", "Street food stall",
     "A food stall on wheels with a striped awning, a counter and stools, set out in the evening on a pavement or a night market.",
     "prop", 1, available="1960", icon="utensils", props_menu=True, footing=(2.8, 2.4), centred=True, depth_m=0.3)
def street_stall(m):
    m.box("timber", -1.2, 1.2, 0.5, 1.0, -0.6, 0.6)
    m.box("steel", -1.25, 1.25, 1.0, 1.05, -0.65, 0.85)
    m.wheel("rubber", -1.25, 0.25, 0.0, 0.25, 0.1)
    m.wheel("rubber", 1.25, 0.25, 0.0, 0.25, 0.1)
    for x in (-1.2, 1.2):
        m.box("steel", x - 0.03, x + 0.03, 1.0, 2.2, -0.63, -0.57)
    m.box("awning_red", -1.4, 1.4, 2.2, 2.3, -0.9, 1.1)
    m.box("light_warm", -0.2, 0.2, 1.9, 2.15, 0.6, 0.7)
    for x in (-0.8, 0.0, 0.8):
        m.cbox("red_paint", x, 1.0, 0.3, 0.3, 0.0, 0.45)


@bld("ea-hydrant", "Fire hydrant",
     "A red pillar fire hydrant on the kerb, two outlets for the hoses.",
     "prop", 1, available="1960", icon="flame", props_menu=True, footing=(0.4, 0.4), centred=True, depth_m=1.0)
def hydrant(m):
    m.frustum("red_paint", 0, 0, 0.13, 0.12, 0.0, 0.75, seg=8)
    m.frustum("red_paint", 0, 0, 0.15, 0.05, 0.75, 0.9, seg=8)
    for x in (-1, 1):
        m.tube("red_paint", (x * 0.1, 0.5, 0.0), (x * 0.22, 0.5, 0.0), 0.05, 0.05, seg=6)
