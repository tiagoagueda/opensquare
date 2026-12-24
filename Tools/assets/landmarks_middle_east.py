#!/usr/bin/env python3
"""Generates the base game's landmarks of the Middle East.

    python3 Tools/assets/landmarks_middle_east.py [--list]

core.landmarks-middle-east: unique landmarks that stand for real structures in the Middle East (outside Iran, which has a
pack of its own, core.landmarks-ir), each placeable once per map ([landmark] unique) and carrying its real-world position
([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location
and broadcasting", and docs/LANDMARKS_WORLD.md for the list (entries 205, 207, 211, 216 and 221). One pack for the region, one generator,
built as landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never
traced from drawings or photographs.

Names: the romanised English names (the Arabic ones come later as the assets' own translations, issue #821).

Figures and where they come from (Wikidata through its query service, OpenStreetMap through its API, both read on 8 December
2026, for entries 211, 216 and 221 on 23 December 2026; everything "stylised" or "estimated" is not in a source):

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
- Masmak Fort, Riyadh (1865, finished 1895). OSM way 1385940120 (building=yes, historic=castle, tourism=museum, start_date 1895,
  wikidata Q751987): the outline, 53.8 by 69.8 m with its four round corner towers, 5.2 to 7.4 m across, and the slightly skewed walls
  between them; no height there or on Wikidata. The towers' 18 m and the west gate's door, 3.6 by 2.65 m, are en.wikipedia's ("Al Masmak
  Palace"). Estimated: the walls' height (8.2 m to the parapet), the gate's place in the middle of the west wall, the rooms,
  courtyards and the square tower inside, the hours and capacity. Stylised: the vents, merlons, spouts and the towers' galleries.
- Dome of the Rock, Jerusalem (691). Wikidata Q172077: no height. OSM way 4709536: the octagon, 49.2 m across its sides, height 17 with a roof
  of 6 m (so walls of 11 m), start_date 691; its part way 291836699: the dome, 23.9 m across, height 34, roof 14 m of it. The front is the
  south side (171.7 degrees). Not drawn: the raised court and its stairs; only the building's own two steps. Estimated: the low
  roof's rise behind the parapet, the four porches (3.7 m out from the walls with their steps, not in OSM's outline), the finial (to 37.5 m), the hours
  and capacity. Stylised: the marble and tile panels, the inscription's band as plain dashes.
- Temple of Bacchus, Baalbek (2nd century), the ruin as it stands. Wikidata Q1991217: 31 m high (taken here at the top of the back wall's gable).
  OSM way 244881407 (historic=ruins): 58.3 by 34.8 m, drawn as the podium. en.wikipedia: 66 m long (the podium and the
  steps here), eight columns by fifteen, 42 in all, nineteen upright and one leaning on the wall, 19 m high; no roof. A photograph's caption of 1890
  (athenapub.com) says most of the north side's stand and few of the south's. Estimated: which nineteen stand (nine on the north, three
  more on the west, four on the south, three at the front), the podium's height (5 m), the entablature's (3 m), the cella's plan and the broken
  tops of its walls, the steps, the hours, ticket and capacity. The medieval tower on the steps' south side is not built.
- Not built yet: the region's other entries in docs/LANDMARKS_WORLD.md (206, 208 to 210, 215, 217 to 220 and 222).
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import Kit, coord  # noqa: E402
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
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
        return fn
    return wrap


def attraction(asset_id, capacity, open_h, close_h, ticket, stay, outdoor, note):
    """The [attraction] table (docs/ASSETS.md, Roles), kind landmark; ticket 0 is free."""
    lines = [f"# {note}", "[attraction]", 'kind = "landmark"', 'points = "auto"', f"capacity = {capacity}",
             f"open = {num(open_h)}", f"close = {num(close_h)}", 'days = "daily"']
    if ticket:
        lines.append(f"ticket = {num(ticket)}")
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
    EXTRA[asset_id] = EXTRA.get(asset_id, "") + "\n".join(lines) + "\n"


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


# ---- shapes of the old stone and mud buildings ---------------------------------------------------------------------

def clean(v):
    return round(v, 4) + 0.0


def rot(cx, cz, bearing_deg, x, z):
    """The point (x, z) of a frame whose +Z points along the bearing (degrees clockwise from +Z), its origin at (cx, cz)."""
    a = math.radians(bearing_deg)
    return (clean(cx + x * math.cos(a) + z * math.sin(a)), clean(cz - x * math.sin(a) + z * math.cos(a)))


def obox(m, mat, cx, cz, bearing_deg, x0, x1, y0, y1, z0, z1):
    """A box in a frame turned to the bearing about (cx, cz)."""
    prism(m, mat, [rot(cx, cz, bearing_deg, x, z) for x, z in ((x0, z0), (x1, z0), (x1, z1), (x0, z1))], y0, y1)


def panel(m, mat, cx, cz, bearing_deg, pts, z0, z1):
    """An upright convex polygon (x, y corners in order) from z0 to z1 in a frame turned to the bearing about (cx, cz)."""
    n = len(pts)
    p = []
    for z in (z0, z1):
        for x, y in pts:
            a, b = rot(cx, cz, bearing_deg, x, z)
            p.append((a, y, b))
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def arch(x, hw, y0, spring, rise, steps=8):
    """The outline of a round-headed (or, with rise over hw, taller-headed) opening, for panel()."""
    return [(x - hw, y0), (x + hw, y0)] + [(x + hw * math.cos(math.pi * k / steps), spring + rise * math.sin(math.pi * k / steps))
                                          for k in range(steps + 1)]


def lathe(m, profile, seg, cx=0.0, cz=0.0):
    """A surface of revolution without inner caps: profile [(r, y, material of the band up to the next point)], going up the outside."""
    ring = [(math.sin(2 * math.pi * (k + 0.5) / seg), math.cos(2 * math.pi * (k + 0.5) / seg)) for k in range(seg)]
    for (r0, y0, mat), (r1, y1, _) in zip(profile, profile[1:]):
        for k in range(seg):
            (s0, c0), (s1, c1) = ring[k], ring[(k + 1) % seg]
            pts = [(cx + r0 * s0, y0, cz + r0 * c0), (cx + r0 * s1, y0, cz + r0 * c1), (cx + r1 * s1, y1, cz + r1 * c1),
                   (cx + r1 * s0, y1, cz + r1 * c0)]
            if r0 < 1e-6:
                pts = pts[1:]
            elif r1 < 1e-6:
                pts = pts[:3]
            rm, sm, cm = (r0 + r1) / 2, (s0 + s1) / 2, (c0 + c1) / 2
            dr, dy = r1 - r0, y1 - y0                      # the outside is to the right of the way up: (dy, -dr)
            m.face(mat, pts, (cx + (rm - dy) * sm, (y0 + y1) / 2 + dr, cz + (rm - dy) * cm))


# =============================================================================
# Masmak Fort, Riyadh (1865, finished 1895)
# =============================================================================

MASMAK_ID = "masmak-fort"
MASMAK_LAT, MASMAK_LON = 24.6312073, 46.7133501    # the middle of the outline (way 1385940120)
MASMAK_HEADING = 251.3                             # the outline's axis; the front is the west wall, with the gate
MASMAK_TOWER = 18.0                                # the corner towers (en.wikipedia; no Wikidata or OSM height)
MASMAK_WALL = 8.2                                  # the walls and the roofs behind them (estimate)
# The walls' corners from the outline, real axes: front left, front right, back right, back left.
MASMAK_CORNERS = [(-22.2, 25.6), (24.2, 30.9), (20.8, -30.1), (-22.2, -27.8)]
# The round towers: middle and radius at the foot, from the outline.
MASMAK_TOWERS = [(-24.2, 27.4, 2.75), (24.3, 32.6, 2.75), (21.4, -31.2, 3.7), (-23.6, -27.4, 3.6)]
MASMAK_GATE = (2.65, 3.6)                          # the palm-wood door (en.wikipedia)


def masmak_at(u, v):
    """The point u of the way from the left wall to the right one and v from the back to the front."""
    fl, fr, br, bl = MASMAK_CORNERS
    return tuple((bl[i] * (1 - u) + br[i] * u) * (1 - v) + (fl[i] * (1 - u) + fr[i] * u) * v for i in (0, 1))


def masmak_merlons(m, a, b, y, side):
    """The pointed merlons along the top of a wall from a to b, stepped as Najdi ones are; `side`: their middle, inwards."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = math.hypot(dx, dz)
    bearing = math.degrees(math.atan2(-dz, dx))
    n = int(length / 1.5)
    for k in range(n):
        s = length * (k + 0.5) / n
        for hw, y0, y1 in ((0.5, y, y + 0.4), (0.27, y + 0.4, y + 0.85)):
            panel(m, "brick_yellow", a[0], a[1], bearing, [(s - hw, y0), (s + hw, y0), (s + hw * 0.55, y1), (s - hw * 0.55, y1)], side - 0.16, side + 0.16)


