#!/usr/bin/env python3
"""Generates core.region-north-america, the region pack of the United States and Canada (#965, #779).

    python3 Tools/assets/region_north_america.py [--out FOLDER] [--list]

About a hundred generic models inspired by the region's own designs, every
one tagged `regions = ["north-america"]` (#962), so they grow and are offered
only where North America is active, plus the region's road signs (the
MUTCD-style set and Canada's km/h plates, region_north_america_signs.py):

- rail: the stock core.vehicles-united-states does not have yet: stainless
  diesel railcars, gallery bilevels, a corridor electric for 60 Hz wires,
  a streamliner with its dome car, an elevated car, a road switcher, a
  caboose and the region's own freight cars;
- trams: a streamlined streetcar, an interurban and a low-floor light rail car;
- buses: two school buses, transit buses with bike racks, a trolleybus, an
  intercity coach and a cutaway shuttle;
- road vehicles: the region's cars from the 1950s on, pickups, yellow cabs,
  step vans, long-nose tractors with their trailers, and the fire, police,
  ambulance, tow and plough trucks;
- buildings: ranch, colonial, Cape Cod, craftsman and Queen Anne houses,
  brownstones, three-deckers, garden apartments, pre-war and glass towers,
  strip malls, diners, motels, big boxes, Main Street blocks, mills, grain
  elevators, schools, a firehouse, steepled churches and a city hall;
- street: cobra-head lamps, timber poles with crossarms and transformers,
  hydrants, mailboxes, mast-arm signals, the crossbuck and a signal tower.

Nothing copies a real make, model, operator, livery or building: each is a
generic type, in the colours the region paints that type. True 1:1 scale;
the growables fit the zones of the default ruleset or of
core.rules-north-america (checked here with europe_workplaces.py's copy of
the game's fit test). Lengths along Z, the front facing +Z; asymmetric
models are drawn for the game's mirrored glTF X (see docs/ASSETS.md).
Deterministic, original work, MIT.
"""

import argparse
import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
import asset_dates  # noqa: E402
from europe_starter import REPO, write_metas  # noqa: E402
import europe_city  # noqa: E402
from europe_workplaces import ZONES as DEFAULT_ZONES, fits  # noqa: E402
import country_vehicles as cv  # noqa: E402
from country_vehicles import (  # noqa: E402
    COUPLER, covered_wagon, emu, freight_loco, hauled, hood_loco, hopper_wagon, livestock_wagon, metro, rail_car, side_boxes,
    tram, underframe, wagon, window_row, loft, bus as low_floor_bus,
)
from europe_vehicles import (  # noqa: E402
    door, livestock_artic, livestock_rigid, moving_parts, sections_toml, slatted_body, spin_wheel, split, tail_ramp, wheels,
)
import region_north_america_buildings as buildings  # noqa: E402
import region_north_america_signs as signs  # noqa: E402

PACKAGE_ID = "core.region-north-america"
PACKAGE_VERSION = "1.0.0"
REGION = "north-america"
SCRIPT = "Tools/assets/region_north_america.py"
DEFAULT_OUT = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", PACKAGE_ID)

# The country key under which this pack's vehicles join country_vehicles' list: its axle limit is North
# America's 32.5 t (ISO "US", as core.rules sets it for the US, Canada and Mexico).
NA = "north-america"
cv.ISO.setdefault(NA, "US")

MATERIALS.update({
    # Paints and finishes of the region's types (generic colours, no operator's scheme).
    "na_school_yellow": (0.96, 0.66, 0.05, 0.2, 0.45),     # the school-bus yellow of the US national standards
    "na_cab_yellow": (0.98, 0.78, 0.10, 0.2, 0.4),
    "na_chrome": (0.86, 0.87, 0.88, 0.9, 0.2),
    "na_fire_red": (0.72, 0.05, 0.05, 0.3, 0.35),
    "na_woodgrain": (0.42, 0.25, 0.13, 0.1, 0.6),
    "na_cream": (0.93, 0.88, 0.74, 0.2, 0.45),
    "na_turquoise": (0.30, 0.70, 0.68, 0.3, 0.4),
    "na_rust_red": (0.48, 0.16, 0.10, 0.1, 0.7),           # freight-car red oxide
    "na_caboose_red": (0.62, 0.10, 0.07, 0.1, 0.6),
    "na_lumber": (0.86, 0.72, 0.50, 0.0, 0.9),
    "na_wrap": (0.88, 0.88, 0.84, 0.0, 0.8),               # lumber wrap and trailer vans
    # Buildings.
    "na_siding_white": (0.93, 0.93, 0.90, 0.0, 0.85),
    "na_siding_blue": (0.62, 0.71, 0.79, 0.0, 0.85),
    "na_siding_sage": (0.68, 0.73, 0.60, 0.0, 0.85),
    "na_siding_butter": (0.91, 0.84, 0.60, 0.0, 0.85),
    "na_siding_grey": (0.64, 0.65, 0.66, 0.0, 0.85),
    "na_siding_beige": (0.82, 0.77, 0.66, 0.0, 0.85),      # greige vinyl
    "na_siding_green": (0.36, 0.45, 0.32, 0.0, 0.85),
    "na_siding_rose": (0.78, 0.52, 0.52, 0.0, 0.85),
    "na_shingle": (0.30, 0.31, 0.33, 0.0, 0.9),            # asphalt shingles
    "na_shingle_brown": (0.38, 0.30, 0.24, 0.0, 0.9),
    "na_brownstone": (0.42, 0.28, 0.22, 0.0, 0.95),
    "na_greystone": (0.62, 0.60, 0.55, 0.0, 0.95),
    "na_brick_tan": (0.72, 0.58, 0.42, 0.0, 0.9),
    "na_stucco": (0.86, 0.80, 0.68, 0.0, 0.9),
    "na_tilt_up": (0.80, 0.79, 0.74, 0.0, 0.95),
    "na_metal_tan": (0.78, 0.74, 0.64, 0.4, 0.6),
    "na_metal_blue": (0.30, 0.42, 0.56, 0.4, 0.6),
    "na_barn_red": (0.56, 0.13, 0.10, 0.0, 0.85),
    "na_tin": (0.56, 0.58, 0.60, 0.6, 0.5),
    "na_sign_board": (0.90, 0.88, 0.80, 0.0, 0.5),         # blank sign boards: no lettering, no brands
    "na_sign_red": (0.74, 0.12, 0.10, 0.0, 0.5),
    "na_sign_blue": (0.16, 0.30, 0.58, 0.0, 0.5),
    "na_curtain": (0.32, 0.44, 0.50, 0.6, 0.15),           # curtain-wall glass
    "na_curtain_dark": (0.16, 0.22, 0.26, 0.6, 0.12),
    "na_mirror": (0.55, 0.62, 0.62, 0.8, 0.08),            # mirrored glass of the 1980s office parks
    "na_terracotta": (0.80, 0.66, 0.48, 0.0, 0.8),         # glazed architectural terracotta
    "na_limestone": (0.85, 0.82, 0.74, 0.0, 0.9),
    "na_mailbox_blue": (0.10, 0.22, 0.48, 0.3, 0.5),
    "na_hydrant_red": (0.78, 0.10, 0.08, 0.2, 0.5),
    "na_signal_yellow": (0.92, 0.72, 0.08, 0.2, 0.5),
    "na_pole_wood": (0.36, 0.27, 0.19, 0.0, 0.9),          # creosoted timber
    "na_lawn": (0.40, 0.55, 0.28, 0.0, 0.95),
})

# =============================================================================
# Vehicles: registered in country_vehicles' list under the key "north-america"
# =============================================================================

def vehicles():
    return [v for v in cv.VEHICLES if v["country"] == NA]


def decorate(extra):
    """Adds detail to the last vehicle registered: extra(m) runs after its own builder."""
    v = cv.VEHICLES[-1]
    base = v["build"]

    def build(m):
        base(m)
        extra(m)
    v["build"] = build


def fluting(W, y0, y1, z0, z1, step=0.12):
    """Fluted stainless sides: thin ribs along the body below the windows, the region's streamliner look."""
    def extra(m):
        y = y0
        while y < y1 - 0.01:
            side_boxes(m, "livery_stainless", W + 0.02, y, y + 0.035, z0, z1, proud=0.012)
            y += step
    return extra


# --- Rail: multiple units, locomotives and coaches --------------------------------
STD = 1435
STAINLESS = dict(body="livery_stainless", roof="paint_silver", front="livery_stainless")

emu(NA, "na-rail-diesel-car", "Stainless rail diesel car",
    "A self-propelled 26 m stainless railcar with fluted sides and a cab at each end, run alone or in multiples on branch and commuter lines.",
    cars=2, speed=136, gauge=STD, power=[], diesel=True, L=25.9, W=3.2, H=4.4, doors=2, door_w=0.9,
    liv=dict(STAINLESS, band="livery_red"), seats=90, standing=40, empty=52.0, gross=62.0, power_kw=410, kind="commuter",
    available="1949", discontinued="1990", price=2_000_000)
decorate(fluting(3.2, 1.2, 2.0, -11.6, 11.6))
emu(NA, "na-regional-dmu", "Regional diesel unit, North America",
    "A modern single-level diesel unit of two 26 m cars, built to the region's crash rules, for regional and airport lines.",
    cars=2, speed=145, gauge=STD, power=[], diesel=True, L=25.9, W=3.2, H=4.6, doors=2, door_w=1.3, ends=("slope", "slope"), nose=1.5,
    liv=dict(body="paint_white", band="blue_paint", front="paint_navy", lower="paint_grey"), seats=80, standing=60,
    empty=64.0, gross=74.0, power_kw=780, available="2010", price=4_500_000)
hauled(NA, "na-commuter-cowl-diesel", "Commuter cowl diesel",
       "A four-axle 3 000 hp passenger diesel with a full-width cowl body, the region's commuter locomotive of the late twentieth century, pushing and pulling gallery bilevels.",
       "na-gallery-coach", "Gallery bilevel coach",
       "A 26 m bilevel commuter coach whose upper seats line two balconies over an open centre, so one conductor sees both decks.",
       cars=7, speed=145, gauge=STD, power=[], kind="commuter", electric=False, L_loco=17.1, W=3.1, H=4.7, loco_nose=0.0, kw=2240,
       loco_mass=118.0, per_km=3.8, loco_liv=dict(body="paint_silver", band="blue_paint", front="paint_navy", roof="paint_grey"),
       coach_liv=dict(body="livery_stainless", band="blue_paint", roof="paint_silver"), coach_double=True, coach_H=4.8, coach_W=3.2,
       coach_seats=148, loco_dates=("1976", "1994"), coach_dates=("1955", None), push_pull=True)
decorate(fluting(3.2, 0.7, 1.0, -12.0, 12.0, step=0.1))
emu(NA, "na-gallery-emu", "Gallery electric unit",
    "A 26 m bilevel gallery car with a cab at each end and pantographs for 1.5 kV DC wires, in married pairs on the electrified commuter lines of the Great Lakes.",
    cars=6, speed=120, gauge=STD, power=["1.5kV DC"], L=25.9, W=3.2, H=4.8, doors=2, door_w=1.3, double=True,
    liv=dict(body="livery_stainless", band="livery_orange", front="livery_stainless", roof="paint_silver"),
    seats=144, standing=40, empty=68.0, gross=82.0, available="1971", price=3_200_000)
hauled(NA, "na-electric-locomotive", "Corridor electric locomotive",
       "A four-axle 8 600 hp electric for the region's 60 Hz corridor wires, 25 kV, 12.5 kV and the old 12 kV 25 Hz, at the head of single-level corridor coaches at 200 km/h.",
       "na-corridor-coach", "Corridor coach",
       "A 26 m single-level stainless coach with a tube-shaped body and small windows, for the corridor's intercity trains.",
       cars=8, speed=200, gauge=STD, power=["25kV 60Hz", "12.5kV 60Hz", "12kV 25Hz"], kind="intercity", L_loco=20.4, W=3.0, H=4.5,
       loco_nose=1.4, kw=6400, loco_mass=98.0, per_km=22.0,
       loco_liv=dict(body="paint_silver", band="paint_navy", front="paint_navy", roof="paint_grey"),
       coach_liv=dict(body="livery_stainless", band="livery_red", roof="paint_silver"), coach_H=3.9, coach_W=3.2, L_coach=25.9,
       coach_seats=72, loco_dates=("2014", None), coach_dates=("1975", None))
