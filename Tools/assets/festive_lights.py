#!/usr/bin/env python3
"""The festive lights of the streets: core.festive (issue #785).

    python3 Tools/assets/festive_lights.py [--list]

The game hangs them by the region's calendar (core.festive/calendars/*.toml, written
by hand: docs/MODDING.md "Region calendars"): Presentation/Sky/FestiveLightPresenter.cs
draws them instanced on the lamp columns and over the streets of the centre.

- motif-*: a figure of light on a frame, for the side of a lamp column. It lies in the
  Y-Z plane, thin across X, so drivers and people along the street see its face, on
  brackets that reach back to the column along -Z. Every motif is DEPTH deep with its
  brackets, so infra.Pack's recentring puts the column's face at z = -DEPTH / 2 for all of
  them: Core's FestiveLighting.MotifDepth. Its bottom is at y = 0.
- string-<kind>-<span>, bunting-<span>: a run of bulbs, lanterns or flags on a sagging wire
  across a street, along X, between two posts of its own <span> metres apart (Core's
  FestiveLighting.Spans), so it hangs over any street with no building to fix it to.

Every model is the same mirrored in X (a string's colours apart), so the game's mirroring
of glTF X changes nothing. Materials named light_* glow at night in their own colour.
Original work, MIT like the rest of the repository; no real maker's design, no writing.
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import infra  # noqa: E402
import lowpoly  # noqa: E402

lowpoly.MATERIALS.update({
    "light_festive_warm": (1.00, 0.76, 0.40, 0.0, 0.3),
    "light_festive_white": (0.90, 0.95, 1.00, 0.0, 0.3),
    "light_festive_red": (0.95, 0.12, 0.08, 0.0, 0.3),
    "light_festive_green": (0.15, 0.85, 0.30, 0.0, 0.3),
    "light_festive_blue": (0.20, 0.45, 1.00, 0.0, 0.3),
    "light_festive_gold": (1.00, 0.62, 0.12, 0.0, 0.3),
    "light_festive_pink": (1.00, 0.40, 0.65, 0.0, 0.3),
})

PACK = infra.Pack(
    "core.festive", "Festive lights and city events",
    "Lights for lamp columns and strings of lights, lanterns and bunting over the streets, hung by each region's calendar, and the calendars themselves: festive periods, markets, festivals, concerts and runs.",
    "Festive lights: motifs for lamp columns, strings and bunting over streets, and the regions' calendars.",
    "1.0.0", "Tools/assets/festive_lights.py", category='"props"')
asset = PACK.asset

DEPTH = 1.4          # a motif with its brackets, metres: Core's FestiveLighting.MotifDepth
BRACKET = 0.1        # the brackets' part of it
CENTRE = DEPTH / 2 + BRACKET / 2     # the middle of the figure, from the column's face at z = 0
RADIUS = (DEPTH - BRACKET) / 2 - 0.05   # what a figure may reach from its middle along Z, its lines' thickness left over
LINE = 0.05          # a tube of light

SPANS = (10, 16, 22, 30)             # Core's FestiveLighting.Spans
POST = 7.0           # the end posts' height
TOP = 6.8            # the wire at the posts


# ---------------------------------------------------------------- motifs

def point(r, degrees, cy):
    """A point of a figure in the Y-Z plane: r from its middle, an angle from straight up."""
    a = math.radians(degrees)
    return (0.0, cy + r * math.cos(a), CENTRE + r * math.sin(a))


def line(m, mat, points, closed=False):
    pairs = list(zip(points, points[1:])) + ([(points[-1], points[0])] if closed else [])
    for a, b in pairs:
        m.beam(mat, a, b, LINE)


def brackets(m, height):
    """Two arms from the column to a back rail, and the rail: every motif reaches from z = 0 to z = DEPTH."""
    for y in (height * 0.3, height * 0.7):
        m.box("iron", -0.02, 0.02, y - 0.02, y + 0.02, 0.0, BRACKET + 0.02)
    m.box("iron", -0.02, 0.02, height * 0.2, height * 0.8, BRACKET, BRACKET + 0.03)
    m.box("iron", -0.015, 0.015, height * 0.5 - 0.015, height * 0.5 + 0.015, BRACKET, DEPTH)     # the spine behind the figure


def diamond(m, mat, p, r):
    """A bulb: an eight-sided stone."""
    x, y, z = p
    m.solid(mat, [(x, y - r, z), (x, y + r, z), (x - r, y, z), (x, y, z - r), (x + r, y, z), (x, y, z + r)],
            [(0, 2, 3), (0, 3, 4), (0, 4, 5), (0, 5, 2), (1, 2, 3), (1, 3, 4), (1, 4, 5), (1, 5, 2)])


def motif(id, name, description, icon="sparkles"):
    return asset(id, name, description, "prop", depth_m=0.0, icon=icon)


@motif("motif-star", "Star of lights", "A five-pointed star of warm lights for a lamp column.")
def motif_star(m):
    brackets(m, 1.4)
    cy = 0.68
    line(m, "light_festive_warm", [point(RADIUS if i % 2 == 0 else RADIUS * 0.42, 36 * i, cy) for i in range(10)], closed=True)
    for i in range(0, 10, 2):
        diamond(m, "light_festive_white", point(RADIUS * 0.62, 36 * i, cy), 0.05)
    diamond(m, "light_festive_white", point(0.0, 0, cy), 0.08)


@motif("motif-snowflake", "Snowflake of lights", "A six-armed snowflake of cold white lights for a lamp column.", "cloud-snow")
def motif_snowflake(m):
    brackets(m, 1.4)
    cy = 0.68
    for i in range(6):
        a = 60 * i + 30                      # an arm along the bracket, so its tip reaches DEPTH
        line(m, "light_festive_white", [point(0.0, 0, cy), point(RADIUS, a, cy)])
        for r, d in ((0.35, 26), (0.65, 14)):
            for side in (-1, 1):
                line(m, "light_festive_white", [point(RADIUS * r, a, cy), point(RADIUS * (r + 0.24), a + side * d, cy)])
        diamond(m, "light_festive_blue", point(RADIUS * 0.94, a, cy), 0.05)


@motif("motif-bell", "Bell of lights", "A bell of warm lights with a red bow for a lamp column.", "bell")
def motif_bell(m):
    brackets(m, 1.4)
    half = [(1.25, 0.0), (1.2, 0.18), (1.05, 0.28), (0.6, 0.36), (0.35, 0.46), (0.2, RADIUS)]    # y, z from the middle
    right = [(0.0, y, CENTRE + z) for y, z in half]
    left = [(0.0, y, CENTRE - z) for y, z in half]
    line(m, "light_festive_warm", right)
    line(m, "light_festive_warm", left)
    line(m, "light_festive_warm", [left[-1], right[-1]])
    diamond(m, "light_festive_gold", (0.0, 0.1, CENTRE), 0.09)
    for side in (-1, 1):
        line(m, "light_festive_red", [(0.0, 1.28, CENTRE), (0.0, 1.4, CENTRE + side * 0.3), (0.0, 1.16, CENTRE + side * 0.3)], closed=True)


@motif("motif-flower", "Flower of lights", "An eight-petalled flower of coloured lights for a lamp column.", "flower-2")
def motif_flower(m):
    brackets(m, 1.4)
    cy = 0.68
    for i in range(8):
        a = 45 * i
        colour = ("light_festive_pink", "light_festive_gold")[i % 2]
        line(m, colour, [point(0.16, a, cy), point(RADIUS * 0.66, a - 17, cy), point(RADIUS, a, cy), point(RADIUS * 0.66, a + 17, cy)], closed=True)
    line(m, "light_festive_warm", [point(0.13, 60 * i, cy) for i in range(6)], closed=True)


@motif("motif-crescent", "Crescent of lights", "A crescent moon and a star of warm lights for a lamp column.", "moon")
def motif_crescent(m):
    brackets(m, 1.4)
    cy = 0.68
    # The outer arc about the middle, open away from the column, and the inner one of a smaller circle nearer the open side; they meet at the horns.
    outer = [point(RADIUS, a, cy) for a in range(50, -231, -28)]
    y0, z0 = outer[0][1] - cy, outer[0][2] - CENTRE            # the upper horn, from the middle
    shift = 0.24
    r = math.hypot(z0 - shift, y0)
    start = math.degrees(math.atan2(z0 - shift, y0))
    inner = [(0.0, cy + r * math.cos(math.radians(a)), CENTRE + shift + r * math.sin(math.radians(a)))
             for a in (start - (180 + 2 * start) * i / 8 for i in range(9))]
    line(m, "light_festive_warm", outer)
    line(m, "light_festive_warm", inner)
    sy, sz = cy, CENTRE + 0.28
    line(m, "light_festive_white", [(0.0, sy + (0.25 if i % 2 == 0 else 0.1) * math.cos(math.radians(36 * i)),
                                     sz + (0.25 if i % 2 == 0 else 0.1) * math.sin(math.radians(36 * i))) for i in range(10)], closed=True)


@motif("motif-lantern", "Lantern", "A glowing red lantern with a gold band and tassel for a lamp column.", "lamp")
def motif_lantern(m):
    brackets(m, 1.4)
    m.box("iron", -0.02, 0.02, 1.36, 1.4, BRACKET, DEPTH)                  # the arm it hangs from, as long as every motif
    m.box("iron", -0.012, 0.012, 1.24, 1.36, CENTRE - 0.012, CENTRE + 0.012)
    m.frustum("light_festive_gold", 0.0, CENTRE, 0.17, 0.17, 1.17, 1.24, 8)
    m.ellipsoid("light_festive_red", 0.0, 0.85, CENTRE, 0.4, 0.34, 0.4, 10, 6)
    m.frustum("light_festive_gold", 0.0, CENTRE, 0.17, 0.17, 0.46, 0.53, 8)
    m.frustum("red_paint", 0.0, CENTRE, 0.05, 0.03, 0.0, 0.46, 6)


@motif("motif-diya", "Oil lamp of lights", "An oil lamp of gold lights with its flame, for a lamp column.", "flame")
def motif_diya(m):
    brackets(m, 1.4)
    bowl = [(0.0, 0.62, CENTRE + RADIUS)] + [(0.0, 0.62 - 0.5 * math.sin(math.radians(a)), CENTRE + RADIUS * 0.86 * math.cos(math.radians(a))) for a in range(20, 161, 20)] + [(0.0, 0.62, CENTRE - RADIUS)]
    line(m, "light_festive_gold", bowl, closed=True)
    for i in range(5):
        z = CENTRE + (i - 2) * 0.2
        diamond(m, ("light_festive_pink", "light_festive_green")[i % 2], (0.0, 0.42, z), 0.05)
    flame = [(0.72, 0.0), (0.88, 0.15), (1.08, 0.12), (1.4, 0.0), (1.08, -0.12), (0.88, -0.15)]
    line(m, "light_festive_warm", [(0.0, y, CENTRE + z) for y, z in flame], closed=True)
    diamond(m, "light_festive_white", (0.0, 0.95, CENTRE), 0.07)


# ---------------------------------------------------------------- strings over a street

def wire(span, x):
    """The height of the wire x from the middle: a sag of a twentieth of the span, never lower than 5.6 m."""
    sag = min(span * 0.05, TOP - 5.6)
    return TOP - sag * (1 - (2 * x / span) ** 2)


def hang(m, span):
    """The two posts and the wire between them."""
    for side in (-1, 1):
        x = side * span / 2
        m.cbox("iron", x, 0.0, 0.1, 0.1, 0.0, POST)
        m.cbox("concrete_dark", x, 0.0, 0.3, 0.3, 0.0, 0.12)
    n = max(4, span // 3)
    xs = [-span / 2 + span * i / n for i in range(n + 1)]
    for a, b in zip(xs, xs[1:]):
        m.beam("iron", (a, wire(span, a), 0.0), (b, wire(span, b), 0.0), 0.02)


def along(span, spacing):
    """Places along the wire, clear of the posts, the same on both sides of the middle."""
    n = int((span - spacing) / spacing)
    return [(i - (n - 1) / 2) * spacing for i in range(n)]


COLOURS = ("light_festive_red", "light_festive_gold", "light_festive_green", "light_festive_blue", "light_festive_pink")
FLAGS = ("awning_red", "sign_yellow", "awning_green", "blue_paint", "trim_white")


def flag(m, mat, x, y, w, h):
    """A pointed flag hanging from the wire, seen from both sides."""
    p = [(x - w / 2, y, 0.0), (x + w / 2, y, 0.0), (x, y - h, 0.0)]
    m.face(mat, p, (x, y, -1.0))
    m.face(mat, p, (x, y, 1.0))


def register(span):
    @asset(f"string-warm-{span}", f"Warm lights over a street, {span} m", f"A string of warm white bulbs over a street, between two posts {span} m apart.", "prop", depth_m=0.5, icon="lightbulb")
    def warm(m):
        hang(m, span)
        for x in along(span, 0.6):
            diamond(m, "light_festive_warm", (x, wire(span, x) - 0.09, 0.0), 0.08)

    @asset(f"string-colour-{span}", f"Coloured lights over a street, {span} m", f"A string of coloured bulbs over a street, between two posts {span} m apart.", "prop", depth_m=0.5, icon="lightbulb")
    def colour(m):
        hang(m, span)
        for i, x in enumerate(along(span, 0.6)):
            diamond(m, COLOURS[i % len(COLOURS)], (x, wire(span, x) - 0.1, 0.0), 0.09)

    @asset(f"string-lantern-{span}", f"Lanterns over a street, {span} m", f"A row of red lanterns over a street, between two posts {span} m apart.", "prop", depth_m=0.5, icon="lamp")
    def lantern(m):
        hang(m, span)
        for x in along(span, 2.0):
            y = wire(span, x)
            m.frustum("light_festive_gold", x, 0.0, 0.1, 0.1, y - 0.12, y - 0.05, 6)
            m.ellipsoid("light_festive_red", x, y - 0.36, 0.0, 0.28, 0.25, 0.28, 8, 4)
            m.frustum("light_festive_gold", x, 0.0, 0.1, 0.1, y - 0.67, y - 0.6, 6)

    @asset(f"bunting-{span}", f"Bunting over a street, {span} m", f"A line of small flags over a street, between two posts {span} m apart.", "prop", depth_m=0.5, icon="flag")
    def bunting(m):
        hang(m, span)
        for i, x in enumerate(along(span, 0.4)):
            flag(m, FLAGS[i % len(FLAGS)], x, wire(span, x) - 0.01, 0.3, 0.36)


for _span in SPANS:
    register(_span)


if __name__ == "__main__":
    infra.main([PACK], __doc__)
