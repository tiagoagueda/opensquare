"""The glyphs of the game's interface (issue #469): one small flat drawing for each icon.

Used by render_pictures.py, which renders each one in Blender at 16, 24 and 32
pixels into core.pictures (pictures/glyph/<name>.png and the 16/ and 24/
folders). Every glyph is drawn on a 24-unit canvas centred on the origin, y
up, by a canvas with these calls (render_pictures.Canvas):

    c.poly(points, colour)              a filled polygon
    c.disc(cx, cy, r, colour)           a filled circle
    c.ellipse(cx, cy, rx, ry, colour)
    c.stroke(points, width, colour, closed)   a line with round ends and joins
    c.arc(cx, cy, r, a0, a1, width, colour)   an arc, angles in degrees
    c.ring(cx, cy, r, width, colour)
    c.rect(x0, y0, x1, y1, colour, radius)
    c.bang(cx, cy, height, colour, width)     an exclamation mark

Shapes are light (INK, white, so the game tints them with the button's text
colour) with details cut in the rim colour; the few status glyphs whose
meaning is their colour (warning, critical, info, done, refused) carry it,
and the game draws those untinted (GlyphPictures.Coloured). The render adds
a dark rim round every glyph so it reads on any ground. Keep shapes bold:
strokes of 3 units are 2 pixels at 16.

Names are the words content and code use for icons (`trees`, `train-front`,
`os-bridge-arch`). A glyph registered with several names is rendered once,
under the first; the others are aliases the game resolves (GlyphPictures.Aliases),
so the list there and ALIASES here must agree (CorePicturesTests checks).

Original drawings, MIT like the rest of the repository. Plain Python: no
Blender here, and no main, so check_generated.py does not run it.
"""

import math

# The HUD's own tokens (Common.uss).
INK = 0xFFFFFF     # tinted by the game to the button's text colour
RIM = 0x0E171F
ACCENT = 0xF2B544
ON = 0x4FC3A1
INFO = 0x5AA9E6
DANGER = 0xE5604F

W = 3.0  # the usual stroke

GLYPHS = {}      # name -> builder
ALIASES = {}     # alias -> name
COLOURED = set()  # names drawn untinted


def glyph(*names, coloured=False):
    def register(fn):
        GLYPHS[names[0]] = fn
        for alias in names[1:]:
            ALIASES[alias] = names[0]
        if coloured:
            COLOURED.add(names[0])
        return fn
    return register


# ---------------------------------------------------------------- geometry

def circle_points(cx, cy, rx, ry, sides, start=90.0):
    return [(cx + rx * math.cos(math.radians(start + 360.0 * i / sides)),
             cy + ry * math.sin(math.radians(start + 360.0 * i / sides))) for i in range(sides)]


def rounded_rect(x0, y0, x1, y1, radius):
    if radius <= 0:
        return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    pts = []
    for cx, cy, a in ((x1 - radius, y0 + radius, -90), (x1 - radius, y1 - radius, 0),
                      (x0 + radius, y1 - radius, 90), (x0 + radius, y0 + radius, 180)):
        for i in range(7):
            t = math.radians(a + 15 * i)
            pts.append((cx + radius * math.cos(t), cy + radius * math.sin(t)))
    return pts


def rotated(points, degrees, about=(0, 0)):
    t = math.radians(degrees)
    co, si = math.cos(t), math.sin(t)
    return [(about[0] + (x - about[0]) * co - (y - about[1]) * si, about[1] + (x - about[0]) * si + (y - about[1]) * co)
            for x, y in points]


def moved(points, dx, dy):
    return [(x + dx, y + dy) for x, y in points]


def mirrored(points):
    """The points mirrored in x, in reverse order (to close a symmetric outline)."""
    return [(-x, y) for x, y in reversed(points)]


def arc_points(cx, cy, rx, ry, a0, a1, steps=None):
    steps = steps or max(6, int(abs(a1 - a0) / 8))
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / steps)),
             cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / steps))) for i in range(steps + 1)]


def arrow_head(c, tip, direction, size=4.2, colour=INK):
    """A filled arrowhead with its tip at `tip`, pointing along direction (degrees)."""
    t = math.radians(direction)
    back = (tip[0] - size * math.cos(t), tip[1] - size * math.sin(t))
    side = (-math.sin(t) * size * 0.85, math.cos(t) * size * 0.85)
    c.poly([tip, (back[0] + side[0], back[1] + side[1]), (back[0] - side[0], back[1] - side[1])], colour)


def arrow(c, a, b, width=W, head=5.4, colour=INK):
    """A line from a to b with a head at b."""
    d = math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))
    t = math.radians(d)
    end = (b[0] - head * 0.6 * math.cos(t), b[1] - head * 0.6 * math.sin(t))
    c.stroke([a, end], width, colour)
    arrow_head(c, b, d, head, colour)


def chevron(c, cx, cy, direction, size=7.5, width=3.4, colour=INK):
    """A chevron (an open arrowhead) centred on (cx, cy), pointing along direction."""
    pts = rotated([(-size / 2, size), (size / 2, 0), (-size / 2, -size)], direction)
    c.stroke(moved(pts, cx, cy), width, colour)


def dashes(c, points, dash, gap, width=W, colour=INK, closed=False):
    """A dashed line through the points."""
    pts = list(points) + ([points[0]] if closed else [])
    on, left = True, dash
    run = [pts[0]]
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        seg = math.hypot(x1 - x0, y1 - y0)
        pos = 0.0
        while seg - pos > left:
            pos += left
            p = (x0 + (x1 - x0) * pos / seg, y0 + (y1 - y0) * pos / seg)
            if on:
                run.append(p)
                c.stroke(run, width, colour)
            run = [p]
            on = not on
            left = dash if on else gap
        left -= seg - pos
        if on:
            run.append((x1, y1))
    if on and len(run) > 1:
        c.stroke(run, width, colour)


def plus_badge(c, cx, cy, r=2.6, colour=INK):
    c.disc(cx, cy, r + 1.6, RIM)
    c.stroke([(cx - r, cy), (cx + r, cy)], 2.4, colour)
    c.stroke([(cx, cy - r), (cx, cy + r)], 2.4, colour)


def cross_badge(c, cx, cy, r=2.2, colour=INK):
    c.disc(cx, cy, r + 2.0, RIM)
    c.stroke([(cx - r, cy - r), (cx + r, cy + r)], 2.4, colour)
    c.stroke([(cx - r, cy + r), (cx + r, cy - r)], 2.4, colour)


# ---------------------------------------------------------------- pieces used by several glyphs

def person(c, cx, cy, s=1.0, colour=INK):
    """A head and shoulders, about 18 units tall at s = 1, standing on cy - 9 s."""
    c.disc(cx, cy + 4.2 * s, 4.0 * s, colour)
    c.poly(arc_points(cx, cy - 9 * s, 7.6 * s, 8.4 * s, 0, 180, 24), colour)


def cloud_points(cx=0.0, cy=0.0, s=1.0):
    """A cloud's outline: a flat base and three bumps, about 20 wide and 12 high at s = 1."""
    pts = [(cx - 10 * s, cy - 6 * s + 0.2), (cx + 10 * s, cy - 6 * s + 0.2)]
    pts += arc_points(cx + 6.2 * s, cy - 1.6 * s, 4.4 * s, 4.4 * s, -90, 90, 10)
    pts += arc_points(cx + 0.6 * s, cy + 0.4 * s, 6.2 * s, 6.2 * s, 20, 165, 12)
    pts += arc_points(cx - 6.0 * s, cy - 1.6 * s, 4.4 * s, 4.4 * s, 90, 270, 10)
    return pts


def cloud(c, cx=0.0, cy=0.0, s=1.0, colour=INK):
    c.poly(cloud_points(cx, cy, s), colour)


def sun_rays(c, cx, cy, r0, r1, count=8, width=2.4, colour=INK, start=0.0):
    for k in range(count):
        a = math.radians(start + 360.0 * k / count)
        c.stroke([(cx + r0 * math.cos(a), cy + r0 * math.sin(a)), (cx + r1 * math.cos(a), cy + r1 * math.sin(a))], width, colour)


def crescent(c, cx, cy, r, colour=INK, bite=(0.55, 0.45), bite_r=0.85):
    """A crescent: a disc with a bite of a smaller disc taken out (no fill where the bite is)."""
    bx, by, br = cx + r * bite[0], cy + r * bite[1], r * bite_r
    outer = [p for p in circle_points(cx, cy, r, r, 96) if math.hypot(p[0] - bx, p[1] - by) > br]
    inner = [p for p in circle_points(bx, by, br, br, 96) if math.hypot(p[0] - cx, p[1] - cy) < r]
    # walk the outer arc from one horn to the other, then the bite's edge back
    def from_gap(points, centre):
        angles = sorted(points, key=lambda p: math.atan2(p[1] - centre[1], p[0] - centre[0]))
        gaps = [(math.atan2(b[1] - centre[1], b[0] - centre[0]) - math.atan2(a[1] - centre[1], a[0] - centre[0])) % (2 * math.pi)
                for a, b in zip(angles, angles[1:] + angles[:1])]
        k = gaps.index(max(gaps)) + 1
        return angles[k:] + angles[:k]
    outline = from_gap(outer, (cx, cy))
    bite_edge = from_gap(inner, (bx, by))
    c.poly(outline + list(reversed(bite_edge)), colour)


def drop_points(cx, cy, r):
    """A drop: a point at the top, round below; r is the round part's radius."""
    pts = [(cx, cy + r * 2.0)]
    pts += arc_points(cx, cy, r, r, 30, -210, 20)
    return pts


def heart_points(cx, cy, s=1.0):
    pts = []
    for i in range(40):
        t = 2 * math.pi * i / 40
        x = 16 * math.sin(t) ** 3
        y = 13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)
        pts.append((cx + x * 0.55 * s, cy + y * 0.55 * s))
    return pts


def wheel(c, cx, cy, r, colour=INK):
    c.disc(cx, cy, r + 1.0, RIM)
    c.disc(cx, cy, r, colour)


def house_points(x0, x1, y0, eave, ridge):
    return [(x0, y0), (x1, y0), (x1, eave), ((x0 + x1) / 2, ridge), (x0, eave)]


def gear(c, cx, cy, r_in, r_out, teeth, colour=INK, hole=None):
    pts = []
    step = 360.0 / teeth
    for k in range(teeth):
        a = k * step
        for r, d in ((r_in, -step * 0.36), (r_out, -step * 0.2), (r_out, step * 0.2), (r_in, step * 0.36)):
            pts.append((cx + r * math.cos(math.radians(a + d)), cy + r * math.sin(math.radians(a + d))))
    c.poly(pts, colour)
    if hole:
        c.disc(cx, cy, hole, RIM)


def bus_body(c, front=True):
    """A bus seen from the front."""
    c.rect(-7.6, -6.4, 7.6, 9.6, radius=2.4)
    c.rect(-5.6, 0.6, 5.6, 6.8, RIM, 0.8)
    c.disc(-4.4, -3.2, 1.3, RIM)
    c.disc(4.4, -3.2, 1.3, RIM)
    c.rect(-6.6, -9.6, -3.2, -6.0)
    c.rect(3.2, -9.6, 6.6, -6.0)
    c.stroke([(-9.6, 4.8), (-9.6, 1.8)], 2.0)
    c.stroke([(9.6, 4.8), (9.6, 1.8)], 2.0)


def car_front(c, y=0.0):
    """A car seen from the front, about 20 wide."""
    c.poly([(-9.6, y - 4.2), (9.6, y - 4.2), (9.6, y + 0.6), (7.4, y + 1.6), (5.2, y + 6.6), (-5.2, y + 6.6), (-7.4, y + 1.6), (-9.6, y + 0.6)])
    c.poly([(-4.2, y + 5.2), (4.2, y + 5.2), (5.8, y + 1.6), (-5.8, y + 1.6)], RIM)
    c.disc(-6.0, y - 1.4, 1.4, RIM)
    c.disc(6.0, y - 1.4, 1.4, RIM)
    c.rect(-8.8, y - 7.6, -5.2, y - 4.0)
    c.rect(5.2, y - 7.6, 8.8, y - 4.0)


def rail_front(c, tram=False):
    """A train or tram seen from the front."""
    if tram:
        c.stroke([(0, 9.6), (0, 7.6)], 2.0)
        c.stroke([(-3.6, 11.0), (3.6, 11.0)], 2.0)
        c.rect(-7.0, -6.6, 7.0, 7.4, radius=2.6)
    else:
        c.poly([(-7.4, -6.6), (7.4, -6.6), (7.4, 4.6)] + arc_points(0, 4.6, 7.4, 5.2, 0, 180, 16))
    c.rect(-5.0, 0.6, 5.0, 6.0 if tram else 6.6, RIM, 1.0)
    c.disc(-3.8, -3.2, 1.3, RIM)
    c.disc(3.8, -3.2, 1.3, RIM)
    c.stroke([(-4.6, -7.2), (-7.4, -10.4)], 2.4)
    c.stroke([(4.6, -7.2), (7.4, -10.4)], 2.4)


def pin_points(cx, cy, r):
    """A map pin: round head of radius r, point below at cy - r * 2.2."""
    pts = arc_points(cx, cy, r, r, -40, 220, 26)
    pts.append((cx, cy - r * 2.2))
    return pts


def bridge_deck(c, y, width=2.6):
    c.stroke([(-10.4, y), (10.4, y)], width)


# ---------------------------------------------------------------- verbs and controls (the first ones, wave 4)

@glyph("close", "x")
def g_close(c):
    c.stroke([(-6.5, -6.5), (6.5, 6.5)])
    c.stroke([(-6.5, 6.5), (6.5, -6.5)])


@glyph("plus")
def g_plus(c):
    c.stroke([(-7.5, 0), (7.5, 0)])
    c.stroke([(0, -7.5), (0, 7.5)])


@glyph("minus")
def g_minus(c):
    c.stroke([(-7.5, 0), (7.5, 0)])


@glyph("check")
def g_check(c):
    c.stroke([(-7.5, 0.5), (-2.5, -4.5), (7.5, 5.5)], 3.4)


@glyph("check-circle", "circle-check", coloured=True)
def g_check_circle(c):
    c.disc(0, 0, 9.6, ON)
    c.stroke([(-4.8, 0.2), (-1.5, -3.2), (5, 3.4)], 2.8, RIM)


@glyph("menu")
def g_menu(c):
    for y in (6, 0, -6):
        c.stroke([(-7.5, y), (7.5, y)])


@glyph("search")
def g_search(c):
    c.stroke([(2.5, -2.5), (8, -8)], 3.6)
    c.ring(-2, 2, 5.6)


@glyph("settings")
def g_settings(c):
    pts = []
    for k in range(8):
        a = k * 45.0
        for r, d in ((7.0, -15), (9.8, -9), (9.8, 9), (7.0, 15)):
            pts.append((r * math.cos(math.radians(a + d)), r * math.sin(math.radians(a + d))))
    c.poly(pts)
    c.disc(0, 0, 3.0, RIM)


@glyph("info", coloured=True)
def g_info(c):
    c.disc(0, 0, 9.6, INFO)
    c.disc(0, 4.6, 1.7, RIM)
    c.stroke([(0, 0.6), (0, -5.2)], 3.0, RIM)


@glyph("play")
def g_play(c):
    c.poly([(-5.5, -8.5), (8.5, 0), (-5.5, 8.5)])


@glyph("pause")
def g_pause(c):
    c.rect(-7, -8.5, -2, 8.5, radius=1.0)
    c.rect(2, -8.5, 7, 8.5, radius=1.0)


@glyph("previous", "skip-back")
def g_previous(c):
    c.poly([(8, -7.5), (8, 7.5), (-3, 0)])
    c.rect(-8, -7.5, -4.4, 7.5, radius=0.8)


@glyph("next", "skip-forward")
def g_next(c):
    c.poly([(-8, -7.5), (-8, 7.5), (3, 0)])
    c.rect(4.4, -7.5, 8, 7.5, radius=0.8)


@glyph("restore", "undo-2")
def g_undo(c):
    c.stroke([(-6, 3), (2.5, 3)])
    c.arc(2.5, -2.5, 5.5, 90, -90)
    c.stroke([(2.5, -8), (-2, -8)])
    arrow_head(c, (-9.2, 3), 180, 5.6)


@glyph("remove", "trash-2")
def g_remove(c):
    c.stroke([(-3, 6.5), (-3, 8.6), (3, 8.6), (3, 6.5)], 2.4)
    c.stroke([(-8.5, 6), (8.5, 6)], 2.8)
    c.poly([(-6.6, 3.6), (6.6, 3.6), (5.4, -9.2), (-5.4, -9.2)])
    c.stroke([(-2.2, 0.8), (-2.0, -6)], 1.7, RIM)
    c.stroke([(2.2, 0.8), (2.0, -6)], 1.7, RIM)


@glyph("save")
def g_save(c):
    c.poly([(-8.5, -8.5), (8.5, -8.5), (8.5, 5), (5, 8.5), (-8.5, 8.5)])
    c.rect(-4.5, 4.5, 3.5, 8.5, RIM)
    c.rect(-5, -5.5, 5, 0.5, RIM, 0.6)


def eye(c):
    pts = []
    for i in range(48):
        t = 2 * math.pi * i / 48
        y = math.sin(t)
        pts.append((10.2 * math.cos(t), 6.8 * y * (0.62 + 0.38 * abs(y))))
    c.poly(pts)
    c.disc(0, 0, 4.0, RIM)
    c.disc(1.3, 1.3, 1.3)


@glyph("eye")
def g_eye(c):
    eye(c)


@glyph("eye-off")
def g_eye_off(c):
    eye(c)
    c.stroke([(-8.5, 8.5), (8.5, -8.5)], 5.6, RIM)
    c.stroke([(-8.5, 8.5), (8.5, -8.5)], 2.8)


@glyph("bell")
def g_bell(c):
    side = [(-7.2, -4.6), (-6.2, -2.2), (-6.0, 2.4), (-4.8, 5.8), (-2.6, 7.6), (0, 8.2)]
    c.poly(side + [(-x, y) for x, y in reversed(side)])
    c.rect(-9.4, -6.6, 9.4, -3.8, radius=1.2)
    c.disc(0, -8.2, 2.1)
    c.disc(0, 9.0, 1.5)


@glyph("notable", "circle-alert")
def g_notable(c):
    c.ring(0, 0, 8.6, 2.8)
    c.bang(0, 0, 11, INK, 2.8)


@glyph("warning", "triangle-alert", coloured=True)
def g_warning(c):
    tri = [(0, 9.4), (10.2, -8.2), (-10.2, -8.2)]
    c.stroke(tri, 2.2, ACCENT, closed=True)
    c.poly(tri, ACCENT)
    c.bang(0, -1.2, 10.4, RIM, 2.7)


@glyph("critical", "octagon-alert", coloured=True)
def g_critical(c):
    c.poly(circle_points(0, 0, 10.2, 10.2, 8, start=22.5), DANGER)
    c.bang(0, 0, 12, RIM, 2.9)


@glyph("ban", coloured=True)
def g_ban(c):
    c.ring(0, 0, 8.2, 3.0, DANGER)
    c.stroke([(-5.8, 5.8), (5.8, -5.8)], 3.0, DANGER)


@glyph("link")
def g_link(c):
    for cx, cy in ((-3.4, -3.4), (3.4, 3.4)):
        stadium = rounded_rect(-6.4, -3.1, 6.4, 3.1, 3.1)
        c.stroke(rotated([(x + cx, y + cy) for x, y in stadium], 45, (cx, cy)), 2.5, closed=True)


@glyph("clock")
def g_clock(c):
    c.ring(0, 0, 8.8, 2.8)
    c.stroke([(0, 5.4), (0, 0), (3.8, -2.4)], 2.6)


@glyph("wait", "hourglass")
def g_wait(c):
    c.stroke([(-7, 9), (7, 9)], 2.6)
    c.stroke([(-7, -9), (7, -9)], 2.6)
    c.poly([(-5.6, 7.2), (5.6, 7.2), (0.9, 0.4), (-0.9, 0.4)])
    c.poly([(-0.9, -0.4), (0.9, -0.4), (5.6, -7.2), (-5.6, -7.2)])


@glyph("move-up", "chevron-up")
def g_up(c):
    c.stroke([(-7.5, -3.8), (0, 3.8), (7.5, -3.8)], 3.4)


@glyph("move-down", "chevron-down")
def g_down(c):
    c.stroke([(-7.5, 3.8), (0, -3.8), (7.5, 3.8)], 3.4)


@glyph("earlier", "chevron-left")
def g_earlier(c):
    c.stroke([(3.8, -7.5), (-3.8, 0), (3.8, 7.5)], 3.4)


@glyph("later", "chevron-right")
def g_later(c):
    c.stroke([(-3.8, -7.5), (3.8, 0), (-3.8, 7.5)], 3.4)


@glyph("copy-day", "copy")
def g_copy(c):
    c.stroke(rounded_rect(-8.4, -2.6, 2.6, 8.4, 1.6), 2.4, closed=True)
    c.rect(-4.6, -9.8, 9.8, 4.6, RIM, 2.4)
    c.rect(-3.0, -8.4, 8.4, 3.0, INK, 1.6)


@glyph("split", "scissors")
def g_split(c):
    c.stroke([(-2.6, -3.0), (6.2, 8.6)], 2.6)
    c.stroke([(2.6, -3.0), (-6.2, 8.6)], 2.6)
    c.ring(-4.6, -5.8, 3.0, 2.4)
    c.ring(4.6, -5.8, 3.0, 2.4)


@glyph("join", "merge")
def g_join(c):
    c.stroke([(-7, -9), (-7, -5), (0, 1.5), (0, 6)], 3.0)
    c.stroke([(7, -9), (7, -5), (0, 1.5)], 3.0)
    arrow_head(c, (0, 10), 90, 5.6)


@glyph("reset-view", "rotate-ccw")
def g_reset_view(c):
    c.arc(0, -0.6, 8, 150, 150 + 280)
    end = 150 + 280
    tip = (8 * math.cos(math.radians(end)), -0.6 + 8 * math.sin(math.radians(end)))
    arrow_head(c, (tip[0] - 2.0, tip[1]), 180, 5.4)


@glyph("follow", "crosshair")
def g_follow(c):
    c.ring(0, 0, 7.0, 2.4)
    for a in range(0, 360, 90):
        ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
        c.stroke([(ca * 4.6, sa * 4.6), (ca * 9.8, sa * 9.8)], 2.4)
    c.disc(0, 0, 1.6)


def speeds(c, count):
    w = 20.0 * (0.5 if count == 1 else 0.4 if count == 2 else 0.3)
    x0 = -w * count / 2
    for i in range(count):
        x = x0 + i * w
        c.poly([(x, 6.6), (x + w, 0), (x, -6.6)])


@glyph("speed1")
def g_speed1(c):
    speeds(c, 1)


@glyph("speed2")
def g_speed2(c):
    speeds(c, 2)


@glyph("speed3")
def g_speed3(c):
    speeds(c, 3)


# ---------------------------------------------------------------- arrows and moves

@glyph("chevrons-up")
def g_chevrons_up(c):
    c.stroke([(-7, -1.5), (0, 5.5), (7, -1.5)], 3.2)
    c.stroke([(-7, -8.5), (0, -1.5), (7, -8.5)], 3.2)


@glyph("arrow-up-from-line")
def g_arrow_up_line(c):
    arrow(c, (0, -5.2), (0, 9.4), head=7.0)
    c.stroke([(-8, -8.6), (8, -8.6)])


@glyph("arrow-down-to-line")
def g_arrow_down_line(c):
    arrow(c, (0, 9.4), (0, -4.4), head=7.0)
    c.stroke([(-8, -8.6), (8, -8.6)])


@glyph("arrow-big-up")
def g_arrow_big_up(c):
    c.poly([(0, 10), (9, 1), (4, 1), (4, -9.4), (-4, -9.4), (-4, 1), (-9, 1)])


@glyph("arrow-up-right")
def g_arrow_up_right(c):
    arrow(c, (-7, -7), (8, 8), head=7.2)


@glyph("arrow-down-left")
def g_arrow_down_left(c):
    arrow(c, (7, 7), (-8, -8), head=7.2)


@glyph("move-right")
def g_move_right(c):
    arrow(c, (-9, 0), (10, 0), head=7.4)


@glyph("arrow-left-right")
def g_arrow_left_right(c):
    arrow(c, (6, 4.6), (-10, 4.6), head=6.0)
    arrow(c, (-6, -4.6), (10, -4.6), head=6.0)


@glyph("equal")
def g_equal(c):
    c.stroke([(-7.5, 3.6), (7.5, 3.6)])
    c.stroke([(-7.5, -3.6), (7.5, -3.6)])


@glyph("slash")
def g_slash(c):
    c.stroke([(-6, -8.5), (6, 8.5)])


@glyph("repeat")
def g_repeat(c):
    c.stroke([(-8.4, -0.5), (-8.4, 3.0), (-6.4, 5.0), (5.0, 5.0)], 2.8)
    arrow_head(c, (9.6, 5.0), 0, 6.0)
    c.stroke([(8.4, 0.5), (8.4, -3.0), (6.4, -5.0), (-5.0, -5.0)], 2.8)
    arrow_head(c, (-9.6, -5.0), 180, 6.0)


