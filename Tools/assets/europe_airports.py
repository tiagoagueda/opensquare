#!/usr/bin/env python3
"""Generates the base game's pack of European airport infrastructure.

    python3 Tools/assets/europe_airports.py [--root FOLDER] [--list]

core.europe-airports: a regional and a large passenger terminal, a
maintenance hangar, a control tower, an airport fire station, a jet bridge,
a windsock, and ground pieces with their markings: an aircraft stand, a
taxiway, a runway and a runway threshold. Original, generic designs at true
size, sized for the aircraft of core.europe-vehicles: the narrow-body
airliner (35.8 m span, 38.6 m long, 11.8 m tall) and the regional turboprop
(27 m span), and the 75 m tourist airship (21.8 m wide, 17.5 m tall): its
mast's nose cup faces +Z at 12 m, its hangar's door faces -Z.

Airport parts of #1425 (navigation aids, surveillance, the tower tiers, fuel, cargo and
piers) face +Z with their working side towards the aircraft they serve; the game turns
them to the runway's heading. Navigation aids beside a runway are low and frangible:
ils-localiser, ils-glide-path, papi, approach-lights, vor-beacon, surveillance-radar,
ground-radar, met-station, rvr-sensor, adsb-mlat-mast. Tower tiers: windsock-mast, afis-hut,
control-tower-small, control-tower, remote-tower-mast. Fuel: fuel-tank (with its bund),
fuel-farm, hydrant-pit, bowser-bay. Also cargo-shed with its other two grades, cargo-shed-manual and
cargo-shed-automated (#1421), terminal-pier (code C, 40 m gates),
terminal-pier-wide (code E, 80 m gates), airport-fire-station-small, gse-chocks-cones and
gse-tail-stand (drawn-only stand props). The ground vehicles are core.vehicles-airport
(Tools/assets/airport_vehicles.py).

Heliport and vertiport parts (#1443), laid out by HeliportPieces (Core/Air): heli-pad and
vertipad (made for a 13 m helicopter, scaled to the pad's), heli-stand, heli-charger,
heli-fire-station, heli-fire-post (a foam monitor), and for a pad on a roof heli-deck,
heli-column and heli-core, stretched to its size and height. gbas-station is the
satellite landing system's ground station. The game negates glTF X, so the ones whose
two sides differ are built as they stand in the game and mirrored last (mirror_x).

Conventions
-----------
- A terminal's airside faces +Z, its forecourt -Z. The large terminal's
  gates are 40 m apart (ICAO code C stands), its bridgeheads 4.0 m up, where
  a jet bridge's rotunda meets them.
- An aircraft stand's -Z edge faces the terminal: aircraft taxi in from +Z
  along the yellow lead-in line and stop at the stop bar.
- Taxiway and runway pieces run along X, 50 m and 60 m long, and join end to
  end. Runways are 45 m wide (code C/D, 1.8 km class), taxiways 23 m.
- Ground pieces are a few centimetres thick, standing on the ground.

Moving parts (node names, see Tools/assets/infra.py; the game draws them at
rest until it drives them):

    hangar      door-x, door+x  four leaves sliding their own width outwards into the door pockets
    jet-bridge  slew            the tunnel turns on its rotunda towards the aircraft door
    windsock    vane            turns about the mast to point downwind (+Z downwind)

Writes Assets/StreamingAssets/Packages/core.europe-airports/ the same way as
the other generators: true 1:1 metric scale, sizes measured from the model,
the same bytes on every run. Original work, MIT like the rest of the repository.
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from infra import Pack, main, windows_band  # noqa: E402

lowpoly.MATERIALS.update({
    "marking_yellow": (0.92, 0.76, 0.10, 0.0, 0.7),
    "marking_white": (0.93, 0.93, 0.92, 0.0, 0.7),
    "marking_red": (0.75, 0.12, 0.10, 0.0, 0.7),
    "apron_concrete": (0.70, 0.70, 0.68, 0.0, 0.9),
    "runway_asphalt": (0.22, 0.22, 0.23, 0.0, 0.95),
    "light_blue": (0.15, 0.35, 0.95, 0.2, 0.2),
    "light_white": (0.97, 0.95, 0.85, 0.2, 0.2),
    "light_green": (0.10, 0.85, 0.30, 0.2, 0.2),
    "sock_orange": (0.95, 0.40, 0.08, 0.0, 0.8),
    "cladding_silver": (0.72, 0.74, 0.76, 0.5, 0.45),
    "fire_red": (0.78, 0.10, 0.08, 0.3, 0.5),
    "vertiport_blue": (0.10, 0.28, 0.62, 0.0, 0.7),
})

AIRPORTS = Pack(
    "core.europe-airports",
    "European airport infrastructure",
    "A regional and a large passenger terminal and two piers, a hangar, control towers and the lower air traffic tiers, airport fire stations, a jet bridge, a windsock, navigation aids and radars, a fuel farm with its hydrant pit and bowser bay, cargo sheds of three grades, heliport and vertiport parts, a balloon crew hut, an airship mast and hangar, and stands, taxiways and runway pieces with their markings, at true size.",
    "Airports: terminals, piers, hangar, control towers, tower tiers, fire stations, jet bridge, windsock, navigation aids, radars, fuel parts, cargo sheds, heliport and vertiport parts, balloon crew hut, airship mast and hangar, stand, taxiway and runway pieces.",
    "1.4.0", "Tools/assets/europe_airports.py")
asset = AIRPORTS.asset

GATE_SPACING = 40.0     # code C stand width (36 m span) and clearances
BRIDGEHEAD_Y = 4.0      # jet bridge floor at the terminal


def slab(m, mat, x0, x1, z0, z1, t=0.05):
    m.box(mat, x0, x1, 0.0, t, z0, z1)


def paint(m, mat, x0, x1, z0, z1, y=0.05):
    """A painted marking on a slab whose top is at y."""
    m.box(mat, x0, x1, y, y + 0.005, z0, z1)


def edge_light(m, mat, x, z, y=0.05):
    m.frustum("paint_grey", x, z, 0.06, 0.06, y, y + 0.3, seg=6)
    m.frustum(mat, x, z, 0.09, 0.07, y + 0.3, y + 0.42, seg=6)


# ---------------------------------------------------------------- heliport (#425)

@asset("heliport", "Passenger heliport", "A ground-level heliport for helicopter shuttles: a 22 m touchdown pad with its H and edge lights, a small terminal with a waiting room, a windsock and a fuel bowser bay.",
       "prop", depth_m=1.0, icon="plane-takeoff",
       helipad=dict(height_m=0.0, size_m=22.0, approach_heading=0.0, passengers=True))
def heliport(m):
    W, D = 40.0, 50.0
    slab(m, "concrete_light", -W / 2, W / 2, -D / 2, D / 2)
    slab(m, "asphalt", -11.0, 11.0, -11.0, 11.0, t=0.08)                      # touchdown pad
    paint(m, "paint_white", -11.0, 11.0, -11.0, -10.6, y=0.08)
    paint(m, "paint_white", -11.0, 11.0, 10.6, 11.0, y=0.08)
    paint(m, "paint_white", -11.0, -10.6, -11.0, 11.0, y=0.08)
    paint(m, "paint_white", 10.6, 11.0, -11.0, 11.0, y=0.08)
    paint(m, "paint_white", -3.5, -2.3, -4.5, 4.5, y=0.08)                     # the H
    paint(m, "paint_white", 2.3, 3.5, -4.5, 4.5, y=0.08)
    paint(m, "paint_white", -2.3, 2.3, -0.6, 0.6, y=0.08)
    for x in (-11.0, 0.0, 11.0):
        for z in (-11.0, 11.0):
            edge_light(m, "blue_paint", x, z, y=0.08)
    m.box("cladding_silver", -12.0, 12.0, 0.0, 3.6, D / 2 - 9.0, D / 2 - 1.0)  # terminal
    windows_band(m, -11.0, 11.0, 0.6, 3.0, D / 2 - 9.0, bay=3.0, facing=-1)
    m.box("paint_white", -12.5, 12.5, 3.6, 3.9, D / 2 - 10.0, D / 2 - 0.5)
    m.frustum("steel", W / 2 - 3.0, -D / 2 + 3.0, 0.05, 0.05, 0.0, 5.0, seg=6)  # windsock pole
    m.box("paint_orange", W / 2 - 3.0, W / 2 - 2.9, 4.4, 4.9, -D / 2 + 3.0, -D / 2 + 4.6)


# ---------------------------------------------------------------- terminals

@asset("terminal-small", "Regional terminal", "An 80 m terminal for a regional airport: check-in and arrivals on the ground floor, the departure lounge above with its glass wall onto the apron, and walk-out gates to aircraft on the stands.",
       "transport", storeys=2, jobs=120, visitors=400, depth_m=1.8, icon="plane-takeoff")
def terminal_small(m):
    L, D, H = 80.0, 30.0, 11.0
    m.box("cladding_silver", -L / 2, L / 2, 0.0, H, -D / 2, D / 2)
    windows_band(m, -L / 2 + 2, L / 2 - 2, 5.5, H - 1.0, D / 2, bay=4.0)             # lounge onto the apron
    windows_band(m, -L / 2 + 4, L / 2 - 4, 0.3, 4.2, -D / 2, bay=4.0, facing=-1)     # landside hall
    for x in (-24.0, 0.0, 24.0):
        m.box("door", x - 2.0, x + 2.0, 0.0, 2.8, D / 2, D / 2 + 0.05)               # walk-out gates
    m.box("paint_white", -L / 2 - 1.5, L / 2 + 1.5, H, H + 0.8, -D / 2 - 8.0, D / 2 + 3.0)   # roof and canopies
    for x in range(-32, 33, 16):
        m.frustum("steel", x, -D / 2 - 7.0, 0.25, 0.25, 0.0, H, seg=8)
    m.box("blue_paint", -L / 2, L / 2, H - 1.0, H, -D / 2 - 0.1, -D / 2)
    m.box("concrete_light", -L / 2 - 1.5, L / 2 + 1.5, 0.0, 0.15, -D / 2 - 9.0, -D / 2)     # kerb and forecourt


@asset("terminal-large", "Passenger terminal", "A 240 m terminal under a vaulted roof for a large airport: a landside hall with check-in and a canopied forecourt, security, and six contact gates 40 m apart with bridgeheads for jet bridges.",
       "transport", storeys=3, jobs=900, visitors=4000, depth_m=6.0, icon="plane-takeoff")
def terminal_large(m):
    L, D, H = 240.0, 60.0, 16.0
    m.box("cladding_silver", -L / 2, L / 2, 0.0, H, -D / 2, D / 2)
    # Vaulted roof: an arc across the depth in eight facets, overhanging both faces.
    rise, n = 8.0, 8
    z0, z1 = -D / 2 - 10.0, D / 2 + 4.0
    for i in range(n):
        za, zb = z0 + (z1 - z0) * i / n, z0 + (z1 - z0) * (i + 1) / n
        ya = H + rise * math.sin(math.pi * i / n)
        yb = H + rise * math.sin(math.pi * (i + 1) / n)
        p = [(-L / 2 - 2, ya, za), (L / 2 + 2, ya, za), (L / 2 + 2, yb, zb), (-L / 2 - 2, yb, zb)]
        m.solid("paint_white", p + [(x, y + 0.6, z) for x, y, z in p], [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for sx in (-1, 1):  # gable ends of the vault
        x = sx * (L / 2 + 0.01)
        for i in range(n):
            za, zb = -D / 2 + D * i / n, -D / 2 + D * (i + 1) / n
            top = H + rise * math.sin(math.pi * ((za + zb) / 2 - z0) / (z1 - z0))
            m.box("glass", x - 0.05, x + 0.05, H, top, za, zb)
    windows_band(m, -L / 2 + 2, L / 2 - 2, 1.0, H - 1.0, -D / 2, bay=6.0, facing=-1)    # landside hall
    windows_band(m, -L / 2 + 2, L / 2 - 2, 7.0, H - 1.0, D / 2, bay=6.0)                 # gate lounges
    for i in range(6):
        x = (i - 2.5) * GATE_SPACING
        m.box("cladding_silver", x - 2.5, x + 2.5, BRIDGEHEAD_Y - 0.4, BRIDGEHEAD_Y + 3.4, D / 2, D / 2 + 2.0)   # bridgehead
        m.box("door", x - 0.8, x + 0.8, BRIDGEHEAD_Y, BRIDGEHEAD_Y + 2.2, D / 2 + 2.0, D / 2 + 2.05)
        m.box("marking_yellow", x - 0.6, x + 0.6, BRIDGEHEAD_Y + 2.6, BRIDGEHEAD_Y + 3.2, D / 2 + 2.0, D / 2 + 2.06)   # gate number board
    for x in range(-110, 111, 20):
        m.frustum("steel", x, -D / 2 - 9.0, 0.35, 0.35, 0.0, H + 0.2, seg=8)
    m.box("concrete_light", -L / 2 - 2, L / 2 + 2, 0.0, 0.15, -D / 2 - 11.0, -D / 2)       # forecourt kerb


@asset("hangar", "Hangar", "A maintenance hangar for one narrow-body airliner: 76 m clear across under a curved roof, with a 16 m high door of four leaves that slide out into steel door pockets.",
       "transport", jobs=60, depth_m=2.0, icon="warehouse",
       motion={"door-x": "the two leaves left of centre slide their own width (19 m) towards -X into the pocket",
               "door+x": "the two leaves right of centre slide their own width towards +X"})
def hangar(m):
    W, D, H, door = 80.0, 60.0, 16.0, 76.0
    m.box("cladding_silver", -W / 2, W / 2, 0.0, H + 2.0, -D / 2, D / 2 - 1.0)
    m.box("cladding_silver", -W / 2, -door / 2, 0.0, H + 2.0, D / 2 - 1.0, D / 2)
    m.box("cladding_silver", door / 2, W / 2, 0.0, H + 2.0, D / 2 - 1.0, D / 2)
    m.box("paint_grey", -door / 2, door / 2, H, H + 2.0, D / 2 - 1.0, D / 2)        # door head
    m.box("paint_black", -door / 2, door / 2, 0.05, H, D / 2 - 1.05, D / 2 - 1.0)   # the dark hall behind the open door
    # The curved roof across the depth.
    rise, n = 6.0, 6
    for i in range(n):
        za, zb = -D / 2 + D * i / n, -D / 2 + D * (i + 1) / n
        ya = H + 2.0 + rise * math.sin(math.pi * i / n)
        yb = H + 2.0 + rise * math.sin(math.pi * (i + 1) / n)
        p = [(-W / 2 - 0.5, ya, za), (W / 2 + 0.5, ya, za), (W / 2 + 0.5, yb, zb), (-W / 2 - 0.5, yb, zb)]
        m.solid("zinc", p + [(x, y + 0.5, z) for x, y, z in p], [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for sx in (-1, 1):
            m.box("cladding_silver", sx * W / 2 - 0.2, sx * W / 2 + 0.2, H + 2.0, min(ya, yb), za, zb)
    # Door pockets: steel frames beyond the walls, where the outer leaves park.
    for sx in (-1, 1):
        x0, x1 = sorted((sx * door / 2, sx * (door / 2 + 2 * 19.0 + 0.5)))
        m.box("steel", x0, x1, H + 0.2, H + 1.2, D / 2 - 0.2, D / 2 + 1.6)
        for x in (x0 + 0.3, x1 - 0.3):
            m.box("steel", x - 0.3, x + 0.3, 0.0, H + 1.2, D / 2 + 0.9, D / 2 + 1.5)
    m.box("steel", -door / 2 - 38.5, door / 2 + 38.5, 0.0, 0.08, D / 2 + 0.1, D / 2 + 1.5)     # door track
    leaf = door / 4
    for i in range(4):
        x = -door / 2 + leaf * (i + 0.5)
        outer = i in (0, 3)
        z = D / 2 + (1.0 if outer else 0.4)
        d = m.child("door-x" if x < 0 else "door+x", (x, 0.0, z))
        d.box("cladding_silver", -leaf / 2, leaf / 2, 0.1, H, -0.2, 0.2)
        d.box("glass", -leaf / 2 + 1.0, leaf / 2 - 1.0, H - 3.0, H - 1.5, 0.2, 0.25)
    m.box("apron_concrete", -W / 2, W / 2, 0.0, 0.05, -D / 2, D / 2 - 1.0)


@asset("control-tower", "Control tower", "A 44 m air traffic control tower: an operations building at its foot, a round concrete shaft and the glazed cab leaning out for a clear view of the runway, with its antennas.",
       "transport", storeys=3, jobs=25, depth_m=3.0, icon="eye")
def control_tower(m):
    m.box("render_grey", -12.0, 8.0, 0.0, 8.0, -7.0, 7.0)                             # operations building
    windows_band(m, -11.0, 7.0, 4.6, 6.8, 7.0, bay=3.0)
    windows_band(m, -11.0, 7.0, 1.0, 3.2, 7.0, bay=3.0)
    m.frustum("concrete_light", 4.0, 0.0, 3.4, 3.0, 0.0, 33.0, seg=16)
    m.frustum("concrete", 4.0, 0.0, 4.2, 5.4, 33.0, 35.0, seg=8)                     # equipment floor
    m.frustum("glass", 4.0, 0.0, 5.0, 6.0, 35.0, 39.0, seg=8)                         # the cab, leaning out
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.beam("paint_black", (4.0 + 5.0 * math.cos(a), 35.0, 5.0 * math.sin(a)), (4.0 + 6.0 * math.cos(a), 39.0, 6.0 * math.sin(a)), 0.15)
    m.frustum("paint_white", 4.0, 0.0, 6.4, 5.2, 39.0, 40.0, seg=8)
    m.frustum("steel", 4.0, 0.0, 0.12, 0.08, 40.0, 44.0, seg=6)
    m.box("paint_white", 5.5, 6.5, 40.0, 41.2, -1.5, -0.5)                            # radar dome stand-in
    m.box("door", -3.0, -1.0, 0.0, 2.4, 7.0, 7.05)


@asset("airport-fire-station", "Airport fire station", "The airport's rescue and fire-fighting station: four tall bays for crash tenders opening onto the apron, crew quarters, and a watch room above with a view of the runway.",
       "service", storeys=2, jobs=30, depth_m=1.5, icon="flame")
def airport_fire_station(m):
    L, D, H = 48.0, 22.0, 9.0
    m.box("render_grey", -L / 2, L / 2, 0.0, H, -D / 2, D / 2)
    for i in range(4):
        x = -L / 2 + 6.0 + i * 8.0
        m.box("fire_red", x - 3.2, x + 3.2, 0.0, 6.0, D / 2, D / 2 + 0.06)            # bay doors
        m.box("glass", x - 2.6, x + 2.6, 3.8, 4.6, D / 2 + 0.06, D / 2 + 0.08)
        m.box("paint_grey", x - 3.6, x - 3.2, 0.0, 6.4, D / 2, D / 2 + 0.1)
    windows_band(m, L / 2 - 14.0, L / 2 - 1.0, 1.0, 2.6, D / 2, bay=2.0)
    windows_band(m, L / 2 - 14.0, L / 2 - 1.0, 5.6, 7.4, D / 2, bay=2.0)
    m.box("fire_red", -L / 2, L / 2, H - 0.8, H, D / 2, D / 2 + 0.12)
    # Watch room on the roof.
    m.box("render_grey", L / 2 - 10.0, L / 2 - 2.0, H, H + 4.0, -4.0, 4.0)
    windows_band(m, L / 2 - 10.0, L / 2 - 2.0, H + 1.0, H + 3.6, 4.0, bay=2.0)
    m.box("paint_white", L / 2 - 10.5, L / 2 - 1.5, H + 4.0, H + 4.4, -4.5, 4.5)
    m.box("concrete_light", -L / 2, L / 2, 0.0, 0.1, D / 2, D / 2 + 12.0)             # the apron in front of the bays


# ---------------------------------------------------------------- apron

@asset("jet-bridge", "Jet bridge", "A passenger boarding bridge: a rotunda on its column at the terminal's bridgehead and a 20 m tunnel on a wheeled drive leg, with the cab and its canopy that dock at an aircraft's front door.",
       "prop", depth_m=1.2, icon="plane-landing",
       motion={"slew": "the tunnel turns on its rotunda, about the column, towards the aircraft door"})
def jet_bridge(m):
    y = BRIDGEHEAD_Y
    m.frustum("paint_grey", 0.0, 0.0, 0.5, 0.5, 0.0, y - 0.5, seg=10)
    m.frustum("cladding_silver", 0.0, 0.0, 1.9, 1.9, y - 0.5, y + 3.0, seg=12)
    m.box("cladding_silver", -1.6, 1.6, y - 0.4, y + 3.0, -3.0, 0.0)                 # link to the bridgehead
    s = m.child("slew", (0.0, y - 0.4, 0.0))
    L = 20.0
    s.box("cladding_silver", -1.5, 1.5, 0.0, 3.0, 1.8, L)                              # tunnel
    s.box("glass", -1.55, 1.55, 1.2, 2.2, 3.0, L - 1.0)
    for z in range(4, int(L), 4):
        s.box("paint_grey", -1.6, 1.6, 0.0, 3.1, z - 0.1, z + 0.1)
    s.box("paint_grey", -2.0, 2.0, -0.2, 3.2, L, L + 2.5)                             # cab
    s.box("glass", -2.05, 2.05, 1.6, 2.8, L + 0.5, L + 2.4)
    s.box("rubber", -1.6, 1.6, 0.0, 3.0, L + 2.5, L + 3.1)                            # canopy bellows
    leg = L - 4.0
    for sx in (-1, 1):
        s.box("paint_grey", sx * 0.9 - 0.25, sx * 0.9 + 0.25, -(y - 1.0), 0.0, leg - 0.25, leg + 0.25)
    s.box("paint_grey", -1.6, 1.6, -(y - 0.4), -(y - 1.0), leg - 1.0, leg + 1.0)       # drive bogie
    for sx in (-1, 1):
        s.wheel("tyre", sx * 1.25, -(y - 0.4) + 0.4, leg, 0.4, 0.35)


@asset("windsock", "Windsock", "A windsock on a 6 m mast beside the runway: an orange and white striped cone on a swivelling hoop that turns with the wind.",
       "prop", depth_m=0.8, icon="wind",
       motion={"vane": "turns about the mast to point downwind (+Z downwind)"})
def windsock(m):
    m.box("concrete", -0.6, 0.6, 0.0, 0.2, -0.6, 0.6)
    m.frustum("marking_white", 0.0, 0.0, 0.09, 0.07, 0.2, 6.0, seg=8)
    v = m.child("vane", (0.0, 6.0, 0.0))
    v.tube("steel", (0.0, 0.0, 0.2), (0.0, 0.0, 0.35), 0.48, 0.48, seg=12)          # hoop
    n, length = 5, 3.6
    for i in range(n):
        za, zb = 0.35 + length * i / n, 0.35 + length * (i + 1) / n
        ra, rb = 0.45 - 0.25 * i / n, 0.45 - 0.25 * (i + 1) / n
        v.tube("sock_orange" if i % 2 == 0 else "marking_white", (0.0, -0.25 * i / n, za), (0.0, -0.25 * (i + 1) / n, zb), ra, rb, seg=10)


# ---------------------------------------------------------------- balloon field (#890)

@asset("balloon-crew-hut", "Balloon crew hut", "The crew hut of a hot-air balloon field: a small timber hut with a door, a window and a red awning, and beside it an open trailer bay under a lean-to roof with the basket, the rolled-up envelope, an inflation fan and gas cylinders.",
       "prop", depth_m=0.3, icon="warehouse")
def balloon_crew_hut(m):
    m.box("concrete_light", -4.2, 4.0, 0.0, 0.1, -2.7, 2.7)                           # slab
    m.box("timber", -4.0, 0.4, 0.1, 2.8, -2.5, 2.5)                                    # the hut
    m.box("timber_dark", -4.05, 0.45, 0.1, 0.4, -2.55, 2.55)                           # plinth
    m.gable_roof("zinc", -4.3, 0.7, -2.8, 2.8, 2.8, 0.7, along="x")
    m.box("door", -1.9, -0.7, 0.1, 2.2, 2.5, 2.55)                                     # door
    m.box("glass", -3.6, -2.4, 1.0, 2.0, 2.5, 2.54)                                    # window
    m.box("trim_white", -3.7, -2.3, 0.95, 1.0, 2.5, 2.6)                                # sill
    m.box("glass", 0.4, 0.44, 1.0, 2.0, -0.6, 0.6)                                     # side window onto the bay
    m.solid("awning_red", [(-2.1, 2.75, 2.5), (-0.5, 2.75, 2.5), (-0.5, 2.25, 3.4), (-2.1, 2.25, 3.4), (-2.1, 2.25, 2.5), (-0.5, 2.25, 2.5)],
            [(0, 1, 2, 3), (0, 1, 5, 4), (4, 5, 2, 3), (0, 3, 4), (1, 2, 5)])           # awning over the door
    for x in (-2.0, -0.6):
        m.frustum("steel", x, 3.3, 0.04, 0.04, 0.1, 2.3, seg=6)
    # the trailer bay: a lean-to on the hut's side, open to the front and the end
    m.box("timber_dark", 0.4, 4.0, 0.1, 2.7, -2.55, -2.45)                             # back wall
    m.box("zinc", 0.3, 4.2, 2.7, 2.8, -2.7, 2.7)                                       # roof
    for z in (-2.4, 2.4):
        m.frustum("timber_dark", 3.9, z, 0.08, 0.08, 0.1, 2.7, seg=6)
    m.box("trim_white", 0.3, 4.2, 2.6, 2.7, 2.6, 2.7)                                  # fascia
    # the trailer: bed, drawbar, wheels, the wicker basket on its side and the rolled envelope
    m.box("iron", 0.9, 3.7, 0.55, 0.7, -1.0, 1.2)
    m.box("iron", 3.7, 4.0, 0.58, 0.66, -0.06, 0.06)
    for x in (2.1,):
        for z in (-1.15, 1.35):
            m.tube("rubber", (x, 0.4, z - 0.1), (x, 0.4, z + 0.1), 0.4, 0.4, seg=10)
    m.box("wicker", 1.0, 2.2, 0.7, 1.4, -0.8, 0.8)
    m.box("timber_dark", 1.0, 2.2, 1.4, 1.5, -0.8, 0.8)
    m.tube("balloon_red", (2.35, 1.2, 0.1), (3.65, 1.2, 0.1), 0.5, 0.5, seg=10)
    m.tube("balloon_yellow", (2.35, 1.2, 0.1), (2.55, 1.2, 0.1), 0.51, 0.51, seg=10)
    # the inflation fan on its frame, in front of the trailer, and two gas cylinders at the back
    m.box("iron", 1.7, 2.5, 0.0, 0.25, 1.6, 2.3)
    m.tube("iron", (2.1, 0.8, 1.7), (2.1, 0.8, 1.95), 0.6, 0.6, seg=12)
    m.box("paint_black", 1.55, 2.65, 0.78, 0.82, 1.7, 1.75)
    m.box("paint_black", 2.08, 2.12, 0.25, 1.35, 1.7, 1.75)
    m.box("paint_orange", 1.8, 2.4, 0.25, 0.8, 1.95, 2.3)                              # the engine
    for x in (0.9, 1.4):
        m.frustum("red_paint", x, -2.15, 0.2, 0.2, 0.1, 1.2, seg=8)


# ---------------------------------------------------------------- airships

AIRSHIP_NOSE_Y = 12.0   # height of a moored airship's nose (AirTourView: envelope centre 12 m above the mast foot)


@asset("airship-mast", "Airship mooring mast", "A 12 m mooring mast on a wheeled truck for a tourist airship: a red and white lattice tower with the nose cup at its head, and the circle of rail it turns on as the airship swings with the wind.",
       "prop", depth_m=1.0, icon="radio-tower")
def airship_mast(m):
    # The rail circle, 8 m across the middle, on sleepers.
    n, r = 24, 8.0
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        m.beam("steel", (r * math.cos(a0), 0.28, r * math.sin(a0)), (r * math.cos(a1), 0.28, r * math.sin(a1)), 0.16)
        m.beam("concrete", ((r - 0.6) * math.cos(a0), 0.1, (r - 0.6) * math.sin(a0)), ((r + 0.6) * math.cos(a0), 0.1, (r + 0.6) * math.sin(a0)), 0.2)
    m.box("concrete", -2.2, 2.2, 0.0, 0.1, -2.2, 2.2)                              # pivot pad
    # The truck: a chassis on four wheels, the mast on it.
    m.box("paint_grey", -1.6, 1.6, 0.5, 1.2, -2.6, 2.6)
    for sx in (-1, 1):
        for z in (-1.8, 1.8):
            m.tube("tyre", (sx * 1.35, 0.45, z), (sx * 1.75, 0.45, z), 0.45, 0.45, seg=10)
    top = AIRSHIP_NOSE_Y - 0.8
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("marking_white", (sx * 1.2, 1.2, sz * 1.2), (sx * 0.4, top, sz * 0.4), 0.18)
    for i, y in enumerate((2.0, 4.0, 6.0, 8.0, 10.0)):
        h = 1.2 - 0.8 * (y - 1.2) / (top - 1.2) + 0.05
        m.box("marking_red" if i % 2 == 0 else "marking_white", -h, h, y - 0.15, y + 0.15, -h, h)   # bands of bracing
    for sz in (-1, 1):  # diagonals on two faces
        m.beam("paint_grey", (-1.1, 1.4, sz * 1.15), (0.9, 6.0, sz * 0.8), 0.1)
        m.beam("paint_grey", (0.9, 6.0, sz * 0.8), (-0.5, top, sz * 0.45), 0.1)
    # The head: a turntable and the nose cup facing the airship (+Z).
    m.box("marking_red", -0.6, 0.6, top, AIRSHIP_NOSE_Y + 0.6, -0.6, 0.6)
    m.tube("steel", (0.0, AIRSHIP_NOSE_Y, 0.4), (0.0, AIRSHIP_NOSE_Y, 1.0), 0.4, 1.4, seg=12)
    m.box("paint_grey", -0.15, 0.15, AIRSHIP_NOSE_Y + 0.6, AIRSHIP_NOSE_Y + 1.6, -0.15, 0.15)
    m.box("beacon_red", -0.2, 0.2, AIRSHIP_NOSE_Y + 1.6, AIRSHIP_NOSE_Y + 1.85, -0.2, 0.2)    # obstruction light


@asset("airship-hangar", "Airship hangar", "A 90 m hangar for a tourist airship under an arched roof, 25 m high: a 24 by 20 m door at the field end, its leaves folded back, and a band of skylights along each side.",
       "transport", depth_m=2.0, icon="warehouse")
def airship_hangar(m):
    W, D, wall, rise = 30.0, 90.0, 14.0, 10.5
    door_w, door_h = 24.0, 20.0
    m.box("cladding_silver", -W / 2, W / 2, 0.0, wall, -D / 2, D / 2)
    n = 8
    for i in range(n):
        xa, xb = -W / 2 + W * i / n, -W / 2 + W * (i + 1) / n
        ya = wall + rise * math.sin(math.pi * i / n)
        yb = wall + rise * math.sin(math.pi * (i + 1) / n)
        p = [(xa, ya, -D / 2 - 0.5), (xa, ya, D / 2 + 0.5), (xb, yb, D / 2 + 0.5), (xb, yb, -D / 2 - 0.5)]
        m.solid("zinc", p + [(x, y + 0.5, z) for x, y, z in p], [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("cladding_silver", xa, xb, wall, min(ya, yb), -D / 2, D / 2)       # gable infill under the arch
    for sx in (-1, 1):
        x = sx * W / 2
        m.box("glass", x - 0.05, x + 0.05, wall - 3.0, wall - 1.2, -D / 2 + 4.0, D / 2 - 4.0)   # skylight bands
        for z in range(-40, 41, 10):
            m.box("steel", x - 0.3, x + 0.3, 0.0, wall, z - 0.3, z + 0.3)        # portal frames
    # The door end (-Z, onto the field): the opening, its head, the leaves folded back.
    m.box("paint_black", -door_w / 2, door_w / 2, 0.05, door_h, -D / 2 - 0.05, -D / 2 + 0.2)
    m.box("paint_grey", -door_w / 2 - 0.5, door_w / 2 + 0.5, door_h, door_h + 1.2, -D / 2 - 0.4, -D / 2)
    for sx in (-1, 1):
        x0, x1 = sorted((sx * (door_w / 2), sx * (W / 2)))
        m.box("cladding_silver", x0, x1, 0.1, door_h, -D / 2 - 0.6, -D / 2 - 0.1)
    m.box("steel", -W / 2, W / 2, 0.0, 0.08, -D / 2 - 0.6, -D / 2 - 0.1)       # door track
    m.box("door", -1.0, 1.0, 0.0, 2.4, D / 2, D / 2 + 0.05)                     # crew door at the back


@asset("aircraft-stand", "Aircraft stand", "A concrete stand for one narrow-body airliner, 45 by 50 m: the yellow lead-in line and stop bar, the red safety lines that keep vehicles clear of the wingtips, and the stand number box.",
       "prop", depth_m=0.5, icon="plane-landing")
def aircraft_stand(m):
    W, D = 45.0, 50.0
    slab(m, "apron_concrete", -W / 2, W / 2, -D / 2, D / 2)
    y = 0.05
    paint(m, "marking_yellow", -0.075, 0.075, -D / 2 + 8.0, D / 2, y)                 # lead-in line
    paint(m, "marking_yellow", -3.0, 3.0, -D / 2 + 7.6, -D / 2 + 8.0, y)              # stop bar
    for sx in (-1, 1):                                                                # wingtip clearance lines
        x = sx * (W / 2 - 1.0)
        for z in range(int(-D / 2 + 1), int(D / 2 - 1), 4):
            paint(m, "marking_red", x - 0.1, x + 0.1, z, z + 2.5, y)
    paint(m, "marking_red", -W / 2 + 1.0, W / 2 - 1.0, -D / 2 + 3.0, -D / 2 + 3.2, y)   # equipment restraint line
    paint(m, "marking_yellow", -W / 2 + 2.0, -W / 2 + 6.0, -D / 2 + 4.0, -D / 2 + 7.0, y)   # stand number box
    paint(m, "paint_black", -W / 2 + 2.4, -W / 2 + 5.6, -D / 2 + 4.4, -D / 2 + 6.6, y + 0.005)


@asset("taxiway-section", "Taxiway section", "A 50 m straight of taxiway, 23 m wide with paved shoulders: the yellow centre line, double edge lines and blue edge lights.",
       "prop", depth_m=0.6, icon="route")
def taxiway_section(m):
    L, W, S = 50.0, 23.0, 7.5
    slab(m, "concrete_light", -L / 2, L / 2, -W / 2 - S, W / 2 + S, 0.04)
    slab(m, "runway_asphalt", -L / 2, L / 2, -W / 2, W / 2)
    y = 0.05
    paint(m, "marking_yellow", -L / 2, L / 2, -0.075, 0.075, y)
    for sz in (-1, 1):
        for off in (0.0, 0.3):
            z = sz * (W / 2 - 0.3 - off)
            paint(m, "marking_yellow", -L / 2, L / 2, z - 0.075, z + 0.075, y)
    for x in (-L / 2 + 5.0, 5.0):
        for sz in (-1, 1):
            edge_light(m, "light_blue", x, sz * (W / 2 + 1.0), 0.04)


def runway_base(m, L, W, S):
    slab(m, "concrete_light", -L / 2, L / 2, -W / 2 - S, W / 2 + S, 0.04)
    slab(m, "runway_asphalt", -L / 2, L / 2, -W / 2, W / 2)
    y = 0.05
    for sz in (-1, 1):
        z = sz * (W / 2 - 0.6)
        paint(m, "marking_white", -L / 2, L / 2, z - 0.45, z + 0.45, y)               # edge lines
        for x in (-L / 2 + 0.5, 0.5):
            edge_light(m, "light_white", x, sz * (W / 2 + 1.5), 0.04)


@asset("runway-section", "Runway section", "A 60 m straight of runway, 45 m wide with shoulders: the dashed white centre line, edge lines and white edge lights every 60 m.",
       "prop", depth_m=1.0, icon="plane-takeoff")
def runway_section(m):
    L, W, S = 60.0, 45.0, 7.5
    runway_base(m, L, W, S)
    paint(m, "marking_white", -L / 2 + 5.0, -L / 2 + 35.0, -0.45, 0.45)              # a 30 m stripe and 20 m gap
    paint(m, "marking_white", L / 2 - 5.0, L / 2, -0.45, 0.45)


@asset("runway-threshold", "Runway threshold", "The end of a runway, 60 m: the threshold bar and the piano-key stripes that mark where landing aircraft may touch down, with green threshold lights across the end.",
       "prop", depth_m=1.0, icon="plane-landing")
def runway_threshold(m):
    L, W, S = 60.0, 45.0, 7.5
    runway_base(m, L, W, S)
    x0 = -L / 2 + 6.0
    paint(m, "marking_white", x0 - 3.0, x0 - 1.2, -W / 2 + 1.0, W / 2 - 1.0)          # threshold bar
    n = 6
    for sz in (-1, 1):
        for i in range(n):
            z = sz * (3.0 + i * 3.6)
            paint(m, "marking_white", x0, x0 + 30.0, z - 0.9, z + 0.9)
    for i in range(12):
        z = -W / 2 + 1.5 + i * (W - 3.0) / 11
        edge_light(m, "light_green", -L / 2 + 0.6, z, 0.04)


# ---------------------------------------------------------------- navigation aids and surveillance (#1425)
# Each faces +Z with its working side towards the aircraft it serves (the view turns it to the runway's heading).
# Everything beside a runway is frangible and low where the rules ask it (the localiser, the approach lights).

def shelter(m, cx, cz, w=2.6, d=2.6, h=2.6, mat="paint_white"):
    """A small equipment shelter with its door on +Z."""
    m.box(mat, cx - w / 2, cx + w / 2, 0.0, h, cz - d / 2, cz + d / 2)
    m.box("paint_grey", cx - w / 2 - 0.1, cx + w / 2 + 0.1, h, h + 0.12, cz - d / 2 - 0.1, cz + d / 2 + 0.1)
    m.box("door", cx - 0.45, cx + 0.45, 0.0, 2.0, cz + d / 2, cz + d / 2 + 0.05)


@asset("ils-localiser", "ILS localiser", "The localiser of an instrument landing system: a 30 m array of fourteen low dipoles on a rail behind the runway's far end, facing the approach, with its equipment shelter.",
       "prop", depth_m=0.3, icon="radio-tower")
def ils_localiser(m):
    W = 30.0
    m.box("concrete", -W / 2 - 1.0, W / 2 + 1.0, 0.0, 0.1, -1.0, 1.0)
    m.box("steel", -W / 2, W / 2, 0.9, 1.0, -0.1, 0.1)                                   # the feeder rail
    for i in range(14):
        x = -W / 2 + 1.0 + i * (W - 2.0) / 13
        m.frustum("paint_grey", x, 0.0, 0.05, 0.04, 0.1, 2.2, seg=6)
        m.box("paint_white", x - 0.35, x + 0.35, 2.2, 2.5, -0.06, 0.06)                   # the dipole's panel
    shelter(m, W / 2 + 4.0, -1.0, 2.4, 2.4, 2.4)


@asset("ils-glide-path", "ILS glide path", "The glide path transmitter of an instrument landing system: a 14 m lattice mast with three antennas beside the runway, near the touchdown zone, and its equipment shelter.",
       "prop", depth_m=0.4, icon="radio-tower")
def ils_glide_path(m):
    m.box("concrete", -1.2, 1.2, 0.0, 0.15, -1.2, 1.2)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("paint_grey", (sx * 0.5, 0.15, sz * 0.5), (sx * 0.25, 14.0, sz * 0.25), 0.1)
    for i, y in enumerate((2.5, 5.0, 7.5, 10.0, 12.5)):
        w = 0.5 - 0.2 * y / 14.0
        m.box("paint_grey", -w, w, y, y + 0.08, -w, w)
    for y in (4.0, 8.0, 12.0):
        m.box("paint_white", -0.5, 0.5, y, y + 0.9, 0.35, 0.45)                           # the antennas, facing +Z
    m.box("beacon_red", -0.15, 0.15, 14.0, 14.3, -0.15, 0.15)
    shelter(m, 3.5, 0.0, 2.4, 2.4, 2.4)


@asset("papi", "PAPI lights", "A precision approach path indicator: four light units on legs across a 28 m line beside the runway at the touchdown end, each showing white above the glide path and red below it.",
       "prop", depth_m=0.3, icon="lamp")
def papi(m):
    for i in range(4):
        x = (i - 1.5) * 9.0
        for dx in (-0.4, 0.4):
            m.box("paint_grey", x + dx - 0.05, x + dx + 0.05, 0.0, 0.9, -0.05, 0.05)
        m.box("paint_grey", x - 0.7, x + 0.7, 0.9, 2.1, -0.5, 0.5)                          # the housing
        m.box("light_white", x - 0.55, x + 0.55, 1.5, 2.0, 0.5, 0.56)                       # upper lens: white above the path
        m.box("marking_red", x - 0.55, x + 0.55, 1.0, 1.45, 0.5, 0.56)                      # lower lens: red below it
    m.box("steel", -14.0, 14.0, 0.2, 0.3, -0.3, -0.2)                                       # the common rail


@asset("approach-lights", "Approach lights", "A 60 m section of approach lighting that continues the runway centre line: a white barrette of five lights on a frangible post every 30 m, with a crossbar of lights at the middle.",
       "prop", depth_m=0.3, icon="lamp")
def approach_lights(m):
    L = 60.0
    for x in (-L / 4, L / 4):
        m.frustum("paint_white", x, 0.0, 0.05, 0.05, 0.0, 1.4, seg=6)
        m.box("paint_white", x - 0.05, x + 0.05, 1.3, 1.4, -2.0, 2.0)                       # the barrette's bar across the centre line
        for k in range(5):
            z = -1.6 + k * 0.8
            m.frustum("light_white", x, z, 0.1, 0.08, 1.4, 1.55, seg=6)
    for dz in (-9.0, -6.0, -3.0, 3.0, 6.0, 9.0):                                            # the crossbar at the middle
        m.frustum("paint_grey", 0.0, dz, 0.04, 0.04, 0.0, 1.2, seg=6)
        m.frustum("light_white", 0.0, dz, 0.1, 0.08, 1.2, 1.35, seg=6)
    m.box("steel", -0.1, 0.1, 1.15, 1.2, -9.5, 9.5)
    m.box("rubber", -L / 2, L / 2, 0.0, 0.02, -0.1, 0.1)                                    # the cable, so the section reads as one piece
    m.box("rubber", -L / 2, -L / 2 + 0.2, 0.0, 0.6, -0.1, 0.1)
    m.box("rubber", L / 2 - 0.2, L / 2, 0.0, 0.6, -0.1, 0.1)


@asset("vor-beacon", "VOR beacon", "A Doppler VOR radio beacon: a 30 m round counterpoise on a low plinth, a ring of 48 small antennas on posts, and the central dome that sends the bearing signal, with its equipment shelter.",
       "prop", depth_m=0.5, icon="satellite-dish")
def vor_beacon(m):
    m.frustum("concrete_light", 0.0, 0.0, 15.0, 15.0, 0.0, 0.5, seg=24)                   # the counterpoise
    m.frustum("paint_white", 0.0, 0.0, 1.6, 1.4, 0.5, 2.6, seg=12)
    m.frustum("paint_white", 0.0, 0.0, 1.4, 0.2, 2.6, 3.8, seg=12)                         # the dome
    for i in range(24):
        a = 2 * math.pi * i / 24
        x, z = 11.0 * math.cos(a), 11.0 * math.sin(a)
        m.frustum("paint_grey", x, z, 0.06, 0.06, 0.5, 1.5, seg=6)
        m.box("paint_white", x - 0.25, x + 0.25, 1.5, 1.7, z - 0.25, z + 0.25)
    shelter(m, 0.0, 19.0, 3.0, 3.0, 2.6)


@asset("surveillance-radar", "Surveillance radar", "An airport surveillance radar: an 18 m round tower with its turning antenna array, a secondary radar above it and the equipment building at its foot.",
       "prop", depth_m=1.0, icon="satellite-dish",
       motion={"antenna": "the antenna array turns about the tower, 12 revolutions a minute"})
def surveillance_radar(m):
    m.box("render_grey", -4.0, 4.0, 0.0, 3.5, -3.0, 3.0)
    m.box("door", -0.5, 0.5, 0.0, 2.2, 3.0, 3.05)
    m.frustum("concrete_light", 0.0, 0.0, 2.2, 1.6, 3.5, 18.0, seg=12)
    m.frustum("paint_white", 0.0, 0.0, 2.6, 2.6, 18.0, 19.0, seg=12)
    a = m.child("antenna", (0.0, 19.0, 0.0))
    a.box("paint_grey", -0.3, 0.3, 0.0, 1.2, -0.3, 0.3)
    a.box("paint_grey", -5.0, 5.0, 1.2, 5.0, -0.2, 0.2)                                    # the main reflector, 10 by 3.8 m
    a.box("paint_white", -0.8, 0.8, 5.0, 5.5, -0.15, 0.15)                                 # the secondary array on top


@asset("ground-radar", "Ground movement radar", "A surface movement radar: a small turning antenna on a 16 m lattice mast near the apron, which shows aircraft and vehicles on the ground whatever the weather, with a cabinet at its foot.",
       "prop", depth_m=0.5, icon="satellite-dish",
       motion={"antenna": "the antenna turns about the mast, 60 revolutions a minute"})
def ground_radar(m):
    m.box("concrete", -1.5, 1.5, 0.0, 0.15, -1.5, 1.5)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("steel", (sx * 0.7, 0.15, sz * 0.7), (sx * 0.35, 16.0, sz * 0.35), 0.1)
    for y in (4.0, 8.0, 12.0):
        w = 0.7 - 0.35 * y / 16.0
        m.box("steel", -w, w, y, y + 0.06, -w, w)
    m.box("paint_grey", -0.5, 0.5, 16.0, 16.4, -0.5, 0.5)
    a = m.child("antenna", (0.0, 16.4, 0.0))
    a.box("paint_white", -1.1, 1.1, 0.0, 0.7, -0.2, 0.2)
    a.box("paint_grey", -0.2, 0.2, -0.3, 0.0, -0.2, 0.2)
    m.box("beacon_red", -0.15, 0.15, 16.4 + 0.8, 16.4 + 1.1, -0.15, 0.15)
    shelter(m, 3.5, 0.0, 2.2, 2.2, 2.4)


@asset("met-station", "Weather station", "An automatic weather station beside the runway: a 10 m mast with wind sensors, a ceilometer for the cloud base, a pair of white screens for temperature and humidity, a rain gauge and a solar-powered cabinet.",
       "prop", depth_m=0.4, icon="thermometer")
def met_station(m):
    m.box("concrete", -4.0, 4.0, 0.0, 0.08, -4.0, 4.0)
    m.frustum("paint_grey", 0.0, 0.0, 0.1, 0.06, 0.08, 10.0, seg=8)
    m.box("paint_grey", -0.8, 0.8, 10.0, 10.08, -0.04, 0.04)                               # the wind sensor's arm
    m.tube("paint_white", (0.8, 10.04, 0.0), (0.8, 10.5, 0.0), 0.12, 0.12, seg=8)         # a cup anemometer
    m.box("paint_white", -0.9, -0.7, 10.0, 10.5, -0.2, 0.2)                                # the wind vane
    for x in (-2.8, -1.7):
        m.box("paint_white", x - 0.3, x + 0.3, 1.2, 1.9, -0.3, 0.3)                        # the screens
        for sx in (-1, 1):
            m.box("paint_grey", x + sx * 0.25 - 0.03, x + sx * 0.25 + 0.03, 0.08, 1.2, -0.05, 0.05)
    m.frustum("paint_white", 2.5, -2.5, 0.2, 0.2, 0.08, 0.7, seg=8)                         # the rain gauge
    m.box("paint_grey", 1.5, 3.1, 0.0, 1.9, 1.5, 2.5)                                      # the cabinet
    m.box("solar", 1.4, 3.2, 2.0, 2.2, 1.4, 2.6)
    m.box("paint_white", -0.3, 0.3, 0.08, 1.0, 1.6, 2.0)                                   # the ceilometer


@asset("rvr-sensor", "RVR sensor", "A runway visual range sensor: a transmissometer, with a transmitter and a receiver on short posts 15 m apart on either side of a clear line of sight, and a cabinet beside.",
       "prop", depth_m=0.3, icon="eye")
def rvr_sensor(m):
    for x, mat in ((-7.5, "paint_grey"), (7.5, "paint_white")):
        m.frustum("paint_grey", x, 0.0, 0.1, 0.08, 0.0, 2.2, seg=6)
        m.box(mat, x - 0.35, x + 0.35, 2.2, 3.0, -0.3, 0.3)                                 # the head
        m.tube("paint_black", (x, 2.6, -0.3 if x < 0 else 0.3), (x, 2.6, 0.0), 0.2, 0.2, seg=8)
    m.box("paint_grey", -0.6, 0.6, 0.0, 1.1, 1.5, 2.4)
    m.box("light_warm", -7.2, 7.2, 2.58, 2.62, -0.01, 0.01)                                 # the line of sight


@asset("adsb-mlat-mast", "ADS-B and MLAT mast", "A 12 m mast for the airport's aircraft position receivers: a collinear antenna on top for ADS-B, a ring of multilateration antennas below, and a weather-proof cabinet.",
       "prop", depth_m=0.3, icon="radio-tower")
def adsb_mlat_mast(m):
    m.box("concrete", -1.0, 1.0, 0.0, 0.12, -1.0, 1.0)
    m.frustum("paint_grey", 0.0, 0.0, 0.12, 0.08, 0.12, 12.0, seg=8)
    m.frustum("paint_white", 0.0, 0.0, 0.06, 0.06, 12.0, 14.2, seg=6)                       # the collinear antenna
    for i, y in enumerate((9.5, 10.5, 11.5)):
        for sx in (-1, 1):
            m.beam("paint_grey", (0.0, y, 0.0), (sx * 0.8, y + 0.5, 0.0), 0.05)
            m.box("paint_white", sx * 0.8 - 0.1, sx * 0.8 + 0.1, y + 0.5, y + 0.9, -0.05, 0.05)
    m.box("paint_grey", 0.7, 1.7, 0.12, 1.6, -0.5, 0.5)
    m.box("beacon_red", -0.12, 0.12, 14.2, 14.5, -0.12, 0.12)


# ---------------------------------------------------------------- air traffic services by tier (#1418)

@asset("windsock-mast", "Windsock mast", "The simplest air traffic tier: a 9 m mast with a lit windsock and a wind sensor, and a hut at its foot for a radio and the airfield's lights, for fields with no one on duty.",
       "prop", depth_m=0.5, icon="wind",
       motion={"vane": "turns about the mast to point downwind (+Z downwind)"})
def windsock_mast(m):
    m.box("concrete", -1.5, 1.5, 0.0, 0.2, -1.5, 1.5)
    m.frustum("marking_white", 0.0, 0.0, 0.12, 0.08, 0.2, 9.0, seg=8)
    v = m.child("vane", (0.0, 9.0, 0.0))
    v.tube("steel", (0.0, 0.0, 0.2), (0.0, 0.0, 0.35), 0.55, 0.55, seg=12)
    n, length = 5, 4.2
    for i in range(n):
        za, zb = 0.35 + length * i / n, 0.35 + length * (i + 1) / n
        ra, rb = 0.52 - 0.28 * i / n, 0.52 - 0.28 * (i + 1) / n
        v.tube("sock_orange" if i % 2 == 0 else "marking_white", (0.0, -0.28 * i / n, za), (0.0, -0.28 * (i + 1) / n, zb), ra, rb, seg=10)
    m.box("beacon_red", -0.12, 0.12, 9.05, 9.3, -0.12, 0.12)
    m.box("render_grey", 0.8, 3.2, 0.2, 2.6, -1.0, 1.0)                                      # the hut
    m.gable_roof("zinc", 0.7, 3.3, -1.1, 1.1, 2.6, 0.5, along="z")
    m.box("door", 1.5, 2.5, 0.2, 2.2, 1.0, 1.05)


@asset("afis-hut", "AFIS hut", "A flight information service hut: a small building with a glazed lookout on stilts, from where one officer gives pilots traffic and weather information (not instructions), with its mast and aerials.",
       "transport", storeys=2, jobs=3, depth_m=1.0, icon="eye")
def afis_hut(m):
    m.box("render_grey", -4.0, 4.0, 0.0, 3.0, -3.0, 3.0)
    windows_band(m, -3.5, 3.5, 1.0, 2.4, 3.0, bay=2.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.frustum("steel", sx * 1.7, sz * 1.7, 0.1, 0.1, 3.0, 5.0, seg=6)               # the lookout's stilts
    m.box("glass", -2.0, 2.0, 5.0, 7.0, -2.0, 2.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("paint_black", (sx * 2.0, 5.0, sz * 2.0), (sx * 2.0, 7.0, sz * 2.0), 0.12)
    m.box("paint_white", -2.5, 2.5, 7.0, 7.3, -2.5, 2.5)
    m.frustum("steel", 1.5, 1.5, 0.05, 0.03, 7.3, 11.0, seg=6)
    m.frustum("steel", -1.5, -1.5, 0.05, 0.03, 7.3, 10.0, seg=6)
    m.box("concrete_light", -4.0, 4.0, 0.0, 0.1, 3.0, 8.0)


@asset("control-tower-small", "Control tower, regional", "A 26 m control tower for a regional airport: a two-storey operations building, a round shaft and a glazed cab, one tier below the large tower.",
       "transport", storeys=3, jobs=12, depth_m=2.0, icon="eye")
def control_tower_small(m):
    m.box("render_grey", -9.0, 5.0, 0.0, 6.0, -5.0, 5.0)
    windows_band(m, -8.0, 4.0, 3.2, 5.2, 5.0, bay=3.0)
    windows_band(m, -8.0, 4.0, 0.8, 2.6, 5.0, bay=3.0)
    m.frustum("concrete_light", 2.0, 0.0, 2.4, 2.1, 0.0, 19.5, seg=12)
    m.frustum("concrete", 2.0, 0.0, 3.0, 3.8, 19.5, 21.0, seg=8)
    m.frustum("glass", 2.0, 0.0, 3.5, 4.2, 21.0, 24.0, seg=8)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.beam("paint_black", (2.0 + 3.5 * math.cos(a), 21.0, 3.5 * math.sin(a)), (2.0 + 4.2 * math.cos(a), 24.0, 4.2 * math.sin(a)), 0.12)
    m.frustum("paint_white", 2.0, 0.0, 4.5, 3.6, 24.0, 24.8, seg=8)
    m.frustum("steel", 2.0, 0.0, 0.1, 0.06, 24.8, 27.0, seg=6)
    m.box("door", -2.0, -0.5, 0.0, 2.3, 5.0, 5.05)


@asset("remote-tower-mast", "Remote tower mast", "A 20 m mast with a ring of fourteen cameras and a pan-tilt-zoom camera, which sends a live view of the airfield to controllers who work far away, with its equipment cabin.",
       "transport", storeys=1, jobs=2, depth_m=1.0, icon="camera")
def remote_tower_mast(m):
    m.box("concrete", -1.8, 1.8, 0.0, 0.2, -1.8, 1.8)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("paint_grey", (sx * 0.7, 0.2, sz * 0.7), (sx * 0.35, 20.0, sz * 0.35), 0.12)
    for y in (4.0, 8.0, 12.0, 16.0):
        w = 0.7 - 0.35 * y / 20.0
        m.box("paint_grey", -w, w, y, y + 0.06, -w, w)
    m.frustum("paint_white", 0.0, 0.0, 0.9, 0.9, 20.0, 21.2, seg=14)                        # the ring of cameras
    for i in range(14):
        a = 2 * math.pi * i / 14
        m.box("paint_black", 0.9 * math.cos(a) - 0.15, 0.9 * math.cos(a) + 0.15, 20.4, 20.9, 0.9 * math.sin(a) - 0.15, 0.9 * math.sin(a) + 0.15)
    m.frustum("paint_grey", 0.0, 0.0, 0.25, 0.25, 21.2, 21.9, seg=8)
    m.box("paint_white", -0.3, 0.3, 21.9, 22.4, -0.3, 0.3)                                    # the pan-tilt-zoom camera
    m.box("beacon_red", -0.12, 0.12, 22.4, 22.7, -0.12, 0.12)
    shelter(m, 5.0, 0.0, 3.0, 3.0, 2.6)


@asset("airport-fire-station-small", "Airport fire station, small", "A two-bay airport fire station for a small airfield: two crash tenders under cover facing the apron, a crew room and a small watch room above.",
       "service", storeys=2, jobs=10, depth_m=1.2, icon="flame")
def airport_fire_station_small(m):
    L, D, H = 26.0, 18.0, 7.0
    m.box("render_grey", -L / 2, L / 2, 0.0, H, -D / 2, D / 2)
    for i in range(2):
        x = -L / 2 + 6.0 + i * 8.0
        m.box("fire_red", x - 3.2, x + 3.2, 0.0, 5.6, D / 2, D / 2 + 0.06)
        m.box("glass", x - 2.6, x + 2.6, 3.6, 4.4, D / 2 + 0.06, D / 2 + 0.08)
    windows_band(m, L / 2 - 8.0, L / 2 - 1.0, 1.0, 2.6, D / 2, bay=2.0)
    m.box("fire_red", -L / 2, L / 2, H - 0.7, H, D / 2, D / 2 + 0.12)
    m.box("render_grey", L / 2 - 8.0, L / 2 - 1.5, H, H + 3.2, -3.0, 3.0)
    windows_band(m, L / 2 - 8.0, L / 2 - 1.5, H + 0.8, H + 2.8, 3.0, bay=2.0)
    m.box("paint_white", L / 2 - 8.5, L / 2 - 1.0, H + 3.2, H + 3.5, -3.5, 3.5)
    m.box("concrete_light", -L / 2, L / 2, 0.0, 0.1, D / 2, D / 2 + 10.0)


# ---------------------------------------------------------------- fuel (#1420)

def tank(m, x, z, r=9.0, h=11.0, mat="paint_silver"):
    m.frustum(mat, x, z, r, r, 0.3, h, seg=18)
    m.frustum("paint_white", x, z, r, 0.4, h, h + 1.6, seg=18)                               # the cone roof
    m.beam("steel", (x + r - 0.3, 0.3, z), (x + r - 0.3, h, z + 4.0), 0.25)                  # the stair stringer
    m.frustum("paint_grey", x, z, r + 0.05, r + 0.05, 0.3, 0.9, seg=18)                      # the base ring
    m.frustum("steel", x + 3.0, z + r + 0.4, 0.15, 0.15, 0.3, 3.0, seg=6)                    # the draw-off pipe


@asset("fuel-tank", "Fuel tank", "A jet fuel storage tank: an 18 m steel tank with a cone roof, stair and filling pipe, standing in a 30 m square concrete bund that would hold all its fuel if it leaked.",
       "prop", depth_m=0.5, icon="fuel")
def fuel_tank(m):
    S, T = 30.0, 0.4
    m.box("concrete", -S / 2, S / 2, 0.0, 0.1, -S / 2, S / 2)
    for a, b, c, d in ((-S / 2, S / 2, -S / 2, -S / 2 + T), (-S / 2, S / 2, S / 2 - T, S / 2), (-S / 2, -S / 2 + T, -S / 2, S / 2), (S / 2 - T, S / 2, -S / 2, S / 2)):
        m.box("concrete_light", a, b, 0.0, 1.3, c, d)                                          # the bund wall
    tank(m, 0.0, 0.0)


@asset("fuel-farm", "Fuel farm", "An airport's fuel farm: three 18 m jet fuel tanks in one bund, a pump house, and a tanker gantry where road tankers deliver fuel or fill from the tanks; fuel is piped from here to the hydrant line or filled into bowsers.",
       "transport", jobs=12, depth_m=1.0, icon="fuel")
def fuel_farm(m):
    W, D, T = 70.0, 40.0, 0.4
    m.box("concrete", -W / 2, W / 2, 0.0, 0.1, -D / 2, D / 2)
    for a, b, c, d in ((-W / 2, W / 2, -D / 2, -D / 2 + T), (-W / 2, W / 2, D / 2 - T, D / 2), (-W / 2, -W / 2 + T, -D / 2, D / 2), (W / 2 - T, W / 2, -D / 2, D / 2)):
        m.box("concrete_light", a, b, 0.0, 1.3, c, d)
    for i in range(3):
        tank(m, -20.0 + i * 20.0, -4.0)
    m.box("render_grey", -8.0, 8.0, 0.0, 4.0, 12.0, 18.0)                                      # the pump house
    m.gable_roof("zinc", -8.5, 8.5, 11.5, 18.5, 4.0, 1.0, along="x")
    m.box("door", -1.0, 1.0, 0.0, 2.2, 18.0, 18.05)
    for x in (-20.0, 0.0, 20.0):
        m.tube("steel", (x, 0.6, 5.0), (x, 0.6, 12.0), 0.2, 0.2, seg=8)                         # the pipes to the pump house
    m.box("concrete", W / 2 + 1.0, W / 2 + 25.0, 0.0, 0.1, -9.0, 9.0)                         # the tanker bay
    m.box("paint_white", W / 2 + 3.0, W / 2 + 20.0, 5.2, 5.5, -5.0, 5.0)                       # its canopy
    for x in (W / 2 + 3.5, W / 2 + 19.5):
        for z in (-4.5, 4.5):
            m.frustum("steel", x, z, 0.15, 0.15, 0.1, 5.2, seg=6)
    m.box("yellow_paint", W / 2 + 4.0, W / 2 + 19.0, 0.1, 0.12, -0.15, 0.15)


@asset("hydrant-pit", "Hydrant pit", "A fuel hydrant pit in the apron: a hinged steel lid in a yellow ring over the coupling where a hydrant dispenser connects to the underground fuel line, with a marker post.",
       "prop", depth_m=0.3, icon="fuel")
def hydrant_pit(m):
    m.box("apron_concrete", -2.0, 2.0, 0.0, 0.05, -2.0, 2.0)
    paint(m, "marking_yellow", -1.0, 1.0, -1.0, 1.0, 0.05)
    m.box("steel", -0.8, 0.8, 0.055, 0.1, -0.8, 0.8)                                           # the lid
    m.box("paint_black", -0.1, 0.1, 0.1, 0.16, -0.1, 0.1)
    m.frustum("marking_yellow", 1.4, 1.4, 0.05, 0.05, 0.05, 0.9, seg=6)                       # the marker post


@asset("bowser-bay", "Bowser bay", "A bay for fuel bowsers: a bunded pad with a filling stand, an earthing point and a spill kit, where bowsers load from the fuel farm's line and park between turns, under a light canopy.",
       "prop", depth_m=0.5, icon="fuel")
def bowser_bay(m):
    W, D = 26.0, 12.0
    slab(m, "apron_concrete", -W / 2, W / 2, -D / 2, D / 2)
    m.box("concrete_light", -W / 2, W / 2, 0.05, 0.25, -D / 2, -D / 2 + 0.3)                    # the kerb that holds a spill
    for x in (-W / 2 + 0.3, W / 2 - 0.3):
        m.box("concrete_light", x - 0.15, x + 0.15, 0.05, 0.25, -D / 2, D / 2)
    for i in range(2):
        cx = -6.5 + i * 13.0
        paint(m, "marking_yellow", cx - 5.5, cx + 5.5, -D / 2 + 1.5, -D / 2 + 1.65)
        paint(m, "marking_yellow", cx - 5.5, cx + 5.5, D / 2 - 1.65, D / 2 - 1.5)
    m.box("paint_white", -W / 2 + 1.0, W / 2 - 1.0, 5.2, 5.4, -2.0, 2.0)                        # the canopy over the filling stand
    for x in (-W / 2 + 1.5, W / 2 - 1.5):
        for z in (-1.5, 1.5):
            m.frustum("steel", x, z, 0.12, 0.12, 0.05, 5.2, seg=6)
    m.box("fire_red", -0.3, 0.3, 0.05, 1.0, D / 2 - 0.6, D / 2 - 0.2)                            # spill kit


# ---------------------------------------------------------------- cargo and piers (#1416, #1421)

# The three grades of a drawn cargo shed (AirportCargo.cs), its walls exactly 90 by 40 m, 12.5 m high, a 5 m canopy beyond the front: the
# game sets as many side by side as fit the shed's front and stretches them to it, stands the truck docks (core.freight-parts/
# air-truck-dock) against the back wall, -Z, which has no doors of its own, and draws the apron in front.
SHED_W, SHED_D, SHED_H = 90.0, 40.0, 12.5
SHED_FRONT = SHED_D / 2  # the front wall stands on the footprint's edge, so a high-bay store as deep as its shed stays behind it
SHED_CANOPY = 5.0       # how far the canopy reaches over the apron


def shed_door(m, x, w, h, mat="paint_white", bars=4):
    """A roller door in the shed's front wall, down to the floor."""
    z = SHED_FRONT
    m.box("paint_grey", x - w / 2 - 0.25, x + w / 2 + 0.25, h, h + 0.35, z, z + 0.12)
    for s in (-1, 1):
        m.box("paint_grey", *sorted((x + s * w / 2, x + s * (w / 2 + 0.25))), 0.05, h, z, z + 0.12)
    m.box(mat, x - w / 2, x + w / 2, 0.05, h, z, z + 0.05)
    for k in range(1, bars):
        y = h * k / bars
        m.box("paint_black", x - w / 2, x + w / 2, y - 0.03, y + 0.03, z + 0.05, z + 0.07)


