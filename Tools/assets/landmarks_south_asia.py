#!/usr/bin/env python3
"""Generates the base game's landmarks of South Asia outside India.

    python3 Tools/assets/landmarks_south_asia.py [--list]

core.landmarks-south-asia: unique landmarks that stand for real structures in South Asia (India has a pack of its own,
core.landmarks-in), each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a map
made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and
docs/LANDMARKS_WORLD.md for the backlog (entries 203 and 204). One pack for the region, one generator, built as landmarks_north_europe.py
is; the models are original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (Wikidata through its query service and OpenStreetMap through its API, read on 8 December 2026;
everything "stylised" or "estimated" is in no source). Geometry (lengths, positions) is OpenStreetMap's and heights Wikidata's.

- Padma Bridge, Munshiganj to Shariatpur (2022; Wikidata Q7123825: 6 150 m long, 18.18 m wide, no height). OSM: the railway is one way,
  821981466 (railway=rail, gauge=1676, electrified=no, maxspeed 120, layer 1, tagged with the bridge's Wikidata id), continued by
  the Padma Bridge Rail Link's viaducts (ways 1070253411, 1070253414 to 1070253416, alike); the road above it is two one-way
  carriageways of the Mawa-Bhanga Expressway (highway=motorway, lanes=2 each, layer 2), the northbound ways 550513468,
  1067519232 and 995047310 and the southbound ways 995047311, 1067519237 and 995047314. Along the whole bridge the railway runs
  between the two carriageways, 4.5 to 8.9 m from each, the carriageways 12 to 15 m apart: the road on the upper deck, two lanes
  each way, and the railway on the lower deck, one track, 1676 mm, not electrified, at every point checked from end to end. The
  main bridge is 41 spans of 150 m, 6 150 m in all, between the transition piers P42 (south) and P1 (north), where the road's and the
  railway's viaducts begin (Wikidata, the project's own figures and e-mosty 4/2022): OSM's two main ways, 1067519232 and 1067519237,
  are 74 m short of P1 and 120 m short of P42, so the line follows the ways either side (995047310 and 995047311, 550513468 and
  995047314) up to the two piers, whose places were checked on aerial pictures: 6 150 m from one to the other. The viaducts, where the
  railway leaves the road, are the approaches: they are not built, and are left to be snapped to the deck ends in the game (#925).
  The alignment is the middle line between the ways, a line that bends about 100 m off its chord; it is built in three pieces of
  14, 13 and 14 spans from the southern end, the piers at the joins with the middle one, each drawn along the line in its own
  frame (see "Pieces along a line" below), sea datum ([structure] datum = "sea", the river's water taken as sea level, an estimate).
  The railway's speed is OSM's maxspeed (120 km/h); the road has none in OSM and keeps the motorway preset's. Estimated: the
  road's level (26 m above the water, flat), the steel truss (12 m deep, its planes 12.4 m apart,
  panels of 15 m), the rails' level (11 m under the road), the piers (two columns on a pile cap) and the road deck's edges at the
  18.18 m of Wikidata. Symmetric about its axis except for the bend: drawn in real axes and mirrored for the game.
- Boudhanath, Kathmandu (Wikidata Q889902: 36 m high, no date; read on 23 December 2026, as OSM's here). OSM: the ring wall
  (way 56688296, 2 m high, 102 by 98 m), the three stepped terraces (ways 56688295, 235084185 and 421288398: 81, 62 and 50 m
  across, to 4, 8 and 10.5 m), the dome's foot (way 421288394, 37.9 m across, to 12 m), the dome (way 421288397, 33.4 m across, to
  23.7 m), the cube (way 421288399, 7 m square, 20 to 27 m), the spire (way 244677433, 8 m square, to 45 m), the parasol and the
  finial (ways 421288395 and 421288396, to 51 m). OSM's levels stop at 51 m and Wikidata gives 36 m: the model keeps OSM's plan and
  scales the terraces' and the dome's levels by 36/51. The plinth's sides bear 9 degrees: the heading, +Z north through the
  entrance; the plan is drawn about the middle of the terraces (way 235084185), and OSM's dome, drawn 3 m to the west of it, is set
  on it. Not symmetric (the ring wall): drawn in real axes and mirrored. Estimated: the cube's and the spire's levels (21.2 and
  31 m), the stairs, the gate, the small stupas on the corners, the niches and the number of prayer wheels. Stylised: the terraces
  made four-fold symmetric, the eyes as flat marks, the thirteen steps as square slabs, the saffron petals on the dome as one
  ring, the prayer flags as 40 strings of thin coloured strips. The square and its houses are not drawn. Its capacity and jobs
  are estimates.

Pieces along a line. A long bridge is cut into pieces of at most 5 km (the game's largest landmark) that join end to end. A piece is
the stretch [s0, s1] of the line: its [location] is the middle of the chord between its two ends (moved by the recentring shift),
its heading the chord's bearing, +Z running along the chord from s0 to s1. Its deck, truss and piers are drawn along the line itself
(each cross-section square to the line where it is), so a piece that bends stays true to it; the decks' lines and [clearance] follow it.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import GAME_SCALE, Kit, coord, game_origin, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "Tools/assets/landmarks_south_asia.py"

PACK_ID = "core.landmarks-south-asia"
PACK = dict(
    name="Landmarks of South Asia",
    description="Unique landmarks of South Asia beyond India at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Colours of this pack (OSM gives the stupa's roofs #ECCCA0, its dome's #FCF8A9 and its top "gold"; the others are stylised).
lowpoly.MATERIALS.update({
    "sa_cream": (0.93, 0.80, 0.63, 0.0, 0.9),       # the terraces' edges, OSM #ECCCA0
    "sa_paving": (0.62, 0.52, 0.44, 0.0, 0.95),
    "sa_saffron": (0.93, 0.74, 0.28, 0.0, 0.9),     # the saffron water on the dome
    "sa_gold": (0.90, 0.68, 0.20, 0.4, 0.4),
    "sa_gold_dark": (0.62, 0.42, 0.12, 0.4, 0.5),
    "sa_red": (0.66, 0.13, 0.10, 0.0, 0.7),
    "sa_eye_white": (0.96, 0.95, 0.90, 0.0, 0.7),
    "sa_shadow": (0.10, 0.09, 0.10, 0.0, 0.9),
    "sa_flag_blue": (0.14, 0.33, 0.68, 0.0, 0.8),
    "sa_flag_white": (0.94, 0.94, 0.92, 0.0, 0.8),
    "sa_flag_red": (0.80, 0.16, 0.14, 0.0, 0.8),
    "sa_flag_green": (0.18, 0.52, 0.27, 0.0, 0.8),
    "sa_flag_yellow": (0.95, 0.78, 0.20, 0.0, 0.8),
})

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
finish, origin_at, to_game_axes = KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


# ---- places on the globe ------------------------------------------------------------------------------------------

def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    e, n = offset(a, b)
    return math.hypot(e, n)


# ---- real axes and the game's -------------------------------------------------------------------------------------

def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (its X) and hd (its Z), turned deg degrees clockwise seen from above (+Z towards +X) about Y."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    pts = []
    for u, v in ((-hw, -hd), (hw, -hd), (hw, hd), (-hw, hd)):
        pts.append((cx + u * c + v * s, cz - u * s + v * c))
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# ---- pieces along a line ------------------------------------------------------------------------------------------

class Alignment:
    """A line of latitude and longitude points with the distance s along it."""

    def __init__(self, pts):
        self.pts = list(pts)
        self.cum = [0.0]
        for a, b in zip(self.pts, self.pts[1:]):
            self.cum.append(self.cum[-1] + distance(a, b))

    @property
    def length(self):
        return self.cum[-1]

    def at(self, s):
        s = min(max(s, 0.0), self.length)
        for i in range(len(self.pts) - 1):
            if s <= self.cum[i + 1]:
                f = (s - self.cum[i]) / (self.cum[i + 1] - self.cum[i])
                a, b = self.pts[i], self.pts[i + 1]
                return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
        return self.pts[-1]


class Curve:
    """The stretch [s0, s1] of an Alignment in its chord's frame (real axes: +Z along the chord from s0 to s1, +X to its
    right), z from the chord's middle, in the game's metres; t is the distance along the line from s0."""

    def __init__(self, align, s0, s1):
        p0, p1 = align.at(s0), align.at(s1)
        self.heading = round(bearing(p0, p1), 2)   # as the asset keeps it: the line is laid out from the axis it stands on
        h = math.radians(self.heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        self.chord = distance(p0, p1)
        self.mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2)
        self.s0, self.span = s0, s1 - s0
        pts = [(s0, p0)] + [(c, p) for p, c in zip(align.pts, align.cum) if s0 < c < s1] + [(s1, p1)]
        self.ts, self.xz = [], []
        for c, p in pts:
            e, n = (v * GAME_SCALE for v in offset(self.mid, p))
            self.ts.append(c - s0)
            self.xz.append((e * rt[0] + n * rt[1], e * fw[0] + n * fw[1]))

    def point(self, t):
        t = min(max(t, 0.0), self.span)
        for i in range(len(self.ts) - 1):
            if t <= self.ts[i + 1]:
                f = (t - self.ts[i]) / (self.ts[i + 1] - self.ts[i])
                (xa, za), (xb, zb) = self.xz[i], self.xz[i + 1]
                return (xa + (xb - xa) * f, za + (zb - za) * f)
        return self.xz[-1]

    def tangent(self, t):
        (xa, za), (xb, zb) = self.point(t - 5.0), self.point(t + 5.0)
        d = math.hypot(xb - xa, zb - za)
        return ((xb - xa) / d, (zb - za) / d)

    def at(self, t, u, y):
        """The point u metres to the right of the line at t, y up."""
        (x, z), (dx, dz) = self.point(t), self.tangent(t)
        return (x + u * dz, y, z - u * dx)

    def deg(self, t):
        dx, dz = self.tangent(t)
        return math.degrees(math.atan2(dx, dz))


def ribbon(m, mat, c, ta, tb, u0, u1, y0, y1):
    """A slab along the line from ta to tb, u0 to u1 across it, y0 to y1 high."""
    p = [c.at(ta, u0, y0), c.at(ta, u1, y0), c.at(tb, u1, y0), c.at(tb, u0, y0),
         c.at(ta, u0, y1), c.at(ta, u1, y1), c.at(tb, u1, y1), c.at(tb, u0, y1)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def register_piece(pid, name, description, real_name, osm, curve, build_real, tables, structure):
    """One piece of a bridge: drawn along its curve by build_real(m, curve), mirrored and recentred."""
    def full(m):
        build_real(m, curve)
        finish(m, pid)

    lat, lon = game_origin(curve.mid, origin_at(full, pid, curve.mid[0], curve.mid[1], curve.heading))
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-x - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at, curve)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(curve.heading, 2), osm=osm),
        structure=structure))


# =============================================================================
# Padma Bridge, Bangladesh
# =============================================================================

PADMA_ID = "padma-bridge"
# The middle line between the two carriageways (OSM ways 1067519232 and 1067519237, and the ways either side of them, see above),
# from the southern transition pier, P42, to the northern, P1.
PADMA_LINE = Alignment([
    (23.4157340, 90.2591363), (23.4164000, 90.2593893), (23.4170000, 90.2595950), (23.4180000, 90.2598755), (23.4188926, 90.2600905), (23.4211062, 90.2605031), (23.4233440, 90.2607168),
    (23.4255887, 90.2607830), (23.4278309, 90.2608314), (23.4300727, 90.2608775), (23.4323147, 90.2609351),
    (23.4345578, 90.2609828), (23.4368001, 90.2610292), (23.4390424, 90.2610756), (23.4412843, 90.2611242),
    (23.4435267, 90.2611741), (23.4457673, 90.2612328), (23.4480077, 90.2613349), (23.4502453, 90.2614751),
    (23.4524815, 90.2616476), (23.4547141, 90.2618630), (23.4569451, 90.2621123), (23.4591709, 90.2623969),
    (23.4613914, 90.2627287), (23.4636071, 90.2631034), (23.4658167, 90.2635158), (23.4680229, 90.2639513),
    (23.4702210, 90.2644316), (23.4708709, 90.2645879)])
PD_SPANS = 41                                  # of 150 m, on 42 piers (Padma Multipurpose Bridge project; e-mosty 4/2022)
PD_SPAN = PADMA_LINE.length / PD_SPANS         # 150.6 in PER_DEGREE's metres, which are that much shorter here than the ground's
PD_ROAD = 26.0                                 # the road above the water (estimate)
PD_TOP = PD_ROAD - 1.0                         # the truss's top chord, under the road slab
PD_BOT = PD_ROAD - 13.0                        # its bottom chord: 12 m deep (estimate)
PD_RAIL = PD_ROAD - 11.0                       # the top of the rails (estimate)
PD_HALF = 9.09                                 # Wikidata: 18.18 m wide
PD_TRUSS = 6.2                                 # the truss planes either side of the axis (estimate)
PD_PANELS = 10                                 # panels of a span
PD_PIECES = [(0, 14, "padma-bridge-south", "southern stretch"), (14, 27, PADMA_ID, "middle stretch"),
             (27, PD_SPANS, "padma-bridge-north", "northern stretch")]


def padma_piers(n_spans, c):
    """The piers a piece draws: all of its own; one where two pieces join is the middle stretch's (#1705)."""
    first, last = c.s0 < 1.0, c.s0 + c.span > PADMA_LINE.length - 1.0
    return range(1 if last else 0, n_spans if first else n_spans + 1)


