#!/usr/bin/env python3
"""Generates the base game's landmarks of the United States.

    python3 Tools/assets/landmarks_us.py [--list]

core.landmarks-us: unique landmarks that stand for real structures in the United States, each placeable once per map
([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it where it
stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the
backlog (entries 113, 114, 120, 332 and 333). One pack for the country, one generator, built as landmarks_north_europe.py is; the
models are original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from: Wikidata (read through the query service on 8 December 2026) and OpenStreetMap (the
objects named below, read with the OpenStreetMap API on 8 December 2026). Nothing here is from memory. A figure marked
"estimated" is in no source; structural detail (how many struts, hangers, bents, terraces) is stylised.

- Golden Gate Bridge, San Francisco (1937; Wikidata Q44440): 8 981 ft (2 737 m) long, a main span of 1 280 m, towers
  746 ft (227.4 m) high, 90 ft (27.4 m) wide. OSM: the outline of the suspension bridge (way 370672707 in relation
  21407754, 1 960 m by 28.8 m, its long axis on 354.72 degrees) and the ways on the bridge, from the Presidio to Marin:
  the US 101 motorway, three lanes each way (ways 537838948 and 595194543 and their continuations, lanes=3, 45 mph) from
  end to end; the East Sidewalk (highway=cycleway, foot and bicycle designated: a shared path) and the West Sidewalk
  (highway=cycleway, bicycle designated, foot=no: cycles only), each from end to end, 12 m either side of the axis. The
  road's level above the sea from the ele tags of 23 nodes on the carriageways (62.7 m at the south end of the Fort Point
  arch, 81.3 m at mid-span, 69.8 m 860 m north of it). The towers from their OSM parts (man_made=tower, bridge:support=pier):
  the legs 27.4 m apart centre to centre, stepping in at 21, 74, 123, 162 and 195 m to 225 m (their footprints are
  the parts' outlines), portal struts at 26, 52, 121, 161, 193 and 223 m, standing on bases 42 by 20 m and 13 m high;
  the south tower 643.4 m south of the outline's middle and the north tower 639.6 m north of it (a main span of 1 283 m,
  against Wikidata's 1 280). The mid-channel fog signals (seamark nodes 2113145744 and the sirens 10028077650 to 652)
  are 5 m south of the middle, the middle of the two towers. The pylons S1 and S2 at the ends of the Fort Point arch
  (way 1560010166, 115 m between them), N1 and N2 at the north anchorage (way 1560010149, 980 to 1 090 m north of the
  middle) and the south anchorage (way 1560010167) are OSM bridge:support ways. The model is the bridge itself, from
  pylon S2 to the north end of the north anchorage (2 191 m, where OSM's ways are cut), along the middle of the two
  carriageways. Its approaches are not built: the viaduct from the Presidio over the south
  anchorage (curving, 199 m) and the one curving west to Vista Point (290 m) will be built in the game by snapping
  ordinary viaducts to the deck's ends (#925). The East Sidewalk is a path deck core.shared-path (OSM: foot and
  bicycle designated), the West Sidewalk core.cycle-track (bicycle designated, foot=no). Estimated: the road's level
  beyond the ele nodes (a 2.9 per cent fall south of the arch and 2.2 per cent north of the last node, the grades
  between the nodes there), the stiffening
  truss's depth (7.6 m), the cables' sag (to 2.5 m over the road at mid-span) and the side spans' (12 m), the
  pylons' height (14 m over the road), the roadway's width (19.2 m) and the sidewalks' (0.2 m over it), the arch's
  springing (20 m above the sea). Heights from Wikidata (the towers' 227.4 m; OSM tags none), lengths from OSM.
  Colour: the relation's colour tag, #f04a00 (paint_orange). Drawn in real-world axes and mirrored for the game.
- Brooklyn Bridge, New York (1883; Wikidata Q125006): 5 989 ft (1 825 m) long with its approaches, a main span of 486.3 m,
  towers 84 m, 25.9 m wide. OSM: the outline of the suspension bridge (way 375157262, 1 053 m by 28.5 m, its long axis
  on 136.33 degrees, height=41), the two towers (ways 317352708 and 1255363983, bridge:support=pylon, 16.7 by
  42.8 m, height 82.9 m: Wikidata's 84 m is taken), 244.2 m and 242.1 m either side of the outline's middle, and the
  anchorages (ways 888759002, 93 m long, height 15, and 1255363984, 64 m long, height 12). On the bridge, from
  end to end of the outline: the Brooklyn-bound roadway, three lanes (way 46177152, trunk, 30 mph), the Manhattan-bound
  roadway, two lanes (way 432550255), the two-way Brooklyn Bridge Bicycle Path on the Manhattan-bound side (way 931223087,
  highway=cycleway, foot=no) and the Brooklyn Bridge Promenade (ways 439842769, 375157261 and 439842790, footway,
  bicycle=no) on the axis, layer 4 over the roadways' 3, splitting round each tower. The model runs from the Brooklyn
  anchorage's outer end to the Manhattan one's (1 210.5 m), the line between them along the outline's axis. The road's
  level: 41 m at mid-span (the outline's height tag, read as the deck's height over the river) falling in a parabola to
  the anchorages' heights, 15 m and 12 m, at their outer ends (OSM, read as the road's level on them). Estimated: the
  promenade's height over the roads (5.5 m), the trusses' depth (5 m; four drawn), the four cables' places and sag (to
  6 m over the road at mid-span), the stays (eight a side on the outer cables), the towers' arches (roadway openings
  10 m wide, 36 m high) and the roadways' width. The approaches beyond the anchorages are not built: on the Brooklyn
  side the roadways split into ramps (to the Brooklyn-Queens Expressway and Cadman Plaza) 110 m from the anchorage and
  in Manhattan into the ramps to the FDR Drive and Park Row, so their lanes change along them; they will be built in
  the game by snapping ordinary viaducts to the deck's ends (#925). Disagreement: the towers' height, Wikidata 84 m,
  OSM 82.9 m (Wikidata's taken).
- Statue of Liberty, New York (1886; Wikidata Q9202): a statue 46 m high on a pedestal of 47 m (Wikidata), 93 m in all.
  OSM: way 32965412, the eleven-pointed star of Fort Wood the pedestal stands in (96 by 94 m), height 10, fee=no; the
  statue's direction from the viewpoint node 13306217080 at the middle of the fort (direction=150), the heading.
  Estimated: the pedestal's plan (a square 28 m at its foot, 20 m at its top) and its steps, and the statue's shape (a
  stylised robed figure with the torch raised in the right hand and the tablet in the left, a crown of seven rays),
  the floodlights, and the attraction's capacity (4 000 a day) and stay (2 hours); the owner is "state" (OSM operator,
  the National Park Service).
  The fort is not symmetric: drawn in real-world axes and mirrored for the game.
- Aloha Tower, Honolulu (1926; Wikidata Q448450): 56 m high (Wikidata, and OSM's height tag: they agree). OSM: way
  61956192 (man_made=lighthouse, historic=lighthouse, amenity=clock, tourism=attraction), a square 12.8 by 12.1 m with
  its sides on 63.44 and 153.44 degrees; the heading is the face nearest north (333.44, an interpretation: the tower is
  the same on its four faces). Estimated: the stages' heights (the shaft to 38 m, the clock stage to 44 m, the balcony
  and the glazed top stage to 48 m, the hipped roof to 53 m and the mast to 56 m), the clocks' size, the window bays,
  the colours, the attraction's hours, capacity and stay (entry taken as free; no fee or hours are tagged) and its
  owner (private). It no longer shows a light (no seamark tags): no beacon is drawn.
- 'Iolani Palace, Honolulu (1879; Wikidata Q423525): 23 m high (OSM's height tag; Wikidata gives no height, so OSM's
  is kept), three storeys (building:levels). OSM: way 67136074, 42.6 by 32.4 m with its long sides on 139.16 degrees,
  its corners stepped and a shallow projection in the middle of the south-west and north-east faces; tourism=museum,
  opening_hours Tu-Sa 09:00-16:00, fee=yes. The heading is the south-west face (229.16), one of the two with a
  projection (an interpretation; the plan is the same turned half round). Estimated: the eaves (17 m), the towers'
  side (8 m) and their places (one at each corner and one on each projecting face), the verandas, the roofs, the
  colours, the ticket (25), the capacity, the stay and the owner (private). The name keeps its ʻokina, the usual
  English form. Drawn in real-world axes and mirrored for the game.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-us"
PACK = dict(
    name="Landmarks of the United States",
    description="Unique landmarks of the United States at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the United States, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


# ---- places on the globe ------------------------------------------------------------------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    e, n = offset(a, b)
    return math.hypot(e, n)


# ---- real axes and the game's -------------------------------------------------------------------------------------

def to_game_axes(m, light_id):
    """Models drawn in real-world axes (+X a right angle clockwise from +Z) are mirrored for the game,
    which negates glTF's X: positions, normals, winding and the model's lights."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]


