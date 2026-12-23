"""The road signs of core.region-north-america (#965): a helper of region_north_america.py.

The MUTCD set the United States uses, at its conventional-road sizes (a 30 in
stop octagon, a 36 in yield triangle, 30 in warning diamonds, 24 by 30 in
regulatory rectangles), and Canada's white km/h limit plates. Each is drawn
the way europe_signs.py draws its own: flat coloured plates stacked a few
millimetres apart on an aluminium back, letters from straight strokes, on a
galvanised post, the face towards +Z. The sign designs are public regulatory
symbols; the text is drawn from strokes, no font. No route shields (the
Interstate shield is a registered mark).

SIGNS lists them, each dict(id, name, description, available, build); build(m)
draws the whole sign on a lowpoly Mesh. Original work, MIT like the rest of
the repository.
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import MATERIALS  # noqa: E402
from europe_signs import (  # noqa: E402
    CLEARANCE, LAYER, PLATE, Face, bar, clamps, mount, ngon, octagon, rect, rotate, shift, triangle, walker,
)

MATERIALS.update({
    # Fluorescent yellow-green: the MUTCD's colour for pedestrian, bicycle and school warnings.
    "na_sign_fyg": (0.74, 0.93, 0.08, 0.0, 0.35),
})

SIGNS = []

IN = 0.0254          # an inch, in metres: the MUTCD gives its sizes in inches
DIAMOND = 30 * IN    # a warning diamond's side
BORDER = 0.015       # a black or white border round a plate


def sign(id, name, description, available):
    """Registers a sign: fn(m) draws the post, the back and the face."""
    def wrap(fn):
        SIGNS.append(dict(id=id, name=name, description=description, available=available, build=fn))
        return fn
    return wrap


# ---------------------------------------------------------------- helpers

class TurnedFace(Face):
    """A face whose plates are turned about (cx, cy) on the face, then moved there: text along a crossbuck's blade."""

    def __init__(self, m, cy, degrees, ox=0.0, oy=0.0):
        super().__init__(m, cy)
        self.degrees, self.ox, self.oy = degrees, ox, oy

    def plate(self, mat, points, layer):
        super().plate(mat, shift(rotate(points, self.degrees), self.ox, self.oy), layer)


def back_at(m, cy, points, z0, z1):
    """An aluminium back between z0 and z1 (a second blade behind the first)."""
    n = len(points)
    p = [(x, cy + y, z0) for x, y in points] + [(x, cy + y, z1) for x, y in points]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    m.solid("sign_back", p, faces)


def posted(m, outline, half_h, bottom=CLEARANCE, post_top=None):
    """A plate of this outline (points about its centre) on a post, its lower edge `bottom` up: the Face to draw on."""
    cy = bottom + half_h
    mount(m, post_top if post_top is not None else bottom + 2 * half_h)
    clamps(m, cy - half_h * 0.6, cy + half_h * 0.6)
    f = Face(m, cy)
    f.back(outline)
    return f


def plate_sign(m, w, h, border="sign_black", fill="sign_white", b=BORDER, bottom=CLEARANCE, post_top=None):
    """A w by h rectangle with a border, on a post."""
    f = posted(m, rect(-w / 2, -h / 2, w / 2, h / 2), h / 2, bottom, post_top)
    f.plate(border, rect(-w / 2, -h / 2, w / 2, h / 2), 1)
    f.plate(fill, rect(-w / 2 + b, -h / 2 + b, w / 2 - b, h / 2 - b), 2)
    return f


def diamond(side):
    return rotate(rect(-side / 2, -side / 2, side / 2, side / 2), 45)


def warning(m, fill="sign_yellow"):
    """A yellow (or fluorescent yellow-green) warning diamond with a black border."""
    half = DIAMOND * math.sqrt(2) / 2
    f = posted(m, diamond(DIAMOND), half)
    f.plate("sign_black", diamond(DIAMOND), 1)
    f.plate(fill, diamond(DIAMOND - 2 * BORDER * math.sqrt(2)), 2)
    return f


