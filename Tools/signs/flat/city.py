"""The build bar's categories, the managers, the bar's actions and the options of a tool in hand."""
import math

from .canvas import sign, turned

# ------------------------------------------------------------- categories


@sign("flat-cat-roads")
def roads(c):
    c.poly([(-3.0, 10.4), (3.0, 10.4), (7.0, -10.4), (-7.0, -10.4)], .8)
    for y0, y1, w0, w1 in ((-11.5, -6.4, 1.5, 1.3), (-3.0, 1.4, 1.2, 1.0), (4.6, 8.0, .9, .8)):
        c.poly([(-w0, y0), (w0, y0), (w1, y1), (-w1, y1)], cut=True)
    for s in (-1, 1):
        c.poly([(s * 10.7, 2.4), (s * 7.9, 2.4), (s * 10.0, -10.4), (s * 10.7, -10.4)], .7)


@sign("flat-cat-transport")
def transport(c):
    c.rect(4.6, -8.0, 11.3, 6.4, 1.8)
    c.rect(4.6, -8.0, 7, 6.4)
    c.rect(4.6, -.6, 9.2, 3.8, .5, cut=True)
    c.rect(6.6, -11, 9.8, -7, .9)
    c.rect(-11.3, -7.4, 3.0, 11.2, 3.8, gap=1.5)
    c.rect(-8.7, 1.4, .4, 7.6, 1.2, cut=True)
    for x in (-7.5, -.8):
        c.disc(x, -3.2, 1.45, cut=True)
    c.line([(-7.8, -8.0), (-9.8, -10.2)], 2.3)
    c.line([(-.5, -8.0), (1.5, -10.2)], 2.3)


@sign("flat-cat-zones")
def zones(c):
    c.rect(-11.2, .9, -.9, 11.2, 1.8)
    c.poly([(-6.05, 9.3), (-2.3, 6.0), (-3.5, 6.0), (-3.5, 2.9), (-8.6, 2.9), (-8.6, 6.0), (-9.8, 6.0)], cut=True)
    c.rect(.9, .9, 11.2, 11.2, 1.8)
    c.rect(-11.2, -11.2, -.9, -.9, 1.8)
    c.rect(.9, -11.2, 11.2, -.9, 1.8)
    c.rect(3.3, -8.8, 8.8, -3.3, .5, cut=True)


def bolt(c, x=0, y=0, k=1, cut=False, gap=0):
    c.poly([(x + k * a, y + k * b) for a, b in ((2.6, 10.6), (-6.4, -1.2), (-1.7, -1.2), (-3.7, -10.6), (5.4, 2.2), (.5, 2.2))], .7 * k, cut, gap)


def drop(c, x=0, y=0, k=1, cut=False, gap=0):
    """A drop 11.5 high at k=1, its middle at x, y."""
    p = lambda a, b: "%f %f" % (x + k * a, y + k * b)
    c.path("M" + p(0, 6.6) + "C" + p(1.4, 3.6) + " " + p(4.9, 1.2) + " " + p(4.9, -1.9) + "C" + p(4.9, -4.7) + " " + p(2.7, -6.6) + " " + p(0, -6.6)
           + "C" + p(-2.7, -6.6) + " " + p(-4.9, -4.7) + " " + p(-4.9, -1.9) + "C" + p(-4.9, 1.2) + " " + p(-1.4, 3.6) + " " + p(0, 6.6) + "Z", 0, 0, cut, gap)


@sign("flat-cat-utilities")
def utilities(c):
    bolt(c, -4.4, 0, .97)
    drop(c, 6.2, -3.6, 1.05, gap=1.5)


@sign("flat-cat-services")
def services(c):
    c.rect(-6.0, -11.2, 6.0, 11.2, 1.8)
    c.rect(-4.1, 3.0, 4.1, 5.9, .3, cut=True)
    c.rect(-1.45, .35, 1.45, 8.55, .3, cut=True)
    c.rect(-1.9, -11.4, 1.9, -4.4, .4, cut=True)
    for s in (-1, 1):
        c.rect(s * 7.6, -11.2, s * 11.4, 3.4, 1.0)


