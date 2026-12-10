#!/usr/bin/env python3
"""Generates the base game's landmarks of Germany.

    python3 Tools/assets/landmarks_germany.py [--list]

core.landmarks-germany: unique landmarks that stand for real structures in
Germany, each placeable once per map ([landmark] unique) and carrying its
real-world position ([location]), so a map made from that place puts it where
it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 55, 75, 5, 76, 6,
10, 86, 7, 8, 9 and 87). The models are original and stylised, true to the
scale of the figures below, never traced from drawings or photographs. Built
like landmarks_spain.py, whose helpers this file repeats.

Figures and where they come from (Wikipedia's articles on each structure and
the OpenStreetMap outlines, read on 6 December 2026; a figure marked "memory"
is from memory and approximate):

- Cologne Cathedral (Gothic, 1248 to 1880): 144.58 m long (the OSM outline, way 4532022, measures 144.9 by 86.4 m), 86.25 m
  wide, the west facade 61.54 m, the transept facades 39.95 m wide and 69.95 m high, the roof ridge 61.10 m, the nave 43.35
  m inside and the aisles 18 m, the south tower 157.31 m and the north tower 157.38 m (drawn 157.31), the ridge turret
  (Dachreiter) 109 m, 7,914 square metres. About 6 million visitors a year (Wikipedia, read 6 December 2026); the
  management announced in March 2026 that tourists will be charged from the second half of the year, no amount given.
  The axis bears 88 degrees (choir to the east), so the west front, +Z, faces 268. Stylised or from memory: the towers'
  size (22 m square), their stages and the spires' profile (openwork not modelled), the five-aisled nave's widths (45 m
  over all) and bays (7 m), the transept's position along the axis (a 40 m block at 15 to -25 m from the middle), the
  choir's length and its five chapels, the eaves (46 m), the buttresses and their pinnacles, the portals and windows.
- Brandenburg Gate (Carl Gotthard Langhans, 1788 to 1791): 26 m high with the Quadriga, 62.5 m wide, twelve Doric columns
  (six a side) forming five passages (Wikipedia). The OSM outline (way 518071791) is the central structure, 34 m wide and
  13 m deep, its axis bearing 83 degrees; the model's front is the east side on Pariser Platz, which the Quadriga faces
  (Wikipedia's description). The wings take the rest of the 62.5 m, 14.25 m each. Stylised or from memory: the columns'
  height (12.5 m) and thickness (1.8 m), the heights of the entablature, attic and wings (20.5 and 10.4 m), the wings'
  pediments and columns, the Quadriga (horses and chariot as blocks, 5.5 m high).
- Berlin Television Tower (Fernsehturm, 1969): 368.03 m with the antenna, the shaft 248.78 m, the sphere 32 m across, the
  viewing floor 203.78 m and the rotating restaurant 207.53 m, the foundation 42 m across (Wikipedia). The OSM outline
  (way 556435241) is 30.2 m across, taken for the shaft's foot. Broadcasting (verified, Wikipedia): FM radio (about 20
  stations), DAB digital radio (five blocks), DVB-T television on several UHF channels; the number of TV multiplexes (4),
  the mobile operators (4) and the ranges are estimates. About 1.2 million visitors a year, the last ascent at 23:30
  (Wikipedia); the ticket (EUR 27) and the opening time (9) are estimates. The shaft's radii and the antenna's sections are
  from memory.
- Neuschwanstein Castle (Eduard Riedel, Georg von Dollmann, Julius Hofmann, from 1869): about 150 m along the ridge, the
  stair tower of the Palas 65 m, the Rectangular Tower 45 m, the planned 90 m keep never built (Wikipedia, English and
  German, read 6 December 2026); the Torbau (gatehouse) at the east end, the Palas at the west end, the Kemenate on the
  south side and the Ritterhaus on the north side of the upper court, the Square Tower on the north edge of the lower court
  (German Wikipedia). The OSM outline (way 221601969) is 159 by 66 m, its long axis bearing 69 degrees; the model's front
  (+Z) is the Palas end, bearing 249. The plan inside the outline is inferred from those descriptions, not from a survey
  plan; every building's footprint, height and roof, the courts and their wall are stylised. Visitors: 6,000 a day at the
  peak (Wikipedia); the ticket (EUR 21) and the hours are from memory.
- Olympiaturm, Munich (1968): 291 m, top floor 182 m, the revolving restaurant (230 seats) at 182 m, the viewing platform at
  190 m, FM radio (seven frequencies), DAB (two blocks) and DVB-T (seven UHF channels) (Wikipedia). OSM way 164084344 is
  the base building, 28.2 m across, tagged 291 m. The shaft's radii, the head's size and the mast's sections are from
  memory; the ticket (EUR 8) is an estimate; open 9:00 to 24:00 (Wikipedia).
- Europaturm, Frankfurt (1979): 337.5 m since the antenna of 2004 (331 m before), over 295 m to the roof, DVB-T with four
  channels a transmitter at 100 kW a channel, run by T-Systems, closed to the public since 1999 (Wikipedia). OSM way
  673138931 is the base building, 56 m across (Wikipedia's "59 m thick" base). The shaft, the platforms (a stack held the
  restaurant and discotheque) and the mast's sections are from memory.
- Rheinturm, Duesseldorf (1982): 240.5 m since the DVB-T aerial of 2004, the viewing floor and the revolving restaurant at 168
  m, open 10:00 to 23:30, FM, TV and directional radio, Horst H. Baumann's light clock (Wikipedia). OSM way 161648930
  is the base, 38.4 m across (tagged 179.4 m). The shaft, the pod and the mast are from memory; the light clock is not
  modelled, only six warm lights on the shaft; the broadcast counts and the ticket (EUR 9) are estimates.
- Heinrich-Hertz-Turm, Hamburg (1968): 279.2 m: a concrete shaft of 204 m, a 45 m lattice mast and a cylinder of about 30 m,
  a two-storey platform with the revolving restaurant at 128 m (closed for good), an operating platform at 150 m and open
  platforms for microwave antennas (Wikipedia). OSM node 2720636699 (tags: microwave, mobile phone, radio and television;
  start 1968) and its building parts (way 248543788, the shaft 6.6 m across; way 248543789, the platform 29.1 m across,
  132 m high) give the position and sizes. The radii are from memory; the broadcast counts and ranges are estimates
  (the tags give the kinds only).
- Stuttgart Television Tower (1956): 216.61 m, the first television tower of reinforced concrete, the basket 15 m across at
  most with decks at 150 and 153.5 m, the foundation 27 m across, FM radio only (the analogue TV ended in 2006, digital TV
  is on the Fernmeldeturm) (Wikipedia). OSM way 203951586 is the shaft's foot, 11.1 m across. The shaft's radii and the
  mast's sections are from memory; the station count (6) and the ticket (EUR 9) are estimates.
- Commerzbank Tower, Frankfurt (Foster and Partners, 1997): 258.7 m to the roof, 300.1 m with the antenna, 56 storeys, a
  rounded equilateral triangle 60 m wide round a triangular atrium, nine garden levels (Wikipedia). The OSM outline (way
  183060777) is 55.7 by 60.5 m: a corner points north (the model's +Z, heading 358) and the flat side faces south. The
  corner cores (7.6 m radius), the wings' depth (14.5 m), the gardens' order and size (four of seven floors) and the
  podium are stylised; closed to visitors.
- Elbphilharmonie, Hamburg (Herzog & de Meuron, 2017; German and English Wikipedia): 110 m at the Kaispitze (the English
  article says 108 m), the east side about 30 m lower, 85 m wide in the east and 22 m in the west (the old warehouse's
  wedge), 26 storeys, the Plaza 37 m up, free until October 2026 and EUR 5 from 5 October 2026. The OSM outline (way
  24981342) is that wedge, 83 by 108.5 m, its long axis bearing 266 (+Z to the narrow west tip). RIGHTS: the building
  is a recent work under copyright (docs/LANDMARKS.md marks it with a dagger). What keeps the model stylised: a plain
  brick prism for the warehouse and one straight-edged glass block under a single sloping plane, with none of the real
  building's wavy roofline, curved glazing, Plaza cut-outs, halls or hotel; only the outline and the overall heights are
  the real building's.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from
north, from the structure's real axis.

X mirror: the game negates glTF's X (docs/ASSETS.md). Every model here is
drawn in real-world axes (+Z the heading, +X a right angle clockwise from it)
about the middle of its OSM outline, mirrored by to_game_axes (also its
lights) and then moved so that the middle of its bounds is on its origin (the
game asks that of every model); its [location] is that point moved by the same
offset (origin_at). The round towers and the Brandenburg Gate are symmetric
about their own axis, so for them the mirror changes nothing. Each model was
looked at from three sides in a WebGL view with X mirrored back.

The transmitters' services follow landmarks_portugal.py: ranges are game-design
values for open ground that the game cuts to the radio horizon, and the number
of TV multiplexes and mobile operators are estimates for Germany; only the
services named in the figures above are verified.

Original work, MIT like the rest of the repository. Writes
Assets/StreamingAssets/Packages/core.landmarks-germany/ the same way as
europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
import release_hold  # noqa: E402
import generic_landmarks  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-germany"
PACK = dict(
    name="German landmarks",
    description="Unique landmarks of Germany at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Germany, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Extra asset.toml tables per asset id (after [lights]) and the lights themselves.
LIGHTS = {}
EXTRA = {}


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0, recentre=False):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=recentre, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def banded(m, cx, cz, y0, y1, r, bands, seg=12):
    """A cylinder in alternate aviation red and white bands, red at both ends."""
    for k in range(bands):
        ya = y0 + (y1 - y0) * k / bands
        yb = y0 + (y1 - y0) * (k + 1) / bands
        m.frustum("red_paint" if k % 2 == 0 else "trim_white", cx, cz, r, r, ya, yb, seg=seg)


def dishes(m, y, r, count, size, start=0.3):
    """Microwave link dishes (drums with a white radome face) around a radius at height y."""
    for i in range(count):
        a = start + 2 * math.pi * i / count
        ca, sa = math.cos(a), math.sin(a)
        m.tube("paint_grey", (r * ca, y, r * sa), ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), size / 2 * 0.95, size / 2, seg=10)
        m.tube("trim_white", ((r + size * 0.45) * ca, y, (r + size * 0.45) * sa), ((r + size * 0.5) * ca, y, (r + size * 0.5) * sa),
               size / 2, size / 2 * 0.9, seg=10)


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def leanto(m, mat, x0, x1, z0, z1, y_lo, y_hi, y_base=0.0):
    """A lean-to: a wall at x0 up to y_hi sloping down to x1 at y_lo (x1 may be on either side), z0..z1."""
    prof = [(x0, y_base), (x1, y_base), (x1, y_lo), (x0, y_hi)]
    p = [(x, y, z) for z in (z0, z1) for x, y in prof]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)])


def mirror_x(m):
    """Mirrors a model's X: its positions and normals, and the winding of its triangles."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]