def padma_build(m, c):
    n_spans = int(round(c.span / PD_SPAN))
    step = c.span / (n_spans * PD_PANELS)
    ts = [k * step for k in range(n_spans * PD_PANELS + 1)]
    for k, (ta, tb) in enumerate(zip(ts, ts[1:])):
        # the road slab with its edge barriers and the median, the railway's floor and ballast inside the truss
        ribbon(m, "concrete", c, ta, tb, -PD_HALF, PD_HALF, PD_ROAD - 0.9, PD_ROAD - 0.15)
        ribbon(m, "asphalt", c, ta, tb, -PD_HALF + 0.4, PD_HALF - 0.4, PD_ROAD - 0.15, PD_ROAD)
        for u0, u1 in ((-PD_HALF, -PD_HALF + 0.4), (PD_HALF - 0.4, PD_HALF), (-0.3, 0.3)):
            ribbon(m, "concrete_light", c, ta, tb, u0, u1, PD_ROAD - 0.15, PD_ROAD + 0.9)
        ribbon(m, "concrete_dark", c, ta, tb, -PD_TRUSS + 0.6, PD_TRUSS - 0.6, PD_BOT + 0.2, PD_RAIL - 0.8)
        ribbon(m, "gravel", c, ta, tb, -2.2, 2.2, PD_RAIL - 0.8, PD_RAIL - 0.2)
        for u in (-0.878, 0.878):                                     # the 1676 mm rails (#988)
            ribbon(m, "steel", c, ta, tb, u - 0.04, u + 0.04, PD_RAIL - 0.18, PD_RAIL)
        for u in (-PD_TRUSS, PD_TRUSS):
            m.beam("paint_grey", c.at(ta, u, PD_TOP), c.at(tb, u, PD_TOP), 1.2)
            m.beam("paint_grey", c.at(ta, u, PD_BOT), c.at(tb, u, PD_BOT), 1.2)
            if k % 2 == 0:
                m.beam("paint_grey", c.at(ta, u, PD_BOT), c.at(tb, u, PD_TOP), 0.9)
            else:
                m.beam("paint_grey", c.at(ta, u, PD_TOP), c.at(tb, u, PD_BOT), 0.9)
    sleepers(m, lambda t, a: c.at(t, a, PD_RAIL - 0.18), 0.0, c.span)    # and their sleepers
    for t in ts:
        for u in (-PD_TRUSS, PD_TRUSS):
            m.beam("paint_grey", c.at(t, u, PD_BOT), c.at(t, u, PD_TOP), 0.7)
        m.beam("paint_grey", c.at(t, -PD_TRUSS, PD_BOT), c.at(t, PD_TRUSS, PD_BOT), 0.8)
    # the piers: a pile cap at the water, two columns and a crosshead under the truss
    for j in padma_piers(n_spans, c):
        t = j * c.span / n_spans
        x, _, z = c.at(t, 0.0, 0.0)
        deg = c.deg(t)
        obox(m, "concrete_dark", x, z, 9.0, 5.0, deg, -3.0, 2.5)
        for u in (-4.2, 4.2):
            cx, _, cz = c.at(t, u, 0.0)
            obox(m, "concrete", cx, cz, 1.8, 1.8, deg, 2.5, PD_BOT - 1.6)
        obox(m, "concrete", x, z, 7.6, 2.2, deg, PD_BOT - 1.6, PD_BOT - 0.6)


