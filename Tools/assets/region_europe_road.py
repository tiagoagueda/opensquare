"""Road vehicles, buses and trams of core.region-europe-extra (wave 15, #1453).

Imported by region_europe.py (no main of its own). Cars, two-wheelers, vans, lorries and service
vehicles Europe's generic pack lacks, buses and trolleybuses in the manner of the east, and trams for
the east and north. Generic designs: no make, model or operator is copied, so no badge or livery of a
real firm. Figures are estimates for the kind of vehicle; dates are those of the kind.
"""

import country_vehicles as cv
from country_vehicles import add, both_sides, city_bus, tram, tram_car
from europe_vehicles import bus_body, car, cab, door, livestock_artic, spin_wheel, wheels, semi_trailer, TRACTOR_AXLES, TRAILER_AXLES
from region_europe_rail import EU, STANDARD, METRE

cv.MATERIALS.update({"livery_sand": (0.76, 0.66, 0.46, 0.2, 0.5), "livery_olive": (0.40, 0.45, 0.22, 0.2, 0.5)})


def road(vid, name, desc, role, speed, build, cap, perf, energy, cost, available, discontinued=None, **f):
    """One road vehicle from the tables of europe_vehicles.py's shape: cap (seats, standing, wheelchair, crew, cargo m3,
    cargo kind, doors, boarding s, step-free, loading min, units), perf (acceleration, braking, emergency braking, kW,
    empty t, gross t, axles, turning radius, gradient %), energy (primary, per km, range km, CO2 g/km, NOx, PM, noise dB)
    and cost (price, life years, life km, residual %, maintenance per km, per year, growth %, MDBF km, age share)."""
    seats, standing, wc, crew, m3, kind, doors, boarding, step_free, loading, units = cap
    acc, brake, emergency, kw, empty, gross, axles, turn, grade = perf
    primary, per_km, rng, co2, nox, pm, noise = energy
    price, life_y, life_km, residual, maint_km, maint_y, growth, mdbf, age = cost
    add(EU, vid, name, desc, role, speed, build, mode="road", gauge=0, seats=seats, standing=standing, wheelchair=wc, crew=crew,
        cargo_m3=m3, cargo_kind=kind, doors=doors, boarding=boarding, step_free=step_free, loading=loading, max_units=units,
        acc=acc, brake=brake, emergency=emergency, power_kw=kw, empty=empty, gross=gross, axles=axles, turn=turn, grade=grade,
        primary=primary, per_km=per_km, range_km=rng, co2=co2, nox=nox, pm=pm, noise=noise,
        price=price, life_y=life_y, life_km=life_km, residual=residual, maint_km=maint_km, maint_y=maint_y, growth=growth, mdbf=mdbf,
        age_share=age, available=available, discontinued=discontinued, **f)


PETROL = ("petrol", 0.07, 700, 160, 0.04, 1, 71)
DIESEL = ("diesel", 0.075, 900, 200, 0.1, 2, 72)


# --- Cars ---------------------------------------------------------------------------------------
def suv(m):
    car(m, 4.65, 1.92, 1.72, "paint_grey", "estate")
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.78 - 0.03, sx * 0.78 + 0.03, 1.7, 1.78, -1.7, 1.2)   # roof rails
    m.box("paint_black", -0.9, 0.9, 0.3, 0.42, -2.3, 2.3)                                  # cladding on the sills


def mpv(m):
    car(m, 4.5, 1.86, 1.72, "livery_light_blue", "estate")
    m.box("glass", -0.86, 0.86, 1.0, 1.55, -0.2, 1.0)


def city_car(m):
    car(m, 3.6, 1.66, 1.5, "yellow_paint", "hatch")


def soviet_saloon(m):
    car(m, 4.1, 1.62, 1.45, "livery_cream", "saloon")
    for z in (-2.07, 2.07):
        m.box("steel", -0.8, 0.8, 0.35, 0.45, z - 0.03, z + 0.03)                          # chrome bumpers


def soviet_4x4(m):
    car(m, 3.7, 1.68, 1.68, "livery_orange", "estate")
    m.cbox("tyre", 0, -1.92, 0.7, 0.2, 0.45, 1.0)                                          # spare wheel on the back
    for x in (-0.58, 0.58):                                                                # roof rack: two rails on feet, slats across
        m.box("paint_black", x - 0.02, x + 0.02, 1.72, 1.76, -1.42, -0.22)
        for z in (-1.38, -0.26):
            m.box("paint_black", x - 0.03, x + 0.03, 1.66, 1.73, z - 0.03, z + 0.03)
    for i in range(5):
        z = -1.4 + 0.29 * i
        m.box("paint_black", -0.56, 0.56, 1.725, 1.75, z - 0.02, z + 0.02)


def two_stroke_estate(m):
    car(m, 3.55, 1.5, 1.46, "livery_sand", "estate")
    m.box("paint_grey", -0.74, 0.74, 0.28, 0.34, -1.77, 1.77)


def london_style_cab(m):
    car(m, 4.6, 1.8, 1.85, "paint_black", "saloon")
    m.box("yellow_paint", -0.3, 0.3, 1.85, 1.98, 0.1, 0.5)                                 # roof sign
    m.box("glass", -0.85, 0.85, 0.95, 1.8, -0.9, 0.15)


