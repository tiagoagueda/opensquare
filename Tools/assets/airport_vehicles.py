#!/usr/bin/env python3
"""Generates the base game's pack of airport ground support vehicles, core.vehicles-airport.

    python3 Tools/assets/airport_vehicles.py [--out FOLDER] [--list]

The apron vehicles of #1425 (the research in #1405, "ground handling"): pushback tugs
with a tow bar and without, baggage tractors with their carts and the container and
pallet dollies, belt, hold and main-deck loaders, catering high-loaders, passenger
stairs, apron buses, ambulifts, fuel bowsers and hydrant dispensers, ground power and
pre-conditioned air units, toilet and water trucks, a cleaning van, a de-icer and a
follow-me car. Original designs at true size, drawn from a few shared parts; nothing
copies a make or model. Each model's length runs along Z with the front facing +Z.

Every model has
- a livery slot: the `handler_livery` material, neutral yellow in the file, that the game
  draws in the ground handler's colours (as `line_livery` is drawn in a line's colour);
- the flashing amber beacon airside rules ask for: a `beacon_amber` lamp, which glows
  and flashes at night like every `beacon_*` material;
- an electric version, `<id>-e`, for every vehicle that has an engine. It is the same
  body with a green charge flap and an "e" plate in place of the exhaust pipe, and
  battery energy in place of diesel. The trailers (carts and dollies) have none.

The service side, the one a vehicle presents to the aircraft, is the game's right-hand
side, which is glTF -X (the game negates X): asymmetric parts are drawn on -X.

Parts the views move are child nodes at rest in the lowered position:
    boom   a belt loader's or de-icer's boom, pivoting about X at its foot (+Z end rises)
    lift   a loader's deck, a catering truck's box or an ambulift's cabin: rises along +Y
    load   a dolly's container or pallet load, which the views show or hide

The tail stand and the chocks and cones, drawn-only props, are in core.europe-airports.
Deterministic, original work, MIT. See docs/ASSETS.md "The base game's airport vehicles".
"""

import argparse
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS, Mesh, write_glb  # noqa: E402
from europe_starter import REPO, write_metas  # noqa: E402
import asset_dates  # noqa: E402
from infra import recentre  # noqa: E402
from asset_pictures import with_picture  # noqa: E402
import europe_vehicles as ev  # noqa: E402

PACKAGE_ID = "core.vehicles-airport"
PACKAGE_VERSION = "1.0.0"
DEFAULT_OUT = os.path.join(REPO, "Assets", "StreamingAssets", "Packages", PACKAGE_ID)

MATERIALS.update({
    "handler_livery": (0.95, 0.78, 0.10, 0.2, 0.45),     # the handler's colours: the game draws this slot in them
    "beacon_amber": (1.00, 0.55, 0.02, 0.0, 0.3),        # the flashing amber airside beacon (beacon_*)
    "gse_electric": (0.10, 0.70, 0.35, 0.2, 0.4),        # the charge flap of an electric version
    "gse_label_e": (0.10, 0.45, 0.85, 0.2, 0.4),         # its "e" plate
})

R = -1  # the service side (the game's right) is glTF -X

GSE = []   # the vehicles, base and electric: dicts for ev.vehicle_toml


# =============================================================================
# Shared parts
# =============================================================================

def beacon(m, x, y, z):
    """The flashing amber beacon on a short stalk."""
    m.box("paint_grey", x - 0.09, x + 0.09, y, y + 0.1, z - 0.09, z + 0.09)
    m.frustum("beacon_amber", x, z, 0.12, 0.1, y + 0.1, y + 0.3, seg=8)


def wheel_pairs(m, width, zs, r, tw=0.26):
    for z in zs:
        for sx in (-1, 1):
            ev.spin_wheel(m, "tyre", sx * (width / 2 - tw / 2), r, z, r, tw)


def drive_mark(m, electric, x, y, z, side=R):
    """Where a diesel's exhaust pipe stands, an electric's charge flap and "e" plate sit (on the side, at x)."""
    if electric:
        m.box("gse_electric", x - 0.03, x + 0.03, y, y + 0.25, z - 0.2, z + 0.2)
        m.box("gse_label_e", x - 0.03, x + 0.03, y + 0.35, y + 0.65, z - 0.15, z + 0.15)
    else:
        m.tube("paint_black", (x, y, z), (x, y + 0.9, z), 0.07, 0.07, seg=6)


def cab(m, w, y0, y1, z0, z1, mat="handler_livery"):
    """A driver's cab: body, a windscreen on the +Z face, side windows."""
    m.box(mat, -w / 2, w / 2, y0, y1, z0, z1)
    m.box("glass", -w / 2 + 0.08, w / 2 - 0.08, y0 + (y1 - y0) * 0.35, y1 - 0.08, z1, z1 + 0.04)
    for sx in (-1, 1):
        m.box("glass", sx * w / 2 - 0.02 * sx - 0.02, sx * w / 2 + 0.02 * sx + 0.02, y0 + (y1 - y0) * 0.35, y1 - 0.08, z0 + 0.15, z1 - 0.15)


def lights(m, w, y, z):
    for sx in (-1, 1):
        m.box("light_warm", sx * (w / 2 - 0.3) - 0.15, sx * (w / 2 - 0.3) + 0.15, y, y + 0.12, z, z + 0.04)


def front_chassis(m, w, y0, y1, z0, z1, bumper=0.0):
    """What a cab stands on, ahead of a chassis that ends behind it: a frame between the front wheels, and a bumper."""
    m.box("handler_livery", -w / 2, w / 2, y0, y1, z0, z1)
    if bumper:
        m.box("handler_livery", -bumper / 2, bumper / 2, y0, y1, z1 - 0.3, z1)


def truck_chassis(m, w, z0, z1, y0=0.5, y1=0.85):
    m.box("paint_grey", -w / 2 + 0.15, w / 2 - 0.15, y0, y1, z0, z1)


# =============================================================================
# Registering
# =============================================================================

