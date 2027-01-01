#!/usr/bin/env python3
"""Generates core.region-south-asia: generic models inspired by the designs of South Asia (#971, #779).

    python3 Tools/assets/region_south_asia.py [--list] [--out FOLDER]

The region pack of South Asia (India, Pakistan, Bangladesh, Sri Lanka, Nepal, Bhutan and the Maldives): rolling
stock, buses, road vehicles, buildings and street furniture, each tagged `regions = ["south-asia"]`, so they enter
the menus and growth where that region is active (wave 15, #1348). Everything is generic: the shapes, sizes and
colours are those of the region's own designs (the broad-gauge electric and diesel locomotives and coaches, the
crowded suburban unit, the auto-rickshaw, the double-decker, the truck-art lorry, the chawl and the
reinforced-concrete walk-up with its roof tanks, the shikhara temple, the stupa and the gurdwara), with no
operator's livery, logo or name, and none copies a real building.

Rail stock runs on 1676 mm (the Indian broad gauge, loading gauge 3.66 m by 4.27 m, a raised pantograph
included) at 25 kV 50 Hz, except the standard-gauge metros and bullet train, the tram on 1435 mm, and the
762 mm hill railway. Buses and the double-decker have their doors on the left (traffic keeps left).
Rolling stock is drawn with the parts of country_vehicles.py (imported, not copied); buildings are fitted to
the default ruleset's plots with the same test as europe_city.py. Deterministic, original work, MIT.

Besides the assets the pack holds its service types (services/south-asia.lua), the name cultures
(names/*.toml) and the region kits (regions/*.toml).
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, quote, region_lines, write_metas  # noqa: E402
from europe_vehicles import (  # noqa: E402
    car, cab, check_doors, door, moving_parts, sections_toml, spin_wheel, split, wheels)
import country_vehicles as cv  # noqa: E402
from region_calendars import calendar_lines  # noqa: E402
import europe_city as ec  # noqa: E402

REGION = "south-asia"
PACK_ID = "core.region-south-asia"
VERSION = "1.0.0"
SCRIPT = "Tools/assets/region_south_asia.py"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

# The rolling-stock helpers know a pack by its country key: register this one without editing them.
cv.COUNTRIES[REGION] = ("South Asia", "")
cv.ISO[REGION] = ""

BROAD = 1676          # Indian broad gauge
STD = 1435
HILL = 762
AC25 = "25kV 50Hz"
DC750 = "750V DC"

MATERIALS.update({
    "dirt": (0.62, 0.50, 0.36, 0.0, 0.95),
    # Walls: the washes of the region's streets.
    "wash_turquoise": (0.30, 0.66, 0.66, 0.0, 0.9),
    "wash_ochre": (0.84, 0.64, 0.30, 0.0, 0.9),
    "wash_pink": (0.86, 0.56, 0.58, 0.0, 0.9),
    "wash_yellow": (0.92, 0.80, 0.38, 0.0, 0.9),
    "wash_mint": (0.62, 0.80, 0.68, 0.0, 0.9),
    "wash_sky": (0.55, 0.72, 0.86, 0.0, 0.9),
    "wash_saffron": (0.93, 0.55, 0.14, 0.0, 0.85),
    "wash_cream": (0.90, 0.85, 0.70, 0.0, 0.9),
    "wash_maroon": (0.52, 0.18, 0.16, 0.0, 0.9),
    "stained_concrete": (0.56, 0.54, 0.50, 0.0, 0.98),   # monsoon-stained RC frame and infill
    "sandstone_red": (0.70, 0.36, 0.26, 0.0, 0.95),
    "sandstone_buff": (0.80, 0.66, 0.46, 0.0, 0.95),
    "marble_white": (0.94, 0.93, 0.90, 0.1, 0.5),
    "laterite": (0.62, 0.34, 0.22, 0.0, 1.0),
    "mud": (0.58, 0.46, 0.34, 0.0, 1.0),
    "thatch": (0.72, 0.60, 0.36, 0.0, 1.0),
    "tile_country": (0.66, 0.28, 0.18, 0.0, 0.85),
    "tin_roof": (0.58, 0.60, 0.62, 0.5, 0.6),
    "tin_rust": (0.52, 0.32, 0.22, 0.4, 0.8),
    "tank_black": (0.08, 0.08, 0.09, 0.0, 0.7),
    "tank_blue": (0.15, 0.30, 0.55, 0.0, 0.7),
    "tarp_blue": (0.18, 0.40, 0.72, 0.0, 0.7),
    "tarp_orange": (0.92, 0.50, 0.12, 0.0, 0.7),
    "tarp_green": (0.20, 0.55, 0.30, 0.0, 0.7),
    "saffron_flag": (0.95, 0.50, 0.10, 0.0, 0.7),
    "gold": (0.88, 0.70, 0.22, 0.8, 0.35),
    "kiln_brick": (0.60, 0.26, 0.16, 0.0, 0.95),
    "ac_unit": (0.88, 0.89, 0.90, 0.1, 0.5),
    "ceramic_blue": (0.18, 0.40, 0.70, 0.0, 0.6),
    # Vehicles.
    "bus_red": (0.74, 0.12, 0.10, 0.2, 0.45),
    "bus_green": (0.12, 0.45, 0.28, 0.2, 0.45),
    "bus_blue": (0.14, 0.34, 0.62, 0.2, 0.45),
    "bus_cream": (0.90, 0.84, 0.66, 0.1, 0.5),
    "cab_yellow": (0.95, 0.76, 0.08, 0.2, 0.45),
    "truck_red": (0.78, 0.14, 0.10, 0.2, 0.45),
    "truck_blue": (0.10, 0.36, 0.70, 0.2, 0.45),
    "truck_green": (0.12, 0.52, 0.28, 0.2, 0.45),
    "truck_yellow": (0.96, 0.78, 0.10, 0.2, 0.45),
    "truck_pink": (0.88, 0.30, 0.52, 0.2, 0.45),
    "truck_wood": (0.62, 0.42, 0.22, 0.0, 0.8),
    "tractor_red": (0.72, 0.12, 0.10, 0.3, 0.45),
    "canvas": (0.86, 0.80, 0.62, 0.0, 0.9),
    "chrome": (0.80, 0.82, 0.84, 0.9, 0.25),
    "livery_blue_cream": (0.30, 0.50, 0.74, 0.2, 0.45),
    "livery_teal": (0.08, 0.50, 0.52, 0.25, 0.4),
    "livery_saffron": (0.95, 0.55, 0.10, 0.2, 0.45),
    "livery_hill_green": (0.10, 0.36, 0.22, 0.2, 0.5),
})


def L(*xs):
    return [list(x) for x in xs]


# =============================================================================
# The registry: everything the pack holds
# =============================================================================

BUILDINGS = []   # growables, services and props (types of europe_city.asset)
EXTRAS = set()   # tier-2 models, the ones to drop first when the pack must shrink


def building(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=None, basement_levels=1,
             depth_m=None, footing=None, icon=None, available="1900", tower=False, placement=None, extra=False,
             transport=None, props_menu=False):
    """Registers a building or prop. `tower`: stands in a high-rise zone (`residential_tower`, `business_district`).
    `props_menu`: only the props menu puts it up (#1476)."""
    def wrap(fn):
        BUILDINGS.append(dict(id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
                              households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
                              depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing,
                              icon=icon, centred=False, recentre=True, footing_at=None, available=available, tower=tower,
                              placement=placement, transport=transport, props_menu=props_menu, build=fn))
        if extra:
            EXTRAS.add(id)
        return fn
    return wrap


def prop(id, name, description, icon=None, available="1900", extra=False, footing=(0.8, 0.8), transport=None,
         props_menu=False):
    return building(id, name, description, "prop", basement_levels=0, depth_m=1.0, footing=footing, icon=icon,
                    available=available, extra=extra, transport=transport, props_menu=props_menu)


# =============================================================================
# Rail
# =============================================================================
#
# Figures are those of the types that inspire them (docs/ASSETS.md "South Asia"); what the types' data sheets do not
# give is an estimate in the manner of the country packs. Every 1676 mm body stays inside the Indian loading gauge,
# 3.66 m by 4.27 m with a raised pantograph (checked below).

C = REGION
COUPLER = cv.COUPLER


def liv(body, **k):
    return dict(body=body, **k)


# --- Long distance ----------------------------------------------------------
cv.hauled(C, "in-express-loco-electric", "Express electric locomotive, broad gauge",
          "A six-axle Co-Co electric locomotive of 6 350 kW for 25 kV lines on the Indian broad gauge, 160 km/h with its coaches.",
          "in-express-coach", "Express coach, broad gauge",
          "A steel passenger coach of 23.5 m with a vestibule at each end, barred windows and roof ventilators, for the long-distance trains of the broad gauge.",
          cars=18, speed=130, gauge=BROAD, power=[AC25], loco_liv=liv("livery_teal", band="paint_grey", front="paint_grey", roof="paint_grey"),
          coach_liv=liv("livery_blue_cream", band="paint_white", lower="paint_grey", roof="paint_silver"),
          kind="intercity", L_loco=20.6, W=3.1, H=3.5, L_coach=23.5, coach_H=3.95, coach_W=3.25, electric=True, coach_seats=72,
          kw=6350, loco_mass=123.0, loco_axles=6, per_km=26.0, loco_dates=("1995", None), coach_dates=("1955", None),
          loco_speed=160)

cv.add(C, "in-express-loco-diesel", "Express diesel locomotive, broad gauge",
       "A six-axle Co-Co diesel-electric locomotive of 3 100 kW for the unwired lines of the broad gauge, 130 km/h with its coaches.",
       "locomotive", 130, lambda m: cv.locomotive(m, 19.1, 3.1, 3.9, liv("livery_teal", band="paint_grey", front="paint_grey", roof="paint_grey"),
                                                  BROAD, electric=False, axles=6),
       seats=0, standing=0, crew=1, doors=0, max_units=2, gauge=BROAD, power=(), kind="intercity", cars=18, end_cars=1,
       middle="in-express-coach", acc=0.35, brake=0.5, emergency=0.9, power_kw=3100, empty=120.0, gross=120.0, axles=6, turn=80.0,
       grade=2.5, price=4_800_000, life_y=35, life_km=8_000_000, maint_km=1.6, maint_y=60_000, mdbf=100_000, age_share=0.4,
       available="1995", primary="diesel", per_km=5.0, range_km=1800, noise=94, **cv.diesel_emissions(5.0))

cv.high_speed(C, "in-semi-hs", "Semi-high-speed trainset",
              "A self-propelled eight-car chair-car trainset with a sloped nose and no locomotive, 160 km/h on the broad gauge under 25 kV.",
              cars=8, speed=160, gauge=BROAD, power=[AC25], liv=liv("paint_white", band="livery_saffron", front="paint_grey", roof="paint_grey", nose="paint_white"),
              L_end=24.0, L_mid=23.5, W=3.25, H=3.5, nose=4.5, seats_end=44, seats_mid=78, kwh_car=3.4, available="2019",
              mid_name="Semi-high-speed trainset, middle car")

cv.high_speed(C, "in-bullet", "Bullet train",
              "A ten-car standard-gauge high-speed trainset with a long beaked nose, 320 km/h at 25 kV, for a dedicated line.",
              cars=10, speed=320, gauge=STD, power=[AC25], liv=liv("paint_white", band="livery_teal", front="paint_white", roof="paint_grey", nose="paint_white"),
              L_end=25.0, L_mid=25.0, W=3.35, H=3.6, nose=9.0, seats_end=40, seats_mid=80, kwh_car=3.2, available="2027",
              mid_name="Bullet train, middle car")

# --- Commuter, regional and metro --------------------------------------------
cv.emu(C, "in-suburban-emu", "Suburban unit, broad gauge",
       "A twelve-car crowded suburban unit at the widest the Indian loading gauge allows, four wide doorways a side that stay open in service, 25 kV, for the busiest commuter lines.",
       cars=12, speed=100, gauge=BROAD, power=[AC25], liv=liv("livery_blue_cream", band="paint_white", front="paint_grey", roof="paint_grey"),
       L=21.3, W=3.6, H=3.45, kind="commuter", seats=96, standing=250, doors=4, door_w=1.5, boarding=1.0, step_free=False,
       available="1962", acc=0.75, empty=46.0, gross=70.0)
cv.emu(C, "in-memu", "Medium-distance unit, broad gauge",
       "A three-car 25 kV unit for suburban and short intercity runs on the broad gauge, 110 km/h.",
       cars=3, speed=110, gauge=BROAD, power=[AC25], liv=liv("livery_teal", band="paint_white", front="paint_grey", roof="paint_grey"),
       L=23.0, W=3.25, H=3.5, kind="commuter", seats=90, standing=90, doors=2, door_w=1.3, available="1994", ends=("slope", "slope"), nose=1.5)
cv.emu(C, "in-demu", "Diesel unit, broad gauge",
       "A three-car diesel multiple unit for the branch and regional lines of the broad gauge that have no wire, 105 km/h.",
       cars=3, speed=105, gauge=BROAD, power=[], diesel=True, liv=liv("livery_hill_green", band="paint_white", front="paint_grey", roof="paint_grey"),
       L=23.0, W=3.25, H=3.6, kind="intercity", seats=88, standing=80, doors=2, door_w=1.3, available="1999")
cv.metro(C, "in-metro-car", "Metro car, 25 kV overhead",
         "One 21.8 m car of a six-car standard-gauge metro train from 25 kV overhead wire, 3.2 m wide with wide doors, in the manner of South Asia's newest metros.",
         cars=6, speed=90, gauge=STD, power=[AC25], third_rail=False, L=21.8, W=3.2, H=3.55, doors=4,
         liv=liv("paint_silver", band="livery_teal", front="livery_teal", roof="paint_grey"), seats=50, standing=300, available="2002")
cv.metro(C, "bd-metro-car", "Metro car, third rail",
         "One 20.5 m car of a six-car standard-gauge metro train on a 750 V third rail, slim and automated, in the manner of Dhaka's elevated line.",
         cars=6, speed=100, gauge=STD, power=[DC750], L=20.5, W=3.0, H=3.6, doors=4,
         liv=liv("paint_white", band="livery_saffron", front="paint_grey", roof="paint_grey"), seats=48, standing=240, available="2022")
EXTRAS.update(["bd-metro-car"])
cv.metro(C, "in-light-rail", "Light rail vehicle, South Asia",
         "A 26 m high-floor articulated light rail vehicle of two bodies under 750 V wires, standard gauge, coupled in trains of up to five.",
         cars=5, speed=80, gauge=STD, power=[DC750], third_rail=False, kind="light_rail", L=26.0, W=2.65, H=3.6, doors=4,
         liv=liv("paint_white", band="livery_saffron", front="livery_saffron", roof="paint_grey"), seats=56, standing=130, empty=38.0, gross=52.0,
         axles=6, turn=25.0, grade=6.0, price=3_600_000, available="2020", sections=([0.0], [[8.5, 0.0], [0.0, -8.5]]))
EXTRAS.update(["in-light-rail"])

# --- Freight locomotives ------------------------------------------------------
cv.freight_loco(C, "in-freight-electric", "Freight electric locomotive, broad gauge",
                "A six-axle Co-Co electric locomotive of 6 120 kW for the heavy goods trains of the broad gauge under 25 kV, 100 km/h.",
                cv.box_loco(20.6, 3.1, 3.5, liv("livery_hill_green", band="cab_yellow", front="cab_yellow", roof="paint_grey"), BROAD, COUPLER,
                            trucks=(3, 3), electric=True, r=0.52),
                speed=100, gauge=BROAD, power=[AC25], kw=6120, mass=123.0, axles=6, per_km=30.0, available="1998", acc=0.25, price=5_000_000)
cv.freight_loco(C, "in-freight-diesel", "Freight diesel locomotive, broad gauge",
                "A six-axle Co-Co diesel-electric hood locomotive of 2 980 kW for goods trains on the unwired lines of the broad gauge, 105 km/h.",
                cv.hood_loco(19.0, 3.1, 4.1, liv("livery_hill_green", band="cab_yellow", front="cab_yellow", roof="paint_grey"), BROAD, axles=3, r=0.52),
                speed=105, gauge=BROAD, power=[], electric=False, kw=2980, mass=126.0, axles=6, per_km=4.6, available="2002", acc=0.2,
                price=3_800_000)
cv.freight_loco(C, "in-shunter", "Shunting locomotive, broad gauge",
                "A four-axle diesel yard switcher for the broad gauge's yards and terminals, 75 km/h.",
                cv.shunter(14.0, 3.0, 3.9, liv("cab_yellow", band="paint_black", front="paint_black", roof="paint_grey"), BROAD, COUPLER, cab="end",
                           trucks=(2, 2), r=0.5),
                speed=75, gauge=BROAD, power=[], electric=False, kw=900, mass=75.0, axles=4, per_km=1.8, available="1968", price=1_600_000,
                turn=60.0)

# --- Wagons -----------------------------------------------------------------
cv.wagon(C, "in-covered-wagon", "Covered wagon, broad gauge",
         "A four-axle covered wagon with a sliding door on each side, for sacks, cement and food grain on the broad gauge.",
         cv.covered_wagon(13.0, 3.05, 1.2, 4.0, BROAD, COUPLER, liv("tin_rust", roof="paint_grey", door="paint_black"), door=2.4),
         speed=100, gauge=BROAD, tare=24.0, payload=61.0, kind="general", m3=105.0, loading=40, available="1980", price=95_000)
cv.wagon(C, "in-tank-wagon", "Tank wagon, broad gauge",
         "A four-axle tank wagon of 60 tonnes for fuel oil and petrol on the broad gauge.",
         cv.tank_wagon(12.0, 3.0, 1.1, 1.4, BROAD, COUPLER, liv("paint_black", band="paint_white", dome="paint_grey")),
         speed=100, gauge=BROAD, tare=26.0, payload=60.0, kind="liquid", m3=70.0, loading=60, available="1975", price=110_000)
cv.wagon(C, "in-hopper-wagon", "Hopper wagon, broad gauge",
         "A four-axle open bottom-discharge hopper for coal, ore and stone on the broad gauge.",
         cv.hopper_wagon(12.8, 3.1, 1.15, 3.7, BROAD, COUPLER, liv("tin_rust", rim="paint_black")),
         speed=100, gauge=BROAD, tare=23.0, payload=65.0, kind="bulk", m3=70.0, loading=20, available="1975", price=100_000)
cv.wagon(C, "in-container-flat", "Container flat wagon, broad gauge",
         "A four-axle flat wagon of 20.4 m for a 40 ft and a 20 ft container, on the broad gauge.",
         cv.flat_wagon(20.4, 3.0, 1.2, BROAD, COUPLER, [(12.19, 2.59, cv.BOXES[0]), (6.06, 2.59, cv.BOXES[2])]),
         speed=100, gauge=BROAD, tare=20.0, payload=64.0, kind="container", m3=100.0, loading=20, available="1994", price=120_000)
cv.wagon(C, "in-open-wagon", "Open wagon, broad gauge",
         "A four-axle high-sided open wagon for coal, ore, stone and steel, the commonest goods wagon of the broad gauge.",
         cv.open_wagon(10.7, 3.05, 1.2, 3.6, BROAD, COUPLER, liv("tin_rust"), stakes=5),
         speed=100, gauge=BROAD, tare=24.0, payload=61.0, kind="general", m3=82.0, loading=30, available="1960", price=90_000)
cv.wagon(C, "in-covered-hopper", "Covered hopper wagon, broad gauge",
         "A four-axle covered hopper for cement, fertiliser and food grain, filled through roof hatches.",
         cv.hopper_wagon(12.0, 3.0, 1.15, 3.65, BROAD, COUPLER, liv("paint_grey", roof="paint_silver"), covered=True),
         speed=100, gauge=BROAD, tare=22.0, payload=62.0, kind="bulk", m3=78.0, loading=30, available="1985", price=105_000)
EXTRAS.update(["in-covered-hopper"])


def guard_van(L=11.0, W=3.0, deck=1.15):
    def build(m):
        cv.underframe(m, L, W, deck, BROAD, COUPLER, inset=2.4, r=0.46, spacing=1.8)
        hl = L / 2
        m.box("tin_rust", -W / 2 + 0.05, W / 2 - 0.05, deck, deck + 2.3, -hl + 0.95, hl - 0.95)
        m.taper("paint_grey", W - 0.1, W - 0.9, deck + 2.3, deck + 2.6, -hl + 0.95, hl - 0.95, -hl + 1.05, hl - 1.05)
        m.box("paint_grey", -0.8, 0.8, deck + 2.6, deck + 3.05, -1.0, 1.0)          # the cupola
        m.box("glass", -0.7, 0.7, deck + 2.65, deck + 2.95, 1.0, 1.04)
        m.box("glass", -0.7, 0.7, deck + 2.65, deck + 2.95, -1.04, -1.0)
        cv.side_boxes(m, "glass", W, deck + 1.0, deck + 1.8, -1.6, -0.6, proud=0.02)
        cv.side_boxes(m, "glass", W, deck + 1.0, deck + 1.8, 0.6, 1.6, proud=0.02)
        m.box("red_paint", -W / 2 + 0.1, W / 2 - 0.1, deck + 2.2, deck + 2.3, hl - 1.3, hl - 0.95)   # the tail board
        for sz in (-1, 1):  # the rails of the verandah at each end
            z = sz * (hl - 0.95)
            m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, deck + 1.0, deck + 1.06, z - 0.02, z + 0.02)
    return build


cv.wagon(C, "in-guard-van", "Guard's van, broad gauge",
         "A four-axle brake van with a glazed cupola that rides at the end of every goods train on the broad gauge, with no payload.",
         guard_van(), speed=100, gauge=BROAD, tare=18.0, payload=0.0, kind="general", m3=0.0, loading=0, available="1950", price=70_000, units=1)
EXTRAS.update(["in-guard-van"])

# --- The hill railway, 762 mm --------------------------------------------------
cv.freight_loco(C, "in-hill-loco", "Hill railway locomotive, 762 mm",
                "A small four-axle diesel locomotive in hill green for the 762 mm mountain railways, 30 km/h, hauling its coaches up gradients of 4 %.",
                cv.narrow_loco(7.4, 2.2, 3.0, liv("livery_hill_green", band="cab_yellow", front="cab_yellow", roof="paint_grey"), HILL, axles=4, r=0.3),
                speed=30, gauge=HILL, power=[], electric=False, kw=240, mass=22.0, axles=4, per_km=2.2, available="1955", price=600_000,
                grade=4.5, turn=25.0, train=(4, "in-hill-coach"), kind="intercity", system="")
cv.add(C, "in-hill-coach", "Hill railway coach, 762 mm",
       "A small four-wheel-bogie passenger coach of the 762 mm mountain railways, cream and green with big windows and a verandah at each end.",
       "train", 30,
       lambda m: cv.rail_car(m, 10.5, 2.3, 3.2, liv("livery_hill_green", band="bus_cream", lower="bus_cream", roof="paint_grey"), HILL, floor=0.8,
                             ends=(None, None), door_zs=[3.8, -3.8], door_w=0.8, wheel_r=0.3, bogie_base=1.3),
       seats=36, standing=14, wheelchair=0, crew=0, doors=2, boarding=3.0, max_units=6, gauge=HILL, kind="intercity", acc=0.0, brake=0.5,
       emergency=0.9, empty=8.0, gross=11.0, turn=25.0, grade=0.0, price=250_000, life_y=40, life_km=3_000_000, maint_km=0.2, maint_y=4_000,
       mdbf=300_000, available="1955")
EXTRAS.update(["in-hill-loco", "in-hill-coach"])