@sign("flat-cat-landscape")
def landscape(c):
    c.disc(4.4, 5.4, 5.8)
    c.line([(4.4, 2), (4.4, -6)], 2.5)
    c.path("M-11.3 -11.2L11.3 -11.2L11.3 -7.6C6 -7.4 2.4 -5 -.2 -1.4C-2.2 1.4 -4 1.9 -5.4 1.9C-7.6 1.9 -9 -1 -11.3 -3.4Z", gap=1.5)


# --------------------------------------------------------------- managers


def house(c, x=0, y=0, k=1, cut=False, gap=0):
    """A house 20 by 20 at k=1."""
    c.poly([(x + k * a, y + k * b) for a, b in ((0, 9.6), (-9.4, 1.6), (-9.4, -9.6), (9.4, -9.6), (9.4, 1.6))], .8, cut, gap)


def bang(c, x, y, h, w=2.3, cut=False):
    c.line([(x, y + h / 2 - w / 2), (x, y - h / 2 + w * 1.8)], w, cut=cut)
    c.disc(x, y - h / 2 + w * .58, w * .62, cut=cut)


@sign("flat-mgr-problems")
def problems(c):
    """A clipboard with an exclamation mark: the triangle stays for warnings only."""
    c.rect(-9.4, -11.3, 9.4, 9.2, 2.2)
    c.rect(-4.6, 6.6, 4.6, 11.4, 1.4, gap=1.4)
    bang(c, 0, -2.6, 12.4, 3.0, cut=True)


def person(c, x, y, k=1, gap=0):
    """Head and shoulders, 15 high at k=1, its foot at y."""
    c.disc(x, y + k * 11.2, k * 4.2, gap=gap)
    c.path("M%f %f L%f %f Q%f %f %f %f L%f %f Q%f %f %f %f L%f %fZ" % (
        x - 7 * k, y, x - 7 * k, y + 1.6 * k, x - 7 * k, y + 5.8 * k, x - 2.8 * k, y + 5.8 * k,
        x + 2.8 * k, y + 5.8 * k, x + 7 * k, y + 5.8 * k, x + 7 * k, y + 1.6 * k, x + 7 * k, y), 0, 0, False, gap)


@sign("flat-mgr-residents")
def residents(c):
    person(c, 5.9, -9.4, .8)
    person(c, -3.6, -9.4, 1.1, gap=1.6)


@sign("flat-mgr-finances")
def finances(c):
    for y in (-11.2, -5.3, .6):
        c.rect(-11.3, y, 2.8, y + 4.3, 1.6)
    c.disc(5.0, 4.8, 6.4, gap=1.5)
    c.rect(4.0, 1.5, 6.0, 8.1, 1.0, cut=True)


@sign("flat-mgr-economy")
def economy(c):
    """Industry and offices under a rising line."""
    c.path("M-11.2 -11.2L-11.2 -1.2L-6.6 -3.8L-6.6 -1.2L-2 -3.8L-2 -1.2L1.6 -3.4L1.6 -11.2Z", .1)
    for x in (-8.9, -4.6, -.3):
        c.rect(x - 1, -8.6, x + 1, -6.2, .2, cut=True)
    c.rect(3.4, -11.2, 11.2, 2.0, .6)
    for y in (-.9, -4.6, -8.3):
        for x in (5.3, 7.9):
            c.rect(x, y - .9, x + 1.7, y + .9, 0, cut=True)
    c.line([(-9.8, 3.0), (-4.4, 7.2), (-.6, 4.8), (5.2, 8.9)], 2.5)
    c.poly([(2.8, 10.9), (9.8, 11.0), (7.4, 4.6)], .2)


@sign("flat-mgr-politics")
def politics(c):
    """A ballot going into its box."""
    c.rect(-5.8, -2, 5.8, 11.3, 1.2)
    c.line([(-2.8, 5.6), (-.7, 3.3), (3.1, 7.9)], 2.0, cut=True)
    c.rect(-11.4, -11.2, 11.4, -.6, 1.8, gap=1.4)
    c.rect(-7.2, -4.7, 7.2, -2.7, 1.0, cut=True)


@sign("flat-mgr-statistics")
def statistics(c):
    c.rect(-11.2, -11.2, 11.2, -8.4, 1.2)
    c.rect(-10.0, -6.6, -4.8, 1.0, 1)
    c.rect(-2.6, -6.6, 2.6, 5.6, 1)
    c.rect(4.8, -6.6, 10.0, 11.2, 1)


def stop(c, x, y, r=3.4, gap=0):
    c.disc(x, y, r, gap=gap)
    c.disc(x, y, 1.4, cut=True)


