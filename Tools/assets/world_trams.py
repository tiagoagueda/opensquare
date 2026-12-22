#!/usr/bin/env python3
"""Generates core.vehicles-trams: a tram-train and heritage trams of the world (#1264).

    python3 Tools/assets/world_trams.py [--list]

Trams the country packs (Tools/assets/country_vehicles.py) and
core.europe-vehicles do not cover, each after a real type, in its real
colours and without logos:

- a dual-system tram-train after the Karlsruhe-type units (#1263): a
  37.2 m three-section car for 750 V DC street wire and 15 kV 16.7 Hz main
  lines, standard gauge, 100 km/h, after the Stadler CITYLINK VDV
  TramTrain of the Karlsruhe, Saarbrücken and Heilbronn networks (2026) and
  the GT8-100D/2S-M before it, in yellow with a black window band and red
  skirts;
- a Hong Kong double-deck tram: a two-axle car on 1067 mm track under 550 V
  DC wire, with a trolley pole, its doors on the left only (single-ended:
  it turns on loops), dark green and cream;
- a Melbourne W-class tram (W5/W6): a 14.6 m drop-centre car on two bogies,
  standard gauge, 600 V DC, green with cream bands, a pantograph;
- a low-floor articulated streetcar after Toronto's (#1317): 30.2 m in five
  sections on three bogies, 1495 mm gauge, curves of 11 m, 600 V DC,
  single-ended with its doors on the right only, red with a white stripe.

Each carries its tightest curve, `min_curve_radius_m` in [vehicle_performance] (#1258):
the figure and its source are in SOURCES below and docs/ASSETS.md. The
other figures (power, masses, costs) are estimates in the manner of the
country packs. Drawn from the country packs' parts (bogies, doors,
pantographs, lamps) so they match the rest of the stock; written the same
way (asset.toml by country_vehicles.vehicle_toml); the tram-train also says
`tram_train = true` (#1263). The game mirrors glTF X:
the right-hand side of a vehicle facing +Z is -x, so the Hong Kong car's
doors, on its left, are at +x and Toronto's, on its right, at -x. Deterministic, original work, MIT.
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, write_metas  # noqa: E402
from europe_vehicles import bellows, check_doors, door, sections_toml, spin_wheel, split  # noqa: E402
import country_vehicles as cv  # noqa: E402

PACK_ID = "core.vehicles-trams"
PACKAGE_VERSION = "1.0.0"
SCRIPT = "Tools/assets/world_trams.py"
PACKAGES_DIR = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")

MATERIALS.update({
    # The Karlsruhe-area tram-trains' yellow, red skirts and black window band (#1264).
    "tt_yellow": (0.97, 0.74, 0.08, 0.2, 0.45),
    "tt_red": (0.70, 0.07, 0.06, 0.2, 0.45),
    # Hong Kong's tram green and cream.
    "hk_green": (0.05, 0.30, 0.20, 0.2, 0.5),
    "hk_cream": (0.90, 0.86, 0.72, 0.1, 0.5),
    # Melbourne's W-class green and cream.
    "mel_green": (0.16, 0.36, 0.22, 0.2, 0.5),
    "mel_cream": (0.91, 0.84, 0.64, 0.1, 0.5),
    # Toronto's streetcar red.
    "tor_red": (0.74, 0.06, 0.09, 0.2, 0.45),
    "varnish": (0.45, 0.28, 0.14, 0.1, 0.6),
})

# Tightest curve of each, metres, and where the figure comes from (docs/ASSETS.md, "Trams of the world").
SOURCES = {
    "tram-train": (22.0, "Stadler, CITYLINK VDV TramTrain data sheet (2025): smallest traversable curve radius 22 m"),
    "hk-double-deck-tram": (11.0, "Hong Kong Government report (1967), as quoted on railforums.co.uk: cars designed for 36 ft (11.0 m) radius curves"),
    "ca-toronto-streetcar": (10.97, "Transit Toronto, car 4506: minimum horizontal curve radius 10,973 mm (36 ft)"),
    "au-w-class-tram": (15.0, "estimate: Melbourne's street corners predate the 25 m of Yarra Trams' standard CE-019-ST-0006 for new track"),
}

VEHICLES = []


def add(vid, name, description, speed, build, *, cabs=0, tram_train=False, **f):
    VEHICLES.append(dict(country="trams", id=vid, name=name, description=description, role="tram", speed=speed, build=build,
                         cabs=cabs, tram_train=tram_train, **f))


def lamps(m, sgn, tip, y, half):
    """A headlight and a tail light each side of one end (headlight±z, taillight±z, #932)."""
    end = "+z" if sgn > 0 else "-z"
    for sx in (-1, 1):
        head = m.child("headlight" + end, (sx * half, y, tip + sgn * 0.02))
        head.box("light_head", -0.09, 0.09, -0.08, 0.08, -0.005, 0.005)
        tail = m.child("taillight" + end, (sx * (half - 0.3), y, tip + sgn * 0.02))
        tail.box("light_tail", -0.06, 0.06, -0.06, 0.06, -0.005, 0.005)


# =============================================================================
# Tram-train (#1263)
# =============================================================================
#
# Three sections, 14.0 + 9.2 + 14.0 m with the joints (37.2 m), 2.65 m wide,
# 3.9 m to the top of the roof equipment, a floor 0.55 m up with a step at
# each door for high platforms, four double doors a side, Bo'Bo'2'Bo' read
# as four bogies (one at each cab end, one under each joint), a pantograph on
# the middle section that reaches both the 6 m street wire and the 5.5 m
# main-line wire.

TT_L, TT_W, TT_ROOF, TT_FLOOR = 37.2, 2.65, 3.45, 0.55


def tt_cab(m, zf, tip, sgn, W):
    """A cab end: a raked windscreen over a rounded front, red skirt, lamps and a coupler cover."""
    bw = W - 0.04
    cv.loft(m, "tt_yellow", zf, bw, TT_FLOOR - 0.1, 1.5, tip, bw - 0.45, TT_FLOOR - 0.05, 1.45)
    cv.loft(m, "glass", zf, bw - 0.06, 1.5, TT_ROOF - 0.35, zf + sgn * (abs(tip - zf) * 0.75), bw - 0.4, 1.45, TT_ROOF - 0.45)
    cv.loft(m, "tt_yellow", zf, bw - 0.04, TT_ROOF - 0.35, TT_ROOF, zf + sgn * (abs(tip - zf) * 0.55), bw - 0.3, TT_ROOF - 0.4, TT_ROOF - 0.1)
    cv.loft(m, "tt_red", zf, bw + 0.01, 0.25, TT_FLOOR - 0.1, tip, bw - 0.4, 0.3, TT_FLOOR - 0.05)
    m.box("paint_black", -0.4, 0.4, 0.45, 0.85, *sorted((tip - sgn * 0.05, tip + sgn * 0.01)))  # coupler cover
    lamps(m, sgn, tip, 1.05, 0.85)
    # The destination display over the windscreen.
    m.box("paint_black", -0.7, 0.7, TT_ROOF - 0.33, TT_ROOF - 0.12, *sorted((zf + sgn * 0.02, zf + sgn * 0.06)))


def tt_section(m, z0, z1, W, door_zs, cab_front=None, cab_back=None):
    bw = W - 0.04
    a, b = z0, z1
    if cab_front is not None:
        b = z1 - 1.5
        tt_cab(m, b, z1, 1, W)
    if cab_back is not None:
        a = z0 + 1.5
        tt_cab(m, a, z0, -1, W)
    m.box("tt_yellow", -bw / 2, bw / 2, TT_FLOOR - 0.1, TT_ROOF, a, b)
    m.taper("paint_grey", bw, bw - 0.7, TT_ROOF, TT_ROOF + 0.12, a, b, a + 0.1, b - 0.1)
    cv.side_boxes(m, "tt_red", W, 0.25, TT_FLOOR - 0.1, a + 0.05, b - 0.05)       # skirt
    m.box("paint_black", -bw / 2 + 0.3, bw / 2 - 0.3, 0.3, TT_FLOOR - 0.1, a + 0.3, b - 0.3)
    gaps = [(z - 0.9, z + 0.9) for z in door_zs]
    cv.side_boxes(m, "paint_black", W - 0.02, TT_FLOOR + 0.75, TT_ROOF - 0.35, a + 0.15, b - 0.15, proud=0.01)  # the band, behind the panes and doors
    cv.window_row(m, W, a + 0.2, b - 0.2, TT_FLOOR + 0.85, TT_ROOF - 0.45, gaps, pane=1.7)
    cv.doors_both_sides(m, W, door_zs, 1.3, TT_FLOOR - 0.25, TT_FLOOR + 2.0, leaf="glass", frame="paint_black")
    # Roof equipment: resistors, converter and the transformer's cooler for the AC system.
    m.box("paint_grey", -0.7, 0.7, TT_ROOF + 0.12, TT_ROOF + 0.45, a + 1.0, b - 1.0)


def tram_train(m):
    # Two end sections and a middle one that share the bogies under the joints (#1330).
    hl, joint, gap = TT_L / 2, 4.6, cv.TRAM_GAP
    end = hl - 2.6
    front, middle, rear = split(m, [joint, -joint], [[end, joint], [joint, -joint], [-joint, -end]])
    tt_section(front, joint + gap / 2, hl, TT_W, [hl - 4.0, hl - 10.2], cab_front=True)
    tt_section(middle, -joint + gap / 2, joint - gap / 2, TT_W, [])
    tt_section(rear, -hl, -joint - gap / 2, TT_W, [-hl + 4.0, -hl + 10.2], cab_back=True)
    for n, z in ((1, joint), (2, -joint)):
        b = bellows(m, n, z, gap, TT_W / 2 - 0.15, TT_FLOOR, TT_ROOF - 0.1)
        cv.bogie_at(b.child("bogie", (0, 0, z)), 0.0, 1435, r=0.29, base=1.8)  # turns half-way between its two sections
    cv.bogie_at(front, end, 1435, r=0.29, base=1.8)
    cv.bogie_at(rear, -end, 1435, r=0.29, base=1.8)
    cv.pantograph(middle, 0.0, TT_ROOF + 0.45, 5.0)


add("tram-train", "Dual-system tram-train",
    "A 37 m three-section tram-train for 750 V DC street wire and 15 kV AC main lines, after the Karlsruhe-type units: "
    "it runs through the city streets as a tram and on out along the railway, 100 km/h, standard gauge.",
    100, tram_train, tram_train=True, seats=94, standing=136, wheelchair=2, crew=1, doors=4, boarding=1.5, step_free=False, max_units=3,
    gauge=1435, power=("750V DC", "15kV 16.7Hz"), kind="tram", acc=1.1, brake=1.2, emergency=2.73, power_kw=750,
    empty=63.0, gross=80.0, axles=8, turn=22.0, grade=6.0, primary="overhead_wire", per_km=4.8,
    price=5_000_000, life_y=30, life_km=3_500_000, maint_km=1.6, maint_y=40_000, mdbf=40_000, noise=76, available="1992")


# =============================================================================
# Hong Kong double-deck tram
# =============================================================================
#
# 8.84 m by 1.9 m (29 ft; the 1967 report and the Fifth-generation car), the
# upper deck's roof 4.3 m up, a trolley pole to the wire; one two-axle truck;
# the doors on the left (+x): the entrance at the back and the exit by the
# driver at the front.

HK_L, HK_W, HK_GAUGE = 8.84, 1.9, 1067


def hk_tram(m):
    hl = HK_L / 2 - 0.2              # the body; fenders and lamps reach out to the full length
    W = HK_W
    lo, mid, top = 0.62, 2.35, 4.25
    m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.42, lo, -hl + 0.3, hl - 0.3)          # underframe
    m.taper("hk_green", W, W, lo, 1.45, -hl + 0.12, hl - 0.12, -hl, hl)                    # lower panels
    m.box("hk_cream", -W / 2, W / 2, 1.45, mid, -hl, hl)                                    # lower deck
    m.box("hk_green", -W / 2 - 0.01, W / 2 + 0.01, mid - 0.15, mid + 0.4, -hl, hl)          # the panel between the decks
    m.box("hk_cream", -W / 2, W / 2, mid + 0.4, top - 0.25, -hl + 0.05, hl - 0.05)          # upper deck
    m.taper("hk_green", W, W - 0.35, top - 0.25, top, -hl + 0.05, hl - 0.05, -hl + 0.2, hl - 0.2)  # roof
    gaps_lower = [(hl - 1.6, hl - 0.4), (-hl + 0.4, -hl + 1.6)]
    for sx in (-1, 1):
        x = sx * W / 2
        lower = [(z0, z1) for z0, z1 in ((-hl + 0.3, hl - 0.3),)]
        for z0, z1 in lower:
            n = 6
            for i in range(n):
                a, b = z0 + (z1 - z0) * i / n + 0.08, z0 + (z1 - z0) * (i + 1) / n - 0.08
                if sx > 0 and any(a < g1 and b > g0 for g0, g1 in gaps_lower):
                    continue
                m.box("glass", min(x, x + sx * 0.015), max(x, x + sx * 0.015), 1.6, mid - 0.25, a, b)
        n = 8
        for i in range(n):  # the upper deck's windows, the length of the car
            a, b = -hl + 0.2 + (2 * hl - 0.4) * i / n + 0.07, -hl + 0.2 + (2 * hl - 0.4) * (i + 1) / n - 0.07
            m.box("glass", min(x, x + sx * 0.015), max(x, x + sx * 0.015), mid + 0.6, top - 0.4, a, b)
    # The doors on the left (+x): the exit beside the driver at the front, the entrance at the back.
    for zc in (hl - 1.0, -hl + 1.0):
        door(m, W / 2 + 0.004, zc, 1.0, lo - 0.1, mid - 0.2, leaf="hk_green", frame="paint_black")
    # Both ends: windscreen below, the upper deck's end windows above, the lamps.
    for sgn in (1, -1):
        z = sgn * hl
        za, zb = sorted((z, z + sgn * 0.04))
        m.box("glass", -W / 2 + 0.2, W / 2 - 0.2, 1.6, mid - 0.25, za, zb)
        m.box("glass", -W / 2 + 0.2, W / 2 - 0.2, mid + 0.6, top - 0.4, za, zb)
        m.box("paint_black", -W / 2 + 0.1, W / 2 - 0.1, 0.45, 0.6, *sorted((z, z + sgn * 0.18)))   # fender
        m.box("paint_black", -0.45, 0.45, mid + 0.02, mid + 0.32, za - sgn * 0.01, zb)            # destination blind
        lamps(m, sgn, z + sgn * 0.03, 1.25, 0.6)
    # One truck of two axles, 2.9 m apart.
    split(m, [], [[1.45, -1.45]])  # in one piece on its two axles (#1330)
    g = HK_GAUGE / 1000.0
    m.box("paint_black", -g / 2 - 0.2, g / 2 + 0.2, 0.22, 0.5, -1.9, 1.9)
    for z in (-1.45, 1.45):
        for sx in (-1, 1):
            spin_wheel(m, "steel", sx * g / 2, 0.33, z, 0.33, 0.12)
    # The trolley pole, trailing back up to the wire.
    m.box("paint_black", -0.3, 0.3, top, top + 0.2, 0.3, 1.1)
    m.beam("paint_black", (0, top + 0.2, 0.7), (0, 5.9, -hl + 0.4), 0.06)
    m.box("steel", -0.06, 0.06, 5.85, 5.95, -hl + 0.25, -hl + 0.55)