hauled(NA, "na-streamliner-diesel", "Streamlined cab-unit diesel",
       "A 1940s streamlined diesel cab unit with a rounded bulldog nose, run in sets at the head of a transcontinental streamliner of stainless coaches and dome cars.",
       "na-streamliner-coach", "Streamliner coach",
       "A 26 m fluted stainless coach of the streamliner era, reclining seats for long journeys.",
       cars=8, speed=160, gauge=STD, power=[], kind="intercity", electric=False, L_loco=15.2, W=3.2, H=4.6, loco_nose=2.4, kw=1600,
       loco_mass=104.0, per_km=3.6, loco_liv=dict(body="livery_maroon", band="yellow_paint", front="livery_maroon", roof="livery_maroon"),
       coach_liv=dict(body="livery_stainless", band="livery_maroon", roof="paint_silver"), coach_H=4.1, coach_W=3.2, L_coach=25.9,
       coach_seats=52, loco_dates=("1939", "1960"), coach_dates=("1937", None),
       formation=("na-streamliner-coach", "na-streamliner-coach", "na-dome-car", "na-streamliner-coach", "na-streamliner-coach",
                  "na-dome-car", "na-streamliner-coach"))
decorate(fluting(3.2, 1.25, 2.05, -12.0, 12.0))


def dome_car(m):
    """A stainless dome lounge car: a glass dome rising over the middle of the roof, fluted sides."""
    L, W, H = 25.9, 3.2, 4.1
    rail_car(m, L, W, H, dict(STAINLESS, band="livery_maroon"), STD, floor=1.15, ends=(None, None), door_zs=[11.4, -11.4], door_w=0.9,
             leaf="livery_stainless")
    fluting(W, 1.25, 2.05, -12.0, 12.0)(m)
    z0, z1 = -6.0, 6.0
    m.taper("livery_stainless", W - 0.3, W - 0.6, H - 0.05, H + 0.15, z0 - 1.6, z1 + 1.6, z0 - 0.6, z1 + 0.6)
    m.taper("glass", W - 0.6, W - 1.3, H + 0.15, 4.75, z0 - 0.6, z1 + 0.6, z0 + 0.6, z1 - 0.6)
    for k in range(9):  # the dome's mullions
        z = z0 - 0.4 + k * (z1 - z0 + 0.8) / 8
        m.box("paint_silver", -(W - 0.62) / 2, (W - 0.62) / 2, H + 0.15, 4.72, z - 0.04, z + 0.04)


cv.add(NA, "na-dome-car", "Dome lounge car",
       "A 26 m stainless streamliner car with a glass dome over its middle, its upper seats looking out over the train, a lounge below.",
       "train", 160, dome_car, seats=54, standing=0, wheelchair=0, crew=0, doors=2, boarding=3.0, max_units=4, gauge=STD,
       kind="intercity", acc=0.0, brake=0.6, emergency=1.0, empty=62.0, gross=67.0, turn=150.0, grade=0.0, price=2_600_000,
       life_y=40, life_km=8_000_000, maint_km=0.5, maint_y=10_000, mdbf=300_000, available="1945")
metro(NA, "na-elevated-car", "Elevated railway car",
      "A short 15 m car for elevated loops with tight curves, 600 V from a third rail, in married pairs of up to eight cars.",
      cars=8, speed=90, gauge=STD, power=["600V DC"], L=14.6, W=2.8, H=3.7, doors=2,
      liv=dict(body="livery_stainless", band="livery_red", front="livery_stainless"), seats=38, standing=70,
      empty=23.0, gross=31.0, turn=27.0, grade=4.0, available="1969")


# --- Rail: freight ------------------------------------------------------------------
freight_loco(NA, "na-road-switcher", "Four-axle road switcher",
             "A 2 000 hp four-axle hood unit with walkways, a short hood and a long hood: the region's all-purpose diesel for locals, yards and branch lines.",
             hood_loco(17.1, 3.1, 4.6, dict(body="paint_navy", band="yellow_paint", roof="paint_navy"), STD, axles=2, r=0.51),
             speed=105, gauge=STD, power=[], electric=False, kw=1490, mass=115.0, axles=4, per_km=4.2, train=(30, "na-reefer"),
             available="1950", acc=0.25, price=2_400_000, range_km=1600, grade=2.2, turn=80.0)


def caboose(m):
    """A cupola caboose: a short red car body, end platforms with railings, the cupola on the roof."""
    L, W = 11.0, 3.1
    hl = L / 2
    underframe(m, L, W, 1.2, STD, COUPLER, inset=2.6, r=0.46, spacing=1.73)
    b0, b1 = -hl + 1.25, hl - 1.25
    m.box("na_caboose_red", -W / 2 + 0.05, W / 2 - 0.05, 1.2, 3.55, b0, b1)
    m.taper("paint_black", W - 0.1, W - 0.7, 3.55, 3.8, b0 - 0.2, b1 + 0.2, b0 - 0.1, b1 + 0.1)
    m.box("na_caboose_red", -W / 2 + 0.3, W / 2 - 0.3, 3.8, 4.55, -1.2, 1.2)  # cupola
    m.box("paint_black", -W / 2 + 0.25, W / 2 - 0.25, 4.55, 4.65, -1.3, 1.3)
    side_boxes(m, "glass", W - 0.6, 3.95, 4.35, -1.0, 1.0, proud=0.02)
    for zz in (-0.95, 0.95):
        m.box("glass", -0.7, 0.7, 3.95, 4.35, zz * 1.26 - 0.02, zz * 1.26 + 0.02)
    window_row(m, W - 0.1, b0 + 0.6, b1 - 0.6, 2.1, 2.8, [(-0.6, 0.6)], pane=1.4)
    for zs in (-1, 1):
        zd = zs * (b1 + 0.0)
        m.box("paint_black", -0.45, 0.45, 1.25, 3.2, zd - 0.02, zd + 0.02)  # end doors
        for sx in (-1, 1):  # platform railings and steps
            m.box("yellow_paint", sx * (W / 2 - 0.08) - 0.03, sx * (W / 2 - 0.08) + 0.03, 1.2, 2.25, *sorted((zs * (hl - 0.7), zs * (hl - 0.66))))
            m.box("yellow_paint", sx * (W / 2 - 0.08) - 0.03, sx * (W / 2 - 0.08) + 0.03, 2.2, 2.25, *sorted((zs * b1, zs * (hl - 0.66))))
        m.box("paint_black", -0.06, 0.06, 3.8, 4.4, zs * b1 - 0.06, zs * b1 + 0.06)  # smoke jack, chimney of the stove
    m.box("paint_black", -0.08, 0.08, 3.8, 4.3, 3.2, 3.36)


def reefer(m):
    covered_wagon(21.3, 3.2, 1.15, 4.9, STD, COUPLER, dict(body="paint_white", roof="paint_silver", door="paint_white", band="paint_grey"),
                  door=2.4, inset=3.0, spacing=1.73)(m)
    m.box("paint_grey", -1.1, 1.1, 1.5, 3.9, 10.05, 10.2)  # the refrigeration unit's end
    for zz in (-1, 1):
        side_boxes(m, "paint_black", 3.24, 2.2, 3.0, zz * 2.2 - 0.04, zz * 2.2 + 0.04, proud=0.01)


def centerbeam(m):
    """A centerbeam flat: a deep spine of open trusswork along the middle, bulkheads at the ends, wrapped lumber bundles each side."""
    L, W, deck = 22.3, 3.2, 1.15
    hl = L / 2
    underframe(m, L, W, deck, STD, COUPLER, inset=2.9, r=0.46, spacing=1.73)
    m.box("na_rust_red", -0.18, 0.18, deck, 4.6, -hl + 1.3, hl - 1.3)  # the spine
    m.box("na_rust_red", -0.5, 0.5, 4.5, 4.7, -hl + 1.3, hl - 1.3)  # top chord
    for k in range(13):
        z = -hl + 1.6 + k * (L - 3.2) / 12
        m.beam("na_rust_red", (0, deck, z - 0.6), (0, 4.5, z + 0.6), 0.12)
    for zs in (-1, 1):
        a, b = sorted((zs * (hl - 1.3), zs * (hl - 1.05)))
        m.box("na_rust_red", -W / 2 + 0.1, W / 2 - 0.1, deck, 4.7, a, b)  # bulkheads
    shares = cv.slot_shares(4)
    for i, (z0, z1) in enumerate(((-hl + 1.45, -0.1), (0.1, hl - 1.45))):
        for sx in (-1, 1):
            node = m.child(f"load-{shares[i * 2 + (sx + 1) // 2]}", (0.0, 0.0, 0.0))
            x0, x1 = sorted((sx * 0.22, sx * (W / 2 - 0.12)))
            node.box("na_wrap", x0, x1, deck + 0.05, 4.45, z0, z1)
            for zz in range(1, 4):
                zc = z0 + (z1 - z0) * zz / 4
                node.box("paint_black", x0 - 0.01, x1 + 0.01, deck + 0.05, 4.47, zc - 0.03, zc + 0.03)


def piggyback(m):
    """An 89 ft flatcar with two highway trailers on it, kingpins on the hitches."""
    L, W, deck = 27.2, 3.0, 1.1
    hl = L / 2
    underframe(m, L, W, deck, STD, COUPLER, inset=3.2, r=0.46, spacing=1.73)
    shares = cv.slot_shares(2)
    for (z0, z1), share in zip(((0.25, hl - 0.6), (-hl + 0.6, -0.25)), shares):
        node = m.child(f"load-{share}", (0.0, 0.0, 0.0))
        node.box("na_wrap", -1.3, 1.3, deck + 1.2, deck + 4.05, z0 + 1.5, z1)
        node.box("paint_grey", -1.3, 1.3, deck + 1.05, deck + 1.2, z0 + 1.5, z1)
        for zz in (z0 + 0.45, z0 + 1.75):  # the trailer's own wheels sit on the deck
            for sx in (-1, 1):
                node.box("tyre", sx * 1.05 - 0.15, sx * 1.05 + 0.15, deck, deck + 1.0, zz - 0.45, zz + 0.45)
        node.box("paint_grey", -0.25, 0.25, deck, deck + 1.1, z1 - 1.6, z1 - 1.3)  # the hitch under the nose
        side_boxes(node, "blue_paint", 2.6, deck + 1.4, deck + 1.7, z0 + 1.6, z1 - 0.1, proud=0.01)


wagon(NA, "na-caboose", "Caboose",
      "A cupola caboose for the train crew at the back of a freight train: a stove, bunks and the conductor's desk, red with yellow railings; no longer needed once the end-of-train device came.",
      caboose, speed=105, gauge=STD, tare=22.0, payload=0.0, kind="general", m3=0.0, loading=0, available="1925",
      discontinued="1990", units=1, price=90_000, crew=3)
wagon(NA, "na-reefer", "Refrigerator boxcar",
      "A 64 ft mechanical refrigerator car with a diesel cooling unit and plug doors, for produce and frozen food coast to coast.",
      reefer, speed=113, gauge=STD, tare=45.0, payload=84.0, kind="chilled", m3=160.0, loading=45, available="1958", units=100,
      price=180_000)
wagon(NA, "na-centerbeam", "Centerbeam flatcar",
      "A 73 ft flat car with a tall centre spine of trusswork, loaded both sides with wrapped bundles of lumber and wallboard.",
      centerbeam, speed=113, gauge=STD, tare=32.0, payload=97.0, kind="timber", m3=170.0, loading=40, available="1970", units=100,
      price=140_000)
wagon(NA, "na-piggyback-flat", "Piggyback flatcar",
      "An 89 ft flat car carrying two highway trailers on hitches: trailers on flatcars, the forerunner of the double-stack container train.",
      piggyback, speed=113, gauge=STD, tare=31.0, payload=56.0, kind="general", m3=180.0, loading=25, available="1955", units=100,
      price=120_000)
wagon(NA, "na-ore-car", "Ore car",
      "A short 24 ft open hopper for taconite and iron ore, from the mines of the ranges to the docks of the Great Lakes, in trains of a hundred and more.",
      hopper_wagon(7.4, 3.1, 1.15, 3.2, STD, COUPLER, dict(body="na_rust_red", heap="load_coal", rim="paint_black"), chutes=1,
                   inset=1.4, r=0.46, spacing=1.73),
      speed=97, gauge=STD, tare=24.0, payload=64.0, kind="bulk", m3=30.0, loading=10, available="1910", units=150, price=80_000)

# Livestock cars (#1365). Sourced: the 40 ft body and its 35 fat cattle, 26,200 lb (11.9 t; Santa Fe Railway Historical & Modeling
# Society, sfrhms.org, stock car clinic), such a car of 1930 (trainmuseum.org, NP 83296) and the end of the Santa Fe's traffic
# in the early 1970s; the 86 ft cars of 1966 and their two-deck cattle version, hauled until the early to mid-1980s (Wikipedia, "Stock car (rail)").
# Estimates: widths, heights, tares, speeds, prices, the first year of the 40 ft car, and the long car's load, the 40 ft one's
# a square metre on each of its two decks.
wagon(NA, "na-stock-car", "Stock car, 40 ft",
      "A 40 ft wooden stock car with slatted sides and a sliding door each side, 35 fat cattle a car to the packing houses, until the trucks took them.",
      livestock_wagon(13.6, 3.0, 1.15, 4.1, STD, COUPLER, dict(body="na_rust_red", frame="paint_black", roof="paint_black"),
                      pens=4, door=1.7, end=0.7, inset=2.5, spacing=1.73),
      speed=97, gauge=STD, tare=21.0, payload=11.9, kind="livestock", m3=90.0, loading=30, available="1910", discontinued="1972",
      units=80, price=90_000)
