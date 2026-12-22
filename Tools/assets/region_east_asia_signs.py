"""Road signs of core.region-east-asia (#969): the Japanese and Chinese sets.

A helper module of region_east_asia.py. Japan's signs: the speed limits in
blue figures in a red ring, the inverted red triangle of 止まれ (stop), 徐行
(slow), the blue square of a pedestrian crossing and the yellow diamonds that
warn. China's (also read in Taiwan): the red octagon of 停 (stop), the
inverted triangle of 让 (give way), yellow warning triangles bordered in
black, no horn and the pedestrian crossing.

Characters are drawn as strokes, as europe_signs.py draws STOP: each glyph a
list of polylines in a unit box, laid as flat bars. No font, no texture.
The shapes and plates come from europe_signs.py (Face, mount, the 600 mm
and 900 mm sizes), unchanged, so its own pack's bytes do not move.
"""

import math

from europe_signs import (CLEARANCE, DISC, TRIANGLE, R, Face, bar, circle, clamps, disc_sign, mirrored, mount, octagon,  # noqa: F401
                          rect, rotate, shift, triangle, triangle_sign, walker)

SIGNS = []


def sign(id, name, description, countries):
    def wrap(fn):
        SIGNS.append(dict(
            id=id, name=name, description=description, type="prop", zones=[], storeys=1,
            households=0, jobs=0, visitors=0, basement_levels=0, depth_m=0.8, footing=(0.3, 0.3), centred=True,
            icon="signpost", props_menu=False, countries=list(countries), available="1960", transport=None, build=fn))
        return fn
    return wrap


# ---------------------------------------------------------------- stroke glyphs
# Each character is a list of strokes; a stroke is a polyline in a unit box,
# x from 0 (left) to 1, y from 0 (bottom) to 1, as the character is written.

KANJI = {
    "止": [[(0.5, 0.95), (0.5, 0.08)], [(0.5, 0.55), (0.86, 0.55)], [(0.2, 0.6), (0.2, 0.08)], [(0.04, 0.08), (0.96, 0.08)]],
    "ま": [[(0.12, 0.8), (0.88, 0.8)], [(0.2, 0.58), (0.8, 0.58)], [(0.52, 0.96), (0.52, 0.26)],
          [(0.52, 0.26), (0.3, 0.12), (0.26, 0.24), (0.48, 0.32), (0.7, 0.2), (0.88, 0.08)]],
    "れ": [[(0.26, 0.96), (0.26, 0.04)], [(0.04, 0.64), (0.36, 0.64), (0.06, 0.2)],
          [(0.26, 0.42), (0.56, 0.7), (0.62, 0.2), (0.74, 0.12), (0.96, 0.3)]],
    "徐": [[(0.26, 0.96), (0.08, 0.78)], [(0.28, 0.72), (0.04, 0.5)], [(0.17, 0.62), (0.17, 0.04)],
          [(0.66, 0.97), (0.38, 0.66)], [(0.66, 0.97), (0.96, 0.66)], [(0.48, 0.62), (0.86, 0.62)], [(0.42, 0.45), (0.92, 0.45)],
          [(0.67, 0.62), (0.67, 0.04)], [(0.56, 0.34), (0.42, 0.14)], [(0.8, 0.34), (0.94, 0.14)]],
    "行": [[(0.26, 0.96), (0.08, 0.78)], [(0.28, 0.72), (0.04, 0.5)], [(0.17, 0.62), (0.17, 0.04)],
          [(0.46, 0.86), (0.92, 0.86)], [(0.4, 0.6), (0.96, 0.6)], [(0.76, 0.6), (0.76, 0.04), (0.64, 0.12)]],
    "停": [[(0.26, 0.96), (0.04, 0.6)], [(0.16, 0.76), (0.16, 0.04)],
          [(0.65, 0.98), (0.65, 0.9)], [(0.34, 0.88), (0.96, 0.88)],
          [(0.48, 0.8), (0.82, 0.8), (0.82, 0.67), (0.48, 0.67), (0.48, 0.8)],
          [(0.36, 0.47), (0.36, 0.58), (0.94, 0.58), (0.94, 0.47)], [(0.42, 0.4), (0.88, 0.4)],
          [(0.65, 0.4), (0.65, 0.04), (0.56, 0.1)]],
    "让": [[(0.1, 0.92), (0.2, 0.82)], [(0.04, 0.62), (0.18, 0.62), (0.18, 0.12), (0.3, 0.24)],
          [(0.63, 0.96), (0.63, 0.08)], [(0.63, 0.52), (0.92, 0.52)], [(0.36, 0.08), (0.98, 0.08)]],
}