# --- Two-wheelers ----------------------------------------------------------------------------------
def scooter(m):
    for z in (-0.55, 0.55):
        spin_wheel(m, "tyre", 0, 0.2, z, 0.2, 0.1)
    m.taper("livery_turquoise", 0.3, 0.32, 0.25, 0.65, -0.75, 0.2, -0.7, 0.15)
    m.taper("livery_turquoise", 0.42, 0.3, 0.25, 1.0, 0.3, 0.45, 0.3, 0.4)
    m.box("paint_black", -0.15, 0.15, 0.65, 0.74, -0.65, -0.05)
    m.beam("steel", (0, 0.4, 0.55), (0, 1.1, 0.45), 0.04)
    m.box("paint_black", -0.35, 0.35, 1.08, 1.13, 0.42, 0.48)
    m.box("trim_white", -0.08, 0.08, 0.95, 1.05, 0.5, 0.56)


def cargo_bike(m):
    r = 0.33
    spin_wheel(m, "tyre", 0, r, -1.0, r, 0.05, seg=14)
    spin_wheel(m, "tyre", 0, 0.28, 1.25, 0.28, 0.05, seg=14)
    m.beam("paint_teal", (0, r, -1.0), (0, 0.45, -0.5), 0.04)
    m.beam("paint_teal", (0, 0.45, -0.5), (0, 0.45, 1.1), 0.04)
    m.beam("paint_teal", (0, 0.45, 1.1), (0, 0.28, 1.25), 0.04)
    m.box("paint_black", -0.1, 0.1, 0.95, 1.0, -0.65, -0.35)
    m.beam("steel", (0, 0.45, -0.5), (0, 0.95, -0.5), 0.035)
    m.beam("paint_black", (-0.3, 1.02, -0.2), (0.3, 1.02, -0.2), 0.03)
    m.box("timber", -0.4, 0.4, 0.5, 0.85, 0.3, 1.1)                                        # the box between rider and front wheel
    m.box("timber_dark", -0.41, 0.41, 0.84, 0.88, 0.29, 1.11)


def touring_motorcycle(m):
    for z in (-0.75, 0.75):
        spin_wheel(m, "tyre", 0, 0.33, z, 0.33, 0.18, seg=12)
    m.taper("paint_black", 0.4, 0.34, 0.35, 0.78, -0.4, 0.45, -0.3, 0.35)
    m.taper("paint_navy", 0.4, 0.3, 0.75, 1.05, -0.2, 0.55, -0.1, 0.4)
    m.taper("paint_navy", 0.5, 0.4, 0.7, 1.35, 0.4, 0.8, 0.5, 0.65)                         # the fairing and screen
    m.box("glass", -0.2, 0.2, 1.1, 1.4, 0.62, 0.7)
    m.box("paint_black", -0.17, 0.17, 0.82, 0.92, -0.85, -0.15)
    for sx in (-1, 1):
        m.box("paint_grey", sx * 0.4 - 0.1, sx * 0.4 + 0.1, 0.5, 0.95, -0.95, -0.35)       # panniers
    m.beam("steel", (0, 0.35, 0.75), (0, 1.1, 0.55), 0.06)
    m.beam("paint_black", (-0.4, 1.1, 0.5), (0.4, 1.1, 0.5), 0.035)


# --- Vans ---------------------------------------------------------------------------------------------
def box_van(m):
    L, W = 6.3, 2.2
    hl = L / 2
    cab(m, W - 0.1, hl - 1.9, hl, 2.4, "paint_white", low=0.5)
    m.box("paint_white", -W / 2, W / 2, 0.7, 3.0, -hl, hl - 1.95)
    m.box("paint_grey", -0.5, 0.5, 0.45, 0.7, -hl + 0.3, hl - 2.0)
    wheels(m, W, (-hl + 1.3, hl - 1.0), 0.36, 0.22)


def campervan(m):
    L, W, H = 5.9, 2.02, 2.6
    hl = L / 2
    m.taper("livery_cream", W, W - 0.08, 0.35, H, -hl, hl - 0.9, -hl + 0.02, hl - 1.3)
    m.taper("livery_cream", W, W - 0.1, 0.35, 1.05, hl - 0.9, hl, hl - 0.9, hl - 0.15)
    m.taper("glass", W - 0.1, W - 0.2, 1.05, H - 0.2, hl - 0.9, hl - 0.4, hl - 1.3, hl - 1.25)
    m.box("timber", -W / 2 - 0.01, W / 2 + 0.01, 1.2, 1.3, -hl + 0.05, hl - 1.2)                # a stripe
    for sx in (-1, 1):
        m.box("glass", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.4, 2.0, -1.8, -0.4)
    m.box("livery_cream", -0.8, 0.8, H, H + 0.4, -1.8, 0.6)                                     # the pop-up roof
    m.box("awning_green", -W / 2 - 0.5, -W / 2, 2.2, 2.3, -1.6, 0.8)                            # an awning rolled out
    wheels(m, W, (-hl + 1.1, hl - 0.75), 0.34, 0.22)


def loaf_van(m):
    L, W, H = 4.4, 1.9, 2.1
    hl = L / 2
    m.taper("livery_olive", W, W - 0.06, 0.4, H, -hl, hl - 0.4, -hl + 0.02, hl - 0.5)
    m.taper("livery_olive", W, W - 0.1, 0.4, 1.1, hl - 0.4, hl, hl - 0.4, hl - 0.1)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.15, 1.8, hl - 0.52, hl - 0.4)
    for sx in (-1, 1):
        m.box("glass", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.3, 1.85, -1.4, 1.1)
    wheels(m, W, (-hl + 0.95, hl - 0.8), 0.37, 0.24)