# --- The Kolkata-type tram ----------------------------------------------------
def classic_tram(m):
    """A double-ended two-bogie car of 12.5 m with a clerestory roof, wide window bays and open doorways, a trolley pole to the wire."""
    L, W = 12.5, 2.4
    hl = L / 2 - 0.15
    floor, belt, top = 0.75, 1.5, 3.05
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.42, floor, -hl + 0.3, hl - 0.3)
    bw = W - 0.04                                                                    # behind its windows and doors (#1712)
    m.box("livery_blue_cream", -bw / 2, bw / 2, floor, belt, -hl, hl)                # lower panels
    m.box("paint_white", -W / 2 - 0.005, W / 2 + 0.005, belt - 0.12, belt, -hl, hl)  # waist band
    m.box("bus_cream", -bw / 2, bw / 2, belt, top - 0.3, -hl, hl)
    m.box("livery_blue_cream", -W / 2 - 0.005, W / 2 + 0.005, top - 0.3, top - 0.12, -hl, hl)   # letterboard
    cv.window_row(m, W, -hl + 0.3, hl - 0.3, belt + 0.1, top - 0.4, [(-4.9, -3.5), (3.5, 4.9)], pane=1.1)
    cv.doors_both_sides(m, W, [-4.2, 4.2], 1.0, floor, top - 0.4, leaf="paint_black", frame="paint_black")
    for sgn in (1, -1):
        z = sgn * hl
        m.box("glass", -W / 2 + 0.25, W / 2 - 0.25, belt + 0.1, top - 0.45, *sorted((z - sgn * 0.02, z + sgn * 0.03)))
        m.box("paint_black", -W / 2 + 0.3, W / 2 - 0.3, 0.55, 0.72, *sorted((z, z + sgn * 0.28)))   # lifeguard tray
        for sx in (-1, 1):
            head = m.child("headlight" + ("+z" if sgn > 0 else "-z"), (sx * 0.55, 1.05, z + sgn * 0.02))
            head.box("light_head", -0.09, 0.09, -0.08, 0.08, -0.005, 0.005)
            tail = m.child("taillight" + ("+z" if sgn > 0 else "-z"), (sx * 0.25, 1.05, z + sgn * 0.02))
            tail.box("light_tail", -0.06, 0.06, -0.06, 0.06, -0.005, 0.005)
    m.taper("paint_grey", W - 0.1, W - 0.7, top - 0.12, top + 0.1, -hl + 0.1, hl - 0.1, -hl + 0.4, hl - 0.4)
    m.box("paint_grey", -0.5, 0.5, top + 0.1, top + 0.3, -hl + 1.2, hl - 1.2)                 # clerestory
    m.box("paint_black", -0.3, 0.3, top + 0.3, top + 0.45, 0.2, 0.9)
    m.beam("paint_black", (0, top + 0.45, 0.6), (0, 5.4, -hl + 0.5), 0.06)                      # the trolley pole
    m.box("steel", -0.06, 0.06, 5.35, 5.45, -hl + 0.35, -hl + 0.65)
    split(m, [], [[hl - 2.4, -hl + 2.4]])
    for z in (-hl + 2.4, hl - 2.4):
        cv.bogie_at(m, z, STD, r=0.33, base=1.5)


cv.add(C, "in-classic-tram", "Classic tram, South Asia",
       "A 12.5 m double-ended two-bogie tram with a clerestory roof, wide window bays and open doorways, cream with a blue band, as on the oldest city tramway of the region: standard gauge, 550 V and a trolley pole.",
       "tram", 40, classic_tram, seats=54, standing=70, wheelchair=0, crew=1, doors=2, boarding=1.5, step_free=False, max_units=1,
       gauge=STD, power=("550V DC", "600V DC"), kind="tram", acc=0.9, brake=1.0, emergency=2.5, power_kw=120, empty=14.0, gross=23.0,
       axles=4, turn=11.0, grade=6.0, primary="overhead_wire", per_km=1.1, price=900_000, life_y=40, life_km=2_000_000, maint_km=1.0,
       maint_y=20_000, mdbf=20_000, noise=74, available="1900")
cv.tram(C, "in-low-floor-tram", "Low-floor tram, South Asia",
        "A 27 m five-section low-floor tram on standard gauge under 750 V wire, for the cities that are building new tramways.",
        sections=[6.5, 3.5, 7.0, 3.5, 6.5], speed=70, gauge=STD, power=("750V DC",), W=2.65, H=3.45, seats=60, standing=150,
        liv=liv("paint_white", lower="livery_saffron", front="livery_saffron"), available="2018")


# =============================================================================
# Road vehicles
# =============================================================================

def road(vid, name, description, role, speed, build, *, seats, standing=0, wheelchair=0, crew=1, doors=2, boarding=5.0,
         step_free=False, cargo_t=0.0, cargo_m3=0.0, cargo_kind="", loading=0.0, performance, energy, costs, available, side=None,
         axles=2, extra=False, max_units=1):
    """One road vehicle. performance = (acc, brake, emergency, kW, empty t, gross t, turning radius, grade %);
    energy = (source, per km, range km, co2 g/km, NOx g/km, particulates mg/km, noise dB);
    costs = (price EUR, life years, life km, residual %, maintenance EUR/km, EUR/year, mean distance between failures km)."""
    acc, brake, emerg, kw, empty, gross, turn, grade = performance
    primary, per_km, range_km, co2, nox, pm, noise = energy
    price, life_y, life_km, residual, m_km, m_y, mdbf = costs
    fig = dict(mode="road", gauge=0, seats=seats, standing=standing, wheelchair=wheelchair, crew=crew, doors=doors, boarding=boarding,
               step_free=step_free, cargo_t=cargo_t, cargo_m3=cargo_m3, cargo_kind=cargo_kind, loading=loading, max_units=max_units,
               acc=acc, brake=brake, emergency=emerg, power_kw=kw, empty=empty, gross=gross, axles=axles, turn=turn, grade=grade,
               primary=primary, per_km=per_km, range_km=range_km, co2=co2, nox=nox, pm=pm, noise=noise,
               price=price, life_y=life_y, life_km=life_km, residual=residual, maint_km=m_km, maint_y=m_y, growth=5, mdbf=mdbf,
               available=available, side=side)
    cv.add(C, vid, name, description, role, speed, build, **fig)
    if extra:
        EXTRAS.add(vid)


def fuel(source, per_km, range_km, co2, nox, pm, noise):
    return (source, per_km, range_km, co2, nox, pm, noise)


PETROL = ("petrol", 0.06, 600, 140, 0.03, 1, 70)
DIESEL = ("diesel", 0.07, 800, 185, 0.45, 12, 72)
CNG = ("cng", 0.07, 400, 120, 0.05, 2, 70)


def lamps_rear(m, hl, W, y=0.75):
    for sx in (-1, 1):
        m.box("red_paint", sx * (W / 2 - 0.25) - 0.1, sx * (W / 2 - 0.25) + 0.1, y, y + 0.15, -hl - 0.01, -hl + 0.03)


# --- Cars ---------------------------------------------------------------------
road("in-mini-hatch", "Mini hatchback", "A tiny three-door hatchback of 3.4 m, the car that put a family on the road.", "car", 120,
     lambda m: car(m, 3.4, 1.48, 1.5, "paint_silver", "hatch"), seats=4, performance=(2.2, 3.0, 8.5, 35, 0.65, 1.05, 4.6, 28),
     energy=PETROL, costs=(6_500, 12, 250_000, 5, 0.04, 400, 60_000), available="1983", doors=2)
road("in-hatchback", "Small hatchback", "A five-door hatchback of 3.85 m, the commonest new car of its cities.", "car", 150,
     lambda m: car(m, 3.85, 1.7, 1.55, "paint_navy", "hatch"), seats=5,
     performance=(2.6, 3.0, 8.5, 60, 0.9, 1.4, 4.9, 28), energy=PETROL, costs=(8_500, 12, 280_000, 5, 0.045, 450, 65_000), available="2000")
road("in-compact-saloon", "Compact saloon", "A sub-4 m notchback saloon with a short boot, built small to stay in a tax class.", "car", 150,
     lambda m: car(m, 3.99, 1.68, 1.52, "paint_white", "saloon"), seats=5, performance=(2.5, 3.0, 8.5, 62, 0.95, 1.45, 4.9, 28),
     energy=("diesel", 0.05, 800, 130, 0.25, 6, 68), costs=(9_500, 12, 300_000, 5, 0.05, 450, 65_000), available="2010")


def compact_suv(m):
    car(m, 4.3, 1.8, 1.67, "paint_grey", "estate")
    m.box("paint_black", -0.7, 0.7, 1.67, 1.71, -1.2, 0.6)        # roof rails


road("in-compact-suv", "Compact SUV", "A 4.3 m sport utility vehicle with a high stance and roof rails.", "car", 170,
     compact_suv, seats=5, performance=(2.6, 3.0, 8.5, 85, 1.3, 1.8, 5.3, 35), energy=("diesel", 0.065, 800, 150, 0.3, 8, 69),
     costs=(14_000, 12, 320_000, 5, 0.055, 500, 65_000), available="2012")
road("in-people-carrier", "People carrier", "A seven-seat multi-utility vehicle of 4.5 m, the family and the small-taxi workhorse.", "car", 150,
     lambda m: car(m, 4.5, 1.75, 1.75, "paint_silver", "estate"), seats=7, performance=(2.2, 3.0, 8.5, 75, 1.6, 2.3, 5.2, 30),
     energy=("diesel", 0.075, 800, 160, 0.3, 8, 70), costs=(15_000, 12, 400_000, 5, 0.06, 500, 65_000), available="2002")


def pickup(m):
    L, W = 5.3, 1.85
    hl = L / 2
    cab(m, W, hl - 2.2, hl - 0.4, 1.8, "paint_white", low=0.55)
    m.box("paint_white", -W / 2, W / 2, 0.55, 1.0, hl - 0.6, hl)                   # bonnet
    m.box("paint_white", -W / 2, W / 2, 0.6, 1.05, -hl, hl - 2.2)                    # the load bed
    for sx in (-1, 1):
        m.box("paint_white", sx * (W / 2 - 0.04), sx * (W / 2 - 0.04) + sx * 0.04, 1.05, 1.4, -hl, hl - 2.3)
    m.box("paint_white", -W / 2, W / 2, 1.05, 1.4, -hl, -hl + 0.06)
    lamps_rear(m, hl, W)
    wheels(m, W, (-hl + 1.1, hl - 1.0), 0.38, 0.25)


road("in-pickup", "Double-cab pickup", "A 5.3 m double-cab pickup with an open load bed, the farmer's, the trader's and the police station's vehicle alike.", "van", 130,
     pickup, seats=5, cargo_t=1.0, cargo_m3=1.4, cargo_kind="general", loading=5, performance=(2.0, 3.0, 8.0, 100, 1.9, 2.9, 6.0, 35),
     energy=("diesel", 0.095, 800, 200, 0.5, 10, 72), costs=(16_000, 12, 400_000, 5, 0.07, 600, 60_000), available="1990")

# --- Taxis ----------------------------------------------------------------------


def classic_taxi(m):
    car(m, 4.3, 1.65, 1.55, "cab_yellow", "saloon", roof="paint_black")
    m.box("paint_black", -0.25, 0.25, 1.55, 1.7, -0.5, -0.1)         # the roof sign


def cab_saloon(m):
    car(m, 4.4, 1.7, 1.5, "paint_white", "saloon")
    m.box("cab_yellow", -0.25, 0.25, 1.5, 1.62, -0.5, -0.1)


road("in-classic-taxi", "Classic taxi", "A rounded 1950s-style four-door saloon in black and yellow with a roof sign, the taxi of the old cities.", "taxi", 110,
     classic_taxi, seats=4, performance=(1.8, 2.8, 8.0, 55, 1.3, 1.8, 5.5, 25), energy=PETROL,
     costs=(11_000, 15, 500_000, 5, 0.06, 600, 40_000), available="1958", doors=4)
road("in-cab-saloon", "Cab saloon", "A white four-door saloon with a roof light, booked by app or hailed on the street.", "taxi", 140,
     cab_saloon, seats=4, performance=(2.4, 3.0, 8.5, 70, 1.1, 1.6, 5.2, 28), energy=CNG,
     costs=(10_000, 8, 500_000, 5, 0.05, 500, 60_000), available="2012", extra=True, doors=4)


def auto_rickshaw(m):
    """A three-wheeler: one front wheel, a driver's bench under a canvas hood, a rear bench for two or three, no doors."""
    hl = 1.3
    W = 1.4
    spin_wheel(m, "tyre", 0, 0.25, hl - 0.45, 0.25, 0.12)
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * (W / 2 - 0.1), 0.25, -hl + 0.45, 0.25, 0.12)
    m.taper("cab_yellow", 0.7, 0.9, 0.5, 1.1, hl - 0.6, hl, hl - 0.6, hl - 0.2)      # the nose
    m.taper("cab_yellow", W, W, 0.4, 1.0, -hl, hl - 0.8, -hl, hl - 0.8)               # body
    m.box("paint_black", -0.55, 0.55, 1.0, 1.1, -hl + 0.1, hl - 0.9)                 # seat
    m.box("glass", -0.65, 0.65, 1.05, 1.6, hl - 0.9, hl - 0.85)                       # windscreen
    for sx in (-1, 1):
        m.box("paint_black", sx * (W / 2 - 0.04) - 0.02, sx * (W / 2 - 0.04) + 0.02, 1.0, 1.65, hl - 0.95, hl - 0.9)
        m.box("paint_black", sx * (W / 2 - 0.04) - 0.02, sx * (W / 2 - 0.04) + 0.02, 1.0, 1.65, -hl + 0.1, -hl + 0.15)
    m.taper("paint_black", W, W - 0.1, 1.65, 1.75, -hl + 0.05, hl - 0.8, -hl + 0.1, hl - 0.9)  # canvas hood
    m.box("paint_black", -0.04, 0.04, 0.9, 1.3, hl - 0.6, hl - 0.55)                  # handlebar post
    m.box("paint_black", -0.35, 0.35, 1.28, 1.34, hl - 0.6, hl - 0.52)


road("in-auto-rickshaw", "Auto-rickshaw", "A three-wheeler with a canvas hood, handlebar steering and a bench for three, the cheap hired ride of the region.", "taxi", 55,
     auto_rickshaw, seats=3, doors=1, boarding=3.0, performance=(1.5, 2.5, 7.0, 6, 0.4, 0.65, 3.0, 20), energy=("cng", 0.02, 150, 60, 0.02, 1, 72),
     costs=(2_800, 10, 300_000, 5, 0.03, 250, 30_000), available="1957", axles=3)


def e_rickshaw(m):
    """A battery four-seat three-wheeler with a flat roof and an open back step."""
    hl, W = 1.4, 1.0
    spin_wheel(m, "tyre", 0, 0.22, hl - 0.4, 0.22, 0.12)
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * (W / 2 - 0.06), 0.22, -hl + 0.5, 0.22, 0.12)
    m.taper("paint_teal", W, W, 0.35, 0.9, -hl, hl - 0.2, -hl, hl - 0.5)
    m.box("paint_black", -0.4, 0.4, 0.9, 1.0, -hl + 0.1, hl - 1.0)
    for sx in (-1, 1):
        for z in (-hl + 0.1, hl - 1.0):
            m.box("paint_black", sx * (W / 2 - 0.04) - 0.02, sx * (W / 2 - 0.04) + 0.02, 1.0, 1.75, z, z + 0.05)
    m.box("paint_teal", -W / 2, W / 2, 1.75, 1.82, -hl + 0.05, hl - 1.0)
    m.box("glass", -0.4, 0.4, 1.0, 1.7, hl - 1.0, hl - 0.95)
    m.box("trim_white", -0.12, 0.12, 0.5, 0.65, hl - 0.2, hl - 0.15)


road("in-e-rickshaw", "Battery rickshaw", "A light battery three-wheeler for four with a flat roof and an open back, the feeder ride of narrow streets.", "taxi", 25,
     e_rickshaw, seats=4, doors=1, boarding=3.0, performance=(0.8, 2.0, 5.0, 1.5, 0.35, 0.65, 3.0, 12),
     energy=("battery", 0.06, 90, 0, 0, 0, 55), costs=(1_700, 6, 150_000, 5, 0.02, 150, 20_000), available="2010", axles=3)


def cycle_rickshaw(m):
    r = 0.33
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * 0.5, r, -0.95, r, 0.05, seg=12)
    spin_wheel(m, "tyre", 0, r, 0.55, r, 0.05, seg=12)
    m.box("paint_black", -0.55, 0.55, 0.45, 0.5, -1.2, -0.3)                         # the passengers' seat
    m.box("tarp_blue", -0.5, 0.5, 0.5, 0.95, -1.2, -1.05)
    m.taper("tarp_orange", 0.9, 0.9, 0.95, 1.55, -1.25, -0.35, -1.15, -0.55)         # the folding hood
    m.beam("paint_black", (0, r, 0.55), (0, 0.9, 0.2), 0.04)
    m.beam("paint_black", (0, 0.9, 0.2), (0, 0.55, -0.3), 0.05)
    m.box("paint_black", -0.1, 0.1, 0.9, 0.97, 0.0, 0.25)                           # the rider's saddle
    m.beam("paint_black", (-0.3, 1.05, 0.55), (0.3, 1.05, 0.55), 0.03)


road("in-cycle-rickshaw", "Cycle rickshaw", "A pedal tricycle with a hooded bench behind the rider, still the slow short ride of old town lanes.", "bicycle", 15,
     cycle_rickshaw, seats=2, crew=1, doors=1, boarding=3.0, step_free=True, performance=(0.5, 1.5, 4.0, 0.15, 0.06, 0.2, 3.0, 8),
     energy=("muscle", 0.0, 0.0, 0, 0, 0, 0), costs=(250, 8, 80_000, 5, 0.01, 40, 5_000), available="1930", axles=3)


def motorbike(m, paint="red_paint", seat="paint_black", scooter=False):
    r = 0.3
    for z in ((-0.62, 0.62) if scooter else (-0.7, 0.7)):
        spin_wheel(m, "tyre", 0, r, z, r, 0.12, seg=12)
    if scooter:
        m.taper(paint, 0.4, 0.34, 0.25, 0.7, -0.6, 0.35, -0.5, 0.3)                    # the body
        m.taper(paint, 0.32, 0.3, 0.3, 1.05, 0.4, 0.62, 0.45, 0.58)                    # the leg shield
        m.box(seat, -0.15, 0.15, 0.7, 0.8, -0.6, 0.1)
        m.beam("steel", (0, r, 0.62), (0, 1.0, 0.55), 0.06)
    else:
        m.taper("paint_black", 0.3, 0.28, 0.35, 0.75, -0.35, 0.4, -0.3, 0.3)
        m.taper(paint, 0.34, 0.26, 0.75, 0.98, -0.1, 0.45, 0, 0.35)
        m.box(seat, -0.14, 0.14, 0.78, 0.88, -0.7, -0.05)
        m.beam("steel", (0, r, 0.7), (0, 1.0, 0.52), 0.06)
        m.box("steel", -0.04, 0.04, 0.45, 0.55, -0.85, -0.2)                            # the silencer
    m.beam("paint_black", (-0.35, 1.02, 0.52), (0.35, 1.02, 0.52), 0.035)


road("in-motorbike", "Commuter motorbike", "A 125 cc commuter motorcycle with a step-over frame, ridden by one to three.", "motorcycle", 90,
     lambda m: motorbike(m), seats=2, doors=1, boarding=4.0, performance=(2.2, 3.0, 8.0, 8, 0.12, 0.3, 2.5, 25),
     energy=("petrol", 0.025, 300, 60, 0.4, 20, 72), costs=(1_100, 12, 120_000, 5, 0.03, 150, 30_000), available="1965")
road("in-scooter", "Scooter", "A step-through scooter with a leg shield and a flat seat, for the family and the commute.", "motorcycle", 80,
     lambda m: motorbike(m, paint="paint_teal", scooter=True), seats=2, doors=1, boarding=4.0,
     performance=(1.8, 3.0, 8.0, 6, 0.1, 0.28, 2.3, 20), energy=("petrol", 0.022, 250, 50, 0.3, 15, 70),
     costs=(1_000, 12, 100_000, 5, 0.025, 120, 30_000), available="1958")

# --- Vans and light goods -------------------------------------------------------


def minivan(m):
    L, W, H = 3.4, 1.5, 1.8
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.3, H, -hl, hl - 0.3, -hl + 0.02, hl - 0.5)
    m.taper("paint_white", W, W - 0.1, 0.3, 1.0, hl - 0.3, hl, hl - 0.3, hl - 0.1)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.0, H - 0.15, hl - 0.52, hl - 0.46)
    for sx in (-1, 1):
        m.box("glass", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.0, 1.55, -hl + 0.4, hl - 0.8)
    lamps_rear(m, hl, W, 0.5)
    wheels(m, W, (-hl + 0.75, hl - 0.65), 0.28, 0.17)


road("in-minivan", "Small van", "A boxy 3.4 m van that is a family carrier in the morning and a delivery van by noon.", "van", 100,
     minivan, seats=5, cargo_t=0.4, cargo_m3=2.6, cargo_kind="parcels", loading=8, doors=3, performance=(1.8, 3.0, 8.0, 30, 0.8, 1.3, 4.5, 28),
     energy=PETROL, costs=(6_000, 12, 250_000, 5, 0.05, 400, 50_000), available="1984")


def mini_truck(m):
    L, W = 3.8, 1.5
    hl = L / 2
    cab(m, W, hl - 1.3, hl, 1.7, "paint_white", low=0.4)
    m.box("paint_white", -W / 2, W / 2, 0.5, 0.75, -hl, hl - 1.3)
    for sx in (-1, 1):
        m.box("paint_white", sx * (W / 2 - 0.03), sx * (W / 2 - 0.03) + sx * 0.03, 0.75, 1.15, -hl, hl - 1.35)
    m.box("paint_white", -W / 2, W / 2, 0.75, 1.15, -hl, -hl + 0.04)
    lamps_rear(m, hl, W, 0.55)
    wheels(m, W, (-hl + 0.7, hl - 0.7), 0.3, 0.17)


road("in-mini-truck", "Mini truck", "A 0.75-tonne pickup mini truck with a drop-side bed, the small trader's lorry.", "van", 80, mini_truck,
     seats=2, cargo_t=0.75, cargo_m3=2.0, cargo_kind="general", loading=8, doors=2, performance=(1.4, 2.8, 7.0, 25, 1.0, 1.8, 4.6, 25),
     energy=("diesel", 0.05, 600, 140, 0.3, 6, 70), costs=(6_500, 12, 300_000, 5, 0.05, 400, 50_000), available="2005")


def cargo_auto(m):
    hl, W = 1.7, 1.4
    spin_wheel(m, "tyre", 0, 0.25, hl - 0.4, 0.25, 0.12)
    for sx in (-1, 1):
        spin_wheel(m, "tyre", sx * (W / 2 - 0.1), 0.25, -hl + 0.55, 0.25, 0.12)
    m.taper("paint_white", 0.8, 0.9, 0.5, 1.3, hl - 1.0, hl - 0.1, hl - 1.0, hl - 0.2)
    m.box("glass", -0.4, 0.4, 0.95, 1.25, hl - 0.15, hl - 0.1)
    m.box("paint_white", -W / 2, W / 2, 0.55, 0.7, -hl, hl - 1.0)
    for sx in (-1, 1):
        m.box("paint_white", sx * (W / 2 - 0.03), sx * (W / 2 - 0.03) + sx * 0.03, 0.7, 1.05, -hl, hl - 1.05)
    m.box("paint_white", -W / 2, W / 2, 0.7, 1.05, -hl, -hl + 0.04)
    m.taper("paint_black", 0.9, 0.9, 1.3, 1.34, hl - 1.0, hl - 0.2, hl - 1.0, hl - 0.2)


