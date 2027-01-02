"""The dock tabs (flat-tab-<id>) and the single services (flat-svc-<id>), and the vehicles, tree and bench
that other batches use too: each helper draws at full size round 0,0, for c.use(helper, x, y, scale)."""
import math

from .canvas import sign, star, turned
from .city import drop, house
from .shapes import broadleaf, flame as tall_flame

# ---------------------------------------------------------------- helpers


def train_front(c):
    """A train seen from ahead: rounded roof, one wide windscreen, two lamps."""
    c.path("M-8.6 -8.4L-8.6 5.4C-8.6 9.6 -5 11.2 0 11.2C5 11.2 8.6 9.6 8.6 5.4L8.6 -8.4Q8.6 -11 6 -11L-6 -11Q-8.6 -11 -8.6 -8.4Z")
    c.rect(-5.6, -.6, 5.6, 6.6, 1.6, cut=True)
    for x in (-4.6, 4.6):
        c.disc(x, -5.8, 1.9, cut=True)


def tram_front(c):
    """A tram from ahead: a narrow tall car under its pantograph and the wire."""
    c.line([(-6.6, 10.4), (6.6, 10.4)], 2.2)
    c.line([(0, 4.6), (-3.4, 7.6), (0, 10.4), (3.4, 7.6), (0, 4.6)], 2.0)
    c.rect(-7.8, -9.2, 7.8, 5.0, 3.4)
    c.rect(-4.8, -3.2, 4.8, 2.4, 1.0, cut=True)
    for x in (-3.8, 3.8):
        c.disc(x, -6.4, 1.4, cut=True)
    for s in (-1, 1):
        c.line([(s * 3.6, -9), (s * 4.8, -10.4)], 2.2)


def bus_front(c):
    """A bus from ahead: a flat wide box with a destination board, mirrors and wheels."""
    c.rect(-8.4, -8.6, 8.4, 11.2, 2.2)
    c.rect(-4.6, 6.8, 4.6, 8.8, .6, cut=True)
    c.rect(-6.2, -2.0, 6.2, 4.8, .8, cut=True)
    for x in (-5.2, 5.2):
        c.disc(x, -5.4, 1.6, cut=True)
    for s in (-1, 1):
        c.rect(s * 5.0, -11.3, s * 8.4, -7, .9)
        c.line([(s * 8, 4.4), (s * 10.6, 4.4), (s * 10.6, 1.2)], 2.0)


def car_front(c):
    """A car from ahead: windscreen, wide body, two lamps, two wheels."""
    c.poly([(-8.0, 0), (-5.6, 7.6), (5.6, 7.6), (8.0, 0)], 1.4)
    c.poly([(-5.4, 1.8), (-3.9, 6.6), (3.9, 6.6), (5.4, 1.8)], .3, cut=True)
    c.rect(-11.2, -6.8, 11.2, 1.6, 3.0)
    for x in (-6.8, 6.8):
        c.disc(x, -2.4, 1.9, cut=True)
    for s in (-1, 1):
        c.rect(s * 5.6, -10.2, s * 9.8, -5, 1.2)


def plane_top(c):
    """An airliner from above, nose up."""
    c.path("M0 11.4C1.3 11.4 2 9.8 2 8L2 3.4L11.2 -2.4L11.2 -5.2L2 -2.4L1.6 -7.2L4.6 -9.4L4.6 -11.4L0 -10.2"
           "L-4.6 -11.4L-4.6 -9.4L-1.6 -7.2L-2 -2.4L-11.2 -5.2L-11.2 -2.4L-2 3.4L-2 8C-2 9.8 -1.3 11.4 0 11.4Z", .15)


def ship_side(c):
    """A ship from the side: hull, bridge house and funnel."""
    c.poly([(-10.8, -1.4), (10.8, -1.4), (7.0, -8.6), (-8.4, -8.6)], .6)
    c.rect(-7.2, -.8, 4.2, 5.2, .8)
    for x in (-4.4, -1.4, 1.6):
        c.rect(x - .8, 1.2, x + .8, 3.2, .2, cut=True)
    c.rect(-4.6, 5.0, -.4, 10.0, .8)


