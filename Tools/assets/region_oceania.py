#!/usr/bin/env python3
"""Generates core.region-oceania: generic models inspired by Australia, New Zealand and the Pacific islands (#974, wave 15).

    python3 Tools/assets/region_oceania.py [--list] [--out FOLDER]

About a hundred models, every one tagged `regions = ["oceania"]` (and `countries = [...]` where a model is truly
national): rolling stock for the three gauges of the region (standard 1435, Victoria's and South Australia's 1600 and
the 1067 mm cape gauge of Queensland and New Zealand), trams, left-hand buses, cars, utes, road trains and service
vehicles, homes of every density from the Queenslander and the Pacific fale to towers at their real height, shops,
offices, industry, public services, farm buildings and street furniture. They are original designs in the manner of
local ones: no operator's livery, logo or name. Rolling stock is built with country_vehicles.py's parts and writer,
buildings with europe_city.py's checks, both imported (nothing is copied); see docs/ASSETS.md "core.region-oceania".

Also written here: the region kits (`regions/au.toml`, `nz.toml`, `pacific.toml`), the cultures of names, and the
service types of the pack. Deterministic, original work, MIT.
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
import country_vehicles as cv  # noqa: E402  (its parts and writers)
import europe_city as ec  # noqa: E402  (its fit test and building writer)
from europe_starter import REPO, quote, write_metas  # noqa: E402
from europe_vehicles import check_doors, moving_parts, sections_toml, wheels, car, cab, spin_wheel, split  # noqa: E402

PACK_ID = "core.region-oceania"
VERSION = "1.0.0"
SCRIPT = "Tools/assets/region_oceania.py"
OC = "oceania"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

MATERIALS.update({
    "oc_iron_grey": (0.52, 0.56, 0.56, 0.5, 0.55),
    "oc_iron_green": (0.22, 0.38, 0.30, 0.4, 0.6),
    "oc_iron_red": (0.55, 0.18, 0.14, 0.4, 0.6),
    "oc_iron_charcoal": (0.24, 0.26, 0.27, 0.4, 0.6),
    "oc_weatherboard": (0.90, 0.88, 0.80, 0.0, 0.85),
    "oc_weatherboard_blue": (0.55, 0.70, 0.78, 0.0, 0.85),
    "oc_weatherboard_green": (0.62, 0.72, 0.58, 0.0, 0.85),
    "oc_brick_cream": (0.84, 0.76, 0.58, 0.0, 0.9),
    "oc_brick_orange": (0.72, 0.38, 0.22, 0.0, 0.9),
    "oc_sandstone": (0.82, 0.70, 0.50, 0.0, 0.95),
    "oc_lace": (0.93, 0.93, 0.90, 0.0, 0.6),
    "oc_thatch": (0.66, 0.55, 0.30, 0.0, 1.0),
    "oc_tile": (0.62, 0.30, 0.20, 0.0, 0.8),
    "oc_teal_glass": (0.30, 0.52, 0.56, 0.4, 0.1),
    "oc_blue_glass": (0.26, 0.40, 0.58, 0.4, 0.1),
    "oc_palm": (0.20, 0.45, 0.22, 0.0, 0.9),
    "oc_jacaranda": (0.55, 0.40, 0.72, 0.0, 0.9),
    "oc_pohutukawa": (0.70, 0.12, 0.12, 0.0, 0.9),
    "oc_khaki": (0.55, 0.52, 0.34, 0.2, 0.5),
    "oc_ochre": (0.72, 0.42, 0.18, 0.0, 0.95),
})

cv.ISO[OC] = ""  # a region, not a country: the default 25 t axle limit
STANDARD, BROAD, CAPE = 1435, 1600, 1067
COUPLER = cv.COUPLER
DC15, AC25, DC750, DC600 = cv.DC15, cv.AC25, cv.DC750, cv.DC600

ASSETS = []   # buildings, street furniture and trees: dicts for europe_city's writer, plus "countries"
NATIONAL = {}  # asset id -> countries it is narrowed to on a real map

# =============================================================================
# Rail (country_vehicles' bodies and writer)
# =============================================================================

# --- Long distance ---
cv.hauled(OC, "oc-hst-power-car", "Diesel high-speed power car", "A streamlined 1 500 kW diesel power car at the head of a fast intercity train of the standard-gauge east coast, 160 km/h.",
          "oc-hst-coach", "High-speed train coach", "A 24 m air-conditioned coach with large windows for a 160 km/h diesel intercity train.",
          cars=7, speed=160, gauge=STANDARD, power=[], kind="intercity", electric=False, L_loco=22.0, W=2.9, H=3.9, loco_nose=1.6, kw=1500,
          loco_mass=68.0, per_km=4.5, loco_liv=dict(body="livery_orange", band="paint_white", front="paint_black"),
          coach_liv=dict(body="paint_white", band="livery_orange", roof="paint_grey"), L_coach=24.0, coach_H=3.9, coach_seats=62,
          loco_dates=("1982", None), coach_dates=("1982", None), push_pull=True)
cv.hauled(OC, "oc-outback-loco", "Long-distance diesel locomotive", "A six-axle 2 650 kW diesel-electric hauling stainless-steel coaches over the continent's long single-track lines, 115 km/h.",
          "oc-outback-coach", "Stainless-steel sleeper coach", "A 25.6 m stainless-steel day and sleeper coach for the trans-continental trains.",
          cars=10, speed=115, gauge=STANDARD, power=[], kind="intercity", electric=False, L_loco=21.0, W=3.0, H=4.2, loco_nose=1.0, kw=2650,
          loco_mass=132.0, loco_axles=6, per_km=7.0, loco_liv=dict(body="livery_stainless", band="livery_red", front="livery_red"),
          coach_liv=dict(body="livery_stainless", band="livery_red", roof="paint_grey"), L_coach=25.6, coach_W=3.0, coach_H=4.0,
          coach_seats=48, loco_dates=("1995", None), coach_dates=("1970", None))
cv.hauled(OC, "oc-scenic-loco", "Scenic-train diesel locomotive, cape gauge", "A 1 500 kW diesel-electric for New Zealand's 1067 mm scenic and long-distance trains, 100 km/h.",
          "oc-scenic-coach", "Scenic coach, cape gauge", "A 20 m coach with panoramic windows and an open viewing platform at one end, for cape-gauge scenic trains.",
          cars=6, speed=100, gauge=CAPE, power=[], kind="intercity", electric=False, L_loco=16.5, W=2.6, H=3.7, loco_nose=0.6, kw=1500,
          loco_mass=72.0, loco_axles=6, per_km=4.0, loco_liv=dict(body="livery_light_blue", band="paint_white", front="paint_white"),
          coach_liv=dict(body="livery_light_blue", band="paint_white", roof="paint_grey"), L_coach=20.0, coach_W=2.7, coach_H=3.7,
          coach_seats=54, loco_dates=("1988", None), coach_dates=("1988", None))

# --- Commuter ---
cv.emu(OC, "oc-dd-suburban-emu", "Double-deck suburban unit", "A 20 m double-deck suburban electric car at 1.5 kV DC, run in sets of four on the standard-gauge city network, 130 km/h.",
       cars=4, speed=130, gauge=STANDARD, power=[DC15], L=20.0, W=3.0, H=4.4, doors=2, door_w=1.2, double=True, floor=1.0,
       liv=dict(body="livery_cream", band="livery_red", front="livery_cream"), seats=110, standing=110, empty=48.0, gross=62.0, available="1988")
cv.emu(OC, "oc-broad-gauge-emu", "Suburban electric unit, broad gauge", "A 23 m suburban electric car for 1600 mm track at 1.5 kV DC, three cars to a set, 130 km/h.",
       cars=3, speed=130, gauge=BROAD, power=[DC15], L=23.0, W=3.0, H=3.9, doors=3, door_w=1.3,
       liv=dict(body="livery_light_blue", band="paint_white", front="livery_light_blue"), seats=110, standing=140, empty=45.0, gross=65.0, available="1983")
cv.emu(OC, "oc-cape-ac-emu", "Suburban electric unit, cape gauge", "A 20 m electric car for 1067 mm lines at 25 kV, three cars to a set, 110 km/h.",
       cars=3, speed=110, gauge=CAPE, power=[AC25], L=20.0, W=2.7, H=3.8, doors=2, door_w=1.2,
       liv=dict(body="livery_stainless", band="livery_purple", front="livery_stainless"), seats=70, standing=120, empty=36.0, gross=48.0, available="2001")

# --- Regional ---
cv.emu(OC, "oc-regional-railcar", "Regional diesel railcar", "A 23 m diesel railcar for country lines of the standard gauge, 145 km/h, run singly or in pairs.",
       cars=2, speed=145, gauge=STANDARD, power=[], L=23.0, W=2.9, H=4.0, doors=2, door_w=1.0, kind="intercity", diesel=True,
       ends=("slope", "slope"), nose=1.2, liv=dict(body="livery_green", band="livery_cream", front="livery_cream"), seats=70, standing=20,
       empty=44.0, gross=50.0, available="1994")
cv.emu(OC, "oc-cape-railcar", "Regional diesel railcar, cape gauge", "A 20 m diesel railcar for 1067 mm country lines in Queensland and New Zealand, 110 km/h.",
       cars=2, speed=110, gauge=CAPE, power=[], L=20.0, W=2.6, H=3.7, doors=2, door_w=1.0, kind="intercity", diesel=True,
       ends=("slope", "slope"), nose=1.0, liv=dict(body="livery_maroon", band="livery_cream", front="livery_cream"), seats=56, standing=10,
       empty=34.0, gross=38.0, available="1996")

# --- Metro ---
cv.metro(OC, "oc-driverless-metro", "Driverless metro car", "A 22 m driverless metro car with four doors a side and no cab, under 1.5 kV DC wire, run in sets of six.",
         cars=6, speed=100, gauge=STANDARD, power=[DC15], liv=dict(body="livery_stainless", band="livery_turquoise", front="livery_stainless"),
         L=22.0, W=3.0, H=3.7, doors=4, third_rail=False, available="2019", crew=0, seats=40, standing=210)

# --- Freight locomotives and wagons ---
cv.freight_loco(OC, "oc-heavy-diesel-loco", "Main-line diesel locomotive", "A 3 000 kW six-axle diesel-electric for the standard-gauge main lines, hauling grain, coal, containers and fuel.",
                cv.box_loco(22.0, 3.1, 4.2, dict(body="livery_orange", band="paint_black", front="paint_black"), STANDARD, COUPLER, trucks=(3, 3), electric=False, r=0.53),
                speed=115, gauge=STANDARD, power=[], electric=False, kw=3000, mass=132.0, axles=6, per_km=8.0, train=(40, "oc-container-flat"),
                available="1996", acc=0.2, price=3_300_000, range_km=2000)
cv.freight_loco(OC, "oc-broad-diesel-loco", "Diesel locomotive, broad gauge", "A 2 600 kW six-axle diesel-electric for 1600 mm lines in Victoria and South Australia.",
                cv.box_loco(20.0, 3.0, 4.1, dict(body="livery_orange", band="paint_grey", front="paint_grey"), BROAD, COUPLER, trucks=(3, 3), electric=False, r=0.53),
                speed=115, gauge=BROAD, power=[], electric=False, kw=2600, mass=114.0, axles=6, per_km=7.0, train=(30, "oc-open-wagon-1600"),
                available="1985", acc=0.2, price=2_900_000, range_km=1800)
cv.freight_loco(OC, "oc-cape-diesel-loco", "Diesel locomotive, cape gauge", "A 1 600 kW diesel-electric for 1067 mm freight in Queensland and New Zealand.",
                cv.box_loco(16.5, 2.7, 3.8, dict(body="livery_maroon", band="yellow_paint", front="yellow_paint"), CAPE, COUPLER, trucks=(2, 2), electric=False, r=0.45),
                speed=100, gauge=CAPE, power=[], electric=False, kw=1600, mass=84.0, axles=4, per_km=5.0, train=(24, "oc-log-wagon"),
                available="1989", acc=0.25, price=2_200_000, range_km=1400, turn=60.0)
cv.freight_loco(OC, "oc-cape-electric-loco", "Electric locomotive, cape gauge", "A 3 600 kW six-axle 25 kV electric for the 1067 mm coal lines of Queensland, heavy trains at 80 km/h.",
                cv.box_loco(20.5, 2.7, 4.5, dict(body="livery_charcoal", band="livery_orange", front="livery_orange"), CAPE, COUPLER, trucks=(3, 3), electric=True, r=0.48),
                speed=80, gauge=CAPE, power=[AC25], kw=3600, mass=100.0, axles=6, per_km=22.0, train=(48, "oc-coal-hopper"),
                available="1986", acc=0.2, price=4_200_000, turn=60.0)
cv.freight_loco(OC, "oc-diesel-shunter", "Diesel shunter", "A 450 kW shunter with a cab at one end, for yards and sidings.",
                cv.shunter(11.0, 2.9, 3.9, dict(body="yellow_paint", front="paint_black", band="paint_grey"), STANDARD, COUPLER, r=0.45),
                speed=40, gauge=STANDARD, power=[], electric=False, kw=450, mass=48.0, axles=4, per_km=2.0, available="1975",
                acc=0.3, price=1_200_000, max_units=2)
cv.wagon(OC, "oc-grain-hopper", "Grain hopper wagon", "A four-axle covered hopper with roof hatches for wheat, barley and sorghum from the country silos to the ports.",
         cv.hopper_wagon(13.5, 3.0, 1.1, 4.1, STANDARD, COUPLER, dict(body="livery_cream", roof="paint_grey", rim="paint_black"), covered=True, chutes=3),
         speed=100, gauge=STANDARD, tare=22.0, payload=60.0, kind="bulk", m3=84.0, loading=30, available="1975", units=60, price=120_000)
cv.wagon(OC, "oc-coal-hopper", "Coal hopper wagon, cape gauge", "A four-axle bottom-dump coal hopper for the 1067 mm lines from the mines to the ports.",
         cv.hopper_wagon(12.0, 2.6, 1.0, 3.3, CAPE, COUPLER, dict(body="livery_charcoal", rim="paint_black"), chutes=3, r=0.4),
         speed=80, gauge=CAPE, tare=21.0, payload=60.0, kind="bulk", m3=78.0, loading=15, available="1975", units=100, price=100_000)
cv.wagon(OC, "oc-fuel-tank-wagon", "Fuel tank wagon", "A four-axle tank wagon for diesel and petrol from the coast to the inland depots.",
         cv.tank_wagon(15.0, 2.9, 1.0, 1.4, STANDARD, COUPLER, dict(body="paint_white", rim="paint_black")),
         speed=100, gauge=STANDARD, tare=24.0, payload=50.0, kind="liquid", m3=60.0, loading=60, available="1980", units=40, price=120_000)
cv.wagon(OC, "oc-container-flat", "Container flat wagon", "A 19.5 m flat wagon for a 40 ft and a 20 ft container on the long hauls between the capitals.",
         cv.flat_wagon(19.5, 2.9, 1.1, STANDARD, COUPLER, [(12.19, 2.59, cv.BOXES[0]), (6.06, 2.59, cv.BOXES[6])]),
         speed=115, gauge=STANDARD, tare=20.0, payload=50.0, kind="container", m3=72.0, loading=20, available="1980", units=80, price=110_000)
cv.wagon(OC, "oc-open-wagon-1600", "Open wagon, broad gauge", "A four-axle open wagon for 1600 mm lines, for steel, mineral sands and scrap.",
         cv.open_wagon(14.0, 3.0, 1.1, 2.3, BROAD, COUPLER, dict(body="livery_maroon", floor="paint_black"), stakes=7),
         speed=100, gauge=BROAD, tare=22.0, payload=60.0, kind="general", m3=70.0, loading=40, available="1970", units=60, price=100_000)
cv.wagon(OC, "oc-log-wagon", "Log wagon, cape gauge", "A four-axle flat wagon with stanchions for pine logs from New Zealand's forests to the ports and mills.",
         cv.stanchion_wagon(12.0, 2.5, 0.9, 2.4, 11.0, CAPE, COUPLER, dict(body="livery_maroon"), pairs=5, stacks=3, r=0.4, inset=1.8),
         speed=80, gauge=CAPE, tare=16.0, payload=35.0, kind="timber", m3=55.0, loading=40, available="1975", units=60, price=80_000)

# Livestock (#1365). Sourced:
# - Queensland's KWA: 13.23 m over buffers, bogies 8.53 m apart, 3.075 m high, 14.0 t, 20 cattle, converted in 1977
#   (zigzagrailway.com.au/?p=565); three were left in 2000 (westgateswr.blogspot.com).
# - Victoria's M: 18 ft long, 879 built from 1897 to the 1950s, 6 t of cattle, in use to the mid-1980s
#   (victorianrailways.net; Wikipedia, "Victorian Railways livestock transport").
# - New Zealand's J: 15 ft, two decks, 60 sheep (teara.govt.nz), the J5 built 1940-42 (MOTAT, object 8522).
# Estimates: the other sizes and weights, which have a roof, wheelbases, speeds and prices, 600 kg a head in Queensland, the sheep's 4 t and the
# year the New Zealand wagon was no longer had.
cv.wagon(OC, "oc-cattle-wagon", "Cattle wagon, cape gauge", "A bogie wagon with an open-topped cage of steel bars for 20 cattle, from Queensland's western railheads to the meatworks on the coast.",
         cv.livestock_wagon(13.23, 2.55, 1.0, 3.075, CAPE, COUPLER, dict(body="paint_silver", frame="oc_iron_red"), pens=4, roof=False, end=0.7, inset=2.35, r=0.4, spacing=1.6),
         speed=80, gauge=CAPE, tare=14.0, payload=12.0, kind="livestock", m3=60.0, loading=25, available="1977", discontinued="2000", units=44, price=75_000)
cv.wagon(OC, "oc-cattle-wagon-1600", "Cattle wagon, broad gauge", "A four-wheeled wagon of timber slats under a roof, 6 tonnes of cattle, once a common sight on Victoria's 1600 mm lines.",
         cv.livestock_wagon(6.8, 2.9, 1.1, 3.6, BROAD, COUPLER, dict(body="livery_maroon", frame="paint_black", roof="paint_grey"), pens=2, end=0.65, axles=1, inset=1.9, r=0.46),
         speed=70, gauge=BROAD, tare=8.0, payload=6.0, kind="livestock", m3=36.0, loading=15, available="1897", discontinued="1985", units=60, price=40_000, axles=2)
cv.wagon(OC, "oc-sheep-wagon", "Sheep wagon, cape gauge", "A four-wheeled wagon with two decks of slats for 60 sheep, from New Zealand's country yards to the freezing works.",
         cv.livestock_wagon(5.85, 2.4, 0.95, 3.2, CAPE, COUPLER, dict(body="oc_iron_red", frame="paint_black", roof="paint_grey"), decks=2, pens=2, animal="sheep", door=1.2,
                            end=0.64, axles=1, inset=1.6, r=0.4),
         speed=65, gauge=CAPE, tare=6.0, payload=4.0, kind="livestock", m3=22.0, loading=15, available="1940", discontinued="1980", units=50, price=30_000, axles=2)

# --- Trams ---
cv.tram(OC, "oc-low-floor-tram", "Low-floor tram, Oceania", "A 32 m five-section low-floor tram under 750 V wires for the standard-gauge city networks.",
        sections=[7.5, 5.5, 6.5, 5.5, 7.5], hung=(1, 3), speed=70, gauge=STANDARD, liv=dict(body="paint_white", lower="livery_green", front="paint_white"),
        seats=70, standing=140, available="2008", doors_per_section=1)
cv.tram(OC, "oc-light-rail-vehicle", "Light rail vehicle, Oceania", "A 40 m seven-section light rail vehicle under 750 V wires, for the long city lines with their own corridors.",
        sections=[7.5, 4.5, 6.0, 4.5, 6.0, 4.5, 7.5], hung=(1, 3, 5), speed=80, gauge=STANDARD, liv=dict(body="paint_white", lower="livery_turquoise", front="paint_white"),
        seats=90, standing=190, available="2014", doors_per_section=1)

# --- Buses (left-hand traffic only: the region keeps left) ---
cv.city_bus(OC, "oc-city-bus", "City bus, Oceania", "A 12.5 m low-floor city bus with two doors on the left.",
            liv=dict(body="paint_white", lower="livery_orange"), L=12.5, side=1, available="1995", seats=36, standing=50, doors=2)
cv.city_bus(OC, "oc-articulated-bus", "Articulated bus, Oceania", "An 18 m articulated bus for the busy lines, three doors on the left.",
            liv=dict(body="paint_white", lower="livery_light_blue"), L=18.0, side=1, articulated=True, available="1998")
cv.city_bus(OC, "oc-double-deck-bus", "Double-deck bus, Oceania", "A 12.5 m double-deck bus with two doors on the left, 70 seats.",
            liv=dict(body="livery_red", lower="paint_white"), L=12.5, side=1, double=True, available="2000", seats=70, standing=10)


# =============================================================================
# Road vehicles
# =============================================================================

import europe_vehicles as ev  # noqa: E402


def road(vid, name, desc, like, role, speed, build, available, **over):
    """A road vehicle with the figures of europe_vehicles' vehicle `like`, changed by `over` (BASE's names)."""
    seats, standing, wheel, crew, m3, kind, doors, board, step, loading, units = ev.CAPACITY[like]
    acc, brake, emergency, kw, empty, gross, axles, turn, grade = ev.PERFORMANCE[like]
    primary, pkm, prange, sec, skm, srange, pt, co2, nox, pm, noise = ev.ENERGY[like]
    price, life_y, life_km, dep, resid, mkm, my, growth, mdbf, age = ev.COSTS[like]
    fig = dict(mode="road", gauge=0, seats=seats, standing=standing, wheelchair=wheel, crew=crew, cargo_m3=m3, cargo_kind=kind,
               doors=doors, boarding=board, step_free=step, loading=loading, max_units=units, acc=acc, brake=brake,
               emergency=emergency, power_kw=kw, empty=empty, gross=gross, axles=axles, turn=turn, grade=grade,
               primary=primary, per_km=pkm, range_km=prange, secondary=sec, s_km=skm, s_range=srange, powertrain=pt,
               co2=co2, nox=nox, pm=pm, noise=noise, price=price, life_y=life_y, life_km=life_km, residual=resid, maint_km=mkm,
               maint_y=my, growth=growth, mdbf=mdbf, age_share=age, available=available,
               cargo_t=round(max(0.0, gross - empty - 0.1 * seats), 1) if role in ("lorry", "van", "refuse", "other") and m3 else 0.0)
    fig.update(over)
    cv.add(OC, vid, name, desc, role, speed, build, **fig)


def rig(m, hl, trailers, tractor_paint, trailer_build, kind="curtain"):
    """A prime mover and `trailers` (length, ...) hinged one behind the other, each trailer a section with its tri-axle group."""
    z_front = hl - 7.4
    joints, carried, zones = [hl - 7.2], [(hl - 1.5, hl - 4.6, hl - 5.9)], []
    z = z_front
    for i, length in enumerate(trailers):
        z_rear = z - length
        carried.append((z_rear + 4.0, z_rear + 2.7, z_rear + 1.4))
        zones.append((z, z_rear))
        if i < len(trailers) - 1:
            joints.append(z_rear - 0.2)
            z = z_rear - 0.4
    secs = split(m, joints, carried)
    tractor = secs[0]
    W = 2.5
    cab(tractor, W, hl - 2.4, hl, 3.5, tractor_paint)
    tractor.taper(tractor_paint, W - 0.2, W - 0.4, 3.5, 3.75, hl - 2.4, hl - 0.7, hl - 2.3, hl - 1.0)
    tractor.box("paint_grey", -0.5, 0.5, 0.6, 0.98, hl - 7.0, hl - 2.4)
    tractor.box("steel", -0.9, 0.9, 0.3, 1.0, hl - 0.05, hl + 0.35)  # bull bar
    for sx in (-1, 1):
        tractor.box("steel", sx * 1.3 - 0.04, sx * 1.3 + 0.04, 2.0, 3.8, hl - 2.5, hl - 2.4)  # exhaust stacks
    wheels(tractor, W, carried[0], 0.5, 0.3)
    for sec, (zf, zr), axles in zip(secs[1:], zones, carried[1:]):
        trailer_build(sec, W, zf, zr)
        wheels(sec, W, axles, 0.5, 0.3)


def curtain(sec, W, zf, zr):
    sec.box("paint_grey", -W / 2, W / 2, 0.95, 1.2, zr, zf)
    sec.box("paint_silver", -W / 2, W / 2, 1.2, 4.0, zr, zf)
    sec.box("paint_black", -W / 2 - 0.01, W / 2 + 0.01, 3.7, 3.8, zr, zf)


def tanker(sec, W, zf, zr):
    sec.box("paint_grey", -0.5, 0.5, 0.7, 1.0, zr, zf)
    yc, r = 2.2, 1.15
    sec.tube("paint_silver", (0, yc, zr + 0.2), (0, yc, zf - 0.2), r, r, seg=12)
    sec.box("paint_grey", -0.45, 0.45, yc + r - 0.05, yc + r + 0.08, zr + 0.4, zf - 0.4)
    sec.box("paint_orange", -0.2, 0.2, 0.9, 1.2, zr - 0.01, zr + 0.03)


CRATE = dict(body="aluminium", frame="paint_silver", roof="paint_silver")


def road_train(m):
    """Three livestock trailers behind one prime mover, filled one after the other from the front (#1365)."""
    done = [0]

    def crate(sec, W, zf, zr):
        k = done[0]
        done[0] += 1
        ev.slatted_body(sec, W, zr, zf, 1.1, 4.0, CRATE, decks=2, pens=2, part=(k / 3, (k + 1) / 3))
    rig(m, 26.75, [15.1, 15.1, 15.1], "paint_white", crate)


def stock_cab(paint):
    """A cab-over prime mover's cab with a bull bar and a deflector on its roof."""
    def build(m, W, z0, z1, H):
        cab(m, W, z0, z1, H, paint)
        m.taper(paint, W - 0.2, W - 0.4, H, H + 0.3, z0, z1 - 0.7, z0 + 0.1, z1 - 1.0)
        m.box("steel", -0.9, 0.9, 0.3, 1.0, z1 + 0.05, z1 + 0.35)
    return build


def ute(m, L=5.0, W=1.9, H=1.55, paint="paint_silver", cab_len=2.0, tyre=0.33, bar=False, canopy=False, rack=False):
    """A utility: a cab and a tray (an Australian ute: car-based or a 4x4 dual-cab)."""
    hl = L / 2
    zc1 = hl - 1.0
    zc0 = zc1 - cab_len
    m.taper(paint, W, W, 0.3, 0.95, -hl, hl, -hl + 0.05, hl - 0.2)  # lower body
    m.taper("glass", W - 0.1, W - 0.3, 0.95, H - 0.04, zc0, zc1, zc0 + 0.35, zc1 - 0.7)
    m.taper(paint, W - 0.3, W - 0.34, H - 0.04, H, zc0 + 0.35, zc1 - 0.7, zc0 + 0.4, zc1 - 0.75)
    m.box("paint_black", -W / 2 + 0.05, W / 2 - 0.05, 0.95, 1.05, -hl + 0.02, zc0 - 0.02)  # tray floor
    for sx in (-1, 1):
        m.box(paint, sx * (W / 2 - 0.04) - 0.04, sx * (W / 2 - 0.04) + 0.04, 0.95, 1.25, -hl, zc0)
    m.box(paint, -W / 2, W / 2, 0.95, 1.25, -hl, -hl + 0.08)
    m.box("trim_white", -W / 2 + 0.1, -W / 2 + 0.3, 0.6, 0.72, hl - 0.03, hl + 0.01)
    m.box("trim_white", W / 2 - 0.3, W / 2 - 0.1, 0.6, 0.72, hl - 0.03, hl + 0.01)
    m.box("red_paint", -W / 2 + 0.08, -W / 2 + 0.3, 0.7, 0.82, -hl - 0.01, -hl + 0.03)
    m.box("red_paint", W / 2 - 0.3, W / 2 - 0.08, 0.7, 0.82, -hl - 0.01, -hl + 0.03)
    if bar:
        m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.35, 1.0, hl, hl + 0.12)
    if canopy:
        m.taper(paint, W - 0.1, W - 0.2, 1.25, 1.85, -hl + 0.02, zc0 - 0.05, -hl + 0.1, zc0 - 0.2)
        m.box("glass", -W / 2 + 0.2, W / 2 - 0.2, 1.4, 1.7, -hl - 0.01, -hl + 0.03)
    if rack:
        for z in (-hl + 0.5, zc0 - 0.5):
            for sx in (-1, 1):
                m.box("steel", sx * (W / 2 - 0.1) - 0.03, sx * (W / 2 - 0.1) + 0.03, 1.25, 1.95, z - 0.03, z + 0.03)
        for sx in (-1, 1):
            m.box("steel", sx * 0.7 - 0.03, sx * 0.7 + 0.03, 1.9, 1.98, -hl + 0.5, zc0 - 0.5)
        m.box("steel", -0.7, 0.7, 1.95, 2.0, -hl + 0.45, -hl + 0.55)
        m.box("aluminium", -0.07, 0.07, 2.0, 2.1, -hl + 0.2, zc0 - 0.2)  # a ladder along the rack
    wheels(m, W, (-hl + 0.95, hl - 0.95), tyre, 0.24)


