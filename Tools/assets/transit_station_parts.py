#!/usr/bin/env python3
"""The parts of a drawn station, in core.stations (issue #1390): the models the station tool's parts mode places.

    python3 Tools/assets/transit_station_parts.py [--list]

Writes the assets/ folder of Assets/StreamingAssets/Packages/core.stations
(the package's manifest and its presets are not generated: they are kept by
hand). It borrows europe_transit.py's helpers (the materials, place, panel,
the pictograms), so the parts look like the transit pack's stations.

Each is core.stations/station-part-<key> (StationPartCatalog.ModelId), drawn by
StationPartsView at the part's Position: its origin is the part's floor, in
the middle of its footprint, its length along +Z (the part's yaw; along the
platform for a part on one) and its width across X. The view fits each to
the part's size (StationPartModels, the DESIGN sizes below are its table):

- footprint: stretched along and across to the part's length and width (halls,
  gates and machines, the foot crossing, benches, barriers, mini-highs,
  airlocks);
- rise: stretched in height too, by the part's rise over the rise it is built
  for, so the slope stays the one the rules give for that length (stairs,
  escalators, ramps; an end ramp by the platform's height);
- shaft: a lift's shaft stretched to its rise plus the 3 m over the top
  landing;
- sections: one section of a part that runs a long way (footbridges,
  underpasses, canopies, screen doors) repeated along its length, each
  stretched a little so a whole number fit.

Four more pieces the view adds: station-part-support, the steel trestle under
each end of a footbridge or a concourse over the tracks, and under the middle
of a long one, stretched down to the ground; station-part-crossing-light, the
warning lights and sounder at each end of a foot crossing (B8);
station-part-canopy-column, a canopy section's column, which stands 1 m from
the platform's back however wide the section is stretched (#1525); and
station-part-street-stair-well, a flight of the stairs from the street with
its walls, as many one under the other as the way down needs (#1525).

On a platform the edge (the track side) is the model's +X in the game: the
view turns a part half round on a platform whose track is on its other side.
The game mirrors glTF X, so every model here is drawn in the game's axes and
mirrored (landmark_kit.mirror_x) before it is written. Stairs, escalators and
ramps rise towards +Z; the view turns one that goes down (to an underpass, or
from a raised platform to the street) half round and lowers it by its rise. An
end ramp's top, at its origin's height, is its -Z end; the view puts that end
at the platform's end with the ramp running out from it.

Furniture and the low parts (PROPS) are type prop, on a footing; the rest are
transport, like the pack's stations, and carry their dates (asset_dates.py).

Plain and neutral, for any region: steel, glass, concrete and paving, the
platform pack's tactile yellow, pictograms without letters.
"""

import argparse
import math
import os
import shutil
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import mirror_x  # noqa: E402

# The size each model is built for, (along, across, rise or height), m: StationPartModels.cs keeps the same table and
# StationPartModelsTests checks it against the models' asset.toml.
STEP_RISE, STEP_GOING, STEPS_PER_FLIGHT, STAIR_LANDING, END_CLEAR = 0.15, 0.30, 16, 1.6, 2.5
STAIR_RISE = 4.8                                   # 32 steps in two flights
STAIR_LENGTH = round((32 - 1) * STEP_GOING + STAIR_LANDING + 2 * END_CLEAR, 3)      # PlatformRules.Stairs.Length(4.8)
ESCALATOR_LENGTH = round(7.11 + 1.7321 * STAIR_RISE + 2 * END_CLEAR, 3)             # .EscalatorLength(4.8)
LIFT_CAR, LIFT_TOP = 2.8, 3.0
RAMP_RISE, RAMP_LANDING = 1.0, 1.5
RAMP_LENGTH = 12.0 + 1 * RAMP_LANDING + 2 * RAMP_LANDING                             # 1:12 with a landing; one at each end
END_RAMP_HEIGHT = 0.55
END_RAMP_LENGTH = END_RAMP_HEIGHT / 0.125                                            # the end gradient, 1:8
DECK = 0.9                                         # PlatformRules.Stairs.DeckDepth: a footbridge's deck under its floor
SECTION = {"footbridge": 4.0, "underpass": 5.0, "canopy": 10.0, "screen-doors-half": 5.0, "screen-doors-full": 5.0}
CANOPY_HEIGHT = 3.5                                # the roof's underside over the platform
SUPPORT_HEIGHT = 6.0
STREET_FLIGHT = 6.0                                # a flight of the stairs from the street: UndergroundStations.EntranceDepth

# Furniture and the low parts no one stands inside: props (the asset checks' sizes and storeys are a building's).
PROPS = {"ramp", "foot-crossing", "crossing-light", "bench", "end-barrier", "end-ramp", "mini-high", "screen-doors-half",
         "ticket-gate", "validator", "ticket-machine", "canopy-column"}
PROP_FOOTING = 0.6                                 # under the end ramp's foot

DESIGN = {
    "stairs": (STAIR_LENGTH, 1.9, STAIR_RISE),
    "escalator": (ESCALATOR_LENGTH, 1.6, STAIR_RISE),
    "lift": (LIFT_CAR + 2 * END_CLEAR, 1.8, STAIR_RISE),
    "ramp": (RAMP_LENGTH, 2.0, RAMP_RISE),
    "footbridge": (SECTION["footbridge"], 3.0, 2.8),
    "underpass": (SECTION["underpass"], 3.0, 3.0),
    "foot-crossing": (10.0, 3.0, 0.05),
    "concourse": (20.0, 10.0, 4.4),
    "concourse-over-tracks": (20.0, 12.0, 4.4),
    "building": (20.0, 12.0, 5.2),
    "street-entrance": (9.0, 4.17, 3.6),
    "street-entrance-stairs": (9.0, 4.17, 2.9),
    "street-stair-well": (9.0, 3.57, STREET_FLIGHT),
    "canopy": (SECTION["canopy"], 6.0, CANOPY_HEIGHT + 0.45),
    "canopy-column": (0.5, 1.65, CANOPY_HEIGHT + 0.1),
    "bench": (2.0, 0.6, 0.85),
    "end-barrier": (0.3, 6.0, 1.2),
    "end-ramp": (END_RAMP_LENGTH, 6.0, END_RAMP_HEIGHT),
    "mini-high": (10.0, 2.0, 1.55),
    "airlock": (6.0, 3.0, 3.3),
    "screen-doors-half": (SECTION["screen-doors-half"], 0.3, 1.55),
    "screen-doors-full": (SECTION["screen-doors-full"], 0.3, 3.0),
    "ticket-gate": (2.0, 0.9, 1.2),
    "validator": (0.3, 0.3, 1.35),
    "ticket-machine": (0.6, 0.8, 1.85),
    "staff-point": (2.0, 2.0, 2.7),
    "control-room": (2.0, 2.0, 2.9),
    "vacuum-plant": (2.0, 2.0, 2.8),
    "support": (1.0, 3.0, SUPPORT_HEIGHT),
    "crossing-light": (0.3, 0.6, 2.5),
}