road("in-cargo-auto", "Cargo three-wheeler", "A three-wheeled goods carrier with a driver's cab and an open bed, for markets and short hauls.", "van", 50, cargo_auto,
     seats=2, doors=1, cargo_t=0.5, cargo_m3=1.8, cargo_kind="general", loading=8, performance=(1.2, 2.5, 6.0, 8, 0.45, 0.95, 3.5, 18),
     energy=("diesel", 0.04, 400, 120, 0.3, 5, 74), costs=(2_800, 10, 250_000, 5, 0.03, 250, 30_000), available="1975", extra=True, axles=3)

# --- Lorries --------------------------------------------------------------------


def box_lorry(m):
    L, W = 7.3, 2.3
    hl = L / 2
    cab(m, W, hl - 1.9, hl, 2.7, "truck_blue", low=0.5)
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.3, hl - 1.9)
    m.box("paint_white", -W / 2, W / 2, 0.95, 3.0, -hl, hl - 2.0)
    m.box("truck_red", -W / 2 - 0.01, W / 2 + 0.01, 0.95, 1.2, -hl, hl - 2.0)
    lamps_rear(m, hl, W, 0.7)
    wheels(m, W, (-hl + 1.5, hl - 1.1), 0.46, 0.26)


road("in-box-lorry", "Box lorry", "A medium two-axle lorry with a closed box body of four tonnes for city and town deliveries.", "lorry", 80, box_lorry,
     seats=1, doors=1, cargo_t=4.0, cargo_m3=24.0, cargo_kind="general", loading=25, performance=(1.0, 2.0, 6.0, 120, 4.0, 7.5, 8.5, 18),
     energy=("diesel", 0.2, 600, 420, 1.0, 20, 78), costs=(26_000, 12, 700_000, 5, 0.11, 1500, 40_000), available="1985")


def truck_art_lorry(m):
    """A three-axle rigid with a high wooden body, painted in panels, with a crested cab: the 'truck art' of the region's highways."""
    L, W = 11.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.3, hl, 3.1, "truck_green", low=0.55)
    m.box("truck_red", -W / 2 + 0.05, W / 2 - 0.05, 3.1, 3.25, hl - 2.3, hl - 0.2)   # the roof crest
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.3)
    m.box("truck_wood", -W / 2, W / 2, 1.0, 1.35, -hl, hl - 2.4)                      # the deck
    bodies = ["truck_red", "truck_yellow", "truck_blue", "truck_pink", "truck_green"]
    n = len(bodies)
    z0, z1 = -hl, hl - 2.4
    for i, mat in enumerate(bodies):
        a, b = z0 + (z1 - z0) * i / n, z0 + (z1 - z0) * (i + 1) / n
        for sx in (-1, 1):
            m.box(mat, min(sx * (W / 2 - 0.05), sx * W / 2), max(sx * (W / 2 - 0.05), sx * W / 2), 1.35, 2.5, a, b)   # side boards
    m.box("truck_wood", -W / 2, W / 2, 1.35, 3.0, z0, z0 + 0.08)
    m.box("truck_wood", -W / 2, W / 2, 1.35, 3.3, z1 - 0.08, z1)                        # the headboard over the cab
    m.box("truck_yellow", -W / 2 + 0.3, W / 2 - 0.3, 2.5, 3.2, z1 - 0.3, z1 - 0.1)
    lamps_rear(m, hl, W, 0.7)
    wheels(m, W, (-hl + 1.6, -hl + 3.0, hl - 1.3), 0.5, 0.3)


road("in-truck-art-lorry", "Painted heavy lorry", "A three-axle rigid lorry of 25 tonnes with a high wooden body painted in bright panels and a crested cab, as on the highways of the region.", "lorry", 70,
     truck_art_lorry, seats=2, doors=1, cargo_t=25.0, cargo_m3=60.0, cargo_kind="general", loading=45, axles=3,
     performance=(0.7, 1.8, 5.5, 200, 9.0, 31.0, 11.0, 14), energy=("diesel", 0.3, 800, 650, 1.8, 30, 80),
     costs=(45_000, 15, 1_000_000, 5, 0.15, 2000, 30_000), available="1980")


# A livestock lorry (#1365), role "other" so that ordinary goods never ride in it. Sourced: India's rules for the transport of
# animals give a floor of 6.9 by 2.4 m 12 cattle of 300 to 400 kg (Transport of Animals (Amendment) Rules, 2009, table II, awbi.gov.in, read in a search extract).
# Estimates: everything else, the open top and the paint in the manner of the region's highway lorries. By rail there is no wagon
# of its own: the rules of 1978 put up to ten cattle in an ordinary goods wagon of the broad gauge and six on the metre gauge, and no
# size or weight of a cattle wagon was found, so the game's general livestock wagon serves here.
def cattle_lorry(m):
    from europe_vehicles import livestock_rigid
    L, W, H, floor, cab_l = 9.2, 2.4, 3.0, 1.1, 2.05
    hl = L / 2

    def crested(c, w, z0, z1, h):
        cab(c, w, z0, z1, h, "truck_red", low=0.55)
        c.box("truck_yellow", -w / 2 + 0.05, w / 2 - 0.05, h, h + 0.14, z0, z1 - 0.2)                 # the roof crest
        c.box("truck_blue", -w / 2 + 0.25, w / 2 - 0.25, h + 0.14, h + 0.28, z0, z0 + 0.5)

    livestock_rigid(L=L, W=W, H=H, liv=dict(body="truck_wood", frame="truck_green", ramp="truck_wood"), pens=3, floor=floor, cab_length=cab_l, cab_height=2.75,
                    axles=(-hl + 2.3, hl - 1.25), wheel=0.48, tyre=0.28, cab_build=crested, roof=False)(m)
    paints = ["truck_red", "truck_yellow", "truck_blue", "truck_pink", "truck_yellow", "truck_red"]
    z0, z1 = -hl + 0.2, hl - cab_l - 0.25
    for i, mat in enumerate(paints):                                                                    # painted panels along the kicking board
        a, b = z0 + (z1 - z0) * i / len(paints), z0 + (z1 - z0) * (i + 1) / len(paints)
        for sx in (-1, 1):
            m.box(mat, *sorted((sx * (W / 2 - 0.05), sx * (W / 2 - 0.02))), floor + 0.05, floor + 0.5, a + 0.06, b - 0.06)


road("in-cattle-lorry", "Cattle lorry", "A two-axle lorry with a painted wooden body open to the sky for 12 cattle, 4 tonnes, and a ramp at its back, on the way to the cattle fair.", "other", 60,
     cattle_lorry, seats=2, doors=2, cargo_t=4.2, cargo_m3=30.0, cargo_kind="livestock", loading=20, performance=(0.9, 1.9, 5.5, 120, 5.8, 12.0, 9.0, 15),
     energy=("diesel", 0.24, 600, 520, 1.4, 25, 80), costs=(32_000, 15, 900_000, 5, 0.12, 1600, 35_000), available="1970")


def TRACTOR_AX(hl):
    return (hl - 1.5, hl - 4.6, hl - 5.9)


def TRAILER_AX(hl):
    return (-hl + 4.0, -hl + 2.7, -hl + 1.4)


def artic(m, trailer_kind):
    from europe_vehicles import semi_trailer
    L, W = 16.5, 2.5
    hl = L / 2
    tractor, trailer = semi_trailer(m, hl)
    cab(tractor, W, hl - 2.3, hl, 3.4, "truck_red")
    tractor.box("truck_yellow", -W / 2 + 0.05, W / 2 - 0.05, 3.4, 3.5, hl - 2.3, hl - 0.2)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)
    trailer.box("paint_grey", -W / 2 + 0.2, W / 2 - 0.2, 1.0, 1.25, -hl, hl - 3.0)
    if trailer_kind == "container":
        node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
        node.box(cv.BOXES[0], -1.22, 1.22, 1.25, 3.85, -hl + 0.2, -hl + 12.4)               # a 40 ft box on the chassis
        for sx in (-1, 1):
            node.box("paint_black", sx * 1.22 - 0.03, sx * 1.22 + 0.03, 1.25, 3.85, -hl + 0.2, -hl + 12.4)
    else:
        trailer.tube("paint_silver", (0, 2.25, -hl + 0.1), (0, 2.25, hl - 3.2), 1.0, 1.0, seg=12)
        trailer.box("paint_grey", -0.4, 0.4, 3.2, 3.35, -hl + 2.0, hl - 5.0)
    wheels(tractor, W, TRACTOR_AX(hl), 0.5, 0.3)
    wheels(trailer, W, TRAILER_AX(hl), 0.5, 0.3)


road("in-artic-container", "Container lorry", "A tractor unit with a 40 ft container on a skeletal semi-trailer, hauling the broad gauge's containers from port to dry port.", "lorry", 70,
     lambda m: artic(m, "container"), seats=2, doors=1, cargo_t=26.0, cargo_m3=67.0, cargo_kind="container", loading=20, axles=6,
     performance=(0.6, 1.8, 5.5, 280, 14.0, 40.0, 12.0, 12), energy=("diesel", 0.4, 900, 900, 2.4, 40, 82),
     costs=(70_000, 12, 1_000_000, 5, 0.18, 2500, 30_000), available="1990")
road("in-artic-tanker", "Tanker semi-trailer lorry", "A tractor unit with a round-barrelled tanker semi-trailer for fuel and liquids.", "lorry", 70,
     lambda m: artic(m, "tanker"), seats=2, doors=1, cargo_t=28.0, cargo_m3=30.0, cargo_kind="liquid", loading=40, axles=6,
     performance=(0.6, 1.8, 5.5, 280, 13.0, 40.0, 12.0, 12), energy=("diesel", 0.4, 900, 900, 2.4, 40, 82),
     costs=(72_000, 12, 1_000_000, 5, 0.18, 2500, 30_000), available="1990")


def tanker_lorry(m):
    L, W = 9.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.2, hl, 3.0, "truck_red")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.2)
    yc, r = 2.0, 1.0
    m.tube("paint_silver", (0, yc, -hl + 0.45), (0, yc, hl - 2.6), r, r, seg=12)
    m.box("paint_grey", -0.4, 0.4, yc + r, yc + r + 0.18, -1.5, -0.8)
    m.box("paint_orange", -0.2, 0.2, 0.75, 1.05, -hl + 0.02, -hl + 0.06)
    wheels(m, W, (-hl + 1.8, -hl + 3.1, hl - 1.3), 0.5, 0.3)


road("in-tanker-lorry", "Tanker lorry", "A three-axle rigid tanker of 16 tonnes for fuel, water and liquids.", "lorry", 70, tanker_lorry,
     seats=2, doors=1, cargo_t=16.0, cargo_m3=18.0, cargo_kind="liquid", loading=35, axles=3, performance=(0.8, 1.8, 5.5, 180, 8.0, 24.0, 10.0, 14),
     energy=("diesel", 0.3, 700, 600, 1.6, 25, 80), costs=(35_000, 12, 800_000, 5, 0.14, 1800, 30_000), available="1975")


def refuse_lorry(m):
    L, W = 8.5, 2.45
    hl = L / 2
    cab(m, W, hl - 2.1, hl, 2.9, "paint_white", low=0.5)
    m.taper("tarp_blue", W, W - 0.3, 0.9, 3.4, -hl + 0.5, hl - 2.3, -hl + 0.6, hl - 2.4)
    m.taper("paint_grey", W, W - 0.2, 0.6, 3.0, -hl, -hl + 0.6, -hl + 0.2, -hl + 0.6)
    wheels(m, W, (-hl + 1.6, hl - 1.2), 0.48, 0.28)


road("in-refuse-lorry", "Refuse lorry", "A compactor lorry of 6 tonnes in blue that runs the alleys of the old towns.", "refuse", 60, refuse_lorry,
     seats=3, doors=2, cargo_t=6.0, cargo_m3=14.0, cargo_kind="refuse", loading=20, performance=(0.9, 2.0, 6.0, 140, 7.5, 12.5, 8.5, 15),
     energy=("cng", 0.5, 300, 700, 0.3, 4, 78), costs=(60_000, 10, 250_000, 5, 0.12, 5000, 12_000), available="1985")

# --- Services ---------------------------------------------------------------------


def fire_engine(m):
    L, W = 8.0, 2.5
    hl = L / 2
    cab(m, W, hl - 2.6, hl, 3.0, "truck_red")
    m.box("truck_red", -W / 2, W / 2, 0.7, 2.9, -hl, hl - 2.7)
    for sx in (-1, 1):
        m.box("paint_silver", sx * W / 2 - 0.03, sx * W / 2 + 0.03, 0.9, 2.7, -hl + 0.3, hl - 2.9)
    for x in (-0.45, 0.45):
        m.box("aluminium", x - 0.05, x + 0.05, 2.95, 3.05, -hl - 0.2, hl - 0.6)
    for z in range(9):
        zz = -hl - 0.1 + z * 0.7
        m.box("aluminium", -0.45, 0.45, 2.95, 3.02, zz - 0.03, zz + 0.03)
    m.box("blue_paint", -0.8, 0.8, 3.0, 3.12, hl - 0.9, hl - 0.6)
    wheels(m, W, (-hl + 1.8, hl - 1.4), 0.5, 0.3)


road("in-fire-engine", "Fire engine", "A red water tender with a crew cab, a roof ladder and 4 000 litres of water.", "fire", 80, fire_engine,
     seats=6, doors=2, cargo_t=4.0, cargo_m3=4.0, cargo_kind="water", loading=10, performance=(1.0, 2.0, 6.0, 150, 8.0, 12.0, 9.0, 20),
     energy=("diesel", 0.35, 500, 650, 1.5, 25, 80), costs=(120_000, 20, 150_000, 5, 0.6, 6000, 15_000), available="1960")


def police_jeep(m):
    car(m, 3.9, 1.7, 1.9, "paint_white", "estate")
    for sx in (-1, 1):
        m.box("blue_paint", sx * 0.85 - 0.02, sx * 0.85 + 0.02, 0.5, 0.85, -1.9, 1.9)
    m.box("blue_paint", -0.55, 0.55, 1.9, 2.0, -0.2, 0.2)
    m.box("red_paint", -0.55, -0.15, 2.0, 2.06, -0.2, 0.2)


road("in-police-jeep", "Police jeep", "A white utility vehicle with a blue stripe and a roof light bar, the patrol car of town and village alike.", "police", 140,
     police_jeep, seats=5, crew=2, doors=2, performance=(2.2, 3.0, 8.5, 80, 1.6, 2.2, 5.4, 35), energy=("diesel", 0.09, 700, 200, 0.3, 8, 72),
     costs=(18_000, 8, 400_000, 5, 0.07, 800, 40_000), available="1960")


def ambulance(m):
    L, W = 5.5, 1.9
    hl = L / 2
    cab(m, W - 0.1, hl - 1.5, hl, 2.2, "paint_white", low=0.45)
    m.box("paint_white", -W / 2, W / 2, 0.5, 2.5, -hl, hl - 1.5)
    for sx in (-1, 1):
        m.box("awning_green", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.0, 1.3, -hl + 0.1, hl - 1.6)
    m.box("red_paint", -0.9, 0.9, 2.5, 2.6, hl - 1.7, hl - 1.5)
    wheels(m, W, (-hl + 1.2, hl - 0.85), 0.36, 0.22)


road("in-ambulance", "Ambulance", "A white panel-van ambulance with a green stripe and a roof light, of the kind that serves a district.", "ambulance", 110,
     ambulance, seats=2, crew=2, doors=2, performance=(1.6, 2.8, 8.0, 80, 2.4, 3.5, 6.0, 25), energy=("diesel", 0.1, 700, 200, 0.4, 8, 72),
     costs=(28_000, 10, 350_000, 5, 0.09, 1000, 40_000), available="1980")


def tow_truck(m):
    L, W = 7.0, 2.4
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.8, "cab_yellow", low=0.5)
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.95, -hl + 0.3, hl - 2.0)
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 1.0, 1.2, -hl, hl - 2.1)
    m.beam("paint_black", (0, 1.2, -hl + 1.2), (0, 3.2, -hl + 0.2), 0.14)                  # the boom
    m.beam("paint_black", (0, 3.2, -hl + 0.2), (0, 2.4, -hl - 0.4), 0.06)
    m.box("tarp_orange", -0.5, 0.5, 3.0, 3.1, hl - 2.0, hl - 1.7)
    wheels(m, W, (-hl + 1.6, hl - 1.1), 0.47, 0.27)


road("in-tow-truck", "Recovery truck", "A yellow two-axle recovery lorry with a boom and a winch for breakdowns and wrecks.", "other", 80, tow_truck,
     seats=2, doors=1, performance=(1.0, 2.0, 6.0, 120, 5.0, 8.0, 9.0, 20), energy=("diesel", 0.2, 600, 400, 0.8, 15, 78),
     costs=(40_000, 15, 600_000, 5, 0.12, 2000, 30_000), available="1975", extra=True)


def tractor_trolley(m):
    """A farm tractor and its two-wheel trolley, hinged at the drawbar."""
    hl = 4.25
    tractor, trolley = split(m, [0.5], [[hl - 0.9, hl - 2.4], [-hl + 1.8]])
    tractor.box("tractor_red", -0.5, 0.5, 0.75, 1.5, hl - 2.9, hl)                     # the bonnet and engine
    tractor.box("tractor_red", -0.45, 0.45, 1.5, 1.7, hl - 1.0, hl - 0.2)
    tractor.box("paint_black", -0.7, 0.7, 1.5, 1.56, hl - 3.0, hl - 2.4)
    tractor.box("paint_black", -0.35, 0.35, 1.7, 2.4, hl - 2.9, hl - 2.4)            # the seat back
    tractor.box("paint_black", -0.45, 0.45, 2.5, 2.55, hl - 3.3, hl - 2.4)            # canopy
    for sx in (-1, 1):
        tractor.box("paint_black", sx * 0.45 - 0.02, sx * 0.45 + 0.02, 1.5, 2.5, hl - 3.2, hl - 3.15)
    wheels(tractor, 1.9, (hl - 2.4,), 0.78, 0.4)
    wheels(tractor, 1.35, (hl - 0.9,), 0.45, 0.2)
    tractor.box("paint_black", -0.1, 0.1, 0.8, 0.9, 0.5, hl - 3.0)                      # the drawbar
    trolley.box("paint_black", -0.5, 0.5, 0.7, 0.9, -hl + 0.1, -0.1)
    trolley.box("truck_green", -1.1, 1.1, 0.9, 1.0, -hl, -0.3)
    for sx in (-1, 1):
        trolley.box("truck_green", sx * 1.1 - 0.05, sx * 1.1 + 0.05, 1.0, 1.9, -hl, -0.3)
    trolley.box("truck_green", -1.1, 1.1, 1.0, 1.9, -hl, -hl + 0.08)
    trolley.box("truck_green", -1.1, 1.1, 1.0, 1.9, -0.38, -0.3)
    wheels(trolley, 2.2, (-hl + 1.8,), 0.55, 0.3)


road("in-tractor-trolley", "Tractor and trolley", "A farm tractor with a high-sided two-wheel trolley behind it, the farm's lorry and the village's bus on festival days.", "other", 30,
     tractor_trolley, seats=1, doors=1, boarding=3.0, cargo_t=5.0, cargo_m3=7.0, cargo_kind="general", loading=15, axles=4,
     performance=(0.6, 1.5, 4.0, 45, 5.0, 10.0, 7.0, 15), energy=("diesel", 0.12, 400, 260, 0.6, 12, 82),
     costs=(15_000, 20, 400_000, 5, 0.1, 800, 20_000), available="1950")


# =============================================================================
# Buses (doors on the left: traffic keeps left)
# =============================================================================

def city_bus_model(L, body, lower, *, double=False, articulated=False, W=2.6, H=None, n_doors=3, roof=True):
    def build(m):
        cv.bus(m, L, dict(body=body, lower=lower), side=1, double=double, articulated=articulated, W=W, H=H, n_doors=n_doors)
        if roof and not articulated:
            top = (H or (4.3 if double else 3.05))
            for z in (-L / 4, 0.0, L / 4):
                m.box("paint_grey", -0.45, 0.45, top, top + 0.1, z - 0.4, z + 0.4)           # roof vents
            m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.45, 0.62, L / 2 - 0.02, L / 2 + 0.12)   # bumper and bull bar
    return build


BUS_DIESEL = ("diesel", 0.4, 600, 1110, 0.6, 15, 77)
BUS_COSTS = (70_000, 15, 900_000, 3, 0.3, 3000, 15_000)

road("in-city-bus", "City bus", "A 12 m CNG city bus with a boxy nose, sliding windows and a destination board, doors on the left.", "bus", 70,
     city_bus_model(12.0, "bus_red", "paint_white"), seats=40, standing=45, wheelchair=0, doors=2, boarding=1.8, step_free=False,
     performance=(1.1, 1.3, 5.0, 170, 10.5, 17.0, 11.0, 14), energy=("cng", 0.6, 350, 900, 0.3, 4, 78), costs=BUS_COSTS, available="1970",
     side="left")
road("in-ac-low-floor-bus", "Electric low-floor bus", "A 12 m air-conditioned electric bus with a low floor, wide doors and a ramp, doors on the left.", "bus", 80,
     city_bus_model(12.0, "bus_green", "paint_white", n_doors=2), seats=33, standing=47, wheelchair=1, doors=2, boarding=1.8, step_free=True,
     performance=(1.2, 1.3, 5.0, 200, 13.0, 19.0, 11.0, 14), energy=("battery", 1.2, 200, 0, 0, 0, 62),
     costs=(280_000, 12, 700_000, 3, 0.2, 3000, 18_000), available="2018", side="left")
road("in-midibus", "Midibus", "A 9 m bus for the narrow lanes of old towns and the feeder routes of new colonies, doors on the left.", "bus", 60,
     city_bus_model(9.0, "bus_blue", "paint_white", W=2.4, n_doors=2), seats=28, standing=22, doors=2, boarding=2.0, step_free=False,
     performance=(1.2, 1.3, 5.0, 110, 6.5, 10.5, 9.0, 16), energy=("diesel", 0.3, 500, 800, 0.4, 10, 75),
     costs=(45_000, 15, 700_000, 3, 0.25, 2500, 15_000), available="1980", side="left")
road("in-brt-bus", "Bus rapid transit bus", "An 18 m articulated bus for dedicated bus lanes, doors on the left.", "bus", 70,
     city_bus_model(18.0, "bus_cream", "bus_red", articulated=True, W=2.55), seats=42, standing=98, wheelchair=1, doors=3, boarding=1.5, step_free=True,
     performance=(1.1, 1.3, 5.0, 260, 17.0, 28.0, 11.8, 12), energy=("diesel", 0.55, 500, 1500, 0.8, 20, 78),
     costs=(160_000, 15, 900_000, 3, 0.35, 4000, 15_000), available="2005", side="left", axles=3)
road("in-double-decker", "Double-decker bus", "A 10.5 m double-decker with open platforms to a staircase, red with a cream band, doors on the left.", "bus", 60,
     city_bus_model(10.5, "bus_red", "bus_cream", double=True, W=2.5, n_doors=2), seats=65, standing=20, doors=2, boarding=1.8, step_free=False,
     performance=(1.0, 1.3, 5.0, 170, 9.5, 17.0, 10.5, 14), energy=BUS_DIESEL, costs=(80_000, 20, 900_000, 3, 0.35, 3500, 15_000),
     available="1937", side="left")