def van(m, L=5.3, W=1.95, H=2.0, paint="paint_white"):
    hl = L / 2
    m.taper(paint, W, W - 0.06, 0.3, H, -hl, hl - 1.0, -hl + 0.02, hl - 1.3)
    m.taper(paint, W, W - 0.1, 0.3, 1.05, hl - 1.0, hl, hl - 1.0, hl - 0.15)
    m.taper("glass", W - 0.1, W - 0.2, 1.05, H - 0.1, hl - 1.0, hl - 0.4, hl - 1.3, hl - 1.2)
    m.box("paint_black", -W / 2 + 0.05, W / 2 - 0.05, 0.3, 0.6, hl - 0.02, hl + 0.1)
    wheels(m, W, (-hl + 1.0, hl - 0.95), 0.33, 0.22)


def motorbike(m, cruiser=True):
    r = 0.33
    for z in (-0.75, 0.75):
        spin_wheel(m, "tyre", 0, r, z, r, 0.16, seg=12)
    m.taper("paint_black", 0.35, 0.3, 0.35, 0.72, -0.4, 0.45, -0.3, 0.35)
    m.taper("blue_paint", 0.38, 0.28, 0.72, 0.98, -0.2, 0.5, -0.1, 0.35)
    m.box("paint_black", -0.15, 0.15, 0.78, 0.9, -0.8, -0.1)
    m.beam("steel", (0, r, 0.75), (0, 1.05, 0.52), 0.06)
    m.beam("paint_black", (-0.45, 1.08, 0.5), (0.45, 1.08, 0.5), 0.035)
    m.box("steel", -0.12, 0.12, 0.45, 0.55, -0.95, -0.5)  # exhaust


def scooter(m):
    r = 0.2
    for z in (-0.5, 0.6):
        spin_wheel(m, "tyre", 0, r, z, r, 0.1, seg=10)
    m.taper("paint_teal", 0.4, 0.34, 0.25, 0.7, -0.7, 0.35, -0.6, 0.3)
    m.box("paint_black", -0.14, 0.14, 0.7, 0.8, -0.6, 0.0)
    m.beam("paint_grey", (0, r, 0.6), (0, 0.95, 0.4), 0.05)
    m.beam("paint_black", (-0.3, 0.98, 0.38), (0.3, 0.98, 0.38), 0.03)
    m.box("paint_teal", -0.2, 0.2, 0.2, 0.55, 0.28, 0.55)


def quad(m):
    r = 0.26
    for z in (-0.6, 0.6):
        for sx in (-1, 1):
            spin_wheel(m, "tyre", sx * 0.45, r, z, r, 0.2, seg=10)
    m.taper("paint_orange", 0.8, 0.7, 0.35, 0.7, -0.85, 0.85, -0.8, 0.8)
    m.box("paint_black", -0.17, 0.17, 0.7, 0.82, -0.6, 0.15)
    m.box("paint_grey", -0.3, 0.3, 0.7, 0.75, -0.95, -0.55)  # carrier
    m.box("paint_grey", -0.3, 0.3, 0.7, 0.75, 0.7, 1.0)
    m.beam("paint_black", (-0.4, 1.0, 0.45), (0.4, 1.0, 0.45), 0.035)


def pmv(m):
    """A Pacific passenger truck: a cab, then an open timber body with benches and a canvas roof on posts."""
    L, W = 7.5, 2.4
    hl = L / 2
    cab(m, W, hl - 1.9, hl, 2.6, "paint_white", low=0.6)
    m.box("paint_grey", -0.5, 0.5, 0.6, 0.95, -hl + 0.3, hl - 1.9)
    m.box("timber", -W / 2, W / 2, 0.95, 1.05, -hl, hl - 1.95)
    for sx in (-1, 1):
        m.box("timber_dark", sx * (W / 2 - 0.05) - 0.05, sx * (W / 2 - 0.05) + 0.05, 1.05, 1.6, -hl, hl - 1.95)
        m.box("timber", sx * 0.5 - 0.22, sx * 0.5 + 0.22, 1.2, 1.35, -hl + 0.2, hl - 2.2)
        for z in (-hl + 0.2, -hl + 2.0, hl - 2.25):
            m.box("timber_dark", sx * (W / 2 - 0.1) - 0.04, sx * (W / 2 - 0.1) + 0.04, 1.05, 2.6, z - 0.04, z + 0.04)
    m.taper("blue_paint", W, W - 0.2, 2.6, 2.85, -hl, hl - 1.95, -hl + 0.05, hl - 2.0)
    m.box("paint_orange", -W / 2, W / 2, 0.55, 0.75, -hl - 0.02, -hl + 0.04)
    wheels(m, W, (-hl + 1.5, hl - 1.2), 0.5, 0.28)


def touring_coach(m):
    hl, W, H = 7.0, 2.5, 3.7
    m.taper("paint_white", W, W - 0.1, 0.5, H, -hl, hl, -hl + 0.05, hl - 0.35)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.02)
        m.box("glass", x - 0.025, x + 0.025, 1.95, 3.3, -hl + 0.6, hl - 0.6)
        m.box("paint_navy", x - 0.025, x + 0.025, 0.9, 1.6, -hl + 0.2, hl - 0.2)
        for z in (-2.2, 0.6):  # luggage hold doors
            m.box("paint_grey", x - 0.03, x + 0.03, 0.6, 1.3, z - 0.7, z + 0.7)
    m.taper("glass", W - 0.1, W - 0.2, 1.2, H - 0.15, hl - 0.05, hl + 0.01, hl - 0.15, hl - 0.4)
    m.box("paint_orange", -W / 2 + 0.1, W / 2 - 0.1, 0.1, 0.5, -hl, -hl + 0.15)
    wheels(m, W, (-hl + 2.8, -hl + 4.2, hl - 2.8), 0.52, 0.3)


def box_lorry(m):
    L, W = 8.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.9, "paint_white")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.0)
    m.box("paint_silver", -W / 2, W / 2, 1.0, 3.7, -hl, hl - 2.15)
    m.box("paint_grey", -0.9, 0.9, 1.0, 3.0, -hl - 0.03, -hl + 0.02)  # roller door
    m.box("paint_orange", -W / 2, W / 2, 0.9, 1.0, -hl, hl - 2.15)
    wheels(m, W, (-hl + 2.0, hl - 1.3), 0.48, 0.3)


def flatbed(m):
    L, W = 8.0, 2.5
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.9, "paint_navy")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.0)
    m.box("timber", -W / 2, W / 2, 1.0, 1.15, -hl, hl - 2.15)  # tray
    m.box("paint_grey", -W / 2, W / 2, 1.15, 2.5, hl - 2.35, hl - 2.2)  # headboard
    for sx in (-1, 1):
        m.box("paint_grey", sx * (W / 2 - 0.03) - 0.03, sx * (W / 2 - 0.03) + 0.03, 1.15, 1.45, -hl, hl - 2.2)
    cv.goods_on_deck(m, [[("paint_orange", -0.6, 0.6, 1.15, 1.8, z, z + 1.2)] for z in (0.2, -2.0)])  # a load of pallets (#944)
    wheels(m, W, (-hl + 1.9, hl - 1.3), 0.48, 0.3)


def fire_tanker(m):
    L, W = 7.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.6, hl, 3.0, "red_paint")
    m.box("red_paint", -W / 2, W / 2, 0.7, 2.4, -hl, hl - 2.7)
    m.tube("paint_silver", (0, 2.5, -hl + 0.1), (0, 2.5, hl - 2.9), 0.75, 0.75, seg=10)  # the water tank
    m.box("paint_silver", -0.9, 0.9, 2.3, 2.5, hl - 2.6, hl - 0.5)  # roof of the crew cab: a light bar base
    m.box("blue_paint", -0.8, 0.8, 3.0, 3.12, hl - 1.6, hl - 1.3)
    m.box("paint_black", -0.3, 0.3, 0.35, 0.9, hl, hl + 0.14)  # bull bar
    wheels(m, W, (-hl + 1.7, hl - 1.3), 0.52, 0.3)