def roller_deck(m, x0, x1):
    """A transfer deck of rollers at a dolly's height before the doors, where containers leave their dollies."""
    z0, z1 = SHED_FRONT + 0.3, SHED_FRONT + 4.0
    m.box("yellow_paint", x0, x1, 0.0, 0.42, z0, z1)
    m.box("paint_grey", x0 + 0.12, x1 - 0.12, 0.42, 0.46, z0 + 0.12, z1 - 0.12)
    for k in range(6):
        z = z0 + 0.35 + k * (z1 - z0 - 0.7) / 5
        m.box("steel", x0 + 0.2, x1 - 0.2, 0.46, 0.54, z - 0.08, z + 0.08)


def shed_canopy(m, y, mat, step):
    """The canopy over the airside doors, on posts at its outer edge."""
    x0, x1, z = -SHED_W / 2, SHED_W / 2, SHED_FRONT + SHED_CANOPY
    m.box(mat, x0, x1, y, y + 0.45, SHED_FRONT, z)
    for i in range(int(SHED_W / step)):
        x = x0 + step * i + step * 0.5
        m.box("paint_grey", x - 0.18, x + 0.18, 0.0, y, z - 0.6, z - 0.24)
        m.box("yellow_paint", x - 0.24, x + 0.24, 0.0, 1.1, z - 0.66, z - 0.18)              # its guard