road("in-school-bus", "School bus", "A 10 m yellow bus with a black stripe and a stop board for children, doors on the left.", "bus", 60,
     city_bus_model(10.0, "cab_yellow", "paint_black", W=2.45, n_doors=2), seats=45, standing=0, doors=2, boarding=2.5, step_free=False,
     performance=(1.1, 1.3, 5.0, 130, 7.5, 11.5, 10.0, 15), energy=("diesel", 0.3, 500, 800, 0.4, 10, 75),
     costs=(50_000, 15, 600_000, 3, 0.25, 2500, 15_000), available="1970", side="left")


def sleeper_coach(m):
    from europe_vehicles import bus_body
    L, W, H = 13.5, 2.6, 3.9
    hl = L / 2
    bus_body(m, -hl, hl, "paint_white", width=W, height=H, floor=0.9)
    m.box("livery_saffron", -W / 2 - 0.005, W / 2 + 0.005, 0.95, 1.1, -hl + 0.1, hl - 0.1)       # stripe
    m.box("paint_black", -W / 2 - 0.005, W / 2 + 0.005, 2.6, 2.75, -hl + 0.3, hl - 1.5)
    door(m, W / 2 - 0.005, hl - 1.7, 1.0, 0.9, 2.7)                                               # the door, on the left
    for z in (hl - 4.0, 0.0, -hl + 3.6):
        m.box("paint_grey", W / 2 - 0.03, W / 2 + 0.01, 0.8, 1.7, z - 0.7, z + 0.7)                # luggage hatches
    m.box("paint_black", -0.5, 0.5, H, H + 0.12, -1.0, 1.0)                                       # air-conditioning pod
    wheels(m, W, (hl - 2.6, -hl + 4.2, -hl + 2.9), 0.5, 0.3)


road("in-sleeper-coach", "Sleeper coach", "A 13.5 m air-conditioned overnight coach with berths, a luggage hold and a saffron stripe, door on the left.", "coach", 100,
     sleeper_coach, seats=40, doors=1, boarding=4.0, step_free=False, wheelchair=0, axles=3,
     performance=(0.9, 1.5, 5.5, 280, 14.0, 21.0, 12.0, 14), energy=("diesel", 0.3, 1200, 790, 0.4, 10, 76),
     costs=(120_000, 12, 1_500_000, 5, 0.22, 4000, 40_000), available="2000", side="left")


def shared_minibus(m):
    L, W, H = 5.9, 1.95, 2.4
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.35, H, -hl, hl - 0.8, -hl + 0.02, hl - 1.1)
    m.taper("paint_white", W, W - 0.1, 0.35, 1.1, hl - 0.8, hl, hl - 0.8, hl - 0.15)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.1, H - 0.2, hl - 1.12, hl - 1.06)
    for sx in (-1, 1):
        m.box("glass", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.15, 2.0, -hl + 0.3, hl - 1.2)
        m.box("livery_saffron", sx * W / 2 - 0.025, sx * W / 2 + 0.025, 0.8, 0.95, -hl + 0.1, hl - 0.9)
    door(m, W / 2 - 0.006, 0.4, 1.0, 0.45, 1.9)                                                    # the sliding door, on the left
    lamps_rear(m, hl, W, 0.7)
    wheels(m, W, (-hl + 1.1, hl - 1.15), 0.36, 0.22)


road("in-shared-minibus", "Shared minibus", "A 12-seat high-roofed van that runs a fixed route and fills before it leaves, door on the left.", "bus", 90,
     shared_minibus, seats=12, standing=2, doors=1, boarding=3.0, step_free=False,
     performance=(1.6, 2.8, 8.0, 80, 2.4, 3.6, 6.0, 25), energy=("diesel", 0.12, 600, 280, 0.4, 8, 72),
     costs=(30_000, 10, 500_000, 5, 0.08, 1000, 40_000), available="1995", side="left", extra=True)


# =============================================================================
# Buildings: shared parts
# =============================================================================
#
# Every building faces +Z and is centred on its footprint (the writer recentres it). The look of the region's
# streets: reinforced-concrete frames with brick infill, washed in strong colours and stained by the monsoon; flat roofs
# with a parapet, black water tanks and a stair-head; balcony slabs with grilles; air-conditioner boxes; roll-up shutters.

WASHES = ["wash_cream", "wash_yellow", "wash_turquoise", "wash_pink", "wash_mint", "wash_sky", "wash_ochre"]


def water_tank(m, x, z, y, r=0.6, h=1.1, mat="tank_black"):
    """A round roof tank on a low stand, the mark of every flat roof of the region."""
    m.box("concrete_dark", x - r * 0.8, x + r * 0.8, y, y + 0.25, z - r * 0.8, z + r * 0.8)
    m.frustum(mat, x, z, r, r, y + 0.25, y + 0.25 + h, seg=10)
    m.frustum(mat, x, z, r, r * 0.55, y + 0.25 + h, y + 0.25 + h + 0.18, seg=10)


def parapet(m, w, d, y, h=0.9, mat="stained_concrete", t=0.2):
    m.box(mat, -w / 2, w / 2, y, y + h, d / 2 - t, d / 2)
    m.box(mat, -w / 2, w / 2, y, y + h, -d / 2, -d / 2 + t)
    m.box(mat, -w / 2, -w / 2 + t, y, y + h, -d / 2 + t, d / 2 - t)
    m.box(mat, w / 2 - t, w / 2, y, y + h, -d / 2 + t, d / 2 - t)


def roof_gear(m, w, d, y, tanks=2, stair=True, seed=0):
    """What stands on a flat roof: tanks, the stair-head, a lift room, an aerial."""
    xs = [-w / 2 + 1.6 + i * (w - 3.2) / max(1, tanks) for i in range(tanks)]
    for i, x in enumerate(xs):
        water_tank(m, x + 0.4, -d / 2 + 1.6 + (i % 2) * 1.2, y)
    if stair and w > 6 and d > 6:
        m.box("stained_concrete", w / 2 - 3.4, w / 2 - 0.6, y, y + 2.5, d / 2 - 3.4, d / 2 - 0.6)
        m.box("stained_concrete", w / 2 - 3.6, w / 2 - 0.4, y + 2.5, y + 2.7, d / 2 - 3.6, d / 2 - 0.4)
        m.box("door", w / 2 - 2.4, w / 2 - 1.4, y, y + 2.0, d / 2 - 0.62, d / 2 - 0.58)
    m.beam("iron", (-w / 2 + 1.0, y, d / 2 - 1.0), (-w / 2 + 1.0, y + 3.0, d / 2 - 1.0), 0.05)   # the aerial


def ac_units(m, hw, hd, rows, count, seed=0):
    """Air-conditioner boxes on the front face, one now and then under a window."""
    k = 0
    for sill in rows:
        for i in range(count):
            if (i * 7 + int(sill * 3) + seed) % 3 == 0:
                x = -hw + 1.4 + i * (2 * hw - 2.8) / max(1, count - 1)
                m.box("ac_unit", x - 0.4, x + 0.4, sill - 0.05, sill + 0.45, hd, hd + 0.35)
            k += 1


def balcony_rows(m, hw, hd, rows, count, depth=1.1, h=0.9, mat="concrete_light", rail="iron", sides=("front",), width=2.0, skip=()):
    """A balcony slab with a railing at each window of a row, at the given floor heights."""
    for side in sides:
        for rowi, y in enumerate(rows):
            length = 2 * (hw if side in ("front", "back") else hd)
            usable = length - 3.0
            step = usable / max(1, count)
            for i in range(count):
                if (rowi, i) in skip:
                    continue
                c = -usable / 2 + step * (i + 0.5)
                m.facade_box(mat, side, hw, hd, c - width / 2, c + width / 2, y, y + 0.14, depth, back=0.0)
                m.facade_box(rail, side, hw, hd, c - width / 2, c + width / 2, y + 0.14, y + h, depth, back=depth - 0.05)


