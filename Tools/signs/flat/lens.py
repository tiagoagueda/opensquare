"""The map modes of the lens box and the layer switches (docs: icons-lens.md, part 5)."""
import math

from .canvas import sign, star, turned
from .city import house, person, drop, bolt
from .shapes import broadleaf, flame


def within(k):
    """Draws a sign a little smaller about the middle, so it stays inside 11.5."""
    def wrap(fn):
        def smaller(c):
            c.use(fn, 0, 0, k)
        smaller.__doc__ = fn.__doc__
        return smaller
    return wrap


def arrow(c, tail, tip, w=2.6, head=3.8, cut=False, gap=0):
    """A straight arrow with a filled head."""
    dx, dy = tip[0] - tail[0], tip[1] - tail[1]
    n = math.hypot(dx, dy)
    ux, uy = dx / n, dy / n
    bx, by = tip[0] - ux * head, tip[1] - uy * head
    c.line([tail, (bx, by)], w, cut=cut, gap=gap)
    h = head * .85
    c.poly([tip, (bx - uy * h, by + ux * h), (bx + uy * h, by - ux * h)], .5, cut, gap)


def tree(c, x, y, k=1, gap=0):
    """A conifer 20 high at k=1, its foot at y."""
    p = [(0, 20), (-5, 12.5), (-2.8, 12.5), (-6.6, 5), (-1.5, 5), (-1.5, 0), (1.5, 0), (1.5, 5), (6.6, 5), (2.8, 12.5), (5, 12.5)]
    c.poly([(x + k * a, y + k * b) for a, b in p], .6, False, gap)


def plane(c, x, y, k=1, turn=0, cut=False, gap=0):
    """An airliner seen from above, nose up, 20 high at k=1."""
    half = [(0, 10), (1.6, 8.4), (1.7, 3.2), (10, -1.6), (10, -4), (1.7, -1.6), (1.5, -6), (4.4, -8.4), (4.4, -10)]
    pts = half + [(0, -8.9)] + [(-a, b) for a, b in reversed(half[1:])]
    c.poly([(x + a, y + b) for a, b in turned([(k * a, k * b) for a, b in pts], turn)], .6 * k, cut, gap)


def wave(c, y, w=2.6, x0=-9.8, x1=9.8, a=1.8, cut=False, gap=0):
    q = (x1 - x0) / 4.0
    d = "M%f %f Q%f %f %f %f Q%f %f %f %f Q%f %f %f %f Q%f %f %f %f" % (
        x0, y, x0 + q / 2, y + a, x0 + q, y, x0 + 1.5 * q, y - a, x0 + 2 * q, y,
        x0 + 2.5 * q, y + a, x0 + 3 * q, y, x0 + 3.5 * q, y - a, x1, y)
    c.path(d, w=w, cut=cut, gap=gap)


def car_front(c, x, y, k=1, gap=0):
    """A car from the front, 14 wide and 11 high at k=1, its foot at y."""
    P = lambda pts: [(x + k * a, y + k * b) for a, b in pts]
    c.poly(P([(-6.4, 2), (-6.4, 6), (-4.6, 10.4), (4.6, 10.4), (6.4, 6), (6.4, 2)]), .8 * k, False, gap)
    for s in (-1, 1):
        c.rect(x + s * 6 * k, y, x + s * 3 * k, y + 3 * k, .6 * k)
    c.poly(P([(-4.2, 6.6), (-3.2, 9.2), (3.2, 9.2), (4.2, 6.6)]), 0, True)
    for s in (-1, 1):
        c.disc(x + s * 3.8 * k, y + 3.8 * k, 1.25 * k, cut=True)


def car_side(c, x, y, k=1, turn=0, gap=0):
    """A car from the side, 11 long at k=1, nose to the right."""
    def P(pts):
        return [(x + a, y + b) for a, b in turned([(k * a, k * b) for a, b in pts], turn)]
    c.poly(P([(-5.4, -1.6), (-5.4, 1), (-3.6, 1.4), (-2.2, 4), (2, 4), (3.4, 1.4), (5.4, .8), (5.4, -1.6)]), .7 * k, False, gap)
    for s in (-3, 3):
        (a, b), = P([(s, -2)])
        c.disc(a, b, 2.5 * k, cut=True)
        c.disc(a, b, 1.75 * k)


# ------------------------------------------------------ land and planning