def back_windows(m, y0, y1, n, w):
    """High windows in the back wall, clear of the truck docks and their canopy."""
    for i in range(n):
        x = -SHED_W / 2 + SHED_W * (i + 0.5) / n
        m.box("window", x - w / 2, x + w / 2, y0, y1, -SHED_D / 2, -SHED_D / 2 + 0.06)


@asset("cargo-shed-manual", "Cargo shed, manual", "A simple air cargo shed worked with forklifts: a 90 by 40 m hall under a pitched metal roof with a ridge vent, six wide sliding doors to the apron under a canopy, and a blank back wall for the truck docks.",
       "transport", storeys=1, jobs=25, depth_m=1.0, icon="os-air-cargo-manual", footing=(SHED_W, SHED_D), centred=True)
def cargo_shed_manual(m):
    hx, hz, eaves, rise = SHED_W / 2, SHED_D / 2, 8.4, 3.3
    edge = SHED_FRONT + 0.8                                                                 # the roof's front eaves
    m.box("concrete", -hx, hx, 0.0, 1.2, -hz, SHED_FRONT)
    m.box("render_sage", -hx, hx, 1.2, eaves, -hz + 0.06, SHED_FRONT)
    m.gable_roof("zinc", -hx, hx, -hz, edge, eaves, rise)
    zc = (edge - hz) / 2
    m.box("paint_grey", -hx + 3.0, hx - 3.0, 11.0, 12.1, zc - 1.2, zc + 1.2)                 # the ridge vent
    m.box("zinc", -hx + 2.6, hx - 2.6, 12.1, SHED_H, zc - 1.6, zc + 1.6)
    for i in range(9):                                                                      # rooflights on both slopes
        x = -40.0 + i * 10.0
        for s in (-1, 1):
            (ya, za), (yb, zb) = ((eaves + rise * (1 - d / (edge - zc)) + 0.05, zc + s * d) for d in (5.0, 13.0))
            m.face("glass", [(x - 1.0, ya, za), (x + 1.0, ya, za), (x + 1.0, yb, zb), (x - 1.0, yb, zb)], centre=(x, 0.0, zc))
    for i in range(6):                                                                      # pairs of sliding doors, half open
        x = -37.5 + i * 15.0
        m.box("paint_black", x - 3.0, x + 3.0, 0.05, 5.0, SHED_FRONT, SHED_FRONT + 0.04)
        m.box("timber", x - 1.6, x + 1.0, 0.05, 1.5, SHED_FRONT + 0.04, SHED_FRONT + 0.1)    # goods seen inside
        for s in (-1, 1):
            a, b = sorted((x + s * 1.9, x + s * 4.9))
            m.box("green_paint", a, b, 0.1, 5.1, SHED_FRONT + 0.12, SHED_FRONT + 0.26)
            m.beam("trim_white", (a + 0.15, 0.3, SHED_FRONT + 0.28), (b - 0.15, 4.9, SHED_FRONT + 0.28), 0.12)
        m.box("steel", x - 5.2, x + 5.2, 5.1, 5.3, SHED_FRONT, SHED_FRONT + 0.3)
    shed_canopy(m, 6.0, "paint_grey", 7.5)
    back_windows(m, 6.4, 7.6, 12, 4.0)