def masmak_tower(m, cx, cz, r):
    """A tapering round tower: slits and triangular vents, the jutting firing gallery near its top, the merlons."""
    top = MASMAK_TOWER - 1.0
    lean = 0.3 * r / top                           # its radius shrinks by three tenths to the top
    lathe(m, [(r, 0.0, "brick_yellow"), (r - lean * top, top, "brick_yellow"), (r - lean * top - 0.35, top, "brick_yellow"),
              (r - lean * top - 0.35, top - 0.9, "render_ochre"), (0.0, top - 0.9, "render_ochre")], 20, cx, cz)
    for k in range(8):
        b = 45.0 * k + 9.0
        for y, big in ((4.5, 0.0), (8.0, 1.0), (11.0, 0.0)):
            f = r - lean * y
            hw = 0.3 if big else 0.22
            panel(m, "window", cx, cz, b + (0.0 if big else 22.5), [(-hw, y), (hw, y), (0.0, y + 2 * hw)], f - 0.25, f + 0.03)
        f = r - lean * 13.6                        # the boxes of the gallery, open below
        panel(m, "render_ochre", cx, cz, b, [(-0.42, 13.3), (0.42, 13.3), (0.42, 14.6), (-0.42, 14.6)], f - 0.3, f + 0.4)
        panel(m, "window", cx, cz, b, [(-0.14, 13.6), (0.14, 13.6), (0.14, 14.2), (-0.14, 14.2)], f + 0.3, f + 0.44)
    f = r - lean * top - 0.18
    for k in range(10):
        for hw, y0, y1 in ((0.42, top - 0.02, top + 0.5), (0.24, top + 0.5, top + 1.0)):
            panel(m, "brick_yellow", cx, cz, 36.0 * k, [(-hw, y0), (hw, y0), (hw * 0.55, y1), (-hw * 0.55, y1)], f - 0.16, f + 0.16)


