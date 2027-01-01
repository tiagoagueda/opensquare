"""The parts of an airport's cargo area that core.freight-parts ships (issue #1421): a truck dock, a bay of a
high-bay store, the express sort hub, the mail centre and the five rooms for special cargo.

freight_parts.py registers and writes them; this module has no main. The cargo sheds themselves are
europe_airports.py's. AirportCargo.cs (Core/Air) keeps the same sizes as DESIGN, stands the models and stretches
each to its share of the drawn footprint, so a model fills its size exactly: nothing sticks out, and what is built
side by side meets without a gap. AirCargoModelsTests checks both.

Origin: the ground in the middle of the footprint, front +Z. A building's front is its airside and its back, -Z,
stands against the truck docks, so nothing is drawn on the back wall below 5.2 m. A dock's front looks away from its
building, to the lorries. Drawn in the game's axes and mirrored last, for the game negates glTF X.

No operator's livery, no names; the marks are the world's usual ones (an envelope, a snowflake, the hazard diamond).
"""

import math

from landmark_kit import mirror_x

# The size of each model, (across, deep, high), m: exactly its bounding box. AirportCargo.ModelSize and HeightOf keep the same.
DESIGN = {
    "air-truck-dock": (3.75, 4.0, 5.0),
    "air-uld-rack": (18.0, 18.0, 22.0),
    "air-sort-hub": (126.0, 72.0, 14.0),
    "air-mail-centre": (54.0, 36.0, 12.5),
    "air-cargo-room": (18.0, 12.0, 6.0),
    "air-dangerous-goods-room": (18.0, 12.0, 6.0),
    "air-animal-centre": (18.0, 12.0, 6.0),
    "air-vault": (18.0, 12.0, 6.0),
    "air-bonded-zone": (18.0, 12.0, 6.0),
}

_PRISM = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def uld(m, x, z, y=0.0, mat="aluminium", w=3.0, d=2.3, h=2.2, slope=0):
    """An air cargo container on the floor at y: slope -1 or 1 cuts its lower corner on that side, as a hold's
    containers have it; 0 is a square main-deck one."""
    x0, x1, z0, z1 = x - w / 2, x + w / 2, z - d / 2, z + d / 2
    if slope == 0:
        m.box("steel", x0, x1, y, y + 0.08, z0, z1)
        m.box(mat, x0 + 0.04, x1 - 0.04, y + 0.08, y + h, z0 + 0.04, z1 - 0.04)
        return
    cut = 0.6
    m.box("steel", x0 + (cut if slope < 0 else 0.0), x1 - (cut if slope > 0 else 0.0), y, y + 0.08, z0, z1)
    profile = [(-w / 2, 0.08), (w / 2 - cut, 0.08), (w / 2, 0.75), (w / 2, h), (-w / 2, h)]
    n = len(profile)
    p = [(x + slope * u, y + v, zz) for zz in (z0 + 0.04, z1 - 0.04) for u, v in profile]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def pallet(m, x, z, y=0.0, mat="timber", h=1.5):
    """A built-up pallet of boxes, 3.0 by 2.3 m, on its sheet."""
    m.box("steel", x - 1.5, x + 1.5, y, y + 0.06, z - 1.15, z + 1.15)
    m.box(mat, x - 1.4, x + 0.1, y + 0.06, y + h, z - 1.05, z + 1.05)
    m.box(mat, x + 0.12, x + 1.4, y + 0.06, y + h * 0.72, z - 1.05, z + 1.05)


def shutter(m, x, w, y0, y1, z, mat="paint_white", bars=4):
    """A closed roller door on a face at z that looks to +Z: its frame, its leaf and the leaf's bars."""
    m.box("paint_grey", x - w / 2 - 0.2, x + w / 2 + 0.2, y1, y1 + 0.3, z, z + 0.1)
    for s in (-1, 1):
        m.box("paint_grey", *sorted((x + s * w / 2, x + s * (w / 2 + 0.2))), y0, y1, z, z + 0.1)
    m.box(mat, x - w / 2, x + w / 2, y0, y1, z, z + 0.05)
    for k in range(1, bars):
        y = y0 + (y1 - y0) * k / bars
        m.box("paint_grey", x - w / 2, x + w / 2, y - 0.03, y + 0.03, z + 0.05, z + 0.07)