def finish(m, light_id):
    """Real axes to the game's, then the middle of the bounds on the origin; records the shift."""
    to_game_axes(m, light_id)
    lo, hi = m.bounds()
    sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
    SHIFTS[light_id] = (sx, sz)


def origin_at(build, light_id, lat, lon, heading):
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about,
    moved by the shift finish() took off, forward along the heading and to its right (the real x,
    the mirror of the model's)."""
    saved = LIGHTS.pop(light_id, None)
    build(Mesh())
    LIGHTS.pop(light_id, None)
    if saved is not None:
        LIGHTS[light_id] = saved
    sx, sz = SHIFTS[light_id]
    h = math.radians(heading)
    forward = (math.sin(h), math.cos(h))
    right = (math.cos(h), -math.sin(h))
    east = forward[0] * sz + right[0] * (-sx)
    north = forward[1] * sz + right[1] * (-sx)
    return move(lat, lon, east, north)


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def lerp_table(table, t):
    """Piecewise linear value of a [(t, v), ...] table at t."""
    if t <= table[0][0]:
        return table[0][1]
    for (t0, v0), (t1, v1) in zip(table, table[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * (t - t0) / (t1 - t0)
    return table[-1][1]


def cuts_between(t0, t1, step, extra=()):
    """Chainages from t0 to t1 about step apart, with the extra ones inside."""
    n = max(1, int(round((t1 - t0) / step)))
    inner = sorted({round(t0 + (t1 - t0) * k / n, 3) for k in range(1, n)} | {round(t, 3) for t in extra if t0 + 1.5 < t < t1 - 1.5})
    out = [t0]
    for t in inner:
        if t - out[-1] > 1.5:
            out.append(t)
    if t1 - out[-1] <= 1.5:
        out.pop()
    return out + [t1]


# ---- bridges in pieces --------------------------------------------------------------------------------------------
# As in landmarks_north_europe.py: a bridge's alignment is a polyline of latitude and longitude points with a chainage
# s in metres along it. A piece is the stretch [s0, s1]: its [location] is the middle of the chord between the stretch's
# ends (moved by the recentring shift), its heading the chord's bearing, +Z running along the chord in the order of
# the chainage. Where the line bends inside the piece the model is drawn straight along its centre line and sheared
# sideways, x -> x + f(z), f being the line's lateral distance from the chord, its decks and lights with it; drawn in
# real-world axes and mirrored for the game by finish().

class Alignment:
    """A line of latitude and longitude points with the distance s along it."""

    def __init__(self, pts):
        self.pts = list(pts)
        self.cum = [0.0]
        for a, b in zip(self.pts, self.pts[1:]):
            self.cum.append(self.cum[-1] + distance(a, b))

    @property
    def length(self):
        return self.cum[-1]

    def at(self, s):
        s = min(max(s, 0.0), self.length)
        for i in range(len(self.pts) - 1):
            if s <= self.cum[i + 1]:
                f = (s - self.cum[i]) / (self.cum[i + 1] - self.cum[i])
                a, b = self.pts[i], self.pts[i + 1]
                return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
        return self.pts[-1]

    def frame(self, s0, s1):
        """The chord of the stretch: its middle (lat, lon), its bearing, its length, and the line's lateral offset
        from it as a [(z, x)] table, z from the chord's middle, x to the right."""
        p0, p1 = self.at(s0), self.at(s1)
        heading = bearing(p0, p1)
        h = math.radians(heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        length = distance(p0, p1)
        pts = [p0] + [p for p, c in zip(self.pts, self.cum) if s0 < c < s1] + [p1]
        table = []
        for p in pts:
            e, n = offset(p0, p)
            table.append((e * fw[0] + n * fw[1] - length / 2, e * rt[0] + n * rt[1]))
        table[0], table[-1] = (table[0][0], 0.0), (table[-1][0], 0.0)
        return ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2), heading, length, table


def bend(m, f, light_id):
    """Shears a model sideways: x -> x + f(z), its lights with it."""
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x + f(z), 4), y, z) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x + f(z), 2) + 0.0, y, z) for k, x, y, z in pts]


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, jobs=0):
    """One piece of a bridge: drawn about the chord's middle by build_real(m), bent, mirrored and recentred."""
    mid, heading, length, table = align.frame(s0, s1)
    f = lambda z: lerp_table(table, z)

    def full(m):
        build_real(m)
        bend(m, f, pid)
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    sx, sz = SHIFTS[pid]

    def at(x, z):
        return (-(x + f(z)) - sx + 0.0, z - sz)

    EXTRA[pid] = tables(at)
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=jobs,
        visitors=0, basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False,
        build=full, real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks, extra=""):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck:
    (z, underside); decks: [(name, header lines, [(x, y, z) ...])] in real axes."""
    out = ["[clearance]"]
    sol = []
    for x, z, hx, hz, top in solids:
        gx, gz = at(x, z)
        sol.append((round(gx, 2) + 0.0, round(gz, 2) + 0.0, hx, hz, round(top, 2)))
    out.append(f"solids = {rows(sol)}")
    dk = []
    for z, y in deck:
        gx, gz = at(0.0, z)
        dk.append((round(gx, 2) + 0.0, round(gz, 2) + 0.0, round(y, 2)))
    out.append(f"deck = {rows(dk)}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        line = []
        for x, y, z in pts:
            gx, gz = at(x, z)
            line.append((round(gx, 2) + 0.0, round(y, 2), round(gz, 2) + 0.0))
        out.append("line = " + rows(line))
        out.append("")
    return "\n".join(out) + extra


def trusses(m, mat, x, ta, tb, tm, road, depth, panels, t_chord=1.0):
    """One side's Warren truss over the span ta..tb: top and bottom chords, diagonals and the end posts. Chainage t at
    model z = t - tm; the road's level road(t); the chords run depth below it."""
    top = lambda t: road(t) - 0.6
    bot = lambda t: road(t) - depth
    step = (tb - ta) / panels
    for j in range(panels):
        t0, t1 = ta + j * step, ta + (j + 1) * step
        tc = (t0 + t1) / 2
        m.beam(mat, (x, top(t0), t0 - tm), (x, top(t1), t1 - tm), t_chord)
        m.beam(mat, (x, bot(t0), t0 - tm), (x, bot(t1), t1 - tm), t_chord)
        m.beam(mat, (x, bot(t0), t0 - tm), (x, top(tc), tc - tm), 0.6)
        m.beam(mat, (x, top(tc), tc - tm), (x, bot(t1), t1 - tm), 0.6)
    for t in (ta, tb):
        m.beam(mat, (x, bot(t), t - tm), (x, top(t), t - tm), 0.7)


def section(m, mat, x, z, w, d, y0, y1):
    """A box centred on (x, z), w across and d along."""
    m.box(mat, x - w / 2, x + w / 2, y0, y1, z - d / 2, z + d / 2)


# =============================================================================
# Golden Gate Bridge, San Francisco (1937)
# =============================================================================

# The middle of the two carriageways (OSM ways 537838948 and 595194543 and their continuations), from the Presidio
# (the south end of the bridge ways) to Vista Point; points 13 to 18 are on the straight: the south end of the Fort
# Point arch, pylon S1, the two tower lines, the north end of the suspended spans and of the north anchorage.
GG_PTS = [(37.8081361, -122.4765637), (37.8082631, -122.4766803), (37.8083906, -122.476789), (37.8085186, -122.4768915),
          (37.8086472, -122.4769861), (37.8087766, -122.4770692), (37.8089067, -122.4771418), (37.8090375, -122.4772062),
          (37.809169, -122.4772612), (37.8093012, -122.4773061), (37.8094341, -122.4773412), (37.8095676, -122.477368),
          (37.8097017, -122.4773869), (37.8098988, -122.4774087), (37.8110003, -122.4775373), (37.813993, -122.4778878),
          (37.8254554, -122.4792304), (37.8285519, -122.4795947), (37.8295154, -122.4797079), (37.8298056, -122.479741),
          (37.8300743, -122.4797715), (37.830343, -122.4798026), (37.830522, -122.4798249), (37.8306562, -122.479843),
          (37.83079, -122.479866), (37.8309232, -122.4798966), (37.8310559, -122.4799348), (37.8311879, -122.4799821),
          (37.8313194, -122.4800361), (37.8314504, -122.480098), (37.8315806, -122.4801698), (37.8317101, -122.4802526),
          (37.8318388, -122.4803448), (37.8319669, -122.4804456), (37.8320941, -122.4805586)]