def padma_tables(at, c):
    n_spans = int(round(c.span / PD_SPAN))
    solids = []
    for j in padma_piers(n_spans, c):
        x, _, z = c.at(j * c.span / n_spans, 0.0, 0.0)
        gx, gz = at(x, z)
        solids.append((gx, gz, 9.0, 9.0, PD_BOT - 0.6))
    deck, road, rail = [], [], []
    for j in range(n_spans + 1):
        t = j * c.span / n_spans
        x, _, z = c.at(t, 0.0, 0.0)
        gx, gz = at(x, z)
        deck.append((gx, gz, PD_BOT - 0.6))
        road.append((gx, PD_ROAD, gz))
        rail.append((gx, PD_RAIL, gz))
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(PD_HALF)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(PD_ROAD + 1.0 - (PD_BOT - 0.6))}",
        "",
        # OSM, from end to end: the expressway, two lanes each way (lanes=2 on each one-way carriageway) ...
        "[deck-road]",
        'network = "road"',
        'preset = "core.trunk-road"',     # core.motorway's reserve puts the outer lanes over the parapets (#1601)
        "lanes = [2, 2]",
        "speed_kmh = 120",
        f"line = {rows(road)}",
        "",
        # ... and below it the railway, one track of 1676 mm, not electrified.
        "[deck-railway]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "none"',
        "gauge_mm = 1676",
        f"line = {rows(rail)}",
        "",
    ])