def circling(c, r, starts, sweep, head=5.0, width=2.8, cy=0.0):
    """Arcs round the centre, each from its start angle on for sweep degrees (counter-clockwise), each ending in a head."""
    for a0 in starts:
        a1 = a0 + sweep
        c.arc(0, cy, r, a0, a1, width)
        t = math.radians(a1)
        end = (r * math.cos(t), cy + r * math.sin(t))
        d = math.radians(a1 + 90)
        tip = (end[0] + head * 0.55 * math.cos(d), end[1] + head * 0.55 * math.sin(d))
        arrow_head(c, tip, a1 + 90, head)


def refresh(c):
    circling(c, 7.6, (20, 200), 120)


@glyph("refresh-ccw")
def g_refresh(c):
    refresh(c)


@glyph("refresh-ccw-dot")
def g_refresh_dot(c):
    refresh(c)
    c.disc(0, 0, 2.4)


@glyph("log-out")
def g_log_out(c):
    c.stroke([(-1.5, 9), (-8.5, 9), (-8.5, -9), (-1.5, -9)], 2.8)
    arrow(c, (-3.5, 0), (10, 0), head=6.6)


@glyph("file-up")
def g_file_up(c):
    c.poly([(-7.6, -10), (7.6, -10), (7.6, 4.6), (2.4, 10), (-7.6, 10)])
    c.poly([(2.4, 10), (2.4, 4.6), (7.6, 4.6)], RIM)
    arrow(c, (0, -6.6), (0, 4.0), 2.6, 6.0, RIM)


@glyph("unfold-horizontal")
def g_unfold(c):
    c.stroke([(0, -9), (0, 9)], 2.4)
    arrow(c, (-2.8, 0), (-10.2, 0), 2.6, 5.6)
    arrow(c, (2.8, 0), (10.2, 0), 2.6, 5.6)


@glyph("fold-horizontal")
def g_fold(c):
    c.stroke([(0, -9), (0, 9)], 2.4)
    arrow(c, (-10.2, 0), (-3.0, 0), 2.6, 5.6)
    arrow(c, (10.2, 0), (3.0, 0), 2.6, 5.6)


@glyph("flip-horizontal-2")
def g_flip(c):
    c.poly([(-2.6, 7.6), (-2.6, -7.6), (-10.2, -7.6)])
    c.stroke([(2.6, 7.6), (2.6, -7.6), (10.2, -7.6)], 2.4, closed=True)
    dashes(c, [(0, 10.4), (0, -10.4)], 2.0, 2.2, 1.6)


@glyph("trending-up")
def g_trending_up(c):
    c.stroke([(-9.6, -6), (-3, 0.6), (1, -3.4), (7.2, 2.8)], 2.8)
    arrow_head(c, (10, 5.6), 45, 6.4)


@glyph("trending-down")
def g_trending_down(c):
    c.stroke([(-9.6, 6), (-3, -0.6), (1, 3.4), (7.2, -2.8)], 2.8)
    arrow_head(c, (10, -5.6), -45, 6.4)


@glyph("zoom-in")
def g_zoom_in(c):
    c.stroke([(3, -3), (8.6, -8.6)], 3.6)
    c.ring(-2, 2, 6.2, 2.6)
    c.stroke([(-5, 2), (1, 2)], 2.4)
    c.stroke([(-2, -1), (-2, 5)], 2.4)


# ---------------------------------------------------------------- shapes and marks

@glyph("circle")
def g_circle(c):
    c.ring(0, 0, 8.4, 3.0)


@glyph("circle-dot")
def g_circle_dot(c):
    c.ring(0, 0, 8.4, 2.8)
    c.disc(0, 0, 3.0)


@glyph("circle-dashed")
def g_circle_dashed(c):
    for k in range(8):
        c.arc(0, 0, 8.4, k * 45 + 8, k * 45 + 30, 2.8)


@glyph("circle-off")
def g_circle_off(c):
    c.ring(0, 0, 8.0, 2.8)
    c.stroke([(-9, 9), (9, -9)], 5.4, RIM)
    c.stroke([(-9, 9), (9, -9)], 2.6)


@glyph("diamond")
def g_diamond(c):
    c.poly([(0, 10), (10, 0), (0, -10), (-10, 0)])


@glyph("triangle")
def g_triangle(c):
    tri = [(0, 9.4), (10.2, -8.0), (-10.2, -8.0)]
    c.stroke(tri, 2.2, closed=True)
    c.poly(tri)


@glyph("octagon")
def g_octagon(c):
    c.poly(circle_points(0, 0, 10.0, 10.0, 8, start=22.5))


@glyph("square-dashed")
def g_square_dashed(c):
    dashes(c, [(-8, -8), (8, -8), (8, 8), (-8, 8)], 3.6, 3.0, 2.6, closed=True)


@glyph("rectangle-horizontal")
def g_rect_h(c):
    c.stroke(rounded_rect(-9.4, -5.6, 9.4, 5.6, 1.6), 2.8, closed=True)


@glyph("rectangle-vertical")
def g_rect_v(c):
    c.stroke(rounded_rect(-5.6, -9.4, 5.6, 9.4, 1.6), 2.8, closed=True)


@glyph("grid-3x3")
def g_grid(c):
    for x in (-6.6, 0, 6.6):
        for y in (-6.6, 0, 6.6):
            c.rect(x - 2.6, y - 2.6, x + 2.6, y + 2.6, radius=0.6)


@glyph("layout-grid")
def g_layout_grid(c):
    for x in (-4.8, 4.8):
        for y in (-4.8, 4.8):
            c.rect(x - 3.8, y - 3.8, x + 3.8, y + 3.8, radius=1.0)


@glyph("rows-3")
def g_rows(c):
    for y in (-6.4, 0, 6.4):
        c.rect(-9.4, y - 2.3, 9.4, y + 2.3, radius=0.8)


@glyph("blocks")
def g_blocks(c):
    c.rect(-9.4, -9.4, -1.0, -1.0, radius=1.0)
    c.rect(1.0, -9.4, 9.4, -1.0, radius=1.0)
    c.rect(-9.4, 1.0, -1.0, 9.4, radius=1.0)
    c.poly(moved(rotated(rounded_rect(-3.6, -3.6, 3.6, 3.6, 1.0), 45), 5.6, 5.4))


@glyph("ellipsis-vertical")
def g_ellipsis(c):
    for y in (-7, 0, 7):
        c.disc(0, y, 2.4)


@glyph("scan")
def g_scan(c):
    for sx in (-1, 1):
        for sy in (-1, 1):
            c.stroke([(sx * 9, sy * 3.6), (sx * 9, sy * 9), (sx * 3.6, sy * 9)], 2.8)


@glyph("focus")
def g_focus(c):
    g_scan(c)
    c.disc(0, 0, 3.4)


@glyph("target")
def g_target(c):
    c.ring(0, 0, 8.8, 2.4)
    c.ring(0, 0, 4.8, 2.4)
    c.disc(0, 0, 1.6)


@glyph("percent")
def g_percent(c):
    c.stroke([(-7, -8), (7, 8)], 2.8)
    c.ring(-5.4, 5.4, 2.8, 2.4)
    c.ring(5.4, -5.4, 2.8, 2.4)


@glyph("sparkles")
def g_sparkles(c):
    def star(cx, cy, r):
        pts = []
        for k in range(8):
            rr = r if k % 2 == 0 else r * 0.28
            a = math.radians(90 + 45 * k)
            pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
        c.poly(pts)
    star(-1.8, -1.2, 9.0)
    star(6.6, 6.8, 4.2)
    star(7.0, -6.8, 3.0)


@glyph("layers")
def g_layers(c):
    for i, y in enumerate((-4.6, 0.0)):
        c.poly([(-10, y), (0, y - 5), (10, y), (0, y + 5)], INK)
        c.stroke([(-10, y), (0, y - 5), (10, y)], 2.6, RIM)
    c.poly([(-10, 4.6), (0, -0.4), (10, 4.6), (0, 9.6)])


# ---------------------------------------------------------------- people

@glyph("user")
def g_user(c):
    person(c, 0, 0.8)


@glyph("users")
def g_users(c):
    person(c, 4.0, 1.6, 0.8)
    c.poly(arc_points(-3.0, -8.4, 7.4, 8.4, 0, 180, 24), RIM)
    c.disc(-3.0, 4.2, 4.6, RIM)
    person(c, -3.0, 0.4)


@glyph("user-plus")
def g_user_plus(c):
    person(c, -2.6, 0.8, 0.92)
    plus_badge(c, 6.8, 5.6)


@glyph("user-x")
def g_user_x(c):
    person(c, -2.6, 0.8, 0.92)
    cross_badge(c, 6.8, 5.6)


@glyph("user-search")
def g_user_search(c):
    person(c, -3.0, 0.8, 0.92)
    c.disc(5.2, -2.6, 5.4, RIM)
    c.ring(4.6, -2.0, 3.0, 2.2)
    c.stroke([(6.8, -4.4), (9.6, -7.4)], 2.6)


@glyph("baby")
def g_baby(c):
    c.disc(0, -0.6, 9.0)
    c.disc(-3.2, 0.2, 1.4, RIM)
    c.disc(3.2, 0.2, 1.4, RIM)
    c.arc(0, -2.4, 3.0, 210, 330, 1.6, RIM)
    c.arc(1.6, 9.0, 2.2, 200, 340, 2.0)
    c.disc(-0.6, 7.8, 1.2, RIM)


@glyph("accessibility")
def g_accessibility(c):
    c.disc(1.0, 8.4, 2.4)
    c.stroke([(0.4, 4.6), (-0.6, -2.4), (5.6, -2.4), (7.6, -9.0)], 2.8)
    c.stroke([(-0.2, 2.6), (5.8, 2.6)], 2.6)
    c.arc(-1.8, -3.2, 6.0, 110, 320, 2.6)


@glyph("backpack")
def g_backpack(c):
    c.arc(0, 6.6, 3.2, 0, 180, 2.4)
    c.rect(-7.6, -10, 7.6, 7.0, radius=3.4)
    c.rect(-4.6, -7.6, 4.6, -1.6, RIM, 1.0)
    c.stroke([(-4.6, 1.6), (4.6, 1.6)], 1.8, RIM)


@glyph("graduation-cap")
def g_graduation_cap(c):
    c.poly([(-11, 2.6), (0, 8.4), (11, 2.6), (0, -3.2)])
    c.poly([(-6.4, -0.8), (6.4, -0.8), (6.4, -6.0), (0, -8.6), (-6.4, -6.0)])
    c.stroke([(-6.4, -0.8), (0, -3.6), (6.4, -0.8)], 1.6, RIM)
    c.stroke([(9.0, 2.0), (9.0, -6.4)], 1.8)
    c.disc(9.0, -7.2, 1.5)


@glyph("footprints")
def g_footprints(c):
    for sx, dy in ((-1, 0.0), (1, -4.0)):
        x = sx * 4.6
        c.ellipse(x, 3.4 + dy, 3.0, 4.6)
        c.ellipse(x, -4.2 + dy, 2.4, 2.0)


@glyph("hand-heart")
def g_hand_heart(c):
    c.poly(heart_points(0.6, 4.6, 0.34))
    hand(c)


def hand(c, y=0.0):
    """An open hand, palm up, seen from the side: the cup the hand- glyphs hold things in."""
    c.poly([(-10.4, -3.0 + y), (-6.6, -3.0 + y), (-2.4, -1.0 + y), (7.6, -1.0 + y), (10.0, -3.0 + y), (10.0, -5.6 + y),
            (4.0, -9.4 + y), (-6.6, -9.4 + y), (-6.6, -10.4 + y), (-10.4, -10.4 + y)])
    c.stroke([(-6.6, -2.4 + y), (-6.6, -10.4 + y)], 1.4, RIM)


@glyph("hand-coins")
def g_hand_coins(c):
    for i in range(3):
        c.ellipse(1.4, 1.2 + i * 2.6, 5.0, 1.8)
        c.stroke(arc_points(1.4, 1.8 + i * 2.6, 5.0, 1.8, 200, 340, 8), 1.0, RIM)
    c.ellipse(1.4, 9.0, 5.0, 1.8)
    hand(c)


@glyph("handshake")
def g_handshake(c):
    # two forearms meeting, hands clasped in the middle
    c.poly([(-11, 4.6), (-6.6, 6.6), (-1.4, 3.6), (3.6, -1.6), (1.6, -3.8), (-3.6, 0.2), (-6.6, -0.6), (-11, -0.6)])
    c.poly([(11, 4.6), (6.6, 6.6), (2.6, 6.6), (-2.6, 2.2), (-0.4, 0.2), (2.8, 2.6), (6.6, -0.6), (11, -0.6)])
    for i in range(3):
        x = -3.6 + i * 2.6
        c.rect(x, -6.4 + i * 0.6, x + 2.0, -1.4 + i * 1.2, radius=1.0)


@glyph("heart-handshake")
def g_heart_handshake(c):
    c.poly(heart_points(0, 1.4, 1.15))
    c.stroke([(-5.6, 3.4), (-1.0, 0.0), (1.6, 1.8), (5.6, -2.2)], 2.0, RIM)


# ---------------------------------------------------------------- buildings and places

@glyph("house")
def g_house(c):
    c.poly(house_points(-8.0, 8.0, -9.4, 1.6, 10))
    c.stroke([(-10.4, 0.2), (0, 10), (10.4, 0.2)], 2.4)
    c.rect(-2.4, -9.4, 2.4, -2.6, RIM, 0.6)


@glyph("building")
def g_building(c):
    c.rect(-7.6, -10, 7.6, 10, radius=1.0)
    for x in (-3.6, 3.6):
        for y in (5.6, 0.8, -4.0):
            c.rect(x - 1.5, y - 1.5, x + 1.5, y + 1.5, RIM)
    c.rect(-1.8, -10, 1.8, -6.6, RIM)


@glyph("building-2")
def g_building_2(c):
    c.rect(-9.6, -10, 1.6, 10, radius=0.8)
    c.rect(3.4, -10, 9.6, 3.4, radius=0.8)
    for y in (5.4, 0.6, -4.2):
        c.rect(-6.6, y - 1.4, -4.0, y + 1.4, RIM)
        c.rect(-2.6, y - 1.4, -0.2, y + 1.4, RIM)
    for y in (-0.6, -5.0):
        c.rect(5.2, y - 1.3, 7.8, y + 1.3, RIM)


@glyph("hospital")
def g_hospital(c):
    c.rect(-9.4, -10, 9.4, 8.0, radius=1.2)
    c.rect(-2.0, -6.6, 2.0, 4.6, RIM)
    c.rect(-5.6, -3.0, 5.6, 1.0, RIM)
    c.rect(-2.0, -10, 2.0, -8.0, RIM)
    c.rect(-4.6, 8.0, 4.6, 10.2, radius=0.6)


@glyph("landmark")
def g_landmark(c):
    c.poly([(-10.4, 3.8), (0, 10.2), (10.4, 3.8)])
    c.rect(-10.4, -10, 10.4, -7.4)
    for x in (-7.4, -2.5, 2.5, 7.4):
        c.rect(x - 1.5, -6.6, x + 1.5, 2.6)


@glyph("church")
def g_church(c):
    c.stroke([(0, 11), (0, 5.4)], 2.0)
    c.stroke([(-2.4, 9.2), (2.4, 9.2)], 2.0)
    c.poly([(-3.6, -10), (3.6, -10), (3.6, 1.6), (0, 6.0), (-3.6, 1.6)])
    c.poly([(-10, -10), (-3.6, -10), (-3.6, -0.6), (-6.8, 2.4), (-10, -0.6)])
    c.poly([(10, -10), (3.6, -10), (3.6, -0.6), (6.8, 2.4), (10, -0.6)])
    c.rect(-1.6, -10, 1.6, -5.4, RIM, 1.4)


@glyph("store")
def g_store(c):
    c.rect(-8.6, -10, 8.6, 2.0)
    for i in range(4):
        x0 = -10 + i * 5
        c.poly([(x0, 2.6), (x0 + 5, 2.6), (x0 + 5, 4.4), (x0 + 4.0, 9.4), (x0 + 1.0, 9.4), (x0, 4.4)])
        c.arc(x0 + 2.5, 4.0, 2.4, 190, 350, 1.4, RIM)
    c.rect(-6.4, -10, -1.6, -2.6, RIM, 0.6)
    c.rect(1.0, -6.0, 6.4, -1.0, RIM, 0.6)


@glyph("warehouse")
def g_warehouse(c):
    c.poly([(-10, -10), (10, -10), (10, 3.4), (0, 9.4), (-10, 3.4)])
    c.rect(-5.6, -10, 5.6, -0.6, RIM)
    for y in (-3.0, -5.6, -8.2):
        c.stroke([(-4.2, y), (4.2, y)], 1.4)


@glyph("factory")
def g_factory(c):
    c.poly([(-10, -10), (10, -10), (10, 2.6), (4.6, -1.0), (4.6, 2.6), (-0.8, -1.0), (-0.8, 2.6), (-6.0, -1.0), (-6.0, 9.6), (-10, 9.6)])
    for x in (-5.6, 0.0, 5.6):
        c.rect(x - 1.5, -7.2, x + 1.5, -4.2, RIM)


@glyph("construction")
def g_construction(c):
    c.rect(-10, -1.4, 10, 6.4, radius=0.8)
    for i in range(4):
        x = -8.4 + i * 5.4
        c.poly([(x, -1.4), (x + 2.6, -1.4), (x + 6.4, 6.4), (x + 3.8, 6.4)], RIM)
    c.stroke([(-6.6, -1.4), (-6.6, -9.6)], 2.6)
    c.stroke([(6.6, -1.4), (6.6, -9.6)], 2.6)
    c.disc(-6.6, 8.8, 1.8)
    c.disc(6.6, 8.8, 1.8)


@glyph("brick-wall")
def g_brick_wall(c):
    c.rect(-10, -9, 10, 9, radius=0.8)
    for i, y in enumerate((-4.6, 0.0, 4.6)):
        c.stroke([(-10, y), (10, y)], 1.4, RIM)
    for i, (y0, y1) in enumerate(((-9, -4.6), (-4.6, 0), (0, 4.6), (4.6, 9))):
        xs = (-3.4, 3.4) if i % 2 == 0 else (-6.6, 0, 6.6)
        for x in xs:
            c.stroke([(x, y0 + 0.6), (x, y1 - 0.6)], 1.4, RIM)


@glyph("fence")
def g_fence(c):
    for x in (-7.6, -2.6, 2.6, 7.6):
        c.poly([(x - 1.8, -10), (x + 1.8, -10), (x + 1.8, 7.4), (x, 10), (x - 1.8, 7.4)])
    c.rect(-10.4, 2.4, 10.4, 4.8)
    c.rect(-10.4, -5.6, 10.4, -3.2)


@glyph("door-open")
def g_door_open(c):
    c.stroke([(-9, -10), (9, -10)], 2.4)
    c.stroke([(-6.4, -10), (-6.4, 10), (6.4, 10), (6.4, -10)], 2.4)
    c.poly([(-6.4, -10), (2.8, -7.4), (2.8, 10.0), (-6.4, 10)])
    c.disc(0.4, -0.6, 1.2, RIM)


@glyph("lock")
def g_lock(c):
    c.arc(0, 2.6, 5.0, 0, 180, 2.8)
    c.stroke([(-5.0, 2.6), (-5.0, 0)], 2.8)
    c.stroke([(5.0, 2.6), (5.0, 0)], 2.8)
    c.rect(-8.2, -10, 8.2, 1.0, radius=1.6)
    c.disc(0, -3.8, 1.8, RIM)
    c.stroke([(0, -4.4), (0, -7.0)], 1.6, RIM)


@glyph("pin")
def g_pin(c):
    pts = rotated([(-3.4, 9.8), (3.4, 9.8), (2.4, 3.6), (5.8, 0.6), (5.8, -1.4), (-5.8, -1.4), (-5.8, 0.6), (-2.4, 3.6)], -35)
    c.poly(pts)
    c.stroke(rotated([(0, -1.4), (0, -9.4)], -35), 2.2)


@glyph("signpost")
def g_signpost(c):
    c.stroke([(0, 10.4), (0, -10)], 2.8)
    c.poly([(-6.6, 8.6), (7.0, 8.6), (10.0, 5.8), (7.0, 3.0), (-6.6, 3.0)])
    c.poly([(6.6, 0.4), (-7.0, 0.4), (-10.0, -2.4), (-7.0, -5.2), (6.6, -5.2)])


@glyph("milestone")
def g_milestone(c):
    c.stroke([(0, -10), (0, -4)], 2.8)
    c.poly([(-8.4, -4.6), (5.4, -4.6), (9.6, 1.6), (5.4, 7.8), (-8.4, 7.8)])
    c.stroke([(0, 7.8), (0, 10.4)], 2.8)


@glyph("map")
def g_map(c):
    c.poly([(-10, -7.6), (-3.4, -10), (3.4, -7.6), (10, -10), (10, 7.6), (3.4, 10), (-3.4, 7.6), (-10, 10)])
    c.stroke([(-3.4, 7.6), (-3.4, -10)], 1.6, RIM)
    c.stroke([(3.4, 10), (3.4, -7.6)], 1.6, RIM)


@glyph("map-pin")
def g_map_pin(c):
    c.poly(pin_points(0, 2.8, 7.4))
    c.disc(0, 2.8, 2.8, RIM)


@glyph("map-pinned")
def g_map_pinned(c):
    c.poly([(-10.4, -10.2), (-6.8, -3.6), (6.8, -3.6), (10.4, -10.2)])
    c.poly(pin_points(0, 4.8, 5.2), RIM)
    c.poly(pin_points(0, 4.8, 4.2))
    c.disc(0, 4.8, 1.7, RIM)


@glyph("route")
def g_route(c):
    c.ring(-6.4, -6.4, 2.8, 2.4)
    c.disc(6.4, 6.4, 3.2)
    c.stroke([(-3.0, -6.4), (4.0, -6.4), (6.2, -4.0), (4.0, -1.2), (-4.0, 1.2), (-6.2, 4.0), (-4.0, 6.4), (3.0, 6.4)], 2.6)


@glyph("spline")
def g_spline(c):
    def bez(t):
        p = ((-8.0, -6.6), (-8.0, 8.0), (8.0, -8.0), (8.0, 6.6))
        u = 1 - t
        return tuple(u ** 3 * p[0][i] + 3 * u * u * t * p[1][i] + 3 * u * t * t * p[2][i] + t ** 3 * p[3][i] for i in (0, 1))
    c.stroke([bez(i / 24) for i in range(25)], 2.8)
    c.rect(-10.6, -9.2, -5.4, -4.0, radius=0.8)
    c.rect(5.4, 4.0, 10.6, 9.2, radius=0.8)


@glyph("waypoints")
def g_waypoints(c):
    c.stroke([(-6.6, 4.4), (0, -4.4), (6.6, 4.4)], 2.4)
    c.disc(-6.6, 6.6, 3.2)
    c.disc(0, -6.6, 3.2)
    c.disc(6.6, 6.6, 3.2)


@glyph("network")
def g_network(c):
    c.rect(-3.4, 4.2, 3.4, 10.2, radius=0.8)
    c.rect(-10.2, -10.2, -4.2, -4.2, radius=0.8)
    c.rect(4.2, -10.2, 10.2, -4.2, radius=0.8)
    c.stroke([(0, 4.2), (0, -1.0), (-7.2, -1.0), (-7.2, -4.2)], 2.2)
    c.stroke([(0, -1.0), (7.2, -1.0), (7.2, -4.2)], 2.2)


@glyph("globe")
def g_globe(c):
    c.disc(0, 0, 9.6)
    c.stroke([(-9.6, 0), (9.6, 0)], 1.6, RIM)
    c.stroke(arc_points(0, 0, 4.4, 9.6, 90, 270, 18), 1.6, RIM)
    c.stroke(arc_points(0, 0, 4.4, 9.6, -90, 90, 18), 1.6, RIM)
    c.stroke(arc_points(0, -14, 13, 9, 50, 130, 10), 1.4, RIM)
    c.stroke(arc_points(0, 14, 13, 9, 230, 310, 10), 1.4, RIM)


# ---------------------------------------------------------------- transport

@glyph("bus")
def g_bus(c):
    bus_body(c)


@glyph("bus-front")
def g_bus_front(c):
    bus_body(c)
    c.rect(-4.2, 7.6, 4.2, 9.0, RIM)


@glyph("car")
def g_car(c):
    # seen from the side: easier to tell from a bus at 16 pixels
    c.poly([(-10.4, -4.4), (10.4, -4.4), (10.4, 0.6), (7.0, 1.8), (3.6, 6.4), (-5.0, 6.4), (-7.8, 1.8), (-10.4, 0.8)])
    c.poly([(-4.4, 5.0), (-0.6, 5.0), (-0.6, 1.8), (-6.4, 1.8)], RIM)
    c.poly([(0.8, 5.0), (3.0, 5.0), (5.4, 1.8), (0.8, 1.8)], RIM)
    wheel(c, -5.6, -4.6, 2.6)
    wheel(c, 5.6, -4.6, 2.6)


@glyph("car-taxi-front")
def g_taxi(c):
    car_front(c, -1.2)
    c.rect(-2.6, 6.0, 2.6, 8.6, radius=0.6)


@glyph("truck")
def g_truck(c):
    c.rect(-10.4, -5.0, 3.4, 7.6, radius=0.8)
    c.poly([(3.4, -5.0), (10.4, -5.0), (10.4, 0.6), (7.4, 4.4), (3.4, 4.4)])
    c.poly([(5.0, 0.8), (7.0, 0.8), (8.6, 2.8), (5.0, 2.8)], RIM)
    wheel(c, -6.0, -5.6, 2.6)
    wheel(c, 6.4, -5.6, 2.6)