def cabin(c):
    """A cable car's cabin under its hanger."""
    c.line([(0, 11), (0, 3)], 2.4)
    c.disc(0, 9.8, 1.9)
    c.rect(-8.6, -11, 8.6, 4.4, 3.4)
    for x0, x1 in ((-6.2, -1.0), (1.0, 6.2)):
        c.rect(x0, -4.4, x1, 1.6, .9, cut=True)


def bench(c):
    """A park bench from the front."""
    c.rect(-10.4, 3.4, 10.4, 7.0, 1.2)
    c.rect(-11.2, -2.8, 11.2, .6, 1.2)
    for x in (-7.4, 7.4):
        c.line([(x, 5), (x, -1)], 2.4)
        c.line([(x, -2), (x, -7)], 2.6)


# --------------------------------------------------------------- transport


@sign("flat-tab-rail")
def tab_rail(c):
    """A train on its track, seen from ahead."""
    c.use(train_front, 0, 2.0, .83)
    for s in (-1, 1):
        c.line([(s * 4.2, -7.8), (s * 7.4, -10.2)], 2.5)


@sign("flat-tab-metro")
def tab_metro(c):
    """A train inside a tunnel."""
    c.path("M-11.4 -11L-11.4 0C-11.4 6.8 -6.4 11.4 0 11.4C6.4 11.4 11.4 6.8 11.4 0L11.4 -11L8.7 -11L8.7 0C8.7 5.2 5 8.7 0 8.7C-5 8.7 -8.7 5.2 -8.7 0L-8.7 -11Z")
    c.path("M-5.8 -8.8L-5.8 2Q-5.8 6 0 6Q5.8 6 5.8 2L5.8 -8.8Q5.8 -10 4.6 -10L-4.6 -10Q-5.8 -10 -5.8 -8.8Z")
    c.rect(-3.6, -2.4, 3.6, 2.6, .9, cut=True)
    for x in (-2.8, 2.8):
        c.disc(x, -6.4, 1.35, cut=True)


@sign("flat-tab-tram")
def tab_tram(c):
    c.use(tram_front)


@sign("flat-tab-bus")
def tab_bus(c):
    c.use(bus_front)


@sign("flat-tab-taxi")
def tab_taxi(c):
    """A car with a sign on its roof."""
    c.use(car_front, 0, -1.8, .92)
    c.rect(-3.8, 6.6, 3.8, 10.8, 1.0)


@sign("flat-tab-air")
def tab_air(c):
    c.use(plane_top)


@sign("flat-tab-water")
def tab_water(c):
    """A ship on the water."""
    c.use(ship_side, 0, 1.4, .98)
    c.path("M-10 -9.4Q-7.5 -7.6 -5 -9.4Q-2.5 -11.2 0 -9.4Q2.5 -7.6 5 -9.4Q7.5 -11.2 10 -9.4", w=2.2, gap=1.3)


@sign("flat-tab-cable-car")
def tab_cable_car(c):
    """A cabin hanging from a sloping cable."""
    c.use(cabin, 0, -1.4, .88)
    c.line([(-10.4, 4.4), (10.4, 10.2)], 2.3)


@sign("flat-tab-funicular")
def tab_funicular(c):
    """A stepped car climbing a steep slope."""
    c.poly([(-11.0, -10.8), (11.0, -10.8), (11.0, 1.2)], .4)
    c.poly([(-8.6, -6.6), (-8.6, 2.6), (-1.6, 2.6), (-1.6, 6.8), (6.4, 6.8), (6.4, 1.6)], 1.2, gap=1.6)
    c.rect(-6.6, -2.0, -2.8, 1.2, .5, cut=True)
    c.rect(.4, 1.8, 4.4, 5.4, .5, cut=True)


# ------------------------------------------------------------------ roads


@sign("flat-tab-streets")
def tab_streets(c):
    """A winding street from above."""
    bend = "M-4.4 -11C-4.4 -2 4.4 2 4.4 11"
    c.path(bend, w=10.4, butt=True)
    for a, b in (((-4.6, -9.4), (-4.2, -6.4)), ((-1.1, -1.1), (1.1, 1.1)), ((4.2, 6.4), (4.6, 9.4))):
        c.line([a, b], 1.9, cut=True)


@sign("flat-tab-junctions")
def tab_junctions(c):
    """A roundabout with its four arms."""
    for a in (0, 90, 180, 270):
        c.poly(turned([(-2.7, 5), (2.7, 5), (2.7, 11.4), (-2.7, 11.4)], a))
    c.disc(0, 0, 8.2)
    c.disc(0, 0, 3.9, cut=True)