# --- Lorries -------------------------------------------------------------------------------------------------
def tipper(m):
    L, W = 8.4, 2.5
    hl = L / 2
    cab(m, W, hl - 2.2, hl, 3.0, "livery_orange")
    m.box("paint_grey", -0.6, 0.6, 0.6, 1.0, -hl + 0.3, hl - 2.2)
    cv.tipping_body(m, "paint_grey", W, -hl, hl - 2.5, 1.0, 2.7)                                # the tipping body and its heap (#944)
    m.box("paint_grey", -W / 2 + 0.1, W / 2 - 0.1, 2.7, 2.78, hl - 2.9, hl - 2.5)               # headboard
    wheels(m, W, (-hl + 1.3, -hl + 2.6, hl - 1.5), 0.5, 0.3)


def _tractor(m, hl, paint):
    tractor, trailer = semi_trailer(m, hl)
    cab(tractor, 2.55, hl - 2.3, hl, 3.6, paint)
    tractor.taper(paint, 2.35, 2.15, 3.6, 3.85, hl - 2.3, hl - 0.6, hl - 2.2, hl - 0.9)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    wheels(tractor, 2.55, TRACTOR_AXLES(hl), 0.5, 0.3)
    wheels(trailer, 2.55, TRAILER_AXLES(hl), 0.5, 0.3)
    return trailer


def curtainsider_artic(m):
    hl = 8.25
    trailer = _tractor(m, hl, "livery_green")
    trailer.box("paint_white", -1.275, 1.275, 1.2, 4.0, -hl, hl - 3.0)
    trailer.box("paint_grey", -1.275, 1.275, 1.0, 1.2, -hl, hl - 3.0)
    for k in range(1, 12):                                                                     # the curtain's buckles
        z = -hl + k * 1.0
        trailer.box("paint_grey", -1.285, 1.285, 1.3, 3.9, z - 0.02, z + 0.02)


def container_artic(m):
    hl = 8.25
    trailer = _tractor(m, hl, "blue_paint")
    trailer.box("paint_black", -0.6, 0.6, 1.0, 1.35, -hl, hl - 3.0)
    for sx in (-1, 1):
        trailer.box("paint_black", sx * 1.1 - 0.06, sx * 1.1 + 0.06, 1.0, 1.35, -hl, hl - 3.0)
    node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
    node.box("livery_maroon", -1.22, 1.22, 1.35, 3.94, -hl + 0.3, -hl + 12.5)                   # a 40 ft box
    for k in range(1, 20):
        z = -hl + 0.3 + k * 0.6
        node.box("livery_maroon", -1.24, 1.24, 1.4, 3.9, z - 0.02, z + 0.02)


def car_transporter(m):
    hl = 8.25
    trailer = _tractor(m, hl, "paint_navy")
    for y in (1.1, 2.9):                                                                       # two decks on a frame
        trailer.box("paint_grey", -1.2, 1.2, y, y + 0.1, -hl, hl - 3.0)
    for sx in (-1, 1):
        for z in (-hl + 0.1, -hl + 6.0, hl - 3.1):
            trailer.box("paint_grey", sx * 1.2 - 0.05, sx * 1.2 + 0.05, 1.1, 4.4, z - 0.05, z + 0.05)
    shares = iter(cv.slot_shares(6))                                                           # a car at a time, the upper deck first (#944)
    for y, paints in ((3.0, ("paint_silver", "livery_maroon", "paint_teal")), (1.2, ("livery_red", "paint_white", "blue_paint"))):
        for i, paint in reversed(list(enumerate(paints))):
            z0 = -hl + 0.2 + i * 4.05
            node = trailer.child(f"load-{next(shares)}", (0.0, 0.0, 0.0))
            node.taper(paint, 1.8, 1.8, y + 0.2, y + 0.75, z0, z0 + 3.9, z0 + 0.1, z0 + 3.8)
            node.taper("glass", 1.7, 1.5, y + 0.75, y + 1.25, z0 + 0.7, z0 + 3.0, z0 + 1.0, z0 + 2.6)


def dump_truck(m):
    L, W = 9.2, 2.55
    hl = L / 2
    m.box("livery_olive", -W / 2, W / 2, 0.9, 3.3, hl - 2.2, hl)                                # a cab-over cab
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 2.0, 3.0, hl - 0.03, hl + 0.03)
    m.box("paint_black", -W / 2 + 0.05, W / 2 - 0.05, 0.7, 1.2, hl - 0.05, hl + 0.06)
    m.box("paint_grey", -0.6, 0.6, 0.6, 1.1, -hl + 0.3, hl - 2.2)
    cv.tipping_body(m, "livery_olive", W, -hl, hl - 2.35, 1.1, 2.9)                             # with its heap (#944)
    m.box("livery_olive", -W / 2, W / 2, 2.9, 3.6, hl - 3.0, hl - 2.3)                          # the guard over the cab
    wheels(m, W, (-hl + 1.2, -hl + 2.7, hl - 1.3), 0.55, 0.32)


# --- Service vehicles ----------------------------------------------------------------------------------------
def ladder_fire_engine(m):
    L, W = 10.8, 2.5
    hl = L / 2
    cab(m, W, hl - 2.8, hl, 3.1, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.8, 2.7, -hl, hl - 2.9)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.9, 2.5, -hl + 0.5, hl - 3.2)
        m.box("aluminium", sx * 0.3 - 0.05, sx * 0.3 + 0.05, 2.75, 2.85, -hl - 0.2, hl - 2.6)  # the ladder's rails
    for k in range(18):
        z = -hl - 0.1 + k * 0.62
        m.box("aluminium", -0.3, 0.3, 2.78, 2.83, z - 0.03, z + 0.03)
    m.box("paint_grey", -0.5, 0.5, 2.7, 3.2, -hl + 1.0, -hl + 2.2)                              # the turntable and its basket
    m.box("blue_paint", -0.8, 0.8, 3.1, 3.22, hl - 0.9, hl - 0.6)
    for sx in (-1, 1):
        m.box("paint_grey", sx * 1.3 - 0.1, sx * 1.3 + 0.1, 0.3, 0.8, -hl + 2.0, -hl + 2.4)   # outriggers
    wheels(m, W, (-hl + 1.3, -hl + 2.7, hl - 1.5), 0.5, 0.3)