def words(f, mat, text, y, height, layer=3, width=None, stroke=None, gap=0.3):
    """A line of capitals centred at y, made smaller to fit `width` where given."""
    if width is not None:
        n = len(text)
        height = min(height, width / (0.52 * ((n - 1) * (1 + gap) + 1)))
    f.text(mat, text, height, layer, y=y, stroke=stroke or height * 0.17, gap=gap)


def prohibit(f, r=0.27, layer=4):
    """The red ring and slash, upper left to lower right, over a symbol."""
    f.ring("sign_red", r, r - 0.045, layer, seg=40)
    d = (r - 0.03) / math.sqrt(2)
    f.plate("sign_red", bar(-d, d, d, -d, 0.045), layer)


def turn_arrow(f, mat, layer, right=True, s=1.0):
    """Up, then a square turn to one side."""
    k = 1 if right else -1
    w = 0.07 * s
    x = -k * 0.07 * s
    f.plate(mat, rect(min(x - w / 2, x + w / 2), -0.2 * s, max(x - w / 2, x + w / 2), 0.06 * s + w / 2), layer)
    f.arrow(mat, x - k * w / 2, 0.06 * s, k * 0.2 * s, 0.06 * s, w, 0.12 * s, layer)


def cyclist(f, mat, layer, x=0.0, y=0.0, s=1.0):
    """A bicycle and its rider, facing right, about 0.3 m wide at s = 1."""
    def p(px, py):
        return x + px * s, y + py * s
    for wx in (-0.1, 0.1):
        cx, cy = p(wx, -0.06)
        f.ring(mat, 0.065 * s, 0.045 * s, layer, seg=20, cx=cx, cy=cy)
    for a, b in (((-0.1, -0.06), (-0.02, 0.03)), ((-0.02, 0.03), (0.07, 0.03)), ((0.07, 0.03), (0.1, -0.06)),
                 ((-0.02, 0.03), (0.02, -0.06)), ((0.02, -0.06), (-0.1, -0.06)), ((0.07, 0.03), (0.06, 0.07))):
        f.plate(mat, bar(*p(*a), *p(*b), 0.018 * s), layer)
    f.plate(mat, bar(*p(-0.02, 0.05), *p(0.04, 0.13), 0.03 * s), layer)   # back
    f.plate(mat, bar(*p(0.04, 0.12), *p(0.07, 0.07), 0.022 * s), layer)   # arm to the bars
    f.plate(mat, bar(*p(-0.01, 0.05), *p(0.03, -0.02), 0.022 * s), layer)  # leg
    f.plate(mat, shift(ngon(0.025 * s, 10), *p(0.06, 0.17)), layer)


def wheelchair(f, mat, layer, x=0.0, y=0.0, s=1.0):
    """The wheelchair symbol, facing right, about 0.2 m tall at s = 1."""
    def p(px, py):
        return x + px * s, y + py * s
    f.plate(mat, shift(ngon(0.02 * s, 10), *p(-0.01, 0.09)), layer)
    f.plate(mat, bar(*p(-0.02, 0.06), *p(-0.03, -0.01), 0.025 * s), layer)
    f.plate(mat, bar(*p(-0.03, -0.01), *p(0.04, -0.01), 0.02 * s), layer)
    f.plate(mat, bar(*p(0.04, -0.01), *p(0.06, -0.06), 0.018 * s), layer)
    cx, cy = p(-0.02, -0.04)
    f.ring(mat, 0.055 * s, 0.04 * s, layer, a0=120.0, a1=420.0, seg=24, cx=cx, cy=cy)


# ---------------------------------------------------------------- regulatory

@sign("na-sign-stop", "Stop (North America)", "The red octagon with STOP in white, 30 in across: stop at the line, then go on when the way is clear.", "1971")
def stop(m):
    across = 30 * IN
    f = posted(m, octagon(across), across / 2)
    f.plate("sign_white", octagon(across), 1)
    f.plate("sign_red", octagon(across - 0.04), 2)
    words(f, "sign_white", "STOP", 0.0, 0.22, stroke=0.038)


