#!/usr/bin/env python3
"""Generates the base game's landmarks of Iran.

    python3 Tools/assets/landmarks_ir.py [--list]

core.landmarks-ir: unique landmarks that stand for real structures in Iran, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the list (entries 212, 213 and 214). One
pack for the country, one generator, built as landmarks_north_europe.py is; the models are original and stylised, true to the
scale of the figures below, never traced from drawings or photographs.

Names: the romanised English names (the Persian ones come later as the assets' own translations, issue #821).

Figures and where they come from (Wikidata through its query service, OpenStreetMap through its API, both read on 8 December
2026; everything "stylised" or "estimated" is not in a source):

- Milad Tower, Tehran (2008, Mohammad Reza Hafezi; rights: see below). Wikidata Q622796: 435 m, opened 7 October 2008. OSM
  relation 8122457 (height 435, its ring 89.9 m across) and the building parts of the building relation 8122458, which give
  the tower's shape in heights: a round base building (a 42-sided ring 73.8 m across to 20 m, stepping out to 89.8 m at 28 m,
  89.9 m to 30 m under a low dome); an octagonal shaft 29.8 m across its corners to 65 m, narrowing by 2 m every 30 m to
  17.7 m between 215 and 245 m (a corner of the octagon faces bearing 3.1 degrees); the head, a 24-sided body widening from
  15.6 m across at 245 m to 58 m at 280 m, then 48.8 m to 290 m and 38.8 m to 300 m; a ring 24.8 m across at 300 to 302 m
  under a dome 22.8 m across rising 13 m to 315 m (roof:colour teal); the mast 5.6 m across from 300 to 355 m, 3.6 m to 395 m
  and 1.4 m to 435 m. OSM tags the building tourism=viewpoint, so it is open to visitors. Stylised: the head's one-metre
  steps are drawn as two cones (245 to 266 m, 266 to 280 m), the base's steps as one flare; the glazing of the head, the
  railing. Estimated: the aviation lights (none verified), the [attraction]'s hours, ticket and capacity. No [broadcast]:
  no source read gives its services. OSM's relation has no communication:* tags; descriptions of the tower (Wikipedia
  and the architects' society's page, caoi.ir) say it was built for FM, VHF and UHF broadcasting, DVB, MVDS and wireless
  access, but name no channel, station, power or coverage; the regulator (CRA) and IRIB publish no site register found,
  and the transmitter databases (FMLIST/FMSCAN) need an account. Until a source names the services, the tower has no
  [broadcast] table. RIGHTS: Hafezi died in 2019; the model keeps the published heights and the
  outline of the OSM parts, plain concrete, silver and teal, not a replica; the owner must do the rights check before release.
- Azadi Tower, Tehran (1971, Hossein Amanat; rights: see below). Wikidata Q1140026: 45 m high, 63 m long, opened 16 October
  1971. OSM relation 7814369 (the monument's outline, 68.9 by 40.0 m, its long axis bearing 178.07 degrees; 7 levels; old name
  Borj-e Shahyad): the height is Wikidata's (heights from Wikidata, issue #918). The middle of the outline is the origin; the arch's passage runs across the long axis, so +Z faces bearing
  88.07 (east) and the model is symmetric about both axes, no mirror. The building parts of relation 7814370 put the crown, 16.6
  by 20.2 m, from 40 m up (they take it to 62 m, which the Wikidata height does not allow: the model stops at 45 m). Stylised
  and estimated: the plinth (the OSM outline, 1 m high), the body's foot (63 by 36 m), its taper to 28 by 22 m at 30 m, the
  great arch (22 m wide, springing at 15 m, its point at 27 m), the crown's small arches. [attraction]: the hours, ticket and
  capacity are estimates. RIGHTS: Amanat is alive; the model keeps the published overall dimensions, a plain pale mass with
  one pointed arch, not a replica; the owner must do the rights check before release.
- Si-o-se-pol (Allahverdi Khan Bridge), Isfahan (1602). Wikidata Q667674: 297.76 m long, 13.75 m wide, spans of 5.6 m,
  opened 1602 (inception 1599). OSM: way 757378380 (the bridge's outline, 295.6 by 13.5 m, long axis bearing 6.50 degrees,
  man_made=bridge, bridge:structure=arch, name:en "33 Pol Bridge") and way 183148796 (the only way on it: bridge, foot and
  bicycle designated, segregated=no, wheelchair=yes; it has no highway tag), over the Zayanderud (way 912575008, its water
  intermittent). The length and width drawn are OSM's outline, 295.6 by 13.5 m (geometry from OSM, issue #918), where
  Wikidata says 297.76 by 13.75 m; the span is Wikidata's (OSM does not map the arches). The
  middle of the outline is the origin, +Z runs from the south bank to the north bank; symmetric about its axis, no mirror.
  The 33 arches are the name's; each 5.6 m wide, so the 32 piers and the two end abutments are 3.26 m each along the
  bridge (an estimate: the sources give the spans and the length only). Stylised and estimated: the arches' shape (pointed,
  springing at 2.5 m, the crown at 6 m), the walkway's level (8.5 m above the river bed), the arcades along both sides of the
  walkway (2.75 m deep, to 14 m), their arches, one over each pier and span. Its [deck-path] is OSM's shared walking and
  cycling way (foot and bicycle designated, segregated=no), as a path deck with the core.shared-path preset. Approaches are
  not built (issue #925): the deck ends at the outline's ends, where ordinary paths snap on. Heights are
  above the river bed at the origin, not above the sea (Isfahan's river is about 1 570 m up; no `datum = "sea"`). [attraction]:
  free and always open (estimates), outdoor.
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
SCRIPT = "Tools/assets/landmarks_ir.py"

PACK_ID = "core.landmarks-ir"
PACK = dict(
    name="Landmarks of Iran",
    description="Unique landmarks of Iran at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Iran, placed once per map, at their real place on real maps.",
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
# Milad Tower, Tehran (rights: model stylised from published overall dimensions only)
# =============================================================================

MILAD_ID = "milad-tower"
MILAD_H = 435.0
MILAD_LAT, MILAD_LON = 35.7447016, 51.3752738          # the middle of the OSM ring (relation 8122457)
MILAD_PHASE = 3.1                                      # a corner of the octagonal shaft (and of the head) faces this bearing
MILAD_SHAFT = [(0.0, 65.0, 14.9), (65.0, 95.0, 13.9), (95.0, 125.0, 12.9), (125.0, 155.0, 11.9), (155.0, 185.0, 10.9),
               (185.0, 215.0, 9.9), (215.0, 245.0, 8.9)]  # (from, to, corner radius), the OSM parts


def milad_real(m):
    # The base building: a 42-sided ring, flaring out under its low domed roof.
    ngon(m, "concrete_light", 42, 36.9, 36.9, 0.0, 20.0, 5.3)
    ngon(m, "glass", 42, 37.0, 37.0, 3.0, 17.0, 5.3)
    ngon(m, "concrete_light", 42, 40.9, 44.4, 20.0, 28.0, 5.3)
    ngon(m, "concrete", 42, 44.9, 44.9, 28.0, 30.0, 5.3)
    ngon(m, "concrete_light", 42, 44.9, 15.0, 30.0, 33.0, 5.3)
    # The octagonal shaft, a step in every 30 m.
    for y0, y1, r in MILAD_SHAFT:
        ngon(m, "concrete", 8, r, r, y0, y1, MILAD_PHASE)
    # The head: a 24-sided body widening to 58 m across at 280 m, then two stepped drums.
    ngon(m, "concrete_light", 24, 7.8, 22.1, 245.0, 266.0, MILAD_PHASE)
    ngon(m, "paint_silver", 24, 22.1, 29.0, 266.0, 280.0, MILAD_PHASE)
    ngon(m, "glass", 24, 24.4, 24.4, 280.0, 290.0, MILAD_PHASE)
    for y in (283.0, 286.5):
        ngon(m, "paint_silver", 24, 24.6, 24.6, y, y + 0.5, MILAD_PHASE)
    ngon(m, "paint_silver", 24, 19.4, 19.4, 290.0, 300.0, MILAD_PHASE)
    ngon(m, "glass", 24, 19.5, 19.5, 293.0, 298.0, MILAD_PHASE)
    ngon(m, "concrete_dark", 24, 12.4, 12.4, 300.0, 302.0, MILAD_PHASE)
    m.ellipsoid("paint_teal", 0.0, 302.0, 0.0, 11.4, 13.0, 11.4, seg=24, rings=8)
    # The mast in three sections.
    ngon(m, "steel", 16, 2.8, 2.8, 300.0, 355.0, 0.0)
    ngon(m, "steel", 8, 1.8, 1.8, 355.0, 395.0, 0.0)
    ngon(m, "paint_silver", 4, 0.71, 0.71, 395.0, MILAD_H, 45.0)
    beacon(MILAD_ID, m, 0.0, 300.0, 18.5)                 # on the head's roof
    for y in (354.0, 394.0):
        beacon(MILAD_ID, m, 0.0, y, 3.0 if y < 355.0 else 2.0)
    beacon(MILAD_ID, m, 0.0, MILAD_H - 1.0, 0.0)


def milad_build(m):
    milad_real(m)
    finish(m, MILAD_ID)


MILAD_LAT2, MILAD_LON2 = origin_at(milad_build, MILAD_ID, MILAD_LAT, MILAD_LON, 0.0)


@landmark(
    MILAD_ID, "Milad Tower",
    "Tehran's telecommunications tower, opened in 2008: 435 m to the top of its mast, an octagonal concrete shaft rising from a "
    "round base building 90 m across to a head that widens to 58 m at 280 m, under a teal dome at 315 m. Open to visitors. "
    + RIGHTS_NOTE,
    "Milad Tower",
    dict(latitude=MILAD_LAT2, longitude=MILAD_LON2, heading_deg=0.0, osm="relation/8122457"),
    storeys=4, jobs=150, basement_levels=1, depth_m=8.0)
def milad_tower(m):
    milad_build(m)


attraction(MILAD_ID, 3000, 9, 23, 10, 90, False, "OSM: tourism=viewpoint; the hours, ticket and capacity are estimates.")


# =============================================================================
# Azadi Tower, Tehran (rights: model stylised from published overall dimensions only)
# =============================================================================

AZADI_ID = "azadi-tower"
AZ_H = 45.0                                   # Wikidata
AZ_HALF_L, AZ_HALF_W = 31.5, 18.0             # the body's foot: 63 m long (Wikidata), 36 m (estimate, inside the OSM 40 m)
AZ_PLINTH = (34.46, 19.98)                    # half the OSM outline, 68.9 by 40.0 m
AZ_TOP_L, AZ_TOP_W, AZ_TOP_Y = 14.0, 11.0, 30.0   # the body's half sizes at 30 m (estimate)
AZ_CROWN = (10.1, 8.3, 40.0)                  # the crown's half sizes and its foot, from the OSM parts
AZ_ARCH_HALF, AZ_SPRING, AZ_APEX = 11.0, 15.0, 27.0   # the great arch (estimates)
AZ_LAT, AZ_LON, AZ_HEADING = 35.6997384, 51.3380605, 88.07


def az_arch(x):
    """The great arch's soffit at x: a pointed arch, two arcs meeting at the apex."""
    t = min(1.0, abs(x) / AZ_ARCH_HALF)
    return AZ_SPRING + (AZ_APEX - AZ_SPRING) * math.sqrt(max(0.0, 1.0 - t)) ** 0.9