@glyph("tractor")
def g_tractor(c):
    c.poly([(-6.6, -2.0), (-6.6, 8.4), (2.0, 8.4), (2.0, 1.0), (9.4, 1.0), (9.4, -4.4), (-1.0, -4.4)])
    c.rect(-4.4, 2.4, 0.2, 6.6, RIM, 0.4)
    c.stroke([(6.6, 1.0), (6.6, 6.4)], 1.8)
    c.disc(-4.6, -3.6, 6.0, RIM)
    c.ring(-4.6, -3.6, 4.2, 3.0)
    wheel(c, 6.6, -6.4, 3.0)


@glyph("bike")
def g_bike(c):
    c.ring(-6.2, -3.4, 4.0, 2.2)
    c.ring(6.2, -3.4, 4.0, 2.2)
    c.stroke([(-6.2, -3.4), (-1.6, 4.4), (4.4, 4.4), (6.2, -3.4)], 2.0)
    c.stroke([(-1.6, 4.4), (0.6, -3.4), (4.4, 4.4)], 2.0)
    c.stroke([(-3.4, 6.6), (0.0, 6.6)], 2.0)
    c.stroke([(3.6, 7.6), (4.4, 4.4)], 2.0)


@glyph("motorbike")
def g_motorbike(c):
    # seen from the side, as the car: two heavy wheels, a tank and a seat (lanes for motorcycles, #926)
    c.ring(-6.6, -3.6, 3.8, 2.4)
    c.ring(6.6, -3.6, 3.8, 2.4)
    c.poly([(-6.6, -3.6), (-3.0, 1.4), (3.4, 1.4), (6.6, -3.6), (1.6, -2.6), (-2.4, -2.6)])
    c.rect(-6.4, 1.4, -0.4, 3.4, radius=0.8)
    c.poly([(0.2, 1.4), (4.4, 1.4), (5.6, 4.2), (1.6, 4.2)])
    c.stroke([(4.4, 1.4), (6.6, -3.6)], 2.0)
    c.stroke([(5.2, 4.2), (6.4, 7.0), (8.6, 7.0)], 2.0)


@glyph("train-front")
def g_train(c):
    rail_front(c)


@glyph("tram-front")
def g_tram(c):
    rail_front(c, tram=True)


@glyph("train-front-tunnel")
def g_train_tunnel(c):
    c.stroke(arc_points(0, -2, 10, 10, 0, 180, 24) + [(-10, -10)], 2.0)
    c.stroke([(10, -2), (10, -10)], 2.0)
    c.poly([(-5.4, -7.2), (5.4, -7.2), (5.4, 1.6)] + arc_points(0, 1.6, 5.4, 4.0, 0, 180, 14))
    c.rect(-3.6, -2.0, 3.6, 3.0, RIM, 0.8)
    c.disc(-2.6, -4.8, 0.9, RIM)
    c.disc(2.6, -4.8, 0.9, RIM)


@glyph("cable-car")
def g_cable_car(c):
    c.stroke([(-10.6, 9.6), (10.6, 5.0)], 2.0)
    c.stroke([(0, 7.4), (0, 3.6)], 2.0)
    c.rect(-6.4, -9.6, 6.4, 3.6, radius=2.0)
    c.rect(-4.4, -3.4, -0.8, 1.2, RIM, 0.4)
    c.rect(0.8, -3.4, 4.4, 1.2, RIM, 0.4)


@glyph("plane-takeoff")
def g_plane_takeoff(c):
    c.stroke([(-10, -9.6), (10, -9.6)], 2.4)
    plane(c, 18)


@glyph("plane-landing")
def g_plane_landing(c):
    c.stroke([(-10, -9.6), (10, -9.6)], 2.4)
    plane(c, -18, dy=-0.6)


def plane(c, angle, dy=1.4):
    body = rounded_rect(-9.6, -1.4, 10.0, 1.4, 1.4)
    wing = [(-1.6, 0), (3.6, 0), (-2.6, 7.0), (-5.4, 7.0)]
    wing2 = [(-1.6, 0), (3.6, 0), (-2.6, -6.0), (-5.4, -6.0)]
    tail = [(-9.6, 0), (-6.6, 0), (-9.0, 4.6), (-10.6, 4.6)]
    for part in (body, wing, wing2, tail):
        c.poly(moved(rotated(part, angle), 0, dy))


@glyph("ship")
def g_ship(c):
    c.poly([(-10.6, -2.6), (10.6, -2.6), (7.6, -8.6), (-7.6, -8.6)])
    c.rect(-6.0, -2.6, 4.6, 2.6)
    c.rect(-3.6, 2.6, 2.0, 6.4)
    c.rect(-1.4, 6.4, 0.6, 9.4)
    c.rect(-4.4, -1.0, -2.4, 1.0, RIM)
    c.rect(-1.0, -1.0, 1.0, 1.0, RIM)


@glyph("ambulance")
def g_ambulance(c):
    c.rect(-10.4, -5.0, 3.4, 8.0, radius=0.8)
    c.poly([(3.4, -5.0), (10.4, -5.0), (10.4, 0.0), (7.6, 4.4), (3.4, 4.4)])
    c.rect(-5.0, -1.8, -1.8, 5.0, RIM)
    c.rect(-6.8, 0.0, 0.0, 3.2, RIM)
    wheel(c, -6.0, -5.6, 2.6)
    wheel(c, 6.4, -5.6, 2.6)


@glyph("square-parking")
def g_square_parking(c):
    c.rect(-9.4, -9.4, 9.4, 9.4, radius=2.4)
    parking_p(c)


def parking_p(c, colour=RIM):
    c.stroke([(-2.6, -5.6), (-2.6, 5.4), (1.4, 5.4)], 2.8, colour)
    c.arc(1.4, 2.4, 3.0, 90, -90, 2.8, colour)
    c.stroke([(1.4, -0.6), (-2.6, -0.6)], 2.8, colour)


@glyph("circle-parking")
def g_circle_parking(c):
    c.disc(0, 0, 9.8)
    parking_p(c)


@glyph("fuel")
def g_fuel(c):
    c.rect(-8.6, -10, 3.4, 9.0, radius=1.2)
    c.rect(-6.4, 2.0, 1.2, 6.6, RIM, 0.6)
    c.stroke([(3.4, 3.0), (6.8, 3.0), (6.8, -5.4), (8.6, -5.4), (8.6, 4.4), (5.8, 7.6)], 2.0)


@glyph("traffic-cone")
def g_traffic_cone(c):
    c.poly([(-2.6, 9.6), (2.6, 9.6), (7.4, -6.6), (-7.4, -6.6)])
    c.rect(-10, -10, 10, -6.6, radius=0.8)
    c.poly([(-4.0, 3.6), (4.0, 3.6), (4.8, 0.8), (-4.8, 0.8)], RIM)


# ---------------------------------------------------------------- weather and nature

@glyph("sun")
def g_sun(c):
    c.disc(0, 0, 4.8)
    sun_rays(c, 0, 0, 7.4, 10.0)


@glyph("sun-medium")
def g_sun_medium(c):
    c.disc(0, 0, 4.4)
    sun_rays(c, 0, 0, 7.0, 8.8, width=2.6)


@glyph("moon")
def g_moon(c):
    crescent(c, -0.6, 0, 9.4, bite=(0.6, 0.42), bite_r=0.82)


@glyph("moon-star")
def g_moon_star(c):
    crescent(c, -2.0, -1.0, 8.4, bite=(0.6, 0.42), bite_r=0.82)
    pts = []
    for k in range(8):
        rr = 4.0 if k % 2 == 0 else 1.2
        a = math.radians(90 + 45 * k)
        pts.append((6.8 + rr * math.cos(a), 6.6 + rr * math.sin(a)))
    c.poly(pts)


@glyph("cloud")
def g_cloud(c):
    cloud(c, 0, 1.0)


@glyph("cloud-sun")
def g_cloud_sun(c):
    c.disc(-3.4, 4.0, 4.0)
    sun_rays(c, -3.4, 4.0, 6.0, 8.0, 8, 2.0, start=22.5)
    c.poly(cloud_points(2.2, -2.6, 0.82), RIM)
    cloud(c, 2.2, -2.2, 0.74)


@glyph("cloud-moon")
def g_cloud_moon(c):
    crescent(c, -3.0, 4.4, 5.4, bite=(0.6, 0.42), bite_r=0.82)
    c.poly(cloud_points(2.2, -2.6, 0.82), RIM)
    cloud(c, 2.2, -2.2, 0.74)


@glyph("cloud-fog")
def g_cloud_fog(c):
    cloud(c, 0, 5.0, 0.8)
    c.stroke([(-8.4, -4.0), (8.4, -4.0)], 2.4)
    c.stroke([(-5.4, -8.4), (8.4, -8.4)], 2.4)


def cloud_above(c):
    cloud(c, 0, 5.0, 0.86)


@glyph("cloud-drizzle")
def g_cloud_drizzle(c):
    cloud_above(c)
    for x, y in ((-5.4, -4.4), (0, -6.6), (5.4, -4.4), (-2.6, -9.6), (2.6, -9.6)):
        c.disc(x, y, 1.4)


@glyph("cloud-rain")
def g_cloud_rain(c):
    cloud_above(c)
    for x in (-5.4, 0, 5.4):
        c.stroke([(x + 0.8, -3.6), (x - 1.0, -9.6)], 2.2)


@glyph("cloud-hail")
def g_cloud_hail(c):
    cloud_above(c)
    for x, y in ((-5.4, -4.4), (0, -6.8), (5.4, -4.4), (-2.8, -9.8), (2.8, -9.8)):
        c.disc(x, y, 1.6)


@glyph("cloud-snow")
def g_cloud_snow(c):
    cloud_above(c)
    for x, y in ((-5.4, -5.6), (5.4, -5.6), (0, -8.2)):
        for a in (0, 60, 120):
            c.stroke(rotated([(x - 2.0, y), (x + 2.0, y)], a, (x, y)), 1.3)


@glyph("cloud-lightning")
def g_cloud_lightning(c):
    cloud_above(c)
    c.poly([(0.6, -0.4), (-4.0, -5.8), (-0.6, -5.8), (-2.4, -10.6), (3.8, -3.8), (0.4, -3.8), (2.6, -0.4)])


@glyph("wind")
def g_wind(c):
    c.stroke([(-10, 3.4), (5.0, 3.4)], 2.6)
    c.arc(5.0, 6.4, 3.0, -90, 150, 2.6)
    c.stroke([(-10, -1.6), (7.0, -1.6)], 2.6)
    c.arc(7.0, -4.8, 3.2, 90, -150, 2.6)
    c.stroke([(-10, -6.0), (-2.0, -6.0)], 2.6)


@glyph("thermometer")
def g_thermometer(c):
    c.stroke([(0, -4.6), (0, 7.6)], 6.0)
    c.disc(0, -6.0, 4.6)
    c.stroke([(0, -4.6), (0, 6.0)], 2.2, RIM)
    c.disc(0, -6.0, 2.4, RIM)
    c.disc(0, -6.0, 1.6)
    c.stroke([(0, -5.0), (0, 2.0)], 1.0)


@glyph("droplet")
def g_droplet(c):
    c.poly(drop_points(0, -3.4, 6.8))


@glyph("droplets")
def g_droplets(c):
    c.poly(drop_points(-3.2, -4.2, 5.4))
    c.poly(drop_points(4.6, 2.2, 4.4), RIM)
    c.poly(drop_points(4.6, 2.4, 3.6))


@glyph("waves")
def g_waves(c):
    for y in (5.6, 0, -5.6):
        pts = [(x / 4.0, y + 1.6 * math.sin(x / 4.0 * 0.75)) for x in range(-40, 41)]
        c.stroke(pts, 2.6)


@glyph("leaf")
def g_leaf(c):
    c.poly(rotated(circle_points(1.6, 1.6, 10.6, 5.6, 40), 45, (1.6, 1.6)))
    c.stroke([(-5.0, -5.0), (6.4, 6.4)], 1.6, RIM)
    c.stroke([(-5.4, -5.4), (-9.6, -9.6)], 2.4)

@glyph("sprout")
def g_sprout(c):
    c.stroke([(0, -9.4), (0, 2.0)], 2.6)
    c.poly(rotated(circle_points(-4.8, 4.6, 5.2, 2.6, 24), 30, (-4.8, 4.6)))
    c.poly(rotated(circle_points(4.8, 6.6, 5.2, 2.6, 24), -30, (4.8, 6.6)))
    c.stroke([(-6.6, -10), (6.6, -10)], 2.4)

@glyph("trees")
def g_trees(c):
    c.disc(4.0, 4.0, 6.0)
    c.stroke([(4.0, 0), (4.0, -10)], 2.6)
    c.poly([(-5.4, 8.4), (0.6, -3.6), (-11.4, -3.6)], RIM)
    c.poly([(-5.4, 7.0), (-0.6, -2.6), (-10.2, -2.6)])
    c.stroke([(-5.4, -2.6), (-5.4, -10)], 2.6)


@glyph("tree-pine")
def g_tree_pine(c):
    c.poly([(0, 10.4), (6.0, 2.4), (3.6, 2.4), (8.4, -4.4), (-8.4, -4.4), (-3.6, 2.4), (-6.0, 2.4)])
    c.rect(-1.6, -10, 1.6, -4.4)


@glyph("palmtree")
def g_palmtree(c):
    c.stroke(arc_points(9.0, -10, 9.6, 16, 180, 115, 10), 2.6)
    top = (9.0 + 9.6 * math.cos(math.radians(115)), -10 + 16 * math.sin(math.radians(115)))
    for a in (165, 120, 60, 15):
        t = math.radians(a)
        mid = (top[0] + 4.4 * math.cos(t), top[1] + 3.0 * math.sin(t) - 0.6)
        c.poly(rotated(circle_points(mid[0], mid[1], 5.0, 1.8, 20), a if a < 90 else a - 180, mid))
    c.stroke([(-9.6, -10), (9.6, -10)], 2.0)

@glyph("flower-2", "flower")
def g_flower(c):
    for k in range(5):
        a = math.radians(90 + 72 * k)
        c.disc(3.6 * math.cos(a), 4.2 + 3.6 * math.sin(a), 3.0)
    c.disc(0, 4.2, 2.2, RIM)
    c.disc(0, 4.2, 1.4)
    c.stroke([(0, 0), (0, -10)], 2.4)
    c.poly(rotated(arc_points(4.0, -5.4, 4.0, 1.8, 0, 360, 18), 30, (4.0, -5.4)))


@glyph("mountain")
def g_mountain(c):
    c.poly([(-10.6, -8.6), (-3.0, 7.6), (1.4, -0.6), (4.6, 3.6), (10.6, -8.6)])
    c.poly([(-5.6, 2.0), (-3.0, 7.6), (-0.4, 2.0), (-2.0, 3.2), (-3.0, 1.6), (-4.2, 3.2)], RIM)


@glyph("flame")
def g_flame(c):
    pts = [(0, 10.4), (3.4, 6.0), (6.6, 1.0), (7.4, -3.4)] + arc_points(0, -3.4, 7.4, 6.8, 0, -180, 18) + \
          [(-7.4, -3.4), (-6.6, 1.6), (-4.6, 4.0), (-3.8, 1.0), (-2.0, 4.8)]
    c.poly(pts)
    c.poly([(0, 2.6), (2.6, -1.4)] + arc_points(0, -5.4, 3.0, 3.2, 20, -200, 12) + [(-2.4, -2.8)], RIM)


@glyph("zap")
def g_zap(c):
    c.poly([(2.6, 10.6), (-7.6, -1.6), (-0.6, -1.6), (-2.6, -10.6), (7.6, 1.6), (0.6, 1.6)])


@glyph("wheat")
def g_wheat(c):
    c.stroke([(0, -10.4), (0, 9.6)], 2.0)
    for y in (6.0, 1.6, -2.8):
        for s in (-1, 1):
            c.poly(rotated(arc_points(s * 2.6, y, 3.2, 1.6, 0, 360, 14), s * 40, (s * 2.6, y)))
    c.poly(arc_points(0, 9.0, 1.6, 2.6, 0, 360, 14))


@glyph("fish")
def g_fish(c):
    c.poly(arc_points(0, 0, 8.0, 5.6, 0, 360, 30))
    c.poly([(6.0, 0), (11.0, 5.0), (11.0, -5.0)])
    c.disc(-4.4, 1.4, 1.3, RIM)


@glyph("rabbit")
def g_rabbit(c):
    c.ellipse(1.4, -3.4, 8.0, 6.0)
    c.disc(-6.0, 1.6, 4.0)
    c.poly(rotated(arc_points(-6.6, 7.4, 1.6, 4.4, 0, 360, 16), 18, (-6.6, 7.4)))
    c.poly(rotated(arc_points(-3.4, 7.0, 1.6, 4.2, 0, 360, 16), -10, (-3.4, 7.0)))
    c.disc(9.2, -1.6, 2.0)
    c.disc(-7.2, 2.2, 0.9, RIM)


@glyph("milk")
def g_milk(c):
    c.poly([(-5.6, -10), (5.6, -10), (5.6, 2.6), (3.0, 6.6), (3.0, 10), (-3.0, 10), (-3.0, 6.6), (-5.6, 2.6)])
    c.rect(-5.6, -5.6, 5.6, -0.6, RIM)
    c.stroke([(-3.0, 7.6), (3.0, 7.6)], 1.2, RIM)


# ---------------------------------------------------------------- utilities

@glyph("utility-pole")
def g_utility_pole(c):
    c.stroke([(0, 10.4), (0, -10.4)], 2.8)
    c.stroke([(-9.0, 7.0), (9.0, 7.0)], 2.6)
    c.stroke([(-6.4, 2.0), (6.4, 2.0)], 2.4)
    for x in (-8.0, 8.0):
        c.disc(x, 8.4, 1.4)
    for x in (-5.4, 5.4):
        c.disc(x, 3.4, 1.2)


@glyph("cable")
def g_cable(c):
    c.rect(-10, 3.4, -3.0, 9.6, radius=1.0)
    c.stroke([(-8.0, 9.6), (-8.0, 11.0)], 1.6)
    c.stroke([(-5.0, 9.6), (-5.0, 11.0)], 1.6)
    c.stroke([(-6.5, 3.4), (-6.5, -4.0)] + arc_points(-2.0, -4.0, 4.5, 4.5, 180, 360, 10) + [(2.5, 4.0)] +
             arc_points(6.6, 4.0, 4.1, 4.1, 180, 0, 10) + [(10.7, -2.0)], 2.4)
    c.rect(7.6, -9.8, 11.0, -2.6, radius=1.0)


@glyph("plug")
def g_plug(c):
    c.stroke([(-3.4, 10), (-3.4, 5.0)], 2.4)
    c.stroke([(3.4, 10), (3.4, 5.0)], 2.4)
    c.poly([(-7.0, 5.0), (7.0, 5.0), (7.0, 0.0), (2.6, -4.6), (-2.6, -4.6), (-7.0, 0.0)])
    c.stroke([(0, -4.6), (0, -10.4)], 2.6)


@glyph("plug-zap")
def g_plug_zap(c):
    c.stroke([(-5.4, 10), (-5.4, 5.4)], 2.2)
    c.stroke([(0.6, 10), (0.6, 5.4)], 2.2)
    c.poly([(-8.6, 5.4), (3.8, 5.4), (3.8, 0.8), (0.0, -3.4), (-4.8, -3.4), (-8.6, 0.8)])
    c.stroke([(-2.4, -3.4), (-2.4, -10.4)], 2.4)
    c.poly([(8.0, 2.6), (3.6, -3.4), (6.4, -3.4), (4.6, -9.6), (10.4, -2.6), (7.4, -2.6), (9.6, 2.6)])


@glyph("battery-charging")
def g_battery(c):
    c.stroke(rounded_rect(-10, -5.6, 6.6, 5.6, 1.4), 2.4, closed=True)
    c.rect(8.4, -2.6, 10.6, 2.6, radius=0.6)
    c.poly([(0.0, 4.6), (-4.6, -0.6), (-1.4, -0.6), (-2.8, -4.6), (2.8, 0.8), (-0.4, 0.8), (1.0, 4.6)])


@glyph("cylinder")
def g_cylinder(c):
    c.poly(arc_points(0, -6.6, 8.4, 3.4, 180, 360, 18) + arc_points(0, 6.6, 8.4, 3.4, 0, 180, 18))
    c.stroke(arc_points(0, 6.6, 8.4, 3.4, 180, 360, 18), 1.6, RIM)


@glyph("heater")
def g_heater(c):
    c.rect(-10, -7.4, 10, 6.6, radius=1.4)
    for x in (-5.6, -1.9, 1.9, 5.6):
        c.stroke([(x, -4.4), (x, 3.6)], 1.6, RIM)
    c.stroke([(-7.6, -7.4), (-7.6, -10)], 2.0)
    c.stroke([(7.6, -7.4), (7.6, -10)], 2.0)
    for x in (-4.0, 0.0, 4.0):
        c.stroke([(x, 8.4), (x + 1.0, 9.6), (x, 10.8)], 1.4)


@glyph("radio-tower")
def g_radio_tower(c):
    c.poly([(-1.2, 3.0), (1.2, 3.0), (5.4, -10.4), (2.8, -10.4), (0, 0.6), (-2.8, -10.4), (-5.4, -10.4)])
    c.stroke([(-3.4, -5.4), (3.4, -5.4)], 1.6)
    c.disc(0, 4.6, 2.4)
    c.arc(0, 4.6, 5.4, 140, 220, 2.2)
    c.arc(0, 4.6, 5.4, -40, 40, 2.2)
    c.arc(0, 4.6, 9.4, 145, 215, 2.2)
    c.arc(0, 4.6, 9.4, -35, 35, 2.2)


@glyph("satellite-dish")
def g_satellite_dish(c):
    bowl = rotated(arc_points(0, 0, 9.0, 9.0, 180, 360, 20), -40)
    c.poly(moved(bowl, -1.0, 1.6))
    c.stroke([(-1.0, 1.6), (4.4, 6.0)], 1.8)
    c.disc(4.8, 6.4, 2.0)
    c.stroke([(0.6, -2.0), (2.6, -10)], 2.6)
    c.stroke([(-2.6, -10), (7.6, -10)], 2.6)

@glyph("phone")
def g_phone(c):
    pts = [(-8.6, 6.8), (-5.4, 10), (-1.6, 6.2), (-4.0, 3.6), (-2.2, 0.0), (0.0, -2.2), (3.6, -4.0), (6.2, -1.6), (10, -5.4), (6.8, -8.6),
           (3.2, -9.4), (-2.4, -6.6), (-6.6, -2.4), (-9.4, 3.2)]
    c.poly(pts)


@glyph("tv")
def g_tv(c):
    c.rect(-10.4, -7.0, 10.4, 6.4, radius=1.6)
    c.rect(-8.2, -4.8, 8.2, 4.2, RIM, 0.6)
    c.stroke([(-4.6, 10.6), (0, 6.4), (4.6, 10.6)], 1.8)
    c.stroke([(-4.4, -9.6), (4.4, -9.6)], 2.0)


@glyph("monitor")
def g_monitor(c):
    c.rect(-10.4, -4.6, 10.4, 9.6, radius=1.4)
    c.rect(-8.4, -2.6, 8.4, 7.6, RIM, 0.4)
    c.rect(-1.4, -8.6, 1.4, -4.6)
    c.rect(-5.6, -10.4, 5.6, -8.4, radius=0.6)


@glyph("terminal")
def g_terminal(c):
    c.stroke([(-9.0, 7.0), (-2.4, 0.4), (-9.0, -6.2)], 3.0)
    c.stroke([(1.4, -7.4), (9.6, -7.4)], 3.0)


@glyph("nfc")
def g_nfc(c):
    c.disc(-6.0, 0, 2.2)
    for r in (4.6, 8.0, 11.2):
        c.arc(-6.0, 0, r, -45, 45, 2.2)


@glyph("lightbulb")
def g_lightbulb(c):
    c.poly(arc_points(0, 3.0, 7.0, 7.0, -40, 220, 28) + [(-3.4, -4.4), (3.4, -4.4)])
    c.rect(-3.4, -7.6, 3.4, -5.4)
    c.rect(-2.4, -10.2, 2.4, -8.4, radius=0.8)
    c.stroke([(-1.6, -2.6), (-1.6, 1.6), (1.6, 1.6), (1.6, -2.6)], 1.2, RIM)


@glyph("lamp")
def g_lamp(c):
    c.poly([(-4.4, 9.6), (4.4, 9.6), (7.6, 0.8), (-7.6, 0.8)])
    c.stroke([(0, 0.8), (0, -8.6)], 2.4)
    c.rect(-5.6, -10.4, 5.6, -8.0, radius=0.8)


@glyph("lamp-floor")
def g_lamp_floor(c):
    c.poly([(-3.4, 10.2), (3.4, 10.2), (5.6, 3.0), (-5.6, 3.0)])
    c.stroke([(0, 3.0), (0, -9.0)], 2.2)
    c.rect(-4.6, -10.6, 4.6, -8.6, radius=0.8)


# ---------------------------------------------------------------- things

@glyph("box")
def g_box(c):
    c.poly([(0, 10), (9.4, 5.2), (9.4, -5.2), (0, -10), (-9.4, -5.2), (-9.4, 5.2)])
    c.stroke([(-9.4, 5.2), (0, 0.4), (9.4, 5.2)], 1.6, RIM)
    c.stroke([(0, 0.4), (0, -10)], 1.6, RIM)