def gse(id, name, description, speed, kind="self", passengers=0, cargo=0.0):
    """A ground vehicle: its function builds into a Mesh as build(m, electric). A self-propelled one also registers
    its electric version, `<id>-e`; kind "trailer" has no engine and no version."""
    def wrap(fn):
        GSE.append(dict(id=id, name=name, description=description, mode="road", speed=speed, passengers=passengers,
                        cargo=cargo, build=lambda m: fn(m, False), electric=False, trailer=kind == "trailer"))
        if kind != "trailer":
            GSE.append(dict(id=id + "-e", name=name + " (electric)", description=description + " Battery-electric version.",
                            mode="road", speed=speed, passengers=passengers, cargo=cargo, build=lambda m: fn(m, True), electric=True, trailer=False))
        return fn
    return wrap


# =============================================================================
# Pushback tugs
# =============================================================================

@gse("gse-tug-towbar", "Pushback tug with tow bar", "A low conventional pushback tug with its 6 m tow bar, for narrow-body airliners and regional aircraft.", 25)
def tug_towbar(m, e):
    m.box("handler_livery", -1.3, 1.3, 0.35, 1.0, -2.8, 2.8)
    cab(m, 2.0, 1.0, 1.6, 0.4, 2.3)
    m.box("iron", -1.2, 1.2, 0.4, 0.9, -3.05, -2.8)                              # ballast
    wheel_pairs(m, 2.6, (-1.8, 1.8), 0.5, 0.4)
    lights(m, 2.6, 0.55, 2.8)
    beacon(m, 0.0, 1.6, 0.4 + 0.3)
    drive_mark(m, e, R * 1.3, 0.5, -0.9)
    for sx in (-1, 1):                                                           # the A-frame tow bar, trailing -Z
        m.beam("steel", (sx * 0.6, 0.55, -3.0), (0.0, 0.7, -8.8), 0.13)
    m.box("steel", -0.65, 0.65, 0.5, 0.62, -3.15, -3.0)
    m.tube("steel", (0.0, 0.7, -8.8), (0.0, 0.7, -9.0), 0.2, 0.2, seg=8)         # the nose-wheel coupling


def tbl_tug(m, e, w, length, h, wheel_r, cradle_w):
    """A towbarless tug: a wide low body and a cradle at the +Z end that lifts the nose wheel."""
    hl = length / 2
    m.box("handler_livery", -w / 2, w / 2, wheel_r * 0.6, h - 0.45, -hl, hl - 1.9)
    cab(m, w * 0.55, h - 0.45, h, -hl + 0.8, -hl + 3.0)
    for sx in (-1, 1):                                                           # the cradle's two arms
        m.box("handler_livery", sx * (cradle_w / 2) - 0.25, sx * (cradle_w / 2) + 0.25, wheel_r * 0.6, h - 0.7, hl - 2.2, hl)
        m.tube("rubber", (sx * (cradle_w / 2 - 0.35), h * 0.45, hl - 1.9), (sx * (cradle_w / 2 - 0.35), h * 0.45, hl - 0.2), 0.2, 0.2, seg=8)
    m.box("paint_grey", -cradle_w / 2, cradle_w / 2, wheel_r * 0.6, h * 0.45, hl - 2.2, hl - 1.9)
    wheel_pairs(m, w, (-hl + 1.5, hl - 3.0), wheel_r, 0.5)
    beacon(m, 0.0, h, -hl + 1.0)
    drive_mark(m, e, R * w / 2, wheel_r * 0.8, -hl + 3.6)
    lights(m, cradle_w + 0.6, wheel_r, hl)                                       # on the ends of the arms


@gse("gse-tug-towbarless", "Towbarless pushback tug", "A towbarless pushback tug that lifts the nose wheel into its cradle, for narrow-body airliners.", 32)
def tug_tbl(m, e):
    tbl_tug(m, e, 3.6, 7.5, 1.8, 0.6, 2.2)


@gse("gse-tug-towbarless-heavy", "Heavy towbarless pushback tug", "A heavy towbarless pushback tug for wide-body aircraft.", 32)
def tug_tbl_heavy(m, e):
    tbl_tug(m, e, 4.3, 9.0, 2.0, 0.7, 2.6)


# =============================================================================
# Baggage and cargo trains
# =============================================================================

@gse("gse-baggage-tractor", "Baggage tractor", "A small tractor that tows a train of baggage carts and container dollies.", 25)
def baggage_tractor(m, e):
    m.box("handler_livery", -0.7, 0.7, 0.3, 0.9, -1.5, 1.5)
    cab(m, 1.3, 0.9, 1.9, 0.1, 1.2)
    m.box("handler_livery", -0.65, 0.65, 1.9, 1.95, -0.1, 1.3)                    # roof
    for sx in (-1, 1):
        m.box("paint_black", sx * 0.6 - 0.03, sx * 0.6 + 0.03, 0.9, 1.9, -0.1, -0.06)  # open back of the cab
    wheel_pairs(m, 1.5, (-0.95, 1.0), 0.32, 0.22)
    m.box("steel", -0.1, 0.1, 0.4, 0.55, -1.7, -1.5)                              # the hitch
    beacon(m, 0.0, 1.95, 0.9)
    drive_mark(m, e, R * 0.7, 0.45, -0.6)
    lights(m, 1.5, 0.55, 1.5)


@gse("gse-baggage-cart", "Baggage cart", "A covered baggage cart for a train behind a baggage tractor, with a curtain at each end.", 25, kind="trailer", cargo=1.5)
def baggage_cart(m, e):
    m.box("paint_grey", -0.75, 0.75, 0.3, 0.45, -1.5, 1.5)                        # the bed
    m.box("handler_livery", -0.8, 0.8, 1.9, 2.1, -1.5, 1.5)                       # the roof
    for sx in (-1, 1):
        for z in (-1.45, 1.45):
            m.box("steel", sx * 0.75 - 0.03, sx * 0.75 + 0.03, 0.45, 1.9, z - 0.03, z + 0.03)
    for sx in (-1, 1):
        m.box("rubber", sx * 0.78 - 0.01, sx * 0.78 + 0.01, 0.5, 1.9, -1.4, 1.4)  # the side curtains
    wheel_pairs(m, 1.6, (-1.0, 1.0), 0.3, 0.2)
    m.box("steel", -0.04, 0.04, 0.4, 0.5, 1.5, 2.0 - 0.5)                         # drawbar
    beacon(m, 0.0, 2.1, -1.3)


