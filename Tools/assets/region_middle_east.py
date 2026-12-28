#!/usr/bin/env python3
"""Generates the Middle East and North Africa region pack, core.region-middle-east (wave 15, #972).

    python3 Tools/assets/region_middle_east.py [--root FOLDER] [--list]

About 100 generic models inspired by the region's own designs, from Morocco to
Iran, every one tagged `regions = ["middle-east"]`: long-distance, commuter,
regional and metro trains, freight locomotives and wagons, trams, buses, cars,
taxis, lorries and service vehicles, courtyard houses, villas, apartment blocks
and towers, souks, offices, factories, schools, hospitals, mosques and churches,
farm buildings, street furniture, and the Arabic stop sign and text plates.

Nothing here copies a real make, operator, livery or building: they are original
designs in the manner of the region's stock and streets, in plain colours (no
logos, no names). Rail stock is for standard gauge (Egypt, Morocco, Algeria, Saudi
Arabia, Iran, Iraq, Israel) at 25 kV 50 Hz, 3 kV DC (Morocco, Algeria) and 1.5 kV
DC (Cairo's metro); traffic is on the right. The trains and vehicles come from the
country packs' parts (country_vehicles.py, europe_vehicles.py), the buildings and
props from europe_city.py's, so they match the rest of the stock.

Also written here, as the region's data (no models):
  - the four name cultures (names/*.toml), invented pairings of common names;
  - core.kit-middle-east: a region kit (regions/<country>.toml) for each country.

Writes core.region-middle-east and core.kit-middle-east the same way as the other
generators: true 1:1 metric scale, the same bytes on every run. Original work, MIT.
See docs/ASSETS.md, "core.region-middle-east".
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, quote, write_metas  # noqa: E402
import europe_vehicles as ev  # noqa: E402
import country_vehicles as cv  # noqa: E402
from region_calendars import calendar_lines  # noqa: E402

PACK_ID = "core.region-middle-east"
KIT_ID = "core.kit-middle-east"
PACKAGE_VERSION = "1.0.0"
SCRIPT = "Tools/assets/region_middle_east.py"
REGION = "middle-east"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

# Colours of the region's stock and streets, for these models only.
MATERIALS.update({
    "me_sand": (0.82, 0.70, 0.50, 0.0, 0.9),
    "me_ochre": (0.76, 0.58, 0.32, 0.0, 0.9),
    "me_adobe": (0.66, 0.48, 0.32, 0.0, 0.95),
    "me_stucco": (0.93, 0.89, 0.80, 0.0, 0.9),
    "me_pink": (0.80, 0.52, 0.42, 0.0, 0.9),
    "me_blue_wash": (0.50, 0.66, 0.80, 0.0, 0.9),
    "me_zellige": (0.10, 0.45, 0.32, 0.1, 0.4),
    "me_dome_blue": (0.10, 0.36, 0.62, 0.2, 0.4),
    "me_gold": (0.80, 0.64, 0.20, 0.7, 0.35),
    "me_brick": (0.58, 0.30, 0.22, 0.0, 0.9),
    "me_glass_blue": (0.30, 0.50, 0.62, 0.5, 0.15),
    "me_glass_bronze": (0.50, 0.42, 0.30, 0.5, 0.15),
    "me_stone": (0.78, 0.72, 0.60, 0.0, 0.95),
    "me_cairo_blue": (0.18, 0.40, 0.70, 0.2, 0.45),
    "me_taxi_cream": (0.90, 0.84, 0.62, 0.2, 0.4),
    "me_taxi_red": (0.72, 0.10, 0.10, 0.2, 0.4),
    "me_olive": (0.36, 0.40, 0.22, 0.2, 0.5),
    "me_rust": (0.55, 0.30, 0.18, 0.2, 0.7),
    "me_phosphate": (0.70, 0.64, 0.52, 0.0, 1.0),
    "me_palm": (0.30, 0.50, 0.24, 0.0, 0.9),
    "me_trunk": (0.50, 0.38, 0.26, 0.0, 0.95),
    "me_green_police": (0.14, 0.40, 0.22, 0.2, 0.45),
})

STANDARD = 1435
AC25 = cv.AC25
DC3 = cv.DC3
DC15 = cv.DC15
DC750 = cv.DC750
DC600 = cv.DC600
BUFFERS, COUPLER = cv.BUFFERS, cv.COUPLER

# The pack's vehicles register as one country of country_vehicles.py, so its writer and checks run on them.
CTY = "middle-east"
cv.COUNTRIES[CTY] = ("Middle East and North Africa", "Generic trains, trams, buses and road vehicles of the Middle East and North Africa.")
cv.ISO[CTY] = ""


def add(*a, **k):
    return cv.add(CTY, *a, **k)


# =============================================================================
# Rail
# =============================================================================

HS_LIV = dict(body="paint_white", band="me_zellige", nose="paint_grey")
cv.high_speed(CTY, "me-hs", "High-speed double-deck trainset, Maghreb, 8 cars",
              "An eight-car double-deck high-speed trainset at 25 kV, 320 km/h, white with a green band and a long streamlined nose, after the lines of Morocco and Algeria.",
              cars=8, speed=320, gauge=STANDARD, power=[AC25], W=2.9, H=4.0, nose=8.0, L_end=25.0, L_mid=24.5,
              seats_end=40, seats_mid=75, double=True, liv=HS_LIV, kwh_car=3.2, available="2018",
              mid_name="High-speed double-deck trainset, middle car")

cv.emu(CTY, "me-intercity-emu", "Dual-voltage intercity unit, Maghreb",
       "A four-car intercity unit for 3 kV DC and 25 kV AC lines at 200 km/h, as run between the cities of Morocco and Algeria.",
       cars=4, speed=200, gauge=STANDARD, power=[DC3, AC25], kind="intercity", L=24.0, W=2.9, H=4.0, ends=("slope", "slope"), nose=2.6,
       doors=1, door_w=1.1, seats=64, standing=0, boarding=3.0, liv=dict(body="paint_white", band="me_ochre", front="paint_grey"),
       available="2006")
cv.hauled(CTY, "me-intercity-loco", "Diesel-electric intercity locomotive, Middle East",
          "A six-axle diesel-electric locomotive for passenger trains on the long standard-gauge lines of Egypt, Iran and Saudi Arabia, 160 km/h.",
          "me-intercity-coach", "Air-conditioned coach, Middle East", "A 24 m air-conditioned seating coach, sand and brown.",
          cars=10, speed=160, gauge=STANDARD, power=[], electric=False, kind="intercity", L_loco=20.5, W=3.0, H=4.2, loco_axles=6,
          kw=3200, loco_mass=114.0, per_km=4.5, L_coach=24.0, coach_H=4.0, coach_seats=72,
          loco_liv=dict(body="me_sand", band="me_rust", front="me_rust"), coach_liv=dict(body="me_stucco", band="me_rust"),
          loco_dates=("1985", None), coach_dates=("1980", None),
          # The sleepers run at the back of the same train (#1574): a coach no train names would be offered as a train of its own.
          formation=("me-intercity-coach",) * 6 + ("me-sleeper-coach",) * 3)
cv.intercity_coach(CTY, "me-sleeper-coach", "Sleeper coach, Middle East",
                   "A 24 m sleeping car with twenty berths in two-bed compartments for the long overnight runs along the Nile and across Iran.",
                   speed=160, gauge=STANDARD, liv=dict(body="me_stucco", band="me_cairo_blue"), L=24.0, W=3.0, H=4.0, seats=20, dates=("1975", None))

cv.emu(CTY, "me-commuter-emu", "Suburban electric unit, Maghreb",
       "A four-car 3 kV DC suburban unit with three doors a side, for the commuter lines round Casablanca and Algiers.",
       cars=4, speed=140, gauge=STANDARD, power=[DC3], kind="commuter", L=20.5, W=2.9, H=3.95, doors=3, door_w=1.3,
       ends=("slope", "slope"), nose=1.8, seats=84, standing=140, liv=dict(body="paint_white", band="me_zellige", front="me_zellige"),
       available="2002")
cv.emu(CTY, "me-commuter-dd", "Double-deck commuter unit, Levant",
       "A five-car double-deck 25 kV push-pull unit for the busy commuter corridors of Israel and Tehran, 160 km/h, two doors a side.",
       cars=5, speed=160, gauge=STANDARD, power=[AC25], kind="commuter", L=26.0, W=2.95, H=4.45, doors=2, door_w=1.3, double=True,
       ends=("slope", "slope"), nose=2.4, seats=150, standing=70, liv=dict(body="paint_white", band="me_cairo_blue", front="me_cairo_blue"),
       available="2010")
cv.emu(CTY, "me-dmu", "Regional diesel unit, Middle East",
       "A two-car diesel unit for regional lines in Egypt, Saudi Arabia and Syria, 140 km/h, with air-conditioned saloons.",
       cars=2, speed=140, gauge=STANDARD, power=[], diesel=True, kind="commuter", L=24.0, W=3.0, H=4.0, doors=2, door_w=1.2,
       ends=("slope", "slope"), nose=1.8, seats=72, standing=60, liv=dict(body="paint_white", band="me_rust", front="me_rust"),
       available="2000")

cv.metro(CTY, "me-metro-car", "Metro car, Middle East",
         "One 18 m car of a six-car metro train under a 1.5 kV DC overhead wire, red-and-cream lines in the manner of Cairo's and Tehran's.",
         cars=6, speed=100, gauge=STANDARD, power=[DC15], third_rail=False, L=18.0, W=2.95, H=3.7, doors=4,
         liv=dict(body="livery_stainless", band="red_paint", front="red_paint"), seats=40, standing=210, empty=34.0, gross=54.0,
         available="1987")
cv.metro(CTY, "me-metro-driverless", "Driverless metro car, Gulf",
         "One 18 m car of a three-car driverless metro on a 750 V third rail, with platform-screen doors, as built in the Gulf cities.",
         cars=3, speed=90, gauge=STANDARD, power=[DC750], third_rail=True, L=18.0, W=2.8, H=3.55, doors=4,
         liv=dict(body="livery_stainless", band="livery_orange", front="paint_white"), seats=30, standing=120, crew=0, empty=30.0, gross=42.0,
         available="2009")

cv.freight_loco(CTY, "me-freight-diesel", "Diesel freight locomotive, Middle East",
                "A six-axle road diesel with a long hood for heavy freight on the unelectrified lines of Iran, Saudi Arabia and Algeria, 100 km/h.",
                cv.hood_loco(21.0, 3.1, 4.3, dict(body="me_olive", band="yellow_paint", frame="paint_black"), STANDARD, axles=3),
                speed=100, gauge=STANDARD, power=[], electric=False, kw=2600, mass=120.0, axles=6, per_km=6.5,
                train=(30, "me-covered-wagon"), available="1990", price=3_200_000)
cv.freight_loco(CTY, "me-freight-electric", "3 kV DC freight locomotive, Maghreb",
                "A four-axle 3 kV DC locomotive for phosphate and container trains on the electrified lines of Morocco and Algeria, 100 km/h.",
                cv.box_loco(19.0, 3.0, 4.25, dict(body="me_sand", band="me_zellige", front="me_zellige"), STANDARD, BUFFERS),
                speed=100, gauge=STANDARD, power=[DC3], kw=4000, mass=84.0, axles=4, per_km=22.0,
                train=(30, "me-phosphate-hopper"), available="1995")
cv.freight_loco(CTY, "me-shunter", "Diesel shunter, Middle East",
                "A four-axle shunting locomotive for ports, factories and goods yards, 60 km/h.",
                cv.shunter(12.0, 2.95, 4.1, dict(body="yellow_paint", band="paint_black", frame="paint_black"), STANDARD, BUFFERS, cab="end", trucks=(2, 2)),
                speed=60, gauge=STANDARD, power=[], electric=False, kw=700, mass=72.0, axles=4, per_km=3.0, available="1975", price=1_200_000)

cv.wagon(CTY, "me-covered-wagon", "Covered wagon, Middle East",
         "A four-axle covered wagon with sliding doors for sacks, pallets and general goods, 100 km/h.",
         cv.covered_wagon(15.5, 2.95, 1.2, 4.2, STANDARD, BUFFERS, dict(body="me_rust", roof="paint_grey"), door=2.6),
         speed=100, gauge=STANDARD, tare=24.0, payload=60.0, kind="general", m3=120.0, loading=45, available="1975", price=140_000)
cv.wagon(CTY, "me-tank-wagon", "Fuel tank wagon, Middle East",
         "A four-axle tank wagon for fuels and crude oil, 70 cubic metres, 100 km/h.",
         cv.tank_wagon(16.0, 3.0, 1.0, 1.45, STANDARD, BUFFERS, dict(body="paint_black", band="paint_grey", dome="paint_grey")),
         speed=100, gauge=STANDARD, tare=24.0, payload=62.0, kind="liquid", m3=70.0, loading=60, available="1975", price=150_000)
cv.wagon(CTY, "me-phosphate-hopper", "Phosphate hopper wagon, Maghreb",
         "A four-axle covered hopper wagon for phosphate rock and fertiliser, filled through roof hatches and emptied through chutes, 80 km/h.",
         cv.hopper_wagon(13.5, 3.0, 1.15, 3.9, STANDARD, BUFFERS, dict(body="me_phosphate", rim="paint_black"), covered=True),
         speed=80, gauge=STANDARD, tare=22.0, payload=65.0, kind="bulk", m3=75.0, loading=30, available="1975", price=130_000)
cv.wagon(CTY, "me-container-flat", "Container flat wagon, Middle East",
         "A four-axle flat wagon carrying a 40 ft and a 20 ft container, 100 km/h.",
         cv.flat_wagon(19.74, 2.8, 1.17, STANDARD, BUFFERS, [(12.19, 2.59, cv.BOXES[0]), (6.06, 2.59, cv.BOXES[1])]),
         speed=100, gauge=STANDARD, tare=20.0, payload=60.0, kind="container", m3=101.0, loading=20, available="1990")
cv.wagon(CTY, "me-gondola", "Open gondola wagon, Middle East",
         "A four-axle open wagon with high sides for ore, stone, scrap and bagged goods, 80 km/h.",
         cv.open_wagon(14.5, 2.95, 1.25, 3.2, STANDARD, BUFFERS, dict(body="me_rust")),
         speed=80, gauge=STANDARD, tare=23.0, payload=62.0, kind="general", m3=70.0, loading=40, available="1970", price=100_000)
cv.wagon(CTY, "me-cement-hopper", "Cement and grain hopper wagon, Middle East",
         "A four-axle covered hopper for cement, grain and other dry bulk, filled through roof hatches, 100 km/h.",
         cv.hopper_wagon(15.0, 3.0, 1.15, 4.0, STANDARD, BUFFERS, dict(body="paint_silver", rim="paint_black"), covered=True),
         speed=100, gauge=STANDARD, tare=23.0, payload=65.0, kind="bulk", m3=100.0, loading=30, available="1980", price=135_000)

# --- Trams ----------------------------------------------------------------------
cv.tram(CTY, "me-tram-lowfloor", "Low-floor tram, Middle East",
        "A 34 m five-section low-floor tram on 750 V, white with a green band, as on the new lines of Casablanca, Algiers and Tunis.",
        sections=[8.0, 4.5, 9.0, 4.5, 8.0], speed=70, gauge=STANDARD,
        liv=dict(body="paint_white", lower="me_zellige", front="me_zellige"), seats=70, standing=150, available="2012")
cv.tram(CTY, "me-tram-lightrail", "Light rail vehicle, Middle East",
        "A 32 m three-section light rail vehicle under 750 V wires, white with a blue band, for the city lines of Jerusalem and Tehran, 80 km/h.",
        sections=[14.0, 4.0, 14.0], speed=80, gauge=STANDARD, liv=dict(body="paint_white", lower="me_cairo_blue", front="me_cairo_blue"),
        seats=84, standing=190, available="2011", cut=0.9)

_CLASSIC = dict(seats=28, standing=44, wheelchair=0, doors=2, boarding=2.5, step_free=False, gauge=STANDARD, power=(DC600,), kind="tram",
                acc=0.9, brake=1.0, emergency=2.5, power_kw=130, empty=15.0, gross=20.0, axles=2, turn=12.0, grade=6.0,
                primary="overhead_wire", per_km=1.4, price=850_000, life_y=45, life_km=2_000_000, maint_km=1.6, maint_y=30_000,
                mdbf=15_000, noise=76, available="1930", cabs=2)
add("me-tram-classic", "Classic tram, Middle East",
    "An 11 m two-axle double-ended tram with a trolley pole, blue and cream, in the manner of Alexandria's old city lines, 40 km/h.",
    "tram", 40, lambda m: ev.heritage_tram(m, 11.0, 2.4, STANDARD, "me_cairo_blue", "me_stucco"), **_CLASSIC)

# =============================================================================
# Buses
# =============================================================================

def bus_both(vid, name, desc, **kw):
    cv.city_bus(CTY, vid, name, desc, **kw)


bus_both("me-city-bus", "City bus, Middle East",
         "A 12 m low-floor diesel city bus with air-conditioning pods on the roof, white with a green stripe.",
         liv=dict(body="paint_white", lower="me_zellige"), L=12.0, available="2005")
bus_both("me-articulated-bus", "Articulated bus, Middle East",
         "An 18 m articulated city bus with air-conditioning pods on the roof, three doors.",
         liv=dict(body="paint_white", lower="me_cairo_blue"), L=18.0, articulated=True, available="2008")
bus_both("me-midibus", "Midibus, Middle East",
         "A 9 m midibus with two doors for the narrow streets of old quarters, as run in Gulf cities and Istanbul.",
         liv=dict(body="me_sand", lower="paint_white"), L=9.0, available="2000", doors=2, seats=24, standing=36, empty=7.5, gross=12.5, power_kw=150)
bus_both("me-brt-bus", "High-floor BRT bus, Middle East",
         "An 18 m high-floor articulated bus with doors on both sides for a bus rapid transit corridor with raised stations.",
         liv=dict(body="paint_white", lower="red_paint"), L=18.0, articulated=True, available="2009", power_kw=330, seats=50, standing=130)


def microbus(m):
    L, W, H = 5.3, 1.95, 2.3
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.38, H - 0.35, -hl, hl - 1.0, -hl + 0.04, hl - 1.15)
    m.taper("paint_white", W, W - 0.1, 0.38, 1.05, hl - 1.0, hl, hl - 1.0, hl - 0.12)
    m.taper("glass", W - 0.1, W - 0.2, 1.05, H - 0.4, hl - 1.0, hl - 0.5, hl - 1.15, hl - 1.1)
    m.box("me_zellige", -W / 2 - 0.005, W / 2 + 0.005, 0.9, 1.08, -hl + 0.05, hl - 1.1)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.02)
        m.box("glass", x - 0.03, x + 0.03, 1.2, 1.95, -hl + 0.3, hl - 1.3)
    ev.door(m, -(W / 2 - 0.006), 0.5, 1.1, 0.45, 1.85)
    for sx in (-1, 1):
        m.box("red_paint", sx * 0.7 - 0.1, sx * 0.7 + 0.1, 0.6, 0.8, -hl - 0.01, -hl + 0.03)
    ev.wheels(m, W, (-hl + 1.0, hl - 1.1), 0.33, 0.2)


add("me-microbus", "Shared-taxi minibus, Middle East",
    "A 14-seat white minibus with a green stripe and a sliding door, the shared taxi that runs the fixed routes of Egyptian, Iraqi and Levantine cities.",
    "bus", 120, microbus,
    **dict(
        mode="road", gauge=0, seats=14, standing=2, wheelchair=0, crew=1, doors=1, boarding=3.0, step_free=False, max_units=1,
        acc=1.6, brake=1.5, emergency=6.0, power_kw=110, empty=2.3, gross=3.4, axles=2, turn=6.0, grade=25.0,
        primary="diesel", per_km=0.12, range_km=700, co2=320, nox=0.25, pm=6, noise=72, price=32_000, life_y=12, life_km=500_000,
        residual=4, maint_km=0.1, maint_y=1_500, growth=6, mdbf=40_000, age_share=0.4, available="1985", side="right"))


def coach(m):
    L, W, H = 13.5, 2.55, 3.7
    hl = L / 2
    m.taper("paint_white", W, W - 0.05, 1.0, H, -hl, hl, -hl + 0.05, hl - 0.05)
    m.box("me_ochre", -W / 2 - 0.004, W / 2 + 0.004, 0.6, 1.0, -hl + 0.1, hl - 0.1)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.02)
        m.box("glass", x - 0.03, x + 0.03, 1.55, 3.2, -hl + 0.5, hl - 1.9)
    m.box("glass", -W / 2 + 0.12, W / 2 - 0.12, 1.3, H - 0.4, hl - 0.04, hl + 0.02)
    m.box("paint_black", -1.0, 1.0, H - 0.3, H - 0.1, hl - 0.04, hl + 0.03)
    ev.door(m, -(W / 2 - 0.002), hl - 2.2, 1.0, 0.55, 2.7)  # just proud of the sides, whose foot is the full width (#1712)
    m.box("paint_black", -W / 2, W / 2, 0.45, 0.58, -hl, hl)
    for sx in (-1, 1):
        m.box("paint_black", sx * (W / 2 - 0.02) - 0.03, sx * (W / 2 - 0.02) + 0.03, 0.7, 1.35, -1.0, 2.6)  # luggage bay doors
        m.box("trim_white", sx * (W / 2 - 0.3) - 0.12, sx * (W / 2 - 0.3) + 0.12, 0.7, 0.85, hl - 0.02, hl + 0.02)
    ev.wheels(m, W - 0.04, (hl - 3.0, -hl + 2.2, -hl + 3.6), 0.52, 0.3)


add("me-coach", "Long-distance coach, Middle East",
    "A 13.5 m air-conditioned coach with a luggage hold and a tinted window band, for the long overland routes of Saudi Arabia, Iran and Egypt.",
    "coach", 100, coach,
    mode="road", gauge=0, seats=52, standing=0, wheelchair=0, crew=2, doors=1, boarding=4.0, step_free=False, max_units=1,
    acc=0.9, brake=1.2, emergency=5.0, power_kw=300, empty=14.0, gross=19.0, axles=3, turn=12.5, grade=12.0,
    primary="diesel", per_km=0.33, range_km=1500, co2=870, nox=0.45, pm=10, noise=77, price=330_000, life_y=15, life_km=1_500_000,
    residual=5, maint_km=0.2, maint_y=4_000, growth=5, mdbf=40_000, age_share=0.4, available="1985", side="right")


# =============================================================================
# Road vehicles
# =============================================================================

def road(vid, name, desc, role, speed, build, *, seats, kw, empty, gross, fuel, per_km, rng, co2, price, available,
         standing=0, crew=1, wheelchair=0, cargo_t=0.0, cargo_m3=0.0, cargo_kind="", doors=2, boarding=5.0, acc=2.4, brake=2.8,
         emergency=8.0, axles=2, turn=5.6, grade=28.0, nox=0.05, pm=2, noise=70, life_y=12, life_km=300_000, residual=5,
         maint_km=0.06, maint_y=600, growth=6, mdbf=60_000, age_share=0.5, **extra):
    add(vid, name, desc, role, speed, build,
        mode="road", gauge=0, seats=seats, standing=standing, wheelchair=wheelchair, crew=crew, doors=doors, boarding=boarding,
        step_free=False, max_units=1, acc=acc, brake=brake, emergency=emergency, power_kw=kw, empty=empty, gross=gross, axles=axles,
        turn=turn, grade=grade, primary=fuel, per_km=per_km, range_km=rng, co2=co2, nox=nox, pm=pm, noise=noise, price=price,
        life_y=life_y, life_km=life_km, residual=residual, maint_km=maint_km, maint_y=maint_y, growth=growth, mdbf=mdbf,
        age_share=age_share, cargo_t=cargo_t, cargo_m3=cargo_m3, cargo_kind=cargo_kind, available=available, **extra)


def big_wheels(m, W, zs, r, w=0.26):
    ev.wheels(m, W, zs, r, w)


def city_car(m):
    ev.car(m, 3.7, 1.65, 1.5, "paint_white", "hatch")
    m.box("paint_grey", -0.5, 0.5, 1.5, 1.55, -0.6, 0.5)


road("me-city-car", "Small city car, Middle East",
     "A 3.7 m four-seat hatchback, the small cheap car of the region's streets.", "car", 150, city_car,
     seats=4, kw=55, empty=0.95, gross=1.4, fuel="petrol", per_km=0.055, rng=600, co2=128, price=11_000, available="1995", noise=69)


def hatch(m):
    ev.car(m, 4.1, 1.75, 1.5, "me_taxi_cream", "hatch")


road("me-hatchback", "Hatchback, Middle East", "A 4.1 m five-door hatchback in a sand colour.", "car", 170, hatch,
     seats=4, kw=75, empty=1.1, gross=1.6, fuel="petrol", per_km=0.062, rng=650, co2=144, price=16_000, available="1990")


def saloon(m):
    ev.car(m, 4.8, 1.85, 1.45, "paint_silver", "saloon")
    m.box("steel", -0.6, 0.6, 0.35, 0.42, 2.35, 2.45)  # chrome bumper strip


road("me-saloon", "Saloon, Middle East", "A 4.8 m four-door family saloon, the middle-class car of the Gulf and the Levant.", "car", 210, saloon,
     seats=4, kw=135, empty=1.5, gross=2.0, fuel="petrol", per_km=0.075, rng=800, co2=175, price=28_000, available="1990")


def suv(m):
    ev.car(m, 5.0, 1.95, 1.85, "paint_white", "estate")
    big_wheels(m, 1.95, (-1.55, 1.6), 0.4, 0.28)
    m.box("paint_black", -0.85, 0.85, 1.85, 1.9, -1.4, 1.0)  # roof rails
    m.box("paint_black", -0.9, 0.9, 0.35, 0.65, 2.48, 2.56)  # bull bar
    m.box("paint_black", -0.4, 0.4, 0.85, 1.55, -2.55, -2.45)  # rear-mounted spare


road("me-suv", "Large SUV, Middle East",
     "A 5 m full-size four-wheel-drive estate with a bull bar and a spare wheel on the back, the car of the desert roads and the rich suburbs.",
     "car", 190, suv, seats=5, kw=210, empty=2.4, gross=3.1, fuel="petrol", per_km=0.13, rng=900, co2=300, price=55_000, available="1995", noise=72)


def pickup(m):
    L, W = 5.3, 1.9
    hl = L / 2
    m.taper("paint_white", W, W, 0.4, 1.0, -hl, hl, -hl, hl - 0.05)
    m.taper("paint_white", W - 0.04, W - 0.2, 1.0, 1.75, hl - 2.9, hl - 0.8, hl - 2.7, hl - 1.5)
    m.taper("glass", W - 0.06, W - 0.22, 1.05, 1.7, hl - 2.85, hl - 0.85, hl - 2.65, hl - 1.5)
    m.box("paint_grey", -W / 2 + 0.05, W / 2 - 0.05, 1.0, 1.5, -hl + 0.05, hl - 2.9)  # bed sides
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 1.0, 1.04, -hl + 0.3, hl - 3.0)
    m.box("paint_black", -W / 2, W / 2, 0.35, 0.65, hl - 0.04, hl + 0.04)
    big_wheels(m, W, (-hl + 1.1, hl - 1.1), 0.38, 0.27)


road("me-pickup", "Double-cab pickup, Middle East",
     "A 5.3 m double-cab pickup with an open bed, the workhorse of farms, building sites and desert tracks.", "van", 170, pickup,
     seats=5, kw=110, empty=1.9, gross=3.0, fuel="diesel", per_km=0.095, rng=900, co2=250, price=32_000, available="1990", cargo_t=1.0,
     cargo_m3=1.2, cargo_kind="general", noise=72, doors=4)


def old_saloon(m):
    L, W = 4.7, 1.72
    hl = L / 2
    m.taper("paint_silver", W, W, 0.3, 0.98, -hl, hl, -hl + 0.02, hl - 0.05)
    m.taper("glass", W - 0.1, W - 0.2, 0.98, 1.4, -hl + 0.9, hl - 1.2, -hl + 1.1, hl - 1.5)
    m.taper("paint_silver", W - 0.2, W - 0.24, 1.4, 1.46, -hl + 1.1, hl - 1.5, -hl + 1.15, hl - 1.55)
    for z in (-hl, hl):
        m.box("steel", -W / 2, W / 2, 0.3, 0.45, z - 0.05, z + 0.05)  # chrome bumpers
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.55 - 0.12, sx * 0.55 + 0.12, 0.62, 0.74, hl - 0.03, hl + 0.01)
    ev.wheels(m, W, (-hl + 0.95, hl - 0.9), 0.31, 0.2)


road("me-classic-saloon", "Classic saloon, Middle East",
     "A boxy 4.7 m saloon of the 1970s to 1990s with chrome bumpers, still common on the streets of Cairo, Casablanca and Tehran.", "car", 150,
     old_saloon, seats=4, kw=70, empty=1.35, gross=1.85, fuel="petrol", per_km=0.095, rng=550, co2=220, price=9_000, available="1976",
     discontinued="2002", noise=74, nox=0.2, pm=4)


def petit_taxi(m):
    ev.car(m, 3.9, 1.68, 1.5, "me_taxi_red", "hatch")
    m.box("paint_white", -0.35, 0.35, 1.5, 1.64, -0.3, 0.1)


road("me-taxi-petit", "City taxi, Maghreb",
     "A 3.9 m red city taxi with a roof sign, the small cab licensed for its own city, as in Casablanca.", "taxi", 150, petit_taxi,
     seats=4, kw=60, empty=1.0, gross=1.5, fuel="petrol", per_km=0.058, rng=600, co2=135, price=13_000, available="1995", boarding=6.0)


def grand_taxi(m):
    ev.car(m, 4.75, 1.83, 1.5, "paint_black", "saloon", roof="paint_white")
    m.box("paint_white", -0.4, 0.4, 1.5, 1.62, -0.25, 0.15)
    for sx in (-1, 1):
        m.box("paint_white", sx * 0.915 - 0.015, sx * 0.915 + 0.015, 0.45, 0.62, -1.9, 1.9)


road("me-taxi-grand", "Long-distance taxi, Middle East",
     "A 4.75 m black saloon with a white roof, the cab that takes whole families across a city or between towns, as in Cairo and Tehran.",
     "taxi", 150, grand_taxi, seats=6, kw=110, empty=1.5, gross=2.2, fuel="petrol", per_km=0.08, rng=800, co2=185, price=24_000,
     available="1985", boarding=6.0)


def tuktuk(m):
    L, W, H = 2.7, 1.35, 1.75
    hl = L / 2
    m.taper("me_cairo_blue", W, W - 0.1, 0.3, 1.0, -hl + 0.1, hl - 0.5, -hl + 0.15, hl - 0.7)  # body
    m.taper("me_cairo_blue", W - 0.3, W - 0.4, 1.0, 1.25, hl - 1.0, hl - 0.2, hl - 0.9, hl - 0.45)  # nose
    m.taper("glass", W - 0.12, W - 0.3, 1.0, 1.55, hl - 0.95, hl - 0.4, hl - 0.9, hl - 0.6)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 1.55, H, -hl + 0.05, hl - 0.75)  # canopy
    for sx in (-1, 1):
        m.box("paint_black", sx * (W / 2 - 0.08) - 0.03, sx * (W / 2 - 0.08) + 0.03, 1.0, 1.55, -hl + 0.15, hl - 0.8)
    ev.wheels(m, W, (-hl + 0.55,), 0.27, 0.14)
    ev.spin_wheel(m, "tyre", 0.0, 0.27, hl - 0.2, 0.27, 0.14)


road("me-tuktuk", "Three-wheeler taxi, Middle East",
     "A 2.7 m three-wheeled covered taxi with a bench seat for three, the cheap short-hop cab of Egyptian and Iraqi towns.", "taxi", 55, tuktuk,
     seats=3, kw=7, empty=0.4, gross=0.65, fuel="petrol", per_km=0.03, rng=250, co2=75, price=3_500, available="2003", noise=78, axles=3,
     turn=4.0, doors=1, life_km=150_000, mdbf=20_000, acc=1.2, grade=18.0)


def motorbike(m):
    ev.motorcycle(m)
    m.box("paint_black", -0.2, 0.2, 0.9, 1.3, -0.95, -0.55)  # rear box


road("me-motorbike", "Motorbike, Middle East", "A 125 cc commuter motorbike with a rear box, the commonest vehicle of Tehran and Cairo.", "motorcycle", 100,
     motorbike, seats=2, kw=7, empty=0.12, gross=0.35, fuel="petrol", per_km=0.025, rng=300, co2=60, price=1_500, available="1980", noise=78,
     axles=2, turn=3.0, doors=1, acc=3.2, grade=30.0, life_km=100_000, mdbf=25_000, emergency=8.5)


def scooter(m):
    r = 0.22
    for z in (-0.5, 0.55):
        ev.spin_wheel(m, "tyre", 0, r, z, r, 0.12, seg=10)
    m.taper("me_pink", 0.4, 0.34, 0.3, 0.7, -0.6, 0.35, -0.5, 0.25)  # body
    m.box("paint_black", -0.14, 0.14, 0.72, 0.8, -0.55, 0.0)  # seat
    m.box("me_pink", -0.18, 0.18, 0.3, 1.0, 0.35, 0.5)  # leg shield
    m.beam("steel", (0, 0.4, 0.55), (0, 1.1, 0.45), 0.05)
    m.beam("paint_black", (-0.32, 1.1, 0.44), (0.32, 1.1, 0.44), 0.03)


road("me-scooter", "Scooter, Middle East", "A step-through scooter, light enough for the narrow lanes of old quarters.", "motorcycle", 80, scooter,
     seats=2, kw=5, empty=0.09, gross=0.3, fuel="petrol", per_km=0.02, rng=200, co2=45, price=1_200, available="1960", noise=72, axles=2,
     turn=2.5, doors=1, acc=2.2, grade=22.0, life_km=80_000, mdbf=25_000)


def minitruck(m):
    L, W = 3.4, 1.48
    hl = L / 2
    m.taper("paint_white", W, W, 0.3, 1.05, -hl, hl, -hl, hl - 0.05)
    m.taper("paint_white", W - 0.04, W - 0.14, 1.05, 1.85, hl - 1.45, hl - 0.2, hl - 1.3, hl - 0.4)
    m.taper("glass", W - 0.06, W - 0.16, 1.1, 1.8, hl - 1.4, hl - 0.25, hl - 1.28, hl - 0.4)
    m.box("paint_grey", -W / 2 + 0.03, W / 2 - 0.03, 1.05, 1.4, -hl + 0.03, hl - 1.5)  # open bed
    ev.wheels(m, W, (-hl + 0.55, hl - 0.6), 0.25, 0.16)


road("me-minitruck", "Minitruck, Middle East",
     "A 3.4 m forward-control minitruck with a small open bed, for market deliveries and every kind of small trade.", "van", 90, minitruck,
     seats=2, kw=40, empty=0.8, gross=1.5, fuel="petrol", per_km=0.07, rng=400, co2=165, price=9_000, available="1985", cargo_t=0.7,
     cargo_m3=1.6, cargo_kind="general", noise=73, doors=1, turn=4.2)


def panel_van(m):
    ev.panel_van(m)
    m.box("me_zellige", -1.015, 1.015, 0.9, 1.05, -2.9, 2.0)  # a stripe along the sides


road("me-panel-van", "Delivery van, Middle East", "A white 5.9 m panel van with a green stripe, for parcels, shops and trades.", "van", 150,
     panel_van, seats=2, kw=105, empty=1.9, gross=3.5, fuel="diesel", per_km=0.09, rng=900, co2=238, price=26_000, available="1990",
     cargo_t=1.2, cargo_m3=11.0, cargo_kind="parcels", doors=1, noise=72)


def lorry_cab(m, W, z0, z1, h, paint):
    ev.cab(m, W, z0, z1, h, paint)


def box_lorry(m):
    L, W = 8.6, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 2.9, "me_cairo_blue")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.2)
    m.box("paint_white", -W / 2, W / 2, 1.0, 3.7, -hl, hl - 2.35)
    m.box("me_cairo_blue", -W / 2 - 0.005, W / 2 + 0.005, 1.0, 1.25, -hl, hl - 2.35)
    ev.wheels(m, W, (-hl + 2.2, hl - 1.3), 0.5, 0.3)


road("me-box-lorry", "Box lorry, Middle East", "A 8.6 m two-axle lorry with a box body, 8 tonnes, for city and regional deliveries.", "lorry", 90, box_lorry,
     seats=1, kw=180, empty=6.5, gross=14.0, fuel="diesel", per_km=0.22, rng=1000, co2=580, price=75_000, available="1985", cargo_t=7.5,
     cargo_m3=34.0, cargo_kind="general", doors=1, boarding=5.0, turn=8.5, grade=18.0, nox=0.4, pm=10, noise=78, life_y=15, life_km=700_000,
     maint_km=0.12, maint_y=2_500)


def flatbed(m):
    L, W = 9.0, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 2.9, "me_rust")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.2)
    m.box("paint_black", -W / 2, W / 2, 1.0, 1.15, -hl, hl - 2.35)
    for sx in (-1, 1):
        m.box("me_rust", sx * (W / 2 - 0.03) - 0.03, sx * (W / 2 - 0.03) + 0.03, 1.15, 1.5, -hl, hl - 2.35)  # low side boards
    z0, z1 = -hl + 0.3, hl - 3.3  # a load of sacks, a third of the bed at a time from the front (#944)
    cv.goods_on_deck(m, [[("me_stone", -W / 2 + 0.2, W / 2 - 0.2, 1.15, 2.4, z1 - (z1 - z0) * (k + 1) / 3, z1 - (z1 - z0) * k / 3)] for k in range(3)])
    ev.wheels(m, W, (-hl + 2.3, hl - 1.3), 0.5, 0.3)


road("me-flatbed", "Flatbed lorry, Middle East", "A 9 m flatbed lorry with low side boards, for sacks, bricks and building materials, 10 tonnes.", "lorry", 90,
     flatbed, seats=1, kw=190, empty=6.8, gross=16.0, fuel="diesel", per_km=0.23, rng=1000, co2=600, price=70_000, available="1980", cargo_t=9.0,
     cargo_m3=22.0, cargo_kind="general", doors=1, turn=9.0, grade=18.0, nox=0.4, pm=10, noise=78, life_y=15, life_km=700_000, maint_km=0.12,
     maint_y=2_500)


def tipper(m):
    L, W = 8.2, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 3.0, "me_olive")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.2)
    cv.tipping_body(m, "me_olive", W, -hl, hl - 2.3, 0.95, 2.7, load="me_phosphate")  # dump body and its load of sand (#944)
    ev.wheels(m, W, (-hl + 1.3, -hl + 2.6, hl - 1.3), 0.5, 0.3)


road("me-tipper", "Tipper lorry, Middle East", "A three-axle tipper for sand, stone and spoil, the commonest lorry of a building boom, 18 tonnes.", "lorry", 80,
     tipper, seats=1, kw=250, empty=9.5, gross=26.0, fuel="diesel", per_km=0.3, rng=900, co2=790, price=95_000, available="1980", cargo_t=16.0,
     cargo_m3=10.0, cargo_kind="bulk", doors=1, axles=3, turn=9.5, grade=20.0, nox=0.45, pm=12, noise=80, life_y=12, life_km=600_000,
     maint_km=0.16, maint_y=3_000)


def water_tanker(m):
    L, W = 9.0, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 2.9, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.2)
    m.tube("me_dome_blue", (0, 2.0, -hl + 0.2), (0, 2.0, hl - 2.5), 1.2, 1.2, 14)
    m.box("paint_grey", -0.4, 0.4, 3.2, 3.35, -0.5, 0.5)
    ev.wheels(m, W, (-hl + 2.2, hl - 1.3), 0.5, 0.3)


road("me-water-tanker", "Water tanker, Middle East", "A 9 m rigid tanker with a blue barrel carrying drinking water to the districts the mains do not reach, 14 cubic metres.",
     "lorry", 90, water_tanker, seats=1, kw=200, empty=7.5, gross=22.0, fuel="diesel", per_km=0.26, rng=900, co2=690, price=85_000,
     available="1975", cargo_t=14.0, cargo_m3=14.0, cargo_kind="water", doors=1, turn=9.0, grade=16.0, nox=0.42, pm=10, noise=78, life_y=15,
     life_km=700_000, maint_km=0.13, maint_y=2_800)


def fuel_tanker(m):
    L, W = 10.5, 2.55
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 3.0, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.2)
    m.tube("paint_silver", (0, 2.05, -hl + 0.2), (0, 2.05, hl - 2.5), 1.1, 1.1, 14)
    m.tube("red_paint", (0, 2.05, -hl + 4.0), (0, 2.05, -hl + 4.5), 1.12, 1.12, 14)
    m.box("paint_grey", -0.4, 0.4, 3.1, 3.25, -1.0, 1.0)
    ev.wheels(m, W, (-hl + 2.6, -hl + 3.9, hl - 1.4), 0.5, 0.3)


road("me-fuel-tanker", "Fuel tanker, Middle East", "A three-axle rigid tanker for petrol and diesel from the refinery to the pumps, 20 cubic metres.", "lorry", 90,
     fuel_tanker, seats=1, kw=260, empty=10.0, gross=26.0, fuel="diesel", per_km=0.3, rng=1200, co2=790, price=140_000, available="1975",
     cargo_t=16.0, cargo_m3=20.0, cargo_kind="liquid", doors=1, axles=3, turn=10.0, grade=15.0, nox=0.45, pm=12, noise=79, life_y=15,
     life_km=800_000, maint_km=0.14, maint_y=3_200)


def artic_curtain(m):
    L, W = 16.5, 2.55
    hl = L / 2
    tractor, trailer = ev.semi_trailer(m, hl)
    ev.cab(tractor, W, hl - 2.3, hl, 3.6, "me_rust")
    tractor.taper("me_rust", W - 0.2, W - 0.4, 3.6, 3.85, hl - 2.3, hl - 0.6, hl - 2.2, hl - 0.9)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    trailer.box("me_stucco", -W / 2, W / 2, 1.2, 4.0, -hl, hl - 3.0)
    trailer.box("paint_grey", -W / 2, W / 2, 1.0, 1.2, -hl, hl - 3.0)
    ev.wheels(tractor, W, ev.TRACTOR_AXLES(hl), 0.5, 0.3)
    ev.wheels(trailer, W, ev.TRAILER_AXLES(hl), 0.5, 0.3)


_ARTIC = dict(seats=1, kw=330, empty=15.0, gross=40.0, fuel="diesel", per_km=0.32, rng=3000, co2=845, price=150_000, available="1985",
              doors=1, axles=6, turn=12.5, grade=12.0, nox=0.5, pm=15, noise=80, life_y=10, life_km=1_200_000, maint_km=0.11,
              maint_y=3_500, mdbf=100_000, age_share=0.3)
road("me-artic-curtain", "Articulated lorry, Middle East", "A tractor unit and a curtain-sided semi-trailer, 16.5 m, 40 tonnes, the long-haul freighter of the region's highways.",
     "lorry", 90, artic_curtain, cargo_t=25.0, cargo_m3=90.0, cargo_kind="general", **_ARTIC)


def artic_container(m):
    L, W = 16.5, 2.55
    hl = L / 2
    tractor, trailer = ev.semi_trailer(m, hl)
    ev.cab(tractor, W, hl - 2.3, hl, 3.6, "me_cairo_blue")
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    trailer.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 1.0, 1.2, -hl, hl - 3.0)
    node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
    node.box(cv.BOXES[1], -1.22, 1.22, 1.2, 3.8, -hl + 0.3, hl - 3.2)
    ev.wheels(tractor, W, ev.TRACTOR_AXLES(hl), 0.5, 0.3)
    ev.wheels(trailer, W, ev.TRAILER_AXLES(hl), 0.5, 0.3)


road("me-artic-container", "Container lorry, Middle East", "A tractor unit with a skeletal container trailer carrying one 40 ft box, 16.5 m, for the port roads, 40 tonnes.",
     "lorry", 90, artic_container, cargo_t=26.0, cargo_m3=67.0, cargo_kind="container", **_ARTIC)


# Live animals (#1365): sheep above all, on two levels in the lorry and three in the trailer, as inspectors saw in Turkey in
# 2013 and at its border in 2012 (eyesonanimals.com). No type with published figures was found, so both are typical lorries: all
# sizes, masses, loads and years are estimates (a sheep of 50 kg on a quarter of a square metre). No rail wagon of the
# region was found either; its railways use the general livestock wagon of core.freight-parts.
road("me-livestock-lorry", "Livestock lorry, Middle East", "A three-axle lorry with a slatted body open to the sky and two decks for 130 sheep, 6.5 tonnes, with a ramp at its back.",
     "other", 90, ev.livestock_rigid(L=9.5, W=2.5, H=3.3, paint="me_cairo_blue", liv=dict(body="me_rust", frame="paint_grey", ramp="me_rust"), decks=2, animal="sheep",
                                     floor=1.1, axles=(-3.45, -2.15, 3.45), roof=False),
     seats=1, kw=200, empty=9.0, gross=22.0, fuel="diesel", per_km=0.26, rng=1000, co2=690, price=90_000, available="1980", cargo_t=6.5, cargo_m3=34.0,
     cargo_kind="livestock", doors=1, axles=3, turn=9.5, grade=18.0, nox=0.42, pm=10, noise=78, life_y=15, life_km=700_000, maint_km=0.13, maint_y=3_000)
road("me-livestock-artic", "Livestock lorry with trailer, Middle East",
     "A tractor and a slatted semi-trailer with three decks for 380 sheep, 19 tonnes, with a ramp at its back, 16.5 m, for the long roads between the pastures and the cities.",
     "other", 90, ev.livestock_artic(paint="me_sand", liv=dict(body="paint_white", frame="me_olive", roof="paint_white", ramp="paint_grey"), decks=3, animal="sheep"),
     cargo_t=19.0, cargo_m3=90.0, cargo_kind="livestock", **_ARTIC)


def refuse(m):
    L, W = 9.5, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.2, hl, 3.0, "paint_white")
    m.taper("me_zellige", W, W - 0.3, 0.9, 3.5, -hl + 1.6, hl - 2.4, -hl + 1.7, hl - 2.6)
    m.taper("paint_grey", W, W - 0.2, 0.6, 3.1, -hl, -hl + 1.6, -hl + 0.3, -hl + 1.6)
    ev.wheels(m, W, (-hl + 2.6, -hl + 3.9, hl - 1.4), 0.5, 0.3)


road("me-refuse-lorry", "Refuse lorry, Middle East", "A three-axle refuse lorry with a rear loader, white with a green body.", "refuse", 80, refuse,
     seats=3, kw=240, empty=12.5, gross=26.0, fuel="diesel", per_km=0.45, rng=500, co2=1190, price=190_000, available="1990", cargo_t=10.0,
     cargo_m3=20.0, cargo_kind="refuse", doors=1, axles=3, turn=9.5, grade=15.0, nox=0.5, pm=12, noise=80, life_y=10, life_km=250_000,
     maint_km=0.9, maint_y=5_000, mdbf=10_000, age_share=0.4)


def fire_engine(m):
    L, W = 8.6, 2.5
    hl = L / 2
    lorry_cab(m, W, hl - 2.8, hl, 3.0, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.7, 3.1, -hl, hl - 2.9)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.9, 2.8, -hl + 0.3, hl - 3.1)
    m.box("paint_white", -W / 2 - 0.004, W / 2 + 0.004, 1.9, 2.1, -hl + 0.2, hl - 3.0)
    m.box("blue_paint", -0.8, 0.8, 3.0, 3.12, hl - 0.9, hl - 0.6)
    m.beam("aluminium", (-0.4, 3.15, -hl + 0.2), (-0.4, 3.15, hl - 3.2), 0.12)
    m.beam("aluminium", (0.4, 3.15, -hl + 0.2), (0.4, 3.15, hl - 3.2), 0.12)
    ev.wheels(m, W, (-hl + 2.0, hl - 1.5), 0.5, 0.3)


road("me-fire-engine", "Fire engine, Middle East", "A red fire engine with a water tank, hose reels and ladders on the roof.", "fire", 100, fire_engine,
     seats=5, kw=240, empty=11.0, gross=16.0, fuel="diesel", per_km=0.40, rng=500, co2=1060, price=330_000, available="1985", cargo_t=2.0,
     cargo_m3=6.0, cargo_kind="water", doors=2, boarding=3.0, turn=9.0, grade=20.0, nox=0.6, pm=15, noise=80, life_y=20, life_km=150_000,
     maint_km=1.0, maint_y=8_000, mdbf=15_000, age_share=0.7)


def police_car(m):
    ev.car(m, 4.8, 1.85, 1.5, "paint_white", "saloon")
    for sx in (-1, 1):
        m.box("me_green_police", sx * 0.925 - 0.02, sx * 0.925 + 0.02, 0.5, 0.8, -2.0, 2.0)
    m.box("blue_paint", -0.6, 0.6, 1.5, 1.62, -0.15, 0.15)


road("me-police-car", "Police car, Middle East", "A white saloon with a green side stripe and a light bar on the roof.", "police", 200, police_car,
     seats=3, kw=140, empty=1.7, gross=2.3, fuel="petrol", per_km=0.1, rng=800, co2=235, price=38_000, available="1985", crew=2,
     acc=3.5, brake=3.5, emergency=9.5, noise=71, life_y=6, life_km=250_000, maint_km=0.08, maint_y=900, mdbf=50_000, age_share=0.3)


def ambulance(m):
    L, W = 6.2, 2.2
    hl = L / 2
    lorry_cab(m, W - 0.15, hl - 1.6, hl, 2.4, "paint_white")
    m.box("paint_white", -W / 2, W / 2, 0.5, 2.8, -hl, hl - 1.6)
    for sx in (-1, 1):
        m.box("red_paint", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.0, 1.35, -hl + 0.1, hl - 1.7)
    m.box("blue_paint", -0.9, 0.9, 2.8, 2.9, hl - 1.8, hl - 1.6)
    ev.wheels(m, W, (-hl + 1.4, hl - 0.85), 0.38, 0.24)


road("me-ambulance", "Ambulance, Middle East", "A white box ambulance with a red band and a blue light bar.", "ambulance", 130, ambulance,
     seats=2, wheelchair=1, kw=120, empty=3.6, gross=5.0, fuel="diesel", per_km=0.14, rng=700, co2=370, price=95_000, available="1985", crew=2,
     doors=1, boarding=30.0, cargo_m3=0.0, turn=7.0, grade=25.0, noise=73, life_y=7, life_km=300_000, maint_km=0.15, maint_y=3_000,
     mdbf=30_000, age_share=0.4, acc=2.2, brake=2.5, emergency=7.5)


# --- The pack's writers ----------------------------------------------------------

import europe_city as ec  # noqa: E402
import asset_dates  # noqa: E402
import region_middle_east_city as city  # noqa: E402
from country_vehicles import check_doors, moving_parts, sections_toml, vehicle_toml  # noqa: E402

PACK_NAME = "Region pack: Middle East and North Africa"
PACK_DESCRIPTION = ("Trains, trams, buses, cars, taxis, lorries and service vehicles, courtyard houses, villas, apartment blocks, "
                    "towers, souks, offices, factories, schools, hospitals, mosques, farm buildings, street furniture and Arabic "
                    "signs in the manner of the Middle East and North Africa, from Morocco to Iran. Generic designs, no real makes or operators.")


def manifest():
    return f"""# {PACK_DESCRIPTION}
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = {quote(PACK_NAME)}
description = {quote(PACK_DESCRIPTION)}
author = "OpenSquare"
version = "{PACKAGE_VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets", "lua"]
category = "buildings"
# Schools, clinics, a hospital, fire and police stations, mosques, a church and a governorate building as this region's public services; written by this script.
services = ["services/middle-east.lua"]
"""


def vehicle_files():
    vehicles = [v for v in cv.VEHICLES if v["country"] == CTY]
    wanted = {v["id"] for v in vehicles}
    if len(wanted) != len(vehicles):
        sys.exit("middle-east: duplicate vehicle ids")
    for v in vehicles:
        f = cv.figures(v)
        if f["middle"] and f["middle"] not in wanted:
            sys.exit(f"{v['id']}: middle car {f['middle']} is not in the pack")
        for car in f["formation"]:
            if car not in wanted:
                sys.exit(f"{v['id']}: formation car {car} is not in the pack")
    return vehicles


def write_asset(folder, glb_mesh, aid, toml):
    os.makedirs(folder, exist_ok=True)
    write_glb(glb_mesh, os.path.join(folder, "model.glb"), aid)
    with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(toml)


def city_toml(a, lo, hi):
    toml = ec.asset_toml(a, lo, hi, SCRIPT, regions=[REGION], countries=a["countries"])
    lines = toml.split("\n")
    extra = []
    if a["available"]:
        extra.append(f'available = "{a["available"]}"')
    if a["discontinued"]:
        extra.append(f'discontinued = "{a["discontinued"]}"')
    after = next(l for l in lines if l.startswith("storeys = "))
    toml = "\n".join(line for l in lines for line in ([l] + extra if l == after else [l]))
    if a["id"] == "bus-stop-ac":
        toml = toml.rstrip("\n") + "\n\n[transport]\nstop_bays = 1\n"
    return toml


def check_city(entries):
    """Every growable (not a tower, which waits for the high-rise zones) must grow on some plot of a zone group it lists."""
    from europe_workplaces import ZONES
    refused = []
    for a in entries:
        if a["type"] not in ("residential", "commercial", "office", "industrial", "agricultural"):
            continue
        m = Mesh()
        a["build"](m)
        if a["recentre"]:
            ec.recentre(m)
        lo, hi = m.bounds()
        w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
        share = ec.growth(a, w, d, h)
        for group in a["zones"]:
            if not any(v > 0 for z, v in share.items() if ZONES[z]["group"] == group):
                refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, fits no plot of the '{group}' zones")
    if refused:
        sys.exit("\n".join(refused))


def write_pack(out, listing):
    vehicles = vehicle_files()
    entries = city.PACK
    ids = [a["id"] for a in entries] + [v["id"] for v in vehicles]
    if len(set(ids)) != len(ids):
        sys.exit("middle-east: duplicate asset ids")
    for a in entries:
        if a["id"] in asset_dates.DATES:
            sys.exit(f"{a['id']}: has dates of its own in asset_dates.py; the pack writes its own")
    check_city(entries)
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in set(ids):
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    write_text(os.path.join(out, "manifest.toml"), manifest())
    write_text(os.path.join(out, "services", "middle-east.lua"), services_lua())
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        check_doors(v["id"], m)
        lo, hi = m.bounds()
        toml = vehicle_toml(v, lo, hi, moving_parts(m), sections_toml(m), regions=[REGION])
        write_asset(os.path.join(assets_dir, v["id"]), m, v["id"], toml)
        if listing:
            print(f"{v['id']:28} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    for a in entries:
        m = Mesh()
        a["build"](m)
        if a["recentre"]:
            ec.recentre(m)
        lo, hi = m.bounds()
        write_asset(os.path.join(assets_dir, a["id"]), m, a["id"], city_toml(a, lo, hi))
        if listing:
            grows = ""
            if a["zones"]:
                share = ec.growth(a, hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0, lo[1]))
                grows = "  grows in " + (" ".join(f"{z}:{v:.0%}" for z, v in share.items() if v > 0) or "nothing")
            print(f"{a['id']:28} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):6.2f} m  {m.triangles():6d} tris{grows}")
    write_metas(out)
    print(f"{len(vehicles)} vehicles and {len(entries)} buildings, props and signs written to {os.path.relpath(out, REPO)}")


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


# --- Public services of the region (docs/design/SERVICES.md) -----------------------

def services_lua():
    p = PACK_ID
    return f'''-- The Middle East and North Africa's own public services (wave 15, #972): schools round a courtyard, flat-roofed
-- clinics and a hospital, police and fire stations, two mosques, an eastern church and a governorate building,
-- with the region's own fire engine, ambulance and patrol car. Region service types: the game hides these on a map
-- of another region. Written by {SCRIPT}; amounts are euros (upkeep a month, build cost once).
return {{
  categories = {{
    {{ id = "education.primary", name = "Primary schools", icon = "backpack" }},
    {{ id = "education.secondary", name = "Secondary schools", icon = "graduation-cap" }},
    {{ id = "health", name = "Healthcare", icon = "heart-pulse" }},
    {{ id = "hospitals", name = "Hospitals", icon = "hospital" }},
    {{ id = "fire", name = "Fire and rescue", icon = "flame" }},
    {{ id = "police", name = "Police", icon = "shield" }},
    {{ id = "civic", name = "Civic buildings", icon = "landmark" }},
    {{ id = "worship", name = "Places of worship", icon = "users" }},
  }},
  services = {{
    {{ id = "me.education.primary", name = "Primary school (courtyard)", category = "education.primary",
      assets = {{ "{p}/courtyard-primary-school" }},
      demand = "primary_pupils", capacity = 400, staff = 32,
      upkeep = 60000, build_cost = 4000000,
      range = 1000,
      shelter = 200,
      effects = {{ school = 72, quality = 3 }} }},

    {{ id = "me.education.secondary", name = "Secondary school (courtyard)", category = "education.secondary",
      assets = {{ "{p}/courtyard-secondary-school" }},
      demand = "secondary_pupils", capacity = 1000, staff = 85,
      upkeep = 180000, build_cost = 12000000,
      range = 2000,
      shelter = 400,
      effects = {{ school = 72, quality = 3 }} }},

    {{ id = "me.health.clinic", name = "Medical clinic", category = "health",
      assets = {{ "{p}/flat-roofed-clinic" }},
      demand = "residents", capacity = 9000, staff = 40,
      upkeep = 150000, build_cost = 3500000,
      range = 2500, travel = "drive", minutes = 10,
      effects = {{ healthcare = 75, quality = 2 }} }},

    {{ id = "me.health.hospital", name = "General hospital", category = "hospitals",
      assets = {{ "{p}/wing-hospital" }},
      demand = "residents", capacity = 120000, beds = 400, staff = 1700,
      upkeep = 5000000, build_cost = 80000000,
      range = 12000, travel = "drive", minutes = 20,
      effects = {{ healthcare = 30, quality = 2 }},
      vehicles = {{ count = 6, kind = "ambulance", length = 6.2, speed = 110,
                   service_time = 180, asset = "{p}/me-ambulance" }} }},

    {{ id = "me.fire.station", name = "Civil defence fire station", category = "fire",
      assets = {{ "{p}/flat-roofed-fire-station" }},
      demand = "residents", capacity = 50000, staff = 40,
      upkeep = 130000, build_cost = 3500000,
      range = 3500, travel = "drive",
      effects = {{ fire = 70, quality = 2 }},
      vehicles = {{ count = 4, kind = "fire", length = 8.6, speed = 90,
                   service_time = 300, asset = "{p}/me-fire-engine" }} }},

    {{ id = "me.police.station", name = "Police station", category = "police",
      assets = {{ "{p}/flat-roofed-police-station" }},
      demand = "residents", capacity = 40000, staff = 60,
      upkeep = 200000, build_cost = 4500000,
      range = 4000, travel = "drive",
      effects = {{ safety = 70, quality = 2 }},
      vehicles = {{ count = 6, kind = "police", length = 4.8, speed = 120,
                   service_time = 90, asset = "{p}/me-police-car" }} }},

    {{ id = "me.civic.governorate", name = "Governorate building", category = "civic",
      assets = {{ "{p}/governorate-building" }},
      demand = "residents", capacity = 250000, staff = 120,
      upkeep = 420000, build_cost = 11000000,
      range = 20000, travel = "drive", minutes = 30,
      effects = {{ quality = 3 }} }},

    {{ id = "me.worship.mosque", name = "Large mosque", category = "worship",
      assets = {{ "{p}/mosque-large" }},
      demand = "residents", capacity = 7000, staff = 8,
      upkeep = 9000, build_cost = 3000000,
      range = 2500, travel = "walk", minutes = 20,
      effects = {{ worship = 75, quality = 2 }} }},

    {{ id = "me.worship.mosque-maghreb", name = "Maghrebi mosque", category = "worship",
      assets = {{ "{p}/mosque-maghreb" }},
      demand = "residents", capacity = 5000, staff = 6,
      upkeep = 8000, build_cost = 2400000,
      range = 2500, travel = "walk", minutes = 20,
      effects = {{ worship = 70, quality = 2 }} }},

    {{ id = "me.worship.church", name = "Eastern church", category = "worship",
      assets = {{ "{p}/church-eastern" }},
      demand = "residents", capacity = 3000, staff = 3,
      upkeep = 6000, build_cost = 1800000,
      range = 1500, travel = "walk", minutes = 15,
      effects = {{ worship = 70, quality = 2 }} }},
  }},
}}
'''


# --- Names by culture (docs/MODDING.md "Names per culture") --------------------------
#
# Four cultures in Latin letters, invented pairings of common names and places, no one
# in particular. Each file is core.region-middle-east/names/<culture>.toml.

CULTURES = {
    "ar-maghreb": dict(
        comment="Maghrebi names (Morocco, Algeria, Tunisia, Libya), in Latin letters as on shop signs and letterboxes.",
        order='["{given} {family}"]',
        person=["{given_m} {family}", "{given_f} {family}", "{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade}", "{trade} {place}", "Maison {family}", "{family} et Fils", "{place} {trade}"],
        district=["{place} {area}", "Hay {place}", "Cite {place}", "Medina de {place}", "{place} Centre"],
        parts=dict(
            family=["Benali", "Alaoui", "Bennani", "Chraibi", "Tazi", "Amrani", "Idrissi", "Belkacem", "Mansouri", "Haddad", "Trabelsi", "Ben Salah",
                    "Saidi", "Berrada", "Ouazzani", "Khelifi"],
            given_m=["Youssef", "Mehdi", "Karim", "Amine", "Hamza", "Rachid", "Omar", "Nabil", "Sofiane", "Walid", "Anis", "Hicham"],
            given_f=["Fatima", "Salma", "Khadija", "Nadia", "Leila", "Imane", "Yasmine", "Samira", "Amel", "Houda", "Meryem", "Souad"],
            trade=["Epicerie", "Boulangerie", "Menuiserie", "Quincaillerie", "Imprimerie", "Pharmacie", "Garage", "Librairie", "Transports",
                   "Textiles", "Ceramique", "Cafe"],
            place=["Andalous", "Atlas", "Jardin", "Kasbah", "Medina", "Palmeraie", "Sahel", "Zitouna", "Mimosa", "Oasis", "Riad", "Bab Sidi"],
            area=["Quartier", "Souk", "Place", "Corniche", "Cite", "Hay"],
        )),
    "ar-mashriq": dict(
        comment="Levantine, Egyptian and Iraqi names (Egypt, Jordan, Iraq), in Latin letters as on shop signs and letterboxes.",
        order='["{given} {family}"]',
        person=["{given_m} {family}", "{given_f} {family}", "{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade}", "{family} and Sons {trade}", "{place} {trade}", "{trade} {place}", "Al-{family} {trade}"],
        district=["{place} {area}", "Hay {place}", "Al-{place}", "{place} Square", "New {place}"],
        parts=dict(
            family=["Hassan", "Mahmoud", "Ibrahim", "Khalil", "Nasser", "Saleh", "Haddad", "Yousef", "Abdallah", "Mansour", "Farouk", "Qasim",
                    "Suleiman", "Darwish", "Shaheen", "Awad"],
            given_m=["Ahmed", "Mohamed", "Omar", "Khaled", "Tarek", "Samir", "Hossam", "Ziad", "Karim", "Fadi", "Bassem", "Ali"],
            given_f=["Mona", "Rania", "Layla", "Nour", "Hala", "Dina", "Salwa", "Reem", "Maha", "Huda", "Amira", "Rasha"],
            trade=["Trading", "Furniture", "Bakery", "Pharmacy", "Printing", "Electronics", "Sweets", "Auto Parts", "Tailoring", "Hardware",
                   "Travel", "Stationery"],
            place=["Nile", "Zamalek", "Citadel", "Garden", "Cedar", "Jasmine", "Olive", "Orchard", "Spring", "Palm", "Sunrise", "Rose"],
            area=["Quarter", "Square", "District", "Street", "Heights", "Market"],
        )),
    "ar-gulf": dict(
        comment="Gulf Arabic names (Saudi Arabia, the Emirates), in Latin letters as on shop signs and letterboxes.",
        order='["{given} {family}"]',
        person=["{given_m} {family}", "{given_f} {family}", "{given_m} {family}", "{given_f} {family}"],
        firm=["{family} Trading", "{family} {trade}", "{place} {trade}", "Al {place} {trade}", "{family} Group"],
        district=["{place} {area}", "Al {place}", "{place} Bay", "{place} Towers", "{place} Gardens"],
        parts=dict(
            family=["Al Harbi", "Al Qahtani", "Al Mutairi", "Al Dosari", "Al Zahrani", "Al Shamsi", "Al Nuaimi", "Al Mazrouei", "Al Ghamdi",
                    "Al Otaibi", "Al Suwaidi", "Al Hashimi"],
            given_m=["Abdullah", "Faisal", "Khalid", "Saud", "Majid", "Sultan", "Rashid", "Hamad", "Turki", "Nasser", "Salem", "Mansour"],
            given_f=["Noura", "Maha", "Latifa", "Aisha", "Reem", "Fatima", "Mariam", "Sara", "Hessa", "Shamma", "Lulwa", "Dana"],
            trade=["Trading", "Contracting", "Properties", "Electronics", "Catering", "Logistics", "Motors", "Perfumes", "Jewellery", "Fisheries",
                   "Textiles", "Pharmacy"],
            place=["Corniche", "Marina", "Dune", "Falcon", "Pearl", "Oasis", "Palm", "Horizon", "Desert Rose", "Gulf", "Harbour", "Dhow"],
            area=["District", "Quarter", "Heights", "Bay", "Gardens", "Souq"],
        )),
    "fa": dict(
        comment="Persian names (Iran), in Latin letters as on shop signs and letterboxes.",
        order='["{given} {family}"]',
        person=["{given_m} {family}", "{given_f} {family}", "{given_m} {family}", "{given_f} {family}"],
        firm=["{family} {trade}", "{trade} {place}", "{place} {trade}", "{family} and Brothers", "{family} {trade} Co."],
        district=["{place} {area}", "{place}-e {place2}", "Shahrak-e {place}", "Khiaban-e {place}", "{place} Square"],
        parts=dict(
            family=["Hosseini", "Rahimi", "Karimi", "Ahmadi", "Moradi", "Jafari", "Rezaei", "Mohammadi", "Sadeghi", "Hashemi", "Kazemi",
                    "Taheri", "Farahani", "Mirzaei", "Najafi", "Ghorbani"],
            given_m=["Reza", "Ali", "Mehdi", "Hamid", "Arash", "Kaveh", "Babak", "Farhad", "Navid", "Saeed", "Darius", "Omid"],
            given_f=["Zahra", "Maryam", "Shirin", "Leila", "Narges", "Parisa", "Roya", "Sara", "Mina", "Azadeh", "Neda", "Taraneh"],
            trade=["Bazaar", "Carpets", "Bakery", "Pharmacy", "Printing", "Pottery", "Electronics", "Saffron", "Tiles", "Travel", "Hardware", "Cafe"],
            place=["Golestan", "Narges", "Yas", "Azadi", "Chenar", "Sepid", "Bahar", "Atashgah", "Darya", "Shahr", "Baq", "Mehr"],
            place2=["Bala", "Pain", "Jadid", "Qadim", "Shomal", "Jonub"],
            area=["Bazaar", "Square", "District", "Quarter", "Boulevard", "Garden"],
        )),
}


def toml_list(name, values):
    lines = [f"{name} = ["]
    for i in range(0, len(values), 6):
        lines.append("  " + ", ".join(quote(v) for v in values[i:i + 6]) + ",")
    lines.append("]")
    return "\n".join(lines)


def names_toml(culture, c):
    out = [f"# {c['comment']} Invented pairings of common names, no one in particular (#972).",
           f"# Generated by {SCRIPT}: change the script, not this file.",
           f"culture = {quote(culture)}", "",
           "# Resident names (issue #758): given and family names are drawn apart, so a household shares its family name.",
           f"person_order = {c['order']}", "spouses_keep_names = false", "",
           "[patterns]",
           "person = [" + ", ".join(quote(p) for p in c["person"]) + "]",
           "firm = [" + ", ".join(quote(p) for p in c["firm"]) + "]",
           "district = [" + ", ".join(quote(p) for p in c["district"]) + "]", "",
           "[parts]"]
    for key, values in c["parts"].items():
        out.append(toml_list(key, values))
    return "\n".join(out) + "\n"


def write_names(out):
    folder = os.path.join(out, "names")
    for culture, c in CULTURES.items():
        write_text(os.path.join(folder, f"{culture}.toml"), names_toml(culture, c))


# --- The region kits (docs/MODDING.md "Region kits") ---------------------------------

# country: (name, culture, currency code, symbol, price scale: units to the euro the game's prices are in)
KITS = {
    "eg": ("Egypt", "ar-mashriq", "EGP", "E£", 50.0),
    "ma": ("Morocco", "ar-maghreb", "MAD", "MAD", 10.5),
    "dz": ("Algeria", "ar-maghreb", "DZD", "DA", 145.0),
    "tn": ("Tunisia", "ar-maghreb", "TND", "DT", 3.3),
    "ly": ("Libya", "ar-maghreb", "LYD", "LD", 5.2),
    "sa": ("Saudi Arabia", "ar-gulf", "SAR", "SAR", 4.0),
    "ae": ("United Arab Emirates", "ar-gulf", "AED", "AED", 4.0),
    "ir": ("Iran", "fa", "IRR", "IRR", 45000.0),
    "iq": ("Iraq", "ar-mashriq", "IQD", "IQD", 1400.0),
    "jo": ("Jordan", "ar-mashriq", "JOD", "JD", 0.77),
}
# Turkey and Cyprus are in two regions (europe and middle-east, #1348): no kit is written for them here, a country has one.
LIMITS = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130]


def kit_toml(code, name, culture, cur, symbol, scale):
    return f"""# {name} as a region kit (wave 15, #972): metric units, white-on-red speed limit signs with Western digits,