@glyph("package")
def g_package(c):
    g_box(c)
    c.stroke([(-4.8, 7.6), (4.6, 2.8), (4.6, -2.0)], 1.8, RIM)


@glyph("package-plus")
def g_package_plus(c):
    c.poly(moved([(0, 8), (7.6, 4.2), (7.6, -4.2), (0, -8), (-7.6, -4.2), (-7.6, 4.2)], -2.4, -1.6))
    c.stroke(moved([(-7.6, 4.2), (0, 0.4), (7.6, 4.2)], -2.4, -1.6), 1.4, RIM)
    c.stroke(moved([(0, 0.4), (0, -8)], -2.4, -1.6), 1.4, RIM)
    plus_badge(c, 6.8, 6.4)


@glyph("boxes")
def g_boxes(c):
    for x, y in ((-5.0, -5.2), (5.0, -5.2), (0, 4.4)):
        c.rect(x - 4.4, y - 4.2, x + 4.4, y + 4.2, radius=0.8)
        c.rect(x - 1.2, y + 1.6, x + 1.2, y + 4.2, RIM)


@glyph("container")
def g_container(c):
    c.rect(-10.4, -6.6, 10.4, 6.6, radius=0.8)
    for x in (-6.6, -3.3, 0, 3.3, 6.6):
        c.stroke([(x, -4.4), (x, 4.4)], 1.4, RIM)


@glyph("briefcase")
def g_briefcase(c):
    c.stroke([(-3.4, 6.0), (-3.4, 8.6), (3.4, 8.6), (3.4, 6.0)], 2.2)
    c.rect(-10, -8.6, 10, 6.0, radius=1.6)
    c.stroke([(-10, 0), (10, 0)], 1.6, RIM)
    c.rect(-1.6, -1.6, 1.6, 1.6)


@glyph("shopping-bag")
def g_shopping_bag(c):
    c.poly([(-8.0, 5.0), (8.0, 5.0), (9.0, -10), (-9.0, -10)])
    c.arc(0, 5.0, 4.0, 0, 180, 2.2)
    c.stroke([(-4.0, 5.0), (-4.0, 2.6)], 2.2)
    c.stroke([(4.0, 5.0), (4.0, 2.6)], 2.2)


@glyph("wallet")
def g_wallet(c):
    c.poly([(-8.8, 5.2), (5.6, 9.6), (6.6, 5.2)])
    c.rect(-10, -8.6, 9.0, 5.2, radius=1.8)
    c.rect(3.4, -3.4, 10.6, 1.6, RIM, 1.0)
    c.disc(6.4, -0.9, 1.3)


@glyph("coins")
def g_coins(c):
    for i in range(4):
        y = -8.0 + i * 3.0
        c.ellipse(-3.0, y, 6.6, 2.6)
        if i < 3:
            c.stroke(arc_points(-3.0, y + 0.6, 6.6, 2.6, 200, 340, 10), 1.2, RIM)
    c.disc(4.4, 4.0, 6.0, RIM)
    c.disc(4.4, 4.0, 5.0)
    c.ring(4.4, 4.0, 2.8, 1.2, RIM)

@glyph("piggy-bank")
def g_piggy_bank(c):
    c.ellipse(0, -0.6, 8.6, 6.8)
    c.rect(7.0, -2.6, 10.6, 1.6, radius=1.0)
    c.poly([(-3.6, 4.6), (-1.0, 9.0), (1.2, 5.4)])
    c.rect(-5.6, -9.6, -2.6, -5.0)
    c.rect(2.6, -9.6, 5.6, -5.0)
    c.stroke([(-3.0, 3.0), (2.4, 3.0)], 1.4, RIM)
    c.disc(4.6, 1.4, 1.0, RIM)
    c.arc(-10.0, 1.4, 2.0, 0, 200, 1.4)


@glyph("receipt")
def g_receipt(c):
    pts = [(-7.6, 10), (7.6, 10)]
    for i in range(7):
        x = 7.6 - i * 15.2 / 6
        pts.append((x, -10 + (2.0 if i % 2 else 0)))
    c.poly(pts)
    for y in (5.0, 1.0, -3.0):
        c.stroke([(-4.0, y), (4.0, y)], 1.6, RIM)


@glyph("ticket")
def g_ticket(c):
    pts = rounded_rect(-10.4, -6.6, 10.4, 6.6, 1.2)
    c.poly(pts)
    c.disc(-10.4, 0, 2.4, RIM)
    c.disc(10.4, 0, 2.4, RIM)
    dashes(c, [(3.4, -4.8), (3.4, 4.8)], 1.6, 1.6, 1.4, RIM)


@glyph("tag")
def g_tag(c):
    c.poly(moved(rotated([(-4.6, 9.0), (4.6, 9.0), (4.6, -3.0), (0, -8.6), (-4.6, -3.0)], 135), 0.4, -0.4))
    c.disc(-4.0, 4.0, 1.8, RIM)


@glyph("bookmark")
def g_bookmark(c):
    c.poly([(-6.6, 10), (6.6, 10), (6.6, -10), (0, -4.6), (-6.6, -10)])


@glyph("flag")
def g_flag(c):
    c.stroke([(-7.6, -10.4), (-7.6, 9.6)], 2.6)
    c.poly([(-7.6, 9.6), (-2.0, 10.4), (3.0, 8.0), (9.4, 9.2), (9.4, -0.6), (3.0, -1.8), (-2.0, 0.6), (-7.6, -0.2)])


@glyph("crown")
def g_crown(c):
    c.poly([(-10, 6.6), (-5.0, 0.6), (0, 8.6), (5.0, 0.6), (10, 6.6), (8.0, -6.0), (-8.0, -6.0)])
    c.rect(-8.0, -9.6, 8.0, -7.4, radius=0.8)
    for x, y in ((-10, 6.6), (0, 8.6), (10, 6.6)):
        c.disc(x, y, 1.6)


@glyph("trophy")
def g_trophy(c):
    c.poly([(-6.6, 9.6), (6.6, 9.6), (6.6, 4.0)] + arc_points(0, 4.0, 6.6, 7.6, 0, -180, 16))
    c.arc(-6.6, 5.6, 3.0, 90, 270, 2.0)
    c.arc(6.6, 5.6, 3.0, 90, -90, 2.0)
    c.rect(-1.6, -6.4, 1.6, -3.0)
    c.rect(-5.6, -10, 5.6, -6.6, radius=0.8)


@glyph("award")
def g_award(c):
    c.poly([(-5.0, -2.0), (-7.0, -10.4), (-2.4, -8.4), (0, -11), (2.4, -8.4), (7.0, -10.4), (5.0, -2.0)])
    c.disc(0, 3.4, 7.0)
    c.ring(0, 3.4, 3.6, 1.6, RIM)


@glyph("gem")
def g_gem(c):
    c.poly([(-5.4, 7.6), (5.4, 7.6), (10.4, 1.6), (0, -10), (-10.4, 1.6)])
    c.stroke([(-10.4, 1.6), (10.4, 1.6)], 1.4, RIM)
    c.stroke([(-2.6, 7.6), (-4.0, 1.6), (0, -9.0), (4.0, 1.6), (2.6, 7.6)], 1.2, RIM)


@glyph("key-round")
def g_key(c):
    c.disc(-4.6, 4.6, 6.0)
    c.disc(-6.0, 6.0, 1.8, RIM)
    c.stroke([(-1.0, 1.0), (9.0, -9.0)], 3.0)
    c.stroke([(5.0, -5.0), (7.6, -2.4)], 2.6)
    c.stroke([(7.6, -7.6), (9.6, -5.6)], 2.6)


@glyph("pickaxe")
def g_pickaxe(c):
    c.stroke(rotated(arc_points(0, -6.0, 12.0, 12.0, 60, 120, 12), 45), 3.6)
    c.stroke([(-5.0, 5.0), (8.6, -8.6)], 2.8)

@glyph("shovel")
def g_shovel(c):
    c.stroke([(-8.0, 8.0), (-2.0, 2.0)], 2.6)
    c.stroke([(-10.2, 5.8), (-5.8, 10.2)], 2.6)
    c.poly(moved(rotated([(-4.2, 3.4), (4.2, 3.4), (4.2, -3.6), (0, -8.0), (-4.2, -3.6)], 45), 3.2, -3.2))


@glyph("hammer")
def g_hammer(c):
    c.stroke([(-8.6, -8.6), (2.4, 2.4)], 3.0)
    c.poly(moved(rotated([(-7.0, -2.6), (5.6, -2.6), (5.6, 2.6), (-4.6, 2.6), (-7.0, 1.0)], 45), 4.4, 4.4))


@glyph("gavel")
def g_gavel(c):
    c.stroke([(-9.0, -7.4), (-0.6, 0.8)], 3.0)
    c.poly(moved(rotated(rounded_rect(-6.4, -3.0, 6.4, 3.0, 1.0), 45), 3.4, 4.6))
    c.stroke([(-1.0, -10), (10, -10)], 2.4)


@glyph("scale")
def g_scale(c):
    c.stroke([(0, 9.6), (0, -9.6)], 2.4)
    c.stroke([(-6.4, -10), (6.4, -10)], 2.4)
    c.stroke([(-8.6, 6.4), (8.6, 6.4)], 2.4)
    for s in (-1, 1):
        c.stroke([(s * 7.6, 6.4), (s * 10.4, 0.0), (s * 4.8, 0.0), (s * 7.6, 6.4)], 1.4)
        c.poly(arc_points(s * 7.6, 0.0, 3.0, 3.0, 180, 360, 10))


@glyph("eraser")
def g_eraser(c):
    pts = rotated(rounded_rect(-10.0, -4.0, 6.0, 4.0, 1.2), 40)
    c.poly(moved(pts, 2.0, 1.6))
    c.poly(moved(rotated([(-10.0, -4.0), (-3.0, -4.0), (-3.0, 4.0), (-10.0, 4.0)], 40), 2.0, 1.6), RIM)
    c.poly(moved(rotated([(-9.0, -2.8), (-4.0, -2.8), (-4.0, 2.8), (-9.0, 2.8)], 40), 2.0, 1.6))
    c.stroke([(-2.0, -10), (10.0, -10)], 2.0)


@glyph("paintbrush")
def g_paintbrush(c):
    c.stroke([(9.6, 9.6), (0.0, 0.0)], 3.0)
    c.poly(moved(rotated([(-3.4, 0), (3.4, 0), (3.4, -5.4), (0, -9.6), (-3.4, -5.4)], 45), -1.8, -1.0))


@glyph("pen-line")
def g_pen_line(c):
    c.poly(moved(rotated([(-2.4, 8.6), (2.4, 8.6), (2.4, -6.4), (0, -10), (-2.4, -6.4)], -45), -0.6, 1.8))
    c.stroke([(0.6, -9.6), (10, -9.6)], 2.4)


@glyph("ruler")
def g_ruler(c):
    pts = rotated(rounded_rect(-11.0, -4.0, 11.0, 4.0, 0.8), 45)
    c.poly(pts)
    for i in range(-3, 4):
        x = i * 2.8
        l = 3.2 if i % 2 == 0 else 1.8
        c.stroke(rotated([(x, 4.0), (x, 4.0 - l)], 45), 1.2, RIM)


@glyph("scroll-text")
def g_scroll(c):
    c.rect(-6.6, -8.6, 7.6, 9.6, radius=1.0)
    c.disc(-6.6, -8.6, 3.0)
    c.disc(7.6, 9.6, 2.4)
    for y in (5.0, 1.4, -2.2):
        c.stroke([(-3.0, y), (4.6, y)], 1.6, RIM)


@glyph("book-open")
def g_book_open(c):
    c.poly([(0, 6.0), (-4.0, 8.6), (-10.4, 8.6), (-10.4, -7.0), (-4.0, -7.0), (0, -9.4)])
    c.poly([(0, 6.0), (4.0, 8.6), (10.4, 8.6), (10.4, -7.0), (4.0, -7.0), (0, -9.4)])
    c.stroke([(0, 6.0), (0, -9.4)], 1.4, RIM)


@glyph("mail")
def g_mail(c):
    c.rect(-10.4, -7.6, 10.4, 7.6, radius=1.6)
    c.stroke([(-8.4, 5.4), (0, -0.6), (8.4, 5.4)], 2.0, RIM)


@glyph("calendar")
def g_calendar(c):
    c.rect(-9.6, -9.4, 9.6, 6.6, radius=1.6)
    c.rect(-7.6, -7.4, 7.6, 2.6, RIM)
    c.stroke([(-4.6, 9.6), (-4.6, 5.0)], 2.4)
    c.stroke([(4.6, 9.6), (4.6, 5.0)], 2.4)
    for x in (-4.4, 0, 4.4):
        for y in (-0.4, -4.6):
            c.rect(x - 1.2, y - 1.2, x + 1.2, y + 1.2)


@glyph("timer")
def g_timer(c):
    c.ring(0, -1.4, 8.2, 2.6)
    c.stroke([(-3.0, 10.0), (3.0, 10.0)], 2.4)
    c.stroke([(0, -1.4), (3.4, 2.6)], 2.4)


@glyph("gauge")
def g_gauge(c):
    c.poly(arc_points(0, -3.4, 10.4, 10.4, 0, 180, 24))
    c.poly(arc_points(0, -3.4, 6.6, 6.6, 0, 180, 18), RIM)
    c.rect(-10.4, -5.0, 10.4, -3.4)
    c.stroke([(0, -3.4), (5.0, 3.4)], 2.4)
    c.disc(0, -3.4, 2.0)


@glyph("camera")
def g_camera(c):
    c.rect(-10.4, -8.0, 10.4, 5.6, radius=1.8)
    c.poly([(-4.4, 5.0), (-2.6, 8.4), (2.6, 8.4), (4.4, 5.0)])
    c.disc(0, -1.4, 4.8, RIM)
    c.disc(0, -1.4, 3.0)


@glyph("switch-camera")
def g_switch_camera(c):
    g_camera(c)
    c.disc(0, -1.4, 3.0, RIM)
    arrow_head(c, (2.6, -1.4), 0, 3.0)
    arrow_head(c, (-2.6, -1.4), 180, 3.0)


@glyph("image-down")
def g_image_down(c):
    c.rect(-10.4, -6.0, 6.0, 9.4, radius=1.4)
    c.poly([(-8.4, -4.0), (-3.6, 2.0), (-0.4, -1.0), (1.6, 0.6), (4.0, -4.0)], RIM)
    c.disc(1.0, 5.4, 1.6, RIM)
    c.disc(6.8, -5.4, 5.0, RIM)
    arrow(c, (6.8, -1.6), (6.8, -9.8), 2.2, 5.0)


@glyph("aperture")
def g_aperture(c):
    c.disc(0, 0, 9.8)
    for k in range(6):
        a = math.radians(60 * k)
        p0 = (3.6 * math.cos(a), 3.6 * math.sin(a))
        p1 = (p0[0] + 9.0 * math.cos(a + math.radians(110)), p0[1] + 9.0 * math.sin(a + math.radians(110)))
        c.stroke([p0, p1], 1.4, RIM)
    c.poly(circle_points(0, 0, 3.6, 3.6, 6, start=0), RIM)


@glyph("headphones")
def g_headphones(c):
    c.arc(0, -1.0, 8.6, 0, 180, 2.6)
    c.rect(-10.6, -9.6, -5.0, -1.0, radius=1.6)
    c.rect(5.0, -9.6, 10.6, -1.0, radius=1.6)


@glyph("volume-2")
def g_volume(c):
    c.poly([(-10.0, -3.6), (-5.6, -3.6), (0.0, -8.6), (0.0, 8.6), (-5.6, 3.6), (-10.0, 3.6)])
    c.arc(1.4, 0, 4.4, -50, 50, 2.2)
    c.arc(1.4, 0, 8.4, -50, 50, 2.2)


@glyph("music")
def g_music(c):
    c.poly([(-4.6, 7.0), (8.6, 10.4), (8.6, 6.4), (-4.6, 3.0)])
    c.stroke([(-4.6, 7.0), (-4.6, -6.0)], 2.4)
    c.stroke([(8.6, 9.4), (8.6, -3.0)], 2.4)
    c.ellipse(-7.2, -6.6, 3.4, 2.8)
    c.ellipse(6.0, -3.6, 3.4, 2.8)


@glyph("megaphone")
def g_megaphone(c):
    c.poly([(-9.6, -3.4), (-9.6, 3.4), (-4.6, 3.4), (7.0, 9.4), (7.0, -9.4), (-4.6, -3.4)])
    c.rect(8.4, -3.0, 10.6, 3.0, radius=0.8)
    c.poly([(-7.6, -3.4), (-3.4, -3.4), (-2.0, -10.0), (-5.4, -10.0)])


@glyph("message-circle")
def g_message(c):
    c.disc(0.6, 1.0, 9.0)
    c.poly([(-8.6, -10.4), (-3.0, -6.4), (-6.0, -3.0)])


@glyph("siren")
def g_siren(c):
    c.poly([(-6.4, -5.6), (6.4, -5.6), (6.4, 0)] + arc_points(0, 0, 6.4, 6.4, 0, 180, 16))
    c.rect(-9.4, -10, 9.4, -6.6, radius=0.8)
    c.arc(0, -0.4, 3.0, 100, 170, 1.4, RIM)
    c.stroke([(0, 9.6), (0, 11.0)], 2.0)
    c.stroke([(-8.6, 6.6), (-9.8, 7.6)], 2.0)
    c.stroke([(8.6, 6.6), (9.8, 7.6)], 2.0)


@glyph("shield")
def g_shield(c):
    c.poly([(0, 10.4), (8.6, 7.0), (8.6, 0.0)] + arc_points(0, 0, 8.6, 10.4, 0, -180, 18)[1:-1] + [(-8.6, 0.0), (-8.6, 7.0)])


@glyph("shield-check")
def g_shield_check(c):
    g_shield(c)
    c.stroke([(-4.0, 0.6), (-1.0, -2.6), (4.4, 3.0)], 2.4, RIM)


@glyph("heart-pulse")
def g_heart_pulse(c):
    c.poly(heart_points(0, 1.4, 1.15))
    c.stroke([(-6.6, 0.6), (-3.6, 0.6), (-2.0, 3.6), (0.4, -3.6), (2.4, 0.6), (6.6, 0.6)], 1.8, RIM)


@glyph("stethoscope")
def g_stethoscope(c):
    c.stroke([(-7.0, 9.6), (-7.0, 1.6)] + arc_points(-2.4, 1.6, 4.6, 4.6, 180, 360, 10) + [(2.2, 9.6)], 2.2)
    c.stroke([(-2.4, -3.0), (-2.4, -6.0)] + arc_points(2.4, -6.0, 4.8, 4.0, 180, 360, 10) + [(7.2, -1.0)], 2.2)
    c.disc(7.2, 1.4, 3.0)
    c.disc(7.2, 1.4, 1.2, RIM)


@glyph("pill")
def g_pill(c):
    pts = rotated(rounded_rect(-10, -4.4, 10, 4.4, 4.4), 45)
    c.poly(pts)
    c.stroke(rotated([(0, -4.4), (0, 4.4)], 45), 1.4, RIM)


@glyph("flask-conical")
def g_flask(c):
    c.poly([(-3.0, 9.4), (3.0, 9.4), (3.0, 2.6), (9.4, -8.0), (8.4, -10), (-8.4, -10), (-9.4, -8.0), (-3.0, 2.6)])
    c.poly([(-5.8, -3.0), (5.8, -3.0), (7.4, -7.6), (-7.4, -7.6)], RIM)
    c.stroke([(-4.6, 9.6), (4.6, 9.6)], 2.0)


@glyph("shirt")
def g_shirt(c):
    c.poly([(-3.6, 9.4), (-10.6, 5.6), (-8.0, 0.0), (-6.0, 1.0), (-6.0, -10), (6.0, -10), (6.0, 1.0), (8.0, 0.0), (10.6, 5.6),
            (3.6, 9.4), (0, 6.6)])


@glyph("utensils")
def g_utensils(c):
    c.stroke([(-5.0, 9.6), (-5.0, -10)], 2.4)
    c.poly([(-8.4, 9.6), (-7.6, 9.6), (-7.6, 4.0), (-2.4, 4.0), (-2.4, 9.6), (-1.6, 9.6), (-1.6, 2.6)] + arc_points(-5.0, 2.6, 3.4, 3.0, 0, -180, 8))
    c.stroke([(5.6, -10), (5.6, 10)], 2.4)
    c.poly([(5.6, 10.0)] + arc_points(5.6, 3.0, 3.6, 7.0, 90, 270, 12)[1:] + [(5.6, -1.0)])


@glyph("armchair")
def g_armchair(c):
    c.rect(-6.6, -2.0, 6.6, 8.6, radius=2.0)
    c.rect(-10.4, -6.6, -5.6, 2.4, radius=2.2)
    c.rect(5.6, -6.6, 10.4, 2.4, radius=2.2)
    c.rect(-7.0, -6.6, 7.0, -1.0, radius=0.8)
    c.stroke([(-8.0, -6.6), (-8.0, -9.6)], 2.0)
    c.stroke([(8.0, -6.6), (8.0, -9.6)], 2.0)


@glyph("sofa")
def g_sofa(c):
    c.rect(-8.0, -1.0, 8.0, 6.4, radius=1.8)
    c.rect(-10.6, -6.4, -6.4, 2.0, radius=2.0)
    c.rect(6.4, -6.4, 10.6, 2.0, radius=2.0)
    c.rect(-7.6, -6.4, 7.6, -1.4, radius=0.8)
    c.stroke([(0, -1.4), (0, 6.0)], 1.2, RIM)
    c.stroke([(-8.6, -6.4), (-8.6, -9.4)], 2.0)
    c.stroke([(8.6, -6.4), (8.6, -9.4)], 2.0)


@glyph("dices")
def g_dices(c):
    c.poly(moved(rotated(rounded_rect(-5.6, -5.6, 5.6, 5.6, 1.6), -15), -3.4, -3.4))
    for dx, dy in ((-2.4, 2.4), (2.4, -2.4), (0, 0)):
        p = moved(rotated([(dx, dy)], -15), -3.4, -3.4)[0]
        c.disc(p[0], p[1], 1.2, RIM)
    c.poly(moved(rotated(rounded_rect(-4.6, -4.6, 4.6, 4.6, 1.4), 20), 5.4, 5.4), RIM)
    c.poly(moved(rotated(rounded_rect(-3.8, -3.8, 3.8, 3.8, 1.2), 20), 5.4, 5.4))
    for dx, dy in ((-1.6, 1.6), (1.6, -1.6)):
        p = moved(rotated([(dx, dy)], 20), 5.4, 5.4)[0]
        c.disc(p[0], p[1], 1.0, RIM)


@glyph("gamepad-2")
def g_gamepad(c):
    c.poly(rounded_rect(-10.4, -6.6, 10.4, 5.4, 4.6))
    c.stroke([(-6.4, -0.6), (-2.6, -0.6)], 1.8, RIM)
    c.stroke([(-4.5, -2.5), (-4.5, 1.3)], 1.8, RIM)
    c.disc(4.0, 0.6, 1.3, RIM)
    c.disc(6.6, -1.8, 1.3, RIM)


@glyph("bot")
def g_bot(c):
    c.rect(-8.6, -9.0, 8.6, 4.6, radius=2.4)
    c.stroke([(0, 4.6), (0, 8.4)], 2.0)
    c.disc(0, 9.4, 1.8)
    c.disc(-3.6, -1.6, 1.8, RIM)
    c.disc(3.6, -1.6, 1.8, RIM)
    c.stroke([(-10.6, -1.0), (-10.6, -5.0)], 2.0)
    c.stroke([(10.6, -1.0), (10.6, -5.0)], 2.0)
    c.stroke([(-2.4, -6.0), (2.4, -6.0)], 1.4, RIM)


@glyph("smile")
def g_smile(c):
    c.disc(0, 0, 9.6)
    c.disc(-3.4, 2.6, 1.4, RIM)
    c.disc(3.4, 2.6, 1.4, RIM)
    c.arc(0, 0, 5.2, 210, 330, 1.8, RIM)


@glyph("thumbs-up")
def g_thumbs_up(c):
    c.rect(-10.4, -9.6, -6.0, 1.6, radius=0.8)
    c.poly([(-4.6, -9.6), (6.0, -9.6), (8.4, -7.6), (10.2, -0.6), (9.0, 2.4), (2.6, 2.4), (3.4, 6.6), (2.0, 9.8),
            (0.0, 9.8), (-0.6, 6.0), (-4.6, 1.6)])


@glyph("thumbs-down")
def g_thumbs_down(c):
    c.rect(-10.4, -1.6, -6.0, 9.6, radius=0.8)
    c.poly([(-4.6, 9.6), (6.0, 9.6), (8.4, 7.6), (10.2, 0.6), (9.0, -2.4), (2.6, -2.4), (3.4, -6.6), (2.0, -9.8),
            (0.0, -9.8), (-0.6, -6.0), (-4.6, -1.6)])


@glyph("vote")
def g_vote(c):
    c.rect(-9.4, -10, 9.4, -0.6, radius=1.0)
    c.stroke([(-4.0, -3.0), (4.0, -3.0)], 1.6, RIM)
    c.poly(moved(rotated(rounded_rect(-4.4, -3.6, 4.4, 5.4, 0.6), -12), 0.4, 3.0))
    c.stroke(moved(rotated([(-2.4, 1.0), (-0.6, -0.8), (2.6, 2.6)], -12), 0.4, 3.0), 1.4, RIM)


