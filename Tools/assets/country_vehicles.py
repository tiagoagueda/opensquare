#!/usr/bin/env python3
"""Generates the rolling stock packs by country, core.vehicles-<country>.

    python3 Tools/assets/country_vehicles.py [--country portugal] [--list]

One package per country (Portugal, Spain, France, Italy, Switzerland,
Germany, the United Kingdom, the United States, China and Japan) with its
typical trains (commuter, regional, intercity and high-speed where it has
them), metro and trams, and buses for France and the United Kingdom.
Stylised low-poly models at true scale, drawn from a few parametric bodies
(multiple-unit car, double-deck car, high-speed end car, locomotive, coach,
metro car, tram, bus) with each country's dimensions, gauge, power and
general livery colours. They are original designs in the manner of each
country's stock: no operator logos, names or trademarked liveries. The Chinese
production high-speed extension uses generic display names; its reference roster,
original family profiles and approximations are in docs/CHINA_HIGH_SPEED.md.

Each train carries what the route rules check (TrainRoutes): its gauge (and
a second gauge for variable-gauge trains), its power (the electrification
systems it takes, third rail, diesel or bi-mode), the kind of line it is
built for, and its usual formation (cars, the end and middle models), so a
line of that kind can run it whole (TransitVehicleCatalog.Refresh).
Figures are per car, except a powered car's acceleration, power and energy,
which are for its usual train (docs/ASSETS.md). Dates are those of the kind
of train.

The ten countries also have their freight stock (#919): electric and diesel
freight locomotives for their gauges and power systems, shunters where they
matter, and the wagons they use (container flats, covered, tank, hopper and
open wagons, car carriers), drawn from parametric wagon and locomotive
bodies, with their payload and cargo kind. See "Freight stock" below for
what is an estimate. Deterministic, original work, MIT. See docs/ASSETS.md.
"""

import argparse
import math
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, num, quote, region_lines, write_metas  # noqa: E402
import vehicle_boarding  # noqa: E402  (floors, doors and aids: #1382, #1371)
import vehicle_couplers  # noqa: E402  (coupler names: #1571)
from europe_vehicles import (  # noqa: E402
    bellows, check_doors, door, fnum, hinged_pantograph, moving_parts, sections_toml, slatted_body, slot_shares, spin_wheel, split, wheels)
from china_high_speed import register as register_china_high_speed  # noqa: E402

PACKAGE_VERSION = "1.0.0"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

# General livery colours (no operator's exact scheme), added to the shared palette for these models only.
MATERIALS.update({
    "livery_green": (0.10, 0.42, 0.24, 0.2, 0.45),
    "livery_dark_green": (0.07, 0.24, 0.15, 0.2, 0.45),
    "livery_red": (0.76, 0.10, 0.10, 0.2, 0.4),
    "livery_maroon": (0.42, 0.08, 0.10, 0.2, 0.45),
    "livery_purple": (0.40, 0.17, 0.50, 0.2, 0.45),
    "livery_light_blue": (0.36, 0.62, 0.86, 0.2, 0.45),
    "livery_cream": (0.92, 0.86, 0.70, 0.1, 0.5),
    "livery_lime": (0.55, 0.75, 0.15, 0.2, 0.45),
    "livery_orange": (0.95, 0.52, 0.08, 0.2, 0.45),
    "livery_stainless": (0.76, 0.78, 0.80, 0.85, 0.3),
    "livery_charcoal": (0.20, 0.21, 0.23, 0.3, 0.45),
    "livery_turquoise": (0.05, 0.60, 0.64, 0.25, 0.4),
    # Headlights and tail lights (#932): drawn only at the train's front and back ends, glowing at night (light_*).
    "light_head": (1.00, 0.97, 0.90, 0.0, 0.2),
    "light_tail": (0.95, 0.05, 0.04, 0.0, 0.2),
})

COUNTRIES = {
    # key: (package suffix, name, description)
    "portugal": ("Portugal", "Iberian-gauge commuter, double-deck commuter, regional and intercity trains at 25 kV and 1.5 kV DC, a standard-gauge high-speed train to come, Lisbon- and Porto-style metro and light metro, trams, Lisbon's 900 mm trams, and Iberian-gauge freight locomotives and wagons."),
    "spain": ("Spain", "Iberian-gauge commuter and regional trains at 3 kV DC, standard-gauge high-speed and variable-gauge trains, electric locomotives with their coaches for both gauges, metre-gauge units of the north, metro, trams, and Iberian-gauge freight locomotives and wagons."),
    # Not a country: generic stock for the narrowest gauges, offered wherever the rules lay them (#966).
    "narrow-gauge": ("Narrow gauge", "Generic stock for the narrowest gauges: a small diesel locomotive with open, tipping and covered wagons at 600 mm (field and mine railways), and a diesel locomotive with open, log and covered wagons at 762 mm (2 ft 6 in forest, estate and tourist lines)."),
    "france": ("France", "Standard-gauge double-deck suburban units, the six- and seven-car double-deck RER unit, bi-mode regional, intercity and double-deck high-speed trains for 25 kV and 1.5 kV DC, rubber-tyred and steel-wheeled metros, trams, city and articulated buses, and freight locomotives and wagons."),
    "italy": ("Italy", "Standard-gauge commuter, regional and intercity trains at 3 kV DC, high-speed trains for 25 kV lines, metro, trams, and 3 kV DC freight locomotives and wagons."),
    "switzerland": ("Switzerland", "Standard-gauge double-deck trains at 15 kV 16.7 Hz, metre-gauge regional and rack railcars, a rack locomotive pushing its coaches, a rubber-tyred metro, metre-gauge trams, and multi-system and 15 kV freight locomotives and wagons."),
    "austria": ("Austria", "Metre-gauge rack railways of the Alps: a diesel rack locomotive pushing two open coaches, and a diesel rack railcar, for Abt rack track of up to 25 %; 760 mm narrow-gauge freight stock with timber wagons; and standard-gauge freight locomotives and wagons."),
    "germany": ("Germany", "Standard-gauge S-Bahn units for overhead wire and third rail, double-deck regional, intercity and high-speed trains at 15 kV 16.7 Hz, U-Bahn, trams, and multi-system freight locomotives and wagons."),
    "united-kingdom": ("United Kingdom", "Trains for Britain's smaller loading gauge: third-rail and dual-voltage commuter units, bi-mode intercity, high-speed and diesel trains, deep-level tube and trams; double-deck and single-deck buses in versions for either side of the road; freight locomotives and wagons."),
    "united-states": ("United States", "Trains for the large North American loading gauge: diesel push-pull bilevel commuter trains, electric commuter units, diesel intercity trains, a high-speed trainset, subway, light rail, streetcars, and diesel freight locomotives and freight cars."),
    "china": ("China", "Standard-gauge high-speed trainsets at 25 kV, suburban units, locomotive-hauled intercity trains, metro, trams, and heavy-haul freight locomotives and wagons."),
    "japan": ("Japan", "Narrow-gauge (1067 mm) commuter, limited express and diesel trains at 1.5 kV DC, standard-gauge Shinkansen at 25 kV, a superconducting maglev to come, subway, trams, and narrow-gauge freight locomotives and wagons."),
    # Not a country: the rolling stock of the Channel Tunnel between Britain and France (#1196).
    "channel-tunnel": ("Channel Tunnel", "Everything that runs through the Channel Tunnel: the shuttles for cars, coaches and lorries with their Class 9 locomotives, loader and carrier wagons and the drivers' club car, the Eurostar trains (Class 373 and Class 374), the Class 92 and the wagons of the through freight, and the diesels for works and rescue."),
    # Not a country: concept vehicles of future rail (issue #420), offered from their dates on.
    "future": ("Future concepts", "Vacuum-tube stock for hyperloop-style lines at 1000 km/h, from 2045: a pod, a four-car passenger train and a container train on flat wagons; future rail for future and sandbox games."),
}

# The ISO 3166 code each pack's manifest names (country = "US"): the asset checks
# hold its stock to that place's axle limit, as the rail rules set it (#919).
# The future pack names no country.
ISO = {"portugal": "PT", "spain": "ES", "france": "FR", "italy": "IT", "switzerland": "CH", "austria": "AT",
       "germany": "DE", "united-kingdom": "GB", "united-states": "US", "china": "CN", "japan": "JP", "channel-tunnel": "", "future": "", "narrow-gauge": ""}

# The world region each pack's stock is tagged with (regions = [...], #962): offered only
# where that region is active. Packs for no one place stay untagged (every region).
REGION = {"portugal": "europe", "spain": "europe", "france": "europe", "italy": "europe", "switzerland": "europe",
          "austria": "europe", "germany": "europe", "united-kingdom": "europe", "channel-tunnel": "europe",
          "united-states": "north-america", "china": "east-asia", "japan": "east-asia",
          "narrow-gauge": None, "future": None}


# Heaviest axle, tonnes, as core.rules sets it (rail.axle_loads): North America's
# heavy-haul lines 32.5 t (286 000 lb cars), Europe's main lines and the rest 25 t.
AXLE_TONNES = {"US": 32.5, "CA": 32.5, "MX": 32.5}


def axle_limit(country):
    return AXLE_TONNES.get(ISO[country], 25.0)


VEHICLES = []


# =============================================================================
# Model parts
# =============================================================================

def loft(m, mat, za, wa, ya0, ya1, zb, wb, yb0, yb1):
    """A solid between two centred rectangles across Z: noses and tapered ends."""
    p = [(-wa / 2, ya0, za), (wa / 2, ya0, za), (wa / 2, ya1, za), (-wa / 2, ya1, za),
         (-wb / 2, yb0, zb), (wb / 2, yb0, zb), (wb / 2, yb1, zb), (-wb / 2, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def side_boxes(m, mat, W, y0, y1, z0, z1, proud=0.02):
    """A panel on both sides, flush with the outer width W."""
    for sx in (-1, 1):
        x = sx * W / 2
        m.box(mat, min(x, x - sx * proud * 2), max(x, x - sx * proud * 2), y0, y1, z0, z1)


def sliding_leaf(m, mat, W, y0, y1, z0, z1, name, proud=0.025):
    """A sliding door or wall panel on both sides of a wagon (#944), a dark opening behind it: a `door+z` or `door-z` node
    that the game slides its own depth along the body while the wagon is worked at a yard."""
    zc, h, hw = (z0 + z1) / 2, (y1 - y0) / 2, (z1 - z0) / 2
    for sx in (-1, 1):
        x = sx * W / 2
        a, b = sorted((x - sx * 0.05, x - sx * 0.04))
        m.box("paint_black", a, b, y0, y1, z0, z1)
        leaf = m.child(name, (x, (y0 + y1) / 2, zc))
        a, b = sorted((-sx * proud * 2, 0.0))
        leaf.box(mat, a, b, -h, h, -hw, hw)


def window_row(m, W, z0, z1, y0, y1, gaps, pane=1.5, mat="glass"):
    """Windows along both sides from z0 to z1, leaving out the (start, end) gaps (doors)."""
    spans = [(z0, z1)]
    for g0, g1 in sorted(gaps):
        out = []
        for a, b in spans:
            if g1 <= a or g0 >= b:
                out.append((a, b))
                continue
            if g0 > a:
                out.append((a, g0))
            if g1 < b:
                out.append((g1, b))
        spans = out
    for a, b in spans:
        length = b - a
        if length < 0.5:
            continue
        n = max(1, int(round(length / pane)))
        step = length / n
        for i in range(n):
            side_boxes(m, mat, W, y0, y1, a + i * step + 0.08, a + (i + 1) * step - 0.08, proud=0.015)


def doors_both_sides(m, W, zs, width, y0, y1, leaf="glass", frame="paint_grey", sides=(-1, 1)):
    for sx in sides:
        for z in zs:
            door(m, sx * (W / 2 - 0.006), z, width, y0, y1, leaf=leaf, frame=frame)


def single_door(m, face_x, zc, width, y0, y1, slide, leaf="glass", frame="paint_grey"):
    """As door(), with one leaf the doorway's whole width, for a door one person wide (#1518): it slides along the body
    by its own width towards +Z (slide > 0) or -Z."""
    s = 1 if face_x > 0 else -1
    x, half, h = abs(face_x), width / 2, (y1 - y0) / 2
    m.box("paint_black", s * (x - 0.03), s * (x + 0.002), y0, y1, zc - half, zc + half)
    c = m.child("door+z" if slide > 0 else "door-z", (s * x, (y0 + y1) / 2, zc))
    c.box(frame, s * -0.012, s * 0.0035, -h, h, -half, half)
    c.box(leaf, s * -0.01, s * 0.005, -h + 0.12, h - 0.15, -half + 0.07, half - 0.07)


def bogie_at(m, z, gauge_mm, r=0.43, base=2.5, frame="paint_black", tyres=False):
    """A two-axle bogie: frame and four wheels on the gauge (rubber-tyred: tyres outside, guide wheels)."""
    g = gauge_mm / 1000.0
    m.box(frame, -g / 2 - 0.35, g / 2 + 0.35, 0.3, 0.8, z - base / 2 - 0.35, z + base / 2 + 0.35)
    for dz in (-base / 2, base / 2):
        for sx in (-1, 1):
            if tyres:
                spin_wheel(m, "tyre", sx * (g / 2 + 0.1), 0.5, z + dz, 0.5, 0.3)
            else:
                spin_wheel(m, "steel", sx * g / 2, r, z + dz, r, 0.14)
    if tyres:
        for sx in (-1, 1):  # horizontal guide wheels against the guide bars
            m.box("tyre", sx * (g / 2 + 0.35) - 0.12, sx * (g / 2 + 0.35) + 0.12, 0.25, 0.45, z - 0.3, z + 0.3)


def pantograph(m, z, roof, top, name="pantograph"):
    """A pantograph, raised, as a moving part with its foot on the roof: the
    game folds it down away from wires (docs/ASSETS.md, Moving parts)."""
    hinged_pantograph(m, name, z, roof, top, 1.1, 0.12, 1.6)


def pantographs(m, zs, roof, top):
    """One pantograph, or two named for their end (pantograph-z at the back,
    pantograph+z at the front): the game raises the trailing one."""
    zs = sorted(zs)
    names = ["pantograph"] if len(zs) == 1 else ["pantograph-z", "pantograph+z"]
    if len(zs) > 2:
        sys.exit("more than two pantographs on one vehicle")
    for z, name in zip(zs, names):
        pantograph(m, z, roof, top, name)


def shoe(m, z, W, gauge_mm):
    """Collector shoes on the third rail, each side of a bogie."""
    x = min(W / 2 - 0.15, gauge_mm / 2000.0 + 0.55)
    for sx in (-1, 1):
        m.box("paint_black", sx * x - 0.12, sx * x + 0.12, 0.12, 0.28, z - 0.25, z + 0.25)


def body(m, z0, z1, W, floor, H, liv, double=False):
    """A car body from z0 to z1: straight sides, a roof crown, underframe equipment, waist and band colours;
    a double-deck car's lower deck drops between the bogies."""
    bw = W - 0.04
    if floor > 0.5:  # a low-floor car (#1371: Porto's light metro at 0.35) has no room for equipment below it
        m.box("paint_black", -bw / 2 + 0.25, bw / 2 - 0.25, max(0.45, floor - 0.45), floor, z0 + 0.6, z1 - 0.6)
    m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.35, z0, z1)
    if double and z1 - z0 > 14:
        m.box(liv["body"], -bw / 2, bw / 2, 0.55, floor, z0 + 5.6, z1 - 5.6)
    m.taper(liv.get("roof", "paint_grey"), bw, bw - 0.8, H - 0.35, H, z0, z1, z0 + 0.15, z1 - 0.15)
    if liv.get("lower") and not double:
        side_boxes(m, liv["lower"], W, floor, floor + 0.6, z0 + 0.05, z1 - 0.05)
    if liv.get("band"):
        b0, b1 = liv.get("band_y", (floor + 0.65, floor + 0.85))
        side_boxes(m, liv["band"], W, b0, b1, z0 + 0.05, z1 - 0.05)


def cab_flat(m, z, sgn, W, floor, H, liv):
    """A flat cab end at z (sgn +1 front, -1 rear): windscreen, coloured front panel, lamps."""
    z0, z1 = sorted((z - sgn * 0.02, z + sgn * 0.03))
    m.box("glass", -W / 2 + 0.3, W / 2 - 0.3, floor + 1.05, H - 0.5, z0, z1)
    m.box(liv.get("front", liv["body"]), -W / 2 + 0.05, W / 2 - 0.05, floor - 0.1, floor + 1.0, z0, z1)
    l0, l1 = sorted((z, z + sgn * 0.05))
    for sx in (-1, 1):
        m.box("trim_white", sx * (W / 2 - 0.45) - 0.12, sx * (W / 2 - 0.45) + 0.12, floor + 0.35, floor + 0.55, l0, l1)
    m.box("paint_black", -0.9, 0.9, H - 0.48, H - 0.36, l0, l1)  # destination display


def cab_slope(m, zs, sgn, nose, W, floor, H, liv):
    """A raked cab from the body's end zs, nose metres long (sgn +1 front, -1 rear)."""
    tip = zs + sgn * nose
    bw = W - 0.04
    loft(m, liv.get("front", liv["body"]), zs, bw, floor - 0.2, floor + 1.25, tip, bw - 0.5, floor - 0.1, floor + 1.0)
    loft(m, "glass", zs, bw - 0.1, floor + 1.25, H - 0.4, zs + sgn * nose * 0.75, bw - 0.6, floor + 1.0, floor + 1.35)
    for sx in (-1, 1):
        x = sx * (bw / 2 - 0.5)
        m.box("trim_white", x - 0.12, x + 0.12, floor + 0.45, floor + 0.65, min(tip, tip - sgn * 0.06), max(tip, tip - sgn * 0.06))


def cab_bullet(m, zs, sgn, nose, W, floor, H, liv):
    """A long streamlined high-speed nose from zs (sgn +1 front)."""
    bw = W - 0.04
    top1 = H - 0.9
    secs = [(0.0, bw, floor - 0.35, H - 0.05), (0.3, bw * 0.94, floor - 0.35, top1), (0.6, bw * 0.78, floor - 0.3, floor + 1.45),
            (0.85, bw * 0.5, floor - 0.2, floor + 0.95), (1.0, bw * 0.2, floor - 0.05, floor + 0.5)]
    for i in range(len(secs) - 1):
        t0, w0, a0, b0 = secs[i]
        t1, w1, a1, b1 = secs[i + 1]
        mat = liv["body"] if i < 2 else liv.get("nose", liv["body"])
        loft(m, mat, zs + sgn * nose * t0, w0, a0, b0, zs + sgn * nose * t1, w1, a1, b1)
    # Cab windscreen, just proud of the first section's sloping top.
    ya, yb = H - 0.05 + (top1 - H + 0.05) * 0.1 / 0.3, H - 0.05 + (top1 - H + 0.05) * 0.28 / 0.3
    loft(m, "glass", zs + sgn * nose * 0.1, bw * 0.7, ya - 0.3, ya + 0.03, zs + sgn * nose * 0.28, bw * 0.55, yb - 0.3, yb + 0.03)
    if liv.get("band"):
        b0, b1 = liv.get("band_y", (floor + 0.65, floor + 0.85))
        loft(m, liv["band"], zs - sgn * 0.01, bw, b0, b1, zs + sgn * nose * 0.6, bw * 0.8, b0 - 0.15, b1 - 0.15)


def rail_car(m, L, W, H, liv, gauge, floor=1.1, ends=("flat", "flat"), nose=0.0, door_zs=(), door_w=1.3, door_y=None,
             double=False, pan=None, diesel=False, third_rail=False, tyres=False, wheel_r=0.43, bogie_base=2.5, leaf="glass",
             windows=True):
    """A rail car L long on two bogies. ends: front then rear, each "flat", "slope", "bullet" or None (gangway)."""
    hl = L / 2
    zf = hl - (nose if ends[0] in ("slope", "bullet") else 0)
    zr = -hl + (nose if ends[1] in ("slope", "bullet") else 0)
    body(m, zr, zf, W, floor, H, liv, double=double)
    for end, zs, sgn in ((ends[0], zf, 1), (ends[1], zr, -1)):
        if end == "flat":
            cab_flat(m, zs, sgn, W, floor, H, liv)
        elif end == "slope":
            cab_slope(m, zs, sgn, nose, W, floor, H, liv)
        elif end == "bullet":
            cab_bullet(m, zs, sgn, nose, W, floor, H, liv)
        else:  # gangway end
            m.box("paint_black", -0.6, 0.6, floor + 0.1, floor + 2.1, *(sorted((zs, zs + sgn * 0.12))))
    gaps = [(z - door_w / 2 - 0.25, z + door_w / 2 + 0.25) for z in door_zs]
    cab_len = 2.2
    w0 = zr + (cab_len if ends[1] else 0.4)
    w1 = zf - (cab_len if ends[0] else 0.4)
    if not windows:  # a power car: machinery behind louvres
        side_boxes(m, "paint_grey", W, floor + 1.0, H - 1.0, w0 + 1.0, w1 - 1.0)
    elif double:
        well0, well1 = (zr + 5.6, zf - 5.6) if zf - zr > 14 else (w0, w1)
        window_row(m, W, well0, well1, 1.0, 1.8, gaps)
        window_row(m, W, w0, well0 - 0.3, floor + 0.55, floor + 1.35, gaps)  # over the bogies, a deck between the two
        window_row(m, W, well1 + 0.3, w1, floor + 0.55, floor + 1.35, gaps)
        window_row(m, W, w0, w1, H - 1.45, H - 0.65, gaps)
    else:
        window_row(m, W, w0, w1, floor + 0.95, H - 0.85, gaps)
    if door_zs:
        dy0, dy1 = door_y if door_y else (floor, min(H - 0.5, floor + 2.0))
        doors_both_sides(m, W, door_zs, door_w, dy0, dy1, leaf=leaf)
    inset = max(2.2, L * 0.15)
    for z in (hl - inset - (nose * 0.45 if ends[0] == "bullet" else 0), -hl + inset + (nose * 0.45 if ends[1] == "bullet" else 0)):
        bogie_at(m, z, gauge, wheel_r, bogie_base, tyres=tyres)
        if third_rail:
            shoe(m, z, W, gauge)
    if pan is not None:
        pantograph(m, pan, H, H + 0.7)
    if diesel:
        m.box("paint_black", -0.3, 0.3, H, H + 0.25, -1.0, -0.2)
        m.box("paint_grey", -0.8, 0.8, H - 0.1, H + 0.15, 1.0, 3.0)


def tram_bogies(sections, hung=None):
    """Which sections of a tram stand on a bogie (True) and which hang between their neighbours: every other one
    hangs in a tram of five or more, as in the multi-articulated low-floor types (tram(), below)."""
    if hung is None:
        hung = range(1, len(sections), 2) if len(sections) >= 5 else ()
    return [i not in hung for i in range(len(sections))]


# The gap between two body sections of a tram at a joint, bridged by its bellows (#1330): a section
# 2.65 m wide that turns 20 degrees against the next closes it by 0.47 m on the inside of the curve.
TRAM_GAP = 0.5


def tram_car(m, sections, W, H, liv, gauge, floor=0.35, doors_per_section=1, ends_round=True, pan=True, hung=None, cut=None):
    """A low-floor articulated tram of sections (lengths, front first), double-ended. The sections numbered in
    `hung` (0 at the front) hang between their neighbours, the others each stand on one bogie (tram_bogies)."""
    total = sum(sections)
    z = total / 2
    bounds = []
    for length in sections:
        bounds.append((z - length, z))
        z -= length
    last = len(bounds) - 1
    on_bogie = tram_bogies(sections, hung)
    places = []  # each section's fittings, from a to b, and its body's ends, a little shorter for the bellows
    for i, (z0, z1) in enumerate(bounds):
        a, b = z0 + (0.1 if i < last else 0), z1 - (0.1 if i > 0 else 0)
        nose0, nose1 = ends_round and i == last, ends_round and i == 0
        a, b = a + (1.0 if nose0 else 0), b - (1.0 if nose1 else 0)
        places.append((a, b, a if i == last else z0 + TRAM_GAP / 2, b if i == 0 else z1 - TRAM_GAP / 2))
    if last > 0:
        carried = [[(a + b) / 2] if bogie else [] for (a, b, _, _), bogie in zip(places, on_bogie)]
    else:
        carried = [[(places[0][0] + places[0][1]) / 2 + dz for dz in (0.9, -0.9)]]
    bodies = split(m, [z0 for z0, _ in bounds[:-1]], carried, cut=cut)
    bw = W - 0.04
    for i, (s, (z0, z1), (a, b, ba, bb)) in enumerate(zip(bodies, bounds, places)):
        if ends_round and i == 0:
            loft(s, liv.get("front", liv["body"]), b, bw, floor, H - 0.3, z1, bw - 0.7, floor + 0.2, H - 0.6)
            loft(s, "glass", b + 0.02, bw - 0.1, floor + 1.0, H - 0.35, z1 - 0.05, bw - 0.9, floor + 1.05, H - 0.65)
        if ends_round and i == last:
            loft(s, liv.get("front", liv["body"]), a, bw, floor, H - 0.3, z0, bw - 0.7, floor + 0.2, H - 0.6)
            loft(s, "glass", a - 0.02, bw - 0.1, floor + 1.0, H - 0.35, z0 + 0.05, bw - 0.9, floor + 1.05, H - 0.65)
        s.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.3, ba, bb)
        s.taper(liv.get("roof", "paint_grey"), bw, bw - 0.6, H - 0.3, H, ba, bb, ba + 0.1, bb - 0.1)
        if liv.get("lower"):
            side_boxes(s, liv["lower"], W, floor, floor + 0.55, ba + 0.05, bb - 0.05)
        length = b - a
        n = doors_per_section
        door_zs = [a + length * (k + 0.5) / n for k in range(n)] if length > 4 else []
        gaps = [(dz - 0.9, dz + 0.9) for dz in door_zs]
        window_row(s, W, a + 0.3, b - 0.3, floor + 0.65, H - 0.6, gaps, pane=1.6)
        doors_both_sides(s, W, door_zs, 1.3, floor, floor + 2.2)
        if on_bogie[i]:
            mid = (a + b) / 2
            for dz in (-0.9, 0.9):
                for sx in (-1, 1):
                    spin_wheel(s, "steel", sx * gauge / 2000.0, 0.32, mid + dz, 0.32, 0.12)
            s.box("paint_black", -gauge / 2000.0 - 0.2, gauge / 2000.0 + 0.2, 0.2, floor, mid - 1.3, mid + 1.3)
    for i, (z0, _) in enumerate(bounds[:-1]):
        bellows(m, i + 1, z0, TRAM_GAP, bw / 2 - 0.1, floor + 0.08, H - 0.12)
    if pan:
        mid = len(bounds) // 2
        pantograph(bodies[mid], (bounds[mid][0] + bounds[mid][1]) / 2, H, H + 0.8)


def light_rail_car(m, L, W, H, liv, gauge, joints, carried, floor=1.0, door_zs=(), door_w=1.3, pan=None, wheel_r=0.42, bogie_base=2.1):
    """A flat-ended light rail vehicle of several body sections (#1330), drawn as rail_car draws one: `joints` and
    `carried` as split() takes them, front first. A bogie at a joint's own place is shared by the two sections it joins."""
    hl = L / 2
    bodies = split(m, joints, carried)
    ends = [hl] + list(joints) + [-hl]
    last = len(bodies) - 1
    shared = {}
    for i, z in enumerate(joints):
        shared[z] = bellows(m, i + 1, z, TRAM_GAP, W / 2 - 0.12, floor + 0.1, H - 0.15)
    for i, s in enumerate(bodies):
        z1, z0 = ends[i] - (TRAM_GAP / 2 if i > 0 else 0), ends[i + 1] + (TRAM_GAP / 2 if i < last else 0)
        body(s, z0, z1, W, floor, H, liv)
        if i == 0:
            cab_flat(s, hl, 1, W, floor, H, liv)
        if i == last:
            cab_flat(s, -hl, -1, W, floor, H, liv)
        mine = [z for z in door_zs if z0 < z < z1]
        gaps = [(z - door_w / 2 - 0.25, z + door_w / 2 + 0.25) for z in mine]
        window_row(s, W, z0 + (2.2 if i == last else 0.15), z1 - (2.2 if i == 0 else 0.15), floor + 0.95, H - 0.85, gaps)
        doors_both_sides(s, W, mine, door_w, floor, min(H - 0.5, floor + 2.0))
        for z in carried[i]:
            if z in shared:
                node = shared.pop(z)
                bogie_at(node.child("bogie", (0, 0, z)), 0.0, gauge, wheel_r, bogie_base)
            elif z not in joints:
                bogie_at(s, z, gauge, wheel_r, bogie_base)
        if pan is not None and z0 <= pan <= z1:
            pantograph(s, pan, H, H + 0.7)


def locomotive(m, L, W, H, liv, gauge, electric=True, axles=4, nose=0.0, wheel_r=0.6):
    """A double-cab locomotive (a passenger diesel or electric), with a raked nose when nose > 0."""
    hl = L / 2
    zf = hl - nose
    zr = -hl + nose
    floor = 1.3
    body(m, zr, zf, W, floor, H, liv)
    for zs, sgn in ((zf, 1), (zr, -1)):
        if nose:
            cab_slope(m, zs, sgn, nose, W, floor, H, liv)
        else:
            cab_flat(m, zs, sgn, W, floor, H, liv)
    side_boxes(m, "paint_grey", W, floor + 1.2, floor + 2.0, -hl + 3.5, hl - 3.5)  # louvres
    if axles == 6:
        for z in (-hl + 3.6, hl - 3.6):
            g = gauge / 1000.0
            m.box("paint_black", -g / 2 - 0.35, g / 2 + 0.35, 0.3, 0.9, z - 2.4, z + 2.4)
            for dz in (-1.9, 0.0, 1.9):
                for sx in (-1, 1):
                    spin_wheel(m, "steel", sx * g / 2, wheel_r, z + dz, wheel_r, 0.14)
    else:
        for z in (-hl + max(3.5, L * 0.23), hl - max(3.5, L * 0.23)):
            bogie_at(m, z, gauge, wheel_r, 2.6)
    if electric:
        pantographs(m, [-hl + 4.5, hl - 4.5], H, H + 0.7)
    else:
        for z in (-2.5, 0.0, 2.5):
            m.cbox("paint_grey", 0, z, 1.0, 1.0, H, H + 0.12)  # radiator fans
        m.box("paint_black", -0.25, 0.25, H, H + 0.3, 3.5, 4.1)  # exhaust


def bus(m, L, liv, side=-1, double=False, articulated=False, W=2.54, H=None, n_doors=3):
    """A low-floor bus, doors on the kerb side (side -1: right, +1: left), single or double deck. An articulated one has
    three doors, or four with the last behind its rear axle, which then stands further forward (#1341)."""
    H = H or (4.3 if double else 3.05)
    hl = L / 2
    floor = 0.35
    if articulated:
        joint = hl - 11.6
        parts = [(joint + 0.35, hl), (-hl, joint - 0.35)]
        axles = [(hl - 2.6, joint + 1.6), (-hl + (3.4 if n_doors >= 4 else 2.2),)]
        bodies = split(m, [joint], axles)  # the rear body trails behind the hinge on its own axle (#1330)
        bellows(m, 1, joint, 0.7, W / 2 - 0.1, floor + 0.1, H - 0.2, rings=7)
    else:
        parts, bodies = [(-hl, hl)], [m]
        axles = [(hl - 2.6, -hl + (3.0 if double else 3.3))]
    for s, (z0, z1) in zip(bodies, parts):
        s.taper(liv["body"], W, W - 0.06, floor, H, z0, z1, z0 + 0.05, z1 - 0.05)
        if liv.get("lower"):
            side_boxes(s, liv["lower"], W, floor, floor + 0.5, z0 + 0.1, z1 - 0.1, proud=0.004)
    front, rear = bodies[0], bodies[-1]
    front_z = hl
    # Front: windscreen (both decks on a double-decker), destination display, lamps.
    front.box("glass", -W / 2 + 0.12, W / 2 - 0.12, 0.95, 2.45, front_z - 0.04, front_z + 0.02)
    if double:
        m.box("glass", -W / 2 + 0.12, W / 2 - 0.12, 2.85, H - 0.35, front_z - 0.04, front_z + 0.02)
        m.box("paint_black", -1.0, 1.0, 2.5, 2.8, front_z - 0.04, front_z + 0.03)
    else:
        front.box("paint_black", -1.0, 1.0, H - 0.25, H - 0.07, front_z - 0.04, front_z + 0.03)
    for sx in (-1, 1):
        front.box("trim_white", sx * (W / 2 - 0.3) - 0.12, sx * (W / 2 - 0.3) + 0.12, 0.55, 0.7, front_z - 0.02, front_z + 0.02)
        rear.box("red_paint", sx * (W / 2 - 0.25) - 0.1, sx * (W / 2 - 0.25) + 0.1, 0.6, 0.85, -hl - 0.02, -hl + 0.02)
    door_zs = [hl - 1.4]
    if articulated:
        door_zs += [hl - 5.4, joint - 1.65, -hl + 1.3] if n_doors >= 4 else [hl - 5.4, joint - 1.9]
    elif double:
        door_zs += [hl - 5.8]
    else:
        door_zs += [0.6, -hl + 1.3] if n_doors >= 3 else [0.6]
    gaps = [(z - 0.85, z + 0.85) for z in door_zs]
    for s, (z0, z1) in zip(bodies, parts):
        window_row(s, W, z0 + (0.5 if s is rear else 0.25), z1 - (0.4 if s is front else 0.25), 1.15, 2.35, gaps, pane=1.5)
    if double:
        window_row(m, W, -hl + 0.4, hl - 0.3, 2.85, H - 0.4, [], pane=1.4)
    for z in door_zs:
        door(front if z > parts[0][0] else rear, side * (W / 2 - 0.006), z, 1.2, floor, 2.55)
    for s, zs in zip(bodies, axles):
        wheels(s, W - 0.04, zs, 0.5, 0.3)


# =============================================================================
# Archetypes: figures per car and the model they draw
# =============================================================================

def add(country, vid, name, description, role, speed, build, **f):
    """One vehicle: its figures (see `defaults`) over its archetype's."""
    VEHICLES.append(dict(country=country, id=vid, name=name, description=description, role=role, speed=speed, build=build, **f))


BASE = dict(
    seats=0, standing=0, wheelchair=0, crew=1, doors=0, boarding=0.0, step_free=False, max_units=1,
    gauge=1435, second_gauge=0, cabs=0, power=(), kind="", cars=0, end_cars=0, middle="", rack_only=False, pushes=False, push_pull=False,
    acc=0.0, brake=0.6, emergency=1.0, power_kw=0.0, empty=40.0, gross=45.0, axles=4, turn=150.0, grade=3.5,
    primary="none", per_km=0.0, range_km=0.0, secondary=None, s_km=0.0, s_range=0.0, powertrain="single",
    co2=0.0, nox=0.0, pm=0.0, noise=0.0,
    price=1_000_000, life_y=35, life_km=6_000_000, residual=2, maint_km=0.5, maint_y=10_000, growth=2, mdbf=100_000, age_share=0.5,
    available=None, discontinued=None, side=None, mode="rail",
    cargo_t=0.0, cargo_m3=0.0, cargo_kind="", loading=0.0, system="",
    formation=(), coupler="", tilt=0.0, articulated=False, running_gear="", carries=(),
    board=None,  # a family's own boarding figures (vehicle_boarding.b) where vehicle_boarding.BOARDING has no entry (#1382)
)


def diesel_emissions(per_km):
    """CO2 (2.65 kg a litre), NOx and particulates of a diesel train drawing per_km litres a km."""
    return dict(co2=round(per_km * 2650), nox=round(per_km * 12, 1), pm=round(per_km * 250))


def emu(country, vid, name, description, *, cars, speed, gauge, power, liv, L=25.0, W=2.9, H=3.95, kind="commuter",
        seats=70, standing=100, doors=2, door_w=1.4, ends=("flat", "flat"), nose=0.0, double=False, floor=1.1,
        diesel=False, kwh_car=3.2, third_rail=False, sliding=True, **f):
    """A multiple unit, every car alike (each drawn with a cab; the game couples `cars` of them)."""
    hl = L / 2
    if not sliding:
        zs = []
    elif double and doors == 3:
        zs = [L * 0.2, 0.0, -L * 0.2]
    elif doors == 1:
        zs = [hl - 3.2 - nose]
    elif doors == 2:
        zs = [L * 0.22, -L * 0.22] if double or nose else [hl * 0.5, -hl * 0.5]
    elif doors == 3:
        zs = [hl * 0.6, 0.0, -hl * 0.6]
    else:
        zs = [hl * 0.72, hl * 0.24, -hl * 0.24, -hl * 0.72]
    dy = (0.55, 2.65) if double else None
    pan = None if diesel or third_rail or not power else -hl + 5.0
    fig = dict(seats=seats, standing=standing, wheelchair=1, doors=doors, boarding=1.5, step_free=double or floor <= 1.0,
               max_units=cars * 2, gauge=gauge, power=tuple(power), kind=kind, cars=cars,
               acc=1.0, brake=0.9, emergency=1.2, power_kw=500 * cars, empty=45.0, gross=60.0, turn=150.0, grade=3.5,
               price=2_500_000, life_y=35, life_km=6_000_000, maint_km=0.8, maint_y=25_000, mdbf=60_000, noise=82)
    if diesel:
        fig.update(primary="diesel", per_km=round(0.5 * cars, 2), range_km=1000, noise=85, **diesel_emissions(0.5 * cars))  # 1.0 l/km for two cars (#1373)
        fig.update(maint_km=1.12, maint_y=35_000)  # 1.4 times the electric car's 0.8 and 25 000: engines, transmissions, fuel system (#1374)
    else:
        fig.update(primary="third_rail" if third_rail else "overhead_wire", per_km=round(kwh_car * cars, 1))
    fig.update(f)

    def build(m):
        rail_car(m, L, W, H, liv, gauge, floor=floor, ends=ends, nose=nose, door_zs=zs, door_w=door_w,
                 door_y=dy, double=double, pan=pan, diesel=diesel,
                 # A dual-mode unit that also runs on a third rail carries its shoes too (#967).
                 third_rail=third_rail or f.get("secondary") == "third_rail")
        if not sliding:  # hinged doors: one to each seating bay, drawn as outlines
            for k in range(1, int(L / 2.2)):
                side_boxes(m, "paint_black", W, floor + 0.1, floor + 2.0, -hl + k * 2.2 - 0.03, -hl + k * 2.2 + 0.03, proud=0.012)

    add(country, vid, name, description, "train", speed, build, **fig)


def metro(country, vid, name, description, *, cars, speed, gauge, power, liv, L=18.0, W=2.8, H=3.55, doors=3,
          third_rail=True, tyres=False, kind="metro", available, sections=None, floor=None, door_w=1.3, singles=(), **f):
    """A metro or light rail car; `sections` (joints, carried) makes it an articulated one of several bodies (light_rail_car).
    floor: its floor at the doors, when not the usual 1.0 m (1.05 on tyres; #1371). singles: (z, width, slide) of each
    single-leaf door (single_door) beside the `doors` double ones, door_w wide."""
    floor = floor if floor is not None else 1.0 if not tyres else 1.05
    hl = L / 2
    zs = [hl * 0.62, 0.0, -hl * 0.62] if doors == 3 else [hl * 0.72, hl * 0.24, -hl * 0.24, -hl * 0.72] if doors == 4 else [hl * 0.5, -hl * 0.5]
    fig = dict(seats=36, standing=110, wheelchair=2, crew=1, doors=doors, boarding=1.0, step_free=True, max_units=cars,
               gauge=gauge, power=tuple(power), kind=kind, cars=cars,
               acc=1.2, brake=1.1, emergency=1.4, power_kw=400 * cars, empty=32.0, gross=45.0, turn=100.0, grade=4.0,
               primary="third_rail" if third_rail else "overhead_wire", per_km=round(2.5 * cars, 1),
               price=2_000_000, life_y=35, life_km=4_000_000, maint_km=0.6, maint_y=20_000, mdbf=50_000, noise=80,
               available=available)
    fig.update(f)
    fig_pan = None if third_rail else 0.0 if not sections or 0.0 not in sections[0] else 2.0  # beside a joint, not on it
    if sections:
        add(country, vid, name, description, "metro", speed,
            lambda m: light_rail_car(m, L, W, H, liv, gauge, *sections, floor=floor, door_zs=zs, pan=fig_pan), **fig)
        return

    def build(m):
        leaf = liv.get("door", "glass")
        rail_car(m, L, W, H, liv, gauge, floor=floor, ends=("flat", "flat"), door_zs=zs, door_w=door_w,
                 pan=None if third_rail else 0.0, third_rail=third_rail, tyres=tyres, wheel_r=0.42, bogie_base=2.1, leaf=leaf)
        for z, width, slide in singles:
            for sx in (-1, 1):
                single_door(m, sx * (W / 2 - 0.006), z, width, floor, min(H - 0.5, floor + 2.0), slide, leaf=leaf)

    add(country, vid, name, description, "metro", speed, build, **fig)


def tram(country, vid, name, description, *, sections, speed, gauge, liv, W=2.65, H=3.45, power=("750V DC",),
         seats=60, standing=140, doors_per_section=1, kind="tram", hung=None, cut=None, floor=0.35, **f):
    """A tram of one or more body sections. Which of them stand on a bogie is the types' own arrangement (#1330):
    "alternating wheeled and suspended sections" in the multi-articulated low-floor trams (Wikipedia, "Siemens
    Combino"), so five sections on three bogies (Poznan's Combinos, the same article; CAF's Urbos 100, "5-car sets
    on 3 bogies", Wikipedia "CAF Urbos") and seven on four, six and eight axles."""
    n_doors = sum(doors_per_section for s in sections if s > 4)
    length = sum(sections)
    fig = dict(seats=seats, standing=standing, wheelchair=2, doors=n_doors, boarding=1.5, step_free=True, max_units=2,
               gauge=gauge, power=tuple(power), kind=kind,
               acc=1.3, brake=1.2, emergency=2.8, power_kw=round(20 * length), empty=round(1.3 * length, 1),
               gross=round(1.3 * length + (seats + standing) * 0.075, 1), axles=2 * sum(tram_bogies(sections, hung)),
               turn=18.0, grade=8.0, primary="overhead_wire", per_km=round(0.11 * length, 2),
               price=round(105_000 * length, -4), life_y=30, life_km=2_500_000, maint_km=1.2, maint_y=25_000, mdbf=25_000, noise=74)
    fig.update(f)
    add(country, vid, name, description, "tram", speed,
        lambda m: tram_car(m, sections, W, H, liv, gauge, floor=floor, doors_per_section=doors_per_section, hung=hung, cut=cut), **fig)


def high_speed(country, prefix, name, description, *, cars, speed, gauge, power, liv, L_end=25.0, L_mid=24.5, W=2.95, H=3.9,
               nose=7.5, seats_end=36, seats_mid=68, power_car=False, double=False, kwh_car=3.0, available, discontinued=None,
               mid_name=None, second_gauge=0, end_extra=None, floor=1.15, **f):
    """A high-speed trainset: an end car with a streamlined nose at each end (a power car or a driving passenger
    car) and `cars - 2` middle cars of their own model. floor: the cars' floor at the doors (#1371)."""
    mid_id = prefix + "-car"
    end_id = prefix + "-end"
    end_fig = dict(seats=0 if power_car else seats_end, standing=0, wheelchair=0 if power_car else 1, doors=0 if power_car else 1,
                   boarding=3.0, max_units=2, gauge=gauge, second_gauge=second_gauge, power=tuple(power), kind="high_speed",
                   cars=cars, middle=mid_id, acc=0.5, brake=0.6, emergency=1.0, power_kw=1000 * cars,
                   empty=68.0 if power_car else 58.0, gross=68.0 if power_car else 62.0, turn=150.0, grade=3.5,
                   primary="overhead_wire", per_km=round(kwh_car * cars, 1),
                   price=5_000_000 if power_car else 4_000_000, life_y=30, life_km=15_000_000, maint_km=0.9, maint_y=30_000,
                   mdbf=100_000, age_share=0.4, noise=92, available=available, discontinued=discontinued)
    end_fig.update(f)
    if end_extra:
        end_fig.update(end_extra)
    end_zs = [] if power_car else [-L_end / 2 + 1.6]
    add(country, end_id, name, description, "train", speed,
        lambda m: rail_car(m, L_end, W, H, liv, gauge, floor=floor, ends=("bullet", None), nose=nose, door_zs=end_zs, door_w=0.9,
                           pan=-L_end / 2 + 4.0 if power_car else None, leaf=liv["body"], windows=not power_car), **end_fig)
    mid_fig = dict(seats=seats_mid, standing=0, wheelchair=1, crew=0, doors=1, boarding=3.0, max_units=max(2, cars - 2),
                   gauge=gauge, second_gauge=second_gauge, kind=end_fig["kind"], acc=0.0, brake=0.6, emergency=1.0,
                   empty=48.0 if double else 44.0, gross=55.0 if double else 50.0, turn=150.0, grade=0.0,
                   price=3_000_000 if double else 2_500_000, life_y=30, life_km=15_000_000, maint_km=0.28, maint_y=15_000,
                   mdbf=300_000, available=available, discontinued=discontinued)
    add(country, mid_id, mid_name or (name.split(",")[0] + ", middle car"),
        "A middle car of the " + name[0].lower() + name[1:].split(",")[0] + ", for the cars between its ends.", "train", speed,
        lambda m: rail_car(m, L_mid, W, H + (0.4 if double else 0.0), liv, gauge, floor=floor, ends=(None, None),
                           door_zs=[L_mid / 2 - 1.6], door_w=0.9, double=double, door_y=(1.15, 3.1) if floor == 1.15 else (floor, floor + 1.95),
                           pan=None if power_car or not power else 0.0,
                           leaf=liv["body"]), **mid_fig)



# --- An articulated commuter unit (#941) --------------------------------------
# A four-car articulated unit after the CP 3400 series, drawn car by car: a
# driving car at each end and two middle cars named in the driving car's
# `formation` (the back half drawn turned round by the game). The cars share
# their bogies (Jacobs bogies): each car draws the half of a shared bogie
# under its own end, one wheelset and its half of the frame, so two cars
# coupled make the whole bogie at their joint, and the unit has five bogies
# (2'(Bo)'(Bo)'(Bo)'2'). Sliding double doors, two a side on every car, in
# yellow door areas; a black window band; a raked windscreen over a black
# lamp band; an automatic coupler; rear-view mirrors on the cab sides that
# fold out on the leading cab (mirror+z); one pantograph, on the second car
# at its end towards the third, that stays up under wires both ways.

ART_NOSE = 1.5  # metres from the body's end to the coupler's head


def art_slope(m, mat, zf, tip, top, low, t0, t1, hw, out=0.012):
    """A thin panel on the raked front, from t0 to t1 down the slope (0 at
    the top, at zf and height `top`; 1 at the foot, at tip and height
    `low`), hw either side of the middle, `out` proud of the slope."""
    dz, dy = tip - zf, low - top
    n = (dz * dz + dy * dy) ** 0.5
    nz, ny = -dy / n, dz / n  # the slope's outward normal: forwards and up
    pts = []
    for off in (0.0, out):
        for x, t in ((-hw, t0), (hw, t0), (hw, t1), (-hw, t1)):
            pts.append((x, top + dy * t + ny * off, zf + dz * t + nz * off))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def art_half_bogie(m, z_end, sgn, gauge_mm, r, base):
    """Half of a bogie shared by two cars (a Jacobs bogie), under this car's
    end at z_end (sgn +1 its front, -1 its back): its half of the frame and
    the wheelset under this car; the next car draws the other half."""
    g = gauge_mm / 1000.0
    reach = base / 2 + 0.35
    m.box("paint_black", -g / 2 - 0.35, g / 2 + 0.35, 0.3, 0.8, *sorted((z_end, z_end - sgn * reach)))
    for sx in (-1, 1):
        spin_wheel(m, "steel", sx * g / 2, r, z_end - sgn * base / 2, r, 0.14)


def art_mirror(m, W, y, z):
    """The cab's rear-view mirrors, one each side: a node mirror+z hinged at
    its origin on the cab side, modelled folded flat along the body towards
    the car's middle; the game swings it out about its Y axis while this end
    leads the train (ModelMotion.MirrorDegrees)."""
    for sx in (-1, 1):
        c = m.child("mirror+z", (sx * (W / 2 - 0.05), y, z))
        c.box("paint_black", *sorted((0.0, sx * 0.04)), -0.03, 0.03, -0.24, 0.0)
        c.box("paint_black", *sorted((0.0, sx * 0.045)), -0.2, 0.12, -0.4, -0.22)


def art_car(m, L, W, H, liv, gauge, floor, *, doors, cab=False, pan=None, wheel_r=0.425, base=2.6):
    """One car of the articulated unit, L long over its ends: a half of a
    shared bogie under each inner end and, on a driving car, a whole bogie
    under the cab at +Z. doors: z of each double door, both sides. pan: z of
    its one pantograph."""
    hl = L / 2
    bw = W - 0.04
    zr = -hl + 0.15
    zf = hl - ART_NOSE if cab else hl - 0.15
    top = H - 0.4
    # The body: grey sides, the roof, and the dark equipment below the floor between the bogies.
    m.box(liv["body"], -bw / 2, bw / 2, floor - 0.05, top, zr, zf)
    m.taper(liv["roof"], bw, bw - 0.9, top, H, zr, zf, zr + 0.1, zf - 0.1)
    zb_cab = hl - ART_NOSE - 1.7
    skirt_front = zb_cab - base / 2 - 0.45 if cab else hl - base / 2 - 0.45
    m.box(liv["under"], -bw / 2 + 0.15, bw / 2 - 0.15, 0.6, floor - 0.05, -hl + base / 2 + 0.45, skirt_front)
    # Gangway bellows at the inner ends, within the car's length.
    for end, sgn in ((zr, -1), (zf, 1)):
        if sgn > 0 and cab:
            continue
        m.box("rubber", -0.85, 0.85, floor - 0.1, top - 0.1, *sorted((end, end + sgn * 0.15)))
    # Running gear: half of a shared bogie under each inner end, a whole bogie under the cab.
    art_half_bogie(m, -hl, -1, gauge, wheel_r, base)
    if cab:
        bogie_at(m, zb_cab, gauge, wheel_r, base)
    else:
        art_half_bogie(m, hl, 1, gauge, wheel_r, base)
    # Yellow door areas from the floor to the roof; on a driving car the yellow runs on from the door
    # behind the cab to the nose.
    area = 2.2
    yellow = [(z - area / 2, z + area / 2) for z in doors]
    if cab:
        z_cab = max(doors) - area / 2
        yellow = [(a, b) for a, b in yellow if a < z_cab] + [(z_cab, zf)]
    for a, b in yellow:
        side_boxes(m, liv["door_area"], W - 0.01, floor - 0.05, top, a, b, proud=0.01)
    # The black window band, with its windows, between the door areas; the cab's own side window.
    band0, band1 = floor + 0.8, floor + 1.9
    spans = [(zr + 0.2, zf - 0.2)]
    for a, b in sorted(yellow):
        out = []
        for s0, s1 in spans:
            if b <= s0 or a >= s1:
                out.append((s0, s1))
                continue
            if a > s0:
                out.append((s0, a))
            if b < s1:
                out.append((b, s1))
        spans = out
    for a, b in spans:
        if b - a < 0.6:
            continue
        side_boxes(m, liv["band"], W - 0.01, band0, band1, a, b, proud=0.01)
        n = max(1, int(round((b - a - 0.3) / 1.75)))
        step = (b - a - 0.3) / n
        for k in range(n):
            z = a + 0.15 + k * step
            side_boxes(m, "glass", W, band0 + 0.1, band1 - 0.1, z + 0.08, z + step - 0.08, proud=0.005)
    if cab:
        side_boxes(m, liv["band"], W - 0.002, floor + 0.7, top - 0.2, zf - 1.75, zf - 0.3, proud=0.005)
        side_boxes(m, "glass", W, floor + 0.9, top - 0.4, zf - 1.6, zf - 0.45, proud=0.004)
    # The doors: 1.4 m double leaves in the door area's yellow, with tall windows.
    for z in doors:
        for sx in (-1, 1):
            door(m, sx * (W / 2 - 0.006), z, 1.4, floor, floor + 2.0, leaf="glass", frame=liv["door_area"])
    # Roof: air conditioning over the saloon.
    m.box(liv["roof"], -0.7, 0.7, H - 0.05, H + 0.25, -2.0, 2.0)
    if pan is not None:
        # The one pantograph, its breaker and insulators beside it, towards the car's middle.
        pantograph(m, pan, H, H + 0.75, "pantograph")
        inner = pan + 2.2 if pan < 0 else pan - 2.2
        m.box("paint_grey", -0.45, 0.45, H - 0.05, H + 0.3, inner - 0.6, inner + 0.6)
        for dz in (-0.35, 0.35):
            m.tube("red_paint", (0.0, H + 0.3, inner + dz), (0.0, H + 0.55, inner + dz), 0.07, 0.07, seg=6)
    if cab:
        art_cab(m, zf, hl, W, H, floor, liv)


def art_cab(m, zf, hl, W, H, floor, liv):
    """The driving end from the body's end zf to the coupler's head at hl:
    a yellow lower front, the raked windscreen above it with the destination
    display at its top, the black lamp band with a headlight outboard and a
    red tail light inboard each side (lit lenses headlight+z and
    taillight+z, #932), the automatic coupler in its recess below (#933:
    units couple nose to nose), and the rear-view mirrors (mirror+z)."""
    bw = W - 0.04
    top = H - 0.4
    tip = hl - 0.15
    foot = floor + 0.9
    # The lower front, narrowing a little to the tip, and the raked upper front above it.
    loft(m, liv["door_area"], zf, bw, 0.55, foot, tip, bw - 0.3, 0.6, foot - 0.05)
    loft(m, liv["door_area"], zf, bw, foot, top, tip, bw - 0.3, foot - 0.05, foot + 0.05)
    art_slope(m, "glass", zf, tip, top, foot + 0.05, 0.14, 0.93, bw / 2 - 0.3)
    art_slope(m, liv["band"], zf, tip, top, foot + 0.05, 0.02, 0.12, 0.95)
    # The black lamp band across the lower front, its lamps, and grilles at its outer corners.
    m.box(liv["band"], -bw / 2 + 0.2, bw / 2 - 0.2, floor + 0.2, floor + 0.78, tip - 0.02, tip + 0.01)
    for sx in (-1, 1):
        m.box("paint_grey", *sorted((sx * 0.75, sx * 1.2)), floor + 0.3, floor + 0.68, tip, tip + 0.012)
        head = m.child("headlight+z", (sx * 0.98, floor + 0.49, tip + 0.02))
        head.box("light_head", -0.1, 0.1, -0.1, 0.1, -0.004, 0.006)
        tail = m.child("taillight+z", (sx * 0.5, floor + 0.49, tip + 0.02))
        tail.box("light_tail", -0.07, 0.07, -0.07, 0.07, -0.004, 0.006)
        m.box("paint_black", *sorted((sx * 0.85, sx * 1.25)), 0.7, 0.98, tip - 0.01, tip + 0.012)
    # The automatic coupler in a dark recess over the obstacle deflector, its head at the car's end.
    m.box("paint_black", -0.45, 0.45, 0.68, 1.22, tip - 0.01, tip + 0.006)
    m.box("paint_black", -bw / 2 + 0.3, bw / 2 - 0.3, 0.3, 0.6, zf, tip - 0.05)
    m.box("steel", -0.1, 0.1, 0.85, 1.05, tip, hl - 0.12)
    m.box("paint_grey", -0.22, 0.22, 0.78, 1.12, hl - 0.12, hl)
    art_mirror(m, W, floor + 1.55, zf - 0.12)


def articulated_unit(country, prefix, name, description, *, speed, gauge, power, liv, L_end, L_mid, W, H, floor,
                     seats, standing, wheelchair, empty, gross, coupler, units, available, kw, acc, per_km,
                     price_end, price_mid):
    """A four-car articulated unit (#941): the driving car (`prefix`),
    carrying the unit's figures for the whole train, and its two middle
    models: `-pan` (car 2, the pantograph at its end towards car 3) and
    `-car` (car 3, drawn turned round). seats, standing, wheelchair, empty
    and gross are per model, in that order: driving car, pan, car. Axles: a
    driving car has its cab bogie and half a shared bogie (3), a middle car
    half of two (2)."""
    pan_id, car_id = prefix + "-pan", prefix + "-car"
    common = dict(boarding=1.5, step_free=True, gauge=gauge, kind="commuter", brake=0.9, emergency=1.2, turn=150.0,
                  life_y=35, life_km=6_000_000, mdbf=60_000, age_share=0.5, noise=80, available=available, articulated=True)
    he, hm = L_end / 2, L_mid / 2
    add(country, prefix, name, description, "train", speed,
        lambda m: art_car(m, L_end, W, H, liv, gauge, floor, doors=[he - ART_NOSE - 2.75, -he + 2.4], cab=True),
        **dict(common, seats=seats[0], standing=standing[0], wheelchair=wheelchair[0], crew=1, doors=2, max_units=units,
               power=tuple(power), cars=4, middle=car_id, formation=(pan_id, car_id), coupler=coupler,
               acc=acc, power_kw=kw, empty=empty[0], gross=gross[0], axles=3, grade=3.5,
               primary="overhead_wire", per_km=per_km, price=price_end, maint_km=0.7, maint_y=22_000))
    mid = dict(common, crew=0, doors=2, max_units=units, acc=0.0, power_kw=0.0, axles=2, grade=0.0, price=price_mid,
               maint_km=0.3, maint_y=8_000)
    add(country, pan_id, "Articulated commuter unit, pantograph car",
        "The second car of the four-car articulated commuter unit, with its one pantograph and a door at each end.", "train", speed,
        lambda m: art_car(m, L_mid, W, H, liv, gauge, floor, doors=[hm - 2.4, -hm + 2.4], pan=-hm + 1.6),
        **dict(mid, seats=seats[1], standing=standing[1], wheelchair=wheelchair[1], empty=empty[1], gross=gross[1]))
    add(country, car_id, "Articulated commuter unit, middle car",
        "The third car of the four-car articulated commuter unit, with a door at each end.", "train", speed,
        lambda m: art_car(m, L_mid, W, H, liv, gauge, floor, doors=[hm - 2.4, -hm + 2.4]),
        **dict(mid, seats=seats[2], standing=standing[2], wheelchair=wheelchair[2], empty=empty[2], gross=gross[2]))


# --- A tilting unit (#932) ----------------------------------------------------
# A six-car Pendolino-type tilting unit, drawn car by car: an end car with the
# raked nose at each end, four cars between them of three models named in the
# end car's `formation` (the back half drawn turned round by the game), bodies
# drawn in above the windows so they can lean, bogies as `bogie` nodes that
# stay on the track while the body leans (docs/ASSETS.md, Moving parts),
# single-leaf plug doors at the car ends on both sides, and one pantograph on
# each of the two middle cars, named for the end it stands at, so the game
# raises only the trailing one of the two.

def tilting_body(m, z0, z1, W, floor, H, liv):
    """A tilting car's body from z0 to z1: straight sides to the top of the
    windows, then the sides and roof drawn in (the narrow upper body that lets
    it lean in the loading gauge). Returns the waist height."""
    bw = W - 0.04
    waist = floor + 1.65
    m.box(liv["body"], -bw / 2, bw / 2, floor - 0.35, waist, z0, z1)
    m.taper(liv["body"], bw, bw - 0.56, waist, H - 0.28, z0, z1, z0, z1)
    m.taper(liv["roof"], bw - 0.56, bw - 1.5, H - 0.28, H, z0, z1, z0 + 0.1, z1 - 0.1)
    return waist


def tilting_nose(m, zs, nose, W, floor, H, liv):
    """The raked nose from the body's front end zs, `nose` metres long to its tip:
    sections drawn in three bands (below the waist, the drawn-in sides, the roof)
    so it meets the body's own section; the windscreen on its slope, a dark
    lower front, lamps, and the cover of the automatic coupler at the tip."""
    bw = W - 0.04
    fl = floor
    waist = fl + 1.65
    # (t, bottom, waist, cantrail, top, widths at each)
    secs = [
        (0.00, fl - 0.35, waist, H - 0.28, H, bw, bw, bw - 0.56, bw - 1.5),
        (0.30, fl - 0.35, waist - 0.05, H - 0.6, H - 0.4, bw * 0.98, bw * 0.97, bw - 0.8, bw - 1.65),
        (0.60, fl - 0.32, fl + 1.05, fl + 1.5, fl + 1.72, bw * 0.92, bw * 0.88, bw * 0.7, bw * 0.45),
        (0.85, fl - 0.3, fl + 0.55, fl + 0.82, fl + 0.94, bw * 0.78, bw * 0.7, bw * 0.5, bw * 0.3),
        (1.00, fl - 0.28, fl + 0.2, fl + 0.33, fl + 0.4, bw * 0.55, bw * 0.5, bw * 0.36, bw * 0.2),
    ]
    tip = zs + nose - 0.02

    def band(mat, a, b, ya, yb, wa, wb):
        za, zb = zs + (tip - zs) * a[0], zs + (tip - zs) * b[0]
        p = [(-a[wa] / 2, a[ya], za), (a[wa] / 2, a[ya], za), (a[wb] / 2, a[yb], za), (-a[wb] / 2, a[yb], za),
             (-b[wa] / 2, b[ya], zb), (b[wa] / 2, b[ya], zb), (b[wb] / 2, b[yb], zb), (-b[wb] / 2, b[yb], zb)]
        m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])

    for i in range(len(secs) - 1):
        a, b = secs[i], secs[i + 1]
        band(liv["front"] if i >= 2 else liv["body"], a, b, 1, 2, 5, 6)   # below the waist: the dark lower front at the tip
        band("glass" if i == 1 else liv["body"], a, b, 2, 3, 6, 7)          # drawn-in sides: the windscreen on the slope
        band(liv["roof"] if i < 2 else liv["body"], a, b, 3, 4, 7, 8)       # roof: dark over the cab
    # The lamp clusters low on the nose, each side of the coupler cover: a headlight and, outboard, a red tail
    # light, in a dark housing. The lit lenses are parts (headlight+z, taillight+z) the game draws only at the
    # train's front and back ends (#932); the cover over the automatic coupler at the tip (#933: units couple nose to nose).
    for sx in (-1, 1):
        m.box("paint_black", *sorted((sx * 0.33, sx * 0.72)), fl - 0.07, fl + 0.14, tip - 0.05, tip + 0.005)
        m.box("paint_grey", *sorted((sx * 0.36, sx * 0.53)), fl - 0.04, fl + 0.11, tip, tip + 0.008)
        m.box("paint_grey", *sorted((sx * 0.57, sx * 0.69)), fl - 0.04, fl + 0.11, tip, tip + 0.008)
        head = m.child("headlight+z", (sx * 0.445, fl + 0.035, tip + 0.012))
        head.box("light_head", -0.08, 0.08, -0.07, 0.07, -0.004, 0.006)
        tail = m.child("taillight+z", (sx * 0.63, fl + 0.035, tip + 0.012))
        tail.box("light_tail", -0.055, 0.055, -0.07, 0.07, -0.004, 0.006)
    m.box(liv["front"], -0.3, 0.3, fl - 0.27, fl + 0.12, tip - 0.5, zs + nose)


def plug_door(m, sx, zc, width, y0, y1, slide, W, liv):
    """A single-leaf plug door in the side at x = sx * W / 2 (sx -1 is the right
    side, glTF): a dark doorway and a lime outline on the body, and the leaf, a
    child node named for the way it slides open (`door-z` towards -Z, `door+z`
    towards +Z), that the game slides its own depth along the body at stops."""
    x = W / 2 - 0.006
    hw = width / 2
    m.box("paint_black", sx * (x - 0.03), sx * (x + 0.002), y0, y1, zc - hw, zc + hw)
    for a, b, c, d in ((zc - hw - 0.06, zc - hw, y0, y1 + 0.06), (zc + hw, zc + hw + 0.06, y0, y1 + 0.06), (zc - hw, zc + hw, y1, y1 + 0.06)):
        m.box(liv["line"], *sorted((sx * (x - 0.01), sx * (x + 0.004))), c, d, a, b)
    h = (y1 - y0) / 2
    leaf = m.child("door+z" if slide > 0 else "door-z", (sx * x, (y0 + y1) / 2, zc))
    leaf.box(liv["body"], *sorted((sx * -0.012, sx * 0.0035)), -h, h, -hw + 0.02, hw - 0.02)
    leaf.box("glass", *sorted((sx * -0.01, sx * 0.005)), h - 0.75, h - 0.15, -hw + 0.18, hw - 0.18)


def tilting_bogie(m, z, gauge_mm, r=0.445, base=2.7):
    """A bogie as a `bogie` node at z: frame and four turning wheels. It stays
    on the track while the body above it leans (docs/ASSETS.md, Moving parts)."""
    g = gauge_mm / 1000.0
    b = m.child("bogie", (0.0, 0.0, z))
    b.box("livery_charcoal", -g / 2 - 0.35, g / 2 + 0.35, 0.3, 0.82, -base / 2 - 0.4, base / 2 + 0.4)
    for dz in (-base / 2, base / 2):
        for sx in (-1, 1):
            spin_wheel(b, "steel", sx * g / 2, r, dz, r, 0.14)


def tilting_car(m, L, W, H, liv, gauge, floor, *, nose=0.0, doors=(), cab=False, pan=None, bar=0.0):
    """One car of a tilting unit, L long, its front (+Z) the nose when `nose` > 0
    (an end car) or a gangway. doors: (z, slide) of each plug door, both sides.
    pan: z of its pantograph (named for the end it stands at). bar: metres of
    the window band left blank at its +Z end for a bar's counter and kitchen."""
    hl = L / 2
    bw = W - 0.04
    zf = hl - nose if nose else hl - 0.15
    zr = -hl + 0.15
    waist = tilting_body(m, zr, zf, W, floor, H, liv)
    if nose:
        tilting_nose(m, zf, nose, W, floor, H, liv)
    # Gangway bellows at the inner ends, within the car's length.
    for end, sgn in ((zr, -1), (zf, 1)):
        if sgn > 0 and nose:
            continue
        m.box("rubber", -0.75, 0.75, floor - 0.1, H - 0.45, *sorted((end, end + sgn * 0.15)))
    # Bogies: one under the cab, set back from the nose, on an end car.
    zb_front = hl - nose - 1.7 if nose else hl - 3.45
    zb_rear = -hl + 3.45
    for z in (zb_front, zb_rear):
        tilting_bogie(m, z, gauge)
    # The dark skirt over the equipment between the bogies.
    m.box(liv["front"], -bw / 2 + 0.12, bw / 2 - 0.12, 0.55, floor - 0.35, zb_rear + 1.95, zb_front - 1.95)
    # The window band: dark, edged above by the lime line, broken at the doors; on an end car the cab's own side window.
    gaps = [(z - 0.55, z + 0.55) for z, _ in doors]
    band0, band1 = zr + 0.5, (zf - 2.3 if cab else zf - 0.5)
    y0, y1 = floor + 0.72, floor + 1.47
    spans = [(band0, band1)]
    for g0, g1 in sorted(gaps):
        out = []
        for a, b in spans:
            if g1 <= a or g0 >= b:
                out.append((a, b))
                continue
            if g0 > a:
                out.append((a, g0))
            if g1 < b:
                out.append((g1, b))
        spans = out
    for a, b in spans:
        if b - a < 0.6:
            continue
        side_boxes(m, liv["band"], W - 0.01, y0, y1, a, b, proud=0.01)
        side_boxes(m, liv["line"], W - 0.01, y1, y1 + 0.06, a, b, proud=0.01)
        # Windows, about one to each pair of seats; a bar's counter and kitchen have none.
        start, stop = a, b - (bar if bar and b == spans[-1][1] else 0.0)
        n = int((stop - start - 0.4) // 2.15)
        if n <= 0:
            continue
        pad = (stop - start - n * 2.15) / 2
        for k in range(n):
            z = start + pad + k * 2.15 + 0.55
            side_boxes(m, "glass", W, y0 + 0.08, y1 - 0.07, z, z + 1.05, proud=0.01)
    if cab:
        side_boxes(m, "glass", W - 0.01, floor + 0.85, waist - 0.05, zf - 1.9, zf - 0.25, proud=0.01)
        side_boxes(m, liv["line"], W - 0.01, waist - 0.05, waist + 0.01, zf - 1.9, zf - 0.25, proud=0.01)
        # The crew's door behind the cab, outlined; it does not open at stops.
        side_boxes(m, "paint_black", W - 0.01, floor - 0.1, waist - 0.1, zf - 2.25, zf - 2.2, proud=0.01)
        side_boxes(m, "paint_black", W - 0.01, floor - 0.1, waist - 0.1, zf - 1.65, zf - 1.6, proud=0.01)
    for z, slide in doors:
        for sx in (-1, 1):
            plug_door(m, sx, z, 0.9, floor - 0.15, floor + 1.95, slide, W, liv)
    # Roof: air conditioning over the saloon.
    m.box(liv["roof"], -0.65, 0.65, H - 0.05, H + 0.22, -2.0, 2.0)
    if pan is not None:
        # The pantograph over the bogie at that end, its breaker and insulators beside it, towards the middle.
        name = "pantograph+z" if pan > 0 else "pantograph-z"
        pantograph(m, pan, H, H + 0.75, name)
        inner = pan - 2.4 if pan > 0 else pan + 2.4
        m.box("paint_grey", -0.45, 0.45, H - 0.05, H + 0.3, inner - 0.6, inner + 0.6)
        for dz in (-0.35, 0.35):
            m.tube("red_paint", (0.0, H + 0.3, inner + dz), (0.0, H + 0.55, inner + dz), 0.07, 0.07, seg=6)


def tilting_unit(country, prefix, name, description, *, speed, gauge, power, liv, L_end, L_mid, W, H, floor, nose,
                 seats, wheelchair, empty, gross, tilt, coupler, units, available, kw, per_km, price_end, price_mid):
    """A six-car tilting unit (#932): the end car (`prefix`), carrying the unit's
    figures for the whole train, and its three middle models: `-car` (cars 2
    and 5), `-bar` (car 3: the bar, a pantograph) and `-pan` (car 4: a
    pantograph). seats, wheelchair, empty and gross are per model, in that
    order: end, car, bar, pan."""
    car_id, bar_id, pan_id = prefix + "-car", prefix + "-bar", prefix + "-pan"
    common = dict(standing=0, boarding=3.0, step_free=False, gauge=gauge, kind="intercity", brake=0.8, emergency=1.2,
                  turn=150.0, life_y=35, life_km=12_000_000, maint_y=30_000, mdbf=120_000, age_share=0.4, noise=84,
                  tilt=tilt, available=available)
    hl_end, hl_mid = L_end / 2, L_mid / 2
    # The end car: passenger door at its inner end, sliding towards the middle of the car.
    add(country, prefix, name, description, "train", speed,
        lambda m: tilting_car(m, L_end, W, H, liv, gauge, floor, nose=nose, cab=True, doors=[(-hl_end + 1.1, 1)]),
        **dict(common, seats=seats[0], wheelchair=wheelchair[0], crew=1, doors=1, max_units=units, power=tuple(power),
               cars=6, middle=car_id, formation=(car_id, bar_id, pan_id, car_id), coupler=coupler,
               acc=0.5, power_kw=kw, empty=empty[0], gross=gross[0], axles=4, grade=3.5,
               primary="overhead_wire", per_km=per_km, price=price_end, maint_km=1.6))
    mid = dict(common, crew=0, acc=0.0, power_kw=0.0, axles=4, grade=0.0, price=price_mid, maint_km=0.6)
    both_ends = [(hl_mid - 1.1, -1), (-hl_mid + 1.1, 1)]
    add(country, car_id, "Tilting intercity unit, middle car",
        "A middle car of the six-car tilting unit, the second from each end, with a door at each end.", "train", speed,
        lambda m: tilting_car(m, L_mid, W, H, liv, gauge, floor, doors=both_ends),
        **dict(mid, seats=seats[1], wheelchair=wheelchair[1], doors=2, max_units=2 * units, empty=empty[1], gross=gross[1]))
    add(country, bar_id, "Tilting intercity unit, bar car",
        "The third car of the six-car tilting unit: the bar, and one of the unit's two pantographs.", "train", speed,
        lambda m: tilting_car(m, L_mid, W, H, liv, gauge, floor, doors=[(-hl_mid + 1.1, 1)], pan=hl_mid - 3.45, bar=7.5),
        **dict(mid, seats=seats[2], wheelchair=wheelchair[2], doors=1, max_units=units, empty=empty[2], gross=gross[2]))
    add(country, pan_id, "Tilting intercity unit, pantograph car",
        "The fourth car of the six-car tilting unit, with the other pantograph and a door at each end.", "train", speed,
        lambda m: tilting_car(m, L_mid, W, H, liv, gauge, floor, doors=both_ends, pan=hl_mid - 3.45),
        **dict(mid, seats=seats[3], wheelchair=wheelchair[3], doors=2, max_units=units, empty=empty[3], gross=gross[3]))


# --- A double-deck commuter unit (#936) ---------------------------------------
# A four-car double-deck unit after the CP 3500 series, drawn car by car: a
# driving car at each end and two intermediate trailers named in the driving
# car's `formation` (the back half drawn turned round by the game). Each car
# has a low lower deck in the well between its bogies and high-floored ends
# over them, where its doors are: double-leaf sliding doors, two a side on
# every car. A driving car has a boxy cab with a raked windscreen, a white
# equipment room behind it, two lamp clusters low on the nose (headlight and
# tail light, lit only at the train's ends, #932), an automatic coupler, and
# its pantograph at its inner end on a lowered roof, named pantograph-z, so
# under wires only the one at its car's trailing end rises: the leading
# driving car's.

def dd_raked(zfront, rake, y0, y1, y):
    """The z of a cab front raked back by `rake` between heights y0 and y1."""
    return zfront - rake * min(1.0, max(0.0, (y - y0) / (y1 - y0)))


def dd_panel(m, mat, zfront, rake, r0, r1, x0, x1, y0, y1):
    """A thin panel on the raked cab front (windscreen, destination display)."""
    pts = []
    for dz in (-0.01, 0.012):
        for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1)):
            pts.append((x, y, dd_raked(zfront, rake, r0, r1, y) + dz))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def dd_door(m, sx, zc, width, y0, y1, W, liv):
    """A double-leaf sliding door in the side at x = sx * W / 2 (sx -1 is the
    right side, glTF): a dark doorway, and two leaves, child nodes door-z and
    door+z that the game slides apart along the body at stops, each by its own
    width. Each leaf in the body colour with a tall narrow window and a white
    lower panel."""
    x = W / 2 - 0.006
    half = width / 2
    h = (y1 - y0) / 2
    m.box("paint_black", *sorted((sx * (x - 0.03), sx * (x + 0.002))), y0, y1, zc - half, zc + half)
    for sz, name in ((-1, "door-z"), (1, "door+z")):
        c = m.child(name, (sx * x, (y0 + y1) / 2, zc + sz * half / 2))
        c.box(liv["body"], *sorted((sx * -0.012, sx * 0.0035)), -h, h, -half / 2 + 0.01, half / 2 - 0.01)
        c.box(liv["door_lower"], *sorted((sx * -0.01, sx * 0.005)), -h + 0.02, -h + 0.8, -half / 2 + 0.03, half / 2 - 0.03)
        c.box("glass", *sorted((sx * -0.01, sx * 0.005)), 0.0, h - 0.2, -0.09, 0.09)


def dd_section(m, z0, z1, W, bottom, top, mat, liv):
    """A stretch of body from z0 to z1, its sides from `bottom` up to `top`, with the grey lower band."""
    bw = W - 0.04
    m.box(mat, -bw / 2, bw / 2, bottom, top, z0, z1)
    side_boxes(m, liv["lower"], W, bottom, bottom + 0.32, z0 + 0.02, z1 - 0.02)


def dd_car(m, L, W, H, liv, gauge, *, cab, wheel_r, door_w, door_zs, bogies, well, ends, pan=None):
    """One car of the double-deck unit, L long over couplers. well: (z0, z1) of
    the low lower deck. ends: the high-floored stretches (z0, z1) at either end,
    over the bogies. cab: the front (+Z) is a driving cab, (z of the equipment
    room's start, z of the cab's start). pan: (z0, z1) of the lowered roof at the
    inner end, its pantograph in the middle of it."""
    hl = L / 2
    bw = W - 0.04
    top = H - 0.35
    high, low = 0.9, 0.45
    zr = -hl + 0.15
    zf = (hl - 0.6) if cab else hl - 0.15
    # The body: the well, the high ends, and on a driving car the white equipment room.
    dd_section(m, well[0], well[1], W, low, top, liv["body"], liv)
    for z0, z1 in ends:
        dd_section(m, z0, z1, W, high, top, liv["body"], liv)
    if pan:
        dd_section(m, pan[0], pan[1], W, high, top - 0.35, liv["body"], liv)
        m.box(liv["roof"], -bw / 2 + 0.05, bw / 2 - 0.05, top - 0.35, top - 0.27, pan[0], pan[1])
    roof0 = pan[1] if pan else zr
    roof1 = cab[1] if cab else zf
    m.taper(liv["roof"], bw, bw - 0.8, top, H, roof0, roof1, roof0 + 0.05, roof1 - 0.05)
    # Gangway bellows at the inner ends.
    for end, sgn in ((zr, -1), (zf, 1)):
        if sgn > 0 and cab:
            continue
        m.box("rubber", -0.75, 0.75, 1.1, 3.3, *sorted((end, end + sgn * 0.15)))
    # Windows: both decks along the well, broken where the doors are.
    gaps = [(z - door_w / 2 - 0.2, z + door_w / 2 + 0.2) for z in door_zs]
    window_row(m, W, well[0] + 0.3, well[1] - 0.3, 1.0, 1.8, gaps, pane=1.7)
    window_row(m, W, well[0] + 0.3, well[1] - 0.3, 2.7, 3.5, gaps, pane=1.7)
    # A small window over each high end, beyond its door.
    for z0, z1 in ends:
        spans = [(z0 + 0.25, z1 - 0.25)]
        for g0, g1 in gaps:
            spans = [piece for a, b in spans for piece in ((a, min(b, g0)), (max(a, g1), b)) if piece[1] > piece[0]]
        for a, b in spans:
            if b - a > 0.5:
                c = (a + b) / 2
                side_boxes(m, "glass", W, 2.3, 3.0, c - min(0.35, (b - a) / 2 - 0.05), c + min(0.35, (b - a) / 2 - 0.05), proud=0.015)
    if pan:
        side_boxes(m, "glass", W, 2.0, 2.9, pan[0] + 0.6, pan[1] - 0.6, proud=0.015)
    for z in door_zs:
        for sx in (-1, 1):
            dd_door(m, sx, z, door_w, high + 0.15, high + 2.1, W, liv)
    for z in bogies:
        bogie_at(m, z, gauge, wheel_r, 2.5)
    if pan:
        # The pantograph on the lowered roof, the breaker and its insulators beside it, towards the car's middle.
        zp = (pan[0] + pan[1]) / 2 - 0.3
        roof = top - 0.27
        pantograph(m, zp, roof, H + 0.45, "pantograph-z" if zp < 0 else "pantograph+z")
        m.box("paint_grey", -0.4, 0.4, roof, roof + 0.22, pan[1] - 0.75, pan[1] - 0.2)
        for dx in (-0.25, 0.25):
            m.tube("red_paint", (dx, roof + 0.22, pan[1] - 0.48), (dx, roof + 0.45, pan[1] - 0.48), 0.06, 0.06, seg=6)
    if cab:
        dd_cab(m, cab, zf, hl, W, H, liv)


def dd_cab(m, cab, zf, hl, W, H, liv):
    """The driving end: the white equipment room with louvres and the crew's door,
    the boxy cab with its raked windscreen and blue roof cap, the lamp clusters
    low on the nose (lit lenses headlight+z and taillight+z, #932), and the
    automatic coupler on the nose (#933: two units couple nose to nose)."""
    bw = W - 0.04
    top = H - 0.35
    high = 0.9
    z_room, z_cab = cab
    rake = 0.3
    dd_section(m, z_room, z_cab, W, high, top, liv["end"], liv)
    side_boxes(m, "paint_grey", W, 2.0, 3.3, z_room + 0.4, z_cab - 0.5, proud=0.015)       # louvres
    # The cab: a white lower front, the raked upper front, and a blue cap over the roof.
    m.box(liv["end"], -bw / 2, bw / 2, high - 0.15, 2.2, z_cab, zf)
    side_boxes(m, liv["lower"], W, high - 0.15, high + 0.17, z_cab + 0.02, zf - 0.02)
    m.taper(liv["end"], bw, bw, 2.2, top, z_cab, zf, z_cab, zf - rake)
    m.taper(liv["cap"], bw, bw - 0.7, top, H - 0.05, z_cab - 0.05, zf - rake, z_cab - 0.05, zf - rake - 0.4)
    dd_panel(m, "glass", zf, rake, 2.2, top, -bw / 2 + 0.2, bw / 2 - 0.2, 2.35, 3.35)       # windscreen
    dd_panel(m, "paint_black", zf, rake, 2.2, top, -0.95, 0.95, 3.45, 3.75)                 # destination display
    # The cab's side window and the crew's door behind it (outlined: it does not open at stops).
    side_boxes(m, "glass", W, 2.35, 3.2, z_cab + 0.9, zf - 0.6, proud=0.015)
    for z in (z_cab + 0.08, z_cab + 0.72):
        side_boxes(m, "paint_black", W, high + 0.1, 3.3, z, z + 0.05, proud=0.015)
    side_boxes(m, "glass", W, 2.3, 3.0, z_cab + 0.3, z_cab + 0.55, proud=0.015)
    # Two lamp clusters low on the nose: a headlight outboard and a red tail light inboard, in grey housings.
    for sx in (-1, 1):
        m.box("paint_grey", *sorted((sx * 0.6, sx * 1.12)), 1.5, 1.76, zf - 0.02, zf + 0.006)
        head = m.child("headlight+z", (sx * 0.98, 1.63, zf + 0.012))
        head.box("light_head", -0.08, 0.08, -0.08, 0.08, -0.004, 0.006)
        tail = m.child("taillight+z", (sx * 0.76, 1.63, zf + 0.012))
        tail.box("light_tail", -0.065, 0.065, -0.065, 0.065, -0.004, 0.006)
    # The automatic coupler in a dark recess over the obstacle deflector, its head at the car's end.
    m.box("paint_black", -0.45, 0.45, 0.62, 1.35, zf - 0.01, zf + 0.004)
    m.box(liv["lower"], -bw / 2 + 0.2, bw / 2 - 0.2, 0.3, high - 0.15, zf - 0.6, zf - 0.02)
    m.box("steel", -0.1, 0.1, 0.94, 1.14, zf, hl - 0.15)
    m.box("paint_grey", -0.22, 0.22, 0.86, 1.22, hl - 0.15, hl)


def double_deck_unit(country, prefix, name, description, *, speed, gauge, power, liv, L_end, L_mid, W, H,
                     seats, standing, wheelchair, empty, gross, wheel_r, door_w, coupler, units, available,
                     kw, per_km, price_end, price_mid):
    """A four-car double-deck unit (#936): the driving car (`prefix`), carrying
    the unit's figures for the whole train, and its intermediate trailer
    (`-car`), twice in the `formation`. seats, standing, wheelchair, empty,
    gross, wheel_r and door_w are per model: (driving car, trailer)."""
    car_id = prefix + "-car"
    common = dict(boarding=1.5, step_free=False, gauge=gauge, kind="commuter", brake=0.9, emergency=1.2, turn=150.0,
                  life_y=35, life_km=6_000_000, mdbf=60_000, age_share=0.5, noise=82, available=available)
    he, hm = L_end / 2, L_mid / 2
    # The driving car: the cab and equipment room at +Z, a door behind them and one at the inner end,
    # the lower deck between, the pantograph on the lowered roof at the inner end.
    end_layout = dict(cab=(he - 5.85, he - 3.2), door_zs=[he - 7.05, -he + 4.0], bogies=[he - 5.55, -he + 2.45],
                      well=(-he + 4.85, he - 8.25), ends=[(-he + 3.15, -he + 4.85), (he - 8.25, he - 5.85)],
                      pan=(-he + 0.15, -he + 3.15))
    add(country, prefix, name, description, "train", speed,
        lambda m: dd_car(m, L_end, W, H, liv, gauge, wheel_r=wheel_r[0], door_w=door_w[0], **end_layout),
        **dict(common, seats=seats[0], standing=standing[0], wheelchair=wheelchair[0], crew=1, doors=2, max_units=units,
               power=tuple(power), cars=4, middle=car_id, formation=(car_id, car_id), coupler=coupler,
               acc=0.9, power_kw=kw, empty=empty[0], gross=gross[0], axles=4, grade=3.5,
               primary="overhead_wire", per_km=per_km, price=price_end, maint_km=0.8, maint_y=25_000))
    # The trailer: a door at each end over the bogies, the lower deck between them.
    mid_layout = dict(cab=None, door_zs=[hm - 2.3, -hm + 2.3], bogies=[hm - 2.2, -hm + 2.2],
                      well=(-hm + 4.0, hm - 4.0), ends=[(-hm + 0.15, -hm + 4.0), (hm - 4.0, hm - 0.15)])
    add(country, car_id, "Double-deck commuter unit, intermediate car",
        "One of the two intermediate double-deck cars of the four-car commuter unit, with a wide door at each end.", "train", speed,
        lambda m: dd_car(m, L_mid, W, H, liv, gauge, wheel_r=wheel_r[1], door_w=door_w[1], **mid_layout),
        **dict(common, seats=seats[1], standing=standing[1], wheelchair=wheelchair[1], crew=0, doors=2, max_units=2 * units,
               acc=0.0, power_kw=0.0, empty=empty[1], gross=gross[1], axles=4, grade=0.0, price=price_mid,
               maint_km=0.4, maint_y=10_000))


# --- A dual-voltage double-deck RER unit (#997) --------------------------------
# After the RER NG (SNCF Z 58000 and Z 58500, Alstom with Bombardier, in
# service from 2023 on RER E and from 2024 on RER D), in its two lengths: six
# cars (112 m) and seven (130 m). A single-deck motor end car at each end with
# the cab, two double-deck motor cars inside them and two or three
# double-deck trailers in the middle, every car on two bogies of its own (not
# articulated). Wide gangways, two double-leaf doors a side on every car
# (1.3 m behind the cab, 1.95 m elsewhere) and level boarding at the doors
# behind the cabs. A pantograph on each end car at its inner end, on a
# lowered roof (pantograph-z): under wires only the leading end car's rises,
# for 25 kV 50 Hz and 1.5 kV DC alike. Lamps (headlight+z, taillight+z) and
# rear-view mirrors (mirror+z) at the cab, by direction; an automatic coupler
# on the nose, two units coupled at most.

RNG_HIGH = 1.0   # the vestibules' and the end car's floor, at the platform
RNG_LOW = 0.45   # the double-deck cars' lower deck, in the well between the bogies


def rng_glazing(m, W, z0, z1, y0, y1, gaps, liv, pane=1.6):
    """A dark band along both sides from z0 to z1 with windows in it, broken at the gaps (doors)."""
    spans = [(z0, z1)]
    for g0, g1 in gaps:
        spans = [piece for a, b in spans for piece in ((a, min(b, g0)), (max(a, g1), b)) if piece[1] > piece[0]]
    for a, b in spans:
        if b - a > 0.4:
            side_boxes(m, liv["band"], W, y0 - 0.08, y1 + 0.08, a, b, proud=0.012)
    window_row(m, W, z0, z1, y0, y1, gaps, pane=pane)


def rng_door(m, sx, zc, width, W, liv):
    """A double-leaf sliding door at platform level, in a dark frame: dd_door's
    leaves (door-z, door+z) in the door colour, under a lit strip."""
    dd_door(m, sx, zc, width, RNG_HIGH + 0.05, RNG_HIGH + 2.0, W, dict(liv, body=liv["door"]))
    x = W / 2
    m.box(liv["band"], *sorted((sx * (x - 0.025), sx * (x + 0.004))), RNG_HIGH + 2.0, RNG_HIGH + 2.18,
          zc - width / 2 - 0.08, zc + width / 2 + 0.08)


def rng_bogie(m, z, gauge, r, motor):
    """A bogie; a motor bogie with its two traction motors between the wheelsets."""
    bogie_at(m, z, gauge, r, 2.5)
    if motor:
        g = gauge / 1000.0
        for dz in (-0.55, 0.55):
            m.box("paint_grey", -g / 2 + 0.15, g / 2 - 0.15, 0.25, 0.65, z + dz - 0.25, z + dz + 0.25)


def rng_roof(m, W, H, z0, z1, liv):
    """The roof crown from z0 to z1."""
    bw = W - 0.04
    m.taper(liv["roof"], bw, bw - 0.9, H - 0.35, H, z0, z1, z0 + 0.05, z1 - 0.05)


def rng_gangway(m, z, sgn):
    """The wide gangway's bellows at an inner end (sgn +1 at the car's front)."""
    m.box("rubber", -0.95, 0.95, RNG_HIGH - 0.05, 3.45, *sorted((z, z + sgn * 0.15)))


def rng_double_car(m, L, W, H, liv, gauge, *, door_w, motor, wheel_r):
    """An intermediate double-deck car, L long over its gangways: a vestibule
    over each bogie at platform level with a double-leaf door a side, the
    lower deck in the well between them and the upper deck over it; a motor
    car has motor bogies and its converter on the roof over one vestibule."""
    hl = L / 2
    bw = W - 0.04
    top = H - 0.35
    z_end = hl - 0.15
    vest = 3.9  # each vestibule's length from the car's end
    well = (-hl + vest, hl - vest)
    # The body: the well down to the lower deck, the vestibules over the bogies, the grey skirt.
    m.box(liv["body"], -bw / 2, bw / 2, RNG_LOW, top, well[0], well[1])
    side_boxes(m, liv["lower"], W, RNG_LOW, RNG_LOW + 0.3, well[0] + 0.02, well[1] - 0.02)
    for z0, z1 in ((-z_end, well[0]), (well[1], z_end)):
        m.box(liv["body"], -bw / 2, bw / 2, RNG_HIGH - 0.1, top, z0, z1)
        side_boxes(m, liv["lower"], W, RNG_HIGH - 0.1, RNG_HIGH + 0.05, z0 + 0.02, z1 - 0.02)
    rng_roof(m, W, H, -z_end, z_end, liv)
    for z, sgn in ((-z_end, -1), (z_end, 1)):
        rng_gangway(m, z, sgn)
    # Both decks' windows along the well, in dark bands; a small window over each vestibule's stairs.
    rng_glazing(m, W, well[0] + 0.2, well[1] - 0.2, 0.95, 1.85, [], liv)
    rng_glazing(m, W, well[0] + 0.2, well[1] - 0.2, 2.65, 3.55, [], liv)
    door_zs = (hl - 2.1, -hl + 2.1)
    for zd in door_zs:
        zs = zd - math.copysign(door_w / 2 + 0.55, zd)
        side_boxes(m, "glass", W, 3.15, 3.6, *sorted((zs, zs - math.copysign(0.45, zd))), proud=0.015)
        for sx in (-1, 1):
            rng_door(m, sx, zd, door_w, W, liv)
    for zb in (hl - 2.2, -hl + 2.2):
        rng_bogie(m, zb, gauge, wheel_r, motor)
    if motor:
        # The traction converter's housing on the roof over the front vestibule, with its grilles.
        m.box("paint_grey", -bw / 2 + 0.35, bw / 2 - 0.35, H - 0.05, H + 0.2, hl - 3.7, hl - 0.6)
        for dz in (-2.9, -2.1, -1.3):
            m.box("paint_black", -0.6, 0.6, H + 0.2, H + 0.215, hl + dz - 0.3, hl + dz + 0.3)


def rng_end_car(m, L, W, H, liv, gauge, *, wheel_r):
    """The single-deck motor end car, L long from its inner gangway to the
    coupler's head on the nose (+Z): the cab, a 1.3 m door behind it with the
    gap filler for level boarding, the saloon at platform level with tall
    windows, a 1.95 m door near the inner end, the transformer and converters
    under the floor, and the pantograph on a lowered roof at the inner end
    with the breaker and insulators beside it (pantograph-z)."""
    hl = L / 2
    bw = W - 0.04
    top = H - 0.35
    zr = -hl + 0.15          # the inner end, at the gangway
    zf = hl - 0.55           # the body's end at the nose; the coupler reaches to hl
    z_cab = zf - 2.35        # where the cab starts
    pan = (zr, zr + 4.0)     # the lowered roof over the inner end
    door_front, door_back = z_cab - 1.05, -hl + 3.3
    # The body at platform level, its grey skirt, and the lowered roof's walls at the inner end.
    m.box(liv["body"], -bw / 2, bw / 2, RNG_HIGH - 0.1, top - 0.35, zr, z_cab)
    m.box(liv["body"], -bw / 2, bw / 2, top - 0.35, top, pan[1], z_cab)
    side_boxes(m, liv["lower"], W, RNG_HIGH - 0.1, RNG_HIGH + 0.05, zr + 0.02, z_cab - 0.02)
    m.box(liv["roof"], -bw / 2 + 0.05, bw / 2 - 0.05, top - 0.35, top - 0.27, pan[0], pan[1])
    rng_roof(m, W, H, pan[1], z_cab + 0.3, liv)
    rng_gangway(m, zr, -1)
    # Equipment under the floor between the bogies: the transformer in the middle, converters either side.
    m.box("paint_black", -bw / 2 + 0.3, bw / 2 - 0.3, 0.42, RNG_HIGH - 0.1, -hl + 5.6, hl - 6.2)
    m.box("paint_grey", -bw / 2 + 0.25, bw / 2 - 0.25, 0.5, RNG_HIGH - 0.15, -2.2, 2.2)
    # Tall saloon windows in a dark band; the doors; the bogies (both motor bogies).
    gaps = [(z - w / 2 - 0.25, z + w / 2 + 0.25) for z, w in ((door_front, 1.3), (door_back, 1.95))]
    rng_glazing(m, W, door_back - 1.2, z_cab - 0.1, 1.9, 3.25, gaps, liv, pane=1.8)
    side_boxes(m, "glass", W, 2.0, 2.9, zr + 0.4, door_back - 1.35, proud=0.015)
    for sx in (-1, 1):
        rng_door(m, sx, door_front, 1.3, W, liv)
        rng_door(m, sx, door_back, 1.95, W, liv)
        # The gap filler's step under the door behind the cab, for level boarding.
        m.box("paint_grey", *sorted((sx * (W / 2 - 0.1), sx * (W / 2 - 0.01))), RNG_HIGH - 0.12, RNG_HIGH - 0.04,
              door_front - 0.7, door_front + 0.7)
    for zb in (hl - 4.4, -hl + 2.6):
        rng_bogie(m, zb, gauge, wheel_r, True)
    # The pantograph on the lowered roof, towards the car's middle, with the breaker and two insulators.
    roof = top - 0.27
    zp = (pan[0] + pan[1]) / 2 - 0.4
    pantograph(m, zp, roof, H + 0.45, "pantograph-z")
    m.box("paint_grey", -0.4, 0.4, roof, roof + 0.22, pan[1] - 0.95, pan[1] - 0.3)
    for dx in (-0.25, 0.25):
        m.tube("red_paint", (dx, roof + 0.22, pan[1] - 0.62), (dx, roof + 0.47, pan[1] - 0.62), 0.06, 0.06, seg=6)
    m.tube("paint_grey", (0.0, roof + 0.3, zp + 0.9), (0.0, roof + 0.3, pan[1] - 0.95), 0.04, 0.04, seg=6)
    rng_cab(m, z_cab, zf, hl, W, H, liv)


def rng_cab(m, z_cab, zf, hl, W, H, liv):
    """The cab from z_cab to the body's end zf, the coupler's head at hl: a
    white front narrowing to a rounded nose, the black mask with the wide
    raked windscreen and the destination display above it, a lamp strip each
    side under the mask (a white headlight outboard, a red tail light inboard:
    headlight+z and taillight+z, #932), the coupler in its recess over the
    deflector (#933: units couple nose to nose), the cab's side window and the
    crew's door, and the rear-view mirrors (mirror+z, #941)."""
    bw = W - 0.04
    top = H - 0.35
    foot = 1.85      # the mask's foot, at the top of the lower front
    tip = zf         # the lower front's end
    rake = 0.75      # how far the windscreen leans back at the roof
    # The lower front: full width at the cab's start, narrowing and rounding to the nose.
    loft(m, liv["end"], z_cab, bw, 0.55, foot, tip, bw - 0.5, 0.6, foot)
    # The upper front: the black mask leaning back to the roof, and the roof's cap over it.
    loft(m, liv["mask"], z_cab, bw, foot, top, tip - rake, bw - 0.45, foot, top)
    loft(m, liv["mask"], tip - rake, bw - 0.45, foot, top, tip, bw - 0.5, foot, foot + 0.9)
    m.taper(liv["roof"], bw, bw - 0.9, top, H - 0.02, z_cab, tip - rake - 0.1, z_cab + 0.05, tip - rake - 0.5)
    m.box(liv["end"], -bw / 2, bw / 2, RNG_HIGH - 0.1, foot, z_cab - 0.3, z_cab + 0.02)
    # The windscreen and the destination display on the mask.
    art_slope(m, "paint_black", tip - rake, tip, top, foot + 0.9, 0.02, 0.14, 0.8)
    art_slope(m, "glass", tip - rake, tip, top, foot + 0.9, 0.17, 0.98, bw / 2 - 0.45)
    dd_panel(m, "glass", tip, 0.0, foot, foot + 0.9, -bw / 2 + 0.45, bw / 2 - 0.45, foot + 0.12, foot + 0.82)
    # A turquoise line framing the mask's foot, as in the livery.
    m.box(liv["door"], -bw / 2 + 0.26, bw / 2 - 0.26, foot - 0.08, foot, tip - 0.02, tip + 0.008)
    # A lamp strip each side under the mask: a headlight outboard and a red tail light inboard.
    for sx in (-1, 1):
        m.box("paint_black", *sorted((sx * 0.45, sx * 1.15)), 1.45, 1.7, tip - 0.02, tip + 0.006)
        head = m.child("headlight+z", (sx * 0.95, 1.575, tip + 0.012))
        head.box("light_head", -0.14, 0.14, -0.06, 0.06, -0.004, 0.006)
        tail = m.child("taillight+z", (sx * 0.62, 1.575, tip + 0.012))
        tail.box("light_tail", -0.1, 0.1, -0.05, 0.05, -0.004, 0.006)
    # The automatic coupler in a dark recess over the deflector, its head at the car's end.
    m.box("paint_black", -0.5, 0.5, 0.65, 1.3, tip - 0.01, tip + 0.004)
    m.box(liv["lower"], -bw / 2 + 0.35, bw / 2 - 0.35, 0.3, 0.6, z_cab + 0.6, tip - 0.05)
    m.box("steel", -0.1, 0.1, 0.9, 1.1, tip, hl - 0.15)
    m.box("paint_grey", -0.22, 0.22, 0.82, 1.18, hl - 0.15, hl)
    # The cab's side window and the crew's door behind it (outlined: it does not open at stops).
    side_boxes(m, "glass", W, 2.05, 3.2, z_cab + 0.9, z_cab + 1.6, proud=0.015)
    for z in (z_cab + 0.05, z_cab + 0.75):
        side_boxes(m, "paint_black", W, RNG_HIGH, 3.3, z, z + 0.05, proud=0.015)
    side_boxes(m, "glass", W, 2.3, 3.0, z_cab + 0.25, z_cab + 0.55, proud=0.015)
    art_mirror(m, W, 2.55, z_cab + 1.7)


def rer_unit(country, prefix, name, description, *, cars, speed, gauge, power, liv, L_end, L_mid, W, H,
             seats, standing, wheelchair, empty, gross, wheel_r, door_w, coupler, units, available, kw, acc,
             per_km, price):
    """The dual-voltage double-deck RER unit (#997) in its lengths: for each
    entry of `cars` (6, 7), a driving end car `prefix-<cars>` carrying that
    train's figures and its `formation` (motor car, trailers, motor car),
    and the shared intermediate cars `prefix-motor` and `prefix-trailer`.
    seats, standing, wheelchair, empty, gross, wheel_r and price are per
    model: (end car, motor car, trailer); acc, per_km, description and
    available by train length (the intermediate cars from the first)."""
    motor_id, trailer_id = prefix + "-motor", prefix + "-trailer"
    common = dict(boarding=1.3, step_free=True, gauge=gauge, kind="commuter", brake=1.15, emergency=1.25, turn=150.0,
                  life_y=40, life_km=8_000_000, mdbf=80_000, age_share=0.5, noise=80, available=min(available.values()),
                  power=tuple(power))
    for n in cars:
        trailers = n - 4
        add(country, f"{prefix}-{n}", f"{name}, {n} cars", description[n], "train", speed,
            lambda m: rng_end_car(m, L_end, W, H, liv, gauge, wheel_r=wheel_r[0]),
            **dict(common, seats=seats[0], standing=standing[0], wheelchair=wheelchair[0], crew=1, doors=2, max_units=units,
                   cars=n, middle=trailer_id, formation=(motor_id,) + (trailer_id,) * trailers + (motor_id,),
                   coupler=coupler, acc=acc[n], power_kw=kw, available=available[n], empty=empty[0], gross=gross[0], axles=4, grade=4.0,
                   primary="overhead_wire", per_km=per_km[n], price=price[0], maint_km=1.0, maint_y=30_000))
    add(country, motor_id, f"{name}, double-deck motor car",
        "A double-deck motor car of the dual-voltage RER unit, next to an end car, with a wide door a side at each end.", "train", speed,
        lambda m: rng_double_car(m, L_mid, W, H, liv, gauge, door_w=door_w, motor=True, wheel_r=wheel_r[1]),
        **dict(common, seats=seats[1], standing=standing[1], wheelchair=wheelchair[1], crew=0, doors=2, max_units=2 * units,
               acc=0.0, power_kw=0.0, empty=empty[1], gross=gross[1], axles=4, grade=0.0, price=price[1],
               maint_km=0.5, maint_y=12_000))
    add(country, trailer_id, f"{name}, double-deck trailer",
        "A double-deck trailer from the middle of the dual-voltage RER unit, with a wide door a side at each end.", "train", speed,
        lambda m: rng_double_car(m, L_mid, W, H, liv, gauge, door_w=door_w, motor=False, wheel_r=wheel_r[2]),
        **dict(common, seats=seats[2], standing=standing[2], wheelchair=wheelchair[2], crew=0, doors=2, max_units=3 * units,
               acc=0.0, power_kw=0.0, empty=empty[2], gross=gross[2], axles=4, grade=0.0, price=price[2],
               maint_km=0.4, maint_y=10_000))


# A maglev car's floor over the track's line, where the game stands its trains (#1178): just over the guideway's running
# surface (1.3 m over the formation, which is 0.25 m over the line: 1.55 m), the height the game lays its platforms at
# (MaglevGuideway.CarFloorHeight).
MAGLEV_FLOOR = 1.7


def maglev(country, vid, name, description, *, cars, speed, liv, L=25.0, W=3.7, H=4.2, nose=6.0, seats=90, doors=2,
           kind="maglev", power=("20kV 50Hz",), kwh_car=6.0, available, floor=1.2, trough=False, **f):
    """A maglev or vacuum-tube car (issue #420): a streamlined body wrapped round its guideway, no pantograph or wheels
    to see (the skirts hide the levitation frames). Every car alike, the game couples `cars` of them; the guideway drives
    them (its power systems are the substations'), so they name no wire of their own to the route rules. A trough maglev
    (#1178, `running_gear = "trough"`) floats between the walls of a U-shaped guideway instead: no skirts, its running gear
    hidden in the trough's floor."""
    if trough:
        f.setdefault("running_gear", "trough")
    hl = L / 2
    zs = [hl * 0.4, -hl * 0.4] if doors == 2 else [0.0]
    fig = dict(seats=seats, standing=0, wheelchair=1, doors=doors, boarding=2.5, step_free=True, max_units=cars,
               gauge=STANDARD, power=tuple(power), kind=kind, cars=cars,
               acc=0.8, brake=0.8, emergency=1.2, power_kw=1500 * cars, empty=50.0, gross=58.0, turn=400.0, grade=10.0,
               primary="overhead_wire", per_km=round(kwh_car * cars, 1),
               price=12_000_000, life_y=30, life_km=12_000_000, maint_km=2.5, maint_y=80_000, mdbf=120_000, age_share=0.4, noise=78,
               available=available)
    fig.update(f)

    def build(m):
        rail_car(m, L, W, H, liv, STANDARD, floor=floor, ends=("bullet", "bullet"), nose=nose, door_zs=zs, door_w=1.1, leaf=liv["body"])
        if trough:
            return
        # The skirts down both sides round the guideway, over the levitation frames.
        skirt = liv.get("lower", "paint_grey")
        side_boxes(m, skirt, W, 0.15, floor, -hl + nose * 0.6, hl - nose * 0.6, proud=0.03)
        m.box(skirt, -W / 2, W / 2, 0.15, 0.3, -hl + nose * 0.6, hl - nose * 0.6)

    add(country, vid, name, description, "train", speed, build, **fig)


def hauled(country, loco_id, loco_name, loco_desc, coach_id, coach_name, coach_desc, *, cars, speed, gauge, power, loco_liv,
           coach_liv, kind="intercity", L_loco=19.0, W=2.95, H=4.2, L_coach=26.4, coach_H=4.0, electric=True, loco_nose=0.0,
           coach_seats=64, coach_double=False, coach_W=None, kw=5600, loco_mass=84.0, loco_axles=4, per_km=None,
           loco_dates=("1990", None), coach_dates=("1980", None), loco_speed=None, **f):
    """A locomotive and its coaches: one end car (the locomotive) and `cars - 1` coaches."""
    lf = dict(seats=0, standing=0, crew=1, doors=0, max_units=2, gauge=gauge, power=tuple(power) if electric else (), kind=kind,
              cars=cars, end_cars=1, middle=coach_id, acc=0.4, brake=0.5, emergency=0.9, power_kw=kw,
              empty=loco_mass, gross=loco_mass, axles=loco_axles, turn=80.0, grade=2.5,
              price=4_500_000, life_y=35, life_km=8_000_000, maint_km=1.0 if electric else 1.5, maint_y=40_000 if electric else 50_000,
              mdbf=100_000, age_share=0.4, available=loco_dates[0], discontinued=loco_dates[1])
    if electric:
        lf.update(primary="overhead_wire", per_km=per_km or 18.0, noise=88)
    else:
        lf.update(primary="diesel", per_km=per_km or 4.0, range_km=1800, noise=92, **diesel_emissions(per_km or 4.0))
    lf.update(f)
    add(country, loco_id, loco_name, loco_desc, "locomotive", loco_speed or speed,
        lambda m: locomotive(m, L_loco, W, H, loco_liv, gauge, electric=electric, axles=loco_axles, nose=loco_nose), **lf)
    cw = coach_W or W
    cf = dict(seats=coach_seats, standing=0, wheelchair=1, crew=0, doors=2, boarding=3.0, max_units=16, gauge=gauge, kind=kind,
              acc=0.0, brake=0.6, emergency=1.0, empty=52.0 if coach_double else 44.0, gross=60.0 if coach_double else 50.0,
              turn=150.0, grade=0.0, price=2_400_000 if coach_double else 1_800_000, life_y=40, life_km=8_000_000, maint_km=0.4,
              maint_y=8_000, mdbf=300_000, available=coach_dates[0], discontinued=coach_dates[1])
    add(country, coach_id, coach_name, coach_desc, "train", speed,
        lambda m: rail_car(m, L_coach, cw, coach_H, coach_liv, gauge, floor=1.15, ends=(None, None),
                           door_zs=[L_coach / 2 - 1.5, -L_coach / 2 + 1.5] if not coach_double else [L_coach * 0.22, -L_coach * 0.22],
                           door_w=0.9, double=coach_double, door_y=(0.6, 2.6) if coach_double else None, leaf=coach_liv["body"]), **cf)


# --- Four-axle intercity locomotives of one family (#940) --------------------
#
# Portugal's 5600 series (1993) and Spain's 252 series (1991), built together
# from one Siemens and Krauss-Maffei design (a forerunner of the EuroSprinter):
# the same Bo'Bo' body with a raked windscreen, a twin headlight in a housing on
# the roof edge above it, two lamp clusters low on the nose (a white headlight
# and a red tail light) beside small grilles, a cab door behind each cab, a long
# row of grilles along the upper side, two single-arm pantographs, buffers and
# a screw coupling, on coil-spring bogies. The lamps are parts by end
# (headlight±z, taillight±z, #932) the game draws only at the train's front and
# back; the pantographs are named for their end (pantograph±z), so the trailing
# one rises. Their coupler is `uic-screw`: two such trains of one gauge may run
# coupled. Figures by model below; see docs/ASSETS.md.

MATERIALS.update({
    "livery_light_grey": (0.74, 0.75, 0.76, 0.2, 0.45),
})

SCREW = "uic-screw"
_SOLID = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


# A cab band's faces, its sides split into two flat triangles each, from the back top
# corner to the front bottom one (a raked side is not flat as one quad).
_BAND = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (2, 1, 5), (2, 5, 6), (2, 3, 7, 6), (3, 0, 4), (3, 4, 7)]


def cab_band(m, mat, z_back, z_front0, z_front1, y0, y1, back_w, front_w):
    """One band of a cab front: a solid from the body's section at z_back to the
    front face, y0 to y1 high, the face's bottom edge at z_front0 and its top
    edge at z_front1 (a raked face); back_w and front_w its (bottom, top) widths."""
    p = [(-back_w[0] / 2, y0, z_back), (back_w[0] / 2, y0, z_back), (back_w[1] / 2, y1, z_back), (-back_w[1] / 2, y1, z_back),
         (-front_w[0] / 2, y0, z_front0), (front_w[0] / 2, y0, z_front0), (front_w[1] / 2, y1, z_front1), (-front_w[1] / 2, y1, z_front1)]
    m.solid(mat, p, _BAND)


def thin_pane(m, mat, corners, normal, out=0.012, back=0.01):
    """A pane on a sloping face: its four corners on the face, stood `out` proud along `normal` and `back` into it."""
    nx, ny, nz = normal
    p = [(x + nx * out, y + ny * out, z + nz * out) for x, y, z in corners]
    p += [(x - nx * back, y - ny * back, z - nz * back) for x, y, z in corners]
    m.solid(mat, p, _SOLID)


def sprinter_cab(m, sgn, zb, W, H, liv):
    """The cab at the body end zb (sgn +1 the +Z end, -1 the -Z end): its raked
    front in three bands (the lower nose, the windscreen band, the roof cap), the
    two-pane windscreen, the side windows, the twin roof headlight, the low lamp
    clusters and grilles, the buffer beam, buffers, screw coupling and hoses."""
    bw = W - 0.04
    ylo, ys, yc = 1.25, 2.3, 3.35     # bottom of the lower nose, of the windscreen, of the roof cap
    ds, dc, dt = 0.15, 0.95, 1.3      # how far back from zb the face is at those heights and at the roof
    back = 1.6                        # the cab's section joins the body this far back from zb

    def z(d):
        return sgn * (zb - d)

    zc = z(back)
    cab_band(m, liv["front"], zc, z(0.0), z(ds), ylo, ys, (bw, bw), (bw - 0.16, bw - 0.2))
    cab_band(m, liv["cab"], zc, z(ds), z(dc), ys, yc, (bw, bw), (bw - 0.2, bw - 0.5))
    cab_band(m, liv["cab"], zc, z(dc), z(dt), yc, H, (bw, bw - 0.9), (bw - 0.5, bw - 1.3))

    # The windscreen: two panes either side of a pillar, on the raked face.
    def screen(y, x_frac):
        s = (y - ys) / (yc - ys)
        half = ((bw - 0.2) + s * ((bw - 0.5) - (bw - 0.2))) / 2
        return x_frac * half, y, z(ds + s * (dc - ds))
    slope = (dc - ds) / (yc - ys)
    k = (1 + slope * slope) ** 0.5
    normal = (0.0, slope / k, sgn / k)
    for sx in (-1, 1):
        a, b = sorted((sx * 0.05, sx * 0.86))
        thin_pane(m, "glass", [screen(ys + 0.1, a), screen(ys + 0.1, b), screen(yc - 0.08, b), screen(yc - 0.08, a)], normal)
    # The wipers' dark bar under the windscreen.
    m.box("paint_black", -bw / 2 + 0.3, bw / 2 - 0.3, ys - 0.06, ys + 0.04, *sorted((z(ds - 0.01), z(ds + 0.06))))

    # The side windows of the cab, on the flat lower triangle of the windscreen band's side (from its back edge
    # to the diagonal to the front bottom corner), their front edge raked along that diagonal.
    def side(y, d, sx):
        return sx * (bw / 2 - 0.1 * (back - d) / (back - ds)), y, z(d)

    def diagonal(y):
        return back - (yc - y) / (yc - ys) * (back - ds)
    for sx in (-1, 1):
        y0, y1, rear = ys + 0.15, yc - 0.3, back - 0.08
        corners = [side(y0, rear, sx), side(y0, diagonal(y0) + 0.1, sx), side(y1, diagonal(y1) + 0.1, sx), side(y1, rear, sx)]
        thin_pane(m, "glass", corners, (sx * 1.0, 0.0, 0.0), out=0.015)

    # The twin headlight in its housing on the roof edge above the windscreen.
    head = "headlight+z" if sgn > 0 else "headlight-z"
    tail = "taillight+z" if sgn > 0 else "taillight-z"
    m.box(liv["cab"], -0.4, 0.4, yc + 0.03, yc + 0.27, *sorted((z(dc + 0.02), z(dc + 0.45))))
    m.box("paint_black", -0.34, 0.34, yc + 0.07, yc + 0.23, *sorted((z(dc + 0.01), z(dc + 0.03))))
    for sx in (-1, 1):
        lamp = m.child(head, (sx * 0.16, yc + 0.15, z(dc + 0.005)))
        lamp.box("light_head", -0.1, 0.1, -0.06, 0.06, *sorted((sgn * -0.004, sgn * 0.006)))

    # The lamp clusters low on the nose (a white headlight inboard, a red tail light outboard),
    # each beside a small grille, on the lower nose's slight rake.
    yl = 1.85
    dl = ds * (yl - ylo) / (ys - ylo)
    for sx in (-1, 1):
        m.box("paint_black", *sorted((sx * 0.74, sx * 1.27)), yl - 0.14, yl + 0.14, *sorted((z(dl - 0.02), z(dl + 0.3))))
        lamp = m.child(head, (sx * 0.9, yl, z(dl - 0.025)))
        lamp.box("light_head", -0.1, 0.1, -0.09, 0.09, *sorted((sgn * -0.004, sgn * 0.006)))
        lamp = m.child(tail, (sx * 1.15, yl, z(dl - 0.025)))
        lamp.box("light_tail", -0.065, 0.065, -0.065, 0.065, *sorted((sgn * -0.004, sgn * 0.006)))
        m.box("paint_grey", *sorted((sx * 0.3, sx * 0.64)), yl - 0.17, yl + 0.17, *sorted((z(dl - 0.02), z(dl + 0.3))))
        for j in range(4):
            y = yl - 0.13 + j * 0.08
            m.box("paint_black", *sorted((sx * 0.32, sx * 0.62)), y, y + 0.025, *sorted((z(dl - 0.03), z(dl))))

    # The buffer beam, the obstacle deflector under it, buffers, the screw coupling's hook and link, hoses.
    m.box(liv["lower"], -bw / 2 + 0.06, bw / 2 - 0.06, 0.8, ylo, *sorted((z(0.0), z(0.5))))
    m.taper(liv["lower"], 2.3, 2.7, 0.22, 0.8, *sorted((z(0.0), z(0.35))), *sorted((z(0.0), z(0.5))))
    for sx in (-1, 1):
        m.tube("paint_black", (sx * 0.875, 1.06, z(0.0)), (sx * 0.875, 1.06, z(-0.3)), 0.11, 0.11, seg=8)
        m.tube("paint_black", (sx * 0.875, 1.06, z(-0.3)), (sx * 0.875, 1.06, z(-0.4)), 0.22, 0.22, seg=10)
        m.tube("rubber", (sx * 0.32, 0.95, z(0.0)), (sx * 0.4, 0.72, z(-0.22)), 0.035, 0.035, seg=6)
    m.box("steel", -0.07, 0.07, 0.98, 1.14, *sorted((z(0.0), z(-0.3))))
    m.box("steel", -0.05, 0.05, 0.84, 1.08, *sorted((z(-0.26), z(-0.33))))


def sprinter_bogie(m, z, gauge_mm, mat, r=0.625, base=3.0):
    """A two-axle coil-spring bogie centred on z: side frames outside the wheels,
    an axle box and a coil spring over it at each wheel, a cross beam; four wheels of radius r."""
    g = gauge_mm / 1000.0
    xo = g / 2 + 0.22
    for sx in (-1, 1):
        m.box(mat, *sorted((sx * (xo - 0.1), sx * (xo + 0.1))), 0.5, 0.95, z - base / 2 - 0.45, z + base / 2 + 0.45)
        for dz in (-base / 2, base / 2):
            m.box(mat, *sorted((sx * (xo - 0.13), sx * (xo + 0.13))), r - 0.17, r + 0.17, z + dz - 0.2, z + dz + 0.2)
            m.frustum("paint_black", sx * xo, z + dz, 0.13, 0.13, 0.95, 1.22, seg=8)
    m.box(mat, -xo, xo, 0.6, 0.88, z - 0.35, z + 0.35)
    for dz in (-base / 2, base / 2):
        for sx in (-1, 1):
            spin_wheel(m, "steel", sx * g / 2, r, z + dz, r, 0.14)


def sprinter_loco(m, L, W, H, liv, gauge, buf=0.4, pivots=10.5):
    """The locomotive, L long over the buffers (each `buf` long), W wide, its roof
    H high, on two bogies `pivots` apart: the body, a cab at each end, the side
    grilles, the cab doors, the roof equipment and two pantographs named for
    their end. liv: body, cab (windscreen band and roof cap), front (lower nose),
    lower (lower band, buffer beams, underframe), roof, bogie; optional panel
    (the side between the cab doors), line (a thin line along the lower side)
    and door (the cab doors, else the cab's colour)."""
    bw = W - 0.04
    zb = L / 2 - buf
    zc = zb - 1.6
    yc = 3.35
    floor = 1.25
    # Underframe: the solebar along the whole body, equipment between the bogies.
    m.box(liv["lower"], -bw / 2 + 0.04, bw / 2 - 0.04, 1.05, floor, -zb + 0.4, zb - 0.4)
    m.box(liv["lower"], -1.15, 1.15, 0.55, 1.05, -(pivots / 2 - 2.25), pivots / 2 - 2.25)
    # The body between the cabs: straight sides, a rounded roof.
    m.box(liv["body"], -bw / 2, bw / 2, floor, yc, -zc, zc)
    m.taper(liv["roof"], bw, bw - 0.9, yc, H, -zc, zc, -zc, zc)
    for sgn in (1, -1):
        sprinter_cab(m, sgn, zb, W, H, liv)
    if liv.get("panel"):
        side_boxes(m, liv["panel"], W - 0.03, floor + 0.45, yc, -(zb - 2.55), zb - 2.55)
    side_boxes(m, liv["lower"], W - 0.03, floor, floor + 0.45, -zc, zc)
    if liv.get("line"):
        side_boxes(m, liv["line"], W - 0.02, floor + 0.52, floor + 0.6, -zc, zc)
    # The cab doors behind each cab, outlined, each with a small window.
    for sgn in (1, -1):
        a, b = sorted((sgn * (zb - 2.45), sgn * (zb - 1.75)))
        side_boxes(m, "paint_black", W - 0.016, floor + 0.08, yc - 0.2, a - 0.04, b + 0.04)
        side_boxes(m, liv.get("door", liv["cab"]), W - 0.008, floor + 0.1, yc - 0.24, a, b)
        side_boxes(m, "glass", W, yc - 0.85, yc - 0.42, a + 0.15, b - 0.15)
    # The long row of grilles along the upper side, in panels.
    g0, g1 = -(zb - 2.75), zb - 2.75
    n = int((g1 - g0) // 1.3)
    step = (g1 - g0) / n
    for k in range(n):
        a, b = g0 + k * step + 0.05, g0 + (k + 1) * step - 0.05
        side_boxes(m, "paint_grey", W - 0.016, 2.55, 3.2, a, b)
        for j in range(5):
            y = 2.6 + j * 0.12
            side_boxes(m, "paint_black", W, y, y + 0.03, a + 0.06, b - 0.06)
    # Bogies under the body.
    for z in (-pivots / 2, pivots / 2):
        sprinter_bogie(m, z, gauge, liv["bogie"])
    # The roof: two pantographs over the bogies, the main breaker and its insulators between them, the roof line.
    zp = pivots / 2 - 0.5
    pantographs(m, [-zp, zp], H, H + 0.75)
    m.box(liv["roof"], -0.5, 0.5, H - 0.05, H + 0.25, -1.3, 1.3)
    for dz in (-0.5, 0.5):
        m.tube("red_paint", (0.0, H + 0.25, dz), (0.0, H + 0.5, dz), 0.07, 0.07, seg=6)
    for z in (-zp + 1.0, -2.0, 2.0, zp - 1.0):
        m.tube("red_paint", (0.0, H - 0.05, z), (0.0, H + 0.3, z), 0.05, 0.05, seg=6)
    m.tube("steel", (0.0, H + 0.32, -zp + 0.9), (0.0, H + 0.32, zp - 0.9), 0.03, 0.03, seg=6)


def sprinter(country, vid, name, description, *, L, liv, gauge, power, kind, speed, kw, mass, train, available,
             W=3.0, H=3.85, per_km=18.0, price=4_500_000, **f):
    """One of the family (#940): a locomotive and its usual train (`train`: cars in
    all and the coach's id, in the same pack). Figures per locomotive; its
    acceleration and energy are for that train. Held to the pack's axle limit (#919)."""
    fig = dict(seats=0, standing=0, crew=1, doors=0, max_units=2, gauge=gauge, power=tuple(power), kind=kind,
               cars=train[0], end_cars=1, middle=train[1], coupler=SCREW,
               acc=0.4, brake=0.5, emergency=0.9, power_kw=kw, empty=mass, gross=mass, axles=4, turn=80.0, grade=2.5,
               primary="overhead_wire", per_km=per_km, noise=88,
               price=price, life_y=35, life_km=8_000_000, maint_km=1.0, maint_y=40_000, mdbf=100_000, age_share=0.4,
               available=available)
    fig.update(f)
    if fig["gross"] / fig["axles"] > axle_limit(country):
        sys.exit(f"{vid}: over {axle_limit(country)} t an axle")
    add(country, vid, name, description, "locomotive", speed, lambda m: sprinter_loco(m, L, W, H, liv, gauge), **fig)


def intercity_coach(country, cid, name, description, *, speed, gauge, liv, kind="intercity", L=26.4, W=2.95, H=4.0,
                    seats=64, dates=("1980", None)):
    """A locomotive-hauled intercity coach, with the figures and model `hauled` gives its coaches."""
    cf = dict(seats=seats, standing=0, wheelchair=1, crew=0, doors=2, boarding=3.0, max_units=16, gauge=gauge, kind=kind,
              acc=0.0, brake=0.6, emergency=1.0, empty=44.0, gross=50.0,
              turn=150.0, grade=0.0, price=1_800_000, life_y=40, life_km=8_000_000, maint_km=0.4,
              maint_y=8_000, mdbf=300_000, available=dates[0], discontinued=dates[1])
    add(country, cid, name, description, "train", speed,
        lambda m: rail_car(m, L, W, H, liv, gauge, floor=1.15, ends=(None, None), door_zs=[L / 2 - 1.5, -L / 2 + 1.5],
                           door_w=0.9, double=False, door_y=None, leaf=liv["body"]), **cf)


def city_bus(country, vid, name, description, *, liv, L=12.0, side=-1, double=False, articulated=False, available, **f):
    if double:
        fig = dict(seats=64, standing=23, wheelchair=1, doors=2, boarding=2.5, step_free=True,
                   acc=1.2, brake=1.3, emergency=5.0, power_kw=190, empty=12.5, gross=18.5, axles=2, turn=11.0, grade=14.0,
                   primary="diesel", per_km=0.38, range_km=600, secondary="battery", s_km=0, s_range=1, powertrain="parallel",
                   co2=1000, nox=0.3, pm=10, noise=74, price=380_000, life_y=15, life_km=900_000, residual=3,
                   maint_km=0.4, maint_y=3_500, growth=4, mdbf=15_000, age_share=0.4)
    elif articulated:
        fig = dict(seats=45, standing=100, wheelchair=2, doors=3, boarding=2.0, step_free=True,
                   acc=1.2, brake=1.3, emergency=5.0, power_kw=300, empty=18.5, gross=29.0, axles=3, turn=11.8, grade=14.0,
                   primary="battery", per_km=1.4, range_km=250, co2=0, noise=68, price=750_000, life_y=15, life_km=900_000,
                   residual=3, maint_km=0.3, maint_y=4_000, growth=4, mdbf=18_000, age_share=0.4)
    else:
        fig = dict(seats=30, standing=60, wheelchair=1, doors=3, boarding=2.0, step_free=True,
                   acc=1.3, brake=1.3, emergency=5.0, power_kw=220, empty=11.5, gross=19.0, axles=2, turn=11.0, grade=15.0,
                   primary="diesel", per_km=0.42, range_km=500, co2=1110, nox=0.6, pm=15, noise=77, price=280_000,
                   life_y=15, life_km=900_000, residual=3, maint_km=0.35, maint_y=3_000, growth=4, mdbf=15_000, age_share=0.4)
    fig.update(mode="road", gauge=0, available=available, side=("left" if side > 0 else "right"))
    fig.update(f)
    add(country, vid, name, description, "bus", 80,
        lambda m: bus(m, L, liv, side=side, double=double, articulated=articulated, n_doors=fig["doors"]), **fig)


def both_sides(country, vid, name, description, **kw):
    """A bus for right-hand traffic and its -lh twin with the doors on the left (docs/ASSETS.md, Left-hand traffic)."""
    city_bus(country, vid, name, description, side=-1, **kw)
    city_bus(country, vid + "-lh", name + " (left-hand traffic)", description + " Doors on the left, for driving on the left.", side=1, **kw)


# =============================================================================
# The countries
# =============================================================================

IBERIAN, STANDARD, METRE, CAPE = 1668, 1435, 1000, 1067
# Lisbon's tramways (#568): 900 mm, narrower than metre gauge, for the steep and tight streets of the old town.
LISBON = 900
AC25 = "25kV 50Hz"
AC15 = "15kV 16.7Hz"
DC3 = "3kV DC"
DC15 = "1.5kV DC"
DC750 = "750V DC"
DC600 = "600V DC"

# --- Portugal ---------------------------------------------------------------
PT = "portugal"
pt_white = dict(body="paint_white", band="livery_green", lower="paint_grey", front="yellow_paint", roof="paint_grey")
emu(PT, "pt-suburban-emu", "Suburban electric unit, Iberian gauge", "A four-car electric suburban unit for the commuter lines around Lisbon and Porto: Iberian gauge, 25 kV.",
    cars=4, speed=120, gauge=IBERIAN, power=[AC25], liv=pt_white, doors=3, available="1992")
emu(PT, "pt-riverside-emu", "Riverside line unit, 1.5 kV DC", "A three-car stainless-steel unit of the coastal commuter line still wired at 1.5 kV DC, on Iberian gauge.",
    cars=3, speed=90, gauge=IBERIAN, power=[DC15], liv=dict(body="livery_stainless", band="livery_green", front="paint_white", roof="paint_grey"),
    doors=2, L=23.0, W=2.88, available="1959")
emu(PT, "pt-regional-dmu", "Regional diesel railcar", "A two-car diesel railcar for unelectrified Iberian-gauge regional lines.",
    cars=2, speed=120, gauge=IBERIAN, power=[], liv=dict(body="paint_white", band="red_paint", lower="paint_grey", front="paint_orange"),
    diesel=True, doors=2, L=24.0, seats=72, standing=60, available="1998")
# The articulated commuter unit (#941), after the CP 3400 series (Siemens and Bombardier, built at Amadora in 2001 to
# 2004, 34 units, in service from 17 November 2002 on Porto's suburban lines, now and then on regional trains to
# Coimbra): four stainless-steel cars joined for good on five bogies, the three shared ones (Jacobs) motored
# (2'(Bo)'(Bo)'(Bo)'2'), 66.8 m, 3.122 m wide, 3.946 m high, 116 t, 1400 kW, 1 m/s² (0 to 40 km/h), 140 km/h, 25 kV 50 Hz on
# Iberian gauge, 180 seats and 435 standing, four places for reduced mobility, two doors a side on every car with a free
# opening of 1400 mm, wheels of 850 mm (Portuguese Wikipedia "Série 3400 da CP", German Wikipedia "CP-Baureihe 3400",
# CP's pages on the series). One pantograph, on the second car at its end towards the third (Tiago's photograph of a whole
# unit; Tiago, 9 December 2026). CP says three units can run together (Portuguese Wikipedia says two): `max_units = 3`,
# three on a few services only (Tiago); CP raised Porto's platforms for these trains, so boarding is step-free. Estimates: the cars' lengths (middle cars 15.06 m, the Portuguese infobox's length, driving cars
# 18.34 m, adding up to the 66.8 m), the seats, standing, mass and wheelchair places of each car (adding up to the unit's),
# the floor height, the door, window and pantograph places (from photographs), the coupler (`scharfenberg-10`, as the
# CP 3500 series', so the two may couple: no source names the 3400's type), energy and prices. A neutral livery after the real one's shapes: grey sides, yellow cabs and
# door areas, a black window band and cab window frames, without the operator's name or marks.
articulated_unit(PT, "pt-articulated-emu", "Articulated commuter unit",
                 "A four-car articulated electric unit for Porto's commuter lines, now and then on regional trains to Coimbra: Iberian gauge, 25 kV, 140 km/h, 180 seats; up to three can run coupled.",
                 speed=140, gauge=IBERIAN, power=[AC25],
                 liv=dict(body="paint_silver", door_area="yellow_paint", band="paint_black", roof="paint_grey", under="livery_charcoal"),
                 L_end=18.34, L_mid=15.06, W=3.122, H=3.946, floor=1.15,
                 seats=(42, 48, 48), standing=(100, 117, 118), wheelchair=(1, 1, 1),
                 empty=(31.0, 27.0, 27.0), gross=(40.94, 38.55, 38.62), coupler="scharfenberg-10", units=3, available="2002",
                 kw=1400.0, acc=1.0, per_km=9.0, price_end=2_400_000, price_mid=1_800_000)
# The tilting intercity unit (#932), after the CP 4000 series of 1999 (a Pendolino of the ETR 460/480 family): six cars,
# 158.9 m, 2.92 m wide, 298.3 t, 4000 kW, 220 km/h, 25 kV 50 Hz on Iberian gauge, bodies that lean up to 8 degrees
# (Wikipedia en/pt "Alfa Pendular"; CP's page for the 4000 series: 301 seats and two wheelchair places; railway-technology.com;
# loco-info.com). Motor cars 1, 2, 5 and 6, trailers 3 and 4 (UIC (1A)(A1)-(1A)(A1)-2'2'+2'2'-(1A)(A1)-(1A)(A1)), whose
# pantographs stand at their outer ends. Estimates: end cars 27.65 m and middle cars 25.9 m (the ETR 460's, which add up
# to the 158.9 m), the floor and body heights, the seats and mass of each car (adding up to the 301 seats and 298.3 t),
# the door and window places (from a photo of a whole set), the nose, the 890 mm wheels (the ETR 460's), energy, prices;
# `coupler` (a family name: no source names the type) and two units coupled (CP runs them singly). A neutral silver
# livery with a dark window band edged in lime, without the operator's marks.
tilting_unit(PT, "pt-tilting-emu", "Tilting intercity unit",
             "A six-car tilting electric unit for the main lines between the big cities: Iberian gauge, 25 kV, 220 km/h; its bodies lean into curves.",
             speed=220, gauge=IBERIAN, power=[AC25], liv=dict(body="paint_silver", band="livery_charcoal", line="livery_lime",
                                                                front="livery_charcoal", roof="livery_charcoal"),
             L_end=27.65, L_mid=25.9, W=2.92, H=3.7, floor=1.2, nose=4.0,
             seats=(44, 64, 21, 64), wheelchair=(0, 0, 1, 1), empty=(51.0, 50.0, 48.15, 48.15), gross=(54.5, 55.0, 50.0, 53.5),
             tilt=8.0, coupler="pendolino", units=2, available="1999", kw=4000.0, per_km=21.6, price_end=4_500_000, price_mid=3_200_000)
# The double-deck commuter unit (#936), after the CP 3500 series of 1999 (Alstom and CAF, 30 units, 18 of them run across
# the 25 de Abril bridge): four cars, a motor driving car at each end and two trailers (Bo'Bo'+2'2'+2'2'+Bo'Bo'), 106.6 m,
# 225.2 t empty, 3475 kW, 140 km/h, 0.9 m/s2, 25 kV 50 Hz on Iberian gauge; 88 seats a driving car and 150 a trailer, 476
# fixed and 4 folding (480 seated), 680 standing (CP's figure of 1156 places in all; split here 142 a driving car and
# 198 a trailer, as the 85 and 120 standing at the normal load are); two double-leaf
# doors a side on each car, 1300 mm wide on the driving cars and 1800 mm on the trailers; wheels of 920 mm (motor) and
# 850 mm (trailer); automatic Scharfenberg type 10 couplers, two units coupled at most (Portuguese Wikipedia "Série 3500
# da CP", German Wikipedia "CP-Baureihe 3500", CP's page for the 3500 series). A wheelchair place at each end of the
# unit (CP). Estimates: the cars' lengths, 26.9 m and 26.4 m (they add up to the 106.6 m and match the Spanish 450
# series' 159.4 m of the same family: 2 x 26.9 + 4 x 26.4), the width and height (2.92 m and 4.30 m, the 450 series'),
# the mass of each car (adding up to the 225.2 t; motor bogies are 4.2 t heavier than the trailers'), the standing
# places of each car, the gross masses
# (70 kg a passenger), the folding seats' places (two a driving car), the door, window, bogie and pantograph places
# (from a photograph of a whole unit), energy and prices. A neutral livery after the real one's shapes: a blue body
# with white driving ends and lower door panels, without the operator's name, marks or stripes.
double_deck_unit(PT, "pt-double-deck-emu", "Double-deck commuter unit",
                 "A four-car double-deck electric unit for the busiest commuter lines: Iberian gauge, 25 kV, 140 km/h, 480 seats; two can run coupled.",
                 speed=140, gauge=IBERIAN, power=[AC25],
                 liv=dict(body="livery_light_blue", end="paint_white", lower="paint_silver", door_lower="paint_white",
                          roof="paint_grey", cap="livery_light_blue"),
                 L_end=26.9, L_mid=26.4, W=2.92, H=4.3, seats=(90, 150), standing=(142, 198), wheelchair=(1, 0),
                 empty=(64.1, 48.5), gross=(80.34, 72.86), wheel_r=(0.46, 0.425), door_w=(1.3, 1.8),
                 coupler="scharfenberg-10", units=2, available="1999", kw=3475.0, per_km=14.0,
                 price_end=3_200_000, price_mid=2_600_000)
# The intercity locomotive (#940), after the CP 5600 series (30 built 1993-1996 by Siemens and Krauss-Maffei with
# SOREFAME; Wikipedia en/pt "CP Class 5600"/"Série 5600 da CP"): Bo'Bo', 5600 kW, 25 kV 50 Hz only, Iberian gauge,
# 87 t, 20.45 m over the buffers, 1250 mm wheels, bogie pivots 10.5 m apart, buffers and a screw coupling. 220 km/h,
# the speed CP runs them at; built for more (Tiago: about 300 km/h; its Spanish sister 252-009 reached 303 km/h in a
# 1994 test, with a pantograph changed for the run). Estimates: the 3.0 m width and the heights (the Spanish 252's
# 3.0 m and 4.31 m), the cab's shape and the places of lamps, grilles and doors (from photos), the 3.0 m bogie
# wheelbase (the 252's), energy and price. A neutral livery in CP's red and grey without its marks or the advertising
# panels some carry. Hauls five of the intercity coaches, as before.
sprinter(PT, "pt-intercity-loco", "Intercity electric locomotive, Iberian gauge",
         "A four-axle 25 kV electric locomotive of 5600 kW for intercity trains on Iberian gauge, 220 km/h, with a cab at each end (the 5600 series).",
         L=20.45, gauge=IBERIAN, power=[AC25], kind="intercity", speed=220, kw=5600, mass=87.0, train=(6, "pt-intercity-coach"),
         liv=dict(body="livery_red", cab="livery_red", front="livery_red", panel="livery_light_grey", door="livery_red",
                  lower="livery_charcoal", roof="paint_grey", bogie="livery_charcoal"), available="1993")
intercity_coach(PT, "pt-intercity-coach", "Intercity coach, Iberian gauge", "A 26 m air-conditioned intercity coach on Iberian gauge.",
                speed=200, gauge=IBERIAN, liv=dict(body="livery_stainless", band="livery_green", roof="paint_grey"), dates=("1985", None))
high_speed(PT, "pt-high-speed", "High-speed train, standard gauge, 8 cars", "A standard-gauge 25 kV high-speed multiple unit for the new lines to come, with a streamlined end car at each end.",
           cars=8, speed=300, gauge=STANDARD, power=[AC25], liv=dict(body="paint_white", band="livery_green", nose="paint_grey", roof="paint_grey"),
           available="2031")
metro(PT, "pt-metro-car", "Metro car, Lisbon style", "One 16 m car of a six-car metro train on standard gauge, from a 750 V third rail.",
      cars=6, speed=80, gauge=STANDARD, power=[DC750], L=16.2, W=2.78, liv=dict(body="paint_white", band="blue_paint", front="blue_paint", roof="paint_grey"),
      available="1993")
metro(PT, "pt-light-metro", "Light metro unit, Porto style", "A 35 m low-floor light metro unit under 750 V wires, two coupled on busy lines.",
      cars=2, speed=80, gauge=STANDARD, power=[DC750], third_rail=False, kind="light_rail", L=35.0, W=2.65, H=3.4, doors=4, floor=0.35,  # #1371
      liv=dict(body="paint_white", band="livery_orange", lower="paint_grey", front="livery_orange"), seats=80, standing=136, empty=58.0, gross=74.0,
      axles=8, turn=25.0, grade=6.0, price=3_400_000, available="2002",
      # Seven modules and eight axles (Wikipedia, "Flexity Outlook" and "Socimi Eurotram"): four stand on a bogie, the
      # three between them hang. The modules' own lengths are estimates (#1330).
      sections=([9.2, 6.5, 2.3, -2.3, -6.5, -9.2], [[12.25], [], [4.4], [], [-4.4], [], [-12.25]]))
tram(PT, "pt-tram", "Articulated tram, Portugal", "A 32 m five-section low-floor tram in yellow and white for the standard-gauge networks.",
     sections=[7.2, 4.0, 9.6, 4.0, 7.2], speed=70, gauge=STANDARD, liv=dict(body="yellow_paint", lower="paint_white", front="yellow_paint"),
     available="1995", cut=0.45)  # its long middle section turns far at the joints: deeper cuts at the gangways (#1531)
# Lisbon's 900 mm trams (#568): the rebuilt two-axle cars of the hill lines, and the three-section articulated cars of the riverside line.
tram(PT, "pt-lisbon-two-axle-tram", "Two-axle tram, Lisbon", "A 9 m two-axle tram rebuilt from the 1930s cars, in yellow and white, for the 900 mm hill lines of the old town, 600 V.",
     sections=[8.9], speed=50, gauge=LISBON, power=("600V DC",), W=2.33, H=3.3, seats=20, standing=38,
     liv=dict(body="yellow_paint", lower="paint_white", front="yellow_paint"), turn=12.0, grade=13.5, acc=1.0, available="1995",
     floor=0.87)  # a high-floor car, ~850-900 with two steps (#1371)
tram(PT, "pt-lisbon-articulated-tram", "Articulated tram, Lisbon", "A 24 m three-section articulated tram for Lisbon's 900 mm riverside line, 600 V.",
     sections=[9.0, 6.0, 9.0], speed=70, gauge=LISBON, power=("600V DC",), W=2.4, H=3.4, seats=40, standing=110,
     liv=dict(body="paint_white", lower="yellow_paint", front="yellow_paint"), turn=15.0, grade=8.0, available="1995", cut=0.45)

# --- Spain ------------------------------------------------------------------
ES = "spain"
es_white = dict(body="paint_white", band="livery_purple", lower="paint_grey", front="livery_red")
emu(ES, "es-commuter-emu", "Commuter electric unit, Iberian gauge", "A four-car walk-through commuter unit on Iberian gauge at 3 kV DC, with level boarding at high platforms.",
    cars=4, speed=120, gauge=IBERIAN, power=[DC3], liv=es_white, doors=3, floor=1.0, available="2003")
emu(ES, "es-metre-gauge-emu", "Metre-gauge electric unit", "A three-car metre-gauge electric unit at 1.5 kV DC for the narrow-gauge commuter lines of the north coast.",
    cars=3, speed=80, gauge=METRE, power=[DC15], L=17.5, W=2.55, H=3.6, liv=dict(body="paint_white", band="livery_red", front="livery_red"),
    doors=2, seats=48, standing=80, turn=80.0, grade=3.5, available="1977", discontinued="2008")
emu(ES, "es-metre-gauge-unit", "Metre-gauge unit, current", "A three-car metre-gauge unit at 1.5 kV DC for the narrow-gauge lines of the north, with low floors at the doors.",
    cars=3, speed=100, gauge=METRE, power=[DC15], L=18.5, W=2.55, H=3.6, liv=dict(body="paint_white", band="livery_light_blue", front="paint_navy"),
    doors=2, seats=50, standing=90, turn=80.0, floor=1.0, available="2007")
emu(ES, "es-regional-dmu", "Regional diesel unit, Iberian gauge", "A three-car diesel unit for unelectrified Iberian-gauge regional lines.",
    cars=3, speed=160, gauge=IBERIAN, power=[], diesel=True, ends=("slope", "slope"), nose=2.5, liv=dict(body="paint_white", band="livery_orange", front="paint_grey"),
    doors=1, door_w=1.1, seats=64, standing=40, available="2008")
high_speed(ES, "es-high-speed", "High-speed train, standard gauge, 8 cars", "A standard-gauge 25 kV high-speed multiple unit for the 300 km/h lines.",
           cars=8, speed=300, gauge=STANDARD, power=[AC25], liv=dict(body="paint_white", band="livery_purple", nose="paint_grey"), available="1992")
high_speed(ES, "es-variable-gauge", "Variable-gauge high-speed train, 8 cars", "A high-speed train whose wheelsets change gauge on the move, from standard-gauge high-speed lines onto Iberian-gauge main lines; 25 kV and 3 kV DC.",
           cars=8, speed=250, gauge=STANDARD, second_gauge=IBERIAN, power=[AC25, DC3], liv=dict(body="paint_silver", band="livery_red", nose="paint_white"),
           kwh_car=3.2, floor=0.76, available="2007")  # Talgo-type floor 760, level at 760 platforms (#1371)
# The intercity locomotives (#940), after the 252 series (75 built from 1991: 15 for standard gauge by Siemens and
# Krauss-Maffei, 252.001-015, for the Madrid-Seville high-speed line; 60 for Iberian gauge under licence by CAF and
# Macosa; Wikipedia en/es "Renfe Class 252"/"Serie 252 de Renfe"): Bo'Bo', 5600 kW, 20.38 m over the buffers, 3.0 m
# wide, 4.31 m high, bogie pivots 10.5 m apart and a 3.0 m bogie wheelbase, 90 t dual-system, 86 t 3 kV DC only;
# approved for 220 km/h (200 km/h in service). Units 252.001-031 are dual-system, 3 kV DC and 25 kV 50 Hz (a railway
# forum, tranvia.org; Wikipedia gives 31 dual-system and 44 DC-only): so every standard-gauge unit and sixteen of the
# Iberian-gauge ones, modelled here; the DC-only Iberian ones are not. Four were later fitted for 1.5 kV DC as well,
# for freight to France: not modelled. Estimates: the dates of each version (1991 for the first, standard-gauge units,
# 1992 for the Iberian ones), the cab's shape and the places of lamps, grilles and doors (from photos), 1250 mm wheels
# (the Portuguese 5600's), energy and prices, and their trains: no coaches of their own in the base game, so seven
# plain intercity coaches each, of their gauge (the real ones hauled Talgo, Arco and other sets). Neutral liveries
# after the photos, without the operators' marks: white and light grey with a dark grey cab surround and roof cap,
# a thin blue line on the standard-gauge one and a purple one on the Iberian.
es_sprinter = dict(body="paint_white", cab="livery_charcoal", front="paint_white", panel="livery_light_grey",
                   lower="paint_grey", roof="livery_charcoal", bogie="paint_grey")
sprinter(ES, "es-intercity-loco", "Dual-system electric locomotive, Iberian gauge",
         "A four-axle electric locomotive of 5600 kW for intercity trains on Iberian gauge, 3 kV DC and 25 kV, 220 km/h (the 252 series).",
         L=20.38, gauge=IBERIAN, power=[DC3, AC25], kind="intercity", speed=220, kw=5600, mass=90.0, train=(8, "es-intercity-coach"),
         liv=dict(es_sprinter, line="livery_purple"), available="1992")
sprinter(ES, "es-intercity-loco-standard", "Dual-system electric locomotive, standard gauge",
         "A four-axle electric locomotive of 5600 kW for trains on the standard-gauge high-speed lines, 25 kV and 3 kV DC, 220 km/h (the 252 series).",
         L=20.38, gauge=STANDARD, power=[AC25, DC3], kind="high_speed", speed=220, kw=5600, mass=90.0, train=(8, "es-intercity-coach-standard"),
         liv=dict(es_sprinter, line="blue_paint"), available="1991")
intercity_coach(ES, "es-intercity-coach", "Intercity coach, Iberian gauge, Spain", "A 26 m air-conditioned intercity coach on Iberian gauge.",
                speed=200, gauge=IBERIAN, liv=dict(body="paint_white", band="livery_purple", lower="paint_grey", roof="paint_grey"), dates=("1990", None))
intercity_coach(ES, "es-intercity-coach-standard", "Intercity coach, standard gauge, Spain",
                "A 26 m air-conditioned intercity coach on standard gauge, hauled on the high-speed lines.",
                speed=200, gauge=STANDARD, kind="high_speed", liv=dict(body="paint_white", band="blue_paint", lower="paint_grey", roof="paint_grey"),
                dates=("1991", None))
metro(ES, "es-metro-car", "Metro car, Spain", "One 18 m car of a six-car metro train under 1.5 kV DC overhead conductor rail, standard gauge.",
      cars=6, speed=90, gauge=STANDARD, power=[DC15], third_rail=False, L=18.0, W=2.8, liv=dict(body="paint_white", band="livery_red", front="livery_red"),
      doors=3, available="1998")
tram(ES, "es-tram", "Articulated tram, Spain", "A 32 m low-floor tram for the standard-gauge networks, with doors on both sides.",
     sections=[8.0, 5.0, 6.0, 5.0, 8.0], speed=70, gauge=STANDARD, liv=dict(body="paint_white", lower="livery_red", front="livery_red"), available="2002")

# --- France -----------------------------------------------------------------
FR = "france"
emu(FR, "fr-suburban-double-deck", "Double-deck suburban unit", "A five-car double-deck suburban unit for the busiest commuter lines, dual voltage (25 kV and 1.5 kV DC), with three wide doors a side.",
    cars=5, speed=140, gauge=STANDARD, power=[AC25, DC15], double=True, H=4.32, L=22.8, W=2.95, doors=3, door_w=1.95, seats=110, standing=150,
    liv=dict(body="paint_white", band="paint_navy", lower="paint_navy", front="red_paint", roof="paint_grey", band_y=(2.45, 2.6)),
    empty=50.0, gross=70.0, available="1996")
emu(FR, "fr-regional-bimode", "Regional bi-mode unit", "A four-car regional unit that runs under 25 kV or 1.5 kV DC wires and on diesel where there are none.",
    cars=4, speed=160, gauge=STANDARD, power=[AC25, DC15], ends=("slope", "slope"), nose=2.8, floor=0.6, doors=2,  # ~600 (#1371)
    liv=dict(body="paint_silver", band="livery_light_blue", front="paint_white", roof="paint_grey"),
    secondary="diesel", s_km=2.4, s_range=1000, powertrain="dual_mode", seats=55, standing=60, available="2014")
high_speed(FR, "fr-high-speed", "Double-deck high-speed train, 10 cars", "A high-speed trainset of two power cars and eight double-deck cars, 25 kV and 1.5 kV DC, 320 km/h.",
           cars=10, speed=320, gauge=STANDARD, power=[AC25, DC15], power_car=True, double=True, L_end=22.2, L_mid=19.0, W=2.9, H=4.0,
           seats_mid=60, nose=6.0, liv=dict(body="paint_silver", band="paint_navy", nose="paint_navy", roof="paint_grey"), available="1996",
           mid_name="Double-deck high-speed car")
hauled(FR, "fr-intercity-loco", "Dual-voltage electric locomotive", "A four-axle locomotive for 25 kV and 1.5 kV DC, hauling intercity trains.",
       "fr-intercity-coach", "Intercity coach, France", "A 26.4 m air-conditioned intercity coach.",
       cars=8, speed=200, gauge=STANDARD, power=[AC25, DC15], loco_liv=dict(body="paint_grey", band="livery_orange", front="livery_orange"),
       coach_liv=dict(body="paint_grey", band="livery_orange", lower="paint_silver"), loco_dates=("1988", None), coach_dates=("1975", None))
metro(FR, "fr-rubber-metro", "Rubber-tyred metro car", "One 15 m car of a five-car metro train on rubber tyres, steered by guide bars that also carry the 750 V current.",
      cars=5, speed=80, gauge=STANDARD, power=[DC750], tyres=True, L=15.3, W=2.45, H=3.5, doors=4,
      liv=dict(body="paint_white", band="livery_green", front="livery_green", roof="paint_grey"), seats=24, standing=118,
      acc=1.4, grade=7.0, available="1956")
metro(FR, "fr-metro-car", "Steel-wheeled metro car, France", "One 15 m car of a five-car steel-wheeled metro train, 750 V from a third rail.",
      cars=5, speed=80, gauge=STANDARD, power=[DC750], L=15.0, W=2.4, H=3.5, doors=3,
      liv=dict(body="paint_white", band="paint_navy", front="paint_navy"), seats=26, standing=110, available="2008")
tram(FR, "fr-tram", "Long low-floor tram, France", "A 43 m seven-section low-floor tram for the busiest standard-gauge lines.",
     sections=[7.5, 4.0, 8.0, 4.0, 8.0, 4.0, 7.5], speed=70, gauge=STANDARD, W=2.65, seats=78, standing=210,
     liv=dict(body="paint_white", lower="livery_lime", front="livery_charcoal"), available="1985")
# The dual-voltage double-deck RER unit (#997), after the RER NG (SNCF Z 58000, six cars, 112 m, RER E, in service
# 13 November 2023; Z 58500, seven cars, 130 m, RER D, 13 December 2024; Alstom with Bombardier; English Wikipedia
# "RER NG", Railway Gazette 29 Nov 2022, Alstom): single-deck motor end cars of 20 m with the cab and a pantograph,
# double-deck cars of 18 m between them (the rest of the length, shared alike), two bogies a car, 2.996 m wide,
# 140 km/h, 25 kV 50 Hz (5000 kW) and 1.5 kV DC (4000 kW), 1.18 and 1.04 m/s², 1563 and 1861 places (here 1564 and
# 1862: the cars come in pairs), two double-leaf doors a side on every car (1.3 m and 1.95 m on an end car), level
# boarding at the doors behind the cabs, standard gauge, Scharfenberg-type couplers by Dellner; two units coupled
# at most (Tiago, 11 December 2026). Estimates: the height (4.32 m, as other Paris double-deck units), the seats per car
# (Alstom's 501 seats for six cars, here 502), each car's standing places and mass (300 t and 350 t per Railway
# Gazette, here 300 and 344), the wheels, the places of doors, windows, bogies and pantographs (from photographs),
# the coupler's type, energy and prices. A neutral livery after the region's new stock: white with dark window
# bands, a black cab mask and turquoise doors, without the operator's marks.
rer_unit(FR, "fr-rer-ng", "Double-deck RER unit",
         {6: "A six-car dual-voltage double-deck unit for the busiest cross-city lines (the RER NG type): single-deck end cars with the cabs, "
             "112 m, 25 kV and 1.5 kV DC, 140 km/h, 1564 places; two can run coupled.",
          7: "A seven-car dual-voltage double-deck unit for the busiest cross-city lines (the RER NG type): single-deck end cars with the cabs, "
             "130 m, 25 kV and 1.5 kV DC, 140 km/h, 1862 places; two can run coupled."},
         cars=(6, 7), speed=140, gauge=STANDARD, power=[AC25, DC15],
         liv=dict(body="paint_white", band="livery_charcoal", lower="paint_grey", roof="paint_grey", end="paint_white",
                  mask="paint_black", door="livery_turquoise", door_lower="paint_white"),
         L_end=20.0, L_mid=18.0, W=2.996, H=4.32, seats=(56, 95, 100), standing=(148, 185, 198), wheelchair=(2, 0, 0),
         empty=(55.0, 51.0, 44.0), gross=(69.3, 70.6, 64.9), wheel_r=(0.42, 0.42, 0.42), door_w=1.95,
         coupler="scharfenberg-10", units=2, available={6: "2023", 7: "2024"}, kw=5000.0,
         acc={6: 1.18, 7: 1.04}, per_km={6: 19.0, 7: 21.5}, price=(4_200_000, 3_400_000, 2_800_000))
city_bus(FR, "fr-city-bus", "City bus, France", "A 12 m low-floor city bus with three double doors.",
         liv=dict(body="paint_white", lower="paint_teal"), available="1996")
city_bus(FR, "fr-articulated-bus", "Battery articulated bus, France", "An 18 m battery-electric articulated bus for high-level bus lines, with four doors.",
         liv=dict(body="paint_white", lower="livery_purple"), L=18.0, articulated=True, doors=4, available="2019")

# --- The Paris metro, 1900 to today (#1189) -----------------------------------
# Every kind of train the Paris metro has run with passengers, each drawn car
# by car at its real size: the wooden cars of 1900, the Sprague-Thomson and
# Nord-Sud cars, the articulated MA 51, the rubber-tyred MP 51, MP 55, MP 59,
# MP 73, MP 89, MP 05 and MP 14, and the steel-wheeled MF 67, MF 77, MF 88,
# MF 01 and MF 19. One car builder (pm_car) takes each family's body section
# (clerestory, straight, bulged, faceted), its front, its doors, its running
# gear and its livery; pm_train adds a type's end car, carrying the train's
# figures and `formation`, and its middle cars. Figures and sources are in
# docs/ASSETS.md ("Paris metro"); estimates are marked there and below.
#
# Standard gauge throughout. The rubber-tyred stock carries `running_gear =
# "rubber_tyred"`: load tyres on rolling tracks outside the rails, steel
# safety wheels inside them on the rails, and horizontal guide wheels at the
# bogies' corners against the guide bars, which carry the 750 V current
# (lateral shoes). The rolling tracks' and guide bars' places are estimates
# (no public drawing): rolling tracks 1.98 m apart, centre to centre, their
# top 30 mm over the rail; guide bars' faces 2.44 m apart, 0.3 m over the
# rail. Tyres about 1.0 m across, safety wheels 0.86 m, guide wheels 0.44 m.
# The network ran at 600 V DC until 1969 and at 750 V since: stock of both
# eras names both. The Nord-Sud's trains took +600 V from a wire on one motor
# car and -600 V from a third rail on the other until after 1930: here an
# overhead-wire train with the third rail as its second source.
#
# Liveries are each type's colours as delivered, without the operator's marks
# (Tiago, 17 December 2026). Doors are double-leaf and slide (door-z, door+z),
# plug doors included, which the game slides like the others.

MATERIALS.update({
    "pm_teak": (0.40, 0.22, 0.11, 0.1, 0.55),        # varnished wood, 1900
    "pm_green": (0.20, 0.40, 0.26, 0.2, 0.5),        # Sprague-Thomson second class
    "pm_red": (0.58, 0.09, 0.08, 0.2, 0.45),         # Sprague-Thomson first class
    "pm_ns_blue": (0.13, 0.48, 0.58, 0.2, 0.45),     # Nord-Sud second class
    "pm_pearl": (0.78, 0.78, 0.74, 0.2, 0.45),       # Nord-Sud pearl grey
    "pm_straw": (0.90, 0.78, 0.42, 0.2, 0.45),       # Nord-Sud first class
    "pm_grey_blue": (0.52, 0.64, 0.74, 0.2, 0.45),   # MA 51, MF 67: light grey-blue
    "pm_yellow": (0.95, 0.80, 0.22, 0.2, 0.45),      # first-class yellow
    "pm_pale_yellow": (0.95, 0.88, 0.58, 0.2, 0.45),
    "pm_sky": (0.48, 0.70, 0.88, 0.2, 0.45),         # MP 55 light blue; IDFM sky blue
    "pm_royal": (0.08, 0.22, 0.58, 0.25, 0.4),       # royal blue, 1974 on
    "pm_light_grey": (0.80, 0.81, 0.80, 0.2, 0.45),
    "pm_jade": (0.0, 0.52, 0.44, 0.25, 0.4),         # jade green, 1990s
    "pm_blue": (0.16, 0.34, 0.62, 0.2, 0.45),        # MP 51, MP 59 blue
})

STEEL_WHEEL, RUBBER_TYRED = "steel", "rubber_tyred"
RUBBER_ENERGY = 1.2  # a rubber-tyred metro car draws this much more than a steel-wheeled one (#1373)
PM_PISTE = 0.99      # a rolling track's centre from the track's centre: ThirdRailLayout.PisteOffset
PM_PISTE_TOP = 0.0   # its top level with the rail head (estimate; as the track draws it)
PM_TYRE_R = 0.5
PM_SAFETY_R = 0.43
PM_BAR = 1.21        # a guide bar's inner face from the track's centre: ThirdRailLayout.GuideBarOffset less half GuideBarWidth
PM_BAR_Y = 0.25      # the guide wheels' height over the rail (estimate; as the track draws the bars)
PM_GUIDE_R = 0.22

# The side's layers, inwards from the car's width (#1189): each at least 9 mm behind the one in front, so
# nothing flickers at a distance, and the door leaves outermost, so they open over the windows and bands
# beside the doorway rather than through them. Leaf glass 0, the leaf 6 mm, side windows and door stripes
# 15 mm, the dark doorway 24 mm (bands stop short of it), bands and the window band 25 mm, the body 35 mm.
PM_LEAF_GLASS, PM_LEAF, PM_GLASS, PM_BAND, PM_DOORWAY, PM_BODY = 0.0, 0.006, 0.015, 0.025, 0.024, 0.035


def pm_side(m, mat, W, inset, y0, y1, z0, z1, depth=0.01):
    """A panel on both sides, its face `inset` in from the car's width W."""
    for sx in (-1, 1):
        a, b = W / 2 - inset - depth, W / 2 - inset
        m.box(mat, *sorted((sx * a, sx * b)), y0, y1, z0, z1)


def pm_tyre_bogie(m, z, base, motor=True):
    """A rubber-tyred bogie at z: on each axle two load tyres on the rolling
    tracks and two steel safety wheels on the rails inside them, turning
    together (wheel nodes); a horizontal guide wheel at each corner against
    the guide bars, and a lateral shoe each side between the axles."""
    y = PM_TYRE_R + PM_PISTE_TOP
    m.box("paint_black", -0.62, 0.62, 0.42, 0.95, z - base / 2 - 0.35, z + base / 2 + 0.35)   # the frame between the tyres
    for dz in (-base / 2, base / 2):
        m.box("paint_grey", -0.8, 0.8, y - 0.08, y + 0.08, z + dz - 0.08, z + dz + 0.08)         # the axle, between the tyres
        for sx in (-1, 1):
            spin_wheel(m, "tyre", sx * PM_PISTE, y, z + dz, PM_TYRE_R, 0.3)
            spin_wheel(m, "steel", sx * 0.7175, y, z + dz, PM_SAFETY_R, 0.1)
    for sz in (-1, 1):
        zc = z + sz * (base / 2 + 0.62)
        m.box("paint_black", -PM_BAR + 0.3, PM_BAR - 0.3, PM_BAR_Y - 0.06, PM_BAR_Y + 0.06, zc - 0.1, zc + 0.1)  # the guide arm
        for sx in (-1, 1):
            m.tube("tyre", (sx * (PM_BAR - PM_GUIDE_R), PM_BAR_Y - 0.08, zc), (sx * (PM_BAR - PM_GUIDE_R), PM_BAR_Y + 0.08, zc),
                   PM_GUIDE_R, PM_GUIDE_R, seg=10)
    for sx in (-1, 1):  # the positive shoes on the guide bars' faces
        m.box("paint_grey", *sorted((sx * (PM_BAR - 0.05), sx * (PM_BAR - 0.01))), PM_BAR_Y - 0.06, PM_BAR_Y + 0.06, z - 0.25, z + 0.25)
    if motor:
        m.box("paint_grey", -0.45, 0.45, 0.5, 0.9, z - 0.35, z + 0.35)


def pm_steel_bogie(m, z, base, r, W, shoes=True):
    """A steel-wheeled bogie at z with its third-rail shoes."""
    bogie_at(m, z, STANDARD, r, base)
    if shoes:
        shoe(m, z, W, STANDARD)


def pm_axle(m, z, r, W, shoes=True):
    """A single axle under its own small frame (two-axle cars of 1900, the MF 88's steered wheelsets)."""
    g = STANDARD / 1000.0
    m.box("paint_black", -g / 2 + 0.12, g / 2 - 0.12, r - 0.1, r + 0.4, z - 0.55, z + 0.55)        # the frame between the wheels
    for sx in (-1, 1):
        m.box("paint_black", *sorted((sx * (g / 2 + 0.08), sx * (g / 2 + 0.22))), r - 0.15, r + 0.15, z - 0.2, z + 0.2)  # axle boxes
    for sx in (-1, 1):
        spin_wheel(m, "steel", sx * g / 2, r, z, r, 0.14)
    if shoes:
        x = min(W / 2 - 0.15, g / 2 + 0.55)
        for sx in (-1, 1):
            m.box("paint_black", sx * x - 0.12, sx * x + 0.12, 0.12, 0.28, z - 0.25, z + 0.25)


def pm_section(m, sect, z0, z1, W, floor, H, liv):
    """The body's sides and roof from z0 to z1, by its section, and the
    equipment below the floor. Returns (y0, y1), the height between which the
    side is upright at its full width (windows, doors and bands go there)."""
    bw = W - 2 * PM_BODY
    m.box(liv.get("under", "paint_black"), -bw / 2 + 0.25, bw / 2 - 0.25, max(0.42, floor - 0.5), floor, z0 + 0.4, z1 - 0.4)
    body, roof = liv["body"], liv.get("roof", "paint_grey")
    if sect == "clerestory":  # 1900 to the 1930s: a raised lantern along the roof, with its small windows
        m.box(body, -bw / 2, bw / 2, floor - 0.15, H - 0.55, z0, z1)
        m.taper(roof, bw + 0.06, bw - 0.5, H - 0.55, H - 0.32, z0 - 0.05, z1 + 0.05, z0, z1)
        m.box(roof, -0.62, 0.62, H - 0.32, H - 0.04, z0 + 0.25, z1 - 0.25)
        m.taper(roof, 1.36, 1.1, H - 0.04, H, z0 + 0.2, z1 - 0.2, z0 + 0.25, z1 - 0.25)
        for sx in (-1, 1):
            for k in range(int((z1 - z0 - 0.6) / 0.9)):
                za = z0 + 0.4 + k * 0.9
                m.box("glass", *sorted((sx * 0.6, sx * 0.635)), H - 0.27, H - 0.1, za, za + 0.6)
        return floor - 0.15, H - 0.55
    if sect == "bulged":  # the MF 77's barrel sides, widest at seated shoulder height
        m.taper(body, bw - 0.12, bw, floor - 0.1, floor + 0.75, z0, z1, z0, z1)
        m.box(body, -bw / 2, bw / 2, floor + 0.75, floor + 1.85, z0, z1)
        m.taper(body, bw, bw - 0.3, floor + 1.85, H - 0.3, z0, z1, z0, z1)
        m.taper(roof, bw - 0.3, bw - 0.9, H - 0.3, H, z0, z1, z0 + 0.05, z1 - 0.05)
        return floor + 0.75, floor + 1.85
    if sect == "faceted":  # MP 14 and MF 19: flat sides, flat upper sides leaning in, a flat roof
        m.box(body, -bw / 2, bw / 2, floor - 0.1, floor + 1.75, z0, z1)
        m.taper(body, bw, bw - 0.36, floor + 1.75, H - 0.22, z0, z1, z0, z1)
        m.taper(roof, bw - 0.36, bw - 0.6, H - 0.22, H, z0, z1, z0 + 0.03, z1 - 0.03)
        return floor - 0.1, floor + 1.75
    # Straight sides and a rounded roof (rounder, `round`, for the 1950s and 1960s stock).
    rise = 0.45 if sect == "round" else 0.32
    m.box(body, -bw / 2, bw / 2, floor - 0.12, H - rise, z0, z1)
    m.taper(roof, bw, bw - (0.95 if sect == "round" else 0.6), H - rise, H, z0, z1, z0 + 0.05, z1 - 0.05)
    return floor - 0.12, H - rise


def pm_lamp(m, kind, x, y, z, w=0.1, h=0.1):
    """A lit lens at the front: a headlight (white) or a tail light (red), glowing by direction (#932)."""
    name, mat = ("headlight+z", "light_head") if kind == "head" else ("taillight+z", "light_tail")
    c = m.child(name, (x, y, z))
    c.box(mat, -w, w, -h, h, -0.004, 0.006)


def pm_front(m, style, zf, tip, W, floor, H, liv, *, cab=True, end=None):
    """The front of an end car, from the body's end zf to its tip (+Z), by the
    family's style, and the coupler's head out to `end` (the car's length). A
    cab, or (cab False) the driverless trains' passenger window. Lamps:
    headlights and tail lights (headlight+z, taillight+z)."""
    end = tip + 0.15 if end is None else end
    bw = W - 2 * PM_BODY
    front = liv.get("front", liv["body"])
    roof = liv.get("roof", "paint_grey")
    waist = floor + 0.95
    top = H - 0.35
    if style in ("box1900", "sprague"):
        # A flat end: windows each side of the end door, the coupler's head, lamps at the top corners.
        m.box(front, -bw / 2, bw / 2, floor - 0.15, H - 0.55, zf, tip)
        m.taper(roof, bw + 0.06, bw - 0.5, H - 0.55, H - 0.32, zf, tip + 0.05, zf, tip)
        for x0, x1 in ((-bw / 2 + 0.15, -0.55), (0.55, bw / 2 - 0.15)):
            m.box("glass", x0, x1, waist + 0.1, H - 0.95, tip - 0.01, tip + 0.012)
        m.box("paint_black", -0.42, 0.42, floor - 0.05, H - 0.85, tip - 0.005, tip + 0.01)   # the end door, its window in front
        m.box("glass", -0.3, 0.3, waist + 0.15, H - 1.0, tip, tip + 0.022)
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * (bw / 2 - 0.25), H - 0.78, tip + 0.014, 0.08, 0.08)
            pm_lamp(m, "tail", sx * (bw / 2 - 0.25), floor + 0.1, tip + 0.014, 0.06, 0.06)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    if style == "arzens":
        # The MA 51's rounded nose (Paul Arzens): narrowing in plan and lowering at the roof, two round lamps low.
        loft(m, front, zf, bw, floor - 0.3, waist, tip, bw - 0.7, floor - 0.2, waist)
        loft(m, front, zf, bw, waist, top, tip - 0.05, bw - 0.7, waist, waist + 0.3)
        loft(m, roof, zf - 0.6, bw - 0.6, top, H, zf, bw - 0.8, top, top + 0.05)
        art_slope(m, "glass", zf, tip - 0.05, top, waist + 0.3, 0.15, 0.85, (bw - 1.0) / 2)
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * 0.5, floor + 0.25, tip + 0.005, 0.11, 0.11)
            pm_lamp(m, "tail", sx * 0.85, floor + 0.25, tip - 0.08, 0.06, 0.06)
        m.box(liv.get("band", front), -bw / 2 + 0.4, bw / 2 - 0.4, waist - 0.25, waist - 0.12, tip - 0.06, tip - 0.02)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)   # the Scharfenberg coupler, two elements coupled
        return
    if style in ("round50", "round60"):
        # MP 51, MP 55, MP 59: a short front with rounded corners, two or three windows.
        loft(m, front, zf, bw, floor - 0.12, H - 0.45, tip, bw - 0.4, floor - 0.05, H - 0.55)
        loft(m, roof, zf, bw - 0.95, H - 0.45, H, tip - 0.1, bw - 1.2, H - 0.55, H - 0.2)
        panes = ((-bw / 2 + 0.3, -0.1), (0.1, bw / 2 - 0.3)) if style == "round50" else \
            ((-bw / 2 + 0.3, -0.42), (-0.3, 0.3), (0.42, bw / 2 - 0.3))
        for x0, x1 in panes:
            m.box("glass", x0, x1, waist + 0.15, H - 0.8, tip - 0.015, tip + 0.01)
        m.box("paint_black", -0.55, 0.55, H - 0.75, H - 0.6, tip - 0.015, tip + 0.01)   # the destination box
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * 0.55, floor + 0.2, tip + 0.012, 0.09, 0.09)
            pm_lamp(m, "tail", sx * (bw / 2 - 0.35), floor + 0.2, tip + 0.012, 0.06, 0.06)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    if style == "angular":
        # MF 67 and MP 73: a flat front leaning back a little above the waist, three windows, the end door in the middle.
        # The upper front stands 0.12 m back from the lower; its windows 15 mm proud of it.
        up = tip - 0.12
        m.box(front, -bw / 2, bw / 2, floor - 0.12, waist, zf, tip)
        loft(m, front, up, bw, waist, waist + 0.06, tip, bw, waist, waist + 0.005)   # the sill sloping back
        m.box(front, -bw / 2, bw / 2, waist, H - 0.32, zf, up)
        m.taper(roof, bw, bw - 0.6, H - 0.32, H, zf, up, zf, up - 0.05)
        for x0, x1 in ((-bw / 2 + 0.15, -0.45), (-0.33, 0.33), (0.45, bw / 2 - 0.15)):
            m.box("glass", x0, x1, waist + 0.14, H - 0.62, up - 0.01, up + 0.015)
        m.box(liv.get("mask", "paint_black"), -0.42, 0.42, floor, waist - 0.02, tip - 0.005, tip + 0.012)   # the end door's lower half
        m.box("paint_black", -0.55, 0.55, H - 0.58, H - 0.42, up - 0.01, up + 0.015)
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * 0.7, floor + 0.3, tip + 0.012, 0.08, 0.08)
            pm_lamp(m, "tail", sx * (bw / 2 - 0.25), floor + 0.3, tip + 0.012, 0.06, 0.06)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    if style in ("mf77", "mf88"):
        # A lower front upright to the waist and a wide windscreen leaning back over it, lamp clusters at the corners.
        m.box(front, -bw / 2, bw / 2, floor - 0.1, waist, zf, tip)
        loft(m, liv.get("mask", "paint_black"), zf, bw, waist, top, tip, bw - 0.1, waist, waist + 0.05)
        m.taper(roof, bw - 0.3, bw - 0.9, top, H, zf - 0.6, zf, zf - 0.6, zf - 0.1)
        art_slope(m, "glass", zf, tip, top, waist + 0.05, 0.12, 0.92, bw / 2 - 0.2)
        art_slope(m, "paint_black", zf, tip, top, waist + 0.05, 0.02, 0.1, 0.6)   # the destination display
        for sx in (-1, 1):
            m.box("paint_black", *sorted((sx * 0.55, sx * (bw / 2 - 0.12))), floor + 0.25, floor + 0.62, tip - 0.01, tip + 0.006)
            pm_lamp(m, "head", sx * (bw / 2 - 0.35), floor + 0.44, tip + 0.012, 0.11, 0.08)
            pm_lamp(m, "tail", sx * 0.6, floor + 0.44, tip + 0.012, 0.07, 0.07)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    if style in ("tallon", "mf01"):
        # MP 89, MP 05 (Roger Tallon) and MF 01: a rounded nose raked back to the roof, under a dark mask with the windscreen.
        # Driverless (cab False): the windscreen becomes the passengers' end window, down to the waist.
        nose = tip - zf
        mid = zf + nose * 0.45
        lower = liv.get("front", liv["body"])
        bulge = 0.25 if style == "mf01" else 0.4
        loft(m, lower, zf, bw, floor - 0.25, waist, tip, bw - bulge, floor - 0.1, waist - 0.1)
        loft(m, liv.get("mask", "paint_black"), zf, bw, waist, top, mid, bw - 0.2, waist - 0.05, top - 0.12)
        loft(m, liv.get("mask", "paint_black"), mid, bw - 0.2, waist - 0.05, top - 0.12, tip, bw - bulge, waist - 0.1, waist)
        m.taper(roof, bw, bw - 0.9, top, H, zf - 0.5, zf + 0.05, zf - 0.5, zf - 0.1)
        art_slope(m, "glass", zf, mid, top, waist - 0.05, 0.08, 0.98, bw / 2 - (0.15 if not cab else 0.3))
        art_slope(m, "glass", mid, tip, top - 0.12, waist - 0.1, 0.0, 0.7 if not cab else 0.4, bw / 2 - 0.25)
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * (bw / 2 - 0.45), floor + 0.3, tip + 0.012, 0.13, 0.07)
            pm_lamp(m, "tail", sx * 0.45, floor + 0.3, tip + 0.012, 0.08, 0.06)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    if style == "ledring":
        # MP 14 and MF 19: an upright flat front, the windscreen framed by a lit ring; driverless, a passenger window.
        m.box(front, -bw / 2, bw / 2, floor - 0.1, top, zf, tip)
        m.taper(roof, bw - 0.36, bw - 0.6, top, H, zf - 0.2, tip - 0.1, zf - 0.2, tip - 0.2)
        g0, g1 = (waist - 0.2 if not cab else waist + 0.05), top - 0.12
        m.box("paint_black", -bw / 2 + 0.12, bw / 2 - 0.12, g0 - 0.08, g1 + 0.08, tip - 0.005, tip + 0.01)
        m.box("glass", -bw / 2 + 0.22, bw / 2 - 0.22, g0, g1, tip, tip + 0.022)
        ring = m.child("headlight+z", (0.0, (g0 + g1) / 2, tip + 0.03))
        hw, hh = bw / 2 - 0.15, (g1 - g0) / 2 + 0.06
        for a, b, c, d in ((-hw, hw, hh - 0.03, hh), (-hw, hw, -hh, -hh + 0.03), (-hw, -hw + 0.03, -hh, hh), (hw - 0.03, hw, -hh, hh)):
            ring.box("light_head", a, b, c, d, -0.004, 0.006)
        for sx in (-1, 1):
            pm_lamp(m, "head", sx * (bw / 2 - 0.4), floor + 0.3, tip + 0.012, 0.12, 0.06)
            pm_lamp(m, "tail", sx * 0.4, floor + 0.3, tip + 0.012, 0.08, 0.05)
        m.box("paint_black", -0.2, 0.2, 0.75, 1.0, tip, end)
        return
    raise SystemExit(f"unknown Paris front {style}")


def pm_door(m, sx, zc, width, y0, y1, W, leaf, glass_from):
    """A double-leaf sliding door in the side at x = sx * W / 2 (sx -1 is the
    right side, glTF): a dark doorway, and two leaves (door-z, door+z) that
    the game slides apart along the body at stops, each by its own width: the
    leaf in its colour, a window from `glass_from` (a fraction of its height)
    to near its top, and a dark line where the leaves meet."""
    x = W / 2
    half = width / 2
    h = (y1 - y0) / 2
    # The doorway, dark, behind the bands; the leaves outermost, their glass in front of them.
    m.box("paint_black", *sorted((sx * (x - PM_DOORWAY - 0.012), sx * (x - PM_DOORWAY))), y0, y1, zc - half, zc + half)
    for sz, name in ((-1, "door-z"), (1, "door+z")):
        c = m.child(name, (sx * x, (y0 + y1) / 2, zc + sz * half / 2))
        c.box(leaf, *sorted((sx * -(PM_LEAF + 0.012), sx * -PM_LEAF)), -h, h, -half / 2 + 0.008, half / 2 - 0.008)
        c.box("glass", *sorted((sx * -(PM_LEAF_GLASS + 0.012), sx * -PM_LEAF_GLASS)), -h + 2 * h * glass_from, h - 0.12,
              -half / 2 + 0.09, half / 2 - 0.09)


def pm_door_zs(n, a, b):
    """n doors evenly along a car's saloon from a to b."""
    return [a + (b - a) * (k + 0.5) / n for k in range(n)][::-1]


def pm_car(m, t, car):
    """One car of a Paris type t (its family figures), car its own: L, and
    cab (an end car's front at +Z, its style t["front"]; driverless when
    t["driverless"]), doors (per side), livery overrides, pantograph."""
    L, W, H, floor = car["L"], t["W"], t["H"], t["floor"]
    liv = dict(t["liv"], **car.get("liv", {}))
    hl = L / 2
    cab = car.get("cab", False)
    nose = t.get("nose", 0.0) if cab else 0.0
    zr = -hl + (0.12 if t.get("gangway") else 0.05)
    zf = hl - nose - (0.18 if cab else (0.12 if t.get("gangway") else 0.05))
    y0, y1 = pm_section(m, t["section"], zr, zf, W, floor, H, liv)
    # Ends: the front, gangway bellows, or a flat end with its end door and the coupler.
    if cab:
        pm_front(m, t["front"], zf, hl - 0.18, W, floor, H, liv, cab=not t.get("driverless"), end=hl)
    ends = [(zr, -1)] + ([] if cab else [(zf, 1)])
    for z, sgn in ends:
        if t.get("gangway"):
            m.box("rubber", -0.95, 0.95, floor - 0.05, H - 0.55, *sorted((z, z + sgn * 0.12)))
        else:
            m.box("paint_black", -0.4, 0.4, floor, floor + 1.9, *sorted((z, z + sgn * 0.01)))
            m.box("paint_black", -0.18, 0.18, 0.75, 1.0, *sorted((z, z + sgn * 0.05)))
    # The saloon: doors evenly along it, windows between them, bands along the sides.
    cab_len = t.get("cab_len", 1.4) if cab else 0.0
    a, b = zr + 0.25, zf - cab_len - 0.25
    dw = t["door_w"]
    zs = car.get("door_zs") or pm_door_zs(car.get("doors", t["doors"]), a, b)
    gaps = [(z - dw / 2 - 0.15, z + dw / 2 + 0.15) for z in zs]
    door_spans = [(zr + 0.02, zf - 0.02)]   # the side between the doorways
    for g0, g1 in ((z - dw / 2 - 0.02, z + dw / 2 + 0.02) for z in zs):
        door_spans = [p for s0, s1 in door_spans for p in ((s0, min(s1, g0)), (max(s0, g1), s1)) if p[1] - p[0] > 0.05]
    for mat, b0, b1 in liv.get("bands", ()):
        if b1 <= y1 + 1e-6 and b0 >= y0 - 1e-6:
            for s0, s1 in door_spans:
                pm_side(m, mat, W, PM_BAND, b0, b1, s0, s1)
    wy0, wy1 = t.get("win", (floor + 0.95, H - 0.85))
    if liv.get("window_band"):  # a dark band along the windows, broken at the doors
        spans = [(a, b + (cab_len if t.get("driverless") else 0))]
        for g0, g1 in gaps:
            spans = [p for s0, s1 in spans for p in ((s0, min(s1, g0)), (max(s0, g1), s1)) if p[1] - p[0] > 0.05]
        for s0, s1 in spans:
            pm_side(m, liv["window_band"], W, PM_BAND, wy0 - 0.08, wy1 + 0.08, s0, s1)
    window_row(m, W - 2 * PM_GLASS, a, b + (cab_len if t.get("driverless") else 0), wy0, wy1, gaps, pane=t.get("pane", 1.3))
    if cab and not t.get("driverless"):
        pm_side(m, "glass", W, PM_GLASS, wy0, wy1, zf - cab_len + 0.25, zf - 0.25)   # the cab's side window
        pm_side(m, "paint_black", W, PM_GLASS, floor, wy1, zf - cab_len + 0.05, zf - cab_len + 0.1)
    dh = t.get("door_h", 1.9)
    for z in zs:
        for sx in (-1, 1):
            pm_door(m, sx, z, dw, floor, floor + dh, W, liv.get("door", liv["body"]), t.get("door_glass", 0.45))
            if liv.get("door_stripe"):  # IDFM: a sky-blue stripe up each side of the door
                for e in (-1, 1):
                    zc = z + e * (dw / 2 + 0.09)
                    pm_side(m, liv["door_stripe"], W, PM_GLASS, y0 + 0.05, y1 - 0.05, zc - 0.05, zc + 0.05)
    # Running gear.
    gear = t["gear"]
    pivots = car.get("pivots", t.get("pivots", L * 0.66))
    if gear == "two_axle":
        for z in (-pivots / 2, pivots / 2):
            pm_axle(m, z, 0.45, W, shoes=car.get("motor", False))
    elif gear == "mf88":
        for z in (-pivots / 2, pivots / 2):
            pm_axle(m, z, 0.42, W, shoes=car.get("motor", False))
        if cab:
            pm_axle(m, hl - 1.3, 0.42, W, shoes=False)   # the steered leading axle
    elif gear == "jacobs":
        # MA 51: half of a shared bogie under each inner end, a whole bogie under the nose.
        for z, sgn in ((-hl, -1),) + (() if cab else ((hl, 1),)):
            art_half_bogie(m, z, sgn, STANDARD, 0.45, 2.1)
        if cab:
            pm_steel_bogie(m, hl - 3.3, 2.1, 0.45, W, shoes=False)
        m.box("paint_black", -1.05, -0.81, 0.12, 0.28, -1.0, 1.0)   # the third-rail shoes, one car in two
    elif gear == RUBBER_TYRED:
        for z in (-pivots / 2, pivots / 2):
            pm_tyre_bogie(m, z, t.get("base", 2.0), motor=car.get("motor", False))
    else:
        for z in (-pivots / 2, pivots / 2):
            pm_steel_bogie(m, z, t.get("base", 2.1), t.get("wheel_r", 0.44), W, shoes=car.get("motor", False) or cab)
    # Roof equipment: the Nord-Sud's pantograph; air conditioning on the newest stock.
    if car.get("pan") is not None:
        hinged_pantograph(m, "pantograph", car["pan"], H, H + 0.45, 0.8, 0.1, 1.2)
    if t.get("aircon"):
        for z in (zr + 1.6, (zf - cab_len) - 1.6):
            m.box("paint_grey", -0.75, 0.75, H - 0.22, H, z - 1.0, z + 1.0)   # within the height: the roof dips under it


def pm_car_figures(t, car, passengers_t=0.075):
    seats, standing, empty = car["seats"], car["standing"], car["empty"]
    return dict(seats=seats, standing=standing, empty=empty, gross=round(empty + (seats + standing) * passengers_t, 1))


def pm_train(prefix, name, description, t, *, cars, formation, ends, speed, power, available, discontinued=None,
             kw, acc, per_km, price, end_cars=2, units=1, coupler="", second=None, extra_ends=(), mid=None):
    """A Paris type: its end car(s), `prefix` (and `extra_ends`: other lengths,
    each (id, name, description, formation, cars, kw, acc, per_km, available)),
    carrying the train's figures and `formation`, and its middle cars, each
    `<mid>-<key>` from `cars` (key: car spec; mid defaults to prefix, and
    another type's middle cars are named by their whole id). ends: the end
    car's spec. A type of one double-ended car has no formation."""
    mid = mid or prefix
    if t["gear"] == RUBBER_TYRED:
        # Rubber tyres roll harder than steel wheels, and the real trains draw 15 to 20 % more a car (#1373, E7): the
        # whole-train figures given below are of steel-wheeled equivalents.
        per_km = round(per_km * RUBBER_ENERGY, 1)
        extra_ends = tuple((a, b, c, d, e, f, g, round(h * RUBBER_ENERGY, 1), i) for (a, b, c, d, e, f, g, h, i) in extra_ends)
    ids = lambda keys: tuple(k if k.startswith("fr-") else f"{mid}-{k}" for k in keys)
    common = dict(gauge=STANDARD, power=tuple(power), kind="metro", boarding=1.0, step_free=False,
                  # The type's own floor and doors (#1382): the research found the drawn floors close to the real ones.
                  board=vehicle_boarding.b(round(t["floor"] * 1000), round(t["door_w"] * 1000), round(t.get("door_h", 1.9) * 1000)),
                  brake=1.1, emergency=1.4, turn=40.0, life_y=40, life_km=4_000_000, mdbf=60_000, noise=82 if t["gear"] != RUBBER_TYRED else 76,
                  running_gear=RUBBER_TYRED if t["gear"] == RUBBER_TYRED else "", articulated=t["gear"] == "jacobs",
                  discontinued=discontinued, crew=0 if t.get("driverless") else 1)
    energy = dict(primary="overhead_wire", secondary="third_rail", s_km=per_km, s_range=0, powertrain="dual_mode") if second == "nord-sud" \
        else dict(primary="third_rail")
    axles = 2 if t["gear"] in ("two_axle",) else 4

    def end(eid, ename, edesc, eform, ecars, ekw, eacc, eper, eav):
        add(FR, eid, ename, edesc, "metro", speed, lambda m: pm_car(m, t, dict(ends, cab=True)),
            **dict(common, **pm_car_figures(t, ends), doors=ends.get("doors", t["doors"]), max_units=units, cars=ecars, end_cars=end_cars,
                   formation=ids(eform), coupler=coupler, acc=eacc, power_kw=ekw, axles=ends.get("axles", axles),
                   grade=4.0 if t["gear"] != RUBBER_TYRED else 7.0, per_km=eper, price=price[0], maint_km=0.8, maint_y=20_000,
                   available=eav, **energy))

    if not formation:
        end_cars = 0
    end(prefix, name, description, formation, len(formation) + end_cars if formation else 1, kw, acc, per_km, available)
    for eid, ename, edesc, eform, ecars, ekw, eacc, eper, eav in extra_ends:
        end(eid, ename, edesc, eform, ecars, ekw, eacc, eper, eav)
    for key, spec in cars.items():
        add(FR, f"{mid}-{key}", spec["name"], spec["description"], "metro", speed, lambda m, spec=spec: pm_car(m, t, spec),
            **dict(common, **pm_car_figures(t, spec), doors=spec.get("doors", t["doors"]), max_units=units * 6, acc=0.0, power_kw=0.0,
                   axles=spec.get("axles", axles), grade=0.0, price=price[1], maint_km=0.4, maint_y=10_000,
                   available=available))  # the train's power and energy are its end cars' (as the RER's trailers)


# The Paris types (#1189). Sources: French and English Wikipedia's article on
# each type, Marc Dufour's "Principe du métro sur pneumatiques" and the others
# named in docs/ASSETS.md. E: an estimate (width, height and floor where no
# source gives them, the oldest stock's doors, seats per car, masses of cars
# no source weighs, energy and prices).
PM_V = [DC600, DC750]   # the network's 600 V until 1969, 750 V since: stock of both eras takes both

# 1900: the first wooden cars (M1 family): a two-axle motor car with one cab
# (8.15 m, 18.5 t, 45 places) and three two-axle trailers (E 8.5 m), brown
# varnished wood, a clerestory roof; trains turned on the terminus loops, so
# one motor car leads (end_cars 1). Width 2.40 E (the loading gauge), height
# 3.3 E, doors two a side E 0.9 m, 40 km/h E.
T1900 = dict(W=2.40, H=3.3, floor=0.95, section="clerestory", front="box1900", gear="two_axle", doors=2, door_w=0.9,
             door_h=1.8, cab_len=1.6, pivots=4.0, pane=0.9, win=(1.85, 2.55),
             liv=dict(body="pm_teak", front="pm_teak", roof="paint_grey", door="pm_teak", under="paint_black",
                      bands=[("timber_dark", 0.95, 1.75)]))
pm_train("fr-paris-1900", "Paris metro wooden train (1900)",
         "The first trains of 1900: a two-axle wooden motor car with one cab and three two-axle trailers, 600 V from the third rail; "
         "it leads its trailers round the terminus loops.", T1900,
         cars={"trailer": dict(L=8.5, seats=20, standing=30, empty=8.0, name="Paris metro wooden trailer (1900)",
                               description="A two-axle wooden trailer of the first trains of 1900, second class."),
               "first": dict(L=8.5, seats=20, standing=25, empty=8.5, name="Paris metro wooden first-class trailer (1900)",
                             description="The two-axle wooden first-class trailer in the middle of the first trains of 1900.",
                             liv=dict(bands=[("pm_red", 0.95, 1.75)]))},
         formation=["trailer", "first", "trailer"], end_cars=1,
         ends=dict(L=8.15, seats=20, standing=25, empty=18.5, motor=True, axles=2),
         speed=40, power=[DC600], available="1900", discontinued="1931", kw=125.0, acc=0.6, per_km=3.0,
         price=(300_000, 80_000))

# Sprague-Thomson, series 1000 of 1927 (the type ran 1908-1983): five steel
# cars M-B-A-B-M of 14.20 m, a motor car at each end (four 128 kW motors,
# 40 t, 32 seats and 82 standing) and trailers (E 19 t); first class red in
# the middle, second class green; four double doors a side (E 1.1 m), a
# clerestory roof, 70 km/h. Width 2.40 m (2.45 over the handles), height E
# 3.42 m, floor E 1.05 m, bogies E 2.1 m and 9 m apart.
TSPR = dict(W=2.40, H=3.42, floor=1.05, section="clerestory", front="sprague", gear="steel", doors=4, door_w=1.1,
            door_h=1.85, cab_len=1.3, pivots=9.0, base=2.1, wheel_r=0.46, pane=0.85, win=(2.0, 2.7),
            liv=dict(body="pm_green", front="pm_green", roof="paint_grey", door="pm_green", under="paint_black"))
pm_train("fr-paris-sprague", "Sprague-Thomson metro train",
         "The steel trains that ran every steel-wheeled line from 1908 to 1983: five cars, a motor car with a cab at each end and three "
         "trailers, first class red in the middle, 600 V then 750 V from the third rail, 70 km/h.", TSPR,
         cars={"b": dict(L=14.2, seats=36, standing=90, empty=19.0, name="Sprague-Thomson trailer",
                         description="A green second-class trailer of a Sprague-Thomson train."),
               "a": dict(L=14.2, seats=36, standing=80, empty=19.0, liv=dict(body="pm_red", door="pm_red"),
                         name="Sprague-Thomson first-class trailer", description="The red first-class trailer in the middle of a Sprague-Thomson train.")},
         formation=["b", "a", "b"], ends=dict(L=14.2, seats=32, standing=82, empty=40.0, motor=True),
         speed=70, power=PM_V, available="1908", discontinued="1983", kw=1024.0, acc=0.8, per_km=10.0, price=(900_000, 400_000))

# Nord-Sud (lines A and B, now 12 and 13), 1910: the Sprague-Thomson body of
# 13.60 m with three doors a side, turquoise blue and pearl grey, first class
# red and straw yellow; two motor cars (35.5 t, four 93 kW motors) and three
# trailers. +600 V from a wire through a small pantograph on one motor car,
# -600 V from a third rail on the other: here both motor cars carry the
# pantograph and their shoes. Withdrawn with the last Sprague-Thomson stock (E).
TNS = dict(TSPR, doors=3, door_w=1.1, pivots=8.6,
           liv=dict(body="pm_ns_blue", front="pm_ns_blue", roof="paint_grey", door="pm_pearl", under="paint_black",
                    bands=[("pm_pearl", 1.85, 2.85)]))
pm_train("fr-paris-nord-sud", "Nord-Sud metro train (1910)",
         "The Nord-Sud company's trains of 1910 for its own lines: five cars in blue and pearl grey, first class red and straw, "
         "600 V from a wire through a pantograph and from a third rail, 750 V from the third rail after 1969.", TNS,
         cars={"b": dict(L=13.6, seats=30, standing=80, empty=18.0, name="Nord-Sud trailer",
                         description="A blue and pearl-grey second-class trailer of a Nord-Sud train."),
               "a": dict(L=13.6, seats=30, standing=70, empty=18.0, liv=dict(body="pm_red", door="pm_straw", bands=[("pm_straw", 1.85, 2.85)]),
                         name="Nord-Sud first-class trailer", description="The red and straw first-class trailer in the middle of a Nord-Sud train.")},
         formation=["b", "a", "b"], ends=dict(L=13.6, seats=23, standing=70, empty=35.5, motor=True, pan=-3.5),
         speed=70, power=PM_V, second="nord-sud", available="1910", discontinued="1983", kw=746.0, acc=0.8, per_km=9.0,
         price=(850_000, 380_000))

# MA 51 (1952-1994): an articulated element of three bodies, end cars of 13.3 m
# with Paul Arzens's rounded nose and a short middle car of 10 m resting on
# the end cars' inner bogies (four bogies 10 m apart, the inner two motored
# and shared); four 1.20 m doors a side on an end car, three on the middle
# car; 55 t; light grey-blue with two yellow bands, the middle car (first
# class) pale yellow. Coupled in pairs, 73.2 m. Width 2.40 E, height 3.40 E.
TMA = dict(W=2.40, H=3.40, floor=1.05, section="round", front="arzens", gear="jacobs", doors=4, door_w=1.2, nose=1.1,
           cab_len=1.4, pane=1.2,
           liv=dict(body="pm_grey_blue", front="pm_grey_blue", band="pm_yellow", roof="paint_grey", door="pm_grey_blue",
                    bands=[("pm_yellow", 1.75, 1.88), ("pm_yellow", 2.82, 2.9)]))
pm_train("fr-paris-ma51", "MA 51 articulated metro unit",
         "An articulated element of three bodies on four bogies (1952-1994): two end cars with Paul Arzens's rounded nose and a short "
         "first-class middle car; two run coupled, 73 m.", TMA,
         cars={"middle": dict(L=10.0, doors=3, seats=10, standing=85, empty=13.0, axles=2, motor=True,
                              liv=dict(body="pm_pale_yellow", door="pm_pale_yellow", bands=[("pm_grey_blue", 1.75, 1.88), ("pm_grey_blue", 2.82, 2.9)]),
                              name="MA 51 middle car", description="The short first-class middle body of an MA 51 element, carried on the end cars' shared bogies.")},
         formation=["middle"], ends=dict(L=13.3, seats=15, standing=125, empty=21.0, motor=True, axles=3),
         speed=70, power=PM_V, available="1952", discontinued="1994", kw=600.0, acc=0.9, per_km=6.0, units=2, coupler="scharfenberg-ma51",
         price=(800_000, 500_000))

# MP 51 (1952-1956): the rubber-tyred prototype car on the shuttle track
# between Porte des Lilas and Pré-Saint-Gervais: one car with a cab at each
# end, 15.40 x 2.45 x 3.40 m, four 1.30 m doors a side, 20 t, two 96 kW motors.
# Blue and cream (E), floor 1.15 m (E).
TMP51 = dict(W=2.45, H=3.40, floor=1.15, section="round", front="round50", gear=RUBBER_TYRED, doors=4, door_w=1.3, nose=0.5,
             pivots=9.6, pane=1.2,
             liv=dict(body="pm_blue", front="pm_blue", roof="paint_grey", door="pm_blue", bands=[("livery_cream", 1.95, 2.93)]))
pm_train("fr-paris-mp51", "MP 51 rubber-tyred prototype car",
         "The first rubber-tyred metro car (1952-1956): one car with a cab at each end, four double doors a side, tried with passengers "
         "on a shuttle line.", TMP51, cars={}, formation=[], ends=dict(L=15.4, seats=48, standing=130, empty=20.0, motor=True),
         speed=60, power=[DC600], available="1952", discontinued="1956", kw=192.0, acc=1.0, per_km=2.5, price=(700_000, 0))

# MP 55 (1956-1999, line 11): four cars M-N-AB-M, head cars 15.095 m and the
# others 14.39 m; four 1.30 m doors a side opened by the passengers' latch;
# 22.6 t (M), 21.8 t (N), 15.7 t (AB); four 66 kW motors on each motor car;
# light blue with yellow stripes, the first-class car yellow with blue ones.
# Width 2.40 E, height 3.45 E, floor 1.18 E.
TMP55 = dict(W=2.40, H=3.45, floor=1.18, section="round", front="round50", gear=RUBBER_TYRED, doors=4, door_w=1.3, nose=0.45,
             pivots=9.6, pane=1.2,
             liv=dict(body="pm_sky", front="pm_sky", roof="paint_grey", door="pm_sky", bands=[("pm_yellow", 1.95, 2.05), ("pm_yellow", 2.88, 2.94)]))
pm_train("fr-paris-mp55", "MP 55 rubber-tyred metro train",
         "Line 11's rubber-tyred trains (1956-1999): four cars in light blue with yellow stripes, a yellow first-class car, "
         "four double doors a side, 60 km/h.", TMP55,
         cars={"n": dict(L=14.39, seats=24, standing=142, empty=21.8, motor=True, name="MP 55 motor car",
                         description="An MP 55 motor car without a cab."),
               "ab": dict(L=14.39, seats=24, standing=142, empty=15.7, name="MP 55 first-class trailer",
                          liv=dict(body="pm_yellow", door="pm_yellow", bands=[("pm_sky", 1.95, 2.05), ("pm_sky", 2.88, 2.94)]),
                          description="The yellow first-class trailer of an MP 55 train.")},
         formation=["n", "ab"], ends=dict(L=15.095, seats=24, standing=135, empty=22.6, motor=True),
         speed=60, power=PM_V, available="1956", discontinued="1999", kw=792.0, acc=1.2, per_km=7.0, price=(1_000_000, 700_000))

# MP 59 (1963-2024, lines 1, 4, 11): six cars M-N-A-B-N-M, 90.39 m (here
# 15.145 m end cars and 15.03 m others, E), 2.40 x 3.485 m, floor 1.18 m;
# four doors a side (E 1.30 m); 1760 kW, 126.4 t; blue, first class cream.
TMP59 = dict(TMP55, H=3.485, front="round60", liv=dict(body="pm_blue", front="pm_blue", roof="paint_grey", door="pm_blue",
                                                         bands=[("paint_white", 1.95, 2.03)]))
pm_train("fr-paris-mp59", "MP 59 rubber-tyred metro train",
         "The rubber-tyred trains of lines 1, 4 and 11 (1963-2024): six cars in blue with a cream first-class car, four double doors a "
         "side, 70 km/h.", TMP59,
         cars={"n": dict(L=15.03, seats=24, standing=93, empty=22.5, motor=True, name="MP 59 motor car", description="An MP 59 motor car without a cab."),
               "a": dict(L=15.03, seats=24, standing=90, empty=17.0, liv=dict(body="livery_cream", door="livery_cream"),
                         name="MP 59 first-class trailer", description="The cream first-class trailer of an MP 59 train."),
               "b": dict(L=15.03, seats=24, standing=93, empty=17.0, name="MP 59 trailer", description="A blue second-class trailer of an MP 59 train.")},
         formation=["n", "a", "b", "n"], ends=dict(L=15.145, seats=24, standing=93, empty=23.5, motor=True),
         speed=70, power=PM_V, available="1963", discontinued="2024", kw=1760.0, acc=1.2, per_km=12.0, price=(1_300_000, 900_000))

# MF 67 (1967 to today, leaving by 2033): five cars M-B-NA-B-M, cab motor cars
# 15.145 m, others 14.39 m (75.4 m), 2.40 x 3.35 m, floor E 1.05 m; four
# 1.30 m doors a side; 26.5 t (M), 25 t (NA), E 18 t (B); 1080 kW; an
# angular flat front; delivered light grey-blue, the first-class car with a
# cream band. Zébulon (W2, 1968): the same in bare stainless steel.
TMF67 = dict(W=2.40, H=3.35, floor=1.05, section="straight", front="angular", gear="steel", doors=4, door_w=1.3, nose=0.25,
             pivots=10.0, base=2.1, wheel_r=0.44, pane=1.2,
             liv=dict(body="pm_grey_blue", front="pm_grey_blue", roof="paint_grey", door="pm_grey_blue", mask="paint_black"))


def pm_mf67(prefix, name, description, liv, first_liv, available, discontinued):
    t = dict(TMF67, liv=liv)
    pm_train(prefix, name, description, t,
             cars={"b": dict(L=14.39, seats=24, standing=116, empty=18.0, name=name.replace("train", "trailer"),
                             description="A second-class trailer of an " + name.replace(" train", "") + " train."),
                   "na": dict(L=14.39, seats=24, standing=116, empty=25.0, motor=True, liv=first_liv,
                              name=name.replace("train", "first-class motor car"),
                              description="The motor car in the middle of an " + name.replace(" train", "") + " train, first class until 1991.")},
             formation=["b", "na", "b"], ends=dict(L=15.145, seats=24, standing=110, empty=26.5, motor=True),
             speed=70, power=PM_V, available=available, discontinued=discontinued, kw=1080.0, acc=1.0, per_km=10.0,
             price=(1_400_000, 1_000_000))


pm_mf67("fr-paris-mf67", "MF 67 metro train",
        "The steel-wheeled trains of most lines from 1967: five cars with an angular front, four double doors a side, delivered in "
        "light grey-blue; 70 km/h.", TMF67["liv"], dict(bands=[("livery_cream", 1.9, 2.05)]), "1967", None)
pm_mf67("fr-paris-mf67-zebulon", "MF 67 Zébulon train",
        "The MF 67 prototype train of 1968 in bare stainless steel, nicknamed Zébulon, that ran with passengers on lines 3, 7 and 9.",
        dict(body="livery_stainless", front="livery_stainless", roof="livery_stainless", door="livery_stainless", mask="paint_black"),
        {}, "1968", "1975")

# MP 73 (1974-2026, lines 6 and 11): the MF 67's body and front on rubber
# tyres, five cars M-N-A-B-M (E 15.145 and 14.39 m), 2.42 x 3.485 m, floor E
# 1.18 m, four doors a side (E 1.30 m), ribbed tyres for line 6's viaducts;
# 1320 kW; royal blue below and light grey above.
TMP73 = dict(TMF67, W=2.42, H=3.485, floor=1.18, gear=RUBBER_TYRED, pivots=9.6, base=2.0,
             liv=dict(body="pm_light_grey", front="pm_royal", roof="paint_grey", door="pm_royal", mask="paint_black",
                      bands=[("pm_royal", 1.06, 2.05)]))
pm_train("fr-paris-mp73", "MP 73 rubber-tyred metro train",
         "Line 6's rubber-tyred trains (1974-2026), quiet on its viaducts: five cars, royal blue below and light grey above, four double "
         "doors a side, 70 km/h.", TMP73,
         cars={"n": dict(L=14.39, seats=24, standing=116, empty=25.0, motor=True, name="MP 73 motor car", description="An MP 73 motor car without a cab."),
               "a": dict(L=14.39, seats=24, standing=110, empty=18.0, name="MP 73 first-class trailer",
                         description="The middle trailer of an MP 73 train, first class until 1991."),
               "b": dict(L=14.39, seats=24, standing=116, empty=18.0, name="MP 73 trailer", description="A second-class trailer of an MP 73 train.")},
         formation=["n", "a", "b"], ends=dict(L=15.145, seats=24, standing=110, empty=26.0, motor=True),
         speed=70, power=[DC750], available="1974", discontinued="2026", kw=1320.0, acc=1.3, per_km=10.0, price=(1_600_000, 1_100_000))

# MF 77 (1978 to today): five cars M-B-NA-B-M, 15.47 and 15.50 m (77.41 m),
# barrel sides 2.47 m at the shoulder, 3.46 m high, floor 1.045 m; three
# 1.575 m plug doors a side; 29.5, 21.4 and 29 t; 1500 kW; royal blue and white.
TMF77 = dict(W=2.47, H=3.46, floor=1.045, section="bulged", front="mf77", gear="steel", doors=3, door_w=1.575, nose=0.55,
             pivots=10.0, base=2.2, wheel_r=0.43, pane=1.5, win=(1.95, 2.85), door_h=1.9,
             liv=dict(body="paint_white", front="pm_royal", roof="paint_grey", door="pm_royal", mask="paint_black",
                      bands=[("pm_royal", 1.8, 1.9)]))
pm_train("fr-paris-mf77", "MF 77 metro train",
         "The wide barrel-sided trains of lines 7, 8 and 13 from 1978: five cars in royal blue and white, three wide doors a side, "
         "built for the suburban extensions.", TMF77,
         cars={"b": dict(L=15.5, seats=52, standing=120, empty=21.4, name="MF 77 trailer", description="A trailer of an MF 77 train."),
               "na": dict(L=15.5, seats=52, standing=120, empty=29.0, motor=True, name="MF 77 middle motor car",
                          description="The motor car in the middle of an MF 77 train, first class until 1991.")},
         formation=["b", "na", "b"], ends=dict(L=15.47, seats=45, standing=117, empty=29.5, motor=True),
         speed=70, power=[DC750], available="1978", kw=1500.0, acc=1.0, per_km=11.0, price=(1_700_000, 1_200_000))

# MF 88 (1993-2026, line 7 bis): three cars M-B-M of 15.50 m (46.44 m) with
# gangways, on single steered axles 10.3 m apart and a leading axle at each
# end instead of bogies; 2.44 m wide, floor 1.07 m, height E 3.46 m; three
# 1.576 m plug doors a side; 27.1 and 20 t; 840 kW, held to 40 km/h; jade
# green and white with a black front (E).
TMF88 = dict(TMF77, W=2.44, floor=1.07, front="mf88", gear="mf88", gangway=True, pivots=10.3, door_w=1.576,
             liv=dict(body="paint_white", front="paint_white", roof="paint_grey", door="pm_jade", mask="paint_black",
                      bands=[("pm_jade", 1.82, 1.92)]))
pm_train("fr-paris-mf88", "MF 88 metro train",
         "Line 7 bis's three-car trains (1993-2026), open from end to end, on single steered axles instead of bogies; held to 40 km/h.", TMF88,
         cars={"b": dict(L=15.5, seats=24, standing=118, empty=20.0, axles=2, name="MF 88 trailer", description="The middle trailer of an MF 88 train.")},
         formation=["b"], ends=dict(L=15.5, seats=24, standing=118, empty=27.1, motor=True, axles=3),
         speed=40, power=[DC750], available="1993", discontinued="2026", kw=840.0, acc=1.0, per_km=6.0, price=(2_200_000, 1_500_000))

# MP 89 (1997 to today): aluminium cars open from end to end, Roger Tallon's
# raked front; CC (with a driver) six cars S-N-N-N-N-S (90.28 m), five on
# line 6 (75 m); CA (driverless, line 14 then 4) six cars, a passengers'
# window at each end. 2.448 x 3.47 m, floor E 1.12 m, three 1.65 m doors a
# side; end cars E 15.3 m and others E 14.92 m; 2000 kW. White with jade
# green and a dark front (E: "the original livery").
TMP89 = dict(W=2.448, H=3.47, floor=1.12, section="straight", front="tallon", gear=RUBBER_TYRED, doors=3, door_w=1.65, nose=1.1,
             gangway=True, pivots=9.6, base=2.0, pane=1.6, win=(1.95, 2.85), door_h=1.905, cab_len=1.0,
             liv=dict(body="paint_white", front="paint_white", roof="paint_grey", door="pm_jade", mask="paint_black",
                      window_band="paint_black", bands=[("pm_jade", 1.1, 1.3)]))
MP89_N = dict(L=14.92, seats=24, standing=96, empty=25.0, motor=True, name="MP 89 motor car",
              description="A motor car of an MP 89 or MP 05 train, open at both ends to the next.")
pm_train("fr-paris-mp89cc", "MP 89 CC rubber-tyred metro train, 6 cars",
         "The rubber-tyred trains with drivers of lines 1 and 4 (1997 on): six aluminium cars open from end to end, Roger Tallon's "
         "raked front, three wide doors a side, 70 km/h.", TMP89,
         cars={"n": MP89_N}, formation=["n"] * 4, mid="fr-paris-mp89", ends=dict(L=15.3, seats=22, standing=98, empty=22.0),
         speed=70, power=[DC750], available="1997", kw=2000.0, acc=1.3, per_km=14.0, price=(2_600_000, 2_000_000),
         extra_ends=[("fr-paris-mp89cc-5", "MP 89 CC rubber-tyred metro train, 5 cars",
                      "The MP 89 with a driver in five cars, as line 6 runs it since 2023: 75 m, three wide doors a side, 70 km/h.",
                      ["n"] * 3, 5, 1600.0, 1.3, 12.0, "2023")])
TMP89CA = dict(TMP89, driverless=True)
pm_train("fr-paris-mp89ca", "MP 89 CA driverless rubber-tyred metro train",
         "The driverless rubber-tyred trains that opened line 14 in 1998: six cars open from end to end, a window for the passengers at "
         "each end, 80 km/h.", TMP89CA,
         cars={}, formation=["fr-paris-mp89-n"] * 4, ends=dict(L=15.3, seats=22, standing=98, empty=23.0), speed=80, power=[DC750], available="1998",
         kw=2000.0, acc=1.3, per_km=14.0, price=(2_900_000, 0))

# MP 05 (2011 to today, lines 1, 14, 4): the MP 89 CA's successor, driverless,
# six cars (90.28 m), 2.448 x 3.47 m, floor 1.12 m, three 1.65 m doors a side,
# air conditioning on the roof, LED lamps; 143 t, 2000 kW, 80 km/h.
TMP05 = dict(TMP89CA, aircon=True)
pm_train("fr-paris-mp05", "MP 05 driverless rubber-tyred metro train",
         "The driverless rubber-tyred trains that automated line 1 from 2011: six air-conditioned cars open from end to end, a window for "
         "the passengers at each end, 80 km/h.", TMP05,
         cars={"n": dict(MP89_N, empty=24.5, name="MP 05 motor car", description="A motor car of an MP 05 train, open at both ends to the next.")},
         formation=["n"] * 4, ends=dict(L=15.3, seats=24, standing=92, empty=23.0), speed=80, power=[DC750], available="2011",
         kw=2000.0, acc=1.3, per_km=14.0, price=(3_200_000, 2_400_000))

# MF 01 (2008 to today, lines 2, 5, 9): five cars, trailer end cars of 15.70 m
# with the cab and three motor cars of 14.80 m between them (75.8 m), open
# from end to end; 2.40 x 3.444 m, floor 1.015 m; three plug doors a side (E
# 1.60 m); bogies 2.0 m, wheels 830 mm; 1236 kW; white and grey with a jade
# green front band (E).
TMF01 = dict(W=2.40, H=3.444, floor=1.015, section="straight", front="mf01", gear="steel", doors=3, door_w=1.6, nose=1.0,
             gangway=True, pivots=10.0, base=2.0, wheel_r=0.415, pane=1.5, win=(1.9, 2.8), cab_len=1.0, aircon=False,
             liv=dict(body="paint_white", front="pm_jade", roof="paint_grey", door="paint_grey", mask="paint_black",
                      window_band="paint_black", bands=[("paint_grey", 0.95, 1.25)]))
pm_train("fr-paris-mf01", "MF 01 metro train",
         "The steel-wheeled trains of lines 2, 5 and 9 from 2008: five cars open from end to end, longer trailer end cars with the cabs "
         "and three motor cars, three wide doors a side, 70 km/h.", TMF01,
         cars={"n": dict(L=14.8, seats=22, standing=92, empty=26.5, motor=True, name="MF 01 motor car",
                         description="A motor car from the middle of an MF 01 train.")},
         formation=["n"] * 3, ends=dict(L=15.7, seats=22, standing=92, empty=23.5),
         speed=70, power=[DC750], available="2008", kw=1236.0, acc=1.1, per_km=10.0, price=(2_400_000, 1_900_000))

# MP 14 (2020 on): cars of 15.04 m, open from end to end, faceted sides, an
# upright front with a lit ring round the windscreen; 2.45 m wide, height and
# floor E 3.47 and 1.12 m; three doors a side (E 1.65 m); trailer end cars, a
# trailer in the middle of the eight-car train. CA8 (driverless, line 14,
# 120 m), CA6 (line 4, 90 m), CC5 (with drivers, line 11, 75 m). White, a
# silver band low down, sky-blue door stripes (the region's livery, no marks).
TMP14 = dict(W=2.45, H=3.47, floor=1.12, section="faceted", front="ledring", gear=RUBBER_TYRED, doors=3, door_w=1.65, nose=0.35,
             gangway=True, pivots=9.6, base=2.0, pane=1.6, win=(2.0, 2.8), door_h=1.905, cab_len=1.0, aircon=True, driverless=True,
             liv=dict(body="paint_white", front="paint_white", roof="paint_grey", door="paint_white", door_stripe="pm_sky",
                      window_band="paint_black", bands=[("paint_silver", 1.02, 1.32)]))
MP14_CARS = {"n": dict(L=15.04, seats=23, standing=95, empty=26.0, motor=True, name="MP 14 motor car",
                       description="A motor car of an MP 14 train, open at both ends to the next."),
             "b": dict(L=15.04, seats=23, standing=95, empty=23.0, name="MP 14 trailer",
                       description="The trailer in the middle of the eight-car MP 14 train.")}
pm_train("fr-paris-mp14-ca8", "MP 14 driverless rubber-tyred metro train, 8 cars",
         "Line 14's driverless trains from 2020: eight cars open from end to end, 120 m, faceted sides and a lit ring round the front "
         "window, 80 km/h.", TMP14, cars=MP14_CARS, formation=["n", "n", "b", "n", "n", "n"], mid="fr-paris-mp14",
         ends=dict(L=15.04, seats=23, standing=93, empty=24.0), speed=80, power=[DC750], available="2020", kw=2900.0, acc=1.3,
         per_km=18.0, price=(3_500_000, 2_800_000),
         extra_ends=[("fr-paris-mp14-ca6", "MP 14 driverless rubber-tyred metro train, 6 cars",
                      "The MP 14 in six driverless cars, as line 4 runs it since 2022: 90 m, 80 km/h.", ["n"] * 4, 6, 2320.0, 1.3, 14.0, "2022")])
pm_train("fr-paris-mp14-cc5", "MP 14 CC rubber-tyred metro train, 5 cars",
         "The MP 14 with drivers in five cars, as line 11 runs it since 2023: 75 m, a cab behind the lit front, 80 km/h.",
         dict(TMP14, driverless=False), cars={}, formation=["fr-paris-mp14-n"] * 3, ends=dict(L=15.04, seats=21, standing=91, empty=24.0),
         speed=80, power=[DC750], available="2023", kw=1740.0, acc=1.3, per_km=11.0, price=(3_500_000, 0))

# MF 19 (2025 on): the MP 14's steel-wheeled sibling: trailer end cars with
# the cab and motor cars between, open from end to end, three plug doors a
# side (E 1.60 m), 2.40 m wide, height and floor E 3.45 and 1.02 m. Four cars
# of E 15.2 m (61 m, lines 3 bis and 7 bis), five of E 15.2 m (76 m, lines 3,
# 10, 12) and five of E 15.48 m (77.4 m, lines 7, 8, 13). Power E.
TMF19 = dict(TMP14, W=2.40, H=3.45, floor=1.02, gear="steel", door_w=1.6, driverless=False, base=2.0, wheel_r=0.415, pivots=10.0,
             door_h=1.9, win=(1.9, 2.7))
pm_train("fr-paris-mf19-5", "MF 19 metro train, 5 cars",
         "The new steel-wheeled trains from 2025, line 10 first: five cars open from end to end, 76 m, faceted sides and a lit ring "
         "round the front window, 70 km/h.", TMF19,
         cars={"n": dict(L=15.2, seats=24, standing=94, empty=26.0, motor=True, name="MF 19 motor car",
                         description="A motor car from the middle of an MF 19 train.")},
         formation=["n"] * 3, mid="fr-paris-mf19", ends=dict(L=15.2, seats=24, standing=94, empty=24.0), speed=70, power=[DC750], available="2025",
         kw=1400.0, acc=1.1, per_km=10.0, price=(2_800_000, 2_200_000),
         extra_ends=[("fr-paris-mf19-4", "MF 19 metro train, 4 cars",
                      "The MF 19 in four cars for the short lines 3 bis and 7 bis, from 2026: 61 m, 70 km/h.", ["n"] * 2, 4, 1000.0, 1.1, 8.0, "2026")])
pm_train("fr-paris-mf19-long", "MF 19 metro train, 5 long cars",
         "The MF 19 in its longer five-car form for lines 7, 8 and 13, from 2027: 77.4 m, 70 km/h.", TMF19,
         cars={"n": dict(L=15.48, seats=24, standing=96, empty=26.5, motor=True, name="MF 19 long motor car",
                         description="A motor car from the middle of a long MF 19 train.")},
         formation=["n"] * 3, ends=dict(L=15.48, seats=24, standing=96, empty=24.5), speed=70, power=[DC750], available="2027",
         kw=1400.0, acc=1.1, per_km=10.0, price=(2_800_000, 2_200_000))


# --- Italy ------------------------------------------------------------------
IT = "italy"
emu(IT, "it-double-deck-regional", "Double-deck regional unit, Italy", "A five-car double-deck regional unit at 3 kV DC.",
    cars=5, speed=160, gauge=STANDARD, power=[DC3], double=True, H=4.3, L=26.0, doors=2, door_w=1.3, seats=130, standing=100,
    ends=("slope", "slope"), nose=2.5, liv=dict(body="paint_white", band="livery_green", lower="paint_grey", front="red_paint", band_y=(2.45, 2.6)),
    empty=55.0, gross=72.0, available="2019")
emu(IT, "it-regional-emu", "Regional electric unit, Italy", "A four-car single-deck regional unit at 3 kV DC with low floors at the doors.",
    cars=4, speed=160, gauge=STANDARD, power=[DC3], ends=("slope", "slope"), nose=2.5, floor=0.6, doors=2,  # Pop ~600 (#1371)
    liv=dict(body="paint_white", band="livery_green", lower="paint_grey", front="red_paint"), seats=60, standing=80, available="2014")
high_speed(IT, "it-high-speed", "High-speed train, Italy, 8 cars", "An eight-car high-speed multiple unit for the 25 kV high-speed lines and 3 kV DC main lines, 300 km/h.",
           cars=8, speed=300, gauge=STANDARD, power=[AC25, DC3], liv=dict(body="livery_red", band="paint_silver", nose="livery_charcoal"), available="2008")
hauled(IT, "it-intercity-loco", "Electric locomotive, 3 kV DC", "A four-axle 3 kV DC locomotive for intercity and regional trains.",
       "it-intercity-coach", "Intercity coach, Italy", "A 26.4 m intercity coach.",
       cars=7, speed=200, gauge=STANDARD, power=[DC3], loco_liv=dict(body="paint_white", band="livery_green", front="red_paint"),
       coach_liv=dict(body="paint_white", band="livery_green", lower="paint_grey"), loco_dates=("1999", None), coach_dates=("1980", None))
metro(IT, "it-metro-car", "Metro car, Italy", "One 17 m car of a six-car metro train, 1.5 kV DC from overhead wires.",
      cars=6, speed=90, gauge=STANDARD, power=[DC15], third_rail=False, L=17.5, W=2.85, liv=dict(body="paint_silver", band="livery_green", front="paint_white"),
      available="2000")
tram(IT, "it-tram", "Articulated tram, Italy", "A 31 m low-floor tram at 600 V for the standard-gauge city networks.",
     sections=[7.5, 4.0, 8.0, 4.0, 7.5], speed=70, gauge=STANDARD, power=("600V DC",), liv=dict(body="livery_orange", lower="paint_white", front="livery_orange"),
     available="2000")

# --- Austria: the rack railways of the Alps (#427, #592) ----------------------
AT = "austria"
at_green = dict(body="livery_dark_green", band="livery_cream", front="livery_cream", roof="paint_grey")
# As on the Schafberg and the Schneeberg: a diesel rack-only locomotive that stays below its coaches, pushing them up and
# leading them down. The data names no country; the regions of the game are in the packs.
hauled(AT, "at-rack-loco", "Rack locomotive, pushing, Austria", "A diesel rack-only locomotive that pushes its two coaches up Abt rack track of up to 25 % and leads them down.",
       "at-rack-coach", "Rack railway coach, Austria", "A 12 m open-windowed coach for a pushed rack train, with a brakeman's platform.",
       cars=3, speed=12, gauge=METRE, power=[], kind="rack", electric=False, L_loco=10.0, W=2.5, H=3.5, L_coach=12.0, coach_H=3.4,
       coach_W=2.5, coach_seats=56, kw=420, loco_mass=22.0, per_km=2.6, loco_liv=at_green,
       coach_liv=dict(body="livery_cream", band="livery_dark_green", lower="livery_dark_green"), loco_dates=("1992", None), coach_dates=("1992", None),
       max_units=1, turn=60.0, grade=25.0, acc=0.3, rack_only=True, pushes=True, price=3_200_000, maint_y=38_000)
emu(AT, "at-rack-railcar", "Rack railcar, Austria", "A single metre-gauge diesel railcar with a cogwheel for Abt rack track of up to 25 %.",
    cars=1, speed=30, gauge=METRE, power=[], diesel=True, L=15.0, W=2.5, H=3.5, liv=dict(body="livery_dark_green", band="livery_cream", front="livery_cream"),
    doors=2, seats=44, standing=30, turn=60.0, grade=25.0, acc=0.5, kind="rack", max_units=2, available="1990")


# --- Switzerland ------------------------------------------------------------
CH = "switzerland"
ch_red = dict(body="livery_red", band="paint_white", lower="paint_grey", front="livery_red", roof="paint_grey")
emu(CH, "ch-double-deck-commuter", "Double-deck commuter unit, Switzerland", "A four-car double-deck commuter unit at 15 kV 16.7 Hz.",
    cars=4, speed=160, gauge=STANDARD, power=[AC15], double=True, H=4.6, L=25.0, doors=2, door_w=1.8, seats=110, standing=130,
    ends=("slope", "slope"), nose=2.5, liv=dict(body="livery_red", band="paint_white", front="paint_white", roof="paint_grey", band_y=(2.55, 2.7)),
    empty=55.0, gross=72.0, available="2011")
hauled(CH, "ch-intercity-loco", "Electric locomotive, 15 kV 16.7 Hz", "A four-axle 15 kV 16.7 Hz locomotive for double-deck intercity trains.",
       "ch-intercity-double-deck", "Double-deck intercity coach", "A 26.8 m double-deck intercity coach.",
       cars=9, speed=200, gauge=STANDARD, power=[AC15], loco_liv=ch_red, coach_liv=dict(body="paint_white", band="livery_red", lower="paint_grey"),
       coach_double=True, coach_H=4.6, L_coach=26.8, coach_seats=110, loco_dates=("1992", None), coach_dates=("1997", None), push_pull=True)
emu(CH, "ch-metre-gauge-unit", "Metre-gauge regional unit", "A three-car metre-gauge unit at 11 kV 16.7 Hz for the mountain lines, climbing 7 % on adhesion.",
    cars=3, speed=100, gauge=METRE, power=["11kV 16.7Hz"], L=18.0, W=2.65, H=3.75, ends=("slope", "slope"), nose=2.0,
    liv=dict(body="livery_red", band="paint_grey", front="paint_white"), doors=2, seats=50, standing=60, turn=45.0, grade=7.0,
    floor=1.0, available="2010")
emu(CH, "ch-rack-railcar", "Rack railcar", "A two-car metre-gauge railcar with a cogwheel for rack sections up to 25 %, at 1.5 kV DC.",
    cars=2, speed=40, gauge=METRE, power=[DC15], L=17.0, W=2.65, H=3.7, liv=dict(body="livery_red", band="livery_cream", front="livery_cream"),
    doors=2, seats=48, standing=40, turn=60.0, grade=25.0, acc=0.6, kwh_car=6.0, kind="rack", available="1989")
# A rack-only locomotive below its two coaches (#427): it pushes them up and leads them down, as on the Brienz Rothorn
# and Austria's Schafberg and Schneeberg; no adhesion drive, so its trains keep to rack track.
hauled(CH, "ch-rack-loco", "Rack locomotive, pushing", "A diesel rack-only locomotive that pushes its two coaches up rack track of up to 25 % and leads them down.",
       "ch-rack-coach", "Rack railway coach", "A 12 m open-windowed coach for a pushed rack train.",
       cars=3, speed=15, gauge=METRE, power=[], kind="rack", electric=False, L_loco=10.5, W=2.6, H=3.6, L_coach=12.0, coach_H=3.4,
       coach_W=2.6, coach_seats=48, kw=600, loco_mass=24.0, per_km=3.0, loco_liv=dict(body="livery_red", band="livery_cream", front="livery_cream"),
       coach_liv=dict(body="livery_cream", band="livery_red", lower="livery_red"), loco_dates=("1975", None), coach_dates=("1975", None),
       max_units=1, turn=60.0, grade=25.0, acc=0.3, rack_only=True, pushes=True, price=3_500_000, maint_y=40_000)
metro(CH, "ch-rubber-metro", "Automated rubber-tyred metro", "A two-car driverless rubber-tyred metro unit for steep city lines, 750 V from a third rail.",
      cars=2, speed=60, gauge=STANDARD, power=[DC750], tyres=True, L=15.3, W=2.45, H=3.4, doors=3, crew=0,
      liv=dict(body="paint_white", band="livery_red", front="livery_red"), grade=12.0, acc=1.3, available="2008")
tram(CH, "ch-tram", "Metre-gauge tram, Switzerland", "A 44.5 m low-floor tram for metre-gauge city networks, 600 V.",
     sections=[8.0, 4.5, 7.5, 4.5, 7.5, 4.5, 8.0], W=2.4, speed=70, gauge=METRE, power=("600V DC",), seats=90, standing=180,
     liv=dict(body="livery_cream", lower="livery_dark_green", front="livery_dark_green"), grade=8.0, available="2009")

# --- Germany ----------------------------------------------------------------
DE = "germany"
emu(DE, "de-s-bahn-emu", "S-Bahn unit, overhead wire", "A four-car S-Bahn unit for 15 kV 16.7 Hz, three wide doors a side.",
    cars=4, speed=140, gauge=STANDARD, power=[AC15], doors=3, door_w=1.4, floor=1.0, L=17.0, W=3.0, H=4.2,
    ends=("slope", "slope"), nose=1.8, liv=dict(body="livery_red", band="paint_white", lower="paint_white", front="livery_red"),
    seats=48, standing=100, available="2000")
emu(DE, "de-s-bahn-third-rail", "S-Bahn unit, third rail", "A four-car S-Bahn unit taking 750 V from a third rail, for the cities whose S-Bahn has no wires.",
    cars=4, speed=100, gauge=STANDARD, power=[DC750], third_rail=True, doors=3, door_w=1.4, floor=1.0, L=18.4, W=3.1, H=3.6,
    liv=dict(body="livery_red", lower="yellow_paint", front="livery_red"), seats=46, standing=110, available="1996")
emu(DE, "de-double-deck-regional", "Double-deck regional unit, Germany", "A four-car double-deck regional unit at 15 kV 16.7 Hz.",
    cars=4, speed=160, gauge=STANDARD, power=[AC15], double=True, H=4.6, L=26.0, doors=2, door_w=1.3, seats=120, standing=110,
    ends=("slope", "slope"), nose=2.5, liv=dict(body="paint_white", band="livery_red", lower="livery_red", front="livery_red", band_y=(2.55, 2.7)),
    empty=55.0, gross=72.0, available="2007")
high_speed(DE, "de-high-speed", "High-speed train, Germany, 8 cars", "An eight-car high-speed multiple unit for 15 kV 16.7 Hz and 25 kV, 300 km/h.",
           cars=8, speed=300, gauge=STANDARD, power=[AC15, AC25], liv=dict(body="paint_white", band="livery_charcoal", nose="paint_white"), available="1991")
hauled(DE, "de-intercity-loco", "Electric locomotive, Germany", "A four-axle 15 kV 16.7 Hz locomotive for intercity trains.",
       "de-intercity-coach", "Intercity coach, Germany", "A 26.4 m intercity open coach.",
       cars=8, speed=200, gauge=STANDARD, power=[AC15], loco_liv=dict(body="livery_red", band="paint_white", front="livery_red"),
       coach_liv=dict(body="paint_white", band="livery_red"), loco_dates=("1997", None), coach_dates=("1980", None))
metro(DE, "de-u-bahn-car", "U-Bahn car, Germany", "One 16 m car of a six-car U-Bahn train, 750 V from a third rail.",
      cars=6, speed=80, gauge=STANDARD, power=[DC750], L=16.0, W=2.65, H=3.4, doors=3, liv=dict(body="yellow_paint", band="paint_white", front="yellow_paint"),
      available="1998")
tram(DE, "de-tram", "Articulated tram, Germany", "A 30 m low-floor tram for the standard-gauge networks, 750 V.",
     sections=[7.0, 4.0, 8.0, 4.0, 7.0], speed=70, gauge=STANDARD, W=2.4, liv=dict(body="livery_cream", lower="livery_red", front="livery_red"),
     seats=64, standing=120, available="1990")

# --- United Kingdom ---------------------------------------------------------
UK = "united-kingdom"
uk_front = "yellow_paint"
emu(UK, "uk-third-rail-emu", "Third-rail suburban unit", "A five-car 750 V third-rail suburban unit, built to Britain's smaller loading gauge.",
    cars=5, speed=160, gauge=STANDARD, power=[DC750], third_rail=True, L=20.0, W=2.8, H=3.75, doors=2, door_w=1.5,
    liv=dict(body="paint_white", band="paint_navy", lower="paint_navy", front=uk_front), seats=64, standing=90, available="2003")
emu(UK, "uk-dual-voltage-emu", "Dual-voltage commuter unit", "A twelve-car commuter unit for 25 kV wires and 750 V third rail, through the city centre.",
    cars=12, speed=160, gauge=STANDARD, power=[AC25, DC750], L=20.0, W=2.8, H=3.75, doors=2, door_w=1.6, floor=1.0,
    ends=("slope", "slope"), nose=1.6, liv=dict(body="paint_white", band="livery_light_blue", front=uk_front),
    secondary="third_rail", s_km=3.0, s_range=0, powertrain="dual_mode", seats=55, standing=85, kwh_car=2.6, available="2016")
emu(UK, "uk-regional-dmu", "Regional diesel unit, United Kingdom", "A two-car diesel unit for Britain's unelectrified branch and regional lines.",
    cars=2, speed=120, gauge=STANDARD, power=[], diesel=True, L=23.0, W=2.73, H=3.77, doors=2, door_w=1.2,
    liv=dict(body="livery_charcoal", band="livery_lime", front=uk_front), seats=70, standing=50, available="1984")
emu(UK, "uk-slam-door-emu", "Slam-door suburban unit", "A four-car third-rail unit of the old kind with a door to every seating bay, no longer built.",
    cars=4, speed=145, gauge=STANDARD, power=[DC750], third_rail=True, L=20.0, W=2.82, H=3.8, doors=8, sliding=False,
    liv=dict(body="livery_dark_green", front=uk_front), seats=88, standing=40, step_free=False, boarding=3.0,
    available="1951", discontinued="1974")
high_speed(UK, "uk-intercity-bimode", "Bi-mode intercity train, United Kingdom, 9 cars", "A nine-car intercity unit for 25 kV wires and diesel beyond them, 200 km/h, to Britain's loading gauge.",
           cars=9, speed=200, gauge=STANDARD, power=[AC25], L_end=26.0, L_mid=26.0, W=2.7, H=3.85, nose=5.0,
           liv=dict(body="paint_navy", band="paint_silver", nose=uk_front), available="2017",
           end_extra=dict(kind="intercity", secondary="diesel", s_km=4.0, s_range=1000, powertrain="dual_mode", co2=10600, nox=48, pm=1000),
           mid_name="Bi-mode intercity car")
emu(UK, "uk-high-speed-emu", "Domestic high-speed unit", "A six-car domestic high-speed unit for 25 kV high-speed lines and 750 V third rail beyond, 225 km/h.",
    cars=6, speed=225, gauge=STANDARD, power=[AC25, DC750], kind="high_speed", L=20.0, W=2.8, H=3.8, ends=("slope", "slope"), nose=3.0, doors=2,
    liv=dict(body="livery_charcoal", band="livery_light_blue", front=uk_front), secondary="third_rail", s_km=3.0, s_range=0, powertrain="dual_mode",
    seats=60, standing=40, kwh_car=3.4, available="2009")
metro(UK, "uk-tube-car", "Deep-level tube car", "One 16 m car of a seven-car deep-level tube train, low and round to fit the small tunnels, 630 V from conductor rails.",
      cars=7, speed=100, gauge=STANDARD, power=["630V DC"], L=16.0, W=2.62, H=2.87, doors=2, floor=0.735,  # 2009 stock ~735 (#1371)
      door_w=1.6, singles=((-6.4, 0.8, -1),),  # two double doors and a single-leaf one a side, as vehicle_boarding.py counts them (#1518)
      liv=dict(body="paint_white", band="paint_navy", front="livery_red", door="livery_red"), seats=32, standing=110, available="1992")
tram(UK, "uk-tram", "Articulated tram, United Kingdom", "A 32 m low-floor tram for Britain's street-running light rail, 750 V.",
     sections=[8.0, 5.0, 6.0, 5.0, 8.0], speed=80, gauge=STANDARD, liv=dict(body="paint_silver", lower="livery_purple", front="livery_purple"), available="1999")
both_sides(UK, "uk-double-deck-bus", "Double-deck bus", "An 11 m two-axle low-floor double-deck hybrid bus, 4.3 m high.",
           liv=dict(body="livery_red", lower="paint_black"), L=11.2, double=True, available="2008")
both_sides(UK, "uk-city-bus", "Single-deck city bus, United Kingdom", "A 12 m low-floor single-deck bus with two doors.",
           liv=dict(body="paint_white", lower="paint_navy"), doors=2, seats=38, standing=52, available="1995")

# --- United States ----------------------------------------------------------
US = "united-states"
hauled(US, "us-commuter-loco", "Commuter diesel locomotive", "A four-axle diesel locomotive for push-pull bilevel commuter trains.",
       "us-bilevel-coach", "Bilevel commuter coach", "A 26 m bilevel commuter coach for the large North American loading gauge.",
       cars=6, speed=145, gauge=STANDARD, power=[], kind="commuter", electric=False, L_loco=21.0, W=3.15, H=4.7, loco_nose=1.2, kw=3200,
       loco_mass=100.0, per_km=4.0, loco_liv=dict(body="paint_silver", band="blue_paint", front="blue_paint"),
       coach_liv=dict(body="livery_stainless", band="blue_paint", roof="paint_grey"), coach_double=True, coach_H=4.85, coach_W=3.2,
       coach_seats=140, loco_dates=("1994", None), coach_dates=("1978", None), push_pull=True)
emu(US, "us-commuter-emu", "Commuter electric unit, United States", "A 26 m electric commuter car for overhead wire and third rail, run in married pairs up to twelve.",
    cars=8, speed=160, gauge=STANDARD, power=["12.5kV 60Hz", "700V DC"], L=25.9, W=3.2, H=4.1, doors=2, door_w=1.3, floor=1.295,  # M7 51 in (#1371)
    liv=dict(body="livery_stainless", band="livery_red", front="livery_stainless"), secondary="third_rail", s_km=3.0, s_range=0,
    powertrain="dual_mode", seats=110, standing=60, empty=60.0, gross=72.0, available="2002")
hauled(US, "us-intercity-loco", "Intercity diesel locomotive", "A four-axle 200 km/h diesel locomotive for long-distance trains.",
       "us-intercity-coach", "Bilevel long-distance coach", "A 26 m bilevel coach for long-distance trains.",
       cars=7, speed=177, gauge=STANDARD, power=[], electric=False, L_loco=21.5, W=3.15, H=4.75, loco_nose=1.6, kw=3300,
       loco_mass=100.0, per_km=4.5, loco_liv=dict(body="paint_silver", band="livery_red", front="paint_navy"),
       coach_liv=dict(body="livery_stainless", band="livery_red", lower="paint_navy"), coach_double=True, coach_H=4.9, coach_W=3.2,
       coach_seats=74, loco_dates=("2016", None), coach_dates=("1979", None))
high_speed(US, "us-high-speed", "High-speed trainset, United States, 9 cars", "A nine-car tilting high-speed trainset for 12.5 kV and 25 kV 60 Hz, 240 km/h.",
           cars=9, speed=240, gauge=STANDARD, power=["12.5kV 60Hz", "25kV 60Hz", "12kV 25Hz"], W=3.2, H=4.2, nose=6.0,
           liv=dict(body="livery_stainless", band="paint_navy", nose="livery_charcoal"), available="2000")
metro(US, "us-subway-car", "Subway car, United States", "One 18 m car of an eight-car subway train, 625 V from a third rail.",
      cars=8, speed=90, gauge=STANDARD, power=["625V DC"], L=18.4, W=3.05, H=3.7, doors=4,
      liv=dict(body="livery_stainless", band="paint_navy", front="livery_stainless"), seats=40, standing=140, available="2000")
metro(US, "us-light-rail", "Light rail vehicle, United States", "A 28 m high-floor articulated light rail vehicle under 750 V wires, coupled in trains of three.",
      cars=3, speed=90, gauge=STANDARD, power=[DC750], third_rail=False, kind="light_rail", L=28.0, W=2.65, H=3.8, doors=4,
      liv=dict(body="paint_white", band="livery_red", front="livery_red"), seats=64, standing=110, empty=45.0, gross=58.0, axles=6,
      turn=25.0, grade=6.0, price=4_000_000, available="1981",
      sections=([0.0], [[9.8, 0.0], [0.0, -9.8]]))  # two bodies on three bogies, the middle one shared, six axles (#1330)
tram(US, "us-streetcar", "Modern streetcar", "A 20 m three-section low-floor streetcar for downtown loops, 750 V.",
     sections=[7.5, 5.0, 7.5], hung=(1,), speed=70, gauge=STANDARD, liv=dict(body="livery_orange", lower="paint_silver", front="livery_orange"),
     seats=30, standing=110, available="2001")

# --- China ------------------------------------------------------------------
CN = "china"
high_speed(CN, "cn-high-speed", "High-speed trainset, China, 8 cars", "An eight-car 350 km/h high-speed multiple unit at 25 kV, wider than European trains.",
           cars=8, speed=350, gauge=STANDARD, power=[AC25], W=3.36, H=4.05, nose=9.0, L_end=27.2, L_mid=25.0, seats_end=40, seats_mid=90,
           liv=dict(body="paint_white", band="blue_paint", nose="paint_grey"), kwh_car=3.5, floor=1.25, available="2008")  # CR400AF 1,250 (#1371)
emu(CN, "cn-suburban-emu", "Suburban electric unit, China", "An eight-car 25 kV suburban unit for city-region lines, with three doors a side.",
    cars=8, speed=160, gauge=STANDARD, power=[AC25], L=25.0, W=3.3, H=4.2, doors=3, door_w=1.3, ends=("slope", "slope"), nose=2.5,
    liv=dict(body="paint_white", band="livery_red", front="livery_red"), seats=90, standing=140, available="2014")
hauled(CN, "cn-intercity-loco", "Electric locomotive, China", "A six-axle 25 kV locomotive for long-distance passenger trains.",
       "cn-intercity-coach", "Long-distance coach, China", "A 25.5 m air-conditioned long-distance coach, green with a yellow line.",
       cars=16, speed=160, gauge=STANDARD, power=[AC25], L_loco=21.0, W=3.1, H=4.75, loco_axles=6, kw=7200, loco_mass=138.0,
       loco_liv=dict(body="livery_red", band="paint_white", front="livery_red"), coach_liv=dict(body="livery_dark_green", band="yellow_paint"),
       L_coach=25.5, coach_W=3.1, coach_H=4.4, coach_seats=118, loco_dates=("2001", None), coach_dates=("1997", None))
metro(CN, "cn-metro-car", "Metro car, China", "One 22 m wide-bodied car of a six-car metro train, 1.5 kV DC from overhead wires.",
      cars=6, speed=80, gauge=STANDARD, power=[DC15], third_rail=False, L=22.8, W=3.0, H=3.8, doors=4,
      liv=dict(body="livery_stainless", band="livery_red", front="paint_white"), seats=56, standing=254, empty=38.0, gross=58.0, available="1995")
maglev(CN, "cn-maglev", "Airport maglev, China", "A car of a five-car high-speed maglev, 430 km/h on its own guideway, wrapped round it on its levitation frames.",
       cars=5, speed=430, liv=dict(body="paint_white", band="blue_paint", front="paint_white", lower="paint_grey"), L=25.0, W=3.7, H=4.7,
       floor=MAGLEV_FLOOR, seats=88, available="2004")
tram(CN, "cn-tram", "Low-floor tram, China", "A 34 m five-section low-floor tram, 750 V.",
     sections=[8.0, 4.5, 9.0, 4.5, 8.0], speed=70, gauge=STANDARD, liv=dict(body="paint_white", lower="livery_light_blue", front="livery_light_blue"),
     available="2010")

# --- Japan ------------------------------------------------------------------
JP = "japan"
emu(JP, "jp-commuter-emu", "Commuter electric unit, Japan", "A 20 m stainless-steel commuter car with four doors a side, in ten-car trains on 1067 mm narrow gauge at 1.5 kV DC.",
    cars=10, speed=120, gauge=CAPE, power=[DC15], L=20.0, W=2.95, H=4.0, doors=4, door_w=1.3,
    liv=dict(body="livery_stainless", band="livery_orange", front="livery_charcoal"), seats=54, standing=106, available="1993")
emu(JP, "jp-commuter-emu-painted", "Painted commuter unit, Japan", "A 20 m painted steel commuter car of the older kind, four doors a side, narrow gauge; no longer built.",
    cars=10, speed=100, gauge=CAPE, power=[DC15], L=20.0, W=2.87, H=4.1, doors=4, door_w=1.3,
    liv=dict(body="livery_lime", front="livery_lime"), seats=54, standing=90, available="1963", discontinued="1984")
emu(JP, "jp-limited-express", "Limited express unit, Japan", "A narrow-gauge limited express car for 1.5 kV DC and 20 kV AC, in nine-car trains at 130 km/h.",
    cars=9, speed=130, gauge=CAPE, power=[DC15, "20kV 50Hz"], kind="intercity", L=21.0, W=2.95, H=4.0, ends=("slope", "slope"), nose=3.0, doors=1,
    door_w=1.0, liv=dict(body="paint_white", band="livery_purple", front="livery_purple"), seats=60, standing=0, boarding=3.0, available="2001")
emu(JP, "jp-regional-dmu", "Regional diesel car, Japan", "A single 20 m diesel railcar with a cab at each end, run alone or in pairs on rural narrow-gauge lines.",
    cars=2, speed=100, gauge=CAPE, power=[], diesel=True, L=20.0, W=2.8, H=4.0, doors=2, door_w=1.0,
    liv=dict(body="paint_white", band="livery_green", front="livery_green"), seats=50, standing=70, available="1990")
high_speed(JP, "jp-shinkansen", "Shinkansen trainset, 16 cars", "A sixteen-car standard-gauge high-speed train at 25 kV 60 Hz, 300 km/h, with a very long nose against tunnel boom.",
           cars=16, speed=300, gauge=STANDARD, power=["25kV 60Hz"], W=3.38, H=3.65, nose=10.5, L_end=27.4, L_mid=25.0, seats_end=65, seats_mid=100,
           liv=dict(body="paint_white", band="blue_paint", nose="paint_white"), floor=1.3, available="1964")  # E5 1,300 (#1371)
maglev(JP, "jp-maglev", "Superconducting maglev, Japan", "A car of a sixteen-car superconducting maglev for 500 km/h, with a very long nose, floating in its U-shaped trough guideway; from 2034.",
       cars=16, speed=505, liv=dict(body="paint_white", band="blue_paint", front="paint_white", lower="paint_grey"), L=24.3, W=2.9, H=4.55,
       nose=8.0, seats=68, doors=1, floor=MAGLEV_FLOOR, trough=True, available="2034")
metro(JP, "jp-subway-car", "Subway car, Japan", "One 16 m car of a six-car subway train on standard gauge, 600 V from a third rail.",
      cars=6, speed=80, gauge=STANDARD, power=["600V DC"], L=16.0, W=2.55, H=3.5, doors=3,
      liv=dict(body="livery_stainless", band="livery_orange", front="livery_orange"), seats=30, standing=100, available="2012")
tram(JP, "jp-tram", "Low-floor tram, Japan", "A 30 m five-section low-floor tram on standard gauge, 600 V.",
     sections=[6.5, 4.0, 9.0, 4.0, 6.5], speed=60, gauge=STANDARD, W=2.45, power=("600V DC",),
     liv=dict(body="paint_white", lower="livery_green", front="livery_green"), seats=56, standing=93, available="2005")


# --- Future concepts (issue #420) -------------------------------------------
FU = "future"


# =============================================================================
# Freight stock (#919): each country's freight locomotives and wagons
# =============================================================================
#
# Generic kinds, true to the real ones in gauge, loading gauge, power system and
# date: no maker's product or class names. Lengths are over the buffers (Europe)
# or couplers (North America, China, Japan). Wagons are hauled (no power,
# primary "none") and carry cargo of one kind (cargo_t, cargo_kind); a
# locomotive's acceleration and energy are for its usual freight train, the
# locomotive and `cars - 1` wagons of its middle_car. Both name the "freight"
# transit system, so no passenger line is offered them; the freight services
# (RailFreight, #207) make up their trains from them.
#
# Estimates: the prices, energy, maintenance and usual trains; the dates of
# the wagon kinds (when the kind came into general use); and every figure
# marked "estimate" below. The asset checks hold rail axles to the limit of
# the pack's country (#919): 32.5 t in North America, where cars weigh up to
# about 130 t and six-axle locomotives about 190 t, and 25 t elsewhere
# (European line class E).

MATERIALS.update({
    "livery_brown": (0.33, 0.19, 0.12, 0.2, 0.7),
    "livery_blue_grey": (0.38, 0.46, 0.54, 0.3, 0.5),
})

BUFFERS, COUPLER = "buffers", "coupler"


def truck(m, z, gauge_mm, axles=2, r=0.46, spacing=1.8, frame="paint_black"):
    """A freight bogie (a truck) of `axles` axles, `spacing` metres apart."""
    g = gauge_mm / 1000.0
    span = spacing * (axles - 1)
    m.box(frame, -g / 2 - 0.3, g / 2 + 0.3, 0.3, 0.85, z - span / 2 - r - 0.1, z + span / 2 + r + 0.1)
    for k in range(axles):
        dz = -span / 2 + k * spacing
        for sx in (-1, 1):
            spin_wheel(m, "steel", sx * g / 2, r, z + dz, r, 0.14)


def twin_wagon(m, z_bogie, gauge_mm, r=0.46, spacing=1.8):
    """The two bodies of an articulated wagon on three bogies (#1341), front first: one bogie under each outer end, at
    z_bogie and -z_bogie, and the middle one under the joint, in the bellows-1 node, where it turns half-way between the
    bodies as a real one does. The bodies' ends stay square: on a wagon's curves a gap of 0.3 m is enough."""
    front, rear = split(m, [0.0], [[z_bogie, 0.0], [0.0, -z_bogie]], cut=0)
    truck(front, z_bogie, gauge_mm, 2, r, spacing)
    truck(rear, -z_bogie, gauge_mm, 2, r, spacing)
    truck(m.child("bellows-1", (0, 0, 0)).child("bogie", (0, 0, 0)), 0.0, gauge_mm, 2, r, spacing)
    return front, rear


def ends_gear(m, L, coupling, ends=(-1, 1)):
    """Side buffers (UIC and British stock) or a centre coupler (North America, China, Japan) at both ends, or at the
    one a body section has (-1 the back, 1 the front)."""
    for zs in ends:
        a, b = sorted((zs * (L / 2 - 0.62), zs * L / 2))
        if coupling == BUFFERS:
            for sx in (-1, 1):
                m.tube("paint_black", (sx * 0.875, 1.06, a), (sx * 0.875, 1.06, b), 0.18, 0.18, seg=8)
        else:
            m.box("paint_black", -0.2, 0.2, 0.74, 1.02, a, b)


def underframe(m, L, W, deck, gauge, coupling, inset=2.7, trucks=2, axles=2, r=0.46, spacing=1.8, sill=None, depth=0.35):
    """A wagon's frame from headstock to headstock, its bogies and its buffers or couplers.
    `sill` narrows the frame to a centre sill (hoppers), with bolsters over the bogies."""
    hl = L / 2
    w = sill if sill else W - 0.1
    m.box("paint_black", -w / 2, w / 2, deck - depth, deck, -hl + 0.62, hl - 0.62)
    span = hl - inset
    zs = [-span + i * 2 * span / (trucks - 1) for i in range(trucks)]
    for z in zs:
        truck(m, z, gauge, axles, r, spacing)
        if sill:
            m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, deck - depth, deck, z - 0.4, z + 0.4)
    for zs_ in (-1, 1):  # headstocks
        a, b = sorted((zs_ * (hl - 0.62), zs_ * (hl - 0.95)))
        m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, deck - depth, deck, a, b)
    ends_gear(m, L, coupling)


# Load stages on every freight wagon that shows its load (#944, after the log wagons' #939): the parts of a
# load are nodes named load-NN, drawn only while the wagon is at least NN % loaded. One slot or layer each:
# a container per slot on a flat, a heap in layers on a hopper or an open wagon, a car per place on a car
# carrier. Tanks, covered wagons and covered hoppers carry what cannot be seen, and show none.
MATERIALS.update({
    "load_coal": (0.06, 0.06, 0.07, 0.1, 0.9),      # coal, ore: a dark heap
    "load_stone": (0.52, 0.50, 0.46, 0.0, 1.0),     # crushed stone, scrap and aggregates: a grey heap
})


def layer_shares(n):
    """The shares at which each of `n` layers of a heap shows: layer k from (k + 1) / n of a full load."""
    return [max(1, min(100, round(100 * (i + 1) / n))) for i in range(n)]


HEAP_LAYERS = 4


def heap(m, mat, x0, x1, z0, z1, y0, rise, crown=0.5, layers=HEAP_LAYERS):
    """A heap in `layers` nodes, each a slab narrower than the one below, so the pile peaks as it grows."""
    shares = layer_shares(layers)
    dy = rise / layers
    wx, wz = x1 - x0, z1 - z0
    for k in range(layers):
        node = m.child(f"load-{shares[k]}", (0.0, 0.0, 0.0))
        f0 = 1.0 - (1.0 - crown) * k / layers
        f1 = 1.0 - (1.0 - crown) * (k + 1) / layers
        cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
        node.taper(mat, wx * f0, wx * f1, y0 + k * dy, y0 + (k + 1) * dy, cz - wz * f0 / 2, cz + wz * f0 / 2,
                   cz - wz * f1 / 2, cz + wz * f1 / 2, cx=cx)


def tipping_body(m, mat, W, z0, z1, y0, y1, load="load_stone", lean=0.1):
    """A tipper lorry's open body (#944), its headboard at z1: a floor and four walls, the tailboard leaning by `lean`, and a
    heap inside in layers, each a load node. `W` over all; the heap's crown stays below the walls' top."""
    t, hw = 0.07, W / 2 - 0.02                    # the walls stand inside the ribs
    m.box(mat, -hw, hw, y0, y0 + 0.12, z0 + lean, z1)
    for sx in (-1, 1):
        a, b = sorted((sx * hw, sx * (hw - t)))
        m.box(mat, a, b, y0 + 0.12, y1, z0 + lean, z1)
        for k in range(1, 5):                     # ribs down the sides, let into the wall
            z = z0 + lean + (z1 - z0 - lean) * k / 5
            m.box(mat, *sorted((sx * (hw + 0.02), sx * (hw - t))), y0 + 0.02, y1 - 0.05, z - 0.05, z + 0.05)
    m.box(mat, -hw + t, hw - t, y0 + 0.12, y1, z1 - t, z1)
    m.taper(mat, 2 * hw, 2 * hw, y0 + 0.12, y1, z0 + lean, z0 + lean + t, z0, z0 + t)
    heap(m, load, -hw + t, hw - t, z0 + lean + t, z1 - t, y0 + 0.12, y1 - y0 - 0.2, crown=0.7)


def goods_on_deck(m, slots):
    """What an open lorry carries, a slot at a time (#944): each slot (a list of boxes, (material, x0, x1, y0, y1, z0, z1)) is a load
    node that shows from the middle of its own part of a full load, the first slot first."""
    for boxes, share in zip(slots, slot_shares(len(slots))):
        node = m.child(f"load-{share}", (0.0, 0.0, 0.0))
        for mat, *b in boxes:
            node.box(mat, *b)


# A container lorry's box rides with whatever is in it: on the lorry as soon as it carries anything at all (#944).
CONTAINER_LOAD = "load-1"

CAR_PAINTS = ["paint_white", "red_paint", "blue_paint", "paint_grey", "paint_black", "paint_silver", "livery_green", "livery_maroon"]


def load_car(c, paint, z, facing=1, y=0.0, L=4.3, W=1.75, H=1.3):
    """A car on a carrier's deck, as a part of its node `c`: a body and a cabin, front towards +Z (or -Z), its middle at z, its floor at y."""
    hl = L / 2
    c.box(paint, -W / 2, W / 2, y + 0.25, y + H * 0.62, z - hl, z + hl)
    c.box("glass", -W / 2 + 0.08, W / 2 - 0.08, y + H * 0.62, y + H, z - hl * 0.55 - 0.15 * facing, z + hl * 0.35 - 0.15 * facing)
    for zz in (z - hl + 0.8, z + hl - 0.8):
        for sx in (-1, 1):
            x = sx * (W / 2 - 0.05)
            c.box("tyre", x - 0.1, x + 0.1, y, y + 0.5, zz - 0.3, zz + 0.3)


def flat_wagon(L, W, deck, gauge, coupling, boxes, r=0.46, inset=2.7, spacing=1.8):
    """A container flat: the frame and its boxes, (length, height, colour) laid front to back, each a load node
    (#944) that shows from its share of a full load. 2.44 m wide, except the 2.45 m Japanese 12 ft boxes."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing)
        total = sum(b[0] for b in boxes) + 0.1 * (len(boxes) - 1)
        z = total / 2
        shares = slot_shares(len(boxes))
        for (length, h, mat), share in zip(boxes, shares):
            node = m.child(f"load-{share}", (0.0, 0.0, 0.0))
            bw = 2.45 if length < 4 else 2.44
            node.box(mat, -bw / 2, bw / 2, deck, deck + h, z - length, z)
            for zz in (z - length + 0.05, z - 0.05):  # corner posts
                for sx in (-1, 1):
                    node.box("paint_black", sx * bw / 2 - 0.06, sx * bw / 2 + 0.06, deck, deck + h, zz - 0.05, zz + 0.05)
            z -= length + 0.1
    return build


def well_wagon(L, W, gauge, bottom, top, r=0.46, spacing=1.73):
    """A double-stack well car: platforms over the trucks, deep side sills and a container on another in the well."""
    def build(m):
        hl = L / 2
        well = 6.35
        for zs in (-1, 1):
            a, b = sorted((zs * well, zs * (hl - 0.5)))
            m.box("livery_brown", -W / 2 + 0.05, W / 2 - 0.05, 0.85, 1.4, a, b)
            truck(m, zs * (hl - 2.1), gauge, 2, r, spacing)
        for sx in (-1, 1):
            m.box("livery_brown", min(sx * W / 2, sx * (W / 2 - 0.16)), max(sx * W / 2, sx * (W / 2 - 0.16)), 0.3, 1.65, -well, well)
        m.box("paint_black", -W / 2 + 0.16, W / 2 - 0.16, 0.3, 0.42, -well, well)
        y = 0.42
        for (length, h, mat), share in zip((bottom, top), slot_shares(2)):  # the lower box loads first (#944)
            m.child(f"load-{share}", (0.0, 0.0, 0.0)).box(mat, -1.22, 1.22, y, y + h, -length / 2, length / 2)
            y += h
        ends_gear(m, L, COUPLER)
    return build


def covered_wagon(L, W, deck, H, gauge, coupling, liv, panels=4, door=None, inset=2.7, r=0.46, spacing=1.8):
    """A covered wagon: a sliding-wall wagon's `panels` walls, or (door = its width) a boxcar's sliding door each side."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing)
        bw = W - (0.1 if door else 0.04)
        z0, z1 = -L / 2 + 0.95, L / 2 - 0.95
        m.box(liv["body"], -bw / 2, bw / 2, deck, H - 0.3, z0, z1)
        m.taper(liv.get("roof", "paint_grey"), bw, bw - 0.6, H - 0.3, H, z0, z1, z0 + 0.1, z1 - 0.1)
        if door:
            sliding_leaf(m, liv.get("door", liv["body"]), W, deck + 0.05, H - 0.45, -door / 2, door / 2, "door+z")  # slides open at the yard (#944)
            for k in range(1, 9):  # the side posts of a steel boxcar
                z = z0 + (z1 - z0) * k / 9
                if abs(z) > door / 2 + 0.2:
                    side_boxes(m, "paint_black", bw + 0.04, deck + 0.1, H - 0.4, z - 0.04, z + 0.04, proud=0.012)
        else:
            for k in range(1, panels):
                z = z0 + (z1 - z0) * k / panels
                side_boxes(m, "paint_black", W, deck + 0.1, H - 0.35, z - 0.04, z + 0.04, proud=0.012)
            # The walls slide: the middle panel, or the two middle ones apart, open while the wagon loads at the yard (#944).
            step = (z1 - z0) / panels
            slides = [(panels // 2 - 1, "door-z"), (panels // 2, "door+z")] if panels % 2 == 0 else [(panels // 2, "door+z")]
            for k, name in slides:
                sliding_leaf(m, liv.get("door", liv["body"]), W, deck + 0.1, H - 0.4, z0 + step * k + 0.06, z0 + step * (k + 1) - 0.06, name, proud=0.03)
        if liv.get("band"):
            side_boxes(m, liv["band"], W, deck, deck + 0.22, z0 + 0.05, z1 - 0.05, proud=0.015)
    return build


def livestock_wagon(L, W, deck, H, gauge, coupling, liv, decks=1, pens=4, animal=None, door=1.5, roof=True, end=0.95,
                    axles=2, inset=2.7, r=0.46, spacing=1.8):
    """A livestock wagon (#1365): a slatted body of `decks` decks with a sliding door in the middle of each side, its
    animals drawn pen by pen (europe_vehicles.slatted_body). `animal` "cattle", "sheep" or "pigs" (by default what the
    decks are high enough for); `roof` False an open top; axles=1 a four-wheeled wagon, its axles `inset` from its ends.
    `end` is how far the body stops short of the buffers or couplers."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, axles=axles, r=r, spacing=spacing)
        slatted_body(m, W, -L / 2 + end, L / 2 - end, deck + 0.08, H, liv, decks, pens, animal, door=(0.0, door), roof=roof)
    return build


def tank_wagon(L, W, deck, R, gauge, coupling, liv, inset=2.6, r=0.46, spacing=1.8):
    """A bogie tank wagon: the barrel on cradles, dished ends, a dome and a walkway."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing)
        cy = deck + R + 0.05
        z0, z1 = -L / 2 + 1.0, L / 2 - 1.0
        m.tube(liv["body"], (0, cy, z0), (0, cy, z1), R, R, seg=12)
        for z, s in ((z0, -1), (z1, 1)):
            m.tube(liv["body"], (0, cy, z), (0, cy, z + s * 0.32), R, R * 0.7, seg=12)
        for z in (z0 + 1.6, z1 - 1.6):
            m.box("paint_black", -R * 0.75, R * 0.75, deck, cy - R * 0.55, z - 0.2, z + 0.2)
        m.frustum(liv.get("dome", "paint_grey"), 0, 0, 0.42, 0.39, cy + R - 0.15, cy + R + 0.22, seg=8)
        m.frustum("paint_black", 0, 0, 0.3, 0.3, cy + R + 0.22, cy + R + 0.23, seg=8)  # the manway
        lid = m.child("hinge-x-100", (0.0, cy + R + 0.22, -0.4))  # the dome's lid lifts while the wagon loads (#944)
        lid.frustum(liv.get("dome", "paint_grey"), 0, 0.4, 0.39, 0.39, 0.0, 0.06, seg=8)
        m.box("paint_grey", -0.45, 0.45, cy + R - 0.05, cy + R + 0.03, z0 + 0.6, -0.5)  # walkway to the dome
        if liv.get("band"):
            m.tube(liv["band"], (0, cy, -0.6), (0, cy, 0.6), R + 0.01, R + 0.01, seg=12)
    return build


def hopper_wagon(L, W, deck, H, gauge, coupling, liv, covered=False, chutes=2, inset=2.4, r=0.46, spacing=1.8):
    """A hopper wagon: sloping ends, chutes below between the bogies, open (coal, ore, stone) or covered with roof hatches (grain, cement)."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing, sill=0.7)
        z0, z1 = -L / 2 + 0.95, L / 2 - 0.95
        top = H if covered else H - 0.35  # an open hopper's funnel stops under its rim, so its heap fits inside it (#944)
        m.taper(liv["body"], W - 0.04, W - 0.04, deck, top, z0 + 1.3, z1 - 1.3, z0, z1)
        zone = L / 2 - inset - r - spacing / 2 - 0.2
        half = zone / chutes
        for k in range(chutes):
            zc = -zone + half * (2 * k + 1)
            m.taper(liv["body"], 0.8, W - 0.6, 0.45, deck, zc - half * 0.35, zc + half * 0.35, zc - half * 0.95, zc + half * 0.95)
        if covered:
            m.taper(liv.get("roof", liv["body"]), W - 0.04, W - 0.8, H, H + 0.3, z0, z1, z0 + 0.2, z1 - 0.2)
            for k in range(4):
                zh = z0 + (z1 - z0) * (k + 0.5) / 4
                m.box("paint_black", -0.3, 0.3, H + 0.3, H + 0.305, zh - 0.45, zh + 0.45)
                hatch = m.child("hinge-x-100", (0.0, H + 0.3, zh - 0.5))  # the roof hatches lift while the wagon loads (#944)
                hatch.box("paint_grey", -0.35, 0.35, 0.0, 0.1, 0.0, 1.0)
        else:
            hx = (W - 0.3) / 2
            m.box(liv.get("load", "paint_black"), -hx, hx, top, top + 0.01, z0 + 0.15, z1 - 0.15)  # the empty hopper's floor
            heap(m, liv.get("heap", "load_coal"), -hx, hx, z0 + 0.15, z1 - 0.15, top, H + 0.06 - top)  # the heaped coal or stone (#944)
            side_boxes(m, liv.get("rim", liv["body"]), W, top, H + 0.06, z0, z1, proud=0.03)
            for zz in (z0, z1 - 0.1):  # the end walls above the funnel
                m.box(liv["body"], -(W - 0.04) / 2, (W - 0.04) / 2, top, H + 0.06, zz, zz + 0.1)
        for k in range(1, 6):  # side stiffeners
            z = z0 + (z1 - z0) * k / 6
            side_boxes(m, liv.get("rim", "paint_black"), W, deck + 0.4, H - 0.1, z - 0.05, z + 0.05, proud=0.012)
    return build


def open_wagon(L, W, deck, H, gauge, coupling, liv, stakes=7, inset=2.7, r=0.46, spacing=1.8):
    """An open wagon (gondola): floor, sides and ends, with the stakes outside."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing)
        z0, z1 = -L / 2 + 0.95, L / 2 - 0.95
        t = 0.08
        hw = W / 2 - 0.05
        m.box(liv.get("floor", "timber_dark"), -hw, hw, deck, deck + 0.1, z0, z1)
        for sx in (-1, 1):
            m.box(liv["body"], min(sx * hw, sx * (hw - t)), max(sx * hw, sx * (hw - t)), deck, H, z0, z1)
        for z in (z0, z1 - t):
            m.box(liv["body"], -hw, hw, deck, H, z, z + t)
        for k in range(1, stakes + 1):
            z = z0 + (z1 - z0) * k / (stakes + 1)
            side_boxes(m, liv.get("stakes", "paint_black"), W, deck, H, z - 0.07, z + 0.07, proud=0.025)
        # What it carries (#944): filled in layers from the floor to the top of the sides, scrap, stone or coal.
        heap(m, liv.get("heap", "load_stone"), -hw + t, hw - t, z0 + t, z1 - t, deck + 0.1, H - deck - 0.1, crown=0.8)
    return build


# The layers of a stanchion wagon's load of logs (#939): one node each, named for the share of
# a full load at which it shows (load-25 ... load-100), so the game draws an empty, a half and a
# full wagon, and the logs layer by layer while it is loaded (docs/ASSETS.md, Moving parts).
LOG_LAYERS = 4


def stanchion_wagon(L, W, deck, post, load_len, gauge, coupling, liv, pairs=8, stacks=4, inset=2.7, r=0.46, spacing=1.8):
    """A flat wagon with stanchions (side posts) for logs (#939): a deck with a cross bolster at each of
    its `pairs` pairs of stanchions, `post` metres tall above the bolsters, along `load_len` metres of
    loading length, and its load: logs laid along it in `stacks` stacks, LOG_LAYERS layers high, each
    layer a node of its own (load-25, load-50, load-75, load-100)."""
    def build(m):
        underframe(m, L, W, deck, gauge, coupling, inset=inset, r=r, spacing=spacing)
        hw = W / 2 - 0.05
        clear = W - 0.28  # between the stanchions
        z0 = -load_len / 2
        m.box(liv.get("floor", "paint_black"), -hw, hw, deck, deck + 0.06, z0, -z0)
        bolster = deck + 0.18
        for k in range(pairs):
            z = z0 + 0.15 + (load_len - 0.3) * k / (pairs - 1)
            m.box(liv.get("bolster", "paint_black"), -hw, hw, deck + 0.06, bolster, z - 0.1, z + 0.1)
            for sx in (-1, 1):
                a, b = sorted((sx * clear / 2, sx * (clear / 2 + 0.14)))
                m.box(liv["body"], a, b, deck - 0.1, bolster + post, z - 0.08, z + 0.08)
        # The logs: round, nested layer on layer, to about 85 % of the stanchions, in bark; behind their
        # ends a pale board of cut ends, so a stack reads as logs at a few triangles a log.
        # As many logs across as fill the space between the stanchions, no thicker than lets the layers stay below their tops.
        across = int(clear // min(0.5, 0.85 * post / (1 + 0.866 * (LOG_LAYERS - 1)))) + 1
        d = clear / across
        pitch = (load_len - 0.3) / stacks
        length = pitch - 0.25
        for layer in range(LOG_LAYERS):
            node = m.child(f"load-{round(100 * (layer + 1) / LOG_LAYERS)}", (0.0, bolster, 0.0))
            count = across if layer % 2 == 0 else across - 1
            y = d / 2 + layer * 0.866 * d
            for s in range(stacks):
                zc = z0 + 0.15 + (s + 0.5) * pitch
                for e in (-1, 1):
                    a, b = sorted((zc + e * (length / 2 - 0.06), zc + e * (length / 2 - 0.04)))
                    node.box("timber", -count * d / 2 + 0.05, count * d / 2 - 0.05, y - d * 0.42, y + d * 0.42, a, b)
                for i in range(count):
                    x = (i - (count - 1) / 2) * d
                    rr = d / 2 * (0.88 + 0.04 * ((i * 3 + layer * 5 + s * 7) % 4))
                    node.tube(liv.get("logs", "bark"), (x, y, zc - length / 2), (x, y, zc + length / 2), rr, rr, seg=6)
    return build


def car_carrier(L, W, deck, H, gauge, coupling, liv, units=1, levels=2, r=0.46, spacing=1.8):
    """An open-sided car carrier of `levels` decks: a rail and posts along each side with the cars showing between them,
    each car a load node (#944), the lower deck filling first, the front of each unit first; `units` 2 is an articulated pair on three
    bogies, a body section each (#1341), with a gangway between them that the cars are driven through."""
    def build(m):
        hl = L / 2
        bw = W - 0.04
        seg = (L - 1.24 - 0.3 * (units - 1)) / units
        z = hl - 0.62
        bodies = []
        for _ in range(units):
            bodies.append((z - seg, z))
            z -= seg + 0.3
        sections = [m] if units == 1 else twin_wagon(m, hl - 2.2, gauge, r, spacing)
        tier = (H - 0.5 - deck) / levels
        slots = []  # (section, deck level, z of its middle) of every place for a car, in the order they fill
        for k in range(levels):
            for s, (a, b) in zip(sections, bodies):
                n = max(1, int((b - a - 0.9) // 4.6))
                pitch = (b - a - 0.9) / n
                for j in range(n):
                    slots.append((s, k, b - 0.45 - (j + 0.5) * pitch))
        shares = slot_shares(len(slots))
        for s, (a, b) in zip(sections, bodies):
            s.box("paint_black", -bw / 2 + 0.1, bw / 2 - 0.1, deck - 0.3, deck, a, b)
            s.taper(liv.get("roof", liv["body"]), bw, bw - 0.6, H - 0.3, H, a + 0.05, b - 0.05, a + 0.15, b - 0.15)
            for sz in (a + 0.05, b - 0.08):  # the end walls
                s.box(liv["body"], -bw / 2, bw / 2, deck, H - 0.3, sz, sz + 0.03)
            for k in range(levels):
                y0 = deck + k * tier  # this deck's floor
                s.box("paint_grey", -bw / 2 + 0.05, bw / 2 - 0.05, y0, y0 + 0.1, a + 0.08, b - 0.08)
                top = y0 + tier if k < levels - 1 else H - 0.3
                side_boxes(s, liv["body"], W, y0, y0 + 0.4, a + 0.05, b - 0.05, proud=0.012)  # the rail below the openings
                side_boxes(s, liv["body"], W, top - 0.25, top, a + 0.05, b - 0.05, proud=0.012)  # and above them
                for j in range(int((b - a) / 1.6) + 1):  # posts between the openings
                    zz = a + 0.05 + j * 1.6
                    if zz < b - 0.1:
                        side_boxes(s, liv["body"], W + 0.02, y0, top, zz - 0.05, zz + 0.05, proud=0.015)
        carh = min(1.3, tier - 0.3)
        for (s, k, zc), share, i in zip(slots, shares, range(len(slots))):
            node = s.child(f"load-{share}", (0.0, 0.0, 0.0))
            load_car(node, CAR_PAINTS[i % len(CAR_PAINTS)], zc, facing=1, y=deck + k * tier + 0.1, H=carh)
        if units == 1:
            for zs in (-1, 1):
                truck(m, zs * (hl - 2.8), gauge, 2, r, spacing)
            ends_gear(m, L, coupling)
        else:
            gangway = next(c for name, _, c in m.children if name == "bellows-1")
            gangway.box("rubber", -bw / 2 + 0.2, bw / 2 - 0.2, deck + 0.1, H - 0.4, -0.16, 0.16)
            for s, end in zip(sections, (1, -1)):
                ends_gear(s, L, coupling, (end,))
    return build


def box_loco(L, W, H, liv, gauge, coupling, trucks=(2, 2), electric=True, nose=0.0, twin=False, r=0.55, shoes=False):
    """A main-line freight locomotive with a cab at each end (a box or a raked nose), its bogies of two or
    three axles; `twin` two permanently coupled halves, each with one cab (an eight-axle heavy-haul locomotive),
    each a body section on its half of the bogies, with a drawbar and a gangway hung between them (#1736);
    `shoes` third-rail shoes on its outer bogies, for a locomotive that also runs on a third rail (#967)."""
    def build(m):
        hl = L / 2
        floor = 1.3
        gear = 0.62
        spacing = 2.6 if max(trucks) == 2 else 1.9
        edge = r + spacing * (max(trucks) - 1) / 2 + (1.2 if twin else 1.7)
        span = hl - edge
        n = len(trucks)
        bogies = [span - i * 2 * span / (n - 1) for i in range(n)]  # the middle of each, front first
        if twin:
            # Each half runs on bogies of its own, so on a curve's start their ends stand apart sideways: a drawbar
            # pivoted under both ends takes that up, and turns the gangway with it. The gap of 0.6 m is enough for square ends.
            front, link, rear = split(m, [0.9, -0.9], [bogies[:n // 2], [], bogies[n // 2:]], cut=0)
            units = [(front, 0.3, hl - gear, 1), (rear, -hl + gear, -0.3, -1)]
            link.box("paint_black", -0.12, 0.12, 0.92, 1.1, -0.9, 0.9)
            link.box("paint_black", -0.55, 0.55, floor + 0.15, floor + 2.05, -0.45, 0.45)  # its ends inside the bodies
            for z in (-0.2, 0.0, 0.2):
                link.box("rubber", -0.6, 0.6, floor + 0.1, floor + 2.1, z - 0.05, z + 0.05)  # the gangway's folds
        else:
            units = [(m, -hl + gear, hl - gear, 0)]
        pans = []
        for s, z0, z1, end in units:
            a = z0 + (nose if end <= 0 else 0)
            b = z1 - (nose if end >= 0 else 0)
            body(s, a, b, W, floor, H, liv)
            s.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.85, floor, z0, z0 + 0.6)
            s.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.85, floor, z1 - 0.6, z1)
            for zs, sgn in ([(b, 1)] if end == 1 else [(a, -1)] if end == -1 else [(b, 1), (a, -1)]):
                if nose:
                    cab_slope(s, zs, sgn, nose, W, floor, H, liv)
                else:
                    cab_flat(s, zs, sgn, W, floor, H, liv)
            if b - a > 8:
                side_boxes(s, "paint_grey", W, floor + 1.2, floor + 2.0, a + 3.0, b - 3.0)  # louvres
            if electric:
                pans += [a + 4.0, b - 4.0] if not end else [a + 4.0] if end == 1 else [b - 4.0]
            else:
                mid = (a + b) / 2
                for dz in (-2.5, 0.0, 2.5):
                    s.cbox("paint_grey", 0, mid + dz, 1.0, 1.0, H, H + 0.12)  # radiator fans
                s.box("paint_black", -0.25, 0.25, H, H + 0.3, mid + 3.6, mid + 4.2)  # exhaust
        if pans and twin:  # one on each half, turning with it, still named for its end
            for (s, *_), z, name in zip(units, pans, ("pantograph+z", "pantograph-z")):
                pantograph(s, z, H, H + 0.7, name)
        elif pans:
            pantographs(m, pans, H, H + 0.7)
        for i, axles in enumerate(trucks):
            s = units[0 if i < n // 2 or not twin else 1][0]
            truck(s, bogies[i], gauge, axles, r, spacing)
            if shoes and i in (0, n - 1):
                shoe(s, bogies[i], W, gauge)
        half = r + spacing * (max(trucks) - 1) / 2 + 0.4  # a bogie's half length, and room beside it
        if not electric and twin:  # a fuel tank between each two bogies of a half
            for (s, *_), zs in zip(units, (bogies[:n // 2], bogies[n // 2:])):
                for ahead, behind in zip(zs, zs[1:]):
                    if ahead - behind - 2 * half > 0.8:
                        s.box("paint_black", -W / 2 + 0.4, W / 2 - 0.4, 0.5, 0.85, behind + half, ahead - half)
        elif not electric:  # fuel tank between the bogies
            inner = span - 2 * span / (n - 1) if n > 2 else span
            gap = inner - r - spacing * (max(trucks) - 1) / 2 - 0.4
            if gap > 1.0:
                m.box("paint_black", -W / 2 + 0.4, W / 2 - 0.4, 0.5, 0.85, -gap, gap)
        for s, _, _, end in units:
            ends_gear(s, L, coupling, (end,) if end else (-1, 1))
    return build


def hood_loco(L, W, H, liv, gauge, axles=3, r=0.53):
    """A North American road diesel: a full-width cab behind a short nose, the long hood behind it with walkways
    along both sides, on two trucks; coupled at the ends."""
    def build(m):
        hl = L / 2
        deck = 1.6
        m.box(liv.get("frame", "paint_black"), -W / 2, W / 2, deck - 0.35, deck, -hl + 0.6, hl - 0.6)
        cab0, cab1 = hl - 4.9, hl - 2.1
        m.box(liv["body"], -0.95, 0.95, deck, deck + 1.4, cab1, hl - 0.7)  # short nose
        m.taper(liv["body"], 1.9, 1.5, deck + 1.4, deck + 1.6, cab1, hl - 0.7, cab1, hl - 0.9)
        m.box(liv["body"], -W / 2 + 0.06, W / 2 - 0.06, deck, H - 0.15, cab0, cab1)  # cab
        m.taper(liv.get("roof", liv["body"]), W - 0.12, W - 0.5, H - 0.15, H, cab0, cab1, cab0 + 0.1, cab1 - 0.1)
        m.box("glass", -W / 2 + 0.3, W / 2 - 0.3, H - 1.2, H - 0.5, cab1 - 0.02, cab1 + 0.03)
        side_boxes(m, "glass", W - 0.08, H - 1.15, H - 0.5, cab0 + 0.4, cab1 - 0.5, proud=0.015)
        m.box(liv["body"], -1.3, 1.3, deck, H - 0.55, -hl + 1.0, cab0)  # long hood
        if liv.get("band"):
            side_boxes(m, liv["band"], 2.64, deck + 0.15, deck + 0.55, -hl + 1.05, cab0 - 0.05, proud=0.015)
            side_boxes(m, liv["band"], W - 0.08, deck + 0.15, deck + 0.55, cab0 + 0.05, cab1 - 0.05, proud=0.015)
        for z in (-hl + 2.0, -hl + 3.6, -hl + 5.2):
            m.cbox("paint_grey", 0, z, 1.1, 1.1, H - 0.55, H - 0.4)  # radiator fans
        m.box("paint_black", -0.3, 0.3, H - 0.55, H - 0.3, cab0 - 3.2, cab0 - 2.5)  # exhaust
        for sx in (-1, 1):  # handrails along the walkways
            m.box("yellow_paint", sx * (W / 2 - 0.05) - 0.03, sx * (W / 2 - 0.05) + 0.03, deck + 0.95, deck + 1.0, -hl + 0.7, cab0)
        spacing = 1.98
        for zs in (-1, 1):
            truck(m, zs * (hl - 3.9), gauge, axles, r, spacing)
        m.box("paint_black", -W / 2 + 0.4, W / 2 - 0.4, 0.55, deck - 0.35, -hl + 7.2, hl - 7.2)  # fuel tank
        ends_gear(m, L, COUPLER)
    return build


def shunter(L, W, H, liv, gauge, coupling, cab="end", rigid=0, trucks=(2, 2), r=0.5):
    """A shunting locomotive: a cab at one end (or in the middle) and lower hoods, on rigid axles or bogies."""
    def build(m):
        hl = L / 2
        deck = 1.25
        hood_h = H - 0.75
        m.box(liv.get("frame", "paint_black"), -W / 2 + 0.05, W / 2 - 0.05, deck - 0.35, deck, -hl + 0.62, hl - 0.62)
        if cab == "end":
            c0, c1 = -hl + 0.8, -hl + 3.5
            hoods = [(c1, hl - 0.8)]
        else:
            c0, c1 = -1.4, 1.4
            hoods = [(c1, hl - 0.8), (-hl + 0.8, c0)]
        m.box(liv["body"], -W / 2 + 0.1, W / 2 - 0.1, deck, H - 0.12, c0, c1)
        m.taper(liv.get("roof", liv["body"]), W - 0.2, W - 0.5, H - 0.12, H, c0, c1, c0 + 0.1, c1 - 0.1)
        for zs in (c0, c1):
            m.box("glass", -W / 2 + 0.35, W / 2 - 0.35, hood_h + 0.1, H - 0.4, zs - 0.03, zs + 0.03)
        side_boxes(m, "glass", W - 0.16, H - 1.2, H - 0.4, c0 + 0.4, c1 - 0.4, proud=0.015)
        for h0, h1 in hoods:
            m.box(liv["body"], -W / 2 + 0.45, W / 2 - 0.45, deck, hood_h, h0, h1)
            m.box(liv.get("front", liv["body"]), -W / 2 + 0.05, W / 2 - 0.05, 0.8, deck, *(sorted((h1, h1 - 0.25)) if h1 > 0 else sorted((h0, h0 + 0.25))))
        m.box("paint_black", -0.2, 0.2, hood_h, hood_h + 0.35, hoods[0][0] + 1.0, hoods[0][0] + 1.4)  # exhaust
        if liv.get("band"):
            side_boxes(m, liv["band"], W, deck - 0.3, deck - 0.05, -hl + 0.7, hl - 0.7, proud=0.015)  # along the frame
        if rigid:
            g = gauge / 1000.0
            pitch = 1.75
            for k in range(rigid):
                z = (k - (rigid - 1) / 2) * pitch
                for sx in (-1, 1):
                    spin_wheel(m, "steel", sx * g / 2, r, z, r, 0.14)
            for sx in (-1, 1):  # outside frames
                m.box(liv.get("frame", "paint_black"), min(sx * (g / 2 + 0.2), sx * (g / 2 + 0.3)), max(sx * (g / 2 + 0.2), sx * (g / 2 + 0.3)),
                      0.35, deck - 0.3, -pitch * rigid / 2 - 0.4, pitch * rigid / 2 + 0.4)
        else:
            pitch = 1.9 if max(trucks) == 3 else 2.2
            span = hl - (r + pitch * (max(trucks) - 1) / 2 + 1.0)
            for i, axles in enumerate(trucks):
                truck(m, span - i * 2 * span / (len(trucks) - 1), gauge, axles, r, 1.9 if axles == 3 else 2.2)
        ends_gear(m, L, coupling)
    return build


def freight_loco(country, vid, name, description, build, *, speed, gauge, power, kw, mass, axles, available, electric=True,
                 per_km, train=None, discontinued=None, acc=0.3, price=4_000_000, **f):
    """A freight locomotive; `train` (wagons, wagon id) its usual train, the figures of acceleration and energy are for."""
    fig = dict(seats=0, standing=0, crew=1, doors=0, max_units=3, gauge=gauge, power=tuple(power) if electric else (), system="freight",
               acc=acc, brake=0.5, emergency=0.9, power_kw=kw, empty=mass, gross=mass, axles=axles, turn=80.0, grade=2.5,
               price=price, life_y=35, life_km=8_000_000, maint_km=0.2 if "shunter" in vid else 1.0 if electric else 1.5,
               maint_y=60_000 if "shunter" in vid else 40_000 if electric else 50_000, mdbf=100_000, age_share=0.4,
               available=available, discontinued=discontinued)
    if train:
        fig.update(cars=train[0] + 1, end_cars=1, middle=train[1])
    if electric:
        fig.update(primary="overhead_wire", per_km=per_km, noise=88)
    else:
        fig.update(primary="diesel", per_km=per_km, range_km=1500, noise=94, **diesel_emissions(per_km))
    fig.update(f)
    if fig["gross"] / axles > axle_limit(country):
        sys.exit(f"{vid}: over {axle_limit(country)} t an axle")
    add(country, vid, name, description, "locomotive", speed, build, **fig)


def wagon(country, vid, name, description, build, *, speed, gauge, tare, payload, kind, m3, loading, available, units=35,
          axles=4, price=130_000, discontinued=None, **f):
    """A freight wagon: hauled, `payload` tonnes of one kind of cargo."""
    fig = dict(seats=0, standing=0, wheelchair=0, crew=0, doors=0, max_units=units, gauge=gauge, system="freight",
               acc=0.0, brake=0.4, emergency=0.6, power_kw=0, empty=tare, gross=round(tare + payload, 1), axles=axles, turn=75.0, grade=0.0,
               cargo_t=payload, cargo_m3=m3, cargo_kind=kind, loading=loading,
               price=price, life_y=40, life_km=4_000_000, residual=3, maint_km=0.06, maint_y=3_000, growth=2, mdbf=300_000, age_share=0.5,
               available=available, discontinued=discontinued)
    fig.update(f)
    if fig["gross"] / axles > axle_limit(country):
        sys.exit(f"{vid}: over {axle_limit(country)} t an axle")
    add(country, vid, name, description, "wagon", speed, build, **fig)


# Container colours, as a yard mixes them.
BOXES = ["blue_paint", "paint_orange", "livery_maroon", "paint_white", "livery_green", "paint_teal", "paint_grey", "red_paint"]


def uic_wagons(country, prefix, gauge, gauge_name, kinds, livs, years=None):
    """The common UIC wagon kinds on standard or Iberian gauge, with buffers: a 60 ft container flat, a sliding-wall
    covered wagon, a tank wagon, an open or covered hopper, an open wagon and an enclosed articulated car carrier.
    Figures of the usual European kinds at 22.5 t an axle; dates when the kind came into general use (estimates)."""
    years = years or {}
    g = gauge
    on = f" on {gauge_name}" if gauge_name else ""
    if "container" in kinds:
        c = livs.get("boxes", (0, 1))
        wagon(country, f"{prefix}-container-flat", f"Container flat wagon, 60 ft{', ' + COUNTRIES[country][0]}",
              f"A four-axle 60 ft flat wagon{on}, carrying a 40 ft and a 20 ft container, 120 km/h.",
              flat_wagon(19.74, 2.8, 1.17, g, BUFFERS, [(12.19, 2.59, BOXES[c[0]]), (6.06, 2.59, BOXES[c[1]])]),
              speed=120, gauge=g, tare=20.0, payload=70.0, kind="container", m3=101.0, loading=20, available=years.get("container", "1984"))
    if "covered" in kinds:
        wagon(country, f"{prefix}-covered-wagon", f"Sliding-wall covered wagon{', ' + COUNTRIES[country][0]}",
              f"A four-axle covered wagon{on} whose walls slide open along the whole side, for pallets, paper and steel coils.",
              covered_wagon(23.26, 2.95, 1.2, 4.25, g, BUFFERS, livs["covered"]),
              speed=120, gauge=g, tare=27.0, payload=63.0, kind="general", m3=160.0, loading=45, available=years.get("covered", "1980"), price=180_000)
    if "tank" in kinds:
        wagon(country, f"{prefix}-tank-wagon", f"Tank wagon{', ' + COUNTRIES[country][0]}",
              f"A four-axle 95 cubic metre tank wagon{on} for fuels and chemicals.",
              tank_wagon(16.04, 3.0, 1.0, 1.45, g, BUFFERS, livs["tank"]),
              speed=100, gauge=g, tare=24.0, payload=66.0, kind="liquid", m3=95.0, loading=60, available=years.get("tank", "1975"), price=150_000)
    if "hopper" in kinds:
        wagon(country, f"{prefix}-hopper-wagon", f"Open hopper wagon{', ' + COUNTRIES[country][0]}",
              f"A four-axle open hopper wagon{on} for coal, ore and stone, emptied through doors underneath.",
              hopper_wagon(13.5, 3.0, 1.15, 3.9, g, BUFFERS, livs["hopper"]),
              speed=100, gauge=g, tare=25.0, payload=65.0, kind="bulk", m3=80.0, loading=20, available=years.get("hopper", "1975"), price=120_000)
    if "grain" in kinds:
        wagon(country, f"{prefix}-covered-hopper", f"Covered hopper wagon{', ' + COUNTRIES[country][0]}",
              f"A four-axle covered hopper wagon{on} for grain, cement and other dry bulk, filled through roof hatches.",
              hopper_wagon(15.0, 3.0, 1.15, 4.0, g, BUFFERS, livs["grain"], covered=True),
              speed=100, gauge=g, tare=23.0, payload=67.0, kind="bulk", m3=101.0, loading=30, available=years.get("grain", "1980"), price=140_000)
    if "open" in kinds:
        wagon(country, f"{prefix}-open-wagon", f"Open wagon{', ' + COUNTRIES[country][0]}",
              f"A four-axle open wagon{on} with high sides, for scrap, timber and steel.",
              open_wagon(15.74, 2.95, 1.25, 3.3, g, BUFFERS, livs["open"]),
              speed=100, gauge=g, tare=25.0, payload=65.0, kind="general", m3=75.0, loading=40, available=years.get("open", "1972"), price=110_000)
    if "logs" in kinds:
        # A Snps 719-type stanchion wagon (#939; DB Cargo's wagon catalogue, Snps 719.0): 19.0 m loading
        # length, 2.723 m between eight pairs of 2.0 m stanchions, 24.99 t tare, 63 t on line class D,
        # 100 km/h, for logs and square-sawn timber. Estimates: 20.8 m over buffers (Maerklin's 1:87
        # model, 23.9 cm), the date, the price and the loading time.
        wagon(country, f"{prefix}-log-wagon", f"Stanchion wagon for logs{', ' + COUNTRIES[country][0]}",
              f"A four-axle flat wagon{on} with eight pairs of stanchions, for logs and sawn timber.",
              stanchion_wagon(20.8, 3.0, 1.25, 2.0, 19.0, g, BUFFERS, livs.get("logs", livs["open"])),
              speed=100, gauge=g, tare=25.0, payload=63.0, kind="timber", m3=103.0, loading=40, available=years.get("logs", "1975"), price=100_000)
    if "cars" in kinds:
        wagon(country, f"{prefix}-car-carrier", f"Car carrier, two decks{', ' + COUNTRIES[country][0]}",
              f"An enclosed articulated car carrier{on}: two units on three bogies, two decks, eight new cars.",
              car_carrier(27.0, 2.95, 1.0, 4.25, g, BUFFERS, livs["cars"], units=2),
              speed=120, gauge=g, tare=31.0, payload=22.0, kind="vehicles", m3=180.0, loading=40, axles=6,
              available=years.get("cars", "1990"), price=250_000)


EU_WAGONS = ("container", "covered", "tank", "hopper", "open", "logs", "cars")
GREY_COVERED = dict(body="paint_silver", roof="paint_grey")
WHITE_TANK = dict(body="paint_white", band="livery_orange", dome="paint_grey")
GREY_TANK = dict(body="paint_grey", band="livery_orange", dome="paint_black")
BLACK_TANK = dict(body="paint_black", dome="paint_grey")
BROWN_HOPPER = dict(body="livery_brown", rim="paint_black")
GREY_HOPPER = dict(body="paint_grey", rim="paint_black")
BROWN_OPEN = dict(body="livery_brown")
WHITE_CARS = dict(body="paint_white", roof="paint_grey")

# --- Portugal: Iberian gauge, 25 kV ------------------------------------------
freight_loco(PT, "pt-freight-electric", "Iberian-gauge 25 kV freight locomotive", "A four-axle 25 kV electric locomotive for freight trains on Iberian gauge, 140 km/h.",
             box_loco(19.6, 3.0, 4.2, dict(body="paint_grey", band="yellow_paint", front="yellow_paint"), IBERIAN, BUFFERS),
             speed=140, gauge=IBERIAN, power=[AC25], kw=5600, mass=88.0, axles=4, per_km=25.0, train=(20, "pt-container-flat"), available="2009")
freight_loco(PT, "pt-freight-diesel", "Iberian-gauge six-axle freight diesel, Portugal", "A six-axle diesel-electric locomotive for heavy freight on unelectrified Iberian-gauge lines and into the yards and ports.",
             box_loco(23.0, 2.9, 4.25, dict(body="paint_navy", band="paint_orange", front="paint_orange"), IBERIAN, BUFFERS, trucks=(3, 3), electric=False, r=0.53),
             speed=120, gauge=IBERIAN, power=[], electric=False, kw=3178, mass=123.0, axles=6, per_km=7.0, train=(20, "pt-container-flat"),
             available="2008", price=3_500_000)
uic_wagons(PT, "pt", IBERIAN, "Iberian gauge", EU_WAGONS,
           dict(covered=dict(body="livery_blue_grey", roof="paint_grey"), tank=WHITE_TANK, hopper=GREY_HOPPER, open=BROWN_OPEN, cars=WHITE_CARS, boxes=(0, 5)))

# --- Spain: Iberian gauge, 3 kV DC (and 25 kV) ---------------------------------
freight_loco(ES, "es-freight-electric", "Iberian-gauge freight locomotive, 3 kV DC and 25 kV", "A four-axle dual-system electric locomotive for freight on Iberian gauge, 3 kV DC and 25 kV, 140 km/h.",
             box_loco(18.9, 3.0, 4.2, dict(body="paint_grey", band="livery_purple", front="livery_purple"), IBERIAN, BUFFERS, nose=0.8),
             speed=140, gauge=IBERIAN, power=[DC3, AC25], kw=5400, mass=87.0, axles=4, per_km=25.0, train=(22, "es-container-flat"), available="2008")
freight_loco(ES, "es-freight-diesel", "Iberian-gauge six-axle freight diesel, Spain", "A six-axle diesel-electric locomotive for heavy freight on Iberian gauge, where the wires end.",
             box_loco(23.0, 2.9, 4.25, dict(body="livery_dark_green", band="yellow_paint", front="yellow_paint"), IBERIAN, BUFFERS, trucks=(3, 3), electric=False, r=0.53),
             speed=120, gauge=IBERIAN, power=[], electric=False, kw=3178, mass=123.0, axles=6, per_km=7.0, train=(22, "es-hopper-wagon"),
             available="2006", price=3_500_000)
uic_wagons(ES, "es", IBERIAN, "Iberian gauge", EU_WAGONS,
           dict(covered=dict(body="paint_silver", roof="paint_grey", band="livery_purple"), tank=GREY_TANK, hopper=BROWN_HOPPER, open=BROWN_OPEN,
                cars=WHITE_CARS, boxes=(2, 0)))

# --- France: 25 kV and 1.5 kV DC ---------------------------------------------
freight_loco(FR, "fr-freight-electric", "Dual-voltage freight locomotive, 25 kV and 1.5 kV DC", "A four-axle freight locomotive for both French systems, 25 kV and 1.5 kV DC, 140 km/h.",
             box_loco(19.52, 3.0, 4.2, dict(body="paint_grey", band="livery_green", front="livery_green"), STANDARD, BUFFERS, nose=0.8),
             speed=140, gauge=STANDARD, power=[AC25, DC15], kw=4200, mass=90.0, axles=4, per_km=24.0, train=(22, "fr-container-flat"), available="2001")
freight_loco(FR, "fr-freight-diesel", "Four-axle freight diesel, France", "A four-axle diesel-electric locomotive for freight on unelectrified lines and in the yards.",
             box_loco(20.28, 3.0, 4.2, dict(body="livery_green", band="paint_white", front="paint_grey"), STANDARD, BUFFERS, electric=False, nose=0.8),
             speed=120, gauge=STANDARD, power=[], electric=False, kw=1800, mass=84.0, axles=4, per_km=5.0, train=(18, "fr-covered-hopper"),
             available="2006", price=3_000_000)
uic_wagons(FR, "fr", STANDARD, "", ("container", "covered", "tank", "grain", "open", "logs", "cars"),
           dict(covered=GREY_COVERED, tank=WHITE_TANK, grain=dict(body="paint_grey", roof="paint_grey", rim="paint_black"), open=BROWN_OPEN,
                cars=WHITE_CARS, boxes=(1, 3)))

# --- Italy: 3 kV DC ------------------------------------------------------------
freight_loco(IT, "it-freight-electric-3bogie", "Three-bogie 3 kV DC freight locomotive", "A six-axle 3 kV DC locomotive on three two-axle bogies, for heavy freight on curving lines; no longer built.",
             box_loco(17.8, 3.0, 4.2, dict(body="paint_grey", band="livery_red", front="livery_red"), STANDARD, BUFFERS, trucks=(2, 2, 2), r=0.52),
             speed=160, gauge=STANDARD, power=[DC3], kw=5100, mass=110.0, axles=6, per_km=28.0, train=(22, "it-covered-wagon"),
             available="1989", discontinued="1996")  # dates: estimate
freight_loco(IT, "it-freight-electric", "Four-axle 3 kV DC freight locomotive", "A four-axle 3 kV DC locomotive for freight trains, 140 km/h.",
             box_loco(18.9, 3.0, 4.2, dict(body="paint_white", band="livery_red", front="livery_red"), STANDARD, BUFFERS, nose=0.8),
             speed=140, gauge=STANDARD, power=[DC3], kw=5000, mass=87.0, axles=4, per_km=25.0, train=(22, "it-container-flat"),
             available="2007")  # power: estimate
freight_loco(IT, "it-shunter", "Diesel shunting and trip locomotive, Italy", "A four-axle diesel locomotive with its cab at one end, for yards, ports and short trips on branch lines.",
             shunter(14.9, 3.0, 4.1, dict(body="livery_orange", front="paint_black", band="paint_grey"), STANDARD, BUFFERS),
             speed=100, gauge=STANDARD, power=[], electric=False, kw=1100, mass=72.0, axles=4, per_km=3.5, available="1982", acc=0.4,
             price=2_200_000, max_units=2)  # figures and date: estimate
uic_wagons(IT, "it", STANDARD, "", ("container", "covered", "tank", "hopper", "open", "logs"),
           dict(covered=dict(body="livery_blue_grey", roof="paint_grey"), tank=BLACK_TANK, hopper=BROWN_HOPPER, open=BROWN_OPEN, boxes=(6, 2)))

# --- Switzerland: 15 kV 16.7 Hz, multi-system through the Alps ------------------
freight_loco(CH, "ch-freight-multi", "Multi-system freight locomotive, Switzerland", "A four-axle locomotive for 15 kV 16.7 Hz, 25 kV and 3 kV DC, hauling freight through the Alps into the neighbouring countries.",
             box_loco(18.9, 3.0, 4.2, dict(body="livery_red", band="paint_white", front="livery_red"), STANDARD, BUFFERS, nose=0.8),
             speed=140, gauge=STANDARD, power=[AC15, AC25, DC3], kw=5600, mass=84.0, axles=4, per_km=26.0, train=(22, "ch-container-flat"),
             available="2004", price=4_500_000)
freight_loco(CH, "ch-freight-mountain", "Six-axle 15 kV mountain freight locomotive", "A six-axle 15 kV 16.7 Hz locomotive on three bogies for heavy freight over the mountain lines; no longer built.",
             box_loco(19.31, 2.95, 4.2, dict(body="livery_dark_green", band="paint_silver", front="livery_dark_green"), STANDARD, BUFFERS, trucks=(2, 2, 2), r=0.63),
             speed=140, gauge=STANDARD, power=[AC15], kw=7850, mass=120.0, axles=6, per_km=32.0, train=(20, "ch-covered-wagon"),
             available="1972", discontinued="1980", grade=2.7)
freight_loco(CH, "ch-shunter", "Diesel shunting and trip locomotive, Switzerland", "A four-axle diesel-hydraulic locomotive with its cab at one end, for yards, sidings and short freight trips.",
             shunter(15.4, 3.08, 4.25, dict(body="livery_red", front="yellow_paint", band="paint_white"), STANDARD, BUFFERS),
             speed=100, gauge=STANDARD, power=[], electric=False, kw=1500, mass=80.0, axles=4, per_km=3.5, available="2003", acc=0.4,
             price=2_600_000, max_units=2)
uic_wagons(CH, "ch", STANDARD, "", ("container", "covered", "tank", "hopper", "open", "logs"),
           dict(covered=dict(body="paint_grey", roof="paint_grey", band="livery_red"), tank=WHITE_TANK, hopper=GREY_HOPPER,
                open=dict(body="paint_grey"), boxes=(7, 3)))
# Metre-gauge freight for the narrow-gauge mountain lines (#939): timber is much of their freight.
# An RhB Ge 4/4 III-type locomotive (de.wikipedia, RhB Ge 4/4 III: 16.0 m over buffers, 2.8 m wide, 3.86 m
# high, 62 t, 2 400 kW, 100 km/h, 11 kV 16.7 Hz, built 1993-1999); its usual train, energy, price and
# grade: estimates.
freight_loco(CH, "ch-metre-freight", "Metre-gauge mountain locomotive, 11 kV", "A four-axle 11 kV 16.7 Hz locomotive for the metre-gauge mountain lines, hauling their freight and their trains of logs, 100 km/h.",
             box_loco(16.0, 2.8, 3.86, dict(body="livery_red", band="paint_silver", front="livery_red"), METRE, COUPLER, r=0.53),
             speed=100, gauge=METRE, power=["11kV 16.7Hz"], kw=2400, mass=62.0, axles=4, per_km=12.0, train=(10, "ch-metre-log-wagon"),
             available="1993", price=3_500_000, grade=3.5, turn=45.0)
# An RhB Rp-w-type four-axle stanchion wagon, bought in numbers mostly for wood (LGB's 1:22.5 model of the
# Rp-w, 66 cm over buffers: about 14.85 m). Estimates: the width, the stanchions' height, the loading length,
# the tare, the payload (under 10 t an axle on the mountain lines), the speed, the date and the price.
wagon(CH, "ch-metre-log-wagon", "Stanchion wagon for logs, metre gauge", "A four-axle metre-gauge flat wagon with six pairs of stanchions, for logs from the mountain valleys to the sawmills.",
      stanchion_wagon(14.85, 2.65, 1.0, 1.8, 13.6, METRE, COUPLER, dict(body="livery_maroon"), pairs=6, stacks=3, inset=2.2, r=0.34, spacing=1.6),
      speed=80, gauge=METRE, tare=11.0, payload=28.0, kind="timber", m3=58.0, loading=40, available="1975", price=80_000, units=20)

# --- Austria: freight (#947) --------------------------------------------------
# Narrow-gauge freight after the Zillertalbahn (760 mm; de.wikipedia, Zillertalbahn: Gmeinder D 75 BB-SE diesel
# locomotives from 2005, a permitted axle load of 12.5 t, goods wagons at 50 km/h, trains of about eight wagons
# for timber to the Fuegen sawmill). The locomotive's length, mass, power and price, the wagons' sizes, tares,
# payloads and prices, the dates: estimates, kept to the 12.5 t axle load.
NARROW = 760
at_narrow = dict(body="livery_dark_green", band="livery_cream", front="livery_cream")
freight_loco(AT, "at-narrow-freight", "Narrow-gauge diesel locomotive, 760 mm", "A four-axle diesel-hydraulic locomotive for the 760 mm lines of the Alps, hauling their timber and goods trains, 50 km/h.",
             box_loco(11.5, 2.5, 3.3, at_narrow, NARROW, COUPLER, electric=False, r=0.38),
             speed=50, gauge=NARROW, power=[], electric=False, kw=750, mass=48.0, axles=4, per_km=3.5, train=(8, "at-narrow-log-wagon"),
             available="2005", price=2_400_000, grade=3.5, turn=40.0, max_units=2)
wagon(AT, "at-narrow-log-wagon", "Stanchion wagon for logs, 760 mm", "A four-axle 760 mm flat wagon with five pairs of stanchions, for logs from the mountain valleys to the sawmills.",
      stanchion_wagon(10.5, 2.5, 0.9, 1.6, 9.4, NARROW, COUPLER, dict(body="livery_maroon"), pairs=5, stacks=3, inset=1.8, r=0.3, spacing=1.4),
      speed=50, gauge=NARROW, tare=8.5, payload=25.0, kind="timber", m3=46.0, loading=40, available="1975", price=60_000, units=12)
wagon(AT, "at-narrow-open-wagon", "Open wagon, 760 mm", "A four-axle 760 mm open wagon with high sides, for gravel, scrap and sawn timber.",
      open_wagon(10.0, 2.5, 1.0, 2.4, NARROW, COUPLER, dict(body="paint_grey"), stakes=5, inset=1.7, r=0.3, spacing=1.4),
      speed=50, gauge=NARROW, tare=8.0, payload=24.0, kind="bulk", m3=35.0, loading=30, available="1975", price=55_000, units=12)
wagon(AT, "at-narrow-covered-wagon", "Covered wagon, 760 mm", "A four-axle 760 mm covered wagon with sliding doors, for pallets, sacks and parcels.",
      covered_wagon(10.0, 2.5, 1.0, 3.2, NARROW, COUPLER, dict(body="livery_cream", roof="paint_grey"), panels=3, inset=1.7, r=0.3, spacing=1.4),
      speed=50, gauge=NARROW, tare=9.0, payload=22.0, kind="general", m3=48.0, loading=30, available="1975", price=60_000, units=12)

# Standard-gauge freight as in the other packs (#919): a 15 kV 16.7 Hz locomotive of the Taurus family (about
# 19.3 m, 86 t, 6 400 kW; figures from memory, not re-checked), a diesel shunter, and the UIC wagons, all under
# Austria's 25 t axle limit. Estimates: the shunter's figures, the usual trains, the dates, the prices.
freight_loco(AT, "at-freight-electric", "Four-axle 15 kV freight locomotive, Austria", "A four-axle 15 kV 16.7 Hz locomotive for freight over the Alpine and valley lines, 160 km/h.",
             box_loco(19.28, 3.0, 4.2, dict(body="livery_red", band="paint_white", front="livery_red"), STANDARD, BUFFERS, nose=0.8),
             speed=160, gauge=STANDARD, power=[AC15], kw=6400, mass=86.0, axles=4, per_km=26.0, train=(22, "at-container-flat"),
             available="2000", price=4_300_000)
freight_loco(AT, "at-shunter", "Diesel shunting and trip locomotive, Austria", "A four-axle diesel-hydraulic locomotive with its cab at one end, for yards, sidings and short freight trips.",
             shunter(14.3, 3.08, 4.25, dict(body="livery_red", front="yellow_paint", band="paint_white"), STANDARD, BUFFERS),
             speed=100, gauge=STANDARD, power=[], electric=False, kw=1000, mass=76.0, axles=4, per_km=3.2, available="1995", acc=0.4,
             price=2_400_000, max_units=2)
uic_wagons(AT, "at", STANDARD, "", EU_WAGONS,
           dict(covered=dict(body="livery_red", roof="paint_grey"), tank=WHITE_TANK, hopper=GREY_HOPPER, open=BROWN_OPEN, cars=WHITE_CARS, boxes=(2, 6)))

# --- Germany: 15 kV 16.7 Hz, multi-system across Europe -----------------------
freight_loco(DE, "de-freight-multi", "Multi-system freight locomotive, Germany", "A four-axle locomotive for 15 kV 16.7 Hz, 25 kV, 3 kV DC and 1.5 kV DC, for freight across Europe, 160 km/h.",
             box_loco(18.98, 3.0, 4.2, dict(body="paint_silver", band="livery_red", front="livery_charcoal"), STANDARD, BUFFERS, nose=0.8),
             speed=160, gauge=STANDARD, power=[AC15, AC25, DC3, DC15], kw=6400, mass=90.0, axles=4, per_km=26.0, train=(24, "de-container-flat"),
             available="2012", price=4_500_000)
freight_loco(DE, "de-freight-electric", "Dual-system freight locomotive, 15 kV and 25 kV", "A four-axle freight locomotive for 15 kV 16.7 Hz and 25 kV, 140 km/h.",
             box_loco(18.9, 3.0, 4.2, dict(body="livery_red", band="paint_white", front="livery_red"), STANDARD, BUFFERS),
             speed=140, gauge=STANDARD, power=[AC15, AC25], kw=5600, mass=85.0, axles=4, per_km=25.0, train=(24, "de-covered-wagon"), available="2000")
freight_loco(DE, "de-freight-diesel", "Six-axle freight diesel, Germany", "A six-axle diesel-electric locomotive for heavy freight on unelectrified lines; no longer built.",
             box_loco(20.82, 3.0, 4.25, dict(body="livery_maroon", band="trim_white", front="livery_maroon"), STANDARD, BUFFERS, trucks=(3, 3), electric=False, nose=1.0, r=0.5),
             speed=120, gauge=STANDARD, power=[], electric=False, kw=2200, mass=116.0, axles=6, per_km=6.0, train=(20, "de-hopper-wagon"),
             available="1973", discontinued="1982", price=3_200_000)
freight_loco(DE, "de-shunter", "Diesel-hydraulic shunting locomotive, Germany", "A four-axle diesel-hydraulic locomotive with its cab at one end, for yards and short freight trips.",
             shunter(15.74, 3.08, 4.25, dict(body="livery_red", front="paint_black", band="paint_grey"), STANDARD, BUFFERS),
             speed=100, gauge=STANDARD, power=[], electric=False, kw=1000, mass=80.0, axles=4, per_km=3.0, available="2010", acc=0.4,
             price=2_300_000, max_units=2)
uic_wagons(DE, "de", STANDARD, "", EU_WAGONS,
           dict(covered=dict(body="livery_blue_grey", roof="paint_grey"), tank=GREY_TANK, hopper=BROWN_HOPPER, open=BROWN_OPEN, cars=WHITE_CARS, boxes=(4, 1)))

# --- United Kingdom: the smaller British loading gauge, 25 kV and 750 V DC third rail
UK_FREIGHT = dict(body="livery_maroon", band="yellow_paint", front="yellow_paint")
freight_loco(UK, "uk-freight-diesel", "Heavy freight diesel, British gauge", "A six-axle diesel-electric locomotive built to Britain's loading gauge, the workhorse of its freight trains, 121 km/h.",
             box_loco(21.35, 2.63, 3.62, UK_FREIGHT, STANDARD, BUFFERS, trucks=(3, 3), electric=False, r=0.53),
             speed=121, gauge=STANDARD, power=[], electric=False, kw=2460, mass=126.0, axles=6, per_km=5.0, train=(24, "uk-container-flat"),
             available="1998", price=3_200_000)
freight_loco(UK, "uk-freight-electric", "Dual-voltage freight locomotive, British gauge", "A six-axle freight locomotive for 25 kV wires and 750 V third rail, built to Britain's loading gauge, 140 km/h.",
             box_loco(21.34, 2.67, 3.95, dict(body="paint_grey", band="livery_light_blue", front="yellow_paint"), STANDARD, BUFFERS, trucks=(3, 3), r=0.57, shoes=True),
             speed=140, gauge=STANDARD, power=[AC25, DC750], kw=5000, mass=126.0, axles=6, per_km=26.0, train=(24, "uk-container-flat"), available="1993",
             secondary="third_rail", s_km=26.0, s_range=0, powertrain="dual_mode")
freight_loco(UK, "uk-shunter", "Diesel shunter, British", "A 350 hp six-wheeled diesel-electric shunter with its cab at one end, for yards and depots; no longer built.",
             shunter(8.92, 2.59, 3.87, dict(body="livery_dark_green", front="yellow_paint", frame="paint_black"), STANDARD, BUFFERS, rigid=3, r=0.69),
             speed=32, gauge=STANDARD, power=[], electric=False, kw=261, mass=50.0, axles=3, per_km=2.0, available="1953", discontinued="1962",
             acc=0.3, price=1_200_000, max_units=1, turn=60.0)
wagon(UK, "uk-container-flat", "Low-deck container flat, British gauge", "A 60 ft container flat with a low deck and small wheels, so a 9 ft 6 in high container fits Britain's loading gauge.",
      flat_wagon(19.8, 2.6, 0.98, STANDARD, BUFFERS, [(12.19, 2.9, BOXES[0]), (6.06, 2.59, BOXES[2])], r=0.36, spacing=1.6),
      speed=121, gauge=STANDARD, tare=19.0, payload=71.0, kind="container", m3=109.0, loading=20, available="2004", units=30)  # tare and date: estimate
wagon(UK, "uk-hopper-wagon", "Bogie hopper wagon, British gauge", "A four-axle open hopper wagon for coal, biomass and stone, emptied underneath on the move.",
      hopper_wagon(16.0, 2.7, 1.15, 3.75, STANDARD, BUFFERS, GREY_HOPPER, chutes=2),
      speed=97, gauge=STANDARD, tare=24.0, payload=76.0, kind="bulk", m3=85.0, loading=15, available="1999", units=30)  # length, date: estimate
wagon(UK, "uk-tank-wagon", "Bogie tank wagon, British gauge", "A four-axle tank wagon for oil products, low enough for Britain's loading gauge.",
      tank_wagon(18.0, 2.7, 0.95, 1.3, STANDARD, BUFFERS, BLACK_TANK),
      speed=97, gauge=STANDARD, tare=28.0, payload=72.0, kind="liquid", m3=85.0, loading=60, available="1967", units=30)  # figures: estimate
wagon(UK, "uk-box-wagon", "Bogie box wagon, British gauge", "A four-axle open box wagon for stone and sand from the quarries.",
      open_wagon(15.0, 2.7, 1.15, 3.0, STANDARD, BUFFERS, dict(body="paint_grey")),
      speed=97, gauge=STANDARD, tare=24.0, payload=76.0, kind="bulk", m3=50.0, loading=30, available="2000", units=30)  # figures: estimate
# A stanchion wagon for logs to Britain's loading gauge (#939): a low deck and stanchions short enough for it.
wagon(UK, "uk-log-wagon", "Stanchion wagon for logs, British gauge", "A four-axle flat wagon with stanchions, low enough for Britain's loading gauge, for logs to the sawmills and board mills.",
      stanchion_wagon(20.0, 2.7, 1.0, 1.9, 18.6, STANDARD, BUFFERS, dict(body="paint_grey")),
      speed=97, gauge=STANDARD, tare=26.0, payload=64.0, kind="timber", m3=86.0, loading=40, available="2000", units=30)  # figures, date: estimate

# --- United States: the large North American loading gauge, couplers, diesel ---
freight_loco(US, "us-road-diesel", "Six-axle road freight diesel", "A 4 400 hp six-axle diesel-electric road locomotive with a full-width cab, run in twos and threes at the head of long freight trains.",
             hood_loco(22.3, 3.18, 4.75, dict(body="livery_charcoal", band="livery_orange", roof="livery_charcoal"), STANDARD),
             speed=121, gauge=STANDARD, power=[], electric=False, kw=3280, mass=192.0, axles=6, per_km=15.0, train=(60, "us-well-car"),
             available="2005", acc=0.15, price=3_200_000, range_km=2000, grade=2.2, turn=90.0)
freight_loco(US, "us-switcher", "Four-axle diesel switcher", "A 1 500 hp four-axle diesel-electric switcher for yards and industrial spurs; no longer built.",
             shunter(13.6, 3.1, 4.6, dict(body="paint_navy", front="yellow_paint", band="yellow_paint"), STANDARD, COUPLER, r=0.51),
             speed=105, gauge=STANDARD, power=[], electric=False, kw=1120, mass=112.0, axles=4, per_km=3.5, available="1966", discontinued="1987",
             acc=0.3, price=1_800_000, max_units=2)
US_BOX_TOP = (13.72, 2.9, BOXES[3])
wagon(US, "us-well-car", "Double-stack well car", "A 40 ft well car carrying two containers one on the other, the top one up to 45 ft: only the large North American loading gauge clears it.",
      well_wagon(20.7, 2.95, STANDARD, (12.19, 2.59, BOXES[1]), US_BOX_TOP),
      speed=113, gauge=STANDARD, tare=31.0, payload=61.0, kind="container", m3=154.0, loading=20, available="1984", units=100, price=150_000)  # length, tare: estimate; payload: two full 40 ft boxes
wagon(US, "us-tank-car", "General-service tank car", "A 30 000 US gallon tank car for fuels, ethanol and chemicals.",
      tank_wagon(18.0, 3.2, 0.95, 1.55, STANDARD, COUPLER, BLACK_TANK, inset=2.4, spacing=1.73),
      speed=113, gauge=STANDARD, tare=36.3, payload=93.4, kind="liquid", m3=113.6, loading=60, available="1970", units=100, price=150_000)
wagon(US, "us-covered-hopper", "Covered hopper car", "A three-pocket covered hopper car of 4 750 cubic feet for grain, filled through roof hatches.",
      hopper_wagon(18.0, 3.25, 1.1, 4.4, STANDARD, COUPLER, dict(body="paint_grey", roof="paint_grey", rim="paint_black"), covered=True, chutes=3, spacing=1.73),
      speed=113, gauge=STANDARD, tare=28.6, payload=101.1, kind="bulk", m3=134.5, loading=30, available="1965", units=100, price=140_000)
wagon(US, "us-coal-hopper", "Open coal hopper", "A triple open hopper car for coal and ore, emptied through doors underneath.",
      hopper_wagon(16.2, 3.25, 1.1, 3.9, STANDARD, COUPLER, dict(body="livery_brown", rim="paint_black"), chutes=3, spacing=1.73),
      speed=113, gauge=STANDARD, tare=25.0, payload=104.7, kind="bulk", m3=120.0, loading=15, available="1960", units=100, price=120_000)  # tare: estimate
wagon(US, "us-boxcar", "Boxcar, 50 ft", "A 50 ft boxcar with a sliding door each side, for paper, lumber and packaged goods.",
      covered_wagon(17.9, 3.25, 1.12, 5.2, STANDARD, COUPLER, dict(body="livery_brown", roof="livery_brown", door="livery_brown"), door=3.05, spacing=1.73),
      speed=113, gauge=STANDARD, tare=34.0, payload=95.7, kind="general", m3=149.0, loading=45, available="1960", units=100, price=150_000)
wagon(US, "us-gondola", "Mill gondola", "A 52 ft open gondola for steel, scrap and rails.",
      open_wagon(17.4, 3.2, 1.1, 2.6, STANDARD, COUPLER, dict(body="livery_brown", floor="paint_black"), stakes=9, spacing=1.73),
      speed=113, gauge=STANDARD, tare=30.0, payload=99.7, kind="general", m3=90.0, loading=40, available="1960", units=100, price=120_000)  # tare: estimate
wagon(US, "us-log-car", "Log car with stanchions", "A four-axle flat car with nine pairs of tall stanchions, for logs and pulpwood to the mills, loaded to a 286 000 lb car.",
      stanchion_wagon(20.4, 3.2, 1.1, 2.4, 18.9, STANDARD, COUPLER, dict(body="livery_brown"), pairs=9, spacing=1.73),
      speed=113, gauge=STANDARD, tare=30.0, payload=99.7, kind="timber", m3=132.0, loading=40, available="1970", units=100, price=110_000)  # length, tare, date: estimate
wagon(US, "us-autorack", "Enclosed autorack, three decks", "An 89 ft enclosed car carrier with three decks for new cars and light trucks, as tall as the loading gauge allows.",
      car_carrier(27.9, 3.2, 1.1, 5.94, STANDARD, COUPLER, dict(body="paint_white", roof="paint_grey"), levels=3, spacing=1.73),
      speed=113, gauge=STANDARD, tare=50.0, payload=20.0, kind="vehicles", m3=400.0, loading=40, available="1990", units=80, price=250_000)

# --- China: standard gauge, 25 kV, the wide Chinese loading gauge --------------
freight_loco(CN, "cn-freight-electric", "Eight-axle heavy-haul electric locomotive", "A 25 kV locomotive of two permanently coupled four-axle halves, 9 600 kW, for coal and other heavy freight, 25 t an axle.",
             box_loco(35.2, 3.1, 4.2, dict(body="livery_red", band="paint_white", lower="paint_grey", front="livery_red"), STANDARD, COUPLER, trucks=(2, 2, 2, 2), twin=True),
             speed=120, gauge=STANDARD, power=[AC25], kw=9600, mass=200.0, axles=8, per_km=60.0, acc=0.15, train=(60, "cn-open-wagon"),
             available="2006", price=6_000_000, max_units=2)
freight_loco(CN, "cn-freight-diesel", "Six-axle freight diesel, China", "A 6 000 hp six-axle diesel-electric locomotive with a cab at each end, for freight on unelectrified lines.",
             box_loco(22.3, 3.1, 4.4, dict(body="livery_orange", band="paint_white", front="livery_orange"), STANDARD, COUPLER, trucks=(3, 3), electric=False, r=0.525),
             speed=120, gauge=STANDARD, power=[], electric=False, kw=4660, mass=150.0, axles=6, per_km=10.0, acc=0.2, train=(50, "cn-covered-wagon"),
             available="2008", price=3_500_000)
wagon(CN, "cn-open-wagon", "Open wagon (gondola), China", "A 70 t four-axle open wagon for coal, ore and stone, 3.24 m wide, emptied by tipplers.",
      open_wagon(13.98, 3.24, 1.08, 3.14, STANDARD, COUPLER, dict(body="livery_brown", floor="paint_black"), stakes=6, r=0.42, spacing=1.83, inset=2.5),
      speed=120, gauge=STANDARD, tare=23.6, payload=70.0, kind="bulk", m3=77.0, loading=30, available="2006", units=100, price=60_000)
wagon(CN, "cn-log-wagon", "Stanchion wagon for logs, China", "A 70 t four-axle flat wagon with stanchions for logs, 3.1 m wide.",
      stanchion_wagon(16.4, 3.1, 1.2, 2.0, 15.4, STANDARD, COUPLER, dict(body="livery_brown"), pairs=7, stacks=3, r=0.42, spacing=1.83, inset=2.5),
      speed=120, gauge=STANDARD, tare=23.8, payload=70.0, kind="timber", m3=87.0, loading=40, available="2006", units=100, price=60_000)  # figures, date: estimate
wagon(CN, "cn-covered-wagon", "Covered wagon, China", "A 70 t four-axle covered wagon with a sliding door each side, for grain, packaged goods and machinery.",
      covered_wagon(17.0, 3.2, 1.15, 4.7, STANDARD, COUPLER, dict(body="livery_brown", roof="livery_brown", door="paint_black"), door=3.0, r=0.42, spacing=1.83),
      speed=120, gauge=STANDARD, tare=23.8, payload=70.0, kind="general", m3=145.0, loading=45, available="2006", units=60, price=80_000)  # length: estimate
wagon(CN, "cn-tank-wagon", "Tank wagon, China", "A four-axle tank wagon for light oil products.",
      tank_wagon(12.2, 3.0, 1.0, 1.5, STANDARD, COUPLER, BLACK_TANK, inset=2.3, r=0.42, spacing=1.83),
      speed=120, gauge=STANDARD, tare=23.0, payload=64.0, kind="liquid", m3=78.0, loading=60, available="2005", units=60, price=80_000)  # figures, date: estimate
wagon(CN, "cn-hopper-wagon", "Coal hopper wagon, China", "A 70 t four-axle open hopper wagon for coal, emptied through doors underneath.",
      hopper_wagon(13.4, 3.2, 1.1, 3.6, STANDARD, COUPLER, dict(body="livery_brown", rim="paint_black"), r=0.42, spacing=1.83),
      speed=120, gauge=STANDARD, tare=23.8, payload=70.0, kind="bulk", m3=75.0, loading=15, available="2006", units=100, price=70_000)  # figures, date: estimate
wagon(CN, "cn-container-flat", "Container flat wagon, China", "A four-axle flat wagon carrying two 20 ft containers or one 40 ft.",
      flat_wagon(14.0, 2.9, 1.17, STANDARD, COUPLER, [(6.06, 2.59, BOXES[6]), (6.06, 2.59, BOXES[1])], r=0.42, spacing=1.83, inset=2.4),
      speed=120, gauge=STANDARD, tare=22.0, payload=70.0, kind="container", m3=66.0, loading=20, available="2008", units=60, price=70_000)  # figures, date: estimate
wagon(CN, "cn-car-carrier", "Car carrier, two decks, China", "An enclosed two-deck car carrier for new cars, wide and tall for the Chinese loading gauge.",
      car_carrier(26.6, 3.2, 1.0, 4.8, STANDARD, COUPLER, dict(body="paint_grey", roof="paint_grey"), r=0.42, spacing=1.83),
      speed=120, gauge=STANDARD, tare=39.0, payload=16.0, kind="vehicles", m3=230.0, loading=40, available="2006", units=50, price=150_000)  # figures, date: estimate

# --- Japan: 1067 mm narrow gauge, 1.5 kV DC and 20 kV AC; containers above all ----
freight_loco(JP, "jp-freight-electric", "Narrow-gauge freight locomotive, 1.5 kV DC", "A six-axle 1.5 kV DC locomotive on three bogies for container trains on 1067 mm lines, 110 km/h.",
             box_loco(18.2, 2.95, 4.0, dict(body="paint_navy", band="paint_grey", front="paint_grey"), CAPE, COUPLER, trucks=(2, 2, 2), r=0.56),
             speed=110, gauge=CAPE, power=[DC15], kw=3390, mass=100.8, axles=6, per_km=22.0, train=(26, "jp-container-flat"), available="1996")
freight_loco(JP, "jp-freight-dual", "Dual-current freight locomotive, two sections, Japan", "An eight-axle locomotive of two halves for 1.5 kV DC and 20 kV AC at 50 and 60 Hz, hauling container trains through the undersea tunnels.",
             box_loco(25.0, 2.95, 4.0, dict(body="livery_red", band="paint_grey", front="paint_grey"), CAPE, COUPLER, trucks=(2, 2, 2, 2), twin=True, r=0.56),
             speed=110, gauge=CAPE, power=[DC15, "20kV 50Hz", "20kV 60Hz"], kw=4000, mass=134.4, axles=8, per_km=26.0, train=(26, "jp-container-flat"),
             available="1997", price=5_000_000)
freight_loco(JP, "jp-freight-diesel", "Narrow-gauge freight diesel, Japan", "An eight-axle diesel-electric locomotive on four bogies for container trains on unelectrified 1067 mm lines.",
             box_loco(19.6, 2.95, 4.0, dict(body="livery_red", band="paint_grey", front="paint_grey"), CAPE, COUPLER, trucks=(2, 2, 2, 2), electric=False, r=0.5),
             speed=110, gauge=CAPE, power=[], electric=False, kw=2500, mass=96.0, axles=8, per_km=6.0, train=(20, "jp-container-flat"), available="1992",
             price=3_500_000)
freight_loco(JP, "jp-shunter", "Centre-cab diesel shunter, Japan", "A five-axle diesel-hydraulic locomotive with its cab between two hoods, for yards and light trains on 1067 mm lines; no longer built.",
             shunter(14.15, 2.95, 3.97, dict(body="livery_red", front="paint_white", band="paint_white"), CAPE, COUPLER, cab="centre", trucks=(3, 2), r=0.43),
             speed=85, gauge=CAPE, power=[], electric=False, kw=990, mass=65.0, axles=5, per_km=3.0, available="1966", discontinued="1978",
             acc=0.35, price=1_800_000, max_units=2, turn=60.0)
JP_BOXES = [(3.715, 2.5, "livery_light_blue"), (3.715, 2.5, "paint_grey"), (3.715, 2.5, "livery_light_blue"), (3.715, 2.5, "livery_light_blue"), (3.715, 2.5, "livery_dark_green")]
wagon(JP, "jp-container-flat", "Container flat wagon, Japan", "A 20 m four-axle flat wagon on 1067 mm gauge carrying five 12 ft containers, 110 km/h.",
      flat_wagon(20.4, 2.64, 1.0, CAPE, COUPLER, JP_BOXES, r=0.43, spacing=1.9, inset=2.6),
      speed=110, gauge=CAPE, tare=18.7, payload=40.7, kind="container", m3=93.5, loading=15, available="1997", units=26, price=110_000, turn=60.0)
wagon(JP, "jp-tank-wagon", "Tank wagon, Japan", "A 45 t four-axle tank wagon for petroleum products on 1067 mm gauge.",
      tank_wagon(16.5, 2.65, 0.95, 1.25, CAPE, COUPLER, dict(body="paint_grey", dome="paint_black"), inset=2.4, r=0.43, spacing=1.9),
      speed=95, gauge=CAPE, tare=17.0, payload=45.0, kind="liquid", m3=62.0, loading=60, available="1993", units=20, price=120_000, turn=60.0)  # length, tare: estimate


# --- The Channel Tunnel (#1196) ----------------------------------------------
# Everything that runs through the tunnel between Folkestone and Coquelles, in
# a pack of its own (core.vehicles-channel-tunnel, ids ct-): Eurotunnel's
# shuttles for cars, coaches and lorries with their Class 9 locomotives, the
# Eurostar trains (Class 373 and Class 374), the Class 92 and the wagons of
# the through freight, and Eurotunnel's diesels for works and rescue. Sources
# and estimates: docs/ASSETS.md, "The Channel Tunnel's rolling stock". All
# standard gauge under 25 kV 50 Hz; the shuttles are built to the tunnel's
# own loading gauge (4.1 m wide, 5.6 m high), the through trains to the UIC
# and British gauges.
#
# The shuttles run as passenger trains: their carrier wagons hold the
# vehicles aboard as load parts (load-NN, shown as full as the train is,
# ModelMotion.LoadShare), driven off and on wagon by wagon while the shuttle
# stands at a terminal. What moves while it loads: the loaders' sliding side
# doors (door+z, door-z) and the bridging plates behind them that fold down
# onto the platform (hinge-zNN), the lorry loaders' side flaps (hinge-zNN)
# and propping jacks (door-y), the fire barriers at the carriers' ends that
# swing up under the roof (hinge-x±NN), and the hood over the single-deck
# loader's outer end (hinge-x±NN). Platform-side parts open on the platform's
# side only.

CT = "channel-tunnel"
CT_W = 4.0          # the shuttle wagons' width (E: the tunnel's 4.10 m shuttle gauge, 3.70-3.75 m inside)
CT_H = 5.5          # their height over the rails (E: 5.60 m gauge, 5.595 m quoted for the lorry wagons)
CT_FLOOR = 1.0      # the carriers' (lower) deck over the rails (E)
CT_UPPER = 3.25     # the double-deck carriers' upper deck (E: 2.0-2.11 m clear below it)
CT_CEIL = 5.3       # under the roof (E)
CT_WALL = 0.06      # side wall thickness: the walls are thin, the wagons open at their ends

MATERIALS.update({
    "ct_blue": (0.05, 0.16, 0.42, 0.2, 0.45),        # Eurotunnel's dark blue (VISUAL)
    "ct_green": (0.12, 0.55, 0.30, 0.2, 0.45),       # its green line (VISUAL)
    "ct_yellow": (0.98, 0.80, 0.08, 0.2, 0.45),      # Eurostar's yellow; works locomotives' yellow
    "ct_steel_blue": (0.22, 0.30, 0.40, 0.25, 0.4),  # the e300 and e320's steel blue (VISUAL)
    "ct_light_grey": (0.80, 0.82, 0.84, 0.2, 0.45),
    "ct_dark_grey": (0.33, 0.35, 0.38, 0.2, 0.45),
    "ct_red": (0.78, 0.06, 0.08, 0.2, 0.4),          # a freight operator's red (VISUAL)
})


def ct_static_wheels(m, W, zs, r, tyre_w=0.22):
    """A road vehicle's wheels, not turning (it rides on the wagon): plain black discs at each axle z."""
    for z in zs:
        for sx in (-1, 1):
            x = sx * (W / 2 - tyre_w / 2)
            m.tube("tyre", (x - tyre_w / 2, r, z), (x + tyre_w / 2, r, z), r, r, seg=8)


def ct_road_car(c, paint, facing=1, L=4.3, W=1.8, H=1.45):
    """A car as a load part, in the node c (its origin on the deck at its middle), its front towards +Z (or -Z)."""
    hl = L / 2
    s = facing
    c.taper(paint, W, W, 0.3, 0.9, -hl, hl, -hl + 0.05, hl - 0.2)
    g0, g1 = sorted((s * (hl - 1.1), -s * (hl - 0.4)))
    c.taper("glass", W - 0.1, W - 0.3, 0.9, H - 0.05, g0, g1, g0 + (0.7 if s > 0 else 0.3), g1 - (0.3 if s > 0 else 0.7))
    c.taper(paint, W - 0.3, W - 0.34, H - 0.05, H, g0 + (0.7 if s > 0 else 0.3), g1 - (0.3 if s > 0 else 0.7),
            g0 + (0.75 if s > 0 else 0.35), g1 - (0.35 if s > 0 else 0.75))
    ct_static_wheels(c, W, (-hl + 0.85, hl - 0.85), 0.31, 0.2)


def ct_road_coach(c, paint, facing=1, L=12.0, W=2.55, H=3.6):
    """A touring coach as a load part, its front towards +Z (or -Z)."""
    hl = L / 2
    c.taper(paint, W, W - 0.05, 0.35, H, -hl, hl, -hl + 0.05, hl - 0.05)
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.02)
        c.box("glass", x - 0.03, x + 0.03, 1.4, H - 0.6, -hl + 1.2, hl - 1.2)
    front = facing * hl
    c.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 0.9, H - 0.3, *sorted((front, front + facing * 0.03)))
    ct_static_wheels(c, W, (-hl + 2.4, hl - 2.6, hl - 3.9) if facing < 0 else (hl - 2.4, -hl + 2.6, -hl + 3.9), 0.5, 0.3)


def ct_lorry(c, cab_paint, box_paint, facing=1, W=2.5):
    """An articulated lorry as a load part: a tractor and a 13.6 m curtain-sided trailer, 16.5 m, 4 m high,
    its cab towards +Z (or -Z)."""
    s = facing
    cab0, cab1 = sorted((s * 8.25, s * 6.0))
    c.box(cab_paint, -W / 2, W / 2, 0.55, 3.75, cab0, cab1)
    c.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 2.0, 3.2, *sorted((s * 8.25, s * 8.28)))
    c.box("paint_black", -W / 2 + 0.2, W / 2 - 0.2, 0.4, 1.1, *sorted((s * 6.0, s * 4.6)))  # the tractor's chassis
    t0, t1 = sorted((s * 5.6, -s * 8.0))
    c.box(box_paint, -1.275, 1.275, 1.2, 4.0, t0, t1)
    c.box("paint_black", -1.2, 1.2, 0.6, 1.2, t0 + 0.3, t1 - 0.3)
    ct_static_wheels(c, W - 0.06, (s * 7.4, s * 4.9, -s * 5.2, -s * 6.5, -s * 7.8), 0.5, 0.3)


CT_CAR_PAINTS = ["paint_white", "red_paint", "blue_paint", "paint_grey", "paint_black", "paint_silver", "livery_green", "paint_white",
                 "livery_maroon", "paint_grey", "paint_teal", "paint_silver"]
CT_LORRIES = [("paint_white", "blue_paint"), ("red_paint", "paint_white"), ("paint_white", "paint_grey"), ("blue_paint", "paint_white"),
              ("livery_green", "livery_green"), ("paint_orange", "paint_white")]


def ct_load(m, share, origin):
    """A load node for the share of a wagon's load it shows from (percent, 1 to 100)."""
    return m.child(f"load-{max(1, min(100, int(round(share))))}", origin)


def ct_barrier(m, z_end, sgn, y0, y1, width):
    """A fire barrier across a carrier's end (the roller shutter, sgn +1 at the +Z end): a panel hanging from a hinge
    under the deck above, that swings up inwards to lie under it while the shuttle loads (hinge-x, +90 at the +Z end)."""
    c = m.child(f"hinge-x{'+' if sgn > 0 else '-'}90", (0.0, y1, z_end - sgn * 0.12))
    c.box("paint_grey", -width / 2, width / 2, -(y1 - y0) + 0.02, 0.0, -0.03, 0.03)
    for k in range(1, int((y1 - y0) / 0.35)):  # the shutter's slats
        c.box("paint_silver", -width / 2 + 0.05, width / 2 - 0.05, -k * 0.35 - 0.02, -k * 0.35 + 0.02, -0.04, 0.04)


def ct_shell(m, L, floor_y, liv, *, upper=None, windows=(), portal=True, H=CT_H, W=CT_W, gaps=()):
    """A shuttle wagon's body: two thin side walls of fluted stainless steel, the floor(s), the roof, and a portal
    frame at each end around the open end; `windows` (y0, y1) rows of small windows; liv: body, roof, bands; `gaps`
    (z0, z1) where the bands stop for a doorway. Outwards from the wall: its ribs 10 mm, the bands 20 mm, the glass
    30 mm, so no two faces lie together."""
    hl = L / 2
    z0, z1 = -hl + 0.15, hl - 0.15
    x = W / 2
    for sx in (-1, 1):
        m.box(liv["body"], *sorted((sx * x, sx * (x - CT_WALL))), floor_y - 0.25, CT_CEIL, z0, z1)
        for k in range(1, int(L / 1.3)):  # the fluting: shallow vertical ribs
            zz = z0 + k * (z1 - z0) / int(L / 1.3)
            m.box(liv["body"], *sorted((sx * x, sx * (x + 0.01))), floor_y + 0.1, CT_CEIL - 0.1, zz - 0.03, zz + 0.03)
    m.box("paint_black", -x + 0.3, x - 0.3, floor_y - 0.55, floor_y - 0.12, z0 + 0.8, z1 - 0.8)  # underframe
    m.box("paint_grey", -x + CT_WALL, x - CT_WALL, floor_y - 0.12, floor_y, z0, z1)  # the deck
    if upper:
        m.box("paint_grey", -x + CT_WALL, x - CT_WALL, upper - 0.2, upper, z0, z1)
    m.taper(liv.get("roof", "paint_grey"), W, W - 0.5, CT_CEIL, H, z0, z1, z0 + 0.1, z1 - 0.1)
    if portal:
        for zz in (z0, z1):
            for sx in (-1, 1):  # the end posts and the lintel over each deck
                m.box(liv["body"], *sorted((sx * (x - 0.04), sx * (x - 0.17))), floor_y, CT_CEIL - 0.02, zz - 0.1, zz + 0.1)
            m.box(liv["body"], -x + 0.04, x - 0.04, CT_CEIL - 0.12, CT_CEIL - 0.02, zz - 0.1, zz + 0.1)
    spans = [(z0 + 0.1, z1 - 0.1)]
    for a, b in gaps:
        spans = [piece for s0, s1 in spans for piece in ((s0, min(s1, a)), (max(s0, b), s1)) if piece[1] - piece[0] > 0.05]
    for b0, b1, mat in liv.get("bands", []):
        for a, b in spans:
            side_boxes(m, mat, W + 0.04, b0, b1, a, b, proud=0.01)
    for y0, y1 in windows:
        n = int((z1 - z0 - 2.0) / 2.6)
        for k in range(n):
            zc = z0 + 1.0 + (k + 0.5) * (z1 - z0 - 2.0) / n
            side_boxes(m, "glass", W + 0.06, y0, y1, zc - 0.35, zc + 0.35, proud=0.015)


def ct_layer(m, mat, W, layer, y0, y1, z0, z1):
    """A panel on both sides of a coach whose body's sides are 30 mm inside W/2, in one of the layers outwards from
    them, so no two faces lie together (#1196): 1 stripes 22 mm in, 2 the window band 14 mm in, 3 glass 6 mm in; the
    door leaves (ct_doors, just outside W/2) lie outside them all."""
    outer = {1: 0.022, 2: 0.014, 3: 0.006}[layer]
    side_boxes(m, mat, W - 2 * outer, y0, y1, z0, z1, proud=0.002 if layer == 1 else 0.003)


def ct_doors(m, W, zs, width, y0, y1, leaf):
    """Double sliding doors on both sides of a coach built of ct_layer's layers: the dark doorway reaching 10 mm
    inside W/2, over the stripes and bands; two leaves (door-z, door+z) 1-7 mm outside W/2, so clear of every layer
    as they slide apart by their own width at a platform, on its side; a window in each, to 14 mm out."""
    half = width / 2
    h = (y1 - y0) / 2
    x = W / 2
    for sx in (-1, 1):
        for z in zs:
            m.box("paint_black", *sorted((sx * (x - 0.04), sx * (x - 0.01))), y0, y1, z - half, z + half)
            for sz, name in ((-1, "door-z"), (1, "door+z")):
                c = m.child(name, (sx * x, (y0 + y1) / 2, z + sz * half / 2))
                c.box(leaf, *sorted((sx * 0.001, sx * 0.007)), -h, h, -half / 2, half / 2)
                c.box("glass", *sorted((sx * 0.004, sx * 0.014)), -h + 0.15 + 0.6, h - 0.15, -half / 2 + 0.07, half / 2 - 0.07)


def ct_wagon_bogies(m, L, r=0.46, inset=2.6, base=2.5):
    for zs in (-1, 1):
        bogie_at(m, zs * (L / 2 - inset), STANDARD, r, base)
    for zs in (-1, 1):  # the couplings between the wagons
        m.box("paint_black", -0.25, 0.25, 0.75, 1.05, *sorted((zs * (L / 2 - 0.3), zs * L / 2)))


CT_PAX = dict(body="livery_stainless", roof="paint_grey", bands=[(1.6, 1.75, "ct_blue"), (1.78, 1.84, "ct_green")])


def ct_dd_carrier(L, facing=1):
    """A double-deck carrier of the passenger shuttle: cars on two decks, four a deck (load parts filled from the
    front, both decks together), a fire barrier at each end of each deck."""
    def build(m):
        ct_shell(m, L, CT_FLOOR, CT_PAX, upper=CT_UPPER, windows=[(CT_FLOOR + 0.9, CT_FLOOR + 1.4), (CT_UPPER + 0.9, CT_UPPER + 1.4)])
        for sgn in (-1, 1):
            for y0, y1 in ((CT_FLOOR, CT_UPPER - 0.2), (CT_UPPER, CT_CEIL)):
                ct_barrier(m, sgn * L / 2, sgn, y0, y1, CT_W - 2 * CT_WALL - 0.1)
        slots = [L / 2 - 2.6 - 2.15 - k * 4.75 for k in range(4)]  # the cars' middles, front first, clear of the barriers
        n = 0
        for k, zc in enumerate(slots):
            for deck in (CT_FLOOR, CT_UPPER):
                n += 1
                z = zc * facing
                ct_road_car(ct_load(m, n * 100 / 8, (0.0, deck, z)), CT_CAR_PAINTS[(n * 5 + k) % len(CT_CAR_PAINTS)], facing)
        ct_wagon_bogies(m, L)
    return build


def ct_sd_carrier(L, facing=1):
    """A single-deck carrier of the passenger shuttle: a coach in the middle and a car or van ahead of it and behind it
    (load parts, from the front), a fire barrier at each end."""
    def build(m):
        ct_shell(m, L, CT_FLOOR, CT_PAX, windows=[(CT_FLOOR + 1.6, CT_FLOOR + 2.3)])
        for sgn in (-1, 1):
            ct_barrier(m, sgn * L / 2, sgn, CT_FLOOR, CT_CEIL, CT_W - 2 * CT_WALL - 0.1)
        front, middle, back = L / 2 - 4.75, 0.0, -(L / 2 - 4.75)
        ct_road_car(ct_load(m, 33, (0.0, CT_FLOOR, front * facing)), "paint_silver", facing, L=4.8, W=1.9, H=1.9)
        ct_road_coach(ct_load(m, 67, (0.0, CT_FLOOR, middle)), "paint_white" if facing > 0 else "livery_light_blue", facing)
        ct_road_car(ct_load(m, 100, (0.0, CT_FLOOR, back * facing)), "red_paint", facing)
        ct_wagon_bogies(m, L)
    return build


def ct_bridge_plate(m, sx, zc, length, y):
    """A bridging plate stowed upright inside a loader's doorway, that folds down outwards over the gap to the
    platform while the shuttle loads (hinge-z90, on the platform's side only)."""
    c = m.child("hinge-z90", (sx * (CT_W / 2 - CT_WALL - 0.02), y, zc))
    c.box("steel", *sorted((0.0, -sx * 0.04)), 0.0, 1.1, -length / 2, length / 2)
    for k in range(int(length / 0.6)):  # the plate's treads
        zz = -length / 2 + (k + 0.5) * length / int(length / 0.6)
        c.box("paint_black", *sorted((-sx * 0.02, -sx * 0.052)), 0.05, 1.05, zz - 0.03, zz + 0.03)


def ct_loader_door(m, sx, z0, z1, y0, y1, slide, liv):
    """A loader's large sliding side door, one leaf from z0 to z1 that slides `slide` (+1 towards +Z) along the
    outside by its own length; the doorway behind it."""
    x = CT_W / 2
    m.box("paint_black", *sorted((sx * (x - CT_WALL - 0.01), sx * (x + 0.017))), y0, y1, z0, z1)  # the doorway, between the ribs and the leaf
    name = "door+z" if slide > 0 else "door-z"
    c = m.child(name, (sx * x, (y0 + y1) / 2, (z0 + z1) / 2))
    h = (y1 - y0) / 2
    # Outside the wall's ribs and bands (20 mm), so it slides over them: the leaf 22-30 mm out, its ribs to 40 mm,
    # its blue strip to 50 mm.
    c.box(liv["body"], *sorted((sx * 0.022, sx * 0.03)), -h, h, -(z1 - z0) / 2, (z1 - z0) / 2)
    for k in range(1, int((z1 - z0) / 1.3)):
        zz = -(z1 - z0) / 2 + k * (z1 - z0) / int((z1 - z0) / 1.3)
        c.box(liv["body"], *sorted((sx * 0.03, sx * 0.04)), -h + 0.1, h - 0.1, zz - 0.03, zz + 0.03)
    c.box("ct_blue", *sorted((sx * 0.03, sx * 0.05)), -h + 0.6, -h + 0.75, -(z1 - z0) / 2 + 0.05, (z1 - z0) / 2 - 0.05)


def ct_loader(L, double):
    """A loader wagon of the passenger shuttle, at each end of each half: the cars drive in and out through it.
    Double-deck: two 6 m sliding doors a side, one onto the lower deck and one onto the ramp up to the upper deck
    inside, a bridging plate behind each. Single-deck: a 10 m opening a side, its two leaves sliding apart, and a hood over its outer end (-Z) that
    lifts for coaches (hinge-x)."""
    def build(m):
        hl = L / 2
        if double:
            # The ramp up to the upper deck over the back half, and the upper deck over the front half.
            run0, run1 = -hl + 1.5, -1.5
            loft(m, "paint_grey", run0, CT_W - 2 * CT_WALL - 0.1, CT_FLOOR, CT_FLOOR + 0.1, run1, CT_W - 2 * CT_WALL - 0.1, CT_UPPER - 0.1, CT_UPPER)
            m.box("paint_grey", -CT_W / 2 + CT_WALL, CT_W / 2 - CT_WALL, CT_UPPER - 0.2, CT_UPPER, run1, hl - 0.15)
            doors = [(-7.0, -1.0, -1), (1.0, 7.0, 1)]
        else:
            doors = [(-5.0, 0.0, -1), (0.0, 5.0, 1)]  # a long opening, its two leaves sliding apart
            # The hood over the outer end: a roof panel hinged at the roof's edge, lifting while it loads.
            c = m.child("hinge-x-70", (0.0, CT_CEIL, -hl + 2.4))
            c.box("livery_stainless", -CT_W / 2 + 0.1, CT_W / 2 - 0.1, -0.05, 0.08, -2.25, 0.0)
            c.box("ct_blue", -CT_W / 2 + 0.1, CT_W / 2 - 0.1, -0.06, -0.04, -2.2, -0.05)
        ct_shell(m, L, CT_FLOOR, CT_PAX, upper=None, windows=[(CT_FLOOR + 2.6, CT_FLOOR + 3.1)] if double else [],
                 gaps=[(z0, z1) for z0, z1, _ in doors])
        for sx in (-1, 1):
            for z0, z1, slide in doors:
                ct_loader_door(m, sx, z0, z1, CT_FLOOR, CT_FLOOR + 2.4 if double else CT_FLOOR + 4.1, slide, CT_PAX)
                ct_bridge_plate(m, sx, (z0 + z1) / 2, z1 - z0 - 0.4, CT_FLOOR)
        ct_wagon_bogies(m, L)
    return build


def ct_hgv_carrier(kind, facing=1, L=20.0):
    """A carrier wagon of the lorry shuttle, one lorry on it (a load part), its cab towards the front:
    breda, lattice sides that carry the load and a roof; arbel, side frames and four roof sections ("pagodas");
    arbel-open, the roof over the lorry's cab only (from 2008); wbn, a low open roadway between raised walkways."""
    def build(m):
        hl = L / 2
        deck = 1.05
        z0, z1 = -hl + 0.2, hl - 0.2
        x = CT_W / 2
        m.box("paint_black", -x + 0.3, x - 0.3, deck - 0.45, deck - 0.1, z0 + 0.5, z1 - 0.5)
        m.box("paint_grey", -1.4, 1.4, deck - 0.1, deck, z0, z1)  # the roadway
        frame = "paint_grey" if kind != "breda" else "livery_stainless"
        if kind == "wbn":
            for sx in (-1, 1):
                m.box("paint_grey", *sorted((sx * 1.4, sx * (x - 0.05))), deck, deck + 0.55, z0, z1)  # the raised walkway
                for k in range(9):
                    zz = z0 + 0.2 + k * (z1 - z0 - 0.4) / 8
                    m.box("ct_yellow", *sorted((sx * (x - 0.1), sx * (x - 0.05))), deck + 0.55, deck + 1.65, zz - 0.04, zz + 0.04)
                m.box("ct_yellow", *sorted((sx * (x - 0.1), sx * (x - 0.05))), deck + 1.55, deck + 1.65, z0, z1)
            top = None
        else:
            top = 5.35
            for sx in (-1, 1):
                m.box(frame, *sorted((sx * 1.4, sx * (x - 0.12))), deck, deck + 0.3, z0, z1)  # the walkway in the side frame
                m.box(frame, *sorted((sx * (x - 0.12), sx * x)), deck - 0.3, deck + 0.5, z0, z1)  # bottom chord
                m.box(frame, *sorted((sx * (x - 0.12), sx * x)), top - 0.25, top - 0.05, z0, z1)  # top chord
                posts = 8
                for k in range(posts + 1):
                    zz = z0 + k * (z1 - z0) / posts
                    m.box(frame, *sorted((sx * (x - 0.12), sx * x)), deck + 0.5, top - 0.25, zz - 0.08, zz + 0.08)
                if kind == "breda":  # the lattice: diagonals between the posts
                    for k in range(posts):
                        za, zb = z0 + k * (z1 - z0) / posts, z0 + (k + 1) * (z1 - z0) / posts
                        a, b = (za, zb) if k % 2 == 0 else (zb, za)
                        m.beam(frame, (sx * (x - 0.06), deck + 0.5, a), (sx * (x - 0.06), top - 0.25, b), 0.08)
            if kind == "breda":
                m.taper("livery_stainless", CT_W, CT_W - 0.3, top - 0.05, top + 0.1, z0, z1, z0 + 0.05, z1 - 0.05)
            elif kind == "arbel":
                for k in range(4):
                    a = z0 + 0.15 + k * (z1 - z0) / 4
                    m.taper("paint_grey", CT_W, CT_W - 0.4, top - 0.05, top + 0.12, a, a + (z1 - z0) / 4 - 0.3, a + 0.1, a + (z1 - z0) / 4 - 0.4)
            elif kind == "arbel-open":
                a, b = sorted((facing * (z1 - 0.1), facing * (z1 - 4.0)))
                m.taper("paint_grey", CT_W, CT_W - 0.4, top - 0.05, top + 0.12, a, b, a + 0.1, b - 0.1)
        cab, box = CT_LORRIES[(len(kind) + (facing > 0)) % len(CT_LORRIES)]
        ct_lorry(ct_load(m, 100, (0.0, deck, 0.6 * facing)), cab, box, facing)
        ct_wagon_bogies(m, L, inset=2.2)
    return build


def ct_hgv_loader(L):
    """A loader wagon of the lorry shuttle: a low flat deck the lorries drive across from the platform, with a side
    flap along each side that folds down onto the platform's edge (hinge-z90, platform side) and four propping jacks
    that come down to steady it (door-y), while the shuttle loads."""
    def build(m):
        hl = L / 2
        deck = 1.05
        x = CT_W / 2
        m.box("paint_black", -x + 0.3, x - 0.3, deck - 0.5, deck - 0.1, -hl + 0.8, hl - 0.8)
        m.box("paint_grey", -x + 0.05, x - 0.05, deck - 0.1, deck, -hl + 0.2, hl - 0.2)
        for sx in (-1, 1):
            # Short fixed side walls at the ends, and the flap between them.
            for a, b in ((-hl + 0.2, -hl + 2.4), (hl - 2.4, hl - 0.2)):
                m.box("ct_yellow", *sorted((sx * (x - 0.06), sx * x)), deck, deck + 1.1, a, b)
            c = m.child("hinge-z90", (sx * (x - 0.03), deck, 0.0))
            c.box("paint_grey", *sorted((sx * 0.03, -sx * 0.03)), 0.0, 1.05, -hl + 2.45, hl - 2.45)
            for k in range(1, 12):
                zz = -hl + 2.45 + k * (L - 4.9) / 12
                c.box("ct_yellow", *sorted((sx * 0.03, sx * 0.045)), 0.05, 1.0, zz - 0.05, zz + 0.05)
            for zz in (-hl + 3.3, hl - 3.3):  # the propping jacks, under the deck's edge
                j = m.child("door-y", (sx * (x - 0.35), deck - 0.55, zz))
                j.box("paint_black", -0.12, 0.12, -0.25, 0.25, -0.12, 0.12)
                j.box("ct_yellow", -0.2, 0.2, -0.27, -0.23, -0.2, 0.2)
        ct_wagon_bogies(m, L, inset=2.4)
    return build


def ct_club_car(L=25.72, W=2.95, H=4.05):
    """The club car (amenity coach) at the head of a lorry shuttle, where the drivers ride: seats, a bar and the
    train chief's post; two doors a side at its ends, and a door in each end for walking along the train."""
    def build(m):
        hl = L / 2
        floor = 1.2
        bw = W - 0.06
        zr, zf = -hl + 0.15, hl - 0.15
        m.box("paint_black", -bw / 2 + 0.25, bw / 2 - 0.25, 0.7, floor, zr + 3.2, zf - 3.2)
        m.box("paint_white", -bw / 2, bw / 2, floor, H - 0.35, zr, zf)
        m.taper("paint_grey", bw, bw - 0.8, H - 0.35, H, zr, zf, zr + 0.15, zf - 0.15)
        doors = [zf - 1.2, zr + 1.2]
        ct_layer(m, "ct_blue", W, 1, floor, floor + 0.7, zr + 0.05, zf - 0.05)
        ct_layer(m, "ct_green", W, 1, floor + 0.78, floor + 0.86, zr + 0.05, zf - 0.05)
        w0, w1 = zr + 2.6, zf - 2.6
        ct_layer(m, "ct_blue", W, 2, floor + 0.95, floor + 1.95, w0, w1)
        n = int((w1 - w0) / 1.8)
        for k in range(n):
            a = w0 + k * (w1 - w0) / n
            ct_layer(m, "glass", W, 3, floor + 1.05, floor + 1.85, a + 0.12, a + (w1 - w0) / n - 0.12)
        ct_doors(m, W, doors, 0.9, floor, floor + 2.0, "paint_white")
        for e, sgn in ((zr, -1), (zf, 1)):
            m.box("paint_black", -0.45, 0.45, floor + 0.1, floor + 2.05, *sorted((e, e + sgn * 0.02)))  # the end doors
            m.box("rubber", -0.7, 0.7, floor, floor + 2.3, *sorted((e + sgn * 0.02, e + sgn * 0.15)))
        for zs in (-1, 1):
            bogie_at(m, zs * (hl - 3.0), STANDARD, 0.46, 2.5)
    return build


# The Class 9 (Brush/ABB, 1993-2002; rebuilt to 7 MW 2004-2012): 22 m, 2.97 m wide, 4.19 m high, six axles on three
# bogies (Bo'Bo'Bo', 1250 mm wheels), 132 t; one streamlined cab with no side windows (against the flicker of the
# tunnel's segments), two pantographs; one at each end of every shuttle. Livery (VISUAL): white, a dark blue skirt
# and a green line.

CT_9 = dict(body="paint_white", roof="paint_grey", front="paint_white", lower="ct_blue", line="ct_green")


def ct_class9(m, liv=CT_9):
    L, W, H = 22.0, 2.97, 3.9
    hl = L / 2
    floor = 1.3
    nose = 2.6
    zf = hl - 0.35 - nose
    zr = -hl + 0.35
    bw = W - 0.04
    m.box("paint_black", -bw / 2 + 0.2, bw / 2 - 0.2, 0.85, floor, zr + 0.4, zf)
    m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.3, zr, zf)
    m.taper(liv["roof"], bw, bw - 0.7, H - 0.3, H, zr, zf, zr + 0.1, zf - 0.1)
    side_boxes(m, liv["lower"], W, floor, floor + 0.75, zr + 0.05, zf - 0.05, proud=0.004)
    side_boxes(m, liv["line"], W, floor + 0.8, floor + 0.9, zr + 0.05, zf - 0.05, proud=0.004)
    side_boxes(m, "paint_grey", W, floor + 1.4, H - 0.7, zr + 2.0, zf - 3.5, proud=0.004)  # louvres
    # The nose: raked below a big windscreen, blue under it.
    loft(m, liv["lower"], zf, bw, 0.85, floor + 0.9, hl - 0.35, bw - 0.4, 0.85, floor + 0.55)
    loft(m, liv["front"], zf, bw, floor + 0.9, H - 0.3, zf + nose * 0.85, bw - 0.4, floor + 0.55, floor + 1.25)
    loft(m, "glass", zf + 0.05, bw - 0.5, floor + 1.55, H - 0.4, zf + nose * 0.6, bw - 0.8, floor + 1.35, floor + 1.85, )
    m.taper(liv["roof"], bw, bw - 0.7, H - 0.3, H, zf, zf + 0.3, zf, zf + 0.2)
    for sx in (-1, 1):
        head = m.child("headlight+z", (sx * 0.95, 1.55, hl - 0.33))
        head.box("light_head", -0.09, 0.09, -0.07, 0.07, -0.004, 0.006)
        tail = m.child("taillight+z", (sx * 0.62, 1.55, hl - 0.33))
        tail.box("light_tail", -0.06, 0.06, -0.06, 0.06, -0.004, 0.006)
    m.box("paint_black", -0.35, 0.35, 0.8, 1.2, hl - 0.35, hl)  # the UIC coupling
    # The blunt back end, coupled to the loader: a door and the high coupling.
    m.box("paint_black", -0.5, 0.5, floor + 0.2, floor + 2.1, zr - 0.02, zr)
    m.box("paint_black", -0.3, 0.3, 0.9, 1.3, -hl, zr)
    for z in (-7.2, 0.0, 7.2):
        bogie_at(m, z, STANDARD, 0.625, 2.8)
    pantographs(m, [-6.0, 2.5], H, H + 0.75)


# Eurostar Class 373 (GEC-Alsthom, 1993-1996): two power cars of 22.15 m and two half-sets of nine articulated
# coaches, the end coaches 21.845 m and the others 18.70 m on shared bogies (the 16-car North of London sets seven),
# 2.81 m wide, 3.8 m high; 25 kV, 3 kV DC, 1.5 kV DC and, until 2007, 750 V DC third rail through shoes on the power
# cars' bogies; 300 km/h. Liveries (VISUAL): white with a dark blue roof line and nose and a yellow stripe (1994);
# steel blue and grey with yellow (the e300 refurbishment, 2015).

CT_373 = dict(body="paint_white", roof="ct_blue", nose="ct_blue", band="ct_yellow", window="ct_blue", under="paint_grey")
CT_E300 = dict(body="ct_light_grey", roof="ct_steel_blue", nose="ct_steel_blue", band="ct_yellow", window="ct_steel_blue", under="ct_dark_grey")


def ct_373_power(liv, shoes):
    def build(m):
        L, W, H = 22.15, 2.81, 3.8
        hl = L / 2
        floor = 1.15
        nose = 5.5
        zf = hl - nose
        zr = -hl + 0.3
        bw = W - 0.06
        m.box(liv["under"], -bw / 2 + 0.2, bw / 2 - 0.2, 0.7, floor, zr + 0.5, zf)
        m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.35, zr, zf)
        m.taper(liv["roof"], bw, bw - 0.8, H - 0.35, H, zr, zf, zr + 0.1, zf - 0.1)
        ct_layer(m, liv["roof"], W, 1, H - 0.9, H - 0.35, zr + 0.05, zf - 0.05)  # the dark roof line
        ct_layer(m, liv["band"], W, 1, floor + 0.55, floor + 0.7, zr + 0.05, zf - 0.05)
        ct_layer(m, "paint_grey", W, 2, floor + 1.1, H - 1.1, zr + 3.0, zf - 4.0)  # grilles
        secs = [(0.0, bw, floor - 0.3, H), (0.35, bw * 0.95, floor - 0.3, H - 0.5), (0.65, bw * 0.8, floor - 0.25, floor + 1.4),
                (0.88, bw * 0.55, floor - 0.2, floor + 0.85), (1.0, bw * 0.25, floor - 0.1, floor + 0.45)]
        for i in range(len(secs) - 1):
            t0, w0, a0, b0 = secs[i]
            t1, w1, a1, b1 = secs[i + 1]
            loft(m, liv["body"] if i == 0 else liv["nose"], zf + nose * t0, w0, a0, b0, zf + nose * t1, w1, a1, b1)
        loft(m, "glass", zf + nose * 0.08, bw * 0.72, H - 0.55, H - 0.12, zf + nose * 0.36, bw * 0.6, H - 0.95, H - 0.55)
        loft(m, liv["band"], zf - 0.01, bw + 0.01, floor + 0.55, floor + 0.7, zf + nose * 0.5, bw * 0.86, floor + 0.35, floor + 0.5)
        for sx in (-1, 1):
            head = m.child("headlight+z", (sx * 0.55, floor + 0.15, hl - 0.75))
            head.box("light_head", -0.08, 0.08, -0.05, 0.05, -0.004, 0.006)
            tail = m.child("taillight+z", (sx * 0.35, floor + 0.15, hl - 0.6))
            tail.box("light_tail", -0.05, 0.05, -0.04, 0.04, -0.004, 0.006)
        m.box("rubber", -0.8, 0.8, floor, H - 0.5, -hl, zr)  # the bellows to the first coach
        for z in (zf - 2.5, zr + 3.0):
            bogie_at(m, z, STANDARD, 0.46, 3.0)
            if shoes:
                shoe(m, z, W, STANDARD)
        pantographs(m, [zr + 3.5, zr + 6.5], H, H + 0.75)
    return build


def ct_373_coach(L, liv, end):
    """A Class 373 coach: articulated on bogies shared with the next coach; an end coach (next to the power car)
    has its own bogie at its +Z end. One door a side at its -Z end."""
    def build(m):
        W, H = 2.81, 3.8
        hl = L / 2
        floor = 1.15
        bw = W - 0.06
        zr, zf = -hl + 0.15, hl - 0.15
        m.box(liv["under"], -bw / 2 + 0.2, bw / 2 - 0.2, 0.7, floor, zr + 1.8, zf - 1.8)
        m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.35, zr, zf)
        m.taper(liv["roof"], bw, bw - 0.8, H - 0.35, H, zr, zf, zr + 0.1, zf - 0.1)
        ct_layer(m, liv["roof"], W, 1, H - 0.9, H - 0.35, zr + 0.05, zf - 0.05)
        ct_layer(m, liv["band"], W, 1, floor + 0.55, floor + 0.7, zr + 0.05, zf - 0.05)
        dz = zr + 1.3
        ct_layer(m, liv["window"], W, 2, floor + 0.85, floor + 1.75, dz + 1.0, zf - 0.6)
        n = int((zf - 0.6 - dz - 1.0) / 1.9)
        for k in range(n):
            a = dz + 1.0 + k * (zf - 0.6 - dz - 1.0) / n
            ct_layer(m, "glass", W, 3, floor + 0.95, floor + 1.65, a + 0.15, a + (zf - 0.6 - dz - 1.0) / n - 0.15)
        ct_doors(m, W, [dz], 0.9, floor, floor + 2.0, liv["body"])
        for e, sgn in ((zr, -1), (zf, 1)):
            m.box("rubber", -0.85, 0.85, floor, H - 0.5, *sorted((e, e + sgn * 0.15)))
        if end:
            art_half_bogie(m, -hl, -1, STANDARD, 0.46, 3.0)
            bogie_at(m, hl - 2.6, STANDARD, 0.46, 3.0)
        else:
            art_half_bogie(m, -hl, -1, STANDARD, 0.46, 3.0)
            art_half_bogie(m, hl, 1, STANDARD, 0.46, 3.0)
    return build


# Eurostar Class 374 (Siemens Velaro, e320, 2015 on): sixteen cars, the end cars 25.7 m and the others 24.2 m (24.7 m
# here, with their gangways, so the train makes its 398.92 m), 2.95 m wide, 3.89 m high (E: the Velaro D's); 25 kV,
# 1.5 kV DC and 3 kV DC; eight motor cars; 320 km/h. Livery (VISUAL): steel blue and grey with yellow.

CT_E320 = dict(body="ct_light_grey", roof="ct_steel_blue", nose="ct_steel_blue", band="ct_yellow", window="ct_steel_blue", under="ct_dark_grey")


def ct_374_car(L, cab, pan=None, liv=CT_E320):
    def build(m):
        W, H = 2.95, 3.89
        hl = L / 2
        floor = 1.2
        bw = W - 0.06
        nose = 6.0 if cab else 0.0
        zf = hl - nose if cab else hl - 0.2
        zr = -hl + 0.2
        m.box(liv["under"], -bw / 2 + 0.15, bw / 2 - 0.15, 0.6, floor, zr + 0.4, zf - 0.4)
        m.box(liv["body"], -bw / 2, bw / 2, floor, H - 0.4, zr, zf)
        m.taper(liv["body"], bw, bw - 0.9, H - 0.4, H, zr, zf, zr + 0.1, zf - 0.1)
        w0, w1 = zr + 1.9, zf - (1.9 if not cab else 3.5)  # clear of the door leaves, open or shut
        ct_layer(m, liv["window"], W, 2, floor + 0.75, floor + 1.7, w0, w1)
        ct_layer(m, liv["band"], W, 1, floor + 0.5, floor + 0.6, zr + 0.05, zf - 0.05)
        ct_layer(m, liv["roof"], W, 1, H - 0.75, H - 0.45, zr + 0.05, zf - 0.05)
        n = int((w1 - w0) / 1.9)
        for k in range(n):
            a = w0 + k * (w1 - w0) / n
            ct_layer(m, "glass", W, 3, floor + 0.85, floor + 1.6, a + 0.12, a + (w1 - w0) / n - 0.12)
        doors = [zr + 0.9] + ([zf - 1.0] if not cab else [zf - 2.3])
        ct_doors(m, W, doors, 0.9, floor, floor + 2.0, liv["body"])
        m.box("rubber", -0.85, 0.85, floor, H - 0.5, -hl, zr)
        if not cab:
            m.box("rubber", -0.85, 0.85, floor, H - 0.5, zf, hl)
        else:
            secs = [(0.0, bw, floor - 0.5, H), (0.3, bw * 0.96, floor - 0.5, H - 0.55), (0.6, bw * 0.84, floor - 0.45, floor + 1.45),
                    (0.85, bw * 0.6, floor - 0.35, floor + 0.85), (1.0, bw * 0.28, floor - 0.2, floor + 0.4)]
            for i in range(len(secs) - 1):
                t0, w0_, a0, b0 = secs[i]
                t1, w1_, a1, b1 = secs[i + 1]
                loft(m, liv["body"] if i == 0 else liv["nose"], zf + nose * t0, w0_, a0, b0, zf + nose * t1, w1_, a1, b1)
            loft(m, "glass", zf + nose * 0.06, bw * 0.75, H - 0.62, H - 0.15, zf + nose * 0.33, bw * 0.62, H - 1.05, H - 0.62)
            loft(m, liv["band"], zf - 0.01, bw + 0.01, floor + 0.5, floor + 0.6, zf + nose * 0.55, bw * 0.84, floor + 0.3, floor + 0.4)
            for sx in (-1, 1):
                head = m.child("headlight+z", (sx * 0.6, floor + 0.05, hl - 1.2))
                head.box("light_head", -0.1, 0.1, -0.05, 0.05, -0.004, 0.006)
                tail = m.child("taillight+z", (sx * 0.38, floor + 0.05, hl - 1.05))
                tail.box("light_tail", -0.05, 0.05, -0.04, 0.04, -0.004, 0.006)
        for z in (zf - (2.8 if not cab else 2.3), zr + 2.8):
            bogie_at(m, z, STANDARD, 0.46, 2.5)
        if pan is not None:
            pantograph(m, pan, H, H + 0.75)
    return build


def ct_megafret(boxes):
    """A Megafret twin low-floor container wagon (Sffggmrrss): two 16.1 m platforms on three bogies of small wheels,
    the deck 825 mm over the rails so 9 ft 6 in boxes clear the tunnel; 36.44 m over the buffers."""
    def build(m):
        L = 36.44
        hl = L / 2
        deck = 0.825
        sections = twin_wagon(m, hl - 1.9, STANDARD, 0.365)  # each platform turns over the middle bogie (#1341)
        for s, zs in zip(sections, (1, -1)):
            a, b = sorted((zs * 0.4, zs * (hl - 0.9)))
            s.box("ct_dark_grey", -1.3, 1.3, deck - 0.3, deck, a, b)
            for sx in (-1, 1):
                s.box("ct_dark_grey", *sorted((sx * 1.3, sx * 1.4)), deck - 0.5, deck + 0.05, a, b)
            ends_gear(s, L, BUFFERS, (zs,))
        for s, zs, (length, h, mat), share in zip(sections, (1, -1), boxes, slot_shares(len(boxes))):  # a box on each platform, each a load node (#944)
            zc = zs * (hl / 2 + 0.2)
            s.child(f"load-{share}", (0.0, 0.0, 0.0)).box(mat, -1.22, 1.22, deck, deck + h, zc - length / 2, zc + length / 2)
    return build


def ct_flat(L, W, deck, boxes, r=0.42, inset=2.5):
    """A container flat (Multifret): the frame and its boxes, corner posts standing just outside each box's ends."""
    def build(m):
        underframe(m, L, W, deck, STANDARD, BUFFERS, inset=inset, r=r)
        z = sum(b[0] for b in boxes) / 2 + 0.1 * (len(boxes) - 1) / 2
        for (length, h, mat), share in zip(boxes, slot_shares(len(boxes))):  # each box a load node (#944)
            node = m.child(f"load-{share}", (0.0, 0.0, 0.0))
            node.box(mat, -1.22, 1.22, deck, deck + h, z - length, z)
            for zz in (z - length - 0.06, z + 0.06):
                for sx in (-1, 1):
                    node.box("paint_black", sx * 1.22 - 0.05, sx * 1.22 + 0.05, deck, deck + h, zz - 0.05, zz + 0.05)
            z -= length + 0.1
    return build


def ct_works_flat(L=14.0):
    """A works wagon: a flat with low sides for rails, sleepers and tools in the tunnel's maintenance possessions."""
    def build(m):
        underframe(m, L, 2.8, 1.2, STANDARD, BUFFERS)
        for sx in (-1, 1):
            m.box("ct_yellow", *sorted((sx * 1.38, sx * 1.4)), 1.2, 1.7, -L / 2 + 0.9, L / 2 - 0.9)
        for zs in (-1, 1):
            m.box("ct_yellow", -1.4, 1.4, 1.2, 1.7, *sorted((zs * (L / 2 - 0.9), zs * (L / 2 - 0.92))))
        m.box("paint_grey", -1.0, 1.0, 1.2, 1.5, -3.0, 3.0)  # a load of rails
    return build


# --- The shuttles' figures ---------------------------------------------------
# Passenger shuttle (1994 on): locomotive, single-deck loader, twelve single-deck carriers, single-deck loader,
# double-deck loader, twelve double-deck carriers, double-deck loader, locomotive; 775 m (carriers 26 m, loaders
# 26.75 m E, so the train makes the sources' 775 m), 120 cars and 12 coaches. Its places are the people in the
# vehicles aboard (E: about 2.5 a car, 55 in a coach and its two cars), so the vehicles show as full as the train is.
# Lorry shuttles: locomotive, club car, loader, carriers, loader, carriers, loader, locomotive: the Breda (1994),
# Arbel (2000; its roof sections removed 2008-2012) and WBN (2017) generations, 15 or 16 carriers a half; their
# places are the club car's 52 seats for the drivers, so the lorries show as full as the club car is.

CT_PAX_CARRIER_DD, CT_PAX_CARRIER_SD = 26.0, 26.0
CT_PAX_LOADER = 26.75
SHUTTLE = dict(gauge=STANDARD, power=(AC25,), kind="intercity", boarding=6.0, brake=0.5, emergency=0.9, turn=300.0, grade=1.5,
               life_y=40, life_km=10_000_000, mdbf=150_000, max_units=1)


def ct_wagon_fig(seats, empty, gross, price, available, discontinued=None, doors=0):
    return dict(SHUTTLE, seats=seats, standing=0, crew=0, doors=doors, acc=0.0, power_kw=0.0, empty=empty, gross=gross,
                price=price, maint_km=0.3, maint_y=8_000, available=available, discontinued=discontinued)


def ct_shuttle(vid, name, description, formation, *, available, discontinued=None, kw, acc, per_km, price, units=None):
    add(CT, vid, name, description, "train", 140, ct_class9,
        **dict(SHUTTLE, seats=0, standing=0, crew=1, doors=0, cars=len(formation) + 2, end_cars=2, formation=tuple(formation),
               acc=acc, power_kw=kw, empty=132.0, gross=132.0, axles=6, primary="overhead_wire", per_km=per_km,
               price=price, maint_km=2.0, maint_y=80_000, noise=90, available=available, discontinued=discontinued))


# The cars of each half are listed front to back; the game draws the back half of a train turned round (#932), so
# the carriers there are authored facing -Z ("-b") and their vehicles still face the way the shuttle goes.
add(CT, "ct-pax-sd-loader", "Single-deck loader wagon, passenger shuttle",
    "A loader wagon at each end of a passenger shuttle's single-deck half: coaches and tall vehicles drive in through its "
    "long side door over a bridging plate, under the hood over its end.", "train", 140, ct_loader(CT_PAX_LOADER, False),
    **ct_wagon_fig(0, 60.0, 60.0, 2_200_000, "1994", doors=1))
add(CT, "ct-pax-dd-loader", "Double-deck loader wagon, passenger shuttle",
    "A loader wagon at each end of a passenger shuttle's double-deck half: two sliding doors a side, onto the lower deck "
    "and onto the ramp up to the upper deck, with bridging plates to the platform.", "train", 140, ct_loader(CT_PAX_LOADER, True),
    **ct_wagon_fig(0, 64.0, 64.0, 2_400_000, "1994", doors=2))
# The single-deck half leads and is drawn as built; the double-deck half is the train's back half, drawn turned
# round, so its carriers are authored facing -Z and their cars still face the way the shuttle goes.
add(CT, "ct-pax-sd-carrier", "Single-deck carrier wagon, passenger shuttle",
    "A tall single-deck wagon of a passenger shuttle's front half: a coach with a car or van ahead of it and behind it, "
    "fire barriers at its ends.", "train", 140, ct_sd_carrier(CT_PAX_CARRIER_SD, 1),
    **ct_wagon_fig(55, 63.0, 90.0, 2_000_000, "1994", doors=2), carries=("car", "coach", "car"))
add(CT, "ct-pax-dd-carrier", "Double-deck carrier wagon, passenger shuttle",
    "A double-deck wagon of a passenger shuttle's back half: cars on two decks, fire barriers at the ends of each.",
    "train", 140, ct_dd_carrier(CT_PAX_CARRIER_DD, -1), **ct_wagon_fig(20, 63.0, 76.0, 2_000_000, "1994", doors=2), carries=("car",) * 8)

ct_shuttle("ct-pax-shuttle", "Passenger shuttle for cars and coaches",
           "The car and coach shuttle through the Channel Tunnel (1994 on): a Class 9 locomotive at each end, a single-deck half for "
           "coaches and tall vehicles and a double-deck half for cars, 775 m, 140 km/h, 25 kV.",
           ["ct-pax-sd-loader"] + ["ct-pax-sd-carrier"] * 12 + ["ct-pax-sd-loader", "ct-pax-dd-loader"] + ["ct-pax-dd-carrier"] * 12
           + ["ct-pax-dd-loader"],
           available="1994", kw=11200, acc=0.35, per_km=120.0, price=60_000_000)

for kind, label, years in (("breda", "Breda", ("1994", "2020")), ("arbel", "Arbel, roofed", ("2000", "2012")),
                           ("arbel-open", "Arbel", ("2008", None)), ("wbn", "WBN", ("2017", None))):
    for suffix, facing, which in (("", 1, "front"), ("-b", -1, "back")):
        desc = {"breda": "lattice sides that carry the load, and a roof",
                "arbel": "side frames and four roof sections over the lorry",
                "arbel-open": "side frames and a short roof over the lorry's cab only, the other roof sections taken off",
                "wbn": "a low roadway between raised walkways, open to the sky"}[kind]
        add(CT, f"ct-hgv-carrier-{kind}{suffix}", f"Lorry carrier wagon ({label}){', back half' if facing < 0 else ''}",
            f"A 20 m carrier wagon of a lorry shuttle's {which} half, one lorry on it: {desc}.", "train", 140,
            ct_hgv_carrier(kind, facing), **ct_wagon_fig(0, 31.0, 75.0, 600_000, years[0], years[1]), carries=("lorry",))
add(CT, "ct-hgv-loader", "Lorry loader wagon", "A flat loader wagon of a lorry shuttle (1994 on): the lorries drive across it from the "
    "platform over side flaps that fold down onto the edge, propping jacks steadying it.", "train", 140, ct_hgv_loader(24.0),
    **ct_wagon_fig(0, 32.0, 32.0, 900_000, "1994"))
add(CT, "ct-hgv-loader-wbn", "Lorry loader wagon (WBN), end", "A WBN loader wagon at an end of a lorry shuttle (2017 on), 25.2 m: "
    "side flaps to the platform and propping jacks.", "train", 140, ct_hgv_loader(25.2), **ct_wagon_fig(0, 30.0, 30.0, 1_000_000, "2017"))
add(CT, "ct-hgv-loader-wbn-middle", "Lorry loader wagon (WBN), middle", "The WBN loader wagon in the middle of a lorry shuttle (2017 on), "
    "24.85 m, where the second line of lorries drives on.", "train", 140, ct_hgv_loader(24.85), **ct_wagon_fig(0, 30.0, 30.0, 1_000_000, "2017"))
add(CT, "ct-hgv-club-car", "Club car of the lorry shuttle", "The coach behind the leading locomotive of a lorry shuttle (1994 on), where "
    "the lorry drivers ride: 52 seats, a bar and the train chief's post.", "train", 140, ct_club_car(),
    **dict(ct_wagon_fig(52, 50.0, 55.0, 2_500_000, "1994", doors=2), crew=1))

for kind, label, n, loaders, years, kw in (("breda", "Breda", 14, ("ct-hgv-loader",) * 3, ("1994", "2020"), 11200),
                                          ("arbel", "Arbel, roofed", 15, ("ct-hgv-loader",) * 3, ("2000", "2012"), 11200),
                                          ("arbel-open", "Arbel", 15, ("ct-hgv-loader",) * 3, ("2008", None), 14000),
                                          ("wbn", "WBN", 16, ("ct-hgv-loader-wbn", "ct-hgv-loader-wbn-middle", "ct-hgv-loader-wbn"), ("2017", None), 14000)):
    formation = (["ct-hgv-club-car", loaders[0]] + [f"ct-hgv-carrier-{kind}"] * n + [loaders[1]] + [f"ct-hgv-carrier-{kind}-b"] * n
                 + [loaders[2]])
    ct_shuttle(f"ct-hgv-shuttle-{kind}", f"Lorry shuttle ({label})",
               f"The shuttle for lorries through the Channel Tunnel with {label} carrier wagons ({years[0]} on): a Class 9 locomotive at each "
               f"end, the club car for the drivers, and two halves of {n} carriers, each behind a loader, 140 km/h, 25 kV.",
               formation, available=years[0], discontinued=years[1], kw=kw, acc=0.25, per_km=140.0, price=40_000_000)

# --- Eurostar ------------------------------------------------------------------
for vid, name, liv, shoes, power, years in (
        ("ct-class373", "Eurostar Class 373, 1994 livery", CT_373, True, (AC25, DC3, DC15, DC750), ("1994", "2015")),
        ("ct-class373-e300", "Eurostar Class 373 (e300)", CT_E300, False, (AC25, DC3, DC15), ("2015", None))):
    coach_end, coach = f"{vid}-end-coach", f"{vid}-coach"
    add(CT, coach_end, f"{name}, end coach", "The coach next to a power car of the Class 373, 21.845 m, its outer bogie powered.", "train", 300,
        ct_373_coach(21.845, liv, True), seats=40, standing=0, crew=0, doors=1, boarding=3.0, gauge=STANDARD, power=power, kind="high_speed",
        empty=40.0, gross=44.0, turn=150.0, grade=0.0, price=1_800_000, life_y=30, life_km=15_000_000, maint_km=0.6, maint_y=18_000,
        available=years[0], discontinued=years[1], max_units=4, articulated=True)
    add(CT, coach, f"{name}, coach", "An articulated 18.7 m coach of the Class 373, on bogies shared with the next.", "train", 300,
        ct_373_coach(18.70, liv, False), seats=42, standing=0, crew=0, doors=1, boarding=3.0, gauge=STANDARD, power=power, kind="high_speed",
        empty=32.0, gross=36.0, turn=150.0, grade=0.0, price=1_500_000, life_y=30, life_km=15_000_000, maint_km=0.5, maint_y=15_000,
        available=years[0], discontinued=years[1], max_units=14, articulated=True)
    energy = dict(primary="overhead_wire", secondary="third_rail", s_km=40.0, s_range=0, powertrain="dual_mode") if shoes else dict(primary="overhead_wire")
    add(CT, vid, name,
        f"The Eurostar trains through the Channel Tunnel ({years[0]}{' to ' + years[1] if years[1] else ' on'}): two power cars and eighteen "
        f"articulated coaches, 394 m, 300 km/h, for 25 kV, 3 kV DC and 1.5 kV DC{' and, until 2007, 750 V DC third rail' if shoes else ''}.",
        "train", 300, ct_373_power(liv, shoes),
        seats=0, standing=0, crew=2, doors=0, boarding=3.0, gauge=STANDARD, power=power, kind="high_speed", cars=20, end_cars=2,
        formation=(coach_end,) + (coach,) * 7 + (coach_end, coach_end) + (coach,) * 7 + (coach_end,), acc=0.45, brake=0.6, emergency=1.0,
        power_kw=12200, empty=68.5, gross=68.5, turn=150.0, grade=3.5, per_km=50.0, price=8_000_000, life_y=30, life_km=15_000_000,
        maint_km=2.5, maint_y=60_000, mdbf=100_000, noise=92, available=years[0], discontinued=years[1], articulated=True, **energy)
add(CT, "ct-class373-nol", "Eurostar Class 373, North of London",
    "The shorter Class 373 sets for services north of London (1995 to 2014): two power cars and fourteen articulated coaches, 312 m; "
    "they ran from London to York and Leeds and in northern France instead.", "train", 300, ct_373_power(CT_373, True),
    seats=0, standing=0, crew=2, doors=0, boarding=3.0, gauge=STANDARD, power=(AC25, DC3, DC15, DC750), kind="high_speed", cars=16, end_cars=2,
    formation=("ct-class373-end-coach",) + ("ct-class373-coach",) * 5 + ("ct-class373-end-coach",) * 2 + ("ct-class373-coach",) * 5
    + ("ct-class373-end-coach",), acc=0.5, brake=0.6, emergency=1.0, power_kw=12200, empty=68.5, gross=68.5, turn=150.0, grade=3.5, per_km=45.0,
    price=7_000_000, life_y=30, life_km=15_000_000, maint_km=2.5, maint_y=60_000, mdbf=100_000, noise=92, available="1995", discontinued="2014",
    articulated=True, primary="overhead_wire", secondary="third_rail", s_km=36.0, s_range=0, powertrain="dual_mode")

E320_POWER = (AC25, DC15, DC3)
add(CT, "ct-class374-motor", "Eurostar Class 374 (e320), motor car", "A 24.2 m motor car of the Class 374, a pantograph on its roof.",
    "train", 320, ct_374_car(24.7, False, pan=-6.0), seats=60, standing=0, crew=0, doors=2, boarding=3.0, gauge=STANDARD, power=E320_POWER,
    kind="high_speed", empty=58.0, gross=63.0, turn=150.0, grade=0.0, price=2_800_000, life_y=30, life_km=15_000_000, maint_km=0.8,
    maint_y=20_000, available="2015", max_units=14)
add(CT, "ct-class374-trailer", "Eurostar Class 374 (e320), trailer car", "A 24.2 m trailer car of the Class 374.",
    "train", 320, ct_374_car(24.7, False), seats=60, standing=0, crew=0, doors=2, boarding=3.0, gauge=STANDARD, power=E320_POWER,
    kind="high_speed", empty=52.0, gross=57.0, turn=150.0, grade=0.0, price=2_400_000, life_y=30, life_km=15_000_000, maint_km=0.6,
    maint_y=18_000, available="2015", max_units=14)
add(CT, "ct-class374", "Eurostar Class 374 (e320)",
    "The sixteen-car Eurostar trains (2015 on): 400 m, 902 seats, 320 km/h, for 25 kV, 1.5 kV DC and 3 kV DC, eight of their cars motored.",
    "train", 320, ct_374_car(25.7, True), seats=42, standing=0, crew=2, doors=2, boarding=3.0, gauge=STANDARD, power=E320_POWER,
    kind="high_speed", cars=16, end_cars=2,
    formation=("ct-class374-trailer", "ct-class374-motor", "ct-class374-trailer", "ct-class374-trailer", "ct-class374-motor",
               "ct-class374-trailer", "ct-class374-motor", "ct-class374-motor", "ct-class374-trailer", "ct-class374-motor",
               "ct-class374-trailer", "ct-class374-trailer", "ct-class374-motor", "ct-class374-trailer"),
    acc=0.55, brake=0.7, emergency=1.1, power_kw=16000, empty=58.0, gross=62.0, turn=150.0, grade=3.5, primary="overhead_wire", per_km=55.0,
    price=4_000_000, life_y=30, life_km=15_000_000, maint_km=2.0, maint_y=50_000, mdbf=120_000, noise=90, available="2015")

# --- Through freight -------------------------------------------------------------
# The Class 92 (Brush/ABB, 1993-1996): 21.36 m, 2.64 m, 3.96 m, Co'Co', 126 t; 25 kV (5.04 MW) and 750 V DC third
# rail (4 MW), 140 km/h; the only locomotive in regular through freight. Liveries (VISUAL): two-tone grey with a dark
# blue roof (1994), a freight operator's red (2009 on, E). It hauls up to 1360 t alone, 1800 t with a second, in
# trains of at most 750 m (Eurotunnel's network statement).
for vid, name, liv, years in (("ct-class92", "Class 92 freight locomotive", dict(body="ct_light_grey", band="ct_dark_grey", front="ct_dark_grey", roof="ct_blue"), ("1994", None)),
                              ("ct-class92-red", "Class 92 freight locomotive, red", dict(body="ct_red", band="ct_dark_grey", front="ct_red", roof="paint_grey"), ("2009", None))):
    freight_loco(CT, vid, name, "The dual-voltage electric locomotive of the freight trains through the Channel Tunnel: 25 kV wires and 750 V DC third rail, "
                 "six axles, 5 MW, 140 km/h.",
                 box_loco(21.36, 2.64, 3.96, liv, STANDARD, BUFFERS, trucks=(3, 3), r=0.57, shoes=True),
                 speed=140, gauge=STANDARD, power=[AC25, DC750], kw=5040, mass=126.0, axles=6, per_km=26.0, train=(20, "ct-megafret"),
                 available=years[0], discontinued=years[1], secondary="third_rail", s_km=26.0, s_range=0, powertrain="dual_mode", price=4_500_000)
wagon(CT, "ct-megafret", "Megafret low-floor container wagon", "A twin articulated container wagon on three bogies of small wheels, its "
      "deck 825 mm over the rails so 9 ft 6 in boxes go through the Channel Tunnel; 36.44 m.",
      ct_megafret([(12.19, 2.9, BOXES[0]), (12.19, 2.9, BOXES[4])]), speed=120, gauge=STANDARD, tare=39.0, payload=89.0, kind="container",
      m3=152.0, loading=20, axles=6, available="1994", price=220_000)
wagon(CT, "ct-multifret", "Multifret container flat", "A four-axle flat wagon for swap bodies and containers through the Channel Tunnel, "
      "its deck 945 mm over the rails.", ct_flat(20.0, 2.75, 0.945, [(13.6, 2.7, BOXES[3])]),
      speed=120, gauge=STANDARD, tare=20.0, payload=70.0, kind="container", m3=85.0, loading=20, available="1994", price=150_000)
wagon(CT, "ct-cargowaggon", "Cargowaggon sliding-wall van", "A bogie van whose walls slide open, built for pallets between Britain and the "
      "Continent (1977 on), through the Channel Tunnel since 1994.",
      covered_wagon(21.7, 2.84, 1.2, 4.0, STANDARD, BUFFERS, dict(body="paint_silver", roof="paint_grey")),
      speed=120, gauge=STANDARD, tare=27.0, payload=55.0, kind="general", m3=150.0, loading=45, available="1977", price=180_000)
wagon(CT, "ct-car-carrier", "Car carrier through the Channel Tunnel", "An enclosed two-deck articulated car carrier for new cars between the "
      "factories of Britain and the Continent.", car_carrier(27.0, 2.9, 1.0, 4.1, STANDARD, BUFFERS, WHITE_CARS, units=2),
      speed=120, gauge=STANDARD, tare=31.0, payload=22.0, kind="vehicles", m3=170.0, loading=40, axles=6, available="1994", price=250_000)

# --- Works and rescue -----------------------------------------------------------
# Class 0001 (MaK/Krupp DE 1004, 1991-1992; more bought second hand in 2010 and 2016): 14.4 m, Bo'Bo' diesel-electric,
# 960 kW, 90 t, 100 km/h, yellow and grey; they rescue trains in the tunnel and haul the works trains. Width and height
# E (3.1 m, 4.2 m). Class 0031 (Hunslet, 1989-1990, rebuilt to standard gauge by Schöma 1993-1994): small four-wheeled
# diesels, 170 kW, 50 km/h, yellow; size E (7.5 m, 2.5 m, 3.0 m).
freight_loco(CT, "ct-class0001", "Class 0001 rescue and works diesel", "Eurotunnel's centre-cab diesel-electric locomotive that rescues trains "
             "in the Channel Tunnel and hauls its works trains, 960 kW, 100 km/h.",
             shunter(14.4, 3.1, 4.2, dict(body="ct_yellow", front="ct_dark_grey", frame="ct_dark_grey", band="ct_dark_grey", roof="ct_dark_grey"), STANDARD, BUFFERS,
                     cab="centre", trucks=(2, 2), r=0.5),
             speed=100, gauge=STANDARD, power=[], electric=False, kw=960, mass=90.0, axles=4, per_km=5.0, train=(10, "ct-works-flat"),
             available="1992", acc=0.35, price=2_000_000, max_units=2, turn=80.0)
freight_loco(CT, "ct-class0031", "Class 0031 works shunter", "A small four-wheeled diesel of Eurotunnel's, built for the tunnel's construction and "
             "rebuilt to standard gauge, for works trains and the depots, 50 km/h.",
             shunter(7.5, 2.5, 3.0, dict(body="ct_yellow", front="paint_black", frame="paint_black", band="paint_black"), STANDARD, BUFFERS, cab="end", rigid=2, r=0.45),
             speed=50, gauge=STANDARD, power=[], electric=False, kw=170, mass=20.0, axles=2, per_km=1.5, train=(4, "ct-works-flat"),
             available="1994", acc=0.3, price=600_000, max_units=2, turn=40.0)
wagon(CT, "ct-works-flat", "Works wagon, Channel Tunnel", "A flat wagon with low sides for the rails, sleepers and tools of the tunnel's maintenance "
      "possessions.", ct_works_flat(), speed=100, gauge=STANDARD, tare=15.0, payload=40.0, kind="general", m3=40.0, loading=30,
      available="1994", price=90_000)


# =============================================================================
# Narrow gauge (#966): generic stock, no country
# =============================================================================
# The two narrowest gauges the rules name, 600 mm (2 ft, field, mine and peat railways) and 762 mm (2 ft 6 in,
# estate, forest and tourist lines). Generic: sizes after the usual small diesels of each (a four-wheel 600 mm
# diesel of about 5 t and 30 kW, a 762 mm bogie diesel of about 15 t and 120 kW), speeds of 20 and 30 km/h,
# axle loads of 2 to 4 t. Every figure, the dates and the prices are estimates.
NG = "narrow-gauge"


def narrow_loco(L, W, H, liv, gauge, axles=2, r=0.25):
    """A small diesel on rigid axles for a narrow gauge: a cab at one end, a bonnet along the rest, outside frames."""
    def build(m):
        hl = L / 2
        deck = 0.9
        g = gauge / 1000.0
        m.box(liv.get("frame", "paint_black"), -W / 2 + 0.05, W / 2 - 0.05, deck - 0.3, deck, -hl + 0.3, hl - 0.3)
        c0, c1 = -hl + 0.35, -hl + L * 0.4
        m.box(liv["body"], -W / 2 + 0.1, W / 2 - 0.1, deck, H - 0.1, c0, c1)
        m.taper(liv.get("roof", liv["body"]), W - 0.2, W - 0.4, H - 0.1, H, c0, c1, c0 + 0.1, c1 - 0.1)
        m.box("glass", -W / 2 + 0.2, W / 2 - 0.2, deck + 0.55, H - 0.35, c1 - 0.03, c1 + 0.01)
        side_boxes(m, "glass", W - 0.16, deck + 0.55, H - 0.35, c0 + 0.3, c1 - 0.3, proud=0.015)
        m.box(liv["body"], -W / 2 + 0.25, W / 2 - 0.25, deck, deck + (H - deck) * 0.55, c1, hl - 0.35)
        m.box(liv.get("front", liv["body"]), -W / 2 + 0.05, W / 2 - 0.05, deck - 0.3, deck, hl - 0.4, hl - 0.3)
        m.box("paint_black", -0.06, 0.06, deck + (H - deck) * 0.55, deck + (H - deck) * 0.55 + 0.3, hl - 0.8, hl - 0.65)  # exhaust
        pitch = (L - 1.4) / max(1, axles - 1) if axles > 2 else min(1.2, L - 1.2)
        for k in range(axles):
            z = (k - (axles - 1) / 2) * pitch
            for sx in (-1, 1):
                spin_wheel(m, "steel", sx * g / 2, r, z, r, 0.1)
        ends_gear(m, L, COUPLER)
    return build


ng_liv = dict(body="livery_dark_green", band="livery_cream", front="livery_cream")
freight_loco(NG, "ng-600-diesel", "Small diesel locomotive, 600 mm", "A four-wheel diesel locomotive for 600 mm field, mine and peat railways, 20 km/h.",
             narrow_loco(3.4, 1.4, 2.1, ng_liv, 600, axles=2, r=0.2),
             speed=20, gauge=600, power=[], electric=False, kw=30, mass=5.0, axles=2, per_km=0.8, train=(6, "ng-600-open-wagon"),
             available="1920", price=60_000, grade=4.0, turn=12.0, max_units=2)
wagon(NG, "ng-600-open-wagon", "Open wagon, 600 mm", "A two-axle 600 mm open wagon with low sides, for earth, peat, stone and scrap.",
      open_wagon(3.2, 1.3, 1.0, 1.6, 600, COUPLER, dict(body="paint_grey"), stakes=2, inset=0.9, r=0.18, spacing=0.9),
      speed=20, gauge=600, tare=0.8, payload=3.0, kind="bulk", m3=2.0, loading=20, axles=2, available="1920", price=4_000, units=14)
wagon(NG, "ng-600-covered-wagon", "Covered wagon, 600 mm", "A two-axle 600 mm covered wagon with sliding doors, for sacks, crates and parcels.",
      covered_wagon(3.2, 1.3, 1.0, 2.2, 600, COUPLER, dict(body="livery_cream", roof="paint_grey"), panels=2, inset=0.9, r=0.18, spacing=0.9),
      speed=20, gauge=600, tare=1.0, payload=3.0, kind="general", m3=4.0, loading=20, axles=2, available="1920", price=5_000, units=14)
freight_loco(NG, "ng-762-diesel", "Diesel locomotive, 762 mm", "A four-axle diesel-hydraulic locomotive for 762 mm estate, forest and tourist lines, hauling their goods and timber, 30 km/h.",
             narrow_loco(5.4, 1.9, 2.6, ng_liv, 762, axles=4, r=0.28),
             speed=30, gauge=762, power=[], electric=False, kw=120, mass=14.0, axles=4, per_km=1.6, train=(8, "ng-762-open-wagon"),
             available="1950", price=450_000, grade=3.5, turn=25.0, max_units=2)
wagon(NG, "ng-762-open-wagon", "Open wagon, 762 mm", "A four-axle 762 mm open wagon with high sides, for gravel, scrap and sawn timber.",
      open_wagon(7.0, 2.0, 1.0, 2.1, 762, COUPLER, dict(body="paint_grey"), stakes=4, inset=1.4, r=0.25, spacing=1.1),
      speed=30, gauge=762, tare=4.0, payload=10.0, kind="bulk", m3=14.0, loading=25, available="1950", price=25_000, units=14)
wagon(NG, "ng-762-log-wagon", "Stanchion wagon for logs, 762 mm", "A four-axle 762 mm flat wagon with four pairs of stanchions, for logs from the forest to the sawmill.",
      stanchion_wagon(7.0, 2.0, 1.0, 1.4, 6.2, 762, COUPLER, dict(body="livery_maroon"), pairs=4, stacks=3, inset=1.4, r=0.25, spacing=1.1),
      speed=30, gauge=762, tare=3.5, payload=10.0, kind="timber", m3=18.0, loading=30, available="1950", price=22_000, units=14)
wagon(NG, "ng-762-covered-wagon", "Covered wagon, 762 mm", "A four-axle 762 mm covered wagon with sliding doors, for pallets, sacks and parcels.",
      covered_wagon(7.0, 2.0, 1.0, 2.8, 762, COUPLER, dict(body="livery_cream", roof="paint_grey"), panels=3, inset=1.4, r=0.25, spacing=1.1),
      speed=30, gauge=762, tare=4.0, payload=9.0, kind="general", m3=20.0, loading=25, available="1950", price=26_000, units=14)


# =============================================================================
# Writing
# =============================================================================

def figures(v):
    f = dict(BASE)
    f.update({k: v[k] for k in v if k in BASE})
    return f



# Each tram's tightest curve, metres (#1258, min_curve_radius_m): its turning radius unless given here. Lisbon's
# two-axle cars round R. Vitor Cordon's ~10.5 m corner (docs/TRANSIT.md, "Tram figures and the Lisbon corner fixture").
TRAM_CURVE = {
    "pt-lisbon-two-axle-tram": 10.0,
}

def vehicle_toml(v, lo, hi, parts=(), sections=(), regions=None, countries=None):
    """The asset.toml of a vehicle. regions and countries (#962), or the vehicle's own
    "regions" and "countries" entries, tag it with its world regions and countries."""
    f = figures(v)
    rail = f["mode"] == "rail"
    passengers = f["seats"] + f["standing"]
    life_y, life_km, age_share = f["life_y"], f["life_km"], f["age_share"]
    wear_year = round(90 * age_share / life_y, 3)
    wear_100k = round(90 * (1 - age_share) / (life_km / 100_000), 4)
    lines = [
        "# OpenSquare asset. Lengths in metres, model axes (+Y up, front faces +Z). See docs/ASSETS.md.",
        "# Generated by Tools/assets/country_vehicles.py: change the script, not this file.",
        f"id = {quote(v['id'])}",
        f"name = {quote(v['name'])}",
        f"description = {quote(v['description'])}",
        'type = "vehicle"',
        "zones = []",
        'model = "model.glb"',
        'model_units = "m"',
        f"width_m = {num(hi[0] - lo[0])}",
        f"depth_m = {num(hi[2] - lo[2])}",
        f"height_m = {num(hi[1] - max(0.0, lo[1]))}",
        "storeys = 1",
    ]
    if f["side"]:
        lines.append(f"traffic_side = {quote(f['side'])}")
    if f["available"]:
        lines.append(f'available = "{f["available"]}"')
    if f["discontinued"]:
        lines.append(f'discontinued = "{f["discontinued"]}"')
    lines += region_lines(regions if regions is not None else v.get("regions"),
                          countries if countries is not None else v.get("countries"))
    lines += [
        "",
        "[vehicle]",
        f"mode = {quote(f['mode'])}",
        f"max_speed_kmh = {num(v['speed'])}",
        f"passengers = {passengers}",
        f"cargo_t = {fnum(f['cargo_t'])}",
        f"role = {quote(v['role'])}",
        f"seats = {f['seats']}",
        f"standing = {f['standing']}",
        f"wheelchair_spaces = {f['wheelchair']}",
        f"crew = {f['crew']}",
        f"cargo_m3 = {fnum(f['cargo_m3'])}",
    ]
    if f["cargo_kind"]:
        lines.append(f"cargo_kind = {quote(f['cargo_kind'])}")
    board = vehicle_boarding.resolve(v["id"], v["role"], passengers, f["carries"], f["board"])  # #1382
    lines += [
        f"doors = {vehicle_boarding.doors(v['id'], f['doors'])}",
        f"boarding_s = {fnum(f['boarding'])}",
        f"step_free = {'true' if vehicle_boarding.step_free(v['id'], f['step_free']) else 'false'}",
    ] + vehicle_boarding.vehicle_lines(board) + [
        f"loading_min = {fnum(f['loading'])}",
        f"max_units = {f['max_units']}",
    ]
    if f["system"]:
        lines.append(f"system = {quote(f['system'])}")
    if rail:
        lines.append(f"gauge_mm = {f['gauge']}")
        if f["second_gauge"]:
            lines.append(f"second_gauge_mm = {f['second_gauge']}")
        if f["power"]:
            lines.append("power_systems = [" + ", ".join(quote(p) for p in f["power"]) + "]")
        if f["kind"]:
            lines.append(f"line_kind = {quote(f['kind'])}")
        if f["cars"]:
            lines.append(f"train_cars = {f['cars']}")
        if f["end_cars"]:
            lines.append(f"end_cars = {f['end_cars']}")
        if f["middle"]:
            lines.append(f"middle_car = {quote(f['middle'])}")
        if f["formation"]:
            lines.append("formation = [" + ", ".join(quote(c) for c in f["formation"]) + "]")
        coupler = vehicle_couplers.resolve(v["id"], v["role"], f["cars"], f["coupler"])  # #1571
        if coupler:
            lines.append(f"coupler = {quote(coupler)}")
        if f["tilt"]:
            lines.append(f"tilt_max_deg = {fnum(f['tilt'])}")
        if f["articulated"]:
            lines.append("articulated = true")
        if f["running_gear"]:
            lines.append(f"running_gear = {quote(f['running_gear'])}")
        if f["rack_only"]:
            lines.append("rack_only = true")
        if f["pushes"]:
            lines.append("pushes_uphill = true")
        if f["push_pull"]:
            lines.append("push_pull = true")
        if f["carries"]:
            lines.append("carries_vehicles = [" + ", ".join(quote(c) for c in f["carries"]) + "]")
    lines += [
        "",
        "[vehicle_performance]",
        f"acceleration_ms2 = {fnum(f['acc'])}",
        f"braking_ms2 = {fnum(f['brake'])}",
        f"emergency_braking_ms2 = {fnum(f['emergency'])}",
        f"power_kw = {fnum(f['power_kw'])}",
        f"empty_mass_t = {fnum(f['empty'])}",
        f"gross_mass_t = {fnum(f['gross'])}",
        f"axles = {f['axles']}",
        f"turning_radius_m = {fnum(f['turn'])}",
        f"max_gradient_pct = {fnum(f['grade'])}",
    ] + ([f"min_curve_radius_m = {fnum(TRAM_CURVE.get(v['id'], f['turn']))}"] if v["role"] == "tram" else []) + [
        "",
        "[vehicle_energy]",
        f"primary = {quote(f['primary'])}",
        f"primary_per_km = {fnum(f['per_km'])}",
        f"primary_range_km = {fnum(f['range_km'])}",
    ]
    if f["secondary"]:
        lines += [
            f"secondary = {quote(f['secondary'])}",
            f"secondary_per_km = {fnum(f['s_km'])}",
            f"secondary_range_km = {fnum(f['s_range'])}",
        ]
    lines += [
        f"powertrain = {quote(f['powertrain'])}",
        "",
        "[vehicle_emissions]",
        f"co2_g_per_km = {fnum(f['co2'])}",
        f"nox_g_per_km = {fnum(f['nox'])}",
        f"pm_mg_per_km = {fnum(f['pm'])}",
        f"noise_db = {fnum(f['noise'])}",
        "",
        "[vehicle_costs]",
        f"price_eur = {fnum(f['price'])}",
        f"life_years = {fnum(life_y)}",
        f"life_km = {fnum(life_km)}",
        'depreciation = "straight_line"',
        f"residual_pct = {fnum(f['residual'])}",
        f"maintenance_eur_per_km = {fnum(f['maint_km'])}",
        f"maintenance_eur_per_year = {fnum(f['maint_y'])}",
        f"maintenance_growth_pct_per_year = {fnum(f['growth'])}",
        f"mdbf_km = {fnum(f['mdbf'])}",
        f"wear_pct_per_year = {fnum(wear_year)}",
        f"wear_pct_per_100k_km = {fnum(wear_100k)}",
        "",
    ] + list(sections) + vehicle_boarding.door_group_lines(board, vehicle_boarding.doors(v["id"], f["doors"]))
    if parts:
        lines += ["[animation]", "parts = [" + ", ".join(quote(p) for p in parts) + "]", ""]
    return "\n".join(lines)


def manifest(country):
    name, description = COUNTRIES[country]
    return (f"# The base game's rolling stock for {name}: trains, metro and trams.\n"
            "# Generated by Tools/assets/country_vehicles.py; see docs/ASSETS.md.\n"
            f'id = "core.vehicles-{country}"\n'
            f"name = {quote('Rolling stock: ' + name)}\n"
            f"description = {quote(description)}\n"
            'author = "OpenSquare"\n'
            + (f'country = "{ISO[country]}"\n' if ISO[country] else "")
            + f'version = "{PACKAGE_VERSION}"\n'
            'game = ">=0.1"\n'
            'kind = ["assets"]\n'
            'category = "vehicles"\n')


# --- Vacuum-tube stock (issues #420, #1228) ----------------------------------
#
# Three kinds for the vacuum tube, all one round-shouldered capsule section
# (2.7 m wide, 3.0 m tall over a 0.3 m levitation gap), drawn to clear the
# tube's 2.05 m inner radius about its centre 1.9 m over the running level
# with room to spare; a 2.44 m by 2.59 m container on a flat deck 0.6 m up
# clears it too, so freight runs in the same tube:
#   the pod: one short capsule with a nose at each end, a door a side;
#   the passenger train: an end car with a long nose at each end of middle
#     cars, joined by short gangways, two doors a side on the middle cars;
#   the container train: a windowless power capsule at each end of flat
#     wagons, each carrying a 40 ft container, every car on levitation skids,
#     at 600 km/h (a heavy train in the tube; the passenger stock 1000).
# A window band runs along the passenger cars (a glazed tube shows the pods
# running); the lamps are parts by end (headlight±z, taillight±z, #932).
# Figures: estimates for a concept.

VAC_W, VAC_H, VAC_GAP = 2.7, 3.0, 0.3


def vac_section(a, h, y0):
    """The capsule's section, its right half from the bottom up then the left half back down: (x, y, part)
    for each corner, the part naming the face from this corner to the next."""
    right = [(0.38 * a, 0.0, "lower"), (0.86 * a, 0.05, "lower"), (a, 0.17, "band"), (a, 0.40, "glass"),
             (a, 0.70, "body"), (a, 0.82, "body"), (0.80 * a, 0.95, "roof"), (0.40 * a, 1.0, "roof")]
    n = len(right)
    left = [(-x, f, None) for x, f, _ in reversed(right)]
    # Face i runs from corner i to i + 1: the right side's own, the roof across, then the left side's mirrored, the floor.
    parts = [p for _, _, p in right[:-1]] + ["roof"] + [right[n - 2 - k][2] for k in range(n - 1)] + ["lower"]
    return [(x, y0 + f * h, p) for (x, f, _), p in zip(right + left, parts)]


def vac_body(m, z0, z1, liv, sec, *, windows, nose0=0.0, nose1=0.0, yc=None):
    """The capsule from z0 to z1, a nose `nose0` long at the z0 end and `nose1` at the z1 end (0: cut square)."""
    yc = yc if yc is not None else VAC_GAP + 0.32 * VAC_H
    n = len(sec)

    def mat(part, in_nose):
        if part == "glass":
            return "glass" if windows and not in_nose else liv["body"]
        return liv.get(part, liv["body"])

    def ring(s, z):
        return [(x * s, yc + (y - yc) * s, z) for x, y, _ in sec]

    def band(r0, r1, in_nose):
        za = (r0[0][2] + r1[0][2]) / 2
        for i in range(n):
            j = (i + 1) % n
            m.face(mat(sec[i][2], in_nose), [r0[i], r0[j], r1[j], r1[i]], (0.0, yc, za))

    def nose(zb, length, sgn):
        steps = 7
        rings = []
        for k in range(steps + 1):
            t = k / steps
            s = max(0.09, (1 - t ** 1.8) ** 0.75)
            rings.append(ring(s, zb + sgn * t * length))
        for k in range(steps):
            band(rings[k], rings[k + 1], True)
        tip = rings[-1]
        m.face(liv.get("front", liv["body"]), tip, (0.0, yc, zb))
        return zb + sgn * length

    a, b = z0 + nose0, z1 - nose1
    band(ring(1.0, a), ring(1.0, b), False)
    for zb, length, sgn, cut in ((a, nose0, -1, z0), (b, nose1, 1, z1)):
        if length > 0:
            tip = nose(zb, length, sgn)
            name = "+z" if sgn > 0 else "-z"
            for sx in (-1, 1):
                head = m.child("headlight" + name, (sx * 0.42, yc + 0.05, tip - sgn * 0.55))
                head.box("light_head", -0.13, 0.13, -0.05, 0.05, -0.2, 0.2)
                tail = m.child("taillight" + name, (sx * 0.42, yc - 0.12, tip - sgn * 0.55))
                tail.box("light_tail", -0.13, 0.13, -0.03, 0.03, -0.2, 0.2)
        else:
            m.face(liv["body"], ring(1.0, cut), (0.0, yc, cut - sgn))


def vac_skids(m, zs, length=3.2):
    """The levitation skids under the car, at each given z: the frame over the tube floor's guide strip."""
    for z in zs:
        m.box("livery_charcoal", -0.75, 0.75, 0.04, VAC_GAP + 0.02, z - length / 2, z + length / 2)
        m.box("steel", -0.6, 0.6, 0.0, 0.05, z - length / 2 + 0.2, z + length / 2 - 0.2)


def vac_gangway(m, z, sgn):
    """Half the flexible gangway between two cars, at this car's square end."""
    m.box("paint_black", -0.95, 0.95, VAC_GAP + 0.35, VAC_GAP + 2.75, *sorted((z, z + sgn * 0.35)))


def vac_car(L, liv, *, nose0, nose1, door_zs, windows=True):
    def build(m):
        hl = L / 2
        sec = vac_section(VAC_W / 2, VAC_H, VAC_GAP)
        vac_body(m, -hl + (0 if nose0 else 0.35), hl - (0 if nose1 else 0.35), liv, sec, windows=windows, nose0=nose0, nose1=nose1)
        if not nose0:
            vac_gangway(m, -hl + 0.35, -1)
        if not nose1:
            vac_gangway(m, hl - 0.35, 1)
        for zc in door_zs:
            for sx in (-1, 1):
                # One leaf (#1518: 1.2 m passes one person at a time), sliding towards the car's middle, clear of its ends.
                single_door(m, sx * VAC_W / 2, zc, 1.2, VAC_GAP + 0.17 * VAC_H + 0.02, VAC_GAP + 0.82 * VAC_H - 0.04, -1 if zc > 0 else 1, leaf=liv["body"])
        vac_skids(m, [-hl + max(nose0, 2.0) + 1.0, hl - max(nose1, 2.0) - 1.0])
    return build


def vac_flat(L, box_mat, deck=0.6):
    """A flat wagon for the tube: a low deck on two levitation skids, faired down the sides, one 40 ft container
    held by its corner castings."""
    def build(m):
        hl = L / 2
        # The deck and its fairings kept within the tube's round floor: 0.13 m clear of the wall at their lower edge.
        m.box("livery_charcoal", -1.25, 1.25, deck - 0.18, deck, -hl + 0.3, hl - 0.3)
        for sx in (-1, 1):
            m.box("paint_grey", *sorted((sx * 1.25, sx * 1.28)), deck - 0.12, deck, -hl + 0.5, hl - 0.5)
        for zs in (-1, 1):
            m.box("paint_black", -0.5, 0.5, deck - 0.4, deck - 0.1, *sorted((zs * (hl - 0.3), zs * hl)))
        vac_skids(m, [-hl + 2.4, hl - 2.4], length=2.8)
        bl, bw, bh = 12.19, 2.44, 2.59
        node = m.child(f"load-{slot_shares(1)[0]}", (0.0, 0.0, 0.0))  # the container shows once the wagon is half loaded (#944)
        node.box(box_mat, -bw / 2, bw / 2, deck, deck + bh, -bl / 2, bl / 2)
        for zz in (-bl / 2 + 0.05, bl / 2 - 0.05):
            for sx in (-1, 1):
                node.box("paint_black", sx * bw / 2 - 0.06, sx * bw / 2 + 0.06, deck, deck + bh, zz - 0.05, zz + 0.05)
        for k in range(1, 12):  # the corrugation, drawn as ribs
            z = -bl / 2 + k * bl / 12
            for sx in (-1, 1):
                node.box(box_mat, *sorted((sx * bw / 2, sx * (bw / 2 + 0.02))), deck + 0.15, deck + bh - 0.15, z - 0.08, z + 0.08)
    return build


VAC_LIV = dict(body="paint_white", band="livery_turquoise", lower="paint_grey", roof="paint_white", front="livery_charcoal")
VAC_CARGO = dict(body="livery_charcoal", band="livery_orange", lower="paint_grey", roof="livery_charcoal", front="livery_orange")
VAC = dict(kind="vacuum_tube", gauge=STANDARD, power=("20kV 50Hz",), primary="overhead_wire", wheelchair=1, step_free=True,
           boarding=2.5, turn=400.0, grade=10.0, life_y=30, age_share=0.4, noise=60, available="2045")

add(FU, "fu-vacuum-tube-pod", "Vacuum-tube pod",
    "A 24-seat pod for a low-pressure tube, levitated and driven by the tube's linear motors at 1000 km/h, a nose at each end; from 2045.",
    "train", 1000, vac_car(20.0, VAC_LIV, nose0=4.5, nose1=4.5, door_zs=[0.0]),
    **dict(VAC, seats=24, doors=1, cars=1, max_units=2, acc=1.0, brake=0.9, emergency=1.2, power_kw=2500, per_km=6.0,
           empty=22.0, gross=24.5, axles=4, price=5_000_000, life_km=20_000_000, maint_km=2.0, maint_y=60_000, mdbf=150_000))
add(FU, "fu-vacuum-train-end", "Vacuum-tube train",
    "A four-car train for a low-pressure tube, 1000 km/h: a streamlined end car at each end of middle cars joined by gangways; from 2045.",
    "train", 1000, vac_car(24.0, VAC_LIV, nose0=0.0, nose1=7.0, door_zs=[-7.5]),
    **dict(VAC, seats=40, doors=1, cars=4, middle="fu-vacuum-train-car", max_units=2, acc=0.8, brake=0.8, emergency=1.2,
           power_kw=8000, per_km=26.0, empty=30.0, gross=33.5, axles=4, price=7_000_000, life_km=20_000_000, maint_km=2.5,
           maint_y=70_000, mdbf=150_000))
add(FU, "fu-vacuum-train-car", "Vacuum-tube train, middle car",
    "A middle car of the vacuum-tube train, with two doors a side.",
    "train", 1000, vac_car(22.0, VAC_LIV, nose0=0.0, nose1=0.0, door_zs=[6.5, -6.5]),
    **dict(VAC, seats=56, doors=2, crew=0, max_units=6, acc=0.0, power_kw=0.0, empty=27.0, gross=32.0, axles=4,
           price=5_000_000, life_km=20_000_000, maint_km=1.5, maint_y=40_000, mdbf=300_000))
add(FU, "fu-vacuum-freight-capsule", "Vacuum-tube container train",
    "A windowless power capsule for a container train in a low-pressure tube, one at each end of its flat wagons, 600 km/h; from 2045.",
    "locomotive", 600, vac_car(14.0, VAC_CARGO, nose0=0.0, nose1=6.0, door_zs=[], windows=False),
    **dict(VAC, seats=0, doors=0, crew=0, wheelchair=0, step_free=False, boarding=0.0, system="freight", cars=10, end_cars=2,
           middle="fu-vacuum-flat-wagon", max_units=2, acc=0.5, brake=0.6, emergency=1.0, power_kw=12000, per_km=20.0,  # a capsule at each end draws 20 kWh/km (#1373)
           empty=20.0, gross=20.0, axles=4, price=6_000_000, life_km=20_000_000, maint_km=2.0, maint_y=60_000, mdbf=150_000))
add(FU, "fu-vacuum-flat-wagon", "Vacuum-tube container flat",
    "A flat wagon for the vacuum tube on levitation skids, carrying one 40 ft container, 600 km/h.",
    "wagon", 600, vac_flat(13.6, BOXES[1]),
    **dict(VAC, seats=0, standing=0, wheelchair=0, crew=0, doors=0, step_free=False, boarding=0.0, system="freight", max_units=8,
           acc=0.0, brake=0.6, emergency=1.0, power_kw=0, empty=7.0, gross=33.5, axles=4, cargo_t=26.5, cargo_m3=67.0,
           cargo_kind="container", loading=20, price=600_000, life_km=20_000_000, residual=3, maint_km=0.3, maint_y=8_000,
           mdbf=300_000, noise=0))


# The energy and emissions a kilometre a car file carries (#1373, decided: per car everywhere, as price and maintenance are):
# the generators below give a train's figures for the whole train on one end car, so each is shared out over the train's
# cars here, and a middle car file of its own carries its share as well; the game adds the cars up (`TransitVehicleCatalog.Consist`).
# A locomotive hauling coaches or wagons carries its own draw and its coaches none (one end car), so it is left alone.
ENERGY_KEYS = ("power", "primary", "per_km", "range_km", "secondary", "s_km", "s_range", "powertrain", "co2", "nox", "pm")
SHARED_KEYS = ("per_km", "s_km", "co2", "nox", "pm")


def per_car_energy(vehicles):
    """Divides each train's whole-train energy figures over its cars, in place."""
    by_id = {v["id"]: v for v in vehicles}
    digits = dict(per_km=3, s_km=3, co2=0, nox=1, pm=0)
    trains = []
    middles = {}
    for v in vehicles:
        f = figures(v)
        cars = f["cars"]
        # A locomotive with its coaches or wagons carries its own draw and its cars none (a two-ended one, a capsule at
        # each end, carries each end's own).
        if cars <= 1 or v["role"] == "locomotive":
            continue
        end_cars = min(cars, 1 if f["end_cars"] == 1 else 2)
        between = list(f["formation"]) or ([f["middle"]] * (cars - end_cars) if f["middle"] else [])
        trains.append((v, f, end_cars, between))
        # A middle car of its own carries the share of the train it is in (the smallest, where trains of several lengths share it).
        for car in dict.fromkeys(between):
            share = {k: round(f[k] / cars, digits[k]) for k in SHARED_KEYS}
            if car not in middles or share["per_km"] < middles[car][1]["per_km"]:
                middles[car] = (v, share)
    for car, (end, share) in middles.items():
        mid = by_id[car]
        if figures(mid)["per_km"] or figures(mid)["s_km"]:
            sys.exit(f"{car}: a middle car that already carries energy")
        ef = figures(end)
        mid.update({k: ef[k] for k in ENERGY_KEYS})
        mid.update(share)
        mid["range_km"] = 0.0
    for v, f, end_cars, between in trains:
        # What the cars between carry (their own files') comes off the train's figure; its end cars carry the rest equally.
        # Cars all of one file (a multiple unit) carry an equal share each.
        alike = f["cars"] if not between else end_cars
        for k in SHARED_KEYS:
            rest = f[k] - math.fsum(figures(by_id[c])[k] for c in between)
            v[k] = round(rest / alike, digits[k])


def write_country(country, out, listing):
    vehicles = [v for v in VEHICLES if v["country"] == country]
    per_car_energy(vehicles)
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {v["id"] for v in vehicles}
    if len(wanted) != len(vehicles):
        sys.exit(f"{country}: duplicate vehicle ids")
    for v in vehicles:
        if figures(v)["middle"] and figures(v)["middle"] not in wanted:
            sys.exit(f"{v['id']}: middle car {figures(v)['middle']} is not in the pack")
        for car in figures(v)["formation"]:
            if car not in wanted:
                sys.exit(f"{v['id']}: formation car {car} is not in the pack")
        # Every electric train names its power systems, all of them for a multi-system one (#932).
        if figures(v)["mode"] == "rail" and {figures(v)["primary"], figures(v)["secondary"]} & {"overhead_wire", "third_rail"} and not figures(v)["power"]:
            sys.exit(f"{v['id']}: an electric rail vehicle needs its power systems")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest(country))
    for v in vehicles:
        m = Mesh()
        v["build"](m)
        check_doors(v["id"], m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            # Road vehicles are national (a British double-decker): narrowed to their country too.
            road = figures(v)["mode"] == "road" and ISO[country]
            f.write(vehicle_toml(v, lo, hi, moving_parts(m), sections_toml(m), regions=REGION[country],
                                 countries=ISO[country] if road else None))
        if listing:
            print(f"{v['id']:28} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  below {min(0, lo[1]):6.2f}  {m.triangles():6d} tris")
    write_metas(out)
    print(f"{len(vehicles)} vehicles written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--country", choices=sorted(COUNTRIES), help="only this country's pack")
    ap.add_argument("--out", default=PACKAGES_DIR, help="folder the core.vehicles-<country> packages go in")
    ap.add_argument("--list", action="store_true", help="print each vehicle's size and triangles")
    args = ap.parse_args()
    for country in COUNTRIES:
        if args.country and country != args.country:
            continue
        write_country(country, os.path.join(args.out, f"core.vehicles-{country}"), args.list)


register_china_high_speed(sys.modules[__name__])


if __name__ == "__main__":
    main()