def tow_truck(m):
    L, W = 7.2, 2.3
    hl = L / 2
    cab(m, W, hl - 2.1, hl, 2.8, "yellow_paint")
    m.box("paint_grey", -0.6, 0.6, 0.6, 1.0, -hl + 0.3, hl - 2.2)
    m.taper("paint_grey", W, W, 1.0, 1.25, -hl, hl - 2.2, -hl + 0.5, hl - 2.2)                  # the recovery bed, tilted back
    m.box("yellow_paint", -W / 2 + 0.1, W / 2 - 0.1, 1.2, 2.2, hl - 2.4, hl - 2.15)             # the headboard
    m.box("yellow_paint", -0.6, 0.6, 2.8, 2.9, hl - 1.3, hl - 0.9)                              # the beacon bar
    wheels(m, W, (-hl + 1.4, hl - 1.3), 0.45, 0.28)


def gritter_plough(m):
    L, W = 8.6, 2.55
    hl = L / 2
    cab(m, W, hl - 2.2, hl, 3.0, "livery_orange")
    m.box("paint_grey", -0.6, 0.6, 0.6, 1.0, -hl + 0.3, hl - 2.2)
    m.taper("livery_orange", W, W - 0.2, 1.0, 2.7, -hl + 0.3, hl - 2.4, -hl + 0.5, hl - 2.5)    # the hopper of salt
    m.cbox("paint_black", 0, -hl - 0.1, 1.0, 1.0, 0.8, 0.9)                                     # the spreader disc
    m.taper("yellow_paint", 3.2, 3.2, 0.15, 1.4, hl + 0.05, hl + 1.0, hl + 0.35, hl + 0.7)      # the snow plough blade
    m.box("paint_black", -1.6, 1.6, 0.1, 0.18, hl + 0.3, hl + 1.05)
    wheels(m, W, (-hl + 1.5, hl - 1.5), 0.5, 0.3)


def road_sweeper(m):
    L, W = 6.8, 2.3
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.7, "livery_orange")
    m.taper("livery_orange", W, W - 0.2, 0.7, 2.6, -hl, hl - 2.1, -hl + 0.1, hl - 2.2)
    for sx in (-1, 1):
        m.cbox("paint_black", sx * 1.05, hl - 0.5, 0.7, 0.7, 0.05, 0.35)                        # the side brushes
    m.box("yellow_paint", -0.5, 0.5, 2.6, 2.7, hl - 1.2, hl - 0.8)
    wheels(m, W, (-hl + 1.3, hl - 1.1), 0.4, 0.26)


def tractor_trailer(m):
    # A farm tractor (front, 0 to 4.4 m) towing a two-wheel tipping trailer.
    W = 2.4
    m.taper("green_paint", 1.3, 1.3, 0.7, 1.5, 2.4, 4.8, 2.5, 4.7)                              # the bonnet
    m.box("green_paint", -0.95, 0.95, 0.9, 2.6, 1.0, 2.4)                                       # the cab
    m.box("glass", -0.9, 0.9, 1.3, 2.4, 1.02, 2.38)
    m.box("paint_black", -0.55, 0.55, 0.6, 0.9, 0.5, 5.0)
    wheels(m, 2.2, (4.2,), 0.55, 0.3)
    wheels(m, 2.4, (1.8,), 0.85, 0.5)
    m.box("paint_grey", -0.1, 0.1, 0.8, 0.95, -2.2, 0.7)                                        # the drawbar
    m.box("timber", -W / 2, W / 2, 0.95, 1.1, -5.0, -1.9)                                        # the trailer's floor
    for sx in (-1, 1):
        m.box("timber_dark", sx * W / 2 - 0.05 if sx < 0 else sx * W / 2 - 0.05, sx * W / 2 + 0.05, 1.1, 1.9, -5.0, -1.9)
    for z in (-5.0, -2.0):
        m.box("timber_dark", -W / 2, W / 2, 1.1, 1.9, z, z + 0.1)
    wheels(m, W, (-3.8,), 0.7, 0.4)


def combine_harvester(m):
    L, W = 9.6, 3.3
    hl = L / 2
    m.box("livery_lime", -W / 2 + 0.2, W / 2 - 0.2, 1.3, 3.2, -hl + 1.5, hl - 3.5)             # the threshing body
    m.box("paint_grey", -W / 2 + 0.2, W / 2 - 0.2, 3.2, 3.9, -hl + 1.5, hl - 4.8)               # the grain tank
    m.box("livery_lime", -1.0, 1.0, 1.4, 3.7, hl - 3.5, hl - 1.5)                                # the cab
    m.box("glass", -1.0, 1.0, 2.0, 3.5, hl - 1.52, hl - 1.48)
    m.box("paint_black", -1.0, 1.0, 0.8, 1.4, hl - 3.5, hl - 1.0)
    m.beam("livery_lime", (1.3, 3.9, -hl + 1.6), (1.3, 3.9, hl - 4.0), 0.2)                     # the unloading auger, folded along the tank
    m.box("livery_lime", -W / 2, W / 2, 0.55, 1.4, hl - 1.5, hl + 0.2)                            # the feeder house
    m.box("paint_grey", -W / 2, W / 2, 0.15, 0.6, hl + 0.2, hl + 1.2)                             # the header's cutter bar
    m.tube("livery_orange", (-W / 2, 1.3, hl + 0.6), (W / 2, 1.3, hl + 0.6), 0.5, 0.5, seg=8)     # the reel
    wheels(m, W - 0.4, (hl - 3.0,), 0.9, 0.6)
    wheels(m, 2.2, (-hl + 1.1,), 0.55, 0.4)