def register(g):
    """Registers this module's assets with europe_transit's asset decorator, g["asset"]."""
    asset = g["asset"]
    lowpoly = g["lowpoly"]
    Mesh = g["Mesh"]
    place = g["place"]
    panel = g["panel"]
    train_pictogram = g["train_pictogram"]
    rect, ngon = g["rect"], g["ngon"]
    lowpoly.MATERIALS.setdefault("rubber_panel", (0.16, 0.16, 0.17, 0.0, 0.95))
    lowpoly.MATERIALS.setdefault("tile_white", (0.88, 0.88, 0.85, 0.1, 0.4))
    lowpoly.MATERIALS.setdefault("pressure_white", (0.86, 0.87, 0.88, 0.5, 0.35))

    def part(key, name, description, icon, depth=1.0):
        """The asset decorator for a station part, the model mirrored for the game (it is drawn in the game's axes).
        Type transport on foundations `depth` m deep, as the stations; the furniture and the low parts that are no
        building (PROPS) are props on a footing, like the pack's platforms and canopies."""
        prop = key in PROPS

        def wrap(fn):
            def build(m):
                fn(m)
                mirror_x(m)
                # mirror_x leaves moving parts (child nodes) alone: theirs are mirrored here.
                m.children[:] = [(n, (-o[0] + 0.0, o[1], o[2]), c) for n, o, c in m.children]
                for _, _, c in m.children:
                    mirror_x(c)
            asset("station-part-" + key, name, description, "prop" if prop else "transport",
                  depth_m=PROP_FOOTING if prop else depth, icon=icon)(build)
            return fn
        return wrap

    def prism_x(m, mat, profile, x0, x1):
        """A convex profile [(z, y)] in the Z-Y plane, run across X from x0 to x1."""
        n = len(profile)
        p = [(x0, y, z) for z, y in profile] + [(x1, y, z) for z, y in profile]
        m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])

    def rail_x(m, x, z0, y0, z1, y1, post_every=1.5, height=1.0, mat="steel"):
        """A handrail at x from (z0, y0) to (z1, y1), height above the line, on posts."""
        m.beam(mat, (x, y0 + height, z0), (x, y1 + height, z1), 0.05)
        n = max(1, int(abs(z1 - z0) / post_every))
        for i in range(n + 1):
            f = i / n
            z, y = z0 + (z1 - z0) * f, y0 + (y1 - y0) * f
            m.box(mat, x - 0.025, x + 0.025, y, y + height, z - 0.025, z + 0.025)

    def glass_x(m, x, z0, y0, z1, y1, height=0.95, t=0.02):
        """A glass balustrade at x along a line from (z0, y0) to (z1, y1)."""
        prism_x(m, "glass", [(z0, y0 + 0.05), (z1, y1 + 0.05), (z1, y1 + height), (z0, y0 + height)], x - t, x + t)

    def stair_steps(m, mat, x0, x1, z_start, rise, steps_per_flight=STEPS_PER_FLIGHT, landing=STAIR_LANDING):
        """Solid steps from the floor at z_start, rising towards +Z, with a landing between flights; returns the
        (z, y) of the pitch line's corners, for the balustrades."""
        steps = int(math.ceil(rise / STEP_RISE - 1e-4))
        h = rise / steps
        z = z_start
        line = [(z, 0.0)]
        for i in range(steps):
            top = (i + 1) * h
            going = STEP_GOING
            last_of_flight = (i + 1) % steps_per_flight == 0 and i + 1 < steps
            if last_of_flight:
                going = landing
            if i == steps - 1:
                going = 0.3
            m.box(mat, x0, x1, 0.0, top, z, z + going)
            if last_of_flight:
                line.append((z, top))
                line.append((z + going, top))
            z += going
        line.append((z, rise))
        return line

    # ---------------------------------------------------------------- ways up and down

    @part("stairs", "Station stairs", "A fixed stair between levels of a station, 1.9 m wide, in two flights with a landing, between low concrete strings with glass balustrades and steel handrails. Built for a 4.8 m rise; the game stretches it to the rise.", "footprints")
    def stairs(m):
        L, W, R = DESIGN["stairs"]
        x0, x1 = -W / 2, W / 2
        line = stair_steps(m, "stair_stone", x0 + 0.12, x1 - 0.12, -L / 2 + END_CLEAR, R)
        for x in (x0, x1 - 0.12):
            for (za, ya), (zb, yb) in zip(line, line[1:]):
                prism_x(m, "concrete_light", [(za, 0.0), (zb, 0.0), (zb, yb + 0.15), (za, ya + 0.15)], x, x + 0.12)
        for x in (x0 + 0.06, x1 - 0.06):
            for (za, ya), (zb, yb) in zip(line, line[1:]):
                glass_x(m, x, za, ya + 0.15, zb, yb + 0.15)
                m.beam("steel", (x, ya + 1.1, za), (x, yb + 1.1, zb), 0.05)
        # Tactile warnings at the foot and the head of the stair.
        z_foot, z_head = line[0][0], line[-1][0]
        m.box("tactile_yellow", x0 + 0.12, x1 - 0.12, 0.0, 0.01, z_foot - 0.6, z_foot - 0.2)
        m.box("tactile_yellow", x0 + 0.12, x1 - 0.12, R, R + 0.01, z_head, z_head + 0.4)

    @part("escalator", "Escalator", "An escalator between levels of a station at 30 degrees, its steps between glass balustrades with black handrails, the truss clad in brushed steel. Built for a 4.8 m rise; the game stretches it to the rise.", "chevrons-up")
    def escalator(m):
        L, W, R = DESIGN["escalator"]
        x0, x1 = -W / 2, W / 2
        za, zb = -L / 2 + END_CLEAR, L / 2 - END_CLEAR
        low, high = 2.4, 2.4
        run = R * 1.7321
        flat = (zb - za) - run - low - high
        z1 = za + low + flat / 2
        z2 = z1 + run
        # The truss: a flat lower end, the incline and the upper landing, each a convex piece.
        prism_x(m, "aluminium", [(za, 0.0), (z1, 0.0), (z1, 0.12), (za, 0.12)], x0, x1)
        prism_x(m, "aluminium", [(z1, 0.0), (z2, R - 1.1), (z2, R + 0.12), (z1, 0.12)], x0, x1)
        prism_x(m, "aluminium", [(z2, R - 1.1), (zb, R - 1.1), (zb, R + 0.12), (z2, R + 0.12)], x0, x1)
        prism_x(m, "aluminium", [(z1 - 0.8, 0.0), (z1, 0.0), (z2, R - 1.1), (z2 - 0.8, R - 1.1)], x0 + 0.05, x1 - 0.05)
        # The steps: dark treads with yellow edges on the incline.
        n = int(run / 0.4)
        for i in range(n):
            zs = z1 + run * i / n
            ys = 0.12 + (R) * i / n
            m.box("paint_black", x0 + 0.2, x1 - 0.2, ys, ys + R / n, zs, zs + run / n)
            m.box("yellow_paint", x0 + 0.2, x1 - 0.2, ys + R / n, ys + R / n + 0.01, zs, zs + 0.04)
        m.box("paint_grey", x0 + 0.2, x1 - 0.2, 0.12, 0.14, za + 0.3, z1)
        m.box("paint_grey", x0 + 0.2, x1 - 0.2, R + 0.12, R + 0.14, z2, zb - 0.3)
        # Balustrades and handrails, each side.
        for x in (x0 + 0.1, x1 - 0.1):
            glass_x(m, x, za + 0.6, 0.12, z1, 0.12)
            glass_x(m, x, z1, 0.12, z2, R + 0.12)
            glass_x(m, x, z2, R + 0.12, zb - 0.6, R + 0.12)
            for (pa, ya), (pb, yb) in (((za + 0.6, 0.12), (z1, 0.12)), ((z1, 0.12), (z2, R + 0.12)), ((z2, R + 0.12), (zb - 0.6, R + 0.12))):
                m.beam("rubber", (x, ya + 1.0, pa), (x, yb + 1.0, pb), 0.08)
        m.box("tactile_yellow", x0, x1, 0.0, 0.01, za - 0.6, za - 0.2)
        m.box("tactile_yellow", x0, x1, R + 0.12, R + 0.13, zb, zb + 0.4)

    @part("lift", "Station lift", "A glazed lift shaft on a steel frame, a car with doors at both ends for step-free access between levels, and its machine head over the top landing. Built for a 4.8 m rise; the game stretches the shaft to the rise.", "arrow-up-from-line")
    def lift(m):
        L, W, R = DESIGN["lift"]
        x0, x1, z0, z1 = -W / 2, W / 2, -LIFT_CAR / 2, LIFT_CAR / 2
        top = R + LIFT_TOP
        for x in (x0 + 0.06, x1 - 0.06):
            for z in (z0 + 0.06, z1 - 0.06):
                m.box("steel", x - 0.06, x + 0.06, 0.0, top, z - 0.06, z + 0.06)
        for x in (x0 + 0.04, x1 - 0.08):
            m.box("glass", x, x + 0.04, 0.0, top - 0.3, z0 + 0.12, z1 - 0.12)
        for z in (z0 + 0.04, z1 - 0.08):
            m.box("glass", x0 + 0.12, -0.5, 0.0, top - 0.3, z, z + 0.04)
            m.box("glass", 0.5, x1 - 0.12, 0.0, top - 0.3, z, z + 0.04)
            for y in (0.0, R):
                m.box("aluminium", -0.5, 0.5, y, y + 2.1, z, z + 0.04)          # landing doors
                m.box("steel", -0.6, 0.6, y + 2.1, y + 2.3, z - 0.02, z + 0.06)
        m.box("steel", x0, x1, top - 0.3, top, z0, z1)                             # the machine head
        m.box("paint_grey", x0 + 0.2, x1 - 0.2, R * 0.5, R * 0.5 + 2.3, z0 + 0.2, z1 - 0.2)  # the car, half way up
        m.box("glass", x0 + 0.18, x1 - 0.18, R * 0.5 + 0.9, R * 0.5 + 2.0, z0 + 0.18, z1 - 0.18)
        # The step-free sign over each door: a white wheelchair on blue.
        for z, yaw in ((z1 + 0.01, 0.0), (z0 - 0.01, 180.0)):
            def sign(f):
                f.plate("sign_blue", rect(-0.2, -0.2, 0.2, 0.2), 1)
                f.plate("sign_white", ngon(0.04, 10), 2)
                f.plate("sign_white", rect(-0.02, -0.14, 0.03, 0.08), 2)
                f.plate("sign_white", rect(-0.02, -0.06, 0.1, -0.02), 2)
            panel(m, (0.0, 0.0, z), yaw, 2.55, sign)

    @part("ramp", "Station ramp", "A step-free ramp at 1 in 12 with a level landing part way and at each end, 2 m wide between kerbs, handrails at two heights on both sides. Built for a 1 m rise; the game stretches it to the rise.", "accessibility")
    def ramp(m):
        L, W, R = DESIGN["ramp"]
        x0, x1 = -W / 2, W / 2
        z = -L / 2
        run1 = 10.0
        pts = [(z, 0.0), (z + RAMP_LANDING, 0.0), (z + RAMP_LANDING + run1, R * run1 / 12.0),
               (z + 2 * RAMP_LANDING + run1, R * run1 / 12.0), (L / 2 - RAMP_LANDING, R), (L / 2, R)]
        for (za, ya), (zb, yb) in zip(pts, pts[1:]):
            if yb > 0.0:
                prism_x(m, "concrete", [(za, 0.0), (zb, 0.0), (zb, yb), (za, ya)] if ya > 0.0 else [(za, 0.0), (zb, 0.0), (zb, yb)], x0, x1)
            prism_x(m, "paving", [(za, ya), (zb, yb), (zb, yb + 0.02), (za, ya + 0.02)], x0 + 0.1, x1 - 0.1)
            for x in (x0, x1 - 0.1):
                prism_x(m, "concrete_light", [(za, ya), (zb, yb), (zb, yb + 0.1), (za, ya + 0.1)], x, x + 0.1)
        for x in (x0 + 0.05, x1 - 0.05):
            for (za, ya), (zb, yb) in zip(pts, pts[1:]):
                m.beam("steel", (x, ya + 0.9, za), (x, yb + 0.9, zb), 0.05)
                m.beam("steel", (x, ya + 0.7, za), (x, yb + 0.7, zb), 0.04)
            for za, ya in pts[1:-1]:
                m.box("steel", x - 0.025, x + 0.025, ya, ya + 0.9, za - 0.025, za + 0.025)

    # ---------------------------------------------------------------- across the tracks

    @part("footbridge", "Station footbridge", "A section of a covered footbridge over the tracks, 3 m clear between glass sides on steel posts, under a light roof; its floor is the origin, its deck 0.9 m deep below. The game repeats it along the span.", "os-bridge-girder")
    def footbridge(m):
        S, W, H = DESIGN["footbridge"]
        x0, x1, z0, z1 = -W / 2, W / 2, -S / 2, S / 2
        m.box("concrete", x0 - 0.15, x1 + 0.15, -0.3, 0.0, z0, z1)                    # the deck slab
        for x in (x0 - 0.15, x1 - 0.1):
            m.box("paint_grey", x, x + 0.25, -DECK, -0.3, z0, z1)                     # its edge girders
        m.box("paving", x0, x1, 0.0, 0.02, z0, z1)
        for x in (x0 - 0.1, x1 + 0.1):
            for z in (z0 + 0.06,):
                m.box("steel", x - 0.06, x + 0.06, 0.0, H - 0.1, z - 0.06, z + 0.06)
            m.box("glass", x - 0.02, x + 0.02, 0.05, 1.25, z0 + 0.1, z1)
            m.box("steel", x - 0.04, x + 0.04, 1.2, 1.28, z0, z1)                     # handrail
            m.beam("steel", (x, 1.3, z0 + 0.06), (x, H - 0.15, z1), 0.05)             # bracing over the glass
        prism_x(m, "zinc", [(z0, H - 0.1), (z1, H - 0.1), (z1, H), (z0, H)], x0 - 0.35, x1 + 0.35)
        m.box("glass", x0 + 0.5, x1 - 0.5, H - 0.12, H - 0.1, -0.3, 0.3)                # a light strip

    @part("underpass", "Station underpass", "A section of a pedestrian subway under the tracks, 3 m wide and 2.5 m high inside, tiled walls, a light strip down the ceiling and the slab over it. The game repeats it along its length.", "arrow-down-to-line")
    def underpass(m):
        S, W, H = DESIGN["underpass"]
        x0, x1, z0, z1 = -W / 2, W / 2, -S / 2, S / 2
        m.box("concrete", x0 - 0.3, x1 + 0.3, -0.3, 0.0, z0, z1)
        m.box("paving", x0, x1, 0.0, 0.02, z0, z1)
        for x in (x0 - 0.3, x1):
            m.box("concrete", x, x + 0.3, 0.0, 2.5, z0, z1)
        for x in (x0, x1 - 0.02):
            m.box("tile_white", x, x + 0.02, 0.0, 2.5, z0, z1)
            m.box("blue_paint", x, x + 0.025, 1.0, 1.15, z0, z1)                       # a coloured band to follow
        m.box("concrete", x0 - 0.3, x1 + 0.3, 2.5, H, z0, z1)
        m.box("glass", -0.15, 0.15, 2.45, 2.5, z0 + 0.3, z1 - 0.3)

    @part("foot-crossing", "Foot crossing", "A crossing for people over the tracks at rail level: black rubber panels between white edge lines with tactile strips at each end. Its warning lights stand at each end. The game stretches it across the tracks.", "footprints")
    def foot_crossing(m):
        L, W, H = DESIGN["foot-crossing"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("rubber_panel", x0, x1, 0.0, 0.04, z0 + 0.6, z1 - 0.6)
        for x in (x0, x1 - 0.12):
            m.box("paint_white", x, x + 0.12, 0.0, 0.045, z0 + 0.6, z1 - 0.6)
        for za, zb in ((z0, z0 + 0.6), (z1 - 0.6, z1)):
            m.box("paving", x0, x1, 0.0, 0.04, za, zb)
            m.box("tactile_yellow", x0 + 0.1, x1 - 0.1, 0.04, H, za + 0.1, zb - 0.1)

    @part("crossing-light", "Foot crossing warning lights", "Two red lights side by side on a black board with a sounder over them, on a post, facing +Z: they flash and sound before a train comes.", "footprints")
    def crossing_light(m):
        L, W, H = DESIGN["crossing-light"]
        m.frustum("steel", 0.0, 0.0, 0.05, 0.05, 0.0, H - 0.1, seg=8)
        m.box("sign_black", -W / 2, W / 2, H - 0.8, H - 0.4, 0.03, 0.07)
        for x in (-0.15, 0.15):
            m.frustum("beacon_red", x, 0.08, 0.08, 0.08, H - 0.72, H - 0.48, seg=12)    # a lamp, seen from the front
            m.box("sign_black", x - 0.11, x + 0.11, H - 0.46, H - 0.43, 0.07, 0.15)    # its hood
        m.frustum("paint_grey", 0.0, 0.0, 0.08, 0.12, H - 0.25, H, seg=10)              # the sounder
        m.box("sign_white", -0.12, 0.12, H - 1.1, H - 0.86, 0.03, 0.05)                 # its plate: a walking figure
        m.box("sign_red", -0.1, 0.1, H - 1.08, H - 0.88, 0.05, 0.055)

    @part("support", "Footbridge trestle", "A steel trestle of two columns and a cross head that carries the end of a footbridge or of a concourse over the tracks. Built 6 m tall and 3 m wide; the game stretches it down to the ground and across to the deck.", "os-bridge-girder")
    def support(m):
        L, W, H = DESIGN["support"]
        for x in (-W / 2 + 0.15, W / 2 - 0.15):
            m.box("paint_grey", x - 0.15, x + 0.15, 0.0, H - 0.4, -0.15, 0.15)
            m.box("concrete", x - 0.35, x + 0.35, 0.0, 0.2, -0.35, 0.35)                 # footing
        m.box("paint_grey", -W / 2, W / 2, H - 0.4, H, -L / 2, L / 2)
        m.beam("paint_grey", (-W / 2 + 0.15, H - 1.6, 0.0), (W / 2 - 0.15, H - 0.4, 0.0), 0.12)

    # ---------------------------------------------------------------- halls and entrances

    def hall(m, L, W, H, floor=0.0, roof=0.4):
        """A glazed hall on a steel frame with a flat roof: open doorways at both ends."""
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("paving", x0, x1, floor - 0.05, floor, z0, z1)
        wall = H - roof
        n = int(L / 4.0)
        for i in range(n + 1):
            z = z0 + L * i / n
            for x in (x0 + 0.08, x1 - 0.08):
                m.box("steel", x - 0.08, x + 0.08, floor, wall, z - 0.08, z + 0.08)
        for x in (x0 + 0.06, x1 - 0.1):
            m.box("glass", x, x + 0.04, floor, wall, z0, z1)
        for z in (z0 + 0.06, z1 - 0.1):
            m.box("glass", x0, -1.5, floor, wall, z, z + 0.04)
            m.box("glass", 1.5, x1, floor, wall, z, z + 0.04)
            m.box("glass", -1.5, 1.5, floor + 2.4, wall, z, z + 0.04)
            m.box("steel", -1.55, 1.55, floor + 2.35, floor + 2.45, z - 0.02, z + 0.06)
        m.box("concrete_dark", x0 - 0.2, x1 + 0.2, wall, H, z0 - 0.2, z1 + 0.2)
        m.box("paint_white", x0 - 0.22, x1 + 0.22, wall - 0.02, wall + 0.2, z0 - 0.22, z1 + 0.22)

    @part("concourse", "Concourse", "A station's hall: a glazed hall 20 x 10 m on a steel frame under a flat roof, with wide doorways at both ends, where the ticket gates and machines stand. The game stretches it to the hall drawn.", "layers")
    def concourse(m):
        L, W, H = DESIGN["concourse"]
        hall(m, L - 0.4, W - 0.4, H)

    @part("concourse-over-tracks", "Concourse over the tracks", "A glazed hall on a deck over the tracks, 20 x 12 m, its floor the origin and its 0.9 m deck beneath; stairs and lifts go down to the platforms. The game stretches it between the platforms and stands it on trestles.", "layers")
    def concourse_over_tracks(m):
        L, W, H = DESIGN["concourse-over-tracks"]
        hall(m, L - 0.4, W - 0.4, H)
        m.box("concrete", -W / 2 + 0.2, W / 2 - 0.2, -0.3, -0.05, -L / 2 + 0.2, L / 2 - 0.2)
        for x in (-W / 2 + 0.2, W / 2 - 0.45):
            m.box("paint_grey", x, x + 0.25, -DECK, -0.3, -L / 2 + 0.2, L / 2 - 0.2)

    @part("building", "Station building", "A plain station building, 20 x 12 m and one tall storey: rendered walls with tall windows, doors on both long sides, a flat roof behind a parapet, the clock and a board with a train on each side.", "building-2")
    def building(m):
        L, W, H = DESIGN["building"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("concrete_dark", x0, x1, 0.0, 0.5, z0, z1)                                 # plinth
        m.box("render_cream", x0 + 0.05, x1 - 0.05, 0.5, H - 0.6, z0 + 0.05, z1 - 0.05)
        m.box("trim_white", x0, x1, H - 0.6, H, z0, z1)                                 # parapet
        m.box("concrete_dark", x0 + 0.3, x1 - 0.3, H - 0.6, H - 0.5, z0 + 0.3, z1 - 0.3)  # the roof behind it
        for sx in (-1, 1):
            xf = sx * (W / 2 + 0.01)
            for i in range(-3, 4):
                z = i * 2.6
                if i == 0:
                    m.box("door", xf - 0.04, xf + 0.04, 0.0, 2.8, z - 1.2, z + 1.2)
                    m.box("window", xf - 0.04, xf + 0.04, 3.0, 4.2, z - 1.2, z + 1.2)
                    continue
                m.box("window", xf - 0.04, xf + 0.04, 0.9, 4.2, z - 0.7, z + 0.7)
                m.box("trim_white", xf - 0.06, xf + 0.06, 0.8, 0.9, z - 0.8, z + 0.8)
            m.box("aluminium", sx * (W / 2 + 0.05) - 0.6, sx * (W / 2 + 0.05) + 0.6, 3.0, 3.1, -2.0, 2.0)  # the door canopy
            yaw = 90.0 * sx

            def clock(f):
                f.plate("trim_white", ngon(0.35, 24), 1)
                f.plate("sign_black", rect(-0.015, 0.0, 0.015, 0.25), 2)
                f.plate("sign_black", rect(0.0, -0.02, 0.18, 0.02), 2)

            def board(f):
                f.plate("sign_blue", rect(-1.2, -0.3, 1.2, 0.3), 1)
                train_pictogram(f, "sign_white", 2, 0.0, 0.0, 1.5)
            panel(m, (sx * (W / 2 + 0.02), 0.0, -5.2), yaw, 4.25, clock)
            panel(m, (sx * (W / 2 + 0.02), 0.0, 5.2), yaw, 4.4, board)

    @part("street-entrance", "Street entrance", "A glazed pavilion over the way down to the station, 9 x 4.2 m: glass walls on a steel frame, doors at the street end, a flat roof with its fascia, stairs and an escalator going down inside, and a sign with a train on blue over the doors.", "door-open", depth=2.0)
    def street_entrance(m):
        L, W, H = DESIGN["street-entrance"]
        x0, x1, z0, z1 = -W / 2 + 0.3, W / 2 - 0.3, -L / 2 + 0.3, L / 2 - 0.3
        roof = 0.4
        m.box("paving", x0, x1, 0.0, 0.05, z0, z1)
        m.box("paint_black", x0 + 0.3, x1 - 0.3, 0.04, 0.06, z0 + 0.6, z1 - 2.0)
        n = 10
        for i in range(n):
            z = z1 - 2.0 - i * (z1 - z0 - 2.6) / n
            m.box("stair_stone", x0 + 0.35, -0.15, -i * 0.15 - 0.2, -i * 0.15 + 0.06, z - (z1 - z0 - 2.6) / n, z)
        m.box("aluminium", 0.15, x1 - 0.35, -1.4, 0.95, z0 + 0.6, z1 - 2.0)              # the escalator
        for x in (x0, x1):
            for k in range(4):
                z = z0 + (z1 - z0) * k / 3
                m.box("steel", x - 0.06, x + 0.06, 0.0, H - roof, z - 0.06, z + 0.06)
            m.box("glass", x - 0.02, x + 0.02, 0.05, H - roof, z0, z1)
        m.box("glass", x0, x1, 0.05, H - roof, z0 - 0.02, z0 + 0.02)                       # the back
        m.box("glass", x0, -0.9, 0.05, H - roof, z1 - 0.02, z1 + 0.02)                     # the street end, round its doors
        m.box("glass", 0.9, x1, 0.05, H - roof, z1 - 0.02, z1 + 0.02)
        m.box("glass", -0.9, 0.9, 2.3, H - roof, z1 - 0.02, z1 + 0.02)
        m.box("steel", -0.95, 0.95, 2.25, 2.35, z1 - 0.05, z1 + 0.05)
        m.box("concrete_dark", x0 - 0.3, x1 + 0.3, H - roof, H, z0 - 0.3, z1 + 0.3)
        m.box("paint_black", x0 - 0.3, x1 + 0.3, H - roof - 0.02, H - roof + 0.25, z1 + 0.28, z1 + 0.3)

        def sign(f):
            f.plate("sign_white", rect(-0.27, -0.27, 0.27, 0.27), 1)
            f.plate("sign_blue", rect(-0.24, -0.24, 0.24, 0.24), 2)
            train_pictogram(f, "sign_white", 3, 0.0, 0.0, 1.0)
        panel(m, (0.0, 0.0, z1 + 0.06), 0.0, 2.75, sign)                                     # over the doors

    @part("street-entrance-stairs", "Stairs from the street", "An open stair head down from the street, 9 x 4.2 m: stone steps between walls with glass balustrades and steel handrails, a tactile strip at the top, a totem with a train on blue at the street corner. The steps are flights of their own, as many as the way down is deep.", "footprints")
    def street_entrance_stairs(m):
        L, W, H = DESIGN["street-entrance-stairs"]
        x0, x1, z0, z1 = -W / 2 + 0.3, W / 2 - 0.3, -L / 2, L / 2
        for x in (x0, x1 - 0.25):
            m.box("concrete_light", x, x + 0.25, 0.0, 0.3, z0, z1)
        m.box("concrete_light", x0, x1, 0.0, 0.3, z0, z0 + 0.25)
        for x in (x0 + 0.1, x1 - 0.15):
            m.box("glass", x, x + 0.04, 0.3, 1.1, z0, z1)
            m.box("steel", x - 0.02, x + 0.06, 1.1, 1.15, z0, z1)
        m.box("tactile_yellow", x0 + 0.25, x1 - 0.25, 0.0, 0.01, z1 - 0.01, z1 + 0.0)

        def totem(f):
            f.plate("sign_white", rect(-0.3, -0.3, 0.3, 0.3), 1)
            f.plate("sign_blue", rect(-0.27, -0.27, 0.27, 0.27), 2)
            train_pictogram(f, "sign_white", 3, 0.0, 0.0, 1.0)
        tx, tz = x1 + 0.15, z1 - 0.3
        m.box("steel", tx - 0.05, tx + 0.05, 0.0, H, tz - 0.05, tz + 0.05)
        panel(m, (tx, 0.0, tz + 0.06), 0.0, H - 0.35, totem)
        panel(m, (tx, 0.0, tz - 0.06), 180.0, H - 0.35, totem)

    @part("street-stair-well", "Flight of the stairs from the street", "A flight of stone steps 6 m down between concrete walls, with handrails and a landing at its foot, under the stairs from the street. The game stretches it to the way down and puts deeper ones flight under flight, each turned half round.", "footprints")
    def street_stair_well(m):
        L, W, D = DESIGN["street-stair-well"]                                              # as wide as the well in the street's stair head
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        for x in (x0, x1 - 0.25):
            m.box("concrete_light", x, x + 0.25, 0.0, D, z0, z1)
        m.box("concrete_light", x0, x1, 0.0, D, z0, z0 + 0.25)
        steps, landing = 30, 1.2
        run, rise = (L - landing) / steps, D / steps
        for i in range(steps):                                                             # from the top, at the street (+Z)
            za, top = z1 - i * run, D - i * rise
            m.box("stair_stone", x0 + 0.25, x1 - 0.25, max(0.0, top - rise - 0.2), top, za - run, za)
        m.box("paving", x0 + 0.25, x1 - 0.25, 0.0, 0.05, z0 + 0.25, z0 + landing)
        for x in (x0 + 0.33, x1 - 0.33):
            m.beam("steel", (x, D + 0.0, z1 - 1.3), (x, 0.95, z0 + landing), 0.05)

    # ---------------------------------------------------------------- on the platform

    @part("canopy", "Platform canopy", "A section of a canopy over a platform: beams reaching from the back to the edge (+X), a roof falling gently to the back with its gutter and downpipe, and a light strip, 3.5 m clear. The game repeats it along the canopy and stretches it across the platform.", "cloud-rain")
    def canopy(m):
        S, W, H = DESIGN["canopy"]
        x0, x1, z0, z1 = -W / 2, W / 2, -S / 2, S / 2
        m.beam("steel", (x0 + 0.1, CANOPY_HEIGHT, 0.0), (x1 - 0.1, CANOPY_HEIGHT + 0.2, 0.0), 0.16)
        m.box("steel", x0 + 0.05, x0 + 0.25, CANOPY_HEIGHT, CANOPY_HEIGHT + 0.3, z0, z1)   # the back purlin and gutter
        m.box("steel", x0 + 0.05, x0 + 0.13, 0.0, CANOPY_HEIGHT, -0.04, 0.04)              # the gutter's downpipe, at the very back
        m.box("steel", x1 - 0.25, x1 - 0.05, CANOPY_HEIGHT + 0.15, CANOPY_HEIGHT + 0.35, z0, z1)
        m.solid("aluminium", [(x0, CANOPY_HEIGHT + 0.25, z0), (x0, CANOPY_HEIGHT + 0.25, z1), (x1, CANOPY_HEIGHT + 0.37, z1), (x1, CANOPY_HEIGHT + 0.37, z0),
                              (x0, CANOPY_HEIGHT + 0.33, z0), (x0, CANOPY_HEIGHT + 0.33, z1), (x1, CANOPY_HEIGHT + 0.45, z1), (x1, CANOPY_HEIGHT + 0.45, z0)],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("glass", x1 - 2.0, x1 - 1.8, CANOPY_HEIGHT + 0.1, CANOPY_HEIGHT + 0.14, z0 + 0.5, z1 - 0.5)   # light strip

    @part("canopy-column", "Canopy column", "The steel column of a canopy section on its concrete foot, with a strut towards the edge (+X) under the roof's beam. The game stands it 1 m in from the platform's back, under each section.", "cloud-rain")
    def canopy_column(m):
        L, W, H = DESIGN["canopy-column"]
        back = -W / 2                                                                      # its foot's back; the column's middle is 0.25 m in
        cx = back + 0.25
        m.box("steel", cx - 0.12, cx + 0.12, 0.0, H, -0.12, 0.12)
        m.box("concrete", back, back + 0.5, 0.0, 0.03, -L / 2, L / 2)
        m.beam("steel", (cx, CANOPY_HEIGHT - 0.7, 0.0), (W / 2 - 0.03, H - 0.06, 0.0), 0.1)

    @part("bench", "Platform bench", "A slatted timber bench on steel legs, 2 m long, facing the track (+X).", "armchair")
    def bench_part(m):
        L, W, H = DESIGN["bench"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        for i in range(3):
            xs = x0 + 0.12 + i * 0.14
            m.box("timber", xs, xs + 0.11, 0.42, 0.47, z0 + 0.05, z1 - 0.05)
        m.box("timber", x0 + 0.02, x0 + 0.07, 0.52, 0.66, z0 + 0.05, z1 - 0.05)
        m.box("timber", x0 + 0.02, x0 + 0.07, 0.7, H, z0 + 0.05, z1 - 0.05)
        for z in (z0 + 0.2, z1 - 0.2):
            m.box("steel", x0 + 0.1, x1 - 0.05, 0.0, 0.42, z - 0.03, z + 0.03)
            m.box("steel", x0, x0 + 0.08, 0.0, H, z - 0.03, z + 0.03)

    @part("end-barrier", "Platform end barrier", "A steel mesh barrier 1.2 m high across the end of a platform, with a locked gate for staff in the middle. The game stretches it across the platform.", "fence")
    def end_barrier(m):
        L, W, H = DESIGN["end-barrier"]
        x0, x1 = -W / 2, W / 2
        n = 4
        for i in range(n + 1):
            x = x0 + 0.05 + (W - 0.1) * i / n
            m.box("steel", x - 0.05, x + 0.05, 0.0, H, -0.05, 0.05)
        m.box("steel", x0, x1, H - 0.06, H, -0.04, 0.04)
        m.box("steel", x0, x1, 0.1, 0.15, -0.03, 0.03)
        m.box("fence", x0 + 0.1, x1 - 0.1, 0.15, H - 0.06, -0.01, 0.01)
        m.box("yellow_paint", -0.6, 0.6, 0.15, H - 0.06, -0.02, 0.02)                     # the staff gate
        for x in (-0.6, 0.6):
            m.box("sign_black", x - 0.03, x + 0.03, 0.15, H - 0.06, -0.025, 0.025)
        m.box("sign_red", -0.25, 0.25, 0.85, 1.05, -L / 2, -0.02)                          # its no-entry plate, both faces
        m.box("sign_red", -0.25, 0.25, 0.85, 1.05, 0.02, L / 2)

    @part("end-ramp", "Platform end ramp", "A ramp down from a platform's end to the ground at 1 in 8 for staff and for a crossing at track level, with handrails at both sides. Its top, at the origin's height, is at -Z, where the platform ends; it falls towards +Z. The game stretches it to the platform's width and height.", "accessibility")
    def end_ramp(m):
        L, W, H = DESIGN["end-ramp"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        prism_x(m, "concrete", [(z0, 0.0), (z1, -H), (z0, -H)], x0, x1)
        prism_x(m, "paving", [(z0, 0.0), (z1, -H), (z1, -H + 0.02), (z0, 0.02)], x0 + 0.1, x1 - 0.1)
        m.box("tactile_yellow", x0 + 0.1, x1 - 0.1, 0.0, 0.025, z0 + 0.05, z0 + 0.45)
        for x in (x0 + 0.05, x1 - 0.05):
            m.beam("steel", (x, 0.9, z0), (x, -H + 0.9, z1), 0.05)
            for z, y in ((z0 + 0.05, 0.0), (z1 - 0.05, -H)):
                m.box("steel", x - 0.025, x + 0.025, y, y + 0.9, z - 0.025, z + 0.025)

    @part("mini-high", "Mini-high platform", "A short raised section at the platform's edge (+X) at a train's floor for step-free boarding at one door: a level deck with tactile and white edges, a ramp at 1 in 12 along the back up to it, and railings.", "arrow-big-up")
    def mini_high(m):
        L, W, H = DESIGN["mini-high"]
        rise = 0.5
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        deck = z0 + 3.5
        m.box("concrete", x0, x1, 0.0, rise, z0, deck)
        m.box("paving", x0 + 0.05, x1 - 0.3, rise, rise + 0.02, z0 + 0.05, deck)
        m.box("paint_white", x1 - 0.3, x1, rise, rise + 0.02, z0, deck)
        m.box("tactile_yellow", x1 - 0.9, x1 - 0.5, rise, rise + 0.025, z0 + 0.1, deck)
        prism_x(m, "concrete", [(deck, 0.0), (z1, 0.0), (deck, rise)], x0, x0 + 1.3)
        prism_x(m, "paving", [(deck, rise), (z1, 0.0), (z1, 0.02), (deck, rise + 0.02)], x0 + 0.05, x0 + 1.25)
        rail_x(m, x0 + 0.03, z0 + 0.05, rise, deck, rise)
        rail_x(m, x0 + 0.03, deck, rise, z1 - 0.05, 0.0)
        rail_x(m, x0 + 1.27, deck + 0.6, rise - 0.05, z1 - 0.05, 0.0)
        m.box("steel", x0, x1 - 0.5, rise, rise + 1.05, z0 + 0.03, z0 + 0.07)          # the closed end
        m.box("steel", x0, x1 - 0.5, rise + 1.0, rise + 1.05, z0, z0 + 0.1)

    @part("airlock", "Airlock", "A vacuum tube's airlock between the pod and the platform: a sealed white chamber 6 x 3 m with a docking ring and its door on the tube side (+X), a pressure door on the platform side and lights showing when it is safe.", "circle-dot")
    def airlock(m):
        L, W, H = DESIGN["airlock"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("pressure_white", x0, x1 - 0.4, 0.0, H - 0.3, z0, z1)
        m.box("paint_grey", x0, x1 - 0.4, H - 0.3, H, z0, z1)
        # The docking ring round the tube-side door.
        ring = Mesh()
        n = 16
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            r0, r1 = 1.05, 1.3
            p = []
            for r in (r0, r1):
                for a in (a0, a1):
                    p.append((r * math.cos(a), 1.4 + r * math.sin(a)))
            pts = [(x1 - 0.4, y, z) for z, y in (p[0], p[1], p[3], p[2])] + [(x1, y, z) for z, y in (p[0], p[1], p[3], p[2])]
            ring.solid("steel", pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        place(ring, m)
        m.box("aluminium", x1 - 0.42, x1 - 0.38, 0.6, 2.2, -0.6, 0.6)                    # the tube-side door
        m.box("aluminium", x0 - 0.04, x0, 0.0, 2.3, -0.7, 0.7)                            # the platform-side door
        m.box("steel", x0 - 0.06, x0, 2.3, 2.45, -0.8, 0.8)
        for z in (-2.0, 2.0):
            m.box("window", x0 - 0.02, x0, 1.0, 2.0, z - 0.5, z + 0.5)
        for z, mat in ((-0.95, "sign_green"), (0.95, "sign_red")):
            m.box(mat, x0 - 0.05, x0, 2.0, 2.2, z - 0.08, z + 0.08)

    def screen_doors(m, H, full):
        S, W, _ = DESIGN["screen-doors-full" if full else "screen-doors-half"]
        x0, x1, z0, z1 = -W / 2, W / 2, -S / 2, S / 2
        door = 1.0                                       # each leaf; the opening is 2 m
        glass_top = H - (0.45 if full else 0.05)
        m.box("steel", x0, x1, 0.0, 0.08, z0, z1)                                        # the sill
        for z in (z0 + 0.05, -door - 0.05, door + 0.05):
            m.box("steel", x0, x1 - 0.12, 0.0, glass_top, z - 0.05, z + 0.05)             # posts, clear of the sliding leaves
        m.box("glass", -0.03, 0.03, 0.08, glass_top, z0 + 0.1, -door - 0.1)               # fixed panels
        m.box("glass", -0.03, 0.03, 0.08, glass_top, door + 0.1, z1)
        # The leaves, on the track side: child nodes the game slides apart by their own length with the train's doors (#1679).
        for za, zb, node in ((-door, -0.01, "door-z"), (0.01, door, "door+z")):
            leaf = m.child(node, (x1 - 0.07, 0.0, (za + zb) / 2))
            h = (zb - za) / 2
            leaf.box("glass", -0.03, 0.03, 0.08, glass_top, -h, h)
            leaf.box("aluminium", -0.04, 0.04, 0.08, glass_top, -h, -h + 0.04)
            leaf.box("aluminium", -0.04, 0.04, 0.08, glass_top, h - 0.04, h)
        if full:
            m.box("paint_grey", x0, x1, glass_top, H, z0, z1)                            # the header with the drives
            m.box("screen", x0 - 0.0, x0 + 0.01, glass_top + 0.1, glass_top + 0.32, -0.5, 0.5)
        else:
            m.box("steel", x0, x1, glass_top, H, z0, z1)                                 # the top rail
        m.box("yellow_paint", x0 - 0.0, x0 + 0.01, glass_top - 0.3 if full else 1.2, (glass_top - 0.25) if full else 1.25, -door, door)

    @part("screen-doors-half", "Half-height screen doors", "A 5 m section of half-height platform screen doors along the edge: a pair of sliding glass leaves opening 2 m between fixed glass panels on steel posts, 1.55 m high. The game repeats it along the doors.", "shield")
    def screen_doors_half(m):
        screen_doors(m, DESIGN["screen-doors-half"][2], False)

    @part("screen-doors-full", "Full-height screen doors", "A 5 m section of full-height platform screen doors along the edge: sliding glass leaves opening 2 m between fixed glass panels, under a header with the door drives and a screen, 3 m high. The game repeats it along the doors.", "shield")
    def screen_doors_full(m):
        screen_doors(m, DESIGN["screen-doors-full"][2], True)

    # ---------------------------------------------------------------- fares and staff

    @part("ticket-gate", "Ticket gate", "One ticket gate: a steel cabinet with a reader and a screen at each end and glass paddles across the 0.6 m passage beside it; gates stand in a row across a hall.", "ticket")
    def ticket_gate(m):
        L, W, H = DESIGN["ticket-gate"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        cab = x0 + 0.28
        m.box("steel", x0, cab, 0.0, 1.0, z0 + 0.1, z1 - 0.1)
        m.box("paint_black", x0 + 0.02, cab - 0.02, 1.0, 1.03, z0 + 0.1, z1 - 0.1)
        for z, s in ((z0 + 0.35, -1), (z1 - 0.35, 1)):
            m.box("screen_text", x0 + 0.05, cab - 0.05, 1.03, 1.06, z - 0.12, z + 0.12)  # the reader
            m.box("screen", x0 + 0.08, cab - 0.08, 1.03, H, z + s * 0.12 - 0.02, z + s * 0.12 + 0.02)
        for z in (-0.25, 0.25):
            m.box("glass", cab, x1 - 0.05, 0.3, 1.1, z - 0.015, z + 0.015)               # closed paddles

    @part("validator", "Validator", "A card and ticket validator on a post, its reader facing +Z with a light that turns green.", "nfc")
    def validator(m):
        L, W, H = DESIGN["validator"]
        m.box("concrete", -W / 2, W / 2, 0.0, 0.03, -L / 2, L / 2)
        m.box("steel", -0.05, 0.05, 0.03, 1.0, -0.05, 0.05)
        m.box("paint_grey", -0.12, 0.12, 1.0, H, -0.1, 0.08)
        m.box("screen_text", -0.09, 0.09, 1.08, 1.22, 0.08, 0.1)
        m.box("sign_green", -0.04, 0.04, 1.26, 1.3, 0.08, 0.1)

    @part("ticket-machine", "Ticket machine", "A ticket machine with a touch screen, card reader and ticket tray, facing +Z.", "receipt")
    def ticket_machine(m):
        L, W, H = DESIGN["ticket-machine"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("paint_navy", x0, x1, 0.0, H, z0, z1 - 0.05)
        m.box("paint_grey", x0 - 0.0, x1, H - 0.15, H, z0, z1)
        m.box("screen", x0 + 0.12, x1 - 0.12, 1.15, 1.6, z1 - 0.05, z1 - 0.04)
        m.box("steel", x0 + 0.2, x0 + 0.4, 0.95, 1.05, z1 - 0.05, z1)
        m.box("paint_black", -0.2, 0.2, 0.55, 0.7, z1 - 0.05, z1 - 0.02)

    @part("staff-point", "Staff point", "A staffed help point: a small booth with a counter window, a light roof and a blue help sign, 2 x 2 m.", "user")
    def staff_point(m):
        L, W, H = DESIGN["staff-point"]
        x0, x1, z0, z1 = -W / 2 + 0.1, W / 2 - 0.1, -L / 2 + 0.1, L / 2 - 0.1
        m.box("paint_grey", x0, x1, 0.0, 1.0, z0, z1)
        for x in (x0, x1 - 0.06):
            for z in (z0, z1 - 0.06):
                m.box("steel", x, x + 0.06, 1.0, H - 0.2, z, z + 0.06)
        m.box("glass", x0 + 0.03, x1 - 0.03, 1.0, H - 0.2, z1 - 0.04, z1 - 0.02)
        m.box("glass", x0 + 0.03, x0 + 0.05, 1.0, H - 0.2, z0, z1)
        m.box("glass", x1 - 0.05, x1 - 0.03, 1.0, H - 0.2, z0, z1)
        m.box("paint_grey", x0, x1, 1.0, H - 0.2, z0, z0 + 0.05)
        m.box("timber", x0, x1, 1.0, 1.05, z1 - 0.05, z1 + 0.1)                           # the counter
        m.box("aluminium", -W / 2, W / 2, H - 0.2, H, -L / 2, L / 2)

        def sign(f):
            f.plate("sign_blue", rect(-0.25, -0.18, 0.25, 0.18), 1)
            f.plate("sign_white", ngon(0.05, 10), 2)
            f.plate("sign_white", rect(-0.03, -0.14, 0.03, 0.05), 2)
        panel(m, (0.0, 0.0, L / 2 + 0.01), 0.0, H - 0.4, sign)

    @part("control-room", "Station control room", "The station's control room, 2 x 2 m: a closed office with dark windows, a door, the screens of the station's cameras and fire alarms inside, and a roof unit.", "monitor")
    def control_room(m):
        L, W, H = DESIGN["control-room"]
        x0, x1, z0, z1 = -W / 2 + 0.05, W / 2 - 0.05, -L / 2 + 0.05, L / 2 - 0.05
        m.box("render_grey", x0, x1, 0.0, H - 0.3, z0, z1)
        m.box("concrete_dark", -W / 2, W / 2, H - 0.3, H - 0.15, -L / 2, L / 2)
        m.box("paint_grey", -0.4, 0.4, H - 0.15, H, -0.4, 0.4)                             # the air unit
        m.box("door", -0.45, 0.45, 0.0, 2.1, z1, z1 + 0.04)
        for x in (x0, x1):
            m.box("window", x - 0.02, x + 0.02, 1.1, 2.1, -0.7, 0.7)
            m.box("screen", x - 0.03, x + 0.03, 1.4, 1.8, -0.4, 0.4)

    @part("vacuum-plant", "Vacuum plant", "The plant that keeps a vacuum tube's air out: two pump drums on a frame, their manifold and pipes into the floor, and a control cabinet with its lights.", "wind")
    def vacuum_plant(m):
        L, W, H = DESIGN["vacuum-plant"]
        x0, x1, z0, z1 = -W / 2, W / 2, -L / 2, L / 2
        m.box("concrete_dark", x0, x1, 0.0, 0.15, z0, z1)
        for z in (z0 + 0.5, z1 - 0.5):
            m.frustum("pressure_white", -0.25, z, 0.4, 0.4, 0.15, 1.9, seg=14)            # the pump drums
            m.frustum("paint_grey", -0.25, z, 0.3, 0.2, 1.9, 2.1, seg=14)
        m.box("steel", -0.3, -0.2, 2.1, 2.5, z0 + 0.45, z1 - 0.45)                         # the manifold over them
        m.box("steel", -0.3, -0.2, 0.15, 2.5, -0.05, 0.05)                                 # and down into the floor
        m.box("paint_grey", x1 - 0.5, x1 - 0.05, 0.15, H, z0 + 0.2, z1 - 0.2)              # the control cabinet
        for k, mat in enumerate(("sign_green", "sign_yellow", "sign_red")):
            m.box(mat, x1 - 0.05, x1, 1.8 + k * 0.12, 1.88 + k * 0.12, -0.05, 0.05)
        m.box("screen", x1 - 0.05, x1 - 0.0, 1.2, 1.6, -0.35, 0.05)


# ---------------------------------------------------------------- writing

PACK_ID = "core.stations"
SCRIPT = "Tools/assets/transit_station_parts.py"


def collect():
    """The parts' asset entries, made with europe_transit's helpers and an asset decorator of their own."""
    import europe_transit
    found = []

    def asset(id, name, description, type, storeys=1, jobs=0, basement_levels=0, depth_m=0.8, icon=None, transport=None, footing=None):
        def wrap(fn):
            found.append(dict(id=id, name=name, description=description, type=type, zones=[], storeys=storeys,
                              households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
                              footing=footing, centred=False, icon=icon, transport=transport, build=fn))
            return fn
        return wrap

    g = dict(vars(europe_transit))
    g["asset"] = asset
    register(g)
    return found, europe_transit


def write(out, listing):
    """Writes every part into out/assets (out is the package folder), removing parts no longer made."""
    from europe_city import asset_toml
    from europe_starter import REPO, write_metas
    parts, et = collect()
    assets_dir = os.path.join(out, "assets")
    os.makedirs(assets_dir, exist_ok=True)
    wanted = {a["id"] for a in parts}
    if len(wanted) != len(parts):
        sys.exit(f"{PACK_ID}: duplicate asset ids")
    for entry in sorted(os.listdir(assets_dir)):
        base = entry[:-5] if entry.endswith(".meta") else entry
        if base not in wanted:
            path = os.path.join(assets_dir, entry)
            shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
    for a in parts:
        m = et.Mesh()
        a["build"](m)
        lo, hi = m.bounds()
        folder = os.path.join(assets_dir, a["id"])
        os.makedirs(folder, exist_ok=True)
        et.write_glb(m, os.path.join(folder, "model.glb"), a["id"])
        with open(os.path.join(folder, "asset.toml"), "w", encoding="utf-8", newline="\n") as f:
            f.write(asset_toml(a, lo, hi, SCRIPT))
        if listing:
            print(f"{a['id']:38} {hi[0]-lo[0]:6.2f} x {hi[2]-lo[2]:5.2f} x {hi[1]-max(0, lo[1]):5.2f} m  below {min(0, lo[1]):5.2f}  {m.triangles():5d} tris")
    write_metas(assets_dir)
    print(f"{len(parts)} assets written to {os.path.relpath(assets_dir, REPO)}")


def main():
    from europe_starter import REPO
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each model's size and triangles")
    args = ap.parse_args()
    write(os.path.join(args.root, PACK_ID), args.list)


if __name__ == "__main__":
    main()