def to_game_axes(m, light_id):
    """Mirrors the model, and its lights, for the game's negated glTF X."""
    mirror_x(m)
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]


SHIFTS = {}


def finish(m, light_id):
    """Real axes to the game's, then the middle of the bounds on the origin. Records the shift
    (in the game's axes) for the location."""
    to_game_axes(m, light_id)
    lo, hi = m.bounds()
    sx, sz = round((lo[0] + hi[0]) / 2, 4), round((lo[2] + hi[2]) / 2, 4)
    for pos, _, _ in m.parts.values():
        pos[:] = [(round(x - sx, 4) + 0.0, y, round(z - sz, 4) + 0.0) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x - sx, 2) + 0.0, y, round(z - sz, 2) + 0.0) for k, x, y, z in pts]
    SHIFTS[light_id] = (sx, sz)


def origin_at(build, light_id, lat, lon, heading):
    """The location of the finished model's origin: the OSM point (lat, lon) moved by the shift
    finish() took off, forward along the heading and to its right (the real x, the mirror of the model's)."""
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
    per_degree = math.pi / 180 * 6371000.0
    return (lat + north / per_degree, lon + east / (per_degree * math.cos(math.radians(lat))))


def place(id, real_build, osm_point, heading):
    """The location of a model drawn in real axes by real_build about osm_point = (lat, lon)."""
    return origin_at(lambda m: (real_build(m), finish(m, id)), id, osm_point[0], osm_point[1], heading)


NOT_OPEN = "[attraction]\nnone = true\n"


def attraction(capacity, open_h=None, close_h=None, ticket=None, stay=60, outdoor=False, kind="landmark", days="daily"):
    lines = ["[attraction]", f'kind = "{kind}"', 'points = "auto"', f"capacity = {capacity}"]
    if open_h is not None:
        lines += [f"open = {open_h}", f"close = {close_h}", f'days = "{days}"']
    if ticket is not None:
        lines.append(f"ticket = {ticket}")
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
    return "\n".join(lines)


# =============================================================================
# Shared pieces
# =============================================================================

def lancets(m, x, z, nx, nz, count, pitch, y0, h, w, mat="window", proud=0.12):
    """A row of tall windows on a wall whose outward direction is (nx, nz), one of +-1 and 0: the row is
    centred on (x, z), count windows pitch apart, w wide, from y0 to y0 + h, standing proud of the wall."""
    for i in range(count):
        c = (i - (count - 1) / 2) * pitch
        if nz:
            m.box(mat, x + c - w / 2, x + c + w / 2, y0, y0 + h, min(z, z + nz * proud), max(z, z + nz * proud))
        else:
            m.box(mat, min(x, x + nx * proud), max(x, x + nx * proud), y0, y0 + h, z + c - w / 2, z + c + w / 2)


def pinnacle(m, mat, x, z, y, w, h, seg=4):
    """A slim shaft and its spire: a stone pinnacle w wide from y to y + h."""
    m.frustum(mat, x, z, w * 0.62, w * 0.55, y, y + h * 0.55, seg=seg)
    m.frustum(mat, x, z, w * 0.7, 0.0, y + h * 0.55, y + h, seg=seg)


# =============================================================================
# Cologne Cathedral
# =============================================================================

COLOGNE_ID = "koelner-dom"
CL_L = 144.58                 # length (Wikipedia; the OSM outline: 144.9)
CL_ZW = CL_L / 2              # the west front, +Z
CL_HW = 86.25 / 2             # half the width across the transept
CL_FW = 61.54 / 2             # half the west facade
CL_TW = 22.0                  # a tower's width and depth (stylised)
CL_TZ = CL_ZW - CL_TW         # where the towers' inner face stands
CL_NAVE_HW = 10.5             # half the width of the upper nave and choir (stylised)
CL_EAVE = 46.0                # eaves of the upper nave
CL_RIDGE = 61.1               # roof ridge (Wikipedia)
CL_CROSS = (-25.0, 15.0)      # the transept's extent along the axis: 40 m (the facade width, 39.95)
CL_OSM = (50.9413042, 6.9581174)    # the middle of the minimal rectangle round way 4532022
CL_HEADING = 268.0            # the axis is at bearing 88 (choir east); the west front faces 268
STONE, DARK, ROOF = "concrete", "concrete_dark", "slate"


