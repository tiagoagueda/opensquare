"""Section heads inside a dock tab (flat-sec-) and the tools and figures shared by several places (flat-tool-, flat-fig-)."""

from .canvas import sign, turned
from .city import house
from .tabs import bus_front, plane_top, tram_front

# ---------------------------------------------------------- section heads


@sign("flat-sec-high-speed")
def high_speed(c):
    """A pointed train from the side."""
    c.path("M-11.3 6.6L-1.6 6.6C4.6 6.6 9 1.6 11.2 -2.6C12 -4.6 11 -6 9 -6L-11.3 -6Z")
    c.path("M1.2 3.8C4 3.2 6 1.4 7.2 -.2L1.2 -.2Z", cut=True)
    for x in (-9.2, -4.6):
        c.rect(x, -.2, x + 3.1, 3.6, .5, cut=True)
    c.line([(-9.9, -9.6), (9.9, -9.6)], 2.4)


@sign("flat-sec-freight")
def freight(c):
    """A goods wagon."""
    c.rect(-11.2, -4.6, 11.2, 8.4, 1.2)
    for x in (-5.6, 0, 5.6):
        c.line([(x, 5.4), (x, -1.8)], 1.7, cut=True)
    for x in (-6.4, 6.4):
        c.disc(x, -7.4, 3.0, gap=1.4)


@sign("flat-sec-maglev")
def maglev(c):
    """A capsule in its tube."""
    c.ring(0, 0, 9.9, 2.6)
    c.rect(-5.4, -4.4, 5.4, 5.2, 4.2)
    c.rect(-3.2, .2, 3.2, 3.2, 1.2, cut=True)


@sign("flat-sec-car-shuttle")
def car_shuttle(c):
    """A car on a flat wagon."""
    c.path("M-9.4 -.6L-9.4 2.4Q-9.4 4 -7.6 4.2L-5.4 4.6L-3 8.6Q-2.4 9.6 -1.2 9.6L3.2 9.6Q4.4 9.6 5 8.6L7 4.8Q9.6 4.4 9.6 2.2L9.6 -.6Z")
    c.poly([(-3.0, 4.8), (-1.2, 7.6), (.2, 7.6), (.2, 4.8)], .2, cut=True)
    c.poly([(1.9, 4.8), (1.9, 7.6), (3.2, 7.6), (4.7, 4.8)], .2, cut=True)
    for x in (-5.2, 5.4):
        c.disc(x, -.4, 2.4, gap=1.3)
    c.clip(-12, -1.6, 12, 12)
    c.rect(-11.4, -6.4, 11.4, -3.2, .8)
    for x in (-7.2, 7.2):
        c.disc(x, -8.4, 2.6)


@sign("flat-sec-light-rail")
def light_rail(c):
    """A tram on a track bed of its own."""
    c.use(tram_front, 0, 2.4, .8)
    c.rect(-11.2, -11.2, 11.2, -7.9, 1.0, gap=1.3)


@sign("flat-sec-monorail")
def monorail(c):
    """A train sitting over its single beam."""
    c.path("M-8.8 -4L-8.8 5.4C-8.8 9.4 -5 11.2 0 11.2C5 11.2 8.8 9.4 8.8 5.4L8.8 -4Q8.8 -6 6.8 -6L-6.8 -6Q-8.8 -6 -8.8 -4Z")
    c.rect(-5.9, 2.6, 5.9, 7.8, 1.6, cut=True)
    for x in (-5.3, 5.3):
        c.disc(x, -1.8, 1.4, cut=True)
    c.rect(-2.2, -11.4, 2.2, -2.6, .4, gap=1.5)


@sign("flat-sec-trolleybus")
def trolleybus(c):
    """A bus with its two poles on the wires."""
    c.use(bus_front, 0, -3.0, .74)
    for s in (-1, 1):
        c.line([(s * 2.0, 6), (s * 4.4, 10.3)], 2.0)
    c.line([(-10.2, 10.4), (10.2, 10.4)], 2.0)


