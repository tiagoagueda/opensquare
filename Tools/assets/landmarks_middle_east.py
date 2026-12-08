#!/usr/bin/env python3
"""Generates the base game's landmarks of the Middle East.

    python3 Tools/assets/landmarks_middle_east.py [--list]

core.landmarks-middle-east: unique landmarks that stand for real structures in the Middle East (outside Iran, which has a
pack of its own, core.landmarks-ir), each placeable once per map ([landmark] unique) and carrying its real-world position
([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location
and broadcasting", and docs/LANDMARKS_WORLD.md for the list (entries 205 and 207). One pack for the region, one generator,
built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never
traced from drawings or photographs.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Figures and where they come from (Wikidata through its query service, OpenStreetMap through its API, both read on 8 December
2026; everything "stylised" or "estimated" is not in a source):

- Burj Khalifa, Dubai (2010, Adrian Smith and others; rights: see below). Wikidata Q12495: 828 m (it also gives 829.8 m, and
  584.5 m, the top floor), opened 4 January 2010. OSM way 446646206 (the building's outline, 158 by 148 m with its podium;
  163 levels, maxheight 828, operator Emaar Properties, tourism=attraction) and its building parts, which give the tower's
  shape: three wings round a middle, at bearings 65.4, 186.1 and 305.4 degrees, each stepping back five times, in turn
  round the three (the tiers' reach from the middle and heights are in BURJ_WINGS: 35 m for all three, then 70 to 520 m);
  the middle carries on to 580 m (parts 18.8 m from it), 645 m (15.5 m) and 700 m (11.6 m), 710 m, and the spire, about 5 m
  from the middle at 720 to 760 m, to 828 m; the podium, 15 m, reaches 91 to 95 m along the wings. The spire's foot is the
  origin before the recentring; heading 0, drawn in real axes (x east, z north) and mirrored for the game (the plan is not
  symmetric). Stylised: each tier as a tapering trapezoid (a straight fit to the parts' widths, 31.5 m at the middle less
  0.24 m a metre out) ending in a four-faced point for its rounded end, the podium's wings as six-sided points, the
  middle as stacked hexagons (the parts between the wings at 545 to 580 m drawn as one), the spire as two octagonal cones,
  the glazing and the silver bands. Estimated:
  the aviation lights, the jobs, the [attraction]'s hours, ticket and capacity. RIGHTS: Smith and the other designers are
  alive; the model keeps the published heights and the OSM parts' layout, plain glass and silver, not a replica; the owner
  must do the rights check before release.
- Sheikh Zayed Grand Mosque, Abu Dhabi (2007, Yusef Abdelki; rights: see below). Wikidata Q695604: opened 2007, no height, so the heights are OSM's.
  OSM relation 1635169 (the building, height 33, an outline 241.7 by 183.8 m whose long axis bears 77.5 degrees, round the
  courtyard way 391867879, 147 by 119 m), the building parts tagged building:part=dome (42: the main dome 37.7 m across and
  85 m high over the prayer hall, two of 26 m to 65 m, five of 13 to 16 m to 50 m, 34 of 10 m to 43 m along the arcades)
  and four minarets (man_made=tower, tower:type=minaret), 9 m square and 104 m high, at the courtyard's corners. Drawn in
  real axes about the OSM centre of the relation (24.4124407, 54.474993), +Z along the long axis from the prayer hall to the
  entrance (bearing 77.5), and mirrored for the game; the outline is drawn as eleven blocks of the OSM corners, all 33 m (the
  relation's height: the arcades too, which the 43 m domes on them agree with). Stylised and estimated: the domes' drums
  and their height (1.15 times the radius), the minarets' stages and balconies, the arches on the courtyard's faces, the
  pool, the aviation lights. [attraction]: free; the hours and capacity are estimates. RIGHTS: Abdelki is alive; the model
  keeps the OSM outline, heights and dome layout, plain white, not a replica; the owner must do the rights check before
  release.
- Not built yet: the region's other entries in docs/LANDMARKS_WORLD.md (206, 208 to 211, 215 to 222).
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
SCRIPT = "Tools/assets/landmarks_middle_east.py"

PACK_ID = "core.landmarks-middle-east"
PACK = dict(
    name="Landmarks of the Middle East",
    description="Unique landmarks of the Middle East at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the Middle East, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

RIGHTS_NOTE = "The model is a stylised mass from the published overall dimensions, not a replica."

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def coord(v):
    """Degrees to the 7th decimal (about a centimetre), as OSM keeps them."""
    return repr(round(v, 7))


def rows(points):
    """A TOML list of number rows."""
    return "[" + ", ".join("[" + ", ".join(num(v) for v in p) + "]" for p in points) + "]"


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
        return fn
    return wrap


def beacon(light_id, m, x, y, z):
    """An aviation obstruction light: a red box and its flashing point."""
    m.cbox("beacon_red", x, z, 1.0, 1.0, y, y + 1.0)
    LIGHTS.setdefault(light_id, []).append(("beacon", round(x, 2) + 0.0, round(y + 0.5, 2), round(z, 2) + 0.0))


def attraction(asset_id, capacity, open_h, close_h, ticket, stay, outdoor, note):
    """The [attraction] table (docs/ASSETS.md, Roles), kind landmark; ticket 0 is free."""
    lines = [f"# {note}", "[attraction]", 'kind = "landmark"', 'points = "auto"', f"capacity = {capacity}",
             f"open = {num(open_h)}", f"close = {num(close_h)}", 'days = "daily"']
    if ticket:
        lines.append(f"ticket = {num(ticket)}")
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
    EXTRA[asset_id] = EXTRA.get(asset_id, "") + "\n".join(lines) + "\n"


# ---- places on the globe and the game's axes ---------------------------------------------------------------------

def move(lat, lon, east, north):
    """The point east and north metres from (lat, lon), by the map importer's projection."""
    return lat + north / PER_DEGREE, lon + east / (PER_DEGREE * math.cos(math.radians(lat)))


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
    """The location of the finished model's origin: the point (lat, lon) the model was drawn about, moved by the shift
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
    return move(lat, lon, east, north)


# ---- shapes -------------------------------------------------------------------------------------------------------

def ngon(m, mat, n, r0, r1, y0, y1, phase=0.0):
    """A prism or frustum of n sides about the Y axis, a corner at bearing `phase` (degrees clockwise from +Z, real axes);
    r0 and r1 are the corners' radii at y0 and y1."""
    def ring(r, y):
        return [(r * math.sin(math.radians(phase + 360.0 * k / n)), y, r * math.cos(math.radians(phase + 360.0 * k / n)))
                for k in range(n)]
    p = ring(r0, y0) + ring(r1, y1)
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)]
    m.solid(mat, p, faces)


def prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


# =============================================================================
# Burj Khalifa, Dubai (rights: model stylised from published overall dimensions only)
# =============================================================================

BURJ_ID = "burj-khalifa"
BURJ_H = 828.0
BURJ_LAT, BURJ_LON = 25.1972195, 55.2741554      # the spire's foot (OSM part way 137147715), the middle of the Y
# The three wings: their bearing and their tiers (reach from the middle in metres, height), from the OSM parts.
BURJ_WINGS = [
    (65.4, [(63.3, 35.0), (52.9, 105.0), (43.8, 200.0), (35.4, 315.0), (26.2, 460.0)]),
    (186.1, [(62.5, 35.0), (52.1, 130.0), (43.0, 235.0), (34.6, 360.0), (25.4, 520.0)]),
    (305.4, [(62.7, 35.0), (52.3, 70.0), (43.2, 160.0), (34.8, 270.0), (25.6, 405.0)]),
]
# The middle above the wings, stylised as stacked hexagons and octagons: (corner radius, from, to, sides, phase).
BURJ_CORE = [(18.8, 0.0, 580.0, 6, 5.6), (15.5, 580.0, 645.0, 6, 65.4), (11.6, 645.0, 700.0, 6, 5.6), (9.3, 700.0, 710.0, 8, 0.0)]
BURJ_SPIRE = (710.0, 5.0)                          # the spire's foot and its corner radius (the OSM parts at 720 to 760 m)
# The podium, 15 m: along each wing to a point at its end (bearing, from, shoulder, tip: 15.5 m each side to the shoulder,
# then to the tip), and the shorter pieces between the wings (bearing, from, to, half width).
BURJ_PODIUM_WINGS = [(65.4, 19.1, 68.0, 91.6), (186.1, 18.0, 72.0, 95.1), (305.4, 18.5, 67.5, 90.8)]
BURJ_PODIUM_BETWEEN = [(5.6, 17.3, 37.6, 15.8), (125.2, 17.0, 37.2, 15.8), (244.5, 17.1, 37.6, 15.8)]


def wing_width(a):
    """A wing's width at a metres from the middle: a straight fit to the OSM parts (18.3 m at 55 m, 28 m at 18.6 m)."""
    return 31.5 - 0.24 * a