@sign("flat-tab-bridges")
def tab_bridges(c):
    """A cable-stayed bridge."""
    c.line([(0, 10), (0, -10)], 3.0)
    for s in (-1, 1):
        c.line([(0, 9.8), (s * 10.2, -2.6)], 2.3)
        c.line([(0, 3.0), (s * 5.4, -2.6)], 2.3)
    c.rect(-11.4, -5.6, 11.4, -2.4, .8)


@sign("flat-tab-parking")
def tab_parking(c):
    """The same sign as the Parking map mode."""
    c.use("flat-lens-parking")


@sign("flat-tab-markings")
def tab_markings(c):
    """The lane arrow for ahead or right, beside a broken lane line."""
    for y0, y1 in ((-11.2, -5.4), (-2.9, 2.9), (5.4, 11.2)):
        c.rect(-10.8, y0, -8.0, y1, .8)
    c.line([(-.8, -9.8), (-.8, 5)], 3.2)
    c.poly([(-5.0, 5.0), (-.8, 10.8), (3.4, 5.0)], .5)
    c.path("M-.8 -6.4Q-.4 -1.6 5.4 -1.6", w=3.0)
    c.poly([(5.6, 2.8), (10.9, -1.6), (5.6, -6.0)], .5)


@sign("flat-tab-traffic-rules")
def tab_traffic_rules(c):
    """A round road sign on its post, with a turn arrow."""
    c.rect(-1.5, -11.4, 1.5, 0, .6)
    c.disc(0, 3.0, 8.4)
    c.line([(-3.2, -1.6), (-3.2, 3.8), (1.6, 3.8)], 2.4, cut=True)
    c.poly([(.9, 7.5), (5.5, 3.8), (.9, .1)], .2, cut=True)


# ------------------------------------------------------------------ zones


@sign("flat-tab-zones")
def tab_zones(c):
    """Plots of different sizes, one built on."""
    c.rect(-11.2, -3.4, 3.4, 11.2, 1.6)
    c.use(house, -3.9, 3.6, .5, cut=True)
    c.rect(5.4, 2.6, 11.2, 11.2, 1.2)
    c.rect(5.4, -11.2, 11.2, .6, 1.2)
    c.rect(-11.2, -11.2, 3.4, -5.4, 1.2)


@sign("flat-tab-plan")
def tab_plan(c):
    """A folded map."""
    for x, up in ((-11.0, 1), (-3.4, -1), (4.2, 1)):
        lo, hi = (0, 2.6) if up > 0 else (2.6, 0)
        c.poly([(x, -10.6 + lo), (x + 6.8, -10.6 + hi), (x + 6.8, 8.0 + hi), (x, 8.0 + lo)], .5)
    c.disc(0, 1.0, 2.0, cut=True)


def pencil(c):
    """A pencil, point down."""
    c.poly([(-2.9, -4.8), (0, -11.2), (2.9, -4.8)], .3)
    c.rect(-3.2, -4.8, 3.2, 6.4, .3)
    c.rect(-3.2, 8.0, 3.2, 11.4, 1.2)


def shield(c, k=1):
    c.path("M0 %f L%f %f L%f %f C%f %f %f %f 0 %f C%f %f %f %f %f %f L%f %fZ" % tuple(
        k * v for v in (11.2, 9.6, 8.0, 9.6, 1, 9.6, -5, 5.6, -9, -11.2, -5.6, -9, -9.6, -5, -9.6, 1, -9.6, 8.0)), .2)


@sign("flat-tab-protected")
def tab_protected(c):
    """The same sign as the Protected areas map mode."""
    c.use("flat-lens-protected-areas")


@sign("flat-tab-map-tools")
def tab_map_tools(c):
    """A pencil over a ruler."""
    c.rect(-11.4, -11.0, 11.4, -4.2, 1.2)
    for x in (-7.2, -2.4, 2.4, 7.2):
        c.line([(x, -4), (x, -6.8 if x in (-2.4, 7.2) else -7.6)], 1.6, cut=True)
    c.use(pencil, .4, 4.4, .82, -66)


# -------------------------------------------------------------- utilities