# --- Buses -----------------------------------------------------------------------------------------------------
def marshrutka(m):
    L, W, H = 6.0, 2.0, 2.4
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.4, H, -hl, hl - 0.8, -hl + 0.02, hl - 1.1)
    m.taper("paint_white", W, W - 0.1, 0.4, 1.1, hl - 0.8, hl, hl - 0.8, hl - 0.12)
    m.taper("glass", W - 0.1, W - 0.2, 1.1, H - 0.2, hl - 0.8, hl - 0.35, hl - 1.1, hl - 1.05)
    for sx in (-1, 1):
        for z0 in (-2.2, -0.9, 0.4):
            m.box("glass", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.3, 1.95, z0, z0 + 1.1)
    m.box("livery_orange", -W / 2 - 0.005, W / 2 + 0.005, 0.8, 0.95, -hl + 0.05, hl - 1.0)
    door(m, -W / 2, 0.6, 1.0, 0.4, 2.0)
    m.box("paint_black", -0.7, 0.7, H - 0.3, H - 0.1, hl - 1.2, hl - 1.1)
    wheels(m, W, (-hl + 1.3, hl - 0.95), 0.34, 0.22)


def soviet_trolleybus(m, side=-1):
    hl = 5.5
    bus_body(m, -hl, hl, "livery_light_blue", width=2.5, height=3.3)
    door(m, side * 1.25, hl - 1.2, 1.1, 0.4, 2.8)
    door(m, side * 1.25, -0.2, 1.25, 0.4, 2.8)
    m.box("paint_grey", -0.8, 0.8, 3.3, 3.5, -1.0, 2.0)
    for x in (-0.3, 0.3):
        m.beam("paint_black", (x, 3.55, -1.0), (x, 4.0, -5.5), 0.07)
    wheels(m, 2.5, (-hl + 2.9, hl - 2.5), 0.5, 0.3)


BUS_DIESEL = dict(primary="diesel", per_km=0.42, range_km=500, co2=1110, nox=0.8, pm=20, noise=79, powertrain="single", secondary=None, s_km=0, s_range=0)
city_bus(EU, "soviet-articulated-bus", "Articulated bus, boxy, 16.5 m", "A boxy 16.5 m articulated bus with three wide doors and a bellows, an older fleet bus of the cities of the east.",
         liv=dict(body="livery_orange", lower="paint_white"), L=16.5, articulated=True, available="1973", discontinued="2008", seats=42, standing=120,
         empty=17.0, gross=27.5, power_kw=210, **BUS_DIESEL)
city_bus(EU, "soviet-city-bus", "City bus, boxy, 11 m", "A boxy 11 m city bus with a high floor and three doors, the old fleet bus of the cities of the east.",
         liv=dict(body="livery_cream", lower="livery_red"), L=11.0, available="1967", discontinued="2005", seats=28, standing=62,
         empty=10.0, gross=16.5, power_kw=170, step_free=False, **BUS_DIESEL)
both_sides(EU, "sightseeing-bus", "Double-deck sightseeing bus", "A double-deck bus with a glazed upper deck, run on sightseeing circuits through old towns, in versions for either side of the road.",
           liv=dict(body="livery_lime", lower="paint_white"), L=10.5, double=True, available="1990", seats=70, standing=0, wheelchair=1)
road("marshrutka", "Fixed-route minibus", "A 6 m van-based minibus with a sliding door and rows of windows, run on fixed routes at the passengers' stops.", "bus", 110, marshrutka,
     (14, 6, 0, 1, 0, "", 2, 3.0, False, 0, 1), (1.5, 2.0, 7.0, 90, 2.6, 3.8, 2, 7.0, 20), ("diesel", 0.11, 700, 290, 0.2, 4, 72),
     (28_000, 8, 400_000, 5, 0.07, 800, 6, 50_000, 0.5), "1994")
road("soviet-trolleybus", "Trolleybus, boxy, 11 m", "A boxy 11 m trolleybus with two poles and a high floor, an older fleet trolleybus of the east.", "trolleybus", 60, soviet_trolleybus,
     (26, 49, 0, 1, 0, "", 3, 2.5, False, 0, 1), (1.3, 1.3, 5.0, 110, 9.5, 15.5, 2, 11.0, 14), ("overhead_wire", 2.2, 0, 0, 0, 0, 68),
     (400_000, 20, 1_200_000, 3, 0.25, 3000, 3, 20_000, 0.4), "1972", discontinued="2008",
     powertrain="single", secondary=None, s_km=0, s_range=0)

# --- Cars, bikes, vans, lorries and service vehicles --------------------------------------------------------------
CAR = (4, 0, 0, 1, 0.45, "", 2, 5, False, 0, 1)
CAR_COST = (30_000, 15, 220_000, 5, 0.06, 500, 6, 60_000, 0.5)
road("suv", "Sport utility car", "A tall estate-bodied family car with roof rails and plastic sill cladding.", "car", 190, suv, (5, 0, 0, 1, 0.55, "", 2, 5, False, 0, 1),
     (3.0, 3.0, 9.0, 150, 1.8, 2.4, 2, 5.8, 35), ("diesel", 0.075, 900, 190, 0.1, 2, 71), (42_000, 15, 250_000, 5, 0.07, 600, 6, 60_000, 0.5), "1995")