@sign("flat-lens-land-use-plan")
def land_use_plan(c):
    """A folded map."""
    c.poly([(-10.6, 7.8), (-5, 10.2), (-5, -7.8), (-10.6, -10.2)], .6)
    c.poly([(-2.2, 10.2), (2.2, 7.8), (2.2, -10.2), (-2.2, -7.8)], .6)
    c.poly([(5, 7.8), (10.6, 10.2), (10.6, -7.8), (5, -10.2)], .6)


@sign("flat-lens-municipality")
def municipality(c):
    """A town's boundary with its flag inside."""
    c.line([(-9.8, 5.6), (-3, 10), (7.6, 8.4), (10, -1), (5.6, -9.8), (-6.2, -8.8), (-10, -2)], 2.4, closed=True)
    c.line([(-3.4, -4.8), (-3.4, 4.8)], 2.2)
    c.poly([(-3.2, 5), (5, 3.4), (-3.2, .2)], .6)


@sign("flat-lens-protected-areas")
def protected_areas(c):
    """A shield with a leaf."""
    c.path("M0 11.3Q4.6 8.6 9.8 8.2L9.8 1C9.8 -5.4 5.6 -9 0 -11.4C-5.6 -9 -9.8 -5.4 -9.8 1L-9.8 8.2Q-4.6 8.6 0 11.3Z")
    c.path("M-4.6 -4C-6.4 2.6 -1.8 6.4 5.6 6C6.4 -1.4 2 -5.8 -4.6 -4Z", cut=True)
    c.line([(-4.8, -5.4), (1.4, 1.4)], 2.0)


@sign("flat-lens-districts")
def districts(c):
    """The same sign as the Districts panel."""
    c.use("flat-mgr-districts")


@sign("flat-lens-zoning")
def zoning(c):
    """Plots of unequal size, each marked its own way."""
    c.rect(-11.2, -11.2, -1, 11.2, 1.6)
    for y in (-5.6, 0, 5.6):
        c.line([(-9, y - 2), (-3.2, y + 2)], 1.9, cut=True)
    c.rect(.9, 1.4, 11.2, 11.2, 1.6)
    c.disc(6.05, 6.3, 2.6, cut=True)
    c.rect(.9, -11.2, 11.2, -.5, 1.6)
    c.rect(3.5, -8.6, 8.6, -3.1, .4, cut=True)
    c.rect(5, -7.1, 7.1, -4.6, .2)


@sign("flat-lens-land-value")
@within(0.973)
def land_value(c):
    """A price tag over a plot of ground."""
    c.poly([(-6.4, -3.6), (6.4, -3.6), (10.4, -10.2), (-10.4, -10.2)], .8)
    c.poly([(-7.6, 2.8), (.2, 10.8), (7.4, 10.2), (7.2, 3), (-.2, -5)], 1.0, gap=1.6)
    c.disc(4.2, 7.2, 1.9, cut=True)


@sign("flat-lens-height-limits")
def height_limits(c):
    """A tower under a limit line."""
    for x0 in (-11.2, -3.2, 4.8):
        c.rect(x0, 8.4, x0 + 6.4, 11.2, 1)
    c.rect(-5.6, -11.2, 5.6, 4.8, 1)
    for y in (-7.4, -3, 1.4):
        for x in (-2.4, 2.4):
            c.rect(x - 1.2, y - .9, x + 1.2, y + 1.1, .2, cut=True)


@sign("flat-lens-rent")
@within(0.985)
def rent(c):
    """A house and a coin."""
    house(c, -2.4, 1.4, .9)
    c.rect(-5.6, -7.4, -1.6, -1.4, .5, cut=True)
    c.disc(4.9, -4.8, 6.2, gap=1.6)
    c.rect(3.9, -8, 6.1, -1.6, 1.1, cut=True)


@sign("flat-lens-displacement")
@within(0.964)
def displacement(c):
    """A house, and an arrow leading out of its door."""
    house(c, -3.4, 2.8, .82)
    c.rect(-6.2, -7, -.6, 2, 1.2, cut=True)
    c.path("M-3.4 -.4L-3.4 -3Q-3.4 -7.6 1.2 -7.6L6 -7.6", w=5.8, cut=True)
    c.path("M-3.4 -.4L-3.4 -3Q-3.4 -7.6 1.2 -7.6L6 -7.6", w=2.8)
    c.poly([(10.9, -7.6), (4.8, -3.8), (4.8, -10.9)], .4)