def police_car(m):
    car(m, 4.9, 1.9, 1.5, "paint_white", "saloon")
    for sx in (-1, 1):
        for i in range(8):
            z = -1.9 + i * 0.48
            m.box("blue_paint" if i % 2 == 0 else "yellow_paint", sx * 0.95 - 0.02, sx * 0.95 + 0.02, 0.5, 0.72, z, z + 0.46)
    m.box("blue_paint", -0.6, 0.6, 1.5, 1.62, -0.2, 0.2)


def ambulance(m):
    L, W = 6.0, 2.1
    hl = L / 2
    cab(m, W - 0.1, hl - 1.6, hl, 2.3, "paint_white", low=0.45)
    m.box("paint_white", -W / 2, W / 2, 0.5, 2.7, -hl, hl - 1.6)
    for sx in (-1, 1):
        m.box("awning_green", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 1.0, 1.3, -hl + 0.1, hl - 1.7)
        m.box("yellow_paint", sx * W / 2 - 0.02, sx * W / 2 + 0.02, 0.6, 0.8, -hl + 0.1, hl - 1.7)
    m.box("blue_paint", -0.9, 0.9, 2.7, 2.8, hl - 1.8, hl - 1.6)
    wheels(m, W, (-hl + 1.3, hl - 0.85), 0.38, 0.24)


def tow_truck(m):
    L, W = 7.5, 2.4
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 2.8, "yellow_paint")
    m.box("paint_grey", -0.5, 0.5, 0.55, 0.9, -hl + 0.4, hl - 2.0)
    m.taper("paint_grey", W - 0.2, W - 0.2, 1.0, 1.25, -hl, hl - 2.3, -hl + 0.8, hl - 2.3)  # the tilt tray, raked at its tail
    for sx in (-1, 1):
        m.box("yellow_paint", sx * (W / 2 - 0.1) - 0.04, sx * (W / 2 - 0.1) + 0.04, 1.25, 1.45, -hl, hl - 2.3)
    m.box("paint_orange", -0.5, 0.5, 2.8, 2.95, hl - 1.2, hl - 0.8)  # beacon bar
    wheels(m, W, (-hl + 1.7, hl - 1.2), 0.48, 0.28)


def refuse_truck(m):
    L, W = 9.5, 2.5
    hl = L / 2
    cab(m, W, hl - 2.0, hl, 3.0, "paint_white")
    m.taper("awning_green", W, W - 0.3, 0.9, 3.5, -hl, hl - 2.2, -hl + 0.1, hl - 2.4)
    m.box("paint_grey", -0.6, 0.6, 0.6, 1.4, -hl - 0.35, -hl)  # the lifting arm
    wheels(m, W, (-hl + 2.0, -hl + 3.3, hl - 1.3), 0.5, 0.3)


# --- cars and the rest ---
road("oc-hatchback", "Small hatchback", "A small five-door hatchback, the commonest new car in the cities of the region.", "hatchback", "car", 180,
     lambda m: car(m, 3.9, 1.75, 1.45, "paint_teal", "hatch"), "1985")
road("oc-large-saloon", "Large saloon", "A rear-drive family saloon of the kind built in Australia until the 2010s, with a long bonnet and a separate boot.", "saloon", "car", 200,
     lambda m: car(m, 4.9, 1.9, 1.45, "paint_navy", "saloon"), "1970")
road("oc-suv", "Family SUV", "A mid-size SUV, the family car of the suburbs, with roof rails.", "estate", "car", 190,
     lambda m: (car(m, 4.7, 1.9, 1.7, "paint_silver", "estate"), [m.box("steel", sx * 0.7 - 0.03, sx * 0.7 + 0.03, 1.7, 1.76, -1.2, 1.0) for sx in (-1, 1)]), "2005")
road("oc-ute", "Utility (ute)", "A car-based coupe utility: a saloon's cab with an open tray behind, as built in Australia and New Zealand for farm and tradesperson alike.", "saloon", "car", 190,
     lambda m: ute(m, L=5.0, W=1.9, H=1.5, paint="oc_khaki", cab_len=1.9), "1960", seats=2)
road("oc-dual-cab", "Dual-cab pickup", "A four-wheel-drive pickup with a double cab, a tray and a bull bar: the bestseller of the region.", "estate", "car", 160,
     lambda m: ute(m, L=5.3, W=1.9, H=1.8, paint="paint_white", cab_len=2.7, tyre=0.4, bar=True), "1995", seats=5, empty=2.1, gross=3.2, power_kw=150, cargo_t=1.0, cargo_m3=1.0)
road("oc-people-mover", "People mover", "A seven-seat people carrier with sliding doors.", "estate", "car", 180,
     lambda m: car(m, 5.2, 1.9, 1.8, "paint_grey", "estate"), "1995", seats=7)
road("oc-taxi", "Taxi, Oceania", "A saloon in taxi colours with a roof sign.", "taxi", "taxi", 190,
     lambda m: (car(m, 4.9, 1.9, 1.45, "paint_white", "saloon"), m.box("yellow_paint", -0.3, 0.3, 1.45, 1.6, -0.5, -0.3)), "1985")
road("oc-maxi-taxi", "Maxi taxi", "A wheelchair-accessible people-mover taxi with a roof sign.", "taxi", "taxi", 160,
     lambda m: (car(m, 5.2, 1.9, 1.9, "paint_white", "estate"), m.box("yellow_paint", -0.3, 0.3, 1.9, 2.05, -0.5, -0.3)), "2000", seats=6, wheelchair=1)
road("oc-motorbike", "Motorbike", "A road motorbike with a high handlebar.", "motorcycle", "motorcycle", 170, motorbike, "1960")
road("oc-scooter", "Scooter", "A 50 cc scooter for the town centre.", "motorcycle", "motorcycle", 60, scooter, "1965",
     power_kw=3, empty=0.1, gross=0.2, per_km=0.025, co2=60, price=3_000)
road("oc-quad-bike", "Quad bike", "A farm all-terrain vehicle with a carrier front and back, as on every sheep and cattle station.", "motorcycle", "other", 70, quad, "1985",
     seats=1, power_kw=20, empty=0.3, gross=0.5, per_km=0.07, co2=160, price=9_000, axles=2, turn=4.0)
road("oc-van", "Van, Oceania", "A 3.5 tonne panel van for trades and parcels.", "panel-van", "van", 150, van, "1985")
road("oc-box-lorry", "Box lorry, Oceania", "A two-axle pantech lorry with a roller door, for city deliveries.", "rigid-lorry", "lorry", 100, box_lorry, "1980")
road("oc-flatbed", "Flatbed truck", "A two-axle tray truck for building materials and farm loads.", "rigid-lorry", "lorry", 100, flatbed, "1980", cargo_m3=18.0, cargo_kind="general")
road("oc-fuel-tanker", "Fuel tanker, semi-trailer", "A prime mover and a fuel tank semi-trailer, 19 m, for the fuel depots and country towns.", "articulated-lorry", "lorry", 100,
     lambda m: rig(m, 9.5, [11.2], "paint_white", tanker), "1985", cargo_m3=40.0, cargo_kind="liquid", cargo_t=30.0, gross=48.0)
road("oc-b-double", "B-double", "A prime mover with two 9 m trailers, 26 m and 62.5 tonnes, the freight lorry of the main highways.", "articulated-lorry", "lorry", 100,
     lambda m: rig(m, 13.0, [9.0, 9.2], "paint_white", curtain), "1990", cargo_m3=130.0, cargo_t=40.0, gross=62.5, power_kw=450, axles=9)
road("oc-road-train", "Road train", "A prime mover with three slatted trailers of two decks, 53.5 m and 115 tonnes, hauling cattle along the outback highways where no other lorry may.", "articulated-lorry", "other", 100,
     road_train, "1970", cargo_m3=300.0, cargo_kind="livestock", cargo_t=80.0, gross=115.0, power_kw=700, axles=15, turn=20.0)
# Livestock lorries (#1365), role "other" as the road train's, so that ordinary goods never ride in them. Sourced: a semi-trailer's
# 12.5 m of deck within 19 m, two decks of cattle at most (nhvr.gov.au, livestock notices); a New Zealand truck's 7.5 m
# deck on four axles, with two decks for cattle (trademe.co.nz listing) under 4.25 m (nztrucking.co.nz). Estimates: the
# weights, the years and the rest. The ramp is every livestock lorry's: the game loads them at the kerb, the real ones at a yard's race.
road("oc-livestock-semi", "Livestock semi-trailer", "A prime mover with a bull bar and a slatted aluminium crate of 12.5 m, two decks of cattle or 24 tonnes, between the stations, the saleyards and the abattoir.",
     "livestock-lorry-artic", "other", 100, ev.livestock_artic(L=15.8, W=2.5, H=4.3, liv=CRATE, decks=2, pens=4, floor=1.15, cab_length=2.5, cab_height=3.5, front=3.3, kingpin=11.2,
                                                               cab_build=stock_cab("livery_green")),
     "1980", cargo_m3=95.0, cargo_t=24.0, empty=17.5, gross=42.5, power_kw=400)
road("oc-stock-truck", "Stock truck", "A four-axle truck with a two-deck aluminium stock crate, collecting cattle from New Zealand's farms for the works, 11 tonnes.",
     "livestock-lorry", "other", 90, ev.livestock_rigid(L=10.2, W=2.5, H=4.25, liv=CRATE, decks=2, pens=3, floor=1.15, cab_length=2.3, cab_height=3.1,
                                                        axles=(-5.1 + 1.5, -5.1 + 2.85, 5.1 - 3.1, 5.1 - 1.3), cab_build=stock_cab("livery_red")),
     "1985", cargo_m3=56.0, cargo_t=11.0, empty=14.0, gross=27.0, power_kw=300, axles=4, turn=10.5)
road("oc-refuse-truck", "Refuse lorry, Oceania", "A three-axle side-loader with a lifting arm for the wheelie bins.", "refuse-truck", "refuse", 80, refuse_truck, "1990")
road("oc-fire-tanker", "Bushfire tanker", "A four-wheel-drive crew-cab tanker with 3 000 litres, for rural brigades.", "fire-engine", "fire", 100, fire_tanker, "1980", cargo_m3=3.0)
road("oc-police-car", "Highway patrol car", "A saloon in chequered patrol markings with a light bar.", "police-car", "police", 210, police_car, "1985")
road("oc-ambulance", "Ambulance, Oceania", "A van-bodied ambulance in white with a green and yellow band.", "ambulance", "ambulance", 130, ambulance, "1985")
road("oc-tow-truck", "Tow truck", "A two-axle truck with a tilting tray for broken-down and crashed cars.", "rigid-lorry", "other", 100, tow_truck, "1985",
     cargo_m3=0.0, cargo_t=0.0, cargo_kind="")

# --- Buses, continued: coach, school bus, Pacific truck-bus ---
road("oc-touring-coach", "Touring coach", "A 14 m three-axle coach with a luggage hold, for the long routes and tours.", "coach", "coach", 100, touring_coach, "1990", seats=57, empty=15.0, gross=24.0)
cv.city_bus(OC, "oc-school-bus", "School bus, Oceania", "A 10 m school bus with high-backed seats and one door on the left.",
            liv=dict(body="yellow_paint", lower="paint_black"), L=10.0, side=1, available="1985", seats=50, standing=0, doors=1, step_free=False,
            empty=8.5, gross=13.0, power_kw=170, axles=2)
road("oc-pmv-bus", "Passenger truck-bus", "A truck chassis with an open timber body, benches and a canvas roof: the cross-island bus of Papua New Guinea, Fiji and Samoa.", "coach", "bus", 70, pmv,
     "1975", seats=30, standing=10, empty=5.5, gross=8.5, power_kw=130, doors=1, axles=2, turn=10.0)


# =============================================================================
# Buildings and street furniture
# =============================================================================

def reg(id, name, description, type, storeys=1, households=0, jobs=0, visitors=0, zones=None, basement_levels=1, depth_m=None,
        footing=None, icon=None, centred=False, available="1900", countries=None, extra="", grows=True, eff=0.7,
        props_menu=False):
    """Registers a builder. households/jobs may be "auto": from the floor area the model's bounds give (eff = share of it usable)."""
    def wrap(fn):
        ASSETS.append(dict(id=id, name=name, description=description, type=type, zones=zones or [], storeys=storeys,
                           households=households, jobs=jobs, visitors=visitors, basement_levels=basement_levels,
                           depth_m=depth_m if depth_m is not None else basement_levels * 3.5 + 1.5, footing=footing, icon=icon,
                           centred=centred, recentre=not centred, footing_at=None, build=fn, available=available,
                           countries=countries or [], extra=extra, grows=grows, eff=eff, props_menu=props_menu))
        return fn
    return wrap


def res(id, name, description, storeys, zones=("residential",), **k):
    return reg(id, name, description, "residential", storeys=storeys, zones=list(zones), **k)


def wins(m, hw, hd, levels, w=1.2, h=1.3, sp=3.0, mat="window", frame=None, sides=("front", "back", "left", "right"), margin=1.0, shutters=None):
    for s in sides:
        m.windows(mat, s, hw, hd, levels, w, h, sp, margin=margin, frame=frame, shutters=shutters)


def door_at(m, side, hw, hd, centre, width=1.1, height=2.3, mat="door"):
    m.facade_box(mat, side, hw, hd, centre - width / 2, centre + width / 2, 0.0, height, 0.08)


def verandah(m, x0, x1, z0, z1, y, h, roof="oc_iron_red", post="oc_lace", rail=True, sides=("front",), step=2.4, ring=None):
    """A verandah: a roof slab over (x0..x1, z0..z1) at y + h, posts and a rail along the outer edges named in `sides`
    (front = +z edge z1, back = z0, left = x0, right = x1), the floor at y."""
    m.box(roof, x0 - 0.1, x1 + 0.1, y + h, y + h + 0.14, z0 - 0.1, z1 + 0.1)
    for s in sides:
        if s in ("front", "back"):
            z = z1 if s == "front" else z0
            n = max(1, int(round((x1 - x0) / step)))
            for i in range(n + 1):
                x = x0 + i * (x1 - x0) / n
                m.box(post, x - 0.06, x + 0.06, y, y + h, z - 0.06, z + 0.06)
            if rail:
                m.box(post, x0, x1, y + 0.85, y + 0.95, z - 0.03, z + 0.03)
                m.box(post, x0, x1, y + h - 0.35, y + h - 0.2, z - 0.03, z + 0.03)  # a frieze under the roof
        else:
            x = x1 if s == "right" else x0
            n = max(1, int(round((z1 - z0) / step)))
            for i in range(n + 1):
                z = z0 + i * (z1 - z0) / n
                m.box(post, x - 0.06, x + 0.06, y, y + h, z - 0.06, z + 0.06)
            if rail:
                m.box(post, x - 0.03, x + 0.03, y + 0.85, y + 0.95, z0, z1)
                m.box(post, x - 0.03, x + 0.03, y + h - 0.35, y + h - 0.2, z0, z1)


def chimney(m, x, z, y0, y1, mat="brick_red"):
    m.box(mat, x - 0.4, x + 0.4, y0, y1, z - 0.3, z + 0.3)
    m.box("concrete_dark", x - 0.46, x + 0.46, y1, y1 + 0.1, z - 0.36, z + 0.36)


# ---- Low density ----

@res("queenslander", "Queenslander", "A timber house raised on stumps with a verandah on three sides, weatherboard walls and a corrugated-iron roof, open and shaded underneath, as in Queensland.",
     1, households=1, available="1860", countries=["AU"])
def queenslander(m):
    hw, hd = 4.8, 3.8
    fl = 2.4
    for x in (-hw - 1.0, -hw + 1.6, 0.0, hw - 1.6, hw + 1.0):
        for z in (-hd - 0.8, hd + 0.8):
            m.box("timber_dark", x - 0.1, x + 0.1, 0.0, fl, z - 0.1, z + 0.1)
    for x in (-hw - 1.0, hw + 1.0):
        m.box("timber_dark", x - 0.1, x + 0.1, 0.0, fl, -0.1, 0.1)
    m.box("timber_dark", -hw - 1.1, hw + 1.1, fl - 0.2, fl, -hd - 0.9, hd + 0.9)  # bearers
    m.box("timber_dark", -hw - 1.0, hw + 1.0, 0.0, 1.9, hd + 0.74, hd + 0.8)  # lattice at the front under-house
    m.box("timber", -hw - 1.2, hw + 1.2, fl, fl + 0.12, -hd - 1.0, hd + 1.2)
    m.cbox("oc_weatherboard", 0, 0, 2 * hw, 2 * hd, fl + 0.12, fl + 3.3)
    m.gable_roof("oc_iron_red", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, fl + 3.3, 2.2, along="x", hip=2.2)
    verandah(m, -hw - 1.2, hw + 1.2, -hd - 1.0, hd + 1.2, fl + 0.12, 2.6, sides=("front", "left", "right"), step=2.0)
    for i in range(4):
        m.box("timber", -0.8, 0.8, 0.0, 0.6 * (i + 1), hd + 2.0 - 0.3 * i, hd + 2.3 - 0.3 * i)
    wins(m, hw, hd, [fl + 1.1], w=1.1, h=1.5, sp=2.4, frame="trim_white", shutters=None, sides=("front", "back"))
    door_at(m, "front", hw, hd, 0.0, 1.0, 2.2)
    m.box("timber", 0.0 - 0.3, 0.3, fl + 0.12, fl + 2.3, hd + 0.02, hd + 0.1)
    chimney(m, -2.5, 0.0, fl + 3.0, fl + 5.6)


@res("weatherboard-bungalow", "Weatherboard bungalow", "A weatherboard villa with a hipped corrugated roof, a projecting front gable and a bull-nose verandah, as in New Zealand and Australian suburbs.",
     1, households=1, available="1890")
def weatherboard(m):
    hw, hd = 5.0, 3.8
    m.box("concrete_dark", -hw - 0.1, hw + 0.1, 0.0, 0.5, -hd - 0.1, hd + 0.1)
    m.cbox("oc_weatherboard_blue", 0, 0, 2 * hw, 2 * hd, 0.5, 3.4)
    m.gable_roof("oc_iron_green", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 3.4, 2.2, along="x", hip=2.0)
    m.box("oc_weatherboard_blue", -1.8, 1.8, 0.5, 3.4, hd, hd + 1.1)  # the projecting front gable
    m.gable_roof("oc_iron_green", -2.0, 2.0, hd - 0.2, hd + 1.4, 3.4, 1.6, along="z", hip=0.0)
    verandah(m, -hw, -1.8, hd, hd + 1.8, 0.5, 2.6, roof="oc_iron_green", sides=("front",), step=1.6)
    verandah(m, 1.8, hw, hd, hd + 1.8, 0.5, 2.6, roof="oc_iron_green", sides=("front",), step=1.6)
    m.box("window", -1.0, 1.0, 1.4, 2.7, hd + 1.1, hd + 1.16)
    wins(m, hw, hd, [1.5], w=1.0, h=1.4, sp=2.6, frame="trim_white", sides=("back", "left", "right"))
    for x in (-3.8, 3.8):
        m.box("window", x - 0.5, x + 0.5, 1.5, 2.9, hd + 0.02, hd + 0.08)
    door_at(m, "front", hw, hd, 3.0, 1.0, 2.2)
    chimney(m, 2.5, -1.0, 3.2, 6.4, "brick_red")


