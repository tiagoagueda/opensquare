"""The vehicles of core.region-east-asia (#969): rail, trams, buses and road vehicles.

Not a generator of its own (no main): region_east_asia.py imports it and
writes the pack. Every vehicle is registered through country_vehicles.add
under the pack key EA, so it is drawn and written by the same archetypes
and the same asset.toml writer as the country rolling-stock packs.

These are generic models in the manner of the region's own: the trains of
Korea, Taiwan, Japan's private railways and Mongolia beside the Chinese and
Japanese stock that core.vehicles-china and core.vehicles-japan already
have, the kei cars, cab-over vans and lorries, scooters and three-wheelers
of the region's streets, and its buses (each bus for both traffic sides:
Japan, Hong Kong and Macau drive on the left). No maker's or operator's
names, logos or liveries: the colours are general ones. Figures are
estimates in the manner of the existing packs where the text says so.
Deterministic, original work, MIT. See docs/ASSETS.md.
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS  # noqa: E402
import country_vehicles as cv  # noqa: E402
from country_vehicles import (  # noqa: E402
    CAPE, COUPLER, DC15, DC750, DC600, STANDARD, add, box_loco, emu, freight_loco, high_speed, hood_loco,
    hopper_wagon, livestock_wagon, loft, metro, open_wagon, shunter, side_boxes, tram, underframe, wagon, well_wagon, window_row)
from europe_vehicles import door, livestock_artic, livestock_rigid, slatted_body, spin_wheel, wheels  # noqa: E402

EA = "east-asia"
cv.ISO[EA] = ""  # the pack names no single country: the default axle limit (25 t) holds its stock
AC60 = "25kV 60Hz"   # Korea, Taiwan and western Japan's Shinkansen
RUSSIAN = 1520       # Mongolia's railways

MATERIALS.update({
    "ea_kei_yellow": (0.93, 0.80, 0.42, 0.2, 0.4),
    "ea_mint": (0.55, 0.78, 0.68, 0.2, 0.4),
    "ea_taxi_navy": (0.08, 0.10, 0.20, 0.4, 0.35),
    "ea_school_yellow": (0.98, 0.78, 0.05, 0.2, 0.45),
    "ea_bus_green": (0.18, 0.55, 0.30, 0.2, 0.45),
    "ea_bus_blue": (0.10, 0.36, 0.66, 0.2, 0.45),
    "ea_cream": (0.93, 0.89, 0.78, 0.1, 0.5),
    "ea_aluminium_body": (0.80, 0.81, 0.82, 0.8, 0.3),
})

# Which vehicles are truly national (asset.toml `countries`, #962): on a real map they appear only there.
COUNTRIES = {}
LEFT_HAND = ["JP", "HK", "MO"]                 # the region's countries that drive on the left
RIGHT_HAND = ["CN", "KR", "KP", "TW", "MN"]


def national(vid, *codes):
    COUNTRIES[vid] = list(codes)


# =============================================================================
# Rail
# =============================================================================

# --- High-speed EMU, 25 kV 60 Hz (Korea, Taiwan) ------------------------------
high_speed(EA, "ea-hsr", "High-speed EMU, 25 kV 60 Hz", "An eight-car 320 km/h high-speed unit with power spread along the train, 3.1 m wide, for the 25 kV 60 Hz lines of Korea and Taiwan.",
           cars=8, speed=320, gauge=STANDARD, power=[AC60], W=3.1, H=3.85, nose=8.5, L_end=26.5, L_mid=25.0, seats_end=40, seats_mid=75,
           liv=dict(body="paint_white", band="livery_dark_green", nose="paint_white", roof="paint_grey"), kwh_car=3.4, available="2021",
           mid_name="High-speed EMU, 25 kV 60 Hz, middle car")
national("ea-hsr-end", "KR", "TW")
national("ea-hsr-car", "KR", "TW")

# --- Intercity and commuter units ---------------------------------------------
emu(EA, "ea-intercity-emu", "Intercity electric unit, 180 km/h", "A six-car 180 km/h intercity unit at 25 kV 60 Hz with a raked cab and two doors a side, in the manner of Korea's newer intercity trains.",
    cars=6, speed=180, gauge=STANDARD, power=[AC60], kind="intercity", L=23.5, W=3.15, H=3.95, doors=2, door_w=1.0, ends=("slope", "slope"),
    nose=2.8, liv=dict(body="paint_white", band="ea_bus_blue", front="ea_bus_blue", roof="paint_grey"), seats=64, standing=20, boarding=2.5,
    available="2014")
national("ea-intercity-emu", "KR")
emu(EA, "ea-tilting-express", "Tilting express unit, narrow gauge", "An eight-car tilting express on 1067 mm track at 25 kV 60 Hz, 130 km/h through mountain curves, in the manner of Taiwan's east-coast expresses.",
    cars=8, speed=130, gauge=CAPE, power=[AC60], kind="intercity", L=20.5, W=2.9, H=3.9, doors=1, door_w=1.0, ends=("slope", "slope"), nose=3.2,
    liv=dict(body="paint_white", band="red_paint", front="red_paint", roof="paint_grey"), seats=56, standing=0, boarding=3.0, tilt=5.0,
    available="2007")
national("ea-tilting-express", "TW")
emu(EA, "ea-commuter-dual", "Dual-voltage commuter unit", "A ten-car commuter unit with four doors a side, 3.12 m wide, that runs from 1.5 kV DC city lines onto 25 kV 60 Hz suburban ones, as around Seoul.",
    cars=10, speed=110, gauge=STANDARD, power=[DC15, AC60], L=19.5, W=3.12, H=4.0, doors=4, door_w=1.3,
    liv=dict(body="livery_stainless", band="ea_bus_blue", front="livery_charcoal"), seats=54, standing=106, available="1988")
national("ea-commuter-dual", "KR")
emu(EA, "ea-commuter-cape-ac", "Commuter unit, narrow gauge, 25 kV", "An eight-car three-door commuter unit for 1067 mm lines at 25 kV 60 Hz, 130 km/h, as Taiwan's suburban trains.",
    cars=8, speed=130, gauge=CAPE, power=[AC60], L=20.0, W=2.95, H=3.95, doors=3, door_w=1.3, ends=("slope", "slope"), nose=1.6,
    liv=dict(body="paint_white", band="paint_orange", front="livery_charcoal"), seats=48, standing=110, available="2014")
national("ea-commuter-cape-ac", "TW")
emu(EA, "ea-private-commuter", "Private railway commuter unit", "An 18 m three-door commuter car in maroon and cream, in eight-car trains on standard gauge at 1.5 kV DC, as Japan's private railways run them.",
    cars=8, speed=120, gauge=STANDARD, power=[DC15], L=18.0, W=2.8, H=4.0, doors=3, door_w=1.3,
    liv=dict(body="livery_maroon", band="ea_cream", front="livery_maroon"), seats=48, standing=96, available="1978")
national("ea-private-commuter", "JP")
emu(EA, "ea-regional-dmu", "Regional diesel unit, standard gauge", "A two-car 120 km/h diesel unit with a cab at each end, for branch lines without wires.",
    cars=2, speed=120, gauge=STANDARD, power=[], diesel=True, kind="commuter", L=23.0, W=3.1, H=4.0, doors=2, door_w=1.1, ends=("slope", "slope"),
    nose=1.2, liv=dict(body="paint_white", band="livery_orange", front="livery_orange"), seats=70, standing=60, available="1987")
national("ea-regional-dmu", "KR")

# --- Metro and light metro -----------------------------------------------------
metro(EA, "ea-metro-third-rail", "Heavy metro car, third rail", "One 23.5 m car of a six-car metro train, 3.2 m wide, with four doors a side, 750 V from a third rail, as in Taipei.",
      cars=6, speed=80, gauge=STANDARD, power=[DC750], third_rail=True, L=23.5, W=3.2, H=3.7, doors=4,
      liv=dict(body="livery_stainless", band="ea_bus_blue", front="paint_white"), seats=50, standing=250, empty=37.0, gross=60.0, available="1996")
national("ea-metro-third-rail", "TW")
metro(EA, "ea-light-metro", "Driverless light metro car", "One 12.7 m car of a driverless two-car light metro on standard gauge, 750 V from a third rail.",
      cars=2, speed=80, gauge=STANDARD, power=[DC750], third_rail=True, L=12.7, W=2.65, H=3.6, doors=2, crew=0,
      liv=dict(body="paint_white", band="livery_turquoise", front="livery_turquoise"), seats=24, standing=96, empty=21.0, gross=30.0, available="2011")
national("ea-light-metro", "KR", "TW")

# --- Freight locomotives -------------------------------------------------------
freight_loco(EA, "ea-freight-electric", "Four-axle 25 kV freight locomotive", "A 5 200 kW four-axle electric locomotive for 25 kV 60 Hz main lines, hauling freight and the odd passenger train, 150 km/h.",
             box_loco(20.0, 3.1, 4.3, dict(body="livery_red", band="paint_white", front="paint_grey"), STANDARD, COUPLER, trucks=(2, 2), nose=0.6),
             speed=150, gauge=STANDARD, power=[AC60], kw=5200, mass=88.0, axles=4, per_km=30.0, train=(30, "ea-cement-hopper"), available="2003",
             price=4_500_000)
national("ea-freight-electric", "KR")
freight_loco(EA, "ea-freight-diesel", "Six-axle hood diesel", "A 2 240 kW six-axle diesel-electric with a cab behind a short nose and a long hood, the main-line diesel of Korea and Taiwan.",
             hood_loco(20.3, 3.1, 4.3, dict(body="ea_bus_blue", band="paint_white", roof="ea_bus_blue"), STANDARD),
             speed=120, gauge=STANDARD, power=[], electric=False, kw=2240, mass=132.0, axles=6, per_km=7.0, acc=0.2,
             train=(30, "ea-coal-gondola"), available="1986", price=2_800_000)
freight_loco(EA, "ea-1520-diesel", "Six-axle diesel, 1520 mm", "A 3 280 kW six-axle road diesel with a wide cab on 1520 mm track, for the long freight trains across the steppe of Mongolia.",
             hood_loco(22.3, 3.2, 4.9, dict(body="paint_grey", band="livery_red", roof="paint_grey"), RUSSIAN),
             speed=120, gauge=RUSSIAN, power=[], electric=False, kw=3280, mass=138.0, axles=6, per_km=9.0, acc=0.15, available="2009",
             price=3_200_000, range_km=2000)
national("ea-1520-diesel", "MN")
freight_loco(EA, "ea-shunter", "End-cab diesel shunter", "A 1 470 kW six-axle diesel-hydraulic shunter with its cab at one end, for yards and transfer runs.",
             shunter(16.4, 3.2, 4.3, dict(body="livery_orange", front="yellow_paint", band="paint_white"), STANDARD, COUPLER, trucks=(3, 3), r=0.52),
             speed=80, gauge=STANDARD, power=[], electric=False, kw=1470, mass=135.0, axles=6, per_km=4.0, available="1982",
             acc=0.3, price=1_900_000, max_units=2, turn=60.0)
national("ea-shunter", "CN")

# --- Wagons --------------------------------------------------------------------
wagon(EA, "ea-cement-hopper", "Cement hopper wagon", "A four-axle covered hopper for cement and fly ash, filled through roof hatches and emptied by air.",
      hopper_wagon(13.5, 3.0, 1.1, 3.8, STANDARD, COUPLER, dict(body="paint_grey", roof="paint_grey", rim="paint_black"), covered=True, chutes=2, r=0.42, spacing=1.83),
      speed=85, gauge=STANDARD, tare=21.0, payload=54.0, kind="bulk", m3=50.0, loading=25, available="1975", units=40, price=90_000)  # figures: estimate
national("ea-cement-hopper", "KR")
wagon(EA, "ea-coal-gondola", "80 t heavy-haul gondola", "A 12 m aluminium-bodied open wagon of 80 t for coal on the heavy-haul lines, turned upside down by rotary dumpers at the port.",
      open_wagon(12.0, 3.18, 1.08, 3.79, STANDARD, COUPLER, dict(body="ea_aluminium_body", floor="paint_black", stakes="paint_grey", heap="load_coal"),
                 stakes=5, r=0.42, spacing=1.83, inset=2.3),
      speed=100, gauge=STANDARD, tare=20.0, payload=80.0, kind="bulk", m3=88.0, loading=12, available="2002", units=120, price=70_000)  # figures: estimate
national("ea-coal-gondola", "CN")
wagon(EA, "ea-double-stack-well", "Double-stack container wagon", "A well wagon carrying two containers one on the other, for the double-stack lines built with tall clearances.",
      well_wagon(19.5, 2.95, STANDARD, (12.19, 2.59, cv.BOXES[6]), (12.19, 2.9, cv.BOXES[0])),
      speed=120, gauge=STANDARD, tare=22.0, payload=60.0, kind="container", m3=145.0, loading=20, available="2004", units=50, price=120_000)  # figures: estimate
national("ea-double-stack-well", "CN")

# Livestock (#1365). What they carry is what stands on the floor, cattle at 0.6 t (docs/ASSETS.md, "Livestock vehicles").
# China: the J6, a wagon for live cattle developed in 1986, generally of two decks, with ventilation, water and a room for the
# attendants: 24.6 t empty, 16.6 t of load, 100 km/h (trainfanz.com, h-col-1660). 17.94 m is the length of the car carriers
# made from idle J5 and J6 wagons (bbs.hasea.com, thread 205113, read in a search extract); such conversions were allowed from 2004
# (trainfanz.com, h-col-912), which stands here for the year it was no longer had. The volume is the J5's, 104.5 m3
# (h-col-910). Estimates: the width, the height, the bogies' places, the room's size, the colour, the price and the loading time.
def cattle_wagon_j6(m):
    L, W, deck, H, end, room = 17.94, 3.1, 1.12, 4.6, 0.95, 2.3
    underframe(m, L, W, deck, STANDARD, COUPLER, inset=2.9, r=0.42, spacing=1.75)
    a, b, z1 = -L / 2 + end, -L / 2 + end + room, L / 2 - end
    slatted_body(m, W, b + 0.01, z1, deck + 0.08, H, dict(body="livery_dark_green", frame="paint_black", roof="paint_grey"), decks=2, pens=3,
                 door=((b + z1) / 2, 1.6))
    # The attendants' room at one end: closed, with a door and a window a side.
    m.box("livery_dark_green", -W / 2 + 0.04, W / 2 - 0.04, deck, H - 0.1, a, b)
    m.taper("paint_grey", W - 0.08, W - 0.38, H - 0.1, H, a, b, a, b)
    side_boxes(m, "paint_grey", W - 0.04, deck + 0.1, deck + 2.05, a + 0.2, a + 0.95, proud=0.02)
    side_boxes(m, "glass", W - 0.04, deck + 1.2, deck + 1.9, a + 1.2, a + 2.0, proud=0.02)


wagon(EA, "ea-cattle-wagon", "Double-deck cattle wagon", "A four-axle wagon with two slatted decks for 27 cattle, 17 tonnes, and a room at one end for the attendants who ride with them.",
      cattle_wagon_j6,
      speed=100, gauge=STANDARD, tare=24.6, payload=16.6, kind="livestock", m3=104.5, loading=60, available="1986", discontinued="2004", units=40, price=110_000)
national("ea-cattle-wagon", "CN")
# Japan: the KA 3000, 150 built in 1954 and 1955 and 199 made from the KA 2000, all gone by 1977: 8.2 m long and 2.763 m wide,
# 3.56 m high, axles 4.2 m apart, a hold of 7.35 by 2.3 m and 37.2 m3 with a middle door of 1.5 m each side, 8.7 t empty and rated for 12 t, 75 km/h,
# 15 beef cattle, black (ja.wikipedia.org, the type's own article). Estimates: the floor's height, the price, the loading time.
wagon(EA, "ea-cattle-wagon-1067", "Cattle wagon, narrow gauge", "A short black four-wheeled wagon with slatted sides for 15 beef cattle, 9 tonnes, on 1067 mm track, the last of its kind in Japan.",
      livestock_wagon(8.2, 2.763, 1.05, 3.56, CAPE, COUPLER, dict(body="paint_black", frame="paint_grey", door="paint_black", roof="paint_grey"), pens=2, end=0.4, axles=1,
                      inset=2.0, r=0.43),
      speed=75, gauge=CAPE, tare=8.7, payload=9.0, kind="livestock", m3=37.2, loading=20, axles=2, available="1954", discontinued="1977", units=45, price=50_000)
national("ea-cattle-wagon-1067", "JP")


# =============================================================================
# Trams
# =============================================================================

def classic_tram(m):
    """A high-floor bogie tram of the post-war kind: a box body with a three-step entrance, a Z-pantograph."""
    L, W, H, floor = 12.5, 2.3, 3.8, 0.85
    hl = L / 2
    liv = dict(body="ea_cream", lower="livery_green", front="livery_green", roof="paint_grey")
    cv.body(m, -hl + 0.6, hl - 0.6, W, floor, H, liv)
    for sgn in (1, -1):
        z = sgn * (hl - 0.6)
        loft(m, liv["front"], z, W - 0.04, floor - 0.1, H - 0.35, sgn * hl, W - 0.5, floor, H - 0.55)
        a, b = sorted((sgn * (hl - 0.58), sgn * (hl - 0.05)))
        m.box("glass", -W / 2 + 0.3, W / 2 - 0.3, floor + 1.0, H - 0.65, a, b)
        for sx in (-1, 1):
            m.box("trim_white", sx * 0.65 - 0.1, sx * 0.65 + 0.1, floor + 0.3, floor + 0.45, *sorted((sgn * hl, sgn * (hl + 0.03))))
    gaps = [(hl - 2.6, hl - 0.9), (-0.85, 0.85)]
    window_row(m, W, -hl + 1.2, hl - 1.0, floor + 0.85, H - 0.75, gaps, pane=1.1)
    cv.doors_both_sides(m, W, [hl - 1.75, 0.0], 1.0, 0.35, floor + 1.95, sides=(-1,))
    for z in (-hl + 3.0, hl - 3.0):
        cv.bogie_at(m, z, STANDARD, 0.33, 1.65)
    cv.pantograph(m, 0.0, H, H + 0.9)
    cv.split(m, [], [[hl - 3.0, -hl + 3.0]])  # in one piece, both bogies on the track (#1330)


add(EA, "ea-classic-tram", "Classic city tram", "A 12.5 m high-floor bogie tram of the post-war kind, cream and green, still at work on the city lines of Japan: 600 V, a Z-pantograph, doors on one side.",
    "tram", 40, classic_tram,
    seats=26, standing=54, wheelchair=0, doors=2, boarding=2.5, step_free=False, max_units=1, gauge=STANDARD, power=(DC600,), kind="tram", cabs=2,
    acc=1.0, brake=1.1, emergency=2.5, power_kw=120, empty=17.0, gross=23.0, axles=4, turn=15.0, grade=6.0, primary="overhead_wire", per_km=1.3,
    price=1_200_000, life_y=50, life_km=2_500_000, maint_km=1.4, maint_y=20_000, mdbf=15_000, noise=78, available="1955")
national("ea-classic-tram", "JP")
tram(EA, "ea-lrt-3", "Light rail vehicle, narrow gauge", "A 29.5 m three-section low-floor light rail vehicle on 1067 mm track at 750 V, 70 km/h, in yellow and black, as Japan's newest light rail lines run.",
     sections=[10.6, 8.3, 10.6], speed=70, gauge=CAPE, W=2.65, H=3.6, power=(DC750,), seats=50, standing=110, doors_per_section=2,
     liv=dict(body="paint_white", lower="paint_black", front="ea_school_yellow", roof="paint_grey"), available="2023", cut=0.6)
national("ea-lrt-3", "JP")
tram(EA, "ea-battery-tram", "Catenary-free tram", "A 34 m five-section low-floor tram that charges its batteries and supercapacitors at stops and runs between them with no overhead wire, 70 km/h.",
     sections=[8.2, 4.4, 8.8, 4.4, 8.2], speed=70, gauge=STANDARD, W=2.65, H=3.5, power=(DC750,), seats=60, standing=190,
     liv=dict(body="paint_white", lower="livery_turquoise", front="livery_turquoise", roof="paint_grey"),
     secondary="battery", s_km=3.6, s_range=4, powertrain="dual_mode", available="2014")
national("ea-battery-tram", "CN", "TW")


# =============================================================================
# Buses: each for right-hand traffic and as -lh for left-hand traffic
# =============================================================================

BUS = dict(mode="road", gauge=0, wheelchair=1, crew=1, step_free=True, max_units=1, life_y=15, life_km=900_000, residual=3, growth=4,
           age_share=0.4)


def sided(vid, name, description, build_side, country_codes=(), role="bus", speed=80, **f):
    """A bus for right-hand traffic (doors on the right, -x) and its -lh twin (docs/ASSETS.md, Left-hand traffic)."""
    for side, suffix, extra_name, extra in ((-1, "", "", ""), (1, "-lh", " (left-hand traffic)", " Doors on the left, for driving on the left.")):
        fig = dict(BUS, side="left" if side > 0 else "right")
        fig.update(f)
        add(EA, vid + suffix, name + extra_name, description + extra, role, speed, (lambda s: lambda m: build_side(m, s))(side), **fig)
        if country_codes:
            # Each twin is for the named countries that drive on its side, else for all the region's that do.
            side_codes = LEFT_HAND if side > 0 else RIGHT_HAND
            national(vid + suffix, *([c for c in country_codes if c in side_codes] or side_codes))


def city_bus_ev(m, side):
    cv.bus(m, 12.0, dict(body="paint_white", lower="ea_bus_green"), side=side, W=2.55, H=3.25, n_doors=2)
    m.box("paint_grey", -1.0, 1.0, 3.25, 3.45, -5.2, 2.0)  # battery packs on the roof


sided("ea-city-bus-ev", "Battery city bus", "A 12 m low-entry battery-electric city bus with two doors and its batteries on the roof, the city bus of Chinese cities.",
      city_bus_ev, seats=30, standing=60, doors=2, boarding=2.0, acc=1.4, brake=1.3, emergency=5.0, power_kw=200, empty=13.0, gross=19.5,
      axles=2, turn=11.0, grade=15.0, primary="battery", per_km=1.1, range_km=250, co2=0, noise=66, price=320_000, maint_km=0.25,
      maint_y=2_500, mdbf=20_000, available="2011")


def non_step_bus(m, side):
    cv.bus(m, 10.5, dict(body="paint_white", lower="ea_bus_blue"), side=side, W=2.49, H=3.1, n_doors=2)


sided("ea-non-step-bus", "Non-step city bus", "A 10.5 m low-floor city bus with a front and a middle door, the narrow town bus of Japan's streets.",
      non_step_bus, country_codes=("JP",), seats=27, standing=50, doors=2, boarding=2.5, acc=1.2, brake=1.3, emergency=5.0, power_kw=180,
      empty=9.6, gross=15.5, axles=2, turn=8.3, grade=15.0, primary="diesel", per_km=0.30, range_km=500, secondary="battery", s_km=0, s_range=1,
      powertrain="parallel", co2=795, nox=0.3, pm=8, noise=74, price=250_000, maint_km=0.3, maint_y=3_000, mdbf=15_000, available="1997")


def double_deck(m, side):
    cv.bus(m, 12.8, dict(body="paint_white", lower="red_paint"), side=side, double=True, W=2.55, H=4.4)
    wheels(m, 2.51, (-6.4 + 1.9,), 0.5, 0.3)  # the third axle


sided("ea-double-deck-bus", "Three-axle double-deck bus", "A 12.8 m three-axle double-decker for crowded routes, 140 places on two decks, as Hong Kong runs them.",
      double_deck, country_codes=("HK", "MO", "CN", "KR"), seats=90, standing=50, doors=2, boarding=2.5, acc=1.0, brake=1.3, emergency=5.0,
      power_kw=250, empty=15.0, gross=24.0, axles=3, turn=11.5, grade=12.0, primary="diesel", per_km=0.48, range_km=600, co2=1270, nox=0.4,
      pm=10, noise=76, price=450_000, maint_km=0.45, maint_y=4_000, mdbf=14_000, available="1997")


def minibus(m, side, paint="ea_mint", roof="paint_white"):
    L, W, H = 7.0, 2.0, 2.65
    hl = L / 2
    m.taper(paint, W, W - 0.08, 0.35, H - 0.2, -hl, hl - 1.0, -hl + 0.02, hl - 1.2)
    m.taper(roof, W - 0.08, W - 0.2, H - 0.2, H, -hl + 0.05, hl - 1.2, -hl + 0.1, hl - 1.3)
    loft(m, paint, hl - 1.0, W - 0.02, 0.35, H - 0.45, hl, W - 0.2, 0.4, 1.3)
    loft(m, "glass", hl - 1.02, W - 0.12, 1.3, H - 0.3, hl - 0.25, W - 0.3, 1.25, 1.4)
    window_row(m, W, -hl + 0.4, hl - 1.4, 1.2, H - 0.45, [(hl - 2.4 - 0.55, hl - 2.4 + 0.55)] if side else [], pane=1.0)
    door(m, side * (W / 2 - 0.006), hl - 2.4, 0.9, 0.35, 2.1)
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.7 - 0.12, sx * 0.7 + 0.12, 0.6, 0.75, hl - 0.02, hl + 0.02)
        m.box("red_paint", sx * 0.75 - 0.1, sx * 0.75 + 0.1, 0.7, 0.95, -hl - 0.02, -hl + 0.02)
    m.box("paint_black", -0.6, 0.6, H - 0.4, H - 0.25, hl - 1.25, hl - 1.15)  # route board
    wheels(m, W - 0.02, (-hl + 1.5, hl - 1.3), 0.37, 0.22)


sided("ea-minibus", "Public light bus", "A 19-seat minibus with a high roof and one door, the shared route minibus and village bus of Hong Kong and Korea.",
      minibus, seats=19, standing=0, doors=1, boarding=3.0, step_free=False, acc=1.6, brake=2.0, emergency=6.5, power_kw=110, empty=4.2,
      gross=6.0, axles=2, turn=7.0, grade=18.0, primary="diesel", per_km=0.14, range_km=600, co2=370, nox=0.2, pm=4, noise=72,
      price=90_000, maint_km=0.12, maint_y=1_500, mdbf=30_000, available="1970")


def kindergarten_bus(m, side):
    minibus(m, side, paint="ea_school_yellow", roof="ea_school_yellow")
    for sx in (-1, 1):
        m.box("red_paint", sx * 0.45 - 0.08, sx * 0.45 + 0.08, 2.4, 2.56, 3.1, 3.22)  # warning lamps over the windscreen


sided("ea-kindergarten-bus", "Kindergarten bus", "A yellow 25-seat children's bus that collects pupils for kindergartens and after-school academies, with warning lamps front and back.",
      kindergarten_bus, country_codes=("JP", "KR", "CN", "TW"), seats=25, standing=0, doors=1, boarding=4.0, step_free=False, acc=1.4, brake=2.0,
      emergency=6.0, power_kw=110, empty=4.4, gross=6.2, axles=2, turn=7.0, grade=18.0, primary="diesel", per_km=0.14, range_km=600, co2=370,
      nox=0.2, pm=4, noise=72, price=95_000, maint_km=0.12, maint_y=1_500, mdbf=30_000, available="1985")


def express_coach(m, side):
    L, W, H = 12.0, 2.5, 3.6
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.4, H - 0.15, -hl, hl - 0.15, -hl + 0.05, hl - 0.4)
    m.taper("paint_grey", W - 0.06, W - 0.4, H - 0.15, H, -hl + 0.1, hl - 0.5, -hl + 0.3, hl - 0.8)
    side_boxes(m, "ea_bus_blue", W, 0.45, 1.25, -hl + 0.1, hl - 0.2, proud=0.004)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.2, H - 0.3, hl - 0.18, hl + 0.01)
    window_row(m, W, -hl + 0.6, hl - 0.4, 1.85, H - 0.35, [(hl - 1.8, hl - 0.8)], pane=1.6)
    door(m, side * (W / 2 - 0.006), hl - 1.3, 0.85, 0.5, 2.6)
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.85 - 0.15, sx * 0.85 + 0.15, 0.7, 0.85, hl - 0.03, hl + 0.02)
        m.box("red_paint", sx * 0.95 - 0.1, sx * 0.95 + 0.1, 0.8, 1.2, -hl - 0.02, -hl + 0.02)
    for z in (-hl + 3.5, 0.5):  # luggage lockers between the axles
        side_boxes(m, "paint_black", W, 0.5, 1.15, z - 1.2, z + 1.2, proud=0.006)
    wheels(m, W - 0.04, (-hl + 2.6, -hl + 3.9, hl - 2.4), 0.5, 0.3)


sided("ea-coach", "High-deck express coach", "A 12 m three-axle high-deck coach with 43 reclining seats and lockers under the floor, for the express routes between cities.",
      express_coach, role="coach", speed=100, seats=43, standing=0, doors=1, boarding=4.0, step_free=False, acc=1.0, brake=2.0, emergency=6.0,
      power_kw=320, empty=13.5, gross=19.0, axles=3, turn=11.5, grade=18.0, primary="diesel", per_km=0.29, range_km=1400, co2=770, nox=0.4,
      pm=10, noise=77, price=330_000, maint_km=0.2, maint_y=4_000, mdbf=40_000, available="1990")


# =============================================================================
# Road vehicles
# =============================================================================

CAR = dict(mode="road", gauge=0, seats=4, standing=0, crew=1, doors=2, boarding=6.0, max_units=1, acc=2.6, brake=3.0, emergency=9.0,
           axles=2, turn=5.0, grade=30.0, life_y=15, life_km=200_000, residual=5, maint_km=0.05, maint_y=450, growth=6, mdbf=60_000,
           age_share=0.5, noise=68)
LORRY = dict(mode="road", gauge=0, seats=1, standing=0, crew=1, doors=1, boarding=6.0, max_units=1, acc=1.2, brake=2.0, emergency=6.5,
             axles=2, turn=8.0, grade=20.0, primary="diesel", life_y=12, life_km=800_000, residual=5, maint_km=0.12, maint_y=2_500, growth=5,
             mdbf=80_000, age_share=0.4, noise=78)


def road(vid, name, description, role, speed, build, base, **f):
    add(EA, vid, name, description, role, speed, build, **dict(base, **f))


def tall_car(m, L, W, H, paint, bonnet=0.75, roof=None, rear_slope=0.08, sliding=False):
    """A tall-roofed car of the kei and people-carrier kind: a short bonnet, an upright glasshouse and a near-vertical back."""
    hl = L / 2
    r = 0.29 if L < 3.5 else 0.32
    sill, belt = 0.25, 0.95
    m.taper(paint, W, W, sill, belt, -hl, hl, -hl + 0.04, hl - 0.15)
    front_glass = hl - bonnet
    m.taper(paint, W - 0.04, W - 0.1, belt, H - 0.08, -hl + 0.03, front_glass, -hl + 0.03 + rear_slope, front_glass - 0.55)
    m.taper(roof or paint, W - 0.1, W - 0.14, H - 0.08, H, -hl + 0.03 + rear_slope, front_glass - 0.55, -hl + 0.08 + rear_slope, front_glass - 0.6)
    loft(m, "glass", front_glass + 0.01, W - 0.14, belt + 0.02, belt + 0.03, front_glass - 0.54, W - 0.18, H - 0.12, H - 0.1)
    span = (front_glass - 0.6) - (-hl + 0.15)
    n = 3 if L > 4.2 else 2
    for k in range(n):
        a = -hl + 0.2 + span * k / n
        side_boxes(m, "glass", W - 0.06, belt + 0.06, H - 0.2, a + 0.06, a + span / n - 0.06, proud=0.012)
    m.box("glass", -W / 2 + 0.15, W / 2 - 0.15, belt + 0.08, H - 0.2, -hl + 0.02, -hl + 0.05)
    if sliding:  # the sliding door's rail along the back quarter
        side_boxes(m, "paint_black", W, belt - 0.02, belt + 0.02, -hl + 0.3, -0.2, proud=0.01)
    for sx in (-1, 1):
        m.box("trim_white", sx * (W / 2 - 0.22) - 0.12, sx * (W / 2 - 0.22) + 0.12, 0.62, 0.74, hl - 0.03, hl + 0.01)
        m.box("red_paint", sx * (W / 2 - 0.12) - 0.08, sx * (W / 2 - 0.12) + 0.08, 0.75, 1.15, -hl - 0.01, -hl + 0.03)
    wheels(m, W, (-hl + r + 0.35, hl - r - 0.4), r, 0.19)


def kei_car(m):
    tall_car(m, 3.395, 1.475, 1.75, "ea_kei_yellow", bonnet=0.62, roof="paint_white")


road("ea-kei-car", "Kei car", "A tall-roofed light car of 660 cc, no longer than 3.4 m nor wider than 1.48 m, Japan's commonest new car.",
     "car", 140, kei_car, CAR, power_kw=47, empty=0.85, gross=1.2, turn=4.4, primary="petrol", per_km=0.045, range_km=600, co2=104,
     nox=0.02, pm=1, price=12_000, cargo_m3=0.2, available="1998")
national("ea-kei-car", "JP")


def kei_truck(m):
    L, W = 3.395, 1.475
    hl = L / 2
    m.taper("paint_white", W, W, 0.3, 1.0, hl - 1.25, hl, hl - 1.25, hl - 0.05)
    m.taper("paint_white", W - 0.04, W - 0.12, 1.0, 1.8, hl - 1.25, hl - 0.05, hl - 1.2, hl - 0.4)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.05, 1.65, hl - 0.12, hl - 0.03)
    side_boxes(m, "glass", W - 0.04, 1.08, 1.65, hl - 1.1, hl - 0.4, proud=0.01)
    m.box("paint_grey", -W / 2, W / 2, 0.55, 0.65, -hl, hl - 1.3)  # the bed's floor
    for sx in (-1, 1):
        m.box("paint_white", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.65, 1.0, -hl, hl - 1.3)  # drop sides
    m.box("paint_white", -W / 2, W / 2, 0.65, 1.0, -hl, -hl + 0.04)
    m.box("paint_black", -W / 2 + 0.05, W / 2 - 0.05, 1.0, 1.35, hl - 1.33, hl - 1.28)  # guard behind the cab
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.5 - 0.1, sx * 0.5 + 0.1, 0.6, 0.72, hl - 0.02, hl + 0.01)
    wheels(m, W, (-hl + 0.75, hl - 0.75), 0.27, 0.17)


road("ea-kei-truck", "Kei truck", "A 660 cc light pickup with drop sides and a cab over the front wheels, the farmer's and tradesman's lorry of Japan, 350 kg.",
     "van", 120, kei_truck, CAR, seats=2, power_kw=39, empty=0.8, gross=1.3, turn=3.6, grade=30.0, primary="petrol", per_km=0.05, range_km=550,
     co2=116, nox=0.03, pm=1, price=10_000, cargo_t=0.35, cargo_m3=1.6, cargo_kind="general", loading=3, available="1998")
national("ea-kei-truck", "JP")


def micro_ev(m):
    tall_car(m, 2.92, 1.49, 1.62, "ea_mint", bonnet=0.45, roof="paint_white", rear_slope=0.05)


road("ea-micro-ev", "Micro electric car", "A 2.9 m two-door battery car for four, sold by the million in Chinese towns, 100 km/h and about 170 km on a charge.",
     "car", 100, micro_ev, CAR, power_kw=20, empty=0.7, gross=1.0, turn=4.0, acc=1.8, primary="battery", per_km=0.1, range_km=170, co2=0,
     nox=0, pm=0, noise=60, price=5_000, cargo_m3=0.1, available="2020")
national("ea-micro-ev", "CN")


def saloon_lwb(m):
    from europe_vehicles import car
    car(m, 4.95, 1.86, 1.47, "paint_black", "saloon")


road("ea-saloon", "Long-wheelbase saloon", "A mid-size four-door saloon stretched for room in the back seat, where its owner sits.",
     "car", 210, saloon_lwb, CAR, seats=4, power_kw=120, empty=1.55, gross=2.05, turn=5.8, acc=3.0, primary="petrol", per_km=0.065,
     range_km=800, co2=150, nox=0.03, pm=1, price=30_000, cargo_m3=0.5, available="2010")


def ev_suv(m):
    from europe_vehicles import car
    car(m, 4.65, 1.88, 1.68, "paint_silver", "estate", roof="paint_black")
    m.box("paint_black", -0.95, 0.95, 0.28, 0.4, -2.33, 2.33)  # cladding


road("ea-suv", "Electric crossover", "A battery-electric crossover of 4.65 m, the family car of the 2020s from Shenzhen to Seoul.",
     "car", 180, ev_suv, CAR, power_kw=150, empty=1.95, gross=2.4, turn=5.7, acc=3.5, primary="battery", per_km=0.16, range_km=480, co2=0,
     nox=0, pm=0, noise=62, price=32_000, cargo_m3=0.55, available="2018")


def minivan(m):
    tall_car(m, 4.7, 1.7, 1.87, "paint_white", bonnet=0.95, roof="paint_white", sliding=True)


road("ea-minivan", "Box people carrier", "A tall box-shaped people carrier with sliding side doors and eight seats, the family car of Japan.",
     "car", 170, minivan, CAR, seats=7, power_kw=110, empty=1.6, gross=2.25, turn=5.5, primary="petrol", per_km=0.07, range_km=650,
     secondary="battery", s_km=0, s_range=2, powertrain="parallel", co2=120, nox=0.02, pm=1, price=28_000, cargo_m3=0.6, available="2005")
national("ea-minivan", "JP")


def taxi_tall(m):
    tall_car(m, 4.4, 1.7, 1.75, "ea_taxi_navy", bonnet=0.95)
    m.box("paint_white", -0.22, 0.22, 1.75, 1.95, 0.35, 0.55)  # the roof lamp
    m.box("light_warm", -0.18, 0.18, 1.78, 1.92, 0.34, 0.56)
    side_boxes(m, "yellow_paint", 1.7, 0.78, 0.84, -2.15, 2.1, proud=0.006)


road("ea-taxi-tall", "Tall taxi", "A purpose-built tall LPG hybrid taxi with a sliding rear door and a lamp on the roof, as in Tokyo's new taxi fleet.",
     "taxi", 160, taxi_tall, CAR, power_kw=74, empty=1.4, gross=1.9, turn=5.3, primary="lpg", per_km=0.06, range_km=700,
     secondary="battery", s_km=0, s_range=2, powertrain="parallel", co2=110, nox=0.02, pm=1, price=30_000, life_y=7, life_km=500_000,
     maint_km=0.06, maint_y=600, cargo_m3=0.4, available="2017")
national("ea-taxi-tall", "JP")


def taxi_saloon(m):
    from europe_vehicles import car
    car(m, 4.7, 1.8, 1.47, "paint_orange", "saloon", roof="paint_white")
    m.box("paint_white", -0.3, 0.3, 1.47, 1.65, -0.2, 0.15)
    m.box("light_warm", -0.25, 0.25, 1.5, 1.62, -0.21, 0.16)


road("ea-taxi-saloon", "Saloon taxi", "A mid-size saloon in two-tone taxi paint with a roof sign, the taxi of Seoul, Taipei and the Chinese cities.",
     "taxi", 180, taxi_saloon, CAR, power_kw=110, empty=1.45, gross=1.95, turn=5.6, primary="lpg", per_km=0.08, range_km=600, co2=130,
     nox=0.02, pm=1, price=22_000, life_y=7, life_km=500_000, maint_km=0.06, maint_y=600, cargo_m3=0.45, available="2005")


TWO = dict(mode="road", gauge=0, seats=2, standing=0, crew=1, doors=0, boarding=4.0, max_units=1, acc=2.5, brake=3.5, emergency=7.0,
           axles=2, turn=2.5, grade=30.0, life_y=12, life_km=80_000, residual=5, maint_km=0.03, maint_y=150, growth=6, mdbf=40_000,
           age_share=0.5, noise=72)


def scooter(m, paint="paint_white"):
    r = 0.25
    for z in (-0.62, 0.6):
        spin_wheel(m, "tyre", 0, r, z, r, 0.12, seg=12)
    m.taper(paint, 0.42, 0.34, 0.3, 0.75, -0.85, -0.1, -0.75, -0.2)   # the engine cowl under the seat
    m.box("paint_black", -0.15, 0.15, 0.75, 0.83, -0.75, -0.1)        # seat
    m.box(paint, -0.18, 0.18, 0.28, 0.36, -0.15, 0.4)                 # the step-through floorboard
    m.taper(paint, 0.42, 0.34, 0.3, 1.0, 0.4, 0.62, 0.42, 0.55)       # front shield
    m.beam("steel", (0, r, 0.6), (0, 1.05, 0.5), 0.05)
    m.beam("paint_black", (-0.33, 1.05, 0.5), (0.33, 1.05, 0.5), 0.03)
    m.box("trim_white", -0.06, 0.06, 0.88, 0.96, 0.6, 0.64)


road("ea-scooter", "125 cc scooter", "A step-through scooter with a shield and a floorboard, the everyday transport of Taipei and of every city of the region.",
     "motorcycle", 95, scooter, TWO, power_kw=7, empty=0.12, gross=0.28, primary="petrol", per_km=0.022, range_km=200, co2=51, nox=0.05,
     pm=2, price=2_500, available="1985")


def step_through(m):
    r = 0.3
    for z in (-0.6, 0.62):
        spin_wheel(m, "tyre", 0, r, z, r, 0.09, seg=12)
    m.beam("ea_bus_green", (0, 0.45, -0.4), (0, 0.85, 0.55), 0.09)       # the spine of the step-through frame
    m.taper("ea_bus_green", 0.3, 0.26, 0.6, 0.92, 0.35, 0.62, 0.38, 0.55)  # leg shield
    m.taper("paint_silver", 0.28, 0.24, 0.3, 0.5, -0.4, 0.05, -0.35, 0.0)  # engine
    m.box("paint_black", -0.13, 0.13, 0.75, 0.82, -0.55, -0.15)          # seat
    m.box("paint_black", -0.22, 0.22, 0.8, 0.84, -0.95, -0.55)           # rear carrier
    m.box("red_paint", -0.2, 0.2, 0.84, 1.24, -0.95, -0.58)              # the delivery box
    m.beam("steel", (0, r, 0.62), (0, 1.0, 0.52), 0.04)
    m.beam("paint_black", (-0.3, 1.0, 0.52), (0.3, 1.0, 0.52), 0.03)


road("ea-step-through", "Delivery motorbike", "A 110 cc step-through motorbike with a box on its carrier, the delivery and postal machine of Japan and of most of Asia.",
     "motorcycle", 90, step_through, TWO, seats=1, power_kw=6, empty=0.1, gross=0.25, primary="petrol", per_km=0.016, range_km=250,
     co2=37, nox=0.04, pm=2, price=2_200, cargo_t=0.03, cargo_m3=0.06, cargo_kind="parcels", loading=1, available="1960")


def cargo_tricycle(m):
    L, W = 3.0, 1.1
    hl = L / 2
    spin_wheel(m, "tyre", 0, 0.25, hl - 0.35, 0.25, 0.1, seg=12)
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * 0.45, 0.25, -hl + 0.55, 0.25, 0.1, seg=12)
    m.taper("ea_bus_blue", 0.9, 0.85, 0.35, 1.4, hl - 0.9, hl - 0.1, hl - 0.85, hl - 0.25)  # the rider's cabin
    m.box("glass", -0.38, 0.38, 0.95, 1.35, hl - 0.13, hl - 0.08)
    m.taper("ea_bus_blue", 0.85, 0.7, 1.4, 1.55, hl - 0.9, hl - 0.25, hl - 0.85, hl - 0.3)
    m.box("paint_grey", -W / 2, W / 2, 0.45, 0.55, -hl, hl - 0.95)   # bed
    for sx in (-1, 1):
        m.box("ea_bus_blue", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 0.55, 0.85, -hl, hl - 0.95)
    m.box("ea_bus_blue", -W / 2, W / 2, 0.55, 0.85, -hl, -hl + 0.04)
    m.box("trim_white", -0.08, 0.08, 0.7, 0.8, hl - 0.11, hl - 0.07)


road("ea-cargo-tricycle", "Electric cargo tricycle", "A battery three-wheeler with a small cab and a drop-side bed, which carries half a tonne of produce, parcels and building materials through Chinese towns.",
     "van", 45, cargo_tricycle, TWO, seats=1, doors=0, power_kw=1.5, empty=0.3, gross=0.85, acc=1.2, turn=3.5, grade=15.0, axles=2,
     primary="battery", per_km=0.04, range_km=80, co2=0, nox=0, pm=0, noise=55, price=1_500, cargo_t=0.5, cargo_m3=1.8, cargo_kind="general",
     loading=3, available="2005")
national("ea-cargo-tricycle", "CN")


def cab_over(m, W, z_front, depth, H, paint, low=0.55, glass_top=None):
    """A flat-fronted cab over the front axle, its front at z_front."""
    z0 = z_front - depth
    m.taper(paint, W, W - 0.04, low, H, z0, z_front, z0, z_front - 0.12)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, H * 0.55, (glass_top or H - 0.18), z_front - 0.14, z_front - 0.09)
    side_boxes(m, "glass", W - 0.02, H * 0.56, (glass_top or H - 0.2), z_front - depth * 0.55, z_front - 0.25, proud=0.01)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, low, low + 0.25, z_front - 0.04, z_front + 0.02)  # bumper
    for sx in (-1, 1):
        m.box("trim_white", sx * (W / 2 - 0.25) - 0.12, sx * (W / 2 - 0.25) + 0.12, low + 0.3, low + 0.42, z_front - 0.03, z_front + 0.01)
        m.box("paint_black", sx * (W / 2 + 0.02) - 0.02, sx * (W / 2 + 0.2), H * 0.55, H * 0.75, z_front - 0.4, z_front - 0.35)  # mirrors


def cab_over_van(m):
    L, W, H = 4.7, 1.7, 1.98
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.3, H, -hl, hl, -hl + 0.02, hl - 0.15)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.05, H - 0.15, hl - 0.15, hl - 0.1)
    side_boxes(m, "glass", W - 0.04, 1.05, H - 0.2, hl - 1.0, hl - 0.25, proud=0.01)
    side_boxes(m, "paint_black", W, 1.0, 1.04, -1.2, 0.8, proud=0.01)  # the sliding door's rail
    m.box("glass", -W / 2 + 0.15, W / 2 - 0.15, 1.1, H - 0.2, -hl - 0.01, -hl + 0.02)
    m.box("paint_grey", -W / 2, W / 2, 0.3, 0.5, hl - 0.03, hl + 0.02)
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.6 - 0.12, sx * 0.6 + 0.12, 0.6, 0.72, hl - 0.02, hl + 0.02)
        m.box("red_paint", sx * 0.75 - 0.08, sx * 0.75 + 0.08, 0.6, 0.95, -hl - 0.02, -hl + 0.01)
    wheels(m, W, (-hl + 1.0, hl - 0.85), 0.32, 0.2)


road("ea-cab-over-van", "Cab-over van", "A 4.7 m van with its cab over the front wheels, a sliding side door and a tonne of room, the workhorse of every trade in the region.",
     "van", 150, cab_over_van, CAR, seats=3, power_kw=100, empty=1.9, gross=3.0, turn=5.2, acc=2.0, grade=25.0, primary="diesel", per_km=0.09,
     range_km=800, co2=238, nox=0.12, pm=3, noise=72, price=28_000, life_km=300_000, maint_km=0.07, maint_y=700, cargo_t=1.0, cargo_m3=6.0,
     cargo_kind="parcels", loading=10, available="2004")


def light_truck(m):
    L, W = 5.1, 1.74
    hl = L / 2
    cab_over(m, W, hl, 1.6, 1.97, "ea_bus_blue", low=0.45)
    m.box("paint_grey", -0.35, 0.35, 0.4, 0.6, -hl + 0.2, hl - 1.6)
    m.box("paint_grey", -W / 2, W / 2, 0.75, 0.82, -hl, hl - 1.7)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.82, 1.2, -hl, hl - 1.7)
    m.box("paint_silver", -W / 2, W / 2, 0.82, 1.2, -hl, -hl + 0.04)
    m.box("paint_black", -W / 2 + 0.05, W / 2 - 0.05, 0.82, 1.7, hl - 1.72, hl - 1.67)
    wheels(m, W, (-hl + 1.2, hl - 0.55), 0.3, 0.2)


road("ea-light-truck", "One-tonne drop-side truck", "A one-tonne cab-over light truck with a steel drop-side bed, everywhere in Korean and Japanese towns.",
     "van", 140, light_truck, LORRY, seats=3, doors=2, power_kw=97, empty=1.8, gross=3.1, turn=5.3, acc=1.8, per_km=0.1, range_km=600,
     co2=265, nox=0.15, pm=4, noise=74, price=20_000, life_km=350_000, maint_km=0.07, maint_y=800, cargo_t=1.0, cargo_m3=4.4,
     cargo_kind="general", loading=5, available="2004")
national("ea-light-truck", "KR", "JP")


def wing_lorry(m):
    L, W = 8.5, 2.49
    hl = L / 2
    cab_over(m, W, hl, 1.9, 2.75, "paint_white")
    m.box("paint_grey", -0.45, 0.45, 0.55, 0.9, -hl + 0.3, hl - 1.9)
    m.box("paint_silver", -W / 2, W / 2, 1.0, 1.15, -hl, hl - 2.0)
    for sx in (-1, 1):  # the gull-wing sides: each hinged at the ridge, lifted at the dock (hinge-z)
        x0, x1 = sorted((sx * W / 2, sx * (W / 2 - 0.05)))
        wing = m.child("hinge-z" + ("+" if sx > 0 else "-") + "100", (0.0, 3.4, 0.0))
        wing.box("paint_silver", x0, x1, -2.25, 0.0, -hl, hl - 2.0)
        wing.box("paint_silver", *sorted((0.0, sx * W / 2)), -0.05, 0.0, -hl, hl - 2.0)
    m.box("paint_grey", -W / 2, W / 2, 1.15, 3.4, -hl, -hl + 0.05)
    m.box("paint_grey", -W / 2, W / 2, 1.15, 3.4, hl - 2.05, hl - 2.0)
    m.box("paint_grey", -0.1, 0.1, 1.15, 3.4, -hl + 0.05, hl - 2.05)  # the ridge's middle frame
    wheels(m, W, (-hl + 2.0, hl - 1.2), 0.45, 0.28)


road("ea-wing-lorry", "Wing-body lorry, 4 tonnes", "A cab-over lorry whose box opens like gull wings, both sides lifting from the ridge, so a forklift loads it from the side.",
     "lorry", 100, wing_lorry, LORRY, seats=2, doors=2, power_kw=150, empty=4.0, gross=8.0, turn=7.4, per_km=0.18, range_km=800, co2=480,
     nox=0.3, pm=6, price=70_000, cargo_t=4.0, cargo_m3=32.0, cargo_kind="general", loading=25, available="1985")
national("ea-wing-lorry", "JP")


def crane_flatbed(m):
    L, W = 8.0, 2.2
    hl = L / 2
    cab_over(m, W, hl, 1.75, 2.6, "paint_white")
    m.box("paint_grey", -0.4, 0.4, 0.55, 0.85, -hl + 0.3, hl - 1.75)
    m.cbox("ea_bus_blue", 0, hl - 2.15, 0.9, 0.7, 0.9, 1.6)         # the loader crane's base, behind the cab
    m.frustum("ea_bus_blue", 0, hl - 2.15, 0.22, 0.2, 1.6, 2.7, seg=8)
    m.beam("ea_bus_blue", (0, 2.6, hl - 2.15), (0, 2.9, -hl + 0.6), 0.22)  # the boom, folded along the bed
    m.box("paint_grey", -W / 2, W / 2, 0.95, 1.05, -hl, hl - 2.6)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 1.05, 1.4, -hl, hl - 2.6)
    cv.goods_on_deck(m, [[("timber", -0.9, 0.9, 1.05, 1.35, z - 0.6, z + 0.6)] for z in (1.0, -0.5)])  # a load of timber (#944)
    wheels(m, W, (-hl + 1.9, hl - 1.15), 0.45, 0.26)


road("ea-crane-flatbed", "Flatbed lorry with loader crane", "A cab-over flatbed with a folding crane behind the cab, which brings steel, timber and site cabins to the building site and lifts them off.",
     "lorry", 100, crane_flatbed, LORRY, seats=2, doors=2, power_kw=150, empty=4.8, gross=8.0, turn=7.0, per_km=0.18, range_km=800, co2=480,
     nox=0.3, pm=6, price=90_000, cargo_t=3.0, cargo_m3=14.0, cargo_kind="general", loading=20, available="1980")


def container_artic(m):
    L, W = 16.5, 2.5
    hl = L / 2
    tractor, trailer = cv.split(m, [-hl + 12.2], [(hl - 1.5, hl - 4.6, hl - 5.9), (-hl + 3.4, -hl + 2.1, -hl + 0.8)])
    cab_over(tractor, W, hl, 2.3, 3.4, "red_paint")
    tractor.taper("red_paint", W - 0.2, W - 0.5, 3.4, 3.8, hl - 2.3, hl - 0.7, hl - 2.2, hl - 1.0)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 1.0, hl - 6.4, hl - 2.3)
    tractor.box("paint_black", -0.6, 0.6, 1.0, 1.15, hl - 6.3, hl - 4.5)  # fifth wheel
    trailer.box("paint_black", -0.5, 0.5, 1.05, 1.3, -hl, hl - 3.3)       # the skeletal chassis
    trailer.box("paint_black", -W / 2, W / 2, 1.2, 1.32, -hl, -hl + 0.3)
    node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
    node.box(cv.BOXES[1], -1.22, 1.22, 1.32, 1.32 + 2.59, -hl + 0.2, -hl + 0.2 + 12.19)
    for k in range(1, 12):
        z = -hl + 0.2 + k * 12.19 / 12
        side_boxes(node, cv.BOXES[1], 2.48, 1.45, 3.78, z - 0.06, z + 0.06, proud=0.01)
    wheels(tractor, W, (hl - 1.5, hl - 4.6, hl - 5.9), 0.5, 0.3)
    wheels(trailer, W, (-hl + 3.4, -hl + 2.1, -hl + 0.8), 0.5, 0.3)


road("ea-container-artic", "Container lorry", "A cab-over 6x4 tractor with a skeletal semi-trailer carrying one 40 ft container between the port and the inland depots.",
     "lorry", 90, container_artic, LORRY, seats=2, doors=2, power_kw=330, empty=14.0, gross=40.0, axles=6, turn=12.5, grade=15.0, acc=0.8,
     per_km=0.33, range_km=1500, co2=875, nox=0.5, pm=15, noise=80, price=110_000, life_km=1_200_000, cargo_t=26.0, cargo_m3=67.0,
     cargo_kind="container", loading=20, available="1990")


def dump_truck(m):
    L, W = 10.5, 2.5
    hl = L / 2
    cab_over(m, W, hl, 2.0, 3.2, "livery_orange")
    m.box("paint_grey", -0.5, 0.5, 0.6, 1.0, -hl + 0.3, hl - 2.0)
    cv.tipping_body(m, "paint_grey", W - 0.04, -hl, hl - 2.2, 1.15, 2.9)                       # the steel body and its heap (#944)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 2.9, 3.05, hl - 2.6, hl - 2.2)            # its cab guard
    wheels(m, W, (hl - 1.3, hl - 3.0, -hl + 2.0, -hl + 0.7), 0.5, 0.3)


road("ea-dump-truck", "Eight-wheeled tipper", "An 8x4 cab-over tipper with a high steel body, which carries earth and spoil from the building sites of Chinese cities.",
     "lorry", 80, dump_truck, LORRY, seats=2, doors=2, power_kw=280, empty=14.0, gross=31.0, axles=4, turn=10.5, grade=20.0, acc=0.9,
     per_km=0.36, range_km=700, co2=955, nox=0.6, pm=15, noise=82, price=75_000, cargo_t=17.0, cargo_m3=20.0, cargo_kind="bulk",
     loading=8, available="2000")
national("ea-dump-truck", "CN")


# Livestock lorries (#1365), role "other" so that ordinary goods never ride in them. China's two-axle one is 9.74 by 2.48 by 3.36 m
# with a body of 7.34 by 2.26 by 2.18 m, wheels 5.3 m apart and 1.53 m from its front, 7.545 t empty, 15.95 t gross, 118 kW,
# 85 km/h (auto-che.com, jlc5162ccq). The semi-trailer is 13.0 by 2.55 by 3.99 m on three axles 1.31 m apart, the first 6.83 m behind
# the kingpin, 7.3 t empty and rated for 32.7 t (auto-che.com, zjv9400ccqdy). Estimates: the tractor (8.8 t), the 40 t gross and where the trailer
# hangs on it, cattle at 0.6 t and 1.6 m2 a head, the years, the prices, the colours.
def cab_over_in(paint):
    """This region's flat-fronted cab in `paint`, for the livestock lorries' builders."""
    return lambda m, W, z0, z1, H: cab_over(m, W, z1, z1 - z0, H, paint)


CATTLE_CAGE = dict(body="aluminium", frame="ea_bus_blue", roof="paint_grey")
road("ea-livestock-lorry", "Livestock lorry, East Asia", "A two-axle cab-over lorry with a cage body for 10 cattle, 6 tonnes, and a ramp at its back, between the farms and the slaughterhouse.",
     "other", 85, livestock_rigid(L=9.74, W=2.48, H=3.36, liv=CATTLE_CAGE, pens=3, floor=1.08, cab_length=2.1, cab_height=2.75, axles=(-4.87 + 2.91, 4.87 - 1.53),
                                  wheel=0.48, tyre=0.28, cab_build=cab_over_in("ea_bus_blue")),
     LORRY, seats=2, doors=2, power_kw=118, empty=7.545, gross=15.95, turn=9.0, per_km=0.22, range_km=800, co2=585, nox=0.35, pm=8, price=45_000,
     cargo_t=6.2, cargo_m3=36.0, cargo_kind="livestock", loading=20, available="2000")
national("ea-livestock-lorry", "CN")
road("ea-livestock-artic", "Livestock semi-trailer, East Asia", "A cab-over 6x4 tractor with a 13 m cage semi-trailer of two decks for 38 cattle, 23 tonnes, on the long roads from the grasslands to the cities.",
     "other", 80, livestock_artic(L=16.5, W=2.55, H=3.99, liv=dict(body="paint_grey", frame="red_paint", roof="paint_grey"), decks=2, pens=4, floor=1.0, cab_length=2.3,
                                  cab_height=3.5, tractor_axles=(8.25 - 1.5, 8.25 - 4.6, 8.25 - 5.9), trailer_axles=(-8.25 + 4.97, -8.25 + 3.66, -8.25 + 2.35),
                                  kingpin=11.8, front=3.5, cab_build=cab_over_in("red_paint")),
     LORRY, seats=2, doors=2, power_kw=330, empty=16.1, gross=40.0, axles=6, turn=12.5, grade=15.0, acc=0.8, per_km=0.35, range_km=1500, co2=930, nox=0.5,
     pm=15, noise=80, price=115_000, life_km=1_200_000, cargo_t=23.0, cargo_m3=72.0, cargo_kind="livestock", loading=40, available="2000")
national("ea-livestock-artic", "CN")


def tank_lorry(m):
    L, W = 8.5, 2.49
    hl = L / 2
    cab_over(m, W, hl, 1.9, 2.75, "paint_white")
    m.box("paint_grey", -0.45, 0.45, 0.55, 0.95, -hl + 0.2, hl - 1.9)
    m.tube("paint_silver", (0, 2.05, -hl + 0.15), (0, 2.05, hl - 2.1), 1.0, 1.0, seg=12)  # the 10 kL barrel
    for z in (-1.8, 0.2):
        m.cbox("paint_grey", 0, z, 0.6, 0.6, 3.05, 3.15)  # manholes
    m.box("paint_grey", -W / 2 + 0.1, W / 2 - 0.1, 0.9, 1.0, -hl + 0.15, hl - 2.1)
    m.box("paint_orange", -0.3, 0.3, 1.5, 1.8, -hl + 0.1, -hl + 0.14)  # the hazard plate
    wheels(m, W, (-hl + 1.8, -hl + 0.6, hl - 1.2), 0.45, 0.28)


road("ea-tank-lorry", "Tank lorry, 10 kilolitres", "A cab-over three-axle tanker of 10 kL for petrol stations and heating oil, with a hazard plate on its back.",
     "lorry", 90, tank_lorry, LORRY, seats=2, doors=2, power_kw=180, empty=7.0, gross=15.5, axles=3, turn=8.0, per_km=0.22, range_km=900,
     co2=585, nox=0.35, pm=8, price=110_000, cargo_t=8.5, cargo_m3=10.0, cargo_kind="liquid", loading=30, available="1985")


def refuse_packer(m):
    L, W = 5.7, 1.9
    hl = L / 2
    cab_over(m, W, hl, 1.6, 2.25, "paint_white")
    m.taper("ea_bus_green", W, W - 0.1, 0.8, 2.4, -hl + 1.1, hl - 1.7, -hl + 1.2, hl - 1.8)
    m.taper("paint_grey", W, W - 0.12, 0.55, 2.2, -hl, -hl + 1.1, -hl + 0.25, -hl + 1.1)   # the rear packer
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.75, 1.3, -hl - 0.02, -hl + 0.02)
    wheels(m, W, (-hl + 1.7, hl - 0.8), 0.36, 0.23)


road("ea-refuse-packer", "Compact refuse packer", "A 2-tonne refuse collector with a rotating packer at the back, small enough for Tokyo's lanes, where the bags wait on the kerb.",
     "refuse", 90, refuse_packer, LORRY, seats=3, doors=2, power_kw=110, empty=4.2, gross=7.5, turn=5.8, per_km=0.14, range_km=500, co2=370,
     nox=0.2, pm=5, price=80_000, life_km=250_000, maint_km=0.5, maint_y=4_000, cargo_t=2.0, cargo_m3=5.0, cargo_kind="refuse", loading=30,
     available="1980")
national("ea-refuse-packer", "JP")


def fire_pumper(m):
    L, W = 6.5, 2.2
    hl = L / 2
    cab_over(m, W, hl, 2.2, 2.6, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.6, 2.6, -hl, hl - 2.2)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.8, 2.3, -hl + 0.2, hl - 2.4)  # roller shutters
    m.box("paint_white", -W / 2, W / 2, 1.25, 1.35, -hl, hl - 2.2)
    for x in (-0.4, 0.4):
        m.box("aluminium", x - 0.04, x + 0.04, 2.65, 2.72, -hl - 0.15, hl - 0.4)
    m.box("red_paint", -0.7, 0.7, 2.6, 2.72, hl - 0.75, hl - 0.5)  # the red beacon bar
    m.box("paint_silver", -0.25, 0.25, 0.6, 1.0, hl - 0.05, hl + 0.06)  # front suction inlet
    wheels(m, W, (-hl + 1.5, hl - 1.1), 0.43, 0.27)


road("ea-fire-pumper", "Compact fire pumper", "A short pumping appliance with roller shutters, ladders on the roof and a crew of six, built to reach the narrow streets of Japanese towns.",
     "fire", 110, fire_pumper, LORRY, seats=6, doors=4, power_kw=170, empty=6.5, gross=8.5, turn=6.5, acc=1.6, per_km=0.25, range_km=500,
     co2=660, nox=0.4, pm=8, noise=82, price=300_000, life_y=15, life_km=150_000, maint_km=0.8, maint_y=6_000, cargo_t=1.5, cargo_m3=1.5,
     cargo_kind="water", loading=10, available="1990")
national("ea-fire-pumper", "JP")


def police_car(m):
    from europe_vehicles import car
    car(m, 4.9, 1.8, 1.47, "paint_white", "saloon", roof="paint_white")
    m.box("paint_black", -0.905, 0.905, 0.28, 0.9, 0.2, 2.45)       # the black front half of the body
    m.box("paint_black", -0.905, 0.905, 0.28, 0.9, -2.45, -1.6)
    m.box("red_paint", -0.6, 0.6, 1.47, 1.6, -0.2, 0.15)            # the red light bar


road("ea-police-car", "Police patrol car", "A saloon in black-and-white patrol paint with a red light bar, as the police of Japan, Korea and Taiwan drive.",
     "police", 200, police_car, CAR, seats=3, crew=2, power_kw=150, empty=1.6, gross=2.1, turn=5.7, acc=3.2, primary="petrol", per_km=0.08,
     range_km=700, co2=185, nox=0.03, pm=1, price=40_000, life_y=6, life_km=250_000, maint_km=0.08, maint_y=900, available="2000")


def ambulance(m):
    L, W, H = 5.6, 1.88, 2.5
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.3, H, -hl, hl - 0.9, -hl + 0.02, hl - 1.1)
    loft(m, "paint_white", hl - 0.9, W - 0.02, 0.3, 1.9, hl, W - 0.16, 0.35, 1.0)
    loft(m, "glass", hl - 0.92, W - 0.12, 1.15, 1.9, hl - 0.35, W - 0.25, 1.05, 1.15)
    side_boxes(m, "red_paint", W, 1.0, 1.15, -hl + 0.05, hl - 0.95, proud=0.006)
    side_boxes(m, "glass", W - 0.04, 1.3, 1.85, hl - 1.6, hl - 1.0, proud=0.01)
    m.box("glass", -0.6, 0.6, 1.3, 2.1, -hl - 0.01, -hl + 0.02)
    for sx in (-1, 1):
        m.box("red_paint", sx * 0.75 - 0.12, sx * 0.75 + 0.12, H, H + 0.12, hl - 1.2, hl - 0.95)  # beacons
        m.box("trim_white", sx * 0.65 - 0.12, sx * 0.65 + 0.12, 0.6, 0.72, hl - 0.02, hl + 0.02)
    wheels(m, W, (-hl + 1.0, hl - 0.85), 0.33, 0.21)


road("ea-ambulance", "High-roof ambulance", "A white high-roof van ambulance with a red stripe and a stretcher bay, the ambulance of the fire service in Japan and Korea.",
     "ambulance", 130, ambulance, LORRY, seats=2, crew=3, doors=3, power_kw=110, empty=2.9, gross=3.5, turn=5.8, acc=2.0, per_km=0.12,
     range_km=700, co2=320, nox=0.15, pm=3, noise=73, price=120_000, life_y=7, life_km=300_000, maint_km=0.15, maint_y=3_000, available="1992")


def bucket_truck(m):
    L, W = 7.3, 2.2
    hl = L / 2
    cab_over(m, W, hl, 1.75, 2.55, "paint_white")
    m.box("paint_grey", -0.4, 0.4, 0.55, 0.85, -hl + 0.3, hl - 1.75)
    m.box("paint_white", -W / 2, W / 2, 0.9, 1.4, -hl, hl - 1.9)       # the tool lockers
    m.cbox("yellow_paint", 0, -hl + 1.4, 0.9, 0.9, 1.4, 1.8)           # the turret at the back
    m.beam("yellow_paint", (0, 1.9, -hl + 1.4), (0, 2.75, hl - 0.6), 0.2)   # the boom, laid forward over the cab
    m.cbox("paint_white", 0, hl - 0.4, 0.8, 0.7, 2.75, 3.25)            # the bucket
    for sx in (-1, 1):
        m.box("paint_black", sx * 1.25 - 0.1, sx * 1.25 + 0.1, 0.0, 0.9, -hl + 0.6, -hl + 0.8)  # outriggers, stowed
    wheels(m, W, (-hl + 2.0, hl - 1.1), 0.43, 0.27)


road("ea-bucket-truck", "Aerial work truck", "A cab-over lorry with an insulated bucket on a boom, which the power company sends to work on the poles and wires along the streets.",
     "other", 100, bucket_truck, LORRY, seats=3, doors=2, power_kw=150, empty=7.0, gross=8.0, turn=7.0, per_km=0.18, range_km=700, co2=480,
     nox=0.3, pm=6, price=160_000, maint_km=0.3, maint_y=5_000, available="1985")