def padma_register():
    for j0, j1, pid, what in PD_PIECES:
        s0, s1 = j0 * PD_SPAN, j1 * PD_SPAN
        name = "Padma Bridge" if pid == PADMA_ID else f"Padma Bridge, {what}"
        register_piece(
            pid, name,
            f"The {what} of the Padma Bridge over the Padma in Bangladesh, opened in 2022 (6.15 km in all; this piece runs "
            f"{j0 * 150} to {j1 * 150} m from the southern end): a steel truss of 150 m spans on piers in the river carries the Mawa to Bhanga "
            "expressway (N8) on top, two lanes each way, and a railway of 1676 mm gauge inside it, one track. Joins its neighbours end to end.",
            "Padma Bridge", "way/821981466", Curve(PADMA_LINE, s0, s1), padma_build, padma_tables,
            dict(rail_speed_kmh=120, datum="sea"))


padma_register()


# =============================================================================
# Boudhanath, Kathmandu
# =============================================================================

BOUDHA_ID = "boudhanath-stupa"
BD_LAT, BD_LON = 27.7214886, 85.3619721      # the middle of the stepped plinth (OSM way 235084185)
BD_HEADING = 9.0                             # OSM: the plinth's sides; +Z north, out through the entrance
BD_H = 36.0                                  # Wikidata; OSM's parts reach 51 m
BD_K = BD_H / 51.0                           # OSM's levels are scaled by this
# The three terraces, each a square with a projection on every side (half the projection's width, its reach, the
# square's half side), OSM ways 56688295, 235084185 and 421288398 made four-fold symmetric, with OSM's levels.
BD_TERRACES = [(20.6, 40.3, 32.0, 4.0), (15.4, 31.0, 25.7, 8.0), (11.2, 24.9, 20.5, 10.5)]
BD_FOOT_R, BD_DOME_R = 18.95, 16.7           # the dome's foot (way 421288394) and the dome (way 421288397)
BD_DOME_Y, BD_DOME_TOP = 12.0 * BD_K, 23.7 * BD_K
BD_CUBE = 3.5                                # half the gilded cube's side (way 421288399, 7 m)
BD_CUBE_TOP = 21.2                           # estimate, as the levels above it
BD_SPIRE_TOP = 31.0
# The ring wall (way 56688296, 2 m high): x right and z forward of the middle, clockwise from the gate in the north.
BD_WALL = [(3.1, 47.6), (15.4, 45.2), (33.2, 32.4), (39.0, 21.9), (46.8, 13.3), (54.6, 8.5), (55.0, -5.1), (48.9, -12.6),
           (33.8, -38.0), (15.0, -48.9), (-16.3, -49.9), (-35.0, -36.8), (-44.7, -21.0), (-47.5, -2.2), (-44.0, 17.3),
           (-34.1, 32.1), (-17.0, 44.6), (-6.9, 47.9), (-3.1, 47.8)]
