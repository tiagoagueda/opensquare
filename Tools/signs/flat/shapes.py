"""Drawings that signs of more than one batch share."""


def flame(c, x, y, k=1, cut=False, gap=0):
    """A flame 16 high at k=1, its middle at x, y."""
    p = lambda a, b: "%f %f" % (x + k * a, y + k * b)
    c.path("M" + p(.6, 8) + "C" + p(1.4, 4.2) + " " + p(6.4, 2.2) + " " + p(6.4, -2.4) + "C" + p(6.4, -5.8) + " " + p(3.6, -8) + " " + p(0, -8)
           + "C" + p(-3.6, -8) + " " + p(-6.4, -5.8) + " " + p(-6.4, -2.4) + "C" + p(-6.4, .4) + " " + p(-5, 2.4) + " " + p(-3.4, 3.4)
           + "C" + p(-3.4, 1.8) + " " + p(-2.8, .8) + " " + p(-1.6, .4) + "C" + p(-2.2, 3.6) + " " + p(-1.2, 6.4) + " " + p(.6, 8) + "Z", 0, 0, cut, gap)


def broadleaf(c):
    """A broad-leaved tree."""
    for x, y, r in ((0, 5.2, 6.0), (-4.4, 1.4, 4.8), (4.4, 1.4, 4.8)):
        c.disc(x, y, r)
    c.rect(-1.6, -11.2, 1.6, 0, .8)
