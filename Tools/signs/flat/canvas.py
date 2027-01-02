"""The canvas of the flat signs (issue #1989): every sign is one SVG path, drawn by a script.

A sign is a function that draws on a 24-unit canvas centred on 0,0, y up. Each call either adds white
(the default) or cuts a real hole (CUT), in the order written, so a later white shape can stand inside an
earlier hole. What comes out is a single path of lines and quadratic curves, with no masks, strokes or
groups: it draws sharp at any size, in a browser, in Inkscape and in the game.

    c.rect(x0, y0, x1, y1, r)        c.disc(x, y, r)            c.ellipse(x, y, rx, ry)
    c.poly(points, r)                a filled polygon; r rounds its corners outwards
    c.line(points, w, closed)        a line with round ends and joins; butt=True for square-cut ends
    c.arc(x, y, r, a0, a1, w)        part of a circle as a line, degrees anticlockwise from the right
    c.ring(x, y, r, w)               c.pie(x, y, r, a0, a1)     a filled part of a circle, cut by its chord
    c.path("M.. L.. Q.. C.. Z")      free curves, in the same coordinates
    c.use(sign, x, y, scale, turn)   another sign, moved, scaled and turned (degrees)

Every one takes cut=True to make a hole instead, and gap=1.5 to first clear a margin round itself, which is
how two white shapes are kept apart.
"""
import math
import re

import pathops
from pathops import LineCap, LineJoin, PathOp, PathVerb

K = 64.0        # drawn this much larger, so the path library's own tolerances are far below a pixel
SIGNS = {}      # name -> function


def sign(name):
    def register(fn):
        if name in SIGNS:
            raise ValueError("two signs are called " + name)
        SIGNS[name] = fn
        return fn
    return register


def turned(points, degrees, about=(0, 0)):
    t = math.radians(degrees)
    co, si = math.cos(t), math.sin(t)
    return [(about[0] + (x - about[0]) * co - (y - about[1]) * si,
             about[1] + (x - about[0]) * si + (y - about[1]) * co) for x, y in points]


def star(x, y, outer, inner, points, start=90):
    return [(x + (inner if i % 2 else outer) * math.cos(math.radians(start + 180.0 / points * i)),
             y + (inner if i % 2 else outer) * math.sin(math.radians(start + 180.0 / points * i))) for i in range(2 * points)]


def quads(path):
    path.convertConicsToQuads(0.02 * K)
    return path


def outline(path, width, butt=False):
    """The area a pen of this width covers along a path."""
    p = pathops.Path(path)
    p.stroke(width * K, LineCap.BUTT_CAP if butt else LineCap.ROUND_CAP, LineJoin.ROUND_JOIN, 4)
    p = quads(p)
    p.simplify(fix_winding=True)
    return p


def union(a, b):
    return pathops.op(a, b, PathOp.UNION)


def minus(a, b):
    return pathops.op(a, b, PathOp.DIFFERENCE)


def grown(path, by):
    return union(path, outline(path, 2 * by))


def shrunk(path, by):
    return minus(path, outline(path, 2 * by))


def _ellipse(x, y, rx, ry):
    p = pathops.Path()
    _arc(p, x, y, rx, 0, 360, True, ry)
    p.close()
    return p


def _arc(p, x, y, r, a0, a1, move, ry=None):
    """An arc in quadratic curves of at most 30 degrees, each within a thousandth of its radius. (The path
    library's own conicTo loses a control point in 0.9.2.)"""
    ry = r if ry is None else ry
    n = max(1, math.ceil(abs(a1 - a0) / 30.0))
    step = math.radians((a1 - a0) / n)
    a = math.radians(a0)
    (p.moveTo if move else p.lineTo)((x + r * math.cos(a)) * K, (y + ry * math.sin(a)) * K)
    w = 1 / math.cos(step / 2)
    for _ in range(n):
        m, e = a + step / 2, a + step
        p.quadTo((x + r * w * math.cos(m)) * K, (y + ry * w * math.sin(m)) * K, (x + r * math.cos(e)) * K, (y + ry * math.sin(e)) * K)
        a = e


def _polygon(points, closed=True):
    p = pathops.Path()
    for i, (x, y) in enumerate(points):
        (p.lineTo if i else p.moveTo)(x * K, y * K)
    if closed:
        p.close()
    return p