def rc_block(m, w, d, storeys, st=3.0, stilt=3.0, wall="wash_cream", accent="wash_turquoise", balconies=True, tanks=2, ac=True,
             columns=True, win_w=1.2, win_h=1.3, spacing=3.0, parapet_h=0.9, bays=0, seed=0):
    """A reinforced-concrete apartment block: open stilts for parking, floors of washed brick infill with window grilles,
    balcony slabs, a parapet, roof tanks and a stair-head. The height is stilt + storeys * st + the parapet."""
    hw, hd = w / 2, d / 2
    top = stilt + storeys * st
    if stilt:
        m.box("paint_black", -hw + 0.3, hw - 0.3, 0.0, stilt, -hd + 0.3, hd - 0.3)         # the dark parking behind the columns
        if columns:
            n = max(2, int(w // 4) + 1)
            for i in range(n):
                x = -hw + 0.3 + i * (w - 0.6) / (n - 1)
                for z in (-hd + 0.3, hd - 0.3):
                    m.box("stained_concrete", x - 0.22, x + 0.22, 0.0, stilt, z - 0.22, z + 0.22)
        m.box("stained_concrete", -hw, hw, stilt - 0.25, stilt, -hd, hd)
    m.box(wall, -hw, hw, stilt, top, -hd, hd)
    for k in range(1, storeys):                      # a coloured band at every second floor and the floor slabs' edges
        y = stilt + k * st
        m.box("stained_concrete", -hw - 0.04, hw + 0.04, y - 0.12, y + 0.08, -hd - 0.04, hd + 0.04)
        if k % 2 == 0 and accent:
            m.box(accent, -hw - 0.02, hw + 0.02, y + 0.08, y + 0.5, -hd - 0.02, hd + 0.02)
    levels = [stilt + k * st + 0.9 for k in range(storeys)]
    for side in ("front", "back"):
        m.windows("window", side, hw, hd, levels, win_w, win_h, spacing, margin=1.2, proud=0.06, frame="stained_concrete")
    for side in ("left", "right"):
        m.windows("window", side, hw, hd, levels, win_w, win_h, max(spacing, 3.5), margin=1.5, proud=0.06, frame="stained_concrete")
    if balconies:
        count = max(2, int((w - 3.0) // spacing))
        balcony_rows(m, hw, hd, [stilt + k * st for k in range(storeys)], count, sides=("front",), width=min(2.4, spacing - 0.6))
    if ac:
        ac_units(m, hw, hd + (1.1 if balconies else 0), [stilt + k * st + 0.9 for k in range(1, storeys, 2)], max(2, int((w - 3.0) // spacing)), seed)
    m.box("stained_concrete", -hw - 0.1, hw + 0.1, top, top + 0.2, -hd - 0.1, hd + 0.1)
    parapet(m, w + 0.2, d + 0.2, top + 0.2, parapet_h)
    roof_gear(m, w, d, top + 0.2, tanks)
    door_w = 1.6
    m.facade_box("door", "front", hw, hd, -door_w / 2, door_w / 2, 0.0, 2.4, 0.08) if not stilt else m.box("door", -door_w / 2, door_w / 2, 0.0, 2.3, hd - 1.2, hd - 1.15)


def hipped_tiles(m, w, d, y, rise, mat="tile_country", over=0.6, hip=0.0):
    """A pitched roof with wide eaves."""
    m.gable_roof(mat, -w / 2 - over, w / 2 + over, -d / 2 - over, d / 2 + over, y, rise, along="x", hip=hip)


def veranda(m, x0, x1, z0, z1, y0, y1, posts=4, mat="timber", slab="concrete_light", post_w=0.18):
    """A veranda: a slab, posts and a flat roof slab over them, the open front of a house."""
    m.box(slab, x0, x1, y0, y0 + 0.2, z0, z1)
    n = max(2, posts)
    for i in range(n):
        x = x0 + 0.15 + i * (x1 - x0 - 0.3) / (n - 1)
        m.box(mat, x - post_w / 2, x + post_w / 2, y0 + 0.2, y1, z1 - 0.3 - post_w / 2, z1 - 0.3 + post_w / 2)
    m.box(slab, x0, x1, y1, y1 + 0.2, z0, z1)


def chhatri(m, x, z, y, r=0.9, mat="sandstone_buff", dome="sandstone_red"):
    """A small domed pavilion on four pillars, the roof ornament of the Mughal and Rajput towns."""
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box(mat, x + sx * r * 0.75 - 0.1, x + sx * r * 0.75 + 0.1, y, y + 1.6, z + sz * r * 0.75 - 0.1, z + sz * r * 0.75 + 0.1)
    m.box(mat, x - r, x + r, y + 1.6, y + 1.8, z - r, z + r)
    m.ellipsoid(dome, x, y + 1.8, z, r * 0.85, 0.75, r * 0.85, seg=8, rings=4)
    m.beam("gold", (x, y + 2.5, z), (x, y + 3.0, z), 0.05)


def jharokha(m, x, y, z, w=1.6, h=1.8, depth=0.8, mat="timber_dark", glass="window"):
    """A projecting oriel balcony of carved timber on a bracket, with a small pitched hood."""
    m.box(mat, x - w / 2, x + w / 2, y, y + 0.15, z, z + depth)
    m.box(mat, x - w / 2, x + w / 2, y + 0.15, y + h, z + depth - 0.1, z + depth)
    for sx in (-1, 1):
        m.box(mat, x + sx * w / 2 - 0.05, x + sx * w / 2 + 0.05, y + 0.15, y + h, z, z + depth)
    m.box(glass, x - w / 2 + 0.15, x + w / 2 - 0.15, y + 0.45, y + h - 0.25, z + depth - 0.12, z + depth - 0.08)
    m.taper("timber_dark", w + 0.2, w - 0.3, y + h, y + h + 0.3, z - 0.05, z + depth + 0.1, z + 0.1, z + depth - 0.1, cx=x)


def gallery(m, hw, hd, y0, storeys, st=3.0, depth=1.5, mat="concrete_light", rail="iron", doors=True):
    """A balcony corridor along the whole front at every floor (a chawl's gallery)."""
    for k in range(storeys):
        y = y0 + k * st
        m.box(mat, -hw, hw, y, y + 0.16, hd, hd + depth)
        m.box(rail, -hw, hw, y + 0.16, y + 1.0, hd + depth - 0.06, hd + depth)
        for x in (-hw + 0.1, hw - 0.1):
            m.box(rail, x - 0.05, x + 0.05, y + 0.16, y + 1.0, hd, hd + depth)
        if doors:
            n = max(3, int(2 * hw // 2.8))
            for i in range(n):
                x = -hw + 1.4 + i * (2 * hw - 2.8) / (n - 1)
                m.box("door", x - 0.45, x + 0.45, y + 0.16, y + 2.1, hd - 0.02, hd + 0.04)


# =============================================================================
# Residential
# =============================================================================

@building("in-colonial-bungalow", "Colonial bungalow",
          "A detached bungalow in a walled compound: high rooms under a wide hipped tile roof, a pillared front veranda and a garden gate, the house of the civil lines.",
          "residential", storeys=2, households=1, zones=["residential"], available="1850", icon="house")
def colonial_bungalow(m):
    w, d = 13.0, 17.0
    hw = w / 2
    hh, hz = hw - 0.5, 4.0                                                               # the house: 12 x 8, its front at z = 4
    z0 = -2.0                                                                            # moved back in the compound
    m.box("stained_concrete", -hh - 0.1, hh + 0.1, 0.0, 0.5, z0 - hz - 0.1, z0 + hz + 0.1)
    m.box("wash_cream", -hh, hh, 0.5, 6.2, z0 - hz, z0 + hz)
    m.gable_roof("tile_country", -hh - 0.7, hh + 0.7, z0 - hz - 0.7, z0 + hz + 0.7, 6.2, 2.4, along="x", hip=2.0)
    veranda(m, -hh + 0.4, hh - 0.4, z0 + hz, z0 + hz + 3.0, 0.5, 4.6, posts=5, mat="trim_white")
    m.box("door", -0.6, 0.6, 0.5, 2.7, z0 + hz, z0 + hz + 0.06)
    for x in (-3.5, 3.5):
        m.box("window", x - 0.55, x + 0.55, 1.9, 3.4, z0 + hz, z0 + hz + 0.06)
    hd = d / 2
    m.box("wash_cream", -hw, -1.0, 0.0, 1.5, hd - 0.25, hd)                               # the compound wall, a gate gap in the front
    m.box("wash_cream", 1.0, hw, 0.0, 1.5, hd - 0.25, hd)
    m.box("iron", -1.0, 1.0, 0.0, 1.7, hd - 0.2, hd - 0.1)
    for sx in (-1, 1):
        m.box("wash_cream", sx * hw - 0.125, sx * hw + 0.125, 0.0, 1.5, -hd, hd)
    m.box("wash_cream", -hw, hw, 0.0, 1.5, -hd, -hd + 0.25)


@building("in-courtyard-house", "Courtyard house",
          "A tall house of three floors round a small inner court, carved timber balconies on its street front and a pavilion on the roof, as in the old towns of Rajasthan and Gujarat.",
          "residential", storeys=3, households=2, zones=["residential"], available="1650", icon="house")
def courtyard_house(m):
    w, d, h = 11.0, 13.0, 9.0
    hw, hd = w / 2, d / 2
    m.box("wash_ochre", -hw, hw, 0.0, h, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 0.0, 0.6, -hd - 0.05, hd + 0.05)
    m.box("paint_black", -1.8, 1.8, h - 0.02, h + 0.01, -2.2, 2.2)                        # the court, open to the sky
    for y in (3.0, 6.0):
        m.box("sandstone_buff", -hw - 0.05, hw + 0.05, y - 0.1, y + 0.1, -hd - 0.05, hd + 0.05)
    for x in (-3.0, 3.0):
        for y in (3.4, 6.4):
            jharokha(m, x, y, hd, w=1.6, h=1.8, depth=0.8)
    for x in (0.0,):
        jharokha(m, x, 3.4, hd, w=1.2, h=1.8, depth=0.7)
    m.windows("window", "front", hw, hd, [1.0], 1.1, 1.6, 3.0, margin=1.5, proud=0.05)
    m.box("timber_dark", -0.9, 0.9, 0.6, 2.8, hd, hd + 0.08)                              # the great door
    m.box("sandstone_buff", -1.2, 1.2, 2.8, 3.0, hd, hd + 0.15)
    parapet(m, w + 0.1, d + 0.1, h, 1.0, mat="wash_ochre", t=0.25)
    chhatri(m, -hw + 1.4, hd - 1.4, h + 0.1)
    chhatri(m, hw - 1.4, hd - 1.4, h + 0.1)
    water_tank(m, 0.0, -hd + 1.8, h + 0.1)


@building("in-kerala-tile-house", "Tile-roofed house",
          "A one-storey house of laterite walls under a steep, wide-eaved clay-tile roof with a deep front veranda, as in Kerala, Sri Lanka and the wet south.",
          "residential", storeys=1, households=1, zones=["residential"], available="1700", icon="house")
def tile_house(m):
    w, d = 11.0, 11.0
    hw = w / 2
    m.box("wash_cream", -hw + 1.0, hw - 1.0, 0.0, 3.3, -d / 2 + 1.0, 2.0)
    m.box("laterite", -hw + 0.9, hw - 0.9, 0.0, 0.6, -d / 2 + 0.9, 2.1)
    m.gable_roof("tile_country", -hw - 0.2, hw + 0.2, -d / 2 + 0.2, d / 2 - 0.2, 3.3, 2.6, along="x", hip=0.0)
    m.box("tile_country", -hw - 0.2, hw + 0.2, 3.2, 3.35, -d / 2 + 0.2, d / 2 - 0.2)
    for i in range(5):
        x = -hw + 1.0 + i * (w - 2.0) / 4
        m.box("timber", x - 0.12, x + 0.12, 0.6, 3.1, d / 2 - 1.4, d / 2 - 1.15)
    m.box("laterite", -hw + 0.8, hw - 0.8, 0.0, 0.6, 2.0, d / 2 - 0.6)                    # the verandah floor
    m.box("door", -0.7, 0.7, 0.6, 2.6, 2.0, 2.06)
    for x in (-3.0, 3.0):
        m.box("window", x - 0.5, x + 0.5, 1.2, 2.4, 2.0, 2.06)


@building("in-self-built-house", "Self-built house",
          "A two-floor house on a reinforced-concrete frame with brick infill, painted below and still raw above, a roof tank, and rebar stubs waiting for the next floor.",
          "residential", storeys=2, households=2, zones=["residential"], available="1960", icon="house")
def self_built_house(m):
    w, d = 8.5, 10.0
    hw, hd = w / 2, d / 2
    m.box("wash_turquoise", -hw, hw, 0.0, 3.2, -hd, hd)
    m.box("brick_red", -hw, hw, 3.2, 6.4, -hd, hd)
    for y in (3.2, 6.4):
        m.box("stained_concrete", -hw - 0.05, hw + 0.05, y - 0.1, y + 0.12, -hd - 0.05, hd + 0.05)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("stained_concrete", sx * hw - 0.2 if sx < 0 else sx * hw - 0.0, sx * hw + 0.2 if sx > 0 else sx * hw + 0.0, 0.0, 6.4, sz * hd - 0.2 if sz < 0 else sz * hd - 0.0, sz * hd + 0.2 if sz > 0 else sz * hd + 0.0)
            m.box("iron", sx * (hw - 0.3) - 0.03, sx * (hw - 0.3) + 0.03, 6.5, 7.6, sz * (hd - 0.3) - 0.03, sz * (hd - 0.3) + 0.03)   # rebar stubs
    m.box("stained_concrete", -hw, hw, 6.4, 6.6, -hd, hd)
    parapet(m, w, d, 6.6, 0.6)
    water_tank(m, 1.5, -2.0, 6.6)
    m.windows("window", "front", hw, hd, [1.0, 4.2], 1.1, 1.2, 2.8, margin=1.0, proud=0.05, frame="stained_concrete")
    m.windows("window", "back", hw, hd, [1.0, 4.2], 1.1, 1.2, 2.8, margin=1.0, proud=0.05)
    m.box("door", -0.6, 0.6, 0.0, 2.2, hd, hd + 0.06)
    balcony_rows(m, hw, hd, [3.2], 1, width=2.4)


@building("in-village-house", "Village house",
          "A one-room-deep house of mud and brick with a thatch and tin pitched roof, a low veranda on bamboo posts and a swept yard, the house of the villages.",
          "residential", storeys=1, households=1, zones=["residential"], available="1500", icon="house", extra=True)
def village_house(m):
    w, d = 8.0, 10.0
    hw = w / 2
    m.box("mud", -hw + 0.6, hw - 0.6, 0.0, 2.5, -d / 2 + 0.8, 1.5)
    m.gable_roof("thatch", -hw, hw, -d / 2 + 0.2, d / 2 - 1.0, 2.5, 1.7, along="x")
    m.box("tin_roof", -hw - 0.05, hw + 0.05, 2.45, 2.55, d / 2 - 2.5, d / 2 - 1.0)
    for i in range(4):
        x = -hw + 0.8 + i * (w - 1.6) / 3
        m.beam("timber", (x, 0.0, d / 2 - 1.3), (x, 2.4, d / 2 - 1.3), 0.14)             # bamboo posts
    m.box("mud", -hw + 0.6, hw - 0.6, 0.0, 0.3, 1.5, d / 2 - 1.2)
    m.box("door", -0.5, 0.5, 0.0, 1.9, 1.5, 1.56)
    m.box("window", 1.5, 2.4, 1.1, 1.8, 1.5, 1.56)
    m.box("mud", -hw, hw, 0.0, 0.8, d / 2 - 0.2, d / 2)                                   # the yard wall


@building("in-chawl", "Chawl",
          "A four-floor tenement of one-room homes along open galleries, the shared stair at one end and tanks on the roof, built for the mill workers of the port cities.",
          "residential", storeys=4, households=10, zones=["residential"], available="1900", icon="building")
def chawl(m):
    w, d = 11.0, 16.0
    hw, hd = w / 2, d / 2
    m.box("wash_ochre", -hw, hw, 0.0, 12.8, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 0.0, 0.6, -hd - 0.05, hd + 0.05)
    for k in range(1, 4):
        m.box("wash_maroon", -hw - 0.03, hw + 0.03, k * 3.2 - 0.12, k * 3.2 + 0.12, -hd - 0.03, hd + 0.03)
    gallery(m, hw - 0.0, hd, 0.0, 4, 3.2, depth=1.6)
    m.windows("window", "front", hw, hd, [1.0, 4.2, 7.4, 10.6], 0.9, 1.2, 2.8, margin=1.2, proud=0.04)
    m.windows("window", "back", hw, hd, [1.0, 4.2, 7.4, 10.6], 1.1, 1.2, 2.8, margin=1.2, proud=0.05, shutters="shutter_green")
    m.windows("window", "left", hw, hd, [1.0, 4.2, 7.4, 10.6], 1.1, 1.2, 4.0, margin=1.5, proud=0.05)
    m.box("stained_concrete", -hw - 0.1, hw + 0.1, 12.8, 13.0, -hd - 0.1, hd + 0.1)
    parapet(m, w + 0.2, d + 0.2, 13.0, 0.7, mat="wash_maroon")
    roof_gear(m, w, d, 13.0, 3)


@building("in-stilt-flats", "Stilt-and-four flats",
          "Four floors of flats over open parking on columns, in a washed concrete frame with balconies, window grilles, air-conditioner boxes and tanks on the roof, the commonest new housing of the region's cities.",
          "residential", storeys=5, households=8, zones=["residential"], available="1985", icon="building")
def stilt_flats(m):
    rc_block(m, 11.0, 14.5, 4, st=3.0, stilt=3.0, wall="wash_yellow", accent="wash_turquoise", tanks=2, seed=1)


@building("in-old-city-house", "Old-city house",
          "A narrow attached house of four floors with carved timber balconies stacked on its front, a shop door below and a pavilion on the roof, as in the lanes of old Delhi, Lucknow and Ahmedabad.",
          "residential", storeys=4, households=3, jobs=2, zones=["residential", "mixed"], available="1700", icon="house")
def old_city_house(m):
    w, d, h = 7.0, 14.0, 12.4
    hw, hd = w / 2, d / 2
    m.box("wash_pink", -hw, hw, 0.0, h, -hd, hd)
    m.box("stained_concrete", -hw - 0.04, hw + 0.04, 0.0, 0.5, -hd, hd + 0.04)
    m.box("tin_roof", -hw + 0.3, hw - 0.3, 0.5, 2.6, hd, hd + 0.05)                        # the shop's roll-up shutter
    for k in range(1, 4):
        y = k * 3.1
        m.box("sandstone_buff", -hw - 0.05, hw + 0.05, y - 0.1, y + 0.1, -hd, hd + 0.05)
        jharokha(m, 0.0, y + 0.2, hd, w=2.4, h=2.2, depth=1.0)
    m.windows("window", "back", hw, hd, [4.1, 7.2, 10.3], 1.0, 1.3, 2.4, margin=0.8, proud=0.04)
    parapet(m, w + 0.1, d + 0.1, h, 0.9, mat="wash_pink")
    chhatri(m, 0.0, hd - 1.8, h + 0.1, r=0.9)
    water_tank(m, 0.0, -hd + 2.0, h + 0.1)


@building("in-colony-flats", "Colony flats",
          "A plain four-floor block of government flats with open stair cores, long front balconies, clothes lines and tanks on the roof, repeated in rows across the colonies.",
          "residential", storeys=4, households=8, zones=["residential"], available="1950", icon="building")
def colony_flats(m):
    w, d = 12.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("wash_mint", -hw, hw, 0.0, 12.6, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 0.0, 0.7, -hd - 0.05, hd + 0.05)
    for k in range(1, 4):
        m.box("stained_concrete", -hw - 0.04, hw + 0.04, k * 3.1 - 0.1, k * 3.1 + 0.1, -hd - 0.04, hd + 0.04)
    m.box("stained_concrete", -1.4, 1.4, 0.0, 12.6, -hd - 0.9, -hd)                         # the stair core on the back
    m.windows("window", "back", 1.4, hd + 0.9, [1.5, 4.6, 7.7, 10.8], 0.6, 1.4, 1.0, margin=0.3, proud=0.05)
    m.windows("window", "front", hw, hd, [1.0, 4.1, 7.2, 10.3], 1.2, 1.3, 3.0, margin=1.2, proud=0.05, frame="stained_concrete")
    gallery(m, hw, hd, 0.0, 4, 3.1, depth=1.2, doors=False)
    for k in range(4):                                                                    # the clothes lines
        y = k * 3.1 + 2.4
        m.beam("iron", (-hw + 0.5, y, hd + 1.1), (hw - 0.5, y, hd + 1.1), 0.02)
    m.box("stained_concrete", -hw - 0.1, hw + 0.1, 12.6, 12.8, -hd - 0.1, hd + 0.1)
    parapet(m, w + 0.2, d + 0.2, 12.8, 0.7)
    roof_gear(m, w, d, 12.8, 2)
    m.box("door", -1.0, 1.0, 0.0, 2.3, hd, hd + 0.05)


@building("in-society-block", "Gated-society tower",
          "An eleven-floor apartment tower on stilts with a coloured crown, balconies and air-conditioners on every floor, one of a gated compound of towers.",
          "residential", storeys=12, households=60, zones=["residential"], available="1995", icon="building-2")
def society_block(m):
    rc_block(m, 22.0, 20.0, 11, st=3.0, stilt=3.0, wall="wash_cream", accent="wash_pink", tanks=3, seed=2, spacing=3.2)
    top = 3.0 + 33.0 + 0.2
    m.box("wash_pink", -11.0, 11.0, top - 2.0, top + 0.9, -10.0, 10.0)                       # the crown, in the accent


@building("in-rehab-slab", "Resettlement slab",
          "A long fourteen-floor slab of small flats along open corridors with a lift and stair tower, the tower block of the city's rehousing schemes.",
          "residential", storeys=14, households=70, zones=["residential"], available="2000", icon="building-2")
def rehab_slab(m):
    w, d = 36.0, 11.0
    hw, hd = w / 2, d / 2
    h = 14 * 3.0
    m.box("wash_sky", -hw, hw, 0.0, h, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 0.0, 1.0, -hd - 0.05, hd + 0.05)
    for k in range(1, 14):
        m.box("stained_concrete", -hw - 0.04, hw + 0.04, k * 3.0 - 0.1, k * 3.0 + 0.1, -hd - 0.04, hd + 0.04)
        if k % 3 == 0:
            m.box("wash_yellow", -hw - 0.02, hw + 0.02, k * 3.0 + 0.1, k * 3.0 + 0.6, -hd - 0.02, hd + 0.02)
    gallery(m, hw, hd, 0.0, 14, 3.0, depth=1.2, doors=False)
    m.windows("window", "front", hw, hd, [1.4 + 3.0 * k for k in range(14)], 1.0, 1.1, 2.4, margin=1.2, proud=0.04)
    m.windows("window", "back", hw, hd, [1.4 + 3.0 * k for k in range(14)], 1.2, 1.2, 3.0, margin=1.2, proud=0.05, frame="stained_concrete")
    m.box("stained_concrete", -hw + 3.0, -hw + 6.5, 0.0, h + 3.0, -hd - 0.6, -hd + 2.0)      # the lift and stair tower
    m.box("stained_concrete", -hw - 0.1, hw + 0.1, h, h + 0.2, -hd - 0.1, hd + 0.1)
    parapet(m, w + 0.2, d + 0.2, h + 0.2, 0.8)
    for i in range(6):
        water_tank(m, -hw + 8.0 + i * 4.8, -hd + 3.0, h + 0.2)


@building("in-podium-flats", "Podium flats",
          "Two floors of parking and amenities as a podium under a cross-shaped tower of ten floors of flats, with a roof garden on the podium and tanks above.",
          "residential", storeys=10, households=50, zones=["residential"], available="2005", icon="building-2")
def podium_flats(m):
    w, d = 26.0, 24.0
    hw, hd = w / 2, d / 2
    m.box("stained_concrete", -hw, hw, 0.0, 6.4, -hd, hd)
    m.windows("window", "front", hw, hd, [1.0, 4.2], 1.2, 1.4, 3.6, margin=1.5, proud=0.05, frame="paint_black")
    m.box("grass", -hw + 0.4, hw - 0.4, 6.4, 6.6, -hd + 0.4, hd - 0.4)                      # the roof garden
    parapet(m, w, d, 6.4, 1.0, t=0.3)
    for (cx, cz, tw, td) in ((0.0, 0.0, 9.0, 18.0), (0.0, 0.0, 18.0, 9.0)):               # the cross-shaped tower
        m.box("wash_cream", cx - tw / 2, cx + tw / 2, 6.6, 6.6 + 8 * 3.0, cz - td / 2, cz + td / 2)
    top = 6.6 + 24.0
    for k in range(1, 8):
        m.box("wash_mint", -9.05, 9.05, 6.6 + k * 3.0 - 0.08, 6.6 + k * 3.0 + 0.1, -4.55, 4.55)
    levels = [6.6 + 3.0 * k + 0.9 for k in range(8)]
    for sd, hh in (("front", 9.0), ("back", 9.0)):
        m.windows("window", sd, 4.5, 9.0, levels, 1.2, 1.3, 3.0, margin=1.0, proud=0.06, frame="stained_concrete")
    for sd in ("left", "right"):
        m.windows("window", sd, 9.0, 4.5, levels, 1.2, 1.3, 3.0, margin=1.0, proud=0.06, frame="stained_concrete")
    m.box("stained_concrete", -9.0, 9.0, top, top + 0.2, -4.5, 4.5)
    m.box("stained_concrete", -4.5, 4.5, top, top + 0.2, -9.0, 9.0)
    for i in range(3):
        water_tank(m, -3.0 + i * 3.0, 0.0, top + 0.2)
    m.box("door", -1.5, 1.5, 0.0, 3.2, hd, hd + 0.05)


# =============================================================================
# High-rise (real height; they stand in the high-rise zones, which the default rules do not have yet)
# =============================================================================

def tower_shaft(m, w, d, storeys, st=3.1, stilt=0.0, wall="wash_cream", band="wash_turquoise", crown=None, glass=False, balconies=True, spacing=3.4):
    hw, hd = w / 2, d / 2
    top = stilt + storeys * st
    if stilt:
        m.box("paint_black", -hw + 0.4, hw - 0.4, 0.0, stilt, -hd + 0.4, hd - 0.4)
        for x in (-hw + 0.5, -hw / 3, hw / 3, hw - 0.5):
            for z in (-hd + 0.5, hd - 0.5):
                m.box("stained_concrete", x - 0.3, x + 0.3, 0.0, stilt, z - 0.3, z + 0.3)
    m.box("glass" if glass else wall, -hw, hw, stilt, top, -hd, hd)
    for k in range(1, storeys + 1):
        y = stilt + k * st
        m.box("stained_concrete" if not glass else "aluminium", -hw - 0.05, hw + 0.05, y - 0.3, y, -hd - 0.05, hd + 0.05)
        if band and k % 4 == 0 and not glass:
            m.box(band, -hw - 0.03, hw + 0.03, y - 0.3, y - 0.05, -hd - 0.03, hd + 0.03)
    if not glass:
        levels = [stilt + k * st + 0.9 for k in range(storeys)]
        for sd in ("front", "back"):
            m.windows("window", sd, hw, hd, levels, 1.2, 1.3, spacing, margin=1.2, proud=0.06)
        for sd in ("left", "right"):
            m.windows("window", sd, hw, hd, levels, 1.2, 1.3, spacing, margin=1.2, proud=0.06)
        if balconies:
            count = max(2, int((w - 3.0) // spacing))
            balcony_rows(m, hw, hd, [stilt + k * st for k in range(1, storeys, 2)], count, depth=1.0, width=2.0, sides=("front",))
    else:
        for x in (-hw, -hw / 3, hw / 3, hw):
            for sd in ("front", "back"):
                m.facade_box("aluminium", sd, hw, hd, x - 0.15, x + 0.15, stilt, top, 0.2)
    m.box("stained_concrete", -hw - 0.1, hw + 0.1, top, top + 0.3, -hd - 0.1, hd + 0.1)
    if crown:
        m.box(crown, -hw + 1.0, hw - 1.0, top + 0.3, top + 4.5, -hd + 1.0, hd - 1.0)
        m.box("stained_concrete", -hw + 0.8, hw - 0.8, top + 4.5, top + 4.8, -hd + 0.8, hd - 0.8)
        m.beam("iron", (0, top + 4.8, 0), (0, top + 10.0, 0), 0.08)
    else:
        parapet(m, w + 0.2, d + 0.2, top + 0.3, 0.9)
        roof_gear(m, w, d, top + 0.3, 3)
    return top


@building("in-tower-24", "Residential tower",
          "A 24-floor apartment tower on a stilted podium, balconies and air-conditioners in every bay and a crown in the accent colour, one of the clustered towers of the big cities.",
          "residential", storeys=24, households=144, zones=["residential"], available="2000", icon="building-2", tower=True)
def tower_24(m):
    tower_shaft(m, 26.0, 24.0, 24, st=3.1, stilt=4.0, wall="wash_cream", band="wash_turquoise", crown="wash_pink")


@building("in-tower-40", "Supertall residential tower",
          "A 40-floor round-cornered apartment tower of a luxury compound, with sky gardens every eighth floor and a lit crown, over a stilted entrance floor.",
          "residential", storeys=40, households=160, zones=["residential"], available="2010", icon="building-2", tower=True)
def tower_40(m):
    tower_shaft(m, 30.0, 30.0, 40, st=3.2, stilt=5.0, wall="wash_sky", band="wash_cream", crown="wash_cream")
    for k in range(8, 40, 8):                                                              # the sky gardens: recessed floors with a green band
        y = 5.0 + k * 3.2
        m.box("grass", -15.1, 15.1, y - 3.1, y - 2.9, -15.1, 15.1)


@building("in-twin-towers", "Twin residential towers",
          "Two 30-floor apartment towers on one shared podium with a pool deck between them, a cluster seen in every metropolitan skyline.",
          "residential", storeys=30, households=300, zones=["residential"], available="2005", icon="building-2", tower=True)
def twin_towers(m):
    w = 40.0
    m.box("stained_concrete", -w / 2 - 6, w / 2 + 6, 0.0, 6.0, -16.0, 16.0)
    for x in (-w / 4 - 3, w / 4 + 3):
        m.box("wash_cream", x - 10.0, x + 10.0, 6.0, 6.0 + 30 * 3.1, -9.0, 9.0)
        for k in range(1, 31):
            y = 6.0 + k * 3.1
            m.box("stained_concrete", x - 10.05, x + 10.05, y - 0.3, y, -9.05, 9.05)
        levels = [6.0 + k * 3.1 + 0.9 for k in range(30)]
        m.windows("window", "front", 10.0, 9.0, levels, 1.2, 1.3, 3.4, margin=1.2, proud=0.06)
        m.box("wash_pink", x - 10.0, x + 10.0, 6.0 + 30 * 3.1, 6.0 + 30 * 3.1 + 4.0, -9.0, 9.0)
    m.box("water", -9.0, 9.0, 6.0, 6.2, -12.0, 12.0)                                         # the pool deck, a shade of blue
    parapet(m, w + 12.0, 32.0, 6.0, 1.0)


@building("in-stepped-tower", "Stepped residential tower",
          "A 32-floor tower whose upper floors step back in terraces, each terrace planted with a garden, over a stilted base.",
          "residential", storeys=32, households=120, zones=["residential"], available="2012", icon="building-2", tower=True, extra=True)
def stepped_tower(m):
    y = 0.0
    sizes = [(28.0, 26.0, 12), (24.0, 22.0, 10), (20.0, 18.0, 10)]
    for i, (w, d, n) in enumerate(sizes):
        h = n * 3.1
        m.box("wash_cream" if i % 2 == 0 else "wash_mint", -w / 2, w / 2, y, y + h, -d / 2, d / 2)
        levels = [y + 0.9 + k * 3.1 for k in range(n)]
        m.windows("window", "front", w / 2, d / 2, levels, 1.2, 1.3, 3.4, margin=1.2, proud=0.06)
        m.box("grass", -w / 2, w / 2, y + h, y + h + 0.15, -d / 2, d / 2)
        parapet(m, w, d, y + h, 1.0, t=0.25)
        y += h
    water_tank(m, 0.0, 0.0, y)


@building("in-glass-tower", "Office tower",
          "A 30-floor glass office tower with a podium lobby and a plant crown, in the business districts of every metropolis.",
          "office", storeys=30, jobs=2400, visitors=300, zones=["commercial"], available="2000", icon="building-2", tower=True)
def glass_tower(m):
    m.box("stained_concrete", -22.0, 22.0, 0.0, 8.0, -18.0, 18.0)
    m.windows("glass", "front", 22.0, 18.0, [1.0, 4.4], 3.0, 2.4, 3.6, margin=1.5, proud=0.05)
    tower_shaft(m, 32.0, 28.0, 30, st=3.9, stilt=8.0, glass=True, crown="stained_concrete")
    m.box("stained_concrete", -6.0, 6.0, 4.4, 4.8, 18.0, 22.0)


@building("in-twin-office-tower", "Twin-crown office tower",
          "A 45-floor office tower with a stepped glass crown and a sky lobby, the landmark of a business district.",
          "office", storeys=45, jobs=4500, visitors=400, zones=["commercial"], available="2008", icon="building-2", tower=True, extra=True)
def twin_office_tower(m):
    top = tower_shaft(m, 38.0, 36.0, 45, st=3.9, stilt=0.0, glass=True, crown=None)
    for sx in (-1, 1):                                                                       # the two crowns
        m.box("glass", sx * 8.0 - 6.0, sx * 8.0 + 6.0, top + 0.3, top + 14.0, -6.0, 6.0)
        m.beam("iron", (sx * 8.0, top + 14.0, 0.0), (sx * 8.0, top + 22.0, 0.0), 0.1)


# =============================================================================
# Commercial, mixed and offices
# =============================================================================

def shopfront(m, hw, hd, h=3.2, n=5, mat="tin_roof", sign=("wash_yellow", "wash_pink", "wash_turquoise"), depth=0.35):
    """A row of narrow shops, each with a roll-up shutter half open and a painted sign board above."""
    step = 2 * hw / n
    for i in range(n):
        x0 = -hw + i * step + 0.15
        x1 = -hw + (i + 1) * step - 0.15
        m.box(mat, x0, x1, 0.2, h - 0.8, hd, hd + 0.08)
        m.box("paint_black", x0 + 0.3, x1 - 0.3, 0.2, 1.0, hd + 0.05, hd + 0.1)
        m.box(sign[i % len(sign)], x0, x1, h - 0.75, h - 0.1, hd, hd + 0.12)
    m.box("concrete_light", -hw, hw, 0.0, 0.2, hd, hd + 1.0)                                  # the pavement step


@building("in-bazaar-shops", "Bazaar shops",
          "A row of one-room shops with roll-up shutters and painted sign boards, a floor of flats above on a shared balcony, the street of a thousand small traders.",
          "commercial", storeys=2, jobs=30, visitors=120, zones=["commercial"], available="1900", icon="store")
def bazaar_shops(m):
    w, d = 20.0, 12.0
    hw, hd = w / 2, d / 2
    m.box("wash_ochre", -hw, hw, 0.0, 7.0, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 3.3, 3.6, -hd - 0.05, hd + 0.05)
    shopfront(m, hw, hd, n=5)
    m.windows("window", "front", hw, hd, [4.2], 1.1, 1.4, 3.8, margin=1.4, proud=0.05, shutters="shutter_green")
    m.box("stained_concrete", -hw, hw, 3.5, 3.7, hd, hd + 1.1)                                 # the shared balcony
    m.box("iron", -hw, hw, 3.7, 4.5, hd + 1.0, hd + 1.1)
    m.box("tin_roof", -hw, hw, 3.2, 3.45, hd, hd + 1.4)                                         # an awning over the pavement
    parapet(m, w, d, 7.0, 0.8)
    water_tank(m, -4.0, -2.0, 7.0)
    water_tank(m, 4.0, -2.0, 7.0)


@building("in-dhaba", "Roadside dhaba",
          "A roadside eating house: a tin-roofed hall open to the road, charpoy beds out front, a kitchen at the back and a hand-painted sign, where the trucks stop.",
          "commercial", storeys=1, jobs=12, visitors=60, zones=["commercial"], available="1950", icon="utensils")
def dhaba(m):
    w, d = 18.0, 16.0
    hw, hd = w / 2, d / 2
    m.box("concrete_light", -hw, hw, 0.0, 0.15, -hd, hd)
    m.box("wash_yellow", -hw + 1.0, hw - 1.0, 0.15, 3.4, -hd + 0.5, 0.0)                       # the kitchen block at the back
    for x in (-6.0, 0.0, 6.0):
        m.box("steel", x - 0.1, x + 0.1, 0.15, 3.4, 5.0, 5.2)
        m.box("steel", x - 0.1, x + 0.1, 0.15, 3.4, -0.1, 0.1)
    m.box("tin_roof", -hw, hw, 3.4, 3.55, -0.5, 5.8)
    m.box("tin_roof", -hw - 0.2, hw + 0.2, 3.3, 3.35, 5.8, 5.9)
    for i in range(4):                                                                          # charpoys: rope beds
        x = -hw + 2.5 + i * 4.2
        m.box("timber", x - 0.9, x + 0.9, 0.35, 0.55, hd - 4.5, hd - 2.7)
        for dx in (-0.8, 0.8):
            for dz in (-4.4, -2.8):
                m.box("timber", x + dx - 0.05, x + dx + 0.05, 0.15, 0.35, hd + dz - 0.05, hd + dz + 0.05)
    m.box("wash_pink", -hw + 1.0, -hw + 5.5, 4.0, 5.4, 4.0, 4.2)                              # the sign
    m.box("wash_turquoise", hw - 4.0, hw - 1.0, 0.15, 1.0, -hd + 0.6, -hd + 3.0)               # the tandoor and counter
    m.box("door", 3.0, 4.2, 0.15, 2.2, -0.15, 0.0)


@building("in-fuel-station", "Fuel station",
          "Two islands of pumps under a canopy, an attendant's kiosk and a tyre-and-puncture shop beside it, with buried tanks.",
          "commercial", storeys=1, jobs=10, visitors=14, zones=["commercial"], available="1955", icon="fuel", basement_levels=1, depth_m=4.0)
def fuel_station(m):
    w, d = 28.0, 24.0
    hw, hd = w / 2, d / 2
    m.box("concrete_light", -hw, hw, 0.0, 0.1, -hd, hd)
    m.box("concrete_light", -hw + 2, hw - 6, 5.0, 5.9, -2.0, hd - 3.0)
    m.box("wash_yellow", -hw + 1.9, hw - 5.9, 5.3, 5.7, -2.1, hd - 2.9)
    for x in (-8.0, 2.0):
        m.box("steel", x - 0.3, x + 0.3, 0.1, 5.0, 2.0, 2.6)
        for z in (4.0, 8.0):
            m.box("concrete", x - 1.8, x + 1.8, 0.1, 0.3, z - 0.7, z + 0.7)
            for dx in (-0.9, 0.9):
                m.box("paint_white", x + dx - 0.4, x + dx + 0.4, 0.3, 1.9, z - 0.3, z + 0.3)
    m.box("wash_cream", hw - 5.0, hw - 0.5, 0.0, 3.4, -hd + 1.0, -hd + 6.0)                    # the attendant's kiosk and shop
    m.box("tin_roof", hw - 5.4, hw - 0.1, 3.4, 3.6, -hd + 0.6, -hd + 6.4)
    m.box("wash_turquoise", hw - 4.5, hw - 1.0, 0.0, 2.4, -hd + 6.5, -hd + 9.5)                # the puncture shop
    m.box("rubber", hw - 3.5, hw - 2.5, 0.0, 1.0, -hd + 9.5, -hd + 9.9)                        # a stack of tyres
    m.frustum("steel", -hw + 1.0, hd - 1.0, 0.15, 0.15, 0.0, 6.5, seg=6)
    m.box("wash_yellow", -hw + 0.4, -hw + 1.6, 3.5, 7.0, hd - 1.15, hd - 0.85)


@building("in-street-market-stalls", "Street market stalls",
          "A row of cloth-roofed stalls and handcarts crowded under tarpaulins, piled with vegetables, cloth and tin ware, the weekly market.",
          "commercial", storeys=1, jobs=24, visitors=140, zones=["commercial"], available="1500", icon="store", extra=True)
def street_market_stalls(m):
    w, d = 28.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("concrete_light", -hw, hw, 0.0, 0.08, -hd, hd)
    tarps = ["tarp_blue", "tarp_orange", "tarp_green", "wash_saffron"]
    for row, z in enumerate((-hd + 3.0, hd - 3.0)):
        for i in range(6):
            x = -hw + 2.5 + i * 4.6
            m.box("timber", x - 1.5, x + 1.5, 0.5, 0.9, z - 1.0, z + 1.0)
            for dx in (-1.5, 1.5):
                for dz in (-1.0, 1.0):
                    m.beam("timber", (x + dx, 0.0, z + dz), (x + dx, 2.5 - 0.15 * (dz > 0), z + dz), 0.04)
            m.box(tarps[(i + row) % 4], x - 1.9, x + 1.9, 2.5, 2.6, z - 1.3, z + 1.4)
            m.box("wash_ochre" if i % 2 else "wash_pink", x - 1.2, x + 1.2, 0.9, 1.05, z - 0.7, z + 0.7)


@building("in-market-complex", "Market complex",
          "Three floors of small shops round a covered atrium on a concrete frame, an escalator-less shopping block with a rooftop of signs, where whole districts buy electronics, cloth and spices.",
          "commercial", storeys=3, jobs=180, visitors=1200, zones=["commercial"], available="1975", icon="store")
def market_complex(m):
    w, d = 36.0, 30.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 12.6, -hd, hd)
    for k in (1, 2, 3):
        m.box("stained_concrete", -hw - 0.05, hw + 0.05, k * 4.2 - 0.3, k * 4.2, -hd - 0.05, hd + 0.05)
    for sd in ("front", "back"):
        m.windows("window", sd, hw, hd, [4.6, 8.8], 3.0, 2.0, 4.0, margin=1.5, proud=0.05)
    m.box("tin_roof", -hw, hw, 3.0, 3.25, hd, hd + 2.0)
    shopfront(m, hw, hd, h=3.4, n=8)
    m.box("glass", -4.0, 4.0, 12.6, 13.2, -4.0, 4.0)                                          # the atrium skylight
    for i, c in enumerate(("wash_turquoise", "wash_pink", "wash_yellow", "wash_sky")):         # signs on the roof
        m.box(c, -hw + 3.0 + i * 8.0, -hw + 8.0 + i * 8.0, 12.6, 15.6, hd - 1.0, hd - 0.8)
    parapet(m, w, d, 12.6, 0.9)
    water_tank(m, -12.0, -8.0, 12.6)
    water_tank(m, 12.0, -8.0, 12.6)


@building("in-mall", "Shopping mall",
          "A shopping mall of three floors with a glazed entrance atrium, a food court on the top and rooftop plant, the new city-centre shops.",
          "commercial", storeys=3, jobs=420, visitors=4000, zones=["commercial"], available="2002", icon="shopping-bag")
def mall(m):
    w, d = 36.0, 32.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 14.0, -hd, hd)
    m.box("glass", -7.0, 7.0, 0.0, 10.0, hd, hd + 2.0)                                        # the entrance atrium
    m.box("aluminium", -7.2, 7.2, 10.0, 10.4, hd - 0.1, hd + 2.2)
    for k in (1, 2, 3):
        m.box("stained_concrete", -hw - 0.05, hw + 0.05, k * 4.0 - 0.3, k * 4.0, -hd - 0.05, hd + 0.05)
    m.box("wash_pink", -hw + 4.0, hw - 4.0, 10.8, 13.8, hd, hd + 0.2)                         # the great sign board
    parapet(m, w, d, 14.0, 1.0)
    for i in range(3):
        m.box("ac_unit", -hw + 6.0 + i * 10.0, -hw + 9.0 + i * 10.0, 14.0, 15.8, -6.0, -2.0)


@building("in-hotel", "City hotel",
          "A six-floor business hotel with a porte-cochère, a restaurant floor and a pool on the roof.",
          "commercial", storeys=6, jobs=90, visitors=300, zones=["commercial"], available="1985", icon="building")
def hotel(m):
    w, d = 26.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 19.8, -hd, hd)
    levels = [4.6 + 3.0 * k for k in range(5)]
    for k in range(1, 6):
        m.box("stained_concrete", -hw - 0.05, hw + 0.05, 4.0 + k * 3.0 - 0.3, 4.0 + k * 3.0, -hd - 0.05, hd + 0.05)
    m.windows("window", "front", hw, hd, levels, 1.4, 1.5, 3.4, margin=1.2, proud=0.06, frame="stained_concrete")
    m.windows("window", "back", hw, hd, levels, 1.4, 1.5, 3.4, margin=1.2, proud=0.06)
    m.box("glass", -hw + 1.0, hw - 1.0, 0.0, 3.6, hd, hd + 0.1)
    m.box("stained_concrete", -4.5, 4.5, 4.2, 4.6, hd, hd + 4.0)                                # the porte-cochère
    for x in (-4.0, 4.0):
        m.box("stained_concrete", x - 0.25, x + 0.25, 0.0, 4.2, hd + 3.4, hd + 3.9)
    m.box("wash_maroon", -hw, hw, 17.8, 19.8, -hd - 0.05, hd + 0.05)
    parapet(m, w, d, 19.8, 1.0, t=0.2)
    m.box("water", -6.0, 6.0, 19.8, 20.0, -3.0, 3.0)                                             # the roof pool


@building("in-govt-office", "Government office",
          "A four-floor secretariat building of sandstone-faced concrete with a columned portico and a dome-capped pavilion, the face of the district administration.",
          "office", storeys=4, jobs=400, visitors=250, zones=["commercial"], available="1930", icon="landmark")
def govt_office(m):
    w, d = 32.0, 16.0
    hw, hd = w / 2, d / 2
    m.box("sandstone_red", -hw, hw, 0.0, 14.5, -hd, hd)
    m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 0.0, 1.2, -hd - 0.05, hd + 0.05)
    for k in (1, 2, 3):
        m.box("sandstone_buff", -hw - 0.05, hw + 0.05, k * 3.6, k * 3.6 + 0.25, -hd - 0.05, hd + 0.05)
    levels = [1.4 + 3.6 * k for k in range(4)]
    m.windows("window", "front", hw, hd, levels, 1.4, 2.0, 3.6, margin=1.5, proud=0.06, frame="sandstone_buff")
    m.windows("window", "back", hw, hd, levels, 1.4, 2.0, 3.6, margin=1.5, proud=0.06)
    for i in range(5):                                                                         # the portico
        x = -6.0 + i * 3.0
        m.frustum("sandstone_buff", x, hd + 2.4, 0.4, 0.38, 0.0, 10.0, seg=8)
    m.box("sandstone_buff", -7.0, 7.0, 10.0, 11.0, hd - 0.2, hd + 3.0)
    m.gable_roof("sandstone_buff", -7.0, 7.0, hd, hd + 3.0, 11.0, 2.0, along="x")
    chhatri(m, -hw + 3.0, 0.0, 14.5, r=1.2)
    chhatri(m, hw - 3.0, 0.0, 14.5, r=1.2)
    m.ellipsoid("sandstone_buff", 0.0, 14.5, 0.0, 4.0, 3.2, 4.0, seg=10, rings=5)
    m.beam("gold", (0, 17.5, 0), (0, 19.5, 0), 0.07)
    m.box("sandstone_buff", -hw, hw, 14.5, 14.8, -hd, hd)


@building("in-it-campus", "Technology campus block",
          "A glass-and-louvre office block of six floors with a landscaped forecourt, one of the campuses of the software parks.",
          "office", storeys=6, jobs=600, visitors=100, zones=["commercial"], available="1998", icon="building")
def it_campus(m):
    w, d = 30.0, 21.0
    hw, hd = w / 2, d / 2
    h = 6 * 3.7
    m.box("glass", -hw, hw, 0.0, h, -hd, hd)
    for k in range(1, 7):
        m.box("aluminium", -hw - 0.05, hw + 0.05, k * 3.7 - 0.25, k * 3.7, -hd - 0.05, hd + 0.05)
    for x in range(-int(hw), int(hw) + 1, 4):
        m.facade_box("aluminium", "front", hw, hd, x - 0.1, x + 0.1, 0.0, h, 0.2)
    m.box("wash_turquoise", -hw, -hw + 5.0, 0.0, h, hd, hd + 0.4)                              # a coloured stair tower on the front
    m.box("stained_concrete", -hw, hw, h, h + 0.4, -hd, hd)
    for x in (-8.0, 0.0, 8.0):
        m.box("ac_unit", x - 1.8, x + 1.8, h + 0.4, h + 2.0, -4.0, 0.0)


@building("in-office-8", "Mid-rise offices",
          "A six-floor concrete-framed office block with ribbon windows, an open ground floor and rooftop plant, common beside every ring road.",
          "office", storeys=6, jobs=500, visitors=80, zones=["commercial"], available="1980", icon="building")
def office_8(m):
    w, d = 26.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("stained_concrete", -hw, hw, 0.0, 3.5, -hd, hd)
    m.box("paint_black", -hw + 3.0, hw - 3.0, 0.0, 3.5, hd - 0.2, hd + 0.05)
    m.box("wash_cream", -hw, hw, 3.5, 21.5, -hd, hd)
    levels = [4.6 + 3.0 * k for k in range(5)]
    for sd in ("front", "back"):
        m.windows("glass", sd, hw, hd, levels, 22.0, 1.6, 26.0, margin=2.0, proud=0.08)
    m.box("wash_ochre", -hw, hw, 20.4, 21.8, -hd - 0.05, hd + 0.05)
    parapet(m, w, d, 21.8, 0.8)
    for x in (-6.0, 6.0):
        m.box("ac_unit", x - 2.0, x + 2.0, 21.8, 23.6, -4.0, 0.0)
    water_tank(m, 0.0, -5.0, 21.8)


@building("in-shophouse", "Shophouse",
          "A narrow three-floor house with a shop on the ground floor and the family above, shutters and a deep canopy over the pavement, the town house of the bazaar streets.",
          "commercial", storeys=3, households=2, jobs=6, visitors=30, zones=["mixed"], available="1900", icon="store")
def shophouse(m):
    w, d = 8.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("wash_turquoise", -hw, hw, 0.0, 10.5, -hd, hd)
    shopfront(m, hw, hd, h=3.4, n=1, sign=("wash_yellow",))
    m.box("tin_roof", -hw, hw, 3.4, 3.6, hd, hd + 1.6)
    for k in (1, 2):
        m.box("stained_concrete", -hw - 0.05, hw + 0.05, 3.5 + k * 3.4 - 0.15, 3.5 + k * 3.4 + 0.05, -hd, hd + 0.05)
    m.windows("window", "front", hw, hd, [4.3, 7.7], 1.2, 1.7, 3.0, margin=0.9, proud=0.05, shutters="shutter_green")
    m.windows("window", "back", hw, hd, [4.3, 7.7], 1.2, 1.5, 3.0, margin=0.9, proud=0.05)
    m.gable_roof("tile_country", -hw - 0.3, hw + 0.3, -hd - 0.4, hd + 0.4, 10.5, 1.8, along="z")


@building("in-arcade-block", "Arcade block",
          "A three-floor block whose front is an arcade of round arches over a covered pavement, shops below and offices or flats above, the colonial high street.",
          "commercial", storeys=3, jobs=40, households=6, visitors=100, zones=["mixed"], available="1880", icon="store")
def arcade_block(m):
    w, d = 19.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 11.0, -hd, hd)
    m.box("paint_black", -hw + 0.3, hw - 0.3, 0.0, 4.0, hd - 3.0, hd)                           # the shaded arcade
    for i in range(6):
        x = -hw + 0.8 + i * (w - 1.6) / 5
        m.box("wash_cream", x - 0.4, x + 0.4, 0.0, 4.0, hd - 0.9, hd + 0.0)
        m.frustum("wash_cream", x, hd - 0.45, 0.4, 0.4, 0.0, 3.4, seg=6)
    m.box("wash_cream", -hw, hw, 3.4, 4.2, hd - 0.9, hd)
    for k in (1, 2):
        m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 4.2 + (k - 1) * 3.4, 4.35 + (k - 1) * 3.4, -hd, hd + 0.05)
    m.windows("window", "front", hw, hd, [5.0, 8.3], 1.3, 2.0, 3.4, margin=1.3, proud=0.06, shutters="shutter_green")
    m.windows("window", "back", hw, hd, [1.0, 5.0, 8.3], 1.3, 1.6, 3.4, margin=1.3, proud=0.06)
    m.gable_roof("tile_country", -hw - 0.2, hw + 0.2, -hd - 0.5, hd + 0.5, 11.0, 2.0, along="x")


@building("in-haveli-bazaar", "Haveli and bazaar",
          "A merchant's mansion of carved sandstone with a double-height arched gate and oriel windows, shops in its ground-floor arcade and a roof of domed pavilions.",
          "commercial", storeys=3, jobs=25, households=1, visitors=80, zones=["commercial"], available="1700", icon="landmark")
def haveli_bazaar(m):
    w, d = 19.0, 15.0
    hw, hd = w / 2, d / 2
    m.box("sandstone_red", -hw, hw, 0.0, 11.0, -hd, hd)
    m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 0.0, 1.0, -hd - 0.05, hd + 0.05)
    m.box("paint_black", -2.0, 2.0, 0.0, 5.5, hd, hd + 0.08)                                    # the gate
    m.frustum("sandstone_buff", 0.0, hd + 0.02, 2.4, 2.0, 5.5, 5.55, seg=10)
    for x in (-7.5, -5.0, 5.0, 7.5):
        m.box("tin_roof", x - 1.0, x + 1.0, 0.2, 2.6, hd, hd + 0.08)
    for x in (-6.5, 6.5):
        for y in (4.0, 7.4):
            jharokha(m, x, y, hd, w=2.0, h=2.2, depth=0.9)
    for k in (1, 2):
        m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 3.5 * k, 3.5 * k + 0.2, -hd, hd + 0.05)
    parapet(m, w, d, 11.0, 1.2, mat="sandstone_buff", t=0.3)
    for x in (-6.5, 0.0, 6.5):
        chhatri(m, x, hd - 2.0, 11.0, r=1.1)


@building("in-podium-mixed", "Podium shops and flats",
          "Two floors of shops as a podium, with two floors of flats set back above and a roof garden, the new mixed block of the city centre.",
          "commercial", storeys=4, households=18, jobs=60, visitors=300, zones=["mixed"], available="2005", icon="building-2")
def podium_mixed(m):
    w, d = 20.0, 20.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 8.0, -hd, hd)
    shopfront(m, hw, hd, h=4.0, n=4)
    m.windows("window", "front", hw, hd, [5.0], 2.6, 2.0, 4.4, margin=1.5, proud=0.05)
    m.box("wash_turquoise", -hw, hw, 7.0, 8.0, -hd - 0.05, hd + 0.05)
    m.box("grass", -hw, hw, 8.0, 8.15, hd - 4.0, hd)                                              # the roof garden on the podium
    t_w, t_d = 18.0, 14.0
    m.box("wash_cream", -t_w / 2, t_w / 2, 8.0, 14.0, -hd, -hd + t_d)
    for k in range(2):
        for x in (-5.0, 0.0, 5.0):
            m.box("window", x - 0.6, x + 0.6, 8.9 + 3.0 * k, 10.2 + 3.0 * k, -hd + t_d, -hd + t_d + 0.06)
    m.box("stained_concrete", -t_w / 2 - 0.1, t_w / 2 + 0.1, 14.0, 14.2, -hd - 0.1, -hd + t_d + 0.1)
    water_tank(m, 0.0, -hd + 4.0, 14.2)


# =============================================================================
# Industry and farms
# =============================================================================

@building("in-godown", "Godown",
          "A long brick storehouse with a sloped tin roof, loading platform and big sliding doors, where grain and goods wait for the trucks.",
          "industrial", storeys=1, jobs=14, zones=["industrial"], available="1900", icon="warehouse")
def godown(m):
    w, d = 36.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("kiln_brick", -hw, hw, 0.0, 6.0, -hd, hd)
    m.gable_roof("tin_roof", -hw - 0.5, hw + 0.5, -hd - 0.6, hd + 0.6, 6.0, 2.2, along="x")
    m.box("concrete_light", -hw, hw, 0.0, 1.1, hd, hd + 3.0)                                   # loading platform
    for x in (-10.0, 0.0, 10.0):
        m.box("steel", x - 2.0, x + 2.0, 1.1, 5.0, hd, hd + 0.1)
    m.box("tin_roof", -hw, hw, 5.4, 5.6, hd, hd + 3.4)


@building("in-textile-mill", "Textile mill",
          "A saw-tooth weaving shed with a tall brick chimney and a gatehouse, a mill of the cotton and jute cities.",
          "industrial", storeys=2, jobs=300, zones=["industrial"], available="1880", icon="factory")
def textile_mill(m):
    w, d = 50.0, 40.0
    hw, hd = w / 2, d / 2
    m.box("kiln_brick", -hw, hw, 0.0, 8.0, -hd, hd - 14.0)                                      # the two-floor spinning block
    for i in range(5):                                                                          # saw-tooth roofs of the weaving shed
        x0 = -hw + i * (w / 5)
        m.box("kiln_brick", x0, x0 + w / 5, 0.0, 6.0, hd - 14.0, hd)
        m.box("tin_roof", x0, x0 + w / 5, 6.0, 6.2, hd - 14.0, hd)
        m.box("glass", x0, x0 + w / 5, 6.2, 8.4, hd - 14.0, hd - 13.8)
    m.frustum("kiln_brick", -hw + 3.0, -hd + 4.0, 1.6, 0.9, 0.0, 38.0, seg=10)                    # the chimney
    m.frustum("paint_black", -hw + 3.0, -hd + 4.0, 0.95, 0.9, 38.0, 38.4, seg=10)
    m.box("wash_cream", hw - 6.0, hw, 0.0, 4.5, hd, hd + 4.0)                                    # the gatehouse
    m.gable_roof("tile_country", hw - 6.5, hw + 0.5, hd - 0.5, hd + 4.5, 4.5, 1.6, along="z")


@building("in-brick-kiln", "Brick kiln",
          "A ring of fire-bricks stacks round a tall tapering chimney, with drying fields of green bricks beside it, the kilns of the river plains.",
          "industrial", storeys=1, jobs=60, zones=["industrial"], available="1850", icon="factory", extra=True)
def brick_kiln(m):
    w, d = 70.0, 56.0
    hw, hd = w / 2, d / 2
    m.box("mud", -hw, hw, 0.0, 0.1, -hd, hd)
    m.frustum("kiln_brick", 0.0, 0.0, 2.6, 1.0, 0.0, 40.0, seg=12)
    m.frustum("paint_black", 0.0, 0.0, 1.05, 1.0, 40.0, 40.4, seg=12)
    for sz in (-1, 1):                                                                           # the two long sides of the ring
        m.box("kiln_brick", -22.0, 22.0, 0.0, 4.0, sz * 14.0 - 3.0, sz * 14.0 + 3.0)
        m.box("mud", -22.0, 22.0, 4.0, 4.3, sz * 14.0 - 3.4, sz * 14.0 + 3.4)
    for r in range(6):                                                                           # stacks of unfired bricks
        for c in range(5):
            m.box("brick_red", -hw + 4.0 + c * 6.0, -hw + 8.5 + c * 6.0, 0.1, 1.6, hd - 12.0 + r * 1.8 - 6.0, hd - 10.4 + r * 1.8 - 6.0)
    m.box("tin_roof", hw - 14.0, hw - 2.0, 2.4, 2.6, -hd + 2.0, -hd + 8.0)                       # a shelter for the workers


@building("in-workshop-lanes", "Workshop lanes",
          "Rows of small tin-roofed workshops open to the lane, welders, carpenters and tyre menders, with a stair to a floor above.",
          "industrial", storeys=2, jobs=40, zones=["industrial"], available="1960", icon="wrench")
def workshop_lanes(m):
    w, d = 30.0, 20.0
    hw, hd = w / 2, d / 2
    m.box("wash_ochre", -hw, hw, 0.0, 7.0, -hd, 0.0)
    m.box("concrete_light", -hw, hw, 0.0, 0.1, 0.0, hd)
    for i in range(6):
        x0 = -hw + i * 5.0
        m.box("wash_ochre", x0, x0 + 0.3, 0.0, 3.6, 0.0, hd)
        m.box("tin_roof", x0, x0 + 5.0, 3.6, 3.8, 0.0, hd)
        m.box("paint_black", x0 + 0.8, x0 + 4.2, 0.1, 3.0, -0.1, 0.05)
    m.box("tin_roof", -hw, hw, 7.0, 7.2, -hd, 0.4)
    m.box("wash_ochre", hw - 0.3, hw, 0.0, 3.6, 0.0, hd)
    m.box("stained_concrete", hw - 2.2, hw, 0.0, 7.0, 0.0, 1.2)


@building("in-farmstead", "Farmstead",
          "A walled farm: a mud-plastered house round a yard, a cattle shed with a thatched roof, a grain store of woven reeds and a haystack.",
          "agricultural", storeys=1, households=1, jobs=3, zones=["agricultural"], available="1500", icon="wheat")
def farmstead(m):
    w, d = 30.0, 26.0
    hw, hd = w / 2, d / 2
    m.box("mud", -hw, hw, 0.0, 0.1, -hd, hd)
    m.box("mud", -hw + 1.0, -hw + 11.0, 0.1, 3.0, -hd + 1.0, -hd + 8.0)                          # the house
    m.gable_roof("tile_country", -hw + 0.5, -hw + 11.5, -hd + 0.5, -hd + 8.5, 3.0, 1.8, along="x")
    m.box("mud", 3.0, hw - 1.0, 0.1, 2.4, -hd + 1.0, -hd + 6.0)                                   # the cattle shed
    m.gable_roof("thatch", 2.5, hw - 0.5, -hd + 0.5, -hd + 6.5, 2.4, 1.6, along="x")
    m.frustum("mud", 0.0, hd - 5.0, 1.8, 1.4, 0.1, 3.2, seg=8)                                    # the grain store
    m.frustum("thatch", 0.0, hd - 5.0, 2.2, 0.1, 3.2, 4.6, seg=8)
    m.frustum("thatch", hw - 4.0, hd - 5.0, 2.0, 0.3, 0.1, 4.0, seg=8)                            # the haystack
    m.box("mud", -hw, hw, 0.1, 1.4, -hd, -hd + 0.4)
    m.box("mud", -hw, -hw + 0.4, 0.1, 1.4, -hd, hd)
    m.box("mud", hw - 0.4, hw, 0.1, 1.4, -hd, hd)


@building("in-rice-mill", "Rice mill",
          "A tin-clad mill with a bucket elevator, a paddy dryer and drying yards of rough rice spread in the sun, with sacks stacked at the loading dock.",
          "agricultural", storeys=1, jobs=40, zones=["agricultural"], available="1950", icon="wheat")
def rice_mill(m):
    w, d = 30.0, 26.0
    hw, hd = w / 2, d / 2
    m.box("concrete_light", -hw, hw, 0.0, 0.1, -hd, hd)
    m.box("tin_roof", -hw + 1.0, -hw + 13.0, 0.1, 7.0, -hd + 1.0, -hd + 10.0)
    m.gable_roof("tin_roof", -hw + 0.6, -hw + 13.4, -hd + 0.6, -hd + 10.4, 7.0, 1.6, along="x")
    m.box("steel", -hw + 5.0, -hw + 6.4, 0.1, 9.8, -hd + 10.0, -hd + 11.4)                      # the elevator
    for i in range(3):
        m.frustum("steel", hw - 4.0, -hd + 4.0 + i * 5.0, 1.8, 1.8, 0.1, 7.5, seg=8)              # silos
    m.box("wash_yellow", -hw + 2.0, hw - 9.0, 0.1, 0.25, 2.0, hd - 1.0)                           # the drying yard, a thin pale slab
    m.box("wash_cream", -hw + 15.0, -hw + 18.0, 0.25, 1.4, -hd + 1.0, -hd + 4.0)
    for i in range(4):
        m.box("canvas", -hw + 14.0 + i * 1.7, -hw + 15.2 + i * 1.7, 0.1, 0.7, -hd + 5.0, -hd + 7.0)  # sacks


# =============================================================================
# Services: the buildings of the service types of services/south-asia.lua
# =============================================================================

@building("in-primary-school", "Primary school",
          "A two-floor school of about 400 pupils round a dusty playground, classrooms along a corridor gallery, a flagpole and an assembly yard, painted in the school's colours.",
          "service", storeys=2, jobs=18, visitors=400, available="1900", icon="school")
def primary_school_sa(m):
    w, d = 36.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("wash_yellow", -hw, hw, 0.0, 7.4, -hd, hd)
    m.box("stained_concrete", -hw - 0.05, hw + 0.05, 3.6, 3.8, -hd, hd + 0.05)
    gallery(m, hw, hd, 0.0, 2, 3.7, depth=2.2, doors=True)
    m.windows("window", "back", hw, hd, [1.3, 5.0], 1.6, 1.4, 3.6, margin=1.5, proud=0.05)
    m.box("wash_maroon", -hw, hw, 7.4, 7.8, -hd - 0.05, hd + 2.3)
    m.box("tin_roof", -hw - 0.2, hw + 0.2, 7.8, 8.0, -hd - 0.2, hd + 2.5)
    m.box("dirt", -hw, hw, 0.0, 0.04, hd + 2.3, hd + 12.0)                                      # the yard
    m.frustum("steel", -hw + 3.0, hd + 6.0, 0.06, 0.06, 0.0, 6.0, seg=6)                       # flagpole
    m.box("paint_white", -hw + 3.1, -hw + 4.5, 5.0, 5.8, hd + 5.95, hd + 6.05)


@building("in-secondary-school", "Secondary school",
          "A three-floor school and college of about 1200 students round a courtyard, with a science block, a playing field, and a pillared entrance with a clock.",
          "service", storeys=3, jobs=70, visitors=1200, available="1920", icon="school")
def secondary_school_sa(m):
    w, d = 40.0, 28.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 11.0, -hd, -hd + 10.0)
    m.box("wash_cream", -hw, -hw + 10.0, 0.0, 11.0, -hd, hd)
    m.box("wash_cream", hw - 10.0, hw, 0.0, 11.0, -hd, hd)
    for k in (1, 2, 3):
        m.box("wash_maroon", -hw - 0.05, hw + 0.05, k * 3.6 - 0.15, k * 3.6 + 0.05, -hd - 0.05, hd + 0.05)
    m.windows("window", "front", hw, hd, [1.3, 4.9, 8.5], 1.4, 1.5, 3.6, margin=1.5, proud=0.05, frame="wash_maroon")
    m.windows("window", "back", hw, hd, [1.3, 4.9, 8.5], 1.4, 1.5, 3.6, margin=1.5, proud=0.05)
    m.box("wash_cream", -5.0, 5.0, 0.0, 14.0, hd - 0.5, hd + 2.0)
    m.box("paint_white", -1.2, 1.2, 11.2, 13.6, hd + 2.0, hd + 2.1)                             # the clock
    m.gable_roof("tile_country", -5.5, 5.5, hd - 1.0, hd + 2.5, 14.0, 1.8, along="x")
    m.box("grass", -hw + 10.0, hw - 10.0, 0.0, 0.05, -hd + 10.0, hd - 0.5)                        # the courtyard
    m.box("stained_concrete", -hw, hw, 11.0, 11.2, -hd, hd)


@building("in-health-centre", "Primary health centre",
          "A single-storey clinic with a verandah full of waiting patients, a pharmacy window and a rooftop tank, the first stop of every village and ward.",
          "service", storeys=1, jobs=25, visitors=200, available="1950", icon="stethoscope")
def health_centre_sa(m):
    w, d = 28.0, 14.0
    hw, hd = w / 2, d / 2
    m.box("wash_mint", -hw, hw, 0.0, 4.0, -hd, hd - 3.0)
    m.box("stained_concrete", -hw, hw, 0.0, 0.4, hd - 3.0, hd)
    for i in range(7):
        x = -hw + 1.0 + i * (w - 2.0) / 6
        m.box("stained_concrete", x - 0.18, x + 0.18, 0.4, 3.6, hd - 0.6, hd - 0.2)
    m.box("stained_concrete", -hw, hw, 3.6, 3.9, hd - 3.0, hd)
    m.box("wash_mint", -hw, hw, 4.0, 4.3, -hd, hd - 3.0)
    m.box("paint_white", -3.0, 3.0, 4.4, 5.4, hd - 3.0, hd - 2.9)
    m.box("red_paint", -0.4, 0.4, 4.5, 5.3, hd - 2.9, hd - 2.85)
    m.box("red_paint", -1.4, 1.4, 4.8, 5.0, hd - 2.9, hd - 2.85)
    m.box("door", -hw + 3.0, -hw + 4.4, 0.4, 2.4, hd - 3.02, hd - 3.0)
    water_tank(m, 4.0, -3.0, 4.3)


@building("in-district-hospital", "District hospital",
          "A five-floor hospital of two wings with open corridors, an out-patient hall crowded at the front and a tank tower, where the whole district comes.",
          "service", storeys=5, jobs=500, visitors=900, available="1930", icon="hospital")
def district_hospital(m):
    w, d = 48.0, 22.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 18.0, -hd, hd)
    for k in range(1, 5):
        m.box("wash_sky", -hw - 0.05, hw + 0.05, k * 3.6 - 0.25, k * 3.6, -hd - 0.05, hd + 0.05)
    gallery(m, hw, hd, 0.0, 5, 3.6, depth=1.8, doors=False)
    m.windows("window", "back", hw, hd, [1.3 + 3.6 * k for k in range(5)], 1.4, 1.5, 3.6, margin=1.5, proud=0.05)
    m.box("wash_cream", -6.0, 6.0, 0.0, 22.0, hd, hd + 4.0)                                       # the entrance block
    m.box("red_paint", -0.9, 0.9, 16.0, 20.0, hd + 4.0, hd + 4.1)
    m.box("red_paint", -2.9, 2.9, 17.1, 18.9, hd + 4.0, hd + 4.1)
    m.box("stained_concrete", -hw, hw, 18.0, 18.3, -hd, hd)
    parapet(m, w, d, 18.3, 0.9)
    m.frustum("tank_blue", hw - 6.0, -hd + 5.0, 3.0, 3.0, 18.3, 23.0, seg=10)