FLAG_COLOURS = ("sa_flag_blue", "sa_flag_white", "sa_flag_red", "sa_flag_green", "sa_flag_yellow")


def lathe(m, mat, cx, cz, profile, seg=16):
    """A round shape from a [(y, r), ...] profile, bottom to top: a stack of frustums."""
    for (y0, r0), (y1, r1) in zip(profile, profile[1:]):
        m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)


def terrace(m, mat, a, reach, b, y0, y1):
    """A stepped plinth: the square of half side b and a projection 2*a wide reaching out on each of its sides."""
    m.box(mat, -a, a, y0, y1, -reach, reach)
    for s in (-1, 1):
        x0, x1 = sorted((s * a, s * b))
        m.box(mat, x0, x1, y0, y1, -b, b)
        x0, x1 = sorted((s * b, s * reach))
        m.box(mat, x0, x1, y0, y1, -a, a)


def terrace_edges(a, reach, b):
    """The outline of a terrace() as its sides ((x, z), (x, z))."""
    quarter = [(a, reach), (a, b), (b, b), (b, a), (reach, a)]
    pts = []
    for turn in range(4):
        for x, z in quarter:
            for _ in range(turn):
                x, z = z, -x
            pts.append((x, z))
    return list(zip(pts, pts[1:] + pts[:1]))


def on_side(turn, u, v):
    """A point u to the right and v out from the middle on the front (turn 0), then the sides clockwise."""
    x, z = u, v
    for _ in range(turn):
        x, z = z, -x
    return x, z


def plate(m, mat, turn, pts, v0, v1):
    """A thin convex plate (u, y corners in order) standing on one of the cube's sides, from v0 to v1 out from the axis."""
    n = len(pts)
    p = []
    for v in (v0, v1):
        for u, y in pts:
            x, z = on_side(turn, u, v)
            p.append((x, y, z))
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def small_stupa(m, cx, cz, y, k):
    """A little stupa k metres to a unit: a stepped foot, a white dome, a gilded cube and its spire."""
    m.cbox("whitewash", cx, cz, 3.6 * k, 3.6 * k, y, y + 0.7 * k)
    m.cbox("whitewash", cx, cz, 2.9 * k, 2.9 * k, y + 0.7 * k, y + 1.3 * k)
    lathe(m, "whitewash", cx, cz, [(y + 1.3 * k, 1.3 * k), (y + 2.0 * k, 1.25 * k), (y + 2.5 * k, 0.95 * k), (y + 2.8 * k, 0.5 * k)], seg=10)
    m.cbox("sa_gold", cx, cz, 0.8 * k, 0.8 * k, y + 2.7 * k, y + 3.3 * k)
    lathe(m, "sa_gold", cx, cz, [(y + 3.3 * k, 0.45 * k), (y + 4.6 * k, 0.15 * k), (y + 4.6 * k, 0.4 * k), (y + 4.75 * k, 0.4 * k), (y + 5.3 * k, 0.0)], seg=8)


def dome_point(a, r):
    """The point of the great dome at angle a and r metres from the axis."""
    return (r * math.cos(a), BD_DOME_Y + (BD_DOME_TOP - BD_DOME_Y) * math.sqrt(max(0.0, 1.0 - (r / BD_DOME_R) ** 2)), r * math.sin(a))


def stairs(m, x0, x1, z_foot, z_head, y0, y1, n):
    """A straight stair towards the back, from y0 at z_foot up to y1 at z_head, between two low walls."""
    for k in range(n):
        m.box("sa_paving", x0, x1, y0, y0 + (y1 - y0) * (k + 1) / n, z_head, z_foot - (z_foot - z_head) * k / n)
    for x in (x0 - 0.5, x1):
        m.solid("whitewash", [(x, y0, z_foot), (x + 0.5, y0, z_foot), (x, y0, z_head), (x + 0.5, y0, z_head), (x, y0 + 0.9, z_foot),
                              (x + 0.5, y0 + 0.9, z_foot), (x, y1 + 0.9, z_head), (x + 0.5, y1 + 0.9, z_head)],
                [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)])