def kanji(f, mat, chars, size, layer, x=0.0, y=0.0, stroke=None, gap=0.12, vertical=False):
    """Characters centred on (x, y), size high and wide, from their strokes. They are drawn
    mirrored in glTF X, since the game mirrors it (AssetModels.cs), so they read the right
    way round on the road: x here is to the reader's right."""
    f = mirrored(f)
    t = stroke or size * 0.11
    step = size * (1 + gap)
    n = len(chars)
    for i, ch in enumerate(chars):
        if vertical:
            cx, cy = x, y + step * ((n - 1) / 2 - i)
        else:
            cx, cy = x + step * (i - (n - 1) / 2), y
        x0, y0 = cx - size / 2, cy - size / 2
        for line in KANJI[ch]:
            for (ax, ay), (bx, by) in zip(line, line[1:]):
                f.plate(mat, bar(x0 + ax * size, y0 + ay * size, x0 + bx * size, y0 + by * size, t), layer)
            for px, py in line[1:-1]:   # a round joint at each bend
                f.plate(mat, shift(circle(t / 2), x0 + px * size, y0 + py * size), layer)


# ---------------------------------------------------------------- shapes

def square_face(m, side=DISC):
    cy = CLEARANCE + side / 2
    mount(m, CLEARANCE + side)
    clamps(m, cy - side * 0.3, cy + side * 0.3)
    f = Face(m, cy)
    f.back(rect(-side / 2, -side / 2, side / 2, side / 2))
    return f


def diamond_face(m):
    """A yellow diamond bordered in black, a corner up: Japan's warning sign."""
    side = DISC / math.sqrt(2)
    cy = CLEARANCE + DISC / 2
    mount(m, CLEARANCE + DISC)
    clamps(m, cy - DISC * 0.25, cy + DISC * 0.25)
    f = Face(m, cy)
    f.back(rotate(rect(-side / 2, -side / 2, side / 2, side / 2), 45))
    f.plate("sign_black", rotate(rect(-side / 2, -side / 2, side / 2, side / 2), 45), 1)
    inner = side / 2 - 0.025
    f.plate("sign_yellow", rotate(rect(-inner, -inner, inner, inner), 45), 2)
    return f


def yellow_triangle(m):
    """China's warning: a yellow triangle, point up, bordered in black."""
    f = triangle_sign(m)
    f.plate("sign_black", triangle(TRIANGLE), 1)
    f.plate("sign_yellow", triangle(TRIANGLE - 0.1), 2)
    return f


def red_down_triangle(m, fill="sign_red", border="sign_white"):
    f = triangle_sign(m, up=False)
    f.plate(border, triangle(TRIANGLE, up=False), 1)
    f.plate(fill, triangle(TRIANGLE - 0.06, up=False), 2)
    return f


# ---------------------------------------------------------------- Japan

def jp_speed_limit(limit):
    @sign(f"jp-speed-limit-{limit}", f"Speed limit {limit} km/h (Japan)",
          f"Japan's speed limit: {limit} in blue figures inside a red ring on white; no faster than {limit} km/h from here.", ["JP"])
    def build(m):
        f = disc_sign(m)
        f.plate("sign_red", circle(R), 1)
        f.plate("sign_white", circle(R * 0.80), 2)
        digits = str(limit)
        # Mirrored in glTF X like the characters (kanji below), so the figures read the right way in the game.
        mirrored(f).text("sign_blue", digits, 0.24 if len(digits) < 3 else 0.2, 3, stroke=0.04 if len(digits) < 3 else 0.034,
               gap=0.32 if len(digits) < 3 else 0.22)
    return build