def tap(c):
    c.rect(-11.2, -.4, -8.4, 9.0, .8)
    c.path("M-9 4.3L1.6 4.3Q5.8 4.3 5.8 .1L5.8 -1.4", w=4.6, butt=True)
    c.rect(2.4, -3.0, 9.2, -.4, .7)
    c.line([(-3.4, 5), (-3.4, 9.4)], 2.4)
    c.line([(-7.0, 9.8), (.2, 9.8)], 2.6)
    drop(c, 5.8, -8.2, .56)


@sign("flat-tab-electricity")
def tab_electricity(c):
    """The same sign as the Electricity map mode."""
    c.use("flat-lens-electricity")


@sign("flat-tab-sewage")
def tab_sewage(c):
    """The same sign as the Sewage map mode."""
    c.use("flat-lens-sewage")


@sign("flat-tab-storm")
def tab_storm(c):
    """The same sign as the Storm drains map mode."""
    c.use("flat-lens-storm-drains")


def flame(c, x, y, k=1, cut=False):
    """A flame 10 high at k=1, its foot at y."""
    p = lambda a, b: "%f %f" % (x + k * a, y + k * b)
    c.path("M" + p(.6, 10) + "C" + p(1.2, 7) + " " + p(3.8, 6) + " " + p(3.8, 3.2) + "C" + p(3.8, 1.2) + " " + p(2.2, 0) + " " + p(0, 0)
           + "C" + p(-2.2, 0) + " " + p(-3.8, 1.2) + " " + p(-3.8, 3.2) + "C" + p(-3.8, 6.4) + " " + p(-.4, 6.6) + " " + p(.6, 10) + "Z", cut=cut)


@sign("flat-tab-gas")
def tab_gas(c):
    """The same sign as the Gas map mode."""
    c.use("flat-lens-gas")


@sign("flat-tab-telecom")
def tab_telecom(c):
    """A radio mast sending."""
    c.poly([(-5.4, -11), (-1.1, 2.4), (1.1, 2.4), (5.4, -11)], .4)
    c.poly([(-2.2, -11.6), (0, -5.4), (2.2, -11.6)], cut=True)
    c.disc(0, 3.6, 2.5)
    for a in (0, 180):
        c.arc(0, 3.6, 5.6, a - 42, a + 42, 2.2)
        c.arc(0, 3.6, 10.0, a - 42, a + 42, 2.2)


@sign("flat-tab-heat")
def tab_heat(c):
    """The same sign as the District heating map mode."""
    c.use("flat-lens-district-heating")


@sign("flat-tab-parallel")
def tab_parallel(c):
    """Three lines that bend together."""
    for y in (-6.6, 0, 6.6):
        c.line([(-9.8, y - 3), (-3, y - 3), (3, y + 3), (9.8, y + 3)], 2.7)


@sign("flat-tab-water-supply")
def tab_water_supply(c):
    """A tap with a drop under it."""
    c.use(tap, 0, 0, .97)

# --------------------------------------------------------------- services


@sign("flat-tab-schools-care")
def tab_schools_care(c):
    """A school with its flag."""
    c.line([(0, 2), (0, 10.4)], 2.0)
    c.poly([(.4, 11.0), (7.0, 9.0), (.4, 6.8)], .4)
    c.poly([(0, 4.4), (-6.0, -.4), (-6.0, -10.8), (6.0, -10.8), (6.0, -.4)], .6)
    for sx in (-1, 1):
        c.rect(sx * 7.0, -10.8, sx * 11.2, -2.4, .7)
        c.rect(sx * 8.2, -7.2, sx * 9.9, -4.8, .2, cut=True)
    c.disc(0, -2.0, 1.9, cut=True)
    c.rect(-2.0, -11.6, 2.0, -6.0, .6, cut=True)


def heart(c, x=0, y=0, k=1, cut=False, gap=0):
    """A heart 20 high at k=1."""
    p = lambda a, b: "%f %f" % (x + k * a, y + k * b)
    c.path("M" + p(0, -9.6) + "C" + p(-6, -5.4) + " " + p(-11.2, -1.4) + " " + p(-11.2, 3.8) + "C" + p(-11.2, 7.4) + " " + p(-8.6, 10.2) + " " + p(-5.4, 10.2)
           + "C" + p(-3, 10.2) + " " + p(-1, 8.8) + " " + p(0, 6.8) + "C" + p(1, 8.8) + " " + p(3, 10.2) + " " + p(5.4, 10.2)
           + "C" + p(8.6, 10.2) + " " + p(11.2, 7.4) + " " + p(11.2, 3.8) + "C" + p(11.2, -1.4) + " " + p(6, -5.4) + " " + p(0, -9.6) + "Z", 0, 0, cut, gap)