@sign("flat-mgr-lines")
def lines(c):
    c.line([(-7.8, -7.8), (-7.8, 2), (-2, 7.8), (7.8, 7.8)], 2.8)
    c.line([(-.6, -7.8), (3.4, -7.8), (7.8, -3.4), (7.8, -1.2)], 2.8)
    for x, y in ((-7.8, -7.8), (7.8, 7.8), (-.6, -7.8), (7.8, -.6)):
        stop(c, x, y)


@sign("flat-mgr-districts")
def districts(c):
    """A town's area, divided in three by its borders."""
    c.path("M-10.9 3.6C-10.6 8.6 -6.6 11.2 -1.6 10.2C2.2 9.4 4.6 11.4 7.8 9.8C11.4 7.8 11.4 3.4 10.2 .4C9 -2.8 11.2 -5.4 9.2 -8.4C7 -11.6 2.6 -10.2 -1 -10.8C-5 -11.4 -9 -10.2 -10.2 -6.4C-11.2 -3 -11.2 .2 -10.9 3.6Z")
    c.path("M-13 -1.6C-8 -3.2 -4.6 1.8 -.4 .4", w=1.8, cut=True)
    c.path("M1.6 13C-1.4 7.4 2.4 4.6 -.4 .4", w=1.8, cut=True)
    c.path("M-.4 .4C3.6 -.8 4.4 -6.4 6.4 -13", w=1.8, cut=True)


@sign("flat-mgr-emergency")
def emergency(c):
    c.rect(-10.6, -11.2, 10.6, -7.1, 1.4)
    c.rect(-7.2, -5.5, 7.2, 1)
    c.pie(0, -1, 7.2, 0, 180)
    c.arc(0, -1, 3.9, 100, 170, 1.8, cut=True)
    for a in (22, 90, 158):
        t = math.radians(a)
        c.line([(9.6 * math.cos(t), -1 + 9.5 * math.sin(t)), (10.3 * math.cos(t), -1 + 11.1 * math.sin(t))] if a == 90 else
               [(9.2 * math.cos(t), .2 + 9.6 * math.sin(t)), (11.0 * math.cos(t), .2 + 11.5 * math.sin(t))], 2.5)


@sign("flat-mgr-news")
def news(c):
    c.rect(7.9, -10.2, 11.4, 4.6, 1.4)
    c.rect(-11.4, -10.2, 6.3, 10.4, 2.0)
    c.rect(-8.7, 4.4, 3.6, 7.8, .4, cut=True)
    c.rect(-8.7, -3.3, -3.2, 2.0, .4, cut=True)
    for y in (1.1, -2.4):
        c.line([(-.4, y), (2.8, y)], 1.7, cut=True)
    c.line([(-7.9, -6.7), (2.8, -6.7)], 1.7, cut=True)


@sign("flat-mgr-team")
def team(c):
    """Three people round a table."""
    c.ellipse(0, -6.2, 6.6, 3.2)
    c.disc(0, 7.9, 3.4)
    c.path("M-5 -.4L-5 1Q-5 3.6 -2.4 3.6L2.4 3.6Q5 3.6 5 1L5 -.4Z")
    for s in (-1, 1):
        c.disc(s * 8.3, 2.6, 2.9)
        c.path("M%f -1.8Q%f -1.6 %f -4L%f -9.4Q%f -9.8 %f -6.4Z" % (s * 7.6, s * 11.3, s * 11.3, s * 11.3, s * 9.4, s * 9.2))


# ---------------------------------------------------------------- actions


@sign("flat-act-undo")
def undo(c):
    c.path("M-7.5 4.6L3.4 4.6C7.4 4.6 9.6 1.8 9.6 -1.6C9.6 -5.2 7.2 -7.8 3.4 -7.8L-1.6 -7.8", w=3.0)
    c.poly([(-10.6, 4.6), (-4.2, 10.2), (-4.2, -1.0)], .7)


@sign("flat-act-bulldozer")
def bulldozer(c):
    c.rect(-11.4, -10.6, 4.6, -3.8, 3.4)
    for x in (-7.9, -3.4, 1.1):
        c.disc(x, -7.2, 1.4, cut=True)
    c.rect(-10.6, -2.4, 4.4, 3.2, 1)
    c.line([(-8.9, 2), (-8.9, 9.3), (-.6, 9.3), (1.4, 2)], 2.6)
    c.line([(4, -.2), (7.4, -.2)], 2.2)
    c.path("M6.6 4.2L9.2 4.2Q8.0 -4 11.5 -10.6L6.6 -10.6Z")