@sign("na-sign-all-way", "All-way plaque", "A small red plaque reading ALL WAY, under a stop sign: every approach to this junction stops.", "1971")
def all_way(m):
    w, h = 18 * IN, 6 * IN
    f = plate_sign(m, w, h, border="sign_white", fill="sign_red", b=0.01, bottom=CLEARANCE - h - 0.08, post_top=CLEARANCE + 30 * IN)
    words(f, "sign_white", "ALL WAY", 0.0, 0.09, width=w - 0.06)


@sign("na-sign-yield", "Yield", "A white triangle with a wide red border, point down, reading YIELD: give way to traffic on the road ahead.", "1971")
def yield_sign(m):
    side = 36 * IN
    h = side * math.sqrt(3) / 2
    cy = CLEARANCE + 2 * h / 3   # a point-down triangle's centroid is a third of its height below its top edge
    mount(m, CLEARANCE + h)
    clamps(m, CLEARANCE + h * 0.35, CLEARANCE + h * 0.85)
    f = Face(m, cy)
    f.back(triangle(side, up=False))
    f.plate("sign_red", triangle(side, up=False), 1)
    f.plate("sign_white", triangle(side - 0.36, up=False), 2)
    words(f, "sign_red", "YIELD", 0.06, 0.08, width=0.28)


@sign("na-sign-do-not-enter", "Do not enter", "A red disc on a white square with a white bar, DO NOT over it and ENTER under it: no entry for traffic this way.", "1971")
def do_not_enter(m):
    s = 30 * IN
    f = plate_sign(m, s, s, border="sign_white", fill="sign_white")
    f.plate("sign_red", ngon(0.35, 40), 3)
    f.plate("sign_white", rect(-0.27, -0.045, 0.27, 0.045), 4)
    words(f, "sign_white", "DO NOT", 0.15, 0.07, layer=4)
    words(f, "sign_white", "ENTER", -0.15, 0.07, layer=4)


@sign("na-sign-wrong-way", "Wrong way", "A red rectangle reading WRONG WAY in white: you are going against the traffic; turn back.", "1971")
def wrong_way(m):
    w, h = 36 * IN, 24 * IN
    f = plate_sign(m, w, h, border="sign_white", fill="sign_red", b=0.02)
    words(f, "sign_white", "WRONG", 0.12, 0.15, stroke=0.026)
    words(f, "sign_white", "WAY", -0.12, 0.15, stroke=0.026)


def one_way(right):
    k = 1 if right else -1
    side = "right" if right else "left"

    @sign(f"na-sign-one-way-{side}", f"One way, to the {side}", f"A long black plate with a white arrow pointing {side}, ONE WAY on it: traffic on this street goes {side} only.", "1971")
    def build(m):
        w, h = 36 * IN, 12 * IN
        f = plate_sign(m, w, h, border="sign_white", fill="sign_black", b=0.012)
        x0, x1 = sorted((-k * 0.37, k * 0.22))
        f.plate("sign_white", rect(x0, -0.07, x1, 0.07), 3)
        f.plate("sign_white", [(k * 0.22, -0.125), (k * 0.22, 0.125), (k * 0.4, 0.0)], 3)
        f.text("sign_black", "ONE WAY", 0.075, 4, x=-k * 0.07, stroke=0.013, gap=0.3)
    return build


one_way(False)
one_way(True)


def no_turn(right):
    side = "right" if right else "left"

    @sign(f"na-sign-no-{side}-turn", f"No {side} turn", f"A white square with a black arrow turning {side}, struck through in a red ring: no {side} turn here.", "1971")
    def build(m):
        s = 24 * IN
        f = plate_sign(m, s, s, b=0.01)
        turn_arrow(f, "sign_black", 3, right)
        prohibit(f)
    return build


no_turn(False)
no_turn(True)


@sign("na-sign-no-u-turn", "No U-turn", "A white square with a black U-shaped arrow, struck through in a red ring: no turning back here.", "1971")
def no_u_turn(m):
    s = 24 * IN
    f = plate_sign(m, s, s, b=0.01)
    w = 0.06
    f.plate("sign_black", rect(0.07 - w / 2, -0.19, 0.07 + w / 2, 0.05), 3)
    f.ring("sign_black", 0.07 + w / 2, 0.07 - w / 2, 3, a0=0.0, a1=180.0, seg=20, cy=0.05)
    f.arrow("sign_black", -0.07, 0.06, -0.07, -0.2, w, 0.1, 3)
    prohibit(f)