wagon(NA, "na-stock-car-86", "Two-deck stock car, 86 ft",
      "An 86 ft high stock car of the 1960s with two decks of cattle, the railways' last answer to the cattle truck.",
      livestock_wagon(28.0, 3.1, 1.1, 5.1, STD, COUPLER, dict(body="livery_green", frame="paint_black", roof="paint_silver"),
                      decks=2, pens=5, door=2.4, end=0.9, inset=3.6, spacing=1.73),
      speed=113, gauge=STD, tare=45.0, payload=48.0, kind="livestock", m3=290.0, loading=60, available="1966", discontinued="1985",
      units=80, price=200_000)


# --- Trams ----------------------------------------------------------------------------

def trolley_pole(m, z, roof, sgn=1, length=5.2):
    """A trolley pole on its base on the roof, raised at about 25 degrees against the wire, reaching back."""
    m.box("paint_black", -0.25, 0.25, roof, roof + 0.25, z - 0.35, z + 0.35)
    tip = (0.0, roof + 0.2 + length * 0.42, z - sgn * length * 0.9)
    m.beam("paint_black", (0.0, roof + 0.25, z), tip, 0.07)
    m.box("steel", -0.06, 0.06, tip[1] - 0.04, tip[1] + 0.08, tip[2] - 0.12, tip[2] + 0.12)


def streetcar(m):
    """A streamlined single-ended streetcar: a rounded front and back on one high body, a belt of cream under the
    windows, standee windows over them, two bogies and a trolley pole."""
    L, W, H, floor = 14.2, 2.7, 3.3, 0.85
    hl = L / 2
    liv = dict(body="green_paint", roof="paint_grey", front="green_paint")
    m.box("paint_black", -W / 2 + 0.3, W / 2 - 0.3, 0.45, floor, -hl + 1.5, hl - 1.5)
    bw = W - 0.04  # behind its windows, belt and doors (#1712)
    m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.3, -hl + 1.3, hl - 1.3)
    m.taper(liv["roof"], bw, W - 0.5, H - 0.3, H, -hl + 1.3, hl - 1.3, -hl + 1.5, hl - 1.5)
    for sgn in (1, -1):
        zs = sgn * (hl - 1.3)
        loft(m, liv["front"], zs, bw, floor, H - 0.3, sgn * hl, W - 0.9, floor + 0.15, H - 0.55)
        loft(m, "glass", zs + sgn * 0.02, W - 0.15, floor + 1.0, H - 0.4, sgn * (hl - 0.05), W - 1.05, floor + 1.05, H - 0.65)
        m.box("light_head" if sgn > 0 else "light_tail", -0.12, 0.12, floor + 0.35, floor + 0.55, *sorted((sgn * (hl - 0.02), sgn * (hl + 0.03))))
    side_boxes(m, "na_cream", W, floor + 0.45, floor + 0.95, -hl + 1.3, hl - 1.3)
    gaps = [(hl - 2.3, hl - 1.2), (-0.7, 0.7)]
    window_row(m, W, -hl + 1.5, hl - 1.5, floor + 1.0, H - 0.75, gaps, pane=1.15)
    window_row(m, W, -hl + 1.5, hl - 1.5, H - 0.68, H - 0.42, gaps, pane=1.15)  # standee windows
    door(m, -(W / 2 - 0.006), hl - 1.75, 1.0, 0.45, floor + 1.95)
    door(m, -(W / 2 - 0.006), 0.0, 1.2, 0.45, floor + 1.95)
    for z in (-hl + 3.3, hl - 3.3):
        cv.bogie_at(m, z, STD, 0.33, 1.9)
    trolley_pole(m, -hl + 3.0, H, sgn=1)
    split(m, [], [[hl - 3.3, -hl + 3.3]])  # one body on its two bogies (#1330)


def interurban(m):
    """An interurban: a long, heavy wooden-sided car with an arched clerestory roof and rows of arched windows,
    a cab at each end, two trolley poles."""
    L, W, H, floor = 17.0, 2.9, 4.0, 1.2
    hl = L / 2
    liv = dict(body="livery_maroon", roof="paint_black", front="livery_maroon")
    rail_car(m, L, W, H - 0.4, liv, STD, floor=floor, ends=("flat", "flat"), door_zs=[hl - 1.3, -hl + 1.3], door_w=0.8,
             leaf="livery_maroon", wheel_r=0.46)
    m.box("paint_black", -0.9, 0.9, H - 0.4, H, -hl + 1.0, hl - 1.0)  # clerestory
    side_boxes(m, "glass", 1.8, H - 0.32, H - 0.1, -hl + 1.3, hl - 1.3, proud=0.01)
    side_boxes(m, "na_cream", W, floor + 0.7, floor + 0.85, -hl + 0.3, hl - 0.3)
    trolley_pole(m, -hl + 1.6, H, sgn=1)
    trolley_pole(m, hl - 1.6, H, sgn=-1)
    m.box("paint_black", -1.0, 1.0, 0.6, 0.9, hl - 0.05, hl + 0.35)  # pilot
    inset = max(2.2, L * 0.15)  # where rail_car puts the bogies
    split(m, [], [[hl - inset, -hl + inset]])  # one body on its two bogies (#1330)


TRAM_FIG = dict(wheelchair=0, crew=1, boarding=2.0, step_free=False, max_units=2, gauge=STD, power=("600V DC",), kind="tram",
                acc=1.2, brake=1.2, emergency=2.5, turn=15.0, grade=7.0, primary="overhead_wire", life_y=30,
                life_km=2_500_000, maint_km=1.0, maint_y=20_000, mdbf=25_000, noise=76)
cv.add(NA, "na-streamliner-streetcar", "Streamlined streetcar",
       "A 14 m single-ended streamlined streetcar of the 1930s and 1940s on two quiet bogies, with a trolley pole, standee windows and a cream belt; it turns on loops.",
       "tram", 70, streetcar, **dict(TRAM_FIG, seats=52, standing=50, doors=2, power_kw=220, empty=17.0, gross=24.5, axles=4,
                                     per_km=1.6, price=900_000, available="1936", discontinued="1960"))
cv.add(NA, "na-interurban-car", "Interurban car",
       "A heavy 17 m interurban with arched windows and a clerestory roof, a cab at each end and trolley poles: from the town's streets out across the country between towns at 100 km/h.",
       "tram", 100, interurban, **dict(TRAM_FIG, seats=56, standing=20, doors=2, power_kw=450, empty=38.0, gross=44.0, axles=4,
                                       per_km=2.4, price=1_100_000, turn=25.0, grade=5.0, available="1905", discontinued="1940"))
tram(NA, "na-low-floor-lrv", "Low-floor light rail vehicle",
     "A 30 m three-section light rail car with a low floor throughout, for the new light rail lines on reserved track and downtown streets, 750 V.",
     sections=[10.5, 9.0, 10.5], hung=(), speed=90, gauge=STD, kind="light_rail",
     liv=dict(body="paint_white", lower="paint_navy", front="paint_navy", roof="paint_grey"), seats=70, standing=150, available="2010", cut=0.75)


# --- Road vehicles --------------------------------------------------------------------
# Figures, by kind, over country_vehicles' BASE. Seats, standing, wheelchair spaces, crew; performance; energy
# (litres or kWh a km); costs in the game's base money. Estimates for generic types, after europe_vehicles.py's.

def diesel(per_km, rng=900):
    return dict(primary="diesel", per_km=per_km, range_km=rng, **cv.diesel_emissions(per_km))


def petrol(per_km, rng=700):
    # 2.31 kg of CO2 a litre of petrol.
    return dict(primary="petrol", per_km=per_km, range_km=rng, co2=round(per_km * 2310), nox=0.06, pm=2)


ROAD = dict(mode="road", wheelchair=0, crew=1, doors=2, boarding=5.0, max_units=1, turn=5.8, grade=30.0, axles=2,
            life_y=15, life_km=300_000, residual=5, maint_km=0.07, maint_y=600, growth=6, mdbf=60_000, age_share=0.5)


def road(vid, name, description, role, speed, build, **f):
    fig = dict(ROAD)
    fig.update(f)
    cv.add(NA, vid, name, description, role, speed, build, **fig)


def grille(m, W, y0, y1, z, mat="na_chrome"):
    m.box(mat, -W / 2, W / 2, y0, y1, z - 0.02, z + 0.03)


def lamps(m, W, y, z_front, z_back, head=0.16, tail=0.14, inset=0.12, front_w=0.3):
    for sx in (-1, 1):
        x = sx * (W / 2 - inset - front_w / 2)
        m.box("light_head", x - front_w / 2, x + front_w / 2, y, y + head, z_front - 0.02, z_front + 0.02)
        m.box("light_tail", x - 0.12, x + 0.12, y + 0.05, y + 0.05 + tail, z_back - 0.02, z_back + 0.02)


def sedan(m, L, W, H, paint, roof=None, hood=1.25, trunk=1.0, r=0.33, glass="glass"):
    """A three-box saloon: hood, cabin and trunk, with a chrome grille and lamps."""
    hl = L / 2
    sill, belt = 0.3, 0.88
    m.taper(paint, W, W - 0.04, sill, belt, -hl, hl, -hl + 0.05, hl - 0.12)
    c0, c1 = -hl + trunk, hl - hood
    m.taper(glass, W - 0.1, W - 0.34, belt, H - 0.05, c0, c1, c0 + 0.45, c1 - 0.65)
    m.taper(roof or paint, W - 0.34, W - 0.38, H - 0.05, H, c0 + 0.45, c1 - 0.65, c0 + 0.5, c1 - 0.7)
    grille(m, W * 0.55, 0.42, 0.72, hl)
    m.box("na_chrome", -W / 2 + 0.02, W / 2 - 0.02, 0.32, 0.42, hl - 0.02, hl + 0.06)  # bumpers
    m.box("na_chrome", -W / 2 + 0.02, W / 2 - 0.02, 0.32, 0.42, -hl - 0.06, -hl + 0.02)
    lamps(m, W, 0.6, hl, -hl)
    wheels(m, W - 0.02, (-hl + 0.95, hl - 1.0), r, 0.23)


def two_box(m, L, W, H, paint, roof=None, hood=1.0, rear_slope=0.25, r=0.36, belt=1.0, sill=0.38, rails=False):
    """An SUV, crossover or people carrier: a hood and a tall cabin to the back."""
    hl = L / 2
    m.taper(paint, W, W - 0.04, sill, belt, -hl, hl, -hl + 0.05, hl - 0.12)
    c1 = hl - hood
    m.taper("glass", W - 0.1, W - 0.3, belt, H - 0.06, -hl + 0.05, c1, -hl + 0.05 + rear_slope, c1 - 0.7)
    m.taper(roof or paint, W - 0.3, W - 0.32, H - 0.06, H, -hl + 0.05 + rear_slope, c1 - 0.7, -hl + 0.1 + rear_slope, c1 - 0.75)
    for sx in (-1, 1):  # the pillars between the windows
        m.box(paint, sx * (W / 2 - 0.12) - 0.04, sx * (W / 2 - 0.12) + 0.03, belt, H - 0.1, c1 - 2.0, c1 - 1.85)
    if rails:
        for sx in (-1, 1):
            m.box("paint_black", sx * (W / 2 - 0.25) - 0.03, sx * (W / 2 - 0.25) + 0.03, H, H + 0.06, -hl + 0.6, c1 - 1.0)
    grille(m, W * 0.6, sill + 0.15, belt - 0.12, hl, mat="paint_black")
    m.box("paint_black", -W / 2 + 0.02, W / 2 - 0.02, sill, sill + 0.12, hl - 0.02, hl + 0.05)
    m.box("paint_black", -W / 2 + 0.02, W / 2 - 0.02, sill, sill + 0.12, -hl - 0.05, -hl + 0.02)
    lamps(m, W, belt - 0.25, hl, -hl)
    wheels(m, W - 0.02, (-hl + 1.0, hl - 1.0), r, 0.25)