def boudha_wall(m):
    """The ring wall with its niches of prayer wheels, open at the gate in the north."""
    def normal(p, q):
        d = math.hypot(q[0] - p[0], q[1] - p[1])
        return ((q[1] - p[1]) / -d, (q[0] - p[0]) / d)       # out: the outline runs clockwise from the north

    def inner(i):
        """The corner i moved 0.9 m in, square to both its sides."""
        ns = [normal(BD_WALL[j], BD_WALL[j + 1]) for j in (i - 1, i) if 0 <= j < len(BD_WALL) - 1]
        nx, nz = math.fsum(n[0] for n in ns) / len(ns), math.fsum(n[1] for n in ns) / len(ns)
        k = 0.9 / (nx * nx + nz * nz)
        return (BD_WALL[i][0] - nx * k, BD_WALL[i][1] - nz * k)

    for i, (p, q) in enumerate(zip(BD_WALL, BD_WALL[1:])):
        a, b = inner(i), inner(i + 1)
        for mat, y0, y1 in (("whitewash", 0.0, 1.8), ("sa_cream", 1.8, 2.0)):
            pts = [(x, y, z) for y in (y0, y1) for x, z in (p, q, b, a)]
            m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        nx, nz = normal(p, q)
        length = math.hypot(q[0] - p[0], q[1] - p[1])
        deg = math.degrees(math.atan2(nx, nz))
        count = int((length - 0.8) // 2.4)
        for k in range(count):
            f = 0.5 + (k - (count - 1) / 2) * 2.4 / length
            x, z = p[0] + (q[0] - p[0]) * f, p[1] + (q[1] - p[1]) * f
            obox(m, "sa_shadow", x, z, 0.75, 0.04, deg, 0.5, 1.55)
            m.frustum("sa_gold", x + nx * 0.16, z + nz * 0.16, 0.26, 0.26, 0.65, 1.4, seg=6)


def boudha_real(m):
    white, cream, gold, red = "whitewash", "sa_cream", "sa_gold", "sa_red"
    boudha_wall(m)
    # the gate in the ring wall: two posts, a tiled roof with a gilded ridge
    for s in (-1, 1):
        x0, x1 = sorted((s * 2.4, s * 3.2))
        m.box(white, x0, x1, 0.0, 3.4, 46.6, 48.0)
    m.box(red, -3.4, 3.4, 3.4, 3.9, 46.5, 48.1)
    m.gable_roof("sa_paving", -4.0, 4.0, 45.9, 48.7, 3.9, 1.1, along="x", hip=0.9)
    m.box(gold, -2.6, 2.6, 4.9, 5.15, 47.2, 47.4)
    # the terraces, each with a coping and a low parapet along its edge
    y0 = 0.0
    for i, (a, reach, b, top) in enumerate(BD_TERRACES):
        y1 = top * BD_K
        terrace(m, white, a, reach, b, y0, y1)
        for (xa, za), (xb, zb) in terrace_edges(a, reach, b):
            gap = za == zb and za == reach                      # the front: open for the stair
            spans = [((xa, za), (-2.7, za)), ((2.7, za), (xb, zb))] if gap and xa < 0 else [((2.7, za), (xa, za)), ((xb, zb), (-2.7, za))] if gap else [((xa, za), (xb, zb))]
            for (px, pz), (qx, qz) in spans:
                nx, nz = -abs(zb - za) * (1 if xa > 0 else -1), -abs(xb - xa) * (1 if za > 0 else -1)
                d = math.hypot(nx, nz)
                nx, nz = nx / d * 0.35, nz / d * 0.35           # 35 cm in from the edge
                m.box(cream, min(px, qx, px + nx), max(px, qx, px + nx), y1, y1 + 0.6, min(pz, qz, pz + nz), max(pz, qz, pz + nz))
        y0 = y1
    t1, t2, t3 = (t[3] * BD_K for t in BD_TERRACES)
    stairs(m, -2.0, 2.0, 45.2, 40.3, 0.0, t1, 14)
    stairs(m, -2.0, 2.0, 36.0, 31.0, t1, t2, 14)
    stairs(m, -2.0, 2.0, 28.2, 24.9, t2, t3, 9)
    for sx in (-1, 1):
        for sz in (-1, 1):
            small_stupa(m, sx * 28.8, sz * 28.8, t1, 1.15)
    # the dome's foot with its ring of little niches, and the dome
    m.frustum(white, 0.0, 0.0, BD_FOOT_R, BD_FOOT_R, t3, BD_DOME_Y, seg=48)
    m.frustum(cream, 0.0, 0.0, BD_FOOT_R + 0.12, BD_FOOT_R + 0.12, BD_DOME_Y - 0.2, BD_DOME_Y + 0.05, seg=48)
    for k in range(48):
        a = 2 * math.pi * k / 48
        rr = BD_FOOT_R * math.cos(math.pi / 48)
        obox(m, "sa_shadow", rr * math.cos(a), rr * math.sin(a), 0.4, 0.05, 90.0 - math.degrees(a), t3 + 0.15, BD_DOME_Y - 0.3)
    rows_ = 10
    lathe(m, white, 0.0, 0.0, [(BD_DOME_Y + (BD_DOME_TOP - BD_DOME_Y) * math.sin(math.pi / 2 * k / rows_), BD_DOME_R * math.cos(math.pi / 2 * k / rows_))
                               for k in range(rows_)] + [(BD_DOME_TOP, 0.0)], seg=48)
    # the saffron water thrown over the dome: a ring of lotus petals
    petals = 16
    for k in range(petals):
        base, half = 2 * math.pi * k / petals, math.pi / petals
        pts = []
        for j in range(11):
            u = -1.0 + 0.2 * j
            pts.append(dome_point(base + half * u, 7.4 + 6.2 * (1.0 - abs(u) ** 2.6)))
        for p, q in zip(pts, pts[1:]):
            m.beam("sa_saffron", p, q, 0.34)
    m.frustum("sa_saffron", 0.0, 0.0, 5.6, 5.0, dome_point(0.0, 5.6)[1] - 0.25, dome_point(0.0, 5.0)[1] + 0.12, seg=24)
    # the gilded cube with the eyes on its four sides, under a pleated valance and a cornice
    c = BD_CUBE
    m.cbox(gold, 0.0, 0.0, 2 * c, 2 * c, BD_DOME_TOP - 1.2, BD_CUBE_TOP)
    m.cbox(red, 0.0, 0.0, 2 * c + 0.3, 2 * c + 0.3, BD_CUBE_TOP - 0.9, BD_CUBE_TOP - 0.45)
    m.cbox("sa_flag_blue", 0.0, 0.0, 2 * c + 0.4, 2 * c + 0.4, BD_CUBE_TOP - 0.45, BD_CUBE_TOP - 0.2)
    m.cbox(gold, 0.0, 0.0, 2 * c + 1.0, 2 * c + 1.0, BD_CUBE_TOP - 0.2, BD_CUBE_TOP + 0.25)
    y = 18.75
    for turn in range(4):
        for s in (-1, 1):
            def pts(rows__):
                return [(s * u, y + v) for u, v in rows__]
            plate(m, "sa_eye_white", turn, pts([(0.55, -0.12), (1.0, 0.24), (1.7, 0.34), (2.75, 0.12), (1.9, -0.3), (1.1, -0.34)]), c - 0.05, c + 0.05)
            plate(m, "sa_flag_blue", turn, pts([(1.2, 0.27), (2.0, 0.27), (2.0, -0.26), (1.2, -0.3)]), c, c + 0.08)
            plate(m, "sa_shadow", turn, pts([(1.42, 0.27), (1.78, 0.27), (1.78, -0.16), (1.42, -0.16)]), c, c + 0.11)
            plate(m, red, turn, pts([(0.5, 0.0), (1.0, 0.24), (1.0, 0.38), (0.5, 0.14)]), c, c + 0.1)            # the upper lid
            plate(m, red, turn, pts([(1.0, 0.24), (1.7, 0.34), (1.7, 0.48), (1.0, 0.38)]), c, c + 0.1)
            plate(m, red, turn, pts([(1.7, 0.34), (2.85, 0.12), (2.85, 0.24), (1.7, 0.48)]), c, c + 0.1)
            plate(m, "sa_flag_blue", turn, pts([(0.35, 0.55), (1.2, 0.95), (1.2, 1.15), (0.35, 0.75)]), c, c + 0.1)  # the brow
            plate(m, "sa_flag_blue", turn, pts([(1.2, 0.95), (2.9, 0.7), (2.9, 0.85), (1.2, 1.15)]), c, c + 0.1)
        for row in ([(-0.12, -0.1), (0.12, -0.1), (0.12, -1.0), (-0.12, -1.0)], [(-0.12, -1.0), (0.45, -1.0), (0.45, -1.2), (-0.12, -1.2)],
                    [(0.28, -0.8), (0.45, -0.8), (0.45, -1.0), (0.28, -1.0)]):                                     # the nose, a curl
            plate(m, red, turn, [(u, y + v) for u, v in row], c, c + 0.1)
        plate(m, red, turn, [(-0.17, y + 0.85), (0.0, y + 1.05), (0.17, y + 0.85), (0.0, y + 0.65)], c, c + 0.1)      # the third eye
    # the thirteen steps to enlightenment, the parasol and the finial
    lo, hi = BD_CUBE_TOP + 0.25, BD_SPIRE_TOP
    for k in range(13):
        ya, yb = lo + (hi - lo) * k / 13, lo + (hi - lo) * (k + 1) / 13
        w = 3.45 - 2.55 * k / 12
        m.cbox(gold, 0.0, 0.0, 2 * w, 2 * w, ya, ya + (yb - ya) * 0.72)
        m.cbox("sa_gold_dark", 0.0, 0.0, 2 * w - 0.35, 2 * w - 0.35, ya + (yb - ya) * 0.72, yb)
    m.frustum("sa_gold_dark", 0.0, 0.0, 0.55, 0.55, hi, hi + 1.3, seg=12)
    m.frustum("sa_flag_yellow", 0.0, 0.0, 2.05, 2.05, hi + 0.35, hi + 0.8, seg=20)                                    # the parasol's cloth
    m.frustum(red, 0.0, 0.0, 2.1, 2.1, hi + 0.8, hi + 0.95, seg=20)
    m.frustum(gold, 0.0, 0.0, 2.2, 1.7, hi + 0.95, hi + 1.3, seg=20)
    lathe(m, gold, 0.0, 0.0, [(hi + 1.3, 0.9), (hi + 1.8, 1.0), (hi + 2.4, 0.75), (hi + 2.9, 0.35), (hi + 3.3, 0.5), (hi + 3.8, 0.45),
                              (hi + 4.2, 0.15), (BD_H, 0.03)], seg=12)


def boudha_flags(m):
    """Strings of prayer flags from under the parasol to the corners of the lower terraces: short thin strips by colour.
    Each string is a moving part, `bunting`, that swings in the wind about the line between its ends (docs/ASSETS.md,
    "Wind-driven parts"): its node's X runs along that line. Drawn after finish(), in the model's own axes. Strings of
    one shape share a mesh, five to a quarter of each terrace, so the forty draw as ten."""
    sx, sz = SHIFTS[BOUDHA_ID]
    ends = []
    for a, reach, b, top in BD_TERRACES[:2]:
        ends += [(x, top * BD_K + 0.6, z) for (x, z), _ in terrace_edges(a - 0.2, reach - 0.2, b - 0.2)]
    n, r0, sag = 20, 0.6, 2.6
    y_top = BD_SPIRE_TOP + 0.2
    for i, (ex, ey, ez) in enumerate(ends):
        ex = -ex                                                    # real axes to the game's
        d = math.hypot(ex, ez)
        ux, uz = ex / d, ez / d
        run, drop = round(d - r0, 3), round(ey - y_top, 3)
        tilt = math.atan2(drop, run)
        c, s = math.cos(tilt), math.sin(tilt)
        yaw = math.atan2(-uz, ux)
        cy, wy, cz, wz = math.sin(yaw / 2), math.cos(yaw / 2), math.sin(tilt / 2), math.cos(tilt / 2)
        f = m.child("bunting", (ux * r0 - sx, y_top, uz * r0 - sz), (cy * cz, cy * wz, wy * cz, wy * wz))
        own = lambda h, y, z=0.0: (h * c + y * s, y * c - h * s, z)      # out along the run and up, in the string's axes
        line = [(run * k / n, drop * k / n - sag * 4 * (k / n) * (1 - k / n)) for k in range(n + 1)]
        for k, (p, q) in enumerate(zip(line, line[1:])):
            if k == 0:
                f.beam("sa_flag_white", own(*p), own(*q), 0.06)
                continue
            q2 = tuple(p[j] + (q[j] - p[j]) * 0.92 for j in range(2))
            pts = [own(h, y + dy, 0.03 * e) for h, y in (p, q2) for e, dy in ((-1, 0.0), (1, 0.0), (1, -0.5), (-1, -0.5))]
            f.solid(FLAG_COLOURS[(k + i) % 5], pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def boudha_build(m):
    boudha_real(m)
    finish(m, BOUDHA_ID)
    boudha_flags(m)


BD_LAT2, BD_LON2 = origin_at(boudha_build, BOUDHA_ID, BD_LAT, BD_LON, BD_HEADING)
PACK["assets"].append(dict(
    id=BOUDHA_ID, name="Boudhanath",
    description="The great Buddhist stupa of Boudha in Kathmandu: a white dome on three stepped terraces, a gilded cube with the "
                "eyes of the Buddha on its four sides, thirteen steps up to the parasol and strings of prayer flags; 36 m "
                "high, inside a ring wall of prayer wheels. A World Heritage Site.",
    type="landmark", zones=[], storeys=1, households=0, jobs=20, visitors=0, basement_levels=0, depth_m=4.0, footing=None,
    icon="landmark", centred=False, recentre=False, build=boudha_build, real_name="Boudhanath",
    location=dict(latitude=BD_LAT2, longitude=BD_LON2, heading_deg=BD_HEADING, osm="way/56688295"), structure=None))
# In the open; no source here gives hours or a ticket, the capacity is an estimate.
EXTRA[BOUDHA_ID] = "\n".join([
    "[attraction]", 'kind = "landmark"', 'points = "auto"', "capacity = 4000", "stay = 60", "outdoor = true", "",
    "[animation]", 'parts = ["bunting:wind"]', ""])


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, SCRIPT)
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
        f"heading_deg = {num(loc['heading_deg'])}",
        f"osm = {quote(loc['osm'])}",
        "",
    ]
    st = a.get("structure")
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "road_advisory_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        if "datum" in st:
            lines.append(f"datum = {quote(st['datum'])}")
        lines.append("")
    pts = LIGHTS.get(a["id"])
    if pts:
        lines.append("[lights]")
        for kind in ("warm", "beacon"):
            of = [p for p in pts if p[0] == kind]
            if of:
                lines.append(f"{kind} = [" + ", ".join(f"[{num(x)}, {num(y)}, {num(z)}]" for _, x, y, z in of) + "]")
        lines.append("")
    return text + "\n" + "\n".join(lines) + "\n" + EXTRA.get(a["id"], "")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_south_asia.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