class Canvas:
    def __init__(self):
        self.white = pathops.Path()
        self.faults = []

    def _put(self, shape, cut, gap):
        if gap:
            self.white = minus(self.white, grown(shape, gap))
        self.white = minus(self.white, shape) if cut else union(self.white, shape)

    def rect(self, x0, y0, x1, y1, r=0, cut=False, gap=0):
        x0, x1, y0, y1 = min(x0, x1), max(x0, x1), min(y0, y1), max(y0, y1)
        r = min(r, (x1 - x0) / 2, (y1 - y0) / 2)
        if r <= 0:
            return self.poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], 0, cut, gap)
        p = pathops.Path()
        for i, (cx, cy, a) in enumerate(((x1 - r, y0 + r, -90), (x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180))):
            _arc(p, cx, cy, r, a, a + 90, i == 0)
        p.close()
        self._put(p, cut, gap)

    def ellipse(self, x, y, rx, ry, cut=False, gap=0):
        self._put(_ellipse(x, y, rx, ry), cut, gap)

    def disc(self, x, y, r, cut=False, gap=0):
        self.ellipse(x, y, r, r, cut, gap)

    def poly(self, points, r=0, cut=False, gap=0):
        p = _polygon(points)
        p.simplify(fix_winding=True)
        self._put(grown(p, r) if r else p, cut, gap)

    def line(self, points, w=2.8, closed=False, cut=False, gap=0, butt=False):
        self._pen(w, cut)
        self._put(outline(_polygon(points, closed), w, butt), cut, gap)

    def arc(self, x, y, r, a0, a1, w=2.8, cut=False, gap=0, butt=False):
        self._pen(w, cut)
        p = pathops.Path()
        _arc(p, x, y, r, a0, a1, True)
        self._put(outline(p, w, butt), cut, gap)

    def ring(self, x, y, r, w=2.8, cut=False, gap=0):
        self._pen(w, cut)
        self._put(minus(_ellipse(x, y, r + w / 2, r + w / 2), _ellipse(x, y, r - w / 2, r - w / 2)), cut, gap)

    def pie(self, x, y, r, a0, a1, cut=False, gap=0):
        p = pathops.Path()
        _arc(p, x, y, r, a0, a1, True)
        p.close()
        self._put(p, cut, gap)

    def path(self, d, r=0, w=0, cut=False, gap=0, butt=False):
        """An SVG path string (M L H V Q C Z, absolute) in the sign's own coordinates; w draws it as a line."""
        p, i, at = pathops.Path(), 0, (0, 0)
        tokens = re.findall(r"[MLHVQCZ]|-?\d*\.?\d+", d)
        command = None
        def take(n):
            nonlocal i
            out = [float(t) for t in tokens[i:i + n]]
            i += n
            return out
        while i < len(tokens):
            if tokens[i].isalpha():
                command = tokens[i]
                i += 1
                if command == "Z":
                    p.close()
                    continue
            if command == "H":
                v = take(1) + [at[1]]
            elif command == "V":
                v = [at[0]] + take(1)
            else:
                v = take({"M": 2, "L": 2, "Q": 4, "C": 6}[command])
            at = (v[-2], v[-1])
            {"M": p.moveTo, "L": p.lineTo, "H": p.lineTo, "V": p.lineTo, "Q": p.quadTo, "C": p.cubicTo}[command](*[n * K for n in v])
            if command == "M":
                command = "L"
        if w:
            self._pen(w, cut)
            p = outline(p, w, butt)
        else:
            p.simplify(fix_winding=True)
            p = grown(p, r) if r else p
        self._put(p, cut, gap)

    def use(self, other, x=0, y=0, scale=1, turn=0, cut=False, gap=0, flip=False):
        """Another sign (its name or its function), scaled, mirrored, turned about its middle and moved."""
        c = Canvas()
        (SIGNS[other] if isinstance(other, str) else other)(c)
        t = math.radians(turn)
        s = -scale if flip else scale
        p = c.white.transform(s * math.cos(t), s * math.sin(t), -scale * math.sin(t), scale * math.cos(t), x * K, y * K)
        p = p if p is not None else c.white
        self._put(p, cut, gap)

    def clip(self, x0, y0, x1, y1):
        """Keeps only what is inside this box."""
        self.white = pathops.op(self.white, _polygon([(x0, y0), (x1, y0), (x1, y1), (x0, y1)]), PathOp.INTERSECTION)

    def _pen(self, w, cut):
        if w < (1.3 if cut else 2.0) - 1e-6:
            self.faults.append("a %s %.2f wide" % ("cut" if cut else "line", w))


def number(v):
    s = ("%.2f" % v).rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def data(path):
    """The path as SVG path data on a 24 by 24 canvas, y down."""
    out = []
    def pt(q):
        return number(q[0] / K + 12) + " " + number(12 - q[1] / K)
    for verb, pts in path:
        letter = {PathVerb.MOVE: "M", PathVerb.LINE: "L", PathVerb.QUAD: "Q", PathVerb.CUBIC: "C", PathVerb.CLOSE: "Z"}[verb]
        out.append(letter + " ".join(pt(q) for q in pts))
    return "".join(out)


def thin(path, width, limit=0.5):
    """The area of the largest part a disc of this width cannot reach; 0 when it is only corners."""
    opened = grown(shrunk(path, width / 2), width / 2 + 0.06)
    worst = max([abs(k.area) / K / K for k in minus(path, opened).contours] or [0])
    return worst if worst > limit else 0


def draw(name):
    """A sign's path data and what is wrong with it by the rules in docs/UI.md."""
    c = Canvas()
    SIGNS[name](c)
    faults = list(c.faults)
    x0, y0, x1, y1 = [v / K for v in c.white.bounds]
    if max(-x0, x1, -y0, y1) > 11.6:
        faults.append("reaches %.1f, over 11.6" % max(-x0, x1, -y0, y1))
    if max(x1 - x0, y1 - y0) < 19:
        faults.append("fills only %.1f of 24" % max(x1 - x0, y1 - y0))
    t = thin(c.white, 1.7)
    if t:
        faults.append("a part thinner than 1.7 (%.1f)" % t)
    box = _polygon([(-14, -14), (14, -14), (14, 14), (-14, 14)])
    t = thin(minus(box, c.white), 1.15)
    if t:
        faults.append("a gap narrower than 1.15 (%.1f)" % t)
    return data(c.white), faults


def check_circle():
    """A disc and a round line keep their area through the library: False when a version of it bends them."""
    c, l = Canvas(), Canvas()
    c.disc(0, 0, 10)
    l.line([(-5, 0), (5, 0)], 4)
    return abs(c.white.area / K / K / (100 * math.pi) - 1) < .003 and abs(l.white.area / K / K / (40 + 4 * math.pi) - 1) < .003