@res("brick-veneer-home", "Brick veneer home", "A 1970s suburban brick home with a hipped tile roof, a wide front window and a double garage, the commonest house of Australian suburbs.",
     1, households=1, available="1955", countries=["AU"])
def brick_veneer(m):
    hw, hd = 6.3, 5.5
    m.cbox("oc_brick_orange", 0, 0, 2 * hw, 2 * hd, 0.0, 2.7)
    m.gable_roof("oc_tile", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 2.7, 2.4, along="x", hip=2.4)
    m.box("oc_brick_orange", hw - 5.5, hw, 0.0, 2.6, hd, hd + 0.2)
    m.box("concrete_light", hw - 5.4, hw - 0.1, 0.0, 2.3, hd + 0.2, hd + 0.3)  # garage face with its door
    for x in (hw - 4.1, hw - 1.4):
        m.box("concrete_light", x - 1.2, x + 1.2, 0.0, 2.1, hd + 0.3, hd + 0.36)
    m.box("window", -hw + 1.2, -hw + 5.0, 0.9, 2.1, hd + 0.02, hd + 0.08)
    m.box("trim_white", -hw + 1.1, -hw + 5.1, 0.8, 0.9, hd + 0.02, hd + 0.12)
    door_at(m, "front", hw, hd, -0.5, 1.0, 2.2)
    wins(m, hw, hd, [0.9], w=1.4, h=1.2, sp=3.2, sides=("back", "left", "right"), frame="trim_white")
    chimney(m, -3.0, -1.0, 2.8, 5.0, "oc_brick_orange")


@res("split-level-house", "Split-level house", "A 1970s split-level brick house, a two-storey wing beside a single-storey one on the slope, with low-pitched roofs.",
     2, households=1, available="1965")
def split_level(m):
    m.box("oc_brick_cream", -6.0, 0.4, 0.0, 6.0, -5.0, 5.0)
    m.box("oc_brick_orange", 0.4, 6.0, 0.0, 3.0, -5.0, 5.0)
    m.gable_roof("oc_iron_charcoal", -6.3, 0.7, -5.3, 5.3, 6.0, 1.3, along="z")
    m.gable_roof("oc_iron_charcoal", 0.1, 6.3, -5.3, 5.3, 3.0, 1.0, along="z")
    m.box("timber", -5.0, -1.0, 3.2, 3.4, 5.0, 6.0)  # a balcony
    m.box("steel", -5.0, -1.0, 3.4, 4.2, 5.9, 5.95)
    for s, hw, hd, lv in (("front", 0, 5.0, [1.0, 4.0]),):
        m.windows("window", "front", 3.0, 5.0, [1.0, 4.0], 1.3, 1.3, 3.0, margin=1.0, frame="trim_white")
    m.facade_box("window", "front", 6.0, 5.0, 2.0, 5.0, 0.9, 2.2, 0.06)
    door_at(m, "front", 6.0, 5.0, 4.5, 1.0, 2.2)
    for x, z in ((-0.5, 0.0),):
        pass


@res("pacific-fale", "Pacific fale compound", "A family compound of open-sided timber fale on raised platforms, a main house with a thatched oval roof, a smaller fale and a cookhouse, with woven blinds, as in Samoa, Tonga and Fiji.",
     1, households=2, available="1500", basement_levels=0, depth_m=1.0)
def fale(m):
    def one(cx, cz, hw, hd, rise, roof):
        m.box("stone_masonry", cx - hw - 0.4, cx + hw + 0.4, 0.0, 0.5, cz - hd - 0.4, cz + hd + 0.4)
        for x in (-hw, -hw / 2, 0.0, hw / 2, hw):
            for z in (-hd, hd):
                m.box("timber_dark", cx + x - 0.08, cx + x + 0.08, 0.5, 2.3, cz + z - 0.08, cz + z + 0.08)
        m.box("timber", cx - hw, cx + hw, 0.5, 0.58, cz - hd, cz + hd)
        m.box("wicker", cx - hw + 0.1, cx + hw - 0.1, 0.58, 1.1, cz + hd - 0.05, cz + hd)  # a woven blind half lowered
        m.gable_roof(roof, cx - hw - 0.8, cx + hw + 0.8, cz - hd - 0.8, cz + hd + 0.8, 2.3, rise, along="x", hip=hw * 0.7)
    one(-2.5, -1.5, 3.4, 2.6, 2.6, "oc_thatch")
    one(3.8, 3.4, 2.0, 1.6, 1.7, "oc_iron_grey")
    m.box("timber_dark", 3.0, 5.6, 0.0, 2.0, -4.2, -2.0)  # the cookhouse
    m.gable_roof("oc_iron_grey", 2.8, 5.8, -4.4, -1.8, 2.0, 1.0, along="x")
    m.box("steel", 4.0, 4.3, 2.0, 3.2, -3.3, -3.0)  # its chimney pipe
    m.tube("oc_iron_grey", (-5.5, 0.0, 4.2), (-5.5, 1.6, 4.2), 0.8, 0.8, seg=8)  # a rainwater tank


# ---- Medium density ----

@res("federation-terraces", "Federation terraces", "A row of three brick terrace houses with cast-iron lace verandahs and balconies and parapets, as in Sydney's Paddington and Melbourne's Carlton.",
     2, zones=("residential",), households=3, available="1885")
def federation_terraces(m):
    n, uw, d = 3, 5.0, 10.0
    hw, hd = n * uw / 2, d / 2
    m.cbox("brick_red", 0, 0, n * uw, d, 0.0, 7.2)
    m.box("oc_lace", -hw - 0.05, hw + 0.05, 7.2, 8.2, hd - 0.5, hd + 0.1)  # parapet
    m.box("trim_white", -hw - 0.1, hw + 0.1, 8.2, 8.4, hd - 0.6, hd + 0.2)
    m.gable_roof("oc_iron_grey", -hw, hw, -hd, hd - 0.5, 7.2, 1.6, along="x")
    verandah(m, -hw, hw, hd, hd + 1.9, 0.0, 3.2, roof="oc_iron_grey", sides=("front",), step=1.25)
    verandah(m, -hw, hw, hd, hd + 1.9, 3.5, 3.2, roof="oc_iron_grey", sides=("front",), step=1.25)
    for i in range(n):
        c = -hw + uw * (i + 0.5)
        door_at(m, "front", hw, hd, c - 1.0, 1.0, 2.4)
        for y in (0.9, 4.2):
            m.facade_box("window", "front", hw, hd, c, c + 1.5, y, y + 1.6, 0.06)
        m.facade_box("window", "front", hw, hd, c - 1.2, c - 0.6, 4.2, 5.8, 0.06)
        chimney(m, -hw + uw * i, 0.0, 7.2, 9.8)
    chimney(m, hw, 0.0, 7.2, 9.8)


@res("walk-up-flats", "Walk-up flats", "A three-storey brick block of flats with balcony access and an open stair, one of the six-packs of the 1950s to 1970s.",
     3, zones=("residential",), households="auto", available="1950", eff=0.62)
def walk_up(m):
    w, d = 14.0, 11.0
    hw, hd = w / 2, d / 2
    m.cbox("oc_brick_cream", 0, 0, w, d, 0.0, 9.6)
    m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, 9.6, 10.0)
    for f in range(3):
        y = f * 3.2
        m.box("concrete_light", -hw, hw, y + 3.0 if f < 2 else y + 3.0, y + 3.2, hd, hd + 1.4)  # balcony slab
        m.box("steel", -hw, hw, y + 3.2, y + 4.1, hd + 1.35, hd + 1.4)
        for i in range(4):
            c = -hw + 1.8 + i * 3.4
            m.facade_box("window", "front", hw, hd, c, c + 1.6, y + 1.0, y + 2.2, 0.06)
            door_at(m, "front", hw, hd, c + 2.4, 0.9, 2.1) if f == 0 and i == 3 else None
    m.box("concrete_light", hw - 1.2, hw + 1.6, 0.0, 10.4, -hd, -hd + 3.0)  # stair tower at the back right
    wins(m, hw, hd, [1.0, 4.2, 7.4], w=1.4, h=1.2, sp=3.2, sides=("back", "left", "right"))


@res("art-deco-flats", "Art Deco flats", "A four-storey block of flats in cream render with a central fin, horizontal bands and rounded corners, the style of 1930s Sydney and Wellington.",
     4, zones=("residential",), households="auto", available="1930", eff=0.66)
def art_deco(m):
    w, d = 15.2, 12.0
    hw, hd = w / 2, d / 2
    m.cbox("render_cream", 0, 0, w, d, 0.0, 12.8)
    for f in range(4):
        y = 3.0 + f * 3.2
        m.box("trim_white", -hw - 0.15, hw + 0.15, y, y + 0.25, -hd - 0.15, hd + 0.2)  # horizontal bands
        for sx in (-1, 1):
            m.box("render_cream", sx * (hw - 1.0) - 1.0, sx * (hw - 1.0) + 1.0, y - 3.0 + 0.9, y - 3.0 + 2.3, hd, hd + 0.5)  # corner bays
    m.box("trim_white", -1.0, 1.0, 0.0, 14.8, hd, hd + 0.5)  # the central fin
    m.box("render_cream", -0.7, 0.7, 14.8, 15.6, hd, hd + 0.4)
    m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, 12.8, 13.2)
    wins(m, hw, hd, [1.0, 4.2, 7.4, 10.6], w=1.4, h=1.3, sp=2.6, sides=("front", "back", "left", "right"), frame="trim_white")
    door_at(m, "front", hw, hd, 0.0, 1.8, 2.6)



def floors_block(m, w, d, floors, st, y0, wall, glass="glass", slab="concrete_light", band=0.9, proud=0.0):
    """A tower body: glazing bands between slab edges on all four sides, one storey at a time."""
    hw, hd = w / 2, d / 2
    m.cbox(wall, 0, 0, w - 0.2, d - 0.2, y0, y0 + floors * st)
    for f in range(floors):
        y = y0 + f * st
        m.box(slab, -hw, hw, y, y + st - band, -hd, hd)
        m.box(glass, -hw + 0.3, hw - 0.3, y + st - band, y + st, -hd - 0.03, hd + 0.03)
        m.box(glass, -hw - 0.03, hw + 0.03, y + st - band, y + st, -hd + 0.3, hd - 0.3)


def balconies(m, w, d, floors, st, y0, depth=1.5, every=1, mat="concrete_light", rail="glass"):
    hw, hd = w / 2, d / 2
    for f in range(0, floors, every):
        y = y0 + f * st
        m.box(mat, -hw + 0.4, hw - 0.4, y, y + 0.2, hd, hd + depth)
        m.box(rail, -hw + 0.4, hw - 0.4, y + 0.2, y + 1.1, hd + depth - 0.06, hd + depth)


def roof_plant(m, w, d, y, mat="concrete_dark"):
    m.box(mat, -w / 4, w / 4, y, y + 2.6, -d / 4, d / 4)
    m.box("steel", w / 4 - 0.2, w / 4, y, y + 4.0, 0.0, 0.2)  # a mast


@res("housing-slab-block", "Slab apartment block", "A ten-storey concrete slab with balcony access along its front, the public housing of the 1960s and 1970s, rising from a plinth of garages.",
     10, households="auto", available="1962", eff=0.62)
def slab_block(m):
    w, d, floors, st = 30.0, 14.0, 10, 3.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_dark", 0, 0, w + 0.4, d + 0.4, 0.0, 3.0)  # plinth with garages
    floors_block(m, w, d, floors, st, 3.0, "oc_brick_cream", slab="concrete_light", band=1.2)
    for f in range(floors):  # the access gallery
        y = 3.0 + f * st
        m.box("concrete_light", -hw, hw, y, y + 0.2, hd, hd + 1.6)
        m.box("steel", -hw, hw, y + 0.2, y + 1.0, hd + 1.55, hd + 1.6)
    for sx in (-1, 1):
        m.box("concrete_light", sx * (hw - 2.2) - 1.8, sx * (hw - 2.2) + 1.8, 3.0, 3.0 + floors * st + 1.8, -hd - 1.6, -hd)  # stair towers
    m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, 3.0 + floors * st, 3.0 + floors * st + 0.5)


@res("podium-apartments", "Podium apartments", "Eight storeys of flats with balconies over a three-level podium of shops and car parking.",
     9, households="auto", available="1995", eff=0.6)
def podium_apts(m):
    w, d = 30.0, 22.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 9.0)
    for f in range(3):
        y = f * 3.0
        m.box("glass", -hw + 0.5, hw - 0.5, y + 0.4, y + 2.4, hd - 0.02, hd + 0.04)
        m.box("concrete_dark", -hw, hw, y + 2.6, y + 3.0, hd, hd + 0.3)
    uw, ud = 30.0, 12.0
    m.cbox("concrete_light", 0, hd - ud / 2 - 4.0, uw - 0.2, ud - 0.2, 9.0, 9.0 + 6 * 3.0)
    for f in range(6):
        y = 9.0 + f * 3.0
        m.box("oc_teal_glass", -uw / 2 + 0.3, uw / 2 - 0.3, y + 0.6, y + 2.5, hd - 4.0 + 0.0, hd - 4.0 + 0.03)
        m.box("concrete_light", -uw / 2 + 0.3, uw / 2 - 0.3, y, y + 0.2, hd - 4.0, hd - 4.0 + 1.5)  # balconies
        m.box("glass", -uw / 2 + 0.3, uw / 2 - 0.3, y + 0.2, y + 1.1, hd - 4.0 + 1.44, hd - 4.0 + 1.5)
    m.box("concrete_dark", -uw / 2, uw / 2, 27.0, 27.4, -hd + 3.0, hd - 3.9 + 0.0)
    m.box("aluminium", -5, 5, 9.0, 9.4, -hd + 1.0, -hd + 4.0)  # a podium garden


@res("cross-plan-tower", "Cross-plan housing tower", "A twelve-storey tower of four wings round a central lift core, in cream brick, as in the housing estates built from the 1960s.",
     12, households="auto", available="1965", eff=0.45)
def cross_plan(m):
    st, floors = 3.0, 12
    m.box("oc_brick_cream", -11.0, 11.0, 0.0, floors * st, -4.0, 4.0)
    m.box("oc_brick_cream", -4.0, 4.0, 0.0, floors * st, -11.0, 11.0)
    for f in range(floors):
        y = f * st
        m.box("window", -10.0, 10.0, y + 1.0, y + 2.0, 3.98, 4.04)
        m.box("window", -10.0, 10.0, y + 1.0, y + 2.0, -4.04, -3.98)
        m.box("window", 3.98, 4.04, y + 1.0, y + 2.0, -10.0, 10.0)
        m.box("window", -4.04, -3.98, y + 1.0, y + 2.0, -10.0, 10.0)
        m.box("concrete_light", -11.1, 11.1, y, y + 0.2, -4.1, 4.1)
        m.box("concrete_light", -4.1, 4.1, y, y + 0.2, -11.1, 11.1)
    m.box("concrete_dark", -11.1, 11.1, floors * st, floors * st + 0.4, -4.1, 4.1)
    m.box("concrete_dark", -4.1, 4.1, floors * st, floors * st + 0.4, -11.1, 11.1)
    m.box("concrete_dark", -2.5, 2.5, floors * st + 0.4, floors * st + 3.2, -2.5, 2.5)  # the lift room


# ---- High-rise (real height, for the residential_tower zone) ----

def tower_podium(m, w, d, h=7.0):
    # A podium 1 m wider than the tower on each side, so a slender tower fits the floor-area ratio of the high-rise zones.
    pw, pd = w + 2.0, d + 2.0
    m.cbox("concrete_light", 0, 0, pw, pd, 0.0, h)
    m.box("glass", -pw / 2 + 0.5, pw / 2 - 0.5, 0.5, h - 1.5, pd / 2 - 0.02, pd / 2 + 0.03)
    m.box("concrete_dark", -pw / 2 - 0.2, pw / 2 + 0.2, h, h + 0.4, -pd / 2 - 0.2, pd / 2 + 0.2)


@res("glass-apartment-tower", "Glass apartment tower", "A 45-storey glass tower of flats with a balcony on every floor and a lit crown, over a three-level podium, as on the Gold Coast and in Melbourne's Docklands.",
     45, households="auto", available="2005", eff=0.5)
def glass_tower(m):
    w, d, floors, st = 32.0, 32.0, 45, 3.3
    tower_podium(m, w, d)
    floors_block(m, w, d, floors, st, 7.4, "oc_blue_glass", glass="oc_blue_glass", slab="concrete_light", band=1.1)
    balconies(m, w, d, floors, st, 7.4 + 0.1, depth=1.6, every=1)
    top = 7.4 + floors * st
    m.cbox("concrete_dark", 0, 0, w, d, top, top + 0.6)
    m.cbox("concrete_light", 0, 0, w - 8.0, d - 8.0, top + 0.6, top + 5.0)
    m.cbox("light_warm", 0, 0, w - 7.0, d - 7.0, top + 5.0, top + 6.0)
    m.box("steel", -0.2, 0.2, top + 6.0, top + 20.0, -0.2, 0.2)
    m.box("beacon_red", -0.4, 0.4, top + 19.6, top + 20.4, -0.4, 0.4)


@res("surfers-balcony-tower", "Wrap-balcony resort tower", "A 40-storey beach tower whose slabs project into wrap-round balconies, with sun-hoods and a pool deck on a low podium, as along the Gold Coast.",
     40, households="auto", available="1985", eff=0.5)