@sign("flat-sec-brt")
def brt(c):
    """A bus between the lines of its own lane."""
    c.use(bus_front, 0, 1.6, .8)
    for s in (-1, 1):
        c.poly([(s * 8.6, -5.4), (s * 10.4, -5.4), (s * 11.4, -11.2), (s * 8.6, -11.2)], .2)
    c.rect(-5.6, -11.3, 5.6, -9.2, .6)


@sign("flat-sec-coach")
def coach(c):
    """A high-floor coach from the side."""
    c.path("M-11.3 -5.8L-11.3 6.6Q-11.3 9 -9 9L6.6 9Q8.6 9 9.4 7L11.3 1.6L11.3 -5.8Z")
    for x in (-9.0, -4.4, .2):
        c.rect(x, 1.8, x + 3.0, 6.2, .5, cut=True)
    c.poly([(5.0, 1.8), (5.0, 6.2), (7.2, 6.2), (8.8, 1.8)], .3, cut=True)
    for x in (-6.4, 5.8):
        c.disc(x, -6.2, 2.9, gap=1.4)


@sign("flat-sec-sharing")
def sharing(c):
    """A bicycle."""
    for x in (-6.5, 6.5):
        c.ring(x, -4.2, 3.9, 2.1)
    c.line([(-6.5, -4.2), (-3.0, 3.0), (4.0, 3.0), (-.4, -4.2), (-6.5, -4.2)], 2.0)
    c.line([(-.4, -4.2), (-3.8, 5.2)], 2.0)
    c.line([(-6.0, 5.6), (-2.0, 5.6)], 2.3)
    c.line([(6.5, -4.2), (3.4, 6.6), (6.8, 6.6)], 2.0)


@sign("flat-sec-airport-buildings")
def airport_buildings(c):
    """A control tower."""
    c.poly([(-7.0, 9.2), (7.0, 9.2), (8.6, 1.8), (-8.6, 1.8)], .7)
    c.poly([(-5.4, 7.2), (-1.0, 7.2), (-1.0, 3.8), (-6.2, 3.8)], .2, cut=True)
    c.poly([(5.4, 7.2), (1.0, 7.2), (1.0, 3.8), (6.2, 3.8)], .2, cut=True)
    c.line([(0, 9), (0, 10.4)], 2.0)
    c.poly([(-3.6, -.2), (3.6, -.2), (4.6, -11.2), (-4.6, -11.2)], .2)
    c.rect(-10.4, -11.4, 10.4, -8.6, .8)


@sign("flat-sec-navigation")
def navigation(c):
    """A radar dish and its beam."""
    c.path("M-9.8 5.6C-10.4 -1.6 -4.4 -7.2 2.8 -5.8Z", .8)
    c.line([(-3.2, -.2), (1.8, 4.8)], 2.2)
    c.disc(1.8, 4.8, 1.8)
    c.poly([(-4.6, -5.4), (-8.4, -11.0), (1.6, -11.0), (-1.4, -6.6)], .4)
    c.arc(1.8, 4.8, 5.0, -35, 80, 2.1)
    c.arc(1.8, 4.8, 8.6, -30, 42, 2.1)


@sign("flat-sec-air-cargo")
def air_cargo(c):
    """A plane over a pallet of goods."""
    c.use(plane_top, -2.4, 3.2, .74, 0)
    c.rect(1.4, -11.2, 11.2, -2.4, 1.0, gap=1.5)
    c.rect(5.1, -5.8, 7.5, -2.2, .2, cut=True)


@sign("flat-sec-helicopter")
def helicopter(c):
    c.line([(-8.6, 9.4), (10.0, 9.4)], 2.3)
    c.line([(1.6, 9), (1.6, 5)], 2.6)
    c.path("M-3.4 6L3.6 6C8.4 6 11.2 2.4 11.2 -1.2C11.2 -3.6 9.6 -5 7.2 -5L.4 -5C-2.6 -5 -4.2 -3 -4.6 -.4L-9.6 1.4L-9.6 3.4L-3.4 3.4Z", .3)
    c.disc(-9.4, 3.2, 2.0)
    c.path("M4 3.6C7 3.4 8.4 1.4 8.8 -.6L4 -.6Z", cut=True)
    c.line([(-2.6, -9.6), (9.4, -9.6)], 2.2)
    for x in (.6, 6.6):
        c.line([(x, -4.6), (x, -9.4)], 2.0)