def az_halfw(y):
    """The body's half depth (along z) at height y, tapering from the foot to 30 m."""
    return AZ_HALF_W + (AZ_TOP_W - AZ_HALF_W) * min(1.0, y / AZ_TOP_Y)


def azadi_real(m):
    m.box("paving", -AZ_PLINTH[0], AZ_PLINTH[0], 0.0, 1.0, -AZ_PLINTH[1], AZ_PLINTH[1])
    # The two legs, each tapering inward and upward, their inner faces the arch's jambs.
    for s in (-1, 1):
        a, b = s * AZ_ARCH_HALF, s * AZ_HALF_L
        c = s * AZ_TOP_L
        p = [(a, 1.0, -AZ_HALF_W), (b, 1.0, -AZ_HALF_W), (b, 1.0, AZ_HALF_W), (a, 1.0, AZ_HALF_W),
             (a, AZ_TOP_Y, -AZ_TOP_W), (c, AZ_TOP_Y, -AZ_TOP_W), (c, AZ_TOP_Y, AZ_TOP_W), (a, AZ_TOP_Y, AZ_TOP_W)]
        m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # Over the arch: slices from the soffit (sloping with it) to 30 m, so the vault stays open.
    n = 16
    for k in range(n):
        xa = -AZ_ARCH_HALF + 2 * AZ_ARCH_HALF * k / n
        xb = xa + 2 * AZ_ARCH_HALF / n
        ya, yb = az_arch(xa), az_arch(xb)
        hw = az_halfw(max(ya, yb))
        p = [(xa, ya, -hw), (xb, yb, -hw), (xb, yb, hw), (xa, ya, hw),
             (xa, AZ_TOP_Y, -AZ_TOP_W), (xb, AZ_TOP_Y, -AZ_TOP_W), (xb, AZ_TOP_Y, AZ_TOP_W), (xa, AZ_TOP_Y, AZ_TOP_W)]
        m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # From 30 m the body draws in to the crown, which stands from 40 m to the top.
    cl, cw, cy = AZ_CROWN
    p = [(-AZ_TOP_L, AZ_TOP_Y, -AZ_TOP_W), (AZ_TOP_L, AZ_TOP_Y, -AZ_TOP_W), (AZ_TOP_L, AZ_TOP_Y, AZ_TOP_W), (-AZ_TOP_L, AZ_TOP_Y, AZ_TOP_W),
         (-cl, cy, -cw), (cl, cy, -cw), (cl, cy, cw), (-cl, cy, cw)]
    m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("concrete_light", -cl, cl, cy, AZ_H - 0.6, -cw, cw)
    m.box("concrete", -cl - 0.3, cl + 0.3, AZ_H - 0.6, AZ_H, -cw - 0.3, cw + 0.3)
    # The crown's small arched openings, two on each long face and one on each end, and a band of windows round it.
    for s in (-1, 1):
        for x in (-4.5, 4.5):
            m.box("window", x - 1.8, x + 1.8, cy + 0.8, cy + 3.6, s * cw - 0.05, s * cw + 0.05)
        m.box("window", s * cl - 0.05, s * cl + 0.05, cy + 0.8, cy + 3.6, -2.0, 2.0)
    # The jambs' lines: a darker band up each leg's inner face, the great arch's frame.
    for s in (-1, 1):
        m.box("concrete", *sorted((s * AZ_ARCH_HALF, s * (AZ_ARCH_HALF + 0.4))), 1.0, AZ_SPRING, -AZ_HALF_W + 1.0, AZ_HALF_W - 1.0)