@sign("flat-tab-health")
def tab_health(c):
    heart(c)
    c.rect(-1.7, -3.4, 1.7, 7.0, .3, cut=True)
    c.rect(-5.2, .1, 5.2, 3.5, .3, cut=True)


@sign("flat-tab-safety-justice")
def tab_safety_justice(c):
    """A shield with a star."""
    shield(c)
    c.poly(star(0, .8, 6.8, 2.9, 5), .2, cut=True)


def ball(c):
    """A ball with its seams."""
    c.disc(0, 0, 11.2)
    c.line([(-12, 0), (12, 0)], 1.7, cut=True)
    c.line([(0, -12), (0, 12)], 1.7, cut=True)
    c.arc(11.6, 0, 7.6, 90, 270, 1.7, cut=True)
    c.arc(-11.6, 0, 7.6, -90, 90, 1.7, cut=True)


@sign("flat-tab-parks-sport")
def tab_parks_sport(c):
    """A tree and a ball."""
    c.use(broadleaf, -3.4, 1.4, .82)
    c.disc(5.8, -6.0, 5.2, gap=1.6)
    c.arc(.6, -6.0, 4.6, -55, 55, 1.4, cut=True)
    c.arc(11.0, -6.0, 4.6, 125, 235, 1.4, cut=True)


@sign("flat-tab-civic-worship")
def tab_civic_worship(c):
    """A front of columns under a gable."""
    c.poly([(-10.6, 3.6), (0, 10.6), (10.6, 3.6)], .7)
    for x in (-7.4, 0, 7.4):
        c.rect(x - 1.8, -7.0, x + 1.8, 1.8, .4)
    c.rect(-11.2, -11.2, 11.2, -8.0, .8)


@sign("flat-tab-post")
def tab_post(c):
    """An envelope."""
    c.rect(-11.4, -8.4, 11.4, 8.4, 2.0)
    c.line([(-12, 7.6), (0, -1.4), (12, 7.6)], 2.0, cut=True)


@sign("flat-tab-waste")
def tab_waste(c):
    """A wheeled bin."""
    c.rect(-10.2, 5.4, 10.2, 8.8, 1.2)
    c.rect(-4.2, 8, 4.2, 11.2, 1.0)
    c.poly([(-8.2, 3.6), (8.2, 3.6), (6.8, -7.6), (-6.8, -7.6)], .6)
    for x in (-3.0, 3.0):
        c.line([(x, .8), (x * .92, -4.6)], 2.0, cut=True)
    for x in (-5.4, 5.4):
        c.disc(x, -8.6, 2.7)


# -------------------------------------------------------- single services


@sign("flat-svc-courts")
def svc_courts(c):
    """A pair of scales."""
    c.line([(0, 9), (0, -9)], 2.6)
    c.line([(-7.6, 6.6), (7.6, 6.6)], 2.4)
    c.disc(0, 9.2, 2.1)
    c.rect(-5.4, -11.2, 5.4, -8.4, 1.2)
    for sx in (-1, 1):
        c.line([(sx * 7.6, 6.4), (sx * 10.2, -1.8)], 2.0)
        c.line([(sx * 7.6, 6.4), (sx * 5.0, -1.8)], 2.0)
        c.pie(sx * 7.6, -.8, 3.8, 180, 360)


@sign("flat-svc-prisons")
def svc_prisons(c):
    """A person behind bars."""
    c.disc(0, 3.0, 3.9)
    c.path("M-9 -9L-9 -6.4Q-9 -2.4 -4.6 -2.4L4.6 -2.4Q9 -2.4 9 -6.4L9 -9Z")
    for x in (-9.9, -5.4, 5.4, 9.9):
        c.rect(x - 1.15, -10, x + 1.15, 10, 0, gap=1.2 if abs(x) < 9 else 0)
    c.rect(-11.2, 8.8, 11.2, 11.3, .6)
    c.rect(-11.2, -11.3, 11.2, -8.8, .6)