add("hk-double-deck-tram", "Double-deck tram, Hong Kong",
    "A two-axle double-deck tram in dark green and cream, as on Hong Kong Island's tramway since the 1920s: 1067 mm track, "
    "550 V wire and a trolley pole, its doors on the left only, so it turns on loops.",
    40, hk_tram, cabs=1, seats=40, standing=75, wheelchair=0, crew=1, doors=2, boarding=2.0, step_free=False, max_units=1,
    gauge=HK_GAUGE, power=("550V DC", "600V DC"), kind="tram", acc=1.0, brake=1.1, emergency=2.5, power_kw=120,
    empty=12.2, gross=20.8, axles=2, turn=11.0, grade=6.0, primary="overhead_wire", per_km=0.9,
    price=1_000_000, life_y=40, life_km=2_000_000, maint_km=1.0, maint_y=20_000, mdbf=20_000, noise=72, available="1949")


# =============================================================================
# Melbourne W-class tram
# =============================================================================
#
# 14.6 m (48 ft) and 2.74 m wide (the W5 and later), a drop-centre car: a low
# open centre between enclosed end saloons over the two bogies, sliding
# doors to the centre each side, green with cream bands, a pantograph.

W_L, W_W = 14.6, 2.74


def w_class(m):
    hl, W = W_L / 2 - 0.32, W_W     # the body; its rounded ends reach out to the full length
    bw = W - 0.02
    high, drop, belt, top = 1.0, 0.62, 1.55, 3.0
    c0, c1 = -1.6, 1.6        # the drop centre
    m.box("paint_black", -bw / 2 + 0.2, bw / 2 - 0.2, 0.42, high, -hl + 0.4, c0)
    m.box("paint_black", -bw / 2 + 0.2, bw / 2 - 0.2, 0.42, high, c1, hl - 0.4)
    m.box("paint_black", -bw / 2 + 0.1, bw / 2 - 0.1, 0.3, drop, c0, c1)
    for z0, z1, y0 in ((-hl, c0, high - 0.3), (c0, c1, drop - 0.2), (c1, hl, high - 0.3)):
        m.box("mel_green", -bw / 2, bw / 2, y0, belt, z0, z1)
        m.box("mel_cream", -bw / 2 - 0.005, bw / 2 + 0.005, belt - 0.12, belt, z0, z1)        # waist band
        m.box("mel_green", -bw / 2, bw / 2, belt, top - 0.35, z0, z1)
        m.box("mel_cream", -bw / 2 - 0.005, bw / 2 + 0.005, top - 0.35, top - 0.15, z0, z1)   # letterboard
    # The ends rounded off, windows all along, the centre's sliding doors.
    for sgn in (1, -1):
        z = sgn * hl
        # The rounded end in three bands: green dash, the windscreen, green above it.
        for mat, y0, y1 in (("mel_green", high - 0.3, belt + 0.1), ("glass", belt + 0.1, top - 0.45), ("mel_green", top - 0.45, top - 0.15)):
            cv.loft(m, mat, z - sgn * 0.01, bw, y0, y1, z + sgn * 0.3, bw - 0.7, y0, y1)
        m.box("paint_black", -bw / 2 + 0.25, bw / 2 - 0.25, 0.5, 0.68, *sorted((z, z + sgn * 0.3)))  # lifeguard tray
        lamps(m, sgn, z + sgn * 0.28, 1.1, 0.55)
    gaps = [(c0 + 0.05, c1 - 0.05)]
    cv.window_row(m, W, -hl + 0.4, hl - 0.4, belt + 0.12, top - 0.45, gaps, pane=1.0)
    cv.doors_both_sides(m, W, [-0.8, 0.8], 1.4, drop - 0.2, top - 0.45, leaf="varnish", frame="paint_black")
    m.taper("paint_grey", bw, bw - 0.6, top - 0.15, top + 0.1, -hl + 0.15, hl - 0.15, -hl + 0.5, hl - 0.5)
    m.box("paint_grey", -W / 4, W / 4, top + 0.1, top + 0.3, -hl + 1.5, hl - 1.5)             # clerestory
    split(m, [], [[hl - 3.0, -hl + 3.0]])  # in one piece, both bogies on the track (#1330)
    for z in (-hl + 3.0, hl - 3.0):
        cv.bogie_at(m, z, 1435, r=0.34, base=1.5)
    cv.pantograph(m, 0.0, top + 0.3, 5.2)


