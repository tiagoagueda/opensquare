#!/usr/bin/env python3
"""Generates the region pack for Sub-Saharan Africa, core.region-africa (wave 15, #973, #779).

    python3 Tools/assets/region_africa.py [--out FOLDER] [--list]

About a hundred generic models drawn after the designs of the region, every one
with `regions = ["africa"]` so that it shows only where the region is active
(#962): rail stock for the Cape (1067 mm), East African metre (1000 mm) and
standard (1435 mm) gauges, trams and light rail, buses and minibus taxis, cars,
bakkies, motorbike taxis and three-wheelers, lorries and service vehicles,
buildings at every density from the rondavel homestead to the 100 m tower, the
services, farms and street furniture of the region's towns, the baobab and the
umbrella thorn. Beside the models the pack holds the region kits
(regions/<country>.toml), name lists (names/*.toml) and the service types
(services/africa.lua) of the region.

Every model is an original, generic design after the manner of the region: no
operator's livery, name or logo (TRADEMARKS.md). Rolling stock is drawn from
country_vehicles.py's bodies, buildings and furniture from lowpoly.py's solids,
true 1:1 metric scale, the street side facing +Z, the same bytes on every run.
The game mirrors glTF X; the models that are not symmetric are drawn mirrored.
Original work, MIT like the rest of the repository.
"""

import argparse
import math
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, num, quote, write_metas  # noqa: E402
import asset_dates  # noqa: E402
from region_calendars import calendar_lines  # noqa: E402
import europe_city  # noqa: E402
import europe_vehicles as ev  # noqa: E402
import europe_workplaces as ew  # noqa: E402
import country_vehicles as cv  # noqa: E402

PACK_ID = "core.region-africa"
PACK_VERSION = "1.0.0"
REGION = "africa"
SCRIPT = "Tools/assets/region_africa.py"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")
AF = "africa"  # the key of the pack's rolling stock in country_vehicles.VEHICLES

MATERIALS.update({
    # Paints and liveries: general colours of the region's vehicles, nobody's scheme.
    "af_ochre": (0.80, 0.58, 0.22, 0.2, 0.5),
    "af_rust": (0.55, 0.26, 0.15, 0.4, 0.7),
    "af_sky": (0.35, 0.62, 0.80, 0.3, 0.45),
    "af_green": (0.12, 0.50, 0.25, 0.3, 0.45),
    "af_purple": (0.42, 0.20, 0.52, 0.3, 0.45),
    "af_maroon": (0.45, 0.10, 0.12, 0.3, 0.45),
    "af_cream": (0.90, 0.85, 0.70, 0.2, 0.5),
    # Walls, roofs and ground: laterite, mud brick, face brick, coral stone, thatch, sheet metal.
    "laterite": (0.62, 0.32, 0.19, 0.0, 0.95),
    "mud_brick": (0.58, 0.41, 0.28, 0.0, 0.95),
    "mud_pale": (0.72, 0.60, 0.44, 0.0, 0.95),
    "face_brick": (0.58, 0.29, 0.21, 0.0, 0.9),
    "coral_stone": (0.89, 0.86, 0.78, 0.0, 0.9),
    "thatch": (0.66, 0.54, 0.30, 0.0, 1.0),
    "thatch_dark": (0.45, 0.35, 0.20, 0.0, 1.0),
    "sheet_rust": (0.52, 0.27, 0.17, 0.5, 0.7),
    "sheet_blue": (0.24, 0.42, 0.52, 0.5, 0.6),
    "sheet_green": (0.22, 0.45, 0.32, 0.5, 0.6),
    "sheet_grey": (0.56, 0.58, 0.60, 0.6, 0.55),
    "af_paint_blue": (0.18, 0.34, 0.62, 0.2, 0.5),
    "af_paint_yellow": (0.94, 0.78, 0.15, 0.2, 0.5),
    "af_paint_pink": (0.86, 0.52, 0.55, 0.0, 0.9),
    "af_paint_turquoise": (0.25, 0.68, 0.66, 0.0, 0.9),
    "af_paint_lime": (0.62, 0.74, 0.30, 0.0, 0.9),
    "red_earth": (0.52, 0.28, 0.17, 0.0, 1.0),
    "baobab_bark": (0.52, 0.45, 0.38, 0.0, 0.95),
    "acacia_leaf": (0.40, 0.52, 0.24, 0.0, 0.9),
    "water_tank": (0.12, 0.12, 0.13, 0.2, 0.5),
    "maize": (0.78, 0.68, 0.30, 0.0, 1.0),
})

ASSETS = []   # buildings, props and trees: dicts as europe_workplaces' work() makes them
DATES = {}    # id -> (available, discontinued)
COUNTRIES_OF = {}  # id -> ISO countries the model is truly national to (optional)
TOWERS = set()     # the high-rise models (#962): they grow in residential_tower and business_district, and are fit-checked there


def work(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=None, available="1960",
         discontinued=None, countries=None, tower=False, basement_levels=1, depth_m=None, icon=None, footing=None):
    """Registers a building, prop or tree builder; `footing` (w, d) is the footprint of a prop's underground part."""
    def wrap(fn):
        ASSETS.append(dict(id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
                           households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
                           depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5,
                           footing=footing, centred=footing is not None, icon=icon, build=fn))
        DATES[id] = (available, discontinued)
        if countries:
            COUNTRIES_OF[id] = list(countries)
        if tower:
            TOWERS.add(id)
        return fn
    return wrap


# =============================================================================
# Writing the pack
# =============================================================================

def centre(m):
    return ew.centre(m)


def manifest():
    return f"""# The region pack for Sub-Saharan Africa: rail stock for the Cape, metre and standard gauges, trams, buses and
# minibus taxis, cars, bakkies, motorbike taxis, lorries, service vehicles, buildings from the rondavel homestead to
# the glass tower, services, farms, street furniture and savanna trees; with the region's kits, names and services.
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = "Region: Africa"
description = "Generic models after the designs of Sub-Saharan Africa: Cape, metre and standard gauge trains, minibus taxis and matatus, bakkies and boda-bodas, compound housing, malls, towers, schools, clinics, markets, farms, baobabs and umbrella thorns, with region kits, names and services."
author = "OpenSquare"
version = "{PACK_VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets", "lua"]
category = "buildings"
# The services (schools, clinics, a hospital, police, fire, worship and the town hall) are written by hand: services/africa.lua.
services = ["services/africa.lua"]
"""


# =============================================================================
# Rail: the Cape gauge (1067 mm, 3 kV DC and 25 kV), the East African metre gauge and the new standard gauge lines
# =============================================================================

CAPE, METRE, STD = cv.CAPE, cv.METRE, cv.STANDARD
D3, A25, D750 = cv.DC3, cv.AC25, cv.DC750
COUPLER = cv.COUPLER
cv.ISO[AF] = ""   # a region pack names no country: its stock is held to the 25 t default axle load

BOX = cv.BOXES

# --- Long-distance and regional trains ----------------------------------------
cv.hauled(AF, "af-cape-electric-loco", "Cape-gauge electric locomotive, 3 kV DC",
          "A six-axle 3 kV DC electric locomotive for long-distance trains and freight on 1067 mm main lines, after the electrics of southern Africa.",
          "af-cape-coach", "Long-distance coach, Cape gauge", "A 22 m long-distance coach on 1067 mm gauge with compartments and a dining area, for the trains between the coast and the inland cities.",
          cars=9, speed=110, gauge=CAPE, power=[D3], loco_liv=dict(body="af_maroon", band="af_cream", front="af_cream"),
          coach_liv=dict(body="af_cream", band="af_maroon", roof="paint_grey"), L_loco=18.4, W=2.95, H=4.1, L_coach=22.0, coach_H=3.95,
          coach_seats=64, kw=3000, loco_mass=118.0, loco_axles=6, per_km=18.0, loco_speed=120, loco_dates=("1958", None), coach_dates=("1950", None))

cv.hauled(AF, "af-sgr-diesel-loco", "Standard-gauge diesel locomotive",
          "A four-axle 2 800 kW diesel-electric locomotive for passenger and freight trains on the new standard-gauge main lines of East Africa, 120 km/h.",
          "af-sgr-coach", "Standard-gauge intercity coach", "A 24 m air-conditioned coach for the standard-gauge intercity trains between the coast and the capital, seats in rows, 120 km/h.",
          cars=10, speed=120, gauge=STD, power=[], electric=False, loco_liv=dict(body="af_green", band="af_cream", front="af_cream"),
          coach_liv=dict(body="paint_white", band="af_green", roof="paint_grey"), L_loco=20.5, W=3.1, H=4.2, L_coach=24.0, coach_H=4.0,
          coach_W=3.1, coach_seats=72, kw=2800, loco_mass=90.0, loco_axles=4, per_km=4.5, loco_dates=("2015", None), coach_dates=("2015", None))

cv.emu(AF, "af-sgr-intercity-emu", "Intercity electric unit, standard gauge",
       "A four-car 25 kV electric unit for the standard-gauge intercity lines of East Africa, with a raked nose and seats in rows, 160 km/h.",
       cars=4, speed=160, gauge=STD, power=[A25], liv=dict(body="paint_white", band="af_ochre", front="af_ochre"), L=24.0, W=3.1, H=4.1,
       kind="intercity", seats=76, standing=20, doors=2, ends=("slope", "slope"), nose=2.0, empty=48.0, gross=60.0, available="2021")

cv.emu(AF, "af-airport-express-emu", "Airport express unit, standard gauge",
       "A four-car 25 kV unit for the fast standard-gauge line between a city centre and its airport, with luggage racks and a stainless body, 160 km/h.",
       cars=4, speed=160, gauge=STD, power=[A25], liv=dict(body="livery_stainless", band="paint_navy", front="paint_navy"), L=23.6, W=2.95, H=4.0,
       kind="intercity", seats=60, standing=40, doors=2, ends=("slope", "slope"), nose=2.2, empty=46.0, gross=58.0, available="2010")

# --- Commuter trains ------------------------------------------------------------
cv.emu(AF, "af-metrorail-emu", "Suburban electric unit, Cape gauge",
       "A three-car 3 kV DC suburban unit with wide doors and a stainless body for the commuter lines of the big southern cities, on 1067 mm gauge.",
       cars=3, speed=90, gauge=CAPE, power=[D3], liv=dict(body="livery_stainless", band="af_maroon", front="af_maroon"), L=20.0, W=2.95, H=3.9,
       kind="commuter", seats=84, standing=140, doors=3, door_w=1.5, empty=40.0, gross=58.0, available="1980")

cv.emu(AF, "af-suburban-dmu-metre", "Suburban diesel railcar, metre gauge",
       "A two-car diesel railcar for the commuter lines round Nairobi and Dar es Salaam, on metre gauge, with hinged-leaf doors and bench seats.",
       cars=2, speed=100, gauge=METRE, power=[], liv=dict(body="af_sky", band="paint_white", front="paint_white"), L=19.0, W=2.75, H=3.8,
       kind="commuter", seats=70, standing=90, doors=2, diesel=True, empty=34.0, gross=46.0, available="1990")

cv.emu(AF, "af-regional-dmu-cape", "Regional diesel railcar, Cape gauge",
       "A two-car diesel railcar for the branch lines of the 1067 mm network, 110 km/h.",
       cars=2, speed=110, gauge=CAPE, power=[], liv=dict(body="paint_white", band="af_green", front="af_ochre"), L=22.0, W=2.95, H=3.9,
       kind="commuter", seats=80, standing=40, doors=2, diesel=True, empty=40.0, gross=52.0, available="1998")

# --- Freight locomotives and wagons --------------------------------------------
cv.freight_loco(AF, "af-freight-electric-3kv", "Freight electric locomotive, 3 kV DC",
                "A six-axle 3 kV DC locomotive for mixed freight on the electrified 1067 mm lines, run in twos and threes on the steep sections.",
                cv.box_loco(18.4, 2.95, 4.1, dict(body="af_ochre", band="paint_black", front="af_maroon"), CAPE, COUPLER, trucks=(3, 3), r=0.52),
                speed=100, gauge=CAPE, power=[D3], kw=3000, mass=118.0, axles=6, per_km=24.0, train=(40, "af-hopper-wagon"), available="1962", price=3_800_000)
cv.freight_loco(AF, "af-freight-diesel-cape", "Freight diesel locomotive, Cape gauge",
                "A six-axle diesel-electric locomotive of 2 700 kW for the unelectrified 1067 mm lines.",
                cv.box_loco(19.5, 2.95, 4.1, dict(body="af_green", band="af_ochre", front="af_ochre"), CAPE, COUPLER, trucks=(3, 3), electric=False, r=0.52),
                speed=100, gauge=CAPE, power=[], electric=False, kw=2700, mass=126.0, axles=6, per_km=6.5, train=(35, "af-container-flat"),
                available="1985", price=3_500_000)
cv.freight_loco(AF, "af-freight-diesel-metre", "Freight diesel locomotive, metre gauge",
                "A six-axle diesel-electric locomotive of 1 700 kW for the metre-gauge lines of East Africa.",
                cv.box_loco(16.5, 2.7, 3.9, dict(body="af_rust", band="af_cream", front="af_cream"), METRE, COUPLER, trucks=(3, 3), electric=False, r=0.46),
                speed=80, gauge=METRE, power=[], electric=False, kw=1700, mass=108.0, axles=6, per_km=4.8, train=(25, "af-container-flat-metre"),
                available="1983", price=2_600_000)
cv.freight_loco(AF, "af-heavy-haul-electric", "Heavy-haul electric locomotive, 25 kV",
                "A six-axle 25 kV locomotive of 5 000 kW for the ore and coal lines that run trains of a hundred wagons to the coast on 1067 mm gauge.",
                cv.box_loco(21.0, 2.95, 4.2, dict(body="af_rust", band="paint_black", front="af_cream"), CAPE, COUPLER, trucks=(3, 3), r=0.52),
                speed=90, gauge=CAPE, power=[A25], kw=5000, mass=144.0, axles=6, per_km=34.0, train=(99, "af-ore-wagon"), available="1976", price=5_200_000)
cv.freight_loco(AF, "af-shunter", "Diesel shunter, Cape gauge",
                "A four-axle diesel-electric shunter of 700 kW for yards, ports and mine sidings on 1067 mm gauge.",
                cv.shunter(12.2, 2.9, 4.0, dict(body="af_ochre", front="paint_black", band="paint_black"), CAPE, COUPLER, cab="end", trucks=(2, 2), r=0.48),
                speed=60, gauge=CAPE, power=[], electric=False, kw=700, mass=66.0, axles=4, per_km=2.8, available="1965", acc=0.3, price=1_500_000, max_units=2, turn=60.0)

cv.wagon(AF, "af-covered-wagon", "Covered goods wagon, Cape gauge", "A four-axle covered wagon with a sliding door each side, for sacks, pallets and general goods on 1067 mm gauge.",
         cv.covered_wagon(13.0, 2.9, 1.1, 4.2, CAPE, COUPLER, dict(body="af_rust", roof="paint_grey", door="af_rust"), door=2.6, r=0.43, spacing=1.8, inset=2.4),
         speed=90, gauge=CAPE, tare=17.0, payload=43.0, kind="general", m3=85.0, loading=45, available="1960", units=40, price=90_000, turn=60.0)
cv.wagon(AF, "af-tank-wagon", "Tank wagon, Cape gauge", "A four-axle 60 cubic metre tank wagon for fuels and chemicals on 1067 mm gauge.",
         cv.tank_wagon(13.2, 2.9, 0.95, 1.3, CAPE, COUPLER, dict(body="paint_grey", dome="paint_black"), inset=2.2, r=0.43, spacing=1.8),
         speed=90, gauge=CAPE, tare=18.0, payload=50.0, kind="liquid", m3=60.0, loading=60, available="1960", units=40, price=100_000, turn=60.0)
cv.wagon(AF, "af-hopper-wagon", "Open hopper wagon, Cape gauge", "A four-axle open hopper wagon for coal, grain and chemicals on 1067 mm gauge, emptied through doors underneath.",
         cv.hopper_wagon(12.0, 2.95, 1.1, 3.6, CAPE, COUPLER, dict(body="paint_black", rim="paint_grey"), chutes=2, r=0.43, spacing=1.8, inset=2.2),
         speed=80, gauge=CAPE, tare=20.0, payload=60.0, kind="bulk", m3=70.0, loading=20, available="1960", units=60, price=90_000, turn=60.0)
cv.wagon(AF, "af-ore-wagon", "Heavy-haul ore wagon", "A four-axle iron-ore and manganese wagon for the heavy-haul lines to the coast, 24 t an axle, on 1067 mm gauge.",
         cv.hopper_wagon(11.0, 3.0, 1.0, 3.1, CAPE, COUPLER, dict(body="af_rust", rim="paint_black"), chutes=3, r=0.43, spacing=1.8, inset=2.0),
         speed=80, gauge=CAPE, tare=20.0, payload=76.0, kind="bulk", m3=45.0, loading=10, available="1976", units=200, price=110_000, turn=60.0)
cv.wagon(AF, "af-container-flat", "Container flat wagon, Cape gauge", "A four-axle flat wagon for one 40 ft container on 1067 mm gauge.",
         cv.flat_wagon(14.2, 2.8, 1.1, CAPE, COUPLER, [(12.19, 2.59, BOX[0])], r=0.43, inset=2.0, spacing=1.8),
         speed=100, gauge=CAPE, tare=15.0, payload=30.0, kind="container", m3=67.0, loading=15, available="1975", units=40, price=70_000, turn=60.0)
cv.wagon(AF, "af-open-wagon", "High-sided open wagon, Cape gauge", "A four-axle open wagon with high sides and drop doors, for coal, scrap and aggregates on 1067 mm gauge.",
         cv.open_wagon(12.0, 2.9, 1.1, 2.8, CAPE, COUPLER, dict(body="af_rust", floor="paint_black"), stakes=7, r=0.43, spacing=1.8, inset=2.2),
         speed=80, gauge=CAPE, tare=18.0, payload=52.0, kind="general", m3=65.0, loading=40, available="1960", units=40, price=80_000, turn=60.0)
cv.wagon(AF, "af-container-flat-metre", "Container flat wagon, metre gauge", "A four-axle flat wagon for two 20 ft containers on metre gauge, the box of the Kenyan and Tanzanian lines.",
         cv.flat_wagon(13.4, 2.6, 1.0, METRE, COUPLER, [(6.06, 2.44, BOX[1]), (6.06, 2.44, BOX[5])], r=0.4, inset=1.9, spacing=1.7),
         speed=80, gauge=METRE, tare=13.0, payload=36.0, kind="container", m3=66.0, loading=15, available="1975", units=30, price=60_000, turn=60.0)
cv.wagon(AF, "af-container-flat-sgr", "Container flat wagon, standard gauge", "A four-axle 60 ft flat wagon for a 40 ft and a 20 ft container on the new standard-gauge freight lines, 100 km/h.",
         cv.flat_wagon(19.74, 2.8, 1.17, STD, COUPLER, [(12.19, 2.59, BOX[4]), (6.06, 2.59, BOX[2])], r=0.46, inset=2.7, spacing=1.8),
         speed=100, gauge=STD, tare=20.0, payload=70.0, kind="container", m3=101.0, loading=20, available="2016", units=40, price=110_000)

# Live animals (#1365). The Cape-gauge wagon is after South Africa's livestock wagon GZ-10, built 1971 to 1974 and still in
# Namibia afterwards (rrpicturearchives.net, picture 624978): 13.07 m over couplers, 9.29 m between bogie centres, 2.53 m wide,
# 3.56 m high, a door of 1.45 m, 28 m2 of floor, 61 m3, 20.2 t empty. Its rated load is 29 t, but 17 cattle of 0.6 t fill the
# floor. The metre-gauge one is after the wagons with which Kenya's railway took up cattle again (announced May 2021: up to 30
# cows a wagon, kenyans.co.ke; two compartments and a grooved floor, krc.co.ke, June 2023); its sizes, its mass and the
# 0.35 t of the region's smaller cattle are estimates, as are the speeds and prices of both.
cv.wagon(AF, "af-livestock-wagon", "Livestock wagon, Cape gauge", "A four-axle wagon with slatted sides and a door each side for 17 cattle, 10 tonnes, on 1067 mm gauge.",
         cv.livestock_wagon(13.07, 2.52, 1.05, 3.56, CAPE, COUPLER, dict(body="timber", frame="paint_black", door="af_rust", roof="paint_grey"), pens=4, door=1.45, end=0.65,
                            r=0.43, inset=1.89),
         speed=90, gauge=CAPE, tare=20.2, payload=10.2, kind="livestock", m3=61.0, loading=30, available="1971", units=40, price=95_000, turn=60.0)
cv.wagon(AF, "af-livestock-wagon-metre", "Livestock wagon, metre gauge",
         "A four-axle wagon with slatted sides and two compartments for up to 30 of the region's smaller cattle, 10 tonnes, on metre gauge.",
         cv.livestock_wagon(13.4, 2.6, 1.0, 3.5, METRE, COUPLER, dict(body="af_green", frame="paint_grey", roof="af_cream"), pens=2, door=1.8, end=0.65,
                            r=0.4, inset=1.9, spacing=1.7),
         speed=80, gauge=METRE, tare=15.0, payload=10.5, kind="livestock", m3=65.0, loading=30, available="2021", units=30, price=90_000, turn=60.0)

# =============================================================================
# Trams and light rail
# =============================================================================

cv.tram(AF, "af-low-floor-tram", "Low-floor tram, standard gauge",
        "A 32.5 m five-section low-floor tram for the new street lines of the big East African cities, 750 V DC, standard gauge.",
        sections=[7.5, 5.0, 7.5, 5.0, 7.5], speed=70, gauge=STD, liv=dict(body="paint_white", lower="af_green", front="af_green"),
        seats=68, standing=190, available="2015")