@sign("flat-act-search")
def search(c):
    c.ring(-2.2, 2.2, 6.9, 3.2)
    c.line([(3.9, -3.9), (9.3, -9.3)], 4.0)


@sign("flat-act-mapmodes")
def mapmodes(c):
    """The stack of sheets: map modes, and nothing else."""
    for y in (-4.8, 0):
        c.poly([(0, y + 4.6), (-10.4, y - .3), (0, y - 5.2), (10.4, y - .3)], .6)
        c.poly([(0, y + 9.6), (-12.6, y + 3.6), (0, y - 2.6), (12.6, y + 3.6)], .2, cut=True)
    c.poly([(0, 10.6), (-10.4, 5.6), (0, .6), (10.4, 5.6)], .6)


@sign("flat-act-view")
def view(c):
    c.path("M-11.3 0C-8 5.6 -4 8 0 8C4 8 8 5.6 11.3 0C8 -5.6 4 -8 0 -8C-4 -8 -8 -5.6 -11.3 0Z")
    c.disc(0, 0, 5.0, cut=True)
    c.disc(0, 0, 2.9)


@sign("flat-act-camera")
def camera(c):
    c.rect(-11.2, -8.8, 11.2, 5.8, 2.4)
    c.poly([(-4.6, 5), (-3, 8.6), (3, 8.6), (4.6, 5)], .7)
    c.disc(0, -1.2, 5.3, cut=True)
    c.disc(0, -1.2, 3.2)


@sign("flat-act-smallmap")
def smallmap(c):
    c.rect(-11.3, -9.6, 11.3, 9.6, 2.2)
    c.path("M-8.7 7L.6 7C-2.4 3.6 2.4 .4 -.6 -7L-8.7 -7Z", cut=True)
    c.rect(3.0, -2.6, 8.2, 2.6, .6, cut=True)


def bell_shape(c):
    c.path("M-8.6 -5.6C-6.2 -3.4 -6.8 .6 -6.2 4C-5.6 7.4 -3.2 9.2 0 9.2C3.2 9.2 5.6 7.4 6.2 4C6.8 .6 6.2 -3.4 8.6 -5.6Z", .7)
    c.disc(0, 9.6, 1.7)
    c.path("M-3.4 -8L3.4 -8C3 -10.2 1.6 -11.3 0 -11.3C-1.6 -11.3 -3 -10.2 -3.4 -8Z")


@sign("flat-act-bell")
def bell(c):
    bell_shape(c)


@sign("flat-act-bell-off")
def bell_off(c):
    bell_shape(c)
    c.line([(-9.6, 9.6), (9.6, -9.6)], 2.4, gap=1.5)


@sign("flat-act-menu")
def menu(c):
    for y in (-7.2, 0, 7.2):
        c.line([(-8.9, y), (8.9, y)], 3.2)


@sign("flat-act-music")
def music(c):
    c.ellipse(-6.1, -7.2, 4.2, 3.5)
    c.ellipse(6.6, -4.8, 4.2, 3.5)
    c.line([(-3.1, -7), (-3.1, 6.2)], 2.3)
    c.line([(9.6, -4.6), (9.6, 9)], 2.3)
    c.poly([(-3.4, 9), (-3.4, 5), (9.8, 7.4), (9.8, 10.6)], .6)


@sign("flat-act-lock")
def lock(c):
    c.arc(0, 4.2, 4.9, 0, 180, 3.0)
    for x in (-4.9, 4.9):
        c.line([(x, 4.2), (x, 0)], 3.0)
    c.rect(-8.4, -11, 8.4, 2, 2.2)
    c.disc(0, -3.2, 1.9, cut=True)
    c.line([(0, -4), (0, -6.6)], 1.9, cut=True)


@sign("flat-act-pin")
def pin(c):
    """A drawing pin: keep this panel open."""
    c.use(upright_pin, -.4, -.4, .96, -40)