@sign("flat-lens-homes-to-a-standard")
def homes_standard(c):
    """A house with a tick."""
    house(c, 0, 0, 1.11)
    c.line([(-5.4, -2.6), (-1.6, -6.4), (5.8, 1.6)], 3.0, cut=True)


@sign("flat-lens-harvest")
@within(0.994)
def harvest(c):
    """An ear of wheat."""
    c.line([(0, -10.4), (0, 5)], 2.3)
    c.ellipse(0, 7.6, 2.2, 3.4)
    for y in (3.4, -1.4, -6.2):
        for s in (-1, 1):
            c.path("M%f %f C%f %f %f %f %f %f C%f %f %f %f %f %fZ" % (
                s * .6, y - 2.4, s * 6.4, y - 2.8, s * 7.8, y + .6, s * 7, y + 3.8,
                s * 2.6, y + 3.4, s * .2, y + 1.4, s * .6, y - 2.4), gap=1.3)


# -------------------------------------------------------------- transport


@sign("flat-lens-lorry-routes")
def lorry_routes(c):
    """A lorry on a dashed line."""
    c.rect(-11.2, -3.6, 2.6, 9.6, 1.2)
    c.path("M4.2 -3.6L4.2 5.6L7.6 5.6Q8.6 5.6 9.2 4.6L11.2 1L11.2 -3.6Z", .3)
    for x in (-6.6, 6.6):
        c.disc(x, -3.8, 3.2, gap=1.4)
        c.disc(x, -3.8, 1.1, cut=True)
    for x in (-9.8, -2.2, 5.4):
        c.line([(x, -10.2), (x + 4.4, -10.2)], 2.4)


@sign("flat-lens-low-traffic-neighbourhoods")
def ltn(c):
    """Two bollards closing a street."""
    for x in (-5.6, 5.6):
        c.rect(x - 3.2, -9, x + 3.2, 11.2, 3.2)
        for y in (5.6, 2.2):
            c.rect(x - 4, y - .75, x + 4, y + .75, 0, cut=True)
    c.rect(-11.3, -11.2, 11.3, -8.2, 1.2)


@sign("flat-lens-traffic")
def traffic(c):
    """Cars queueing, one behind the other."""
    car_front(c, 5.2, 2.6, .76)
    car_front(c, .4, -3.9, .92, gap=1.5)
    car_front(c, -3.8, -10.9, 1.06, gap=1.5)


@sign("flat-lens-accidents")
def accidents(c):
    """A car with a burst at its front corner."""
    car_front(c, -2.2, -11.0, 1.24)
    c.poly(star(5.2, 5.2, 6.0, 2.9, 8), .3, gap=1.5)


@sign("flat-lens-jobs-within-reach")
@within(0.990)
def jobs_reach(c):
    """A briefcase inside a clock's turn."""
    c.arc(0, 0, 9.8, 128, 422, 2.4)
    c.poly([(-2.2, 10.6), (-7.2, 11.2), (-5.4, 5.8)], .4)
    c.rect(-6, -4.8, 6, 2.8, 1.2)
    c.line([(-2.4, 2.6), (-2.4, 5.2), (2.4, 5.2), (2.4, 2.6)], 2.0)
    c.line([(-7, -.2), (7, -.2)], 1.4, cut=True)


@sign("flat-lens-walkability")
def walkability(c):
    """A figure walking."""
    c.disc(1.6, 8.6, 2.8)
    c.line([(.6, 3.4), (-1.2, -2.4)], 4.2)
    c.line([(-1.2, -2.6), (2.8, -5.8), (3.6, -10)], 2.9)
    c.line([(-1.6, -2.6), (-3.4, -6.6), (-6.6, -10)], 2.9)
    c.line([(.4, 3.8), (-3.8, 2), (-5, -1.6)], 2.4)
    c.line([(1, 3.2), (3.4, .4), (6.8, -.4)], 2.4)


@sign("flat-lens-airspace")
def airspace(c):
    """A plane inside a dashed boundary."""
    for a in range(0, 360, 45):
        c.arc(0, 0, 10.3, a + 9, a + 36, 2.2)
    plane(c, 0, 0, .7)


@sign("flat-lens-parking")
def parking(c):
    """P in a square."""
    c.rect(-10.8, -10.8, 10.8, 10.8, 3.4)
    c.path("M-5 -7L-5 7L1 7C7.6 7 7.6 -2 1 -2L-1.6 -2L-1.6 -7Z", cut=True)
    c.path("M-1.6 1L-1.6 4L.8 4C3 4 3 1 .8 1Z")