cv.tram(AF, "af-classic-tram", "Classic tram, Cape gauge",
        "A 9.5 m two-axle wooden-bodied tramcar of the 1930s on 1067 mm track, with a trolley pole and open end platforms, as ran in the old mining cities until the 1960s.",
        sections=[9.5], speed=45, gauge=CAPE, power=("600V DC",), liv=dict(body="af_cream", lower="af_maroon", front="af_maroon"),
        seats=34, standing=30, doors_per_section=2, available="1906", discontinued="1962", turn=15.0)
cv.metro(AF, "af-light-rail", "Light rail vehicle, standard gauge",
         "A 22 m three-door light rail vehicle running in sets of two or three under 750 V wire, after the elevated and street lines of the West and East African capitals.",
         cars=3, speed=80, gauge=STD, power=[D750], third_rail=False, kind="light_rail", L=22.0, W=2.65, H=3.7, doors=3,
         liv=dict(body="paint_white", band="af_sky", front="af_sky"), seats=52, standing=140, empty=36.0, gross=50.0, axles=4, turn=25.0, grade=6.0,
         price=3_000_000, available="2012")

# =============================================================================
# Buses
# =============================================================================

cv.both_sides(AF, "af-city-bus", "City bus", "A 12 m diesel city bus with three doors and a high floor over the rear axle, after the buses of the big cities.",
              liv=dict(body="af_sky", lower="paint_white"), L=12.0, available="1985")
cv.both_sides(AF, "af-brt-articulated", "Articulated BRT bus", "An 18 m articulated bus for the bus lanes of Lagos and Dar es Salaam, with four wide doors for the raised stations.",
              liv=dict(body="af_green", lower="paint_white"), L=18.0, articulated=True, available="2008")


def minibus(m, side=-1, L=5.4, W=1.95, H=2.35, body="paint_white", band="af_sky", windows=4):
    """A 15-seat minibus taxi: a tall box body, one sliding door on the kerb side, a coloured band along the sills."""
    hl = L / 2
    m.taper(body, W, W - 0.1, 0.35, H, -hl, hl - 1.2, -hl + 0.03, hl - 1.5)
    m.taper(body, W, W - 0.08, 0.35, 1.2, hl - 1.2, hl, hl - 1.2, hl - 0.1)
    m.taper("glass", W - 0.1, W - 0.2, 1.2, H - 0.2, hl - 1.2, hl - 0.65, hl - 1.5, hl - 1.38)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.01)
        m.box(band, x - 0.012, x + 0.012, 0.55, 0.9, -hl + 0.2, hl - 0.2)
        step = (L - 2.6) / windows
        for i in range(windows):
            z0 = -hl + 0.3 + i * step
            if sx == side and abs((z0 + step / 2) - 0.3) < 1.3:
                continue
            m.box("glass", x - 0.012, x + 0.012, 1.25, 1.95, z0, z0 + step - 0.12)
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.5, 0.75, hl - 0.03, hl + 0.04)
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.65 - 0.14, sx * 0.65 + 0.14, 0.6, 0.72, hl - 0.03, hl + 0.03)
        m.box("red_paint", sx * 0.7 - 0.1, sx * 0.7 + 0.1, 0.7, 0.9, -hl - 0.02, -hl + 0.02)
    ev.door(m, side * (W / 2 - 0.006), 0.3, 1.1, 0.4, 1.8)
    ev.wheels(m, W, (-hl + 0.95, hl - 1.0), 0.36, 0.22)


def matatu(m, side=-1):
    """A 33-seat midibus painted all over, with a roof rack, a long window band and a sign board over the windscreen."""
    L, W, H = 8.2, 2.3, 3.05
    cv.bus(m, L, dict(body="af_purple", lower="af_paint_yellow"), side=side, W=W, H=H, n_doors=2)
    m.box("af_paint_yellow", -0.9, 0.9, H, H + 0.14, L / 2 - 1.1, L / 2 - 0.8)


def coach(m, side=-1):
    """A 13 m intercity coach: high floor over luggage holds, a long window band, three axles."""
    L, W, H = 13.0, 2.55, 3.6
    hl = L / 2
    m.taper("paint_white", W, W - 0.05, 0.5, H, -hl, hl, -hl + 0.06, hl - 0.06)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.01)
        m.box("af_green", x - 0.012, x + 0.012, 0.55, 1.2, -hl + 0.2, hl - 0.2)
        m.box("glass", x - 0.012, x + 0.012, 1.55, 2.95, -hl + 0.6, hl - 2.6)
        for z in (-3.5, -0.6, 2.4):
            m.box("paint_black", x - 0.012, x + 0.012, 0.65, 1.15, z - 0.8, z + 0.8)   # luggage hold hatches
    m.box("glass", -W / 2 + 0.12, W / 2 - 0.12, 1.2, H - 0.45, hl - 0.04, hl + 0.02)
    m.box("paint_black", -1.0, 1.0, H - 0.35, H - 0.12, hl - 0.04, hl + 0.03)
    for sx in (-1, 1):
        m.box("trim_white", sx * 0.85 - 0.12, sx * 0.85 + 0.12, 0.7, 0.85, hl - 0.02, hl + 0.02)
        m.box("red_paint", sx * 0.9 - 0.1, sx * 0.9 + 0.1, 0.8, 1.0, -hl - 0.02, -hl + 0.02)
    ev.door(m, side * (W / 2 - 0.006), hl - 1.5, 1.0, 0.55, 2.7)
    ev.wheels(m, W - 0.04, (hl - 2.8, -hl + 2.0, -hl + 3.5), 0.52, 0.3)


# =============================================================================
# Road vehicles
# =============================================================================

def road(vid, name, desc, build, like, role, speed, **over):
    """A road vehicle with the figures of a generic one (europe_vehicles' tables, `like`), over which `over` is laid."""
    (seats, standing, wheelchair, crew, cargo_m3, cargo_kind, doors, boarding, step_free, loading, units) = ev.CAPACITY[like]
    (acc, brake, emergency, power, empty, gross, axles, turn, grade) = ev.PERFORMANCE[like]
    (primary, p_km, p_range, secondary, s_km, s_range, powertrain, co2, nox, pm, noise) = ev.ENERGY[like]
    (price, life_y, life_km, depreciation, residual, maint_km, maint_y, growth, mdbf, age_share) = ev.COSTS[like]
    fig = dict(mode="road", gauge=0, seats=seats, standing=standing, wheelchair=wheelchair, crew=crew, doors=doors, boarding=float(boarding),
               step_free=step_free, max_units=units, acc=acc, brake=brake, emergency=emergency, power_kw=power, empty=empty, gross=gross,
               axles=axles, turn=turn, grade=grade, primary=primary, per_km=p_km, range_km=p_range, secondary=secondary, s_km=s_km,
               s_range=s_range, powertrain=powertrain, co2=co2, nox=nox, pm=pm, noise=noise, price=price, life_y=life_y, life_km=life_km,
               residual=residual, maint_km=maint_km, maint_y=maint_y, growth=growth, mdbf=mdbf, age_share=age_share,
               cargo_m3=cargo_m3, cargo_kind=cargo_kind, loading=float(loading))
    fig.update(over)
    cv.add(AF, vid, name, desc, role, speed, build, **fig)


PETROL = dict(primary="petrol", secondary=None, s_km=0, s_range=0, powertrain="single")
DIESEL = dict(primary="diesel", secondary=None, s_km=0, s_range=0, powertrain="single")


def wheels4(m, W, L, r=0.31, tyre=0.21, front=0.85, rear=0.85):
    ev.wheels(m, W, (-L / 2 + rear, L / 2 - front), r, tyre)


def hatch(m, L, W, H, paint):
    ev.car(m, L, W, H, paint, "hatch")


def saloon(m, L, W, H, paint):
    ev.car(m, L, W, H, paint, "saloon")


def suv(m, paint, L=4.8, W=1.9, H=1.85, roof_rails=True, bar=True):
    """A tall four-wheel-drive estate: high sills, a spare wheel on the tailgate, roof rails and a bull bar."""
    hl = L / 2
    m.taper(paint, W, W, 0.42, 1.12, -hl, hl, -hl + 0.02, hl - 0.2)
    m.taper("glass", W - 0.1, W - 0.28, 1.12, H - 0.05, -hl + 0.08, hl - 1.15, -hl + 0.18, hl - 1.85)
    m.taper(paint, W - 0.28, W - 0.32, H - 0.05, H, -hl + 0.18, hl - 1.85, -hl + 0.22, hl - 1.9)
    m.tube("tyre", (0, 0.95, -hl - 0.04), (0, 0.95, -hl - 0.26), 0.34, 0.34, seg=10)
    if roof_rails:
        for sx in (-1, 1):
            m.box("paint_black", sx * (W / 2 - 0.35) - 0.025, sx * (W / 2 - 0.35) + 0.025, H, H + 0.06, -hl + 0.5, hl - 2.2)
    if bar:
        m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.45, 0.95, hl - 0.02, hl + 0.12)
    m.box("trim_white", -W / 2 + 0.12, -W / 2 + 0.4, 0.6, 0.78, hl - 0.04, hl)
    m.box("trim_white", W / 2 - 0.4, W / 2 - 0.12, 0.6, 0.78, hl - 0.04, hl)
    m.box("red_paint", -W / 2 + 0.1, -W / 2 + 0.3, 0.75, 0.9, -hl - 0.01, -hl + 0.03)
    m.box("red_paint", W / 2 - 0.3, W / 2 - 0.1, 0.75, 0.9, -hl - 0.01, -hl + 0.03)
    ev.wheels(m, W, (-hl + 1.0, hl - 0.95), 0.4, 0.27)


def pickup(m, paint, canopy=None, L=5.3, W=1.85, bar=False, band=None):
    """A double-cab pick-up, the bakkie: a cab, an open load bed with low sides, an optional canopy over the bed."""
    hl = L / 2
    m.taper(paint, W, W, 0.4, 1.05, -hl, hl, -hl, hl - 0.15)
    cab_z0 = hl - 2.6
    m.taper("glass", W - 0.1, W - 0.28, 1.05, 1.72, cab_z0, hl - 0.95, cab_z0 + 0.15, hl - 1.5)
    m.taper(paint, W - 0.28, W - 0.3, 1.72, 1.77, cab_z0 + 0.15, hl - 1.5, cab_z0 + 0.18, hl - 1.52)
    m.box("paint_black", -W / 2 + 0.06, W / 2 - 0.06, 1.0, 1.04, -hl + 0.05, cab_z0 - 0.02)   # the bed's floor
    for sx in (-1, 1):
        m.box(paint, sx * (W / 2 - 0.05) - 0.05, sx * (W / 2 - 0.05) + 0.05, 1.0, 1.28, -hl, cab_z0)
    m.box(paint, -W / 2, W / 2, 1.0, 1.28, -hl, -hl + 0.1)
    if canopy:
        m.box(canopy, -W / 2 + 0.04, W / 2 - 0.04, 1.28, 1.85, -hl + 0.05, cab_z0 - 0.05)
        for sx in (-1, 1):
            m.box("glass", sx * (W / 2 - 0.045) - 0.01, sx * (W / 2 - 0.045) + 0.01, 1.4, 1.75, -hl + 0.5, cab_z0 - 0.5)
    if band:
        for sx in (-1, 1):
            m.box(band, sx * (W / 2) - 0.012, sx * (W / 2) + 0.012, 0.55, 0.85, -hl + 0.1, hl - 0.2)
    if bar:
        m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.45, 0.95, hl - 0.02, hl + 0.12)
    m.box("trim_white", -W / 2 + 0.12, -W / 2 + 0.4, 0.6, 0.78, hl - 0.04, hl)
    m.box("trim_white", W / 2 - 0.4, W / 2 - 0.12, 0.6, 0.78, hl - 0.04, hl)
    ev.wheels(m, W, (-hl + 1.0, hl - 1.0), 0.38, 0.26)


def mpv(m, paint, L=4.5, W=1.75, H=1.75):
    """A compact people carrier: a tall one-box body with a sliding door and a rear hatch, seven seats."""
    hl = L / 2
    m.taper(paint, W, W, 0.28, 0.95, -hl, hl, -hl + 0.05, hl - 0.25)
    m.taper("glass", W - 0.08, W - 0.2, 0.95, H - 0.04, -hl + 0.1, hl - 0.9, -hl + 0.2, hl - 1.5)
    m.taper(paint, W - 0.2, W - 0.24, H - 0.04, H, -hl + 0.2, hl - 1.5, -hl + 0.24, hl - 1.55)
    for sx in (-1, 1):
        m.box("paint_black", sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 0.35, 1.0, -0.2, 0.9)   # the sliding door's rail
    m.box("trim_white", -W / 2 + 0.1, -W / 2 + 0.3, 0.55, 0.7, hl - 0.03, hl + 0.01)
    m.box("trim_white", W / 2 - 0.3, W / 2 - 0.1, 0.55, 0.7, hl - 0.03, hl + 0.01)
    wheels4(m, W, L, 0.3, 0.2)


def taxi_roof(m, mat="paint_black"):
    m.box(mat, -0.28, 0.28, 1.45, 1.6, -0.55, -0.15)
    m.box("af_paint_yellow", -0.24, 0.24, 1.48, 1.57, -0.5, -0.2)


def taxi_car(m):
    saloon(m, 4.6, 1.78, 1.45, "af_paint_yellow")
    m.box("paint_black", -0.89, 0.89, 0.55, 0.75, -2.0, 2.2)
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.89 - 0.012, sx * 0.89 + 0.012, 0.55, 0.78, -2.1, 2.2)
    taxi_roof(m)


def boda_boda(m):
    """A 125 cc motorbike taxi: the rider in front and a passenger on the pillion, both in helmets."""
    r = 0.3
    for z in (-0.78, 0.78):
        ev.spin_wheel(m, "tyre", 0, r, z, r, 0.12, seg=12)
    m.taper("af_green", 0.3, 0.26, 0.38, 0.8, -0.45, 0.4, -0.35, 0.35)
    m.taper("red_paint", 0.32, 0.26, 0.78, 0.98, -0.1, 0.45, -0.05, 0.35)
    m.box("paint_black", -0.15, 0.15, 0.8, 0.9, -0.95, 0.0)
    m.beam("steel", (0, r, 0.78), (0, 1.02, 0.52), 0.05)
    m.beam("paint_black", (-0.36, 1.04, 0.5), (0.36, 1.04, 0.5), 0.03)
    m.box("paint_black", -0.1, 0.1, 0.75, 0.85, -1.0, -0.9)
    for z, mat in ((0.12, "af_paint_pink"), (-0.45, "paint_white")):
        m.box(mat, -0.21, 0.21, 0.92, 1.5, z - 0.12, z + 0.14)
        m.ellipsoid("paint_black", 0, 1.62, z + 0.02, 0.13, 0.12, 0.14, seg=6, rings=3)


def keke(m):
    """A three-wheeled passenger taxi: a front wheel under a bonnet, a cabin with a roof and open sides, a rear bench."""
    ev.spin_wheel(m, "tyre", 0, 0.26, 0.95, 0.26, 0.13, seg=10)
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * 0.56, 0.26, -0.5, 0.26, 0.15, seg=10)
    m.taper("af_paint_yellow", 0.9, 0.8, 0.35, 1.05, 0.3, 1.2, 0.4, 1.1)
    m.box("af_paint_yellow", -0.62, 0.62, 0.35, 0.6, -1.15, 0.3)
    m.box("glass", -0.38, 0.38, 1.05, 1.55, 0.3, 0.36)
    for sx in (-1, 1):
        m.beam("paint_black", (sx * 0.58, 0.6, 0.3), (sx * 0.58, 1.75, 0.2), 0.04)
        m.beam("paint_black", (sx * 0.58, 0.6, -1.1), (sx * 0.58, 1.75, -1.1), 0.04)
    m.box("af_green", -0.66, 0.66, 1.75, 1.83, -1.25, 0.35)
    m.box("paint_black", -0.5, 0.5, 0.6, 0.75, -1.05, -0.35)
    m.box("paint_black", -0.2, 0.2, 0.62, 0.8, 0.0, 0.25)
    m.beam("paint_black", (-0.3, 1.1, 0.75), (0.3, 1.1, 0.75), 0.03)


def van_hiace(m, paint="paint_white", band="af_sky"):
    """A tall panel van with a flat nose, sliding side door and a roof carrier, the commonest light van."""
    L, W, H = 5.3, 1.95, 2.1
    hl = L / 2
    m.taper(paint, W, W - 0.06, 0.35, H, -hl, hl - 0.8, -hl + 0.02, hl - 1.2)
    m.taper(paint, W, W - 0.1, 0.35, 1.1, hl - 0.8, hl, hl - 0.8, hl - 0.1)
    m.taper("glass", W - 0.1, W - 0.2, 1.1, H - 0.15, hl - 0.8, hl - 0.4, hl - 1.2, hl - 1.1)
    for sx in (-1, 1):
        m.box(band, sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 0.6, 0.85, -hl + 0.1, hl - 0.2)
        m.box("paint_black", sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 0.4, 1.7, -0.1, 1.0)
    for z in (-1.4, 0.0, 1.4):
        m.box("steel", -0.8, 0.8, H, H + 0.05, z - 0.03, z + 0.03)
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.4, 0.62, hl - 0.04, hl + 0.04)
    ev.wheels(m, W, (-hl + 0.95, hl - 0.8), 0.34, 0.22)


def van_box(m, cab_paint="af_paint_blue", box_paint="paint_white"):
    """A light box van on a truck chassis: a short cab and a tall box body with a roller shutter at the back."""
    L, W = 6.4, 2.05
    hl = L / 2
    ev.cab(m, W, hl - 1.8, hl, 2.1, cab_paint, low=0.55)
    m.box("paint_grey", -0.5, 0.5, 0.5, 0.85, -hl + 0.3, hl - 1.8)
    m.box(box_paint, -W / 2, W / 2, 0.85, 2.85, -hl, hl - 1.9)
    m.box("paint_grey", -0.8, 0.8, 1.0, 2.2, -hl - 0.03, -hl + 0.02)
    ev.wheels(m, W, (-hl + 1.2, hl - 1.0), 0.4, 0.24)


def lorry_box(m, cab_paint="af_ochre", box_paint="paint_white", L=8.0, W=2.4):
    hl = L / 2
    ev.cab(m, W, hl - 2.1, hl, 2.7, cab_paint)
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.1)
    m.box(box_paint, -W / 2, W / 2, 0.95, 3.5, -hl, hl - 2.25)
    m.box("paint_grey", -0.9, 0.9, 1.1, 3.1, -hl - 0.03, -hl + 0.02)
    m.box(cab_paint, -W / 2, W / 2, 3.5, 3.58, -hl, hl - 2.25)
    ev.wheels(m, W, (-hl + 1.5, hl - 1.3), 0.46, 0.28)


def lorry_flatbed(m, cab_paint="af_green", L=8.6, W=2.4):
    hl = L / 2
    ev.cab(m, W, hl - 2.1, hl, 2.7, cab_paint)
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.1)
    m.box("timber", -W / 2, W / 2, 1.0, 1.15, -hl, hl - 2.25)
    for sx in (-1, 1):
        m.box("timber_dark", sx * (W / 2 - 0.03) - 0.03, sx * (W / 2 - 0.03) + 0.03, 1.15, 1.55, -hl, hl - 2.25)
        for z in (-hl + 0.1, -hl + 2.0, -hl + 4.0, hl - 2.35):
            m.box("paint_black", sx * (W / 2 - 0.03) - 0.04, sx * (W / 2 - 0.03) + 0.04, 1.15, 2.0, z - 0.04, z + 0.04)
    m.box("timber_dark", -W / 2, W / 2, 1.15, 1.55, hl - 2.32, hl - 2.25)
    cv.goods_on_deck(m, [[("maize", -0.9 + 0.1 * i, 0.9 - 0.1 * i, 1.15, 1.9 - 0.15 * i, z - 0.5, z + 0.5)]   # sacks of maize on the deck (#944)
                         for i, z in ((2, -hl + 3.8), (1, -hl + 2.4), (0, -hl + 1.0))])
    ev.wheels(m, W, (-hl + 1.5, hl - 1.3), 0.46, 0.28)


def tractor_unit(tractor, W, hl, paint):
    ev.cab(tractor, W, hl - 2.3, hl, 3.4, paint)
    tractor.taper(paint, W - 0.2, W - 0.4, 3.4, 3.65, hl - 2.3, hl - 0.6, hl - 2.2, hl - 0.9)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 6.3, hl - 2.3)


def artic_box(m):
    L, W = 16.0, 2.55
    hl = L / 2
    tractor, trailer = ev.semi_trailer(m, hl)
    tractor_unit(tractor, W, hl, "af_ochre")
    trailer.box("paint_white", -W / 2, W / 2, 1.2, 4.0, -hl, hl - 3.0)
    trailer.box("af_ochre", -W / 2 - 0.005, W / 2 + 0.005, 1.2, 1.5, -hl, hl - 3.0)
    trailer.box("paint_grey", -W / 2, W / 2, 1.0, 1.2, -hl, hl - 3.0)
    ev.wheels(tractor, W, ev.TRACTOR_AXLES(hl), 0.5, 0.3)
    ev.wheels(trailer, W, ev.TRAILER_AXLES(hl), 0.5, 0.3)


def artic_container(m):
    """A tractor unit and a skeletal trailer carrying a 40 ft container, the lorries of the corridors from the ports."""
    L, W = 16.0, 2.55
    hl = L / 2
    tractor, trailer = ev.semi_trailer(m, hl)
    tractor_unit(tractor, W, hl, "af_green")
    trailer.box("paint_black", -0.6, 0.6, 1.0, 1.25, -hl, hl - 3.2)
    for sx in (-1, 1):
        trailer.box("paint_grey", sx * 0.9 - 0.1, sx * 0.9 + 0.1, 1.0, 1.25, -hl, hl - 3.2)
    node = trailer.child(cv.CONTAINER_LOAD, (0.0, 0.0, 0.0))
    node.box(cv.BOXES[1], -1.25, 1.25, 1.25, 3.84, -hl + 0.2, -hl + 0.2 + 12.19)
    for k in range(8):   # the container's corrugations
        z = -hl + 0.5 + k * 1.45
        node.box("paint_black", -1.26, 1.26, 1.4, 3.7, z, z + 0.05)
    ev.wheels(tractor, W, ev.TRACTOR_AXLES(hl), 0.5, 0.3)
    ev.wheels(trailer, W, ev.TRAILER_AXLES(hl), 0.5, 0.3)