@sign("na-sign-keep-right", "Keep right", "A white plate with a black island and an arrow passing to its right: keep to the right of the island or median ahead.", "1971")
def keep_right(m):
    w, h = 24 * IN, 30 * IN
    f = plate_sign(m, w, h, b=0.012)
    f.plate("sign_black", rect(-0.17, -0.25, -0.06, 0.12), 3)
    f.plate("sign_black", shift(ngon(0.055, 16), -0.115, 0.12), 3)
    f.plate("sign_black", bar(-0.02, 0.27, 0.11, 0.12, 0.06), 3)
    f.arrow("sign_black", 0.11, 0.15, 0.11, -0.27, 0.06, 0.12, 3)


@sign("na-sign-no-parking", "No parking", "A white square with a black P, struck through in a red ring: no parking at any time.", "1971")
def no_parking(m):
    s = 24 * IN
    f = plate_sign(m, s, s, b=0.01)
    f.text("sign_black", "P", 0.3, 3, stroke=0.06)
    prohibit(f)


@sign("na-sign-no-parking-any-time", "No parking any time", "A small white plate reading NO PARKING ANY TIME in red: no parking on this side of the street, day or night.", "1971")
def no_parking_any_time(m):
    w, h = 12 * IN, 18 * IN
    f = plate_sign(m, w, h, border="sign_red", fill="sign_white", b=0.008)
    for text, y in (("NO", 0.15), ("PARKING", 0.05), ("ANY", -0.05), ("TIME", -0.15)):
        words(f, "sign_red", text, y, 0.065, width=w - 0.05)


@sign("na-sign-accessible-parking", "Reserved parking for disabled people", "A small white plate with the blue wheelchair symbol and RESERVED PARKING in green: a parking space kept for disabled drivers.", "1985")
def accessible_parking(m):
    w, h = 12 * IN, 18 * IN
    f = plate_sign(m, w, h, border="sign_green", fill="sign_white", b=0.008)
    f.plate("sign_blue", rect(-0.09, 0.0, 0.09, 0.19), 3)
    wheelchair(f, "sign_white", 4, 0.0, 0.09, 0.75)
    words(f, "sign_green", "RESERVED", -0.07, 0.05, width=w - 0.05)
    words(f, "sign_green", "PARKING", -0.15, 0.05, width=w - 0.05)


@sign("na-sign-no-turn-on-red", "No turn on red (North America)", "A white plate reading NO TURN ON RED in black: here you may not turn while the signal shows red, though elsewhere you may after stopping.", "1971")
def no_turn_on_red(m):
    w, h = 24 * IN, 30 * IN
    f = plate_sign(m, w, h, b=0.012)
    for text, y in (("NO", 0.22), ("TURN", 0.07), ("ON", -0.08), ("RED", -0.23)):
        words(f, "sign_black", text, y, 0.11, width=w - 0.08)


@sign("na-sign-bike-lane", "Bike lane", "A white plate with a bicycle over BIKE LANE in black: the lane beside it is for cycles.", "1975")
def bike_lane(m):
    w, h = 24 * IN, 30 * IN
    f = plate_sign(m, w, h, b=0.012)
    cyclist(f, "sign_black", 3, 0.0, 0.12, 1.2)
    words(f, "sign_black", "BIKE", -0.13, 0.09, width=w - 0.1)
    words(f, "sign_black", "LANE", -0.26, 0.09, width=w - 0.1)


@sign("na-sign-road-closed", "Road closed (North America)", "A wide white plate reading ROAD CLOSED in black: no way through for traffic.", "1971")
def road_closed(m):
    w, h = 48 * IN, 30 * IN
    f = plate_sign(m, w, h, b=0.02)
    words(f, "sign_black", "ROAD", 0.15, 0.2, stroke=0.035)
    words(f, "sign_black", "CLOSED", -0.15, 0.2, stroke=0.035)