add("au-w-class-tram", "W-class tram, Melbourne",
    "A 14.6 m drop-centre tram on two bogies, green with cream bands, as Melbourne ran from the 1920s and runs on its "
    "City Circle today: standard gauge, 600 V, sliding doors to a low centre each side.",
    50, w_class, seats=52, standing=93, wheelchair=0, crew=1, doors=2, boarding=2.0, step_free=False, max_units=1,
    gauge=1435, power=("600V DC",), kind="tram", acc=0.9, brake=1.1, emergency=2.5, power_kw=150,
    empty=16.2, gross=27.1, axles=4, turn=15.0, grade=6.0, primary="overhead_wire", per_km=1.4,
    price=1_200_000, life_y=40, life_km=2_500_000, maint_km=1.2, maint_y=25_000, mdbf=20_000, noise=75, available="1935")


# =============================================================================
# Toronto's low-floor streetcar (#1317)
# =============================================================================
#
# Sourced: 30.20 m long, 2.54 m wide, 3.84 m high, 70 seats, 48.2 t, 70 km/h,
# "multi-articulated, six-axle" (TTC, Operating Statistics 2014); 251 places
# at a crush load, 132 at a service load, 36 ft curves (Transit Toronto, car
# 4506); five sections, Bo'+Bo'+Bo', four doors on the right only, 600 V DC, a
# trolley pole and a pantograph, in service from 31 August 2014 (Wikipedia,
# "Flexity Outlook (Toronto)"); single-ended, grades of 8 % (the TTC's
# specification of 2007, stevemunro.ca); about 6 million Canadian dollars a
# car, some 4.1 million euros. Estimates: how the length divides between the
# sections (the second and fourth are the long hung ones with the most
# standing room), the places of the bogies, doors, pantograph and pole, and
# the power, energy and upkeep.