@sign("flat-svc-police")
def svc_police(c):
    """A peaked cap."""
    c.path("M-7.6 -1L-11.2 5.2Q-11.6 6.6 -10 7.2Q0 12.8 10 7.2Q11.6 6.6 11.2 5.2L7.6 -1Z", .2)
    c.poly([(-2.8, 6.4), (2.8, 6.4), (2.4, 3.0), (0, 1.2), (-2.4, 3.0)], .2, cut=True)
    c.rect(-7.8, -5.2, 7.8, -2.5, .4)
    c.path("M-8.6 -6.6Q0 -4.8 8.6 -6.6Q10.4 -7.2 10 -8.4Q6 -12.4 0 -11.6Q-6 -12.4 -10 -8.4Q-10.4 -7.2 -8.6 -6.6Z", gap=0)


@sign("flat-svc-hospital")
def svc_hospital(c):
    """A bed with a cross over it."""
    c.line([(-9.8, 2.4), (-9.8, -9.8)], 2.8)
    c.line([(-9.8, -5.6), (9.8, -5.6)], 3.0)
    c.line([(9.8, -2.6), (9.8, -9.8)], 2.8)
    c.disc(-5.4, -1.2, 2.4)
    c.path("M-1.6 -3.8L-1.6 1.2L6.4 1.2Q10.6 1.2 10.6 -3.8Z")
    c.rect(1.2, 3.8, 4.6, 11.4, .4)
    c.rect(-1.1, 5.9, 6.9, 9.3, .4)


@sign("flat-svc-fire")
def svc_fire(c):
    """A firefighter's helmet."""
    c.path("M-8.4 -4.2C-8.4 5 -4.8 9.4 0 9.4C4.8 9.4 8.4 5 8.4 -4.2Z", .4)
    c.rect(-1.6, 8.4, 1.6, 11.3, .8)
    flame(c, 0, -2.4, 1.0, cut=True)
    c.path("M-11.1 -8.4Q-6 -4.4 0 -4.4Q6 -4.4 11.1 -8.4L10 -10.4Q6 -7.8 0 -7.8Q-6 -7.8 -10 -10.4Z", .4)


@sign("flat-svc-deathcare")
def svc_deathcare(c):
    """A headstone with a flower."""
    c.path("M-9.8 -8L-9.8 4.4C-9.8 13.2 4.2 13.2 4.2 4.4L4.2 -8Z")
    c.rect(-11.4, -11.2, 11.4, -8.4, .8)
    for y in (3.8, .2):
        c.line([(-5.8, y), (.2, y)], 1.7, cut=True)
    c.line([(7.6, -8), (7.6, -2.6)], 2.0, gap=1.3)
    for a in range(5):
        t = math.radians(90 + 72 * a)
        c.disc(7.6 + 2.2 * math.cos(t), -.4 + 2.2 * math.sin(t), 1.8)
    c.disc(7.6, -.4, 1.0, cut=True)


@sign("flat-svc-worship")
def svc_worship(c):
    """A domed hall with an arched door, of no one faith."""
    c.pie(0, 2.2, 6.8, 0, 180)
    c.line([(0, 8), (0, 10.0)], 2.0)
    c.disc(0, 10.0, 1.4)
    c.rect(-10.8, -11.2, 10.8, 1.2, .8)
    c.path("M-3.2 -12L-3.2 -5.2C-3.2 -1 3.2 -1 3.2 -5.2L3.2 -12Z", cut=True)
    for x in (-7.2, 7.2):
        c.path("M%f -7.6L%f -4Q%f -2.4 %f -4L%f -7.6Z" % (x - 1.3, x - 1.3, x, x + 1.3, x + 1.3), cut=True)


@sign("flat-svc-sports")
def svc_sports(c):
    ball(c)


@sign("flat-svc-parks")
def svc_parks(c):
    """A bench under a tree."""
    c.use(broadleaf, 3.6, 2.2, .74)
    c.use(bench, -3.0, -6.2, .68, gap=1.3)


@sign("flat-svc-civil-protection")
def svc_civil_protection(c):
    """A house on a shield."""
    c.path("M0 11.3L9.6 8.0L9.6 1C9.6 -5 5.6 -9 0 -11.3C-5.6 -9 -9.6 -5 -9.6 1L-9.6 8.0Z", .2)
    c.use(house, 0, .4, .56, cut=True)