def footprint(c, x, y, turn, side):
    def P(a, b):
        return turned([(x + a * side, y + b)], turn, (x, y))[0]
    c.line([P(0, .6), P(.3, 2.2)], 3.8)
    c.disc(*P(-.1, -3), 1.6)


@sign("flat-lens-walk-from-parking")
def walk_from_parking(c):
    """P, and footprints leading away from it."""
    c.rect(-11.3, -1.4, 1.2, 11.2, 2.2)
    c.path("M-8.3 1L-8.3 8.8L-4.6 8.8C.2 8.8 .2 3.2 -4.6 3.2L-5.8 3.2L-5.8 1Z", cut=True)
    c.path("M-5.8 5L-5.8 7L-4.6 7C-3 7 -3 5 -4.6 5Z")
    footprint(c, 2.0, -6.4, -50, 1)
    footprint(c, 8.4, .6, -30, -1)


@sign("flat-lens-freight-flows")
@within(0.973)
def freight_flows(c):
    """A box between an arrow going and an arrow coming."""
    arrow(c, (-9.6, 7.9), (10.4, 7.9), 2.6, 4.0)
    arrow(c, (9.6, -7.9), (-10.4, -7.9), 2.6, 4.0)
    c.rect(-7.4, -3.2, 7.4, 3.2, 1)
    c.rect(-1.4, 0, 1.4, 4, 0, cut=True)


@sign("flat-lens-transit-lines")
def transit_lines(c):
    """Three lines meeting at an interchange."""
    c.line([(-9.6, 8.4), (-6, 8.4), (2.4, 0), (5, 0)], 2.6)
    c.line([(-9.6, 0), (5, 0)], 2.6)
    c.line([(-9.6, -8.4), (-6, -8.4), (2.4, 0), (5, 0)], 2.6)
    for y in (-8.4, 0, 8.4):
        c.disc(-8.6, y, 2.7)
    c.disc(6, 0, 5.4, gap=1.3)
    c.disc(6, 0, 2.4, cut=True)


# ------------------------------------------------------------ environment


@sign("flat-lens-air-pollution")
def air_pollution(c):
    """A chimney and its smoke."""
    c.poly([(-10.2, -10.6), (-9, 1.4), (-3.6, 1.4), (-2.4, -10.6)], .6)
    c.line([(-10, -2), (-2, -2)], 1.6, cut=True)
    for x, y, r in ((-5.6, 5.4, 2.7), (-.6, 7.4, 3.6), (5.6, 6.4, 4.6), (7.4, 1.6, 3.4)):
        c.disc(x, y, r)


@sign("flat-lens-noise")
@within(0.965)
def noise(c):
    """An ear, and sound coming at it."""
    c.path("M-3.4 10C-8.2 10 -10.8 6.4 -10.8 2.2C-10.8 -2 -8 -3 -7.8 -5.6C-7.6 -9 -6 -10.8 -3.2 -10.8C-.2 -10.8 1.2 -8.6 1.4 -6.4C1.6 -3.6 4.2 -2.4 4.2 2.6C4.2 6.8 1.2 10 -3.4 10Z")
    c.path("M-6.8 2C-6.8 7.4 .6 7.4 .4 2.2C.2 -.8 -3 -.4 -3 -3.4C-3 -5.4 -4 -6 -5 -5.6", w=1.9, cut=True)
    c.arc(2.4, 0, 5.2, -36, 36, 2.2, gap=1.3)
    c.arc(2.4, 0, 8.4, -42, 42, 2.2)


@sign("flat-lens-aircraft-noise")
@within(0.990)
def aircraft_noise(c):
    """A plane overhead, its sound coming down."""
    plane(c, 0, 4.6, .66, -90)
    for r in (6.4, 11.0):
        c.arc(0, 1.2, r, 238, 302, 2.4)


@sign("flat-lens-ground-contamination")
@within(0.991)
def ground_contamination(c):
    """A barrel half sunk in the ground, leaking into it."""
    def P(pts):
        return [(a - 3.2, b + 3.4) for a, b in turned(pts, 28)]
    c.poly(P([(-4, -6), (4, -6), (4, 6), (-4, 6)]), 1.0)
    for y in (-1, 3):
        c.line(P([(-6, y), (6, y)]), 1.5, cut=True)
    c.path("M-11.3 -11.2L-11.3 -1.6Q-6 .2 0 -1.6Q6 -3.4 11.3 -1.6L11.3 -11.2Z", gap=1.5)
    drop(c, -4.4, -6.4, .6, cut=True)
    drop(c, 4.4, -6.8, .6, cut=True)