TOR_L, TOR_W, TOR_H, TOR_FLOOR, TOR_GAUGE = 30.2, 2.54, 3.84, 0.35, 1495
TOR_ROOF = 3.35
TOR_JOINTS = (8.0, 1.8, -1.8, -8.0)
TOR_BOGIES = (10.2, 0.0, -10.2)


def tor_body(m, z0, z1, door_zs, equipment=None):
    """One section's body: dark skirt, red side with a white stripe under the black window band, red cantrail, grey roof."""
    W, bw = TOR_W, TOR_W - 0.04
    m.box("paint_black", -bw / 2 + 0.2, bw / 2 - 0.2, 0.22, TOR_FLOOR, z0 + 0.1, z1 - 0.1)
    m.box("tor_red", -bw / 2, bw / 2, TOR_FLOOR - 0.05, TOR_ROOF - 0.25, z0, z1)
    m.taper("paint_grey", bw, bw - 0.6, TOR_ROOF - 0.25, TOR_ROOF, z0, z1, z0 + 0.08, z1 - 0.08)
    cv.side_boxes(m, "livery_charcoal", W, 0.22, TOR_FLOOR + 0.05, z0 + 0.04, z1 - 0.04, proud=0.01)
    cv.side_boxes(m, "paint_white", W - 0.02, 0.98, 1.10, z0 + 0.02, z1 - 0.02, proud=0.01)
    cv.side_boxes(m, "paint_black", W - 0.02, 1.10, 2.72, z0 + 0.04, z1 - 0.04, proud=0.01)
    gaps = [(z - w / 2 - 0.12, z + w / 2 + 0.12) for z, w in door_zs]
    cv.window_row(m, W, z0 + 0.12, z1 - 0.12, 1.2, 2.6, gaps, pane=1.5)
    x = W / 2
    for g0, g1 in gaps:  # no doors on the left (+x): the windows run on
        m.box("glass", x - 0.03, x, 1.2, 2.6, g0 + 0.08, g1 - 0.08)
    for z, w in door_zs:
        if w > 1.0:
            door(m, -(W / 2 - 0.006), z, w, TOR_FLOOR, TOR_FLOOR + 2.15, leaf="glass", frame="tor_red")
        else:  # a single leaf, sliding back
            m.box("paint_black", -x + 0.004, -x + 0.036, TOR_FLOOR, TOR_FLOOR + 2.15, z - w / 2, z + w / 2)
            c = m.child("door-z", (-x + 0.006, TOR_FLOOR + 1.075, z))
            c.box("tor_red", -0.0035, 0.012, -1.075, 1.075, -w / 2, w / 2)
            c.box("glass", -0.005, 0.01, -0.95, 0.92, -w / 2 + 0.08, w / 2 - 0.08)
    if equipment:
        a, b = equipment
        m.taper("livery_charcoal", 1.7, 1.5, TOR_ROOF, TOR_H - 0.1, a, b, a + 0.1, b - 0.1)