def cl_tower(m, cx):
    z = CL_ZW - CL_TW / 2
    m.cbox(STONE, cx, z, CL_TW, CL_TW, 0.0, 46.0)
    m.cbox(DARK, cx, z, CL_TW + 1.0, CL_TW + 1.0, 46.0, 47.0)
    for sx in (-1, 1):                                    # the great corner buttresses
        for sz in (-1, 1):
            bx, bz = cx + sx * (CL_TW / 2 - 1.2), z + sz * (CL_TW / 2 - 1.2)
            m.cbox(STONE, bx, bz, 3.4, 3.4, 0.0, 52.0)
            pinnacle(m, STONE, bx, bz, 52.0, 3.4, 16.0)
    m.cbox(STONE, cx, z, 19.0, 19.0, 47.0, 74.0)          # the belfry
    m.cbox(DARK, cx, z, 20.0, 20.0, 74.0, 75.0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            pinnacle(m, STONE, cx + sx * 9.0, z + sz * 9.0, 75.0, 2.6, 24.0)
    # louvred belfry openings and the tower's lancets, on the three sides that show
    lancets(m, cx, CL_ZW, 0, 1, 3, 5.0, 52.0, 18.0, 2.2)
    lancets(m, cx, z - CL_TW / 2, 0, -1, 3, 5.0, 52.0, 18.0, 2.2)
    lancets(m, cx + (CL_TW / 2) * (1 if cx > 0 else -1), z, 1 if cx > 0 else -1, 0, 3, 5.0, 52.0, 18.0, 2.2)
    lancets(m, cx, CL_ZW, 0, 1, 2, 7.0, 12.0, 24.0, 2.6)
    # the octagon and the spire, 157.31 m in all (Wikipedia: 157.31 and 157.38)
    m.frustum(STONE, cx, z, 8.4, 7.8, 75.0, 98.0, seg=8)
    m.frustum(DARK, cx, z, 8.7, 8.7, 98.0, 99.0, seg=8)
    m.frustum(STONE, cx, z, 7.4, 3.6, 99.0, 130.0, seg=8)
    m.frustum(DARK, cx, z, 3.9, 3.9, 130.0, 131.0, seg=8)
    m.frustum(STONE, cx, z, 3.4, 1.5, 131.0, 150.0, seg=8)
    m.frustum(STONE, cx, z, 1.6, 0.0, 150.0, 157.31, seg=8)
    for a in range(4):                                    # small pinnacles at the foot of the spire
        ang = math.pi / 2 * a + math.pi / 4
        pinnacle(m, STONE, cx + 6.4 * math.cos(ang), z + 6.4 * math.sin(ang), 99.0, 1.8, 14.0, seg=4)


def cl_bays(m, side, z0, z1, count, pier_x, wall_x, roof_y):
    """Buttress piers with pinnacles, flying buttresses to the clerestory and its windows, along one side."""
    pitch = (z1 - z0) / count
    for k in range(count + 1):
        z = z0 + k * pitch
        m.cbox(STONE, side * pier_x, z, 2.0, 2.2, 0.0, 30.0)
        pinnacle(m, STONE, side * pier_x, z, 30.0, 2.2, 15.0)
        m.beam(STONE, (side * (pier_x - 0.4), 30.0, z), (side * (wall_x + 0.2), 41.0, z), 1.3)
    for k in range(count):
        z = z0 + (k + 0.5) * pitch
        lancets(m, side * wall_x, z, side, 0, 1, 0.0, 29.0, 15.0, pitch * 0.3)


def cl_nave_and_choir(m):
    hw = CL_NAVE_HW
    z_nave0, z_nave1 = CL_CROSS[1], CL_TZ
    # the nave: five aisles, the high nave over the middle, its roof ridge at 61.1 m
    m.box(STONE, -hw, hw, 0.0, CL_EAVE, z_nave0, z_nave1)
    m.gable_roof(ROOF, -hw, hw, z_nave0, z_nave1, CL_EAVE, CL_RIDGE - CL_EAVE, along="z")
    for s in (-1, 1):
        m.box(STONE, min(s * hw, s * 22.5), max(s * hw, s * 22.5), 0.0, 20.0, z_nave0, z_nave1)
        leanto(m, ROOF, s * hw, s * 22.6, z_nave0, z_nave1, 21.2, 29.0, y_base=20.0)
        cl_bays(m, s, z_nave0, z_nave1, 5, 24.0, hw, 46.0)
    # the choir: the same section, shorter, ending in a polygonal apse with a ring of chapels
    zc = -49.8
    z_ch1 = CL_CROSS[0]
    m.box(STONE, -hw, hw, 0.0, CL_EAVE, zc, z_ch1)
    m.gable_roof(ROOF, -hw, hw, zc, z_ch1, CL_EAVE, CL_RIDGE - CL_EAVE, along="z")
    for s in (-1, 1):
        m.box(STONE, min(s * hw, s * 19.0), max(s * hw, s * 19.0), 0.0, 20.0, zc, z_ch1)
        leanto(m, ROOF, s * hw, s * 19.2, zc, z_ch1, 21.2, 29.0, y_base=20.0)
        cl_bays(m, s, zc, z_ch1, 3, 20.6, hw, 46.0)
    m.frustum(STONE, 0, zc, hw, hw, 0.0, CL_EAVE, seg=7)                   # the apse
    m.frustum(ROOF, 0, zc, hw + 0.2, 0.0, CL_EAVE, CL_RIDGE, seg=7)
    m.frustum(STONE, 0, zc, 19.0, 19.0, 0.0, 20.0, seg=14)                 # the ambulatory
    m.frustum(ROOF, 0, zc, 19.3, hw, 20.0, 29.0, seg=14)
    for k in range(-2, 3):                                               # five chapels
        a = math.radians(36.0 * k)
        px, pz = 18.5 * math.sin(a), zc - 18.5 * math.cos(a)
        m.frustum(STONE, px, pz, 4.0, 4.0, 0.0, 16.0, seg=6)
        m.frustum(ROOF, px, pz, 4.2, 0.0, 16.0, 24.0, seg=6)
    for k in range(7):                                                   # flying buttresses round the apse
        a = math.pi * (k + 0.5) / 7 - math.pi / 2
        px, pz = 19.6 * math.sin(a), zc - 19.6 * math.cos(a)
        m.cbox(STONE, px, pz, 2.0, 2.0, 0.0, 30.0)
        pinnacle(m, STONE, px, pz, 30.0, 2.2, 15.0)
        m.beam(STONE, (px * 0.97, 30.0, zc + (pz - zc) * 0.97), (hw * math.sin(a), 41.0, zc - hw * math.cos(a)), 1.3)


def cl_transept(m):
    z0, z1 = CL_CROSS
    zc = (z0 + z1) / 2
    m.box(STONE, -CL_HW, CL_HW, 0.0, CL_EAVE, z0, z1)
    m.gable_roof(ROOF, -CL_HW, CL_HW, z0, z1, CL_EAVE, CL_RIDGE - CL_EAVE, along="x")
    for s in (-1, 1):
        xe = s * CL_HW
        # the facade gable, in stone, and its rose window, portals and two turrets (Wikipedia: facade 69.95 m)
        m.gable_roof(STONE, min(xe, xe - s * 0.9), max(xe, xe - s * 0.9), z0, z1, CL_EAVE, 20.0, along="x")
        lancets(m, xe, zc, s, 0, 3, 7.0, 6.0, 26.0, 3.0)
        m.box("window", min(xe, xe + s * 0.15), max(xe, xe + s * 0.15), 36.0, 50.0, zc - 3.0, zc + 3.0)
        for sz in (-1, 1):
            tz = zc + sz * (z1 - z0) / 2 - sz * 1.9
            m.cbox(STONE, xe - s * 1.9, tz, 3.8, 3.8, 0.0, 52.0)
            pinnacle(m, STONE, xe - s * 1.9, tz, 52.0, 3.8, 17.95)
        pinnacle(m, STONE, xe - s * 0.45, zc, CL_EAVE + 17.0, 1.6, 6.95)
    # the ridge turret over the crossing, 109 m (Wikipedia)
    m.frustum("steel", 0, zc, 2.9, 2.0, CL_RIDGE - 4.0, 84.0, seg=8)
    m.frustum(DARK, 0, zc, 3.2, 3.2, 84.0, 85.0, seg=8)
    m.frustum("steel", 0, zc, 1.9, 0.0, 85.0, 109.0, seg=8)


def cologne_real(m):
    for s in (-1, 1):
        cl_tower(m, s * (CL_FW - CL_TW / 2))
    # the middle of the west front between the towers: the portals, the great window and the gable
    cw = 2 * (CL_FW - CL_TW)
    m.cbox(STONE, 0, (CL_TZ + CL_ZW) / 2, cw, CL_TW, 0.0, 40.0)
    m.gable_roof(STONE, -cw / 2, cw / 2, CL_TZ, CL_ZW, 40.0, 23.0, along="z")
    m.box("window", -3.4, 3.4, 20.0, 38.0, CL_ZW, CL_ZW + 0.15)
    m.box("window", -2.4, 2.4, 41.0, 54.0, CL_ZW - 0.2, CL_ZW + 0.12)
    for x, w in ((-5.2, 2.6), (0.0, 3.4), (5.2, 2.6)):
        m.box("door", x - w / 2, x + w / 2, 0.0, 9.0, CL_ZW, CL_ZW + 0.2)
    pinnacle(m, STONE, 0, CL_ZW - 0.6, 62.0, 1.8, 5.0)
    cl_nave_and_choir(m)
    cl_transept(m)


CL_LAT, CL_LON = place(COLOGNE_ID, cologne_real, CL_OSM, CL_HEADING)


@landmark(
    COLOGNE_ID, "Cologne Cathedral",
    "Cologne's Gothic cathedral, begun in 1248 and finished in 1880: a cross-shaped church 144.6 m long with a polygonal "
    "choir and its ring of chapels, a five-aisled nave under a roof ridge 61 m high, the transept facades at 70 m, a slender "
    "ridge turret to 109 m and the two openwork spires of the west front, 157 m tall. A World Heritage site, open to visitors.",
    "Kölner Dom",
    dict(latitude=CL_LAT, longitude=CL_LON, heading_deg=CL_HEADING, osm="way/4532022"),
    storeys=6, jobs=80, basement_levels=0, depth_m=6.0)
def cologne(m):
    cologne_real(m)
    finish(m, COLOGNE_ID)


# About 6 million visitors a year, some 16,000 a day (Wikipedia, by division). The management announced in March 2026
# that tourists will be charged from the second half of the year, with no amount given: no ticket is set. The
# hours are an estimate.
EXTRA[COLOGNE_ID] = attraction(16000, 6, 19.5, None, stay=45)


# =============================================================================
# Brandenburg Gate
# =============================================================================

GATE_ID = "brandenburger-tor"
GATE_OSM = (52.5162749, 13.3777024)   # the middle of the minimal rectangle round way 518071791
GATE_HEADING = 83.0                   # the outline's axis, bearing 83: the front is the east side on Pariser Platz
GATE_H = 26.0


def gate_real(m):
    HALF = 62.5 / 2
    CW = 17.0                         # half width of the central structure: the OSM outline is 34 m wide, 13 m deep
    stone, light = "render_cream", "concrete_light"
    m.box("concrete", -CW - 1.0, CW + 1.0, 0.0, 1.2, -6.5, 6.5)                           # the stepped base
    for x in (-12.5, -7.5, -2.5, 2.5, 7.5, 12.5):                                         # the twelve columns, six a side
        for z in (-4.6, 4.6):
            m.frustum(stone, x, z, 0.95, 0.85, 1.2, 13.7, seg=10)
            m.cbox(light, x, z, 2.3, 2.3, 13.5, 13.9)
    for x in (-12.5, -7.5, -2.5, 2.5, 7.5, 12.5):                                         # the walls between the five passages
        m.cbox(stone, x, 0.0, 1.5, 8.2, 1.2, 13.9)
    for s in (-1, 1):
        m.box(stone, min(s * 14.0, s * CW), max(s * 14.0, s * CW), 1.2, 13.9, -6.0, 6.0)  # the ends
    m.box(light, -CW, CW, 13.9, 17.4, -6.0, 6.0)                                          # architrave and frieze
    m.box(stone, -CW - 0.4, CW + 0.4, 17.4, 18.2, -6.4, 6.4)                              # cornice
    m.box(light, -CW + 1.0, CW - 1.0, 18.2, 20.5, -4.8, 4.8)                              # attic
    for x in (-13.5, -9.0, -4.5, 0.0, 4.5, 9.0, 13.5):                                    # triglyphs on the frieze
        for z in (-6.0, 6.0):
            m.box("concrete_dark", x - 0.6, x + 0.6, 14.4, 16.9, min(z, z + math.copysign(0.12, z)), max(z, z + math.copysign(0.12, z)))
    # the wings: a guardhouse on each side, a lower temple front with four columns
    for s in (-1, 1):
        x0, x1 = s * (CW + 0.2), s * HALF
        lo, hi = min(x0, x1), max(x0, x1)
        m.box(stone, lo, hi, 0.0, 10.4, -4.5, 4.5)
        m.gable_roof(light, lo, hi, -4.5, 4.5, 10.4, 2.6, along="z")
        xc = (lo + hi) / 2
        for k in range(4):
            xx = xc + (k - 1.5) * 3.2
            for z in (-5.4, 5.4):
                m.frustum(stone, xx, z, 0.55, 0.5, 0.0, 9.0, seg=8)
        m.box(light, lo, hi, 9.0, 10.4, -5.9, 5.9)
        m.box("window", xc - 4.0, xc + 4.0, 2.0, 7.0, 4.5, 4.65)
        m.box("window", xc - 4.0, xc + 4.0, 2.0, 7.0, -4.65, -4.5)
    # the Quadriga: Victoria in a chariot drawn by four horses, facing the city (+Z), 5.5 m high
    bronze = "copper_green"
    m.box("concrete_light", -3.2, 3.2, 20.5, 21.0, -2.2, 4.8)
    m.box(bronze, -1.1, 1.1, 21.0, 22.3, -2.0, 0.6)
    for x in (-1.5, -0.5, 0.5, 1.5):
        m.taper(bronze, 0.9, 0.8, 21.0, 23.0, 0.8, 3.8, 1.9, 4.2, cx=x, cx1=x)
        m.taper(bronze, 0.5, 0.4, 23.0, 24.0, 3.6, 4.4, 4.0, 4.7, cx=x, cx1=x)
    m.frustum(bronze, 0, -0.9, 0.5, 0.35, 22.3, 24.6, seg=6)
    m.frustum(bronze, 0, -0.9, 0.7, 0.4, 24.6, 25.4, seg=6)
    m.beam("iron", (0, 24.8, -0.2), (0, GATE_H, 0.6), 0.25)


GATE_LAT, GATE_LON = place(GATE_ID, gate_real, GATE_OSM, GATE_HEADING)


@landmark(
    GATE_ID, "Brandenburg Gate",
    "Berlin's neoclassical triumphal gate on Pariser Platz, 1788 to 1791: twelve Doric columns forming five passages "
    "under an attic crowned by the Quadriga, with a guardhouse on each side, 62.5 m wide and 26 m high with the "
    "chariot. Its front faces east, to the city.",
    "Brandenburger Tor",
    dict(latitude=GATE_LAT, longitude=GATE_LON, heading_deg=GATE_HEADING, osm="way/518071791"),
    storeys=1, jobs=0, basement_levels=0, depth_m=4.0)
def gate(m):
    gate_real(m)
    finish(m, GATE_ID)


# A square open to all: no ticket; the capacity is an estimate.
EXTRA[GATE_ID] = attraction(30000, stay=20, outdoor=True)


# =============================================================================
# Berliner Fernsehturm
# =============================================================================

BFT_ID = "berliner-fernsehturm"
BFT_H = 368.03
BFT_OSM = (52.5208202, 13.4094214)    # the middle of the minimal rectangle round way 556435241 (30 m across)
BFT_HEADING = 0.0


def bft_real(m):
    # The shaft: reinforced concrete 248.78 m tall (Wikipedia); the radii are from memory, about 15 m
    # at the foot (the OSM outline is 30.2 m across) narrowing to about 3.4 m under the sphere.
    prof = [(0.0, 15.0), (6.0, 10.5), (20.0, 7.6), (50.0, 5.6), (120.0, 4.4), (188.0, 3.7)]
    for (y0, r0), (y1, r1) in zip(prof, prof[1:]):
        m.frustum("concrete_light", 0, 0, r0, r1, y0, y1, seg=16)
    m.frustum("concrete_light", 0, 0, 3.7, 3.2, 188.0, 248.78, seg=16)
    # The sphere: 32 m across (Wikipedia), steel, observation floor at 203.78 m and the rotating restaurant at 207.53 m.
    m.frustum("steel", 0, 0, 3.7, 11.0, 188.0, 193.0, seg=16)
    m.ellipsoid("steel", 0, 205.0, 0, 16.0, 16.0, 16.0, seg=16, rings=8)
    m.frustum("glass", 0, 0, 16.15, 16.15, 202.8, 205.2, seg=16)                       # the observation floor
    m.frustum("glass", 0, 0, 15.7, 15.7, 206.3, 209.0, seg=16)                        # the restaurant
    m.frustum("steel", 0, 0, 5.0, 3.2, 219.0, 226.0, seg=16)
    # The antenna: a steel mast 119 m long, the upper half in red and white bands.
    m.frustum("steel", 0, 0, 3.2, 1.9, 248.78, 262.0, seg=12)
    m.frustum("steel", 0, 0, 1.9, 1.2, 262.0, 300.0, seg=10)
    dishes(m, 255.0, 2.2, 4, 2.4)
    banded(m, 0, 0, 300.0, 345.0, 0.8, 5, seg=8)
    m.frustum("steel", 0, 0, 0.45, 0.0, 345.0, BFT_H, seg=6)
    for a in (0.5, 0.5 + math.pi):
        beacon(BFT_ID, m, 14.0 * math.cos(a), 205.0 + 5.0, 14.0 * math.sin(a))
    beacon(BFT_ID, m, 0.0, 300.0, 0.0)
    beacon(BFT_ID, m, 0.0, BFT_H - 1.0, 0.0)


BFT_LAT, BFT_LON = place(BFT_ID, bft_real, BFT_OSM, BFT_HEADING)


@landmark(
    BFT_ID, "Berlin Television Tower",
    "Berlin's Fernsehturm at Alexanderplatz, 1969: a concrete shaft 249 m tall carrying a stainless steel sphere 32 m "
    "across, with a viewing floor at 204 m and a rotating restaurant, and a steel antenna to 368 m, the tallest structure in "
    "Germany. It broadcasts FM and digital radio and digital TV to Berlin and carries mobile and microwave links.",
    "Berliner Fernsehturm",
    dict(latitude=BFT_LAT, longitude=BFT_LON, heading_deg=BFT_HEADING, osm="way/556435241"),
    broadcast=dict(antenna_height_m=360.0, tv_range_km=70.0, tv_channels=4,
                   radio_range_km=80.0, radio_stations=20, mobile_range_km=6.0, mobile_operators=4),
    storeys=5, jobs=60, basement_levels=1, depth_m=8.0)
def bft(m):
    bft_real(m)
    finish(m, BFT_ID)


# The viewing floor and restaurant, open every day; the last ascent to the viewing floor is at 23:30 (Wikipedia).
# The ticket price and the opening time are estimates; the 1.2 million visitors a year is Wikipedia's.
EXTRA[BFT_ID] = attraction(5000, 9, 23.5, 27, stay=75)


# =============================================================================
# The other transmitter towers
# =============================================================================

def shaft(m, prof, mat="concrete_light", seg=16):
    """A shaft from a profile of (height, radius) pairs."""
    for (y0, r0), (y1, r1) in zip(prof, prof[1:]):
        m.frustum(mat, 0, 0, r0, r1, y0, y1, seg=seg)


def drum(m, y0, y1, r, glass_y0, glass_y1, seg=16, mat="concrete", glass="glass"):
    """A platform drum with its band of glazing."""
    m.frustum(mat, 0, 0, r, r, y0, y1, seg=seg)
    m.frustum(glass, 0, 0, r + 0.08, r + 0.08, glass_y0, glass_y1, seg=seg)


def tower_asset(id, name, description, real_name, osm_point, osm, heading, build, broadcast, extra, jobs, storeys):
    """Registers a round tower: build is drawn about the OSM point, real axes (the tower is symmetric)."""
    lat, lon = place(id, build, osm_point, heading)

    @landmark(id, name, description, real_name, dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm),
              broadcast=broadcast, storeys=storeys, jobs=jobs, basement_levels=1, depth_m=8.0)
    def asset(m):
        build(m)
        finish(m, id)

    EXTRA[id] = extra
    return asset