def upright_pin(c):
    c.rect(-5.6, 8.2, 5.6, 11.4, 1.2)
    c.path("M-3.6 9L-3.2 2.2Q-7.2 .4 -7.4 -3L7.4 -3Q7.2 .4 3.2 2.2L3.6 9Z", .3)
    c.line([(0, -3), (0, -10.3)], 2.2)


@sign("flat-act-question")
def question(c):
    c.disc(0, 0, 11.2)
    c.path("M-3.6 2.8C-3.6 7 3.7 7 3.7 2.8C3.7 .2 0 .2 0 -2.4", w=2.5, cut=True)
    c.disc(0, -6.2, 1.6, cut=True)


@sign("flat-act-ideas")
def ideas(c):
    c.path("M-4.2 -4.4C-4.2 -1.6 -7.6 -.4 -7.6 4C-7.6 8.4 -4.2 11.3 0 11.3C4.2 11.3 7.6 8.4 7.6 4C7.6 -.4 4.2 -1.6 4.2 -4.4Z")
    c.arc(0, 3.9, 4.2, 95, 175, 1.7, cut=True)
    c.rect(-4.2, -8.0, 4.2, -5.9, .8)
    c.rect(-2.7, -11.4, 2.7, -9.4, 1)


# ------------------------------------------------- options of a tool in hand


@sign("flat-draw-straight")
def draw_straight(c):
    c.line([(-7.8, -7.8), (7.8, 7.8)], 2.8)
    c.disc(-7.8, -7.8, 3.5)
    c.disc(7.8, 7.8, 3.5)


@sign("flat-draw-curve")
def draw_curve(c):
    c.path("M-8 -8C-8 1.4 -1.4 8 8 8", w=2.8)
    c.disc(-8, -7.8, 3.5)
    c.disc(7.8, 8, 3.5)


@sign("flat-draw-grid")
def draw_grid(c):
    for v in (-6.8, 0, 6.8):
        c.line([(-10, v), (10, v)], 2.5)
        c.line([(v, -10), (v, 10)], 2.5)


@sign("flat-slope-ground")
def slope_ground(c):
    """The road follows the ground."""
    c.path("M-10 1.4C-7.4 8.8 -4.2 8.8 -1.6 4.6C1.2 .2 4.6 .2 10 6.6", w=2.8)
    c.path("M-11.4 -3.4C-7.4 4.4 -4 4.2 -1.4 0C1.6 -4.6 5 -4.2 11.4 2L11.4 -10.4L-11.4 -10.4Z")


@sign("flat-slope-even")
def slope_even(c):
    """An even slope, in cut and fill."""
    c.line([(-10, -1.2), (10, 8.4)], 2.8)
    c.poly([(-11.0, -10.0), (11.0, -10.0), (11.0, 4.0), (-11.0, -6.4)], .4)


@sign("flat-slope-bridge")
def slope_bridge(c):
    c.line([(-10, 6), (10, 6)], 2.8)
    for x in (-5.6, 5.6):
        c.line([(x, 5), (x, -6)], 2.5)
    c.path("M-11.4 -3.4C-6 -8 -3 -9 0 -9C3 -9 6 -8 11.4 -3.4L11.4 -11.2L-11.4 -11.2Z", gap=1.4)


@sign("flat-slope-tunnel")
def slope_tunnel(c):
    c.path("M-11.4 -10.8L-11.4 -1.6C-7 2.4 -4.6 10.6 0 10.6C4.6 10.6 7 2.4 11.4 -1.6L11.4 -10.8Z")
    c.line([(-12, -5.2), (12, -5.2)], 5.6, cut=True, butt=True)
    c.line([(-10, -5.2), (10, -5.2)], 2.6)


@sign("flat-power-wire")
def power_wire(c):
    """Overhead wire."""
    c.line([(-10.2, 9.8), (10.2, 9.8)], 2.3)
    c.line([(-7.4, -10), (-7.4, 9)], 2.7)
    c.line([(-7.4, 2.8), (-1, 8.8)], 2.1)
    bolt(c, 4.2, -2.6, .78)


@sign("flat-power-third-rail")
def power_third_rail(c):
    """Two running rails on a sleeper, and the live rail beside them."""
    c.rect(-11.3, -10, 11.3, -6.6, .8)
    for x in (-9.0, -.6):
        c.rect(x - 1.3, -7, x + 1.3, 1.6, .3)
        c.rect(x - 2.3, .4, x + 2.3, 3.2, .9)
    c.rect(6.4, -7, 9.2, -1)
    bolt(c, 7.9, 4.6, .62, gap=1.3)