@sign("flat-lens-water-pollution")
def water_pollution(c):
    """A dead fish, belly up, on the water."""
    c.path("M-10.8 3.4C-6.6 10.8 1.6 10.8 5.4 5L10.8 9.8L10.8 -2.2L5.4 2C1.6 -3.8 -6.6 -3.8 -10.8 3.4Z")
    for s in (-1, 1):
        c.line([(-7.4, 3.4 - s * 1.7), (-4, 3.4 + s * 1.7)], 1.4, cut=True)
    wave(c, -7.8, 2.9)


@sign("flat-lens-river-flow")
def river_flow(c):
    """A river bending between its banks, and the way it runs."""
    c.rect(-11.2, -11.2, 11.2, 11.2, 2.4)
    c.path("M-1 12C-1 4 2.6 3.4 2.6 0C2.6 -3.4 -1 -4 -1 -12", w=11, cut=True, butt=True)
    c.path("M-1 10C-1 5 2.4 3.4 2.4 0L2.2 -3", w=2.8)
    c.poly([(.6, -10), (-2.6, -3.4), (5, -3.8)], .6)


@sign("flat-lens-tree-cover")
def tree_cover(c):
    """A tree inside a measured square."""
    c.use(broadleaf, 0, 0, .68)
    for t in (0, 90, 180, 270):
        c.line(turned([(-10.1, 5.6), (-10.1, 10.1), (-5.6, 10.1)], t), 2.4)


@sign("flat-lens-heat-island")
@within(0.993)
def heat_island(c):
    """A thermometer and the sun."""
    c.rect(-8.4, -6, -2.6, 11, 2.9)
    c.disc(-5.5, -6.2, 5.0)
    c.disc(-5.5, -6.2, 2.2, cut=True)
    c.line([(-5.5, -6), (-5.5, 4)], 1.5, cut=True)
    c.disc(6, 4, 2.9)
    for a in range(0, 360, 60):
        t = math.radians(a + 30)
        c.line([(6 + 4.9 * math.cos(t), 4 + 4.9 * math.sin(t)), (6 + 5.2 * math.cos(t), 4 + 5.2 * math.sin(t))], 2.1)


# ----------------------------------------------------- people and services


@sign("flat-lens-service-coverage")
def service_coverage(c):
    """A cross in a ring: what the services reach."""
    c.ring(0, 0, 9.9, 2.6)
    c.rect(-1.9, -5.8, 1.9, 5.8, .6)
    c.rect(-5.8, -1.9, 5.8, 1.9, .6)


@sign("flat-lens-wellbeing")
def wellbeing(c):
    """A smiling face."""
    c.disc(0, 0, 11.1)
    for x in (-3.9, 3.9):
        c.ellipse(x, 3.4, 1.7, 2.2, cut=True)
    c.path("M-6.8 -1.6L6.8 -1.6C6 -6 3.4 -8 0 -8C-3.4 -8 -6 -6 -6.8 -1.6Z", cut=True)


@sign("flat-lens-mobile-coverage")
@within(0.990)
def mobile_coverage(c):
    """A phone and its signal bars."""
    c.rect(-10.8, -11, .6, 11, 2.4)
    c.rect(-8.4, -6.6, -1.8, 7.6, .4, cut=True)
    for i, h in enumerate((5, 11, 17)):
        x = 2.6 + i * 3.4
        c.rect(x, -11.2, x + 2.2, -11.2 + h + 1, .8)


@sign("flat-lens-emergency-response")
def emergency_response(c):
    """A clock with a warning lamp on top."""
    c.pie(0, 5.6, 4.4, 0, 180)
    c.rect(-4.4, 3.6, 4.4, 5.8, 0)
    for s in (-1, 1):
        c.line([(s * 6.8, 7.4), (s * 9.8, 8.8)], 2.2)
    c.disc(0, -3.4, 8.0, gap=1.4)
    c.line([(0, 1.4), (0, -3.4), (3.8, -3.4)], 2.0, cut=True)


@sign("flat-lens-opinion")
@within(0.990)
def opinion(c):
    """A speech bubble."""
    c.rect(-11, -5.8, 11, 10.4, 4.2)
    c.poly([(-7, -4), (-7.6, -11), (0, -4.6)], .6)
    for x in (-5.4, 0, 5.4):
        c.disc(x, 2.3, 1.8, cut=True)