road("mpv", "People carrier", "A tall seven-seat family car with sliding doors.", "car", 180, mpv, (7, 0, 0, 1, 0.5, "", 2, 5, False, 0, 1),
     (2.6, 3.0, 9.0, 110, 1.7, 2.4, 2, 5.7, 30), ("diesel", 0.065, 1000, 165, 0.09, 2, 70), (32_000, 15, 250_000, 5, 0.06, 550, 6, 60_000, 0.5), "1984")
road("city-car", "City car", "A 3.6 m four-seat city car, easy to park and thrifty.", "car", 150, city_car, (4, 0, 0, 1, 0.2, "", 2, 5, False, 0, 1),
     (2.5, 3.0, 9.0, 55, 0.9, 1.3, 2, 4.8, 28), ("petrol", 0.052, 600, 120, 0.03, 1, 68), (14_000, 14, 180_000, 5, 0.045, 380, 6, 50_000, 0.5), "1980")
road("soviet-saloon", "Boxy saloon, 1970s", "A boxy four-door family saloon with chrome bumpers and a long production run, once the car of every yard in the east.", "car", 140, soviet_saloon,
     (4, 0, 0, 1, 0.4, "", 2, 5, False, 0, 1), (1.8, 2.5, 8.0, 56, 1.0, 1.4, 2, 5.6, 25), ("petrol", 0.09, 450, 215, 0.08, 2, 74),
     (9_000, 15, 200_000, 5, 0.07, 450, 7, 35_000, 0.5), "1970", discontinued="2012")
road("soviet-4x4", "Short four-wheel-drive car", "A boxy short utility car with permanent four-wheel drive, a spare wheel on its tailgate and a roof rack, for farms, hunters and bad roads.", "car", 120, soviet_4x4,
     (4, 0, 0, 1, 0.3, "", 2, 5, False, 0, 1), (1.8, 2.5, 8.0, 59, 1.2, 1.6, 2, 5.5, 55), ("petrol", 0.1, 500, 230, 0.09, 2, 76),
     (11_000, 15, 220_000, 5, 0.07, 450, 7, 35_000, 0.5), "1977")
road("two-stroke-estate", "Small two-stroke estate", "A tiny plastic-bodied estate car with a two-stroke engine that smokes, once everyone's first car in the east.", "car", 100, two_stroke_estate,
     (4, 0, 0, 1, 0.3, "", 2, 5, False, 0, 1), (1.2, 2.0, 7.0, 19, 0.65, 0.95, 2, 4.6, 18), ("petrol", 0.08, 300, 190, 0.1, 8, 79),
     (5_000, 12, 150_000, 5, 0.06, 350, 8, 25_000, 0.5), "1957", discontinued="1991")
road("london-style-cab", "Tall taxi cab", "A tall black taxi cab with a roof sign, room for luggage and wheelchairs, and a turning circle built for city streets.", "taxi", 130, london_style_cab,
     (5, 0, 1, 1, 0.7, "", 3, 8, False, 0, 1), (2.0, 2.5, 8.5, 90, 1.9, 2.5, 2, 7.6, 25), ("diesel", 0.09, 700, 215, 0.12, 3, 72),
     (55_000, 10, 500_000, 5, 0.09, 1200, 8, 60_000, 0.4), "1958")
road("scooter", "Scooter", "A step-through scooter with a leg shield, the town vehicle of the Mediterranean.", "motorcycle", 80, scooter, (2, 0, 0, 1, 0.1, "", 1, 3, False, 0, 1),
     (2.5, 3.0, 8.0, 8, 0.12, 0.3, 2, 2.6, 22), ("petrol", 0.025, 200, 70, 0.04, 2, 72), (3_000, 10, 60_000, 5, 0.04, 200, 6, 20_000, 0.5), "1946")
road("cargo-bike", "Cargo bicycle", "A long bicycle with a box between the rider and the front wheel, for shopping and for children.", "bicycle", 22, cargo_bike, (1, 0, 0, 1, 0.3, "", 1, 3, True, 0, 1),
     (0.8, 1.5, 4.0, 0.2, 0.035, 0.2, 2, 3.5, 10), ("muscle", 0, 0, 0, 0, 0, 0), (2_500, 10, 30_000, 5, 0.03, 80, 5, 4_000, 0.5), "1930")
road("touring-motorcycle", "Touring motorcycle", "A large motorcycle with a fairing and panniers, made for long trips.", "motorcycle", 200, touring_motorcycle, (2, 0, 0, 1, 0.2, "", 1, 4, False, 0, 1),
     (4.0, 3.0, 8.5, 90, 0.25, 0.5, 2, 3.4, 30), ("petrol", 0.055, 380, 130, 0.07, 1, 80), (17_000, 12, 150_000, 5, 0.06, 400, 6, 30_000, 0.5), "1980")
road("box-van", "Box van", "A 3.5 tonne van with a high box body for removals and parcels.", "van", 130, box_van, (2, 0, 0, 1, 20.0, "general", 1, 5, False, 20, 1),
     (1.8, 2.5, 8.0, 110, 2.5, 3.5, 2, 7.5, 22), ("diesel", 0.11, 800, 290, 0.15, 3, 74), (45_000, 10, 350_000, 5, 0.08, 800, 6, 60_000, 0.4), "1980", cargo_t=1.2)