def pickup_body(m, L, W, H, paint, cab_len=2.4, hood=1.6, r=0.4, sill=0.5):
    """A full-size pickup: a tall square hood, a crew cab and an open bed with a tailgate."""
    hl = L / 2
    belt = 1.25
    c1 = hl - hood
    c0 = c1 - cab_len
    m.box(paint, -W / 2, W / 2, sill, belt, c1, hl - 0.05)  # hood
    m.taper(paint, W - 0.05, W - 0.15, belt, belt + 0.08, c1, hl - 0.05, c1, hl - 0.2)
    m.box(paint, -W / 2, W / 2, sill, belt, c0, c1)
    m.taper("glass", W - 0.1, W - 0.3, belt, H - 0.06, c0, c1, c0 + 0.1, c1 - 0.55)
    m.taper(paint, W - 0.3, W - 0.32, H - 0.06, H, c0 + 0.1, c1 - 0.55, c0 + 0.12, c1 - 0.6)
    for sx in (-1, 1):
        m.box(paint, sx * (W / 2 - 0.12) - 0.04, sx * (W / 2 - 0.12) + 0.03, belt, H - 0.1, c0 + 1.15, c0 + 1.3)
    b0 = -hl + 0.05
    m.box(paint, -W / 2, W / 2, sill, sill + 0.15, b0, c0 - 0.1)  # bed floor
    for sx in (-1, 1):
        m.box(paint, min(sx * W / 2, sx * (W / 2 - 0.08)), max(sx * W / 2, sx * (W / 2 - 0.08)), sill, belt + 0.05, b0, c0 - 0.1)
    m.box(paint, -W / 2, W / 2, sill, belt + 0.05, c0 - 0.18, c0 - 0.1)
    m.box(paint, -W / 2, W / 2, sill + 0.15, belt + 0.05, b0 - 0.02, b0 + 0.06)  # tailgate
    grille(m, W * 0.8, sill + 0.15, belt - 0.05, hl - 0.05)
    m.box("na_chrome", -W / 2, W / 2, sill - 0.1, sill + 0.12, hl - 0.05, hl + 0.1)
    m.box("na_chrome", -W / 2, W / 2, sill - 0.1, sill + 0.08, -hl - 0.08, -hl + 0.02)
    lamps(m, W, belt - 0.35, hl - 0.04, -hl - 0.03, head=0.2, tail=0.35, inset=0.08)
    wheels(m, W - 0.02, (-hl + 1.25, hl - 1.15), r, 0.3)


def emergency_bar(m, W, y, z, colours=("red_paint", "blue_paint")):
    m.box("paint_black", -W / 2, W / 2, y, y + 0.04, z - 0.15, z + 0.15)
    m.box(colours[0], -W / 2, -0.05, y + 0.04, y + 0.14, z - 0.12, z + 0.12)
    m.box(colours[1], 0.05, W / 2, y + 0.04, y + 0.14, z - 0.12, z + 0.12)


def conventional_cab(m, W, z_front, H, paint, hood=2.6, cab_len=2.2, sleeper=0.0, stacks=True, sill=1.0):
    """A long-nose conventional truck: the hood with its grille, the cab behind it, a sleeper box behind the cab,
    exhaust stacks and air cleaners, mirrors. Returns the z of the back of the cab or sleeper."""
    c1 = z_front - hood
    c0 = c1 - cab_len
    hw = W / 2 - 0.25
    m.taper(paint, 2 * hw, 2 * hw - 0.3, sill, sill + 1.25, c1, z_front, c1, z_front - 0.15)  # hood
    m.box("na_chrome", -0.75, 0.75, sill + 0.05, sill + 1.15, z_front - 0.02, z_front + 0.04)  # grille
    m.box("na_chrome", -W / 2 + 0.05, W / 2 - 0.05, sill - 0.45, sill - 0.05, z_front, z_front + 0.25)  # bumper
    for sx in (-1, 1):
        m.box(paint, sx * (W / 2 - 0.2) - 0.25, sx * (W / 2 - 0.2) + 0.25, sill - 0.1, sill + 0.35, z_front - 1.3, z_front - 0.1)  # fenders
        m.box("light_head", sx * (W / 2 - 0.35) - 0.15, sx * (W / 2 - 0.35) + 0.15, sill + 0.2, sill + 0.35, z_front - 0.12, z_front - 0.08)
    m.box(paint, -W / 2 + 0.05, W / 2 - 0.05, sill, H - 0.15, c0, c1)
    m.taper(paint, W - 0.1, W - 0.3, H - 0.15, H, c0, c1, c0 + 0.05, c1 - 0.2)
    m.box("glass", -W / 2 + 0.15, W / 2 - 0.15, sill + 1.35, H - 0.3, c1 - 0.02, c1 + 0.03)
    side_boxes(m, "glass", W - 0.08, sill + 1.35, H - 0.35, c0 + 0.5, c1 - 0.15, proud=0.015)
    back = c0
    if sleeper:
        m.box(paint, -W / 2 + 0.05, W / 2 - 0.05, sill, H + 0.5, c0 - sleeper, c0)
        m.taper(paint, W - 0.1, W - 0.4, H, H + 0.6, c0 - 0.2, c1, c0 - 0.1, c1 - 0.8)  # roof fairing over cab and sleeper
        back = c0 - sleeper
    if stacks:
        for sx in (-1, 1):
            m.tube("na_chrome", (sx * (W / 2 - 0.1), sill, back + 0.2), (sx * (W / 2 - 0.1), H + 0.9, back + 0.2), 0.08, 0.08, seg=8)
    for sx in (-1, 1):
        m.box("paint_black", sx * (W / 2 + 0.05) - 0.04, sx * (W / 2 + 0.05) + 0.04, sill + 1.3, sill + 1.9, c1 - 0.2, c1 - 0.05)  # mirrors
        m.box("paint_grey", sx * (W / 2 - 0.25) - 0.25, sx * (W / 2 - 0.25) + 0.25, sill - 0.3, sill + 0.15, c0, c1 - 0.2)  # fuel tanks under the cab
    return back


def flat_cab(m, W, z_front, H, paint, length=2.6, sill=0.8):
    """A cab-forward custom cab (fire apparatus): a flat front, a raised crew roof, a big windscreen."""
    c0 = z_front - length
    m.box(paint, -W / 2, W / 2, sill, H, c0, z_front)
    m.box("glass", -W / 2 + 0.12, W / 2 - 0.12, sill + 1.1, H - 0.2, z_front - 0.02, z_front + 0.03)
    m.box("na_chrome", -W / 2 + 0.3, W / 2 - 0.3, sill + 0.15, sill + 0.95, z_front - 0.02, z_front + 0.04)
    m.box("na_chrome", -W / 2, W / 2, sill - 0.35, sill + 0.05, z_front, z_front + 0.3)
    side_boxes(m, "glass", W, sill + 1.2, H - 0.25, c0 + 0.3, z_front - 0.3, proud=0.015)
    lamps(m, W, sill + 0.25, z_front, c0, head=0.18, inset=0.1, front_w=0.35)
    return c0


# Cars.
road("na-compact-sedan", "Compact sedan", "A compact four-door saloon, the region's commuter car.", "car", 190,
     lambda m: sedan(m, 4.6, 1.8, 1.45, "paint_silver", hood=1.15, trunk=0.95),
     seats=5, **petrol(0.075), acc=3.0, brake=3.0, emergency=9.5, power_kw=110, empty=1.3, gross=1.75, price=24_000,
     noise=69, available="1975")
road("na-midsize-sedan", "Mid-size sedan", "A mid-size four-door family saloon with a long hood and a deep trunk.", "car", 200,
     lambda m: sedan(m, 4.9, 1.85, 1.45, "na_rust_red", hood=1.3, trunk=1.05),
     seats=5, **petrol(0.085), acc=3.0, brake=3.0, emergency=9.5, power_kw=150, empty=1.5, gross=1.95, price=30_000,
     noise=69, available="1980")
road("na-crossover", "Crossover SUV", "A compact crossover on a car's platform: a taller hatch with all-wheel drive, the region's best seller since the 2010s.", "car", 190,
     lambda m: two_box(m, 4.65, 1.86, 1.7, "blue_paint", roof="paint_black", hood=1.05, rear_slope=0.35, r=0.36, rails=True),
     seats=5, **petrol(0.085), acc=2.8, brake=3.0, emergency=9.0, power_kw=140, empty=1.6, gross=2.1, price=32_000,
     noise=69, available="2005")
road("na-full-size-suv", "Full-size SUV", "A body-on-frame full-size SUV with three rows of seats and a towing hitch.", "car", 180,
     lambda m: two_box(m, 5.3, 2.05, 1.95, "paint_black", hood=1.35, rear_slope=0.1, r=0.42, belt=1.15, sill=0.5, rails=True),
     seats=8, **petrol(0.13), acc=2.5, brake=2.8, emergency=8.5, power_kw=260, empty=2.6, gross=3.3, price=60_000,
     noise=71, available="1990")
road("na-pickup", "Full-size pickup", "A full-size crew-cab pickup with a short open bed: work truck, family car and tow vehicle in one.", "car", 180,
     lambda m: pickup_body(m, 5.9, 2.05, 1.95, "paint_white"),
     seats=5, cargo_t=0.8, cargo_m3=1.5, cargo_kind="general", **petrol(0.13), acc=2.5, brake=2.8, emergency=8.5, power_kw=290,
     empty=2.3, gross=3.2, price=50_000, noise=72, available="1950")
road("na-minivan", "Minivan", "A front-drive people carrier with sliding side doors and seven seats, for the school run and the road trip.", "car", 180,
     lambda m: two_box(m, 5.2, 2.0, 1.8, "na_siding_beige", hood=0.9, rear_slope=0.15, r=0.36, belt=1.0),
     seats=7, **petrol(0.1), acc=2.6, brake=3.0, emergency=9.0, power_kw=210, empty=2.0, gross=2.6, price=38_000,
     noise=69, available="1984")


def fifties(m):
    """A 1950s two-tone saloon: a long low body, tail fins, a wraparound windscreen and heavy chrome."""
    L, W = 5.4, 2.0
    hl = L / 2
    sedan(m, L, W, 1.5, "na_turquoise", roof="na_cream", hood=1.6, trunk=1.4, r=0.36)
    side_boxes(m, "na_chrome", W, 0.62, 0.66, -hl + 0.2, hl - 0.2, proud=0.012)  # the side spear
    for sx in (-1, 1):
        m.taper("na_turquoise", 0.08, 0.02, 0.88, 1.12, -hl + 0.05, -hl + 1.2, -hl + 0.05, -hl + 0.3, cx=sx * (W / 2 - 0.08))  # fins


def wagon_70s(m):
    L, W = 5.6, 2.0
    hl = L / 2
    two_box(m, L, W, 1.45, "na_cream", hood=1.5, rear_slope=0.05, r=0.36, belt=0.88, sill=0.3, rails=True)
    side_boxes(m, "na_woodgrain", W, 0.45, 0.85, -hl + 0.15, hl - 1.6, proud=0.01)
    side_boxes(m, "na_chrome", W, 0.84, 0.88, -hl + 0.15, hl - 1.6, proud=0.012)


road("na-fifties-sedan", "1950s sedan", "A two-tone saloon of the 1950s: tail fins, a wraparound windscreen and chrome spears, a V8 under a long hood.", "car", 160,
     fifties, seats=6, **petrol(0.16), acc=2.2, brake=2.2, emergency=7.0, power_kw=150, empty=1.75, gross=2.25, price=25_000,
     noise=74, available="1950", discontinued="1966")
road("na-woodgrain-wagon", "Woodgrain station wagon", "A full-size 1970s station wagon with woodgrain sides, a roof rack and a rear-facing third seat.", "car", 170,
     wagon_70s, seats=8, **petrol(0.17), acc=2.2, brake=2.4, emergency=7.5, power_kw=130, empty=2.0, gross=2.6, price=26_000,
     noise=73, available="1965", discontinued="1991")


# Taxis.
def taxi_sedan(m):
    sedan(m, 4.95, 1.85, 1.5, "na_cab_yellow", hood=1.25, trunk=1.05)
    m.box("paint_white", -0.35, 0.35, 1.5, 1.72, -0.55, -0.25)  # the roof sign, blank
    side_boxes(m, "paint_black", 1.85, 0.6, 0.66, -1.6, 1.4, proud=0.01)  # checker band, plain


def taxi_van(m):
    two_box(m, 5.2, 2.0, 1.95, "na_cab_yellow", hood=0.95, rear_slope=0.1, r=0.36, belt=1.05)
    m.box("paint_white", -0.35, 0.35, 1.95, 2.15, 0.0, 0.3)
    m.box("paint_grey", -0.6, 0.6, 0.35, 0.45, -2.75, -2.6)  # the ramp folded at the back


road("na-taxi-sedan", "Yellow cab", "A hybrid saloon in taxi yellow with a roof sign, hailed at the kerb.", "taxi", 180, taxi_sedan,
     seats=4, primary="petrol", per_km=0.05, range_km=900, secondary="battery", s_km=0.0, s_range=2.0, powertrain="parallel",
     co2=115, nox=0.02, pm=1, acc=2.8, brake=3.0, emergency=9.0, power_kw=150, empty=1.6, gross=2.0, price=33_000, noise=67,
     life_y=6, life_km=600_000, maint_km=0.06, age_share=0.3, available="2005")