JP_LIMITS = (20, 30, 40, 50, 60, 70, 80, 100, 120)
for _limit in JP_LIMITS:
    jp_speed_limit(_limit)


@sign("jp-stop", "Stop (Japan)", "Japan's stop sign: an inverted red triangle with 止まれ in white; stop at the line, then give way.", ["JP"])
def jp_stop(m):
    f = red_down_triangle(m)
    kanji(f, "sign_white", "止まれ", 0.13, 3, y=0.09, stroke=0.018, gap=0.1)


@sign("jp-slow", "Slow (Japan)", "Japan's sign 徐行: an inverted red triangle with the characters in white; go slowly enough to stop at once.", ["JP"])
def jp_slow(m):
    f = red_down_triangle(m)
    kanji(f, "sign_white", "徐行", 0.15, 3, y=0.09, stroke=0.018, gap=0.14)


@sign("jp-crossing", "Pedestrian crossing (Japan)",
      "A blue square with a white triangle and a walker over the stripes: a pedestrian crossing.", ["JP"])
def jp_crossing(m):
    f = square_face(m)
    f.plate("sign_white", rect(-DISC / 2, -DISC / 2, DISC / 2, DISC / 2), 1)
    f.plate("sign_blue", rect(-DISC / 2 + 0.02, -DISC / 2 + 0.02, DISC / 2 - 0.02, DISC / 2 - 0.02), 2)
    f.plate("sign_white", triangle(0.46), 3)
    f.plate("sign_blue", triangle(0.38), 4)
    walker(f, "sign_black", 5, y=-0.02, s=0.8)
    for x in (-0.12, -0.04, 0.04, 0.12):
        f.plate("sign_white", rect(x - 0.025, -0.25, x + 0.025, -0.2), 3)


@sign("jp-warning-crossroads", "Crossroads ahead (Japan)", "A yellow diamond with a black cross: a crossroads ahead.", ["JP"])
def jp_warning_crossroads(m):
    f = diamond_face(m)
    f.plate("sign_black", rect(-0.03, -0.17, 0.03, 0.17), 3)
    f.plate("sign_black", rect(-0.17, -0.03, 0.17, 0.03), 3)


@sign("jp-warning-bend", "Bend ahead (Japan)", "A yellow diamond with a black arrow bending to the right: a bend ahead.", ["JP"])
def jp_warning_bend(m):
    f = diamond_face(m)
    f = mirrored(f)   # drawn mirrored in glTF X: the game mirrors it, so the bend turns right on the road
    f.plate("sign_black", rect(-0.08, -0.17, -0.03, -0.02), 3)
    f.ring("sign_black", 0.115, 0.065, 3, a0=90.0, a1=180.0, seg=24, cx=0.035, cy=-0.02)
    f.arrow("sign_black", 0.03, 0.07, 0.15, 0.07, 0.05, 0.08, 3)


@sign("jp-warning-pedestrians", "Pedestrians (Japan)", "A yellow diamond with a black walker: people on or crossing the road ahead.", ["JP"])
def jp_warning_pedestrians(m):
    f = diamond_face(m)
    walker(f, "sign_black", 3, s=0.9)


# ---------------------------------------------------------------- China (and Taiwan)

@sign("cn-stop", "Stop (China)", "The red octagon with 停 in white: stop at the line, then give way.", ["CN", "TW", "HK", "MO"])
def cn_stop(m):
    cy = CLEARANCE + DISC / 2
    mount(m, CLEARANCE + DISC)
    clamps(m, cy - DISC * 0.3, cy + DISC * 0.3)
    f = Face(m, cy)
    f.back(octagon(DISC))
    f.plate("sign_white", octagon(DISC), 1)
    f.plate("sign_red", octagon(DISC - 0.03), 2)
    kanji(f, "sign_white", "停", 0.3, 3, stroke=0.034)