def balcony_tower(m):
    w, d, floors, st = 30.0, 26.0, 40, 3.2
    tower_podium(m, w, d, 9.0)
    hw, hd = w / 2, d / 2
    y0 = 9.4
    m.cbox("render_cream", 0, 0, w - 2.4, d - 2.4, y0, y0 + floors * st)
    for f in range(floors):
        y = y0 + f * st
        m.box("concrete_light", -hw, hw, y, y + 0.3, -hd, hd)  # the projecting slab
        m.box("oc_teal_glass", -hw + 0.1, hw - 0.1, y + 0.3, y + 1.2, hd - 0.1, hd - 0.04)
        m.box("oc_teal_glass", -hw + 0.1, hw - 0.1, y + 0.3, y + 1.2, -hd + 0.04, -hd + 0.1)
        m.box("oc_teal_glass", hw - 0.1, hw - 0.04, y + 0.3, y + 1.2, -hd + 0.1, hd - 0.1)
        m.box("oc_teal_glass", -hw + 0.04, -hw + 0.1, y + 0.3, y + 1.2, -hd + 0.1, hd - 0.1)
        m.box("window", -hw + 1.6, hw - 1.6, y + 0.6, y + 2.6, hd - 1.22, hd - 1.16)
    top = y0 + floors * st
    m.box("concrete_dark", -hw, hw, top, top + 0.5, -hd, hd)
    m.box("concrete_light", -6, 6, top + 0.5, top + 4.5, -4, 4)
    for sx in (-1, 1):
        m.box("steel", sx * 5.0 - 0.2, sx * 5.0 + 0.2, top + 4.5, top + 18.0, -0.2, 0.2)
    m.box("beacon_red", 4.6, 5.4, top + 17.6, top + 18.4, -0.4, 0.4)


@res("stepped-tower", "Stepped tower", "A 36-storey tower that steps back in three stages, with a roof garden on each setback and a slim crown, the shape of recent towers in Sydney and Auckland.",
     36, households="auto", available="2012", eff=0.5)
def stepped_tower(m):
    st = 3.3
    tower_podium(m, 34.0, 28.0, 8.0)
    y = 8.4
    for w, d, floors in ((34.0, 28.0, 12), (28.0, 24.0, 12), (22.0, 20.0, 12)):
        floors_block(m, w, d, floors, st, y, "oc_blue_glass", glass="oc_teal_glass", slab="concrete_light", band=1.2)
        balconies(m, w, d, floors, st, y + 0.1, depth=1.3, every=2)
        top = y + floors * st
        m.cbox("concrete_dark", 0, 0, w + 0.3, d + 0.3, top, top + 0.5)
        y = top + 0.5
    m.cbox("concrete_light", 0, 0, 14.0, 12.0, y, y + 6.0)
    m.box("steel", -0.15, 0.15, y + 6.0, y + 22.0, -0.15, 0.15)
    m.box("beacon_red", -0.4, 0.4, y + 21.6, y + 22.4, -0.4, 0.4)


# ---- Commercial ----

@reg("milk-bar", "Milk bar", "A corner shop with a street awning, a hand-painted sign board and a flat above, the milk bars and dairies of Australian and New Zealand suburbs.",
     "commercial", storeys=1, jobs=3, visitors=30, zones=["commercial"], available="1920")
def milk_bar(m):
    hw, hd = 5.0, 6.0
    m.cbox("oc_weatherboard_green", 0, 0, 2 * hw, 2 * hd, 0.0, 3.6)
    m.gable_roof("oc_iron_grey", -hw - 0.2, hw + 0.2, -hd - 0.2, hd + 0.2, 3.6, 1.0, along="x")
    m.box("trim_white", -hw, hw, 3.2, 4.2, hd, hd + 0.1)  # the sign board
    m.box("awning_red", -hw - 0.1, hw + 0.1, 2.8, 3.1, hd, hd + 2.0)  # the awning
    for x in (-hw + 0.3, hw - 0.3):
        m.box("steel", x - 0.05, x + 0.05, 0.0, 2.8, hd + 1.9, hd + 2.0)
    m.facade_box("glass", "front", hw, hd, -4.0, 1.0, 0.7, 2.4, 0.06)
    door_at(m, "front", hw, hd, 3.0, 1.0, 2.2)
    m.box("paint_orange", -3.5, -1.0, 3.3, 4.0, hd + 0.1, hd + 0.14)


@reg("awning-shops", "Shops under a verandah", "A row of five shops with a continuous street verandah on posts and a parapet above, the high street of Australian country and suburban towns.",
     "commercial", storeys=2, jobs=18, visitors=140, zones=["commercial"], available="1900")
def awning_shops(m):
    w, d = 25.0, 14.0
    hw, hd = w / 2, d / 2
    cols = ["oc_brick_cream", "render_cream", "oc_weatherboard_blue", "render_pink", "oc_brick_orange"]
    for i in range(5):
        c = -hw + 2.5 + i * 5.0
        m.cbox(cols[i], c, 0, 5.0, d, 0.0, 7.4)
        m.box("trim_white", c - 2.5, c + 2.5, 7.4, 8.4, hd - 0.4, hd + 0.1)  # parapet
        m.box("glass", c - 2.0, c + 2.0, 0.6, 2.6, hd, hd + 0.06)
        m.box("window", c - 1.0, c + 1.0, 4.4, 6.2, hd, hd + 0.06)
        m.box("poster", c - 1.4, c + 1.4, 3.1, 3.9, hd + 0.02, hd + 0.08)
    m.box("oc_iron_green", -hw - 0.1, hw + 0.1, 3.3, 3.5, hd, hd + 2.6)
    for i in range(6):
        m.box("steel", -hw + i * 5.0 - 0.06, -hw + i * 5.0 + 0.06, 0.0, 3.3, hd + 2.5, hd + 2.62)


@reg("corner-pub", "Corner pub", "A two-storey corner hotel in cream brick with iron-lace verandahs on both floors, a hipped iron roof and a painted sign, the local of every Australian town.",
     "commercial", storeys=2, jobs=14, visitors=160, zones=["commercial"], available="1880", countries=["AU", "NZ"])
def corner_pub(m):
    hw, hd = 8.0, 7.0
    m.cbox("oc_brick_cream", 0, 0, 2 * hw, 2 * hd, 0.0, 8.0)
    m.box("trim_white", -hw - 0.1, hw + 0.1, 3.8, 4.0, -hd - 0.1, hd + 0.1)
    m.gable_roof("oc_iron_green", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 8.0, 2.6, along="x", hip=2.8)
    for y in (0.0, 4.0):
        verandah(m, -hw - 2.0, hw + 2.0, -hd - 2.0, hd + 2.0, y, 3.4, roof="oc_iron_green", sides=("front", "right", "left"), step=1.8)
    wins(m, hw, hd, [1.0, 4.9], w=1.2, h=1.8, sp=3.0, frame="trim_white", sides=("front", "right", "left", "back"))
    door_at(m, "front", hw, hd, 0.0, 1.8, 2.5)
    chimney(m, -4.0, 0.0, 8.0, 11.0, "oc_brick_orange")


@reg("roadhouse", "Roadhouse", "An outback roadhouse: a long low diner and shop under an iron roof, a fuel canopy with pumps, a tall price sign and parking for road trains.",
     "commercial", storeys=2, jobs=14, visitors=120, zones=["commercial"], available="1960", countries=["AU"])
def roadhouse(m):
    m.box("oc_ochre", -10.0, 2.0, 0.0, 3.6, -9.0, -2.0)  # the building
    m.gable_roof("oc_iron_red", -10.6, 2.6, -9.6, -1.4, 3.6, 1.4, along="x")
    m.box("glass", -9.0, -1.0, 0.6, 2.6, -2.0, -1.94)
    verandah(m, -10.0, 2.0, -2.0, 0.0, 0.0, 3.0, roof="oc_iron_red", sides=("front",), step=2.0, post="steel", rail=False)
    m.box("oc_iron_grey", -3.0, 11.0, 5.0, 5.4, 2.0, 9.0)  # the fuel canopy
    for x in (-2.0, 10.0):
        for z in (3.0, 8.0):
            m.box("steel", x - 0.15, x + 0.15, 0.0, 5.0, z - 0.15, z + 0.15)
    for x in (1.0, 6.0):
        m.box("red_paint", x - 0.4, x + 0.4, 0.0, 1.4, 5.0, 6.0)  # pumps
    m.box("steel", 10.7, 11.0, 0.0, 9.0, -8.0, -7.7)  # the tall sign
    m.box("yellow_paint", 9.8, 11.9, 9.0, 11.0, -8.15, -7.55)


@reg("suburban-shopping-centre", "Suburban shopping centre", "A supermarket and arcade of shops under one flat roof with a tall sign pylon, rooftop parking and a glazed entrance, as at the heart of every suburb.",
     "commercial", storeys=2, jobs=140, visitors=900, zones=["commercial"], available="1975", basement_levels=1)
def shopping_centre(m):
    w, d = 36.0, 30.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 8.0)
    m.box("oc_teal_glass", -hw + 4, -hw + 14, 0.5, 5.0, hd - 0.02, hd + 0.06)  # the entrance
    m.box("concrete_dark", -hw + 3.5, -hw + 14.5, 5.0, 5.5, hd, hd + 3.0)  # entrance canopy
    m.box("window", -hw + 17, hw - 2, 0.8, 3.2, hd - 0.02, hd + 0.05)
    m.box("oc_ochre", -hw, hw, 5.4, 7.6, hd - 0.02, hd + 0.1)  # sign band
    m.box("concrete_dark", -hw, hw, 8.0, 9.0, -hd, -hd + 0.4)  # rooftop-parking wall
    m.box("concrete_dark", -hw, hw, 8.0, 9.0, hd - 0.4, hd)
    m.box("steel", hw - 3.0, hw - 2.7, 0.0, 14.0, hd + 2.0, hd + 2.3)
    m.box("blue_paint", hw - 5.0, hw - 0.5, 9.5, 14.0, hd + 1.95, hd + 2.35)
    for x in (-hw + 6, -hw + 18, -hw + 28):
        m.box("paint_grey", x - 2, x + 2, 8.0, 8.1, -hd + 3, hd - 3)


@reg("bulky-goods-warehouse", "Big-shed store", "A single-storey home-improvement and furniture warehouse with a low-pitched roof, a big sign band and a car park in front, the 'big shed' of Australian retail parks.",
     "commercial", storeys=2, jobs=60, visitors=500, zones=["commercial"], available="1990", basement_levels=0)
def big_shed(m):
    w, d = 38.0, 34.0
    hw, hd = w / 2, d / 2
    m.cbox("oc_sandstone", 0, 0, w, d, 0.0, 8.4)
    m.gable_roof("oc_iron_grey", -hw, hw, -hd, hd, 8.4, 1.2, along="x")
    m.box("oc_iron_green", -hw, hw, 5.4, 8.0, hd, hd + 0.2)
    m.box("window", -hw + 4, -hw + 14, 0.6, 3.8, hd, hd + 0.06)
    m.box("paint_grey", 4, 14, 0.0, 4.6, hd, hd + 0.06)
    m.box("yellow_paint", -hw + 3, hw - 3, 6.0, 7.6, hd + 0.2, hd + 0.26)


# ---- Offices and towers ----

@reg("office-block-1960s", "1960s office block", "A six-storey concrete-frame office block with vertical sun-shading fins and a plant room, the first modern offices of every city.",
     "office", storeys=6, jobs="auto", visitors=60, zones=["commercial"], available="1962", eff=0.8)
def office_1960s(m):
    w, d, st = 36.0, 16.0, 3.4
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 6 * st)
    for f in range(6):
        y = f * st
        m.box("window", -hw + 0.5, hw - 0.5, y + 0.9, y + 2.5, hd, hd + 0.05)
        m.box("window", -hw + 0.5, hw - 0.5, y + 0.9, y + 2.5, -hd - 0.05, -hd)
    for i in range(19):
        x = -hw + 1.0 + i * 2.0
        m.box("concrete_dark", x - 0.15, x + 0.15, 0.0, 6 * st, hd, hd + 0.6)
    m.box("concrete_dark", -6, 6, 6 * st, 6 * st + 2.8, -4, 4)


@reg("business-park-offices", "Business park offices", "Three storeys of offices round a glazed atrium with a flat roof, ground-floor parking and a landscaped forecourt, as in the business parks of the outer suburbs.",
     "office", storeys=3, jobs="auto", visitors=50, zones=["commercial"], available="1985", eff=0.8)
def business_park(m):
    w, d = 36.0, 22.0
    hw, hd = w / 2, d / 2
    m.cbox("oc_sandstone", 0, 0, w, d, 0.0, 10.8)
    for f in range(3):
        y = f * 3.6
        m.box("oc_teal_glass", -hw + 1, hw - 1, y + 0.7, y + 2.9, hd, hd + 0.05)
        m.box("concrete_light", -hw, hw, y + 3.0, y + 3.6, hd, hd + 0.5)
    m.box("oc_teal_glass", -4, 4, 0.0, 12.0, hd - 0.2, hd + 1.2)  # atrium
    m.box("concrete_dark", -hw - 0.2, hw + 0.2, 10.8, 11.2, -hd - 0.2, hd + 0.2)


@reg("waterfront-office-tower", "Waterfront office tower", "A ten-storey glass office tower with a podium café and a canopy over its entrance, built where the old wharves stood.",
     "office", storeys=10, jobs="auto", visitors=120, zones=["commercial"], available="2005", eff=0.8)
def waterfront_office(m):
    w, d, st = 28.0, 26.0, 3.8
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 10 * st)
    floors_block(m, w, d, 10, st, 0.0, "oc_blue_glass", glass="oc_teal_glass", slab="concrete_light", band=2.4)
    m.box("concrete_dark", -5, 5, 0.0, 4.0, d / 2, d / 2 + 4.0)  # entrance canopy
    m.box("concrete_dark", -w / 2 - 0.1, w / 2 + 0.1, 10 * st, 10 * st + 0.5, -d / 2 - 0.1, d / 2 + 0.1)
    roof_plant(m, w, d, 10 * st + 0.5)


@reg("glass-office-tower", "Glass office tower", "A 36-storey glass office tower with a chamfered crown and a plaza, for the business district's skyline.",
     "office", storeys=36, jobs="auto", visitors=400, zones=["commercial"], available="2008", eff=0.8, basement_levels=4)
def glass_office(m):
    w, d, floors, st = 38.0, 38.0, 36, 3.9
    tower_podium(m, w, d, 8.0)
    floors_block(m, w, d, floors, st, 8.4, "oc_blue_glass", glass="oc_blue_glass", slab="steel", band=2.6)
    top = 8.4 + floors * st
    m.cbox("concrete_dark", 0, 0, w, d, top, top + 0.8)
    m.cbox("steel", 0, 0, w - 10.0, d - 10.0, top + 0.8, top + 6.0)
    m.cbox("light_warm", 0, 0, w - 9.0, d - 9.0, top + 6.0, top + 7.0)
    m.box("steel", -0.3, 0.3, top + 7.0, top + 25.0, -0.3, 0.3)
    m.box("beacon_red", -0.5, 0.5, top + 24.5, top + 25.5, -0.5, 0.5)


# ---- Mixed use ----

@reg("shop-top-terrace", "Shop-top terrace", "A two-storey Victorian shop with a parapet, a street awning on posts and a flat above, in a row of main-street shops.",
     "residential", storeys=2, households=1, jobs=4, visitors=40, zones=["mixed"], available="1885")
def shop_top(m):
    hw, hd = 5.0, 8.0
    m.cbox("brick_red", 0, 0, 2 * hw, 2 * hd, 0.0, 7.2)
    m.box("oc_lace", -hw - 0.05, hw + 0.05, 7.2, 8.4, hd - 0.6, hd + 0.15)
    m.box("trim_white", -hw - 0.1, hw + 0.1, 8.4, 8.6, hd - 0.7, hd + 0.25)
    m.gable_roof("oc_iron_grey", -hw, hw, -hd, hd - 0.6, 7.2, 1.4, along="x")
    m.box("awning_green", -hw - 0.05, hw + 0.05, 3.2, 3.5, hd, hd + 2.2)
    for x in (-hw + 0.2, hw - 0.2):
        m.box("steel", x - 0.05, x + 0.05, 0.0, 3.2, hd + 2.1, hd + 2.2)
    m.facade_box("glass", "front", hw, hd, -4.0, 0.5, 0.6, 2.7, 0.06)
    door_at(m, "front", hw, hd, 3.0, 1.0, 2.3)
    for c in (-2.5, 2.5):
        m.facade_box("window", "front", hw, hd, c - 0.7, c + 0.7, 4.2, 6.2, 0.06)
    chimney(m, 0.0, -2.0, 7.2, 9.4)


@reg("deco-main-street-block", "Art Deco main-street block", "A three-storey block of shops under flats in pastel render with zig-zag parapets and a recessed corner, the rebuilt main streets of Napier and Hastings.",
     "residential", storeys=3, households=2, jobs=12, visitors=60, zones=["mixed"], available="1932", countries=["NZ"])
def deco_main_street(m):
    w, d = 20.0, 15.0
    hw, hd = w / 2, d / 2
    m.cbox("render_pink", 0, 0, w, d, 0.0, 10.4)
    for i in range(7):  # zig-zag parapet
        x = -hw + 1.4 + i * 2.8
        m.box("trim_white", x - 0.9, x + 0.9, 10.4, 11.4, hd - 0.4, hd + 0.05)
        m.box("trim_white", x - 0.4, x + 0.4, 11.4, 12.2, hd - 0.4, hd + 0.05)
    m.box("render_cream", -hw, hw, 3.3, 3.6, hd, hd + 1.6)  # shop verandah
    m.box("glass", -hw + 1, hw - 1, 0.6, 2.9, hd, hd + 0.05)
    for f in (1, 2):
        for i in range(4):
            c = -hw + 2.4 + i * 5.0
            m.facade_box("window", "front", hw, hd, c, c + 2.0, 3.6 + (f - 1) * 3.4 + 0.6, 3.6 + (f - 1) * 3.4 + 2.5, 0.06)
            m.box("trim_white", c - 0.15, c + 2.15, 3.6 + (f - 1) * 3.4 + 2.5, 3.6 + (f - 1) * 3.4 + 2.65, hd, hd + 0.2)
    for x in (-hw + 0.2, hw - 0.2):
        m.box("steel", x - 0.05, x + 0.05, 0.0, 3.3, hd + 1.5, hd + 1.6)


@reg("podium-mixed-block", "Podium mixed block", "Eight storeys of flats over a row of shops and cafés with an upper terrace, the infill blocks of inner-city main streets.",
     "residential", storeys=8, households="auto", jobs=14, visitors=100, zones=["mixed"], available="2005", eff=0.5)
def podium_mixed(m):
    w, d = 14.0, 14.0
    hw, hd = w / 2, d / 2
    m.cbox("oc_brick_orange", 0, 0, w, d, 0.0, 28.0)
    m.box("glass", -hw + 0.5, hw - 0.5, 0.5, 3.7, hd, hd + 0.05)
    m.box("concrete_dark", -hw, hw, 4.0, 4.4, hd, hd + 0.9)  # canopy
    for f in range(7):
        y = 4.4 + f * 3.3
        m.box("concrete_light", -hw + 1.0, hw - 1.0, y + 0.2, y + 0.4, hd, hd + 1.4)
        m.box("glass", -hw + 1.0, hw - 1.0, y + 0.4, y + 1.3, hd + 1.34, hd + 1.4)
        for i in range(4):
            c = -hw + 2.4 + i * 3.8
            m.box("window", c - 0.9, c + 0.9, y + 0.5, y + 2.6, hd - 0.02, hd + 0.04)
    m.box("concrete_dark", -hw, hw, 28.0, 28.5, -hd, hd)