@sign("flat-sec-seaplane")
def seaplane(c):
    """A small plane from the side, its float on the water."""
    c.path("M-11.2 9.6L-8.6 9.6L-6.0 5.6L5.6 5.6C8.6 5.6 10.4 4.2 10.4 2.4C10.4 .6 8.6 -.4 6 -.4L-4.4 -.4C-8 -.4 -10.4 3 -11.2 9.6Z", .1)
    c.rect(-4.4, 7.2, 5.8, 9.6, 1.1)
    c.rect(-.4, 5, 1.8, 8)
    c.poly([(3.6, 3.9), (5.8, 3.9), (7.4, 2.2), (3.6, 2.2)], .2, cut=True)
    for x in (-2.0, 4.0):
        c.line([(x, 0), (x, -4)], 2.0)
    c.path("M-7.4 -3L8.4 -3Q10.4 -3 10.8 -4.6Q9.4 -6.8 6 -6.8L-4 -6.8Q-6.6 -6.8 -7.4 -3Z")
    c.path("M-10 -9.6Q-7.5 -7.8 -5 -9.6Q-2.5 -11.4 0 -9.6Q2.5 -7.8 5 -9.6Q7.5 -11.4 10 -9.6", w=2.0, gap=1.2)


@sign("flat-sec-balloon")
def balloon(c):
    """A hot-air balloon."""
    c.path("M0 11.4C5.4 11.4 8.6 7.6 8.6 3.4C8.6 -.4 5.6 -3 3.4 -5L-3.4 -5C-5.6 -3 -8.6 -.4 -8.6 3.4C-8.6 7.6 -5.4 11.4 0 11.4Z")
    for s in (-1, 1):
        c.path("M%f 12C%f 7 %f 0 %f -5.4" % (s * 1.4, s * 4.0, s * 3.4, s * 1.5), w=1.4, cut=True)
    c.rect(-2.8, -11.4, 2.8, -6.8, .9)


@sign("flat-sec-cargo-ship")
def cargo_ship(c):
    """A ship stacked with containers."""
    c.poly([(-10.8, -3.0), (10.8, -3.0), (7.6, -9.6), (-8.6, -9.6)], .6)
    for x, y in ((-5.0, -.9), (.2, -.9), (5.4, -.9), (-5.0, 3.8), (.2, 3.8)):
        c.rect(x, y, x + 4.0, y + 3.5, .3)
    c.rect(-10.6, -2.6, -6.6, 8.8, .6)


@sign("flat-sec-cruise-ship")
def cruise_ship(c):
    """A tall white ship with rows of decks."""
    c.path("M-11.3 -2.6L11.4 -2.6C10 -6 8.4 -8 6.6 -9.8L-9.4 -9.8Z", .1)
    c.poly([(-9.6, -1.2), (8.4, -1.2), (6.6, 2.0), (-9.6, 2.0)], .1)
    c.poly([(-8.6, 3.6), (5.4, 3.6), (3.8, 6.6), (-8.6, 6.6)], .1)
    c.poly([(-5.6, 8.0), (-1.4, 8.0), (-2.4, 11.2), (-5.6, 11.2)], .1)


@sign("flat-sec-ski-lift")
def ski_lift(c):
    """A skier on a chair under its rope."""
    c.line([(-10.2, 7.0), (10.2, 10.2)], 2.2)
    c.line([(-6.4, 7.6), (-6.4, -4.6), (1.6, -4.6)], 2.4)
    c.disc(-1.0, 3.6, 2.6)
    c.line([(-2.2, -.9), (4.6, -.9)], 3.8)
    c.line([(5.0, -1.2), (5.6, -7.6)], 2.8)
    c.line([(-.6, -10.2), (9.6, -7.6)], 2.2)