road("na-taxi-minivan", "Accessible yellow cab", "A minivan cab in taxi yellow with a rear ramp for a wheelchair.", "taxi", 170, taxi_van,
     seats=5, wheelchair=1, **petrol(0.1), acc=2.5, brake=3.0, emergency=9.0, power_kw=210, empty=2.1, gross=2.7, price=45_000,
     noise=69, life_y=6, life_km=500_000, age_share=0.3, available="2012")


def cruiser(m):
    """A V-twin cruiser motorcycle: low seat, long forks raked out front, chrome, saddlebags."""
    L = 2.4
    hl = L / 2
    spin_wheel(m, "tyre", 0, 0.33, hl - 0.38, 0.33, 0.13)
    spin_wheel(m, "tyre", 0, 0.33, -hl + 0.4, 0.33, 0.18)
    m.beam("na_chrome", (0, 0.35, hl - 0.38), (0, 1.0, hl - 0.85), 0.07)  # forks
    m.box("paint_black", -0.16, 0.16, 0.4, 0.62, -0.5, 0.45)  # frame and engine
    m.box("na_chrome", -0.2, 0.2, 0.3, 0.6, -0.1, 0.35)  # the V-twin
    m.taper("na_rust_red", 0.32, 0.26, 0.62, 0.82, 0.05, 0.6, 0.1, 0.55)  # tank
    m.box("paint_black", -0.2, 0.2, 0.62, 0.72, -0.55, 0.05)  # seat
    m.beam("na_chrome", (-0.4, 1.05, hl - 0.85), (0.4, 1.05, hl - 0.85), 0.04)  # bars
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.3 - 0.1, sx * 0.3 + 0.1, 0.45, 0.8, -hl + 0.3, -hl + 0.85)  # saddlebags
        m.tube("na_chrome", (sx * 0.22, 0.3, 0.2), (sx * 0.22, 0.35, -hl + 0.1), 0.05, 0.05, seg=6)  # pipes
    m.box("light_head", -0.1, 0.1, 0.95, 1.08, hl - 0.75, hl - 0.65)


road("na-cruiser-motorcycle", "Cruiser motorcycle", "A V-twin cruiser motorbike with a low seat, raked forks and saddlebags.", "motorcycle", 170, cruiser,
     seats=2, doors=1, **petrol(0.055, 300), acc=3.5, brake=3.0, emergency=8.0, power_kw=65, empty=0.32, gross=0.5, axles=2,
     turn=3.0, price=18_000, noise=80, life_y=15, life_km=150_000, available="1950")


# Vans.
def postal_van(m):
    """A right-hand-drive postal delivery van: a short hood, a tall square body, the driver's sliding door on the kerb side."""
    L, W, H = 4.5, 2.0, 2.3
    hl = L / 2
    m.box("paint_white", -W / 2, W / 2, 0.35, 1.05, hl - 0.95, hl - 0.05)  # hood
    m.box("paint_white", -W / 2, W / 2, 0.35, H, -hl, hl - 0.95)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.15, H - 0.2, hl - 0.97, hl - 0.92)
    m.box("glass", -W / 2 - 0.01, -W / 2 + 0.03, 1.15, H - 0.25, hl - 1.9, hl - 1.05)  # the open kerb-side door, right (-x)
    side_boxes(m, "red_paint", W, 0.9, 1.0, -hl + 0.05, hl - 1.0, proud=0.01)
    side_boxes(m, "blue_paint", W, 0.8, 0.9, -hl + 0.05, hl - 1.0, proud=0.01)
    grille(m, 1.0, 0.5, 0.9, hl - 0.05, mat="paint_black")
    lamps(m, W, 0.75, hl - 0.05, -hl, head=0.15, inset=0.12)
    wheels(m, W - 0.04, (-hl + 0.9, hl - 0.75), 0.33, 0.21)


def cargo_van(m):
    L, W, H = 6.0, 2.03, 2.7
    hl = L / 2
    m.taper("paint_white", W, W - 0.05, 0.4, 1.15, hl - 1.2, hl, hl - 1.2, hl - 0.1)
    m.taper("paint_white", W, W - 0.08, 0.4, H, -hl, hl - 1.2, -hl + 0.02, hl - 1.65)
    m.taper("glass", W - 0.08, W - 0.2, 1.15, H - 0.2, hl - 1.25, hl - 1.15, hl - 1.6, hl - 1.55)
    grille(m, 1.2, 0.55, 1.0, hl, mat="paint_black")
    m.box("paint_black", -W / 2, W / 2, 0.4, 0.55, hl - 0.03, hl + 0.06)
    lamps(m, W, 0.85, hl, -hl, head=0.15)
    side_boxes(m, "paint_black", W, 0.4, 2.3, -1.2, -1.15, proud=0.008)  # the sliding door's seam
    wheels(m, W - 0.04, (-hl + 1.2, hl - 0.9), 0.38, 0.24)


def step_van(m):
    """A walk-in step van: a short snout, a tall square body with the driver standing, a roll-up door at the back."""
    L, W, H = 7.3, 2.4, 3.1
    hl = L / 2
    m.box("na_wrap", -W / 2 + 0.2, W / 2 - 0.2, 0.55, 1.2, hl - 0.6, hl)  # snout
    m.box("na_wrap", -W / 2, W / 2, 0.55, H, -hl, hl - 0.6)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.4, H - 0.35, hl - 0.62, hl - 0.57)
    m.box("paint_black", -W / 2 - 0.01, -W / 2 + 0.03, 0.4, H - 0.3, hl - 1.6, hl - 0.75)  # the open door (right, kerb side)
    m.box("paint_black", W / 2 - 0.03, W / 2 + 0.01, 0.4, H - 0.3, hl - 1.6, hl - 0.75)
    m.box("paint_grey", -W / 2 + 0.2, W / 2 - 0.2, 0.6, H - 0.2, -hl - 0.02, -hl + 0.02)  # roll-up door
    grille(m, 1.0, 0.6, 1.1, hl, mat="paint_black")
    lamps(m, W - 0.4, 0.9, hl, -hl - 0.01)
    wheels(m, W - 0.1, (-hl + 1.8, hl - 1.1), 0.44, 0.27)


road("na-postal-van", "Postal delivery van", "A small right-hand-drive postal van in white with a red and blue band, the carrier reaching the kerbside mailboxes from the seat.", "van", 110, postal_van,
     seats=1, cargo_t=0.5, cargo_m3=3.5, cargo_kind="mail", **petrol(0.12, 400), acc=1.8, brake=2.5, emergency=7.5, power_kw=70,
     empty=1.4, gross=2.3, price=30_000, noise=72, life_y=25, life_km=300_000, available="1987")
road("na-cargo-van", "Full-size cargo van", "A high-roof full-size van for trades and parcels.", "van", 150, cargo_van,
     seats=2, cargo_t=1.6, cargo_m3=11.0, cargo_kind="parcels", **diesel(0.11), acc=2.0, brake=2.5, emergency=8.0, power_kw=140,
     empty=2.3, gross=4.0, price=45_000, noise=72, life_y=10, available="1995")
road("na-step-van", "Walk-in step van", "A walk-in parcel van, the driver standing at the wheel, shelves inside and a roll-up door at the back.", "van", 110, step_van,
     seats=1, cargo_t=2.5, cargo_m3=20.0, cargo_kind="parcels", **diesel(0.2, 600), acc=1.5, brake=2.2, emergency=7.0, power_kw=150,
     empty=4.5, gross=7.5, price=70_000, noise=75, life_y=20, available="1950")


# Lorries.
LORRY = dict(seats=1, acc=1.0, brake=2.0, emergency=6.0, noise=79, life_y=15, life_km=1_500_000, maint_km=0.12, maint_y=3_000,
             growth=5, mdbf=80_000, age_share=0.4, turn=11.0, grade=15.0)


def box_truck(m):
    L, W = 10.4, 2.55
    hl = L / 2
    back = conventional_cab(m, W, hl, 2.9, "red_paint", hood=1.9, cab_len=1.8, stacks=False, sill=0.9)
    m.box("paint_grey", -0.5, 0.5, 0.6, 0.95, -hl + 0.3, back)
    m.box("na_wrap", -W / 2, W / 2, 1.05, 3.9, -hl, back - 0.15)  # the 26 ft box
    m.box("paint_grey", -W / 2 + 0.1, W / 2 - 0.1, 1.15, 3.8, -hl - 0.02, -hl + 0.02)
    m.box("paint_grey", -W / 2, W / 2, 0.6, 0.75, -hl - 0.4, -hl)  # the lift gate
    wheels(m, W, (-hl + 2.4, hl - 1.4), 0.5, 0.3)


def tractor_layout(hl, day=False):
    """Where a tractor's axles and kingpin sit: a sleeper on a long wheelbase and tandem drive axles, a day cab
    on a short one with a single drive axle (the doubles' tractor)."""
    if day:
        return (hl - 1.3, hl - 5.3), hl - 5.1
    return (hl - 1.4, hl - 7.0, hl - 8.3), hl - 7.4


def tractor(s, W, hl, paint, day=False):
    """A long-nose tractor in its own section: hood, cab (and sleeper), fifth wheel and its axles."""
    axles, king = tractor_layout(hl, day)
    back = conventional_cab(s, W, hl, 3.25, paint, hood=2.2 if day else 2.3, cab_len=1.7 if day else 2.0,
                            sleeper=0.0 if day else 1.8, sill=1.1)
    s.box("paint_black", -0.5, 0.5, 0.75, 1.15, axles[-1] - 0.7, back)
    s.box("paint_black", -0.8, 0.8, 1.15, 1.25, king - 0.6, king + 0.6)  # fifth wheel
    for sx in (-1, 1):
        s.box("paint_black", sx * (W / 2 - 0.1) - 0.05, sx * (W / 2 - 0.1) + 0.05, 0.3, 1.0, axles[-1] - 0.75, axles[-1] - 0.65)  # mud flaps
    wheels(s, W, axles, 0.53, 0.3)


def semi(m, L, W, paint, trailer):
    """A sleeper tractor and one semi-trailer, hinged at the kingpin over the tractor's drive axles; the trailer's
    front 0.9 m ahead of its kingpin, its tandem near the back."""
    hl = L / 2
    t_axles, king = tractor_layout(hl)
    r_axles = (-hl + 2.4, -hl + 1.15)
    tr, tl = split(m, [king], [list(t_axles), list(r_axles)])
    tractor(tr, W, hl, paint)
    trailer(tl, king + 0.9, -hl)
    wheels(tl, W, r_axles, 0.5, 0.3)


def dry_van(s, z1, z0, W=2.6, mat="na_wrap"):
    s.box(mat, -W / 2, W / 2, 1.25, 4.1, z0, z1)
    s.box("paint_grey", -W / 2, W / 2, 1.05, 1.25, z0, z1)
    for k in range(1, 12):  # the van's posts
        z = z0 + (z1 - z0) * k / 12
        side_boxes(s, "paint_silver", W, 1.3, 4.05, z - 0.03, z + 0.03, proud=0.01)
    s.box("paint_grey", -0.3, 0.3, 0.3, 1.05, z1 - 4.0, z1 - 3.8)  # landing gear
    s.box("paint_silver", -W / 2 + 0.1, W / 2 - 0.1, 1.3, 4.0, z0 - 0.02, z0 + 0.02)


def flatbed(s, z1, z0, W=2.6):
    s.box("paint_black", -W / 2, W / 2, 1.2, 1.5, z0, z1)
    s.box("na_rust_red", -W / 2 + 0.05, W / 2 - 0.05, 1.5, 1.6, z0, z1)
    s.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 1.6, 2.9, z1 - 0.15, z1)  # headboard
    node = s.child("load-50", (0.0, 0.0, 0.0))  # steel beams strapped down, shown once half loaded (#944)
    for k in range(3):
        node.box("paint_grey", -W / 2 + 0.25, W / 2 - 0.25, 1.6 + k * 0.32, 1.88 + k * 0.32, z0 + 1.0, z1 - 1.0)


def tanker(s, z1, z0, W=2.5):
    cy, R = 2.35, 1.05
    s.tube("aluminium", (0, cy, z0 + 0.2), (0, cy, z1 - 0.2), R, R, seg=12)
    for z, sgn in ((z0 + 0.2, -1), (z1 - 0.2, 1)):
        s.tube("aluminium", (0, cy, z), (0, cy, z + sgn * 0.3), R, R * 0.6, seg=12)
    s.box("paint_grey", -0.4, 0.4, cy + R - 0.1, cy + R + 0.12, z0 + 1.0, z1 - 1.0)  # walkway and hatches
    s.box("paint_black", -0.5, 0.5, 1.0, 1.35, z0, z1)
    s.box("paint_grey", -0.3, 0.3, 0.3, 1.1, z1 - 3.2, z1 - 3.0)