@reg("pacific-market-block", "Pacific shophouse block", "A two-storey block of concrete shops with a deep verandah and a corrugated-iron roof, flats above, as in the town centres of Suva, Apia and Port Moresby.",
     "residential", storeys=2, households=2, jobs=10, visitors=70, zones=["mixed"], available="1960", countries=["FJ", "PG", "WS", "TO", "SB", "VU"])
def pacific_shophouse(m):
    w, d = 18.0, 14.0
    hw, hd = w / 2, d / 2
    m.cbox("render_sage", 0, 0, w, d, 0.0, 7.0)
    m.gable_roof("oc_iron_red", -hw - 0.3, hw + 0.3, -hd - 0.3, hd + 0.3, 7.0, 2.0, along="x", hip=1.0)
    verandah(m, -hw, hw, hd, hd + 2.6, 0.0, 3.4, roof="oc_iron_red", sides=("front",), step=3.0, post="concrete_light", rail=False)
    for i in range(4):
        c = -hw + 2.2 + i * 4.6
        m.box("steel", c - 1.4, c + 1.4, 0.0, 2.6, hd - 0.02, hd + 0.04)  # roller shutters
        m.box("window", c - 0.8, c + 0.8, 4.0, 5.8, hd - 0.02, hd + 0.04)
    m.box("yellow_paint", -hw, hw, 3.5, 3.9, hd + 2.5, hd + 2.62)  # sign boards on the verandah


# ---- Industry ----

@reg("tilt-slab-unit", "Tilt-slab industrial unit", "A tilt-up concrete factory unit with a low-pitched iron roof, roller doors, an office corner and a truck apron, as on every industrial estate.",
     "industrial", storeys=1, jobs="auto", zones=["industrial"], available="1975", eff=0.9, basement_levels=0)
def tilt_slab(m):
    w, d = 36.0, 28.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 8.0)
    m.gable_roof("oc_iron_grey", -hw - 0.2, hw + 0.2, -hd - 0.2, hd + 0.2, 8.0, 1.2, along="x")
    for i in range(4):
        m.box("paint_grey", -hw + 3 + i * 6.5, -hw + 7 + i * 6.5, 0.0, 4.2, hd, hd + 0.08)  # roller doors
    m.box("oc_teal_glass", hw - 9, hw - 1, 0.5, 3.6, hd, hd + 0.08)  # the office corner
    m.box("concrete_dark", hw - 9.5, hw - 0.5, 3.8, 4.3, hd, hd + 1.5)
    for k in range(6):
        m.box("concrete_dark", -hw + 2 + k * 6.0, -hw + 2.4 + k * 6.0, 0.0, 8.0, hd, hd + 0.18)  # the panel joints


@reg("distribution-centre", "Distribution centre", "A long logistics shed with a row of dock doors, a canopy over the loading bay, a trailer yard and an office block at one end.",
     "industrial", storeys=1, jobs="auto", zones=["industrial"], available="1995", eff=0.9, basement_levels=0)
def distribution_centre(m):
    w, d = 90.0, 56.0
    hw, hd = w / 2, d / 2
    m.cbox("concrete_light", 0, 0, w, d, 0.0, 13.0)
    m.gable_roof("oc_iron_grey", -hw, hw, -hd, hd, 13.0, 1.4, along="x")
    m.box("concrete_dark", -hw + 8, hw - 2, 5.0, 5.4, hd, hd + 4.0)  # canopy over the bays
    for i in range(18):
        m.box("paint_grey", -hw + 10 + i * 4.2, -hw + 12.4 + i * 4.2, 1.2, 4.2, hd, hd + 0.08)
    m.box("oc_teal_glass", -hw + 1, -hw + 8, 0.5, 6.5, hd, hd + 0.08)
    m.box("concrete_dark", -hw, -hw + 8.4, 7.0, 7.3, hd, hd + 1.2)


@reg("sugar-mill", "Sugar mill", "A cane sugar mill with a tall boiler chimney, steam stacks, a cane yard and raised cane bins, the landmark of the Queensland coast towns.",
     "industrial", storeys=2, jobs="auto", zones=["industrial"], available="1880", eff=0.8, basement_levels=0, countries=["AU", "FJ"])
def sugar_mill(m):
    m.box("concrete_light", -30.0, 10.0, 0.0, 16.0, -22.0, 12.0)  # the mill hall
    m.gable_roof("oc_iron_green", -30.4, 10.4, -22.4, 12.4, 16.0, 3.0, along="x")
    m.box("oc_iron_green", -34.0, -30.0, 0.0, 22.0, -10.0, 4.0)  # the boiler house
    m.frustum("brick_red", 14.0, -12.0, 2.0, 1.1, 0.0, 42.0, seg=10)  # the chimney
    m.frustum("concrete_dark", 14.0, -12.0, 1.3, 1.3, 42.0, 42.6, seg=10)
    for i, x in enumerate((-20.0, -14.0, -8.0)):
        m.frustum("steel", x, -26.0, 1.2, 1.0, 0.0, 12.0, seg=8)  # the clarifiers
    m.box("oc_iron_grey", 10.0, 32.0, 6.0, 6.5, -6.0, 6.0)  # the cane carrier
    for i in range(5):
        m.box("oc_ochre", 14.0 + i * 3.4, 16.0 + i * 3.4, 0.8, 3.0, 14.0, 20.0)  # cane bins


@reg("sawmill", "Sawmill", "A pine sawmill with a long open shed, a log yard of stacked logs, a debarker and kilns, as beside New Zealand's and Australia's plantations.",
     "industrial", storeys=1, jobs="auto", zones=["industrial"], available="1950", eff=0.7, basement_levels=0)
def sawmill(m):
    m.box("oc_iron_grey", -30.0, 6.0, 7.0, 7.4, -14.0, 6.0)
    for x in (-30.0, -18.0, -6.0, 6.0):
        for z in (-14.0, 6.0):
            m.box("steel", x - 0.15, x + 0.15, 0.0, 7.0, z - 0.15, z + 0.15)
    m.box("timber", -26.0, 2.0, 0.0, 2.0, -10.0, 2.0)  # sawing floor and benches
    m.box("oc_iron_green", 8.0, 20.0, 0.0, 8.0, -14.0, -2.0)  # the kilns
    m.gable_roof("oc_iron_green", 7.8, 20.2, -14.2, -1.8, 8.0, 1.5, along="x")
    m.box("timber", -30.0, -8.0, 0.0, 2.8, 10.0, 22.0)
    m.box("timber_dark", -29.0, -9.0, 2.8, 3.2, 11.0, 21.0)
    m.box("steel", 8.0, 10.0, 0.0, 3.0, 4.0, 10.0)  # the debarker


# ---- Services ----

@reg("primary-school-oc", "Primary school, Oceania", "Single-storey classroom blocks under iron roofs joined by covered walkways, a hall, demountable classrooms and a playground, as in Australian and New Zealand primary schools.",
     "service", storeys=1, jobs=30, visitors=300, available="1950", basement_levels=0)
def primary_school(m):
    m.box("oc_brick_cream", -22.0, 2.0, 0.0, 3.6, -4.0, 4.0)
    m.gable_roof("oc_iron_green", -22.4, 2.4, -4.4, 4.4, 3.6, 1.6, along="x")
    for i in range(6):
        m.box("window", -20.0 + i * 3.8, -18.4 + i * 3.8, 1.0, 2.6, 4.0, 4.06)
    m.box("oc_weatherboard_blue", 8.0, 22.0, 0.0, 4.5, -4.0, 4.0)  # the hall
    m.gable_roof("oc_iron_green", 7.6, 22.4, -4.4, 4.4, 4.5, 2.6, along="z")
    verandah(m, 2.4, 8.0, 0.0, 3.0, 0.0, 2.8, roof="oc_iron_green", sides=("front", "back"), step=2.8, post="steel", rail=False)  # the covered walkway
    for z in (-12.0, -8.5):  # demountables
        m.box("oc_weatherboard", -10.0, -2.0, 0.6, 3.0, z - 1.5, z + 1.5)
        m.box("oc_iron_grey", -10.2, -1.8, 3.0, 3.2, z - 1.7, z + 1.7)
    m.box("asphalt", 6.0, 22.0, 0.0, 0.05, -14.0, -6.0)
    m.box("steel", -4.1, -3.9, 0.0, 8.0, 10.0, 10.2)  # a flagpole


@reg("secondary-school-oc", "Secondary school, Oceania", "A campus of two-storey classroom blocks round a quadrangle, a gymnasium and a library, with verandah walkways between them.",
     "service", storeys=2, jobs=90, visitors=900, available="1955", basement_levels=0)
def secondary_school(m):
    m.box("oc_brick_orange", -24.0, 14.0, 0.0, 7.4, 4.0, 12.0)
    m.gable_roof("oc_iron_grey", -24.4, 14.4, 3.6, 12.4, 7.4, 1.4, along="x")
    for f in (0, 1):
        for i in range(10):
            m.box("window", -22.0 + i * 3.6, -20.4 + i * 3.6, 1.0 + f * 3.6, 2.6 + f * 3.6, 12.0, 12.06)
    m.box("oc_brick_orange", -24.0, -16.0, 0.0, 7.4, -12.0, 4.0)
    m.gable_roof("oc_iron_grey", -24.4, -15.6, -12.4, 4.4, 7.4, 1.4, along="z")
    m.box("concrete_light", 18.0, 36.0, 0.0, 9.0, -12.0, 8.0)  # the gymnasium
    m.gable_roof("oc_iron_green", 17.6, 36.4, -12.4, 8.4, 9.0, 2.8, along="x")
    m.box("oc_teal_glass", 0.0, 12.0, 0.0, 4.0, -12.0, -4.0)  # the library
    m.box("concrete_dark", -0.2, 12.2, 4.0, 4.4, -12.2, -3.8)
    verandah(m, -16.0, 18.0, -4.0, 4.0, 0.0, 3.0, roof="oc_iron_green", sides=("front", "back"), step=3.4, post="steel", rail=False)


@reg("community-clinic", "Community health clinic", "A single-storey health clinic under a hipped iron roof with a wide entrance verandah, an ambulance bay and a green cross on its sign.",
     "service", storeys=1, jobs=25, visitors=120, available="1950", basement_levels=1)
def clinic(m):
    hw, hd = 12.0, 7.0
    m.cbox("render_cream", 0, 0, 2 * hw, 2 * hd, 0.0, 3.8)
    m.gable_roof("oc_iron_green", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 3.8, 2.0, along="x", hip=3.0)
    verandah(m, -4.0, 4.0, hd, hd + 3.0, 0.0, 3.0, roof="oc_iron_green", sides=("front",), step=2.0, post="trim_white")
    wins(m, hw, hd, [1.0], w=1.4, h=1.6, sp=3.6, sides=("front", "back"), frame="trim_white")
    door_at(m, "front", hw, hd, 0.0, 2.0, 2.4, "glass")
    m.box("sign_green", 6.5, 9.5, 3.0, 3.3, hd + 0.02, hd + 0.08)  # the green cross
    m.box("sign_green", 7.85, 8.15, 2.65, 3.65, hd + 0.02, hd + 0.08)
    m.box("concrete_dark", -hw + 0.5, -hw + 6.5, 0.0, 3.6, -hd - 3.0, -hd)  # ambulance bay
    m.box("concrete_dark", -hw, -hw + 7.0, 3.6, 3.9, -hd - 3.4, -hd)


@reg("base-hospital", "Base hospital", "A five-storey regional hospital in cream brick and glass: a central block, two ward wings, an emergency entrance with a canopy and a helipad on the roof.",
     "service", storeys=5, jobs=600, visitors=1200, available="1960", basement_levels=1)
def hospital(m):
    m.box("oc_brick_cream", -22.0, 22.0, 0.0, 17.0, -8.0, 8.0)
    m.box("oc_brick_cream", -22.0, -12.0, 0.0, 14.0, 8.0, 30.0)
    m.box("oc_brick_cream", 12.0, 22.0, 0.0, 14.0, 8.0, 30.0)
    for f in range(5):
        y = f * 3.4
        m.box("window", -20.0, 20.0, y + 1.0, y + 2.4, 8.0, 8.06)
        m.box("window", -20.0, 20.0, y + 1.0, y + 2.4, -8.06, -8.0)
        for x0, x1 in ((-22.0, -12.0), (12.0, 22.0)):
            m.box("window", x0 + 1, x1 - 1, y + 1.0, y + 2.4, 30.0, 30.06)
        m.box("concrete_light", -22.1, 22.1, y + 3.0, y + 3.4, -8.1, 8.1)
    m.box("concrete_dark", -22.2, 22.2, 17.0, 17.4, -8.2, 8.2)
    m.box("concrete_dark", -6.0, 6.0, 4.0, 4.4, 8.0, 14.0)  # emergency canopy
    for x in (-5.6, 5.6):
        m.box("steel", x - 0.1, x + 0.1, 0.0, 4.0, 13.6, 13.9)
    m.frustum("concrete_dark", 0.0, 0.0, 7.0, 7.0, 17.4, 17.6, seg=16)  # the helipad
    m.box("sign_yellow", -2.5, 2.5, 17.6, 17.65, -0.5, 0.5)
    m.box("sign_yellow", -0.5, 0.5, 17.6, 17.65, -2.5, 2.5)


@reg("police-station-oc", "Police station, Oceania", "A single-storey police station in brick under an iron roof, with a blue lamp, a radio mast and a yard of patrol cars.",
     "service", storeys=2, jobs=40, visitors=40, available="1950", basement_levels=1)
def police_station(m):
    hw, hd = 11.0, 7.0
    m.cbox("oc_brick_orange", 0, 0, 2 * hw, 2 * hd, 0.0, 3.6)
    m.gable_roof("oc_iron_grey", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 3.6, 1.8, along="x", hip=2.5)
    verandah(m, -hw, hw, hd, hd + 2.2, 0.0, 2.9, roof="oc_iron_grey", sides=("front",), step=2.8, post="steel", rail=False)
    wins(m, hw, hd, [1.0], w=1.4, h=1.5, sp=3.6, frame="trim_white", sides=("front", "back"))
    door_at(m, "front", hw, hd, 0.0, 1.4, 2.3, "glass")
    m.box("blue_paint", -0.4, 0.4, 3.0, 3.6, hd + 1.9, hd + 2.1)  # the blue lamp
    m.box("steel", hw - 2.0, hw - 1.8, 3.6, 16.0, -hd + 1.0, -hd + 1.2)
    m.box("paint_white", -hw + 1, -hw + 5, 0.0, 1.5, -hd - 5.0, -hd - 2.0)  # patrol car


@reg("fire-station-oc", "Fire station, Oceania", "A fire station with two roller-door bays, a hose-drying tower and a brick front, with a crew room above.",
     "service", storeys=2, jobs=30, visitors=20, available="1955", basement_levels=0)
def fire_station(m):
    hw, hd = 11.0, 9.0
    m.cbox("brick_red", 0, 0, 2 * hw, 2 * hd, 0.0, 7.0)
    m.gable_roof("oc_iron_red", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 7.0, 1.6, along="x")
    for x in (-4.5, 4.5):
        m.box("red_paint", x - 2.1, x + 2.1, 0.0, 4.2, hd, hd + 0.1)
        m.box("paint_white", x - 2.1, x + 2.1, 3.2, 3.3, hd + 0.1, hd + 0.14)
    m.box("window", -hw + 1, hw - 1, 4.8, 6.2, hd, hd + 0.06)
    m.box("brick_red", hw - 3.5, hw + 1.0, 0.0, 16.0, -hd, -hd + 4.5)  # the hose tower
    m.box("oc_iron_red", hw - 3.7, hw + 1.2, 16.0, 16.4, -hd - 0.2, -hd + 4.7)
    m.box("red_paint", -2.0, 2.0, 7.4, 8.2, hd - 0.2, hd - 0.1)


@reg("federation-church", "Federation stone church", "A stone church with a gabled nave, buttresses, pointed windows and a square tower with a spire, under a corrugated-iron roof, as in country towns across the region.",
     "service", storeys=3, jobs=3, visitors=250, available="1890", basement_levels=0)
def stone_church(m):
    m.box("oc_sandstone", -5.0, 5.0, 0.0, 7.0, -11.0, 9.0)
    m.gable_roof("oc_iron_green", -5.4, 5.4, -11.4, 9.4, 7.0, 4.0, along="z")
    m.box("oc_sandstone", -3.0, 3.0, 0.0, 15.0, 9.0, 14.5)  # the tower
    m.pyramid_roof("oc_iron_green", -3.4, 3.4, 8.6, 14.9, 15.0, 5.5)
    for z in (-8.0, -3.0, 2.0, 6.0):
        for sx in (-1, 1):
            m.box("oc_sandstone", sx * 5.0, sx * 5.0 + sx * 0.5, 0.0, 5.2, z - 0.3, z + 0.3)  # buttresses
            m.box("window", sx * 5.0 + (0.0 if sx > 0 else -0.06), sx * 5.0 + (0.06 if sx > 0 else 0.0), 1.8, 5.2, z + 1.0, z + 2.2)
    m.box("window", -0.8, 0.8, 1.0, 3.6, 14.5, 14.56)
    m.box("door", -0.9, 0.9, 0.0, 2.6, 14.5, 14.56)
    m.box("steel", -0.1, 0.1, 20.5, 22.5, 11.4, 11.6)  # the cross
    m.box("steel", -0.6, 0.6, 21.4, 21.6, 11.4, 11.6)


@reg("pacific-church", "Pacific church", "A white two-towered church with a tiled roof and blue-framed windows, the building that anchors a Pacific village and fills on Sundays.",
     "service", storeys=3, jobs=3, visitors=400, available="1900", basement_levels=0, countries=["WS", "TO", "FJ", "PG", "SB", "VU", "CK"])
def pacific_church(m):
    m.box("whitewash", -6.0, 6.0, 0.0, 8.0, -11.0, 9.0)
    m.gable_roof("oc_iron_red", -6.4, 6.4, -11.4, 9.4, 8.0, 3.4, along="z")
    for sx in (-1, 1):
        m.box("whitewash", sx * 4.4 - 1.6, sx * 4.4 + 1.6, 0.0, 14.0, 9.0, 12.6)
        m.pyramid_roof("oc_iron_red", sx * 4.4 - 1.9, sx * 4.4 + 1.9, 8.7, 12.9, 14.0, 4.0)
        m.box("steel", sx * 4.4 - 0.05, sx * 4.4 + 0.05, 18.0, 19.4, 10.75, 10.85)
        m.box("shutter_blue", sx * 4.4 - 0.8, sx * 4.4 + 0.8, 8.0, 11.0, 12.6, 12.66)
    for z in (-8.0, -3.0, 2.0, 6.0):
        for sx in (-1, 1):
            m.box("shutter_blue", sx * 6.0 + (-0.06 if sx < 0 else 0.0), sx * 6.0 + (0.0 if sx < 0 else 0.06), 2.0, 5.6, z - 0.7, z + 0.7)
    m.box("shutter_blue", -1.0, 1.0, 0.0, 3.2, 9.0, 9.06)
    m.box("window", -1.4, 1.4, 4.4, 7.4, 9.0, 9.06)