@glyph("chart-column")
def g_chart_column(c):
    c.stroke([(-10, 10), (-10, -10), (10, -10)], 2.2)
    for x, h in ((-5.0, 6.6), (0.4, 12.4), (5.8, 9.0)):
        c.rect(x - 2.0, -7.6, x + 2.0, -7.6 + h, radius=0.6)


@glyph("chart-no-axes-column")
def g_chart_bars(c):
    for x, h in ((-6.6, 10.0), (0, 18.6), (6.6, 13.4)):
        c.rect(x - 2.4, -9.6, x + 2.4, -9.6 + h, radius=0.8)


@glyph("folder")
def g_folder(c):
    c.poly([(-10.4, -8.6), (10.4, -8.6), (10.4, 5.4), (-0.4, 5.4), (-2.6, 8.4), (-10.4, 8.4)])
    c.stroke([(-10.4, 3.6), (10.4, 3.6)], 1.2, RIM)


@glyph("folder-open")
def g_folder_open(c):
    c.poly([(-10.4, -8.6), (-10.4, 8.4), (-2.6, 8.4), (-0.4, 5.4), (7.6, 5.4), (7.6, 1.6), (-5.0, 1.6)])
    c.poly([(-10.4, -8.6), (6.6, -8.6), (11.0, 1.6), (-5.0, 1.6)], RIM)
    c.poly([(-9.4, -8.6), (6.6, -8.6), (10.6, 0.4), (-5.4, 0.4)])


@glyph("cog")
def g_cog(c):
    gear(c, 0, 0, 7.0, 10.0, 10, hole=3.0)


@glyph("recycle")
def g_recycle(c):
    circling(c, 7.6, (110, 230, 350), 75, 5.4, 2.8)

# ---------------------------------------------------------------- bridges, lanes and turns (the game's own)

def piers(c, xs, top, width=2.4):
    for x in xs:
        c.stroke([(x, top), (x, -10.2)], width)


@glyph("os-bridge-auto")
def g_bridge_auto(c):
    bridge_deck(c, 0.6)
    piers(c, (-6.0, 6.0), 0.6)
    pts = []
    for k in range(8):
        rr = 4.6 if k % 2 == 0 else 1.4
        a = math.radians(90 + 45 * k)
        pts.append((rr * math.cos(a), 7.0 + rr * math.sin(a)))
    c.poly(pts)


@glyph("os-bridge-viaduct")
def g_bridge_viaduct(c):
    bridge_deck(c, 4.6)
    for x in (-6.6, 0, 6.6):
        c.rect(x - 1.6, -10.2, x + 1.6, 4.6)


@glyph("os-bridge-girder")
def g_bridge_girder(c):
    c.poly([(-10.4, 6.0), (10.4, 6.0), (10.4, 1.0)] + arc_points(0, 12, 11.4, 12.4, -6, -174, 20)[1:-1] + [(-10.4, 1.0)])
    piers(c, (-8.6, 8.6), 0.0, 2.6)


@glyph("os-bridge-arch")
def g_bridge_arch(c):
    bridge_deck(c, 7.0)
    c.stroke(arc_points(0, -10.2, 10.4, 15.0, 180, 0, 24), 2.6)
    for x in (-6.0, 0.0, 6.0):
        c.stroke([(x, 7.0), (x, -10.2 + 15.0 * math.sqrt(max(0.0, 1 - (x / 10.4) ** 2)))], 1.6)


# The other arches and the canal bridges (#1765).
@glyph("os-bridge-stone-arch")
def g_bridge_stone_arch(c):
    # One low vault in a solid wall, humped over it, with the joints of its ring.
    c.poly([(-11.0, -10.0), (-11.0, 3.0), (-6.0, 5.4), (0.0, 7.0), (6.0, 5.4), (11.0, 3.0), (11.0, -10.0), (7.6, -10.0), (7.6, -6.0)]
           + arc_points(0, -6.0, 7.6, 8.0, 0, 180, 24)[1:-1] + [(-7.6, -6.0), (-7.6, -10.0)])
    for a in (35, 63, 90, 117, 145):
        x, y = math.cos(math.radians(a)), math.sin(math.radians(a))
        c.stroke([(7.8 * x, -6.0 + 8.2 * y), (10.0 * x, -6.0 + 10.8 * y)], 0.9, RIM)


@glyph("os-bridge-brick-arch")
def g_bridge_brick_arch(c):
    # Round vaults in a row on tall piers.
    pts = [(-11.0, -10.4), (-11.0, 9.0), (11.0, 9.0), (11.0, -10.4), (9.6, -10.4)]
    for x in (6.2, 0.0, -6.2):
        pts += [(x + 2.3, -10.4), (x + 2.3, 2.6)] + arc_points(x, 2.6, 2.3, 2.9, 0, 180, 14)[1:-1] + [(x - 2.3, 2.6), (x - 2.3, -10.4)]
    c.poly(pts)


@glyph("os-bridge-concrete-deck-arch")
def g_bridge_concrete_deck_arch(c):
    # A slender arch that runs into the road at its crown, on many thin columns.
    c.rect(-11.0, 6.2, 11.0, 9.0, radius=0.6)
    line = lambda x: 6.0 - 15.0 * (x / 10.6) ** 2
    c.stroke([(x * 0.53, line(x * 0.53)) for x in range(-20, 21)], 2.6)
    for x in (-10.0, -7.4, -4.8, 4.8, 7.4, 10.0):
        c.stroke([(x, 6.6), (x, line(x))], 1.3)


@glyph("os-bridge-steel-deck-arch")
def g_bridge_steel_deck_arch(c):
    # The arch is a truss of two lines and a zigzag between.
    c.rect(-11.0, 7.4, 11.0, 10.0, radius=0.6)
    top = lambda x: 5.8 - 11.0 * (x / 10.4) ** 2
    low = lambda x: 1.6 - 11.6 * (x / 9.0) ** 2
    c.stroke([(x * 0.52, top(x * 0.52)) for x in range(-20, 21)], 1.7)
    c.stroke([(x * 0.45, low(x * 0.45)) for x in range(-20, 21)], 1.7)
    c.stroke([(-9.6, top(-9.6)), (-7.6, low(-7.6)), (-6.0, top(-6.0)), (-4.0, low(-4.0)), (-2.0, top(-2.0)), (0.0, low(0.0)), (2.0, top(2.0)), (4.0, low(4.0)),
              (6.0, top(6.0)), (7.6, low(7.6)), (9.6, top(9.6))], 1.2)
    for x in (-9.0, -4.6, 0.0, 4.6, 9.0):
        c.stroke([(x, 8.0), (x, top(x))], 1.4)


@glyph("os-bridge-half-through-arch")
def g_bridge_half_through_arch(c):
    # The arch springs below the road and rises through it.
    c.rect(-11.0, -3.6, 11.0, -1.0, radius=0.6)
    line = lambda x: 9.0 - 18.6 * (x / 9.6) ** 2
    c.stroke([(x * 0.48, line(x * 0.48)) for x in range(-20, 21)], 2.6)
    for x in (-4.4, -1.5, 1.5, 4.4):
        c.stroke([(x, -2.0), (x, line(x))], 1.3)


@glyph("os-bridge-tied-arch")
def g_bridge_tied_arch(c):
    # The arch stands on the road's own ends, with upright hangers.
    c.rect(-11.0, -5.2, 11.0, -2.0, radius=0.6)
    line = lambda x: 8.6 - 12.0 * (x / 9.8) ** 2
    c.stroke([(x * 0.49, line(x * 0.49)) for x in range(-20, 21)], 2.6)
    for x in (-6.0, -3.0, 0.0, 3.0, 6.0):
        c.stroke([(x, -3.0), (x, line(x))], 1.3)
    piers(c, (-9.0, 9.0), -4.0, 2.8)


@glyph("os-bridge-network-arch")
def g_bridge_network_arch(c):
    # As the tied arch, its hangers crossing.
    c.rect(-11.0, -4.8, 11.0, -2.4, radius=0.6)
    line = lambda x: 8.8 - 12.0 * (x / 9.8) ** 2
    c.stroke([(x * 0.49, line(x * 0.49)) for x in range(-20, 21)], 2.2)
    for x in (-7.4, -2.0, 3.4):
        for s in (-1, 1):
            top = min((abs(line(x + 0.62 * h) - (-3.0 + h)), h) for h in [i * 0.25 for i in range(4, 46)] if abs(x + 0.62 * h) <= 9.4)[1]
            c.stroke([(s * x, -3.0), (s * (x + 0.62 * top), -3.0 + top)], 1.2)
    piers(c, (-9.0, 9.0), -4.0, 2.8)


@glyph("os-bridge-glulam-arch")
def g_bridge_glulam_arch(c):
    # Two bowed ribs of timber that meet at a hinge under the road, on hinges at their feet.
    c.rect(-11.0, 6.6, 11.0, 9.4, radius=0.6)
    for s in (-1, 1):
        c.stroke([(s * 9.6, -8.0), (s * 7.4, -2.6), (s * 4.2, 1.2), (0.0, 3.2)], 3.0)
        c.stroke([(s * 9.6, 7.0), (s * 9.6, -5.0)], 1.5)
        c.stroke([(s * 5.0, 7.0), (s * 5.0, 1.0)], 1.5)
        c.stroke([(s * 9.6, 6.6), (s * 5.4, 1.6)], 1.1)
        c.disc(s * 9.4, -8.0, 2.3)
        c.disc(s * 9.4, -8.0, 0.9, RIM)
    c.disc(0.0, 3.4, 2.3)
    c.disc(0.0, 3.4, 0.9, RIM)


def canal_boat(c, water):
    """A boat seen from ahead, afloat between a trough's walls."""
    c.poly([(-4.6, water + 2.2), (4.6, water + 2.2), (3.2, water - 2.4), (-3.2, water - 2.4)])
    c.rect(-2.6, water + 2.0, 2.6, water + 6.4, radius=0.6)
    c.rect(-1.5, water + 3.8, 1.5, water + 5.4, RIM)
    for s in (-1, 1):
        c.stroke([(s * 5.0, water), (s * 8.0, water)], 1.3)


@glyph("os-bridge-canal-bridge-concrete")
def g_bridge_canal_concrete(c):
    # A canal's trough of concrete across two columns, a boat in it.
    canal_boat(c, 3.0)
    c.poly([(-11.0, 5.6), (-8.4, 5.6), (-7.6, -1.6), (7.6, -1.6), (8.4, 5.6), (11.0, 5.6), (9.2, -4.8), (-9.2, -4.8)])
    piers(c, (-5.4, 5.4), -4.0, 3.4)


@glyph("os-bridge-canal-bridge-steel")
def g_bridge_canal_steel(c):
    # The same of steel: thin walls on girders, on one broad pier.
    canal_boat(c, 4.0)
    c.stroke([(-10.0, 7.0), (-10.0, -0.6), (10.0, -0.6), (10.0, 7.0)], 1.9)
    for x in (-9.0, -4.5, 0.0, 4.5, 9.0):
        c.stroke([(x, -1.0), (x, -4.4)], 1.5)
        c.stroke([(x - 1.2, -4.4), (x + 1.2, -4.4)], 1.2)
    c.rect(-9.6, -10.4, 9.6, -6.0)


@glyph("os-bridge-cable-stayed")
def g_bridge_cable_stayed(c):
    bridge_deck(c, -2.6)
    for x in (-5.0, 5.0):
        c.stroke([(x, 10.4), (x, -10.2)], 2.6)
        for d in (-4.4, -2.0, 2.0, 4.4):
            c.stroke([(x, 9.0 - abs(d) * 0.3), (x + d * 1.15, -2.6)], 1.2)


@glyph("os-bridge-suspension")
def g_bridge_suspension(c):
    bridge_deck(c, -2.6)
    for x in (-6.0, 6.0):
        c.stroke([(x, 10.4), (x, -10.2)], 2.6)
    c.stroke([(x, 9.6 - 9.0 * (1 - (x / 6.0) ** 2)) for x in [i * 0.5 for i in range(-12, 13)]], 1.8)
    c.stroke([(-6.0, 9.6), (-10.6, 1.0)], 1.8)
    c.stroke([(6.0, 9.6), (10.6, 1.0)], 1.8)
    for x in (-3.0, 0.0, 3.0):
        c.stroke([(x, 9.6 - 9.0 * (1 - (x / 6.0) ** 2)), (x, -2.6)], 1.2)


# The movable spans, the piers and the rest of the bridge menu (#1765): a design's glyph is os-bridge- and its key with
# dashes, a pier's os-pier- and its word (BridgeFormSpec.Glyph, BridgePiers.Word).
@glyph("os-bridge-bascule")
def g_bridge_bascule(c):
    # Two leaves tipped up over the channel, on their piers.
    for s in (-1, 1):
        c.stroke([(s * 10.4, -2.0), (s * 7.0, -2.0), (s * 1.6, 7.6)], 2.8)
        c.rect(min(s * 5.2, s * 8.8), -10.2, max(s * 5.2, s * 8.8), -2.0)


@glyph("os-bridge-swing")
def g_bridge_swing(c):
    # Seen from above: the road stops at both banks, the span turned on its round pier.
    for s in (-1, 1):
        c.rect(min(s * 11.0, s * 7.4), -2.6, max(s * 11.0, s * 7.4), 2.6)
    c.stroke([(-4.2, -8.6), (4.2, 8.6)], 5.0)
    c.disc(0, 0, 1.9, RIM)


@glyph("os-bridge-vertical-lift")
def g_bridge_vertical_lift(c):
    # Two towers, the span raised between them.
    for s in (-1, 1):
        c.rect(min(s * 5.4, s * 8.2), -10.2, max(s * 5.4, s * 8.2), 10.2)
        c.stroke([(s * 11.0, -4.6), (s * 7.0, -4.6)], 2.6)
    c.stroke([(-5.0, 4.0), (5.0, 4.0)], 3.0)
    arrow(c, (0.0, -7.4), (0.0, 1.0), 2.0, 4.6)


# Beams, trusses and trestles (#1765).
def feet(c, xs, top, half=1.4):
    for x in xs:
        c.rect(x - half, -10.2, x + half, top)


@glyph("os-bridge-concrete-slab")
def g_bridge_concrete_slab(c):
    # One plain slab on two thin walls.
    c.rect(-11.0, 1.4, 11.0, 6.0, radius=0.6)
    feet(c, (-7.0, 7.0), 2.0, 1.3)


@glyph("os-bridge-rigid-frame")
def g_bridge_rigid_frame(c):
    # The slab and its legs in one, thicker at the corners.
    c.poly([(-10.6, 7.6), (10.6, 7.6), (9.6, -10.2), (6.8, -10.2), (6.2, 0.2), (3.4, 3.4), (-3.4, 3.4), (-6.2, 0.2), (-6.8, -10.2), (-9.6, -10.2)])


@glyph("os-bridge-integral-beam")
def g_bridge_integral_beam(c):
    # The beam let into the two banks, without a joint.
    c.rect(-8.0, 1.4, 8.0, 7.0)
    for s in (-1, 1):
        c.poly([(s * 11.2, 7.0), (s * 6.6, 7.0), (s * 6.6, -10.2), (s * 11.2, -10.2)])
    c.stroke([(-6.0, 3.0), (6.0, 3.0)], 0.9, RIM)


@glyph("os-bridge-plate-girder")
def g_bridge_plate_girder(c):
    # A steel I along the road, its web stiffened.
    c.rect(-11.0, 6.2, 11.0, 8.8, radius=0.5)
    c.rect(-10.2, -1.8, 10.2, 0.4, radius=0.5)
    for x in (-8.6, -4.3, 0.0, 4.3, 8.6):
        c.stroke([(x, 6.4), (x, -0.6)], 1.7)
    feet(c, (-8.0, 8.0), -2.4, 1.6)


@glyph("os-bridge-half-through-girder")
def g_bridge_half_through_girder(c):
    # From the front: a train between two girders.
    for s in (-1, 1):
        c.stroke([(s * 9.2, -6.4), (s * 9.2, 1.6)], 1.8)
        c.stroke([(s * 7.4, 1.8), (s * 11.0, 1.8)], 1.9)
    c.rect(-11.0, -9.2, 11.0, -6.2, radius=0.5)
    c.poly([(-4.8, -4.8), (4.8, -4.8), (4.8, 7.4), (2.8, 9.8), (-2.8, 9.8), (-4.8, 7.4)])
    c.rect(-3.0, 3.0, 3.0, 6.8, RIM)


@glyph("os-bridge-box-girder")
def g_bridge_box_girder(c):
    # Its cross-section: a hollow box under wide wings.
    c.poly([(-11.2, 6.6), (11.2, 6.6), (11.2, 4.4), (6.4, 3.0), (4.4, -4.6), (-4.4, -4.6), (-6.4, 3.0), (-11.2, 4.4)])
    c.poly([(-3.8, 2.8), (3.8, 2.8), (2.6, -2.2), (-2.6, -2.2)], RIM)
    c.rect(-2.0, -10.2, 2.0, -5.6)


@glyph("os-bridge-cantilever-box")
def g_bridge_cantilever_box(c):
    # Two arms reaching out from their piers, about to meet.
    for s in (-1, 1):
        c.poly([(s * 0.7, 7.0), (s * 11.2, 7.0), (s * 11.2, 2.6), (s * 7.6, -0.6), (s * 5.4, -0.6), (s * 0.7, 4.2)])
        c.rect(min(s * 5.0, s * 8.0), -10.2, max(s * 5.0, s * 8.0), 0.0)


@glyph("os-bridge-segmental-box")
def g_bridge_segmental_box(c):
    # A deck of pieces side by side.
    for k in range(5):
        x = -11.0 + 4.5 * k
        c.rect(x, 1.2, x + 3.8, 7.0, radius=0.3)
    feet(c, (-8.0, 8.0), 0.2, 1.6)


@glyph("os-bridge-green-bridge")
def g_bridge_green_bridge(c):
    # Trees on a slab over the road.
    c.rect(-11.0, -3.6, 11.0, 0.2, radius=0.6)
    for x, r in ((-6.6, 3.2), (0.6, 3.8), (7.0, 2.8)):
        c.rect(x - 0.8, 0.0, x + 0.8, 4.0)
        c.disc(x, 3.2 + r, r)
    feet(c, (-9.0, 9.0), -3.0, 1.4)


@glyph("os-bridge-steel-trestle")
def g_bridge_steel_trestle(c):
    # One braced tower with leaning legs.
    c.rect(-11.0, 6.2, 11.0, 9.4, radius=0.5)
    for s in (-1, 1):
        c.stroke([(s * 3.2, 6.4), (s * 7.4, -10.2)], 2.0)
    c.stroke([(-5.2, -1.6), (5.2, -1.6)], 1.6)
    c.stroke([(-3.4, 5.4), (5.2, -1.6), (-7.0, -9.4)], 1.4)
    c.stroke([(3.4, 5.4), (-5.2, -1.6), (7.0, -9.4)], 1.4)


@glyph("os-bridge-timber-trestle")
def g_bridge_timber_trestle(c):
    # Rows of posts close together, braced.
    c.rect(-11.0, 5.4, 11.0, 8.6, radius=0.3)
    for x in (-8.8, -4.4, 0.0, 4.4, 8.8):
        c.stroke([(x, 5.6), (x, -10.2)], 1.8)
    c.stroke([(-8.8, 4.4), (0.0, -8.4), (8.8, 4.4)], 1.3)


@glyph("os-bridge-timber-beam")
def g_bridge_timber_beam(c):
    # A beam of glued boards under a railing.
    c.rect(-11.0, -3.6, 11.0, 2.6, radius=0.4)
    for y in (-1.6, 0.5):
        c.stroke([(-10.0, y), (10.0, y)], 0.8, RIM)
    c.stroke([(-10.0, 7.6), (10.0, 7.6)], 1.7)
    for x in (-9.0, -3.0, 3.0, 9.0):
        c.stroke([(x, 7.6), (x, 2.0)], 1.7)
    feet(c, (-8.0, 8.0), -4.4, 1.6)


@glyph("os-bridge-through-truss")
def g_bridge_through_truss(c):
    # The road runs through: chords and diagonals over the deck, sloping ends.
    c.rect(-11.0, -5.6, 11.0, -2.8, radius=0.6)
    c.stroke([(-10.0, -3.4), (-5.0, 7.0), (5.0, 7.0), (10.0, -3.4)], 2.4)
    c.stroke([(-5.0, 7.0), (0.0, -3.4), (5.0, 7.0)], 1.7)
    for s in (-1, 1):
        c.rect(min(s * 8.4, s * 11.0), -10.2, max(s * 8.4, s * 11.0), -5.0)


@glyph("os-bridge-deck-truss")
def g_bridge_deck_truss(c):
    # The road on top, the truss under it between two piers.
    c.rect(-11.0, 6.2, 11.0, 9.2, radius=0.6)
    c.stroke([(-8.0, 6.6), (-8.0, -3.4), (8.0, -3.4), (8.0, 6.6)], 2.2)
    c.stroke([(-8.0, 6.6), (-4.0, -3.4), (0.0, 6.6), (4.0, -3.4), (8.0, 6.6)], 1.7)
    for s in (-1, 1):
        c.rect(min(s * 6.6, s * 9.4), -10.2, max(s * 6.6, s * 9.4), -3.0)


@glyph("os-bridge-pony-truss")
def g_bridge_pony_truss(c):
    # A low truss beside the road, a car looking over it.
    c.rect(-11.0, -5.6, 11.0, -3.0, radius=0.6)
    c.stroke([(-10.0, -3.6), (-7.0, 1.8), (7.0, 1.8), (10.0, -3.6)], 2.0)
    c.stroke([(-7.0, 1.8), (-3.5, -3.6), (0.0, 1.8), (3.5, -3.6), (7.0, 1.8)], 1.4)
    c.poly([(-4.6, 3.6), (4.6, 3.6), (4.6, 5.8), (2.8, 6.2), (1.6, 8.6), (-2.6, 8.6), (-3.8, 6.2), (-4.6, 5.8)])
    feet(c, (-9.2, 9.2), -5.0, 1.4)


@glyph("os-bridge-double-deck-truss")
def g_bridge_double_deck_truss(c):
    # A road above, a road below, the truss between them.
    c.rect(-11.0, 7.0, 11.0, 9.6, radius=0.5)
    c.rect(-11.0, -5.0, 11.0, -2.4, radius=0.5)
    c.stroke([(-9.6, 7.2), (-4.8, -2.8), (0.0, 7.2), (4.8, -2.8), (9.6, 7.2)], 1.9)
    feet(c, (-7.6, 7.6), -4.6, 1.6)


@glyph("os-bridge-cantilever-truss")
def g_bridge_cantilever_truss(c):
    # Tallest over its two piers, low between them.
    c.stroke([(-11.0, -4.6), (11.0, -4.6)], 2.2)
    c.stroke([(-11.0, -3.8), (-5.8, 8.8), (-2.2, 0.8), (2.2, 0.8), (5.8, 8.8), (11.0, -3.8)], 2.0)
    for s in (-1, 1):
        c.stroke([(s * 5.8, 8.4), (s * 5.8, -5.0)], 2.0)
        c.stroke([(s * 8.6, 1.6), (s * 5.8, -4.2), (s * 3.0, 2.4), (s * 2.2, -4.2)], 1.2)
        c.rect(min(s * 4.4, s * 7.2), -10.2, max(s * 4.4, s * 7.2), -5.0)


@glyph("os-bridge-panel-bridge")
def g_bridge_panel_bridge(c):
    # Two panels pinned end to end, each with its diamonds.
    for x in (-10.8, 0.4):
        c.rect(x, 5.2, x + 10.4, 7.2)
        c.rect(x, -3.8, x + 10.4, -1.8)
        for e in (x + 0.8, x + 9.6):
            c.stroke([(e, 6.4), (e, -3.0)], 1.5)
        for k in (0, 1):
            m = x + 3.0 + 4.4 * k
            c.stroke([(m - 2.2, 1.7), (m, 5.4), (m + 2.2, 1.7), (m, -2.0), (m - 2.2, 1.7)], 1.2)
    feet(c, (-9.0, 9.0), -4.6, 1.6)


@glyph("os-bridge-covered-bridge")
def g_bridge_covered_bridge(c):
    # A roof and boarded sides, seen at its way in.
    c.poly([(-11.2, 2.8), (0.0, 10.2), (11.2, 2.8), (10.2, 1.0), (0.0, 7.6), (-10.2, 1.0)])
    c.poly([(-8.4, 1.6), (0.0, 7.0), (8.4, 1.6), (8.4, -7.0), (4.8, -7.0), (4.8, 0.2), (3.0, 1.8), (-3.0, 1.8), (-4.8, 0.2), (-4.8, -7.0), (-8.4, -7.0)])
    c.rect(-10.2, -10.0, 10.2, -7.4, radius=0.4)


@glyph("os-bridge-glulam-truss")
def g_bridge_glulam_truss(c):
    # Thick timbers under a curved upper chord.
    c.rect(-11.0, -6.0, 11.0, -3.0, radius=0.4)
    c.stroke([(-10.0, -4.0)] + arc_points(0, -5.4, 9.6, 13.0, 160, 20, 18) + [(10.0, -4.0)], 3.0)
    c.stroke([(-6.4, 3.2), (-3.4, -4.0), (0.0, 7.0), (3.4, -4.0), (6.4, 3.2)], 2.1)
    feet(c, (-9.2, 9.2), -5.6, 1.5)