@building("in-police-station", "Police station",
          "A one-floor thana of stone and plaster behind a gate with a flagpole, a lock-up at one end and a row of seized motorbikes in the yard.",
          "service", storeys=1, jobs=45, visitors=60, available="1900", icon="shield")
def police_station_sa(m):
    w, d = 24.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw + 1.0, hw - 1.0, 0.0, 4.2, -hd + 1.0, 2.0)
    m.gable_roof("tile_country", -hw + 0.4, hw - 0.4, -hd + 0.4, 2.6, 4.2, 1.6, along="x")
    m.box("wash_sky", -hw + 1.0, hw - 1.0, 0.0, 0.8, -hd + 1.0, 2.0)
    veranda(m, -hw + 1.5, hw - 1.5, 2.0, 4.0, 0.0, 3.4, posts=5, mat="stained_concrete")
    m.box("paint_black", hw - 5.0, hw - 1.1, 0.0, 2.6, 2.0, 2.08)                                  # the lock-up bars
    m.box("dirt", -hw, hw, 0.0, 0.04, 4.0, hd)
    m.frustum("steel", -hw + 3.0, hd - 3.0, 0.07, 0.07, 0.0, 7.0, seg=6)
    m.box("wash_cream", -hw, hw, 0.0, 1.4, hd - 0.2, hd)
    m.box("iron", -1.5, 1.5, 0.0, 1.6, hd - 0.15, hd - 0.05)