@asset("cargo-shed", "Cargo shed", "An air cargo shed with racks and roller beds: a 90 by 40 m hall clad in steel, nine doors to the apron under a canopy, each with a roller deck where containers leave their dollies, offices over them, and a blank back wall for the truck docks.",
       "transport", storeys=1, jobs=36, depth_m=1.0, icon="os-air-cargo-standard", footing=(SHED_W, SHED_D), centred=True)
def cargo_shed(m):
    hx, hz, roof = SHED_W / 2, SHED_D / 2, 11.2
    back = -hz + 0.06
    m.box("concrete_dark", -hx, hx, 0.0, 1.0, -hz, SHED_FRONT)
    m.box("cladding_silver", -hx, hx, 1.0, 9.6, back, SHED_FRONT)
    m.box("blue_paint", -hx, hx, 9.6, 10.6, back, SHED_FRONT)
    m.box("cladding_silver", -hx, hx, 10.6, roof, back, SHED_FRONT)
    for i in range(9):
        x = -40.0 + i * 10.0
        shed_door(m, x, 4.6, 4.8)
        roller_deck(m, x - 1.7, x + 1.7)
        m.box("light_warm", x - 0.4, x + 0.4, 5.35, 5.5, SHED_FRONT, SHED_FRONT + 0.2)
        m.box("glass", x - 1.5, x + 1.5, roof, roof + 0.25, -15.0, 10.0)                     # rooflights
    shed_canopy(m, 5.8, "paint_white", 10.0)
    windows_band(m, -hx + 3.0, hx - 3.0, 7.0, 9.0, SHED_FRONT, bay=4.2)
    for x in (-35.0, -5.0, 25.0):                                                           # air handling
        m.box("paint_grey", x - 2.0, x + 2.0, roof, SHED_H, -6.0, -2.0)
    back_windows(m, 6.8, 8.2, 9, 6.0)