# Cable, hanging, floating and opening designs.
@glyph("os-bridge-extradosed")
def g_bridge_extradosed(c):
    # A deep deck, deeper over its piers, with short towers and flat stays.
    c.poly([(-11.0, -0.6), (11.0, -0.6), (11.0, -3.4), (8.0, -4.0), (5.2, -6.0), (2.0, -3.6), (-2.0, -3.6), (-5.2, -6.0), (-8.0, -4.0), (-11.0, -3.4)])
    for x in (-5.2, 5.2):
        c.stroke([(x, 5.6), (x, -10.2)], 2.8)
        for s in (-1, 1):
            c.stroke([(x, 5.2), (x + s * 4.9, 0.0)], 1.4)


@glyph("os-bridge-one-pylon")
def g_bridge_one_pylon(c):
    bridge_deck(c, -3.0)
    c.stroke([(-4.6, 10.2), (-4.6, -10.2)], 3.0)
    for x, y in ((9.8, 9.4), (5.6, 7.0), (1.4, 4.4)):
        c.stroke([(-4.6, y), (x, -3.0)], 1.4)
    c.stroke([(-4.6, 9.4), (-10.2, -3.0)], 1.6)


@glyph("os-bridge-several-pylons")
def g_bridge_several_pylons(c):
    bridge_deck(c, -2.6)
    for x in (-7.2, 0.0, 7.2):
        c.stroke([(x, 9.6), (x, -10.2)], 2.2)
        for d in (-3.3, 3.3):
            c.stroke([(x, 8.6), (x + d, -2.6)], 1.3)


@glyph("os-bridge-self-anchored")
def g_bridge_self_anchored(c):
    # The cables end on the deck itself, in a block at each end.
    c.rect(-11.0, -5.2, 11.0, -1.8, radius=0.6)
    for x in (-5.0, 5.0):
        c.stroke([(x, 10.2), (x, -10.2)], 2.4)
    c.stroke([(x, 9.4 - 8.4 * (1 - (x / 5.0) ** 2)) for x in [i * 0.5 for i in range(-10, 11)]], 1.7)
    for s in (-1, 1):
        c.stroke([(s * 5.0, 9.4), (s * 9.6, -1.8)], 1.7)
        c.rect(min(s * 8.0, s * 11.0), -2.4, max(s * 8.0, s * 11.0), 1.0)
    for x in (-2.4, 2.4):
        c.stroke([(x, 9.4 - 8.4 * (1 - (x / 5.0) ** 2)), (x, -2.6)], 1.2)


@glyph("os-bridge-suspension-footbridge")
def g_bridge_suspension_footbridge(c):
    # A thin deck between two slim posts, and somebody walking over it.
    c.stroke([(-10.6, -5.4), (10.6, -5.4)], 1.6)
    for s in (-1, 1):
        c.stroke([(s * 8.0, 8.4), (s * 8.0, -10.2)], 1.8)
        c.stroke([(s * 8.0, 7.8), (s * 11.0, -4.0)], 1.2)
    c.stroke([(x, 7.8 - 9.8 * (1 - (x / 8.0) ** 2)) for x in [i * 0.8 for i in range(-10, 11)]], 1.4)
    for x in (-5.0, 5.0):
        c.stroke([(x, 7.8 - 9.8 * (1 - (x / 8.0) ** 2)), (x, -5.4)], 1.0)
    c.disc(0, 5.6, 1.7)
    c.stroke([(0, 3.2), (0, -0.6)], 2.4)
    c.stroke([(-1.6, -4.4), (0, -0.8), (1.6, -4.4)], 1.5)


@glyph("os-bridge-stress-ribbon")
def g_bridge_stress_ribbon(c):
    # Only a thin band, hanging between two heavy blocks.
    c.stroke([(x, 3.6 - 4.6 * (1 - (x / 9.0) ** 2)) for x in [i * 0.9 for i in range(-10, 11)]], 2.2)
    for s in (-1, 1):
        c.poly([(s * 11.0, 4.6), (s * 7.6, 4.6), (s * 6.4, -10.2), (s * 11.0, -10.2)])


def waves(c, y, x0=-10.8, x1=10.8, size=1.1, width=1.6):
    n = 32
    c.stroke([(x0 + (x1 - x0) * i / n, y + size * math.sin(math.tau * 3 * i / n)) for i in range(n + 1)], width)


@glyph("os-bridge-floating")
def g_bridge_floating(c):
    # The deck on columns on two hulls that lie in the water.
    bridge_deck(c, 6.4, 2.8)
    for x in (-5.8, 5.8):
        c.stroke([(x, 6.0), (x, 0.0)], 2.2)
        c.poly([(x - 4.4, 0.8), (x + 4.4, 0.8), (x + 3.0, -4.0), (x - 3.0, -4.0)])
    waves(c, -7.6)


@glyph("os-bridge-floating-draw")
def g_bridge_floating_draw(c):
    # The middle has drawn back under the ends, on its hulls.
    for s in (-1, 1):
        c.stroke([(s * 11.0, 7.2), (s * 3.8, 7.2)], 2.6)
        c.stroke([(s * 11.0, 2.2), (s * 4.8, 2.2)], 2.2)
        c.poly([(s * 11.0, 0.8), (s * 4.2, 0.8), (s * 5.4, -4.0), (s * 11.0, -4.0)])
    waves(c, -7.6)
    arrow(c, (0.6, 4.4), (-3.6, 4.4), 1.5, 3.2)
    arrow(c, (-0.6, 4.4), (3.6, 4.4), 1.5, 3.2)


@glyph("os-bridge-single-bascule")
def g_bridge_single_bascule(c):
    # One leaf tipped up from the one bank, with its weight behind the hinge.
    c.rect(-10.6, -10.2, -5.0, -2.4)
    c.rect(7.2, -10.2, 10.6, -2.4)
    c.stroke([(-7.0, -2.0), (4.6, 9.0)], 3.0)
    c.stroke([(-10.8, -1.6), (-7.0, -1.6)], 2.6)
    c.stroke([(7.0, -1.6), (10.8, -1.6)], 2.6)


@glyph("os-bridge-rolling-bascule")
def g_bridge_rolling_bascule(c):
    # A leaf on a round heel, drawn open as its rim and spokes, that rolls back along its track, with its weight behind it.
    c.stroke([(-11.0, -8.4), (1.6, -8.4)], 2.4)
    c.rect(8.0, -10.2, 11.0, -6.4)
    rim = arc_points(-2.4, 0.4, 7.0, 7.0, 185, 315, 18)
    c.stroke(rim, 2.2)
    c.stroke([rim[0], (-2.4, 0.4), rim[-1]], 1.8)
    c.stroke([rim[-1], (9.6, 9.2), (-2.4, 0.4)], 2.2)
    c.rect(-11.0, 2.4, -6.2, 8.6)
    c.stroke([(-7.0, 4.0), (-2.4, 0.4)], 1.8)


@glyph("os-bridge-double-swing")
def g_bridge_double_swing(c):
    # From above: two arms turned apart, each on its own round pier.
    for s in (-1, 1):
        c.rect(min(s * 11.0, s * 8.6), -2.4, max(s * 11.0, s * 8.6), 2.4)
        c.stroke([(s * 5.4, s * -4.4), (s * 5.4, s * 8.8)], 4.4)
        c.disc(s * 5.4, 0, 1.6, RIM)


@glyph("os-bridge-retractable")
def g_bridge_retractable(c):
    # Two halves that slide back under their own banks.
    for s in (-1, 1):
        c.rect(min(s * 11.0, s * 8.4), -10.2, max(s * 11.0, s * 8.4), 3.4)
        c.stroke([(s * 11.0, 4.2), (s * 4.6, 4.2)], 2.6)
        c.stroke([(s * 7.8, -0.2), (s * 3.2, -0.2)], 2.2)
    arrow(c, (-0.4, -5.4), (-6.8, -5.4), 1.8, 3.8)
    arrow(c, (0.4, -5.4), (6.8, -5.4), 1.8, 3.8)


@glyph("os-bridge-folding")
def g_bridge_folding(c):
    # Three panels folded up like an N beside a mast that pulls them.
    c.rect(-11.0, -10.2, -7.2, -3.6)
    c.stroke([(-8.6, -3.6), (-8.6, 9.8)], 1.9)
    c.stroke([(-6.6, -3.6), (-2.4, 5.6), (1.8, -3.6), (6.0, 5.6)], 2.8)
    c.stroke([(-8.6, 9.4), (-2.4, 6.0)], 1.2)
    c.stroke([(-8.6, 9.4), (6.0, 6.0)], 1.2)
    c.rect(8.0, -10.2, 11.0, -3.6)


@glyph("os-bridge-curling")
def g_bridge_curling(c):
    # A deck that has rolled up to a ring of eight panels on its bank.
    c.rect(-11.0, -10.2, -1.6, -6.4)
    c.rect(7.6, -10.2, 11.0, -6.4)
    ring = [(-3.0 + 7.2 * math.cos(math.radians(a)), 2.2 + 7.2 * math.sin(math.radians(a))) for a in [k * 45 - 112.5 for k in range(9)]]
    c.stroke(ring, 2.4)
    for x, y in ring[:8]:
        c.stroke([(x, y), (-3.0 + (x + 3.0) * 0.5, 2.2 + (y - 2.2) * 0.5)], 1.5)


@glyph("os-bridge-tilt")
def g_bridge_tilt(c):
    # The arch and the bowed deck, joined by cables, which turn together about the two hinges.
    c.stroke(arc_points(0, -4.4, 9.2, 13.4, 180, 0, 24), 2.4)
    c.stroke(arc_points(0, -4.4, 9.2, 3.0, 180, 360, 24), 3.0)
    for x in (-3.2, 3.2):
        k = math.sqrt(1 - (x / 9.2) ** 2)
        c.stroke([(x * 0.7, -4.4 + 13.4 * math.sqrt(1 - (x * 0.7 / 9.2) ** 2)), (x * 1.3, -4.4 - 3.0 * k)], 1.3)
    for s in (-1, 1):
        c.rect(min(s * 7.4, s * 11.0), -10.2, max(s * 7.4, s * 11.0), -5.2)


def pier_deck(c):
    c.rect(-10.6, 6.6, 10.6, 9.8, radius=0.6)


@glyph("os-pier-wall")
def g_pier_wall(c):
    pier_deck(c)
    c.rect(-7.0, -10.2, 7.0, 5.2)


@glyph("os-pier-twin-column")
def g_pier_twin_column(c):
    pier_deck(c)
    c.rect(-8.2, 2.4, 8.2, 5.4)
    for x in (-5.0, 5.0):
        c.rect(x - 1.6, -10.2, x + 1.6, 3.0)


@glyph("os-pier-hammerhead")
def g_pier_hammerhead(c):
    pier_deck(c)
    c.poly([(-8.6, 5.4), (8.6, 5.4), (8.6, 3.4), (2.2, 0.2), (-2.2, 0.2), (-8.6, 3.4)])
    c.rect(-2.2, -10.2, 2.2, 1.0)


@glyph("os-pier-v")
def g_pier_v(c):
    pier_deck(c)
    for s in (-1, 1):
        c.stroke([(s * 1.0, -8.8), (s * 7.4, 5.4)], 3.0)


@glyph("os-pier-y")
def g_pier_y(c):
    pier_deck(c)
    c.stroke([(0.0, -8.8), (0.0, -2.4)], 3.4)
    for s in (-1, 1):
        c.stroke([(0.0, -2.4), (s * 7.4, 5.4)], 3.0)


@glyph("os-pier-portal")
def g_pier_portal(c):
    # Two far columns, a street passing between them.
    pier_deck(c)
    c.rect(-10.6, 2.6, 10.6, 5.4)
    for s in (-1, 1):
        c.rect(min(s * 7.8, s * 10.6), -10.2, max(s * 7.8, s * 10.6), 3.0)
    c.rect(-3.8, -10.2, 3.8, -5.4, radius=1.2)


@glyph("os-pier-tapered")
def g_pier_tapered(c):
    c.rect(-10.6, 7.6, 10.6, 10.2, radius=0.6)
    c.poly([(-2.4, 6.4), (2.4, 6.4), (5.2, -10.4), (-5.2, -10.4)])


@glyph("os-pier-steel-tower")
def g_pier_steel_tower(c):
    pier_deck(c)
    for s in (-1, 1):
        c.stroke([(s * 4.0, 5.2), (s * 8.0, -10.0)], 2.2)
    c.stroke([(-4.6, 3.0), (6.6, -4.4)], 1.5)
    c.stroke([(4.6, 3.0), (-6.6, -4.4)], 1.5)
    c.stroke([(-6.6, -4.4), (6.6, -4.4)], 1.7)


@glyph("os-pier-timber-bent")
def g_pier_timber_bent(c):
    pier_deck(c)
    c.stroke([(-8.4, 4.4), (8.4, 4.4)], 2.4)
    for x0, x1 in ((-2.4, -2.4), (2.4, 2.4), (-6.4, -9.4), (6.4, 9.4)):
        c.stroke([(x0, 4.0), (x1, -9.6)], 2.0)
    c.stroke([(-7.4, 0.0), (8.6, -6.4)], 1.4)


@glyph("os-road-height")
def g_road_height(c):
    c.stroke([(-10.4, -10), (5.0, -10)], 2.4)
    c.stroke([(-10.4, 3.4), (2.6, 3.4)], 2.8)
    c.rect(-5.6, -10, -2.6, 3.4)
    arrow(c, (8.4, -2.0), (8.4, 9.6), 2.2, 5.0)
    arrow(c, (8.4, 0.0), (8.4, -10.0), 2.2, 5.0)


# A freight yard's handling positions (#919), on its card with the number on mouse-over.
@glyph("os-yard-crane")
def g_yard_crane(c):
    # A gantry crane: two legs, the girder, the hoist lowering a box.
    c.stroke([(-9.0, -10.4), (-9.0, 8.6)], 2.6)
    c.stroke([(9.0, -10.4), (9.0, 8.6)], 2.6)
    c.stroke([(-11.0, 8.6), (11.0, 8.6)], 2.8)
    c.rect(-2.4, 5.4, 2.4, 7.6)
    c.stroke([(0.0, 5.4), (0.0, -0.6)], 1.4)
    c.rect(-5.6, -6.6, 5.6, -0.6, radius=0.6)
    c.stroke([(-11.0, -10.4), (11.0, -10.4)], 1.6)


@glyph("os-yard-hopper")
def g_yard_hopper(c):
    # A hopper wagon over the pit, its load falling through the chute.
    c.poly([(-10.4, 9.6), (10.4, 9.6), (3.2, 0.6), (-3.2, 0.6)])
    c.rect(-1.8, -2.4, 1.8, 0.8)
    for x, y in ((-1.6, -5.0), (1.4, -6.0), (-0.6, -7.8)):
        c.disc(x, y, 1.0)
    c.stroke([(-11.0, -10.4), (-4.6, -10.4)], 2.2)
    c.stroke([(4.6, -10.4), (11.0, -10.4)], 2.2)
    c.stroke([(-4.6, -10.4), (-4.6, -6.0)], 1.6)
    c.stroke([(4.6, -10.4), (4.6, -6.0)], 1.6)


@glyph("os-yard-pump")
def g_yard_pump(c):
    # A pump with its hose to a tank, a drop at the nozzle.
    c.disc(-4.0, -1.0, 6.0)
    c.disc(-4.0, -1.0, 2.6, RIM)
    c.rect(-10.4, -10.4, 2.4, -7.4, radius=0.6)
    c.stroke([(2.0, 2.6), (6.6, 6.6), (6.6, 2.0)], 2.2)
    c.poly([(6.6, 0.4), (8.6, -3.2), (6.6, -5.2), (4.6, -3.2)])


@glyph("os-yard-forklift")
def g_yard_forklift(c):
    # A forklift from the side: cab, mast, forks lifting a pallet.
    c.poly([(-10.0, -5.4), (-10.0, 3.0), (-5.6, 8.4), (0.4, 8.4), (0.4, -5.4)])
    c.poly([(-7.6, 2.0), (-4.4, 6.4), (-1.6, 6.4), (-1.6, 2.0)], RIM)
    c.stroke([(3.0, -8.0), (3.0, 10.0)], 2.2)
    c.stroke([(3.0, -8.0), (10.8, -8.0)], 1.8)
    c.rect(4.2, -6.2, 10.8, -1.0, radius=0.4)
    c.disc(-6.8, -7.6, 2.8)
    c.disc(-0.8, -7.6, 2.4)


@glyph("os-yard-ramp")
def g_yard_ramp(c):
    # A ramp up to a wagon's deck, a car on the deck, seen from the side.
    c.stroke([(-11.0, -10.0), (-1.6, -3.4), (11.0, -3.4)], 2.2)
    c.stroke([(-1.6, -3.4), (-1.6, -10.4)], 1.4)
    c.stroke([(11.0, -3.4), (11.0, -10.4)], 1.4)
    c.poly([(-1.0, -0.4), (11.0, -0.4), (11.0, 3.4), (8.0, 4.0), (5.8, 8.0), (0.8, 8.0), (-0.6, 4.0), (-1.0, 3.4)])
    c.poly([(1.6, 4.6), (4.4, 4.6), (4.4, 6.8), (2.0, 6.8)], RIM)
    c.poly([(5.6, 4.6), (7.0, 4.6), (5.6, 6.8)], RIM)
    for x in (2.0, 8.0):
        c.disc(x, -0.4, 2.4, RIM)
        c.disc(x, -0.4, 1.9)


# Track gauges (#919): a length of track seen from above, the rails as far apart
# as the gauge, so the gauges read against each other: 600 mm narrow to 1676 mm
# Indian broad (1600 mm Irish, 1668 Iberian between). The game picks the nearest (GlyphNames.Gauge).
GAUGE_GLYPHS_MM = (600, 762, 1000, 1067, 1435, 1520, 1600, 1668, 1676)

# The broad gauges lie so close together (76 mm in all, less than a pixel) that their rails look the same:
# these carry their last two figures between the rails, in place of the middle sleeper (#1488).
GAUGE_FIGURES_MM = (1600, 1668, 1676)


def figure(c, ch, x, w=3.4, height=8.4, width=1.9):
    """A drawn figure 0, 6, 7 or 8, centred on (x, 0): those the broad gauges end in."""
    h, r = height / 2, w / 2
    if ch == "0":
        c.stroke(arc_points(x, 0, r, h, 0, 360, 28), width)
    elif ch == "6":
        c.stroke(arc_points(x, r - h, r, r, 0, 360, 24), width)
        c.stroke([(x - r, r - h), (x - r * 0.7, h * 0.35), (x + r * 0.55, h)], width)
    elif ch == "7":
        c.stroke([(x - r, h), (x + r, h), (x - r * 0.2, -h)], width)
    elif ch == "8":
        c.stroke(arc_points(x, -h / 2, r, h / 2, 0, 360, 24), width)
        c.stroke(arc_points(x, h / 2, r * 0.85, h / 2, 0, 360, 24), width)
    else:
        raise ValueError(f"no drawing of the figure {ch}")


def track_gauge(c, mm):
    half = (3.0 + (mm - 600) * 15.0 / 1100.0) / 2
    figures = mm in GAUGE_FIGURES_MM
    for y in (-9.4, 9.4) if figures else (-7.0, 0.0, 7.0):
        c.rect(-half - 3.0, y - 1.3, half + 3.0, y + 1.3)
    for x in (-half, half):
        c.stroke([(x, -11.0), (x, 11.0)], 4.6, RIM)
        c.stroke([(x, -11.0), (x, 11.0)], 2.4)
    if figures:
        for x, ch in zip((-2.9, 2.9), f"{mm % 100:02d}"):
            figure(c, ch, x)


def _register_gauge(mm):
    glyph(f"os-gauge-{mm}")(lambda c: track_gauge(c, mm))


for _mm in GAUGE_GLYPHS_MM:
    _register_gauge(_mm)


@glyph("os-lane-forward")
def g_lane_forward(c):
    arrow(c, (0, -10), (0, 10), 3.0, 8.0)


@glyph("os-lane-backward")
def g_lane_backward(c):
    arrow(c, (0, 10), (0, -10), 3.0, 8.0)


@glyph("os-lane-both")
def g_lane_both(c):
    c.stroke([(0, -5), (0, 5)], 3.0)
    arrow_head(c, (0, 10.4), 90, 7.0)
    arrow_head(c, (0, -10.4), -90, 7.0)


@glyph("os-track-gauntlet")
def g_track_gauntlet(c):
    """Gauntlet track (#1280): two tracks interlaced, four rails on shared sleepers, seen from above."""
    for y in (-7.0, 0.0, 7.0):
        c.rect(-10.0, y - 1.3, 10.0, y + 1.3)
    for x in (-7.2, -2.8, 2.8, 7.2):
        c.stroke([(x, -11.0), (x, 11.0)], 3.8, RIM)
        c.stroke([(x, -11.0), (x, 11.0)], 1.9)


@glyph("os-turn-straight")
def g_turn_straight(c):
    arrow(c, (0, -10), (0, 10), 3.2, 8.0)


@glyph("os-turn-left")
def g_turn_left(c):
    c.stroke([(3.6, -10), (3.6, -1.0)] + arc_points(-0.4, -1.0, 4.0, 4.0, 0, 90, 8) + [(-4.0, 3.0)], 3.2)
    arrow_head(c, (-10.4, 3.0), 180, 8.0)


@glyph("os-turn-right")
def g_turn_right(c):
    c.stroke([(-3.6, -10), (-3.6, -1.0)] + arc_points(0.4, -1.0, 4.0, 4.0, 180, 90, 8) + [(4.0, 3.0)], 3.2)
    arrow_head(c, (10.4, 3.0), 0, 8.0)


@glyph("os-turn-slight-left")
def g_turn_slight_left(c):
    c.stroke([(3.0, -10), (3.0, -2.6), (-2.0, 2.4)], 3.2)
    arrow_head(c, (-7.4, 7.8), 135, 8.0)


@glyph("os-turn-slight-right")
def g_turn_slight_right(c):
    c.stroke([(-3.0, -10), (-3.0, -2.6), (2.0, 2.4)], 3.2)
    arrow_head(c, (7.4, 7.8), 45, 8.0)


@glyph("os-turn-u")
def g_turn_u(c):
    c.stroke([(5.0, -10), (5.0, 3.0)] + arc_points(0, 3.0, 5.0, 5.0, 0, 180, 14) + [(-5.0, -2.0)], 3.2)
    arrow_head(c, (-5.0, -9.4), -90, 8.0)


# The side of the road traffic keeps to (#1729): the brush that sets it and an area's choice, seen from above,
# our way up the big arrow. The other choice, the reverse, is arrow-left-right.
def driving_side(c, side):
    dashes(c, [(0, -10.6), (0, 10.6)], 4.2, 4.2, 1.8)
    arrow(c, (6.4 * side, -10.4), (6.4 * side, 10.8), 3.8, 6.4)
    arrow(c, (-6.6 * side, 6.4), (-6.6 * side, -7.6), 2.2, 4.6)


@glyph("os-side-left")
def g_side_left(c):
    driving_side(c, -1)


@glyph("os-side-right")
def g_side_right(c):
    driving_side(c, 1)


@glyph("os-side-default")
def g_side_default(c):
    """No side asked for: a plain road, as the map has it."""
    dashes(c, [(0, -10.6), (0, 10.6)], 4.2, 4.2, 2.4)
    for x in (-8.0, 8.0):
        c.stroke([(x, -10.4), (x, 10.4)], 2.8)


@glyph("os-driving-sides")
def g_driving_sides(c):
    """The two ways of a road changing over."""
    for s in (-1, 1):
        if s == 1:
            c.stroke([(-6.0, -10.0), (-6.0, -6.4), (6.0, 3.4), (6.0, 6.0)], 6.4, RIM)
        c.stroke([(-6.0 * s, -10.0), (-6.0 * s, -6.4), (6.0 * s, 3.4), (6.0 * s, 5.4)], 3.0)
        arrow_head(c, (6.0 * s, 11.0), 90, 7.0)


def ramp(c, x):
    """The ground, and a road going down under it from x: the further left, the gentler (#1763)."""
    c.poly([(x + 2.6, 5.4), (11.0, 5.4), (11.0, -1.4), (6.4, -1.4)])
    c.stroke([(-11.0, 5.4), (x, 5.4), (6.0, -8.4), (11.0, -8.4)], 3.0)


@glyph("os-ramp-gentle")
def g_ramp_gentle(c):
    ramp(c, -9.0)


@glyph("os-ramp-normal")
def g_ramp_normal(c):
    ramp(c, -4.0)


@glyph("os-ramp-steep")
def g_ramp_steep(c):
    ramp(c, 2.0)


def slip_road(c, lanes):
    """A motorway from above, straight up, and its slip road leaving it (#1763)."""
    c.stroke([(-7.0, -11.0), (-7.0, 11.0)], 6.0)
    for y in (-8.0, 0.0, 8.0):
        c.rect(-7.6, y - 1.8, -6.4, y + 1.8, RIM)
    c.stroke([(-3.4, -8.0), (4.4, 1.2), (6.0, 4.6)], 3.0 if lanes == 1 else 6.0)
    if lanes > 1:
        c.stroke([(-0.6, -4.8), (4.4, 1.2), (5.8, 4.0)], 1.2, RIM)
    arrow_head(c, (7.8, 11.0), 72, 8.0)