GG_LINE = Alignment(GG_PTS)
GG_I_ARCH, GG_I_ANCHOR = 13, 18                 # the points at s = -1103.0 and s = 1087.6 (OSM way ends)
GG_T_ARCH = GG_LINE.cum[GG_I_ARCH]
GG_T_ANCHOR = GG_LINE.cum[GG_I_ANCHOR]
GG_END = GG_LINE.length


def gg_t(s):
    """Chainage of a point s metres along the outline's axis from its middle (the straight part only)."""
    return GG_T_ARCH + (s + 1103.0)


# The road's level above the sea: OSM ele nodes on the two carriageways (s from the outline's middle, metres).
GG_ELE = [(-1103.4, 62.7), (-1061.8, 63.9), (-899.6, 68.6), (-850.4, 69.9), (-738.7, 72.6), (-689.6, 73.7), (-537.6, 76.4),
          (-448.2, 77.9), (-376.7, 78.9), (-287.3, 79.9), (-215.8, 80.6), (-126.5, 81.1), (-54.9, 81.3), (34.4, 81.3),
          (106.0, 81.3), (195.3, 80.8), (266.9, 80.3), (356.2, 79.3), (427.7, 78.4), (517.1, 76.9), (588.6, 75.6),
          (698.4, 73.4), (840.5, 70.3), (859.3, 69.8)]
GG_GRADE_S, GG_GRADE_N = 0.029, 0.022          # estimated beyond the nodes: the grades between the last nodes
GG_ROAD = ([(0.0, GG_ELE[0][1] - GG_GRADE_S * gg_t(GG_ELE[0][0]))] + [(gg_t(s), e) for s, e in GG_ELE]
           + [(GG_END, GG_ELE[-1][1] - GG_GRADE_N * (GG_END - gg_t(GG_ELE[-1][0])))])

GG_TOWERS = (gg_t(-643.4), gg_t(639.6))       # OSM tower parts
GG_S2, GG_S1 = gg_t(-1099.4), gg_t(-984.5)    # the Fort Point arch's pylons (OSM)
GG_N1, GG_N2 = gg_t(984.1), gg_t(1085.0)      # the north anchorage's pylons (OSM)
GG_ANCHOR_N = (gg_t(980.0), gg_t(1089.5))     # the north anchorage block (OSM way 1560010149)
GG_ANCHOR_S = (gg_t(-1204.5), gg_t(-1103.2))  # the south anchorage (OSM way 1560010167)
GG_TOP = 227.4                                # 746 ft (Wikidata)
GG_LEG_X = 13.7                               # the legs' and cables' planes (OSM parts)
GG_HALF = 13.72                               # 90 ft wide (Wikidata)
GG_ROADWAY = 9.6                              # half the roadway (estimate)
GG_PATH_X = 12.0                              # the two sidewalks' centre lines (OSM)
GG_TRUSS = 7.6                                # the stiffening truss's depth (estimate)
GG_SADDLE = 224.0
GG_SIDE_SAG = 12.0                            # estimate
GG_PYLON_RISE = 14.0                          # pylons' tops over the road (estimate)
# The legs, bottom to top: (top of the step, width across, length along) from the OSM parts; the last step to 225 m.
GG_LEG = [(21.0, 9.6, 15.7), (74.0, 7.5, 13.8), (123.0, 7.5, 11.8), (162.0, 7.5, 9.8), (195.0, 5.4, 9.8), (225.0, 3.2, 7.5)]
GG_STRUTS = (26.0, 52.0, 121.0, 161.0, 193.0, 223.0)


def gg_road(t):
    return lerp_table(GG_ROAD, t)


def gg_cable(t):
    """The main cables' height: a parabola over the main span, a sagging line over each side span to the pylon's top,
    then down to where they enter the anchorage."""
    p0, p1 = GG_TOWERS
    if p0 <= t <= p1:
        mid = (p0 + p1) / 2
        low = gg_road(mid) + 2.5
        u = (t - mid) / ((p1 - p0) / 2)
        return low + (GG_SADDLE - low) * u * u
    if GG_S1 <= t < p0 or p1 < t <= GG_N1:
        end = GG_S1 if t < p0 else GG_N1
        tower = p0 if t < p0 else p1
        u = (tower - t) / (tower - end)
        top = gg_road(end) + GG_PYLON_RISE
        return GG_SADDLE + (top - GG_SADDLE) * u - 4 * GG_SIDE_SAG * u * (1 - u)
    if t < GG_S1:
        enter, y = GG_T_ARCH - 2.0, gg_road(GG_T_ARCH) - 4.0
        u = (GG_S1 - t) / (GG_S1 - enter)
        return gg_road(GG_S1) + GG_PYLON_RISE + (y - gg_road(GG_S1) - GG_PYLON_RISE) * u
    enter, y = gg_t(1035.0), gg_road(gg_t(1035.0)) - 4.0
    u = (t - GG_N1) / (enter - GG_N1)
    return gg_road(GG_N1) + GG_PYLON_RISE + (y - gg_road(GG_N1) - GG_PYLON_RISE) * u


def gg_deck(m, ta, tb, tm, girder, step=24.0, extra=()):
    """The roadway, the raised sidewalks and the railings from ta to tb; girder: depth of a plain girder under it
    (0 where the stiffening trusses carry it)."""
    ts = cuts_between(ta, tb, step, extra)
    for a, b in zip(ts, ts[1:]):
        ya, yb = gg_road(a), gg_road(b)
        za, zb = a - tm, b - tm
        deckbox(m, "asphalt", -GG_ROADWAY, GG_ROADWAY, za, ya - 0.5, ya, zb, yb - 0.5, yb)
        deckbox(m, "concrete_light", -0.3, 0.3, za, ya, ya + 0.8, zb, yb, yb + 0.8)      # the movable median barrier
        for s in (-1, 1):
            x0, x1 = sorted((s * GG_ROADWAY, s * (GG_HALF - 0.3)))
            deckbox(m, "concrete_light", x0, x1, za, ya - 0.5, ya + 0.2, zb, yb - 0.5, yb + 0.2)
            x0, x1 = sorted((s * (GG_HALF - 0.3), s * GG_HALF))
            deckbox(m, "paint_orange", x0, x1, za, ya + 0.2, ya + 1.3, zb, yb + 0.2, yb + 1.3)
        if girder:
            deckbox(m, "paint_orange", -GG_ROADWAY + 1.0, GG_ROADWAY - 1.0, za, ya - girder, ya - 0.5, zb, yb - girder, yb - 0.5)


def gg_lamps(m, pid, ta, tb, tm):
    """Lamps every 50 m along each edge, staggered."""
    for s in (-1, 1):
        t = ta + (12.5 if s < 0 else 37.5)
        while t < tb - 2.0:
            if min(abs(t - p) for p in GG_TOWERS) > 12.0:
                y = gg_road(t)
                x = s * (GG_HALF - 0.6)
                m.box("paint_orange", x - 0.12, x + 0.12, y, y + 8.0, t - tm - 0.12, t - tm + 0.12)
                xh = x - s * 1.2
                m.box("light_warm", xh - 0.35, xh + 0.35, y + 7.8, y + 8.2, t - tm - 0.25, t - tm + 0.25)
                lamp_light(pid, xh, y + 7.7, t - tm)
            t += 50.0


def gg_pylon(m, t, tm):
    """A concrete pylon each side at the end of a span, rising over the road, with a lintel across."""
    z, y = t - tm, gg_road(t)
    for s in (-1, 1):
        section(m, "concrete_light", s * 15.5, z, 4.6, 10.0, 0.0, y + GG_PYLON_RISE)
        section(m, "concrete", s * 15.5, z, 5.2, 10.6, y + GG_PYLON_RISE - 1.5, y + GG_PYLON_RISE)
    m.box("concrete_light", -15.5, 15.5, y - 6.0, y - 1.0, z - 4.0, z + 4.0)