@sign("flat-lens-crime")
def crime(c):
    """A robber's mask."""
    c.path("M-11.2 5C-6 8.4 -2.6 6.4 0 6C2.6 6.4 6 8.4 11.2 5C11.4 -1.6 8.6 -7 5 -7C2.2 -7 1.8 -3 0 -3C-1.8 -3 -2.2 -7 -5 -7C-8.6 -7 -11.4 -1.6 -11.2 5Z")
    for s in (-1, 1):
        c.path("M%f 2C%f 4 %f 3.4 %f 1.2C%f -2 %f -2 %f 2Z" % (s * 8, s * 6, s * 3.4, s * 2.6, s * 3.6, s * 7, s * 8), cut=True)


@sign("flat-lens-out-commuters")
@within(0.990)
def out_commuters(c):
    """A person, and an arrow crossing the border."""
    person(c, -5.6, -10.6, .84)
    for y in (-9.4, -3.4, 2.6, 8.6):
        c.line([(2.6, y - 1), (2.6, y + 1)], 2.4)
    arrow(c, (-4, 6.6), (10.9, 6.6), 2.8, 5.2, gap=1.4)


@sign("flat-lens-firms-in-need")
def firms_in_need(c):
    """A shop, and its trade going down."""
    c.path("M-8.8 11.2L8.8 11.2L11.4 5.4Q11.4 2.4 8.5 2.4Q5.7 2.4 5.7 4.6Q5.7 2.4 2.85 2.4Q0 2.4 0 4.6Q0 2.4 -2.85 2.4Q-5.7 2.4 -5.7 4.6Q-5.7 2.4 -8.5 2.4Q-11.4 2.4 -11.4 5.4Z")
    for s in (-1, 1):
        c.rect(s * 7.0, -11.2, s * 9.8, 3, .6)
    c.line([(0, -.4), (0, -6)], 3.0)
    c.poly([(-4.0, -5.6), (4.0, -5.6), (0, -10.6)], .5)


# -------------------------------------------------------------- utilities


@sign("flat-lens-electricity")
@within(0.996)
def electricity(c):
    bolt(c, .4, 0, 1.02)


@sign("flat-lens-water")
def water(c):
    """A drop."""
    drop(c, 0, 0, 1.65)
    c.path("M-4.8 -2.6C-4.8 -5.4 -3 -7.2 -.8 -7.6", w=1.9, cut=True)


@sign("flat-lens-sewage")
def sewage(c):
    """A drain pipe, and a drop from its end."""
    c.rect(-10.4, 2.2, 8, 9, 0)
    for x in (-11.4, 2.6):
        c.rect(x, .8, x + 3.4, 10.4, .9, gap=0)
    c.rect(6, .8, 10.4, 10.4, .9)
    drop(c, 5.4, -5.6, .84)


@sign("flat-lens-storm-drains")
def storm_drains(c):
    """A drop falling to a street grate."""
    drop(c, 0, 6.2, .77)
    c.rect(-10.8, -11, 10.8, -.4, 2)
    for x in (-6.3, -2.1, 2.1, 6.3):
        c.line([(x, -3), (x, -8.4)], 2.0, cut=True)


@sign("flat-lens-gas")
def gas(c):
    """A flame over a burner ring."""
    c.ellipse(0, -6.6, 11.2, 4.6)
    c.ellipse(0, -6.4, 6.6, 1.9, cut=True)
    flame(c, 0, 2.4, 1.08, gap=1.6)


@sign("flat-lens-fibre")
def fibre(c):
    """A cable cut through: a bundle of round fibres in its sheath."""
    c.ring(0, 0, 9.9, 2.6)
    c.disc(0, 0, 2.2)
    for a in range(30, 390, 60):
        c.disc(5.2 * math.cos(math.radians(a)), 5.2 * math.sin(math.radians(a)), 1.9)


@sign("flat-lens-internet-and-tv")
def internet_tv(c):
    """A screen with a signal on it."""
    c.rect(-11.3, -6.4, 11.3, 10.8, 2.2)
    c.disc(0, -3, 1.7, cut=True)
    for r in (4.6, 8.4):
        c.arc(0, -3, r, 45, 135, 1.9, cut=True)
    c.rect(-2, -9.4, 2, -6, 0)
    c.rect(-6.4, -11.3, 6.4, -8.6, 1)