@sign("flat-svc-social-care")
def svc_social_care(c):
    """A heart held in an open hand."""
    heart(c, 1.4, 4.6, .62)
    c.rect(-11.4, -11.0, -7.6, -2.6, .7)
    c.path("M-6.2 -3.6C-3 -2.2 -1 -3.2 1.6 -4.4L4.8 -4.4Q6.4 -5.8 4.8 -7L9.2 -4.6Q11.6 -4.6 10.8 -6.8L4 -10.6Q2 -11.4 0 -10.8L-6.2 -9.4Z", .3)


@sign("flat-svc-childcare")
def svc_childcare(c):
    """Three toy blocks."""
    c.rect(-11.2, -11.2, -.9, -.9, 1.4)
    c.rect(.9, -11.2, 11.2, -.9, 1.4)
    c.rect(-5.1, .9, 5.1, 11.2, 1.4)
    c.disc(-6.05, -6.05, 2.5, cut=True)
    c.rect(3.8, -8.4, 8.3, -3.9, .3, cut=True)
    c.poly([(-2.9, 4.0), (2.9, 4.0), (0, 9.0)], .3, cut=True)


@sign("flat-svc-primary")
def svc_primary(c):
    """A school bag."""
    c.arc(0, 6.6, 3.8, 0, 180, 2.3)
    c.rect(-9.4, -11.2, 9.4, 7.2, 4.4)
    c.rect(-6.0, -7.4, 6.0, -.4, 1.2, cut=True)
    c.rect(-3.9, -5.6, 3.9, -2.2, .4)
    c.line([(-6.2, 3.0), (6.2, 3.0)], 1.6, cut=True)


def ruler(c):
    """A ruler lying flat."""
    c.rect(-13.2, -3.6, 13.2, 3.6, .8)
    for x in (-9.0, -4.5, 4.5, 9.0):
        c.line([(x, 4), (x, .2)], 1.8, cut=True)


@sign("flat-svc-secondary")
def svc_secondary(c):
    """A ruler and a pencil, crossed."""
    c.use(ruler, 0, 0, 1.0, 45)
    c.use(pencil, 0, 0, 1.08, 45, gap=1.5)


@sign("flat-svc-higher")
def svc_higher(c):
    """A graduate's square cap with its tassel."""
    c.poly([(0, 9.4), (11.0, 3.8), (0, -1.8), (-11.0, 3.8)], .5)
    c.path("M-6.4 -.6L0 -4L6.4 -.6L6.4 -6.6Q0 -11.6 -6.4 -6.6Z", .3)
    c.line([(9.2, 3.4), (9.2, -5.4)], 2.0)
    c.disc(9.2, -6.8, 2.0)

# -------------------------------------------------------------- landscape


@sign("flat-tab-terrain")
def tab_terrain(c):
    """A hill, raised and lowered: an up arrow and a down arrow."""
    c.path("M-11.4 -11.2L11.4 -11.2L11.4 -8C6 -8 4.4 -1.4 0 -1.4C-4.4 -1.4 -6 -8 -11.4 -8Z", .2)
    c.line([(-6, -1.6), (-6, 5)], 3.0)
    c.poly([(-10.2, 5.4), (-6, 10.8), (-1.8, 5.4)], .4)
    c.line([(6, 10), (6, 3.6)], 3.0)
    c.poly([(1.8, 3.2), (6, -2.2), (10.2, 3.2)], .4)


@sign("flat-tab-walls-canals")
def tab_walls_canals(c):
    """A boat in a canal between its two walls."""
    for s in (-1, 1):
        c.path("M%f 3.4L%f 3.4L%f -11.2L%f -11.2Z" % (s * 11.3, s * 8.5, s * 8.5, s * 11.3), .2)
    c.rect(-11.3, -11.3, 11.3, -8.6, .4)
    c.path("M-6.2 1.6L6.2 1.6L4.2 -2.8L-4.2 -2.8Z", .2)
    c.rect(-3.2, 2.8, 2.4, 6.6, .5)
    c.path("M-6 -5.8Q-4.5 -4.4 -3 -5.8Q-1.5 -7.2 0 -5.8Q1.5 -4.4 3 -5.8Q4.5 -7.2 6 -5.8", w=2.0)