road("campervan", "Camper van", "A van fitted out as a holiday home with a pop-up roof and an awning, seen on every campsite road in summer.", "van", 150, campervan, (4, 0, 0, 1, 1.2, "", 2, 5, False, 0, 1),
     (2.0, 2.5, 8.0, 100, 2.6, 3.5, 2, 6.7, 25), ("diesel", 0.09, 900, 240, 0.12, 3, 72), (60_000, 15, 300_000, 5, 0.07, 700, 5, 60_000, 0.5), "1965")
road("loaf-van", "Loaf-shaped utility van", "A boxy four-wheel-drive van with a rounded nose, nine seats and a high roof, for field work and for taking people to remote villages.", "van", 100, loaf_van,
     (9, 0, 0, 1, 1.0, "", 3, 5, False, 0, 1), (1.6, 2.5, 8.0, 70, 1.7, 2.7, 2, 6.0, 45), ("petrol", 0.13, 450, 300, 0.1, 3, 77),
     (16_000, 15, 250_000, 5, 0.08, 500, 7, 35_000, 0.5), "1965")
road("tipper", "Tipper lorry", "A three-axle tipping lorry for sand, gravel and spoil, 26 tonnes.", "lorry", 90, tipper, (1, 0, 0, 1, 16.0, "bulk", 1, 5, False, 20, 1),
     (1.0, 2.0, 6.0, 280, 11.0, 26.0, 3, 10.0, 18), ("diesel", 0.33, 1000, 880, 0.45, 12, 80), (140_000, 12, 800_000, 5, 0.14, 3500, 5, 70_000, 0.4), "1960", cargo_t=15.0)
road("curtainsider-artic", "Curtain-sided articulated lorry", "A tractor unit with a curtain-sided semi-trailer for pallets, loaded from the side, 40 tonnes.", "lorry", 90, curtainsider_artic,
     (1, 0, 0, 1, 90.0, "general", 1, 5, False, 45, 1), (0.8, 1.8, 6.0, 330, 15.0, 40.0, 5, 12.5, 15), ("diesel", 0.32, 3000, 845, 0.5, 15, 80),
     (160_000, 10, 1_200_000, 8, 0.11, 3500, 5, 100_000, 0.3), "1970", cargo_t=25.0)
road("container-artic", "Container lorry, articulated", "A tractor unit with a skeletal semi-trailer carrying a 40 ft container, 40 tonnes.", "lorry", 90, container_artic,
     (1, 0, 0, 1, 67.0, "container", 1, 5, False, 20, 1), (0.8, 1.8, 6.0, 330, 14.5, 40.0, 5, 12.5, 15), ("diesel", 0.33, 3000, 860, 0.5, 15, 80),
     (150_000, 10, 1_200_000, 8, 0.11, 3500, 5, 100_000, 0.3), "1968", cargo_t=26.0)
road("car-transporter", "Car transporter lorry", "An articulated lorry with two open decks for six new cars.", "lorry", 90, car_transporter,
     (1, 0, 0, 1, 60.0, "vehicles", 1, 5, False, 40, 1), (0.8, 1.8, 6.0, 330, 16.0, 40.0, 5, 12.5, 15), ("diesel", 0.33, 3000, 860, 0.5, 15, 80),
     (190_000, 10, 1_200_000, 8, 0.12, 4000, 5, 100_000, 0.3), "1965", cargo_t=14.0)
road("dump-truck", "Cab-over dump truck", "A rugged cab-over three-axle dump truck for quarries, building sites and bad roads, 25 tonnes.", "lorry", 80, dump_truck,
     (1, 0, 0, 1, 14.0, "bulk", 1, 5, False, 20, 1), (0.9, 2.0, 6.0, 240, 12.0, 25.0, 3, 10.5, 25), ("diesel", 0.38, 800, 1000, 0.5, 14, 82),
     (95_000, 15, 700_000, 5, 0.16, 3500, 6, 50_000, 0.4), "1969", cargo_t=13.0)
# Livestock (#1365): a three-axle trailer 14.0 m long and 2.55 m wide of 11.8 to 13.0 t with two decks for cattle, as sold
# today (companjen-bedrijfswagens.nl, "SBA 31"), behind a tractor of 7.6 t (an estimate): under 40 t they carry 20 t. The
# year, the height and the other figures are estimates. A real one's front is rounded to keep within 2.04 m of the kingpin
# (Directive 96/53/EC); drawn square, its corners clear the cab.
road("livestock-artic-14m", "Livestock lorry with 14 m trailer", "A tractor and a 14 m aluminium semi-trailer with two decks of cattle in ten pens and a ramp at its back, 40 tonnes, 20 of them animals.", "other", 90,
     livestock_artic(paint="livery_dark_green", pens=5, kingpin=12.0, front=2.5, cab_length=2.1, liv=dict(body="aluminium", frame="paint_silver", roof="paint_white", ramp="paint_grey")),
     (1, 0, 0, 1, 90.0, "livestock", 1, 5, False, 45, 1), (0.8, 1.8, 6.0, 340, 20.0, 40.0, 6, 12.5, 15), ("diesel", 0.33, 3000, 860, 0.5, 15, 80),
     (210_000, 10, 1_200_000, 8, 0.12, 4500, 5, 90_000, 0.3), "1995", cargo_t=20.0)
road("ladder-fire-engine", "Turntable ladder fire engine", "A three-axle fire engine with a 30 m turntable ladder on its back, for tall buildings.", "fire", 100, ladder_fire_engine,
     (3, 0, 0, 1, 1.0, "water", 2, 3, False, 10, 1), (1.4, 2.5, 6.5, 260, 16.0, 26.0, 3, 11.0, 20), ("diesel", 0.45, 500, 1150, 0.6, 15, 80),
     (700_000, 20, 150_000, 5, 1.1, 9000, 4, 15_000, 0.7), "1930")