def dolly_body(m, w, length, load):
    m.box("paint_grey", -w / 2, w / 2, 0.3, 0.55, -length / 2, length / 2)
    for sx in (-1, 1):
        m.box("handler_livery", sx * w / 2 - 0.06 * sx - 0.05, sx * w / 2 + 0.05 - 0.06 * sx, 0.3, 0.6, -length / 2, length / 2)  # the side rails
    n = int(length / 0.4)
    for i in range(n):
        z = -length / 2 + (i + 0.5) * length / n
        m.tube("steel", (-w / 2 + 0.2, 0.58, z), (w / 2 - 0.2, 0.58, z), 0.04, 0.04, seg=6)   # the roller deck
    wheel_pairs(m, w - 0.2, (-length / 2 + 0.4, length / 2 - 0.4), 0.22, 0.16)
    beacon(m, w / 2 - 0.2, 0.6, -length / 2 + 0.2)


@gse("gse-uld-dolly", "Container dolly", "A dolly for the LD3 containers of a wide-body's hold, with its container; a tractor tows a train of them.", 25, kind="trailer", cargo=1.6)
def uld_dolly(m, e):
    dolly_body(m, 2.4, 2.0, True)
    ld3 = m.child("load", (0.0, 0.6, 0.0))
    ld3.box("aluminium", -0.95, 0.95, 0.0, 1.1, -0.7, 0.7)                         # the LD3: 1.56 m wide, 1.63 m tall, with its cut corner
    ld3.box("aluminium", -0.95, 0.95, 1.1, 1.6, -0.7, 0.2)
    ld3.box("paint_grey", -0.9, 0.9, 1.1, 1.14, 0.2, 0.7)
    m.box("steel", -0.04, 0.04, 0.35, 0.45, 1.0, 1.5)                             # drawbar stub


@gse("gse-pallet-dolly", "Pallet dolly", "A dolly for a 96 in pallet of a freighter's main deck or a wide-body's hold, with a pallet and its net.", 25, kind="trailer", cargo=5.0)
def pallet_dolly(m, e):
    dolly_body(m, 2.7, 3.4, True)
    p = m.child("load", (0.0, 0.6, 0.0))
    p.box("aluminium", -1.2, 1.2, 0.0, 0.06, -1.5, 1.5)                            # the pallet
    p.box("paint_grey", -1.1, 1.1, 0.06, 1.4, -1.4, 1.4)                            # the freight under its net
    p.box("rubber", -1.12, 1.12, 0.06, 1.42, -1.42, -1.38)


# =============================================================================
# Loaders
# =============================================================================

@gse("gse-belt-loader", "Belt loader", "A belt loader: a conveyor boom on a small truck that raises to the hold door of an aircraft to load loose baggage.", 25)
def belt_loader(m, e):
    m.box("handler_livery", -1.05, 1.05, 0.4, 1.0, -3.6, 2.2)
    cab(m, 1.0, 1.0, 1.9, -0.4, 1.3)                                                # the cab, beside the belt
    m.box("handler_livery", -0.5, 0.5, 1.9, 1.95, -0.45, 1.35)
    m.box("handler_livery", -1.0, 0.0, 1.0, 1.1, -3.6, 2.2)
    wheel_pairs(m, 2.1, (-2.4, 1.9), 0.38, 0.3)
    boom = m.child("boom", (0.0, 1.1, -3.0))                                        # hinged at the rear; the +Z end rises
    boom.box("paint_grey", -0.95, -0.05, 0.0, 0.25, 0.0, 7.4)
    boom.box("rubber", -0.85, -0.15, 0.25, 0.3, 0.0, 7.4)                           # the belt
    for x in (-0.95, -0.05):
        boom.box("handler_livery", x - 0.04, x + 0.04, 0.0, 0.6, 0.0, 7.4)           # its side guards
    boom.box("paint_black", -0.95, -0.05, 0.0, 0.6, 7.4, 7.5)                       # bumper at the aircraft end
    beacon(m, 0.5, 1.95, 0.4)
    drive_mark(m, e, -R * 1.05, 0.5, -1.4)
    lights(m, 2.1, 0.7, 2.2)


@gse("gse-hold-loader", "Hold loader", "A lower-deck loader: a roller platform on a heavy chassis that rises to the hold door, to move containers and pallets between a dolly and an aircraft's hold.", 25)
def hold_loader(m, e):
    m.box("handler_livery", -1.5, 1.5, 0.4, 1.0, -4.6, 2.0)
    front_chassis(m, 1.8, 0.4, 1.0, 2.0, 3.6)
    cab(m, 1.8, 1.0, 2.0, 2.0, 3.6)
    wheel_pairs(m, 3.4, (-3.3, 2.4), 0.5, 0.4)
    for sx in (-1, 1):                                                               # the scissors, folded
        m.beam("steel", (sx * 1.2, 1.05, -4.2), (sx * 1.2, 1.5, 1.2), 0.12)
    deck = m.child("lift", (0.0, 1.5, 0.0))
    deck.box("paint_grey", -1.6, 1.6, 0.0, 0.18, -4.8, 1.2)                          # the platform
    for i in range(10):
        deck.tube("steel", (-1.4, 0.22, -4.5 + i * 0.55), (1.4, 0.22, -4.5 + i * 0.55), 0.05, 0.05, seg=6)
    for sx in (-1, 1):
        deck.box("handler_livery", sx * 1.6 - 0.03, sx * 1.6 + 0.03, 0.0, 0.7, -4.8, 1.2)   # the side rails
    deck.box("paint_black", -1.6, 1.6, 0.0, 0.5, 1.2, 1.3)                           # bumper
    beacon(m, 0.0, 2.0, 2.4)
    drive_mark(m, e, R * 1.5, 0.5, -1.0)
    lights(m, 1.8, 0.7, 3.6)