@sign("flat-power-none")
def power_none(c):
    bolt(c, .6, 0, 1.0)
    c.line([(-8.6, 8.0), (9.6, -8.4)], 2.3, gap=1.4)


@sign("flat-tool-bridge")
def bridge(c):
    c.line([(-10, 3.2), (10, 3.2)], 2.8)
    c.path("M-11.4 2L-11.4 -9.6L-8.2 -9.6C-7.6 -3 -4.4 -.8 0 -.8C4.4 -.8 7.6 -3 8.2 -9.6L11.4 -9.6L11.4 2Z")
    for x in (-8, -2.7, 2.7, 8):
        c.line([(x, 4), (x, 8.4)], 2.0)


@sign("flat-tool-tunnel")
def tunnel(c):
    c.path("M-11.3 -10.6L-11.3 -.6C-11.3 6.4 -6.4 10.8 0 10.8C6.4 10.8 11.3 6.4 11.3 -.6L11.3 -10.6Z")
    c.path("M-7.4 -11L-7.4 -1C-7.4 3.8 -4.4 7 0 7C4.4 7 7.4 3.8 7.4 -1L7.4 -11Z", cut=True)
    c.poly([(-1.5, 2), (1.5, 2), (4.9, -10.4), (-4.9, -10.4)], .2)
    c.line([(0, -8.8), (0, -6.4)], 1.5, cut=True)


@sign("flat-tool-junction")
def junction(c):
    c.rect(-4, -11.2, 4, 11.2, .8)
    c.rect(-11.2, -4, 11.2, 4, .8)
    for a in (0, 90, 180, 270):
        c.line(turned([(0, 5.6), (0, 9)], a), 1.5, cut=True)


@sign("flat-tool-station")
def station(c):
    c.poly([(-10.9, 4.4), (0, 10.4), (10.9, 4.4)], .6)
    c.rect(-10, -6, -6.8, 3, .3)
    c.rect(6.8, -6, 10, 3, .3)
    c.rect(-4.8, -6.2, 4.8, 2.6, 1.8)
    c.rect(-2.7, -2.6, 2.7, .6, .5, cut=True)
    c.rect(-11.4, -11, 11.4, -7.7, 1)


@sign("flat-tool-platform")
def platform(c):
    """A roof over a platform, and the train beside it."""
    c.rect(-11.3, -11, 1.4, -5.6, .8)
    c.line([(-5, -5), (-5, 7)], 2.5)
    c.poly([(-10.6, 8.6), (.6, 10.6), (.6, 8.6), (-10.6, 6.6)], .8)
    c.rect(3.2, -8.6, 11.3, 8.4, 2.6)
    c.rect(5.4, 1.2, 9.1, 5.4, .8, cut=True)
    c.rect(3.2, -11.6, 11.3, -9.9, .6)


@sign("flat-tool-depot")
def depot(c):
    c.poly([(-10.3, -10.2), (-10.3, 5), (0, 10.4), (10.3, 5), (10.3, -10.2)], .8)
    c.rect(-7.4, -12, 7.4, 2.8, .8, cut=True)
    c.rect(-5.2, -9.2, 5.2, 1.0, 2.2)
    c.rect(-3.1, -4, 3.1, -1.1, .6, cut=True)
    for x in (-2.7, 2.7):
        c.disc(x, -6.5, 1.0, cut=True)


@sign("flat-tool-goods")
def goods(c):
    """A gantry crane with a container."""
    c.line([(-9.6, -9.8), (-9.6, 9.6), (9.6, 9.6), (9.6, -9.8)], 2.9)
    c.line([(0, 9), (0, 3)], 2.0)
    c.rect(-6.2, -3.0, 6.2, 4, .8)
    c.rect(-6.2, -11.2, 6.2, -4.7, .8)
    for x in (-2.1, 2.1):
        c.line([(x, -9.2), (x, -6.7)], 1.4, cut=True)


@sign("flat-tool-yard")
def yard(c):
    """One track fanning out into three."""
    c.line([(-10, 0), (10, 0)], 2.7)
    for s in (-1, 1):
        c.path("M-8.4 0C-3.4 0 -3.6 %f 1 %f L10 %f" % (s * 7.8, s * 7.8, s * 7.8), w=2.7)