def azadi(m):
    azadi_real(m)
    finish(m, AZADI_ID)


AZ_LAT2, AZ_LON2 = origin_at(azadi, AZADI_ID, AZ_LAT, AZ_LON, AZ_HEADING)


@landmark(
    AZADI_ID, "Azadi Tower",
    "Tehran's monument on Azadi Square, finished in 1971 as the Shahyad Tower (Hossein Amanat): 45 m high and 63 m long, a "
    "pale mass that tapers from four splayed feet to a crown, with a great pointed arch through it. Open to visitors. "
    + RIGHTS_NOTE,
    "Azadi Tower",
    dict(latitude=AZ_LAT2, longitude=AZ_LON2, heading_deg=AZ_HEADING, osm="relation/7814369"),
    storeys=7, jobs=40, basement_levels=1, depth_m=6.0)
def azadi_tower(m):
    azadi(m)


attraction(AZADI_ID, 2000, 9, 17, 5, 60, False, "OSM: tourism=attraction; the hours, ticket and capacity are estimates.")


# =============================================================================
# Si-o-se-pol, Isfahan
# =============================================================================

SIOSEPOL_ID = "si-o-se-pol"
SP_LEN, SP_W = 295.6, 13.5                    # OSM way 757378380's outline (Wikidata: 297.76 by 13.75)
SP_ARCHES, SP_SPAN = 33, 5.6                  # the name's 33 arches; the span from Wikidata
SP_PIER = (SP_LEN - SP_ARCHES * SP_SPAN) / (SP_ARCHES + 1)   # piers and the end abutments alike (estimate): 3.26 m
SP_SPRING, SP_CROWN = 2.5, 6.0                # the arches (estimates)
SP_DECK = 8.5                                 # the walkway above the river bed (estimate)
SP_TOP = 14.0                                 # the arcades' top (estimate)
SP_GALLERY = 2.75                             # each arcade's depth across the bridge (estimate)
SP_LAT, SP_LON, SP_HEADING = 32.644587, 51.6675143, 6.5