@gse("gse-main-deck-loader", "Main-deck loader", "A main-deck loader for freighters: a large roller platform on a scissor lift that rises to the main-deck cargo door, 3.6 to 5.6 m up.", 20)
def main_deck_loader(m, e):
    m.box("handler_livery", -1.8, 1.8, 0.5, 1.2, -5.0, 3.5)
    front_chassis(m, 2.0, 0.5, 1.2, 3.5, 5.0)
    cab(m, 2.0, 1.2, 2.5, 3.5, 5.0)
    wheel_pairs(m, 4.3, (-3.6, 3.4), 0.6, 0.5)
    for sx in (-1, 1):
        m.beam("steel", (sx * 1.5, 1.25, -4.6), (sx * 1.5, 1.7, 2.0), 0.14)
    deck = m.child("lift", (0.0, 1.7, 0.0))
    deck.box("paint_grey", -2.1, 2.1, 0.0, 0.2, -5.4, 3.0)
    for i in range(14):
        deck.tube("steel", (-1.9, 0.25, -5.0 + i * 0.55), (1.9, 0.25, -5.0 + i * 0.55), 0.05, 0.05, seg=6)
    for sx in (-1, 1):
        deck.box("handler_livery", sx * 2.1 - 0.03, sx * 2.1 + 0.03, 0.0, 0.8, -5.4, 3.0)
    deck.box("paint_black", -2.1, 2.1, 0.0, 0.6, 3.0, 3.12)
    beacon(m, 0.0, 2.5, 4.0)
    drive_mark(m, e, R * 1.8, 0.6, -1.5)
    lights(m, 2.0, 0.9, 5.0)


# =============================================================================
# Catering, stairs, buses, ambulifts
# =============================================================================

def catering(m, e, length, h, box_len, box_h):
    """A catering high-loader: a truck chassis and a box on a scissor lift, with its bridge to the aircraft door."""
    hl = length / 2
    m.box("handler_livery", -1.1, 1.1, 0.5, 1.2, -hl, hl - 2.6)
    front_chassis(m, 1.7, 0.5, 1.2, hl - 2.6, hl - 0.4, bumper=2.2)
    cab(m, 2.2, 1.2, 2.5, hl - 2.6, hl - 0.4)
    wheel_pairs(m, 2.5, (-hl + 1.6, hl - 1.5), 0.5, 0.3)
    for sx in (-1, 1):                                                              # the scissor, folded
        m.beam("steel", (sx * 0.9, 1.25, -hl + 1.0), (sx * 0.9, 1.9, hl - 3.4), 0.1)
        m.beam("steel", (sx * 0.9, 1.9, -hl + 1.0), (sx * 0.9, 1.25, hl - 3.4), 0.1)
    box = m.child("lift", (0.0, 1.9, 0.0))
    box.box("aluminium", -1.2, 1.2, 0.0, box_h, -hl + 0.2, -hl + 0.2 + box_len)      # the box
    box.box("paint_white", -1.22, 1.22, box_h - 0.15, box_h, -hl + 0.2, -hl + 0.2 + box_len)
    for sx in (-1, 1):
        box.box("handler_livery", sx * 1.2 - 0.02, sx * 1.2 + 0.02, 0.2, 0.8, -hl + 0.5, -hl - 0.1 + box_len)
    box.box("rubber", -1.2, 1.2, 0.0, box_h - 0.2, -hl + 0.2 + box_len, -hl + 0.2 + box_len + 0.3)   # the bridge's seal against the door
    beacon(m, 0.0, 2.5, hl - 1.4)
    drive_mark(m, e, R * 1.1, 0.5, -hl + 3.2)
    lights(m, 2.2, 0.8, hl - 0.4)


@gse("gse-catering-truck", "Catering truck", "A catering high-loader: a box on a scissor lift that rises to an aircraft's door sill, up to 6 m, to swap the galley trolleys.", 30)
def catering_truck(m, e):
    catering(m, e, 9.5, 3.8, 5.6, 2.2)


@gse("gse-catering-truck-a380", "Upper-deck catering truck", "A tall catering high-loader whose box rises to an upper-deck door sill, up to 8.5 m.", 30)
def catering_truck_upper(m, e):
    catering(m, e, 10.0, 4.0, 5.8, 2.3)


@gse("gse-stairs", "Passenger stairs", "Self-propelled passenger stairs with a canopy platform at the aircraft door, for stands without a bridge.", 20)
def stairs(m, e):
    m.box("handler_livery", -1.2, 1.2, 0.45, 1.0, -3.2, 3.3)                         # the chassis
    m.box("handler_livery", 0.15, 1.2, 1.0, 2.0, 1.9, 3.3)                           # the cab, beside the stair, under the platform
    m.box("glass", 0.2, 1.15, 1.35, 1.95, 3.3, 3.34)
    m.box("glass", 1.2, 1.24, 1.35, 1.95, 2.0, 3.2)
    wheel_pairs(m, 2.5, (-2.2, 2.4), 0.45, 0.3)
    n = 14                                                                           # the stair runs back and down from the platform
    for i in range(n):
        t = i / (n - 1)
        z = 1.5 - t * 5.5
        y = 2.7 - t * 2.3
        m.box("aluminium", -0.65, 0.2, y - 0.1, y, z - 0.25, z + 0.25)
    for x in (-0.7, 0.25):
        m.beam("handler_livery", (x, 3.5, 1.6), (x, 1.3, -4.1), 0.1)                 # the stringers and rails
    m.box("aluminium", -1.2, 1.2, 2.7, 2.85, 1.6, 3.4)                               # the platform
    m.box("handler_livery", -1.25, 1.25, 3.4, 3.5, 1.5, 3.5)                         # the canopy at the door
    for sx in (-1, 1):
        m.box("steel", sx * 1.2 - 0.04, sx * 1.2 + 0.04, 2.85, 3.4, 1.6, 3.4)
    m.box("rubber", -1.2, 1.2, 2.7, 3.4, 3.4, 3.55)                                  # the bumper, which meets the fuselage
    beacon(m, 0.7, 2.0, 2.4)
    drive_mark(m, e, -R * 1.2, 0.5, -1.0)