# ---- Olympiaturm, Munich ----------------------------------------------------
OLT_ID, OLT_H = "olympiaturm", 291.0


def olt_real(m):
    # shaft radii and the head's size are from memory (Wikipedia: 291 m, top floor 182 m, viewing platform 190 m,
    # restaurant 182 m seating 230)
    m.frustum("concrete", 0, 0, 14.1, 14.1, 0.0, 7.0, seg=16)                    # the base building: the OSM outline is 28.2 m across
    m.frustum("glass", 0, 0, 14.18, 14.18, 1.5, 5.0, seg=16)
    shaft(m, [(7.0, 9.0), (14.0, 7.2), (40.0, 6.0), (170.0, 3.9)])
    m.frustum("concrete_light", 0, 0, 3.9, 12.5, 170.0, 180.0, seg=16)
    drum(m, 180.0, 187.0, 12.5, 181.5, 185.5)                                     # the restaurant and top floor
    m.frustum("concrete_dark", 0, 0, 13.4, 13.4, 187.0, 188.0, seg=16)
    m.frustum("concrete", 0, 0, 12.8, 12.8, 188.0, 189.0, seg=16)                  # the viewing platform at 190 m
    m.frustum("steel", 0, 0, 13.0, 13.0, 189.0, 190.0, seg=16)
    m.frustum("concrete_light", 0, 0, 5.2, 3.6, 187.0, 214.0, seg=12)
    m.frustum("concrete_dark", 0, 0, 7.5, 7.5, 214.0, 216.0, seg=12)
    m.frustum("steel", 0, 0, 3.6, 2.2, 216.0, 250.0, seg=12)
    dishes(m, 208.0, 5.2, 6, 2.6)
    banded(m, 0, 0, 250.0, 282.0, 0.9, 4, seg=8)
    m.frustum("steel", 0, 0, 0.5, 0.0, 282.0, OLT_H, seg=6)
    beacon(OLT_ID, m, 0.0, 216.5, 0.0)
    beacon(OLT_ID, m, 0.0, 250.0, 0.0)
    beacon(OLT_ID, m, 0.0, OLT_H - 1.0, 0.0)