@sign("na-sign-do-not-pass", "Do not pass", "A white plate reading DO NOT PASS in black: no overtaking from here.", "1971")
def do_not_pass(m):
    w, h = 24 * IN, 30 * IN
    f = plate_sign(m, w, h, b=0.012)
    words(f, "sign_black", "DO", 0.2, 0.13, width=w - 0.1)
    words(f, "sign_black", "NOT", 0.0, 0.13, width=w - 0.1)
    words(f, "sign_black", "PASS", -0.2, 0.13, width=w - 0.1)


# ---------------------------------------------------------------- warnings

@sign("na-sign-turn-right", "Sharp turn to the right", "A yellow diamond with a black arrow turning square to the right: a sharp turn ahead.", "1971")
def turn_right(m):
    turn_arrow(warning(m), "sign_black", 3, True, s=1.3)


@sign("na-sign-curve-right", "Curve to the right", "A yellow diamond with a black arrow bending to the right: a curve ahead.", "1971")
def curve_right(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.12, -0.3, -0.04, -0.03), 3)
    f.ring("sign_black", 0.19, 0.11, 3, a0=90.0, a1=180.0, seg=20, cx=0.07, cy=-0.03)
    f.arrow("sign_black", 0.06, 0.12, 0.27, 0.12, 0.08, 0.13, 3)


@sign("na-sign-winding-road", "Winding road", "A yellow diamond with a black arrow snaking up it: a series of bends ahead.", "1971")
def winding_road(m):
    f = warning(m)
    pts = [(-0.04, -0.3), (0.08, -0.17), (-0.08, -0.03), (0.07, 0.1)]
    for a, b in zip(pts, pts[1:]):
        f.plate("sign_black", bar(*a, *b, 0.065), 3)
        f.plate("sign_black", shift(ngon(0.0325, 10), *b), 3)
    f.arrow("sign_black", 0.07, 0.1, -0.03, 0.3, 0.065, 0.12, 3)


@sign("na-sign-crossroad", "Crossroads ahead", "A yellow diamond with a black cross: a junction with a crossing road ahead.", "1971")
def crossroad(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.045, -0.3, 0.045, 0.3), 3)
    f.plate("sign_black", rect(-0.3, -0.045, 0.3, 0.045), 3)


@sign("na-sign-side-road", "Side road ahead", "A yellow diamond with a black road and a side road joining from the right.", "1971")
def side_road(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.045, -0.3, 0.045, 0.3), 3)
    f.plate("sign_black", rect(0.0, 0.0, 0.28, 0.09), 3)


@sign("na-sign-t-junction", "T junction ahead", "A yellow diamond with a black T: the road ends at a crossing road ahead.", "1971")
def t_junction(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.3, 0.08, 0.3, 0.17), 3)
    f.plate("sign_black", rect(-0.045, -0.3, 0.045, 0.1), 3)


def ahead(f):
    f.arrow("sign_black", 0.0, -0.32, 0.0, 0.0, 0.07, 0.12, 3)


@sign("na-sign-stop-ahead", "Stop ahead", "A yellow diamond with a black arrow up to a red octagon: a stop sign ahead.", "1971")
def stop_ahead(m):
    f = warning(m)
    ahead(f)
    f.plate("sign_white", shift(octagon(0.2), 0.0, 0.14), 3)
    f.plate("sign_red", shift(octagon(0.18), 0.0, 0.14), 4)


@sign("na-sign-yield-ahead", "Yield ahead", "A yellow diamond with a black arrow up to a red and white triangle: a yield sign ahead.", "1971")
def yield_ahead(m):
    f = warning(m)
    ahead(f)
    f.plate("sign_red", shift(triangle(0.24, up=False), 0.0, 0.13), 3)
    f.plate("sign_white", shift(triangle(0.12, up=False), 0.0, 0.13), 4)


@sign("na-sign-signal-ahead", "Signals ahead (North America)", "A yellow diamond with a black signal head of red, yellow and green lamps: traffic signals ahead.", "1971")
def signal_ahead(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.08, -0.22, 0.08, 0.22), 3)
    for y, mat in ((0.13, "sign_red"), (0.0, "sign_yellow"), (-0.13, "sign_green")):
        f.plate(mat, shift(ngon(0.05, 16), 0.0, y), 4)