def gg_main(m):
    pid = GG_ID
    t0, t1 = GG_T_ARCH, GG_T_ANCHOR
    tm = (t0 + t1) / 2
    keys = list(GG_TOWERS) + [GG_S1, GG_S2, GG_N1, GG_N2, GG_ANCHOR_N[0]]
    # The deck: the trusses carry it over the suspended spans, a plate girder over the arch and the anchorage.
    gg_deck(m, t0, GG_S1, tm, 3.0, extra=keys)
    gg_deck(m, GG_S1, GG_N1, tm, 0.0, extra=keys)
    gg_deck(m, GG_N1, t1, tm, 3.0, extra=keys)
    for s in (-1, 1):
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_S1, GG_TOWERS[0], tm, gg_road, GG_TRUSS, 23)
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_TOWERS[0], GG_TOWERS[1], tm, gg_road, GG_TRUSS, 84)
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_TOWERS[1], GG_N1, tm, gg_road, GG_TRUSS, 23)
    # Floor beams under the trusses every 30 m.
    t = GG_S1 + 15.0
    while t < GG_N1:
        y = gg_road(t) - GG_TRUSS
        m.box("paint_orange", -GG_HALF + 0.5, GG_HALF - 0.5, y, y + 0.8, t - tm - 0.4, t - tm + 0.4)
        t += 30.0
    # The towers: bases in the water, the legs stepping in, the portal struts, saddles and beacons.
    for tp in GG_TOWERS:
        z = tp - tm
        m.box("concrete", -21.0, 21.0, -10.0, 13.0, z - 10.0, z + 10.0)
        for s in (-1, 1):
            y0 = 13.0
            for y1, w, d in GG_LEG:
                section(m, "paint_orange", s * GG_LEG_X, z, w, d, y0, y1)
                y0 = y1
            section(m, "paint_orange", s * GG_LEG_X, z, 3.6, 8.0, 225.0, GG_TOP - 1.0)          # the saddle housing
            beacon(pid, m, s * GG_LEG_X, GG_TOP - 1.0, z)
        for y in GG_STRUTS:
            inner = GG_LEG_X - 2.6
            m.box("paint_orange", -inner, inner, y - 5.0, y, z - 1.9, z + 1.9)
    # The main cables over the saddles and the pylons to the anchorages; hangers every 15 m.
    ts = sorted(set([t0 + 2.0, GG_S1] + [GG_TOWERS[0] - (GG_TOWERS[0] - GG_S1) * k / 8 for k in range(1, 8)]
                    + list(GG_TOWERS) + [GG_TOWERS[0] + (GG_TOWERS[1] - GG_TOWERS[0]) * k / 40 for k in range(1, 40)]
                    + [GG_TOWERS[1] + (GG_N1 - GG_TOWERS[1]) * k / 8 for k in range(1, 8)] + [GG_N1, gg_t(1035.0)]))
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("paint_orange", (s * GG_LEG_X, gg_cable(a), a - tm), (s * GG_LEG_X, gg_cable(b), b - tm), 0.46, 0.46, seg=6)
        t = GG_S1 + 15.0
        while t < GG_N1 - 8.0:
            if min(abs(t - p) for p in GG_TOWERS) > 9.0:
                m.beam("paint_orange", (s * GG_LEG_X, gg_cable(t), t - tm), (s * GG_LEG_X, gg_road(t) + 1.3, t - tm), 0.12)
            t += 15.2
    # The Fort Point arch between pylons S2 and S1: two ribs under the deck and the posts to it.
    for tp in (GG_S2, GG_S1, GG_N1, GG_N2):
        gg_pylon(m, tp, tm)
    spring, n = 20.0, 12
    for s in (-1, 1):
        x = s * 8.0
        prev = None
        for k in range(n + 1):
            t = GG_S2 + (GG_S1 - GG_S2) * k / n
            u = 2 * k / n - 1
            y = spring + (gg_road(t) - 3.5 - spring) * (1 - u * u)
            if prev:
                m.beam("paint_orange", prev, (x, y, t - tm), 1.6)
                if 0 < k < n:
                    m.beam("paint_orange", (x, y, t - tm), (x, gg_road(t) - 3.0, t - tm), 0.6)
            prev = (x, y, t - tm)
    # The north anchorage: a concrete block under the deck, the cables entering its face.
    a0, a1 = GG_ANCHOR_N
    deckbox(m, "concrete", -24.0, 24.0, gg_t(1020.0) - tm, 0.0, gg_road(gg_t(1020.0)) - 3.2, a1 - tm, 0.0, gg_road(a1) - 3.2)
    deckbox(m, "concrete_light", -18.0, 18.0, a0 + 4.0 - tm, 0.0, gg_road(a0) - 3.2, gg_t(1020.0) - tm, 0.0, gg_road(gg_t(1020.0)) - 3.2)
    for s in (-1, 1):
        section(m, "concrete", s * GG_LEG_X, gg_t(1036.0) - tm, 6.0, 4.0, gg_road(gg_t(1036.0)) - 9.0, gg_road(gg_t(1036.0)) - 1.0)
    gg_lamps(m, pid, t0, t1, tm)


def gg_tables(t0, t1, at, solids, depth_of, step, depth):
    tm = (t0 + t1) / 2
    ts = cuts_between(t0, t1, step, list(GG_TOWERS) + [GG_S1, GG_S2, GG_N1])
    deck = [(t - tm, gg_road(t) - depth_of(t)) for t in ts]
    line = cuts_between(t0, t1, step)
    road = ("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [3, 3]"],
            [(0.0, gg_road(t), t - tm) for t in line])
    east = ("path-east", ['network = "path"', 'preset = "core.shared-path"'],
            [(GG_PATH_X, gg_road(t) + 0.2, t - tm) for t in line])
    west = ("path-west", ['network = "path"', 'preset = "core.cycle-track"'],
            [(-GG_PATH_X, gg_road(t) + 0.2, t - tm) for t in line])
    return bridge_tables(at, [(x, z - tm, hx, hz, top) for x, z, hx, hz, top in solids], deck, GG_HALF,
                         depth, [road, east, west])


def gg_main_tables(at):
    solids = []
    for tp in GG_TOWERS:
        for s in (-1, 1):
            solids.append((s * GG_LEG_X, tp, 4.8, 7.9, GG_TOP))
    for tp in (GG_S1, GG_S2, GG_N1, GG_N2):
        for s in (-1, 1):
            solids.append((s * 15.5, tp, 2.3, 5.0, gg_road(tp) + GG_PYLON_RISE))
    a0, a1 = GG_ANCHOR_N
    solids.append((0.0, (gg_t(1020.0) + a1) / 2, 24.0, (a1 - gg_t(1020.0)) / 2, gg_road(a1) - 3.2))

    def depth(t):
        return GG_TRUSS if GG_S1 <= t <= GG_N1 else 3.0
    return gg_tables(GG_T_ARCH, GG_T_ANCHOR, at, solids, depth, 60.0, GG_TRUSS + 1.0)


GG_ID = "golden-gate-bridge"
GG_COMMON = ("US 101 crosses it as a motorway, three lanes each way, with a shared walking and cycling path on its east side "
             "and a cycle path on its west side.")


def gg_register():
    structure = dict(road_speed_kmh=72, datum="sea")
    register_piece(
        GG_ID, "Golden Gate Bridge",
        "San Francisco's suspension bridge across the Golden Gate, opened in 1937: a main span of 1 280 m between two "
        "towers 227 m high, painted orange, the deck about 81 m above the strait at mid-span, hung from two "
        "main cables over side spans to the anchorages; at its south end an arch carries it over Fort Point. "
        + GG_COMMON,
        "Golden Gate Bridge", "relation/21407754", GG_LINE, GG_T_ARCH, GG_T_ANCHOR, gg_main, gg_main_tables, structure, jobs=40)


gg_register()


# =============================================================================
# Brooklyn Bridge, New York (1883)
# =============================================================================

BB_ID = "brooklyn-bridge"
# The outline's axis (OSM way 375157262, 136.33 / 316.33 degrees) from the Brooklyn anchorage's outer end, 619.7 m from
# the outline's middle, to the Manhattan one's, 590.8 m from it.
BB_LINE = Alignment([(40.7016605, -73.9912806), (40.7095349, -74.0011966)])
BB_MID = 619.7                                   # chainage of the outline's middle
BB_END = BB_LINE.length
BB_TOWERS = (BB_MID - 244.2, BB_MID + 242.1)     # OSM ways 317352708 and 1255363983
BB_ANCHOR_B = (0.0, BB_MID - 526.6)              # OSM way 888759002
BB_ANCHOR_M = (BB_MID + 526.5, BB_END)           # OSM way 1255363984
BB_TOP = 84.0                                    # Wikidata (OSM 82.9)
BB_HALF = 12.95                                  # 25.9 m wide (Wikidata)
BB_ROAD_MID = 41.0                               # the outline's height tag
BB_ROAD_ENDS = (15.0, 12.0)                      # the anchorages' height tags
BB_PROMENADE = 5.5                               # the promenade over the roads (estimate)
BB_TRUSS = 5.0                                   # estimate
BB_SADDLE = 80.0                                 # estimate
BB_CABLES = (12.4, 2.9)                          # the four cables' planes, either side (estimate)
BB_BIKE_X = 4.6                                  # the bicycle path's centre line (OSM)
BB_PATH_X = 4.1                                  # the promenade's branches round the towers (OSM)