def toronto_streetcar(m):
    hl, gap, bw = TOR_L / 2, cv.TRAM_GAP, TOR_W - 0.04
    carried = [[TOR_BOGIES[0]], [], [TOR_BOGIES[1]], [], [TOR_BOGIES[2]]]
    cab, second, middle, fourth, tail = split(m, TOR_JOINTS, carried)
    nose, stern = 1.3, 0.7
    j = TOR_JOINTS
    tor_body(cab, j[0] + gap / 2, hl - nose, [(hl - 2.05, 0.9)], equipment=(8.8, 12.4))
    tor_body(second, j[1] + gap / 2, j[0] - gap / 2, [(4.9, 1.3)], equipment=(2.6, 7.2))
    tor_body(middle, j[2] + gap / 2, j[1] - gap / 2, [])
    tor_body(fourth, j[3] + gap / 2, j[2] - gap / 2, [(-4.9, 1.3)])
    tor_body(tail, -hl + stern, j[3] - gap / 2, [(-hl + 2.6, 1.3)], equipment=(-12.6, -8.8))
    # The front: a red dash, the deep raked windscreen in a black mask, the destination display over it.
    z, tip = hl - nose, hl - 0.02
    cv.loft(cab, "tor_red", z, bw, TOR_FLOOR - 0.05, 1.15, tip, bw - 0.8, TOR_FLOOR, 1.05)
    cv.loft(cab, "paint_white", z, bw + 0.01, 0.98, 1.10, tip + 0.005, bw - 0.79, 0.90, 1.0)
    cv.loft(cab, "livery_charcoal", z, bw - 0.05, 0.22, TOR_FLOOR - 0.04, tip - 0.1, bw - 0.9, 0.25, TOR_FLOOR)
    cv.loft(cab, "glass", z, bw - 0.03, 1.14, TOR_ROOF - 0.45, tip - 0.35, bw - 0.95, 1.04, TOR_ROOF - 0.7)
    cv.loft(cab, "tor_red", z, bw, TOR_ROOF - 0.45, TOR_ROOF - 0.1, tip - 0.45, bw - 0.9, TOR_ROOF - 0.7, TOR_ROOF - 0.3)
    cab.box("paint_black", -0.75, 0.75, TOR_ROOF - 0.62, TOR_ROOF - 0.36, tip - 0.5, tip - 0.4)
    for sx in (-1, 1):
        head = cab.child("headlight+z", (sx * 0.62, 0.72, tip))
        head.box("light_head", -0.12, 0.12, -0.07, 0.07, -0.004, 0.018)
        rear = tail.child("taillight-z", (sx * 0.78, 1.3, -hl + 0.02))
        rear.box("light_tail", -0.08, 0.08, -0.16, 0.16, -0.018, 0.004)
        # A mirror arm on each side of the cab.
        cab.beam("paint_black", (sx * (bw / 2 - 0.12), 2.45, z + 0.25), (sx * (bw / 2 - 0.03), 2.3, z + 0.5), 0.04)
    # The back: upright and only a little rounded, with a rear window and no cab.
    z, tip = -hl + stern, -hl + 0.02
    cv.loft(tail, "tor_red", z, bw, TOR_FLOOR - 0.05, TOR_ROOF - 0.1, tip, bw - 0.5, TOR_FLOOR, TOR_ROOF - 0.3)
    tail.box("glass", -0.75, 0.75, 1.55, 2.6, tip - 0.015, tip + 0.02)
    tail.box("paint_white", -bw / 2 + 0.26, bw / 2 - 0.26, 0.98, 1.10, tip - 0.01, tip + 0.02)
    tail.box("paint_black", -0.6, 0.6, TOR_ROOF - 0.62, TOR_ROOF - 0.4, tip - 0.015, tip + 0.02)
    for n, zj in enumerate(j):
        bellows(m, n + 1, zj, gap, bw / 2 - 0.1, TOR_FLOOR + 0.05, TOR_ROOF - 0.08)
    for s, zb in ((cab, TOR_BOGIES[0]), (middle, TOR_BOGIES[1]), (tail, TOR_BOGIES[2])):
        for dz in (0.9, -0.9):
            for sx in (-1, 1):
                spin_wheel(s, "steel", sx * TOR_GAUGE / 2000.0, 0.3, zb + dz, 0.3, 0.12)
        s.box("paint_black", -0.95, 0.95, 0.2, TOR_FLOOR - 0.06, zb - 1.3, zb + 1.3)
    cv.pantograph(middle, 0.0, TOR_ROOF, 5.2)
    # The trolley pole, hooked down along the roof of the fourth section.
    fourth.box("paint_black", -0.25, 0.25, TOR_ROOF, TOR_ROOF + 0.2, -3.3, -2.5)
    fourth.beam("paint_black", (0, TOR_ROOF + 0.25, -2.9), (0, TOR_H - 0.06, -7.6), 0.06)
    fourth.box("paint_black", -0.2, 0.2, TOR_ROOF, TOR_H - 0.09, -7.4, -7.3)   # its hook