def masmak_real(m):
    top = MASMAK_WALL
    quad = lambda u0, u1, v0, v1: [masmak_at(u0, v0), masmak_at(u1, v0), masmak_at(u1, v1), masmak_at(u0, v1)]
    # The rooms along the four walls and across the middle, flat-roofed, round three courtyards.
    prism(m, "gravel", quad(0.02, 0.98, 0.02, 0.98), 0.0, 0.1)
    rooms = [(0.0, 1.0, 0.0, 0.15), (0.0, 1.0, 0.84, 1.0), (0.0, 0.17, 0.15, 0.84), (0.83, 1.0, 0.15, 0.84),
             (0.17, 0.83, 0.5, 0.63), (0.44, 0.58, 0.15, 0.5)]
    for u0, u1, v0, v1 in rooms:
        prism(m, "brick_yellow", quad(u0, u1, v0, v1), 0.0, top - 0.7)
        prism(m, "render_ochre", quad(u0, u1, v0, v1), top - 0.7, top - 0.65)
    # The outer walls: thicker at the foot, a parapet with merlons, vents in rows.
    c = MASMAK_CORNERS
    for i in range(4):
        a, b = c[i], c[(i + 1) % 4]
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        bearing = math.degrees(math.atan2(-(b[1] - a[1]), b[0] - a[0]))
        # In this frame x runs along the wall and +z points out of the fort.
        p = []
        for x in (0.0, length):
            for y, z in ((0.0, -0.6), (0.0, 0.55), (top, 0.0), (top, -0.6)):
                q = rot(a[0], a[1], bearing, x, z)
                p.append((q[0], y, q[1]))
        m.solid("brick_yellow", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        masmak_merlons(m, a, b, top - 0.02, -0.3)
        n = int((length - 8.0) / 2.4)
        for k in range(n + 1):
            x = length / 2 + (k - n / 2) * 2.4
            y = 5.9
            out = 0.55 * (1 - y / top)
            panel(m, "window", a[0], a[1], bearing, [(x - 0.24, y), (x + 0.24, y), (x, y + 0.5)], out - 0.3, out + 0.02)
            if k % 2 == 0 and k < n and not (i == 0 and abs(x + 1.2 - length / 2) < 3.0):
                y = 3.2
                out = 0.55 * (1 - y / top)
                panel(m, "window", a[0], a[1], bearing, [(x + 1.03, y), (x + 1.37, y), (x + 1.37, y + 0.55), (x + 1.03, y + 0.55)], out - 0.3, out + 0.02)
        for k in range(int(length / 9.0)):         # the rainwater spouts
            x = 6.0 + 9.0 * k
            if x < length - 4.0:
                obox(m, "timber_dark", a[0], a[1], bearing, x - 0.1, x + 0.1, top - 1.25, top - 1.05, -0.2, 0.9)
        if i == 0:                                 # the gate: a recess with the palm-wood door and its little wicket
            w, h = MASMAK_GATE
            mid = length / 2
            obox(m, "render_ochre", a[0], a[1], bearing, mid - w / 2 - 0.7, mid - w / 2, 0.0, h + 0.8, 0.0, 0.75)
            obox(m, "render_ochre", a[0], a[1], bearing, mid + w / 2, mid + w / 2 + 0.7, 0.0, h + 0.8, 0.0, 0.75)
            obox(m, "render_ochre", a[0], a[1], bearing, mid - w / 2, mid + w / 2, h, h + 0.8, 0.0, 0.75)
            obox(m, "timber", a[0], a[1], bearing, mid - w / 2, mid + w / 2, 0.0, h, 0.0, 0.6)
            for j in range(3):
                obox(m, "timber_dark", a[0], a[1], bearing, mid - w / 2, mid + w / 2, 0.45 + 1.2 * j, 0.65 + 1.2 * j, 0.6, 0.66)
            obox(m, "door", a[0], a[1], bearing, mid - 0.4, mid + 0.4, 0.68, 1.62, 0.6, 0.68)
            for j in (-1, 0, 1):
                x = mid + 0.9 * j
                panel(m, "window", a[0], a[1], bearing, [(x - 0.2, h + 1.15), (x + 0.2, h + 1.15), (x, h + 1.6)], 0.0, 0.32)
    # The courtyards' faces: doors and windows between pale columns, on two floors.
    for u0, u1, v0, v1 in ((0.17, 0.44, 0.15, 0.5), (0.58, 0.83, 0.15, 0.5), (0.17, 0.83, 0.63, 0.84)):
        q = quad(u0, u1, v0, v1)
        for i in range(4):
            a, b = q[(i + 1) % 4], q[i]
            length = math.hypot(b[0] - a[0], b[1] - a[1])
            bearing = math.degrees(math.atan2(-(b[1] - a[1]), b[0] - a[0]))
            n = int((length - 1.5) / 2.8)
            for k in range(n):
                x = length / 2 + (k - (n - 1) / 2) * 2.8
                obox(m, "window", a[0], a[1], bearing, x - 0.75, x + 0.75, 0.1, 2.7, -0.2, 0.05)
                obox(m, "window", a[0], a[1], bearing, x - 0.35, x + 0.35, 4.6, 5.8, -0.2, 0.05)
                obox(m, "whitewash", a[0], a[1], bearing, x + 1.25, x + 1.55, 0.1, 3.1, -0.1, 0.12)
        for i in range(4):                         # the low parapet round each courtyard
            a, b = q[(i + 1) % 4], q[i]
            length = math.hypot(b[0] - a[0], b[1] - a[1])
            bearing = math.degrees(math.atan2(-(b[1] - a[1]), b[0] - a[0]))
            obox(m, "brick_yellow", a[0], a[1], bearing, -0.3, length, top - 0.7, top, -0.3, 0.0)
    for x, z, r in MASMAK_TOWERS:
        masmak_tower(m, x, z, r)
    # The square tower inside, Al-Murabba (its place and size are estimates).
    cx, cz = masmak_at(0.51, 0.565)
    m.taper("brick_yellow", 6.4, 5.8, top - 0.7, 14.2, cz - 3.2, cz + 3.2, cz - 2.9, cz + 2.9, cx=cx)
    for k in range(4):
        b = 90.0 * k
        for j in (-1, 1):
            panel(m, "window", cx, cz, b, [(1.3 * j - 0.3, 10.6), (1.3 * j + 0.3, 10.6), (1.3 * j + 0.3, 11.7), (1.3 * j - 0.3, 11.7)], 2.8, 3.1)
        p, q = rot(cx, cz, b, -2.9, 2.9), rot(cx, cz, b, 2.9, 2.9)
        masmak_merlons(m, p, q, 14.18, -0.2)


def masmak(m):
    masmak_real(m)
    finish(m, MASMAK_ID)


MASMAK_LAT2, MASMAK_LON2 = origin_at(masmak, MASMAK_ID, MASMAK_LAT, MASMAK_LON, MASMAK_HEADING)


@landmark(
    MASMAK_ID, "Masmak Fort",
    "The clay and mud-brick fort in the old middle of Riyadh, begun in 1865 and finished in 1895: thick walls with rows of small vents and "
    "pointed merlons, a tapering round watch-tower 18 m high at each corner, a palm-wood gate in the west wall and rooms round "
    "courtyards inside. Its capture in January 1902 opened the unification of Saudi Arabia; it is a museum now.",
    "Masmak Fort",
    dict(latitude=MASMAK_LAT2, longitude=MASMAK_LON2, heading_deg=MASMAK_HEADING, osm="way/1385940120"),
    storeys=2, jobs=30, basement_levels=0, depth_m=2.0)
def masmak_fort(m):
    masmak(m)


attraction(MASMAK_ID, 3000, 8, 21, 0, 60, False, "OSM: tourism=museum; free (an estimate); the hours and capacity are estimates.")


# =============================================================================
# Dome of the Rock, Jerusalem (691)
# =============================================================================

ROCK_ID = "dome-of-the-rock"
ROCK_LAT, ROCK_LON = 31.778016, 35.2352963        # the middle of the octagon (way 4709536)
ROCK_HEADING = 171.7                               # the octagon's south side; the front is the south entrance
ROCK_FLAT = 24.6                                   # from the middle to a side: 49.2 m across (OSM)
ROCK_WALL = 11.0                                   # the walls (OSM: 17 m less a roof of 6 m), their parapet included
ROCK_DRUM_R, ROCK_DRUM, ROCK_DOME = 11.95, 20.0, 34.0    # the dome's part: 23.9 m across, 34 m high, its roof 14 m of it (OSM)
ROCK_TIP = 37.4                                    # the finial's top (estimate)


def rock_real(m):
    side = ROCK_FLAT * math.tan(math.radians(22.5))    # half a side, 10.2 m
    corner = 1 / math.cos(math.radians(22.5))
    lathe(m, [((ROCK_FLAT + 1.3) * corner, 0.0, "paving"), ((ROCK_FLAT + 1.3) * corner, 0.3, "paving"), ((ROCK_FLAT + 0.6) * corner, 0.3, "paving"),
              ((ROCK_FLAT + 0.6) * corner, 0.6, "paving"), (0.0, 0.6, "paving")], 8)
    # The walls: marble below, blue tiles above, the inscription's dark band and the parapet; behind it the low lead roof.
    r = ROCK_FLAT * corner
    lathe(m, [(r, 0.6, "whitewash"), (r, 5.3, "shutter_blue"), (r, 8.5, "paint_navy"), (r, 9.2, "shutter_blue"), (r, ROCK_WALL - 0.25, "trim_white"),
              (r + 0.15, ROCK_WALL - 0.2, "trim_white"), (r + 0.15, ROCK_WALL, "trim_white"), (r - 0.9, ROCK_WALL, "shutter_blue"),
              (r - 0.9, 9.6, "zinc"), (ROCK_DRUM_R + 0.2, 13.6, "zinc")], 8)
    for k in range(8):                             # the roof's ribs, from the parapet up to the drum
        for j in range(-2, 3):
            t = 0.38 * j
            a = rot(0, 0, 45.0 * k, side * t, ROCK_FLAT - 0.95)
            b = rot(0, 0, 45.0 * k, 4.8 * t, ROCK_DRUM_R * 0.97)
            m.beam("concrete_dark", (a[0], 9.72, a[1]), (b[0], 13.62, b[1]), 0.16)
    f = ROCK_FLAT
    for k in range(8):
        b = 45.0 * k
        door = k % 2 == 0
        for s in (-1, 1):                          # the corners' pilasters
            obox(m, "trim_white", 0, 0, b, *sorted((s * (side - 0.75), s * (side - 0.02))), 0.6, 8.5, f - 0.1, f + 0.16)
            obox(m, "paint_teal", 0, 0, b, *sorted((s * (side - 0.6), s * (side - 0.17))), 5.5, 8.3, f, f + 0.2)
        for y in (5.3, 8.4, 9.2):
            obox(m, "trim_white", 0, 0, b, -side, side, y, y + 0.12, f - 0.1, f + 0.14)
        for j in range(16):                        # the inscription, only marked by white dashes
            x = -side + 2 * side * (j + 0.5) / 16
            obox(m, "sign_white", 0, 0, b, x - 0.42, x + 0.42, 8.8, 8.95, f, f + 0.06)
        for j in range(-3, 4):                     # seven bays a side: a grey marble panel and an arched one of tiles, five with a window
            x = j * 2.62
            if door and j == 0:
                continue
            obox(m, "render_grey", 0, 0, b, x - 0.95, x + 0.95, 1.0, 4.9, f, f + 0.07)
            obox(m, "render_sage", 0, 0, b, x - 0.5, x + 0.5, 1.5, 4.4, f, f + 0.11)
            panel(m, "trim_white", 0, 0, b, arch(x, 1.02, 5.42, 7.2, 1.02), f, f + 0.08)
            panel(m, "paint_teal", 0, 0, b, arch(x, 0.88, 5.42, 7.2, 0.88), f, f + 0.12)
            if abs(j) < 3:
                panel(m, "window", 0, 0, b, arch(x, 0.56, 5.8, 7.2, 0.56), f, f + 0.16)
        for j in range(13):                        # the parapet's thirteen little arches
            x = (j - 6) * 1.5
            panel(m, "paint_teal", 0, 0, b, arch(x, 0.5, 9.4, 10.05, 0.45, steps=6), f, f + 0.07)
        if door:                                   # an entrance: the porch's vault on columns; the south one is the widest
            wide = k == 0
            hw = 2.1
            out = f + 2.7
            obox(m, "door", 0, 0, b, -1.35, 1.35, 0.6, 4.7, f, f + 0.12)
            obox(m, "yellow_paint", 0, 0, b, -1.5, 1.5, 4.7, 4.9, f, f + 0.16)
            obox(m, "paving", 0, 0, b, *((-7.6, 7.6) if wide else (-3.4, 3.4)), 0.0, 0.6, f + 0.5, out + 0.5)
            obox(m, "paving", 0, 0, b, *((-7.9, 7.9) if wide else (-3.7, 3.7)), 0.0, 0.3, out + 0.5, out + 1.0)
            xs = (2.3, 3.7, 5.4, 7.1) if wide else (2.3, 3.0)
            for x in xs:
                for s in (-1, 1):
                    px, pz = rot(0, 0, b, s * x, out - 0.05)
                    m.frustum("trim_white", px, pz, 0.36, 0.3, 0.6, 0.9, seg=8)
                    m.frustum("render_sage", px, pz, 0.24, 0.21, 0.9, 4.0, seg=8)
                    m.frustum("trim_white", px, pz, 0.22, 0.38, 4.0, 4.45, seg=8)
            x1 = xs[-1] + 0.4
            for s in (-1, 1):
                obox(m, "whitewash", 0, 0, b, *sorted((s * hw, s * x1)), 4.45, 5.1, f, out + 0.3)
                obox(m, "trim_white", 0, 0, b, *sorted((s * (hw + 0.001), s * (x1 + 0.12))), 5.1, 5.25, f, out + 0.42)
            steps = 10                             # the barrel vault over the doorway
            ring = [(math.cos(math.pi * i / steps), math.sin(math.pi * i / steps)) for i in range(steps + 1)]
            for (c0, s0), (c1, s1) in zip(ring, ring[1:]):
                panel(m, "whitewash", 0, 0, b, [(hw * c0, 4.45 + hw * s0), ((hw + 0.45) * c0, 4.45 + (hw + 0.45) * s0),
                                                ((hw + 0.45) * c1, 4.45 + (hw + 0.45) * s1), (hw * c1, 4.45 + hw * s1)], f, out + 0.3)
            panel(m, "shutter_blue", 0, 0, b, arch(0.0, hw - 0.1, 5.1, 5.1, hw - 0.75, steps=10), f, f + 0.2)
    # The drum: tiles, sixteen windows, four broad piers; then the golden dome, a little higher than round.
    r = ROCK_DRUM_R
    prof = [(r, 12.8, "zinc"), (r, 14.0, "paint_teal"), (r, 14.5, "shutter_blue"), (r, 18.6, "paint_navy"), (r, 19.3, "yellow_paint"),
            (r + 0.35, 19.6, "yellow_paint"), (r + 0.35, ROCK_DRUM, "yellow_paint")]
    rise = ROCK_DOME - ROCK_DRUM
    for i in range(10):
        a = math.pi / 2 * i / 10
        prof.append(((r + 0.1) * (math.cos(a) + 0.045 * math.sin(2 * a)), ROCK_DRUM + rise * math.sin(a), "yellow_paint"))
    prof.append((0.0, ROCK_DOME, "yellow_paint"))
    lathe(m, prof, 40)
    for k in range(20):
        b = 18.0 * k
        if k % 5 == 0:                             # the piers, over the four diagonals between the doors
            obox(m, "paint_teal", 0, 0, b + 45.0, -1.3, 1.3, 13.4, 19.2, r - 0.5, r + 0.3)
            obox(m, "trim_white", 0, 0, b + 45.0, -0.9, 0.9, 14.7, 18.4, r - 0.5, r + 0.36)
            obox(m, "shutter_blue", 0, 0, b + 45.0, -0.75, 0.75, 14.9, 18.2, r - 0.5, r + 0.42)
        else:
            panel(m, "trim_white", 0, 0, b + 45.0, arch(0.0, 0.95, 14.7, 17.1, 0.95), r - 0.4, r + 0.08)
            panel(m, "window", 0, 0, b + 45.0, arch(0.0, 0.7, 14.95, 17.1, 0.7), r - 0.4, r + 0.13)
    lathe(m, [(0.55, ROCK_DOME - 0.1, "yellow_paint"), (0.3, 34.5, "yellow_paint"), (0.55, 34.9, "yellow_paint"), (0.3, 35.3, "yellow_paint"),
              (0.12, 35.6, "yellow_paint"), (0.12, 35.9, "yellow_paint"), (0.0, 36.0, "yellow_paint")], 10)
    moon = [(0.68 * math.sin(math.radians(30 + 30 * i)), 36.7 - 0.68 * math.cos(math.radians(30 + 30 * i))) for i in range(-1, 12)]
    for (x0, y0), (x1, y1) in zip(moon, moon[1:]):  # the crescent, a ring open at the top as seen, nearly closed
        m.beam("yellow_paint", (x0, y0, 0.0), (x1, y1, 0.0), 0.16)


def rock(m):
    rock_real(m)
    finish(m, ROCK_ID)


ROCK_LAT2, ROCK_LON2 = origin_at(rock, ROCK_ID, ROCK_LAT, ROCK_LON, ROCK_HEADING)


@landmark(
    ROCK_ID, "Dome of the Rock",
    "The octagonal shrine over the rock on the raised court of Al-Aqsa in Jerusalem's Old City, finished in 691 and one of the oldest "
    "works of Islamic architecture: walls of marble below and blue tiles above, four entrances, and on a drum of sixteen "
    "windows a golden dome 24 m across and 34 m high.",
    "Dome of the Rock",
    dict(latitude=ROCK_LAT2, longitude=ROCK_LON2, heading_deg=ROCK_HEADING, osm="way/4709536"),
    storeys=1, jobs=40, basement_levels=0, depth_m=3.0)
def dome_of_the_rock(m):
    rock(m)


attraction(ROCK_ID, 6000, 8, 16, 0, 45, False, "OSM: tourism=attraction; free (an estimate); the hours and capacity are estimates.")


# =============================================================================
# Temple of Bacchus, Baalbek (2nd century): the ruin as it stands
# =============================================================================

BACCHUS_ID = "temple-of-bacchus"
BACCHUS_LAT, BACCHUS_LON = 34.0061053, 36.2039764  # the middle of the outline (way 244881407)
BACCHUS_HEADING = 75.6                             # the outline's long axis, towards the entrance (east-north-east)
BACCHUS_H = 31.0                                   # Wikidata: the top of the back wall's gable here
BACCHUS_W, BACCHUS_L = 34.8, 58.3                  # the podium (OSM)
BACCHUS_STAIRS = 7.7                               # to 66 m in all (en.wikipedia's length)
BACCHUS_POD = 5.0                                  # the podium (estimate)
BACCHUS_COL = 19.0                                 # a column with its base and capital (en.wikipedia)
BACCHUS_ENT = 3.0                                  # the entablature (estimate)
BACCHUS_XS = [-15.6 + 31.2 * k / 7 for k in range(8)]          # eight columns across, x to the south
BACCHUS_ZS = [-27.3 + 54.6 * k / 14 for k in range(15)]        # fifteen along, from the back (west) to the front
# The nineteen columns that stand (the number: en.wikipedia; most of them on the north side: which ones is an estimate).
BACCHUS_NORTH = [(0, k) for k in range(9)]
BACCHUS_WEST = [(k, 0) for k in range(1, 4)]
BACCHUS_SOUTH = [(7, k) for k in range(8, 12)]
BACCHUS_EAST = [(5, 14), (6, 14), (7, 14)]
BACCHUS_STUBS = {(7, 2): 2.6, (7, 6): 1.4, (4, 0): 3.4, (6, 0): 1.2, (0, 10): 1.8, (0, 13): 2.4, (1, 14): 1.1, (3, 14): 1.9, (7, 13): 3.1}


def bacchus_column(m, x, z, y, h=None):
    """A Corinthian column on its base; h: a broken one's height, without a capital."""
    m.cbox("paving", x, z, 2.35, 2.35, y, y + 0.35)
    m.frustum("poster", x, z, 1.12, 1.0, y + 0.35, y + 0.8, seg=12)
    if h is not None:
        m.frustum("poster", x, z, 0.92, 0.9, y + 0.8, y + 0.8 + h, seg=12)
        return
    top = y + BACCHUS_COL
    m.frustum("poster", x, z, 0.92, 0.78, y + 0.8, top - 2.1, seg=12)
    m.frustum("poster", x, z, 0.86, 0.86, top - 2.1, top - 1.95, seg=12)
    m.frustum("render_cream", x, z, 0.8, 1.0, top - 1.95, top - 1.15, seg=8)       # two rings of leaves
    m.frustum("render_cream", x, z, 0.85, 1.22, top - 1.15, top - 0.35, seg=8)
    m.cbox("poster", x, z, 2.15, 2.15, top - 0.35, top)


def bacchus_entablature(m, x0, x1, z0, z1, y, out):
    """A length of architrave, frieze and cornice from y; out: the sides the cornice juts from, (left, right, back, front)."""
    m.box("poster", x0, x1, y, y + 1.1, z0, z1)
    m.box("render_cream", x0 + 0.08, x1 - 0.08, y + 1.1, y + 2.0, z0 + 0.08, z1 - 0.08)
    for k, (dy, g) in enumerate(((2.0, 0.25), (2.4, 0.65))):
        m.box("poster", x0 - g * out[0], x1 + g * out[1], y + dy, y + (2.4, BACCHUS_ENT)[k], z0 - g * out[2], z1 + g * out[3])


def bacchus_real(m):
    hw, hl, pod = BACCHUS_W / 2, BACCHUS_L / 2, BACCHUS_POD
    # The podium with its mouldings, and the great flight of steps between two walls.
    m.box("stone_masonry", -hw, hw, 0.0, 0.9, -hl, hl)
    m.box("paving", -hw + 0.4, hw - 0.4, 0.9, pod - 0.6, -hl + 0.4, hl)
    m.box("stone_masonry", -hw, hw, pod - 0.6, pod, -hl, hl)
    n = 20
    for k in range(n):
        m.box("paving" if k % 2 else "concrete_light", -hw + 2.2, hw - 2.2, 0.0, pod * (n - k) / (n + 1), hl + BACCHUS_STAIRS * k / n, hl + BACCHUS_STAIRS * (k + 1) / n)
    for s in (-1, 1):
        x0, x1 = sorted((s * (hw - 2.2), s * hw))
        m.box("paving", x0, x1, 0.0, pod - 0.6, hl, hl + BACCHUS_STAIRS)
        m.box("stone_masonry", x0, x1, pod - 0.6, pod, hl, hl + BACCHUS_STAIRS)
    # The colonnade.
    xs, zs = BACCHUS_XS, BACCHUS_ZS
    standing = BACCHUS_NORTH + BACCHUS_WEST + BACCHUS_SOUTH + BACCHUS_EAST
    for i in range(8):
        for j in range(15):
            if i in (0, 7) or j in (0, 14):
                if (i, j) in standing:
                    bacchus_column(m, xs[i], zs[j], pod)
                elif (i, j) != (7, 4):
                    bacchus_column(m, xs[i], zs[j], pod, BACCHUS_STUBS.get((i, j), 0.0) or 0.12)
    et = pod + BACCHUS_COL
    b = 0.95
    bacchus_entablature(m, xs[0] - b, xs[0] + b, zs[0] - b, zs[8] + b, et, (1, 0, 1, 0))                  # the north side
    bacchus_entablature(m, xs[0] + b, xs[3] + b, zs[0] - b, zs[0] + b, et, (0, 0, 1, 0))                  # the west end
    bacchus_entablature(m, xs[7] - b, xs[7] + b, zs[8] - b, zs[11] + b, et, (0, 1, 0, 0))                 # the south side
    bacchus_entablature(m, xs[5] - b, xs[7] + b, zs[14] - b, zs[14] + b, et, (0, 1, 0, 1))                # the porch
    # The coffered ceiling still in place between the north columns and the cella.
    cx = 11.3
    m.box("paving", xs[0] + b, -cx, et + 0.2, et + 1.1, zs[0] + b, zs[8] + b)
    for k in range(8):
        z = (zs[k] + zs[k + 1]) / 2 + 0.4
        m.box("stone_masonry", xs[0] + b + 0.5, -cx - 0.5, et + 0.1, et + 0.2, z - 1.3, z + 1.3)
    # The leaning column of the south side, against the cella's wall.
    m.cbox("paving", xs[7], zs[4], 2.35, 2.35, pod, pod + 0.35)
    m.tube("poster", (xs[7] - 0.4, pod + 0.5, zs[4]), (cx + 0.95, pod + 16.6, zs[4] + 0.9), 0.92, 0.8, seg=12)
    # The cella: long walls standing to the cornice, broken towards the front, the back wall with its gable.
    zb, za, wall = -23.0, 15.8, 1.9                # its back, the ends of the side walls (antae), the walls' thickness
    top = et + 2.0
    for s, tops in ((-1, (top, top, top, top - 0.9, top - 2.2)), (1, (top, top - 0.9, top, top, top - 1.7))):
        x0, x1 = sorted((s * (cx - wall), s * cx))
        cuts = [zb, -14.0, -5.0, 3.0, 10.5, za]
        for z0, z1, h in zip(cuts, cuts[1:], tops):
            m.box("brick_yellow", x0, x1, pod, h, z0, z1)
            if h == top:
                xa, xb = sorted((s * (cx - wall), s * (cx + 0.45)))
                m.box("poster", xa, xb, h, h + 0.7, z0, z1)
        xa, xb = sorted((s * cx, s * (cx + 0.16)))
        for y in range(1, 9):                      # the courses, thin dark lines
            m.box("stone_masonry", xa, xb - 0.1, pod + 2.1 * y, pod + 2.1 * y + 0.06, zb + 1.2, za - 1.2)
        for z0, z1 in ((zb - 0.1, zb + 1.2), (za - 1.2, za + 0.1)):        # the corner pilasters
            m.box("poster", xa, xb, pod, et - 2.2, z0, z1)
        m.box("poster", xa, xb, pod, pod + 0.9, zb + 1.2, za - 1.2)
    m.box("brick_yellow", -cx + wall, cx - wall, pod, top, zb, zb + wall)
    gable = [(cx, 0.7), (8.0, 1.6), (5.2, 2.7), (2.4, 3.9), (0.0, 5.0)]
    for (x1, y1), (x0, y0) in zip(gable, gable[1:]):
        for s in (-1, 1):
            xa, xb = sorted((s * x0, s * x1))
            m.box("brick_yellow", xa, xb, top + (0.7 if x1 == cx else 0.0), top + y0, zb, zb + wall)
    for y in range(1, 9):
        m.box("stone_masonry", -cx + 1.2, cx - 1.2, pod + 2.1 * y, pod + 2.1 * y + 0.06, zb - 0.06, zb)
    # The door wall: the great doorway, 13 m high, its frame and the dropped middle stone of its lintel.
    zd = 7.0
    m.box("brick_yellow", -cx + wall, -3.25, pod, top - 1.5, zd, zd + 1.8)
    m.box("brick_yellow", 3.25, cx - wall, pod, top - 0.4, zd, zd + 1.8)
    m.box("brick_yellow", -3.25, 3.25, pod + 13.6, top - 2.4, zd, zd + 1.8)
    for z0, z1 in ((zd - 0.15, zd), (zd + 1.8, zd + 1.95)):
        for s in (-1, 1):
            x0, x1 = sorted((s * 3.25, s * 4.25))
            m.box("render_cream", x0, x1, pod, pod + 13.0, z0, z1)
        m.box("render_cream", -4.9, 4.9, pod + 14.0, pod + 15.0, z0 - 0.2, z1 + 0.2)
    m.box("render_cream", -4.25, 4.25, pod + 13.0, pod + 14.0, zd - 0.15, zd + 1.95)
    m.taper("render_cream", 1.9, 2.4, pod + 12.4, pod + 13.0, zd, zd + 1.8, zd, zd + 1.8)
    # Inside: the floor, the raised shrine at the back with its steps, half columns and two rows of niches along the walls.
    m.box("concrete_light", -cx + wall, cx - wall, pod, pod + 0.1, zb + wall, za)
    inner = cx - wall
    m.box("paving", -inner, inner, pod, pod + 2.0, zb + wall, -13.0)
    for k in range(13):
        m.box("paving" if k % 2 else "concrete_light", -4.6, 4.6, pod, pod + 2.0 * (13 - k) / 14, -13.0 + 0.32 * k, -13.0 + 0.32 * (k + 1))
    for s in (-1, 1):
        for k in range(6):
            z = -12.0 + 3.6 * k
            m.frustum("poster", s * (inner - 0.05), z, 0.72, 0.62, pod + 0.1, pod + 14.0, seg=10)
            m.frustum("render_cream", s * (inner - 0.05), z, 0.66, 0.95, pod + 14.0, pod + 15.6, seg=8)
            x0, x1 = sorted((s * (inner - 0.95), s * inner))
            m.box("poster", x0, x1, pod + 15.6, pod + 17.4, z - 0.95, z + 0.95)
            if k < 5:
                x0, x1 = sorted((s * (inner - 0.1), s * inner))
                xa, xb = sorted((s * (inner - 0.4), s * inner))
                for y0, y1 in ((2.6, 6.6), (8.6, 12.0)):
                    m.box("stone_masonry", x0, x1, pod + y0, pod + y1, z + 1.05, z + 2.55)
                    m.box("render_cream", xa, xb, pod + y1, pod + y1 + 0.5, z + 0.85, z + 2.75)
                    m.box("render_cream", xa, xb, pod + y0 - 0.4, pod + y0, z + 0.85, z + 2.75)
    # Fallen blocks on the podium's south side and the porch (stylised).
    for x, z, b, w, h, d in ((13.6, -20.0, 20.0, 1.9, 1.1, 1.3), (13.4, -4.6, -12.0, 2.2, 0.9, 1.2), (-3.2, 21.5, 35.0, 1.8, 1.0, 1.4),
                             (-9.8, 24.0, 8.0, 2.4, 0.8, 1.2), (6.0, -25.3, -25.0, 1.7, 1.0, 1.1)):
        obox(m, "poster", x, z, b, -w / 2, w / 2, pod, pod + h, -d / 2, d / 2)


def bacchus(m):
    bacchus_real(m)
    finish(m, BACCHUS_ID)


BACCHUS_LAT2, BACCHUS_LON2 = origin_at(bacchus, BACCHUS_ID, BACCHUS_LAT, BACCHUS_LON, BACCHUS_HEADING)


@landmark(
    BACCHUS_ID, "Temple of Bacchus",
    "One of the best kept Roman temples anywhere, at Baalbek in the Bekaa valley, built in the 2nd century AD: on a high podium "
    "with a great flight of steps, 19 of its 42 Corinthian columns still stand, 19 m tall, most of them on the north side with their "
    "entablature, and one leans against the wall. The cella keeps its walls, its carved doorway and a gable 31 m up, but no roof.",
    "Temple of Bacchus",
    dict(latitude=BACCHUS_LAT2, longitude=BACCHUS_LON2, heading_deg=BACCHUS_HEADING, osm="way/244881407"),
    storeys=1, jobs=20, basement_levels=0, depth_m=4.0)
def temple_of_bacchus(m):
    bacchus(m)


attraction(BACCHUS_ID, 4000, 8.5, 18, 5, 60, True, "OSM: historic=ruins on a site tagged tourism=attraction; the hours, ticket and capacity are estimates.")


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