@building("in-fire-station", "Fire station",
          "A two-bay fire station with a hose-drying tower, a muster yard and a sloping ramp, the red doors folded open.",
          "service", storeys=3, jobs=40, visitors=10, available="1930", icon="flame")
def fire_station_sa(m):
    w, d = 24.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 8.0, -hd, hd)
    for x in (-5.0, 5.0):
        m.box("red_paint", x - 3.0, x + 3.0, 0.0, 4.5, hd, hd + 0.12)
        m.box("paint_black", x - 2.7, x + 2.7, 0.1, 4.2, hd + 0.1, hd + 0.14)
    m.box("wash_cream", hw - 3.0, hw + 1.0, 0.0, 14.0, -hd + 1.0, -hd + 5.0)                       # the drying tower
    m.box("red_paint", hw - 3.1, hw + 1.1, 14.0, 14.6, -hd + 0.9, -hd + 5.1)
    m.windows("window", "front", hw, hd, [5.0], 1.4, 1.5, 3.6, margin=1.5, proud=0.05)
    m.box("red_paint", -hw, hw, 8.0, 8.5, -hd - 0.05, hd + 0.05)
    m.box("dirt", -hw, hw, 0.0, 0.04, hd, hd + 8.0)


@building("in-hindu-temple", "Hindu temple",
          "A temple of carved stone with a tapering curved tower over its sanctum, a pillared hall before it, a flag at the peak and a courtyard of devotees.",
          "service", storeys=6, jobs=12, visitors=500, available="1000", icon="landmark")
def hindu_temple(m):
    w, d = 30.0, 34.0
    hw, hd = w / 2, d / 2
    m.box("sandstone_buff", -hw, hw, 0.0, 0.5, -hd, hd)
    m.box("sandstone_buff", -5.5, 5.5, 0.5, 8.0, -hd + 4.0, -hd + 14.0)                           # the sanctum
    for i in range(10):                                                                            # the curved tower, in diminishing tiers
        s = 5.0 - i * 0.42
        m.box("sandstone_buff" if i % 2 else "sandstone_red", -s, s, 8.0 + i * 1.5, 9.5 + i * 1.5, -hd + 9.0 - s, -hd + 9.0 + s)
    m.ellipsoid("sandstone_buff", 0.0, 23.0, -hd + 9.0, 1.6, 0.8, 1.6, seg=8, rings=3)
    m.beam("gold", (0, 23.8, -hd + 9.0), (0, 26.5, -hd + 9.0), 0.08)
    m.box("saffron_flag", 0.1, 1.4, 25.2, 26.4, -hd + 9.0, -hd + 9.04)
    m.box("sandstone_buff", -7.0, 7.0, 0.5, 6.0, -hd + 14.0, -hd + 24.0)                            # the pillared hall
    for x in (-6.0, -2.0, 2.0, 6.0):
        for z in (-hd + 14.5, -hd + 20.0, -hd + 23.5):
            m.frustum("sandstone_buff", x, z, 0.35, 0.3, 0.5, 6.0, seg=6)
    m.gable_roof("sandstone_buff", -7.5, 7.5, -hd + 13.6, -hd + 24.4, 6.0, 2.0, along="x")
    m.box("sandstone_buff", -hw + 1.0, hw - 1.0, 0.5, 1.0, hd - 1.0, hd)
    for x in (-hw + 1.0, hw - 1.0):
        m.box("sandstone_red", x - 0.5, x + 0.5, 0.5, 4.5, hd - 1.0, hd)


@building("in-stupa-vihara", "Stupa and vihara",
          "A white domed stupa with a square railing and a gilded spire, on a terrace beside a tiled monastery hall, the Buddhist shrine of the island and the hills.",
          "service", storeys=4, jobs=10, visitors=300, available="1000", icon="landmark")
def stupa_vihara(m):
    w, d = 30.0, 30.0
    hw, hd = w / 2, d / 2
    m.box("sandstone_buff", -hw, hw, 0.0, 0.6, -hd, hd)
    for k, (r, h) in enumerate(((10.0, 1.0), (9.0, 1.0), (8.0, 1.0))):                            # the three terraces of the base
        m.frustum("marble_white", -4.0, -4.0, r * 0.9, r * 0.9, 0.6 + k * 1.0, 0.6 + (k + 1) * 1.0, seg=16)
    m.ellipsoid("marble_white", -4.0, 3.6, -4.0, 7.0, 6.5, 7.0, seg=16, rings=6)                  # the dome
    m.box("marble_white", -5.0, -3.0, 10.1, 11.4, -5.0, -3.0)
    for i in range(7):
        m.frustum("gold", -4.0, -4.0, 1.4 - i * 0.18, 1.3 - i * 0.18, 11.4 + i * 0.4, 11.8 + i * 0.4, seg=8)
    m.beam("gold", (-4.0, 14.2, -4.0), (-4.0, 16.0, -4.0), 0.06)
    m.box("wash_cream", 5.0, hw - 1.0, 0.6, 5.0, -hd + 3.0, hd - 3.0)                             # the monastery hall
    m.gable_roof("tile_country", 4.5, hw - 0.5, -hd + 2.5, hd - 2.5, 5.0, 2.6, along="z")
    for x in (-12.0, 4.0):
        m.box("iron", x, x + 8.0, 0.6, 1.4, 10.0, 10.1)                                           # the railing
    m.box("saffron_flag", 5.2, 5.4, 1.0, 4.0, hd - 4.0, hd - 3.0)


@building("in-gurdwara", "Gurdwara",
          "A white-domed Sikh temple on a terrace with a gilded fluted dome and corner pavilions, a pool-front, a flag of saffron, and a langar hall beside it for the shared meal.",
          "service", storeys=4, jobs=20, visitors=800, available="1700", icon="landmark")
def gurdwara(m):
    w, d = 36.0, 30.0
    hw, hd = w / 2, d / 2
    m.box("marble_white", -hw, hw, 0.0, 0.8, -hd, hd)
    m.box("marble_white", -9.0, 9.0, 0.8, 10.0, -9.0, 9.0)                                          # the prayer hall
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("marble_white", sx * 8.6 - 1.2, sx * 8.6 + 1.2, 10.0, 12.5, sz * 8.6 - 1.2, sz * 8.6 + 1.2)
            m.ellipsoid("gold", sx * 8.6, 12.5, sz * 8.6, 1.3, 1.2, 1.3, seg=8, rings=3)
    m.frustum("marble_white", 0.0, 0.0, 6.0, 5.0, 10.0, 12.0, seg=16)
    m.ellipsoid("gold", 0.0, 12.0, 0.0, 5.0, 5.5, 5.0, seg=16, rings=6)
    m.beam("gold", (0, 17.5, 0), (0, 20.0, 0), 0.1)
    m.box("saffron_flag", 1.0, 2.6, 19.0, 21.0, 0.0, 0.05)
    m.windows("window", "front", 9.0, 9.0, [3.0, 6.5], 1.2, 1.8, 3.0, margin=1.2, proud=0.05)
    m.box("wash_cream", 11.0, hw - 1.0, 0.8, 8.0, -hd + 3.0, hd - 3.0)                              # the langar hall
    m.gable_roof("tile_country", 10.5, hw - 0.5, -hd + 2.5, hd - 2.5, 8.0, 2.0, along="z")
    m.box("water", -hw + 1.0, -10.0, 0.8, 0.9, -hd + 4.0, -hd + 14.0)


@building("in-mandi", "Mandi grain market",
          "A walled market yard with long covered auction sheds, weighbridges and heaps of grain, where the farmers of the district sell their harvest.",
          "service", storeys=1, jobs=30, visitors=250, available="1950", icon="store")
def mandi(m):
    w, d = 48.0, 34.0
    hw, hd = w / 2, d / 2
    m.box("dirt", -hw, hw, 0.0, 0.05, -hd, hd)
    for z in (-hd + 7.0, hd - 7.0):
        m.box("tin_roof", -hw + 3.0, hw - 3.0, 4.3, 4.5, z - 5.0, z + 5.0)
        for i in range(8):
            x = -hw + 4.0 + i * (w - 8.0) / 7
            m.box("steel", x - 0.15, x + 0.15, 0.0, 4.3, z - 4.6, z - 4.2)
            m.box("steel", x - 0.15, x + 0.15, 0.0, 4.3, z + 4.2, z + 4.6)
        for i in range(5):
            x = -hw + 6.0 + i * 8.5
            m.frustum("wash_yellow", x, z, 1.8, 0.2, 0.05, 1.7, seg=8)                              # heaps of grain
    m.box("wash_cream", -hw, hw, 0.0, 2.0, hd - 0.3, hd)
    m.box("wash_cream", -hw, -4.0, 0.0, 2.0, -hd, -hd + 0.3)
    m.box("wash_cream", 4.0, hw, 0.0, 2.0, -hd, -hd + 0.3)
    m.box("wash_cream", -hw, -hw + 0.3, 0.0, 2.0, -hd, hd)
    m.box("wash_cream", hw - 0.3, hw, 0.0, 2.0, -hd, hd)
    m.box("wash_cream", hw - 6.0, hw - 1.0, 0.05, 3.2, -2.5, 2.5)                                    # the office and weighbridge


@building("in-municipal-office", "Municipal office",
          "A two-floor town hall of plaster and stone with a clock tower, an arched verandah and a flag, the seat of the ward and the municipality.",
          "service", storeys=5, jobs=120, visitors=300, available="1900", icon="landmark")
def municipal_office(m):
    w, d = 30.0, 18.0
    hw, hd = w / 2, d / 2
    m.box("wash_cream", -hw, hw, 0.0, 8.0, -hd, hd)
    m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 0.0, 1.0, -hd - 0.05, hd + 0.05)
    m.box("sandstone_buff", -hw - 0.05, hw + 0.05, 3.8, 4.0, -hd, hd + 0.05)
    m.box("paint_black", -hw + 2.0, hw - 2.0, 0.0, 3.6, hd - 2.5, hd)
    for i in range(6):
        x = -hw + 2.5 + i * (w - 5.0) / 5
        m.box("wash_cream", x - 0.4, x + 0.4, 0.0, 3.6, hd - 0.9, hd)
    m.windows("window", "front", hw, hd, [5.0], 1.4, 2.0, 3.6, margin=1.5, proud=0.06, frame="sandstone_buff")
    m.box("wash_cream", -3.0, 3.0, 8.0, 20.0, -3.0, 3.0)
    m.box("paint_white", -1.2, 1.2, 15.0, 17.4, 3.0, 3.1)
    m.gable_roof("tile_country", -3.4, 3.4, -3.4, 3.4, 20.0, 2.6, along="x", hip=3.0)
    m.gable_roof("tile_country", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 8.0, 1.6, along="x", hip=2.0)
    m.frustum("steel", 0.0, 0.0, 0.06, 0.06, 22.6, 25.0, seg=6)


# =============================================================================
# Street furniture
# =============================================================================

@prop("in-street-lamp", "Street lamp", "A steel pole of the region's roads with one curved arm reaching over the carriageway and a sodium-warm lamp head. It stands in the frame of the game's own street light column (arm toward +Z), so a region kit can set it in place of that.", icon="lamp-floor", footing=(0.7, 0.7))
def street_lamp(m):
    m.frustum("concrete", 0.0, 0.0, 0.20, 0.20, 0.0, 0.5, seg=8)
    m.frustum("steel", 0.0, 0.0, 0.12, 0.07, 0.5, 7.8, seg=8)
    m.beam("steel", (0.0, 7.7, 0.0), (0.0, 8.15, 1.0), 0.06)
    m.beam("steel", (0.0, 8.15, 1.0), (0.0, 8.0, 1.5), 0.05)
    m.box("steel", -0.2, 0.2, 7.95, 8.1, 1.2, 1.9)
    m.box("light_warm", -0.17, 0.17, 7.9, 7.96, 1.25, 1.85)


@prop("in-transformer-pole", "Transformer pole", "A 10 m concrete pole carrying wires along a street with a pole-mounted transformer at its side, in the frame of the game's own distribution pole (wires along X).", icon="zap", footing=(0.6, 0.6))
def transformer_pole(m):
    m.frustum("concrete", 0.0, 0.0, 0.17, 0.11, 0.0, 10.0, seg=8)
    m.box("steel", -1.1, 1.1, 9.3, 9.45, -0.06, 0.06)
    for x in (-0.95, 0.0, 0.95):
        y0 = 10.0 if x == 0.0 else 9.45
        m.frustum("ceramic_blue", x, 0, 0.06, 0.04, y0, y0 + 0.25, seg=6)
    m.frustum("tin_rust", 0.0, 0.5, 0.34, 0.34, 6.6, 7.9, seg=8)                              # the transformer on its bracket
    m.frustum("steel", 0.0, 0.5, 0.36, 0.36, 7.9, 8.0, seg=8)
    m.box("steel", -0.3, 0.3, 7.2, 7.3, 0.1, 0.4)
    m.beam("steel", (0.0, 8.0, 0.5), (0.0, 9.3, 0.05), 0.03)


@prop("in-bus-shelter", "Bus shelter", "A tin-roofed bus stop with a steel bench and a painted route board, a stop for the city buses.", icon="bus-front", footing=(2.6, 1.4),
      transport=dict(stop_bays=1), props_menu=True)
def bus_shelter(m):
    for x in (-1.2, 1.2):
        m.box("steel", x - 0.05, x + 0.05, 0.0, 2.6, -0.65, -0.55)
    m.box("tin_roof", -1.4, 1.4, 2.5, 2.65, -0.8, 0.7)
    m.box("wash_yellow", -1.3, 1.3, 0.6, 2.4, -0.7, -0.6)
    m.box("steel", -1.0, 1.0, 0.45, 0.55, -0.4, 0.0)
    m.box("wash_turquoise", 1.35, 1.5, 1.4, 2.6, 0.5, 0.65)


@prop("in-dustbin", "Roadside bin", "A round steel drum on a post by the road.", icon="trash-2", footing=(0.6, 0.6), props_menu=True)
def dustbin(m):
    m.frustum("tank_blue", 0.0, 0.0, 0.28, 0.25, 0.1, 0.9, seg=8)
    m.frustum("steel", 0.0, 0.0, 0.3, 0.3, 0.9, 0.95, seg=8)
    for x in (-0.2, 0.2):
        m.box("steel", x - 0.03, x + 0.03, 0.0, 0.1, -0.03, 0.03)


@prop("in-stone-bench", "Stone bench", "A bench of cut stone slabs on two plinths, as along a ghat or a village square.", icon="armchair", footing=(1.8, 0.7), props_menu=True)
def stone_bench(m):
    for x in (-0.7, 0.7):
        m.box("sandstone_buff", x - 0.12, x + 0.12, 0.0, 0.42, -0.3, 0.3)
    m.box("sandstone_buff", -0.95, 0.95, 0.42, 0.52, -0.32, 0.32)