# white centre lines, driving on the right, {cur}. Generated by {SCRIPT}.
id = "{code}"
name = {quote(name)}
{calendar_lines(code)[0]}
countries = ["{code.upper()}"]
units = "metric"
culture = "{culture}"            # {PACK_ID}/names/{culture}.toml
buildings = "MiddleEast"        # the building tradition generated buildings are drawn in
region = "{REGION}"             # the world region (#962): its assets grow and are offered here
traffic = "right"               # the side new games on these maps keep to
picture = "{PACK_ID}/courtyard-house"
packages = ["core.europe-signs", "{PACK_ID}", "core.names"]

[signs]
id = "{code}"
model_prefix = "core.europe-signs/speed-limit-"
limits = [{", ".join(str(x) for x in LIMITS)}]
lane_signs = false

# The models the game places by itself, in this region's own designs (#962).
[models]
lamp = "{PACK_ID}/street-lamp-gulf"
stop = "{PACK_ID}/sign-stop-ar"

[markings]
centre_colour = "white"
dash_length = 3.0
dash_gap = 9.0
fast_dash_length = 3.0
fast_dash_gap = 9.0
fast_from = 20.0
parking_edge = "none"
buffer_edge = "solid"
give_way_teeth = true
mouth_edge = "none"

[currency]
code = "{cur}"
symbol = {quote(symbol)}
format = "{{amount}} {{symbol}}"
price_scale = {scale}
"""


def kit_manifest():
    desc = "Metric units, speed signs, white centre lines, local currencies and the names of the Middle East and North Africa, for ten countries."
    return f"""# Region kits for Egypt, Morocco, Algeria, Tunisia, Libya, Saudi Arabia, the Emirates, Iran, Iraq and Jordan (wave 15, #972): data only.