@glyph("os-slip-road")
def g_slip_road(c):
    slip_road(c, 1)


@glyph("os-slip-road-two-lanes")
def g_slip_road_two_lanes(c):
    slip_road(c, 2)


# ---------------------------------------------------------------- goods, roles and tools that content names

@glyph("anvil")
def g_anvil(c):
    c.poly([(-6.0, 6.4), (9.6, 6.4), (9.6, 1.8), (4.4, 0.8), (3.0, -4.0), (7.4, -4.6), (7.4, -8.4),
            (-7.4, -8.4), (-7.4, -4.6), (-3.0, -4.0), (-4.4, 0.8), (-7.2, 1.6), (-10.6, 4.8)])


@glyph("apple")
def g_apple(c):
    c.disc(-3.2, -1.4, 6.6)
    c.disc(3.2, -1.4, 6.6)
    c.ellipse(0, -4.2, 7.0, 5.4)
    c.disc(0, 5.4, 1.8, RIM)
    c.stroke([(0, 4.4), (0.8, 9.8)], 2.2)
    c.poly(moved(rotated(circle_points(0, 0, 3.4, 1.7, 16), 30), 4.6, 8.2))


@glyph("axe")
def g_axe(c):
    edge = arc_points(-4.6, 3.4, 4.6, 7.2, 230, 130, 14)
    head = [(1.6, 1.4), (-2.6, 0.6)] + edge + [(-2.6, 6.2), (1.6, 5.6)]
    c.poly(rotated(head, -35))
    c.stroke(rotated([(3.0, 8.4), (3.0, -12.0)], -35), 3.0)


@glyph("beef")
def g_beef(c):
    c.stroke([(2.6, -3.0), (7.4, -7.8)], 2.8)
    c.disc(9.0, -6.6, 2.0)
    c.disc(6.2, -9.4, 2.0)
    c.poly(moved(rotated(circle_points(0, 0, 8.6, 6.4, 40), 30), -2.0, 2.2))
    c.ring(-3.0, 3.0, 2.6, 1.5, RIM)


@glyph("cpu")
def g_cpu(c):
    for o in (-3.6, 0.0, 3.6):
        c.stroke([(o, 6.0), (o, 10.2)], 2.0)
        c.stroke([(o, -6.0), (o, -10.2)], 2.0)
        c.stroke([(6.0, o), (10.2, o)], 2.0)
        c.stroke([(-6.0, o), (-10.2, o)], 2.0)
    c.rect(-7.2, -7.2, 7.2, 7.2, INK, 1.4)
    c.rect(-3.4, -3.4, 3.4, 3.4, RIM, 0.6)


@glyph("cup-soda")
def g_cup_soda(c):
    c.poly([(-6.0, 4.6), (6.0, 4.6), (4.6, -10.4), (-4.6, -10.4)])
    c.rect(-7.4, 3.6, 7.4, 6.8, INK, 1.0)
    c.stroke([(-5.4, 2.0), (5.4, 2.0)], 1.2, RIM)
    c.stroke([(1.4, 6.0), (2.8, 10.4), (7.0, 10.4)], 2.2)


def badge(c, colour=INK):
    pts = []
    for i in range(64):
        t = 2 * math.pi * i / 64
        r = 9.6 + 1.0 * math.cos(8 * t)
        pts.append((r * math.cos(t), r * math.sin(t)))
    c.poly(pts, colour)


@glyph("badge-check")
def g_badge_check(c):
    badge(c)
    c.stroke([(-4.4, 0.0), (-1.4, -3.0), (4.6, 3.0)], 2.6, RIM)


@glyph("user-check")
def g_user_check(c):
    person(c, -3.4, 0.6, 0.85)
    c.stroke([(2.4, 0.6), (5.0, -2.0), (10.2, 3.2)], 5.6, RIM)
    c.stroke([(2.4, 0.6), (5.0, -2.0), (10.2, 3.2)], 3.0)


@glyph("pipette")
def g_pipette(c):
    c.poly(rotated(rounded_rect(-2.8, 4.6, 2.8, 11.4, 2.6), -45))
    c.poly(rotated(rounded_rect(-4.6, 2.6, 4.6, 5.4, 0.8), -45))
    c.poly(rotated([(-1.8, 2.8), (1.8, 2.8), (1.8, -6.4), (0, -10.6), (-1.8, -6.4)], -45))


# Air cargo (#1421): the parts of an airport's cargo area, the grades of its sheds and the rooms in them
# (os-air-cargo-<part>). AirCargoGlyphs.cs names them.

def cargo_hall(c):
    """A shed from the front, open: what it is worked with stands in it."""
    c.poly([(-11.4, -10.6), (-11.4, 5.4), (0.0, 10.4), (11.4, 5.4), (11.4, -10.6)])
    c.rect(-9.0, -10.6, 9.0, 3.8, RIM)


def jet_above(c, cx, cy, s, turn=0, colour=INK):
    """An airliner seen from above, its nose up at turn 0."""
    half = [(0.0, 10.4), (1.5, 8.0), (1.5, 3.2), (10.4, -3.0), (10.4, -5.6), (1.5, -2.4), (1.2, -7.2), (4.2, -9.2), (4.2, -10.8), (0.0, -9.8)]
    points = half + [(-x, y) for x, y in reversed(half[1:-1])]
    c.poly([(cx + x * s, cy + y * s) for x, y in rotated(points, turn)], colour)


def hold_box(c, x0, y0, x1, y1, colour=INK):
    """An air cargo container, its lower outer corner cut to a hold's curve."""
    cut = (x1 - x0) * 0.24
    c.poly([(x0, y0), (x1 - cut, y0), (x1, y0 + cut * 1.2), (x1, y1), (x0, y1)], colour)


@glyph("os-air-cargo-shed")
def g_air_shed(c):
    # A shed with an airliner over it.
    c.poly([(-11.4, -10.8), (-11.4, -3.0), (11.4, -3.0), (11.4, -10.8)])
    for x in (-7.2, 0.0, 7.2):
        c.rect(x - 2.2, -10.8, x + 2.2, -5.6, RIM)
    jet_above(c, 0.0, 5.0, 0.72, -90)


@glyph("os-air-cargo-manual")
def g_air_manual(c):
    # A shed worked with a forklift.
    cargo_hall(c)
    c.poly([(-7.4, -8.4), (-7.4, -3.6), (-5.2, -3.6), (-5.2, 1.6), (-0.4, 1.6), (1.0, -4.0), (1.0, -8.4)])
    c.poly([(-3.8, -3.8), (-3.8, 0.0), (-1.6, 0.0), (-0.8, -3.8)], RIM)
    c.stroke([(2.6, -9.0), (2.6, 1.8)], 1.4)
    c.stroke([(2.6, -9.0), (7.6, -9.0)], 1.4)
    c.rect(3.9, -7.6, 7.7, -3.6)
    c.disc(-5.4, -8.6, 1.8)
    c.disc(-0.6, -8.6, 1.8)


@glyph("os-air-cargo-standard")
def g_air_standard(c):
    # A shed with racks.
    cargo_hall(c)
    for y in (-9.8, -3.4):
        c.stroke([(-7.4, y), (7.4, y)], 1.4)
    for x in (-7.4, 7.4):
        c.stroke([(x, -9.8), (x, 2.4)], 1.4)
    for x, y in ((-5.6, -8.4), (0.8, -8.4), (-5.6, -2.0), (0.8, -2.0)):
        c.rect(x, y, x + 4.8, y + 4.0)


@glyph("os-air-cargo-automated")
def g_air_automated(c):
    # A shed that works by itself: a cog in it.
    cargo_hall(c)
    gear(c, 0.0, -3.4, 4.2, 6.4, 8, hole=1.9)


@glyph("os-air-cargo-high-bay")
def g_air_high_bay(c):
    # A tall store that stands up out of a low shed.
    c.poly([(-11.4, -10.8), (-11.4, -3.2), (-6.6, -3.2), (-6.6, 11.2), (6.6, 11.2), (6.6, -3.2), (11.4, -3.2), (11.4, -10.8)])
    for y in (-9.2, -4.4, 0.4, 5.2):
        for x in (-4.8, 0.6):
            c.rect(x, y, x + 4.2, y + 3.4, RIM)


@glyph("os-air-cargo-cold")
def g_air_cold(c):
    # A container with a snowflake.
    hold_box(c, -11.2, -9.8, 11.2, 9.8)
    for a in (90, 30, 150):
        x, y = 7.0 * math.cos(math.radians(a)), 7.0 * math.sin(math.radians(a))
        c.stroke([(-x - 0.6, -y), (x - 0.6, y)], 1.8, RIM)
    for k in range(6):
        for s in (-1, 1):
            c.stroke(moved(rotated([(4.0, 0.0), (6.2, s * 2.4)], 30 + 60 * k), -0.6, 0.0), 1.4, RIM)


@glyph("os-air-cargo-dangerous")
def g_air_dangerous(c):
    # A container with the hazard diamond.
    hold_box(c, -11.2, -9.8, 11.2, 9.8)
    c.poly([(-0.6, 8.6), (8.0, 0.0), (-0.6, -8.6), (-9.2, 0.0)], RIM)
    c.poly([(-0.6, 6.8), (6.2, 0.0), (-0.6, -6.8), (-7.4, 0.0)])
    c.bang(-0.6, 0.0, 7.6, RIM, 2.1)


@glyph("os-air-cargo-animals")
def g_air_animals(c):
    # A paw.
    c.poly([(0.0, 1.4), (3.6, 0.2), (6.8, -4.2), (6.8, -8.0), (4.0, -10.0), (0.0, -8.8), (-4.0, -10.0), (-6.8, -8.0), (-6.8, -4.2), (-3.6, 0.2)])
    for x, y in ((-9.2, 1.8), (-3.7, 7.0), (3.7, 7.0), (9.2, 1.8)):
        c.ellipse(x, y, 2.3, 3.4)


@glyph("os-air-cargo-vault")
def g_air_vault(c):
    # A strongroom's door: a wheel on it, its hinges at the side.
    c.rect(-10.0, -10.6, 11.2, 10.6, radius=2.0)
    for y in (-6.0, 6.0):
        c.rect(-11.6, y - 2.0, -9.0, y + 2.0)
    c.ring(0.6, 0.0, 6.2, 1.8, RIM)
    for a in (0, 60, 120):
        x, y = 5.4 * math.cos(math.radians(a)), 5.4 * math.sin(math.radians(a))
        c.stroke([(0.6 - x, -y), (0.6 + x, y)], 1.5, RIM)
    c.disc(0.6, 0.0, 2.2, RIM)


@glyph("os-air-cargo-bonded")
def g_air_bonded(c):
    # A parcel behind a barrier: it waits for the customs.
    c.rect(-7.0, -2.4, 7.0, 10.4)
    c.stroke([(0.0, 9.6), (0.0, 5.4)], 2.0, RIM)
    for x in (-9.8, 9.8):
        c.stroke([(x, -10.6), (x, -1.0)], 2.4)
    c.rect(-11.4, -8.2, 11.4, -3.8)
    for x in (-7.0, 0.0, 7.0):
        c.poly([(x - 2.4, -8.2), (x + 0.2, -8.2), (x + 2.4, -3.8), (x - 0.2, -3.8)], RIM)


@glyph("os-air-cargo-docks")
def g_air_docks(c):
    # Three truck docks in a row, a lorry's back in the middle one.
    c.poly([(-11.6, -7.0), (-11.6, 9.8), (11.6, 9.8), (11.6, -7.0)])
    for x in (-7.8, 0.0, 7.8):
        c.rect(x - 2.7, -7.0, x + 2.7, 6.4, RIM)
    for x in (-7.8, 7.8):
        for y in (4.2, 1.2, -1.8, -4.8):
            c.stroke([(x - 1.5, y), (x + 1.5, y)], 1.3)
    c.rect(-2.8, -9.0, 2.8, 4.8)
    c.stroke([(0.0, -7.4), (0.0, 3.6)], 0.9, RIM)
    for x in (-1.7, 1.7):
        c.disc(x, -9.8, 1.2)


@glyph("os-air-cargo-yard")
def g_air_yard(c):
    # Lorries side by side in their bays, from above.
    for x in (-11.0, -3.7, 3.7, 11.0):
        c.stroke([(x, -10.4), (x, 10.4)], 1.4)
    for x in (-7.35, 7.35):
        c.rect(x - 2.2, -10.2, x + 2.2, 4.2, radius=0.5)
        c.rect(x - 2.2, 5.6, x + 2.2, 10.2, radius=1.0)


@glyph("os-air-cargo-sort-hub")
def g_air_sort_hub(c):
    # A parcel that a sorting line sends three ways.
    c.rect(-11.6, -3.8, -4.2, 3.8)
    c.stroke([(-7.9, 3.4), (-7.9, 0.6)], 1.4, RIM)
    arrow(c, (-2.6, 0.0), (11.6, 0.0), 2.2, 4.8)
    for s in (-1, 1):
        c.stroke([(-2.0, 0.0), (2.4, s * 7.8)], 2.2)
        arrow(c, (2.4, s * 7.8), (11.6, s * 7.8), 2.2, 4.8)


@glyph("os-air-cargo-mail")
def g_air_mail(c):
    # An envelope with an airliner on it.
    c.rect(-11.4, -9.0, 11.4, 9.0, radius=1.4)
    c.stroke([(-9.4, 7.2), (0.0, 1.0), (9.4, 7.2)], 1.8, RIM)
    jet_above(c, 0.0, -4.0, 0.42, -90, RIM)


@glyph("os-air-cargo-stand")
def g_air_stand(c):
    # An airliner on its stand, a container beside it.
    jet_above(c, -2.4, 1.6, 0.9)
    hold_box(c, 3.6, -11.4, 11.4, -5.6)


# Freight terminals (#1363): what is drawn beside a track (os-freight-<kind>), what its goods wait in
# (os-freight-store-<kind>) and what a yard's track is for (os-freight-role-<role>). FreightGlyphs.cs names them.

def drops(c, x, y):
    """Loose goods falling."""
    for dx, dy in ((-1.6, 0.0), (1.4, -1.0), (-0.4, -2.8)):
        c.disc(x + dx, y + dy, 0.95)


@glyph("os-freight-container-gantry")
def g_freight_gantry(c):
    # A gantry crane over a wagon, a box on its spreader, its girder past the leg.
    c.stroke([(-6.4, -10.4), (-6.4, 9.0)], 2.4)
    c.stroke([(9.4, -10.4), (9.4, 9.0)], 2.4)
    c.stroke([(-11.2, 9.0), (11.2, 9.0)], 2.8)
    c.stroke([(1.6, 8.0), (1.6, 4.0)], 1.4)
    c.rect(-3.6, -0.8, 6.8, 4.2)
    c.rect(-3.6, -7.6, 6.8, -2.6)
    c.stroke([(-11.2, -10.4), (11.2, -10.4)], 1.4)


@glyph("os-freight-container-pad")
def g_freight_pad(c):
    # A reach stacker holding a box up at the end of its boom.
    c.poly([(-11.0, -7.4), (-11.0, -1.8), (-7.0, -1.8), (-5.8, 1.4), (-2.0, 1.4), (-1.4, -3.4), (2.6, -3.4), (2.6, -7.4)])
    c.poly([(-4.8, -1.6), (-4.6, 0.0), (-3.2, 0.0), (-3.0, -1.6)], RIM)
    c.stroke([(-9.0, -1.4), (6.0, 9.8)], 2.6)
    c.stroke([(6.0, 9.8), (6.0, 6.0)], 1.8)
    c.rect(1.4, 0.8, 11.2, 6.0)
    c.disc(-7.8, -7.8, 2.8)
    c.disc(0.0, -7.8, 2.8)


@glyph("os-freight-container-platform")
def g_freight_platform(c):
    # A box on a raised platform beside a boxed wagon.
    c.poly([(-11.2, -10.4), (-11.2, -4.6), (0.4, -4.6), (0.4, -10.4)])
    c.rect(-10.4, -3.4, -1.0, 3.0)
    c.stroke([(-9.0, 5.6), (7.4, 5.6)], 1.8)
    arrow_head(c, (10.4, 5.6), 0, 4.6)
    c.rect(2.6, -3.4, 11.2, 3.0)
    c.rect(2.4, -7.2, 11.4, -4.8)
    c.disc(4.8, -8.8, 1.7)
    c.disc(9.2, -8.8, 1.7)


@glyph("os-freight-trailer-transfer")
def g_freight_trailer(c):
    # A trailer turned across the track, seen from above, with the way it swings.
    for x in (-2.6, 2.6):
        c.stroke([(x, -11.0), (x, 11.0)], 1.5)
    c.poly(rotated(rounded_rect(-10.6, -3.2, 10.6, 3.2, 0.8), 28), RIM)
    c.poly(rotated(rounded_rect(-9.6, -2.4, 9.6, 2.4, 0.6), 28))
    c.arc(0.0, 0.0, 9.0, 50, 72, 1.8)
    arrow_head(c, (1.4, 9.0), 172, 3.2)
    c.arc(0.0, 0.0, 9.0, 230, 252, 1.8)
    arrow_head(c, (-1.4, -9.0), -8, 3.2)


@glyph("os-freight-rolling-road-ramp")
def g_freight_rolling(c):
    # A whole lorry on a low wagon at the top of a ramp.
    c.stroke([(-11.2, -10.4), (-5.4, -6.4), (11.2, -6.4)], 2.2)
    c.rect(-6.6, -2.6, 3.8, 7.4)
    c.poly([(4.8, -2.6), (4.8, 4.4), (8.2, 4.4), (10.8, 0.6), (10.8, -2.6)])
    c.poly([(6.2, 0.6), (6.2, 3.0), (7.6, 3.0), (9.2, 0.6)], RIM)
    for x in (-4.0, 0.0, 7.6):
        c.disc(x, -3.2, 2.2)
    for x in (-1.0, 3.2, 7.4):
        c.disc(x, -9.2, 1.3)


@glyph("os-freight-goods-dock-rail")
def g_freight_dock_rail(c):
    # A shed's roof over a dock with a pallet, a covered wagon at its edge.
    c.stroke([(-11.2, 4.4), (-4.6, 8.8), (3.2, 5.6)], 2.6)
    c.stroke([(-9.8, 4.4), (-9.8, -5.0)], 2.2)
    c.rect(-11.2, -10.4, 0.4, -5.6)
    c.rect(-6.8, -4.4, -1.0, 1.0)
    c.rect(2.6, -6.4, 11.2, 2.6)
    c.stroke([(6.9, -5.2), (6.9, 1.4)], 1.0, RIM)
    c.disc(4.8, -8.6, 1.8)
    c.disc(9.2, -8.6, 1.8)


@glyph("os-freight-goods-dock-road")
def g_freight_dock_road(c):
    # Two dock doors in a wall, a lorry backed up to one.
    c.poly([(-11.2, -10.4), (-11.2, 8.8), (11.2, 8.8), (11.2, -10.4), (9.4, -10.4), (9.4, 5.6), (1.2, 5.6), (1.2, -10.4), (-1.2, -10.4), (-1.2, 5.6), (-9.4, 5.6), (-9.4, -10.4)])
    for y in (3.6, 0.8, -2.0):
        c.stroke([(-8.0, y), (-2.6, y)], 1.4)
    c.rect(2.6, -7.6, 8.0, 3.8)
    c.stroke([(5.3, -6.2), (5.3, 2.4)], 0.9, RIM)
    c.disc(3.7, -9.2, 1.4)
    c.disc(6.9, -9.2, 1.4)


@glyph("os-freight-vehicle-ramp")
def g_freight_vehicle_ramp(c):
    # A car driving down off a wagon's deck.
    c.stroke([(-11.2, -10.0), (1.0, -4.0), (11.2, -4.0)], 2.2)
    c.disc(4.6, -8.2, 1.8)
    c.disc(9.4, -8.2, 1.8)
    body = [(-8.0, -0.6), (-8.0, 2.4), (-5.2, 3.2), (-3.0, 6.6), (2.6, 6.6), (4.6, 3.2), (6.2, 2.6), (6.2, -0.6)]
    c.poly(moved(rotated(body, 26), -1.2, 0.8))
    c.poly(moved(rotated([(-3.6, 3.2), (-2.2, 5.2), (1.8, 5.2), (3.0, 3.2)], 26), -1.2, 0.8), RIM)
    for x in (-5.0, 3.4):
        p = moved(rotated([(x, -0.6)], 26), -1.2, 0.8)[0]
        c.disc(p[0], p[1], 2.4, RIM)
        c.disc(p[0], p[1], 1.8)


@glyph("os-freight-bulk-loader")
def g_freight_bulk_loader(c):
    # A silo pouring into an open wagon.
    c.poly([(-6.6, 11.0), (6.6, 11.0), (6.6, 4.4), (1.8, 0.4), (-1.8, 0.4), (-6.6, 4.4)])
    drops(c, 0.0, -1.4)
    c.poly([(-9.6, -1.6), (-8.0, -7.4), (8.0, -7.4), (9.6, -1.6), (7.0, -1.6), (6.0, -5.0), (-6.0, -5.0), (-7.0, -1.6)])
    c.disc(-5.4, -9.4, 1.8)
    c.disc(5.4, -9.4, 1.8)


@glyph("os-freight-bulk-pit")
def g_freight_bulk_pit(c):
    # A hopper wagon emptying down into a pit below the rail.
    c.poly([(-9.4, 10.4), (9.4, 10.4), (9.4, 6.6), (3.0, 2.0), (-3.0, 2.0), (-9.4, 6.6)])
    c.disc(-7.0, 2.2, 2.0)
    c.disc(7.0, 2.2, 2.0)
    c.stroke([(-11.2, -1.2), (-5.0, -1.2), (-3.2, -9.8), (3.2, -9.8), (5.0, -1.2), (11.2, -1.2)], 2.2)
    drops(c, 0.0, -1.0)
    c.poly([(-2.4, -8.6), (0.0, -5.6), (2.4, -8.6)])


@glyph("os-freight-rotary-dumper")
def g_freight_dumper(c):
    # A wagon held in a ring and turned over, its load falling out.
    c.ring(0.0, 1.4, 8.8, 2.4)
    body = [(-4.4, -3.4), (4.4, -3.4), (4.4, 3.4), (2.4, 3.4), (2.4, -1.4), (-2.4, -1.4), (-2.4, 3.4), (-4.4, 3.4)]
    c.poly(moved(rotated(body, 128), 0.6, 2.4))
    c.rect(-6.6, -12.0, 6.6, -9.2)
    for x, y in ((-3.4, -1.4), (-1.0, -3.0), (-3.6, -4.0)):
        c.disc(x, y, 1.0)
    arrow_head(c, (8.4, 3.4), 290, 5.0)


@glyph("os-freight-bulk-grab")
def g_freight_grab(c):
    # A grab, its jaws open over a heap.
    c.stroke([(-1.6, 11.2), (-1.6, 6.4)], 1.3)
    c.stroke([(1.6, 11.2), (1.6, 6.4)], 1.3)
    c.rect(-3.4, 4.0, 3.4, 7.0, radius=0.6)
    for s in (-1, 1):
        c.poly([(s * 1.0, 4.4), (s * 7.4, 2.4), (s * 8.4, -2.6), (s * 3.6, -5.0), (s * 4.4, -0.6), (s * 1.0, 1.0)])
    c.poly([(-11.0, -10.8), (-4.0, -7.0), (0.0, -5.4), (4.0, -7.0), (11.0, -10.8)])


def tank_wagon_side(c):
    c.rect(-10.4, -5.8, 10.4, 1.0, radius=3.2)
    c.rect(-1.8, 0.6, 1.8, 2.6)
    c.stroke([(-9.4, -7.0), (9.4, -7.0)], 1.6)
    c.disc(-6.0, -9.2, 1.9)
    c.disc(6.0, -9.2, 1.9)


@glyph("os-freight-tank-rack")
def g_freight_tank_rack(c):
    # A tank wagon under a loading arm, a drop on its side.
    tank_wagon_side(c)
    c.stroke([(-10.4, 3.6), (-10.4, 9.4), (0.0, 9.4), (0.0, 4.6)], 2.2)
    c.poly(drop_points(0.0, -2.8, 1.7), RIM)


@glyph("os-freight-gas-rack")
def g_freight_gas_rack(c):
    # A tank wagon under a loading arm, a flame on its side.
    tank_wagon_side(c)
    c.stroke([(-10.4, 3.6), (-10.4, 9.4), (0.0, 9.4), (0.0, 4.6)], 2.2)
    c.poly([(0.2, 0.2), (2.2, -2.2), (1.8, -4.4), (0.0, -5.2), (-1.8, -4.4), (-2.0, -2.6), (-1.0, -1.8)], RIM)


def logs(c, y, r=2.9):
    """Three logs stacked, their cut ends towards us, the lowest on y."""
    for x, dy in ((-r - 0.2, 0.0), (r + 0.2, 0.0), (0.0, 1.76 * r)):
        c.disc(x, y + r + dy, r)
        c.ring(x, y + r + dy, r * 0.42, 0.9, RIM)


@glyph("os-freight-timber-yard")
def g_freight_timber(c):
    # A grapple over a stack of logs.
    c.stroke([(0.0, 11.2), (0.0, 8.0)], 2.2)
    for s in (-1, 1):
        c.stroke([(0.0, 8.0), (s * 6.6, 6.6), (s * 7.8, 2.2), (s * 5.2, -0.4)], 2.0)
    logs(c, -9.4)
    c.stroke([(-9.6, -10.6), (9.6, -10.6)], 1.6)