@asset("cargo-shed-automated", "Cargo shed, automated", "An automated air cargo terminal: a 90 by 40 m hall in dark cladding with a door for containers every 5 m of its front and long roller decks before them, a glazed hall for the container lift in the middle, solar panels on the roof, and a blank back wall for the truck docks.",
       "transport", storeys=1, jobs=32, depth_m=1.0, icon="os-air-cargo-automated", footing=(SHED_W, SHED_D), centred=True)
def cargo_shed_automated(m):
    hx, hz, roof = SHED_W / 2, SHED_D / 2, 11.4
    back = -hz + 0.06
    m.box("concrete_dark", -hx, hx, 0.0, 1.0, -hz, SHED_FRONT)
    m.box("paint_grey", -hx, hx, 1.0, 7.0, back, SHED_FRONT)
    m.box("cladding_silver", -hx, hx, 7.0, 10.8, back, SHED_FRONT)
    m.box("paint_teal", -hx, hx, 10.8, roof, back, SHED_FRONT)
    for i in range(18):
        x = -42.5 + i * 5.0
        if abs(x) > 8.0:
            shed_door(m, x, 3.6, 4.2, "paint_teal", 3)
    for s in (-1, 1):                                                                       # the roller decks, one on each side of the lift hall
        roller_deck(m, *sorted((s * 10.0, s * 44.4)))
        for k, mat in enumerate(("aluminium", "paint_white", "paint_silver")):               # containers on their way in
            x = s * (15.0 + k * 10.0)
            m.box(mat, x - 1.55, x + 1.55, 0.54, 2.7, SHED_FRONT + 0.9, SHED_FRONT + 3.3)
    shed_canopy(m, 5.6, "cladding_silver", 10.0)
    m.box("glass", -8.0, 8.0, 0.0, 11.9, SHED_FRONT - 6.0, SHED_FRONT + 4.8)                  # the lift hall, through the canopy
    face = SHED_FRONT + 4.8
    for k in range(9):
        x = -8.0 + 2.0 * k
        m.box("aluminium", x - 0.08, x + 0.08, 0.0, 11.9, face, face + 0.1)
    for y in (3.0, 6.05, 9.0):
        m.box("aluminium", -8.0, 8.0, y - 0.08, y + 0.08, face, face + 0.12)
    m.box("paint_white", -8.4, 8.4, 11.9, 12.3, SHED_FRONT - 6.4, SHED_FRONT + SHED_CANOPY)
    for i in range(8):                                                                      # solar panels, tilted to one side
        x = -39.0 + i * 11.1
        for z in (-16.0, -11.5, -7.0, -2.5, 2.0, 6.5):
            y, a, b, c, d = roof, x - 4.6, x + 4.6, z - 1.6, z + 1.6
            p = [(a, y, c), (b, y, c), (b, y, d), (a, y, d), (a, y + 0.1, c), (b, y + 0.1, c), (b, y + 0.75, d), (a, y + 0.75, d)]
            m.solid("solar", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    for x in (-33.45, 33.15):
        m.box("paint_white", x - 0.55, x + 0.55, roof, SHED_H, -18.0, 8.5)                   # ducts between the panels
    back_windows(m, 7.6, 9.4, 9, 7.0)


def pier(m, L, gate_x, wide):
    """A terminal pier: a glazed corridor with a bridgehead and a gate on each long side at each gate_x. The corridor
    runs along X, the two sides face +Z and -Z; its root end, at -X, joins the terminal."""
    W, H = 24.0, 12.0
    m.box("cladding_silver", -L / 2, L / 2, 0.0, H, -W / 2, W / 2)
    windows_band(m, -L / 2 + 2.0, L / 2 - 2.0, 6.0, H - 1.0, W / 2, bay=6.0)
    windows_band(m, -L / 2 + 2.0, L / 2 - 2.0, 6.0, H - 1.0, -W / 2, bay=6.0, facing=-1)
    m.box("paint_white", -L / 2 - 1.0, L / 2 + 1.0, H, H + 0.8, -W / 2 - 1.0, W / 2 + 1.0)
    m.box("glass", -L / 2 + 1.0, L / 2 - 1.0, H + 0.8, H + 2.0, -3.0, 3.0)                    # the rooflight
    for x in gate_x:
        for sz in (-1, 1):
            z = sz * W / 2
            z_out = z + sz * 2.0
            m.box("cladding_silver", x - 2.5, x + 2.5, BRIDGEHEAD_Y - 0.4, BRIDGEHEAD_Y + 3.4, min(z, z_out), max(z, z_out))      # bridgehead
            m.box("door", x - 0.8, x + 0.8, BRIDGEHEAD_Y, BRIDGEHEAD_Y + 2.2, min(z_out, z_out + sz * 0.05), max(z_out, z_out + sz * 0.05))
            m.box("marking_yellow", x - 0.6, x + 0.6, BRIDGEHEAD_Y + 2.6, BRIDGEHEAD_Y + 3.2, min(z_out, z_out + sz * 0.06), max(z_out, z_out + sz * 0.06))   # gate number board


@asset("terminal-pier", "Terminal pier", "A 100 m pier for code C aircraft: a glazed corridor reaching out from the terminal with two bridgeheads on each side, 40 m apart, for four jet bridges.",
       "transport", storeys=2, jobs=60, visitors=600, depth_m=3.0, icon="plane-takeoff")
def terminal_pier(m):
    pier(m, 100.0, (-20.0, 20.0), False)


@asset("terminal-pier-wide", "Terminal pier, wide-body", "A 200 m pier for code E aircraft: a glazed corridor with two bridgeheads on each side, 80 m apart, each placed to serve a wide-body's forward doors with two or three jet bridges.",
       "transport", storeys=2, jobs=110, visitors=1100, depth_m=3.0, icon="plane-takeoff")
def terminal_pier_wide(m):
    pier(m, 200.0, (-40.0, 40.0), True)


# ---------------------------------------------------------------- stand props (#1417)

@asset("gse-chocks-cones", "Chocks and cones", "A set of wheel chocks and safety cones, laid out at a stand where an aircraft's nose and main wheels stop and its restraint line keeps vehicles off.",
       "prop", depth_m=0.3, icon="traffic-cone")
def gse_chocks_cones(m):
    for sx in (-1, 1):
        for z in (-0.5, 0.5):
            x0, x1 = sx * 0.3 - 0.15, sx * 0.3 + 0.15                                       # a wedge, 0.3 m wide and 0.22 m high
            m.solid("rubber", [(x0, 0.0, z - 0.1), (x1, 0.0, z - 0.1), (x1, 0.0, z + 0.1), (x0, 0.0, z + 0.1), (x0, 0.22, z + 0.1), (x1, 0.22, z + 0.1)],
                    [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])
    for x, z in ((-1.5, -1.5), (1.5, -1.5), (-1.5, 1.5), (1.5, 1.5)):
        m.frustum("paint_orange", x, z, 0.16, 0.04, 0.04, 0.7, seg=8)
        m.box("paint_orange", x - 0.2, x + 0.2, 0.0, 0.04, z - 0.2, z + 0.2)
        m.frustum("marking_white", x, z, 0.1, 0.07, 0.3, 0.4, seg=8)


@asset("gse-tail-stand", "Tail stand", "A tail stand: a steel prop that holds a regional turboprop's tail down while its heavy load is unloaded at the stand, so it does not tip back onto its tail.",
       "prop", depth_m=0.3, icon="traffic-cone")
def gse_tail_stand(m):
    m.box("iron", -0.5, 0.5, 0.0, 0.1, -0.5, 0.5)
    for sx in (-1, 1):
        m.beam("yellow_paint", (sx * 0.45, 0.1, 0.0), (sx * 0.1, 2.9, 0.0), 0.1)
    m.box("yellow_paint", -0.4, 0.4, 1.2, 1.28, -0.08, 0.08)
    m.box("rubber", -0.35, 0.35, 2.8, 3.0, -0.25, 0.25)                                          # the pad under the tail


# ---------------------------------------------------------------- heliport and vertiport parts (#1443)

def mirror_x(m):
    """Mirrors a finished model across X, windings and all: the game negates glTF X, so a model
    built as it stands in the game is right again there."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(-x if x else 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-x if x else 0.0, y, z) for x, y, z in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]
    m.children[:] = [(name, (-o[0] if o[0] else 0.0, o[1], o[2]), c) for name, o, c in m.children]
    for _, _, c in m.children:
        mirror_x(c)


# The design helicopter the pads are made for: D 13 m, so a 19.5 m take-off area, a 10.79 m touchdown circle and a 26 m site
# (HeliportDesign.Size); the game scales them to the pad's own.
HELI_D, HELI_FATO, HELI_TLOF, HELI_SITE = 13.0, 19.5, 10.79, 26.0


def ring(m, mat, r0, r1, y, seg=36, t=0.005):
    """A painted circle line between radii r0 and r1, lying at y."""
    for i in range(seg):
        a, b = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
        c = [(r * math.cos(k), r * math.sin(k)) for r, k in ((r0, a), (r1, a), (r1, b), (r0, b))]
        p = [(x, y, z) for x, z in c] + [(x, y + t, z) for x, z in c]
        m.solid(mat, p, [(4, 5, 6, 7), (1, 2, 6, 5), (3, 0, 4, 7)])


def pad_base(m, touchdown):
    """The safety area, the take-off area with its edge marks and white lights, the touchdown circle with its green lights."""
    s, f, t = HELI_SITE / 2, HELI_FATO / 2, HELI_TLOF / 2
    slab(m, "concrete_light", -s, s, -s, s, t=0.05)
    m.box("asphalt", -f, f, 0.05, 0.08, -f, f)
    for sx in (-1, 1):
        for sz in (-1, 1):
            x0, x1 = sorted((sx * f, sx * (f - 3.0)))
            z0, z1 = sorted((sz * f, sz * (f - 0.4)))
            paint(m, "marking_white", x0, x1, z0, z1, y=0.08)
            x0, x1 = sorted((sx * f, sx * (f - 0.4)))
            z0, z1 = sorted((sz * (f - 0.4), sz * (f - 3.0)))
            paint(m, "marking_white", x0, x1, z0, z1, y=0.08)
    for k in (-1, 1):                                                                            # the dashes between the corners
        a, b = sorted((k * f, k * (f - 0.4)))
        paint(m, "marking_white", -1.5, 1.5, a, b, y=0.08)
        paint(m, "marking_white", a, b, -1.5, 1.5, y=0.08)
    m.frustum(touchdown, 0.0, 0.0, t, t, 0.08, 0.1, seg=36)
    ring(m, "marking_white", t - 0.35, t, 0.1)
    for i in range(12):
        a = 2 * math.pi * (i + 0.5) / 12
        m.frustum("light_green", (t + 0.25) * math.cos(a), (t + 0.25) * math.sin(a), 0.1, 0.07, 0.08, 0.16, seg=6)
    e = f + 0.3
    for k in range(4):
        u = -e + k * e / 2
        for x, z in ((u, -e), (e, u), (-u, e), (-e, -u)):
            m.frustum("light_white", x, z, 0.1, 0.07, 0.05, 0.13, seg=6)


@asset("heli-pad", "Helicopter pad", "A helicopter pad of a heliport: a touchdown circle with its white H and green lights in the middle of a 19.5 m square take-off area, with a clear safety area round it. The game sizes it for the longest helicopter the pad is built for.",
       "prop", depth_m=0.6, icon="plane-landing")
def heli_pad(m):
    pad_base(m, "concrete_dark")
    paint(m, "marking_white", -1.6, -0.95, -2.2, 2.2, y=0.1)                                      # the H, upright to the first approach
    paint(m, "marking_white", 0.95, 1.6, -2.2, 2.2, y=0.1)
    paint(m, "marking_white", -0.95, 0.95, -0.33, 0.33, y=0.1)


@asset("vertipad", "Vertiport pad", "A vertiport pad for electric aircraft that take off straight up: a white V on a blue touchdown circle with green lights, in the middle of a 19.5 m square take-off area, with a clear safety area round it.",
       "prop", depth_m=0.6, icon="plane-landing")
def vertipad(m):
    pad_base(m, "vertiport_blue")
    for sx in (-1, 1):                                                                           # the V, upright to the first approach
        c = [(sx * 2.0, 2.4), (sx * 1.2, 2.4), (0.0, -1.0), (0.0, -2.6)]
        p = [(x, 0.1, z) for x, z in c] + [(x, 0.105, z) for x, z in c]
        m.solid("marking_white", p, [(4, 5, 6, 7), (0, 1, 5, 4), (3, 0, 4, 7)])


@asset("heli-stand", "Helicopter stand", "A stand where a helicopter or an electric aircraft parks, clear of the pad: a yellow circle 1.2 times as wide as the aircraft is long, with its lead-in line and the line its nose stops at.",
       "prop", depth_m=0.5, icon="plane-landing")
def heli_stand(m):
    r = HELI_D * 1.2 / 2
    m.frustum("apron_concrete", 0.0, 0.0, r, r, 0.0, 0.06, seg=36)
    ring(m, "marking_yellow", r - 0.45, r - 0.2, 0.06)
    paint(m, "marking_yellow", -0.1, 0.1, -r + 0.45, r * 0.4, y=0.06)                              # the lead-in line
    paint(m, "marking_yellow", -1.2, 1.2, r * 0.4, r * 0.4 + 0.25, y=0.06)
    ring(m, "marking_yellow", 1.4, 1.6, 0.06, seg=20)
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        m.frustum("light_blue", (r - 0.6) * math.cos(a), (r - 0.6) * math.sin(a), 0.08, 0.06, 0.06, 0.13, seg=6)


@asset("heli-charger", "Aircraft charger", "A fast charger for the electric aircraft of a vertiport: a power cabinet with its screen, a cooling unit beside it, and the thick cable with its plug on a post.",
       "prop", depth_m=0.6, icon="plug-zap")
def heli_charger(m):
    m.box("concrete", -1.0, 1.0, 0.0, 0.1, -0.75, 0.75)
    m.box("paint_white", -0.95, 0.15, 0.1, 1.8, -0.55, 0.35)                                       # the power cabinet
    m.box("vertiport_blue", -0.97, 0.17, 1.8, 2.05, -0.57, 0.37)
    m.box("window", -0.65, -0.15, 1.15, 1.5, 0.35, 0.37)                                           # its screen
    for k in range(4):
        m.box("paint_grey", -0.8, 0.0, 0.3 + k * 0.15, 0.36 + k * 0.15, 0.35, 0.37)                # louvres
    m.box("paint_grey", 0.22, 0.92, 0.1, 1.1, -0.55, 0.05)                                         # the cooling unit
    m.frustum("paint_black", 0.57, -0.25, 0.26, 0.26, 1.1, 1.14, seg=12)
    m.frustum("steel", 0.72, 0.45, 0.06, 0.06, 0.1, 1.5, seg=8)                                    # the plug's post
    m.box("yellow_paint", 0.6, 0.84, 1.2, 1.5, 0.45, 0.62)
    m.beam("tyre", (0.15, 0.7, 0.2), (0.45, 0.2, 0.5), 0.08)
    m.beam("tyre", (0.45, 0.2, 0.5), (0.72, 1.2, 0.55), 0.08)
    mirror_x(m)


@asset("heli-fire-station", "Heliport fire station", "The rescue and fire station of a heliport: one bay with a small fire engine behind a red door, a crew room beside it, a foam tank, and the windsock pilots land by.",
       "service", storeys=1, jobs=6, depth_m=1.2, icon="flame")
def heli_fire_station(m):
    slab(m, "concrete_light", -7.0, 7.0, -5.0, 5.0, t=0.06)
    m.box("render_grey", -6.5, -0.5, 0.06, 4.4, -4.0, 2.0)                                         # the engine bay
    m.box("fire_red", -5.6, -1.4, 0.06, 3.6, 2.0, 2.06)
    m.box("glass", -5.2, -1.8, 2.2, 2.8, 2.06, 2.08)
    m.box("fire_red", -6.6, -0.4, 4.4, 4.7, -4.1, 2.1)
    m.box("render_grey", -0.5, 4.0, 0.06, 3.0, -4.0, 1.0)                                          # the crew room
    m.box("paint_white", -0.4, 4.2, 3.0, 3.2, -4.2, 1.2)
    m.box("glass", 1.2, 3.6, 1.0, 2.3, 1.0, 1.05)
    m.box("door", -0.1, 0.8, 0.06, 2.1, 1.0, 1.05)
    m.tube("fire_red", (5.6, 0.95, -3.6), (5.6, 0.95, -0.4), 0.7, 0.7, seg=12)                     # the foam tank
    for z in (-3.0, -1.0):
        m.box("steel", 5.1, 6.1, 0.06, 0.45, z - 0.12, z + 0.12)
    m.frustum("paint_white", 5.9, 3.9, 0.07, 0.05, 0.06, 5.6, seg=8)                               # the windsock
    for k in range(3):
        mat = ("sock_orange", "paint_white", "sock_orange")[k]
        m.tube(mat, (5.9, 5.45 - k * 0.12, 3.95 - k * 0.6), (5.9, 5.33 - k * 0.12, 3.35 - k * 0.6), 0.32 - k * 0.06, 0.26 - k * 0.06, seg=8)
    mirror_x(m)


@asset("heli-fire-post", "Foam monitor", "A foam monitor at the edge of a helicopter pad: a remote-controlled red nozzle on a stand with its valve cabinet and extinguishers, the fire cover of a pad on a roof or of a small one on the ground.",
       "prop", depth_m=0.4, icon="flame")
def heli_fire_post(m):
    m.box("concrete", -0.9, 0.9, 0.0, 0.08, -0.6, 0.9)
    m.box("fire_red", -0.85, -0.05, 0.08, 1.0, -0.4, 0.1)                                          # the valve cabinet
    m.box("marking_white", -0.7, -0.2, 0.5, 0.8, 0.1, 0.11)
    m.frustum("fire_red", 0.4, 0.0, 0.12, 0.1, 0.08, 0.75, seg=8)                                  # the monitor on its stand
    m.box("steel", 0.22, 0.58, 0.72, 0.92, -0.16, 0.16)
    m.tube("fire_red", (0.4, 0.88, 0.05), (0.4, 1.15, 0.85), 0.09, 0.06, seg=8)
    for x in (-0.65, -0.35):
        m.frustum("fire_red", x, 0.38, 0.1, 0.1, 0.08, 0.62, seg=8)                                # extinguishers
        m.frustum("paint_black", x, 0.38, 0.05, 0.03, 0.62, 0.74, seg=6)
    mirror_x(m)


@asset("heli-deck", "Pad deck", "The deck of a helicopter pad on a roof: a 26 m square of steel and concrete 0.6 m thick with a safety net all round its edge. The game stretches it to carry the pad and its stands.",
       "prop", depth_m=0.4, icon="plane-landing")
def heli_deck(m):
    s = HELI_SITE / 2
    m.box("concrete_light", -s, s, 0.35, 0.6, -s, s)
    for k in range(5):
        x = -s + 0.3 + k * (2 * s - 0.6) / 4
        m.box("steel", x - 0.15, x + 0.15, 0.0, 0.35, -s, s)
        m.box("steel", -s, s, 0.1, 0.35, x - 0.12, x + 0.12)
    for k in (-1, 1):                                                                            # the net, a little below the deck
        a, b = sorted((k * s, k * (s + 1.2)))
        m.box("paint_grey", a, b, 0.42, 0.46, -s - 1.2, s + 1.2)
        m.box("paint_grey", -s, s, 0.42, 0.46, a, b)
        e = k * (s + 1.14)
        m.box("yellow_paint", e - 0.06, e + 0.06, 0.4, 0.55, -s - 1.2, s + 1.2)
        m.box("yellow_paint", -s - 1.08, s + 1.08, 0.4, 0.55, e - 0.06, e + 0.06)


@asset("heli-column", "Pad column", "A 10 m steel column with its foot, one of those that carry a helicopter pad's deck over a roof or the ground. The game stretches it to the deck's height.",
       "prop", depth_m=1.0, icon="plane-landing")
def heli_column(m):
    m.box("concrete", -0.6, 0.6, 0.0, 0.3, -0.6, 0.6)
    m.frustum("steel", 0.0, 0.0, 0.25, 0.25, 0.3, 9.7, seg=10)
    m.box("steel", -0.45, 0.45, 9.7, 10.0, -0.45, 0.45)


@asset("heli-core", "Pad lift and stair", "The lift and stair that bring passengers up to a helicopter pad on a roof: a 10 m glazed shaft beside the deck, level with it, so nothing stands above the pad. The game stretches it to the pad's height.",
       "prop", storeys=3, depth_m=1.5, icon="plane-landing")
def heli_core(m):
    m.box("concrete_light", -2.6, 0.2, 0.0, 9.8, -2.2, 2.2)                                        # the lift shaft
    m.box("glass", 0.2, 2.5, 0.0, 9.8, -2.0, 2.0)                                                 # the stair behind glass
    for k in range(4):
        y = k * 3.15
        m.box("paint_grey", 0.2, 2.6, y, y + 0.2, -2.1, 2.1)
    for z in (-2.05, 2.05):
        m.beam("steel", (0.3, 0.2, z), (2.5, 3.2, z), 0.12)
        m.beam("steel", (2.5, 3.4, z), (0.3, 6.3, z), 0.12)
        m.beam("steel", (0.3, 6.5, z), (2.5, 9.5, z), 0.12)
    m.box("door", -1.9, -0.5, 0.0, 2.2, 2.2, 2.25)
    m.box("paint_white", -2.7, 2.7, 9.8, 10.0, -2.3, 2.3)
    mirror_x(m)


@asset("gbas-station", "GBAS station", "The ground station of a satellite landing system (GBAS), which serves every runway end of an airport: four reference antennas on posts at the corners of a fenced plot, the equipment cabin with its cooling unit, and the short mast that sends the corrections to aircraft.",
       "prop", depth_m=0.5, icon="satellite-dish")
def gbas_station(m):
    s = 9.95
    slab(m, "gravel", -s, s, -s, s, t=0.05)
    for sx in (-1, 1):
        for sz in (-1, 1):                                                                       # the reference receivers' antennas
            x, z = sx * 7.6, sz * 7.6
            m.box("concrete", x - 0.5, x + 0.5, 0.05, 0.2, z - 0.5, z + 0.5)
            m.frustum("paint_grey", x, z, 0.09, 0.07, 0.2, 1.9, seg=8)
            m.frustum("paint_grey", x, z, 0.45, 0.45, 1.9, 1.96, seg=14)                             # the ground plane
            m.frustum("paint_white", x, z, 0.22, 0.14, 1.96, 2.25, seg=12)
            m.frustum("paint_white", x, z, 0.14, 0.0, 2.25, 2.4, seg=12)
    m.box("concrete", -3.6, 1.6, 0.05, 0.25, -2.2, 1.2)                                            # the equipment cabin
    m.box("paint_white", -3.4, 0.4, 0.25, 2.7, -2.0, 1.0)
    m.box("paint_grey", -3.5, 0.5, 2.7, 2.82, -2.1, 1.1)
    m.box("door", -2.9, -1.9, 0.25, 2.3, 1.0, 1.05)
    m.box("paint_grey", 0.6, 1.4, 0.25, 1.3, -1.6, -0.4)                                           # its cooling unit
    m.box("paint_black", 0.7, 1.3, 0.5, 1.1, -0.4, -0.37)
    m.box("concrete", 3.6, 4.8, 0.05, 0.25, -1.1, 0.1)                                             # the data link's mast
    m.frustum("marking_red", 4.2, -0.5, 0.08, 0.07, 0.25, 1.1, seg=8)
    m.frustum("paint_white", 4.2, -0.5, 0.07, 0.06, 1.1, 1.8, seg=8)
    m.frustum("marking_red", 4.2, -0.5, 0.06, 0.05, 1.8, 2.3, seg=8)
    m.box("paint_white", 3.85, 4.55, 2.3, 2.36, -0.53, -0.47)
    for x in (3.85, 4.55):
        m.box("paint_white", x - 0.03, x + 0.03, 2.0, 2.7, -0.53, -0.47)
    m.frustum("beacon_red", 4.2, -0.5, 0.07, 0.05, 2.36, 2.95, seg=6)
    for k in range(9):                                                                          # the fence, with its gate at the front
        u = -s + 0.05 + k * (2 * s - 0.1) / 8
        for sz in (-1, 1):
            m.box("steel", u - 0.04, u + 0.04, 0.05, 1.5, sz * (s - 0.05) - 0.04, sz * (s - 0.05) + 0.04)
            m.box("steel", sz * (s - 0.05) - 0.04, sz * (s - 0.05) + 0.04, 0.05, 1.5, u - 0.04, u + 0.04)
    for y in (0.4, 0.95, 1.45):
        m.box("steel", -s, s, y - 0.025, y + 0.025, -s, -s + 0.05)
        m.box("steel", -s, -4.0, y - 0.025, y + 0.025, s - 0.05, s)
        m.box("steel", -1.5, s, y - 0.025, y + 0.025, s - 0.05, s)
        for sx in (-1, 1):
            a, b = sorted((sx * s, sx * (s - 0.05)))
            m.box("steel", a, b, y - 0.025, y + 0.025, -s, s)
    m.box("concrete_light", -3.8, -1.6, 0.05, 0.09, 1.2, s)                                        # the path to the cabin door
    mirror_x(m)


if __name__ == "__main__":
    main([AIRPORTS], __doc__)