@sign("na-sign-lane-ends", "Lane ends", "A yellow diamond with two lane lines, the right one turning in: the right lane ends ahead; merge left.", "1971")
def lane_ends(m):
    f = warning(m)
    f.plate("sign_black", rect(-0.15, -0.3, -0.08, 0.3), 3)
    f.plate("sign_black", rect(0.08, -0.3, 0.15, -0.04), 3)
    f.plate("sign_black", bar(0.115, -0.06, -0.03, 0.22, 0.07), 3)


@sign("na-sign-merge", "Merge", "A yellow diamond with a black arrow and a road joining it from the right: traffic merges ahead.", "1971")
def merge(m):
    f = warning(m)
    f.arrow("sign_black", -0.03, -0.3, -0.03, 0.3, 0.075, 0.13, 3)
    f.plate("sign_black", bar(0.2, -0.28, -0.01, 0.04, 0.06), 3)


@sign("na-sign-divided-highway", "Divided highway ahead", "A yellow diamond with a road dividing round a black median: a divided highway begins ahead.", "1971")
def divided_highway(m):
    f = warning(m)
    for k in (-1, 1):
        pts = [(k * 0.05, -0.3), (k * 0.05, -0.15), (k * 0.17, 0.0), (k * 0.17, 0.3)]
        for a, b in zip(pts, pts[1:]):
            f.plate("sign_black", bar(*a, *b, 0.05), 3)
    f.plate("sign_black", [(0.0, -0.08), (0.07, 0.03), (0.07, 0.28), (-0.07, 0.28), (-0.07, 0.03)], 3)


@sign("na-sign-pedestrian-crossing", "Pedestrian crossing (North America)", "A fluorescent yellow-green diamond with a person walking: people cross the road here.", "1994")
def pedestrian_crossing(m):
    walker(warning(m, "na_sign_fyg"), "sign_black", 3, 0.0, 0.0, 1.5)


@sign("na-sign-bicycle-crossing", "Cycles crossing", "A fluorescent yellow-green diamond with a cyclist: cycles cross or join the road ahead.", "1994")
def bicycle_crossing(m):
    cyclist(warning(m, "na_sign_fyg"), "sign_black", 3, 0.0, -0.02, 1.4)


@sign("na-sign-deer-crossing", "Deer crossing", "A yellow diamond with a leaping deer: deer cross the road along here.", "1971")
def deer_crossing(m):
    f = warning(m)
    k = "sign_black"
    f.plate(k, bar(-0.15, 0.0, 0.11, 0.06, 0.1), 3)                 # body
    f.plate(k, bar(0.1, 0.05, 0.17, 0.17, 0.05), 3)                 # neck
    f.plate(k, [(0.15, 0.15), (0.24, 0.17), (0.23, 0.21), (0.16, 0.22)], 3)  # head
    for a, b in (((0.18, 0.21), (0.14, 0.3)), ((0.2, 0.21), (0.24, 0.3)), ((0.15, 0.27), (0.11, 0.28))):
        f.plate(k, bar(*a, *b, 0.018), 3)                            # antlers
    for a, b in (((0.08, 0.02), (0.21, -0.1)), ((0.06, 0.02), (0.15, -0.15)),
                 ((-0.12, -0.01), (-0.25, -0.09)), ((-0.12, -0.01), (-0.17, -0.17))):
        f.plate(k, bar(*a, *b, 0.03), 3)                             # legs
    f.plate(k, bar(-0.19, 0.0, -0.23, 0.05, 0.03), 3)               # tail


@sign("na-sign-railroad-advance", "Railroad crossing ahead", "A round yellow sign with a black X between two Rs: a level crossing ahead.", "1971")
def railroad_advance(m):
    d = 36 * IN
    f = posted(m, ngon(d / 2, 32), d / 2)
    f.plate("sign_black", ngon(d / 2, 32), 1)
    f.plate("sign_yellow", ngon(d / 2 - BORDER, 32), 2)
    e = 0.27
    f.plate("sign_black", bar(-e, e, e, -e, 0.05), 3)
    f.plate("sign_black", bar(-e, -e, e, e, 0.05), 3)
    for x in (-0.25, 0.25):
        f.text("sign_black", "R", 0.16, 3, x=x, stroke=0.03)