def bb_road(t):
    s = t - BB_MID
    end, e = (BB_MID, BB_ROAD_ENDS[0]) if s < 0 else (BB_END - BB_MID, BB_ROAD_ENDS[1])
    return BB_ROAD_MID - (BB_ROAD_MID - e) * (s / end) ** 2


def bb_cable(t):
    p0, p1 = BB_TOWERS
    if p0 <= t <= p1:
        mid = (p0 + p1) / 2
        low = bb_road(mid) + 6.0
        u = (t - mid) / ((p1 - p0) / 2)
        return low + (BB_SADDLE - low) * u * u
    if t < p0:
        end, enter = BB_ANCHOR_B[1] - 40.0, p0
    else:
        end, enter = BB_ANCHOR_M[0] + 30.0, p1
    u = (t - enter) / (end - enter)
    low = bb_road(end) - 1.0
    return BB_SADDLE + (low - BB_SADDLE) * u - 4 * 6.0 * u * (1 - u)


def bb_promenade_x(t):
    """The promenade's line: on the axis, but round the east of each tower's middle pier (OSM)."""
    d = min(abs(t - p) for p in BB_TOWERS)
    if d >= 30.0:
        return 0.0
    if d <= 12.0:
        return BB_PATH_X
    return BB_PATH_X * (30.0 - d) / 18.0