def along(bearing, a, side):
    """The point a metres out along a bearing and side metres to its right, in real axes (x east, z north)."""
    b = math.radians(bearing)
    return (a * math.sin(b) + side * math.cos(b), a * math.cos(b) - side * math.sin(b))


def burj_real(m):
    # The podium.
    for bearing, a0, a1, a2 in BURJ_PODIUM_WINGS:
        prism(m, "concrete_light", [along(bearing, a0, -15.5), along(bearing, a1, -13.5), along(bearing, a2, -2.5),
                                    along(bearing, a2, 2.5), along(bearing, a1, 13.5), along(bearing, a0, 15.5)], 0.0, 15.0)
    for bearing, a0, a1, hw in BURJ_PODIUM_BETWEEN:
        prism(m, "concrete_light", [along(bearing, a0, -hw), along(bearing, a1, -hw), along(bearing, a1, hw), along(bearing, a0, hw)],
              0.0, 15.0)
        prism(m, "glass", [along(bearing, a0, -hw - 0.1), along(bearing, a1 + 0.1, -hw - 0.1), along(bearing, a1 + 0.1, hw + 0.1),
                           along(bearing, a0, hw + 0.1)], 2.0, 12.0)
    # The wings: each tier from the next tier's reach (or the middle) out to its own, from the ground to its height, its end
    # a rounded point (a nose of four faces) as the parts' ends are.
    for bearing, tiers in BURJ_WINGS:
        for k, (a1, h) in enumerate(tiers):
            a0 = tiers[k + 1][0] if k + 1 < len(tiers) else 12.0
            w0, w1 = wing_width(a0) / 2, wing_width(a1) / 2
            n = 0.8 * w1
            body = [along(bearing, a0, -w0), along(bearing, a1 - n, -w1), along(bearing, a1 - n, w1), along(bearing, a0, w0)]
            nose = [along(bearing, a1 - n, -w1), along(bearing, a1 - 0.35 * n, -0.7 * w1), along(bearing, a1, -0.25 * w1),
                    along(bearing, a1, 0.25 * w1), along(bearing, a1 - 0.35 * n, 0.7 * w1), along(bearing, a1 - n, w1)]
            for pts in (body, nose):
                prism(m, "glass", pts, 0.0, h)
                prism(m, "paint_silver", pts, h, h + 1.5)          # the tier's top, a silver band
    # The middle, then the spire.
    for r, y0, y1, sides, phase in BURJ_CORE:
        ngon(m, "glass", sides, r, r, y0, y1, phase)
        ngon(m, "paint_silver", sides, r + 0.2, r + 0.2, y1 - 1.5, y1, phase)
    y0, r = BURJ_SPIRE
    ngon(m, "paint_silver", 8, r, r * 0.6, y0, 760.0, 0.0)
    ngon(m, "steel", 8, r * 0.6, 0.6, 760.0, BURJ_H, 0.0)
    for y in (579.0, 709.0):
        beacon(BURJ_ID, m, 0.0, y, r + 4.0)
    beacon(BURJ_ID, m, 0.0, BURJ_H - 1.0, 0.0)


def burj(m):
    burj_real(m)
    finish(m, BURJ_ID)


BURJ_LAT2, BURJ_LON2 = origin_at(burj, BURJ_ID, BURJ_LAT, BURJ_LON, 0.0)


@landmark(
    BURJ_ID, "Burj Khalifa",
    "Dubai's skyscraper, opened in 2010: 828 m to the tip of its spire, 163 storeys of glass and steel over a Y-shaped plan, "
    "its three wings stepping back in turn as it rises, round a middle that carries on into the spire. Homes, a hotel, offices "
    "and observation decks. " + RIGHTS_NOTE,
    "Burj Khalifa",
    dict(latitude=BURJ_LAT2, longitude=BURJ_LON2, heading_deg=0.0, osm="way/446646206"),
    storeys=163, jobs=3000, basement_levels=2, depth_m=12.0)
def burj_khalifa(m):
    burj(m)


attraction(BURJ_ID, 15000, 9, 23, 45, 90, False, "OSM: tourism=attraction; the hours, ticket and capacity are estimates.")


# =============================================================================
# Sheikh Zayed Grand Mosque, Abu Dhabi (rights: model stylised from published overall dimensions only)
# =============================================================================