# ---- Europaturm, Frankfurt --------------------------------------------------
EUR_ID, EUR_H = "europaturm-frankfurt", 337.5


def eur_real(m):
    # Wikipedia: 337.5 m with the antenna (2004), roof level over 295 m; the shaft's radii, the platforms'
    # heights and sizes are from memory (the platform stack held a restaurant and discotheque, closed in 1999)
    m.frustum("concrete", 0, 0, 28.0, 28.0, 0.0, 9.0, seg=24)                    # the base building: the OSM outline is 56 m across
    m.frustum("glass", 0, 0, 28.08, 28.08, 2.0, 6.5, seg=24)
    m.frustum("concrete_dark", 0, 0, 28.4, 28.4, 9.0, 9.8, seg=24)
    shaft(m, [(9.8, 9.5), (20.0, 7.6), (200.0, 5.4)])
    m.frustum("concrete_light", 0, 0, 5.4, 11.0, 200.0, 207.0, seg=16)
    drum(m, 207.0, 213.0, 11.0, 207.8, 212.0)
    m.frustum("concrete_dark", 0, 0, 11.8, 11.8, 213.0, 214.0, seg=16)
    drum(m, 214.0, 224.0, 10.4, 215.5, 223.0)
    m.frustum("concrete_dark", 0, 0, 11.4, 11.4, 224.0, 225.0, seg=16)
    m.frustum("concrete", 0, 0, 10.0, 4.6, 225.0, 233.0, seg=16)
    shaft(m, [(233.0, 4.6), (265.0, 4.0), (295.0, 3.5)])
    m.frustum("concrete_dark", 0, 0, 5.0, 5.0, 295.0, 297.0, seg=12)
    dishes(m, 240.0, 4.9, 6, 2.6)
    dishes(m, 270.0, 3.9, 4, 2.4)
    m.frustum("steel", 0, 0, 2.4, 1.6, 297.0, 305.0, seg=10)
    banded(m, 0, 0, 305.0, 330.0, 0.7, 5, seg=8)
    m.frustum("steel", 0, 0, 0.4, 0.0, 330.0, EUR_H, seg=6)
    beacon(EUR_ID, m, 0.0, 225.0, 0.0)
    beacon(EUR_ID, m, 0.0, 297.0, 0.0)
    beacon(EUR_ID, m, 0.0, EUR_H - 1.0, 0.0)


# ---- Rheinturm, Duesseldorf -------------------------------------------------
RHE_ID, RHE_H = "rheinturm", 240.5


def rhe_real(m):
    # Wikipedia: 240.5 m with the DVB-T aerial of 2004 (234.2 m before); the concrete 172.5 m; the viewing floor
    # and the rotating restaurant at 168 m; shaft and pod sizes are from memory
    m.frustum("concrete", 0, 0, 19.2, 19.2, 0.0, 6.0, seg=20)                    # the base building: the OSM outline is 38.4 m across
    m.frustum("glass", 0, 0, 19.28, 19.28, 1.5, 4.5, seg=20)
    shaft(m, [(6.0, 7.2), (12.0, 5.4), (160.0, 3.6)])
    m.frustum("concrete_light", 0, 0, 3.6, 10.5, 158.0, 162.0, seg=16)
    drum(m, 162.0, 169.0, 10.5, 163.0, 168.0)
    m.frustum("concrete_dark", 0, 0, 11.2, 11.2, 169.0, 170.0, seg=16)
    m.frustum("concrete_light", 0, 0, 9.0, 3.0, 170.0, 172.5, seg=16)
    m.frustum("steel", 0, 0, 3.0, 2.0, 172.5, 205.0, seg=10)
    m.frustum("concrete_dark", 0, 0, 3.6, 3.6, 188.0, 190.0, seg=10)
    dishes(m, 180.0, 2.1, 4, 2.2)
    banded(m, 0, 0, 205.0, 234.0, 0.8, 4, seg=8)
    m.frustum("steel", 0, 0, 0.5, 0.0, 234.0, RHE_H, seg=6)
    # the light clock on the shaft (Horst H. Baumann): not modelled as art, only as a few warm lights
    for k in range(6):
        LIGHTS.setdefault(RHE_ID, []).append(("warm", 0.0, round(60.0 + 16.0 * k, 2), 3.7))
    beacon(RHE_ID, m, 0.0, 170.0, 0.0)
    beacon(RHE_ID, m, 0.0, 234.0, 0.0)
    beacon(RHE_ID, m, 0.0, RHE_H - 1.0, 0.0)