road("na-box-truck", "Box truck", "A medium-duty conventional truck with a 26 ft box and a lift gate, for furniture and city deliveries.", "lorry", 110, box_truck,
     **dict(LORRY, cargo_t=5.0, cargo_m3=45.0, cargo_kind="general", loading=30, power_kw=200, empty=7.0, gross=12.0,
            price=95_000, **diesel(0.28, 900)), available="1960")


def flatbed_semi(m):
    semi(m, 21.5, 2.6, "blue_paint", lambda s, z1, z0: flatbed(s, z1, z0))


def semi_van(m):
    semi(m, 22.6, 2.6, "paint_white", lambda s, z1, z0: dry_van(s, z1, z0))


def tanker_semi(m):
    semi(m, 20.6, 2.6, "paint_navy", lambda s, z1, z0: tanker(s, z1, z0))


def doubles(m):
    """A day-cab tractor with two 28 ft trailers joined by a converter dolly: the region's parcel and freight doubles."""
    L, W = 22.2, 2.6
    hl = L / 2
    t_axles, king1 = tractor_layout(hl, day=True)
    pup = 8.5
    rear1 = king1 + 0.9 - pup
    king2 = rear1 - 1.0 - 0.9  # the second trailer's kingpin, over the dolly's axle
    # The dolly hangs from a hook at the first trailer's tail and trails on its drawbar (#1531): the hinge is at
    # the hook, so the dolly's axle follows the first trailer round a corner rather than swinging out with its tail.
    hook = rear1 - 0.2
    tr, t1, t2 = split(m, [king1, hook], [list(t_axles), [rear1 + 1.0], [king2, -hl + 1.0]])
    tractor(tr, W, hl, "red_paint", day=True)
    dry_van(t1, king1 + 0.9, rear1)
    wheels(t1, W, (rear1 + 1.0,), 0.5, 0.3)
    t1.box("paint_black", -0.15, 0.15, 0.5, 0.8, hook, rear1)  # the hook
    t2.box("paint_black", -0.1, 0.1, 0.5, 0.9, king2, hook)  # the dolly's drawbar
    t2.box("paint_black", -0.8, 0.8, 0.9, 1.05, king2 - 0.6, king2 + 0.6)  # the dolly's fifth wheel
    dry_van(t2, king2 + 0.9, -hl)
    wheels(t2, W, (king2, -hl + 1.0), 0.5, 0.3)


SEMI = dict(LORRY, acc=0.7, brake=1.8, emergency=5.5, power_kw=340, axles=5, turn=13.5, grade=12.0, price=170_000, noise=81)
road("na-flatbed-semi", "Flatbed semi", "A long-nose tractor and a 48 ft flatbed, steel beams strapped down.", "lorry", 105, flatbed_semi,
     **dict(SEMI, cargo_t=22.0, cargo_m3=60.0, cargo_kind="general", loading=40, empty=13.5, gross=36.3, **diesel(0.36, 2000)), available="1950")
road("na-semi-van", "Sleeper semi with dry van", "A long-nose sleeper tractor and a 53 ft dry van: the region's long-haul truck, 80 000 lb gross.", "lorry", 105, semi_van,
     **dict(SEMI, cargo_t=20.0, cargo_m3=110.0, cargo_kind="general", loading=45, empty=15.5, gross=36.3, **diesel(0.36, 2400)), available="1990")
road("na-doubles", "Doubles", "A day-cab tractor pulling two 28 ft trailers on a converter dolly, the parcel and freight carriers' doubles.", "lorry", 105, doubles,
     **dict(SEMI, axles=5, cargo_t=18.0, cargo_m3=100.0, cargo_kind="parcels", loading=40, empty=14.0, gross=36.3, **diesel(0.37, 1600)), available="1960")
road("na-tanker-semi", "Fuel tanker semi", "A tractor and a 9 000 US gallon aluminium fuel tank trailer for filling stations.", "lorry", 105, tanker_semi,
     **dict(SEMI, cargo_t=26.0, cargo_m3=34.0, cargo_kind="liquid", loading=35, empty=12.0, gross=36.3, **diesel(0.36, 1600)), available="1955")

# Livestock (#1365): role "other" and cargo_kind "livestock", so ordinary goods never ride in them. Sourced: the 53 ft
# trailer's 55,000 lb of fat cattle (25 t; Texas A&M, mct.tamu.edu/?p=121) and the 80,000 lb gross. The 40 ft trailer became legal in
# 1958 according to a hobby forum only (forum.trains.com). Estimates: the rest, the straight truck and its dates included. The real
# trailers load over a yard's chute; here they have the ramp of every livestock lorry, since the game loads them at the kerb.
STOCK_BODY = dict(body="aluminium", frame="paint_silver", roof="paint_silver")


def stock_truck_cab(m, W, z0, z1, H):
    conventional_cab(m, W, z1, H, "na_barn_red", hood=1.9, cab_len=1.8, stacks=False, sill=0.9)


def day_cab(m, W, z0, z1, H):
    conventional_cab(m, W, z1, H, "red_paint", hood=2.2, cab_len=1.7, sill=1.1)


def possum_belly(s, z1, z0, W=2.59):
    """A drop-centre livestock trailer: two decks over the kingpin, two in the belly slung low between the axles, two over
    the tandem, filled from the front; each stretch as much of the load as its floor is of the whole."""
    H, nose, tail = 4.11, z1 - 3.1, z0 + 3.4
    a, b = 3.1 / (z1 - z0), 1 - 3.4 / (z1 - z0)
    slatted_body(s, W, nose, z1, 1.26, H, STOCK_BODY, decks=2, pens=1, animal="cattle", part=(0.0, a))
    slatted_body(s, W, tail, nose, 0.5, H, STOCK_BODY, decks=2, pens=3, part=(a, b))
    slatted_body(s, W, z0 + 0.1, tail, 1.15, H, STOCK_BODY, decks=2, pens=1, ramp=True, part=(b, 1.0))
    tail_ramp(s, W, z0, 1.15, H - 0.1, STOCK_BODY)


road("na-stock-truck", "Stock truck", "A straight truck with a slatted stock rack and a ramp at its back, taking a farm's cattle to the sale barn, 5 tonnes.", "other", 90,
     livestock_rigid(L=9.6, W=2.45, H=3.1, liv=dict(body="na_barn_red", frame="paint_black"), pens=2, floor=1.05, cab_length=3.7, cab_height=2.75,
                     axles=(-4.8 + 2.0, 4.8 - 1.4), cab_build=stock_truck_cab, roof=False),
     **dict(LORRY, cargo_t=5.0, cargo_m3=26.0, cargo_kind="livestock", loading=20, power_kw=170, empty=6.2, gross=11.8,
            price=80_000, **diesel(0.27, 800)), available="1935")
road("na-livestock-semi", "Livestock semi, 40 ft", "A day-cab tractor and a 40 ft slatted aluminium trailer with two decks of cattle, 18 tonnes, as ran from the feedlots from about 1960.", "other", 105,
     livestock_artic(L=16.4, W=2.5, H=4.1, liv=STOCK_BODY, decks=2, pens=4, floor=1.15, cab_length=3.9, cab_height=3.0, front=4.2, kingpin=11.3,
                     tractor_axles=(8.2 - 1.3, 8.2 - 5.3), trailer_axles=(-8.2 + 2.4, -8.2 + 1.15), wheel=0.5, cab_build=day_cab),
     **dict(SEMI, axles=4, turn=12.0, cargo_t=18.0, cargo_m3=80.0, cargo_kind="livestock", loading=40, power_kw=220, empty=12.5, gross=31.0,
            price=130_000, **diesel(0.36, 1600)), available="1960")
road("na-livestock-semi-53", "Livestock semi, 53 ft", "A sleeper tractor and a 53 ft aluminium trailer whose floor drops into a belly between its axles, two decks all along, 55 000 lb of fat cattle.", "other", 105,
     lambda m: semi(m, 22.7, 2.59, "livery_maroon", possum_belly),
     # The 25 t it hauls leaves 11.3 t for truck and trailer within 80,000 lb: a light pair, as livestock hauliers run.
     **dict(SEMI, cargo_t=25.0, cargo_m3=130.0, cargo_kind="livestock", loading=50, empty=11.3, gross=36.3, price=230_000, **diesel(0.36, 2200)), available="1990")


# Service vehicles.
def garbage_truck(m):
    """A front-loader refuse truck: the cab forward, the forks raised over the cab, a tall body."""
    L, W = 10.0, 2.55
    hl = L / 2
    c0 = flat_cab(m, W, hl, 3.0, "paint_white", length=2.2, sill=0.8)
    m.taper("awning_green", W, W - 0.2, 0.9, 3.7, -hl, c0 - 0.1, -hl + 0.3, c0 - 0.1)
    for sx in (-1, 1):
        m.beam("paint_grey", (sx * (W / 2 - 0.1), 3.7, c0 - 0.5), (sx * (W / 2 - 0.1), 3.9, hl + 0.2), 0.15)  # the arms over the cab
        m.box("paint_grey", sx * (W / 2 - 0.4) - 0.1, sx * (W / 2 - 0.4) + 0.1, 3.1, 3.25, hl + 0.2, hl + 1.0)  # forks
    m.box("paint_grey", -W / 2, W / 2, 0.9, 1.1, -hl, c0)
    wheels(m, W, (-hl + 2.0, -hl + 3.3, hl - 1.3), 0.5, 0.3)


def fire_pumper(m):
    """A custom-cab pumper: a crew cab, the pump panel behind it, compartments with roll-up doors, a ladder on
    the roof, the hose bed at the back; red with a white roof and a light bar."""
    L, W = 10.4, 2.6
    hl = L / 2
    c0 = flat_cab(m, W, hl, 3.1, "na_fire_red", length=3.0, sill=0.85)
    m.box("paint_white", -W / 2, W / 2, 3.1, 3.15, c0, hl)
    emergency_bar(m, W - 0.3, 3.15, hl - 0.3, ("red_paint", "red_paint"))
    m.box("na_chrome", -W / 2, W / 2, 1.0, 2.8, c0 - 1.0, c0)  # the pump panel
    m.box("na_fire_red", -W / 2, W / 2, 0.85, 2.9, -hl, c0 - 1.0)
    for k in range(3):  # compartment doors
        z0 = -hl + 0.3 + k * (c0 - 1.3 + hl) / 3
        side_boxes(m, "na_chrome", W, 1.1, 2.7, z0, z0 + (c0 - 1.3 + hl) / 3 - 0.15, proud=0.012)
    for sx in (-1, 1):
        m.box("aluminium", sx * 0.6 - 0.05, sx * 0.6 + 0.05, 2.95, 3.05, -hl + 0.3, c0 - 0.2)  # the ladder's rails
    for k in range(10):
        z = -hl + 0.5 + k * 0.62
        m.box("aluminium", -0.6, 0.6, 2.95, 3.02, z - 0.03, z + 0.03)
    m.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 2.7, 2.92, -hl - 0.02, -hl + 1.2)  # hose bed
    wheels(m, W, (-hl + 2.1, hl - 1.6), 0.52, 0.32)


def ladder_tiller(m):
    """A tractor-drawn aerial: a custom-cab tractor and a long trailer carrying a 100 ft aerial ladder, steered at
    the back from a tiller cab."""
    L, W = 17.4, 2.6
    hl = L / 2
    king = hl - 3.6
    tr, tl = split(m, [king], [[hl - 1.4, hl - 4.0], [-hl + 2.4]])
    c0 = flat_cab(tr, W, hl, 3.1, "na_fire_red", length=2.6, sill=0.85)
    emergency_bar(tr, W - 0.3, 3.1, hl - 0.3, ("red_paint", "red_paint"))
    tr.box("paint_black", -0.6, 0.6, 0.7, 1.1, hl - 4.6, c0)
    wheels(tr, W, (hl - 1.4, hl - 4.0), 0.52, 0.32)
    tl.box("na_fire_red", -W / 2, W / 2, 0.9, 2.4, -hl + 1.5, king + 0.5)
    for k in range(5):
        z0 = -hl + 1.8 + k * (king - 1.0 + hl - 1.8) / 5
        side_boxes(tl, "na_chrome", W, 1.1, 2.2, z0, z0 + (king - 1.0 + hl - 1.8) / 5 - 0.12, proud=0.012)
    tl.box("na_chrome", -0.9, 0.9, 2.4, 2.9, king - 1.6, king - 0.2)  # the turntable
    for sx in (-1, 1):  # the ladder, bedded down over the cab and the trailer
        tl.box("aluminium", sx * 0.65 - 0.06, sx * 0.65 + 0.06, 2.9, 3.25, -hl + 0.6, king + 2.4)
    for k in range(22):
        z = -hl + 0.8 + k * 0.75
        tl.box("aluminium", -0.65, 0.65, 3.0, 3.06, z - 0.03, z + 0.03)
    tl.box("na_fire_red", -W / 2 + 0.3, W / 2 - 0.3, 2.4, 3.6, -hl, -hl + 1.5)  # the tiller cab
    tl.box("glass", -W / 2 + 0.35, W / 2 - 0.35, 2.8, 3.5, -hl - 0.02, -hl + 0.02)
    side_boxes(tl, "glass", W - 0.6, 2.8, 3.5, -hl + 0.2, -hl + 1.3, proud=0.015)
    wheels(tl, W, (-hl + 2.4,), 0.52, 0.32)