def bb_model(m):
    pid = BB_ID
    t0, t1 = 0.0, BB_END
    tm = (t0 + t1) / 2
    keys = list(BB_TOWERS) + [BB_ANCHOR_B[1], BB_ANCHOR_M[0]]
    ts = cuts_between(t0, t1, 20.0, keys + [p + d for p in BB_TOWERS for d in (-12.0, 12.0, -30.0, 30.0)])
    for a, b in zip(ts, ts[1:]):
        ya, yb = bb_road(a), bb_road(b)
        za, zb = a - tm, b - tm
        for s in (-1, 1):
            x0, x1 = sorted((s * 2.4, s * (BB_HALF - 0.4)))
            deckbox(m, "asphalt", x0, x1, za, ya - 0.5, ya, zb, yb - 0.5, yb)
            x0, x1 = sorted((s * (BB_HALF - 0.4), s * BB_HALF))
            deckbox(m, "paint_grey", x0, x1, za, ya, ya + 1.2, zb, yb, yb + 1.2)
        deckbox(m, "concrete_light", -0.25, 0.25, za, ya, ya + 0.9, zb, yb, yb + 0.9)
        # the bicycle path on the inner lane of the Manhattan-bound roadway: a green surface and its barrier
        deckbox(m, "green_paint", BB_BIKE_X - 1.5, BB_BIKE_X + 1.5, za, ya, ya + 0.03, zb, yb, yb + 0.03)
        deckbox(m, "concrete_light", BB_BIKE_X + 1.6, BB_BIKE_X + 2.0, za, ya, ya + 0.9, zb, yb, yb + 0.9)
        # the raised promenade: timber planks on a steel frame over the axis, with its railings
        xa, xb = bb_promenade_x(a), bb_promenade_x(b)
        pa, pb = ya + BB_PROMENADE, yb + BB_PROMENADE
        p = [(xa - 2.4, pa - 0.3, za), (xa + 2.4, pa - 0.3, za), (xb + 2.4, pb - 0.3, zb), (xb - 2.4, pb - 0.3, zb),
             (xa - 2.4, pa, za), (xa + 2.4, pa, za), (xb + 2.4, pb, zb), (xb - 2.4, pb, zb)]
        m.solid("timber", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for s in (-1, 1):
            q = [(xa + s * 2.4 - 0.08, pa, za), (xa + s * 2.4 + 0.08, pa, za), (xb + s * 2.4 + 0.08, pb, zb), (xb + s * 2.4 - 0.08, pb, zb),
                 (xa + s * 2.4 - 0.08, pa + 1.2, za), (xa + s * 2.4 + 0.08, pa + 1.2, za), (xb + s * 2.4 + 0.08, pb + 1.2, zb), (xb + s * 2.4 - 0.08, pb + 1.2, zb)]
            m.solid("iron", q, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # the promenade's frame: posts down to the roadway level every 20 m
    for t in ts[1:-1:2]:
        x, y = bb_promenade_x(t), bb_road(t)
        if min(abs(t - p) for p in BB_TOWERS) > 10.0:
            for s in (-1, 1):
                m.box("iron", x + s * 2.2 - 0.15, x + s * 2.2 + 0.15, y, y + BB_PROMENADE - 0.3, t - tm - 0.15, t - tm + 0.15)
    # Four stiffening trusses between the anchorages.
    for x in (-(BB_HALF - 0.2), -2.4, 2.4, BB_HALF - 0.2):
        for a, b, n in ((BB_ANCHOR_B[1], BB_TOWERS[0], 18), (BB_TOWERS[0], BB_TOWERS[1], 32), (BB_TOWERS[1], BB_ANCHOR_M[0], 18)):
            trusses(m, "paint_grey", x, a, b, tm, bb_road, BB_TRUSS, n, t_chord=0.7)
    # The stone towers: three piers with two pointed arches over the roadways, solid above, a cornice.
    for tp in BB_TOWERS:
        z, y = tp - tm, bb_road(tp)
        hz = 8.35
        m.box("render_cream", -21.4, 21.4, -8.0, y - 0.6, z - hz - 1.0, z + hz + 1.0)
        for x0, x1 in ((-21.4, -13.0), (-3.0, 3.0), (13.0, 21.4)):
            m.box("render_cream", x0, x1, y - 0.6, y + 30.0, z - hz, z + hz)
        for s in (-1, 1):
            a0, a1 = sorted((s * 3.0, s * 13.0))
            cx = (a0 + a1) / 2
            m.solid("render_cream", [(a0, y + 30.0, z - hz), (a1, y + 30.0, z - hz), (a1, y + 30.0, z + hz), (a0, y + 30.0, z + hz),
                                     (a0, y + 36.0, z - hz), (cx, y + 36.0, z - hz), (cx, y + 36.0, z + hz), (a0, y + 36.0, z + hz)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
            m.solid("render_cream", [(cx, y + 36.0, z - hz), (a1, y + 30.0, z - hz), (a1, y + 30.0, z + hz), (cx, y + 36.0, z + hz),
                                     (cx, y + 36.0, z - hz), (a1, y + 36.0, z - hz), (a1, y + 36.0, z + hz), (cx, y + 36.0, z + hz)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("render_cream", -21.4, 21.4, y + 36.0, BB_TOP - 3.0, z - hz, z + hz)
        m.box("concrete_light", -22.2, 22.2, BB_TOP - 3.0, BB_TOP - 1.0, z - hz - 0.8, z + hz + 0.8)
        m.box("render_cream", -21.4, 21.4, BB_TOP - 1.0, BB_TOP, z - hz, z + hz)
        for s in (-1, 1):                                          # the blind arches on the faces above the openings
            for face in (-1, 1):
                zf = z + face * (hz + 0.05)
                m.box("concrete_dark", s * 8.0 - 2.4, s * 8.0 + 2.4, y + 38.0, BB_TOP - 5.0, min(zf, zf + face * 0.2), max(zf, zf + face * 0.2))
        for s in (-1, 1):
            beacon(pid, m, s * 20.4, BB_TOP - 1.0, z)
    # The anchorages: stone blocks under the ends, the road on top.
    for a0, a1 in (BB_ANCHOR_B, BB_ANCHOR_M):
        deckbox(m, "render_cream", -17.2, 17.2, a0 - tm, 0.0, bb_road(a0) - 0.6, a1 - tm, 0.0, bb_road(a1) - 0.6)
        deckbox(m, "concrete_light", -17.8, 17.8, a0 - tm, bb_road(a0) - 2.0, bb_road(a0) - 0.6, a1 - tm, bb_road(a1) - 2.0, bb_road(a1) - 0.6)
    # The four main cables and the suspenders every 15 m.
    cts = sorted(set([BB_ANCHOR_B[1] - 40.0] + [BB_TOWERS[0] - (BB_TOWERS[0] - BB_ANCHOR_B[1] + 40.0) * k / 10 for k in range(1, 10)]
                     + list(BB_TOWERS) + [BB_TOWERS[0] + (BB_TOWERS[1] - BB_TOWERS[0]) * k / 24 for k in range(1, 24)]
                     + [BB_TOWERS[1] + (BB_ANCHOR_M[0] + 30.0 - BB_TOWERS[1]) * k / 10 for k in range(1, 10)] + [BB_ANCHOR_M[0] + 30.0]))
    for x in BB_CABLES:
        for s in (-1, 1):
            for a, b in zip(cts, cts[1:]):
                m.tube("steel", (s * x, bb_cable(a), a - tm), (s * x, bb_cable(b), b - tm), 0.3, 0.3, seg=6)
            t = BB_ANCHOR_B[1] + 15.0
            while t < BB_ANCHOR_M[0] - 10.0:
                if min(abs(t - p) for p in BB_TOWERS) > 10.0:
                    y = bb_road(t) + (BB_PROMENADE + 1.2 if x < 5 else 1.2)
                    if bb_cable(t) > y + 0.5:
                        m.beam("steel", (s * x, bb_cable(t), t - tm), (s * x, y, t - tm), 0.08)
                t += 15.0
    # The diagonal stays from the towers' tops to the deck, eight each way on the outer cables.
    for tp in BB_TOWERS:
        for s in (-1, 1):
            for d in (-1, 1):
                for k in range(8):
                    ta = tp + d * (20.0 + k * 18.0)
                    m.beam("steel", (s * BB_CABLES[0], BB_TOP - 6.0, tp - tm), (s * BB_CABLES[0], bb_road(ta) + 1.2, ta - tm), 0.1)
    # Lamps along the promenade every 40 m.
    t = BB_ANCHOR_B[1] + 20.0
    while t < BB_ANCHOR_M[0]:
        if min(abs(t - p) for p in BB_TOWERS) > 15.0:
            y = bb_road(t) + BB_PROMENADE
            x = bb_promenade_x(t) + 2.2
            m.box("iron", x - 0.1, x + 0.1, y, y + 4.0, t - tm - 0.1, t - tm + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, y + 4.0, y + 4.5, t - tm - 0.3, t - tm + 0.3)
            lamp_light(pid, x, y + 4.2, t - tm)
        t += 40.0


def bb_tables(at):
    tm = BB_END / 2
    solids = []
    for tp in BB_TOWERS:
        solids.append((0.0, tp - tm, 21.4, 8.35, BB_TOP))
    for a0, a1 in (BB_ANCHOR_B, BB_ANCHOR_M):
        solids.append((0.0, (a0 + a1) / 2 - tm, 17.2, (a1 - a0) / 2, bb_road(a1) - 0.6))
    ts = cuts_between(0.0, BB_END, 40.0, list(BB_TOWERS) + [BB_ANCHOR_B[1], BB_ANCHOR_M[0]])
    deck = [(t - tm, bb_road(t) - BB_TRUSS) for t in ts]
    line = cuts_between(0.0, BB_END, 40.0, [BB_MID])
    road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [2, 3]"],
            [(0.0, bb_road(t), t - tm) for t in line])
    bike = ("cycle", ['network = "path"', 'preset = "core.cycle-track"'],
            [(BB_BIKE_X, bb_road(t), t - tm) for t in line])
    pline = cuts_between(0.0, BB_END, 40.0, [p + d for p in BB_TOWERS for d in (-30.0, -12.0, 12.0, 30.0)])
    prom = ("path-promenade", ['network = "path"', 'preset = "core.footpath"'],
            [(bb_promenade_x(t), bb_road(t) + BB_PROMENADE, t - tm) for t in pline])
    return bridge_tables(at, solids, deck, BB_HALF, BB_TRUSS + 1.0, [road, bike, prom])


register_piece(
    BB_ID, "Brooklyn Bridge",
    "New York's suspension bridge over the East River from Brooklyn to Manhattan, opened in 1883: a main span of 486.3 m "
    "between two towers 84 m high, each pierced by two pointed arches, four main cables and a web of diagonal "
    "stays, between its anchorages. Its roadways carry three lanes towards Brooklyn and two towards "
    "Manhattan, with a two-way cycle path beside them; the timber promenade for people on foot runs above, on the axis.",
    "Brooklyn Bridge", "way/375157262", BB_LINE, 0.0, BB_END, bb_model, bb_tables,
    dict(road_speed_kmh=48, datum="sea"), jobs=20)


# =============================================================================
# Statue of Liberty, New York (1886)
# =============================================================================

LIB_ID = "statue-of-liberty"
LIB_LAT, LIB_LON, LIB_HEADING = 40.6892419, -74.0445373, 150.0
# Fort Wood's outline (OSM way 32965412): east and north metres from the middle of its bounds.
LIB_FORT = [(-39.35, -2.27), (-48.03, 11.52), (-33.53, 19.92), (-35.44, 30.83), (-35.72, 32.66), (-35.88, 33.63), (-35.96, 34.23),
            (-24.57, 31.8), (-22.01, 33.61), (-19.77, 35.12), (-17.92, 46.66), (-17.02, 46.06), (-4.91, 39.14), (9.24, 48.06),
            (11.67, 43.96), (15.81, 37.39), (17.81, 34.2), (31.49, 36.51), (28.87, 21.02), (44.82, 18.37), (37.37, 4.78),
            (48.36, -11.6), (35.2, -16.76), (34.01, -17.18), (33.41, -17.4), (32.97, -19.53), (28.37, -42.88), (2.58, -37.17),
            (-9.46, -48.59), (-20.01, -32.39), (-35.11, -34.2), (-31.48, -18.88), (-47.64, -14.97)]
LIB_FORT_H = 10.0          # OSM height
LIB_PEDESTAL = 47.0        # Wikidata
LIB_STATUE = 46.0          # Wikidata
LIB_TOP = LIB_PEDESTAL + LIB_STATUE


def lib_model_xz(e, n):
    """East and north metres to the model's real axes: +Z the statue's facing (150 degrees), +X to its right."""
    h = math.radians(LIB_HEADING)
    return e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h)


def liberty_real(m):
    # Fort Wood: the star-shaped stone walls (OSM building:material), drawn as wedges from the middle to each edge of the outline.
    pts = [lib_model_xz(e, n) for e, n in LIB_FORT]
    cx = sum(p[0] for p in pts) / len(pts)
    cz = sum(p[1] for p in pts) / len(pts)
    for a, b in zip(pts, pts[1:] + pts[:1]):
        m.solid("render_grey", [(cx, 0.0, cz), (a[0], 0.0, a[1]), (b[0], 0.0, b[1]),
                                (cx, LIB_FORT_H, cz), (a[0], LIB_FORT_H, a[1]), (b[0], LIB_FORT_H, b[1])],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The pedestal, from the fort's top to 47 m: a plinth, the shaft tapering, the cornice and the parapet.
    m.box("render_grey", -16.0, 16.0, LIB_FORT_H, LIB_FORT_H + 3.0, -16.0, 16.0)
    m.taper("render_cream", 28.0, 22.0, LIB_FORT_H + 3.0, 36.0, -14.0, 14.0, -11.0, 11.0)
    m.box("render_cream", -12.0, 12.0, 36.0, 39.0, -12.0, 12.0)
    for s in (-1, 1):                                       # the loggias on each face
        for k in (-1, 0, 1):
            m.box("concrete_dark", k * 4.0 - 1.2, k * 4.0 + 1.2, 30.0, 34.5, s * 11.2 - 0.3, s * 11.2 + 0.3)
            m.box("concrete_dark", s * 11.2 - 0.3, s * 11.2 + 0.3, 30.0, 34.5, k * 4.0 - 1.2, k * 4.0 + 1.2)
    m.box("render_cream", -10.5, 10.5, 39.0, LIB_PEDESTAL - 1.0, -10.5, 10.5)
    m.box("concrete_light", -11.0, 11.0, LIB_PEDESTAL - 1.0, LIB_PEDESTAL, -11.0, 11.0)
    # The statue, 46 m from its feet to the torch's flame: robe, body, head and crown, the raised right arm with the
    # torch, the tablet in the left arm. Copper gone green.
    y0 = LIB_PEDESTAL
    m.frustum("copper_green", 0.0, 0.0, 6.2, 4.6, y0, y0 + 2.0, seg=10, rz0=5.4, rz1=4.4)
    m.frustum("copper_green", 0.0, 0.0, 4.6, 3.6, y0 + 2.0, y0 + 20.0, seg=10, rz0=4.4, rz1=3.2)
    m.frustum("copper_green", 0.0, 0.0, 3.6, 3.9, y0 + 20.0, y0 + 26.0, seg=10, rz0=3.2, rz1=3.0)
    m.frustum("copper_green", 0.0, 0.0, 3.9, 1.2, y0 + 26.0, y0 + 28.0, seg=10, rz0=3.0, rz1=1.2)
    m.frustum("copper_green", 0.0, 0.2, 1.1, 1.1, y0 + 28.0, y0 + 29.5, seg=8)
    m.ellipsoid("copper_green", 0.0, y0 + 31.2, 0.3, 1.9, 2.4, 2.1, seg=10, rings=6)
    m.frustum("copper_green", 0.0, 0.3, 2.0, 2.1, y0 + 32.4, y0 + 33.2, seg=10)
    for k in range(7):                                      # the crown's seven rays, fanned to the front
        a = math.radians(-90.0 + k * 30.0)
        m.tube("copper_green", (math.sin(a) * 1.9, y0 + 33.0, 0.3 + math.cos(a) * 1.9),
               (math.sin(a) * 5.2, y0 + 34.6, 0.3 + math.cos(a) * 5.2), 0.3, 0.05, seg=4)
    shoulder = (3.4, y0 + 25.5, 0.0)
    hand = (4.4, LIB_TOP - 7.0, -0.6)
    m.tube("copper_green", shoulder, hand, 1.2, 0.9, seg=8)
    m.frustum("copper_green", hand[0], hand[2], 0.8, 1.6, hand[1], hand[1] + 2.4, seg=8)
    m.frustum("yellow_paint", hand[0], hand[2], 1.7, 1.7, hand[1] + 2.4, hand[1] + 3.2, seg=10)       # the torch's gallery
    m.frustum("light_warm", hand[0], hand[2], 1.2, 0.0, hand[1] + 3.2, LIB_TOP, seg=8)               # the gilded flame
    lamp_light(LIB_ID, hand[0], LIB_TOP - 2.0, hand[2])
    m.tube("copper_green", (-3.4, y0 + 25.5, 0.0), (-3.6, y0 + 18.0, 1.6), 1.1, 0.9, seg=8)        # the left arm
    m.beam("copper_green", (-3.9, y0 + 15.0, 1.9), (-3.9, y0 + 22.5, 2.4), 1.4)                   # the tablet
    m.solid("copper_green", [(-4.6, y0 + 15.0, 1.4), (-3.2, y0 + 15.0, 1.4), (-3.2, y0 + 15.0, 4.4), (-4.6, y0 + 15.0, 4.4),
                             (-4.6, y0 + 22.5, 1.4), (-3.2, y0 + 22.5, 1.4), (-3.2, y0 + 22.5, 4.4), (-4.6, y0 + 22.5, 4.4)],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # Floodlights at the corners of the pedestal's plinth.
    for sx in (-1, 1):
        for sz in (-1, 1):
            lamp_light(LIB_ID, sx * 15.0, LIB_FORT_H + 3.5, sz * 15.0)


def liberty_build(m):
    liberty_real(m)
    finish(m, LIB_ID)


LIB_LAT2, LIB_LON2 = origin_at(liberty_build, LIB_ID, LIB_LAT, LIB_LON, LIB_HEADING)


@landmark(
    LIB_ID, "Statue of Liberty",
    "Liberty Enlightening the World, the copper statue by Frederic Auguste Bartholdi on Liberty Island in New York Harbor, "
    "dedicated in 1886: a robed woman 46 m high holding up a torch, with a tablet in her left arm, on a pedestal of 47 m "
    "that stands in the star-shaped stone walls of Fort Wood. Open to visitors, free of charge.",
    "Statue of Liberty",
    dict(latitude=LIB_LAT2, longitude=LIB_LON2, heading_deg=LIB_HEADING, osm="way/32965412"),
    storeys=3, jobs=60, basement_levels=0, depth_m=6.0)
def statue_of_liberty(m):
    liberty_build(m)


EXTRA[LIB_ID] = "\n".join([
    # fee=no on the OSM object: no ticket for the statue (the ferry to the island is the visitors' own). The capacity
    # and the stay are estimates; no hours are given.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 4000",
    "stay = 120",
    "outdoor = true",
    'owner = "state"',
    "",
])


# =============================================================================
# Outlines (as in landmarks_north_europe.py)
# =============================================================================

def triangulate(pts):
    """Ear clipping of a simple polygon (x, z points): triples of indices, counter-clockwise."""
    n = len(pts)
    order = list(range(n))
    if sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) < 0:
        order.reverse()

    def cross(a, b, c):
        return (pts[b][0] - pts[a][0]) * (pts[c][1] - pts[a][1]) - (pts[b][1] - pts[a][1]) * (pts[c][0] - pts[a][0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = order[k - 1], order[k], order[(k + 1) % len(order)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(i not in (a, b, c) and cross(a, b, i) >= 0 and cross(b, c, i) >= 0 and cross(c, a, i) >= 0 for i in order):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            break
    if len(order) == 3:
        tris.append(tuple(order))
    return tris


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top (the roof material, else mat)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)
    for a, b, c in triangulate(pts):
        cx = (pts[a][0] + pts[b][0] + pts[c][0]) / 3
        cz = (pts[a][1] + pts[b][1] + pts[c][1]) / 3
        m.face(roof or mat, [(pts[k][0], y1, pts[k][1]) for k in (a, b, c)], (cx, y1 - 1.0, cz))


def en_xz(pts, heading):
    """East and north metres to the model's real axes: +Z the heading, +X a right angle clockwise from it."""
    h = math.radians(heading)
    return [(round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)) for e, n in pts]


def hip_roof(m, mat, x0, x1, z0, z1, y0, y1):
    """A pyramid over the box x0..x1, z0..z1 from y0 to its apex at y1."""
    m.solid(mat, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), ((x0 + x1) / 2, y1, (z0 + z1) / 2)],
            [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])


# =============================================================================
# Aloha Tower, Honolulu (1926)
# =============================================================================

ALOHA_ID = "aloha-tower"
ALOHA_LAT, ALOHA_LON = 21.3070596, -157.8660115     # the middle of the outline (OSM way 61956192)
ALOHA_HEADING = 333.44                               # the face nearest north (the outline's sides on 63.44 degrees)
ALOHA_H = 56.0                                       # Wikidata and OSM
# The outline (OSM way 61956192), east and north metres from its middle: 12.8 by 12.1 m.
ALOHA_PLAN = [(3.04, 8.26), (-8.42, 2.54), (-3.04, -8.25), (8.42, -2.52)]
ALOHA_HX, ALOHA_HZ = 6.4, 6.05                       # half the outline across (63.44 degrees) and along
ALOHA_SHAFT = 38.0                                   # estimated, as are the stages above
ALOHA_CLOCK = 44.0
ALOHA_ROOF = 48.0
ALOHA_APEX = 53.0


def aloha_real(m):
    plan = en_xz(ALOHA_PLAN, ALOHA_HEADING)
    hx, hz = ALOHA_HX, ALOHA_HZ
    outline_prism(m, "render_cream", plan, 0.0, ALOHA_SHAFT)
    m.box("concrete_light", -hx - 0.3, hx + 0.3, 0.0, 1.2, -hz - 0.3, hz + 0.3)               # the plinth
    for face in (-1, 1):                                                                       # the window bays
        for k in (-1, 1):
            m.box("glass", k * 2.2 - 0.7, k * 2.2 + 0.7, 4.0, ALOHA_SHAFT - 3.0, face * hz - 0.05, face * hz + 0.05)
            m.box("glass", face * hx - 0.05, face * hx + 0.05, 4.0, ALOHA_SHAFT - 3.0, k * 2.2 - 0.7, k * 2.2 + 0.7)
        m.box("door", -1.2, 1.2, 0.0, 3.2, face * hz - 0.06, face * hz + 0.06)
    # The clock stage: a clock on each of the four faces.
    m.box("concrete_light", -hx - 0.6, hx + 0.6, ALOHA_SHAFT, ALOHA_SHAFT + 0.8, -hz - 0.6, hz + 0.6)
    m.box("render_cream", -hx + 0.4, hx - 0.4, ALOHA_SHAFT + 0.8, ALOHA_CLOCK, -hz + 0.4, hz - 0.4)
    yc = (ALOHA_SHAFT + 0.8 + ALOHA_CLOCK) / 2
    for face in (-1, 1):
        m.box("paint_white", -1.9, 1.9, yc - 1.9, yc + 1.9, face * (hz - 0.4) - 0.1, face * (hz - 0.4) + 0.1)
        m.box("paint_black", -0.1, 0.1, yc, yc + 1.5, face * (hz - 0.2) - 0.05, face * (hz - 0.2) + 0.05)
        m.box("paint_white", face * (hx - 0.4) - 0.1, face * (hx - 0.4) + 0.1, yc - 1.9, yc + 1.9, -1.9, 1.9)
        m.box("paint_black", face * (hx - 0.2) - 0.05, face * (hx - 0.2) + 0.05, yc, yc + 1.5, -0.1, 0.1)
    # The balcony round the top stage, the stage and its hipped roof, the mast.
    m.box("concrete_light", -hx - 0.8, hx + 0.8, ALOHA_CLOCK, ALOHA_CLOCK + 0.5, -hz - 0.8, hz + 0.8)
    m.box("glass", -hx + 1.2, hx - 1.2, ALOHA_CLOCK + 0.5, ALOHA_ROOF, -hz + 1.2, hz - 1.2)
    hip_roof(m, "copper_green", -hx + 0.2, hx - 0.2, -hz + 0.2, hz - 0.2, ALOHA_ROOF, ALOHA_APEX)
    m.frustum("steel", 0.0, 0.0, 0.25, 0.08, ALOHA_APEX - 0.5, ALOHA_H, seg=6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            lamp_light(ALOHA_ID, sx * (hx + 3.0), 1.0, sz * (hz + 3.0))


def aloha_build(m):
    aloha_real(m)
    finish(m, ALOHA_ID)


ALOHA_LAT2, ALOHA_LON2 = origin_at(aloha_build, ALOHA_ID, ALOHA_LAT, ALOHA_LON, ALOHA_HEADING)


@landmark(
    ALOHA_ID, "Aloha Tower",
    "The observation tower on Honolulu Harbor, opened in 1926 and once its lighthouse: a square tower 56 m "
    "high to the top of its mast, with a clock on each face under the balcony round its top. Open to visitors.",
    "Aloha Tower",
    dict(latitude=ALOHA_LAT2, longitude=ALOHA_LON2, heading_deg=ALOHA_HEADING, osm="way/61956192"),
    storeys=10, jobs=10, basement_levels=0, depth_m=3.0)
def aloha_tower(m):
    aloha_build(m)


EXTRA[ALOHA_ID] = "\n".join([
    # tourism=attraction on the OSM object, no fee or hours tagged: the hours, the capacity and the stay are estimates,
    # entry is taken as free.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 400",
    "open = 9",
    "close = 17",
    'days = "daily"',
    "stay = 30",
    "outdoor = false",
    'owner = "private"',
    "",
])


# =============================================================================
# 'Iolani Palace, Honolulu (1879)
# =============================================================================

IOLANI_ID = "iolani-palace"
IOLANI_LAT, IOLANI_LON = 21.3068155, -157.8587646   # the middle of the outline (OSM way 67136074)
IOLANI_HEADING = 229.16                              # the south-west face, one of the two with a central projection
IOLANI_H = 23.0                                      # OSM (Wikidata gives none)
# The outline (OSM way 67136074), east and north metres from its middle: 42.6 by 32.4 m, its long sides on 139.16 degrees.
IOLANI_PLAN = [(-2.54, 25.96), (-25.54, 6.08), (-14.75, -6.39), (-15.38, -6.94), (-9.27, -14.01), (-8.56, -13.39),
               (2.40, -26.08), (25.34, -6.26), (14.52, 6.26), (15.35, 6.97), (9.26, 14.02), (8.42, 13.29)]
IOLANI_EAVES = 17.0                                  # estimated: three storeys (OSM building:levels) under the cornice
IOLANI_TOWER = 8.0                                   # the towers' side (estimate)


def iolani_real(m):
    plan = en_xz(IOLANI_PLAN, IOLANI_HEADING)
    hx = max(abs(x) for x, _ in plan)
    hz = max(abs(z) for _, z in plan)
    outline_prism(m, "render_ochre", plan, 0.0, IOLANI_EAVES - 1.2)
    outline_prism(m, "concrete_light", plan, IOLANI_EAVES - 1.2, IOLANI_EAVES)               # the cornice
    m.box("slate", -hx + 6.0, hx - 6.0, IOLANI_EAVES, IOLANI_EAVES + 1.5, -hz + 6.0, hz - 6.0)  # the low roof
    # Verandas in two storeys round the body: dark bands of openings between the columns.
    for y0 in (1.0, 7.0, 12.5):
        for face in (-1, 1):
            m.box("concrete_dark", -hx + 9.0, hx - 9.0, y0, y0 + 3.4, face * hz - 0.06, face * hz + 0.06)
            m.box("concrete_dark", face * hx - 0.06, face * hx + 0.06, y0, y0 + 3.4, -hz + 9.0, hz - 9.0)
    # The four corner towers and the two in the middle of the front and back faces, to 23 m, with their roofs.
    t = IOLANI_TOWER / 2
    towers = [(sx * (hx - t), sz * (hz - t)) for sx in (-1, 1) for sz in (-1, 1)] + [(0.0, hz - t), (0.0, -hz + t)]
    for cx, cz in towers:
        top = IOLANI_H - 3.0 if cz * cx else IOLANI_H - 2.5
        m.box("render_ochre", cx - t, cx + t, IOLANI_EAVES, top, cz - t, cz + t)
        m.box("concrete_light", cx - t - 0.3, cx + t + 0.3, top - 0.6, top, cz - t - 0.3, cz + t + 0.3)
        hip_roof(m, "slate", cx - t, cx + t, cz - t, cz + t, top, IOLANI_H if not cz * cx else IOLANI_H - 0.5)
        for face in (-1, 1):
            m.box("glass", cx - 1.2, cx + 1.2, IOLANI_EAVES + 1.0, top - 1.6, cz + face * t - 0.05, cz + face * t + 0.05)
    m.box("door", -1.8, 1.8, 0.0, 4.0, hz - 0.08, hz + 0.02)
    for x in (-6.0, 6.0):
        lamp_light(IOLANI_ID, x, 3.5, hz + 4.0)
        lamp_light(IOLANI_ID, x, 3.5, -hz - 4.0)


def iolani_build(m):
    iolani_real(m)
    finish(m, IOLANI_ID)


IOLANI_LAT2, IOLANI_LON2 = origin_at(iolani_build, IOLANI_ID, IOLANI_LAT, IOLANI_LON, IOLANI_HEADING)


@landmark(
    IOLANI_ID, "ʻIolani Palace",
    "The former royal residence and capitol of Hawaii in Honolulu, completed in 1879: a building of three storeys with verandas round "
    "it, a tower at each corner and one in the middle of the front and of the back, 23 m high. Now a museum, open "
    "Tuesday to Saturday.",
    "ʻIolani Palace",
    dict(latitude=IOLANI_LAT2, longitude=IOLANI_LON2, heading_deg=IOLANI_HEADING, osm="way/67136074"),
    storeys=3, jobs=40, basement_levels=1, depth_m=4.0)
def iolani_palace(m):
    iolani_build(m)


EXTRA[IOLANI_ID] = "\n".join([
    # OSM: tourism=museum, opening_hours Tu-Sa 09:00-16:00, fee=yes. The ticket's amount, the capacity and the stay
    # are estimates.
    "[attraction]",
    'kind = "museum"',
    'points = "auto"',
    "capacity = 600",
    "open = 9",
    "close = 16",
    'days = "tue-sat"',
    "ticket = 25",
    "stay = 90",
    "outdoor = false",
    'owner = "private"',
    "",
])


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_us.py")
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
    ]
    if "heading_deg" in loc:
        lines.append(f"heading_deg = {num(loc['heading_deg'])}")
    if "osm" in loc:
        lines.append(f"osm = {quote(loc['osm'])}")
    lines.append("")
    b = a["broadcast"]
    if b:
        lines.append("[broadcast]")
        for key in ("antenna_height_m", "tv_range_km", "tv_erp_kw", "tv_channels", "radio_range_km", "radio_erp_kw",
                    "radio_stations", "mobile_range_km", "mobile_erp_kw", "mobile_operators"):
            if key in b:
                v = b[key]
                lines.append(f"{key} = {v if isinstance(v, int) else num(v)}")
        lines.append("")
    st = a.get("structure")
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "road_advisory_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        if "datum" in st:
            lines.append(f"datum = {quote(st['datum'])}")
        lines.append("")
    pts = LIGHTS.get(a["id"])
    if pts:
        lines.append("[lights]")
        for kind in ("warm", "beacon"):
            of = [p for p in pts if p[0] == kind]
            if of:
                lines.append(f"{kind} = [" + ", ".join(f"[{num(x)}, {num(y)}, {num(z)}]" for _, x, y, z in of) + "]")
        lines.append("")
    return text + "\n" + "\n".join(lines) + "\n" + EXTRA.get(a["id"], "")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    # Lights are collected while the models are built: start afresh for each run.
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_us.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