@prop("in-chai-stall", "Tea stall", "A tiny roadside tea stall: a counter with a kettle on a brazier, glass jars of biscuits and a tarpaulin roof.", icon="coffee", footing=(2.6, 2.0), props_menu=True)
def chai_stall(m):
    m.box("timber", -1.0, 1.0, 0.0, 1.0, -0.6, 0.6)
    m.box("wash_turquoise", -1.05, 1.05, 0.9, 1.0, -0.65, 0.65)
    m.frustum("steel", 0.4, 0.0, 0.15, 0.1, 1.0, 1.3, seg=8)
    m.frustum("tank_black", 0.4, 0.0, 0.1, 0.1, 1.3, 1.4, seg=8)
    for x in (-1.0, 1.0):
        m.beam("timber", (x, 0.0, -0.7), (x, 2.3, -0.7), 0.04)
        m.beam("timber", (x, 0.0, 0.7), (x, 2.0, 0.7), 0.04)
    m.box("tarp_blue", -1.3, 1.3, 2.0, 2.3, -0.8, 0.9)
    m.box("timber", -1.8, -1.2, 0.0, 0.45, -0.3, 0.3)


@prop("in-hand-pump", "Hand pump", "A cast-iron hand pump on a small concrete plinth with a basin, the village's water point.", icon="droplets", footing=(1.2, 1.2), props_menu=True)
def hand_pump(m):
    m.box("concrete_light", -0.5, 0.5, 0.0, 0.3, -0.5, 0.5)
    m.frustum("steel", 0.0, 0.0, 0.1, 0.08, 0.3, 1.2, seg=8)
    m.beam("steel", (0.0, 1.2, 0.0), (0.6, 1.4, 0.0), 0.04)
    m.box("steel", 0.1, 0.4, 0.7, 0.8, -0.05, 0.05)


@prop("in-roadside-shrine", "Roadside shrine", "A little plastered shrine under a tree with a saffron flag, marigold garlands and an oil lamp, found at every junction.", icon="landmark", footing=(1.6, 1.6), extra=True, props_menu=True)
def roadside_shrine(m):
    m.box("wash_cream", -0.5, 0.5, 0.0, 0.7, -0.5, 0.5)
    m.box("wash_cream", -0.4, 0.4, 0.7, 1.6, -0.4, 0.4)
    m.box("paint_black", -0.25, 0.25, 0.8, 1.4, 0.38, 0.42)
    m.frustum("sandstone_red", 0.0, 0.0, 0.5, 0.0, 1.6, 2.2, seg=4)
    m.beam("steel", (0.0, 2.2, 0.0), (0.0, 2.9, 0.0), 0.03)
    m.box("saffron_flag", 0.03, 0.5, 2.55, 2.85, 0.0, 0.03)


# =============================================================================
# The street lamp and the distribution pole stand where the game's own do: on their column.
# =============================================================================

for _b in BUILDINGS:
    if _b["id"] in ("in-street-lamp", "in-transformer-pole"):
        _b["recentre"] = False
        _b["centred"] = True


# =============================================================================
# Checks
# =============================================================================

LOADING_GAUGE = (3.66, 4.27)      # width and height in metres of the Indian loading gauge, pantograph raised


def check_loading_gauge(v, m):
    """A 1676 mm body must stay inside the Indian loading gauge, or the game refuses it there (default.lua regions.indian)."""
    f = cv.figures(v)
    if f["mode"] != "rail" or f["gauge"] != BROAD:
        return
    lo, hi = m.bounds()
    width, height = hi[0] - lo[0], hi[1] - max(0.0, lo[1])
    if width > LOADING_GAUGE[0] + 0.005 or height > LOADING_GAUGE[1] + 0.005:
        sys.exit(f"{v['id']}: {width:.2f} x {height:.2f} m is outside the Indian loading gauge "
                 f"{LOADING_GAUGE[0]} x {LOADING_GAUGE[1]} m")


def never_grows():
    """Every growable model must fit some plot of each zone group it lists under the default rules, as the game's
    own fit test says, the towers in the high-rise zones included."""
    from europe_workplaces import ZONES
    refused = []
    for a in BUILDINGS:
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


# =============================================================================
# Services: the service types of this region, in the categories the game has
# =============================================================================

SERVICES_LUA = '''-- South Asian public services (wave 15, #971): the school, clinic, hospital, police station, fire station,
-- places of worship, grain market and municipal office of the region, each a service type of its own that points
-- at this pack's buildings. The game offers a type only where one of its buildings is in an active region.
-- Generated by Tools/assets/region_south_asia.py; the figures follow the European types they stand beside.
-- Amounts are euros (upkeep a month, build cost once); a little lower than Europe's, as wages are.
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
    { id = "education.primary_sa", name = "Primary school", category = "education.primary",
      assets = { "core.region-south-asia/in-primary-school" },
      demand = "primary_pupils", capacity = 400, staff = 18,
      upkeep = 24000, build_cost = 1500000,
      range = 1000,
      shelter = 200,
      effects = { school = 70, quality = 3 } },

    { id = "education.secondary_sa", name = "Secondary school", category = "education.secondary",
      assets = { "core.region-south-asia/in-secondary-school" },
      demand = "secondary_pupils", capacity = 1200, staff = 70,
      upkeep = 90000, build_cost = 6000000,
      range = 2000,
      shelter = 400,
      effects = { school = 70, quality = 3 } },

    { id = "health.centre_sa", name = "Primary health centre", category = "health",
      assets = { "core.region-south-asia/in-health-centre" },
      demand = "residents", capacity = 15000, staff = 25,
      upkeep = 70000, build_cost = 1400000,
      range = 3000, travel = "drive", minutes = 12,
      effects = { healthcare = 65, quality = 2 } },

    { id = "health.hospital_sa", name = "District hospital", category = "hospitals",
      assets = { "core.region-south-asia/in-district-hospital" },
      demand = "residents", capacity = 130000, beds = 400, staff = 900,
      upkeep = 2200000, build_cost = 40000000,
      range = 12000, travel = "drive", minutes = 25,
      effects = { healthcare = 30, quality = 2 },
      vehicles = { count = 5, kind = "ambulance", length = 5.8, speed = 100,
                   service_time = 180, asset = "core.region-south-asia/in-ambulance" } },

    { id = "police.station_sa", name = "Police station", category = "police",
      assets = { "core.region-south-asia/in-police-station" },
      demand = "residents", capacity = 30000, staff = 60,
      upkeep = 90000, build_cost = 1800000,
      range = 2500, travel = "drive",
      effects = { safety = 65, quality = 2 },
      vehicles = { count = 4, kind = "police", length = 4.4, speed = 100,
                   service_time = 90, asset = "core.region-south-asia/in-police-jeep" } },

    { id = "fire.station_sa", name = "Fire station", category = "fire",
      assets = { "core.region-south-asia/in-fire-station" },
      demand = "residents", capacity = 60000, staff = 35,
      upkeep = 70000, build_cost = 2000000,
      range = 3500, travel = "drive",
      effects = { fire = 65, quality = 2 },
      vehicles = { count = 3, kind = "fire", length = 8.0, speed = 80,
                   service_time = 300, asset = "core.region-south-asia/in-fire-engine" } },

    { id = "civic.municipal_office", name = "Municipal office", category = "civic",
      assets = { "core.region-south-asia/in-municipal-office" },
      demand = "residents", capacity = 250000, staff = 100,
      upkeep = 110000, build_cost = 3000000,
      range = 4000, travel = "drive", minutes = 15,
      effects = { healthcare = 10, quality = 3 } },

    { id = "civic.mandi", name = "Grain market", category = "civic",
      assets = { "core.region-south-asia/in-mandi" },
      demand = "residents", capacity = 150000, staff = 25,
      upkeep = 30000, build_cost = 1200000,
      range = 6000, travel = "drive", minutes = 20,
      effects = { quality = 3 } },

    { id = "worship.hindu_temple", name = "Hindu temple", category = "worship",
      assets = { "core.region-south-asia/in-hindu-temple" },
      demand = "residents", capacity = 8000, staff = 6,
      upkeep = 7000, build_cost = 1500000,
      range = 2000, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.stupa", name = "Stupa and vihara", category = "worship",
      assets = { "core.region-south-asia/in-stupa-vihara" },
      demand = "residents", capacity = 5000, staff = 5,
      upkeep = 6000, build_cost = 1300000,
      range = 2000, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.gurdwara", name = "Gurdwara", category = "worship",
      assets = { "core.region-south-asia/in-gurdwara" },
      demand = "residents", capacity = 8000, staff = 8,
      upkeep = 8000, build_cost = 1800000,
      range = 2500, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },
  },
}
'''


# =============================================================================
# Names, kits
# =============================================================================

# culture -> (file, family, given_m, given_f, trade, place, area, order, person patterns, firms).
# Invented pairings of common names, no one in particular; Latin letters.
FIRMS = ["{family} {trade}", "{place} {trade}", "{family} & Sons {trade}", "{family} {place} {trade}", "{place} {family} {trade}"]
GIVEN_FAMILY = ["{given} {family}"]
NAMES = {
    "in": ("india", "India",
           ["Sharma", "Verma", "Iyer", "Nair", "Reddy", "Patel", "Singh", "Gupta", "Das", "Mehta", "Joshi", "Rao", "Kulkarni", "Banerjee", "Menon", "Chopra"],
           ["Arjun", "Rohan", "Vikram", "Aditya", "Kiran", "Rahul", "Sanjay", "Amit", "Ravi", "Nikhil", "Suresh", "Manoj"],
           ["Priya", "Anjali", "Kavya", "Meera", "Sunita", "Neha", "Lakshmi", "Divya", "Pooja", "Asha", "Radha", "Ritu"],
           ["Traders", "Textiles", "Engineering Works", "Foods", "Transport", "Electricals", "Constructions", "Printers", "Pharma", "Sweets"],
           ["Shanti", "Ganga", "Kaveri", "Hari", "Sundar", "Vasant", "Chandni", "Lotus", "Mangal", "Nandan", "Ashoka", "Rajhans"],
           ["Nagar", "Colony", "Bazaar", "Chowk", "Vihar", "Road", "Puram"]),
    "pk": ("pakistan", "Pakistan",
           ["Khan", "Ahmed", "Malik", "Hussain", "Qureshi", "Siddiqui", "Butt", "Chaudhry", "Sheikh", "Raza", "Baig", "Mirza", "Ansari", "Rehman"],
           ["Ali", "Hassan", "Usman", "Bilal", "Imran", "Omar", "Faisal", "Zain", "Hamza", "Saad", "Kamran", "Tariq"],
           ["Ayesha", "Fatima", "Sana", "Hira", "Maryam", "Zainab", "Nadia", "Amna", "Sadia", "Mehwish", "Rabia", "Iqra"],
           ["Traders", "Textiles", "Steel Works", "Foods", "Transport", "Electronics", "Builders", "Printers", "Carpets"],
           ["Gulshan", "Bahar", "Shalimar", "Mehran", "Noor", "Chandni", "Rawal", "Sitara", "Saddar", "Sabzazar", "Model"],
           ["Town", "Colony", "Bazaar", "Chowk", "Mohalla", "Road"]),
    "bd": ("bangladesh", "Bangladesh",
           ["Rahman", "Hossain", "Islam", "Ahmed", "Chowdhury", "Akter", "Uddin", "Mia", "Sarkar", "Das", "Roy", "Khatun"],
           ["Rafiq", "Karim", "Jamal", "Habib", "Shahid", "Masud", "Tanvir", "Nasir", "Arif", "Sabbir", "Rubel", "Anwar"],
           ["Nasrin", "Shirin", "Farida", "Rokeya", "Sultana", "Jahanara", "Taslima", "Mitu", "Sharmin", "Rima", "Shapla", "Parveen"],
           ["Traders", "Jute Mills", "Garments", "Foods", "Transport", "Printers", "Fisheries", "Pharma"],
           ["Padma", "Meghna", "Shapla", "Bakul", "Surma", "Madhumati", "Karnaphuli", "Shonar", "Nilkamal", "Joba"],
           ["Para", "Bazar", "Nagar", "Ghat", "Mor", "Road"]),
    "lk": ("sri-lanka", "Sri Lanka",
           ["Perera", "Silva", "Fernando", "Jayasinghe", "Wickramasinghe", "Gunawardena", "Bandara", "Herath", "Karunaratne", "Weerasinghe", "Ratnayake", "Pathirana", "Mendis", "Selvam"],
           ["Nimal", "Kasun", "Chaminda", "Sunil", "Ruwan", "Dilan", "Thilina", "Lasith", "Mahesh", "Suresh", "Kumar", "Ranjan"],
           ["Nilmini", "Sachini", "Dilani", "Kumari", "Anusha", "Chamari", "Shanika", "Malini", "Priyanka", "Sewwandi", "Harini", "Thushari"],
           ["Traders", "Tea Estates", "Spices", "Garments", "Transport", "Hardware", "Printers", "Bakers"],
           ["Nelum", "Mahaweli", "Ruhunu", "Sapphire", "Rathna", "Palm", "Lanka", "Gal", "Ella", "Kele"],
           ["Mawatha", "Watta", "Junction", "Road", "Pola"]),
    "np": ("nepal", "Nepal",
           ["Sharma", "Thapa", "Gurung", "Rai", "Tamang", "Shrestha", "Karki", "Adhikari", "Basnet", "Poudel", "Magar", "Lama"],
           ["Bikash", "Suman", "Prakash", "Sanjay", "Ramesh", "Dipak", "Kiran", "Anil", "Rajan", "Nabin", "Hari", "Binod"],
           ["Sunita", "Anita", "Sabina", "Puja", "Mina", "Sarita", "Kamala", "Rina", "Sita", "Gita", "Laxmi", "Manju"],
           ["Traders", "Carpets", "Foods", "Trekking", "Transport", "Hardware", "Printers", "Handicrafts"],
           ["Himali", "Shanti", "Basanta", "Kamal", "Mahabir", "Sundar", "Pragati", "Janta", "Deurali", "Naya"],
           ["Tol", "Chowk", "Bazaar", "Marg", "Basti"]),
    "bt": ("bhutan", "Bhutan",
           ["Dorji", "Wangdi", "Tshering", "Namgay", "Penjor", "Gyeltshen", "Dema", "Choki", "Lhendup", "Tobgay", "Rinzin", "Jamtsho"],
           ["Karma", "Sonam", "Pema", "Ugyen", "Kinley", "Jigme", "Tashi", "Sangay", "Dawa", "Kezang", "Thinley", "Tandin"],
           ["Choden", "Dechen", "Yangchen", "Kinzang", "Lhaden", "Pema", "Zangmo", "Tshomo", "Yeshey", "Deki", "Dolma", "Kunzang"],
           ["Traders", "Weavers", "Foods", "Transport", "Hardware", "Printers", "Crafts"],
           ["Druk", "Dechen", "Rigsum", "Tashi", "Chorten", "Kuenga", "Norbu", "Mani", "Lhakhang", "Phuntsho"],
           ["Lam", "Chorten", "Zam", "Throm", "Bazaar"]),
    "mv": ("maldives", "Maldives",
           ["Mohamed", "Ibrahim", "Hassan", "Ali", "Ahmed", "Hussain", "Abdulla", "Rasheed", "Waheed", "Shareef", "Naseem", "Latheef"],
           ["Ahmed", "Ali", "Hussain", "Ibrahim", "Mohamed", "Hassan", "Adam", "Yoosuf", "Ismail", "Shiyam", "Naufal", "Ziyad"],
           ["Aishath", "Fathimath", "Mariyam", "Hawwa", "Zeenath", "Khadheeja", "Aminath", "Shaufa", "Nazima", "Shaheema", "Rasheeda", "Naseema"],
           ["Traders", "Fisheries", "Resorts", "Marine", "Boatyard", "Foods", "Transport"],
           ["Hulhu", "Kuda", "Maa", "Fenfushi", "Thundi", "Gaadhoo", "Medhu", "Kandu", "Raa", "Noo"],
           ["Magu", "Higun", "Goalhi", "Ufaa", "Finolhu"]),
}


def names_toml(culture):
    file, name, family, given_m, given_f, trade, place, area = NAMES[culture]
    def arr(key, values):
        out = [f"{key} = ["]
        for i in range(0, len(values), 8):
            out.append("  " + ", ".join(quote(v) for v in values[i:i + 8]) + ",")
        out.append("]")
        return "\n".join(out)
    return "\n".join([
        f"# {name} names (wave 15, #971), in Latin letters. Firms are a family or place name with a trade; districts are named",
        "# for a place and a kind of area. Invented pairings of common names, no one in particular.",
        f"# Generated by {SCRIPT}.",
        f'culture = "{culture}"',
        "",
        "# Resident names (issue #758): given and family names are drawn apart, so a household shares its family name.",
        'person_order = ["{given} {family}"]',
        "spouses_keep_names = false",
        "",
        "[patterns]",
        'person = ["{given_m} {family}", "{given_f} {family}", "{given_m} {family}", "{given_f} {family}"]',
        "firm = [" + ", ".join(quote(f) for f in FIRMS) + "]",
        'district = ["{place} {area}", "{place} {area}", "New {place} {area}", "{area} {place}", "{place} Road"]',
        "",
        "[parts]",
        arr("family", family),
        arr("given_m", given_m),
        arr("given_f", given_f),
        arr("trade", trade),
        arr("place", place),
        arr("area", area),
        "",
    ])


# iso -> (kit id, name, culture, currency code, symbol, price_scale: this many local units to the euro the game's prices are in)
KITS = [
    ("in", "India", "IN", "INR", "Rs", 95.0),
    ("pk", "Pakistan", "PK", "PKR", "Rs", 320.0),
    ("bd", "Bangladesh", "BD", "BDT", "Tk", 130.0),
    ("lk", "Sri Lanka", "LK", "LKR", "Rs", 340.0),
    ("np", "Nepal", "NP", "NPR", "Rs", 150.0),
    ("bt", "Bhutan", "BT", "BTN", "Nu", 95.0),
    ("mv", "Maldives", "MV", "MVR", "Rf", 17.0),
]
KIT_MODELS = {"lamp": f"{PACK_ID}/in-street-lamp", "distribution_pole": f"{PACK_ID}/in-transformer-pole"}


def kit_toml(kid, name, iso, code, symbol, scale):
    lines = [
        f"# {name} as a region kit (wave 15, #971; docs/MODDING.md \"Region kits\"): metric units, the left-hand traffic of the region,",
        "# South Asian buildings and street furniture, and the names of the country.",
        f"# Generated by {SCRIPT}.",
        f'id = "{kid}"',
        f'name = "{name}"',
        *calendar_lines(kid),
        f'countries = ["{iso}"]',
        'region = "south-asia"',
        'units = "metric"',
        f'culture = "{kid}"',
        'buildings = "SouthAsia"',
        'traffic = "left"',
        f'packages = ["{PACK_ID}", "core.names"]',
        "",
        "[currency]",
        f'code = "{code}"',
        f'symbol = "{symbol}"',
        'format = "{symbol} {amount}"',
        f"price_scale = {scale}",
        "",
        "[models]",
    ] + [f'{k} = "{v}"' for k, v in KIT_MODELS.items()] + [""]
    return "\n".join(lines)


def region_kit_toml():
    """The region's own kit, which maps with no country of their own (an invented map in the region) take."""
    return "\n".join([
        "# South Asia as a region kit (wave 15, #971): the kit a map in the region takes when no country has its own.",
        f"# Generated by {SCRIPT}.",
        'id = "south-asia"',
        'name = "South Asia"',
        *calendar_lines("south-asia"),
        'region = "south-asia"',
        f'picture = "{PACK_ID}/in-courtyard-house"',
        'units = "metric"',
        'buildings = "SouthAsia"',
        'traffic = "left"',
        f'packages = ["{PACK_ID}", "core.names"]',
        "",
        "[models]",
    ] + [f'{k} = "{v}"' for k, v in KIT_MODELS.items()] + [""])


# =============================================================================
# Writing the pack
# =============================================================================

def manifest():
    return f"""# South Asia: the buildings, street furniture, rolling stock, service types, names and region kits of India and its neighbours (wave 15, #971).
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = "Region: South Asia"
description = "Generic models inspired by the cities and villages of India, Pakistan, Bangladesh, Sri Lanka, Nepal, Bhutan and the Maldives: homes from village houses to towers, bazaars and offices, schools, hospitals and temples, street furniture, and rolling stock from broad-gauge expresses to rickshaws, with the region's own service types, names and kits."
author = "OpenSquare"
version = "{VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets", "lua"]
category = ["buildings", "props", "vehicles"]
services = ["services/south-asia.lua"]
"""


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def building_toml(a, lo, hi):
    text = ec.asset_toml(a, lo, hi, SCRIPT, regions=[REGION])
    lines = text.split("\n")
    at = next(i for i, line in enumerate(lines) if line.startswith("storeys = "))
    lines.insert(at + 1, f'available = "{a["available"]}"')
    out = "\n".join(lines)
    if a["transport"]:
        out += "\n[transport]\n" + "".join(f"{k} = {v}\n" for k, v in a["transport"].items())
    return out


def vehicle_toml(v, lo, hi, parts, sections):
    text = cv.vehicle_toml(v, lo, hi, parts, sections)
    lines = text.split("\n")
    at = next(i for i, line in enumerate(lines) if line.startswith("storeys = "))
    lines[at + 1:at + 1] = region_lines([REGION])
    return "\n".join(lines)


def rel(path):
    try:
        return os.path.relpath(path, REPO)
    except ValueError:      # another drive
        return path


def write_pack(out, listing):
    vehicles = [v for v in cv.VEHICLES if v["country"] == REGION]
    ids = [b["id"] for b in BUILDINGS]
    wanted = set(ids) | {v["id"] for v in vehicles}
    if len(wanted) != len(ids) + len(vehicles):
        sys.exit(f"{PACK_ID}: duplicate asset ids")
    for v in vehicles:
        f = cv.figures(v)
        if f["middle"] and f["middle"] not in wanted:
            sys.exit(f"{v['id']}: middle car {f['middle']} is not in the pack")
        for formation_car in f["formation"]:
            if formation_car not in wanted:
                sys.exit(f"{v['id']}: formation car {formation_car} is not in the pack")
        if f["mode"] == "rail" and {f["primary"], f["secondary"]} & {"overhead_wire", "third_rail"} and not f["power"]:
            sys.exit(f"{v['id']}: an electric rail vehicle needs its power systems")
    never_grows()
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    write_text(os.path.join(out, "manifest.toml"), manifest())
    write_text(os.path.join(out, "services", "south-asia.lua"), SERVICES_LUA)
    for culture in NAMES:
        write_text(os.path.join(out, "names", NAMES[culture][0] + ".toml"), names_toml(culture))
    write_text(os.path.join(out, "regions", "south-asia.toml"), region_kit_toml())
    for kit in KITS:
        write_text(os.path.join(out, "regions", kit[0] + ".toml"), kit_toml(*kit))
    for b in BUILDINGS:
        m = Mesh()
        b["build"](m)
        if b["recentre"]:
            ec.recentre(m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, b["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), b["id"])
        write_text(os.path.join(folder, "asset.toml"), building_toml(b, lo, hi))
        if listing:
            print(f"{b['id']:26} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):6.2f} m  {m.triangles():6d} tris")
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        check_doors(v["id"], m)
        check_loading_gauge(v, m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        write_text(os.path.join(folder, "asset.toml"), vehicle_toml(v, lo, hi, moving_parts(m), sections_toml(m)))
        if listing:
            print(f"{v['id']:26} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    write_metas(out)
    print(f"{len(BUILDINGS)} buildings and props and {len(vehicles)} vehicles written to {rel(out)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=PACKAGES_DIR, help="folder the package goes in")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    write_pack(os.path.join(args.out, PACK_ID), args.list)


if __name__ == "__main__":
    main()