@sign("flat-sec-lift")
def lift(c):
    """A lift cabin with an arrow up and an arrow down."""
    c.rect(-11.2, -11.2, 11.2, 11.2, 2.0)
    c.rect(-.85, -8.8, .85, 8.8, 0, cut=True)
    c.poly([(-8.8, -2.6), (-5.2, 3.0), (-1.9 - .5, -2.6)], .4, cut=True)
    c.poly([(8.8, 2.6), (5.2, -3.0), (2.4, 2.6)], .4, cut=True)


@sign("flat-sec-rack")
def rack(c):
    """Two rails with a toothed bar between them."""
    for x in (-8.9, 8.9):
        c.rect(x - 1.5, -11.2, x + 1.5, 11.2, .6)
    c.rect(-2.2, -11.2, 1.2, 11.2, .4)
    for y in (-8.4, -2.8, 2.8, 8.4):
        c.rect(.6, y - 1.4, 4.4, y + 1.4, .4)


# ------------------------------------------------------------ shared tools


def arrow(c, x, y0, y1, w=3.0, head=4.4, cut=False, gap=0):
    """An upright arrow from y0 to its point at y1."""
    s = 1 if y1 > y0 else -1
    c.line([(x, y0), (x, y1 - s * 4)], w, cut=cut, gap=gap)
    c.poly([(x - head, y1 - s * 4.8), (x, y1 - s * .5), (x + head, y1 - s * 4.8)], .5, cut, 0)


def mound(c, top):
    c.path("M-11.3 -10.8L-11.3 -7.6C-6 -7.6 -4.6 %f 0 %f C4.6 %f 6 -7.6 11.3 -7.6L11.3 -10.8Z" % (top, top, top))


@sign("flat-tool-raise")
def raise_ground(c):
    """A hill growing."""
    mound(c, -2.0)
    arrow(c, 0, 2.4, 11.4)


@sign("flat-tool-lower")
def lower_ground(c):
    """A hollow being dug."""
    c.path("M-11.3 -11L-11.3 -1.6C-6.4 -1.6 -4.6 -7.2 0 -7.2C4.6 -7.2 6.4 -1.6 11.3 -1.6L11.3 -11Z")
    arrow(c, 0, 9.6, -4.0)


@sign("flat-tool-flatten")
def flatten(c):
    """Ground pressed level."""
    c.rect(-11.3, -11, 11.3, -4.6, .8)
    c.rect(-9.4, -2.4, 9.4, .6, .8)
    for x in (-5.4, 5.4):
        arrow(c, x, 9.6, 2.4, 2.6, 3.6)


@sign("flat-tool-smooth")
def smooth(c):
    """A rough edge becoming a soft one."""
    c.path("M-11.3 -10.8L-11.3 1L-8.4 7.4L-5.6 1.6L-3 5.6L-.6 .6C3 -3.4 6 -4.6 11.3 -4.6L11.3 -10.8Z", .1)


@sign("flat-tool-restore")
def restore(c):
    """The ground as it was: a hill under an arrow that turns back."""
    mound(c, -2.8)
    c.arc(.6, 3.4, 5.6, -25, 165, 2.6)
    c.poly([(-9.2, 5.4), (-.8, 6.0), (-5.6, -.2)], .4)


@sign("flat-tool-ramp")
def ramp(c):
    """A slope of a given steepness."""
    c.poly([(-10.8, -10.4), (10.8, -10.4), (10.8, 1.6)], .6)
    c.line([(-9.4, -2.6), (4.2, 5.0)], 2.6)
    c.poly([(2.4, 9.2), (9.0, 7.6), (6.4, 1.6)], .5)


@sign("flat-tool-measure")
def measure(c):
    """A ruler laid at a slant."""
    def ruler(k):
        k.rect(-13.4, -4.0, 13.4, 4.0, 1.2)
        for i, x in enumerate((-9.6, -4.8, 0, 4.8, 9.6)):
            k.line([(x, 5), (x, .2 if i % 2 == 0 else 1.9)], 1.7, cut=True)
    c.use(ruler, 0, 0, .96, 45)