ZAYED_ID = "sheikh-zayed-grand-mosque"
ZAYED_LAT, ZAYED_LON, ZAYED_HEADING = 24.4124407, 54.474993, 77.5
ZAYED_ROOF = 33.0                                  # the building's height (OSM)
ZAYED_MINARET = 104.0                              # each minaret (OSM)
# The building's outline in pieces (x0, x1, z0, z1): real axes, +Z along the long axis (bearing 77.5), +X to its right.
ZAYED_BLOCKS = [
    (-83.0, 90.5, -113.8, -26.0),          # the prayer hall and its portico
    (-83.0, -71.3, -26.0, 93.0),           # the arcade on the left of the courtyard
    (76.0, 90.5, -26.0, 93.0),             # the arcade on the right
    (-83.0, 90.5, 93.0, 105.7),            # the front range
    (-91.0, -67.8, 87.9, 111.8),           # its corner blocks
    (69.0, 92.0, 87.5, 111.8),
    (-22.1, 24.9, 105.7, 111.5),           # the entrance
    (-91.0, -83.0, -95.8, -73.3),          # the prayer hall's side wings
    (90.5, 92.7, -96.7, -74.4),
    (-35.3, 39.0, -115.6, -113.8),         # the qibla wall and its projection
    (-9.4, 13.7, -127.4, -115.6),
]
ZAYED_COURT = (-71.3, 76.0, -26.0, 93.0)
# The domes: (x, z, diameter, top), from the OSM building parts (building:part=dome).
ZAYED_DOMES = [
    (1.7, -85.8, 37.7, 85.0), (-46.6, -82.6, 26.0, 65.0), (46.0, -81.5, 25.9, 65.0), (1.3, -116.4, 14.2, 50.0),
    (-80.6, -84.1, 14.2, 50.0), (80.2, -83.5, 14.2, 50.0), (0.2, -41.4, 16.0, 50.0), (-0.5, 101.7, 13.3, 50.0),
    (81.3, -104.1, 10.1, 43.0), (-75.3, -103.6, 10.1, 43.0), (-76.4, -66.5, 10.1, 43.0), (81.5, -65.4, 10.1, 43.0),
    (-76.6, -49.5, 10.1, 43.0), (81.3, -49.5, 10.1, 43.0), (82.0, -34.7, 10.1, 43.0), (61.4, -34.5, 10.1, 43.0),
    (45.8, -34.3, 10.1, 43.0), (31.2, -33.9, 10.1, 43.0), (-47.4, -33.7, 10.1, 43.0), (-31.6, -33.7, 10.1, 43.0),
    (-76.7, -33.5, 10.1, 43.0), (-61.9, -33.3, 10.1, 43.0), (-76.9, -15.7, 10.1, 43.0), (81.9, -15.4, 10.1, 43.0),
    (81.9, 0.3, 10.1, 43.0), (-77.2, 1.6, 10.1, 43.0), (82.1, 17.5, 10.1, 43.0), (-77.0, 19.3, 10.1, 43.0),
    (82.1, 35.8, 10.1, 43.0), (-76.9, 35.9, 10.1, 43.0), (82.6, 52.1, 10.1, 43.0), (-77.2, 53.5, 10.1, 43.0),
    (82.5, 68.1, 10.1, 43.0), (-76.9, 70.0, 10.1, 43.0), (83.0, 82.8, 10.1, 43.0), (-76.7, 83.9, 10.1, 43.0),
    (-31.7, 99.4, 10.1, 43.0), (59.8, 99.4, 10.1, 43.0), (45.8, 99.5, 10.1, 43.0), (-61.4, 99.7, 10.1, 43.0),
    (29.4, 99.8, 10.1, 43.0), (-46.7, 99.9, 10.1, 43.0),
]
# The four minarets at the courtyard's corners: (x, z, side), from the OSM ways (man_made=tower, tower:type=minaret).
ZAYED_MINARETS = [(75.4, -26.9, 9.1), (-70.1, -25.2, 9.1), (75.9, 92.5, 8.9), (-69.7, 92.9, 9.2)]


def zayed_dome(m, x, z, d, top):
    r = d / 2
    ry = min(1.15 * r, top - ZAYED_ROOF - 1.0)
    seg = 24 if d > 20 else 12
    m.frustum("paint_white", x, z, r, r, ZAYED_ROOF, top - ry, seg=seg)
    m.ellipsoid("paint_white", x, top - ry, z, r, ry, r, seg=seg, rings=8 if d > 20 else 5)
    m.frustum("trim_white", x, z, r + 0.3, r + 0.3, top - ry - 0.8, top - ry, seg=seg)