@sign("cn-give-way", "Give way (China)", "An inverted triangle bordered in red with 让 in black: slow down and give way.", ["CN", "TW", "HK", "MO"])
def cn_give_way(m):
    f = triangle_sign(m, up=False)
    f.plate("sign_red", triangle(TRIANGLE, up=False), 1)
    f.plate("sign_white", triangle(TRIANGLE - 0.2, up=False), 2)
    kanji(f, "sign_black", "让", 0.2, 3, y=0.06, stroke=0.026)


@sign("cn-warning-crossroads", "Crossroads ahead (China)", "A yellow triangle bordered in black with a black cross: a crossroads ahead.", ["CN", "TW"])
def cn_warning_crossroads(m):
    f = yellow_triangle(m)
    f.plate("sign_black", rect(-0.03, -0.18, 0.03, 0.16), 3)
    f.plate("sign_black", rect(-0.16, -0.06, 0.16, 0.0), 3)


@sign("cn-warning-bend", "Bend ahead (China)", "A yellow triangle with a black arrow bending to the right: a bend ahead.", ["CN", "TW"])
def cn_warning_bend(m):
    f = yellow_triangle(m)
    f = mirrored(f)   # drawn mirrored in glTF X: the game mirrors it, so the bend turns right on the road
    f.plate("sign_black", rect(-0.07, -0.17, -0.02, -0.02), 3)
    f.ring("sign_black", 0.115, 0.065, 3, a0=90.0, a1=180.0, seg=24, cx=0.045, cy=-0.02)
    f.arrow("sign_black", 0.04, 0.07, 0.15, 0.07, 0.05, 0.08, 3)


@sign("cn-warning-pedestrians", "Pedestrians (China)", "A yellow triangle with a black walker: people on or crossing the road ahead.", ["CN", "TW"])
def cn_warning_pedestrians(m):
    f = yellow_triangle(m)
    walker(f, "sign_black", 3, y=-0.04, s=0.85)


@sign("cn-warning-signals", "Traffic signals ahead (China)", "A yellow triangle with a black signal head of three lamps: traffic lights ahead.", ["CN", "TW"])
def cn_warning_signals(m):
    f = yellow_triangle(m)
    f.plate("sign_black", rect(-0.06, -0.2, 0.06, 0.12), 3)
    for i, mat in enumerate(("sign_red", "sign_yellow", "sign_green")):
        f.plate(mat, shift(circle(0.035), 0.0, 0.07 - i * 0.09), 4)


@sign("cn-no-horn", "No horn (China)", "A horn struck through in a red ring: no sounding of horns here.", ["CN", "TW"])
def cn_no_horn(m):
    f = disc_sign(m)
    f.plate("sign_red", circle(R), 1)
    f.plate("sign_white", circle(R * 0.80), 2)
    f.plate("sign_black", rect(-0.14, -0.04, -0.06, 0.04), 3)
    f.plate("sign_black", [(-0.06, -0.04), (0.1, -0.12), (0.1, 0.12), (-0.06, 0.04)], 3)
    f.plate("sign_red", bar(-0.17, 0.17, 0.17, -0.17, 0.05), 4)


@sign("cn-crossing", "Pedestrian crossing (China)", "A blue square with a white walker over the stripes of a crossing.", ["CN", "TW"])
def cn_crossing(m):
    f = square_face(m)
    f.plate("sign_blue", rect(-DISC / 2, -DISC / 2, DISC / 2, DISC / 2), 1)
    walker(f, "sign_white", 2, y=0.04, s=0.9)
    for x in (-0.18, -0.09, 0.0, 0.09, 0.18):
        f.plate("sign_white", rect(x - 0.03, -0.22, x + 0.03, -0.14), 2)