@sign("flat-tool-construct")
def construct(c):
    """A tower crane."""
    c.rect(-7.0, -11.2, -3.8, 11.2, .4)
    c.rect(-11.2, 5.2, 11.2, 8.0, .6)
    c.rect(-11.3, 1.8, -8.4, 6, .5)
    c.line([(7.6, 5), (7.6, .6)], 2.0)
    c.rect(4.0, -5.8, 11.2, -.2, .8)
    c.rect(-10.4, -11.3, -.4, -8.6, .6)


@sign("flat-tool-demolish")
def demolish(c):
    """A wrecking ball against a broken wall."""
    c.line([(-9.8, 10.2), (-3.4, -1.4)], 2.2)
    c.disc(-4.6, -5.0, 5.9)
    c.path("M11.3 -11L11.3 9.6L6.2 9.6L7.8 5.6L4.0 3.6L6.6 -.6L4.4 -3.4L6.6 -6.6L4.4 -11Z", .1)


@sign("flat-tool-delete")
def delete(c):
    """A bin: takes one thing off a list."""
    c.path("M-8.2 5.2L8.2 5.2L6.8 -9.4Q6.6 -11.2 4.8 -11.2L-4.8 -11.2Q-6.6 -11.2 -6.8 -9.4Z")
    for x in (-3.0, 3.0):
        c.line([(x, 1.8), (x * .86, -7.6)], 1.7, cut=True)
    c.rect(-10.2, 6.8, 10.2, 9.4, .9)
    c.rect(-3.8, 8.8, 3.8, 11.4, 1.0)


@sign("flat-tool-clear-area")
def clear_area(c):
    """A marked-out area with a cross."""
    for a in (0, 90, 180, 270):
        c.line(turned([(-9.9, 4.9), (-9.9, 9.9), (-4.9, 9.9)], a), 2.6)
    c.line([(-4.2, -4.2), (4.2, 4.2)], 3.2)
    c.line([(-4.2, 4.2), (4.2, -4.2)], 3.2)


@sign("flat-tool-curved-road")
def curved_road(c):
    """A bend in a road."""
    c.path("M-6.6 -11.3C-6.6 0 0 6.6 11.3 6.6", w=8.8, butt=True)
    for a, b in ((180, 165), (149, 131), (115, 100)):
        c.arc(11.3, -11.3, 17.9, a, b, 1.9, cut=True)


@sign("flat-tool-upgrade-road")
def upgrade_road(c):
    """A road with an arrow up."""
    c.poly([(-7.4, 10.6), (-3.6, 10.6), (-1.0, -10.6), (-11.0, -10.6)], .6)
    for y0, y1, w in ((-8.6, -4.4, .9), (-1.0, 2.6, .85), (5.8, 8.4, .8)):
        c.rect(-6.0 - w + .3, y0, -6.0 + w + .3, y1, 0, cut=True)
    arrow(c, 6.0, -9.4, 9.0, 3.6, 4.8)


@sign("flat-tool-speed-zone")
def speed_zone(c):
    """A dial with its needle."""
    c.arc(0, -2.8, 9.7, -28, 208, 3.0)
    c.line([(0, -2.8), (4.6, 2.6)], 3.0)
    c.disc(0, -2.8, 2.6)


@sign("flat-tool-parallel")
def parallel(c):
    """Two roads side by side, the second one being added."""
    c.rect(-11.2, -11.2, -1.8, 11.2, .8)
    for y in (-8.2, -2, 4.2):
        c.rect(-7.4, y, -5.6, y + 4, 0, cut=True)
    for y in (-11.2, -4.6, 2.0):
        c.rect(1.0, y, 3.4, y + 4.4 + (4.8 if y > 1 else 0), .3)
    c.line([(6.2, 0), (11.0 - .6, 0)], 2.6)
    c.line([(8.3, -2.1), (8.3, 2.1)], 2.6)