@gse("gse-apron-bus", "Apron bus", "A low-floor apron bus with three wide doors on each side, for 110 passengers between a terminal gate and an aircraft on a remote stand.", 30, passengers=110)
def apron_bus(m, e):
    L, W, H = 13.8, 3.0, 3.1
    hl = L / 2
    m.box("handler_livery", -W / 2, W / 2, 0.3, H - 0.1, -hl, hl)
    m.box("paint_white", -W / 2 + 0.05, W / 2 - 0.05, H - 0.1, H, -hl + 0.2, hl - 0.2)
    m.box("glass", -W / 2 + 0.1, W / 2 - 0.1, 1.6, 2.7, hl, hl + 0.03)               # the wide windscreen
    for sx in (-1, 1):
        m.box("glass", sx * W / 2 - 0.02 * sx - 0.02, sx * W / 2 + 0.02 * sx + 0.02, 1.6, 2.6, -hl + 0.5, hl - 0.5)
        for z in (-hl * 0.6, 0.0, hl * 0.6):
            m.box("paint_black", sx * W / 2 - 0.03 * sx - 0.04, sx * W / 2 + 0.03 * sx + 0.04, 0.35, 2.55, z - 0.9, z + 0.9)   # the doors
    wheel_pairs(m, W, (-hl + 2.2, hl - 2.2), 0.5, 0.3)
    m.box("paint_grey", -W / 2 + 0.2, W / 2 - 0.2, 0.15, 0.3, -hl + 0.5, hl - 0.5)
    beacon(m, 0.0, H, hl - 2.0)
    drive_mark(m, e, -R * W / 2, 0.5, -hl + 1.0)


@gse("gse-ambulift", "Ambulift", "An ambulift for passengers of reduced mobility: a cabin on a scissor lift that rises to the aircraft door, up to 6 m.", 30)
def ambulift(m, e):
    hl = 5.0
    m.box("handler_livery", -1.1, 1.1, 0.5, 1.2, -hl, hl - 2.6)
    front_chassis(m, 1.7, 0.5, 1.2, hl - 2.6, hl - 0.4, bumper=2.2)
    cab(m, 2.2, 1.2, 2.5, hl - 2.6, hl - 0.4)
    wheel_pairs(m, 2.5, (-hl + 1.6, hl - 1.5), 0.5, 0.3)
    for sx in (-1, 1):
        m.beam("steel", (sx * 0.9, 1.25, -hl + 1.0), (sx * 0.9, 1.9, hl - 3.4), 0.1)
        m.beam("steel", (sx * 0.9, 1.9, -hl + 1.0), (sx * 0.9, 1.25, hl - 3.4), 0.1)
    c = m.child("lift", (0.0, 1.9, 0.0))
    c.box("paint_white", -1.2, 1.2, 0.0, 1.9, -hl + 0.3, hl - 3.0)                    # the cabin
    c.box("glass", -1.22, 1.22, 0.8, 1.6, -hl + 0.6, hl - 3.3)
    c.box("blue_paint", -1.23, 1.23, 1.68, 1.88, -hl + 0.28, hl - 3.02)              # the PRM stripe, just under the roof
    c.box("rubber", -1.2, 1.2, 0.0, 1.9, hl - 3.0, hl - 2.8)
    beacon(m, 0.0, 2.5, hl - 1.4)
    drive_mark(m, e, R * 1.1, 0.5, -hl + 3.0)
    lights(m, 2.2, 0.8, hl - 0.4)


# =============================================================================
# Fuel
# =============================================================================

@gse("gse-fuel-truck", "Fuel bowser", "An aviation fuel bowser: a 30 000 litre tanker with a hose reel, a filter vessel and a platform at the rear, to refuel an aircraft from its tank.", 40, cargo=24.0)
def fuel_truck(m, e):
    hl = 6.0
    truck_chassis(m, 2.5, -hl, hl - 2.5)
    cab(m, 2.4, 0.85, 2.5, hl - 2.5, hl - 0.4)
    m.box("handler_livery", -1.2, 1.2, 0.5, 1.2, hl - 2.6, hl - 0.4)
    wheel_pairs(m, 2.5, (-hl + 1.6, -hl + 3.0, hl - 1.3), 0.5, 0.3)
    m.tube("paint_silver", (0, 2.0, -hl + 0.2), (0, 2.0, hl - 2.9), 1.15, 1.15, seg=14)    # the tank
    m.tube("handler_livery", (0, 2.0, -hl + 0.2), (0, 2.0, -hl + 0.5), 1.17, 1.17, seg=14)
    m.box("paint_grey", -0.75, 0.75, 1.0, 1.8, -hl, -hl + 0.5)                              # the rear cabinet: hose reel and filter
    m.tube("steel", (0.0, 1.4, -hl - 0.05), (0.0, 1.4, -hl - 0.2), 0.45, 0.45, seg=10)
    m.box("paint_grey", -1.2, 1.2, 3.1, 3.2, -hl + 1.0, -hl + 3.0)                           # the top platform
    for sx in (-1, 1):
        m.box("steel", sx * 1.2 - 0.03, sx * 1.2 + 0.03, 3.2, 3.6, -hl + 1.0, -hl + 3.0)
    beacon(m, 0.0, 2.5, hl - 1.4)
    m.box("yellow_paint", -1.25, 1.25, 1.1, 1.35, -hl + 1.2, hl - 3.0)                      # a hazard band along the tank
    drive_mark(m, e, R * 1.2, 0.5, hl - 3.8)


@gse("gse-hydrant-dispenser", "Hydrant dispenser", "A hydrant dispenser: a platform truck that couples to an apron's fuel hydrant pit and pumps through its filter and hose to an aircraft, with a raised platform for the operator.", 30)
def hydrant_dispenser(m, e):
    hl = 4.25
    truck_chassis(m, 2.5, -hl, hl - 2.4)
    cab(m, 2.3, 0.85, 2.2, hl - 2.4, hl - 0.4)
    m.box("handler_livery", -1.2, 1.2, 0.5, 1.1, hl - 2.5, hl - 0.4)
    wheel_pairs(m, 2.5, (-hl + 1.3, hl - 1.3), 0.5, 0.3)
    m.box("paint_grey", -1.2, 1.2, 1.1, 1.3, -hl + 0.2, hl - 2.6)                             # the deck
    m.tube("paint_silver", (0.6, 1.9, -hl + 0.8), (0.6, 1.9, hl - 3.2), 0.55, 0.55, seg=10)  # the filter vessel
    m.tube("steel", (-0.6, 1.7, -hl + 0.8), (-0.6, 1.7, -hl + 1.4), 0.4, 0.4, seg=10)         # the hose reel
    for sx in (-1, 1):
        m.box("steel", sx * 1.2 - 0.03, sx * 1.2 + 0.03, 1.3, 1.9, -hl + 0.2, hl - 2.6)       # the rail round the deck
    m.beam("steel", (0.0, 0.7, -hl), (0.0, 0.6, -hl - 0.6), 0.1)                              # the pit coupling arm
    beacon(m, 0.0, 2.2, hl - 1.4)
    drive_mark(m, e, R * 1.2, 0.5, -0.5)