@reg("produce-market", "Produce market", "A big open-sided market hall of a gabled iron roof on posts over rows of stalls and tables, where villagers and farmers sell fruit, root crops and fish.",
     "service", storeys=1, jobs=20, visitors=700, available="1900", basement_levels=0)
def produce_market(m):
    hw, hd = 22.0, 12.0
    for x in range(-20, 21, 8):
        for z in (-hd, 0.0, hd):
            m.box("steel", x - 0.15, x + 0.15, 0.0, 5.0, z - 0.15, z + 0.15)
    m.gable_roof("oc_iron_green", -hw - 1, hw + 1, -hd - 1.5, hd + 1.5, 5.0, 3.0, along="x")
    for i, x in enumerate(range(-18, 19, 6)):
        for z in (-7.0, 7.0):
            m.box("timber", x - 1.2, x + 1.2, 0.0, 0.9, z - 0.7, z + 0.7)  # stalls
            m.box(("awning_red", "awning_green", "awning_blue")[(i + (z > 0)) % 3], x - 1.4, x + 1.4, 2.2, 2.35, z - 1.0, z + 1.0)
    m.box("concrete_light", -hw, hw, 0.0, 0.12, -hd, hd)


@reg("victorian-town-hall", "Victorian town hall", "A two-storey sandstone town hall with a colonnaded front, a central clock tower with a pyramid roof and a pediment, the civic centre of an old town.",
     "service", storeys=5, jobs=60, visitors=300, available="1880", basement_levels=1)
def town_hall(m):
    hw, hd = 16.0, 10.0
    m.cbox("oc_sandstone", 0, 0, 2 * hw, 2 * hd, 0.0, 10.0)
    m.box("trim_white", -hw - 0.2, hw + 0.2, 5.0, 5.3, -hd - 0.2, hd + 0.4)
    m.gable_roof("oc_iron_green", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 10.0, 3.0, along="x", hip=3.0)
    for i in range(8):  # the colonnade
        x = -10.5 + i * 3.0
        m.box("trim_white", x - 0.25, x + 0.25, 0.0, 9.2, hd + 0.4, hd + 1.4)
    m.box("trim_white", -11.0, 11.0, 9.2, 9.7, hd + 0.3, hd + 1.6)
    m.box("oc_sandstone", -4.0, 4.0, 10.0, 24.0, -3.0, 5.0)  # the clock tower
    m.pyramid_roof("oc_iron_green", -4.4, 4.4, -3.4, 5.4, 24.0, 8.0)
    m.box("trim_white", -1.4, 1.4, 17.0, 20.0, 5.0, 5.08)  # the clock face
    m.box("paint_black", -0.1, 0.1, 18.5, 19.8, 5.08, 5.12)
    m.box("paint_black", -0.1, 1.0, 18.4, 18.6, 5.08, 5.12)
    wins(m, hw, hd, [1.4, 6.2], w=1.4, h=2.4, sp=3.0, frame="trim_white", sides=("back", "left", "right"))
    for i in range(7):
        x = -9.0 + i * 3.0
    door_at(m, "front", hw, hd, 0.0, 2.4, 3.4)


# ---- Farm ----

@reg("woolshed", "Woolshed", "A long timber shearing shed on stumps under a corrugated-iron roof with a ventilator ridge, with sheep yards and a loading ramp beside it.",
     "agricultural", storeys=1, households=0, jobs=4, zones=["agricultural"], available="1870", basement_levels=0, countries=["AU", "NZ"])
def woolshed(m):
    hw, hd = 14.0, 6.0
    for x in range(-12, 13, 4):
        for z in (-hd + 0.5, hd - 0.5):
            m.box("timber_dark", x - 0.15, x + 0.15, 0.0, 1.0, z - 0.15, z + 0.15)
    m.cbox("oc_weatherboard", 0, 0, 2 * hw, 2 * hd, 1.0, 5.0)
    m.gable_roof("oc_iron_grey", -hw - 0.5, hw + 0.5, -hd - 0.5, hd + 0.5, 5.0, 2.4, along="x")
    m.box("oc_iron_grey", -hw * 0.6, hw * 0.6, 7.4, 8.0, -0.6, 0.6)  # the ventilator ridge
    m.box("timber", -2.0, 2.0, 0.0, 1.0, hd, hd + 6.0)  # the ramp
    for x0, x1, z0, z1 in ((-14.0, 14.0, 9.0, 21.0), ):  # sheep yards
        for z in (z0, z1):
            m.box("timber", x0, x1, 0.0, 1.2, z - 0.05, z + 0.05)
        for x in (x0, x1):
            m.box("timber", x - 0.05, x + 0.05, 0.0, 1.2, z0, z1)
        for x in range(-8, 9, 8):
            m.box("timber", x - 0.05, x + 0.05, 0.0, 1.2, z0, z1)
    m.tube("oc_iron_grey", (-10.0, 0.0, -hd - 3.0), (-10.0, 3.0, -hd - 3.0), 1.6, 1.6, seg=10)  # the water tank


@reg("verandah-homestead", "Verandah homestead", "A station homestead with a hipped iron roof and a verandah all round, a detached kitchen, two water tanks on stands and a windmill, as on outback stations.",
     "agricultural", storeys=1, households=1, jobs=3, zones=["agricultural"], available="1880", basement_levels=0, countries=["AU"])
def homestead(m):
    hw, hd = 9.0, 7.0
    m.cbox("oc_weatherboard", 0, 0, 2 * hw, 2 * hd, 0.4, 3.8)
    m.gable_roof("oc_iron_red", -hw - 0.4, hw + 0.4, -hd - 0.4, hd + 0.4, 3.8, 2.4, along="x", hip=3.0)
    verandah(m, -hw - 2.0, hw + 2.0, -hd - 2.0, hd + 2.0, 0.4, 2.8, roof="oc_iron_red", sides=("front", "back", "left", "right"), step=2.4, post="timber_dark", rail=False)
    m.box("oc_weatherboard", 13.0, 18.0, 0.4, 3.2, -2.0, 3.0)  # the kitchen
    m.gable_roof("oc_iron_red", 12.7, 18.3, -2.3, 3.3, 3.2, 1.6, along="x")
    for x in (-14.0, -11.0):
        for sx in (-1, 1):
            m.box("timber_dark", x + sx * 1.0 - 0.1, x + sx * 1.0 + 0.1, 0.0, 2.2, 9.0 - 0.1, 9.2)
        m.tube("oc_iron_grey", (x, 2.2, 9.1), (x, 5.2, 9.1), 1.6, 1.6, seg=10)
    m.box("steel", 15.8, 16.0, 0.0, 7.4, 12.0, 12.2)  # the windmill's tower and wheel
    m.ellipsoid("steel", 15.9, 7.8, 12.1, 1.9, 1.9, 0.15, seg=10, rings=3)
    m.box("steel", 15.0, 16.8, 7.3, 7.5, 12.0, 12.2)
    chimney(m, -3.0, -2.0, 3.6, 6.2, "oc_brick_orange")


# ---- Street furniture, signs and trees ----

def prop(id, name, description, footing, icon=None, depth_m=0.8, type="prop", available="1950", extra="", countries=None,
         props_menu=False):
    return reg(id, name, description, type, basement_levels=0, depth_m=depth_m, footing=footing, icon=icon, centred=True,
               available=available, extra=extra, countries=countries, props_menu=props_menu)


@prop("street-lamp-bracket", "Street light on a bracket arm", "A 9 m steel pole with a bracket arm and an LED luminaire reaching over the carriageway, the standard street light of Australian and New Zealand suburbs.",
      (0.7, 0.7), icon="lamp-floor", depth_m=1.5)
def street_lamp(m):
    m.frustum("steel", 0, 0, 0.16, 0.16, 0.0, 0.5, seg=8)
    m.frustum("paint_grey", 0, 0, 0.12, 0.075, 0.5, 8.8, seg=8)
    m.beam("paint_grey", (0, 8.6, 0), (0, 9.1, 1.5), 0.07)
    m.beam("paint_grey", (0, 8.3, 0), (0, 9.0, 1.3), 0.04)
    m.box("light_warm", -0.18, 0.18, 8.95, 9.1, 1.1, 1.9)
    m.box("paint_grey", -0.2, 0.2, 9.1, 9.2, 1.05, 1.95)


@prop("power-pole-transformer", "Power pole with transformer", "An 11 m hardwood pole with a crossarm of three insulators, wires, a pole-top transformer and a street light bracket, as on every street of the region.",
      (0.6, 0.6), depth_m=1.8, type="utility", available="1900")
def power_pole(m):
    m.frustum("timber_dark", 0, 0, 0.17, 0.12, 0.0, 11.0, seg=7)
    m.box("timber_dark", -1.2, 1.2, 10.0, 10.18, -0.07, 0.07)
    m.box("timber_dark", -1.0, 1.0, 9.2, 9.35, -0.06, 0.06)
    for x in (-1.0, 0.0, 1.0):
        y0 = 10.18 if x == 0.0 else 10.18
        m.frustum("insulator", x, 0, 0.07, 0.04, y0, y0 + 0.28, seg=6)
    m.tube("paint_grey", (0.45, 8.2, 0.0), (0.45, 9.0, 0.0), 0.3, 0.3, seg=8)  # the transformer
    m.box("paint_grey", 0.1, 0.5, 8.2, 8.4, -0.15, 0.15)
    m.box("steel", 0.15, 0.2, 5.0, 8.2, -0.05, 0.05)  # its earth wire
    m.beam("paint_grey", (0, 6.5, 0), (0, 7.1, 1.1), 0.05)


@prop("bus-shelter-oc", "Bus shelter, Oceania", "A shelter with a curved iron roof on steel posts, a bench and a timetable case, with a bus-stop flag beside it.",
      (4.0, 1.8), icon="bus", depth_m=0.6, extra="\n[transport]\nstop_bays = 1\n", available="1960", props_menu=True)
def bus_shelter(m):
    for x in (-1.8, 1.8):
        for z in (-0.7, 0.7):
            m.box("steel", x - 0.05, x + 0.05, 0.0, 2.6 if z < 0 else 2.3, z - 0.05, z + 0.05)
    m.box("oc_iron_green", -2.0, 2.0, 2.4, 2.6, -0.9, 0.9)
    m.box("glass", -1.8, 1.8, 0.4, 2.2, -0.75, -0.7)
    m.box("timber", -1.5, 1.5, 0.45, 0.55, -0.6, -0.1)
    m.box("steel", -1.4, -1.3, 0.0, 0.45, -0.5, -0.2)
    m.box("steel", 1.3, 1.4, 0.0, 0.45, -0.5, -0.2)
    m.box("steel", 2.2, 2.3, 0.0, 3.0, 0.5, 0.6)  # the bus-stop flag
    m.box("sign_blue", 2.0, 2.5, 2.6, 3.0, 0.45, 0.65)


@prop("bin-pair", "Wheelie bins", "A pair of wheelie bins, a general-waste bin with a dark lid and a recycling bin with a yellow lid, put out at the kerb.",
      (1.5, 0.8), icon="trash-2", depth_m=0.3, props_menu=True)
def wheelie_bins(m):
    for x, lid in ((-0.4, "paint_black"), (0.4, "yellow_paint")):
        m.taper("green_paint", 0.6, 0.55, 0.0, 0.95, -0.3, 0.3, -0.35, 0.35, cx=x)
        m.box(lid, x - 0.32, x + 0.32, 0.95, 1.05, -0.38, 0.36)
        for sx in (-1, 1):
            m.wheel("tyre", x + sx * 0.28, 0.12, -0.3, 0.12, 0.05, seg=6)


@prop("vendor-stall", "Vendor stall", "A market and street stall with a striped awning on poles, a trestle table and crates of fruit, for markets and beach fronts across the region.",
      (3.0, 2.0), icon="store", depth_m=0.3, props_menu=True)
def vendor_stall(m):
    for x in (-1.4, 1.4):
        for z in (-0.9, 0.9):
            m.box("timber", x - 0.05, x + 0.05, 0.0, 2.4 if z > 0 else 2.7, z - 0.05, z + 0.05)
    for i in range(6):
        m.box("awning_red" if i % 2 == 0 else "trim_white", -1.5 + i * 0.5, -1.0 + i * 0.5, 2.4, 2.6, -1.0, 1.0)
    m.box("timber", -1.3, 1.3, 0.0, 0.9, -0.5, 0.2)
    for i, c in enumerate(("paint_orange", "red_paint", "leaf_light")):
        m.box(c, -1.1 + i * 0.8, -0.5 + i * 0.8, 0.9, 1.15, -0.4, 0.1)


@prop("hydrant-marker", "Hydrant marker post", "A yellow marker post and a blue pavement reflector beside a ground hydrant, which the region marks instead of raising a hydrant above the pavement.",
      (0.5, 0.5), icon="droplet", depth_m=0.4, available="1950", props_menu=True)
def hydrant_marker(m):
    m.box("yellow_paint", -0.04, 0.04, 0.0, 1.3, -0.04, 0.04)
    m.box("yellow_paint", -0.2, 0.2, 1.0, 1.3, -0.045, 0.0)
    m.box("sign_black", -0.12, 0.12, 1.1, 1.2, 0.04, 0.05)
    m.box("concrete_dark", 0.2, 0.55, 0.0, 0.04, -0.15, 0.15)  # the hydrant cover
    m.box("blue_paint", 0.3, 0.45, 0.04, 0.06, -0.05, 0.05)


@prop("rainwater-tank", "Rainwater tank", "A corrugated steel rainwater tank on a stand, 3 m across, beside the house or the shed, as on most properties in the dry parts of the region.",
      (3.4, 3.4), icon="container", depth_m=0.3, available="1900", props_menu=True)
def rainwater_tank(m):
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("timber_dark", sx * 1.2 - 0.1, sx * 1.2 + 0.1, 0.0, 0.6, sz * 1.2 - 0.1, sz * 1.2 + 0.1)
    m.tube("oc_iron_green", (0, 0.6, 0), (0, 3.4, 0), 1.5, 1.5, seg=12)
    m.frustum("oc_iron_grey", 0, 0, 1.5, 0.3, 3.4, 3.8, seg=12)
    m.box("steel", 1.45, 1.6, 0.9, 1.1, -0.05, 0.05)  # the tap


@prop("southern-windmill", "Pumping windmill", "A steel-lattice windmill with a many-bladed wheel and a tail vane over a bore, pumping water for stock on farms and stations.",
      (1.6, 1.6), icon="wind", depth_m=1.0, type="prop", available="1880", countries=["AU", "NZ"], props_menu=True)
def windmill(m):
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("steel", (sx * 0.9, 0.0, sz * 0.9), (sx * 0.25, 8.0, sz * 0.25), 0.07)
    for y, r in ((2.0, 0.7), (4.0, 0.55), (6.0, 0.4)):
        m.box("steel", -r, r, y - 0.03, y + 0.03, -r - 0.02, r + 0.02)
    m.box("steel", -0.3, 0.3, 8.0, 8.5, -0.5, 0.5)
    m.ellipsoid("steel", 0, 8.3, 1.0, 2.0, 2.0, 0.1, seg=12, rings=3)
    m.box("paint_grey", -0.04, 0.04, 8.1, 8.6, -1.9, 0.0)  # the tail
    m.box("paint_grey", -0.04, 0.04, 7.8, 9.0, -2.4, -1.8)


@prop("sign-wildlife-diamond", "Wildlife warning sign", "A yellow diamond warning sign with the black silhouette of a kangaroo, for roads through the bush where animals cross.",
      (0.3, 0.3), icon="signpost", depth_m=0.8, available="1960", props_menu=True)