@sign("na-sign-dead-end", "Dead end", "A yellow diamond reading DEAD END in black: the road ahead leads nowhere further.", "1971")
def dead_end(m):
    f = warning(m)
    words(f, "sign_black", "DEAD", 0.08, 0.11, stroke=0.02)
    words(f, "sign_black", "END", -0.08, 0.11, stroke=0.02)


@sign("na-sign-slippery-road", "Slippery when wet", "A yellow diamond with a car and its swerving tyre tracks: the road ahead is slippery when wet.", "1971")
def slippery_road(m):
    f = warning(m)
    k = "sign_black"
    f.plate(k, rect(-0.12, 0.04, 0.12, 0.13), 3)
    f.plate(k, [(-0.07, 0.13), (0.07, 0.13), (0.05, 0.2), (-0.05, 0.2)], 3)
    for x in (-0.08, 0.08):
        f.plate(k, rect(x - 0.025, 0.0, x + 0.025, 0.04), 3)
        pts = [(x, -0.03), (x + 0.05, -0.1), (x - 0.03, -0.17), (x + 0.04, -0.26)]
        for a, b in zip(pts, pts[1:]):
            f.plate(k, bar(*a, *b, 0.022), 3)


@sign("na-sign-hill", "Steep hill", "A yellow diamond with a lorry on a black downhill wedge: a steep descent ahead.", "1971")
def hill(m):
    f = warning(m)
    k = "sign_black"
    f.plate(k, [(-0.26, -0.02), (0.26, -0.2), (-0.26, -0.2)], 3)
    a = -math.degrees(math.atan2(0.18, 0.52))
    ox, oy = -0.04, -0.02 - 0.18 * (0.22 / 0.52) + 0.03
    f.plate(k, shift(rotate(rect(-0.13, 0.02, 0.09, 0.13), a), ox, oy), 3)
    f.plate(k, shift(rotate(rect(0.1, 0.02, 0.17, 0.1), a), ox, oy), 3)


@sign("na-sign-school-zone", "School zone", "A fluorescent yellow-green pentagon with two children walking: a school ahead; watch for children.", "1994")
def school_zone(m):
    w = 36 * IN
    h = 36 * IN
    sh = 0.08
    outline = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, sh), (0.0, h / 2), (-w / 2, sh)]
    f = posted(m, outline, h / 2)
    f.plate("sign_black", outline, 1)
    b = BORDER
    f.plate("na_sign_fyg", [(-w / 2 + b, -h / 2 + b), (w / 2 - b, -h / 2 + b), (w / 2 - b, sh - b * 0.4), (0.0, h / 2 - b * 1.4),
                            (-w / 2 + b, sh - b * 0.4)], 2)
    walker(f, "sign_black", 3, -0.11, -0.08, 1.15)
    walker(f, "sign_black", 3, 0.12, -0.11, 0.95)


# ---------------------------------------------------------------- guide signs