# =============================================================================
# Ground power and air, service trucks, de-icer, follow-me
# =============================================================================

@gse("gse-gpu", "Ground power unit", "A mobile 400 Hz ground power unit on a small chassis, with its cable reel, to power an aircraft at a stand without a fixed unit.", 15)
def gpu(m, e):
    m.box("handler_livery", -0.9, 0.9, 0.4, 1.7, -1.75, 1.75)
    m.box("paint_grey", -0.85, 0.85, 1.7, 1.78, -1.7, 1.7)
    for sx in (-1, 1):
        m.box("steel", sx * 0.9 - 0.02, sx * 0.9 + 0.02, 0.6, 1.5, -1.5, -0.3)           # louvres
    m.tube("paint_black", (R * 0.95, 1.0, 0.9), (R * 1.05, 1.0, 0.9), 0.4, 0.4, seg=10)    # the cable reel on the service side
    wheel_pairs(m, 1.8, (-1.1, 1.1), 0.3, 0.2)
    beacon(m, 0.0, 1.78, 1.2)
    drive_mark(m, e, -R * 0.9, 0.7, -0.9)


@gse("gse-pca", "Pre-conditioned air unit", "A pre-conditioned air unit: a cooling and heating plant on a chassis with a large flexible air hose that blows conditioned air into the cabin at the stand.", 15)
def pca(m, e):
    m.box("handler_livery", -0.9, 0.9, 0.4, 2.0, -1.5, 1.5)
    m.box("paint_grey", -0.85, 0.85, 2.0, 2.08, -1.45, 1.45)
    m.tube("paint_grey", (0.0, 2.1, -0.6), (0.0, 2.1, 0.6), 0.35, 0.35, seg=10)            # the condenser fan
    m.tube("paint_silver", (R * 0.9, 1.3, -1.2), (R * 0.95, 0.4, -0.2), 0.25, 0.25, seg=8)   # the hose to the aircraft, laid out
    m.tube("paint_silver", (R * 0.95, 0.4, -0.2), (R * 0.95, 0.3, 1.0), 0.25, 0.25, seg=8)
    wheel_pairs(m, 1.8, (-0.9, 0.9), 0.3, 0.2)
    beacon(m, 0.0, 2.08, 1.0)
    drive_mark(m, e, -R * 0.9, 0.7, -0.8)


def service_truck(m, e, tank_mat, band_mat):
    """A toilet or water service truck: a chassis, a cab, a tank and a lifting service platform at the rear."""
    hl = 3.25
    truck_chassis(m, 2.3, -hl, hl - 2.0)
    cab(m, 2.2, 0.8, 2.2, hl - 2.0, hl - 0.3)
    m.box("handler_livery", -1.1, 1.1, 0.5, 1.1, hl - 2.1, hl - 0.3)
    wheel_pairs(m, 2.3, (-hl + 1.2, hl - 1.2), 0.5, 0.3)
    m.tube(tank_mat, (0.0, 1.8, -hl + 0.6), (0.0, 1.8, hl - 2.2), 0.95, 0.95, seg=12)
    m.tube(band_mat, (0.0, 1.8, 0.4), (0.0, 1.8, 0.8), 0.97, 0.97, seg=12)
    m.box("paint_grey", -0.9, 0.9, 0.9, 1.1, -hl + 0.2, -hl + 0.7)                             # the rear platform
    m.box("paint_grey", R * 1.0 - 0.3, R * 1.0 + 0.3, 1.0, 2.2, -hl + 0.6, -hl + 1.4)         # the service cabinet on the service side
    beacon(m, 0.0, 2.2, hl - 1.2)
    drive_mark(m, e, -R * 1.1, 0.5, 0.0)


@gse("gse-lav-truck", "Toilet service truck", "A toilet service truck: a waste tank and a rinse tank on a truck, with a rear platform and hose connections for an aircraft's lavatory service panel.", 30)
def lav_truck(m, e):
    service_truck(m, e, "paint_grey", "paint_black")


@gse("gse-water-truck", "Potable water truck", "A potable water truck: a stainless tank on a truck, with a rear platform and a hose for an aircraft's water service panel.", 30)
def water_truck(m, e):
    service_truck(m, e, "paint_silver", "blue_paint")


@gse("gse-cleaning-van", "Cabin cleaning van", "A high-roofed van with a crew compartment and a stowage area, for the cabin cleaning crew and its trolleys.", 40)
def cleaning_van(m, e):
    hl = 3.0
    m.box("handler_livery", -1.1, 1.1, 0.4, 2.3, -hl, hl - 1.6)
    cab(m, 2.2, 0.4, 1.9, hl - 1.6, hl)
    m.box("paint_white", -1.12, 1.12, 2.3, 2.4, -hl + 0.1, hl - 1.7)
    for sx in (-1, 1):
        m.box("glass", sx * 1.1 - 0.02, sx * 1.1 + 0.02, 1.2, 2.0, -hl + 0.5, hl - 2.2)
    m.box("paint_black", -0.9, 0.9, 0.5, 1.9, -hl - 0.02, -hl)                                # rear doors
    wheel_pairs(m, 2.2, (-hl + 1.0, hl - 0.9), 0.4, 0.25)
    beacon(m, 0.0, 2.4, 0.0)
    drive_mark(m, e, R * 1.1, 0.5, -1.4)