def register(asset, materials, problems):
    """Registers the parts with `asset` (freight_parts.collect_parts' decorator); one that is not DESIGN's size goes on `problems`."""
    materials.setdefault("cladding_silver", (0.72, 0.74, 0.76, 0.5, 0.45))          # as europe_airports.py
    materials.setdefault("straw", (0.86, 0.72, 0.38, 0.0, 1.0))
    materials.setdefault("gold_bar", (0.95, 0.74, 0.22, 0.9, 0.3))
    materials.setdefault("cold_blue", (0.36, 0.62, 0.86, 0.2, 0.45))

    def part(key, name, description, icon, storeys=1, jobs=0, type="transport", depth=1.5):
        def wrap(fn):
            def build(m):
                fn(m, *DESIGN[key])
                lo, hi = m.bounds()
                w, d, h = DESIGN[key]
                want = (-w / 2, 0.0, -d / 2, w / 2, h, d / 2)
                if any(abs(a - b) > 0.002 for a, b in zip(lo + hi, want)):
                    problems.append(f"{key}: lies in {tuple(round(v, 3) for v in lo + hi)}, DESIGN says {want}")
                mirror_x(m)
            asset(key, name, description, type, storeys=storeys, jobs=jobs, depth_m=depth, icon=icon)(build)
            return fn
        return wrap

    @part("air-truck-dock", "Air cargo truck dock", "One truck dock of an air cargo building: a door at the height of a lorry's bed in a small dock house, with its leveller, rubber shelter, buffers and lamp under a canopy, and guides for the lorry's wheels. The game sets one every 3.75 m along the back of the building.", "os-air-cargo-docks", depth=1.0)
    def truck_dock(m, W, D, H):
        hx, hz = W / 2, D / 2
        face = -0.4                                                                 # the dock house's front, 1.6 m out from the building
        m.box("concrete", -hx, hx, 0.0, 1.2, -hz, face)
        for s in (-1, 1):
            m.box("cladding_silver", *sorted((s * hx, s * 1.4)), 1.2, 4.3, -hz, face)
        m.box("cladding_silver", -hx, hx, 4.3, 4.7, -hz, face)
        m.box("cladding_silver", -1.4, 1.4, 1.2, 4.3, -hz, -hz + 0.05)
        m.box("paint_white", -1.4, 1.4, 1.2, 4.3, face - 0.2, face - 0.12)          # the door
        for k in range(1, 5):
            y = 1.2 + k * 0.62
            m.box("paint_grey", -1.4, 1.4, y - 0.02, y + 0.02, face - 0.12, face - 0.1)
        m.box("window", -0.9, -0.3, 2.75, 3.0, face - 0.12, face - 0.09)
        for s in (-1, 1):                                                           # the shelter a lorry backs into
            m.box("rubber", *sorted((s * 1.3, s * 1.65)), 1.2, 4.1, face, face + 0.5)
            m.box("rubber", *sorted((s * 0.75, s * 1.15)), 0.65, 1.12, face, face + 0.2)
            m.box("yellow_paint", *sorted((s * 1.5, s * 1.68)), 0.0, 0.25, face + 0.5, hz)      # wheel guides
        m.box("rubber", -1.65, 1.65, 4.1, 4.5, face, face + 0.5)
        m.box("steel", -1.0, 1.0, 1.16, 1.24, face - 0.1, face + 0.15)              # the leveller's lip
        m.box("paint_white", -hx, hx, 4.7, H, -hz, hz)                              # the canopy over the lorry's end
        m.box("light_warm", -0.4, 0.4, 4.6, 4.7, 0.6, 0.8)

    @part("air-uld-rack", "High-bay container store", "One 18 m bay of a high-bay store in a cargo shed: racks of air cargo containers on both sides of an aisle, worked by a stacker crane, under a tall clad housing that stands up through the shed's roof. The game repeats it to fill the store.", "os-air-cargo-high-bay", depth=2.0)
    def uld_rack(m, W, D, H):
        # Its racks stand inside the shed; what shows in the city is the housing above. That begins below the lowest eaves
        # (the manual shed's, 8.4 m), a hand's breadth in from the edge until it is over every roof (12.4 m), so it neither
        # shows its racks above a roof nor lies in the same plane as the shed's walls.
        hx, hz, top, gap = W / 2, D / 2, 8.0, 0.12
        m.box("concrete", -hx + gap, hx - gap, 0.0, 0.15, -hz + gap, hz - gap)
        for s in (-1, 1):
            for x in (2.3, 8.75):
                for z in (-8.75, 0.0, 8.75):
                    m.box("blue_paint", s * x - 0.12, s * x + 0.12, 0.15, top, z - 0.12, z + 0.12)
            for k in range(3):
                y = 0.4 + k * 2.6
                m.box("paint_orange", *sorted((s * 2.5, s * 8.55)), y, y + 0.18, -8.6, 8.6)
                for i in range(4):
                    if (i + 2 * k + (s > 0)) % 7 == 3:
                        continue                                                    # an empty place
                    uld(m, s * 5.5, -6.5 + i * 4.35, y + 0.18, ("aluminium", "paint_white", "paint_silver")[(i + k) % 3], w=5.0, d=3.1, h=2.2)
        for x in (-1.0, 1.0):                                                       # the stacker crane in the aisle
            m.box("yellow_paint", x - 0.2, x + 0.2, 0.7, top, 2.8, 3.2)
        m.box("yellow_paint", -1.7, 1.7, 0.2, 0.7, 1.2, 4.8)
        m.box("paint_grey", -1.5, 1.5, 5.0, 5.4, 1.6, 4.4)
        m.box("steel", -0.08, 0.08, 0.15, 0.2, -hz + gap, hz - gap)
        m.box("cladding_silver", -hx + gap, hx - gap, top, 12.4, -hz + gap, hz - gap)       # the housing
        m.box("paint_grey", -hx, hx, 12.4, 13.0, -hz, hz)
        m.box("cladding_silver", -hx, hx, 13.0, 19.4, -hz, hz)
        m.box("blue_paint", -hx, hx, 19.4, 20.4, -hz, hz)
        m.box("cladding_silver", -hx, hx, 20.4, 21.5, -hz, hz)
        for x in (-4.5, 4.5):                                                       # roof vents
            m.box("paint_grey", x - 0.9, x + 0.9, 21.5, H, -5.0, 5.0)

    @part("air-sort-hub", "Express sort hub", "The sorting building of an express parcel airline, 126 by 72 m: a raised sorting hall with a band of windows over a wide low building, a row of doors for air cargo containers under a deep canopy on the airside, and an office block at one corner. Lorries dock along its back. The game sets several side by side and deepens them for the larger hubs.", "os-air-cargo-sort-hub", storeys=2, jobs=200, depth=2.0)
    def sort_hub(m, W, D, H):
        # Stretched up to 2.5 times deep: no fine detail along Z.
        hx, hz, front, roof = W / 2, D / 2, 31.0, 10.0
        back = -hz + 0.06
        for x1, za, zb in ((hx, -hz, 20.0), (42.0, 20.0, front)):                   # round the office block's corner
            zw = max(za, back)
            m.box("concrete_dark", -hx, x1, 0.0, 1.0, za, zb)
            m.box("cladding_silver", -hx, x1, 1.0, 8.2, zw, zb)
            m.box("paint_orange", -hx, x1, 8.2, 9.2, zw, zb)
            m.box("cladding_silver", -hx, x1, 9.2, roof, zw, zb)
        for i in range(11):                                                         # container doors under the canopy
            x = -57.0 + i * 9.0
            shutter(m, x, 5.0, 0.05, 4.6, front, bars=5)
            m.box("light_warm", x - 0.5, x + 0.5, 5.25, 5.4, front, front + 0.2)
        m.box("paint_white", -hx, 42.0, 6.0, 6.5, front, hz)
        for i in range(9):
            x = -61.5 + i * 12.75
            m.box("steel", x - 0.2, x + 0.2, 0.0, 6.0, hz - 0.7, hz - 0.3)
        m.box("cladding_silver", -50.0, 40.0, roof, 11.0, -20.0, 14.0)              # the sorting hall
        m.box("window", -50.0, 40.0, 11.0, 12.4, -20.0, 14.0)
        for i in range(16):
            x = -50.0 + i * 6.0
            m.box("paint_grey", *sorted((x - 0.15, x + 0.15)), 11.0, 12.4, -20.1, 14.1)
        m.box("cladding_silver", -50.5, 40.5, 12.4, 13.0, -20.5, 14.5)
        for i in range(5):                                                          # plant on the hall's roof
            m.box("paint_white", -44.0 + i * 18.0, -38.0 + i * 18.0, 13.0, H, -5.0, 0.0)
        for x in (-57.0, 46.0, 54.0):                                               # rooflights beside it
            m.box("glass", x - 1.5, x + 1.5, roof, roof + 0.3, -26.0, 10.0)
        m.box("render_grey", 42.0, hx, 0.0, 13.4, 20.0, hz - 0.1)                   # the offices
        for y in (1.2, 4.6, 8.0):
            m.box("window", 43.0, hx - 1.0, y, y + 2.0, hz - 0.1, hz)
        m.box("window", 43.0, hx - 1.0, 11.0, 12.4, hz - 0.1, hz)
        m.box("paint_grey", 42.0, hx, 13.4, 13.7, 20.0, hz)
        for k in range(8):                                                          # high windows over the truck docks
            x = -52.0 + k * 14.8
            m.box("window", x - 5.0, x + 5.0, 6.2, 7.4, -hz, back)

    @part("air-mail-centre", "Airport mail centre", "The mail centre of an airport, 54 by 36 m: letters and parcels are sorted under a saw-toothed roof with north lights and leave by the doors to the apron or the truck docks along its back. A large envelope marks both long sides.", "os-air-cargo-mail", storeys=2, jobs=20, depth=1.5)
    def mail_centre(m, W, D, H):
        hx, hz, wall = W / 2, D / 2, 9.0
        z0, z1 = -hz + 0.12, hz - 1.6
        m.box("concrete_dark", -hx, hx, 0.0, 1.0, -hz, z1)
        m.box("render_cream", -hx, hx, 1.0, 7.8, z0, z1)
        m.box("paint_teal", -hx, hx, 7.8, wall, z0, z1)
        n = 6                                                                       # the saw-toothed roof, its glass towards the front
        for i in range(n):
            a, b = z0 + (z1 - z0) * i / n, z0 + (z1 - z0) * (i + 1) / n
            p = [(-hx, wall, a), (hx, wall, a), (hx, wall, b), (-hx, wall, b), (-hx, 11.9, b - 0.3), (hx, 11.9, b - 0.3)]
            m.solid("zinc", p, [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 3, 4), (1, 2, 5)])
            q = [(-hx + 1.0, 9.35, b + 0.0), (hx - 1.0, 9.35, b + 0.0), (hx - 1.0, 11.6, b - 0.23), (-hx + 1.0, 11.6, b - 0.23)]
            m.face("glass", q, centre=(0.0, 10.0, a))
        for x in (-20.0, 20.0):                                                     # extract stacks
            m.box("paint_grey", x - 0.5, x + 0.5, 9.6, H, -1.0, 0.0)
        for x in (-20.0, -12.0, 12.0, 20.0):
            shutter(m, x, 4.6, 0.05, 4.4, z1)
        for s in (-1, 1):                                                           # the canopies over the doors, on brackets
            m.box("paint_white", *sorted((s * 24.0, s * 8.0)), 5.0, 5.25, z1, hz)
            for x in (8.2, 16.0, 23.8):
                m.beam("paint_grey", (s * x, 6.4, z1), (s * x, 5.2, hz - 0.2), 0.1)
        m.box("window", -5.4, 5.4, 0.6, 3.4, z1, z1 + 0.05)                         # the way in for the staff
        m.box("door", -1.2, 1.2, 0.05, 2.5, z1 + 0.05, z1 + 0.09)

        def envelope(z, out, y, w, h):
            """A white envelope on a wall at z that looks to +Z (out 1) or -Z (-1), its flap's fold in the band's colour."""
            m.box("paint_white", -w / 2, w / 2, y - h / 2, y + h / 2, *sorted((z, z + out * 0.06)))
            zf = z + out * 0.08
            for s in (-1, 1):
                xa, ya, xb, yb = s * w * 0.46, y + h * 0.42, 0.0, y - h * 0.08
                m.face("paint_teal", [(xa, ya - 0.13, zf), (xb, yb - 0.13, zf), (xb, yb + 0.13, zf), (xa, ya + 0.13, zf)], centre=(0.0, y, z))
        envelope(z1, 1, 5.7, 4.6, 2.9)
        envelope(z0, -1, 6.6, 3.6, 2.2)
        for x in (-19.0, -10.0, 10.0, 19.0):                                        # high windows over the truck docks
            m.box("window", x - 3.0, x + 3.0, 6.0, 7.2, z0 - 0.06, z0)
        m.box("paint_grey", -hx, hx, wall - 0.1, wall, -hz, z0)                     # the gutter

    # ---------------------------------------------------------------- the rooms: a tool's picture each, never stood on the map

    def room(key, name, description, icon):
        return part(key, name, description, icon, type="prop", depth=0.3)

    def floor(m, W, D, mat="concrete_light"):
        m.box(mat, -W / 2, W / 2, 0.0, 0.1, -D / 2, D / 2)

    @room("air-cargo-room", "Cold room", "A cold room in a cargo shed for food, flowers and medicines: white insulated walls, a sliding door, cooling units on the roof and chilled containers before it.", "os-air-cargo-cold")
    def cold_room(m, W, D, H):
        floor(m, W, D)
        x0, x1, z0, z1 = -8.4, 8.4, -5.6, 1.6
        m.box("paint_white", x0, x1, 0.1, 4.6, z0, z1)
        for k in range(1, 7):                                                       # the panels' joints
            x = x0 + (x1 - x0) * k / 7
            m.box("render_grey", x - 0.03, x + 0.03, 0.1, 4.6, z1, z1 + 0.02)
        m.box("blue_paint", x0 - 0.05, x1 + 0.05, 4.6, 5.0, z0 - 0.05, z1 + 0.05)
        m.box("paint_black", -6.6, -2.6, 0.1, 3.4, z1, z1 + 0.04)                   # the doorway, its door slid half aside
        m.box("cold_blue", -4.4, -0.4, 0.15, 3.6, z1 + 0.08, z1 + 0.28)
        m.box("steel", -7.0, 0.2, 3.62, 3.8, z1, z1 + 0.32)
        m.box("steel", -4.1, -3.9, 1.2, 2.0, z1 + 0.28, z1 + 0.36)
        for x in (-5.0, 0.0, 5.0):                                                  # cooling units
            m.box("paint_grey", x - 1.4, x + 1.4, 5.0, H, -3.6, -1.0)
            for s in (-0.65, 0.65):
                m.tube("paint_black", (x + s, 5.5, -1.0), (x + s, 5.5, -0.95), 0.4, 0.4, seg=10)
        m.box("blue_paint", 3.2, 5.6, 2.1, 4.5, z1, z1 + 0.06)
        for a in (90, 30, 150):                                                     # a snowflake
            u, v = 1.0 * math.cos(math.radians(a)), 1.0 * math.sin(math.radians(a))
            m.beam("paint_white", (4.4 - u, 3.3 - v, z1 + 0.06), (4.4 + u, 3.3 + v, z1 + 0.06), 0.16)
        uld(m, -4.6, 4.2, 0.1, "paint_white", slope=-1)
        uld(m, 0.0, 4.2, 0.1, "paint_white")
        uld(m, 4.6, 4.2, 0.1, "cold_blue", slope=1)

    @room("air-dangerous-goods-room", "Dangerous goods room", "A store for dangerous goods in a cargo shed: three fire-walled bays with a kerb that holds a spill, for drums, gas cylinders and packed chemicals, under a vented roof, a hazard diamond before each.", "os-air-cargo-dangerous")
    def dangerous_room(m, W, D, H):
        floor(m, W, D, "concrete")
        x0, x1, z0, z1 = -8.6, 8.6, -5.6, 1.4
        m.box("concrete", x0, x1, 0.1, 4.4, z0, z0 + 0.4)
        for k in range(4):
            x = x0 + 0.2 + (x1 - x0 - 0.4) * k / 3
            m.box("concrete_light", x - 0.2, x + 0.2, 0.1, 4.4, z0 + 0.4, z1)
        m.box("yellow_paint", x0, x1, 0.1, 0.4, z1, z1 + 0.25)                      # the kerb
        m.box("paint_grey", x0 - 0.2, x1 + 0.2, 4.4, 4.8, z0 - 0.2, z1 + 0.6)
        m.box("red_paint", x0 - 0.2, x1 + 0.2, 4.45, 4.75, z1 + 0.6, z1 + 0.65)
        for x in (-5.7, 0.0, 5.7):                                                  # the roof's vents
            m.frustum("steel", x, -2.4, 0.45, 0.45, 4.8, 5.6, seg=10)
            m.frustum("steel", x, -2.4, 0.8, 0.3, 5.6, H, seg=10)
        for i in range(3):                                                          # drums
            for k in range(2):
                m.frustum(("blue_paint", "paint_orange", "yellow_paint")[(i + k) % 3], -7.0 + i * 1.25, -0.2 - k * 1.4, 0.55, 0.55, 0.1, 1.7, seg=12)
        for i in range(4):                                                          # gas cylinders in their rack
            x = -1.15 + i * 0.75
            m.frustum("green_paint", x, -1.0, 0.26, 0.26, 0.1, 2.0, seg=10)
            m.frustum("green_paint", x, -1.0, 0.26, 0.1, 2.0, 2.3, seg=10)
        for y in (0.9, 1.7):
            m.box("steel", -1.8, 1.8, y, y + 0.08, -0.72, -0.64)
        for x in (-1.8, 1.72):
            m.box("steel", x, x + 0.08, 0.1, 1.78, -1.4, -0.64)
        pallet(m, 5.7, -1.0, 0.1, "red_paint", 1.6)
        for x, mat in ((-5.7, "red_paint"), (0.0, "sign_yellow"), (5.7, "paint_white")):    # the hazard diamonds, on boards before each bay
            m.box("steel", x - 0.06, x + 0.06, 0.1, 1.7, 3.42, 3.48)
            r = 1.0
            m.solid(mat, [(x + u, 2.6 + v, z) for z in (3.4, 3.5) for u, v in ((r, 0), (0, r), (-r, 0), (0, -r))], _PRISM)
            m.face("paint_black", [(x - 0.38, 2.3, 3.52), (x + 0.38, 2.3, 3.52), (x, 3.1, 3.52)], centre=(x, 2.6, 3.4))

    @room("air-animal-centre", "Animal centre", "An animal centre in a cargo shed for horses, livestock, pets and zoo animals in transit: a quiet building with stalls and a vet's room, straw in open pens, and travelling crates waiting.", "os-air-cargo-animals")
    def animal_centre(m, W, D, H):
        floor(m, W, D)
        x0, x1, z0, z1 = -8.4, 8.4, -5.4, 0.0
        m.box("render_cream", x0, x1, 0.1, 3.6, z0, z1)
        m.gable_roof("awning_green", x0 - 0.4, x1 + 0.4, z0 - 0.5, z1 + 0.5, 3.6, 1.9)
        m.box("paint_white", -1.5, 1.5, 4.9, H, -3.4, -2.0)                         # the ridge vent
        for x in (-6.4, -3.2, 0.0):                                                 # stalls, the upper half of their doors open
            m.box("timber_dark", x - 1.0, x + 1.0, 0.1, 1.5, z1, z1 + 0.08)
            m.box("paint_black", x - 1.0, x + 1.0, 1.5, 2.7, z1, z1 + 0.04)
            m.beam("trim_white", (x - 0.9, 0.2, z1 + 0.1), (x + 0.9, 1.4, z1 + 0.1), 0.1)
        m.box("window", 3.4, 5.4, 1.1, 2.5, z1, z1 + 0.06)
        m.box("door", 6.2, 7.4, 0.1, 2.3, z1, z1 + 0.06)
        m.box("straw", -8.2, 1.8, 0.1, 0.22, 0.7, 5.6)
        for a, b in (((-8.4, 0.4), (-8.4, 5.8)), ((-3.2, 0.4), (-3.2, 5.8)), ((2.0, 0.4), (2.0, 5.8)), ((-8.4, 5.8), (2.0, 5.8))):
            for y in (0.6, 1.0, 1.4):
                m.beam("trim_white", (a[0], y, a[1]), (b[0], y, b[1]), 0.09)
        for x in (-8.4, -5.8, -3.2, -0.6, 2.0):
            m.box("trim_white", x - 0.08, x + 0.08, 0.1, 1.6, 5.72, 5.88)
        for x, z, w, d, h in ((4.4, 3.8, 2.0, 2.6, 2.3), (6.9, 2.4, 1.6, 1.2, 1.2), (6.9, 4.6, 1.6, 1.2, 1.2)):       # travelling crates
            front = z + d / 2
            m.box("timber", x - w / 2, x + w / 2, 0.1, h, z - d / 2, front)
            m.box("paint_black", x - w * 0.36, x + w * 0.36, h * 0.35, h * 0.85, front, front + 0.02)
            for k in range(5):
                u = x - w * 0.36 + w * 0.72 * k / 4
                m.box("steel", u - 0.03, u + 0.03, h * 0.35, h * 0.85, front + 0.02, front + 0.06)

    @room("air-vault", "Vault", "A vault in a cargo shed for gold, banknotes, art and other valuables: a strongroom of thick concrete with a round steel door, behind a caged and watched entrance.", "os-air-cargo-vault")
    def vault(m, W, D, H):
        floor(m, W, D)
        x0, x1, z0, z1 = -8.6, 8.6, -5.6, 0.4
        cx, cy = -2.6, 2.6                                                          # the round door
        m.box("concrete", x0, x1, 0.1, 5.2, z0, z1)
        m.box("concrete_dark", x0 - 0.2, x1 + 0.2, 5.2, 5.6, z0 - 0.2, z1 + 0.4)
        for x in (x0 + 0.5, x1 - 0.5):                                              # buttresses
            m.box("concrete_dark", x - 0.5, x + 0.5, 0.1, 5.2, z1, z1 + 0.3)
        m.tube("paint_grey", (cx, cy, z1), (cx, cy, z1 + 0.35), 2.2, 2.2, seg=28)
        m.tube("steel", (cx, cy, z1 + 0.35), (cx, cy, z1 + 0.6), 1.85, 1.75, seg=28)
        for k in range(8):
            u, v = 1.4 * math.cos(math.pi * k / 4), 1.4 * math.sin(math.pi * k / 4)
            m.tube("aluminium", (cx + u, cy + v, z1 + 0.6), (cx + u, cy + v, z1 + 0.7), 0.13, 0.13, seg=8)
        m.tube("yellow_paint", (cx, cy, z1 + 0.6), (cx, cy, z1 + 0.9), 0.22, 0.22, seg=12)
        for a in (90, 30, 150):                                                     # its handwheel
            u, v = 0.75 * math.cos(math.radians(a)), 0.75 * math.sin(math.radians(a))
            m.beam("yellow_paint", (cx - u, cy - v, z1 + 0.8), (cx + u, cy + v, z1 + 0.8), 0.12)
        m.box("paint_grey", cx - 2.5, cx - 2.05, 1.4, 3.8, z1, z1 + 0.5)            # its hinge
        m.box("paint_black", 3.6, 5.8, 1.6, 2.8, z1, z1 + 0.05)                     # the guard's window
        for k in range(5):
            m.box("steel", 3.66 + k * 0.5, 3.74 + k * 0.5, 1.6, 2.8, z1 + 0.05, z1 + 0.12)
        for s in (-1, 1):                                                           # cameras under the roof's edge
            m.box("paint_white", s * 6.6 - 0.15, s * 6.6 + 0.15, 4.4, 4.7, z1 + 0.1, z1 + 0.8)
            m.box("paint_white", s * 6.6 - 0.05, s * 6.6 + 0.05, 4.7, 5.2, z1 + 0.1, z1 + 0.2)
        m.box("paint_grey", 0.75, 1.25, 5.6, 5.75, -1.25, -0.75)
        m.box("beacon_red", 0.85, 1.15, 5.75, H, -1.15, -0.85)
        for xa, xb in ((-8.4, 1.4), (4.6, 8.4)):                                    # the cage before it, its way in open
            n = int((xb - xa) / 0.7)
            for k in range(n + 1):
                x = xa + (xb - xa) * k / n
                m.box("fence", x - 0.04, x + 0.04, 0.1, 2.4, 5.36, 5.44)
            for y in (0.4, 1.4, 2.4):
                m.box("fence", xa, xb, y - 0.04, y + 0.04, 5.34, 5.46)
        for i in range(2):                                                          # gold bars on their pallets
            x = 5.65 + i * 1.7
            m.box("timber", x - 0.65, x + 0.65, 0.1, 0.25, 2.2, 3.4)
            for k in range(3):
                m.box("gold_bar", x - 0.55 + 0.1 * k, x + 0.55 - 0.1 * k, 0.25 + 0.2 * k, 0.45 + 0.2 * k, 2.3 + 0.1 * k, 3.3 - 0.1 * k)

    @room("air-bonded-zone", "Bonded zone", "A bonded zone on a cargo shed's floor: containers and pallets from abroad wait behind a customs fence until their duty is cleared, past a barrier and an inspector's booth.", "os-air-cargo-bonded")
    def bonded_zone(m, W, D, H):
        floor(m, W, D)
        hx, hz = W / 2 - 0.3, D / 2 - 0.3
        m.box("sign_yellow", -hx, 4.8, 0.1, 0.11, 3.0, 3.3)

        def fence(a, b, top=3.0):
            """A length of tall mesh fence between two points."""
            (xa, za), (xb, zb) = a, b
            n = max(1, int(math.hypot(xb - xa, zb - za) / 0.8))
            for k in range(n + 1):
                x, z = xa + (xb - xa) * k / n, za + (zb - za) * k / n
                t = 0.08 if k in (0, n) else 0.03
                m.box("fence", x - t, x + t, 0.1, top, z - t, z + t)
            for y in (0.3, 1.2, 2.1, top - 0.08):
                m.beam("fence", (xa, y, za), (xb, y, zb), 0.05)
        fence((-hx, 2.6), (-hx, -hz))
        fence((-hx, -hz), (hx, -hz))
        fence((hx, -hz), (hx, 2.6))
        fence((-hx, 2.6), (-0.4, 2.6))
        fence((4.6, 2.6), (hx, 2.6))
        m.box("paint_grey", -0.6, -0.1, 0.1, 1.3, 3.5, 4.0)                         # the barrier, down
        for k in range(6):
            m.box("red_paint" if k % 2 == 0 else "paint_white", -0.1 + k * 0.85, 0.75 + k * 0.85, 1.0, 1.16, 3.67, 3.83)
        m.box("paint_white", 5.4, 8.2, 0.1, 2.8, 3.2, 5.5)                          # the inspector's booth
        m.box("glass", 5.36, 7.6, 1.1, 2.2, 3.4, 5.54)
        m.box("sign_blue", 5.2, 8.4, 2.8, 3.1, 3.0, 5.7)
        for i, mat in enumerate(("aluminium", "paint_white", "paint_silver")):
            uld(m, -6.6 + i * 3.9, -3.6, 0.1, mat, slope=(-1, 0, 1)[i])
        pallet(m, 5.9, -3.6, 0.1)
        pallet(m, -6.6, 0.0, 0.1, "timber", 1.8)
        uld(m, -2.7, 0.0, 0.1, "aluminium")
        pallet(m, 5.9, 0.0, 0.1, "brick_yellow", 1.4)
        for x in (-hx, hx):                                                         # lamp masts at the back corners
            m.box("steel", x - 0.08, x + 0.08, 3.0, H - 0.2, -hz - 0.08, -hz + 0.08)
            m.box("light_warm", x - 0.3, x + 0.3, H - 0.2, H, -hz - 0.1, -hz + 0.5)