add("ca-toronto-streetcar", "Low-floor streetcar, Toronto",
    "A 30 m five-section low-floor streetcar in red for Toronto's 1495 mm track: it turns on curves of 11 m, its doors "
    "are on the right only and it has one cab, so it turns on loops; a pantograph, and a trolley pole for older wires.",
    70, toronto_streetcar, cabs=1, seats=70, standing=181, wheelchair=2, crew=1, doors=4, boarding=1.5, step_free=True, max_units=1,
    gauge=TOR_GAUGE, power=("600V DC",), kind="tram", acc=1.2, brake=1.2, emergency=2.8, power_kw=600,
    empty=48.2, gross=67.0, axles=6, turn=10.97, grade=8.0, primary="overhead_wire", per_km=3.5,
    price=4_100_000, life_y=30, life_km=2_500_000, maint_km=1.5, maint_y=30_000, mdbf=25_000, noise=76, available="2014")


# =============================================================================
# Writing
# =============================================================================

# The world region each tram is tagged with (#962): offered only where it is active.
REGION = {"tram-train": "europe", "hk-double-deck-tram": "east-asia", "au-w-class-tram": "oceania",
          "ca-toronto-streetcar": "north-america"}


def asset_toml(v, lo, hi, parts, sections):
    """country_vehicles' asset.toml, named for this script, with the cabs, the tram-train key and the sourced tightest curve."""
    text = cv.vehicle_toml(v, lo, hi, parts, sections, regions=REGION[v["id"]]).replace("Tools/assets/country_vehicles.py", SCRIPT)
    lines = text.split("\n")
    at = next(i for i, line in enumerate(lines) if line.startswith("gauge_mm = "))
    extra = []
    if v["cabs"]:
        extra.append(f"cabs = {v['cabs']}")
    # The tightest curve (#1258) sits in [vehicle_performance], where country_vehicles writes it for every tram:
    # this pack's sourced figure in place of the turning radius it defaults to.
    curve = f"min_curve_radius_m = {cv.fnum(SOURCES[v['id']][0])}"
    lines = [curve if line.startswith("min_curve_radius_m = ") else line for line in lines]
    if curve not in lines:
        perf = next(i for i, line in enumerate(lines) if line == "[vehicle_performance]")
        lines.insert(perf + 1, curve)
    if v["tram_train"]:
        # A tram that runs on from street track onto main-line track under a wire it takes (#1263, VehicleSpec.TramTrain).
        extra.append("tram_train = true")
    lines[at + 1:at + 1] = extra
    return "\n".join(lines)