def conifer(c):
    c.poly([(0, 11), (-5.4, 2.4), (-2.8, 2.4), (-7.2, -5.4), (7.2, -5.4), (2.8, 2.4), (5.4, 2.4)], .4)
    c.rect(-1.6, -11.2, 1.6, -4, .6)


@sign("flat-tab-plants")
def tab_plants(c):
    """Two trees, one round and one pointed."""
    c.use(broadleaf, -3.6, -1.8, .74)
    c.use(conifer, 5.1, 0, .86, gap=1.5)


@sign("flat-tab-street-furniture")
def tab_street_furniture(c):
    """A street lamp beside a bench."""
    c.line([(-7.6, -10), (-7.6, 7.4)], 2.6)
    c.poly([(-10.8, 7.2), (-4.4, 7.2), (-5.4, 11.2), (-9.8, 11.2)], .3)
    c.rect(-10.2, -11.4, -5.0, -9.2, .6)
    c.use(bench, 3.8, -5.4, .66)


@sign("flat-tab-landmarks")
def tab_landmarks(c):
    """A monumental arch."""
    c.rect(-11.2, 5.4, 11.2, 8.4, .6)
    c.rect(-7.4, 7, 7.4, 11.2, .8)
    c.rect(-9.4, -11.0, 9.4, 4.2, .4)
    c.path("M-4 -12L-4 -3.6C-4 1.8 4 1.8 4 -3.6L4 -12Z", cut=True)


@sign("flat-tab-geology")
def tab_geology(c):
    """The same sign as the Geology map mode."""
    c.use("flat-lens-geology")


@sign("flat-tab-paving")
def tab_paving(c):
    """Paving stones in a basket-weave bond."""
    for x, y, flat in ((-11.2, .8, True), (.8, .8, False), (-11.2, -11.2, False), (.8, -11.2, True)):
        for i in (0, 5.9):
            if flat:
                c.rect(x, y + i, x + 10.4, y + i + 4.5, .8)
            else:
                c.rect(x + i, y, x + i + 4.5, y + 10.4, .8)


# ------------------------------------------------------- editor and others


@sign("flat-tab-scenario")
def tab_scenario(c):
    """A flag, and a pencil writing."""
    c.line([(-9.4, -10), (-9.4, 10)], 2.6)
    c.path("M-9.4 10.4Q-5.4 12.4 -2 10.2Q.8 8.6 3.4 9.4L3.4 1.2Q.8 .4 -2 2Q-5.4 4.2 -9.4 2.2Z", .3)
    c.use(pencil, 4.4, -4.2, .72, -42, gap=1.4)


@sign("flat-tab-city")
def tab_city(c):
    """Two towers."""
    c.rect(-10.4, -11.2, .2, 8.0, .8)
    c.rect(-6.4, 7, -3.8, 11.4, .5)
    c.rect(2.2, -11.2, 10.6, 2.4, .8)
    for y in (3.6, -1.4, -6.4):
        for x in (-7.6, -2.6):
            c.rect(x - 1.1, y - 1.3, x + 1.1, y + 1.3, .2, cut=True)
    for y in (-2.2, -6.8):
        c.rect(4.6, y - 1.1, 8.2, y + 1.1, .2, cut=True)


@sign("flat-tab-underground")
def tab_underground(c):
    """The same sign as the Underground map mode."""
    c.use("flat-lens-underground")







@sign("flat-tab-disasters")
def tab_disasters(c):
    """A house split by an earthquake, on fire."""
    c.use(house, -1.6, -2.0, .94)
    c.path("M-3.4 8.4L-.6 2.8L-4.0 -.6L-.4 -4.6L-2.6 -12", w=2.0, cut=True)
    tall_flame(c, 6.2, 4.8, .76, gap=1.4)


@sign("flat-tab-plugins")
def tab_plugins(c):
    """A jigsaw piece."""
    c.rect(-10.6, -11.2, 6.2, 5.6, 1.6)
    c.disc(-2.2, 7.2, 3.8)
    c.disc(7.6, -2.8, 3.8)
    c.disc(-10.6, -2.8, 3.2, cut=True)
    c.disc(-2.2, -11.2, 3.2, cut=True)