@gse("gse-deicer", "De-icing truck", "A de-icing truck: a glycol tank and a heated fluid plant on a heavy chassis, with a boom and basket that rises to 14 m to spray an aircraft's wings and tail from above.", 30)
def deicer(m, e):
    hl = 5.25
    truck_chassis(m, 2.6, -hl, hl - 2.5)
    cab(m, 2.5, 0.85, 2.7, hl - 2.5, hl - 0.4)
    m.box("handler_livery", -1.3, 1.3, 0.5, 1.2, hl - 2.6, hl - 0.4)
    wheel_pairs(m, 2.6, (-hl + 1.6, -hl + 3.0, hl - 1.3), 0.5, 0.3)
    m.tube("handler_livery", (0, 1.9, -hl + 0.4), (0, 1.9, hl - 3.2), 1.0, 1.0, seg=12)         # the fluid tank
    m.box("paint_grey", -1.2, 1.2, 0.85, 1.0, -hl + 0.2, hl - 2.7)
    b = m.child("boom", (0.0, 2.4, -hl + 2.2))                                                   # pivots at its foot
    b.box("paint_grey", -0.25, 0.25, 0.0, 0.6, 0.0, 6.0)
    b.box("handler_livery", -0.6, 0.6, 0.55, 1.35, 5.4, 6.8)                                     # the basket, folded forward
    b.box("glass", -0.55, 0.55, 0.8, 1.3, 6.8, 6.82)
    b.tube("steel", (0.0, 0.45, 6.4), (0.0, 0.45, 7.6), 0.05, 0.05, seg=6)                       # the nozzle
    beacon(m, 0.0, 2.7, hl - 1.4)
    drive_mark(m, e, R * 1.3, 0.5, -1.0)


@gse("gse-follow-me", "Follow-me car", "A follow-me car with a chequered roof sign and a light bar, which leads an aircraft to its stand or a visitor onto the apron.", 60, passengers=2)
def follow_me(m, e):
    m.box("handler_livery", -0.95, 0.95, 0.35, 0.95, -2.35, 2.35)
    m.box("handler_livery", -0.9, 0.9, 0.95, 1.5, -1.0, 1.4)
    m.box("glass", -0.88, 0.88, 1.0, 1.45, 1.4, 1.5)
    for sx in (-1, 1):
        m.box("glass", sx * 0.9 - 0.02, sx * 0.9 + 0.02, 1.0, 1.45, -0.9, 1.3)
    wheel_pairs(m, 1.9, (-1.4, 1.4), 0.35, 0.22)
    m.box("paint_white", -0.7, 0.7, 1.5, 1.8, -0.2, 0.9)                                       # the sign box
    for i in range(4):                                                                         # the chequered pattern
        for j in range(2):
            if (i + j) % 2 == 0:
                m.box("paint_black", -0.65 + i * 0.325, -0.65 + (i + 1) * 0.325, 1.55, 1.75, -0.18 + j * 0.54 - 0.0, -0.18 + j * 0.54 + 0.54 - 0.0 + 0.0)
    beacon(m, 0.0, 1.8, -0.7)
    drive_mark(m, e, R * 0.95, 0.5, -1.7)
    lights(m, 1.9, 0.6, 2.35)


# =============================================================================
# The numbers: per vehicle, then per version
# =============================================================================

# id: (crew, doors, boarding_s, step_free, cargo_m3, cargo_kind, loading_min, max_units,
#      power_kw, empty_t, gross_t, turn_m, price_eur, diesel_l_per_km, battery_kwh_per_km, range_km (diesel), range_km (battery),
#      first year). Plain estimates [E] of the typical vehicle of each kind: sources in docs/ASSETS.md.
DATA = {
    "gse-tug-towbar":           (1, 0, 0, False, 0, "", 0, 1, 100, 9.0, 12.0, 7.0, 180_000, 0.80, 3.0, 300, 80, 1950),
    "gse-tug-towbarless":       (1, 0, 0, False, 0, "", 0, 1, 190, 18.0, 22.0, 8.0, 750_000, 1.60, 6.0, 250, 60, 1990),
    "gse-tug-towbarless-heavy": (1, 0, 0, False, 0, "", 0, 1, 330, 34.0, 40.0, 10.0, 1_400_000, 2.80, 10.0, 250, 50, 1990),
    "gse-baggage-tractor":      (1, 0, 0, False, 0, "", 0, 4, 40, 2.2, 2.7, 4.0, 45_000, 0.25, 0.7, 250, 90, 1950),
    "gse-baggage-cart":         (0, 0, 0, False, 8.5, "general", 6, 4, 0, 0.6, 2.1, 4.0, 9_000, 0, 0, 0, 0, 1950),
    "gse-uld-dolly":            (0, 0, 0, False, 4.5, "container", 6, 4, 0, 0.9, 2.5, 4.5, 8_000, 0, 0, 0, 0, 1970),
    "gse-pallet-dolly":         (0, 0, 0, False, 13.0, "container", 8, 4, 0, 1.0, 6.0, 5.0, 10_000, 0, 0, 0, 0, 1970),
    "gse-belt-loader":          (1, 0, 0, False, 0, "", 0, 1, 55, 3.2, 3.7, 6.5, 120_000, 0.35, 1.0, 250, 80, 1960),
    "gse-hold-loader":          (1, 0, 0, False, 0, "", 0, 1, 90, 9.0, 12.0, 8.0, 300_000, 0.60, 2.0, 250, 60, 1970),
    "gse-main-deck-loader":     (1, 0, 0, False, 0, "", 0, 1, 110, 15.0, 20.0, 9.0, 600_000, 0.90, 3.2, 250, 50, 1970),
    "gse-catering-truck":       (1, 0, 0, False, 0, "", 0, 1, 150, 9.0, 12.0, 8.0, 280_000, 0.35, 1.6, 300, 70, 1970),
    "gse-catering-truck-a380":  (1, 0, 0, False, 0, "", 0, 1, 170, 11.0, 14.0, 8.5, 340_000, 0.40, 1.8, 300, 70, 2007),
    "gse-stairs":               (1, 0, 0, False, 0, "", 0, 1, 60, 3.2, 4.0, 6.0, 90_000, 0.25, 1.0, 250, 80, 1950),
    "gse-apron-bus":            (1, 3, 1.5, True, 0, "", 0, 1, 150, 11.0, 20.0, 10.5, 340_000, 0.55, 1.8, 400, 120, 1960),
    "gse-ambulift":             (1, 0, 0, False, 0, "", 0, 1, 110, 9.0, 11.0, 8.0, 420_000, 0.45, 1.8, 300, 70, 1995),
    "gse-fuel-truck":           (1, 0, 0, False, 30.0, "liquid", 12, 1, 220, 12.0, 36.0, 9.5, 450_000, 0.55, 2.2, 400, 90, 1950),
    "gse-hydrant-dispenser":    (1, 0, 0, False, 0, "", 0, 1, 150, 7.0, 9.0, 8.5, 380_000, 0.40, 1.8, 300, 70, 1960),
    "gse-gpu":                  (1, 0, 0, False, 0, "", 0, 1, 20, 1.8, 2.0, 4.0, 60_000, 0.15, 0.5, 100, 50, 1960),
    "gse-pca":                  (1, 0, 0, False, 0, "", 0, 1, 25, 2.0, 2.4, 4.0, 75_000, 0.15, 0.5, 100, 50, 1980),
    "gse-lav-truck":            (1, 0, 0, False, 0.8, "liquid", 10, 1, 120, 6.5, 9.0, 7.5, 190_000, 0.35, 1.5, 300, 70, 1960),
    "gse-water-truck":          (1, 0, 0, False, 1.2, "water", 10, 1, 120, 6.5, 9.0, 7.5, 170_000, 0.35, 1.5, 300, 70, 1960),
    "gse-cleaning-van":         (1, 0, 0, False, 0, "", 0, 1, 90, 3.0, 4.5, 6.0, 70_000, 0.15, 0.5, 400, 150, 1970),
    "gse-deicer":               (1, 0, 0, False, 8.0, "liquid", 10, 1, 250, 20.0, 26.0, 10.0, 900_000, 0.80, 4.0, 300, 60, 1970),
    "gse-follow-me":            (1, 2, 3.0, False, 0, "", 0, 1, 90, 1.5, 1.9, 5.5, 38_000, 0.10, 0.2, 500, 200, 1960),
}