def sp_arches():
    """(z0, z1) of each arch, south to north."""
    z = -SP_LEN / 2 + SP_PIER
    out = []
    for _ in range(SP_ARCHES):
        out.append((z, z + SP_SPAN))
        z += SP_SPAN + SP_PIER
    return out


def sp_soffit(a, b, z):
    """A pointed arch between its springings a and b."""
    c, hw = (a + b) / 2, (b - a) / 2
    t = min(1.0, abs(z - c) / hw)
    return SP_SPRING + (SP_CROWN - SP_SPRING) * math.sqrt(max(0.0, 1.0 - t)) ** 0.9


def siosepol_real(m):
    hw = SP_W / 2
    half = SP_LEN / 2
    arches = sp_arches()
    inner = hw - SP_GALLERY
    # The piers and the end abutments, to the walkway.
    edges = [-half] + [v for a, b in arches for v in (a, b)] + [half]
    for k in range(0, len(edges), 2):
        m.box("brick_yellow", -hw, hw, 0.0, SP_DECK - 0.3, edges[k], edges[k + 1])
    # The vaults: slices from each arch's soffit to the walkway.
    for a, b in arches:
        n = 6
        for k in range(n):
            za, zb = a + (b - a) * k / n, a + (b - a) * (k + 1) / n
            ym = max(sp_soffit(a, b, za), sp_soffit(a, b, zb))
            m.box("brick_yellow", -hw, hw, ym, SP_DECK - 0.3, za, zb)
    # The walkway, paved, between the arcades.
    m.box("paving", -inner, inner, SP_DECK - 0.3, SP_DECK, -half, half)
    # The arcades along both sides: an outer and an inner row of posts over the piers, the floor, a roof slab.
    for s in (-1, 1):
        x0, x1 = sorted((s * inner, s * hw))
        m.box("brick_brown", x0, x1, SP_DECK - 0.3, SP_DECK, -half, half)
        m.box("brick_yellow", x0, x1, SP_TOP - 1.6, SP_TOP, -half, half)
        for k in range(0, len(edges), 2):
            for xa, xb in (sorted((s * (hw - 0.7), s * hw)), sorted((s * inner, s * (inner + 0.7)))):
                m.box("brick_yellow", xa, xb, SP_DECK, SP_TOP - 1.6, edges[k], edges[k + 1])
        # the arched heads of the openings: corbels narrowing each opening under the band, on both faces
        for a, b in arches:
            for xa, xb in (sorted((s * (hw - 0.7), s * hw)), sorted((s * inner, s * (inner + 0.7)))):
                for za, zb in ((a, a + 1.0), (b - 1.0, b)):
                    m.box("brick_yellow", xa, xb, SP_TOP - 2.8, SP_TOP - 1.6, za, zb)
    # The parapet along the arcades' roof.
    for s in (-1, 1):
        m.box("brick_brown", *sorted((s * (hw - 0.4), s * hw)), SP_TOP, SP_TOP + 0.8, -half, half)