# ---- Heinrich-Hertz-Turm, Hamburg ------------------------------------------
HHT_ID, HHT_H = "heinrich-hertz-turm", 279.2


def hht_real(m):
    # Wikipedia: 279.2 m, a concrete shaft 204 m, a lattice mast 45 m and a three-segment cylinder of about 30 m,
    # a two-storey platform with the revolving restaurant at 128 m, an operating platform at 150 m, six small open
    # platforms above; the radii are from memory
    shaft(m, [(0.0, 9.0), (8.0, 6.8), (120.0, 4.6), (204.0, 3.3)])
    m.frustum("concrete_light", 0, 0, 4.6, 14.5, 120.0, 124.0, seg=16)                # the platform is 29.1 m across (OSM part)
    drum(m, 124.0, 132.0, 14.5, 125.0, 131.0)
    m.frustum("concrete_dark", 0, 0, 15.0, 15.0, 132.0, 133.0, seg=16)
    m.frustum("concrete_light", 0, 0, 14.5, 5.2, 133.0, 137.0, seg=16)
    m.frustum("concrete", 0, 0, 7.4, 7.4, 144.0, 152.0, seg=16)                       # the operating platform
    m.frustum("concrete_dark", 0, 0, 8.4, 8.4, 152.0, 153.0, seg=16)
    m.frustum("concrete_light", 0, 0, 7.4, 4.4, 140.0, 144.0, seg=16)
    for k in range(6):                                                                # the open platforms
        y = 160.0 + 8.0 * k
        m.frustum("concrete_dark", 0, 0, 6.2, 6.2, y, y + 1.0, seg=12)
        dishes(m, y + 1.0, 4.6, 3, 1.6, start=0.5 + k)
    m.frustum("steel", 0, 0, 4.0, 2.4, 204.0, 249.0, seg=8)                            # the lattice mast
    banded(m, 0, 0, 249.0, 279.2 - 6.0, 1.0, 3, seg=8)                                 # the cylinder
    m.frustum("steel", 0, 0, 0.6, 0.0, 279.2 - 6.0, HHT_H, seg=6)
    beacon(HHT_ID, m, 0.0, 204.0, 0.0)
    beacon(HHT_ID, m, 0.0, 249.0, 0.0)
    beacon(HHT_ID, m, 0.0, HHT_H - 1.0, 0.0)


# ---- Fernsehturm Stuttgart --------------------------------------------------
STU_ID, STU_H = "fernsehturm-stuttgart", 216.61


def stu_real(m):
    # Wikipedia: 216.61 m, the first television tower of reinforced concrete (1956); the basket 15 m across at most,
    # its two decks at 150 and 153.5 m; the foundation 27 m across; the shaft's radii and the rest from memory
    shaft(m, [(0.0, 5.55), (6.0, 3.9), (140.0, 2.7)])
    m.frustum("concrete_light", 0, 0, 2.7, 7.5, 140.0, 148.0, seg=16)
    drum(m, 148.0, 152.0, 7.5, 148.6, 151.4)                                          # the lower deck at 150 m
    m.frustum("concrete_dark", 0, 0, 7.55, 7.55, 152.0, 153.0, seg=16)
    drum(m, 153.0, 156.0, 7.0, 153.5, 155.6)                                          # the upper deck at 153.5 m
    m.frustum("concrete_light", 0, 0, 7.0, 3.0, 156.0, 164.0, seg=16)
    m.frustum("concrete_light", 0, 0, 3.0, 2.4, 164.0, 175.0, seg=12)
    m.frustum("steel", 0, 0, 2.4, 1.2, 175.0, 195.0, seg=10)
    dishes(m, 168.0, 2.5, 3, 1.8)
    banded(m, 0, 0, 195.0, 210.0, 0.7, 3, seg=8)
    m.frustum("steel", 0, 0, 0.4, 0.0, 210.0, STU_H, seg=6)
    beacon(STU_ID, m, 0.0, 164.0, 0.0)
    beacon(STU_ID, m, 0.0, 195.0, 0.0)
    beacon(STU_ID, m, 0.0, STU_H - 1.0, 0.0)


OLT_OSM = (48.1744185, 11.5537557)   # the middle of the rectangle round way 164084344 (the 28 m base building)
EUR_OSM = (50.1353244, 8.6546342)    # way 673138931 (the base building, 56 m across)
RHE_OSM = (51.2179516, 6.76165)     # way 161648930 (38 m across)
HHT_OSM = (53.5631307, 9.9758122)   # node 2720636699, which the parts of way 248543788 centre on
STU_OSM = (48.7557595, 9.1901682)    # way 203951586 (the shaft's foot, 11.1 m across)
OLT_OSMID, EUR_OSMID, RHE_OSMID, HHT_OSMID, STU_OSMID = "way/164084344", "way/673138931", "way/161648930", "node/2720636699", "way/203951586"

tower_asset(
    OLT_ID, "Olympic Tower",
    "Munich's television tower in the Olympic Park, built for the 1972 games: a slim concrete shaft carrying a head with a "
    "revolving restaurant, a viewing platform at 190 m and a steel mast to 291 m. It broadcasts FM and digital radio and "
    "digital TV to Bavaria's capital and carries link dishes.",
    "Olympiaturm", OLT_OSM, OLT_OSMID, 0.0, olt_real,
    dict(antenna_height_m=285.0, tv_range_km=65.0, tv_channels=7, radio_range_km=75.0, radio_stations=7),
    attraction(3000, 9, 24, 8, stay=60), 40, 5)

tower_asset(
    EUR_ID, "Europaturm Frankfurt",
    "Frankfurt's telecommunications tower, 1979, nicknamed the Ginnheimer Spargel: a concrete shaft 295 m high with a "
    "stack of platforms that once held a revolving restaurant, and a steel antenna to 337.5 m, the tallest structure in "
    "Germany by its roof. It broadcasts digital TV and is closed to visitors.",
    "Europaturm", EUR_OSM, EUR_OSMID, 0.0, eur_real,
    dict(antenna_height_m=330.0, tv_range_km=70.0, tv_erp_kw=100.0, tv_channels=4),
    NOT_OPEN, 30, 5)

tower_asset(
    RHE_ID, "Rhine Tower",
    "Duesseldorf's television tower on the Rhine harbour, 1982: a slender concrete shaft with a pod holding the viewing "
    "floor and the revolving restaurant at 168 m, and an aerial to 240.5 m, with the light clock of the artist Horst H. "
    "Baumann down its shaft. It carries FM, TV and directional radio transmitters.",
    "Rheinturm", RHE_OSM, RHE_OSMID, 0.0, rhe_real,
    dict(antenna_height_m=235.0, tv_range_km=60.0, tv_channels=2, radio_range_km=70.0, radio_stations=10),
    attraction(2000, 10, 23.5, 9, stay=60), 25, 4)

tower_asset(
    HHT_ID, "Heinrich Hertz Tower",
    "Hamburg's telecommunications tower, 1968: a concrete shaft 204 m high with a revolving-restaurant platform at 128 m "
    "(closed for good), an operating platform at 150 m and small open platforms for microwave link antennas, a lattice mast "
    "and a cylinder carrying it to 279.2 m. It is closed to visitors.",
    "Heinrich-Hertz-Turm", HHT_OSM, HHT_OSMID, 0.0, hht_real,
    dict(antenna_height_m=272.0, tv_range_km=70.0, tv_channels=3, radio_range_km=75.0, radio_stations=10, mobile_range_km=6.0, mobile_operators=3),
    NOT_OPEN, 30, 5)

tower_asset(
    STU_ID, "Stuttgart Television Tower",
    "The world's first television tower of reinforced concrete, 1956, in the hills above Stuttgart: a slim shaft carrying "
    "a basket 15 m across with its two viewing decks at 150 and 153.5 m and a steel antenna to 216.6 m. It broadcasts "
    "FM radio.",
    "Fernsehturm Stuttgart", STU_OSM, STU_OSMID, 0.0, stu_real,
    dict(antenna_height_m=210.0, radio_range_km=60.0, radio_stations=6),
    attraction(1500, 10, 22, 9, stay=60), 15, 3)