@glyph("os-freight-steel-hall")
def g_freight_steel(c):
    # A hall's roof, a crane in it holding a coil.
    c.stroke([(-11.2, 5.6), (0.0, 10.4), (11.2, 5.6)], 2.6)
    c.stroke([(-9.8, 5.0), (-9.8, -10.4)], 2.2)
    c.stroke([(9.8, 5.0), (9.8, -10.4)], 2.2)
    c.stroke([(-9.8, 3.8), (9.8, 3.8)], 1.8)
    c.stroke([(0.0, 3.8), (0.0, 0.4)], 1.4)
    c.disc(0.0, -4.4, 5.0)
    c.disc(0.0, -4.4, 1.8, RIM)
    c.ring(0.0, -4.4, 3.4, 0.7, RIM)


@glyph("os-freight-livestock-ramp")
def g_freight_livestock(c):
    # A cow walking up a ramp to a wagon's floor.
    c.stroke([(-11.2, -10.6), (4.0, -4.6), (11.2, -4.6)], 2.2)

    def up(points):
        return moved(rotated(points, 21.5), -1.0, -0.6)
    c.poly(up([(-7.0, 0.6), (-7.0, 6.2), (-6.0, 7.2), (3.6, 7.2), (6.4, 9.6), (8.0, 9.6), (11.0, 6.4), (10.4, 4.6), (7.4, 5.0), (4.6, 1.6), (3.2, 0.6)]))
    for x in (-5.9, -3.2, 0.6, 3.0):
        c.stroke(up([(x, 1.4), (x, -4.4)]), 1.7)
    c.stroke(up([(-6.8, 6.4), (-8.6, 4.6), (-8.6, 1.6)]), 1.3)
    c.stroke(up([(6.6, 9.4), (6.2, 11.4)]), 1.4)
    p = up([(8.0, 7.6)])[0]
    c.disc(p[0], p[1], 0.7, RIM)


def roll_cage(c, x0, x1, y0, y1):
    c.stroke([(x0, y0), (x0, y1)], 1.6)
    c.stroke([(x1, y0), (x1, y1)], 1.6)
    c.stroke([(x0, y0), (x1, y0)], 1.8)
    c.rect(x0 + 1.6, y0 + 1.4, x1 - 1.6, y0 + (y1 - y0) * 0.45)
    c.rect(x0 + 1.6, y0 + (y1 - y0) * 0.45 + 0.9, x0 + (x1 - x0) * 0.62, y0 + (y1 - y0) * 0.78)
    c.disc(x0 + 0.8, y0 - 1.8, 1.4)
    c.disc(x1 - 0.8, y0 - 1.8, 1.4)


@glyph("os-freight-parcel-platform")
def g_freight_parcel(c):
    # A roll cage of parcels on a platform's edge, going aboard.
    c.poly([(-11.2, -11.2), (-11.2, -8.4), (3.6, -8.4), (3.6, -11.2)])
    roll_cage(c, -9.2, 0.6, -4.4, 8.8)
    arrow(c, (3.0, 2.2), (11.2, 2.2), 2.4, 5.4)


# --- what goods wait in ---

@glyph("os-freight-store-container-stack")
def g_store_boxes(c):
    # Containers three high.
    for x, y in ((-10.8, -10.0), (0.6, -10.0), (-10.8, -3.2), (0.6, -3.2), (-5.1, 3.6)):
        c.rect(x, y, x + 10.2, y + 5.8)
        for k in (2.55, 5.1, 7.65):
            c.stroke([(x + k, y + 1.4), (x + k, y + 4.4)], 0.8, RIM)


@glyph("os-freight-store-stockpile")
def g_store_pile(c):
    # A heap at the foot of a belt.
    c.poly([(-11.2, -9.8), (-2.0, 1.4), (1.6, 1.4), (11.2, -9.8)])
    c.stroke([(-11.0, 1.6), (-3.2, 8.4), (-0.4, 8.4)], 2.2)
    drops(c, 1.0, 6.4)
    for x, y in ((-3.4, -4.4), (1.2, -2.0), (3.8, -6.6), (-1.4, -7.2)):
        c.disc(x, y, 0.8, RIM)


@glyph("os-freight-store-silo")
def g_store_silo(c):
    # Two round silos with pointed roofs.
    for x in (-9.6, 0.8):
        c.poly([(x, -5.6), (x, 6.0), (x + 4.4, 10.4), (x + 8.8, 6.0), (x + 8.8, -5.6), (x + 5.8, -8.4), (x + 3.0, -8.4)])
        c.stroke([(x + 0.8, 4.8), (x + 8.0, 4.8)], 0.9, RIM)
        c.stroke([(x + 0.8, -10.8), (x + 0.8, -5.6)], 1.4)
        c.stroke([(x + 8.0, -10.8), (x + 8.0, -5.6)], 1.4)


@glyph("os-freight-store-tank")
def g_store_tank(c):
    # A round storage tank with a drop on it.
    c.rect(-9.4, -10.0, 9.4, 4.6, radius=0.8)
    c.poly([(-9.4, 5.6), (0.0, 9.4), (9.4, 5.6)])
    c.poly(drop_points(0.0, -3.4, 3.2), RIM)


@glyph("os-freight-store-gas-tank")
def g_store_gas(c):
    # A round gas tank on legs with a flame on it.
    c.disc(0.0, 2.0, 8.6)
    for x in (-5.8, 0.0, 5.8):
        c.stroke([(x, -2.0), (x, -10.6)], 1.8)
    c.stroke([(-8.6, -10.8), (8.6, -10.8)], 1.6)
    c.poly([(0.6, 7.4), (4.0, 2.6), (3.4, -1.2), (0.0, -2.8), (-3.4, -1.2), (-3.8, 2.0), (-2.0, 3.8), (-1.2, 2.4)], RIM)


@glyph("os-freight-store-shed")
def g_store_shed(c):
    # A wide shed with a sliding door and pallets inside.
    c.poly([(-11.2, -10.4), (-11.2, 4.0), (0.0, 9.4), (11.2, 4.0), (11.2, -10.4), (6.8, -10.4), (6.8, 1.4), (-6.8, 1.4), (-6.8, -10.4)])
    c.rect(-5.2, -10.4, -0.5, -5.6)
    c.rect(0.5, -10.4, 5.2, -5.6)
    c.rect(-2.35, -4.6, 2.35, -0.2)


@glyph("os-freight-store-car-park")
def g_store_cars(c):
    # New cars in rows, seen from above.
    for x in (-10.8, -3.2, 4.4):
        for y in (-10.6, 0.8):
            c.rect(x, y, x + 6.4, y + 9.8, radius=1.8)
            c.rect(x + 1.2, y + 5.6, x + 5.2, y + 7.4, RIM)
            c.rect(x + 1.2, y + 1.6, x + 5.2, y + 3.0, RIM)


@glyph("os-freight-store-log-deck")
def g_store_logs(c):
    # A stack of logs between posts.
    r = 2.6
    for row, n in enumerate((3, 2, 1)):
        for i in range(n):
            x, y = (i - (n - 1) / 2) * 2 * (r + 0.2), -7.6 + row * 1.8 * r
            c.disc(x, y, r)
            c.ring(x, y, r * 0.42, 0.8, RIM)
    for x in (-10.0, 10.0):
        c.stroke([(x, -10.2), (x, 6.0)], 2.0)
    c.stroke([(-10.0, -11.0), (10.0, -11.0)], 1.6)


@glyph("os-freight-store-pen")
def g_store_pen(c):
    # A cow's head over the rails of a pen.
    for s in (-1, 1):
        c.stroke([(s * 2.6, 8.2), (s * 5.0, 9.0), (s * 5.4, 11.4)], 1.7)
        c.poly([(s * 3.4, 7.8), (s * 8.4, 7.4), (s * 7.6, 5.0), (s * 4.0, 5.2)])
    c.poly([(-3.8, 8.8), (3.8, 8.8), (4.2, 4.6), (3.0, 0.4), (3.4, -2.0), (2.0, -3.6), (-2.0, -3.6), (-3.4, -2.0), (-3.0, 0.4), (-4.2, 4.6)])
    for s in (-1, 1):
        c.disc(s * 2.0, 5.2, 0.8, RIM)
        c.disc(s * 1.3, -1.6, 0.7, RIM)
    for x in (-10.0, 10.0):
        c.stroke([(x, -11.0), (x, 1.6)], 2.4)
    for y in (-5.6, -9.4):
        c.stroke([(-10.0, y), (10.0, y)], 2.2)
    for s in (-1, 1):
        c.stroke([(s * 10.0, -1.4), (s * 5.4, -1.4)], 2.2)


def trailer_side(c, y=0.0):
    c.rect(-11.0, y - 1.6, 11.0, y + 8.0)
    c.stroke([(-9.6, y - 3.0), (9.6, y - 3.0)], 1.6)
    c.disc(-7.6, y - 5.2, 2.0)
    c.disc(-2.8, y - 5.2, 2.0)
    c.stroke([(6.6, y - 3.0), (6.6, y - 7.0)], 1.8)


@glyph("os-freight-store-trailer-park")
def g_store_trailers(c):
    # A trailer standing on its legs without a tractor.
    trailer_side(c, 0.6)
    for x in (-5.5, 0.0, 5.5):
        c.stroke([(x, 0.4), (x, 7.2)], 0.9, RIM)
    c.stroke([(-11.2, -9.0), (11.2, -9.0)], 1.6)


@glyph("os-freight-store-lorry-park")
def g_store_lorries(c):
    # A lorry in a marked bay, seen from above.
    c.stroke([(-9.6, -11.0), (-9.6, 11.0)], 2.0)
    c.stroke([(9.6, -11.0), (9.6, 11.0)], 2.0)
    c.rect(-4.8, -10.6, 4.8, 4.0, radius=0.6)
    c.rect(-4.4, 5.2, 4.4, 10.8, radius=1.4)
    c.rect(-3.0, 7.6, 3.0, 9.2, RIM)


@glyph("os-freight-gate")
def g_freight_gate(c):
    # A gatehouse and its barrier, half raised.
    c.rect(-11.0, -10.4, -4.0, 3.4)
    c.poly([(-12.0, 3.4), (-12.0, 6.0), (-3.0, 6.0), (-3.0, 3.4)])
    c.rect(-9.4, -2.6, -5.6, 1.4, RIM)
    c.stroke([(-1.2, -10.4), (-1.2, -2.4)], 2.6)
    c.stroke([(-1.2, -2.8), (10.6, 4.4)], 2.6)
    for t in (0.35, 0.68):
        x, y = -1.2 + 11.8 * t, -2.8 + 7.2 * t
        c.stroke([(x - 0.8, y + 1.3), (x + 0.8, y - 1.3)], 1.2, RIM)


# --- what a place or a store may also take ---

@glyph("os-freight-reefer")
def g_freight_reefer(c):
    # A snowflake.
    for a in (90, 30, 150):
        t = math.radians(a)
        c.stroke([(-10.4 * math.cos(t), -10.4 * math.sin(t)), (10.4 * math.cos(t), 10.4 * math.sin(t))], 2.2)
    for k in range(6):
        for s in (-1, 1):
            c.stroke(rotated([(6.0, 0.0), (9.2, s * 3.2)], 90 + 60 * k), 1.8)


@glyph("os-freight-dangerous")
def g_freight_dangerous(c):
    # The diamond placard of dangerous goods, a flame in it.
    c.poly([(0.0, 11.8), (11.8, 0.0), (0.0, -11.8), (-11.8, 0.0)])
    c.stroke([(0.0, 9.0), (9.0, 0.0), (0.0, -9.0), (-9.0, 0.0)], 0.9, RIM, closed=True)
    c.poly([(0.6, 6.8), (4.2, 1.8), (3.8, -2.6), (0.0, -4.6), (-3.8, -2.6), (-4.2, 1.0), (-2.2, 3.0), (-1.4, 1.4)], RIM)


# --- the UN classes of dangerous goods: our own simple placards, a picture over the class's number ---

# The figures 1 to 9 as strokes in a box one wide and two high, its foot at 0.
HAZARD_FIGURES = {
    "1": [[(0.1, 1.55), (0.55, 2.0), (0.55, 0.0)]],
    "2": [[(0.0, 1.6), (0.25, 2.0), (0.75, 2.0), (1.0, 1.55), (0.0, 0.0), (1.0, 0.0)]],
    "3": [[(0.0, 2.0), (1.0, 2.0), (0.45, 1.2), (0.95, 0.85), (0.9, 0.2), (0.5, 0.0), (0.0, 0.2)]],
    "4": [[(0.75, 0.0), (0.75, 2.0), (0.0, 0.65), (1.05, 0.65)]],
    "5": [[(0.95, 2.0), (0.1, 2.0), (0.05, 1.15), (0.65, 1.2), (1.0, 0.75), (0.75, 0.05), (0.0, 0.05)]],
    "6": [[(0.8, 2.0), (0.15, 1.2), (0.0, 0.55), (0.3, 0.0), (0.75, 0.0), (1.0, 0.5), (0.75, 1.05), (0.2, 1.05)]],
    "7": [[(0.0, 2.0), (1.0, 2.0), (0.35, 0.0)]],
    "8": [[(0.5, 1.08), (0.1, 1.5), (0.5, 2.0), (0.9, 1.5), (0.5, 1.08), (0.0, 0.5), (0.5, 0.0), (1.0, 0.5), (0.5, 1.08)]],
    "9": [[(0.2, 0.0), (0.85, 0.8), (1.0, 1.45), (0.7, 2.0), (0.25, 2.0), (0.0, 1.5), (0.25, 0.95), (0.8, 0.95)]],
}


def hazard_number(c, text, foot, size):
    """A class or division ("3", "2.1") centred, its foot at `foot`, each figure `size` wide and twice as high."""
    wide = size * (1.0 if len(text) == 1 else 3.0)
    for i, ch in enumerate(text):
        if ch == ".":
            c.disc(0.0, foot + 0.1, size * 0.24, RIM)
            continue
        x = -wide / 2 if i == 0 else wide / 2 - size
        for line in HAZARD_FIGURES[ch]:
            c.stroke([(x + size * a, foot + size * b) for a, b in line], size * 0.42, RIM)


def hazard_flame(c, y, s=1.0, colour=RIM):
    c.poly([(0.5 * s, y + 4.6 * s), (3.0 * s, y + 0.8 * s), (2.8 * s, y - 2.0 * s), (0.0, y - 3.2 * s),
            (-2.8 * s, y - 2.0 * s), (-3.0 * s, y + 0.6 * s), (-1.6 * s, y + 2.2 * s), (-1.0 * s, y + 0.9 * s)], colour)


def hazard_burst(c):
    # What explodes: a burst, bits of it flying off.
    pts = []
    for k in range(16):
        r = 4.2 if k % 2 == 0 else 1.9
        a = math.radians(90 + 22.5 * k)
        pts.append((r * math.cos(a), 3.4 + r * math.sin(a)))
    c.poly(pts, RIM)
    for x, y in ((-5.2, 1.0), (5.2, 1.0)):
        c.disc(x, y, 0.9, RIM)


def hazard_skull(c):
    c.disc(0.0, 4.6, 3.0, RIM)
    c.rect(-1.6, 0.6, 1.6, 3.0, colour=RIM)
    for s in (-1, 1):
        c.disc(s * 1.25, 4.6, 0.85)
        c.stroke([(s * 4.6, -0.6), (-s * 2.6, 1.2)], 1.0, RIM)


def hazard_cylinder(c):
    c.rect(-1.9, -0.2, 1.9, 6.2, radius=1.6, colour=RIM)
    c.rect(-0.8, 6.0, 0.8, 7.6, colour=RIM)


def hazard_over_ring(c):
    # An oxidiser: a flame on a ring.
    c.ring(0.0, 1.4, 1.9, 1.1, RIM)
    hazard_flame(c, 5.4, 0.6)


def hazard_wet(c):
    # Burns when wet: a flame between two drops.
    hazard_flame(c, 3.4, 0.9)
    for s in (-1, 1):
        c.poly(drop_points(s * 5.0, 0.6, 1.0), RIM)


def hazard_infectious(c):
    for k in range(3):
        a = math.radians(90 + 120 * k)
        c.ring(2.3 * math.cos(a), 3.2 + 2.3 * math.sin(a), 2.0, 1.0, RIM)
    c.disc(0.0, 3.2, 1.0, RIM)


def hazard_trefoil(c):
    for k in range(3):
        a = 90 + 120 * k
        c.poly([(1.6 * math.cos(math.radians(t)), 3.0 + 1.6 * math.sin(math.radians(t))) for t in (a - 30, a, a + 30)]
               + [(4.8 * math.cos(math.radians(t)), 3.0 + 4.8 * math.sin(math.radians(t))) for t in range(a + 30, a - 31, -10)], RIM)
    c.disc(0.0, 3.0, 0.95, RIM)


def hazard_corrosive(c):
    # Drops that eat into a bar.
    for x in (-2.2, 2.2):
        c.poly(drop_points(x, 4.2, 1.15), RIM)
    c.poly([(-6.0, 1.8), (-3.4, 1.8), (-2.2, 0.8), (-1.0, 1.8), (1.0, 1.8), (2.2, 0.8), (3.4, 1.8), (6.0, 1.8), (6.0, -0.6), (-6.0, -0.6)], RIM)


def hazard_stripes(c):
    for x in (-4.8, -2.4, 0.0, 2.4, 4.8):
        c.stroke([(x, 0.4), (x, 9.6 - abs(x))], 1.0, RIM)


def hazard_solid(c):
    # A flammable solid: a flame between stripes.
    hazard_flame(c, 3.2, 0.85)
    for s in (-1, 1):
        for x, top in ((4.2, 5.4), (6.2, 3.2)):
            c.stroke([(s * x, 0.2), (s * x, top)], 1.0, RIM)


def hazard_hot(c):
    # Burns by itself: a flame that rises from a filled ground.
    hazard_flame(c, 3.8, 0.9)
    c.rect(-7.4, -1.0, 7.4, 0.2, colour=RIM)


def hazard_peroxide(c):
    # A flame with a second one in it.
    hazard_flame(c, 3.4, 1.05)
    hazard_flame(c, 2.4, 0.5, INK)


# The class as a placard writes it, its picture (None: the number alone, as 1.4 to 1.6 have it).
HAZARD_CLASSES = {
    "1.1": hazard_burst, "1.2": hazard_burst, "1.3": hazard_burst, "1.4": None, "1.5": None, "1.6": None,
    "2.1": lambda c: hazard_flame(c, 3.4), "2.2": hazard_cylinder, "2.3": hazard_skull, "3": lambda c: hazard_flame(c, 3.4),
    "4.1": hazard_solid, "4.2": hazard_hot, "4.3": hazard_wet, "5.1": hazard_over_ring, "5.2": hazard_peroxide,
    "6.1": hazard_skull, "6.2": hazard_infectious, "7": hazard_trefoil, "8": hazard_corrosive, "9": hazard_stripes,
}


def _register_hazard(text, picture):
    @glyph("os-hazard-" + text.replace(".", "-"))
    def draw(c):
        c.poly([(0.0, 11.8), (11.8, 0.0), (0.0, -11.8), (-11.8, 0.0)])
        if picture is None:
            hazard_number(c, text, -3.6, 3.6)
        else:
            picture(c)
            hazard_number(c, text, -7.4 if len(text) == 1 else -6.4, 2.6 if len(text) == 1 else 2.2)


for _text, _picture in HAZARD_CLASSES.items():
    _register_hazard(_text, _picture)


@glyph("os-freight-food")
def g_freight_food(c):
    # A milk churn.
    c.poly([(-6.4, -10.6), (-6.4, 2.0), (-3.4, 5.6), (-3.4, 8.0), (3.4, 8.0), (3.4, 5.6), (6.4, 2.0), (6.4, -10.6)])
    c.rect(-4.8, 8.8, 4.8, 11.2, radius=0.8)
    for s in (-1, 1):
        c.stroke([(s * 5.4, 4.8), (s * 9.2, 3.2), (s * 8.4, -1.2)], 1.8)
    c.poly(drop_points(0.0, -4.4, 2.8), RIM)


# --- what a yard's track is for: tracks from above, a train on them where one stands ---

def track_line(c, y, x0=-11.2, x1=11.2, width=2.0):
    c.stroke([(x0, y), (x1, y)], width)


def train_bar(c, x0, x1, y, cars=2):
    """A train from above: a bar of cars."""
    w = (x1 - x0 + 0.8) / cars
    for i in range(cars):
        c.rect(x0 + i * w, y - 2.5, x0 + (i + 1) * w - 0.8, y + 2.5, radius=0.9)


@glyph("os-freight-role-none")
def g_role_none(c):
    # Ordinary track: two rails on sleepers.
    for x in (-8.4, -2.8, 2.8, 8.4):
        c.stroke([(x, -6.4), (x, 6.4)], 2.2)
    for y in (-3.4, 3.4):
        c.stroke([(-11.2, y), (11.2, y)], 3.2, RIM)
        track_line(c, y, width=1.9)


@glyph("os-freight-role-arrival")
def g_role_arrival(c):
    # Into the yard.
    c.stroke([(10.4, 9.6), (10.4, -9.6)], 2.6)
    arrow(c, (-11.0, 3.6), (7.0, 3.6), 3.0, 7.0)
    track_line(c, -6.6, -11.2, 8.0)


@glyph("os-freight-role-departure")
def g_role_departure(c):
    # Out of the yard.
    c.stroke([(-10.4, 9.6), (-10.4, -9.6)], 2.6)
    arrow(c, (-6.6, 3.6), (11.4, 3.6), 3.0, 7.0)
    track_line(c, -6.6, -8.0, 11.2)


@glyph("os-freight-role-loading")
def g_role_loading(c):
    # A box let down onto a wagon.
    c.rect(-5.4, 5.2, 5.4, 11.2, radius=0.6)
    arrow(c, (0.0, 4.4), (0.0, -3.0), 2.4, 5.0)
    c.rect(-10.4, -6.6, 10.4, -4.0)
    c.disc(-6.2, -8.2, 1.7)
    c.disc(6.2, -8.2, 1.7)
    track_line(c, -10.8, width=1.4)


@glyph("os-freight-role-holding")
def g_role_holding(c):
    # Trains waiting side by side.
    track_line(c, 0.0, width=1.4)
    for y in (7.4, 0.0, -7.4):
        track_line(c, y, width=1.4)
    train_bar(c, -8.8, 8.8, 7.4, 3)
    train_bar(c, -8.8, 2.6, 0.0, 2)
    train_bar(c, -8.8, 8.8, -7.4, 3)


@glyph("os-freight-role-siding")
def g_role_siding(c):
    # A track that leaves the line for a factory.
    c.poly([(-1.0, 1.0), (-1.0, 8.2), (3.0, 5.4), (3.0, 8.2), (7.0, 5.4), (7.0, 10.8), (10.6, 10.8), (10.6, 1.0)])
    track_line(c, -9.0, width=2.4)
    c.stroke([(-9.6, -9.0), (-3.4, -3.0), (10.6, -3.0)], 2.4)


@glyph("os-freight-role-loop")
def g_role_loop(c):
    # A balloon loop.
    c.arc(3.0, 2.0, 7.4, -118, 208, 2.6)
    c.stroke([(-0.5, -4.5), (-4.4, -8.4), (-11.0, -8.4)], 2.6)
    c.stroke([(-3.5, -1.5), (-5.6, -6.4)], 2.6)
    arrow_head(c, (4.9, 9.2), 150, 4.6)


@glyph("os-freight-role-bowl")
def g_role_bowl(c):
    # Tracks that fan out, wagons on them.
    for y in (8.4, 2.8, -2.8, -8.4):
        c.stroke([(-11.2, 0.0), (-8.0, 0.0), (-1.6, y), (11.2, y)], 1.9)
    c.rect(4.6, 6.2, 11.0, 10.6, radius=0.9)
    c.rect(1.8, 0.6, 11.0, 5.0, radius=0.9)
    c.rect(6.6, -5.0, 11.0, -0.6, radius=0.9)
    c.rect(3.4, -10.6, 11.0, -6.2, radius=0.9)


@glyph("os-freight-role-hump")
def g_role_hump(c):
    # A wagon rolling down off a hump.
    c.poly([(-11.2, -9.8), (-11.2, -7.6)] + arc_points(-1.0, -7.6, 7.4, 8.0, 180, 0, 16) + [(11.2, -9.0), (11.2, -9.8)])
    c.poly(moved(rotated(rounded_rect(-3.6, 1.2, 3.6, 6.4, 0.6), -38), 3.4, -0.6))
    for x in (-2.0, 2.0):
        p = moved(rotated([(x, 0.6)], -38), 3.4, -0.6)[0]
        c.disc(p[0], p[1], 1.6)
    arrow(c, (-8.6, 7.6), (-1.4, 7.6), 2.0, 4.6)


@glyph("os-freight-role-depot")
def g_role_depot(c):
    # A shed over a locomotive.
    c.stroke([(-10.4, -10.4), (-10.4, 4.6), (0.0, 9.8), (10.4, 4.6), (10.4, -10.4)], 2.6)
    c.rect(-5.8, -7.6, 5.8, 3.0, radius=1.6)
    c.rect(-3.8, -1.8, 3.8, 1.2, RIM)
    c.disc(-3.4, -5.0, 1.0, RIM)
    c.disc(3.4, -5.0, 1.0, RIM)
    c.stroke([(-7.0, -10.4), (7.0, -10.4)], 1.8)
