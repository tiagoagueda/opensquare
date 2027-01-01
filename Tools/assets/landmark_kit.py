"""Helpers shared by the landmark generators (landmarks_*.py, issue #1037).

They were copied into each generator; one copy now, so a fix is made once. Above all
the mirror: the game negates glTF's X, so a landmark drawn in real-world axes (+X a
right angle clockwise from +Z) is mirrored for the game by to_game_axes() or finish(),
or it comes out the wrong way round (docs/ASSETS.md).

    from landmark_kit import Kit, coord, lerp_table, move, rows

    LIGHTS = {}   # asset id -> [(kind, x, y, z)]: the [lights] table
    SHIFTS = {}   # asset id -> (x, z) finish() took off
    KIT = Kit(LIGHTS, SHIFTS)
    beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes

The helpers that keep lights or shifts are a Kit's, bound to the generator's own LIGHTS
and SHIFTS, so two generators loaded in one run (landmarks_portugal.py loads its
landmarks_pt_*.py) never share them.
"""

import math

from lowpoly import Mesh
from europe_starter import num

EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R   # metres in a degree of latitude, as the map importer projects
GAME_PER_DEGREE = 111320.0             # and on the game's map (AssetLocation.MetresPerDegree)
# A bridge in several pieces is laid out in the game's metres, 0.11 per cent longer than PER_DEGREE's, or two pieces
# placed by their [location] stand up to 2.6 m apart where they join (#1594).
GAME_SCALE = GAME_PER_DEGREE / PER_DEGREE


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def stretch(m, lights, by=GAME_SCALE):
    """A piece of a bridge drawn along Z in PER_DEGREE's metres, made as long as it is on the game's map; its lights too."""
    for pos, _, _ in m.parts.values():
        pos[:] = [(x, y, round(z * by, 4) + 0.0) for x, y, z in pos]
    lights[:] = [(k, x, y, round(z * by, 2) + 0.0) for k, x, y, z in lights]


def game_origin(mid, at):
    """What origin_at() gave for a piece about `mid`, its shift taken as the game's metres."""
    return tuple(m + (o - m) / GAME_SCALE for m, o in zip(mid, at))


def lerp_table(table, t):
    """Piecewise linear value of a [(t, v), ...] table at t."""
    if t <= table[0][0]:
        return table[0][1]
    for (t0, v0), (t1, v1) in zip(table, table[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * (t - t0) / (t1 - t0)
    return table[-1][1]


def graded(table, t):
    """A road's level at t from [(t, level, length of the vertical curve), ...] where its grades meet: straight grades, joined by
    parabolic curves, as roads are designed."""
    y = lerp_table([(at, level) for at, level, _ in table], t)
    for (t0, y0, _), (t1, y1, run), (t2, y2, _) in zip(table, table[1:], table[2:]):
        near = run / 2 - abs(t - t1)
        if near > 0:
            y += ((y2 - y1) / (t2 - t1) - (y1 - y0) / (t1 - t0)) * near * near / (2 * run)
    return y


def poly_prism(m, mat, pts, y0, y1, grow=0.0):
    """A convex polygon (x, z corners in order) from y0 to y1, its outline pushed out from its
    middle by `grow` metres (landmarks_portugal.py's pedestals and plinths; 0 for the rest)."""
    if grow:
        cx = math.fsum(p[0] for p in pts) / len(pts)
        cz = math.fsum(p[1] for p in pts) / len(pts)
        ring = []
        for x, z in pts:
            d = math.hypot(x - cx, z - cz)
            ring.append((x + (x - cx) / d * grow, z + (z - cz) / d * grow) if d > 0 else (x, z))
        pts = ring
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def mirror_x(m):
    """Mirrors a model's X: its positions and normals, and the winding of its triangles."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]


def lane_lines(m, stations, road, tm, solid, dashed, mat="paint_white", w=0.2, dash=6.0, gap=6.0, lift=0.02):
    """The painted lines of a road on a landmark's deck, which the game does not draw there (docs/ASSETS.md, "Decks a
    structure carries"). The road is flat between two stations (chainages); road(t) is its level, tm the chainage at the
    model's z = 0. solid and dashed: the x of each line's middle; the dashes keep their step across the stations."""
    for a, b in zip(stations, stations[1:]):
        ya, yb = road(a), road(b)
        level = lambda t: ya + (yb - ya) * (t - a) / (b - a) + lift
        spans = [(x, a, b) for x in solid]
        k = math.floor(a / (dash + gap))
        while k * (dash + gap) < b:
            t0, t1 = max(a, k * (dash + gap)), min(b, k * (dash + gap) + dash)
            if t1 - t0 > 0.05:
                spans += [(x, t0, t1) for x in dashed]
            k += 1
        for x, t0, t1 in spans:
            y0, y1 = level(t0), level(t1)
            m.face(mat, [(x - w / 2, y0, t0 - tm), (x + w / 2, y0, t0 - tm), (x + w / 2, y1, t1 - tm), (x - w / 2, y1, t1 - tm)],
                   (x, y0 - 5.0, (t0 + t1) / 2 - tm))


class Kit:
    """The helpers that keep a generator's lights (asset id -> [(kind, x, y, z)]) and the shifts
    finish() takes off (asset id -> (x, z)), bound to that generator's own tables."""

    def __init__(self, lights, shifts=None):
        self.lights = lights
        self.shifts = {} if shifts is None else shifts

    def to_game_axes(self, m, light_id):
        """Models drawn in real-world axes (+X a right angle clockwise from +Z) are mirrored for the game,
        which negates glTF's X: positions, normals, winding and the model's lights."""
        mirror_x(m)
        pts = self.lights.get(light_id, [])
        pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]

    def finish(self, m, light_id):
        """Real axes to the game's, then the middle of the bounds on the origin; records the shift
        (in the game's axes) for the location."""
        self.to_game_axes(m, light_id)
        lo, hi = m.bounds()
        sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
        for pos, _, _ in m.parts.values():
            pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
        pts = self.lights.get(light_id, [])
        pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
        self.shifts[light_id] = (sx, sz)

    def origin_at(self, build, light_id, lat, lon, heading, finish_build=False):
        """The location of the finished model's origin: the point (lat, lon) the model was drawn about, moved by
        the shift finish() took off, forward along the heading and to its right (the real x, the mirror of the
        model's). Builds the model once to learn the shift, keeping any lights already recorded for it.
        finish_build: build() draws in real axes only and this calls finish() on it (landmarks_mediterranean.py's
        *_real builders); otherwise build() finishes the model itself."""
        saved = self.lights.pop(light_id, None)
        m = Mesh()
        build(m)
        if finish_build:
            self.finish(m, light_id)
        self.lights.pop(light_id, None)
        if saved is not None:
            self.lights[light_id] = saved
        sx, sz = self.shifts[light_id]
        h = math.radians(heading)
        forward = (math.sin(h), math.cos(h))
        right = (math.cos(h), -math.sin(h))
        east = forward[0] * sz + right[0] * (-sx)
        north = forward[1] * sz + right[1] * (-sx)
        return move(lat, lon, east, north)

    def beacon(self, light_id, m, x, y, z, box=True):
        """An aviation obstruction light: a red box from y to y + 1 m and its flashing point in the box's middle.
        box=False records the light only, for a beacon drawn as part of something else (landmarks_france.py)."""
        if box:
            m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
        self.lights.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))