# Generated by {SCRIPT}; see docs/MODDING.md "Region kits".
id = "{KIT_ID}"
name = "Region kits: Middle East and North Africa"
description = {quote(desc)}
author = "OpenSquare"
version = "{PACKAGE_VERSION}"
game = ">=0.1"
api = "1"
kind = ["lua"]
category = "rules"
"""


def write_kits(out):
    write_text(os.path.join(out, "manifest.toml"), kit_manifest())
    keep = {f"{code}.toml" for code in KITS}
    folder = os.path.join(out, "regions")
    os.makedirs(folder, exist_ok=True)
    for entry in sorted(os.listdir(folder)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in keep:
            os.remove(os.path.join(folder, entry))
    for code, (name, culture, cur, symbol, scale) in KITS.items():
        write_text(os.path.join(folder, f"{code}.toml"), kit_toml(code, name, culture, cur, symbol, scale))
    write_metas(out)
    print(f"{len(KITS)} region kits written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=PACKAGES_DIR, help="folder the package folders are written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size, triangles and growth")
    args = ap.parse_args()
    pack = os.path.join(args.root, PACK_ID)
    write_pack(pack, args.list)
    write_names(pack)
    write_metas(pack)
    write_kits(os.path.join(args.root, KIT_ID))


if __name__ == "__main__":
    main()