def police_sedan(m):
    sedan(m, 5.1, 1.9, 1.5, "paint_black", roof="paint_white", hood=1.3, trunk=1.1)
    for sx in (-1, 1):
        m.box("paint_white", sx * 0.95 - 0.02, sx * 0.95 + 0.02, 0.35, 0.88, -1.2, 1.4)  # the white doors of a black-and-white
    emergency_bar(m, 1.3, 1.5, -0.1)
    m.box("paint_black", -0.8, 0.8, 0.35, 0.75, 2.56, 2.72)  # push bumper


def police_suv(m):
    two_box(m, 5.05, 2.0, 1.78, "paint_white", hood=1.05, rear_slope=0.3, r=0.38)
    side_boxes(m, "paint_navy", 2.0, 0.6, 0.95, -2.3, 2.0, proud=0.01)
    emergency_bar(m, 1.4, 1.78, 0.0)
    m.box("paint_black", -0.85, 0.85, 0.4, 0.9, 2.52, 2.68)


def ambulance(m):
    """A Type I ambulance: a heavy pickup's conventional cab and chassis carrying a square patient module."""
    L, W = 7.0, 2.4
    hl = L / 2
    back = conventional_cab(m, 2.1, hl, 2.55, "paint_white", hood=1.4, cab_len=1.6, stacks=False, sill=0.75)
    m.box("paint_white", -W / 2, W / 2, 0.75, 2.9, -hl, back)  # the module
    side_boxes(m, "red_paint", W, 1.3, 1.55, -hl + 0.05, back - 0.05, proud=0.01)
    side_boxes(m, "red_paint", W, 2.5, 2.6, -hl + 0.05, back - 0.05, proud=0.01)
    for sx in (-1, 1):
        for z in (back + 0.02, -hl - 0.02):  # warning lamps at the module's corners
            m.box("red_paint", sx * (W / 2 - 0.2) - 0.15, sx * (W / 2 - 0.2) + 0.15, 2.7, 2.85, z - 0.02, z + 0.02)
    m.box("paint_grey", -0.6, 0.6, 0.9, 2.6, -hl - 0.03, -hl + 0.01)  # the rear doors
    wheels(m, W, (-hl + 1.5, hl - 0.9), 0.42, 0.3)


def tow_truck(m):
    L, W = 7.5, 2.5
    hl = L / 2
    back = conventional_cab(m, W, hl, 2.7, "paint_white", hood=1.8, cab_len=1.7, stacks=False, sill=0.9)
    emergency_bar(m, 1.5, 2.7, back + 0.6, ("na_signal_yellow", "na_signal_yellow"))
    m.box("paint_grey", -W / 2, W / 2, 0.8, 1.5, -hl + 0.8, back)  # body boxes
    m.box("paint_black", -0.2, 0.2, 1.5, 3.2, -hl + 1.6, -hl + 1.9)  # the boom's mast
    m.beam("na_signal_yellow", (0, 3.0, -hl + 1.8), (0, 2.4, -hl - 0.4), 0.2)  # the boom
    m.box("paint_black", -1.0, 1.0, 0.35, 0.55, -hl - 0.8, -hl - 0.4)  # the wheel lift
    wheels(m, W, (-hl + 1.6, hl - 1.2), 0.5, 0.3)


def snowplow(m):
    L, W = 10.0, 2.55
    hl = L / 2
    back = conventional_cab(m, W, hl - 1.0, 3.0, "paint_orange", hood=2.0, cab_len=1.9, stacks=True, sill=1.0)
    m.taper("paint_orange", W, W + 0.2, 1.4, 3.0, -hl + 0.3, back - 0.2, -hl + 0.1, back - 0.2)  # dump body and spreader
    m.box("paint_black", -0.5, 0.5, 0.7, 1.1, -hl + 0.2, back)
    m.taper("paint_orange", 3.2, 3.2, 0.15, 1.25, hl - 0.6, hl - 0.4, hl - 0.25, hl)  # the plough, angled blade
    m.beam("paint_grey", (-1.0, 0.8, hl - 1.0), (-1.0, 0.8, hl - 0.5), 0.12)
    m.beam("paint_grey", (1.0, 0.8, hl - 1.0), (1.0, 0.8, hl - 0.5), 0.12)
    m.box("paint_orange", -W / 2 - 1.1, -W / 2 - 0.1, 0.3, 1.0, -0.5, 1.5)  # the wing plough on the right side (-x)
    emergency_bar(m, 1.5, 3.0, back + 0.7, ("na_signal_yellow", "na_signal_yellow"))
    wheels(m, W, (-hl + 1.4, -hl + 2.7, hl - 2.4), 0.52, 0.3)


SERVICE = dict(LORRY, seats=2, loading=10)
road("na-garbage-truck", "Front-loader garbage truck", "A front-loader refuse truck lifting dumpsters over its cab on two forks.", "refuse", 90, garbage_truck,
     **dict(SERVICE, seats=1, crew=1, cargo_t=12.0, cargo_m3=30.0, cargo_kind="refuse", power_kw=280, empty=15.0, gross=29.0,
            axles=3, price=320_000, **diesel(0.8, 300)), available="1970")
road("na-fire-pumper", "Fire engine", "A custom-cab pumper in red and chrome: the crew cab, a pump panel, compartments, a ladder on the roof and a hose bed.", "fire", 120, fire_pumper,
     **dict(SERVICE, seats=6, cargo_t=3.0, cargo_m3=3.0, cargo_kind="water", power_kw=370, empty=16.0, gross=20.0, price=650_000,
            life_y=20, life_km=250_000, mdbf=15_000, **diesel(0.45, 500)), available="1960")
road("na-ladder-tiller", "Tractor-drawn aerial", "A tractor-drawn 100 ft aerial ladder, steered at the back from its tiller cab, for the tight streets of old downtowns.", "fire", 100, ladder_tiller,
     **dict(SERVICE, seats=6, power_kw=370, empty=26.0, gross=29.0, axles=3, turn=10.0, price=1_300_000, life_y=20,
            life_km=250_000, mdbf=15_000, **diesel(0.55, 400)), available="1935")
road("na-police-sedan", "Police cruiser", "A black-and-white police saloon with a light bar and a push bumper.", "police", 220, police_sedan,
     seats=3, crew=2, **petrol(0.12), acc=3.5, brake=3.5, emergency=9.5, power_kw=220, empty=1.9, gross=2.4, price=45_000,
     noise=72, life_y=5, life_km=200_000, age_share=0.3, available="1955")
road("na-police-suv", "Police utility vehicle", "A white police SUV with a navy band, a light bar and a push bumper.", "police", 210, police_suv,
     seats=3, crew=2, **petrol(0.13), acc=3.2, brake=3.5, emergency=9.0, power_kw=240, empty=2.2, gross=2.8, price=50_000,
     noise=72, life_y=5, life_km=200_000, age_share=0.3, available="2012")
road("na-ambulance", "Ambulance", "A Type I ambulance: a square patient module on a heavy pickup's chassis, white with red bands.", "ambulance", 140, ambulance,
     seats=2, crew=2, wheelchair=1, **diesel(0.2, 700), acc=2.0, brake=2.5, emergency=7.5, power_kw=250, empty=5.0, gross=6.6,
     price=230_000, noise=74, life_y=8, life_km=300_000, available="1975")
road("na-tow-truck", "Tow truck", "A wrecker with a boom and a wheel lift, its amber lights flashing.", "other", 110, tow_truck,
     **dict(SERVICE, power_kw=220, empty=7.0, gross=11.0, price=120_000, **diesel(0.3, 700)), available="1950")
road("na-snowplow", "Snowplough truck", "A dump truck with a front plough, a side wing and a salt spreader, clearing highways through the winter.", "other", 90, snowplow,
     **dict(SERVICE, power_kw=280, cargo_t=10.0, cargo_m3=8.0, cargo_kind="bulk", empty=13.0, gross=30.0, axles=3, price=260_000,
            **diesel(0.6, 400)), available="1950")


# --- Buses -----------------------------------------------------------------------------

def school_bus(m, flat=False):
    """A school bus: a conventional hood (or a flat front), yellow, black rub rails, the stop arm on the left side,
    the emergency door at the back, a row of small windows."""
    L, W, H = 12.2, 2.44, 3.1 if not flat else 3.2
    hl = L / 2
    yellow = "na_school_yellow"
    if flat:
        zb = hl
        m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.3, H - 0.4, hl - 0.02, hl + 0.02)
        m.box("paint_black", -W / 2, W / 2, 0.45, 0.7, hl, hl + 0.2)
    else:
        zb = hl - 1.7
        m.taper(yellow, 2.0, 1.8, 0.55, 1.55, zb, hl - 0.1, zb, hl - 0.3)  # the hood
        m.box("paint_black", -0.6, 0.6, 0.65, 1.45, hl - 0.12, hl - 0.06)  # grille
        m.box("paint_black", -W / 2, W / 2, 0.45, 0.7, hl - 0.1, hl + 0.1)
        for sx in (-1, 1):
            m.box(yellow, sx * 0.95 - 0.25, sx * 0.95 + 0.25, 0.6, 1.0, hl - 1.5, hl - 0.25)  # fenders
            m.box("light_head", sx * 0.8 - 0.12, sx * 0.8 + 0.12, 1.1, 1.3, hl - 0.12, hl - 0.08)
        m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.7, H - 0.35, zb - 0.02, zb + 0.02)
    m.box(yellow, -W / 2, W / 2, 0.55, H - 0.12, -hl, zb)
    m.taper("paint_white", W, W - 0.3, H - 0.12, H, -hl, zb, -hl + 0.1, zb - 0.1)  # the white roof
    for y in (1.0, 1.25, 1.6):  # black rub rails
        side_boxes(m, "paint_black", W, y, y + 0.06, -hl + 0.05, zb - 0.05, proud=0.012)
    window_row(m, W, -hl + 1.2, zb - 1.3, 1.85, H - 0.5, [], pane=0.8)
    m.box("glass", -W / 2 - 0.01, -W / 2 + 0.02, 0.6, H - 0.5, zb - 1.15, zb - 0.25)  # the entrance door, on the right (-x)
    for sx in (-1, 1):  # the eight-lamp warning system front and back
        for z in (zb + 0.02, -hl - 0.02):
            m.box("red_paint", sx * 0.9 - 0.12, sx * 0.9 + 0.12, H - 0.35, H - 0.15, z - 0.02, z + 0.02)
            m.box("na_signal_yellow", sx * 0.6 - 0.1, sx * 0.6 + 0.1, H - 0.33, H - 0.17, z - 0.02, z + 0.02)
    m.box("red_paint", W / 2 + 0.01, W / 2 + 0.05, 1.5, 1.95, zb - 2.2, zb - 1.75)  # the stop arm, folded on the driver's side (+x)
    m.box("paint_grey", -0.55, 0.55, 0.9, H - 0.4, -hl - 0.03, -hl + 0.01)  # emergency door
    m.box("glass", -0.45, 0.45, 1.9, H - 0.5, -hl - 0.04, -hl + 0.0)
    wheels(m, W, (-hl + 3.0, hl - (1.2 if not flat else 2.0)), 0.5, 0.3)


def bike_rack(m, z_front, W=2.0):
    m.box("paint_black", -W / 2 + 0.3, W / 2 - 0.3, 0.55, 0.62, z_front, z_front + 0.55)
    for sx in (-0.6, 0.0, 0.6):
        m.box("paint_black", sx - 0.03, sx + 0.03, 0.62, 1.15, z_front + 0.25, z_front + 0.5)


def transit_bus(m, L=12.2, articulated=False, paint="paint_white", band="na_sign_blue"):
    low_floor_bus(m, L, dict(body=paint, lower=band), side=-1, articulated=articulated, W=2.59, H=3.2, n_doors=2)
    hl = L / 2
    front = m.children[0][2] if articulated else m
    front.box("paint_grey", -0.9, 0.9, 3.2, 3.45, hl - 4.0, hl - 1.5)  # roof HVAC pod
    bike_rack(front, hl)