AXLES = {"gse-fuel-truck": 4, "gse-tug-towbarless-heavy": 4, "gse-deicer": 3, "gse-main-deck-loader": 3}


def register_data():
    """Puts every vehicle's rows into europe_vehicles' tables, so its writer serves this pack too."""
    for v in GSE:
        base = v["id"][:-2] if v["electric"] else v["id"]
        (crew, doors, boarding, step_free, m3, kind, loading, units, kw, empty, gross, turn, price, l_km, kwh_km, rng_d, rng_e, year) = DATA[base]
        vid = v["id"]
        pax = v["passengers"]
        seats, standing = (22, pax - 22) if pax > 4 else (pax, 0)
        ev.CAPACITY[vid] = (seats, standing, 2 if pax > 20 else 0, crew, m3, kind, doors, boarding, step_free, loading, units)
        trailer = v["trailer"]
        ev.PERFORMANCE[vid] = (0 if trailer else 1.0, 0.4 if trailer else 1.2, 0.6 if trailer else 2.5, kw, empty, gross, AXLES.get(base, 2), turn, 0 if trailer else 12)
        if trailer:
            ev.ENERGY[vid] = ("none", 0, 0, None, 0, 0, "single", 0, 0, 0, 0)
        elif v["electric"]:
            ev.ENERGY[vid] = ("battery", kwh_km, rng_e, None, 0, 0, "single", 0, 0, 0, 62)
        else:
            ev.ENERGY[vid] = ("diesel", l_km, rng_d, None, 0, 0, "single", round(l_km * 2640), round(l_km * 8.0, 2), round(l_km * 25), 78)
        life_y = 12 if not trailer else 20
        ev.COSTS[vid] = (round(price * (1.35 if v["electric"] else 1.0)), life_y, 250_000 if not trailer else 400_000, "straight_line", 8,
                         0.15 if not trailer else 0.02, 1500 if not trailer else 300, 4, 20_000 if not trailer else 200_000, 0.6)
        ev.ROLES[vid] = "other"
        v["year"] = str(year)
        # Dates: the first year of the kind, electric versions from 2010.
        asset_dates.DATES[vid] = (str(max(year, 2010)) if v["electric"] else str(year), None)


# =============================================================================
# Writing
# =============================================================================

MANIFEST = f"""# The base game's airport ground support vehicles: tugs, tractors, dollies, loaders, catering, stairs, buses, fuel and service trucks.
# Generated by Tools/assets/airport_vehicles.py; see docs/ASSETS.md.
id = "{PACKAGE_ID}"
name = "Airport vehicles"
description = "The apron's ground support vehicles at true size: pushback tugs, baggage tractors with carts and dollies, loaders, catering trucks, stairs, buses, ambulifts, fuel bowsers, ground power, service trucks, a de-icer and a follow-me car, each with its electric version."
author = "OpenSquare"
version = "{PACKAGE_VERSION}"
game = ">=0.1"
kind = ["assets"]
category = "vehicles"
"""


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--out", default=DEFAULT_OUT)
    ap.add_argument("--list", action="store_true", help="print each vehicle's size and triangles")
    args = ap.parse_args()
    register_data()

    assets_dir = os.path.join(args.out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {v["id"] for v in GSE}
    if len(wanted) != len(GSE):
        sys.exit("duplicate vehicle ids")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)

    with open(os.path.join(args.out, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(MANIFEST)

    for v in GSE:
        m = Mesh()
        v["build"](m)
        recentre(m)
        lo, hi = m.bounds()
        if "handler_livery" not in m.parts or "beacon_amber" not in m.parts:
            sys.exit(f"{v['id']}: needs a handler_livery slot and an amber beacon")
        folder = os.path.join(assets_dir, v["id"])
        os.makedirs(folder, exist_ok=True)
        write_glb(m, os.path.join(folder, "model.glb"), v["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            toml = ev.vehicle_toml(v, lo, hi, ev.moving_parts(m), ev.sections_toml(m)).replace("Tools/assets/europe_vehicles.py", "Tools/assets/airport_vehicles.py")
            f.write(with_picture(toml, PACKAGE_ID, v["id"]))
        if args.list:
            print(f"{v['id']:30} {hi[0]-lo[0]:6.2f} w {hi[2]-lo[2]:7.2f} l {hi[1]-max(0, lo[1]):6.2f} h  {m.triangles():6d} tris")
    write_metas(args.out)
    print(f"{len(GSE)} vehicles written to {os.path.relpath(args.out, REPO)}")


if __name__ == "__main__":
    main()