@sign("flat-tool-evacuate")
def evacuate(c):
    """A person running out of a door."""
    c.rect(3.6, -11.2, 11.2, 11.2, 1.2)
    c.rect(6.2, -8.6, 8.8, 8.6, .4, cut=True)
    c.disc(-1.8, 8.4, 2.7)
    c.line([(-3.2, 3.6), (-5.0, -2.2)], 4.0)
    c.line([(-3.2, 3.8), (.6, .8)], 2.3)
    c.line([(-4.0, 3.6), (-8.6, 2.6), (-9.8, -.6)], 2.3)
    c.line([(-4.8, -2.4), (-.8, -5.2), (-1.6, -10)], 2.5)
    c.line([(-5.2, -2.6), (-7.0, -7.0), (-10.2, -8.0)], 2.5)


@sign("flat-tool-repair")
def repair(c):
    """A spanner across a house."""
    c.use(house, 0, 0, 1.1)
    def spanner(k):
        k.line([(0, -7), (0, 4)], 3.0)
        k.disc(0, 5.6, 3.9)
        k.rect(-1.3, 5.4, 1.3, 11, 0, cut=True)
    c.use(spanner, .6, -1.6, .9, -38, cut=True)


@sign("flat-tool-tourism")
def tourism(c):
    """A wheeled suitcase with a plane on it."""
    c.rect(-8.4, -9.0, 8.4, 5.4, 2.2)
    c.path("M-3.8 5L-3.8 10.1L3.8 10.1L3.8 5", w=2.3)
    for x in (-5.0, 5.0):
        c.rect(x - 1.7, -11.3, x + 1.7, -8, .8)
    c.use(plane_top, 0, -1.8, .52, -45, cut=True)


# ---------------------------------------------------------------- figures


def coin(c, x, y, r, gap=0):
    """A coin with a slot in it, so it is no country's."""
    c.disc(x, y, r, gap=gap)
    c.rect(x - .16 * r, y - .5 * r, x + .16 * r, y + .5 * r, .16 * r, cut=True)


@sign("flat-fig-money")
def money(c):
    """A stack of banknotes and a coin."""
    for y in (-8.9, -4.9):
        c.rect(-11.3, y, 7, y + 2.5, .8)
    c.rect(-11.3, -.9, 9.6, 10.6, 1.4)
    c.disc(-.9, 4.85, 3.1, cut=True)
    c.disc(-8.0, 4.85, 1.1, cut=True)
    coin(c, 6.0, -5.2, 5.4, gap=1.4)


@sign("flat-fig-approval")
def approval(c):
    """A smiling face."""
    c.disc(0, 0, 11.2)
    for x in (-4, 4):
        c.ellipse(x, 2.8, 1.5, 2.1, cut=True)
    c.arc(0, -.6, 5.8, 200, 340, 2.0, cut=True)


@sign("flat-fig-up")
def up(c):
    c.poly([(-9.2, -6.6), (9.2, -6.6), (0, 7.8)], 1.3)


@sign("flat-fig-down")
def down(c):
    c.poly([(-9.2, 6.6), (9.2, 6.6), (0, -7.8)], 1.3)


@sign("flat-fig-pace")
def pace(c):
    """An hourglass: how fast the calendar runs."""
    c.rect(-8.6, 8.6, 8.6, 11.3, .9)
    c.rect(-8.6, -11.3, 8.6, -8.6, .9)
    c.path("M-6.6 7.2L6.6 7.2C6.6 3 2.6 2 2 0C2.6 -2 6.6 -3 6.6 -7.2L-6.6 -7.2C-6.6 -3 -2.6 -2 -2 0C-2.6 2 -6.6 3 -6.6 7.2Z")
    c.path("M-3.9 -6.2L3.9 -6.2C2.6 -3.9 1 -3.6 0 -2.6C-1 -3.6 -2.6 -3.9 -3.9 -6.2Z", cut=True)