def tanker(m):
    L, W = 9.5, 2.5
    hl = L / 2
    ev.cab(m, W, hl - 2.1, hl, 2.9, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.1)
    m.tube("paint_silver", (0, 1.95, -hl + 0.1), (0, 1.95, hl - 2.35), 1.05, 1.05, seg=12)
    m.box("paint_orange", -0.6, 0.6, 1.0, 1.15, -hl - 0.02, -hl + 0.04)
    for z in (-1.5, 0.5, 2.5):
        m.box("af_ochre", -1.07, 1.07, 1.7, 2.2, z, z + 0.4)
    ev.wheels(m, W, (-hl + 1.3, -hl + 2.7, hl - 1.3), 0.5, 0.3)


def refuse(m):
    L, W = 8.8, 2.5
    hl = L / 2
    ev.cab(m, W, hl - 2.2, hl, 2.9, "paint_white")
    m.taper("af_green", W, W - 0.3, 0.95, 3.4, -hl + 1.4, hl - 2.4, -hl + 1.5, hl - 2.6)
    m.taper("paint_grey", W, W - 0.2, 0.7, 3.1, -hl, -hl + 1.5, -hl + 0.3, -hl + 1.5)
    ev.wheels(m, W, (-hl + 2.3, -hl + 3.6, hl - 1.3), 0.48, 0.3)


def fire_truck(m):
    """A bush fire engine: a four-wheel-drive cab, a water tank on top of the chassis and lockers either side."""
    L, W = 7.8, 2.45
    hl = L / 2
    ev.cab(m, W, hl - 2.3, hl, 2.9, "red_paint")
    m.box("paint_grey", -0.5, 0.5, 0.65, 1.0, -hl + 0.3, hl - 2.3)
    m.tube("red_paint", (0, 2.0, -hl + 0.2), (0, 2.0, hl - 2.5), 0.95, 0.95, seg=10)
    for sx in (-1, 1):
        m.box("red_paint", sx * (W / 2 - 0.2) - 0.2, sx * (W / 2 - 0.2) + 0.2, 1.0, 2.4, -hl + 0.3, hl - 2.5)
        m.box("yellow_paint", sx * W / 2 - 0.012, sx * W / 2 + 0.012, 1.4, 1.65, -hl + 0.3, hl - 2.5)
    m.box("blue_paint", -0.7, 0.7, 2.9, 3.0, hl - 1.3, hl - 1.0)
    m.box("paint_black", -0.3, 0.3, 2.95, 3.3, -hl + 0.8, -hl + 1.0)
    ev.wheels(m, W, (-hl + 1.5, hl - 1.4), 0.5, 0.3)


def police_pickup(m):
    pickup(m, "paint_white", canopy="paint_white", bar=True, band="blue_paint")
    m.box("blue_paint", -0.55, 0.55, 1.77, 1.89, 0.1, 0.35)


def ambulance_van(m):
    L, W = 5.6, 2.05
    hl = L / 2
    m.taper("paint_white", W, W - 0.06, 0.35, 2.4, -hl, hl - 0.9, -hl + 0.02, hl - 1.3)
    m.taper("paint_white", W, W - 0.1, 0.35, 1.1, hl - 0.9, hl, hl - 0.9, hl - 0.1)
    m.taper("glass", W - 0.1, W - 0.2, 1.1, 2.25, hl - 0.9, hl - 0.4, hl - 1.3, hl - 1.2)
    for sx in (-1, 1):
        m.box("af_green", sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 0.9, 1.25, -hl + 0.1, hl - 1.0)
        m.box("red_paint", sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 1.45, 1.95, -1.3, -0.5)
        m.box("red_paint", sx * (W / 2 - 0.005) - 0.012, sx * (W / 2 - 0.005) + 0.012, 1.6, 1.8, -1.45, -0.35)
    m.box("blue_paint", -0.8, 0.8, 2.4, 2.5, hl - 2.0, hl - 1.7)
    ev.wheels(m, W, (-hl + 1.0, hl - 0.9), 0.35, 0.22)


def tow_truck(m):
    """A recovery truck: a cab, a tilting flat bed and a boom with a hook behind the cab."""
    L, W = 7.2, 2.4
    hl = L / 2
    ev.cab(m, W, hl - 2.0, hl, 2.7, "af_ochre")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.0)
    m.box("paint_black", -W / 2, W / 2, 1.0, 1.2, -hl, hl - 2.1)
    for sx in (-1, 1):
        m.box("yellow_paint", sx * W / 2 - 0.012, sx * W / 2 + 0.012, 1.0, 1.2, -hl, hl - 2.1)
    m.beam("paint_silver", (0, 1.4, hl - 2.5), (0, 3.2, -hl + 0.4), 0.18)
    m.beam("steel", (0, 3.2, -hl + 0.4), (0, 2.3, -hl - 0.15), 0.06)
    m.box("yellow_paint", -0.5, 0.5, 2.7, 2.78, hl - 0.8, hl - 0.5)
    ev.wheels(m, W, (-hl + 1.3, hl - 1.2), 0.46, 0.28)


def farm_tractor(m):
    """A farm tractor: big rear wheels, small front ones, a bonnet, an open cab with a canopy and an exhaust pipe."""
    L, W = 4.2, 2.1
    for sx in (-1, 1):
        ev.spin_wheel(m, "tyre", sx * (W / 2 - 0.2), 0.8, -0.9, 0.8, 0.4, seg=12)
        ev.spin_wheel(m, "tyre", sx * (W / 2 - 0.45), 0.45, 1.2, 0.45, 0.25, seg=10)
    m.taper("af_paint_blue", 0.85, 0.7, 0.7, 1.5, 0.2, 1.9, 0.3, 1.9)
    m.box("af_paint_blue", -0.6, 0.6, 0.6, 1.4, -1.5, 0.2)
    m.box("paint_black", -0.4, 0.4, 0.9, 1.0, -0.9, -0.1)
    for sx in (-1, 1):
        m.beam("paint_black", (sx * 0.55, 1.4, -1.35), (sx * 0.55, 2.5, -1.35), 0.06)
        m.beam("paint_black", (sx * 0.55, 1.4, -0.15), (sx * 0.55, 2.5, -0.15), 0.06)
    m.box("af_paint_blue", -0.7, 0.7, 2.5, 2.58, -1.5, 0.0)
    m.beam("paint_black", (0.3, 1.5, 1.2), (0.3, 2.6, 1.2), 0.07)
    m.box("steel", -0.15, 0.15, 0.7, 0.9, -L / 2 - 0.1, -1.5)


# Road figures. Overrides: what differs from the generic vehicle each is figured on. Prices in euros of 2026.
road("af-small-car", "Small car", "A 3.6 m five-door city car with a small engine, the cheapest new car and the commonest second-hand one.",
     lambda m: hatch(m, 3.6, 1.62, 1.5, "af_paint_blue"), "hatchback", "car", 150, **PETROL, seats=4, power_kw=50, empty=0.9, gross=1.35,
     price=11000, per_km=0.055, co2=128, available="1985")
road("af-hatchback", "Hatchback", "A 4 m five-door family hatchback, the workhorse of the used-car market.",
     lambda m: hatch(m, 4.05, 1.72, 1.48, "paint_silver"), "hatchback", "car", 170, **PETROL, power_kw=70, empty=1.1, gross=1.55, price=16000, available="1975")
road("af-saloon", "Saloon", "A 4.5 m four-door saloon with a boot, popular with families and taxi firms.",
     lambda m: saloon(m, 4.5, 1.75, 1.45, "af_green"), "saloon", "car", 180, **PETROL, power_kw=95, empty=1.3, gross=1.75, price=19000, per_km=0.07,
     co2=165, available="1975")
road("af-suv", "Four-wheel-drive estate", "A 4.8 m high-sided diesel four-wheel drive with a spare wheel on the tailgate, for dirt roads and the school run alike.",
     lambda m: suv(m, "af_maroon"), "estate", "car", 175, **DIESEL, power_kw=140, empty=2.1, gross=2.8, price=42000, per_km=0.095, co2=250, nox=0.2, pm=4,
     cargo_m3=0.9, available="1985")
road("af-pickup", "Pick-up truck", "A double-cab pick-up with an open load bed, the bakkie that carries a family on weekdays and a tonne of goods on Saturdays.",
     lambda m: pickup(m, "paint_white", band="af_green"), "estate", "car", 160, **DIESEL, seats=5, power_kw=110, empty=1.9, gross=3.1,
     cargo_t=1.0, cargo_m3=1.6, cargo_kind="general", price=33000, per_km=0.095, co2=250, nox=0.2, pm=4, available="1975")
road("af-people-carrier", "People carrier", "A compact seven-seat people carrier with sliding doors, the family car of the middle class.",
     lambda m: mpv(m, "af_paint_turquoise"), "estate", "car", 150, **PETROL, seats=7, power_kw=85, empty=1.4, gross=2.1, price=24000, per_km=0.075,
     co2=170, available="1995")
road("af-taxi", "Taxi", "A saloon in a yellow-and-black taxi scheme with a roof sign, metered or by agreement.",
     taxi_car, "taxi", "taxi", 160, **PETROL, power_kw=85, empty=1.3, gross=1.75, price=17000,
     per_km=0.07, co2=165, available="1960")
road("af-boda-boda", "Motorbike taxi", "A 125 cc motorbike taxi with a rider and a passenger on the pillion, the quickest way through a jam.",
     boda_boda, "motorcycle", "motorcycle", 90, **PETROL, seats=2, power_kw=8, empty=0.12, gross=0.3, price=1500, per_km=0.025, co2=58,
     range_km=250, noise=78, available="1995")
road("af-keke", "Three-wheeled taxi", "A three-wheeled passenger taxi with a roof and open sides, after the keke and the tuk-tuk of West and East African towns.",
     keke, "motorcycle", "taxi", 50, **PETROL, seats=4, power_kw=8, empty=0.4, gross=0.75, doors=1, boarding=4.0, price=3800,
     per_km=0.04, co2=92, range_km=250, noise=80, cargo_m3=0.2, available="2005", axles=2)
road("af-panel-van", "Panel van", "A tall panel van with a sliding door, the commonest light van in town.",
     van_hiace, "panel-van", "van", 130, **DIESEL, power_kw=100, empty=1.9, gross=3.0, price=30000, per_km=0.095, co2=250, nox=0.2, pm=4, available="1980")
road("af-delivery-van", "Light box truck", "A 3.5 t truck with a tall box body and a roller shutter at the back, for deliveries from the markets and the wholesalers.",
     van_box, "panel-van", "van", 100, **DIESEL, power_kw=110, empty=2.6, gross=5.0, cargo_t=1.8, cargo_m3=12.0, price=34000, per_km=0.11, co2=290,
     nox=0.3, pm=5, available="1985")
road("af-box-lorry", "Box lorry", "A two-axle box lorry of 12 tonnes for deliveries to shops and markets.",
     lorry_box, "rigid-lorry", "lorry", 90, **DIESEL, cargo_t=6.0, cargo_m3=28.0, price=70000, available="1975")
road("af-flatbed-lorry", "Flatbed lorry", "A two-axle lorry with a flat deck and drop sides, loaded with sacks, timber and building materials.",
     lorry_flatbed, "rigid-lorry", "lorry", 90, **DIESEL, cargo_t=8.0, cargo_m3=28.0, price=65000, available="1960")
road("af-artic-lorry", "Articulated lorry", "A tractor unit with a 13.6 m box semi-trailer, 40 tonnes, on the corridors between the ports and the inland cities.",
     artic_box, "articulated-lorry", "lorry", 85, **DIESEL, cargo_t=25.0, cargo_m3=80.0, price=130000, available="1975")
road("af-container-lorry", "Container lorry", "A tractor unit with a skeletal trailer carrying a 40 ft container, for the corridors from the ports.",
     artic_container, "articulated-lorry", "lorry", 85, **DIESEL, cargo_t=26.0, cargo_m3=67.0, cargo_kind="container", price=130000, available="1975")
# Livestock (#1365): of the cattle lorries at six markets in Kenya 94 % had an open roof (AJFAND 16(4), 2016). An ordinary lorry
# with a slatted timber body, open above and without a ramp of its own; sizes, load and year are estimates.
road("af-livestock-lorry", "Livestock lorry", "A two-axle lorry with a slatted timber body open to the sky for 15 cattle, 6 tonnes, loaded from a bank at the market.",
     ev.livestock_rigid(L=9.0, W=2.4, H=2.95, paint="af_paint_blue", liv=dict(body="timber", frame="timber_dark"), floor=1.15, cab_length=2.1, cab_height=2.7,
                        axles=(-2.7, 3.2), wheel=0.46, tyre=0.28, ramp=False, roof=False),
     "livestock-lorry", "other", 80, **DIESEL, cargo_t=6.0, cargo_m3=26.0, price=68000, available="1960")
road("af-tanker", "Tank lorry", "A three-axle tanker for fuel and water, in plain silver with orange hazard plates.",
     tanker, "tank-lorry", "lorry", 85, **DIESEL, cargo_t=14.0, cargo_m3=18.0, price=110000, available="1960")
road("af-refuse-truck", "Refuse lorry", "A three-axle refuse collection lorry with a rear loader, in the green of the city cleaning department.",
     refuse, "refuse-truck", "refuse", 80, **DIESEL, per_km=0.35, range_km=500, co2=930, nox=0.45, pm=8, price=170000, available="1975")
road("af-fire-engine", "Fire engine", "A four-wheel-drive fire engine with a 6 000 litre tank, for town fires and bush fires on rough roads.",
     fire_truck, "fire-engine", "fire", 90, **DIESEL, price=260000, available="1975")
road("af-police-car", "Police pick-up", "A white double-cab pick-up with a canopy over the bed, a bull bar and a blue band, for patrols on any road.",
     police_pickup, "police-car", "police", 150, **DIESEL, power_kw=125, empty=2.1, gross=3.2, price=34000, per_km=0.09, co2=240, available="1975")
road("af-ambulance", "Ambulance", "A van-based ambulance with a white body and green stripe, for the clinics and hospitals of the district.",
     ambulance_van, "ambulance", "ambulance", 120, **DIESEL, price=85000, available="1975")
road("af-tow-truck", "Recovery truck", "A two-axle recovery truck with a flat bed and a boom, for breakdowns on the highways.",
     tow_truck, "rigid-lorry", "other", 90, **DIESEL, seats=2, cargo_t=4.0, cargo_m3=0.0, cargo_kind="", price=75000, available="1975")
road("af-farm-tractor", "Farm tractor", "A two-wheel-drive farm tractor with big rear wheels and a canopy, for ploughing, trailers and the road to market.",
     farm_tractor, "motorcycle", "other", 35, **DIESEL, seats=1, power_kw=60, empty=3.2, gross=4.5, axles=2, turn=7.0, grade=30, price=32000,
     per_km=0.18, co2=480, nox=1.4, pm=40, range_km=500, noise=85, cargo_t=0.0, available="1950")

# Buses with a figure of their own: the minibus taxi, the painted midibus and the coach.
road("af-minibus-taxi", "Minibus taxi", "A 15-seat minibus taxi with a sliding door, running shared routes between ranks; the backbone of passenger transport in the southern cities.",
     lambda m: minibus(m, -1), "electric-minibus", "bus", 120, **DIESEL, seats=15, standing=0, power_kw=100, empty=2.2, gross=3.4, per_km=0.12,
     range_km=600, co2=320, nox=0.4, pm=6, noise=74, price=38000, side="right", available="1985")
road("af-minibus-taxi-lh", "Minibus taxi (left-hand traffic)", "A 15-seat minibus taxi with a sliding door, running shared routes between ranks. Doors on the left, for driving on the left.",
     lambda m: minibus(m, 1), "electric-minibus", "bus", 120, **DIESEL, seats=15, standing=0, power_kw=100, empty=2.2, gross=3.4, per_km=0.12,
     range_km=600, co2=320, nox=0.4, pm=6, noise=74, price=38000, side="left", available="1985")
road("af-matatu", "Midibus, painted", "A 33-seat midibus with an all-over paint job and a sign board, after the matatus and danfos; no seat is ever empty.",
     lambda m: matatu(m, -1), "electric-minibus", "bus", 100, **DIESEL, seats=33, standing=10, doors=2, power_kw=130, empty=5.5, gross=8.5, axles=2,
     per_km=0.2, range_km=600, co2=530, nox=0.5, pm=10, noise=76, turn=9.0, price=75000, side="right", available="1985")
road("af-matatu-lh", "Midibus, painted (left-hand traffic)", "A 33-seat midibus with an all-over paint job and a sign board. Doors on the left, for driving on the left.",
     lambda m: matatu(m, 1), "electric-minibus", "bus", 100, **DIESEL, seats=33, standing=10, doors=2, power_kw=130, empty=5.5, gross=8.5, axles=2,
     per_km=0.2, range_km=600, co2=530, nox=0.5, pm=10, noise=76, turn=9.0, price=75000, side="left", available="1985")
road("af-coach", "Intercity coach", "A 13 m three-axle coach with luggage holds under the floor, for the long-distance bus routes between the cities.",
     lambda m: coach(m, -1), "coach", "coach", 110, **DIESEL, seats=57, price=250000, side="right", available="1975")
road("af-coach-lh", "Intercity coach (left-hand traffic)", "A 13 m three-axle coach with luggage holds under the floor. Doors on the left, for driving on the left.",
     lambda m: coach(m, 1), "coach", "coach", 110, **DIESEL, seats=57, price=250000, side="left", available="1975")


# =============================================================================
# Building parts
# =============================================================================

from europe_starter import door as front_door  # noqa: E402


def block(m, mat, w, d, y0, y1, cx=0.0, cz=0.0):
    m.cbox(mat, cx, cz, w, d, y0, y1)


def plinth(m, w, d, h=0.3, mat="concrete_dark"):
    m.cbox(mat, 0, 0, w + 0.12, d + 0.12, 0, h)


def win_rows(m, w, d, rows, sh, sill=0.9, ww=1.0, wh=1.25, sp=2.4, sides=("front", "back", "left", "right"), ground=0.0,
             margin=1.0, mat="window", frame="iron", shutters=None):
    levels = [ground + i * sh + sill for i in range(rows)]
    for s in sides:
        m.windows(mat, s, w / 2, d / 2, levels, ww, wh, sp, margin=margin, proud=0.05, frame=frame, shutters=shutters)


def band_glass(m, w, d, rows, sh, y0=0.0, h=1.4, mat="glass", inset=0.0, sides=("front", "back", "left", "right"), proud=0.04):
    """A ribbon of windows on every storey of a tower (a curtain wall seen at city distance)."""
    for i in range(rows):
        y = y0 + i * sh + (sh - h) / 2
        for s in sides:
            half = (w if s in ("front", "back") else d) / 2 - 0.6 - inset
            m.facade_box(mat, s, w / 2, d / 2, -half, half, y, y + h, proud)


def parapet(m, w, d, y, mat="concrete", h=0.5, t=0.25, cz=0.0):
    m.cbox(mat, 0, cz, w, d, y, y + 0.2)
    m.box(mat, -w / 2, w / 2, y, y + h, cz + d / 2 - t, cz + d / 2)
    m.box(mat, -w / 2, w / 2, y, y + h, cz - d / 2, cz - d / 2 + t)
    m.box(mat, -w / 2, -w / 2 + t, y, y + h, cz - d / 2, cz + d / 2)
    m.box(mat, w / 2 - t, w / 2, y, y + h, cz - d / 2, cz + d / 2)


def sheet_roof(m, w, d, y, rise, mat="sheet_rust", along="x", over=0.35, hip=0.0, cz=0.0):
    """A pitched roof of corrugated sheet over a w by d rectangle, overhanging by `over`."""
    m.gable_roof(mat, -w / 2 - over, w / 2 + over, cz - d / 2 - over, cz + d / 2 + over, y, rise, along, hip)


def veranda(m, x0, x1, zf, depth, h, roof="sheet_rust", post="timber_dark", every=2.4, floor="concrete_light", y0=0.0):
    """A roofed veranda along a front wall at z = zf, posts at the outer edge."""
    m.box(floor, x0, x1, y0, y0 + 0.2, zf, zf + depth)
    n = max(1, int(round((x1 - x0) / every)))
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        m.box(post, x - 0.07, x + 0.07, y0 + 0.2, y0 + h, zf + depth - 0.17, zf + depth - 0.03)
    m.taper(roof, x1 - x0 + 0.2, x1 - x0 + 0.2, y0 + h, y0 + h + 0.35, zf - 0.05, zf + depth + 0.25, zf - 0.05, zf + depth + 0.1, cx=(x0 + x1) / 2)