@sign("na-sign-street-name", "Street name signs", "Two green street-name blades crossed at the top of a post, one for each street at the corner, the names drawn as white bars.", "1950")
def street_name(m):
    top = 3.0
    mount(m, top)
    L, H, T = 0.9, 0.2, 0.02
    y0 = top - 0.02 - H
    # One blade across the street the post faces, one along it, the second just above the first.
    for k, along in ((0, "x"), (1, "z")):
        yb = y0 + k * (H + 0.02)
        if along == "x":
            m.box("sign_green", -L / 2, L / 2, yb, yb + H, -T / 2, T / 2)
            for sz in (-1, 1):
                z0, z1 = sorted((sz * T / 2, sz * (T / 2 + LAYER)))
                for a, b in ((yb + H - 0.02, yb + H - 0.01), (yb + 0.01, yb + 0.02)):
                    m.box("sign_white", -L / 2 + 0.01, L / 2 - 0.01, a, b, z0, z1)
                m.box("sign_white", -0.3, 0.3, yb + 0.07, yb + 0.13, z0, z1)
        else:
            m.box("sign_green", -T / 2, T / 2, yb, yb + H, -L / 2, L / 2)
            for sx in (-1, 1):
                x0, x1 = sorted((sx * T / 2, sx * (T / 2 + LAYER)))
                for a, b in ((yb + H - 0.02, yb + H - 0.01), (yb + 0.01, yb + 0.02)):
                    m.box("sign_white", x0, x1, a, b, -L / 2 + 0.01, L / 2 - 0.01)
                m.box("sign_white", x0, x1, yb + 0.07, yb + 0.13, -0.25, 0.25)
    m.box("steel", -0.04, 0.04, y0 - 0.03, y0, -0.04, 0.04)


@sign("na-sign-crossbuck", "Railroad crossbuck", "Two white blades crossed in an X, reading RAILROAD and CROSSING: a level crossing; give way to trains.", "1935")
def crossbuck(m):
    L, H = 48 * IN, 9 * IN
    reach = (L / 2 + H / 2) / math.sqrt(2)
    cy = CLEARANCE + reach
    mount(m, cy + 0.15)
    clamps(m, cy - 0.12, cy + 0.12)
    blade = rect(-L / 2, -H / 2, L / 2, H / 2)
    for k, (angle, a, b) in enumerate(((45.0, "RAIL", "ROAD"), (-45.0, "CROS", "SING"))):
        outline = rotate(blade, angle)
        z1 = -k * 0.004
        back_at(m, cy, outline, z1 - PLATE, z1)
        base = 3 * k
        f = Face(m, cy)
        f.plate("sign_black", outline, base + 1)
        f.plate("sign_white", rotate(rect(-L / 2 + 0.012, -H / 2 + 0.012, L / 2 - 0.012, H / 2 - 0.012), angle), base + 2)
        for word, at in ((a, -0.36), (b, 0.36)):
            TurnedFace(m, cy, angle).text("sign_black", word, 0.1, base + 3, x=at, stroke=0.018)


@sign("na-sign-bike-route", "Bike route", "A green plate with a white cycle over BIKE ROUTE: a signed route for cycles.", "1975")
def bike_route(m):
    w, h = 24 * IN, 18 * IN
    f = plate_sign(m, w, h, border="sign_white", fill="sign_green", b=0.012)
    cyclist(f, "sign_white", 3, 0.0, 0.07, 1.05)
    words(f, "sign_white", "BIKE ROUTE", -0.15, 0.06, width=w - 0.08)


@sign("na-sign-hospital", "Hospital", "A blue square with a white H: a hospital nearby, with an emergency department.", "1971")
def hospital(m):
    s = 24 * IN
    f = plate_sign(m, s, s, border="sign_white", fill="sign_blue", b=0.015)
    f.text("sign_white", "H", 0.36, 3, stroke=0.075)


# ---------------------------------------------------------------- Canada

CA_LIMITS = (30, 40, 50, 60, 70, 80, 90, 100, 110, 120)


def ca_speed_limit(limit):
    @sign(f"na-ca-speed-limit-{limit}", f"Speed limit {limit} km/h (Canada)",
          f"A white plate reading MAXIMUM {limit} km/h: no faster than {limit} kilometres an hour from here, as signed in Canada.", "1977")
    def build(m):
        w, h = 0.6, 0.75
        f = plate_sign(m, w, h, b=0.02)
        words(f, "sign_black", "MAXIMUM", 0.25, 0.07, width=w - 0.08)
        digits = str(limit)
        f.text("sign_black", digits, 0.25 if len(digits) < 3 else 0.21, 3, y=0.0, stroke=0.045 if len(digits) < 3 else 0.04,
               gap=0.3 if len(digits) < 3 else 0.22)
        f.text("sign_black", "km/h", 0.1, 3, y=-0.24, stroke=0.011, gap=0.3)
    return build


for _limit in CA_LIMITS:
    ca_speed_limit(_limit)