@sign("flat-lens-district-heating")
def district_heating(c):
    """A radiator on its pipe."""
    for x in (-8.4, -2.8, 2.8, 8.4):
        c.rect(x - 2.1, -6.6, x + 2.1, 10.8, 2.1)
    for y in (6.4, -2.4):
        c.rect(-8.4, y - 1.3, 8.4, y + 1.3, 0)
    c.line([(-8.4, -5), (-8.4, -10), (-10.2, -10)], 2.4)
    c.line([(8.4, -5), (8.4, -10), (10.2, -10)], 2.4)


@sign("flat-lens-groundwater")
def groundwater(c):
    """Drops sinking from the ground to the water under it."""
    c.rect(-11.3, 7.6, 11.3, 11, 1)
    for x, y in ((-6, 2.6), (0, .8), (6, 2.6)):
        drop(c, x, y, .5)
    c.path("M-11.3 -4Q-8.4 -1 -5.6 -4Q-2.8 -7 0 -4Q2.8 -1 5.6 -4Q8.4 -7 11.3 -4L11.3 -11.2L-11.3 -11.2Z")


@sign("flat-lens-wind")
@within(0.975)
def wind(c):
    c.path("M-9.6 2.4L2 2.4C7.4 2.4 7.4 10 2.6 10C.4 10 -.8 8.8 -1 7.4", w=2.8)
    c.path("M-9.6 -2.4L5.4 -2.4C11.4 -2.4 11 5 7 3.6", w=2.8)
    c.path("M-9.6 -7.2L.6 -7.2C5.6 -7.2 5 -12 1.6 -9.8", w=2.8)


@sign("flat-lens-never-connected")
def never_connected(c):
    """A plug pulled out of its socket."""
    def P(x, y):
        return turned([(x, y)], 45)[0]
    def box(x0, y0, x1, y1, r=1.0):
        c.poly([P(x0 + r, y0 + r), P(x1 - r, y0 + r), P(x1 - r, y1 - r), P(x0 + r, y1 - r)], r)
    box(-10, -5, -3.6, 5, 2.2)
    for y in (-2.4, 2.4):
        c.line([P(-3.6, y), P(-1, y)], 2.2)
    c.line([P(-9, 0), P(-14, 0)], 2.6)
    box(3, -5.4, 9.4, 5.4, 2.0)
    for y in (-2.4, 2.4):
        c.line([P(2.4, y), P(5.2, y)], 2.2, cut=True)
    c.line([P(9, 0), P(14, 0)], 2.6)


# -------------------------------------------------------- risk and ground


@sign("flat-lens-fire-risk")
def fire_risk(c):
    """A tree, and a flame beside it."""
    tree(c, -4, -10.8, 1.04)
    flame(c, 5.4, -4.6, .86, gap=1.5)


@sign("flat-lens-flood-depth")
@within(0.989)
def flood_depth(c):
    """A house standing in water."""
    house(c, 0, 1.4, .98)
    c.rect(-2.6, 1.4, 2.6, 5.6, .6, cut=True)
    c.rect(-12, -12, 12, -2.2, 0, cut=True)
    wave(c, -3.4, 2.6, -9.8, 9.8, 2.2, gap=1.4)
    wave(c, -9.2, 2.6, -9.8, 9.8, 2.2)


@sign("flat-lens-landslide-risk")
def landslide(c):
    """Stones breaking off a slope."""
    c.poly([(-10.6, 10.2), (-6.6, 9.4), (-3.4, 2), (1.4, -2), (3.4, -10.2), (-10.6, -10.2)], .8)
    c.poly([(1.4, 8.8), (5, 10), (6.4, 6.8), (4, 4.6), (1.2, 5.8)], .8)
    c.poly([(6, 1.4), (9.2, 2), (10.4, -1.2), (8, -3), (5.4, -1.4)], .8)
    c.poly([(6.4, -6.6), (9.4, -6), (10.2, -10.2), (6.4, -10.2)], .8)


@sign("flat-lens-geology")
def geology(c):
    """A block cut through its rock layers."""
    c.rect(-10.8, -11, 10.8, 11, 1.8)
    c.line([(-12, 2), (-4, 6), (4, 2.4), (12, 6.4)], 2.2, cut=True)
    c.line([(-12, -4.6), (-4, -.6), (4, -4.2), (12, -.2)], 2.2, cut=True)
    for x in (-6, 0, 6):
        c.disc(x, -7.6, 1.2, cut=True)