def balconies(m, w, rows, sh, depth=1.3, zf=0.0, mat="concrete_light", rail="iron", y0=0.0, every=None, ground=True):
    """Balcony slabs with railings on the front of storeys 1..rows-1 (or from 0); `every` splits them into bays."""
    start = 0 if ground else 1
    n = 1 if not every else max(1, int(w // every))
    bay = (w - 1.0) / n
    for i in range(start, rows):
        y = y0 + i * sh
        for k in range(n):
            x0 = -w / 2 + 0.5 + k * bay + (0.15 if every else 0.0)
            x1 = -w / 2 + 0.5 + (k + 1) * bay - (0.15 if every else 0.0)
            m.box(mat, x0, x1, y, y + 0.15, zf, zf + depth)
            m.box(rail, x0, x1, y + 0.15, y + 1.05, zf + depth - 0.04, zf + depth)
            m.box(rail, x0, x0 + 0.04, y + 0.15, y + 1.05, zf, zf + depth)
            m.box(rail, x1 - 0.04, x1, y + 0.15, y + 1.05, zf, zf + depth)


def roof_tank(m, x, z, y, r=0.55, h=1.2):
    """A black plastic water tank on a steel stand, on a flat roof or a yard."""
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("iron", x + sx * r * 0.7 - 0.04, x + sx * r * 0.7 + 0.04, y, y + 0.9, z + sz * r * 0.7 - 0.04, z + sz * r * 0.7 + 0.04)
    m.frustum("water_tank", x, z, r, r * 0.95, y + 0.9, y + 0.9 + h, seg=10)
    m.frustum("water_tank", x, z, r * 0.5, r * 0.5, y + 0.9 + h, y + 0.9 + h + 0.1, seg=8)


def dish(m, x, y, z, r=0.4):
    m.frustum("paint_white", x, z, r, r * 0.3, y, y + 0.18, seg=8)
    m.beam("steel", (x, y, z), (x, y - 0.5, z), 0.04)


def wall_fence(m, w, d, h=1.8, mat="concrete_light", gate=2.8, cz=0.0, gap_front=True):
    """A boundary wall round a plot with a gate in the front (+Z)."""
    t = 0.2
    m.box(mat, -w / 2, w / 2, 0, h, cz - d / 2, cz - d / 2 + t)
    m.box(mat, -w / 2, -w / 2 + t, 0, h, cz - d / 2, cz + d / 2)
    m.box(mat, w / 2 - t, w / 2, 0, h, cz - d / 2, cz + d / 2)
    m.box(mat, -w / 2, -gate / 2, 0, h, cz + d / 2 - t, cz + d / 2)
    m.box(mat, gate / 2, w / 2, 0, h, cz + d / 2 - t, cz + d / 2)


def hut(m, cx, cz, r=2.0, wall="mud_pale", roof="thatch", wh=2.0, rise=2.1, door=True):
    """A round hut with a conical thatched roof."""
    m.frustum(wall, cx, cz, r, r, 0, wh, seg=12)
    m.frustum(roof, cx, cz, r + 0.7, 0.0, wh, wh + rise, seg=12)
    m.frustum("thatch_dark", cx, cz, r + 0.72, r + 0.72, wh - 0.12, wh + 0.02, seg=12)
    if door:
        m.box("door", cx - 0.4, cx + 0.4, 0, 1.6, cz + r - 0.04, cz + r + 0.04)



# =============================================================================
# Housing
# =============================================================================

@work("af-brick-bungalow", "Face-brick bungalow", "A single-storey face-brick house with a hipped corrugated roof, a porch, burglar bars and a garage door: the suburban house of southern Africa.",
      "residential", 1, households=1, zones=["residential"], available="1930")
def brick_bungalow(m):
    w, d = 13.0, 10.0
    plinth(m, w, d)
    block(m, "face_brick", w, d, 0.3, 3.2)
    sheet_roof(m, w, d, 3.2, 1.9, "sheet_rust", "x", over=0.4, hip=2.2)
    win_rows(m, w, d, 1, 3.0, sill=0.9, ww=1.3, wh=1.2, sp=3.0, sides=("front", "back", "left"), ground=0.3, frame="iron", margin=1.2)
    front_door(m, "front", w / 2, d / 2, -2.0, width=1.0, height=2.1)
    m.facade_box("paint_grey", "front", w / 2, d / 2, 2.2, 5.6, 0.3, 2.3, 0.08)                      # the garage door
    for k in range(4):
        m.facade_box("paint_black", "front", w / 2, d / 2, 2.2, 5.6, 0.7 + k * 0.5, 0.76 + k * 0.5, 0.1)
    veranda(m, -4.4, -0.6, d / 2, 1.8, 2.6, y0=0.3)
    m.box("concrete_light", w / 4 - 0.3, w / 4 + 0.3, 3.4, 5.0, -d / 2 + 2.0, -d / 2 + 2.6)         # the chimney
    m.box("concrete_light", -w / 2 + 0.01, w / 2 - 0.01, 0.3, 0.8, d / 2 + 0.01, d / 2 + 0.07)       # a low brick garden wall

@work("af-swahili-house", "Swahili coast house", "A two-storey whitewashed coral-stone house with a flat parapet roof, a carved timber door, a wooden upstairs veranda and small shuttered windows, after the stone towns of the Swahili coast.",
      "residential", 2, households=2, zones=["residential"], available="1750", countries=["KE", "TZ", "MZ", "SO"])
def swahili_house(m):
    w, d = 11.0, 9.0
    plinth(m, w, d, 0.4)
    block(m, "coral_stone", w, d, 0.4, 7.0)
    parapet(m, w, d, 7.0, "coral_stone", h=0.6)
    front_door(m, "front", w / 2, d / 2, 0.0, width=1.5, height=2.7, mat="timber_dark")
    m.facade_box("timber", "front", w / 2, d / 2, -1.0, 1.0, 2.7, 3.0, 0.14)                   # the carved lintel
    win_rows(m, w, d, 2, 3.2, sill=0.9, ww=0.8, wh=1.1, sp=2.6, sides=("front", "back", "left", "right"), ground=0.4, shutters="timber_dark")
    # the wooden veranda upstairs, on posts, with a lattice rail
    zf = d / 2
    m.box("timber", -w / 2 + 0.6, w / 2 - 0.6, 3.6, 3.8, zf, zf + 1.3)
    for i in range(6):
        x = -w / 2 + 0.7 + i * (w - 1.4) / 5
        m.box("timber_dark", x - 0.05, x + 0.05, 3.8, 4.8, zf + 1.2, zf + 1.28)
        m.box("timber_dark", x - 0.06, x + 0.06, 0.4, 3.6, zf + 1.2, zf + 1.3)
    m.box("timber_dark", -w / 2 + 0.6, w / 2 - 0.6, 4.8, 4.95, zf + 1.18, zf + 1.3)
    m.box("sheet_rust", -w / 2 + 0.5, w / 2 - 0.5, 6.2, 6.4, zf, zf + 1.45)
    roof_tank(m, w / 2 - 1.5, -d / 2 + 1.5, 7.2, 0.5, 0.9)


@work("af-rondavel-homestead", "Rondavel homestead", "A family homestead: three round mud-brick huts under conical thatch, a small square house and a low yard wall, as in villages from the Sahel to the Cape.",
      "residential", 1, households=3, zones=["residential"], available="1500", footing=None)
def rondavel_homestead(m):
    w, d = 13.5, 13.5
    m.cbox("red_earth", 0, 0, w, d, 0, 0.05)
    hut(m, -3.4, -2.6, 2.1, "mud_pale", "thatch", 2.0, 2.2)
    hut(m, 3.2, -3.0, 2.0, "mud_brick", "thatch", 2.0, 2.0)
    hut(m, -3.6, 3.0, 1.7, "mud_pale", "thatch_dark", 1.9, 1.8)
    block(m, "mud_pale", 4.0, 3.6, 0, 2.6, cx=3.8, cz=3.4)
    m.gable_roof("sheet_grey", 1.55, 6.05, 1.35, 5.45, 2.6, 0.9, "x")
    m.box("door", 3.4, 4.3, 0, 1.9, 5.19, 5.22)
    t = 0.3
    m.box("mud_pale", -w / 2, w / 2, 0, 0.8, -d / 2, -d / 2 + t)
    m.box("mud_pale", -w / 2, -w / 2 + t, 0, 0.8, -d / 2, d / 2)
    m.box("mud_pale", w / 2 - t, w / 2, 0, 0.8, -d / 2, d / 2)
    m.box("mud_pale", -w / 2, -1.2, 0, 0.8, d / 2 - t, d / 2)
    m.box("mud_pale", 1.2, w / 2, 0, 0.8, d / 2 - t, d / 2)
    m.ellipsoid("leaf_green", -0.2, 2.2, -d / 2 + 1.3, 1.3, 1.2, 1.3, seg=6, rings=3)
    m.box("bark", -0.15, 0.15, 0, 1.6, -d / 2 + 1.15, -d / 2 + 1.45)


@work("af-self-built-house", "Self-built block house", "A two-storey house of plastered concrete blocks that grows as its owner saves: rebar stubs on the flat roof for the next floor, a low corrugated roof over part of it and an outside stair.",
      "residential", 2, households=2, zones=["residential"], available="1975")
def self_built_house(m):
    w, d = 10.0, 9.0
    block(m, "render_grey", w, d, 0, 3.0)
    block(m, "af_paint_turquoise", w, d - 1.0, 3.0, 6.2, cz=-0.5)
    m.cbox("concrete", 0, 0, w + 0.2, d + 0.2, 6.2, 6.4)
    for i in range(6):                                                       # rebar for the next storey
        x = -w / 2 + 0.6 + i * (w - 1.2) / 5
        for z in (-d / 2 + 0.6, d / 2 - 0.9):
            m.box("iron", x - 0.03, x + 0.03, 6.4, 7.2, z - 0.03, z + 0.03)
    m.gable_roof("sheet_rust", -w / 2 - 0.2, 0.5, -d / 2, d / 2 - 1.2, 6.4, 0.8, "z")
    win_rows(m, w, d, 2, 3.0, sill=0.9, ww=1.1, wh=1.2, sp=2.8, sides=("front", "back", "left"), margin=1.2, frame="iron")
    front_door(m, "front", w / 2, d / 2, -3.0, width=1.0, height=2.1, mat="paint_grey")
    m.box("concrete", w / 2, w / 2 + 1.0, 0, 3.0, -1.5, 3.3)
    m.box("concrete_light", w / 2 - 0.02, w / 2 + 1.0, 3.0, 3.15, -3.2, 3.3)
    roof_tank(m, -w / 2 + 1.5, d / 2 - 1.6, 6.4, 0.5, 0.9)


@work("af-compound-rooms", "Compound rooms", "A two-storey row of rented rooms along an open corridor, one household to a room, under one long corrugated roof: the \"face-me-I-face-you\" houses of West African cities.",
      "residential", 2, households=8, zones=["residential"], available="1950")
def compound_rooms(m):
    w, d = 14.4, 10.0
    plinth(m, w, d)
    block(m, "af_paint_pink", w, d, 0.3, 6.5)
    for i in range(1, 2):
        m.box("concrete", -w / 2, w / 2, 3.3, 3.5, -d / 2, d / 2)
    sheet_roof(m, w, d, 6.5, 1.5, "sheet_rust", "x", over=0.3)
    zf = d / 2
    for k, y in enumerate((0.3, 3.5)):                                          # a corridor and doors on each floor
        m.box("concrete_light", -w / 2, w / 2, y, y + 0.15, zf, zf + 1.6)
        m.box("iron", -w / 2, w / 2, y + 0.15, y + 1.05, zf + 1.56, zf + 1.6)
        for i in range(8):
            x = -w / 2 + 0.9 + i * (w - 1.8) / 7
            m.box("door", x - 0.4, x + 0.4, y + 0.15, y + 2.15, zf - 0.02, zf + 0.04)
            if i < 7:
                m.box("window", x + 0.55, x + 0.9, y + 1.0, y + 1.6, zf - 0.02, zf + 0.03)
    for i in range(7):
        x = -w / 2 + 0.2 + i * (w - 0.4) / 6
        m.box("timber_dark", x - 0.07, x + 0.07, 0.3, 6.3, zf + 1.52, zf + 1.6)
    m.box("sheet_rust", -w / 2 - 0.3, w / 2 + 0.3, 6.2, 6.3, zf, zf + 1.75)
    m.box("concrete", w / 2, w / 2 + 0.95, 0.3, 3.5, zf - 3.0, zf + 1.6)


@work("af-townhouse-cluster", "Townhouse cluster", "Four two-storey townhouses sharing party walls in a gated complex: face brick, tiled hipped roofs, a carport each and a boom gate at the entrance.",
      "residential", 2, households=4, zones=["residential"], available="1985")
def townhouse_cluster(m):
    w, d = 15.0, 12.0
    for i in range(4):
        x = -w / 2 + 1.875 + i * 3.75
        block(m, "face_brick" if i % 2 == 0 else "render_cream", 3.7, d - 3.0, 0, 6.2, cx=x, cz=-1.5)
        m.gable_roof("terracotta", x - 1.95, x + 1.95, -d / 2 - 0.3 + 0.0, d / 2 - 3.0 + 0.3, 6.2, 1.5, "z")
        block(m, "paint_grey", 3.2, 3.0, 0, 0.25, cx=x, cz=d / 2 - 1.5)
        m.box("steel", x - 1.5, x + 1.5, 2.3, 2.4, d / 2 - 2.9, d / 2 - 0.1)                       # the carport roof
        for sx in (-1, 1):
            m.box("steel", x + sx * 1.45 - 0.05, x + sx * 1.45 + 0.05, 0, 2.3, d / 2 - 0.2, d / 2 - 0.1)
        m.box("door", x - 0.5, x + 0.5, 0, 2.1, d / 2 - 3.02, d / 2 - 2.98)
        m.box("window", x - 0.7, x + 0.7, 3.5, 4.8, d / 2 - 3.02, d / 2 - 2.97)
    m.box("red_paint", -2.0, 2.0, 0.9, 1.0, d / 2 - 0.05, d / 2 + 0.05)


@work("af-maisonettes", "Maisonette estate block", "A four-storey walk-up of maisonettes with deep balconies, a stair core in the middle and tanks on the flat roof: the housing estates of the East African capitals.",
      "residential", 4, households=12, zones=["residential"], available="1965")
def maisonettes(m):
    w, d = 14.0, 12.0
    block(m, "render_cream", w, d, 0, 13.0)
    for i in range(4):
        m.box("af_paint_lime", -w / 2 - 0.02, w / 2 + 0.02, i * 3.25 + 2.7, i * 3.25 + 3.25, -d / 2 - 0.02, d / 2 + 0.02)
    win_rows(m, w, d, 4, 3.25, sill=0.9, ww=1.2, wh=1.3, sp=3.0, sides=("back", "left", "right"), margin=1.2)
    balconies(m, w, 4, 3.25, depth=1.4, zf=d / 2, mat="concrete_light", ground=False)
    m.box("window", -w / 2 + 1.0, w / 2 - 1.0, 0.9, 2.3, d / 2 - 0.02, d / 2 + 0.05)
    front_door(m, "front", w / 2, d / 2, 0.0, width=1.4, height=2.3, mat="paint_grey")
    parapet(m, w, d, 13.0, "render_cream", h=0.6)
    for x in (-3.0, 0.0, 3.0):
        roof_tank(m, x, -1.0, 13.0, 0.55, 1.0)
    m.box("concrete", -1.2, 1.2, 13.0, 15.0, d / 2 - 3.0, d / 2 - 0.4)                   # the stair head


@work("af-walkup-block", "Walk-up flats", "A five-storey walk-up block of flats with a gallery on the back, washing lines on the balconies and tanks on the flat roof.",
      "residential", 5, households=24, zones=["residential"], available="1960")
def walkup_block(m):
    w, d = 30.0, 13.0
    block(m, "af_paint_yellow", w, d, 0, 16.5)
    for i in range(5):
        m.box("concrete_light", -w / 2 - 0.02, w / 2 + 0.02, i * 3.3 + 3.0, i * 3.3 + 3.3, -d / 2 - 0.02, d / 2 + 0.02)
    win_rows(m, w, d, 5, 3.3, sill=0.9, ww=1.1, wh=1.3, sp=3.0, sides=("front", "left", "right"), margin=1.2)
    balconies(m, w, 5, 3.3, depth=1.3, zf=d / 2, ground=False, every=3.0)
    zb = -d / 2
    for i in range(5):                                                        # access galleries at the back
        y = i * 3.3
        m.box("concrete_light", -w / 2, w / 2, y, y + 0.2, zb - 1.4, zb)
        m.box("iron", -w / 2, w / 2, y + 0.2, y + 1.1, zb - 1.4, zb - 1.36)
    m.box("concrete", 0.0, 3.0, 0, 16.5, zb - 3.0, zb - 1.4)                          # the stair tower
    parapet(m, w, d, 16.5, "concrete_light", h=0.6)
    for x in (-10.0, 0.0, 10.0):
        roof_tank(m, x, 0.0, 16.5, 0.6, 1.2)
    front_door(m, "front", w / 2, d / 2, 0.0, width=1.6, height=2.4, mat="paint_grey")


@work("af-estate-slab", "Estate slab block", "A ten-storey concrete slab block with a lift and stair tower, deep balconies and a banded facade, as built for the new housing estates of the cities after independence.",
      "residential", 10, households=70, zones=["residential"], available="1965", discontinued=None)
def estate_slab(m):
    w, d = 38.0, 13.0
    block(m, "concrete_light", w, d, 0, 31.0)
    for i in range(10):
        m.box("af_paint_blue" if i % 2 else "af_ochre", -w / 2 - 0.02, w / 2 + 0.02, i * 3.1 + 2.4, i * 3.1 + 2.95, -d / 2 - 0.03, d / 2 + 0.03)
    win_rows(m, w, d, 10, 3.1, sill=0.9, ww=1.2, wh=1.3, sp=3.2, sides=("front", "back"), margin=1.4)
    balconies(m, w, 10, 3.1, depth=1.2, zf=d / 2, every=3.2, ground=False, mat="concrete")
    m.box("concrete_dark", -2.5, 2.5, 0, 34.0, -d / 2 - 0.5, d / 2 + 0.5)                      # the lift and stair tower
    m.box("window", -1.0, 1.0, 3.0, 33.0, d / 2 + 0.49, d / 2 + 0.53)
    parapet(m, w, d, 31.0, "concrete_dark", h=0.8)
    front_door(m, "front", w / 2, d / 2, 0.0, width=2.0, height=2.4, mat="paint_grey")


@work("af-apartment-block-14", "Fourteen-storey apartment block", "A 14-storey apartment block with balcony bays, a podium of shops and a plant room on the roof, after the blocks of the big coastal cities.",
      "residential", 14, households=70, jobs=20, zones=["residential"], available="1985")
def apartment_block_14(m):
    w, d = 20.0, 16.0
    block(m, "concrete", w + 0.6, d + 0.6, 0, 4.0)
    m.box("glass", -w / 2 + 1.0, w / 2 - 1.0, 0.5, 3.5, d / 2 + 0.3 - 0.05, d / 2 + 0.3 + 0.03)
    block(m, "render_cream", w, d, 4.0, 43.4)
    for i in range(14):
        y = 4.0 + i * 2.8
        m.box("af_paint_turquoise" if i % 3 == 0 else "concrete_light", -w / 2 - 0.02, w / 2 + 0.02, y + 2.3, y + 2.8, -d / 2 - 0.02, d / 2 + 0.02)
    win_rows(m, w, d, 13, 2.8, sill=0.8, ww=1.2, wh=1.4, sp=3.0, sides=("front", "back", "left", "right"), ground=4.0, margin=1.2)
    balconies(m, w, 13, 2.8, depth=1.4, zf=d / 2, every=5.0, y0=4.0)
    parapet(m, w, d, 43.4, "concrete_light", h=0.8)
    m.box("concrete_dark", -4.0, 4.0, 44.2, 47.5, -3.0, 3.0)
    for x in (-8.0, 8.0):
        roof_tank(m, x, -5.0, 44.2, 0.8, 1.4)
    dish(m, 6.0, 44.2, 5.0)


@work("af-residential-tower-32", "Residential tower, 32 storeys", "A 32-storey residential tower of about 105 m on a podium, with a ribbon of balconies and glazing, after the towers of the harbour districts of the big cities.",
      "residential", 32, households=240, jobs=40, zones=["residential"], available="2008", tower=True)
def residential_tower_32(m):
    w, d = 26.0, 26.0
    block(m, "concrete", w + 6.0, d + 6.0, 0, 5.0)
    m.box("glass", -w / 2 - 2.0, w / 2 + 2.0, 0.6, 4.2, d / 2 + 3.0 - 0.05, d / 2 + 3.0 + 0.03)
    parapet(m, w + 6.0, d + 6.0, 5.0, "concrete", h=0.8)
    block(m, "concrete_light", w, d, 5.0, 104.0)
    band_glass(m, w, d, 33, 3.0, y0=5.0, h=1.5, mat="glass", inset=0.5)
    for i in range(33):
        m.box("af_ochre" if i % 4 == 0 else "concrete", -w / 2 - 0.02, w / 2 + 0.02, 5.0 + i * 3.0 + 2.6, 5.0 + i * 3.0 + 3.0, -d / 2 - 0.02, d / 2 + 0.02)
    for i in range(1, 33):
        m.box("concrete", -w / 2 + 3.0, w / 2 - 3.0, 5.0 + i * 3.0, 5.0 + i * 3.0 + 0.2, d / 2, d / 2 + 1.5)
    block(m, "concrete_dark", 10.0, 10.0, 104.0, 108.0)
    m.box("beacon_red", -0.2, 0.2, 108.0, 108.8, -0.2, 0.2)
    m.beam("steel", (0, 108.0, 0), (0, 112.0, 0), 0.1)


@work("af-point-tower-24", "Residential tower, 24 storeys", "A 24-storey point block of about 78 m with a stepped crown and a ribbon of balconies and glazing.",
      "residential", 24, households=120, zones=["residential"], available="1995", tower=True)
def point_tower_24(m):
    w, d = 21.0, 21.0
    block(m, "render_cream", w, d, 0, 74.0)
    for i in range(24):
        y = i * 3.05
        m.box("af_paint_turquoise" if i % 6 == 5 else "concrete_light", -w / 2 - 0.02, w / 2 + 0.02, y + 2.6, y + 3.05, -d / 2 - 0.02, d / 2 + 0.02)
    band_glass(m, w, d, 24, 3.05, y0=0.0, h=1.6, mat="window", inset=0.4)
    balconies(m, w, 24, 3.05, depth=1.5, zf=d / 2, every=7.0, ground=False, mat="concrete")
    block(m, "concrete_dark", 12.0, 12.0, 74.0, 78.0)
    m.box("beacon_red", -0.2, 0.2, 78.0, 78.8, -0.2, 0.2)
    front_door(m, "front", w / 2, d / 2, 0.0, width=2.4, height=2.6, mat="paint_grey")



# =============================================================================
# Shops, offices, towers, mixed use, industry
# =============================================================================

def shop_fronts(m, w, d, y0, n, h=2.6, mats=("af_paint_yellow", "af_paint_blue", "red_paint", "af_green", "af_paint_pink")):
    """Shop doors with painted signboards (no text) and shutters, in a row along the front."""
    for i in range(n):
        x0 = -w / 2 + 0.3 + i * (w - 0.6) / n
        x1 = -w / 2 + 0.3 + (i + 1) * (w - 0.6) / n - 0.2
        m.facade_box("paint_grey", "front", w / 2, d / 2, x0, x1, y0, y0 + h, 0.08)
        m.facade_box("glass", "front", w / 2, d / 2, x0 + 0.25, x1 - 0.25, y0 + 0.2, y0 + h - 0.4, 0.12)
        m.facade_box(mats[i % len(mats)], "front", w / 2, d / 2, x0 - 0.05, x1 + 0.05, y0 + h + 0.05, y0 + h + 0.65, 0.16)


@work("af-lockup-shops", "Lock-up shops", "A two-storey row of lock-up shops under a corrugated roof, each with a roller shutter and a hand-painted signboard, and rooms for the traders above.",
      "commercial", 2, jobs=20, zones=["commercial"], available="1950")
def lockup_shops(m):
    w, d = 18.0, 12.0
    plinth(m, w, d)
    block(m, "render_cream", w, d, 0.3, 7.0)
    shop_fronts(m, w, d, 0.3, 4)
    m.box("concrete", -w / 2 - 0.1, w / 2 + 0.1, 3.4, 3.6, -d / 2, d / 2 + 1.3)
    for i in range(7):
        m.box("timber_dark", -w / 2 + i * w / 6 - 0.07, -w / 2 + i * w / 6 + 0.07, 0.3, 3.4, d / 2 + 1.2, d / 2 + 1.3)
    win_rows(m, w, d, 1, 3.0, sill=0.9, ww=1.1, wh=1.3, sp=3.4, sides=("front", "back"), ground=3.6, margin=1.4)
    sheet_roof(m, w, d, 7.0, 1.4, "sheet_blue", "x", over=0.4)


@work("af-general-store", "General store", "A trading store with a wide veranda, a pitched tin roof, painted advertisement boards on its walls and a storeroom behind, with the owner's rooms above.",
      "commercial", 2, jobs=10, zones=["commercial"], available="1900")
def general_store(m):
    w, d = 13.0, 14.0
    block(m, "af_paint_yellow", w, d - 2.0, 0, 6.2, cz=-1.0)
    m.gable_roof("sheet_rust", -w / 2 - 0.4, w / 2 + 0.4, -d / 2 - 0.3, d / 2 - 2.0 + 0.1, 6.2, 2.2, "x")
    m.box("concrete_light", -w / 2, w / 2, 0, 0.2, d / 2 - 2.0, d / 2)
    for i in range(6):
        m.box("timber_dark", -w / 2 + 0.2 + i * (w - 0.4) / 5 - 0.08, -w / 2 + 0.2 + i * (w - 0.4) / 5 + 0.08, 0.2, 3.1, d / 2 - 0.2, d / 2 - 0.04)
    m.taper("sheet_rust", w + 0.6, w + 0.6, 3.1, 3.5, d / 2 - 2.1, d / 2 + 0.2, d / 2 - 2.1, d / 2 + 0.1)
    m.facade_box("door", "front", w / 2, d / 2 - 1.0, -0.8, 0.8, 0.0, 2.3, 0.1)
    m.facade_box("glass", "front", w / 2, d / 2 - 1.0, 2.0, 5.0, 0.9, 2.2, 0.1)
    m.facade_box("glass", "front", w / 2, d / 2 - 1.0, -5.0, -2.0, 0.9, 2.2, 0.1)
    m.facade_box("red_paint", "front", w / 2, d / 2 - 1.0, -4.5, 4.5, 3.9, 5.4, 0.12)                    # the signboard
    m.facade_box("poster", "left", w / 2, d / 2, -4.0, 0.0, 1.0, 3.4, 0.05)
    win_rows(m, w, d - 2.0, 1, 3.0, sill=0.9, ww=1.0, wh=1.1, sp=3.0, sides=("left", "right"), ground=3.2, margin=1.4)


@work("af-neighbourhood-mall", "Neighbourhood shopping centre", "A single-level strip mall with a supermarket anchor, a row of shops under a canopy and its parking on the roof deck, the weekend centre of a suburb.",
      "commercial", 2, jobs=180, visitors=300, zones=["commercial"], available="1975")
def neighbourhood_mall(m):
    w, d = 38.0, 26.0
    block(m, "render_cream", w, d, 0, 8.0)
    parapet(m, w, d, 8.0, "concrete_light", h=0.9)
    block(m, "af_paint_blue", 14.0, 0.5, 4.0, 7.6, cx=-w / 2 + 8.0, cz=d / 2 + 0.2)                          # the anchor's sign board
    m.facade_box("glass", "front", w / 2, d / 2, -w / 2 + 2.0, -w / 2 + 14.0, 0.2, 3.6, 0.1)
    shop_fronts(m, w - 17.0, d, 0.2, 5, h=3.0)
    m.taper("concrete_light", w, w, 3.9, 4.1, d / 2, d / 2 + 3.0, d / 2, d / 2 + 3.0)
    for i in range(10):
        m.box("steel", -w / 2 + 0.3 + i * (w - 0.6) / 9 - 0.1, -w / 2 + 0.3 + i * (w - 0.6) / 9 + 0.1, 0, 3.9, d / 2 + 2.8, d / 2 + 3.0)
    m.box("paint_grey", -2.0, 2.0, 8.0, 10.2, d / 2 - 6.0, d / 2 - 2.0)
    m.box("af_paint_blue", -w / 2 + 3.0, -w / 2 + 11.0, 10.2, 11.6, d / 2 - 0.5, d / 2 - 0.3)
    m.box("steel", -w / 2 + 3.4, -w / 2 + 3.5, 8.0, 12.0, d / 2 - 0.45, d / 2 - 0.35)
    m.box("steel", -w / 2 + 10.5, -w / 2 + 10.6, 8.0, 12.0, d / 2 - 0.45, d / 2 - 0.35)
    m.box("af_paint_blue", -w / 2 + 3.0, -w / 2 + 11.0, 11.6, 12.2, d / 2 - 0.5, d / 2 - 0.3)


@work("af-shopping-centre", "Shopping centre", "A two-level enclosed mall of about 40 shops with a glazed entrance atrium, a tall anchor store at one end and a cinema box on the roof.",
      "commercial", 2, jobs=450, visitors=1200, zones=["commercial"], available="1980")
def shopping_centre(m):
    w, d = 38.0, 34.0
    block(m, "render_cream", w, d, 0, 11.0)
    m.box("concrete_light", -w / 2 - 0.1, w / 2 + 0.1, 5.4, 5.7, -d / 2 - 0.1, d / 2 + 0.1)
    parapet(m, w, d, 11.0, "concrete_light", h=1.0)
    m.box("glass", -6.0, 6.0, 0.2, 10.0, d / 2 - 0.1, d / 2 + 0.3)                                       # the glazed atrium
    m.taper("glass", 12.4, 12.4, 10.0, 12.2, d / 2 - 0.2, d / 2 + 0.4, d / 2 - 0.2, d / 2 + 0.1)
    m.box("af_paint_blue", -w / 2, -w / 2 + 11.0, 0.2, 10.8, d / 2 - 0.1, d / 2 + 0.4)
    m.box("af_paint_blue", -w / 2 + 2.0, -w / 2 + 9.0, 7.0, 9.5, d / 2 + 0.4, d / 2 + 0.45)
    for i in range(10):
        x = -w / 2 + 13.0 + i * 1.6
        if x < -7.0 or x > 7.0:
            m.box("window", x - 0.6, x + 0.6, 1.2, 4.0, d / 2 - 0.02, d / 2 + 0.05)
    block(m, "concrete_dark", 14.0, 12.0, 12.0, 17.0, cx=w / 2 - 8.0, cz=-d / 2 + 8.0)                       # the cinema box
    roof_tank(m, 4.0, -d / 2 + 5.0, 11.0, 0.7, 1.2)


@work("af-hotel", "Business hotel", "A six-storey hotel with balconies on the front, a porte-cochère and a pool terrace on the podium roof, in the city centres.",
      "commercial", 6, jobs=80, visitors=200, zones=["commercial"], available="1975")
def hotel(m):
    w, d = 24.0, 15.0
    block(m, "concrete_light", w, d, 0, 4.0)
    block(m, "render_cream", w - 4.0, d - 3.0, 4.0, 22.0, cz=-1.5)
    for i in range(5):
        y = 4.0 + i * 3.6
        m.box("af_ochre", -w / 2 + 1.9, w / 2 - 1.9, y + 3.2, y + 3.6, -d / 2 - 0.02, d / 2 - 2.98)
    win_rows(m, w - 4.0, d - 3.0, 5, 3.6, sill=0.8, ww=1.2, wh=1.5, sp=3.0, sides=("front", "back"), ground=4.0, margin=1.4)
    for sx in (-1, 1):
        win_rows(m, w - 4.0, d - 3.0, 5, 3.6, sill=0.8, ww=1.2, wh=1.5, sp=3.0, sides=("left",) if sx < 0 else ("right",), ground=4.0, margin=1.4)
    m.box("glass", -9.0, 9.0, 0.3, 3.4, d / 2 - 0.1, d / 2 + 0.05)
    m.taper("concrete", 14.0, 14.0, 3.6, 4.0, d / 2 - 0.1, d / 2 + 5.0, d / 2 - 0.1, d / 2 + 5.0)
    for sx in (-1, 1):
        m.box("concrete_dark", sx * 6.5 - 0.25, sx * 6.5 + 0.25, 0, 3.6, d / 2 + 4.4, d / 2 + 4.9)
    parapet(m, w - 4.0, d - 3.0, 22.0, "concrete_light", h=0.8, cz=-1.5)
    m.box("water", -w / 2 + 3.0, -w / 2 + 11.0, 4.0, 4.1, d / 2 - 6.0, d / 2 - 1.5)
    block(m, "af_ochre", 12.0, 5.0, 22.0, 24.5, cx=0.0, cz=-5.0)


@work("af-department-store", "Department store", "A four-storey department store with a long glazed ground floor, painted bands and a roof-top sign frame, the shop of a city centre.",
      "commercial", 4, jobs=250, visitors=500, zones=["commercial"], available="1930")
def department_store(m):
    w, d = 30.0, 25.0
    block(m, "concrete_light", w, d, 0, 17.0)
    m.box("glass", -w / 2 + 0.8, w / 2 - 0.8, 0.3, 3.8, d / 2 - 0.02, d / 2 + 0.1)
    for i in range(1, 4):
        m.box("af_paint_blue" if i % 2 else "af_ochre", -w / 2 - 0.02, w / 2 + 0.02, i * 4.2 + 3.5, i * 4.2 + 4.2, -d / 2 - 0.02, d / 2 + 0.05)
    win_rows(m, w, d, 3, 4.2, sill=0.9, ww=1.6, wh=1.6, sp=3.4, sides=("front", "back"), ground=4.2, margin=1.4)
    m.taper("awning_red", w - 1.0, w - 1.0, 4.0, 4.3, d / 2 - 0.1, d / 2 + 1.8, d / 2 - 0.1, d / 2 + 1.5)
    parapet(m, w, d, 17.0, "concrete", h=0.9)
    for i in range(7):
        m.box("steel", -9.0 + i * 3.0 - 0.05, -9.0 + i * 3.0 + 0.05, 17.9, 20.4, d / 2 - 1.5, d / 2 - 1.4)
    m.box("red_paint", -9.5, 9.5, 18.0, 20.5, d / 2 - 1.6, d / 2 - 1.4)


@work("af-office-block-6", "Office block, six storeys", "A six-storey office block with a banded facade and a recessed entrance, the standard small office building of the commercial districts.",
      "office", 6, jobs=220, zones=["commercial"], available="1970")
def office_block_6(m):
    w, d = 26.0, 16.0
    block(m, "concrete_light", w, d, 0, 21.0)
    band_glass(m, w, d, 6, 3.5, y0=0.0, h=1.7, mat="window", inset=0.3, sides=("front", "back"))
    win_rows(m, w, d, 6, 3.5, sill=0.9, ww=1.3, wh=1.6, sp=3.0, sides=("left", "right"), margin=1.5)
    for i in range(6):
        m.box("concrete", -w / 2 - 0.05, w / 2 + 0.05, i * 3.5 + 2.7, i * 3.5 + 3.0, d / 2 - 0.1, d / 2 + 0.7)
    m.box("glass", -3.0, 3.0, 0.2, 3.0, d / 2 - 0.1, d / 2 + 0.05)
    parapet(m, w, d, 21.0, "concrete", h=0.8)
    m.box("concrete_dark", -3.0, 3.0, 21.0, 24.0, -3.0, 3.0)
    dish(m, 6.0, 21.0, 4.0)


@work("af-office-block-8", "Office block, seven storeys", "A seven-storey office block with a glazed ribbon facade and a podium of shops, with a lift core projecting from the back.",
      "office", 7, jobs=320, zones=["commercial"], available="1980")
def office_block_8(m):
    w, d = 24.0, 15.0
    block(m, "concrete", w + 0.6, d + 0.6, 0, 4.0)
    m.box("glass", -w / 2 + 1.0, w / 2 - 1.0, 0.4, 3.4, d / 2 + 0.3 - 0.02, d / 2 + 0.35)
    block(m, "concrete_light", w, d, 4.0, 23.8)
    band_glass(m, w, d, 6, 3.3, y0=4.0, h=1.9, mat="glass", inset=0.3)
    m.box("concrete_dark", -3.0, 3.0, 0, 24.9, -d / 2 - 3.0, -d / 2)
    parapet(m, w, d, 23.8, "concrete_dark", h=0.7)
    for x in (-6.0, 4.0):
        m.box("paint_grey", x, x + 3.0, 23.8, 24.9, -2.0, 2.0)


@work("af-office-midrise-8", "Mid-rise office, eight storeys", "An eight-storey office building for a town-centre plot, with a ribbon of windows, a coloured corner stair and an entrance canopy.",
      "office", 8, jobs=120, households=12, zones=["mixed"], available="1985")
def office_midrise_8(m):
    w, d = 15.0, 13.0
    block(m, "render_cream", w, d, 0, 28.0)
    band_glass(m, w, d, 8, 3.5, y0=0.0, h=1.6, mat="glass", inset=0.4, sides=("front", "left", "right"))
    m.box("af_paint_turquoise", -w / 2 - 0.05, -w / 2 + 2.0, 0, 29.0, d / 2 - 0.05, d / 2 + 0.05)
    m.taper("concrete", 6.0, 6.0, 3.2, 3.5, d / 2, d / 2 + 2.5, d / 2, d / 2 + 2.5, cx=1.5)
    parapet(m, w, d, 28.0, "concrete_light", h=0.8)
    roof_tank(m, 3.0, -4.0, 28.0, 0.6, 1.0)


@work("af-office-tower-30", "Office tower, 30 storeys", "A 30-storey office tower of about 118 m with a stepped crown and an aerial: the high-rise of a business district.",
      "office", 30, jobs=3600, zones=["commercial"], available="1975", tower=True)
def office_tower_30(m):
    w, d = 32.0, 32.0
    block(m, "concrete", w + 6.0, d + 6.0, 0, 6.0)
    m.box("glass", -10.0, 10.0, 0.5, 5.0, d / 2 + 3.0 - 0.02, d / 2 + 3.05)
    block(m, "concrete_light", w, d, 6.0, 114.0)
    band_glass(m, w, d, 30, 3.6, y0=6.0, h=2.1, mat="window", inset=0.4)
    block(m, "concrete_dark", 18.0, 18.0, 114.0, 120.0)
    m.beam("steel", (0, 120.0, 0), (0, 134.0, 0), 0.2)
    m.box("beacon_red", -0.25, 0.25, 134.0, 134.9, -0.25, 0.25)


@work("af-glass-tower-45", "Glass tower, 45 storeys", "A 45-storey glass tower of about 180 m, tapering in three setbacks to a crown with a lit spire, the landmark of the business district's skyline.",
      "office", 45, jobs=7000, zones=["commercial"], available="2005", tower=True)
def glass_tower_45(m):
    w, d = 38.0, 38.0
    block(m, "glass", w, d, 0, 60.0)
    block(m, "glass", w - 6.0, d - 6.0, 60.0, 120.0)
    block(m, "glass", w - 12.0, d - 12.0, 120.0, 168.0)
    for k in range(0, 45, 3):
        y = k * 3.7
        ww = w - (0 if y < 60 else 6.0 if y < 120 else 12.0)
        m.box("paint_silver", -ww / 2 - 0.02, ww / 2 + 0.02, y, y + 0.35, -ww / 2 - 0.02, ww / 2 + 0.02)
    m.frustum("paint_silver", 0, 0, 7.0, 2.0, 168.0, 178.0, seg=4)
    m.beam("steel", (0, 178.0, 0), (0, 196.0, 0), 0.25)
    m.box("beacon_red", -0.3, 0.3, 196.0, 197.0, -0.3, 0.3)


# --- Mixed use -------------------------------------------------------------------

@work("af-shophouse-row", "Shophouse row", "A row of three-storey shophouses: shops under a shared arcade of columns, flats above with balconies, and painted party walls in different colours.",
      "residential", 3, households=4, jobs=12, zones=["mixed"], available="1920")
def shophouse_row(m):
    w, d = 14.0, 11.0
    for i, mat in enumerate(("af_paint_pink", "af_paint_lime", "af_paint_turquoise", "af_paint_yellow")):
        x0 = -w / 2 + i * w / 4
        m.box(mat, x0 + 0.02, x0 + w / 4 - 0.02, 0, 10.0, -d / 2, d / 2)
        m.box("concrete_light", x0, x0 + w / 4, 10.0, 10.5, -d / 2 - 0.1, d / 2 + 0.2)
    win_rows(m, w, d, 2, 3.0, sill=0.9, ww=0.9, wh=1.3, sp=3.5, sides=("front", "back"), ground=3.6, margin=0.8, shutters="timber_dark")
    m.box("concrete", -w / 2, w / 2, 3.4, 3.7, d / 2 - 0.1, d / 2 + 1.6)
    for i in range(5):
        m.box("concrete_light", -w / 2 + 0.2 + i * (w - 0.4) / 4 - 0.15, -w / 2 + 0.2 + i * (w - 0.4) / 4 + 0.15, 0, 3.4, d / 2 + 1.3, d / 2 + 1.6)
    for i in range(4):
        x = -w / 2 + 0.9 + i * w / 4 + 0.7
        m.box("paint_grey", x - 0.8, x + 0.8, 0.0, 2.6, d / 2 - 0.02, d / 2 + 0.05)
    m.box("concrete", -w / 2, w / 2, 6.6, 6.8, d / 2, d / 2 + 1.0)
    m.box("iron", -w / 2, w / 2, 6.8, 7.7, d / 2 + 0.96, d / 2 + 1.0)
    m.gable_roof("sheet_rust", -w / 2 - 0.1, w / 2 + 0.1, -d / 2 - 0.2, d / 2 + 0.2, 10.5, 0.9, "x")


@work("af-colonial-arcade", "Colonial arcade block", "A three-storey block with a street arcade of arches on the ground floor, shuttered upper windows, wrought balconies and a hipped tile roof, as in the old centres of Maputo, Luanda and Dakar.",
      "residential", 3, households=6, jobs=20, zones=["mixed"], available="1900")
def colonial_arcade(m):
    w, d = 18.0, 13.0
    block(m, "render_ochre", w, d, 0, 12.0)
    for i in range(6):
        x = -w / 2 + 1.5 + i * 3.0
        m.box("paint_black", x - 1.0, x + 1.0, 0, 3.2, d / 2 - 0.5, d / 2 + 0.02)
        m.box("render_ochre", x - 1.2, x - 1.0, 0, 3.4, d / 2 - 0.3, d / 2 + 0.3)
        m.box("trim_white", x - 1.0, x + 1.0, 3.2, 3.5, d / 2 - 0.3, d / 2 + 0.3)
    m.box("render_ochre", -w / 2 - 0.1, w / 2 + 0.1, 3.5, 3.9, d / 2 - 0.5, d / 2 + 0.3)
    win_rows(m, w, d, 2, 4.0, sill=0.9, ww=0.95, wh=1.9, sp=3.0, sides=("front", "back"), ground=4.0, margin=1.5, shutters="shutter_green")
    balconies(m, w, 3, 4.0, depth=0.9, zf=d / 2 + 0.3, every=3.0, ground=False, mat="concrete_light", y0=0.0)
    m.box("trim_white", -w / 2 - 0.1, w / 2 + 0.1, 11.8, 12.1, -d / 2 - 0.1, d / 2 + 0.3)
    m.gable_roof("terracotta", -w / 2 - 0.5, w / 2 + 0.5, -d / 2 - 0.5, d / 2 + 0.5, 12.0, 2.4, "x", hip=3.0)


@work("af-flats-over-lockups", "Flats over lock-up shops", "A four-storey block of flats over a row of lock-up shops with roller shutters, an open stair to the back and satellite dishes on the balconies.",
      "residential", 4, households=12, jobs=15, zones=["residential", "mixed"], available="1975")
def flats_over_lockups(m):
    w, d = 16.0, 12.0
    block(m, "concrete_light", w, d, 0, 14.0)
    for i in range(1, 4):
        m.box("af_paint_blue" if i == 2 else "af_ochre", -w / 2 - 0.02, w / 2 + 0.02, i * 3.5 + 2.9, i * 3.5 + 3.5, -d / 2 - 0.02, d / 2 + 0.02)
    shop_fronts(m, w, d, 0.0, 4, h=2.8)
    win_rows(m, w, d, 3, 3.5, sill=0.9, ww=1.1, wh=1.3, sp=2.9, sides=("front", "back"), ground=3.5, margin=1.3)
    balconies(m, w, 4, 3.5, depth=1.2, zf=d / 2, every=4.0, ground=False, mat="concrete")
    for k in range(3):
        dish(m, -w / 2 + 2.0 + k * 4.0, 3.5 * (k + 1) + 1.0, d / 2 + 1.1, 0.3)
    parapet(m, w, d, 14.0, "concrete_light", h=0.6)
    m.box("concrete", w / 2, w / 2 + 1.0, 0, 11.0, -d / 2, -d / 2 + 3.0)
    roof_tank(m, 0.0, -2.0, 14.0, 0.6, 1.0)


@work("af-courtyard-mixed", "Courtyard shophouses", "A two-storey courtyard block of shops and rooms round a central yard, with mud-render walls, timber balconies and flat roofs with parapets, after the market towns of the Sahel and the Horn.",
      "residential", 2, households=6, jobs=15, zones=["mixed"], available="1850")
def courtyard_mixed(m):
    w, d = 18.0, 16.0
    for (cx, cz, ww, dd) in ((0.0, d / 2 - 2.5, w, 5.0), (0.0, -d / 2 + 2.5, w, 5.0), (-w / 2 + 2.5, 0.0, 5.0, d - 10.0), (w / 2 - 2.5, 0.0, 5.0, d - 10.0)):
        m.box("mud_pale", cx - ww / 2, cx + ww / 2, 0, 7.6, cz - dd / 2, cz + dd / 2)
        m.box("mud_brick", cx - ww / 2, cx + ww / 2, 7.6, 8.1, cz - dd / 2, cz + dd / 2)
    m.cbox("red_earth", 0, 0, w - 10.0, d - 10.0, 0, 0.06)
    shop_fronts(m, w, d, 0.0, 4, h=2.6, mats=("af_green", "af_paint_blue", "af_ochre"))
    m.box("timber", -w / 2 + 0.5, w / 2 - 0.5, 3.8, 4.0, d / 2, d / 2 + 1.1)
    for i in range(6):
        x = -w / 2 + 0.7 + i * (w - 1.4) / 5
        m.box("timber_dark", x - 0.05, x + 0.05, 4.0, 5.0, d / 2 + 1.0, d / 2 + 1.1)
    m.box("timber_dark", -w / 2 + 0.5, w / 2 - 0.5, 5.0, 5.12, d / 2 + 0.98, d / 2 + 1.1)
    for i in range(6):                                          # toron: the timber beams that stick out of a mud wall
        x = -w / 2 + 1.5 + i * 3.0
        m.box("timber_dark", x - 0.07, x + 0.07, 6.5, 6.65, d / 2 - 0.0, d / 2 + 0.55)
    win_rows(m, w, d, 1, 3.8, sill=0.9, ww=0.7, wh=1.0, sp=3.0, sides=("front", "back"), ground=3.8, margin=1.5, mat="window")


# --- Industry and logistics -----------------------------------------------------------

@work("af-warehouse", "Warehouse", "A steel portal-frame warehouse with a low-pitched corrugated roof, loading docks with roller doors and a yard for lorries.",
      "industrial", 1, jobs=40, zones=["industrial"], available="1960")
def warehouse(m):
    w, d = 40.0, 25.0
    block(m, "sheet_grey", w, d, 0, 8.0)
    m.gable_roof("sheet_blue", -w / 2 - 0.3, w / 2 + 0.3, -d / 2 - 0.3, d / 2 + 0.3, 8.0, 1.8, "x")
    for i in range(5):
        x = -w / 2 + 4.0 + i * 8.0
        m.facade_box("paint_grey", "front", w / 2, d / 2, x - 1.8, x + 1.8, 1.1, 5.0, 0.12)
        m.box("concrete_dark", x - 2.0, x + 2.0, 0, 1.1, d / 2, d / 2 + 1.5)
    m.facade_box("window", "front", w / 2, d / 2, -w / 2 + 1.0, w / 2 - 1.0, 6.0, 6.8, 0.06)


@work("af-jua-kali-workshops", "Informal workshops", "A yard of metalworkers', mechanics' and carpenters' workshops under lean-to sheet roofs, with stacks of tyres, drums and half-finished work in front.",
      "industrial", 1, jobs=40, zones=["industrial"], available="1980")
def jua_kali_workshops(m):
    w, d = 24.0, 14.0
    m.cbox("red_earth", 0, 0, w, d, 0, 0.05)
    for i in range(4):
        x = -w / 2 + 3.0 + i * 6.0
        mats = ("sheet_blue", "sheet_rust", "sheet_green", "sheet_grey")
        m.box("sheet_grey", x - 2.8, x + 2.8, 0, 3.0, -d / 2, -d / 2 + 0.1)
        m.box("sheet_grey", x - 2.8, x - 2.7, 0, 3.0, -d / 2, -d / 2 + 6.0)
        m.box("sheet_grey", x + 2.7, x + 2.8, 0, 3.0, -d / 2, -d / 2 + 6.0)
        m.taper(mats[i], 5.8, 5.8, 3.0, 3.35, -d / 2 - 0.3, -d / 2 + 6.4, -d / 2 - 0.3, -d / 2 + 5.4, cx=x)
        for s in (-1, 1):
            m.box("timber_dark", x + s * 2.7 - 0.06, x + s * 2.7 + 0.06, 0, 3.0, -d / 2 + 6.3, -d / 2 + 6.42)
    for i in range(6):
        m.frustum("tyre", -w / 2 + 2.0 + i * 3.6, d / 2 - 2.0, 0.5, 0.5, 0, 0.3 + (i % 3) * 0.3, seg=8)
    for i in range(4):
        m.frustum("af_rust", 2.0 + i * 1.0, d / 2 - 3.5, 0.3, 0.3, 0, 0.9, seg=8)
    m.box("steel", -w / 2 + 6.0, -w / 2 + 9.0, 0, 1.0, d / 2 - 5.0, d / 2 - 4.2)


@work("af-agro-processing", "Agro-processing plant", "A hall for cleaning, ginning and bagging cocoa, cashew, cotton or grain, with a row of silos, a drying yard and a chimney, set where the farms meet the road.",
      "industrial", 1, jobs=120, zones=["industrial"], available="1965")
def agro_processing(m):
    block(m, "concrete_light", 30.0, 22.0, 0, 9.0, cx=-7.5, cz=-4.0)
    m.gable_roof("sheet_green", -22.8, 7.8, -15.3, 7.3, 9.0, 2.2, "x")
    for i in range(4):
        m.frustum("paint_silver", 12.0 + i * 3.6, -9.0, 1.7, 1.7, 0, 12.0, seg=10)
        m.frustum("paint_grey", 12.0 + i * 3.6, -9.0, 1.7, 0.4, 12.0, 13.4, seg=10)
    m.box("concrete_dark", 10.0, 24.0, 12.0, 12.8, -10.5, -7.5)
    m.frustum("brick_red", -19.0, -12.0, 0.9, 0.6, 0, 14.0, seg=8)
    m.cbox("red_earth", 8.0, 9.0, 28.0, 10.0, 0.0, 0.08)
    for i in range(5):                                                  # beans drying on the yard
        m.box("maize", -4.0 + i * 5.2, -1.6 + i * 5.2, 0.08, 0.2, 5.0, 12.0)
    m.box("paint_grey", -17.0, -13.0, 0, 4.2, 6.9, 7.4)


@work("af-light-factory", "Sawtooth factory", "A single-storey garment and light-goods factory with a sawtooth roof of corrugated sheet, a loading dock and a small office wing at the front.",
      "industrial", 1, jobs=200, zones=["industrial"], available="1965")
def light_factory(m):
    w, d = 50.0, 30.0
    block(m, "concrete_light", w, d - 6.0, 0, 7.0, cz=-3.0)
    for i in range(8):
        x0 = -w / 2 + i * w / 8
        zb, zf = -d / 2, d / 2 - 6.0
        m.solid("sheet_grey", [(x0, 7.0, zb), (x0 + w / 8, 7.0, zb), (x0 + w / 8, 7.0, zf), (x0, 7.0, zf), (x0, 9.2, zb), (x0, 9.2, zf)],
                [(0, 1, 2, 3), (0, 3, 5, 4), (1, 2, 5, 4), (0, 1, 4), (3, 2, 5)])
        m.box("glass", x0 - 0.02, x0 + 0.02, 7.1, 9.1, zb + 0.5, zf - 0.5)
    block(m, "render_cream", 22.0, 6.0, 0, 5.0, cx=-w / 2 + 11.0, cz=d / 2 - 3.0)
    m.facade_box("glass", "front", w / 2, d / 2, -w / 2 + 2.0, -w / 2 + 20.0, 1.0, 3.6, 0.08)
    m.box("sheet_blue", -w / 2 - 0.2, -w / 2 + 22.2, 5.0, 5.3, d / 2 - 6.2, d / 2 + 0.3)
    for i in range(4):
        m.box("paint_grey", 4.0 + i * 8.0, 9.0 + i * 8.0, 0, 4.0, d / 2 - 6.02, d / 2 - 5.9)
        m.box("concrete_dark", 4.0 + i * 8.0, 9.0 + i * 8.0, 0, 1.2, d / 2 - 6.0, d / 2 - 4.5)



# =============================================================================
# Services
# =============================================================================

def classroom_block(m, cx, cz, w, d, wall="render_cream", roof="sheet_blue", along="x", rise=1.2, verandah=True):
    m.box(wall, cx - w / 2, cx + w / 2, 0, 3.2, cz - d / 2, cz + d / 2)
    m.gable_roof(roof, cx - w / 2 - 0.4, cx + w / 2 + 0.4, cz - d / 2 - 0.4, cz + d / 2 + 0.4, 3.2, rise, along)
    n = max(2, int(w // 3))
    for i in range(n):
        x = cx - w / 2 + (i + 0.5) * w / n
        m.box("window", x - 0.6, x + 0.6, 1.0, 2.3, cz + d / 2 - 0.02, cz + d / 2 + 0.04)
        m.box("window", x - 0.6, x + 0.6, 1.0, 2.3, cz - d / 2 - 0.04, cz - d / 2 + 0.02)
    if verandah:
        m.box("concrete_light", cx - w / 2, cx + w / 2, 0, 0.15, cz + d / 2, cz + d / 2 + 1.8)
        for i in range(n + 1):
            x = cx - w / 2 + i * w / n
            m.box("steel", x - 0.05, x + 0.05, 0.15, 2.8, cz + d / 2 + 1.65, cz + d / 2 + 1.75)
        m.box(roof, cx - w / 2 - 0.1, cx + w / 2 + 0.1, 2.8, 2.95, cz + d / 2 - 0.1, cz + d / 2 + 1.9)


def flagpole(m, x, z, h=7.0):
    m.beam("steel", (x, 0, z), (x, h, z), 0.08)
    m.box("af_green", x, x + 1.2, h - 0.8, h - 0.1, z - 0.02, z + 0.02)


@work("af-primary-school", "Primary school", "Three single-storey classroom blocks round a swept yard under corrugated roofs, with a covered walkway, a flagpole and a water tank.",
      "service", 1, jobs=40, visitors=300, available="1920")
def primary_school(m):
    classroom_block(m, 0.0, -8.0, 24.0, 7.0, roof="sheet_blue")
    classroom_block(m, -12.5, 2.0, 7.0, 14.0, roof="sheet_blue", along="z")
    classroom_block(m, 12.5, 2.0, 7.0, 14.0, roof="sheet_blue", along="z")
    m.cbox("red_earth", 0, 3.0, 18.0, 10.0, 0, 0.04)
    flagpole(m, 0.0, 5.0, 8.0)
    roof_tank(m, 9.0, -13.0, 0.0, 0.8, 1.6)


@work("af-secondary-school", "Secondary school", "A two-storey school of face-brick blocks round a courtyard, with a covered stair, tiled hipped roofs and a sports field wall.",
      "service", 2, jobs=70, visitors=900, available="1950")
def secondary_school(m):
    for (cx, cz, w, d) in ((0.0, -9.0, 30.0, 10.0), (-10.0, 3.0, 10.0, 14.0), (10.0, 3.0, 10.0, 14.0)):
        m.box("face_brick", cx - w / 2, cx + w / 2, 0, 7.0, cz - d / 2, cz + d / 2)
        m.gable_roof("terracotta", cx - w / 2 - 0.4, cx + w / 2 + 0.4, cz - d / 2 - 0.4, cz + d / 2 + 0.4, 7.0, 1.6, "x" if w > d else "z", hip=1.5)
        for k in range(2):
            n = max(2, int(max(w, d) // 3))
            for i in range(n):
                p = -max(w, d) / 2 + (i + 0.5) * max(w, d) / n
                if w > d:
                    m.box("window", cx + p - 0.6, cx + p + 0.6, 1.0 + k * 3.4, 2.4 + k * 3.4, cz + d / 2 - 0.02, cz + d / 2 + 0.04)
                else:
                    m.box("window", cx - w / 2 - 0.04, cx - w / 2 + 0.02, 1.0 + k * 3.4, 2.4 + k * 3.4, cz + p - 0.6, cz + p + 0.6)
                    m.box("window", cx + w / 2 - 0.02, cx + w / 2 + 0.04, 1.0 + k * 3.4, 2.4 + k * 3.4, cz + p - 0.6, cz + p + 0.6)
    m.cbox("red_earth", 0, 3.0, 10.0, 14.0, 0, 0.04)
    m.box("concrete_light", -15.0, 15.0, 3.4, 3.6, -3.9, -3.0)
    flagpole(m, 0.0, 5.0, 9.0)


@work("af-clinic", "Health clinic", "A single-storey whitewashed clinic with a shaded waiting veranda, a corrugated roof and a painted cross on the gable, with a generator shed and a water tank beside it.",
      "service", 1, jobs=25, visitors=80, available="1930")
def clinic(m):
    w, d = 20.0, 12.0
    block(m, "whitewash", w, d, 0, 3.4)
    m.gable_roof("sheet_green", -w / 2 - 0.5, w / 2 + 0.5, -d / 2 - 0.5, d / 2 + 0.5, 3.4, 1.8, "x")
    veranda(m, -w / 2 + 1.0, w / 2 - 1.0, d / 2, 2.6, 2.9)
    win_rows(m, w, d, 1, 3.2, sill=1.0, ww=1.1, wh=1.2, sp=3.0, sides=("front", "back", "left", "right"), margin=1.2, frame="iron")
    front_door(m, "front", w / 2, d / 2, 0.0, width=1.4, height=2.2, mat="af_green")
    m.facade_box("af_green", "front", w / 2, d / 2, -0.15, 0.15, 3.5, 5.0, 0.1)
    m.facade_box("af_green", "front", w / 2, d / 2, -0.6, 0.6, 4.05, 4.35, 0.1)
    block(m, "concrete_light", 3.0, 3.0, 0, 2.4, cx=w / 2 + 2.0, cz=-2.0)
    m.gable_roof("sheet_grey", w / 2 + 0.2, w / 2 + 3.8, -3.8, -0.2, 2.4, 0.7, "z")
    roof_tank(m, -w / 2 - 1.5, -3.0, 0.0, 0.7, 1.5)


@work("af-district-hospital", "District hospital", "A hospital of pavilions: a three-storey ward block and an outpatients wing joined by covered walkways to single-storey wards, with an ambulance bay and a generator house.",
      "service", 3, jobs=700, visitors=250, available="1950")
def district_hospital(m):
    block(m, "whitewash", 30.0, 14.0, 0, 11.0, cx=0.0, cz=-8.0)
    m.box("af_paint_blue", -15.0, 15.0, 7.4, 7.7, -15.1, -0.9)
    m.box("concrete_light", -15.0, 15.0, 11.0, 11.4, -15.2, -0.8)
    for k in range(3):
        for i in range(9):
            m.box("window", -13.2 + i * 3.3, -11.8 + i * 3.3, 1.2 + k * 3.7, 2.8 + k * 3.7, -0.92, -0.86)
    for sx in (-1, 1):
        block(m, "whitewash", 10.0, 22.0, 0, 3.6, cx=sx * 20.0, cz=2.0)
        m.gable_roof("sheet_green", sx * 20.0 - 5.4, sx * 20.0 + 5.4, -9.4, 13.4, 3.6, 1.6, "z")
        for i in range(6):
            m.box("window", sx * 20.0 + (5.0 if sx > 0 else -5.04) - 0.02, sx * 20.0 + (5.04 if sx > 0 else -5.0) + 0.02, 1.2, 2.6, -7.0 + i * 3.4, -5.6 + i * 3.4)
    block(m, "concrete_light", 12.0, 10.0, 0, 4.0, cx=0.0, cz=5.0)
    m.box("af_paint_blue", -4.0, 4.0, 3.2, 3.5, 9.0, 13.0)
    for sx in (-1, 1):
        m.box("steel", sx * 3.8 - 0.07, sx * 3.8 + 0.07, 0, 3.2, 12.8, 12.95)
    m.box("red_paint", -0.3, 0.3, 11.4, 13.4, -1.0, -0.8)
    m.box("red_paint", -1.0, 1.0, 12.1, 12.7, -1.0, -0.8)
    m.cbox("paint_white", 0, 14.0, 8.0, 6.0, 0, 0.03)


@work("af-police-station", "Police station", "A single-storey station of face brick with a blue band, a covered front desk, a cell wing at the back and a mast, in a walled compound.",
      "service", 1, jobs=40, visitors=20, available="1930")
def police_station(m):
    w, d = 20.0, 14.0
    block(m, "face_brick", w, d, 0, 3.4)
    m.gable_roof("sheet_grey", -w / 2 - 0.4, w / 2 + 0.4, -d / 2 - 0.4, d / 2 + 0.4, 3.4, 1.5, "x", hip=1.8)
    m.box("blue_paint", -w / 2 - 0.02, w / 2 + 0.02, 2.4, 2.9, -d / 2 - 0.02, d / 2 + 0.02)
    veranda(m, -4.0, 4.0, d / 2, 2.2, 3.0)
    front_door(m, "front", w / 2, d / 2, 0.0, width=1.5, height=2.3, mat="paint_grey")
    win_rows(m, w, d, 1, 3.2, sill=1.0, ww=1.1, wh=1.2, sp=3.2, sides=("front", "back", "left", "right"), margin=1.4, frame="iron")
    block(m, "concrete_dark", 8.0, 6.0, 0, 3.0, cx=-w / 2 + 4.0, cz=-d / 2 - 3.0)
    m.beam("steel", (w / 2 - 2.0, 3.4, -d / 2 + 2.0), (w / 2 - 2.0, 7.2, -d / 2 + 2.0), 0.12)


@work("af-fire-station", "Fire station", "A two-bay fire station with roller doors, a hose-drying tower, a muster yard and the crew's quarters above the bays.",
      "service", 2, jobs=30, available="1950")
def fire_station(m):
    w, d = 22.0, 16.0
    block(m, "face_brick", w, d, 0, 8.0)
    m.cbox("concrete", 0, 0, w + 0.4, d + 0.4, 8.0, 8.3)
    for x in (-5.0, 5.0):
        m.facade_box("red_paint", "front", w / 2, d / 2, x - 2.3, x + 2.3, 0.0, 4.4, 0.1)
        for k in range(5):
            m.facade_box("paint_black", "front", w / 2, d / 2, x - 2.3, x + 2.3, 0.4 + k * 0.8, 0.46 + k * 0.8, 0.12)
    win_rows(m, w, d, 1, 3.0, sill=0.9, ww=1.2, wh=1.3, sp=3.0, sides=("front", "back"), ground=4.8, margin=1.5)
    block(m, "face_brick", 4.0, 4.0, 0, 15.0, cx=w / 2 + 2.0, cz=-d / 2 + 2.0)
    m.cbox("red_paint", w / 2 + 2.0, -d / 2 + 2.0, 4.4, 4.4, 15.0, 15.4)
    m.box("window", w / 2 + 1.0, w / 2 + 3.0, 12.0, 14.0, -d / 2 + 4.03, -d / 2 + 4.07)
    m.box("paint_white", -w / 2, w / 2, 0, 0.03, d / 2, d / 2 + 8.0)
    m.box("red_paint", -w / 2 - 0.02, w / 2 + 0.02, 5.2, 5.8, d / 2 - 0.02, d / 2 + 0.05)


@work("af-church", "Hall church", "A tall hall church with a corrugated gable roof, a square bell tower with a cross, a porch and a parish hall at its side, after the churches of the villages and the townships.",
      "service", 3, jobs=4, visitors=500, available="1880")
def church(m):
    w, d = 14.0, 22.0
    block(m, "whitewash", w, d, 0, 7.0, cx=0.0, cz=0.0)
    m.gable_roof("sheet_rust", -w / 2 - 0.4, w / 2 + 0.4, -d / 2 - 0.3, d / 2 + 0.3, 7.0, 3.8, "z")
    block(m, "whitewash", 5.0, 5.0, 0, 14.0, cx=0.0, cz=d / 2 + 2.0)
    m.pyramid_roof("sheet_grey", -2.8, 2.8, d / 2 - 0.8, d / 2 + 4.8, 14.0, 3.2)
    m.box("steel", -0.06, 0.06, 17.0, 19.2, d / 2 + 1.94, d / 2 + 2.06)
    m.box("steel", -0.6, 0.6, 18.2, 18.34, d / 2 + 1.94, d / 2 + 2.06)
    m.box("timber_dark", -0.9, 0.9, 0, 2.6, d / 2 + 4.5, d / 2 + 4.56)
    m.box("window", -0.9, 0.9, 9.6, 12.4, d / 2 + 4.5, d / 2 + 4.56)
    for i in range(4):
        m.box("af_paint_blue", -w / 2 - 0.04, -w / 2 + 0.02, 2.0, 5.2, -d / 2 + 2.5 + i * 4.8, -d / 2 + 3.7 + i * 4.8)
        m.box("af_paint_blue", w / 2 - 0.02, w / 2 + 0.04, 2.0, 5.2, -d / 2 + 2.5 + i * 4.8, -d / 2 + 3.7 + i * 4.8)
    block(m, "render_cream", 8.0, 10.0, 0, 3.4, cx=-w / 2 - 4.5, cz=-3.0)
    m.gable_roof("sheet_blue", -w / 2 - 9.0, -w / 2 - 0.1, -8.4, 2.4, 3.4, 1.5, "x")


@work("af-mosque", "Mud-brick mosque", "A mosque after the Sudano-Sahelian tradition: a flat-roofed prayer hall of plastered mud brick with stepped buttresses ending in pinnacles, a tapering minaret with projecting timber beams and an ostrich-egg finial.",
      "service", 3, jobs=6, visitors=600, available="1300", countries=["ML", "NE", "BF", "NG", "SN", "GH", "CI", "TD"])
def mosque(m):
    w, d = 18.0, 16.0
    block(m, "mud_pale", w, d, 0, 8.0)
    m.box("mud_brick", -w / 2 - 0.1, w / 2 + 0.1, 8.0, 8.4, -d / 2 - 0.1, d / 2 + 0.1)
    for i in range(7):                                                      # the stepped buttresses of the facade, each with a pinnacle
        x = -w / 2 + 1.0 + i * (w - 2.0) / 6
        m.taper("mud_pale", 1.4, 0.9, 0, 9.6, d / 2, d / 2 + 0.8, d / 2, d / 2 + 0.5, cx=x)
        m.frustum("mud_pale", x, d / 2 + 0.3, 0.45, 0.0, 9.6, 10.9, seg=6)
    for i in range(10):                                                     # torons: timber beams projecting from the walls
        m.box("timber_dark", -w / 2 + 0.8 + i * 1.8 - 0.07, -w / 2 + 0.8 + i * 1.8 + 0.07, 6.2, 6.35, d / 2, d / 2 + 0.7)
    m.box("paint_black", -1.0, 1.0, 0, 3.2, d / 2 - 0.05, d / 2 + 0.05)
    m.taper("mud_pale", 4.0, 2.4, 0, 16.0, -3.0, 1.0, -2.0, 0.0, cx=-w / 2 - 1.0 + 0.0)
    for k in range(7):
        y = 3.0 + k * 1.8
        for sx in (-1, 1):
            m.box("timber_dark", -w / 2 - 1.0 + sx * (2.0 - k * 0.12) - 0.07, -w / 2 - 1.0 + sx * (2.0 - k * 0.12) + 0.07, y, y + 0.14, -1.0 - 0.3, -1.0 + 0.3)
    m.ellipsoid("paint_white", -w / 2 - 1.0, 17.0, -1.0, 0.45, 0.6, 0.45, seg=6, rings=3)


@work("af-market", "Covered market", "A large covered market: a high corrugated roof on steel poles over rows of stalls with coloured awnings, with a loading yard, a water point and a gatehouse.",
      "service", 1, jobs=100, visitors=1500, available="1920")
def market(m):
    w, d = 40.0, 30.0
    for i in range(6):
        for j in range(3):
            x = -w / 2 + 3.0 + i * 6.8
            z = -d / 2 + 4.0 + j * 9.0
            m.gable_roof("sheet_grey", x - 3.2, x + 3.2, z - 4.2, z + 4.2, 6.0, 1.6, "z")
            for sx in (-1, 1):
                for sz in (-1, 1):
                    m.box("steel", x + sx * 3.0 - 0.07, x + sx * 3.0 + 0.07, 0, 6.0, z + sz * 4.0 - 0.07, z + sz * 4.0 + 0.07)
    m.cbox("concrete_light", 0, 0, w, d, 0, 0.12)
    for i in range(10):
        for j in range(3):
            x = -w / 2 + 2.0 + i * 3.8
            z = -d / 2 + 3.0 + j * 9.0
            m.box("timber", x - 1.2, x + 1.2, 0.12, 0.9, z - 0.6, z + 0.6)
            m.taper(("af_paint_blue", "red_paint", "af_green", "af_ochre", "af_paint_pink")[(i + j) % 5], 2.8, 2.8, 2.2, 2.35, z - 1.2, z + 1.5, z - 1.2, z + 1.2, cx=x)
            m.ellipsoid(("maize", "red_paint", "af_green", "paint_orange", "yellow_paint")[(i * 2 + j) % 5], x, 1.0, z, 0.5, 0.3, 0.4, seg=6, rings=3)


@work("af-town-hall", "Town hall", "A two-storey town hall in the colonial manner: a pedimented portico on columns, a clock tower over the entrance, tall shuttered windows and a hipped tile roof, with a flagpole in front.",
      "service", 2, jobs=120, visitors=200, available="1900")
def town_hall(m):
    w, d = 30.0, 18.0
    block(m, "whitewash", w, d, 0, 9.0)
    m.gable_roof("terracotta", -w / 2 - 0.5, w / 2 + 0.5, -d / 2 - 0.5, d / 2 + 0.5, 9.0, 2.8, "x", hip=3.5)
    win_rows(m, w, d, 2, 4.4, sill=0.9, ww=1.2, wh=2.6, sp=3.6, sides=("front", "back", "left", "right"), margin=1.5, shutters="shutter_green", frame="trim_white")
    m.box("whitewash", -5.0, 5.0, 0, 0.5, d / 2, d / 2 + 4.0)
    for i in range(6):
        x = -4.4 + i * 1.76
        m.frustum("trim_white", x, d / 2 + 3.4, 0.33, 0.28, 0.5, 8.6, seg=8)
    m.box("trim_white", -5.2, 5.2, 8.6, 9.2, d / 2 - 0.2, d / 2 + 3.9)
    m.solid("whitewash", [(-5.2, 9.2, d / 2 - 0.2), (5.2, 9.2, d / 2 - 0.2), (5.2, 9.2, d / 2 + 3.9), (-5.2, 9.2, d / 2 + 3.9), (0.0, 11.4, d / 2 - 0.2), (0.0, 11.4, d / 2 + 3.9)],
            [(0, 1, 2, 3), (0, 1, 4), (3, 2, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
    block(m, "whitewash", 4.0, 4.0, 9.0, 15.0, cx=0.0, cz=0.0)
    m.frustum("trim_white", 0.0, 0.0, 0.9, 0.9, 15.0, 15.2, seg=4)
    m.pyramid_roof("sheet_grey", -2.4, 2.4, -2.4, 2.4, 15.0, 3.0)
    m.box("paint_white", -0.8, 0.8, 11.0, 13.6, 2.02, 2.06)
    m.box("paint_black", -0.04, 0.04, 12.3, 13.3, 2.06, 2.1)
    flagpole(m, w / 2 - 3.0, d / 2 + 5.0, 8.0)


# =============================================================================
# Farms
# =============================================================================

@work("af-farmstead", "Farmstead", "A maize and cattle farmstead: a farmhouse with a tin roof, sheds, a windpump over a reservoir, a water tank, and a drying crib of maize cobs.",
      "agricultural", 1, households=1, jobs=8, zones=["agricultural"], available="1900")
def farmstead(m):
    w, d = 30.0, 25.0
    m.cbox("red_earth", 0, 0, w, d, 0, 0.04)
    block(m, "whitewash", 11.0, 8.0, 0, 3.2, cx=-8.0, cz=-5.0)
    m.gable_roof("sheet_rust", -14.0, -2.0, -9.5, -0.5, 3.2, 1.9, "x", hip=1.8)
    veranda(m, -12.0, -4.0, -1.0, 1.8, 2.7)
    m.box("window", -12.0, -10.8, 1.0, 2.2, -0.96, -0.9)
    for sx in (-1, 1):
        m.box("window", -8.0 + sx * 2.0 - 0.6, -8.0 + sx * 2.0 + 0.6, 1.0, 2.2, -0.96, -0.9)
    block(m, "sheet_grey", 10.0, 12.0, 0, 4.0, cx=8.0, cz=-6.0)
    m.gable_roof("sheet_rust", 2.6, 13.4, -12.4, 0.4, 4.0, 1.6, "z")
    m.frustum("water", 8.0, 9.0, 3.0, 3.0, 0, 0.6, seg=12)
    m.frustum("concrete_dark", 8.0, 9.0, 3.2, 3.2, 0.5, 0.7, seg=12)
    for k in range(4):                                            # a windpump on a lattice tower
        a = k * math.pi / 2 + math.pi / 4
        m.beam("steel", (8.0 + 0.9 * math.cos(a), 0, 9.0 + 0.9 * math.sin(a)), (8.0 + 0.35 * math.cos(a), 7.4, 9.0 + 0.35 * math.sin(a)), 0.08)
    m.frustum("steel", 8.0, 9.0, 0.5, 0.5, 7.4, 7.7, seg=8)
    for k in range(10):
        a = k * math.pi / 5
        m.beam("steel", (8.0, 8.1, 9.0), (8.0 + 1.5 * math.cos(a), 8.1 + 1.5 * math.sin(a), 9.0), 0.1)
    roof_tank(m, -3.0, 4.0, 0.0, 1.0, 1.8)
    m.box("timber", -1.0, 1.0, 0.4, 2.3, 7.0, 10.5)
    for i in range(7):
        m.box("maize", -0.9, 0.9, 0.4 + i * 0.27, 0.65 + i * 0.27, 7.1, 10.4)
    m.gable_roof("sheet_grey", -1.4, 1.4, 6.7, 10.8, 2.3, 0.9, "z")


@work("af-granary-kraal", "Granaries and cattle kraal", "A cluster of raised thatched granaries on stone stilts beside a thorn-branch cattle kraal, a smallholder's store of the crop and the herd.",
      "agricultural", 1, jobs=3, zones=["agricultural"], available="1500")
def granary_kraal(m):
    w, d = 22.0, 18.0
    m.cbox("red_earth", 0, 0, w, d, 0, 0.04)
    for (x, z, r) in ((-6.5, -4.0, 1.5), (-3.0, -5.0, 1.3), (-6.0, 0.5, 1.4)):
        for k in range(4):
            a = k * math.pi / 2 + math.pi / 4
            m.box("stone_masonry", x + 0.9 * r * math.cos(a) - 0.2, x + 0.9 * r * math.cos(a) + 0.2, 0, 0.8, z + 0.9 * r * math.sin(a) - 0.2, z + 0.9 * r * math.sin(a) + 0.2)
        m.frustum("mud_pale", x, z, r, r, 0.8, 2.5, seg=10)
        m.frustum("thatch", x, z, r + 0.5, 0.0, 2.5, 4.0, seg=10)
        m.box("door", x - 0.2, x + 0.2, 1.1, 1.7, z + r - 0.03, z + r + 0.03)
    hut(m, -5.0, 5.5, 1.6, "mud_pale", "thatch", 1.9, 1.9)
    cx, cz, R = 6.0, 0.0, 6.0                                                   # the kraal: a ring of thorn branches
    for k in range(20):
        a = 2 * math.pi * k / 20
        b = 2 * math.pi * (k + 1) / 20
        m.beam("bark", (cx + R * math.cos(a), 0.0, cz + R * math.sin(a)), (cx + R * math.cos(b), 1.4, cz + R * math.sin(b)), 0.18)
    for k in range(4):
        m.ellipsoid("cattle_brown" if k % 2 else "cattle_black", cx - 2.0 + k * 1.4, 0.65, cz - 1.0 + (k % 2) * 2.0, 0.35, 0.5, 0.9, seg=6, rings=3)


# =============================================================================
# Street furniture and trees
# =============================================================================

@work("af-street-lamp", "Solar street light", "A galvanised pole with a LED head and a small solar panel facing the sun, as lit roads and markets without a mains supply.",
      "prop", 1, available="2010", footing=(0.7, 0.7), icon="lamp-floor", basement_levels=0, depth_m=1.2)
def street_lamp(m):
    # The frame of the game's column: 8 m, arm and head reaching 1.5 m along +Z.
    m.frustum("steel", 0, 0, 0.12, 0.08, 0, 8.0, seg=8)
    m.beam("steel", (0, 7.9, 0), (0, 8.0, 1.5), 0.09)
    m.box("light_warm", -0.2, 0.2, 7.85, 8.0, 1.2, 1.8)
    m.taper("solar", 1.0, 1.0, 8.3, 8.45, -0.1, 0.9, -0.5, 0.5)
    m.beam("steel", (0, 8.0, 0), (0, 8.4, 0.2), 0.06)
    m.box("paint_black", -0.1, 0.1, 5.5, 6.0, -0.2, -0.12)


@work("af-transformer-pole", "Pole with transformer", "A creosoted timber pole carrying three wires, a crossarm with insulators and a pole-top transformer, and a tangle of service drops to the houses.",
      "prop", 1, available="1930", footing=(0.7, 0.7), icon="zap", basement_levels=0, depth_m=1.6)
def transformer_pole(m):
    # The frame of the game's distribution pole: wires at (-0.95, 9.7), (0, 10.25), (0.95, 9.7).
    m.frustum("timber_dark", 0, 0, 0.14, 0.1, 0, 10.0, seg=8)
    m.box("timber_dark", -1.1, 1.1, 9.4, 9.55, -0.1, 0.1)
    for x in (-0.95, 0.95):
        m.frustum("insulator", x, 0.0, 0.07, 0.07, 9.55, 9.75, seg=6)
    m.frustum("insulator", 0.0, 0.0, 0.07, 0.07, 10.0, 10.25, seg=6)
    m.frustum("steel", 0.5, 0.0, 0.4, 0.4, 7.4, 8.3, seg=8)
    m.frustum("paint_grey", 0.5, 0.0, 0.3, 0.3, 8.3, 8.4, seg=8)
    m.box("paint_black", -0.1, 0.1, 5.0, 5.6, 0.12, 0.2)


@work("af-taxi-rank-shelter", "Taxi rank shelter", "A steel-framed shelter with a corrugated roof and a bench for the queue at a minibus taxi rank, with a painted route board and a chained loading bay.",
      "prop", 1, available="1985", footing=(5.0, 2.0), icon="bus", basement_levels=0, depth_m=0.8)
def taxi_rank_shelter(m):
    w, d = 5.0, 2.0
    m.box("concrete_light", -w / 2, w / 2, 0, 0.15, -d / 2, d / 2)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("steel", sx * (w / 2 - 0.1) - 0.05, sx * (w / 2 - 0.1) + 0.05, 0.15, 2.6, sz * (d / 2 - 0.1) - 0.05, sz * (d / 2 - 0.1) + 0.05)
    m.taper("sheet_blue", w + 0.4, w + 0.4, 2.6, 2.8, -d / 2 - 0.2, d / 2 + 0.2, -d / 2 - 0.2, d / 2 + 0.1)
    m.box("timber", -w / 2 + 0.3, w / 2 - 0.3, 0.5, 0.6, -d / 2 + 0.15, -d / 2 + 0.55)
    m.box("sheet_grey", -w / 2 + 0.1, w / 2 - 0.1, 0.9, 2.3, -d / 2 + 0.05, -d / 2 + 0.1)
    m.box("af_ochre", -1.8, 1.8, 1.7, 2.3, d / 2 - 0.06, d / 2 - 0.02)


@work("af-steel-bin", "Steel litter bin", "A bin made of half an oil drum on a stand, painted in bands and perforated for drainage, as emptied by hand in markets and bus stations.",
      "prop", 1, available="1950", footing=(0.7, 0.7), icon="trash-2", basement_levels=0, depth_m=0.6)
def steel_bin(m):
    m.frustum("af_green", 0, 0, 0.3, 0.3, 0.4, 1.0, seg=10)
    m.frustum("af_ochre", 0, 0, 0.31, 0.31, 0.65, 0.78, seg=10)
    m.frustum("paint_black", 0, 0, 0.3, 0.3, 1.0, 1.04, seg=10)
    for sx in (-1, 1):
        m.box("iron", sx * 0.22 - 0.03, sx * 0.22 + 0.03, 0, 0.4, -0.03, 0.03)


@work("af-bench", "Concrete and timber bench", "A bench with a concrete frame and timber slats, in the shade of a tree or a shelter.",
      "prop", 1, available="1960", footing=(1.8, 0.7), icon="armchair", basement_levels=0, depth_m=0.5)
def bench(m):
    for sx in (-1, 1):
        m.box("concrete", sx * 0.8 - 0.1, sx * 0.8 + 0.1, 0, 0.45, -0.3, 0.3)
        m.box("concrete", sx * 0.8 - 0.1, sx * 0.8 + 0.1, 0.45, 0.9, -0.3, -0.2)
    for k in range(3):
        m.box("timber", -0.95, 0.95, 0.45, 0.5, -0.3 + k * 0.22, -0.12 + k * 0.22)
    for k in range(2):
        m.box("timber", -0.95, 0.95, 0.65 + k * 0.18, 0.72 + k * 0.18, -0.3, -0.24)


@work("af-spaza-kiosk", "Container kiosk", "A shipping container turned into a shop: a serving hatch with a painted advertisement board, a roller shutter, a corrugated lean-to and a handwritten price panel, the spaza of the township street.",
      "prop", 1, available="1990", footing=(3.4, 7.0), icon="store", basement_levels=0, depth_m=0.5)
def spaza_kiosk(m):
    w, d = 2.6, 6.1
    m.box("af_paint_turquoise", -w / 2, w / 2, 0.3, 2.9, -d / 2, d / 2)
    for k in range(6):
        m.box("paint_black", -w / 2 - 0.01, w / 2 + 0.01, 0.4, 2.8, -d / 2 + 0.3 + k * 1.0, -d / 2 + 0.35 + k * 1.0)
    m.box("paint_black", -w / 2 - 0.02, -w / 2 + 0.02, 1.0, 2.0, -1.5, 1.5)
    m.box("af_paint_yellow", -w / 2 - 0.05, -w / 2, 2.1, 2.8, -2.5, 2.5)
    m.box("poster", -w / 2 - 0.05, -w / 2, 0.5, 1.0, 1.7, 2.7)
    m.taper("sheet_rust", 1.6, 1.6, 2.3, 2.6, -2.0, 2.0, -2.0, 2.0, cx=-w / 2 - 0.8)
    for z in (-1.9, 1.9):
        m.box("timber_dark", -w / 2 - 1.5, -w / 2 - 1.4, 0, 2.3, z - 0.05, z + 0.05)
    m.box("red_paint", -w / 2 - 1.3, -w / 2 - 0.5, 0.3, 0.9, -0.5, 0.5)


@work("af-market-stall", "Market stall", "A trader's stall: a timber counter under a coloured awning on poles, with crates of produce and a scale.",
      "prop", 1, available="1850", footing=(3.0, 2.6), icon="store", basement_levels=0, depth_m=0.3)
def market_stall(m):
    m.box("timber", -1.2, 1.2, 0.1, 0.95, -0.6, 0.6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("timber_dark", sx * 1.35 - 0.04, sx * 1.35 + 0.04, 0, 2.4, sz * 1.1 - 0.04, sz * 1.1 + 0.04)
    m.taper("af_paint_blue", 3.0, 3.0, 2.4, 2.55, -1.3, 1.5, -1.3, 1.2)
    for i, mat in enumerate(("red_paint", "af_green", "yellow_paint", "paint_orange")):
        m.box(mat, -1.1 + i * 0.55, -0.7 + i * 0.55, 0.95, 1.15, -0.4, 0.3)
    m.box("steel", 0.9, 1.1, 0.95, 1.05, 0.2, 0.4)


@work("af-standpipe", "Public standpipe", "A public water point: a concrete apron with a stand-pipe and four taps, a drain and a rack of yellow containers waiting in line.",
      "prop", 1, available="1950", footing=(3.0, 3.0), icon="droplets", basement_levels=0, depth_m=0.6)
def standpipe(m):
    m.cbox("concrete", 0, 0, 3.0, 3.0, 0, 0.12)
    m.box("concrete", -0.2, 0.2, 0.12, 1.2, -0.2, 0.2)
    m.box("steel", -0.05, 0.05, 1.2, 1.8, -0.05, 0.05)
    for k in range(4):
        a = k * math.pi / 2
        m.beam("steel", (0.2 * math.cos(a), 1.0, 0.2 * math.sin(a)), (0.5 * math.cos(a), 0.9, 0.5 * math.sin(a)), 0.05)
    for i in range(5):
        a = 0.3 + i * 0.9
        m.frustum("yellow_paint" if i % 2 else "af_paint_blue", 1.0 * math.cos(a), 1.0 * math.sin(a), 0.2, 0.18, 0.12, 0.65, seg=6)
    m.box("concrete_dark", -0.6, 0.6, 0.12, 0.16, 0.9, 1.4)


@work("af-baobab", "Baobab", "A baobab with a huge swollen trunk and a few thick bare branches, up to 14 m tall, the savanna's great tree.",
      "prop", 1, available="1500", footing=(2.5, 2.5), icon="trees", basement_levels=0, depth_m=1.5)
def baobab(m):
    m.frustum("baobab_bark", 0, 0, 2.3, 1.9, 0.0, 4.0, seg=12)
    m.frustum("baobab_bark", 0, 0, 1.9, 1.5, 4.0, 8.0, seg=12)
    for k in range(7):
        a = k * 2 * math.pi / 7
        e = (math.cos(a) * 3.8, 10.8 + (k % 3) * 0.7, math.sin(a) * 3.8)
        m.tube("baobab_bark", (math.cos(a) * 0.6, 7.6, math.sin(a) * 0.6), e, 0.5, 0.18, seg=6)
        m.ellipsoid("leaf_olive", e[0], e[1] + 0.3, e[2], 1.2, 0.5, 1.2, seg=6, rings=3)
    m.ellipsoid("leaf_olive", 0, 11.6, 0, 1.8, 0.6, 1.8, seg=6, rings=3)


@work("af-acacia-tree", "Umbrella thorn", "A flat-topped acacia with a slender curved trunk and a wide umbrella crown, about 8 m tall, the shade tree of the savanna and the town square.",
      "prop", 1, available="1500", footing=(1.5, 1.5), icon="trees", basement_levels=0, depth_m=1.2)
def acacia(m):
    m.beam("bark", (0, 0, 0), (0.6, 3.4, 0.3), 0.55)
    m.beam("bark", (0.6, 3.4, 0.3), (0.2, 5.4, 0.0), 0.4)
    m.beam("bark", (0.2, 5.4, 0.0), (-2.2, 6.4, 0.8), 0.2)
    m.beam("bark", (0.2, 5.4, 0.0), (2.6, 6.2, -0.8), 0.2)
    m.ellipsoid("acacia_leaf", 0.2, 6.9, 0.0, 4.6, 0.7, 3.8, seg=10, rings=3)
    m.ellipsoid("acacia_leaf", -1.8, 6.6, 0.8, 2.4, 0.5, 2.2, seg=8, rings=3)
    m.ellipsoid("acacia_leaf", 2.2, 6.5, -0.9, 2.2, 0.5, 2.0, seg=8, rings=3)

# =============================================================================
# Writing
# =============================================================================

def write_vehicles(out, listing):
    vehicles = [v for v in cv.VEHICLES if v["country"] == AF]
    wanted = {v["id"] for v in vehicles}
    if len(wanted) != len(vehicles):
        sys.exit("africa: duplicate vehicle ids")
    for v in vehicles:
        f = cv.figures(v)
        if f["middle"] and f["middle"] not in wanted:
            sys.exit(f"{v['id']}: middle car {f['middle']} is not in the pack")
        if f["mode"] == "rail" and {f["primary"], f["secondary"]} & {"overhead_wire", "third_rail"} and not f["power"]:
            sys.exit(f"{v['id']}: an electric rail vehicle needs its power systems")
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        ev.check_doors(v["id"], m)
        lo, hi = m.bounds()
        folder = os.path.join(out, "assets", v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        text = cv.vehicle_toml(v, lo, hi, ev.moving_parts(m), ev.sections_toml(m), regions=[REGION],
                               countries=COUNTRIES_OF.get(v["id"])).replace(
            "# Generated by Tools/assets/country_vehicles.py:", f"# Generated by {SCRIPT}:")
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        if listing:
            print(f"{v['id']:26} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h {m.triangles():6d} tris")
    return wanted


def write_buildings(out, listing):
    """Builds every building, service, farm and prop, checks the growing ones fit a plot, then writes them."""
    ids = [a["id"] for a in ASSETS]
    if len(set(ids)) != len(ids):
        sys.exit("africa: duplicate building ids")
    for vid, (available, discontinued) in DATES.items():
        asset_dates.DATES[vid] = (available, discontinued)
    built, refused = [], []
    for a in ASSETS:
        m = Mesh()
        a["build"](m)
        centre(m)
        if a["type"] == "prop":
            a["props_menu"] = True          # street furniture and trees are placed from the props menu
        lo, hi = m.bounds()
        w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
        share = {}
        if a["zones"] and a["type"] != "prop":
            share = ew.fit_share(a, w, d, h)
            for group in a["zones"]:
                if not any(v > 0 for z, v in share.items() if ew.ZONES[z]["group"] == group):
                    refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, fits no plot of the '{group}' zones")
        built.append((a, m, lo, hi, share))
    if refused:
        sys.exit("\n".join(refused))
    for a, m, lo, hi, share in built:
        folder = os.path.join(out, "assets", a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        text = europe_city.asset_toml(a, lo, hi, SCRIPT, regions=[REGION], countries=COUNTRIES_OF.get(a["id"]))
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        if listing:
            fit = " ".join(f"{z}:{v:.0%}" for z, v in share.items() if v > 0)
            print(f"{a['id']:28} {a['type']:12} {hi[0]-lo[0]:5.1f} x {hi[2]-lo[2]:5.1f} x {hi[1]-max(0, lo[1]):5.1f} m "
                  f"{m.triangles():5d} tris  {fit}")
    return set(ids)


# =============================================================================
# Kits: one for the region, one for each country with its own units, side and money
# =============================================================================

# country: (name, ISO, currency code, symbol, format, price scale (units to the euro), side, culture)
KITS = [
    ("za", "South Africa", "ZA", "ZAR", "R", "{symbol}{amount}", 19.0, "left", "zu"),
    ("ng", "Nigeria", "NG", "NGN", "\u20a6", "{symbol}{amount}", 1600.0, "right", "yo"),
    ("ke", "Kenya", "KE", "KES", "KSh", "{symbol} {amount}", 140.0, "left", "sw"),
    ("gh", "Ghana", "GH", "GHS", "GH\u20b5", "{symbol}{amount}", 14.0, "right", "ak"),
    ("et", "Ethiopia", "ET", "ETB", "Br", "{amount} {symbol}", 120.0, "right", "am"),
    ("tz", "Tanzania", "TZ", "TZS", "TSh", "{symbol} {amount}", 2800.0, "left", "sw"),
    ("ug", "Uganda", "UG", "UGX", "USh", "{symbol} {amount}", 4100.0, "left", "sw"),
    ("sn", "Senegal", "SN", "XOF", "F", "{amount} {symbol}", 656.0, "right", None),
]

MODELS = {"lamp": f"{PACK_ID}/af-street-lamp", "distribution_pole": f"{PACK_ID}/af-transformer-pole"}
PACKAGES = ["core.europe-signs", PACK_ID, "core.names"]

# The countries with no kit of their own that drive on the left (#1713): the region's kit, in force there anyway, says so.
# A country of the region that is neither here nor in KITS keeps right.
LEFT = ["BW", "LS", "MU", "MW", "MZ", "NA", "SC", "SH", "SZ", "ZM", "ZW"]


def kit_text(kid, name, countries, code, symbol, fmt, scale, side, culture, is_region):
    lines = [
        f"# {'The Sub-Saharan African region as a kit' if is_region else name + ' as a region kit'} (issue #973; docs/MODDING.md \"Region kits\").",
        f"# Generated by {SCRIPT}: change the script, not this file.",
        f"id = {quote(kid)}",
        f"name = {quote(name)}",
        *calendar_lines(kid),
        'region = "africa"',
    ]
    if countries:
        lines.append("countries = [" + ", ".join(quote(c) for c in countries) + "]")
    lines += ['units = "metric"']
    if culture:
        lines.append(f"culture = {quote(culture)}")
    lines += [
        'buildings = "Africa"',
        "packages = [" + ", ".join(quote(p) for p in PACKAGES) + "]",
    ]
    if side:
        lines.append(f'traffic = "{side}"' + ("   # the countries above; the region's others with no kit of their own keep right" if is_region else ""))
    if is_region:
        lines.append(f'picture = "{PACK_ID}/af-rondavel-homestead"')
    lines += ["", "[models]"] + [f"{k} = {quote(v)}" for k, v in MODELS.items()]
    lines += ["", "[currency]", f"code = {quote(code)}", f"symbol = {quote(symbol)}", f"format = {quote(fmt)}",
              f"price_scale = {num(scale)}", ""]
    return "\n".join(lines)


def write_kits(out):
    folder = os.path.join(out, "regions")
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder)
    texts = {"africa": kit_text("africa", "Sub-Saharan Africa", LEFT, "USD", "$", "{symbol}{amount}", 1.1, "left", None, True)}
    for kid, name, iso, code, symbol, fmt, scale, side, culture in KITS:
        texts[kid] = kit_text(kid, name, [iso], code, symbol, fmt, scale, side, culture, False)
    for kid, text in texts.items():
        with open(os.path.join(folder, kid + ".toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    return set(texts)


# =============================================================================
# Names per culture: invented pairings of common names, no one in particular
# =============================================================================

def names_file(culture, comment, order, keep, patterns, parts):
    lines = [f"# {comment}", 'culture = ' + quote(culture), "",
             "person_order = [" + ", ".join(quote(o) for o in order) + "]",
             f"spouses_keep_names = {'true' if keep else 'false'}", "", "[patterns]"]
    for k, v in patterns.items():
        lines.append(f"{k} = [" + ", ".join(quote(x) for x in v) + "]")
    lines += ["", "[parts]"]
    for k, v in parts.items():
        lines.append(f"{k} = [")
        for i in range(0, len(v), 8):
            lines.append("  " + ", ".join(quote(x) for x in v[i:i + 8]) + ",")
        lines.append("]")
    return "\n".join(lines) + "\n"


NAMES = {
    "yoruba": ("yo", "Yoruba names (Nigeria)", ["{given} {family}"], False,
               dict(person=["{given_m} {family}", "{given_f} {family}"],
                    firm=["{family} {trade} Ltd", "{place} {trade} Nigeria Ltd", "{family} and Sons {trade}", "{place} {family} {trade}"],
                    district=["{place}", "{place} {area}", "New {place}", "{place} Estate", "{place} Market"]),
               dict(family=["Adebayo", "Ogunleye", "Balogun", "Adeyemi", "Olatunji", "Afolabi", "Oyelaran", "Ojo", "Bamidele", "Akinwale", "Fashola", "Odunsi"],
                    given_m=["Tunde", "Femi", "Kunle", "Segun", "Dayo", "Wale", "Yinka", "Bayo", "Sola", "Lekan", "Rotimi", "Kayode"],
                    given_f=["Funke", "Bisi", "Folake", "Yetunde", "Titi", "Sade", "Bukola", "Ronke", "Damilola", "Tolani", "Ayo", "Morenike"],
                    trade=["Trading", "Foods", "Printers", "Builders", "Motors", "Hardware", "Textiles", "Pharmacy", "Logistics", "Electricals"],
                    place=["Ikeja", "Surulere", "Ibadan Road", "Oke Ado", "Agege", "Mushin", "Yaba", "Ojota", "Ijebu", "Akure", "Sango", "Idi Oro"],
                    area=["Market", "Estate", "Road", "Junction", "Close"])),
    "swahili": ("sw", "Swahili names (Kenya, Tanzania, Uganda)", ["{given} {family}"], False,
                dict(person=["{given_m} {family}", "{given_f} {family}"],
                     firm=["{family} {trade} Ltd", "{place} {trade} Company", "{family} Brothers {trade}", "{place} {family} {trade}"],
                     district=["{place}", "{place} {area}", "{place} Estate", "New {place}", "{place} Market"]),
                dict(family=["Mwangi", "Otieno", "Juma", "Kamau", "Mushi", "Wanjiru", "Omondi", "Kigozi", "Mwakyusa", "Njoroge", "Hassan", "Baraka"],
                     given_m=["Amani", "Baraka", "Juma", "Kito", "Ali", "Omari", "Jabari", "Mosi", "Rashidi", "Tumaini", "Zuberi", "Saidi"],
                     given_f=["Amina", "Neema", "Zawadi", "Subira", "Imani", "Halima", "Rehema", "Asha", "Tatu", "Wanjiku", "Furaha", "Mwajuma"],
                     trade=["Traders", "Hardware", "Supplies", "Builders", "Printers", "Motors", "Foods", "Stores", "Transporters", "Pharmacy"],
                     place=["Kariakoo", "Kibera", "Nyali", "Mwenge", "Kisumu Road", "Ukunda", "Kampala Road", "Mombasa Road", "Magomeni", "Ngong", "Nakuru Gate", "Bagamoyo"],
                     area=["Market", "Estate", "Stage", "Junction", "Road"])),
    "zulu": ("zu", "Zulu and South African names", ["{given} {family}"], False,
             dict(person=["{given_m} {family}", "{given_f} {family}"],
                  firm=["{family} {trade} (Pty) Ltd", "{place} {trade} CC", "{family} and Sons {trade}", "{place} {family} {trade}"],
                  district=["{place}", "{place} {area}", "{place} Park", "New {place}", "{place} Heights"]),
             dict(family=["Dlamini", "Nkosi", "Zulu", "Khumalo", "Mthembu", "Ndlovu", "Sithole", "Mahlangu", "Ngcobo", "Radebe", "Botha", "Naidoo"],
                  given_m=["Sipho", "Thabo", "Bongani", "Themba", "Sibusiso", "Mandla", "Lwazi", "Vusi", "Jabu", "Musa", "Kagiso", "Lucky"],
                  given_f=["Nomvula", "Thandi", "Lindiwe", "Zanele", "Ayanda", "Nokuthula", "Palesa", "Busisiwe", "Lerato", "Thembi", "Naledi", "Sindiswa"],
                  trade=["Trading", "Construction", "Butchery", "Panel Beaters", "Hardware", "Transport", "Caterers", "Tyres", "Plumbing", "Security"],
                  place=["Soweto", "Umlazi", "Khayelitsha", "Mamelodi", "Pinetown", "Rustenburg", "Midrand", "Gugulethu", "Alexandra", "Tembisa", "Mitchells Plain", "Berea"],
                  area=["Township", "Extension", "Park", "Heights", "Central"])),
    "akan": ("ak", "Akan names (Ghana)", ["{given} {family}"], False,
             dict(person=["{given_m} {family}", "{given_f} {family}"],
                  firm=["{family} {trade} Ltd", "{place} {trade} Enterprise", "{family} and Sons {trade}", "{place} {family} {trade}"],
                  district=["{place}", "{place} {area}", "New {place}", "{place} Estates", "{place} Market"]),
             dict(family=["Mensah", "Owusu", "Boateng", "Asante", "Appiah", "Osei", "Agyeman", "Darko", "Ofori", "Quaye", "Amoah", "Nkrumah"],
                  given_m=["Kofi", "Kwame", "Kwabena", "Yaw", "Kwaku", "Kojo", "Fiifi", "Nana", "Kwesi", "Kobby", "Ebo", "Atta"],
                  given_f=["Ama", "Akosua", "Abena", "Yaa", "Afia", "Adwoa", "Esi", "Efua", "Akua", "Maame", "Araba", "Serwaa"],
                  trade=["Enterprise", "Trading", "Foods", "Builders", "Printers", "Pharmacy", "Hardware", "Fabrics", "Motors", "Cold Store"],
                  place=["Osu", "Makola", "Adabraka", "Kumasi Road", "Tema", "Takoradi", "Nima", "Kaneshie", "Madina", "Labone", "Cape Coast", "Tamale"],
                  area=["Market", "Estates", "Junction", "Lorry Park", "Road"])),
    "amharic": ("am", "Amharic names (Ethiopia)", ["{given} {family}"], False,
                dict(person=["{given_m} {family}", "{given_f} {family}"],
                     firm=["{family} {trade} PLC", "{place} {trade} PLC", "{family} and Sons {trade}", "{place} {family} {trade}"],
                     district=["{place}", "{place} {area}", "Kebele {place}", "New {place}", "{place} Market"]),
                dict(family=["Tesfaye", "Bekele", "Alemu", "Tadesse", "Haile", "Girma", "Mekonnen", "Abebe", "Desta", "Kebede", "Worku", "Assefa"],
                     given_m=["Dawit", "Yonas", "Samuel", "Henok", "Abel", "Tewodros", "Biniam", "Mulugeta", "Kaleb", "Fikru", "Getachew", "Amanuel"],
                     given_f=["Selam", "Meron", "Hana", "Tigist", "Bethlehem", "Almaz", "Rahel", "Marta", "Saron", "Eden", "Mekdes", "Genet"],
                     trade=["Trading", "Coffee", "Builders", "Printing", "Pharmacy", "Hardware", "Textiles", "Transport", "Bakery", "Electronics"],
                     place=["Bole", "Piassa", "Merkato", "Kazanchis", "Sarbet", "Gerji", "Megenagna", "Lideta", "Arada", "Kolfe", "Gullele", "Mexico"],
                     area=["Market", "Square", "Road", "Sefer", "Condominium"])),
}


def write_names(out):
    folder = os.path.join(out, "names")
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder)
    for fname, (culture, comment, order, keep, patterns, parts) in NAMES.items():
        text = names_file(culture, comment + ", in Latin letters. Firms are a family or place name with a trade; districts are a place and a kind of area. Invented pairings of common names, no one in particular.",
                          order, keep, patterns, parts)
        with open(os.path.join(folder, fname + ".toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    return set(NAMES)


# =============================================================================
# Services: the region's own service types, picked by the services' Lua
# =============================================================================

SERVICES_LUA = '''-- Sub-Saharan African service types (issue #973; docs/design/SERVICES.md): the region's own schools, clinics,
-- hospital, police, fire, worship and market buildings, offered next to the shared ones where the region is in force.
-- Written by hand, not by Tools/assets/region_africa.py. Amounts are euros (upkeep a month, build cost once).
-- The categories are the shared ones: a home is covered by one building of a category, whichever pack it is from.
local P = "core.region-africa/"
return {
  services = {
    { id = "education.primary.africa", name = "Primary school", category = "education.primary",
      assets = { P .. "af-primary-school" },
      demand = "primary_pupils", capacity = 400, staff = 12,
      upkeep = 14000, build_cost = 600000,
      range = 1500,
      shelter = 200,
      effects = { school = 70, quality = 3 } },

    { id = "education.secondary.africa", name = "Secondary school", category = "education.secondary",
      assets = { P .. "af-secondary-school" },
      demand = "secondary_pupils", capacity = 900, staff = 40,
      upkeep = 60000, build_cost = 3500000,
      range = 3000,
      shelter = 300,
      effects = { school = 72, quality = 3 } },

    { id = "health.clinic.africa", name = "Health clinic", category = "health",
      assets = { P .. "af-clinic" },
      demand = "residents", capacity = 10000, staff = 14,
      upkeep = 30000, build_cost = 900000,
      range = 3000, travel = "drive", minutes = 15,
      effects = { healthcare = 65, quality = 2 } },

    { id = "health.hospital.africa", name = "District hospital", category = "hospitals",
      assets = { P .. "af-district-hospital" },
      demand = "residents", capacity = 150000, beds = 250, staff = 600,
      upkeep = 1500000, build_cost = 30000000,
      range = 15000, travel = "drive", minutes = 25,
      effects = { healthcare = 28, quality = 2 },
      vehicles = { count = 4, kind = "ambulance", length = 5.4, speed = 100,
                   service_time = 180, asset = "core.region-africa/af-ambulance" } },

    { id = "police.station.africa", name = "Police station", category = "police",
      assets = { P .. "af-police-station" },
      demand = "residents", capacity = 25000, staff = 45,
      upkeep = 90000, build_cost = 1800000,
      range = 3000, travel = "drive",
      effects = { safety = 62, quality = 1 },
      vehicles = { count = 4, kind = "police", length = 5.3, speed = 120,
                   service_time = 90, asset = "core.region-africa/af-police-car" } },

    { id = "fire.station.africa", name = "Fire station", category = "fire",
      assets = { P .. "af-fire-station" },
      demand = "residents", capacity = 40000, staff = 28,
      upkeep = 70000, build_cost = 2200000,
      range = 4000, travel = "drive",
      effects = { fire = 60, quality = 1 },
      vehicles = { count = 2, kind = "fire", length = 8.5, speed = 90,
                   service_time = 300, asset = "core.region-africa/af-fire-engine" } },

    { id = "worship.church.africa", name = "Hall church", category = "worship",
      assets = { P .. "af-church" },
      demand = "residents", capacity = 6000, staff = 3,
      upkeep = 3000, build_cost = 700000,
      range = 1500, travel = "walk", minutes = 15,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.mosque.africa", name = "Mud-brick mosque", category = "worship",
      assets = { P .. "af-mosque" },
      demand = "residents", capacity = 5000, staff = 5,
      upkeep = 3500, build_cost = 800000,
      range = 2500, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "civic.market.africa", name = "Covered market", category = "civic",
      assets = { P .. "af-market" },
      demand = "residents", capacity = 40000, staff = 100,
      upkeep = 40000, build_cost = 1500000,
      range = 3000, travel = "walk", minutes = 25,
      effects = { quality = 3 } },

    { id = "civic.town_hall.africa", name = "Town hall", category = "civic",
      assets = { P .. "af-town-hall" },
      demand = "residents", capacity = 200000, staff = 90,
      upkeep = 220000, build_cost = 6500000,
      range = 20000, travel = "drive", minutes = 30,
      effects = { quality = 3 } },
  },
}
'''


def write_services(out):
    folder = os.path.join(out, "services")
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, "africa.lua"), "w", encoding="utf-8", newline="\n") as f:
        f.write(SERVICES_LUA)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=os.path.join(PACKAGES_DIR, PACK_ID))
    ap.add_argument("--list", action="store_true", help="print each model's size and triangles")
    ap.add_argument("--only", choices=("vehicles", "buildings"), help="write only the vehicles or the buildings (for a quick look)")
    args = ap.parse_args()
    out = args.out
    os.makedirs(os.path.join(out, "assets"), exist_ok=True)
    wanted = set()
    if args.only != "buildings":
        wanted |= write_vehicles(out, args.list)
    if args.only != "vehicles":
        wanted |= write_buildings(out, args.list)
    if not args.only:
        for entry in sorted(os.listdir(os.path.join(out, "assets"))):
            base = entry[:-5] if entry.endswith(".meta") else entry
            if base not in wanted:
                path = os.path.join(out, "assets", entry)
                shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
        write_kits(out)
        write_names(out)
        write_services(out)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    write_metas(out)
    try:
        shown = os.path.relpath(out, REPO)
    except ValueError:
        shown = out
    print(f"{len(wanted)} models written to {shown}")


if __name__ == "__main__":
    main()