def manifest():
    return ("# Trams the country packs do not cover: a tram-train and heritage trams of the world (#1264).\n"
            f"# Generated by {SCRIPT}; see docs/ASSETS.md.\n"
            f'id = "{PACK_ID}"\n'
            'name = "Rolling stock: trams of the world"\n'
            'description = "A dual-system tram-train for street wire and main lines, a Hong Kong double-deck tram, a '
            'Melbourne W-class tram and a Toronto low-floor streetcar."\n'
            'author = "OpenSquare"\n'
            f'version = "{PACKAGE_VERSION}"\n'
            'game = ">=0.1"\n'
            'kind = ["assets"]\n'
            'category = "vehicles"\n')


def write_pack(out, listing):
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {v["id"] for v in VEHICLES}
    if len(wanted) != len(VEHICLES):
        sys.exit(f"{PACK_ID}: duplicate vehicle ids")
    if wanted != set(SOURCES):
        sys.exit(f"{PACK_ID}: every vehicle needs its tightest curve in SOURCES")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    with open(os.path.join(out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(manifest())
    for v in VEHICLES:
        m = Mesh()
        v["build"](m)
        check_doors(v["id"], m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_toml(v, lo, hi, cv.moving_parts(m), sections_toml(m)))
        if listing:
            print(f"{v['id']:22} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    write_metas(out)
    print(f"{len(VEHICLES)} vehicles written to {os.path.relpath(out, REPO)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=PACKAGES_DIR, help="folder the package goes in")
    ap.add_argument("--list", action="store_true", help="print each vehicle's size and triangles")
    args = ap.parse_args()
    write_pack(os.path.join(args.out, PACK_ID), args.list)


if __name__ == "__main__":
    main()