def wildlife_sign(m):
    m.box("sign_back", -0.04, 0.04, 0.0, 2.5, -0.04, 0.04)
    c = 2.6
    m.solid("sign_yellow", [(0, c - 0.45, 0.04), (0.45, c, 0.04), (0, c + 0.45, 0.04), (-0.45, c, 0.04),
                            (0, c - 0.45, 0.08), (0.45, c, 0.08), (0, c + 0.45, 0.08), (-0.45, c, 0.08)],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("sign_black", -0.05, 0.12, c - 0.25, c + 0.05, 0.085, 0.1)  # the kangaroo: body, head, tail, legs
    m.box("sign_black", 0.08, 0.2, c + 0.0, c + 0.28, 0.085, 0.1)
    m.box("sign_black", -0.2, -0.04, c - 0.3, c - 0.2, 0.085, 0.1)
    m.box("sign_black", -0.05, 0.04, c - 0.32, c - 0.2, 0.085, 0.1)


def blobs(m, mat, spots, seg=7, rings=3):
    for x, y, z, rx, ry, rz in spots:
        m.ellipsoid(mat, x, y, z, rx, ry, rz, seg=seg, rings=rings)


@prop("tree-jacaranda", "Jacaranda", "A broad, lacy tree that flowers in a cloud of purple-blue in early summer, planted along the streets of Sydney, Brisbane and Auckland.",
      (1.2, 1.2), icon="trees", depth_m=1.0, available="1850", props_menu=True)
def jacaranda(m):
    m.frustum("bark", 0, 0, 0.3, 0.18, 0.0, 3.6, seg=7)
    m.beam("bark", (0, 3.2, 0), (-1.8, 5.2, 0.4), 0.14)
    m.beam("bark", (0, 3.4, 0), (1.6, 5.4, -0.6), 0.14)
    blobs(m, "oc_jacaranda", [(-1.8, 6.0, 0.4, 2.6, 1.3, 2.4), (1.8, 6.4, -0.6, 2.7, 1.4, 2.4), (0.2, 7.2, 0.2, 2.8, 1.5, 2.6), (0.0, 5.6, 1.6, 2.0, 1.1, 1.8)])
    blobs(m, "leaf_light", [(0.0, 6.0, 0.0, 1.8, 0.8, 1.6)])


@prop("tree-pohutukawa", "Pohutukawa", "A spreading coastal tree of New Zealand with a gnarled trunk, dark leathery leaves and a crown of crimson flowers at Christmas.",
      (1.4, 1.4), icon="trees", depth_m=1.0, available="1800", countries=["NZ"], props_menu=True)
def pohutukawa(m):
    m.frustum("bark", 0, 0, 0.5, 0.3, 0.0, 2.8, seg=7)
    for ax, az in ((-1.6, 0.4), (1.5, -0.5), (0.2, 1.7)):
        m.beam("bark", (0, 2.4, 0), (ax, 4.2, az), 0.22)
    blobs(m, "leaf_dark", [(-2.2, 4.8, 0.4, 2.8, 1.5, 2.6), (2.1, 5.0, -0.5, 2.9, 1.5, 2.6), (0.2, 5.4, 2.0, 2.6, 1.4, 2.4), (0.0, 6.2, 0.0, 2.8, 1.6, 2.6)])
    blobs(m, "oc_pohutukawa", [(-2.2, 6.1, 0.4, 1.5, 0.4, 1.4), (2.1, 6.3, -0.5, 1.5, 0.4, 1.4), (0.0, 7.6, 0.0, 1.4, 0.4, 1.3)])

# =============================================================================
# Writing
# =============================================================================

FLAT = 85.0


def prepare(a):
    """Builds an asset's mesh and resolves its automatic capacities from the bounds."""
    m = Mesh()
    a["build"](m)
    if a["recentre"]:
        ec.recentre(m)
    lo, hi = m.bounds()
    w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
    r = dict(a)
    floor = w * d * a["storeys"] * a["eff"]
    if a["households"] == "auto":
        r["households"] = max(1, int(floor // FLAT))
    if a["jobs"] == "auto":
        per = {"office": 18.0, "commercial": 28.0, "industrial": 55.0, "service": 40.0}.get(a["type"], 30.0)
        r["jobs"] = max(1, int(floor // per))
    return m, lo, hi, r, (w, d, h)


def asset_text(r, lo, hi):
    text = ec.asset_toml(r, lo, hi, SCRIPT, regions=[OC], countries=r["countries"] or None)
    if "\navailable = " not in text:
        marker = f"storeys = {r['storeys']}\n"
        text = text.replace(marker, marker + f'available = "{r["available"]}"\n', 1)
    return text + r["extra"]


def vehicle_text(v, lo, hi, m):
    return cv.vehicle_toml(v, lo, hi, moving_parts(m), sections_toml(m), regions=[OC]).replace("Tools/assets/country_vehicles.py", SCRIPT)


def refuse_what_never_grows(prepared):
    refused = []
    for a, (m, lo, hi, r, (w, d, h)) in prepared:
        if a["type"] not in ("residential", "commercial", "office", "industrial", "agricultural") or not a["grows"]:
            continue
        share = ec.growth(r, w, d, h)
        for group in a["zones"]:
            from europe_workplaces import ZONES
            if not any(v > 0 for z, v in share.items() if ZONES[z]["group"] == group):
                refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, {r['households']} homes, {r['jobs']} jobs: fits no plot of the '{group}' zones")
    return refused


def manifest_text():
    return f"""# Generic models inspired by Australia, New Zealand and the Pacific islands: rolling stock, trams, buses, road vehicles, buildings and street furniture.
# Generated by {SCRIPT}; see docs/ASSETS.md.
id = "{PACK_ID}"
name = "Region pack: Oceania"
description = "About a hundred generic models inspired by Australia, New Zealand and the Pacific islands: trains for the standard, broad and cape gauges, trams, left-hand buses, utes and road trains, homes from the Queenslander to towers, shops, offices, industry, services and street furniture."
author = "OpenSquare"
version = "{VERSION}"
game = ">=0.1"
api = "1"
kind = ["assets", "lua"]
category = ["buildings", "props", "vehicles"]
region = "oceania"
services = ["services/oceania.lua"]
"""


def write_pack(out, listing):
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    vehicles = [v for v in cv.VEHICLES if v["country"] == OC]
    ids = [v["id"] for v in vehicles] + [a["id"] for a in ASSETS]
    if len(set(ids)) != len(ids):
        sys.exit("duplicate asset ids: " + ", ".join(sorted({i for i in ids if ids.count(i) > 1})))
    prepared = [(a, prepare(a)) for a in ASSETS]
    refused = refuse_what_never_grows(prepared)
    if refused:
        sys.exit("\n".join(refused))
    wanted = set(ids)
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest_text())
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        check_doors(v["id"], m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(vehicle_text(v, lo, hi, m))
        if listing:
            print(f"{v['id']:28} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    for a, (m, lo, hi, r, (w, d, h)) in prepared:
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_text(r, lo, hi))
        if listing:
            grows = ""
            if a["zones"] and a["grows"]:
                grows = "  grows in " + (" ".join(f"{z}:{v:.0%}" for z, v in ec.growth(r, w, d, h).items() if v > 0) or "nothing")
            print(f"{a['id']:28} {w:6.2f} x {d:6.2f} x {h:6.2f} m  {m.triangles():6d} tris  {r['households']} homes {r['jobs']} jobs{grows}")
    write_kits(out)
    write_metas(out)
    print(f"{len(ids)} assets written to {out}")


KITS = {
    "au": dict(name="Australia", countries=["AU", "NF"],  # Norfolk Island is Australia's and uses its money (#1713)
               culture="au", picture="queenslander", code="AUD", symbol="$", scale=1.65,
               note="Australia: metric units, left-hand traffic, white centre lines, Australian buildings, vehicles and names."),
    "nz": dict(name="New Zealand", countries=["NZ"], culture="nz", picture="weatherboard-bungalow", code="NZD", symbol="$", scale=1.85,
               note="New Zealand: metric units, left-hand traffic, white centre lines, weatherboard and villa buildings, and New Zealand names."),
    "pacific": dict(name="Pacific islands", countries=["FJ", "PG", "WS", "TO", "SB", "KI", "TV", "NR", "VU", "CK", "NU", "PW", "FM", "MH", "TK", "PN"],
                    culture="pacific", picture="pacific-fale", code="FJD", symbol="$", scale=2.4,
                    note="The Pacific islands: metric units, one money (the Fiji dollar) for them all, Pacific buildings, vehicles and names."),
}
# Every kit keeps left; these of its countries keep right (#1503): Vanuatu, Palau, Micronesia and the Marshall Islands.
RIGHT = {"pacific": ["VU", "PW", "FM", "MH"]}


def kit_text(kid, k):
    right = "traffic_exceptions = [" + ", ".join(quote(c) for c in RIGHT[kid]) + "]   # these keep right\n" if kid in RIGHT else ""
    models = ("[models]\n"
              f'lamp = "{PACK_ID}/street-lamp-bracket"\n'
              f'distribution_pole = "{PACK_ID}/power-pole-transformer"\n')
    return (f"# {k['note']} (issue #974, #779). Data only.\n"
            f'id = "{kid}"\n'
            f"name = {quote(k['name'])}\n"
            "countries = [" + ", ".join(quote(c) for c in k["countries"]) + "]\n"
            'units = "metric"\n'
            f'culture = "{k["culture"]}"\n'
            'buildings = "Oceania"\n'
            'region = "oceania"\n'
            f'picture = "{PACK_ID}/{k["picture"]}"\n'
            'traffic = "left"\n' + right +
            f'packages = ["{PACK_ID}", "core.europe-signs", "core.vehicles-trams"]\n'
            "\n[markings]\n"
            'centre_colour = "white"\n'
            "dash_length = 3.0\n"
            "dash_gap = 9.0\n"
            "\n[currency]\n"
            f'code = "{k["code"]}"\n'
            f'symbol = "{k["symbol"]}"\n'
            'format = "{symbol}{amount}"\n'
            f"price_scale = {k['scale']}\n"
            "\n" + models)


NAMES = {
    "au": dict(
        note="Names in Australia (issue #974): given and family names from the many backgrounds of its people, firms named for a family or a trade, and suburbs. Invented pairings of common names, no one in particular.",
        given=["Jack", "Charlotte", "Oliver", "Mia", "William", "Isla", "Lachlan", "Matilda", "Noah", "Ruby", "Liam", "Chloe", "Mohammed", "Priya", "Thanh", "Mei", "Archie", "Grace", "Hamish", "Zoe", "Giuseppe", "Eleni", "Kai", "Amelia"],
        middle=["Lee", "Rose", "James", "May", "John", "Grace", "Jay", "Anne"],
        family=["Smith", "Jones", "Williams", "Brown", "Wilson", "Taylor", "Nguyen", "Patel", "Kelly", "Murray", "Campbell", "Chen", "Stewart", "Anderson", "Rossi", "Papadopoulos", "Singh", "Khan", "O'Brien", "McDonald", "Walker", "Thompson", "Lim", "Harris"],
        family2=["Sons", "Partners", "Bros", "Daughters"],
        trade=["Plumbing", "Hardware", "Bakery", "Electrical", "Butcher", "Tiling", "Fencing", "Cafe", "Pharmacy", "Timber", "Auto Repairs", "Real Estate", "Newsagency", "Roofing", "Surf Shop", "Fish and Chips"],
        place=["Bondi", "Kangaroo Point", "Riverbend", "Gumtree Flat", "Wattle Grove", "Bayside", "Cooee", "Redgum Hill", "Coolabah", "Banksia", "Port Jackson", "Boomerang Creek", "Saltwater", "Ironbark", "Sunshine", "Stringybark"],
        adjective=["Old", "New", "Golden", "Southern", "Coastal", "Central", "Federation", "Outback"],
        tree=["Gum", "Wattle", "Banksia", "Ironbark", "Jacaranda", "Bottlebrush", "Casuarina", "Paperbark"],
        kind=["Heights", "Park", "Flat", "Point", "Beach", "Creek", "Hills", "Gardens"]),
    "nz": dict(
        note="Names in New Zealand (issue #974): given and family names of its Māori, Pākehā, Pasifika and Asian communities, firms named for a family or a trade, and suburbs. Invented pairings of common names, no one in particular.",
        given=["Oliver", "Charlotte", "Jack", "Isla", "Aroha", "Tane", "Mere", "Hemi", "Manaia", "Kiri", "Ethan", "Ruby", "Rawiri", "Anika", "Sione", "Losa", "Hamish", "Grace", "Wiremu", "Hana", "Arjun", "Mei", "Lucas", "Maia"],
        middle=["Rangi", "Te", "James", "Rose", "Lee", "Anne", "Mata", "Joy"],
        family=["Smith", "Wilson", "Taylor", "Brown", "Walker", "Ngata", "Parata", "Tipene", "Williams", "Anderson", "Tuilagi", "Singh", "Patel", "Wong", "Campbell", "Murray", "Kereama", "Hohepa", "McKenzie", "Robertson", "Lee", "Stewart", "Moana", "Reid"],
        family2=["Sons", "Partners", "Bros", "Daughters"],
        trade=["Plumbing", "Hardware", "Bakery", "Electrical", "Butchery", "Fencing", "Cafe", "Pharmacy", "Timber", "Motors", "Real Estate", "Fishing", "Woolworks", "Roofing", "Dairy", "Fish and Chips"],
        place=["Kauri Point", "Harbourside", "Tui Bay", "Fernhill", "Rata Grove", "Kowhai", "Pohutukawa", "Riverton", "Hobson", "Totara", "Wharf Road", "Rimu", "Mt Pleasant", "Greenstone", "Pukeko Flat", "Puriri"],
        adjective=["Old", "New", "Golden", "Southern", "Coastal", "Central", "Harbour", "Alpine"],
        tree=["Kauri", "Rimu", "Totara", "Kowhai", "Pohutukawa", "Rata", "Matai", "Puriri"],
        kind=["Heights", "Bay", "Flat", "Point", "Beach", "Creek", "Hills", "Gardens"]),
    "pacific": dict(
        note="Names in the Pacific islands (issue #974): given and family names of Fiji, Samoa, Tonga, Papua New Guinea and the islands round them, firms named for a family or a trade, and villages. Invented pairings of common names, no one in particular.",
        given=["Sione", "Losa", "Mere", "Joseva", "Ana", "Peni", "Lesieli", "Tui", "Ratu", "Salote", "Sefo", "Talei", "Aisake", "Vili", "Tupou", "Sera", "Kila", "Apolo", "Mele", "Isoa", "Naomi", "Vai", "Pita", "Lagi"],
        middle=["Tui", "Ioane", "Mele", "Viliame", "Ana", "Seru", "Lupe", "Fa'a"],
        family=["Tuilagi", "Tupou", "Vaka", "Naidu", "Kila", "Toki", "Rabuka", "Fonoti", "Lolo", "Taufa", "Ravu", "Sefo", "Kaufana", "Salesi", "Wama", "Kewa", "Ioane", "Leota", "Vunibobo", "Matagi", "Tago", "Siale", "Latu", "Maka"],
        family2=["Sons", "Brothers", "Family", "Daughters"],
        trade=["Store", "Hardware", "Bakery", "Transport", "Fishing", "Market", "Taxi", "Guesthouse", "Pharmacy", "Timber", "Mechanic", "Printing", "Copra Trading", "Canteen", "Tailoring", "Boats"],
        place=["Lagoon", "Coral Bay", "Palm Point", "Reef Road", "Sunrise", "Harbourside", "Vaitele", "Nadi", "Moresby Road", "Tapa", "Mango Creek", "Breadfruit", "Pandanus", "Sandy Bay", "Frangipani", "Taro Hill"],
        adjective=["Old", "New", "Golden", "Island", "Coastal", "Central", "Windward", "Leeward"],
        tree=["Coconut", "Breadfruit", "Frangipani", "Pandanus", "Mango", "Banyan", "Mangrove", "Casuarina"],
        kind=["Village", "Bay", "Point", "Beach", "Creek", "Hills", "Flat", "Landing"]),
}


def names_text(cid, n):
    def lst(items):
        rows = []
        for i in range(0, len(items), 8):
            rows.append("  " + ", ".join(quote(x) for x in items[i:i + 8]) + ",")
        return "[\n" + "\n".join(rows) + "\n]"
    out = [f"# {n['note']}", f'culture = "{cid}"', "",
           "# Resident names (issue #758): given and family names are drawn apart, so a household shares its family name.",
           'person_order = ["{given} {family}"]', "spouses_keep_names = false", "",
           "[patterns]",
           'person = ["{given} {family}", "{given} {middle} {family}", "{given} {family}", "{given} {family}"]',
           'firm = ["{family} & {family2}", "{family} {trade}", "{place} {trade}", "{family} & {family2} {trade}", "{adjective} {place} {trade}"]',
           'district = ["{place} {kind}", "{adjective} {place}", "{tree} {kind}", "{place} Park", "North {place}", "East {place}"]', "",
           "[parts]"]
    for key in ("given", "middle", "family", "family2", "trade", "place", "adjective", "tree", "kind"):
        out.append(f"{key} = {lst(n[key])}")
    return "\n".join(out) + "\n"


def lua_text():
    def svc(id, name, cat, asset, demand, cap, staff, upkeep, cost, rng, effects, travel="walk", extra="", beds=0):
        return (f'    {{ id = "{id}", name = "{name}", category = "{cat}",\n'
                f'      assets = {{ "{PACK_ID}/{asset}" }},\n'
                f'      demand = "{demand}", capacity = {cap}, ' + (f"beds = {beds}, " if beds else "") + f'staff = {staff},\n'
                f'      upkeep = {upkeep}, build_cost = {cost},\n'
                f'      range = {rng}, travel = "{travel}",\n'
                f'      effects = {{ {effects} }}{extra} }},\n')
    police = ',\n      vehicles = { count = 6, kind = "police", length = 4.9, speed = 120,\n                   service_time = 90, asset = "' + PACK_ID + '/oc-police-car" }'
    fire = ',\n      vehicles = { count = 3, kind = "fire", length = 7.5, speed = 90,\n                   service_time = 300, asset = "' + PACK_ID + '/oc-fire-tanker" }'
    hosp = ',\n      vehicles = { count = 6, kind = "ambulance", length = 6.0, speed = 110,\n                   service_time = 180, asset = "' + PACK_ID + '/oc-ambulance" }'
    body = "".join([
        svc("oc.education.primary", "Primary school", "education.primary", "primary-school-oc", "primary_pupils", 300, 30, 70000, 4500000, 1000, "school = 75, quality = 3", extra=",\n      shelter = 150"),
        svc("oc.education.secondary", "Secondary school", "education.secondary", "secondary-school-oc", "secondary_pupils", 900, 90, 200000, 14000000, 2000, "school = 75, quality = 3", extra=",\n      shelter = 300"),
        svc("oc.health.clinic", "Community health clinic", "health", "community-clinic", "residents", 8000, 30, 150000, 3500000, 2500, "healthcare = 75, quality = 2", travel="drive", extra=""),
        svc("oc.health.hospital", "Base hospital", "hospitals", "base-hospital", "residents", 115000, 1500, 5200000, 85000000, 12000, "healthcare = 30, quality = 2", travel="drive", extra=hosp, beds=350),
        svc("oc.police.station", "Police station", "police", "police-station-oc", "residents", 20000, 70, 210000, 4500000, 2500, "safety = 70, quality = 2", travel="drive", extra=police),
        svc("oc.fire.station", "Fire station", "fire", "fire-station-oc", "residents", 50000, 40, 150000, 4000000, 3500, "fire = 70, quality = 2", travel="drive", extra=fire),
        svc("oc.worship.stone-church", "Stone church", "worship", "federation-church", "residents", 6000, 3, 6000, 1800000, 1500, "worship = 70, quality = 2"),
        svc("oc.worship.pacific-church", "Pacific church", "worship", "pacific-church", "residents", 8000, 3, 7000, 2000000, 1500, "worship = 75, quality = 2"),
        svc("oc.civic.market", "Produce market", "civic", "produce-market", "residents", 30000, 20, 60000, 2500000, 2000, "leisure = 20, quality = 2", extra=""),
        svc("oc.civic.town_hall", "Town hall", "civic", "victorian-town-hall", "residents", 250000, 120, 450000, 12000000, 20000, "quality = 3", travel="drive"),
    ])
    return ("-- The public services of the Oceania pack (issue #974): each points at one of its buildings, in the categories\n"
            "-- the European services use, so a home has one of each. Figures are those of the European service of the same size.\n"
            "-- Generated by " + SCRIPT + ".\nreturn {\n  categories = {},\n  services = {\n" + body + "  },\n}\n")


def write_kits(out):
    for sub in ("regions", "names", "services"):
        os.makedirs(os.path.join(out, sub), exist_ok=True)
    for kid, k in KITS.items():
        with open(os.path.join(out, "regions", kid + ".toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(kit_text(kid, k))
    for cid, n in NAMES.items():
        with open(os.path.join(out, "names", cid + ".toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(names_text(cid, n))
    with open(os.path.join(out, "services", "oceania.lua"), "w", encoding="utf-8", newline="\n") as f:
        f.write(lua_text())


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=os.path.join(PACKAGES_DIR, PACK_ID), help="the package folder")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    write_pack(args.out, args.list)


if __name__ == "__main__":
    main()