# =============================================================================
# Commerzbank Tower, Frankfurt
# =============================================================================

COM_ID = "commerzbank-tower"
COM_ROOF, COM_H = 258.7, 300.1        # Wikipedia: roof, and the tip of the antenna
COM_RC = 26.7                         # the three corner cores stand on a circle of this radius
COM_CORE_R = 7.6                      # and are this wide; with the wings flush to them the outline is 55 m deep, 61 m wide
COM_WING = 14.5                       # depth of the office wings from the outer face (stylised)
COM_OSM = (50.1112314, 8.6743547)      # the middle of the minimal rectangle round way 183060777 (55.7 by 60.5 m)
COM_HEADING = 358.0                   # +Z through the corner that points north (the outline's flat side faces south)
COM_ZOFF = (COM_RC + COM_CORE_R - (COM_RC / 2 + COM_CORE_R)) / 2     # the rectangle's middle, off the triangle's centre


def com_vertex(i, r=COM_RC):
    a = math.radians(120.0 * i)
    return (r * math.sin(a), r * math.cos(a) - COM_ZOFF)


def com_real(m):
    V = [com_vertex(i) for i in range(3)]
    base = 8.0
    poly_prism(m, "concrete", [com_vertex(i, COM_RC + 2.0) for i in range(3)], 0.0, base)    # the podium
    poly_prism(m, "glass", [com_vertex(i, 13.0) for i in range(3)], base, COM_ROOF - 0.5)                  # the atrium
    for i in range(3):
        cx, cz = V[i]
        m.frustum("aluminium", cx, cz, COM_CORE_R, COM_CORE_R, base, COM_ROOF, seg=12)
        m.frustum("concrete_dark", cx, cz, COM_CORE_R + 0.4, COM_CORE_R + 0.4, COM_ROOF, COM_ROOF + 1.2, seg=12)
    # nine groups of floors, 56 floors in all: 7 to a group, the garden four floors high on one side, turning
    # from side to side (Wikipedia: nine garden levels; their order and size here are stylised)
    groups = 9
    gh = (COM_ROOF - base) / groups
    garden = 4 * (gh / 7.0)
    for g in range(groups):
        y0 = base + g * gh
        for side in range(3):
            A, B = V[side], V[(side + 1) % 3]
            mx, mz = (A[0] + B[0]) / 2, (A[1] + B[1]) / 2 + COM_ZOFF
            ln = math.hypot(mx, mz)
            ox, oz = mx / ln, mz / ln                      # outward
            def pt(P, d):
                return (P[0] + ox * COM_CORE_R - ox * d, P[1] + oz * COM_CORE_R - oz * d)
            quad = [pt(A, 0.0), pt(B, 0.0), pt(B, COM_WING), pt(A, COM_WING)]
            if side == g % 3:
                top = y0 + gh - garden
                poly_prism(m, "glass", quad, y0, top)
                tree = [pt(A, 1.5), pt(B, 1.5), pt(B, 6.0), pt(A, 6.0)]
                c = (sum(q[0] for q in tree) / 4, sum(q[1] for q in tree) / 4)
                poly_prism(m, "leaf_light", [(c[0] + (q[0] - c[0]) * 0.8, c[1] + (q[1] - c[1]) * 0.8) for q in tree], top, top + 3.5)
                poly_prism(m, "glass", [pt(A, 6.0), pt(B, 6.0), pt(B, COM_WING), pt(A, COM_WING)], top, y0 + gh)   # the garden's back wall
            else:
                poly_prism(m, "glass", quad, y0, y0 + gh)
            poly_prism(m, "aluminium", quad, y0 + gh - 0.5, y0 + gh)
    # the roof and the antenna, 41.4 m up to the tip at 300.1 m
    poly_prism(m, "concrete_dark", [com_vertex(i, COM_RC + COM_CORE_R - 1.0) for i in range(3)], COM_ROOF - 0.5, COM_ROOF + 0.6)
    ax, az = 0.0, -COM_ZOFF
    m.frustum("steel", ax, az, 1.4, 0.9, COM_ROOF + 0.6, 280.0, seg=8)
    banded(m, ax, az, 280.0, 296.0, 0.6, 4, seg=8)
    m.frustum("steel", ax, az, 0.3, 0.0, 296.0, COM_H, seg=6)
    for i in range(3):
        beacon(COM_ID, m, V[i][0], COM_ROOF + 1.2, V[i][1])
    beacon(COM_ID, m, ax, COM_H - 1.0, az)


COM_LAT, COM_LON = place(COM_ID, com_real, COM_OSM, COM_HEADING)


@landmark(
    COM_ID, "Commerzbank Tower",
    "Frankfurt's Commerzbank headquarters, 1997: a triangular office tower 56 storeys and 259 m high, 300 m with its "
    "antenna, round a glazed atrium with nine sky gardens turning up its sides between the three corner cores.",
    "Commerzbank Tower",
    dict(latitude=COM_LAT, longitude=COM_LON, heading_deg=COM_HEADING, osm="way/183060777"),
    storeys=56, jobs=2500, basement_levels=3, depth_m=14.0)
def commerzbank(m):
    com_real(m)
    finish(m, COM_ID)


# An office tower, closed to visitors.
EXTRA[COM_ID] = NOT_OPEN


# =============================================================================
# Elbphilharmonie, Hamburg
# =============================================================================

ELB_ID = "wave-roof-concert-hall"      # was elbphilharmonie (generic since #917, see generic_landmarks.py)
ELB_H = 108.0                         # Wikipedia: 108 m at the west side; docs/LANDMARKS.md says 110 m
ELB_OSM = (53.5412153, 9.9841044)      # the middle of the minimal rectangle round way 24981342 (83 by 108.5 m)
ELB_HEADING = 266.0                   # the wedge's long axis, bearing 266: +Z to its narrow west tip on the river

ELB_FOOT = [(41.2, -53.4), (40.8, 54.2), (19.7, 54.3), (-41.5, -54.3)]   # the OSM outline in model axes, x then z
ELB_BASE = 37.0                       # the Plaza, on top of the brick warehouse (German Wikipedia: 37 m)


def shrink(pts, k):
    cx, cz = sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts)
    return [(cx + (x - cx) * k, cz + (z - cz) * k) for x, z in pts]


def roof_y(z):
    """A single plane: 110 m at the west tip (+Z), 80 m at the east end, 30 m lower (German Wikipedia)."""
    return 95.0 + 15.0 * z / 54.3


def elb_real(m):
    # RIGHTS: stylised from the published overall dimensions only (docs/LANDMARKS.md marks it with a dagger).
    # The brick base is a plain prism over the outline; above the Plaza the glass body is one straight-edged
    # block under a single sloping plane, with none of the real building's wave-shaped roof, curved glass or
    # its Plaza, concert halls and hotel arrangement.
    poly_prism(m, "brick_brown", ELB_FOOT, 0.0, ELB_BASE)
    for k in range(8):                                                            # the warehouse's rows of slots
        y = 4.0 + 4.0 * k
        poly_prism(m, "concrete_dark", shrink(ELB_FOOT, 1.004), y, y + 0.5)
    poly_prism(m, "concrete_light", shrink(ELB_FOOT, 1.01), ELB_BASE, ELB_BASE + 1.0)
    body = shrink(ELB_FOOT, 0.93)
    y0 = ELB_BASE + 1.0
    pts = [(x, y0, z) for x, z in body] + [(x, roof_y(z), z) for x, z in body]
    n = len(body)
    m.solid("glass", pts, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])
    for y in (46.0, 54.0, 62.0, 70.0, 78.0):                                      # the floors' bands
        poly_prism(m, "aluminium", shrink(ELB_FOOT, 0.935), y, y + 0.5)
    for i in range(n):                                                            # vertical fins on the glass, 6 m apart
        (xa, za), (xb, zb) = body[i], body[(i + 1) % n]
        count = max(1, int(round(math.hypot(xb - xa, zb - za) / 6.0)))
        for k in range(count):
            t = (k + 0.5) / count
            x, z = xa + (xb - xa) * t, za + (zb - za) * t
            m.beam("aluminium", (x, y0, z), (x, roof_y(z), z), 0.4)
    tip_z = 54.0
    beacon(ELB_ID, m, (body[1][0] + body[2][0]) / 2, roof_y(tip_z), tip_z - 1.5)