def siosepol(m):
    siosepol_real(m)
    finish(m, SIOSEPOL_ID)


SP_LAT2, SP_LON2 = origin_at(siosepol, SIOSEPOL_ID, SP_LAT, SP_LON, SP_HEADING)


@landmark(
    SIOSEPOL_ID, "Si-o-se-pol",
    "Isfahan's arched bridge over the Zayanderud, finished in 1602 (Allahverdi Khan Bridge): 296 m long and 13.5 m wide "
    "on 33 arches, the number its name gives, with arcades along both sides of its walkway. Pedestrians and cyclists share "
    "it; the river under it is often dry.",
    "Si-o-se-pol",
    dict(latitude=SP_LAT2, longitude=SP_LON2, heading_deg=SP_HEADING, osm="way/757378380"),
    storeys=1, jobs=0, basement_levels=0, depth_m=6.0)
def si_o_se_pol(m):
    siosepol(m)


def sp_tables():
    half = SP_LEN / 2
    arches = sp_arches()
    edges = [-half] + [v for a, b in arches for v in (a, b)] + [half]
    piers = [((edges[k] + edges[k + 1]) / 2, (edges[k + 1] - edges[k]) / 2) for k in range(0, len(edges), 2)]
    # Symmetric about its axis, so the mirror leaves x as drawn; the recentring's shift (nought here) is taken off.
    sx, sz = SHIFTS[SIOSEPOL_ID]
    solids = [(-sx, z - sz, SP_W / 2, hz, SP_CROWN) for z, hz in piers[1:-1]]
    out = [
        "[deck-path]",
        'network = "path"',
        'preset = "core.shared-path"',
        f"line = {rows([(-sx, SP_DECK, -half + 1.0 - sz), (-sx, SP_DECK, half - 1.0 - sz)])}",
        "",
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows([(-half + 1.0 - sz, SP_CROWN), (half - 1.0 - sz, SP_CROWN)])}",
        f"deck_half_width_m = {num(SP_W / 2)}",
        f"deck_x = {num(-sx)}",
        f"deck_depth_m = {num(SP_TOP + 0.8 - SP_CROWN)}",
        "",
    ]
    return "\n".join(out) + "\n"


EXTRA[SIOSEPOL_ID] = sp_tables()
attraction(SIOSEPOL_ID, 20000, 0, 24, 0, 45, True, "OSM: tourism=attraction; free and always open, and the capacity, are estimates.")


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
        text = f.read().replace("europe_city.py", "landmarks_ir.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