road("tow-truck", "Recovery truck", "A yellow recovery truck with a tilting bed and a winch, for breakdowns and crashes.", "other", 110, tow_truck,
     (2, 0, 0, 1, 0, "", 2, 5, False, 0, 1), (1.4, 2.5, 7.0, 200, 6.0, 9.0, 2, 8.0, 20), ("diesel", 0.2, 800, 540, 0.3, 8, 76),
     (95_000, 12, 400_000, 5, 0.1, 2500, 6, 60_000, 0.4), "1960")
road("gritter-plough", "Gritter and snow plough", "A salt-spreading lorry with a snow plough blade on its front, out on winter nights.", "other", 90, gritter_plough,
     (1, 0, 0, 1, 8.0, "bulk", 1, 5, False, 20, 1), (1.0, 2.0, 6.0, 240, 11.0, 18.0, 2, 10.0, 20), ("diesel", 0.35, 600, 930, 0.5, 14, 80),
     (180_000, 15, 300_000, 5, 0.18, 5000, 5, 40_000, 0.5), "1950", cargo_t=7.0)
road("road-sweeper", "Road sweeper", "A small lorry with side brushes and a hopper that sweeps streets and gutters.", "other", 70, road_sweeper,
     (1, 0, 0, 1, 4.0, "refuse", 1, 5, False, 20, 1), (1.0, 2.0, 6.0, 140, 8.0, 12.0, 2, 8.0, 15), ("diesel", 0.3, 400, 800, 0.4, 10, 78),
     (180_000, 12, 250_000, 5, 0.2, 5000, 5, 40_000, 0.5), "1950", cargo_t=4.0)
road("tractor-trailer", "Tractor and trailer", "A farm tractor towing a two-wheel tipping trailer of grain, beet or hay.", "other", 40, tractor_trailer,
     (1, 0, 0, 1, 12.0, "bulk", 1, 5, False, 20, 1), (0.8, 1.5, 4.0, 100, 7.0, 15.0, 4, 8.0, 25), ("diesel", 0.3, 400, 800, 0.4, 14, 82),
     (110_000, 20, 200_000, 5, 0.1, 2500, 5, 30_000, 0.5), "1940", cargo_t=8.0)
road("combine-harvester", "Combine harvester", "A big combine that cuts, threshes and unloads grain in the field, 3.3 m wide, with its header at the front.", "other", 30, combine_harvester,
     (1, 0, 0, 1, 9.0, "bulk", 1, 5, False, 20, 1), (0.5, 1.2, 3.0, 300, 15.0, 22.0, 4, 9.0, 18), ("diesel", 0.9, 400, 2400, 1.5, 35, 84),
     (350_000, 20, 120_000, 8, 0.8, 8000, 5, 20_000, 0.6), "1950", cargo_t=7.0)

# --- Trams: the east and the north ------------------------------------------------------------------------------------
def kw_doors(secs):
    return 3 if len(secs) == 1 else 2


def high_floor(vid, name, desc, gauge, sections, liv, seats, standing, available, W=2.5):
    d = kw_doors(sections)
    tram(EU, vid, name, desc, sections=sections, speed=65, gauge=gauge, power=("600V DC",), W=W, H=3.2, liv=liv, seats=seats, standing=standing,
         doors_per_section=d, step_free=False, available=available, max_units=3, price=round(95_000 * sum(sections), -4))
    cv.VEHICLES[-1]["build"] = lambda m: tram_car(m, sections, W, 3.2, liv, gauge, floor=0.95, doors_per_section=d)


high_floor("eu-tram-high-floor-1435", "High-floor tram, single car, 1435 mm", "A 15 m high-floor tram of the kind built by the thousand for the cities of the east, with three doors a side, 600 V.",
           STANDARD, [15.1], dict(body="livery_red", band="paint_white", lower="paint_white", front="livery_red"), 24, 96, "1960")
high_floor("eu-tram-articulated-1435", "High-floor articulated tram, 1435 mm", "An 18 m high-floor tram of two sections with four doors a side, run alone or coupled in pairs, 600 V.",
           STANDARD, [9.0, 9.0], dict(body="livery_cream", band="livery_red", lower="livery_red", front="livery_red"), 44, 120, "1970")
high_floor("ru-tram-high-floor-1524", "High-floor tram, 1524 mm", "A 15 m high-floor tram for the 1524 mm street track of the east, wider than the standard-gauge one, 600 V.",
           1524, [15.1], dict(body="livery_light_blue", band="paint_white", lower="paint_white", front="livery_light_blue"), 24, 110, "1963", W=2.6)
tram(EU, "eu-tram-low-floor-1435", "Low-floor tram, 30 m, 1435 mm", "A 30 m five-section low-floor tram for the cities that renewed their street railways, 750 V.",
     sections=[7.0, 4.0, 8.0, 4.0, 7.0], speed=70, gauge=STANDARD, W=2.4, liv=dict(body="paint_silver", lower="livery_orange", front="livery_orange"),
     seats=70, standing=130, available="2000")
tram(EU, "fi-tram-1000", "Low-floor tram, metre gauge, 27 m", "A three-section low-floor tram for metre-gauge street track, with a bright interior for the dark winter, 750 V.",
     sections=[8.5, 10.0, 8.5], speed=60, gauge=METRE, W=2.4, liv=dict(body="livery_dark_green", lower="paint_white", front="livery_dark_green"),
     seats=70, standing=95, available="1999", cut=0.75)