def trolleybus_na(m):
    transit_bus(m, 12.2, paint="paint_white", band="livery_red")
    hl = 6.1
    for sx in (-0.3, 0.3):
        m.beam("paint_black", (sx, 3.45, hl - 3.5), (sx * 1.4, 5.3, -hl + 0.5), 0.06)  # the two trolley poles
    m.box("paint_grey", -0.8, 0.8, 3.2, 3.5, hl - 4.2, hl - 2.8)


def intercity_coach(m):
    """A 45 ft three-axle intercity coach: high floor over the luggage bays, a raked windscreen, tinted windows."""
    L, W, H = 13.7, 2.6, 3.6
    hl = L / 2
    m.taper("paint_silver", W, W - 0.05, 0.4, H, -hl, hl, -hl + 0.05, hl - 0.35)
    m.taper("glass_dark", W - 0.1, W - 0.12, 1.6, H - 0.3, hl - 0.1, hl + 0.01, hl - 0.55, hl - 0.45)
    window_row(m, W, -hl + 0.6, hl - 1.7, 1.75, H - 0.35, [], pane=1.6, mat="glass_dark")
    side_boxes(m, "paint_navy", W, 0.4, 1.55, -hl + 0.05, hl - 0.05, proud=0.008)
    for k in range(4):  # luggage bay doors
        z = -hl + 3.6 + k * 1.9
        side_boxes(m, "paint_grey", W, 0.55, 1.45, z - 0.02, z + 0.02, proud=0.012)
    door(m, -(W / 2 - 0.006), hl - 1.1, 0.9, 0.4, 2.4, leaf="glass_dark")
    lamps(m, W, 0.65, hl, -hl)
    wheels(m, W - 0.04, (-hl + 2.2, -hl + 3.6, hl - 2.5), 0.52, 0.3)


def cutaway(m):
    """A cutaway shuttle: a van's front end and a wider square body behind it, a wheelchair lift at the back."""
    L, W, H = 7.3, 2.3, 3.0
    hl = L / 2
    m.taper("paint_white", 2.0, 1.95, 0.45, 1.15, hl - 1.2, hl, hl - 1.2, hl - 0.1)
    m.taper("glass", 1.9, 1.8, 1.15, 2.2, hl - 1.25, hl - 1.15, hl - 1.6, hl - 1.55)
    m.box("paint_white", -1.0, 1.0, 0.45, 2.3, hl - 1.9, hl - 1.2)
    m.box("paint_white", -W / 2 + 0.02, W / 2 - 0.02, 0.6, H, -hl, hl - 1.9)  # behind its windows, stripe and door (#1712)
    window_row(m, W, -hl + 0.6, hl - 2.6, 1.4, 2.3, [], pane=1.0)
    side_boxes(m, "na_sign_blue", W, 0.6, 1.1, -hl + 0.05, hl - 1.95, proud=0.01)
    door(m, -(W / 2 - 0.006), hl - 2.4, 0.9, 0.55, 2.5)
    m.box("paint_grey", -0.6, 0.6, 0.6, 2.4, -hl - 0.03, -hl + 0.01)
    grille(m, 1.0, 0.55, 1.0, hl, mat="paint_black")
    lamps(m, 2.0, 0.85, hl, -hl)
    wheels(m, W - 0.1, (-hl + 1.6, hl - 0.8), 0.38, 0.25)


BUS = dict(mode="road", crew=1, boarding=2.0, max_units=1, acc=1.2, brake=1.3, emergency=5.0, turn=12.0, grade=15.0,
           life_y=12, life_km=800_000, residual=3, maint_km=0.35, maint_y=3_000, growth=4, mdbf=15_000, age_share=0.4)
road("na-school-bus", "School bus", "A conventional school bus in school-bus yellow with black rub rails, a stop arm and red and amber warning lamps, 72 pupils.", "bus", 90,
     school_bus, **dict(BUS, seats=72, standing=0, doors=1, boarding=3.0, step_free=False, power_kw=180, empty=11.0, gross=14.5,
                        axles=2, price=110_000, life_y=15, **diesel(0.3, 500)), noise=78, available="1950")
road("na-school-bus-flat-front", "Flat-front school bus", "A transit-style school bus with the engine behind a flat front, 84 pupils.", "bus", 90,
     lambda m: school_bus(m, flat=True), **dict(BUS, seats=84, standing=0, doors=1, boarding=3.0, step_free=False, power_kw=200,
                                                 empty=12.0, gross=16.5, axles=2, price=140_000, life_y=15, **diesel(0.32, 500)),
     noise=77, available="1955")
road("na-transit-bus", "Transit bus, 40 ft", "A 40 ft low-floor transit bus with a bike rack at the front and its air conditioning in a pod on the roof.", "bus", 105,
     transit_bus, **dict(BUS, seats=38, standing=40, wheelchair=2, doors=2, step_free=True, power_kw=210, empty=12.5, gross=19.0,
                         axles=2, price=550_000, **diesel(0.55, 600)), noise=76, available="1995")
road("na-articulated-bus", "Articulated bus, 60 ft", "A 60 ft low-floor articulated bus with a bike rack, for the busiest lines and busways.", "bus", 100,
     lambda m: transit_bus(m, 18.3, articulated=True), **dict(BUS, seats=57, standing=60, wheelchair=2, doors=3, step_free=True,
                                                               power_kw=250, empty=18.5, gross=29.0, axles=3, price=850_000,
                                                               **diesel(0.7, 600)), noise=76, available="1995")
road("na-trolleybus", "Trolleybus, 40 ft", "A 40 ft low-floor trolleybus with two trolley poles, for the region's electric bus lines on its hilly cities.", "trolleybus", 90,
     trolleybus_na, **dict(BUS, seats=40, standing=40, wheelchair=2, doors=2, step_free=True, power_kw=200, empty=13.5, gross=20.5,
                           axles=2, price=1_100_000, life_y=18, primary="overhead_wire", per_km=1.9, range_km=0.0,
                           secondary="battery", s_km=1.9, s_range=15.0, powertrain="dual_mode"), noise=68, available="2000")
road("na-intercity-coach", "Intercity coach, 45 ft", "A 45 ft three-axle intercity coach with luggage bays under a high floor, tinted windows and 56 seats.", "coach", 115,
     intercity_coach, **dict(BUS, seats=56, standing=0, wheelchair=1, doors=1, boarding=4.0, power_kw=340, empty=18.0, gross=24.0,
                             axles=3, price=600_000, **diesel(0.36, 1600)), noise=77, available="1985")
road("na-cutaway-shuttle", "Cutaway shuttle", "A cutaway minibus on a van's chassis with a wheelchair lift, for dial-a-ride, hotel and rural services.", "bus", 110,
     cutaway, **dict(BUS, seats=14, standing=0, wheelchair=2, doors=1, boarding=4.0, power_kw=220, empty=5.0, gross=6.6, axles=2,
                     price=95_000, life_y=7, **petrol(0.2, 500)), noise=72, available="1990")


# =============================================================================
# Will it grow? Every growable must fit some plot of each zone group it names,
# under core.rules-north-america or the default rules (an invented map).
# =============================================================================

GROWABLE = ("residential", "commercial", "office", "industrial", "agricultural")
RULESETS = (("north-america", buildings.NA_ZONES), ("default", DEFAULT_ZONES))


def growth(a, w, d, h):
    """For each zone of the model's groups in both rulesets, the share of plot sizes (1 m steps) it grows on,
    as europe_city.growth counts it (attached plots also cut to the model's own width)."""
    result = {}
    for rules, zones in RULESETS:
        for zid, zone in zones.items():
            if zone["group"] not in a["zones"]:
                continue
            f0, f1, d0, d1 = zone["plot"]
            frontages = list(range(f0, f1 + 1))
            if zone["set"][1] < 0.5 and w <= f1:
                frontages.append(w)
            total = ok = 0
            for frontage in frontages:
                for depth in range(d0, d1 + 1):
                    total += 1
                    ok += fits(a, w, d, h, zone, frontage, depth)
            result[f"{rules}:{zid}"] = (zone["group"], ok / total)
    return result


def sign_assets():
    """The road signs as props: each on its own post, its footing the post's."""
    out = []
    for sg in signs.SIGNS:
        out.append(dict(id=sg["id"], name=sg["name"], description=sg["description"], type="prop", zones=[], storeys=1,
                        households=0, jobs=0, visitors=0, basement_levels=0, depth_m=0.8, footing=(0.3, 0.3), icon="signpost",
                        centred=True, recentre=False, footing_at=None, build=sg["build"],
                        # Canada's speed plates are found by their prefix; the rest go up from the props menu (#1476).
                        props_menu=not sg["id"].startswith("na-ca-speed-limit-")))
        buildings.DATES[sg["id"]] = (sg["available"], None)
    return out


def manifest():
    return (
        "# The North American region pack: vehicles, buildings, street furniture and road signs of the United States\n"
        "# and Canada, grown and offered where the region is active (#962, #965).\n"
        f"# Generated by {SCRIPT}; see docs/ASSETS.md.\n"
        f'id = "{PACKAGE_ID}"\n'
        'name = "North America"\n'
        'description = "The United States and Canada: houses from the Queen Anne to the cul-de-sac, brownstones, three-deckers and towers, '
        'strip malls, diners and big boxes, Main Street, mills and grain elevators, school buses, yellow cabs, long-nose trucks, '
        'streamliners and gallery cars, cobra-head lamps, timber poles and the region\'s road signs, at true scale."\n'
        'author = "OpenSquare"\n'
        f'version = "{PACKAGE_VERSION}"\n'
        'game = ">=0.1"\n'
        'kind = ["assets"]\n'
        'category = ["buildings", "props", "vehicles"]\n'
        '# The region\'s own service types: its schools, hospital, police, fire, churches, market and city hall.\n'
        'services = ["services/north-america.lua"]\n'
    )


def write_pack(out, listing):
    vs = vehicles()
    things = buildings.ASSETS + sign_assets()
    asset_dates.DATES.update(buildings.DATES)
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    ids = [v["id"] for v in vs] + [a["id"] for a in things]
    wanted = set(ids)
    if len(wanted) != len(ids):
        sys.exit(f"{PACKAGE_ID}: duplicate asset ids")
    for v in vs:
        f = cv.figures(v)
        for car in ([f["middle"]] if f["middle"] else []) + list(f["formation"]):
            if car not in wanted:
                sys.exit(f"{v['id']}: car {car} is not in the pack")
        if f["mode"] == "rail" and {f["primary"], f["secondary"]} & {"overhead_wire", "third_rail"} and not f["power"]:
            sys.exit(f"{v['id']}: an electric rail vehicle needs its power systems")

    # Build and test everything before writing anything.
    built, refused = [], []
    for a in things:
        m = Mesh()
        a["build"](m)
        if a["recentre"]:
            europe_city.recentre(m)
        lo, hi = m.bounds()
        w, d, h = hi[0] - lo[0], hi[2] - lo[2], hi[1] - max(0.0, lo[1])
        share = growth(a, w, d, h) if a["type"] in GROWABLE else {}
        for group in a["zones"]:
            if not any(v > 0 for g, v in share.values() if g == group):
                refused.append(f"{a['id']}: {w:.1f} x {d:.1f} x {h:.1f} m, {a['storeys']} storeys, fits no plot of the "
                               f"'{group}' zones of either ruleset")
        built.append((a, m, lo, hi, share))
    if refused:
        sys.exit("\n".join(refused))
    meshes = []
    for v in vs:
        m = Mesh()
        v["build"](m)
        cv.check_doors(v["id"], m)
        meshes.append((v, m))

    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    for v, m in meshes:
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        text = cv.vehicle_toml(v, lo, hi, moving_parts(m), sections_toml(m), regions=REGION)
        text = text.replace("# Generated by Tools/assets/country_vehicles.py:", f"# Generated by {SCRIPT}:", 1)
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        if listing:
            print(f"{v['id']:30} {v['role']:11} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    for a, m, lo, hi, share in built:
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(europe_city.asset_toml(a, lo, hi, SCRIPT, regions=REGION))
        if listing:
            grows = " ".join(f"{z}:{v:.0%}" for z, (g, v) in share.items() if v > 0)
            print(f"{a['id']:30} {a['type']:11} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:6.2f} x {hi[1]-max(0, lo[1]):6.2f} m  "
                  f"{m.triangles():6d} tris  {grows}")
    write_metas(out)
    print(f"{len(vs)} vehicles and {len(things)} buildings, props and signs written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=DEFAULT_OUT, help="the package folder to write")
    ap.add_argument("--list", action="store_true", help="print each model's size, triangles and where it grows")
    args = ap.parse_args()
    write_pack(args.out, args.list)


if __name__ == "__main__":
    main()