@sign("flat-lens-natural-resources")
@within(0.991)
def natural_resources(c):
    """A pickaxe."""
    c.line([(-8.6, -8.6), (3.6, 3.6)], 3.4)
    c.path("M-6.8 9.4C.4 12.4 8.6 8 10.6 1.4C11.4 -1.4 11.2 -4.4 10 -7.4C8.8 -.6 6.6 2.4 4.6 3.4L3.4 4.6C2.4 6.6 -.6 8.6 -6.8 9.4Z", .5)


@sign("flat-lens-resource-amounts")
def resource_amounts(c):
    """A heap, and a gauge of how much."""
    c.path("M-11 -10.6L-4 -2.4Q-2.6 -1 -1.2 -2.4L1.6 -5Q3 -6.2 4.4 -5L11 -10.6Z", .4)
    c.pie(0, 2.4, 8.7, 0, 180)
    c.line([(0, 2.6), (3.8, 7.4)], 2.0, cut=True)
    c.disc(0, 3.6, 2.0, cut=True)


@sign("flat-lens-soil-fertility")
@within(0.991)
def soil_fertility(c):
    """A sprout in the soil."""
    c.line([(0, -6), (0, 2)], 2.6)
    c.path("M0 .6C-1 7 -5.4 9.4 -11 8.6C-10.4 2.8 -6 -.2 0 .6Z")
    c.path("M0 2.6C.4 8.6 4.6 11.6 10.6 11C10.4 5 6.2 1.8 0 2.6Z")
    c.path("M-11.2 -11.2C-8 -6 -4 -4.6 0 -4.6C4 -4.6 8 -6 11.2 -11.2Z", .3)


@sign("flat-lens-underground")
def underground(c):
    """A train in a round tunnel under the ground."""
    c.path("M-11.3 7.4Q-5.6 12.4 0 9.4Q5.6 6.4 11.3 9.8L11.3 -11.2L-11.3 -11.2Z", .2)
    c.disc(0, -2, 8.0, cut=True)
    c.rect(-4.4, -7, 4.4, 2.6, 2.6)
    c.rect(-2.7, -2, 2.7, .8, .6, cut=True)
    for x in (-2.2, 2.2):
        c.disc(x, -4.6, 1.0, cut=True)


# ----------------------------------------------------------- layer switches


@sign("flat-layer-contours")
def contours(c):
    """Height lines of a mountain from above, steep on one side."""
    c.path("M-10.2 -1C-10.6 5 -6.6 9.8 -.6 9.4C4 9 6.2 6.6 8.8 3.4C11.4 0 10.2 -6.2 5.6 -8.4C2 -10.2 -1.6 -7.4 -4.6 -7.8C-8 -8.2 -10 -5 -10.2 -1Z", w=2.1)
    c.path("M-6.2 .6C-6.2 4 -3.4 6 .2 5.4C3.6 4.8 6.6 1.4 6.4 -1.8C6.2 -4.6 3 -5.4 .4 -4C-2 -2.8 -6.2 -3.6 -6.2 .6Z", w=2.1)
    c.poly([(-1.8, -.4), (1.2, 2.6), (3.2, -1.2)], .6)


@sign("flat-layer-see-through-ground")
def see_through(c):
    """The ground only dashed, and the tube under it showing."""
    for x in (-8.1, 0, 8.1):
        c.line([(x - 1.8, 8.8), (x + 1.8, 8.8)], 3.0)
    c.ring(0, -3.4, 6.4, 3.2)
    c.disc(0, -3.4, 2.0)


@sign("flat-layer-hide-water")
def hide_water(c):
    """A drop struck out."""
    drop(c, 0, 0, 1.65)
    c.line([(-9.4, 9.4), (9.4, -9.4)], 5.6, cut=True)
    c.line([(-9.4, 9.4), (9.4, -9.4)], 2.6)


@sign("flat-layer-district-names")
def district_names(c):
    """A name plate pointing at its place on the map."""
    c.rect(-11.3, -1.4, 11.3, 10.6, 1.8)
    c.poly([(-3.4, -1), (3.4, -1), (0, -5.6)], .5)
    c.line([(-7.2, 7.0), (7.2, 7.0)], 1.9, cut=True)
    c.line([(-7.2, 2.6), (2.0, 2.6)], 1.9, cut=True)
    c.ellipse(0, -9.4, 5.0, 1.9)