ELB_LAT, ELB_LON = place(ELB_ID, elb_real, ELB_OSM, ELB_HEADING)


@landmark(
    ELB_ID, "Wave-Roofed Concert Hall",
    "A concert hall on the tip of a harbour quay: a glass body rising from the brick walls of an old warehouse, 110 m at "
    "its west tip over the water, with a public plaza 37 m up. A stylised mass from overall dimensions only, not a replica.",
    None,
    None,   # generic: stands for no real place (it was drawn from the Elbphilharmonie; its place was way/24981342)
    storeys=26, jobs=500, basement_levels=2, depth_m=10.0)
def elbphilharmonie(m):
    elb_real(m)
    finish(m, ELB_ID)


# The Plaza: free until October 2026, EUR 5 from 5 October 2026 (German Wikipedia); about 4.5 million visitors in
# its first year, some 12,000 a day, so the capacity is the Plaza's share; the hours are an estimate.
EXTRA[ELB_ID] = attraction(10000, 9, 24, 5, stay=60)


# =============================================================================
# Neuschwanstein Castle
# =============================================================================

NEU_ID = "schloss-neuschwanstein"
NEU_OSM = (47.5575544, 10.7495322)    # the middle of the minimal rectangle round way 221601969 (159 by 66 m)
NEU_HEADING = 249.0                   # the outline's long axis has bearing 69 (ENE); +Z runs along it towards the Palas, WSW
NEU_U0, NEU_V0 = -8.2, -4.65          # the rectangle's middle in the analysis frame below


def uv(u, v):
    """The analysis frame (u along bearing 69 from the Palas end to the gate, v a right angle clockwise
    from it, both from the outline's centroid) to the model's real axes about the rectangle's middle:
    +Z towards the Palas (-u), +X a right angle clockwise from it (-v)."""
    return (-(v - NEU_V0), -(u - NEU_U0))


def ub(m, mat, u0, u1, v0, v1, y0, y1):
    (xa, za), (xb, zb) = uv(u0, v0), uv(u1, v1)
    m.box(mat, min(xa, xb), max(xa, xb), y0, y1, min(za, zb), max(za, zb))


def uroof(m, mat, u0, u1, v0, v1, y, rise, ridge_along_u=True):
    (xa, za), (xb, zb) = uv(u0, v0), uv(u1, v1)
    m.gable_roof(mat, min(xa, xb), max(xa, xb), min(za, zb), max(za, zb), y, rise, along="z" if ridge_along_u else "x")


def utower(m, mat, roof_mat, u, v, r, h, cone, seg=8):
    x, z = uv(u, v)
    m.frustum(mat, x, z, r, r, 0.0, h, seg=seg)
    m.frustum("trim_white", x, z, r + 0.35, r + 0.35, h, h + 0.7, seg=seg)
    m.frustum(roof_mat, x, z, r + 0.5, 0.0, h + 0.7, h + cone, seg=seg)


def neuschwanstein_real(m):
    white, roof = "trim_white", "slate"
    # The grounds: the lower court (gate to the Ritterhaus) and the upper court, in paving, and the
    # retaining wall along the south edge.
    ub(m, "paving", -46.0, 58.0, -27.0, 26.0, 0.0, 0.4)
    ub(m, "concrete", 0.0, 58.0, 26.0, 27.6, 0.0, 5.0)
    # The Palas (five storeys, on the ridge): the long block, its roof, the west front's gabled bay and corner turrets.
    ub(m, white, -80.0, -46.0, -12.0, 15.0, 0.0, 25.0)
    uroof(m, roof, -80.0, -46.0, -12.0, 15.0, 25.0, 9.0)
    ub(m, white, -85.0, -76.0, -6.0, 9.0, 0.0, 29.0)
    uroof(m, white, -85.0, -76.0, -6.0, 9.0, 29.0, 9.0)
    utower(m, white, roof, -80.0, -12.0, 3.6, 32.0, 14.0)
    utower(m, white, roof, -80.0, 15.0, 3.6, 32.0, 14.0)
    ub(m, white, -62.0, -52.0, -15.5, -12.0, 0.0, 27.0)
    # the stair tower on the north side: 65 m to the top of its spire (Wikipedia: the tallest part of the complex)
    x, z = uv(-57.0, -19.5)
    m.cbox(white, x, z, 7.0, 7.0, 0.0, 51.0)
    m.cbox("concrete_light", x, z, 7.8, 7.8, 51.0, 52.0)
    m.pyramid_roof(roof, x - 3.9, x + 3.9, z - 3.9, z + 3.9, 52.0, 13.0)
    # the Kemenate (the "bower", three storeys) on the south side of the upper court, the Ritterhaus on the north
    ub(m, white, -44.0, -14.0, 8.0, 21.0, 0.0, 19.0)
    uroof(m, roof, -44.0, -14.0, 8.0, 21.0, 19.0, 8.0)
    utower(m, white, roof, -30.0, 21.0, 4.2, 22.0, 12.0)
    ub(m, white, -40.0, -6.0, -28.0, -16.0, 0.0, 19.0)
    uroof(m, roof, -40.0, -6.0, -28.0, -16.0, 19.0, 8.0)
    # the gallery along the north edge to the Square Tower (45 m: Wikipedia) and the gatehouse
    ub(m, white, -6.0, 58.0, -34.0, -27.0, 0.0, 12.0)
    uroof(m, roof, -6.0, 58.0, -34.0, -27.0, 12.0, 4.0)
    x, z = uv(30.0, -30.5)
    m.cbox(white, x, z, 8.0, 8.0, 0.0, 38.0)
    m.cbox("concrete_light", x, z, 8.8, 8.8, 38.0, 39.0)
    m.pyramid_roof(roof, x - 4.4, x + 4.4, z - 4.4, z + 4.4, 39.0, 6.0)
    ub(m, white, 58.0, 70.0, -26.0, -3.0, 0.0, 16.0)
    uroof(m, roof, 58.0, 70.0, -26.0, -3.0, 16.0, 7.0, ridge_along_u=False)
    utower(m, white, roof, 61.0, -26.0, 3.4, 21.0, 11.0)
    utower(m, white, roof, 61.0, -3.0, 3.4, 21.0, 11.0)
    ub(m, "door", 69.5, 70.1, -17.0, -12.0, 0.0, 6.0)


NEU_LAT, NEU_LON = place(NEU_ID, neuschwanstein_real, NEU_OSM, NEU_HEADING)


@landmark(
    NEU_ID, "Neuschwanstein Castle",
    "King Ludwig II's fairy-tale castle above the Pollat gorge near Schwangau, begun in 1869 and never finished: a ridge "
    "of white limestone buildings some 150 m long, the Palas with its five storeys and its stair tower rising to 65 m, the "
    "Ritterhaus and the Kemenate round the upper court, the 45 m Square Tower and the gatehouse. The planned 90 m keep "
    "was never built. Open to visitors on guided tours.",
    "Schloss Neuschwanstein",
    dict(latitude=NEU_LAT, longitude=NEU_LON, heading_deg=NEU_HEADING, osm="way/221601969"),
    storeys=5, jobs=120, basement_levels=0, depth_m=6.0)
def neuschwanstein(m):
    neuschwanstein_real(m)
    finish(m, NEU_ID)


# Guided tours of about 35 minutes, 6,000 visitors a day at the peak (Wikipedia); the ticket (EUR 21, from memory)
# and the hours are estimates.
EXTRA[NEU_ID] = attraction(6000, 9, 18, 21, stay=35, outdoor=True)




# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_germany.py")
    loc = a["location"]
    lines = ["[landmark]"]
    if a["real_name"] is not None:      # a real structure is unique; a generic building (generic_landmarks.py) may be placed again
        lines += ["unique = true", f"real_name = {quote(a['real_name'])}"]
    lines += generic_landmarks.former_lines(a["id"]) + release_hold.hold_lines(a["id"]) + [""]
    if loc is not None:       # a generic landmark (generic_landmarks.py) stands for no real place
        lines += [
            "[location]",
            f"latitude = {coord(loc['latitude'])}",
            f"longitude = {coord(loc['longitude'])}",
        ]
        if "heading_deg" in loc:
            lines.append(f"heading_deg = {num(loc['heading_deg'])}")
        if "elevation_m" in loc:
            lines.append(f"elevation_m = {num(loc['elevation_m'])}")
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
        text = f.read().replace("europe_city.py", "landmarks_germany.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