def zayed_minaret(m, x, z, side):
    """Stylised: a square base to the roof, then two octagonal stages with balconies, a lantern and a dome."""
    m.cbox("paint_white", x, z, side, side, 0.0, ZAYED_ROOF)
    m.cbox("trim_white", x, z, side + 0.6, side + 0.6, ZAYED_ROOF, ZAYED_ROOF + 1.2)
    for r0, r1, y0, y1, ball in ((4.0, 3.6, ZAYED_ROOF + 1.2, 66.0, 5.0), (3.4, 3.1, 67.2, 86.0, 4.4)):
        m.frustum("paint_white", x, z, r0, r1, y0, y1, seg=8)
        m.frustum("trim_white", x, z, ball, ball, y1, y1 + 1.2, seg=8)
    m.frustum("glass", x, z, 2.8, 2.8, 87.2, 94.5, seg=8)
    m.frustum("trim_white", x, z, 3.2, 3.2, 94.5, 95.5, seg=8)
    m.ellipsoid("yellow_paint", x, 95.5, z, 3.0, 4.0, 3.0, seg=8, rings=4)
    m.frustum("yellow_paint", x, z, 0.5, 0.0, 99.5, ZAYED_MINARET, seg=6)


def zayed_real(m):
    x0, x1, z0, z1 = ZAYED_COURT
    m.box("paving", x0, x1, 0.0, 0.3, z0, z1)
    m.box("water", x0 + 4.0, x1 - 4.0, 0.3, 0.35, z0 + 4.0, z0 + 6.0)
    for bx0, bx1, bz0, bz1 in ZAYED_BLOCKS:
        m.box("paint_white", bx0, bx1, 0.0, ZAYED_ROOF, bz0, bz1)
        m.box("trim_white", bx0 - 0.2, bx1 + 0.2, ZAYED_ROOF - 1.0, ZAYED_ROOF, bz0 - 0.2, bz1 + 0.2)
    # The arcades' arches, on the faces towards the courtyard: tall dark openings, one under each dome.
    for xa, xb in ((-71.3, -71.2), (75.9, 76.0)):
        for k in range(7):
            z = -9.0 + 16.5 * k
            m.box("window", xa, xb, 1.0, 18.0, z - 5.0, z + 5.0)
    for k in range(-4, 5):
        x = 2.4 + 15.8 * k
        m.box("window", x - 5.0, x + 5.0, 1.0, 18.0, 92.9, 93.0)
        m.box("window", x - 5.0, x + 5.0, 1.0, 18.0, -26.0, -25.9)
    m.box("window", -9.0, 9.0, 1.0, 24.0, 111.5, 111.6)                # the entrance's great arch
    for x, z, d, top in ZAYED_DOMES:
        zayed_dome(m, x, z, d, top)
    for x, z, side in ZAYED_MINARETS:
        zayed_minaret(m, x, z, side)
        beacon(ZAYED_ID, m, x, ZAYED_MINARET - 4.0, z + 0.6)


def zayed(m):
    zayed_real(m)
    finish(m, ZAYED_ID)


ZAYED_LAT2, ZAYED_LON2 = origin_at(zayed, ZAYED_ID, ZAYED_LAT, ZAYED_LON, ZAYED_HEADING)


@landmark(
    ZAYED_ID, "Sheikh Zayed Grand Mosque",
    "Abu Dhabi's great mosque, finished in 2007 (Yusef Abdelki): a white building 242 by 184 m round a paved courtyard, "
    "its prayer hall under a main dome 85 m high among dozens of smaller domes, with a minaret 104 m high at each corner of the "
    "courtyard. Open to visitors. " + RIGHTS_NOTE,
    "Sheikh Zayed Grand Mosque",
    dict(latitude=ZAYED_LAT2, longitude=ZAYED_LON2, heading_deg=ZAYED_HEADING, osm="relation/1635169"),
    storeys=2, jobs=300, basement_levels=1, depth_m=6.0)
def sheikh_zayed_grand_mosque(m):
    zayed(m)


attraction(ZAYED_ID, 40000, 9, 22, 0, 90, False, "OSM: tourism=attraction; free (an estimate); the hours and capacity are estimates.")


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, SCRIPT)
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
        f"heading_deg = {num(loc['heading_deg'])}",
        f"osm = {quote(loc['osm'])}",
        "",
    ]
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
        text = f.read().replace("europe_city.py", "landmarks_middle_east.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
