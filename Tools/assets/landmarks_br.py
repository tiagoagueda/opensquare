#!/usr/bin/env python3
"""Generates the base game's landmarks of Brazil.

    python3 Tools/assets/landmarks_br.py [--list]

core.landmarks-br: unique landmarks that stand for real structures in Brazil, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the list (entries 133, 134 and 135). Built as
landmarks_north_europe.py is (its helpers are copied here, not imported, so the two packs stay independent); the models are
original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources: OpenStreetMap (the OSM API, read on 8 December 2026) for the geometry (every position, heading, outline and length) and
for lane counts and speed limits, and Wikidata (its SPARQL endpoint, the same day) for heights, and for spans where OSM has none.
Where the two disagree, OSM's geometry and Wikidata's heights are used and the disagreement is noted below. Everything marked
"estimated" or "stylised" is in neither. Approach viaducts and interchange ramps are not built: they are built in the game by
snapping ordinary viaducts to the deck ends (issue #925).

- Cristo Redentor, Corcovado, Rio de Janeiro (1931; rights: Paul Landowski, its sculptor, died in 1961, and the Archdiocese of
  Rio de Janeiro licenses its image). Wikidata (Q79961): the statue 30.1 m high on a pedestal 8 m high (38.1 m in all), 1 145 t,
  the summit 710 m above the sea. OSM: node 4919986733 (man_made=monument, wikidata Q79961) is the origin. The chapel inside the
  pedestal (way 105667349, about 8.6 m across) is square to bearings 81 and 171 degrees: those are the pedestal's axes, and the
  heading is 81 (the statue faces east, over the bay, away from the station and the terraces west of it, which is an estimate
  of which of the four faces is the front). Estimated: the arms' span (28 m), the pedestal's side (9.6 m, a little more than the
  chapel's outline), the robe's and the head's sizes, the paved platform round it (20 m square). Symmetric, no mirror.
  RIGHTS: Landowski's statue (with Heitor da Silva Costa and Gheorghe Leonida) is a protected work whose image the archdiocese
  licenses; the model is a plain mass from the published overall dimensions, a robed figure with its arms out, with no face,
  folds or detail, not a replica; the owner must do the rights check before release.
- Ponte Rio-Niterói (officially Ponte Presidente Costa e Silva, 1974). Wikidata (Q1367127): 13 300 m, main span 300 m, 72 m high.
  OSM: the BR-101 motorway on the bridge is two one-way ways 12.6 m apart (10.2 to 15.1) along the whole length, each with four
  lanes and maxspeed 80 from end to end (towards Niterói: ways 1132520299, 1064954353, 5082900, 37312440, 252031742, 156662355,
  44688865 and 44688876; towards Rio: 37312439, 44688825, 168631823, 44688777 and 168631817), lit except over the Niterói
  channel (44688865, 44688876, 168631817 and 44688777 carry no lit tag). The alignment is the middle line between the two
  carriageways (sampled every 25 m, simplified to within 0.5 m). The ways tagged bridge run 9 109 m from the Caju interchange,
  where the Niterói-bound carriageway's two ramps meet (node 3442787388; west of it each direction splits into ramps of the
  interchange, not built), to Niterói, then 173 m on land (168631815 and 156662385, not built) and 1 404 m more over the
  channel to the Niterói shore: 10.5 km of bridge in OSM, the length the model has and its descriptions give. Wikidata's 13.3 km
  is the official length with the ramps at both ends. Those links (the Caju interchange's ramps at the Rio end and the ramps at
  Niterói) are not built: they are left for issue #925, which builds them in the game from ordinary viaducts snapped to the
  pieces' ends. The ten pieces are all of the structure OSM tags as bridge; the "approach" in some of their names is the
  bridge's own concrete viaduct over the bay, not an approach.
  The navigation spans come from the OSM seamarks: the main opening (seamark 18408, "bridge", clearance 63 m, 60 safe)
  between the notices at chainage 6 911 and 7 188 m, two side openings with 60 m of clearance (6 701 to 6 885 m and 7 214 to
  7 394 m), so piers at 6 698, 6 898, 7 198 and 7 398 m: steel spans of 200, 300 and 200 m (Wikidata's 300 m main span). The
  ways over them carry maxheight:marine 60. Over the Niterói channel three openings with 19 m of clearance (seamarks between
  chainage 191 and 416 m of the last stretch). The road is 72 m above the sea at the main span (Wikidata's height), its girder's
  underside 63 m (the seamark). Estimated: the deck's width (26 m: the two carriageways 12.6 m apart), the lane width (3 m), the
  road's level elsewhere (66.5 m at the ends of the steel spans, 69 m over the side openings' middles, falling at 4.05 per cent
  to 22 m at chainage 5 600 m and to 12 m at the Caju end, and at 3.4 per cent to 8 m at the land; 8 m at both ends of the
  channel stretch and 24 m over its openings), the girders' depth (9 m steel, 5 m concrete), the concrete spans (stylised:
  about 80 m), the piers. Built in ten pieces joined end to end along the middle line, as the Oresund Bridge is in
  landmarks_north_europe.py (see "Bridges in pieces" there): the main piece is the three steel spans.
- Ponte Hercílio Luz, Florianópolis (1926). Wikidata (Q1500721): 821 m, main span 340 m, 75 m high (taken as the towers' tops
  above the sea). The length used is OSM's (the road's line, 816 m, abutment to abutment), not Wikidata's 821 m; the main span is
  Wikidata's, as OSM does not place the towers. OSM: way 376367899 (man_made=bridge, bridge:structure=suspension; its outline 12.4 to 13.7 m wide), the road
  on it (way 687688904: 816 m, secondary, two lanes, two-way, maxspeed 40, surface metal, sidewalk no), a cycleway on its north
  side (way 759601958, 4.45 m from the road's line, foot designated, segregated no) and a path on its south side (way 759601959,
  4.1 to 4.4 m from it, foot and bicycle designated, segregated yes): both are for walking and cycling, so both are path decks
  of core.shared-path. The road's line is the alignment: straight for 734 m bearing 76.7 degrees, bending
  north-west over its last 82 m on the mainland (west) side; heading from the mainland to the island. The coastlines cross it at
  chainage 177 and 605 m. Estimated: the towers' places (the main span centred on the water between those coastlines: towers at
  221 and 561 m), the anchorages (100 m behind the towers), the road's level (32 m at mid-span, 30 at the towers, 26 at the
  anchorages, 12 and 14 m at the ends), the towers' legs and bracing, the eyebar chains' sag (down to the deck at mid-span, where
  they become the stiffening truss's top chord, as in Steinman's design), the truss's diagonals, the approach trusses and
  their piers (about 40 m apart). Drawn in real axes and mirrored (the bend and the two different paths make it asymmetric).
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
SCRIPT = "Tools/assets/landmarks_br.py"

PACK_ID = "core.landmarks-br"
PACK = dict(
    name="Landmarks of Brazil",
    description="Unique landmarks of Brazil at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of Brazil, placed once per map, at their real place on real maps.",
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


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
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


def attraction(capacity, open_h, close_h, ticket, stay, outdoor):
    return "\n".join([
        "[attraction]",
        'kind = "landmark"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {open_h}",
        f"close = {close_h}",
        'days = "daily"',
        f"ticket = {ticket}",
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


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


# ---- bridges in pieces (as in landmarks_north_europe.py) ----------------------------------------------------------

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


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure):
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
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0, visitors=0,
        basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False, build=full,
        real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks):
    """[clearance] and the decks of a piece, in real axes before the bend. solids: (x, z, half_x, half_z, top); deck:
    (z, underside); decks: [(name, header lines, [(x, y, z) ...])]."""
    out = ["[clearance]"]
    sol = []
    for x, z, hx, hz, top in solids:
        gx, gz = at(x, z)
        sol.append((gx, gz, hx, hz, top))
    out.append(f"solids = {rows(sol)}")
    dk = []
    for z, y in deck:
        gx, gz = at(0.0, z)
        dk.append((gx, gz, y))
    out.append(f"deck = {rows(dk)}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        out.append("line = " + rows([(at(x, z)[0], y, at(x, z)[1]) for x, y, z in pts]))
        out.append("")
    return "\n".join(out)


# =============================================================================
# Cristo Redentor, Corcovado (rights: stylised from published overall dimensions only)
# =============================================================================

CRISTO_ID = "cristo-redentor"
CR_PEDESTAL = 8.0                 # Wikidata
CR_STATUE = 30.1                  # Wikidata
CR_TOP = CR_PEDESTAL + CR_STATUE  # 38.1 m
CR_SPAN = 28.0                    # the arms' span: estimated
CR_LAT, CR_LON, CR_HEADING = -22.9519173, -43.2104585, 81.0


@landmark(
    CRISTO_ID, "Christ the Redeemer",
    "The statue of Christ with open arms on the summit of Corcovado, 710 m above Rio de Janeiro, completed in 1931: reinforced "
    "concrete clad in soapstone, 30.1 m high on an 8 m pedestal that holds a small chapel, reached by the rack railway and "
    "visited by people from all over the world. The model is a stylised mass from the published overall dimensions, not a replica.",
    "Christ the Redeemer",
    dict(latitude=CR_LAT, longitude=CR_LON, heading_deg=CR_HEADING, osm="node/4919986733"),
    storeys=1, jobs=20, basement_levels=0, depth_m=4.0)
def cristo_redentor(m):
    """Symmetric about its axis (+Z, the front, towards bearing 81: estimated, see the docstring); no mirror. The pedestal and
    the statue's heights are Wikidata's; the arms' span, the pedestal's side and the platform are estimates."""
    m.cbox("paving", 0.0, 0.0, 20.0, 20.0, -0.6, 0.05)                         # the summit's platform
    m.cbox("concrete_light", 0.0, 0.0, 11.0, 11.0, 0.05, 1.2)                  # the plinth's steps
    m.cbox("concrete_light", 0.0, 0.0, 9.6, 9.6, 1.2, CR_PEDESTAL - 0.6)       # the pedestal with the chapel
    m.cbox("concrete", 0.0, 0.0, 10.2, 10.2, CR_PEDESTAL - 0.6, CR_PEDESTAL)   # its cornice
    m.box("door", -1.0, 1.0, 1.2, 4.2, 4.8, 4.85)                              # the chapel's door
    y0 = CR_PEDESTAL
    # The robe: a tapering mass to the waist, the chest and the shoulders.
    m.frustum("concrete_light", 0.0, 0.0, 3.2, 2.9, y0, y0 + 2.0, seg=10, rz0=2.6, rz1=2.4)
    m.frustum("concrete_light", 0.0, 0.0, 2.9, 2.5, y0 + 2.0, y0 + 16.0, seg=10, rz0=2.4, rz1=2.0)
    m.frustum("concrete_light", 0.0, 0.0, 2.5, 2.9, y0 + 16.0, y0 + 22.5, seg=10, rz0=2.0, rz1=2.1)
    m.frustum("concrete_light", 0.0, 0.0, 2.9, 2.2, y0 + 22.5, y0 + 24.2, seg=10, rz0=2.1, rz1=1.8)
    # The arms held out level, the sleeves hanging under them, the hands.
    ya = y0 + 22.6
    for s in (-1, 1):
        m.beam("concrete_light", (s * 2.4, ya, 0.0), (s * (CR_SPAN / 2 - 1.2), ya - 0.3, 0.0), 1.9)
        p = [(s * 2.4, ya - 1.0, -0.7), (s * 9.5, ya - 1.2, -0.7), (s * 9.5, ya - 1.2, 0.7), (s * 2.4, ya - 1.0, 0.7),
             (s * 2.4, ya - 6.5, -0.7), (s * 9.5, ya - 2.4, -0.7), (s * 9.5, ya - 2.4, 0.7), (s * 2.4, ya - 6.5, 0.7)]
        m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("concrete_light", min(s * (CR_SPAN / 2 - 1.3), s * CR_SPAN / 2), max(s * (CR_SPAN / 2 - 1.3), s * CR_SPAN / 2),
              ya - 1.6, ya + 0.4, -0.5, 0.5)
    # The neck and the head, to the 38.1 m.
    m.frustum("concrete_light", 0.0, 0.0, 0.9, 0.8, y0 + 24.2, y0 + 27.0, seg=8)
    m.ellipsoid("concrete_light", 0.0, CR_TOP - 1.75, 0.15, 1.35, 1.75, 1.5, seg=10, rings=5)


EXTRA[CRISTO_ID] = attraction(3000, 8, 19, 25, 60, True)    # hours from the railway's route (OSM 08:30-19:00); ticket and stay estimated


# =============================================================================
# Ponte Rio-Niterói (Ponte Presidente Costa e Silva, 1974), in ten pieces
# =============================================================================

RN_ID = "ponte-rio-niteroi"
# The middle line between the two carriageways, from the Caju end (where the Niterói-bound carriageway's ramps meet) to the land
# at Niterói (A), and from that land over the Niterói channel to the shore (B). See the docstring.
RN_A = [(-22.8839131, -43.2159299), (-22.8825552, -43.2146492), (-22.8810089, -43.2132326), (-22.8762551, -43.2087550),
        (-22.8733512, -43.2060582), (-22.8714788, -43.2043036), (-22.8711407, -43.2039775), (-22.8709778, -43.2038082),
        (-22.8706572, -43.2034658), (-22.8703470, -43.2031079), (-22.8700480, -43.2027428), (-22.8699045, -43.2025505),
        (-22.8696351, -43.2021574), (-22.8693741, -43.2017583), (-22.8692500, -43.2015478), (-22.8690197, -43.2011292),
        (-22.8688013, -43.2007004), (-22.8686991, -43.2004813), (-22.8684218, -43.1998125), (-22.8683355, -43.1995840),
        (-22.8682527, -43.1993584), (-22.8681088, -43.1988892), (-22.8679824, -43.1984209), (-22.8678655, -43.1979463),
        (-22.8677703, -43.1974701), (-22.8677003, -43.1969847), (-22.8676438, -43.1964985), (-22.8676221, -43.1962525),
        (-22.8675990, -43.1957617), (-22.8675885, -43.1950277), (-22.8675955, -43.1947820), (-22.8676228, -43.1942929),
        (-22.8682328, -43.1874916), (-22.8697303, -43.1709783), (-22.8702726, -43.1649062), (-22.8705659, -43.1617498),
        (-22.8708774, -43.1581050), (-22.8713956, -43.1525216), (-22.8714983, -43.1513057), (-22.8729915, -43.1347591)]
RN_B = [(-22.8731334, -43.1330673), (-22.8734433, -43.1299133), (-22.8739222, -43.1245708), (-22.8739953, -43.1238415),
        (-22.8740576, -43.1233562), (-22.8741424, -43.1228734), (-22.8742450, -43.1223949), (-22.8743685, -43.1219234),
        (-22.8745070, -43.1214556), (-22.8746670, -43.1209971), (-22.8748417, -43.1205475), (-22.8751286, -43.1198790),
        (-22.8752445, -43.1196457)]
RN_LINE_A = Alignment(RN_A)
RN_LINE_B = Alignment(RN_B)
RN_STEEL = (6698.0, 6898.0, 7198.0, 7398.0)    # piers of the steel spans: 200 + 300 + 200 m (from the seamarks' openings)
RN_DECK = 72.0                                  # the road at mid-span (Wikidata's height)
RN_STEEL_DEPTH = 9.0                            # road to the girder's underside: 72 - 63 m (the seamark's clearance)
RN_CONCRETE_DEPTH = 5.0                         # estimate
RN_HALF = 13.0                                  # estimate: the carriageways 12.6 m apart
RN_ROAD_A = [(0.0, 12.0), (5600.0, 22.0), (RN_STEEL[0], 66.5), (RN_STEEL[1], 71.5), ((RN_STEEL[1] + RN_STEEL[2]) / 2, RN_DECK),
             (RN_STEEL[2], 71.5), (RN_STEEL[3], 66.5), (RN_LINE_A.length, 8.0)]
RN_ROAD_B = [(0.0, 8.0), (190.0, 24.0), (420.0, 24.0), (RN_LINE_B.length, 8.0)]
RN_WEST_SPANS = 84                              # concrete spans from the Caju end to the steel spans (stylised)
RN_EAST_SPANS = 21
RN_B_SPANS = 18
RN_WEST_CUTS = (0, 20, 25, 30, 36, 60, RN_WEST_SPANS)   # the Rio approach's pieces, in spans: short ones in the curve (at most 12.5 degrees of bend)
RN_B_CUT = 13                                   # the channel stretch in two pieces, at the 13th pier


def rn_piers(t0, t1, n):
    return [t0 + (t1 - t0) * k / n for k in range(n + 1)]


def rn_girder(m, road, ta, tb, tm, depth, mat):
    """One span's deck: the road slab with its cantilevers, the box under it, the parapets and the median barrier."""
    za, zb = ta - tm, tb - tm
    ya, yb = road(ta), road(tb)
    deckbox(m, "asphalt", -RN_HALF, RN_HALF, za, ya - 0.6, ya, zb, yb - 0.6, yb)
    deckbox(m, mat, -6.5, 6.5, za, ya - depth, ya - 0.6, zb, yb - depth, yb - 0.6)
    deckbox(m, "concrete_light", -0.3, 0.3, za, ya, ya + 0.9, zb, yb, yb + 0.9)
    for s in (-1, 1):
        x0, x1 = sorted((s * (RN_HALF - 0.35), s * RN_HALF))
        deckbox(m, "concrete_light", x0, x1, za, ya, ya + 1.0, zb, yb, yb + 1.0)


def rn_pier(m, road, t, tm, depth, half_x, half_z):
    z = t - tm
    y1 = road(t) - depth
    m.box("concrete", -half_x, half_x, -6.0, y1 - 1.5, z - half_z, z + half_z)
    m.box("concrete_dark", -7.0, 7.0, y1 - 1.5, y1, z - half_z - 0.5, z + half_z + 0.5)
    if y1 > 6.0:
        m.box("concrete_dark", -half_x - 2.0, half_x + 2.0, -6.0, 2.5, z - half_z - 2.0, z + half_z + 2.0)   # the footing at the water


def rn_lamp(m, pid, road, t, tm):
    z = t - tm
    y = road(t) + 0.9
    m.box("steel", -0.12, 0.12, y, y + 11.0, z - 0.12, z + 0.12)
    m.box("light_warm", -1.6, 1.6, y + 11.0, y + 11.4, z - 0.3, z + 0.3)
    lamp_light(pid, 0.0, y + 11.2, z)


def rn_build(pid, line_road, t0, t1, piers, lit):
    def build(m):
        tm = (t0 + t1) / 2
        for ta, tb in zip(piers, piers[1:]):
            steel = ta >= RN_STEEL[0] - 1.0 and tb <= RN_STEEL[3] + 1.0 and line_road is rn_road_a
            rn_girder(m, line_road, ta, tb, tm, RN_STEEL_DEPTH if steel else RN_CONCRETE_DEPTH, "paint_grey" if steel else "concrete")
        for t in piers:
            big = line_road is rn_road_a and any(abs(t - p) < 1.0 for p in RN_STEEL)
            rn_pier(m, line_road, t, tm, RN_STEEL_DEPTH if big else RN_CONCRETE_DEPTH, 8.0 if big else 4.5, 4.0 if big else 1.6)
        if lit:
            for ta, tb in zip(piers, piers[1:]):
                rn_lamp(m, pid, line_road, (ta + tb) / 2, tm)
    return build


def rn_road_a(t):
    return lerp_table(RN_ROAD_A, t)


def rn_road_b(t):
    return lerp_table(RN_ROAD_B, t)


def rn_tables(line_road, t0, t1, piers, at):
    tm = (t0 + t1) / 2
    solids, deck = [], []
    for t in piers:
        big = line_road is rn_road_a and any(abs(t - p) < 1.0 for p in RN_STEEL)
        depth = RN_STEEL_DEPTH if big else RN_CONCRETE_DEPTH
        solids.append((0.0, t - tm, 8.0 if big else 4.5, 4.0 if big else 1.6, line_road(t) - depth - 1.5))
        deck.append((t - tm, line_road(t) - depth))
    if line_road is rn_road_a and t0 <= RN_STEEL[1] and t1 >= RN_STEEL[2]:
        mid = (RN_STEEL[1] + RN_STEEL[2]) / 2
        deck.append((mid - tm, RN_DECK - RN_STEEL_DEPTH))
        deck.sort()
    ts = sorted(set(piers) | ({(RN_STEEL[1] + RN_STEEL[2]) / 2} if line_road is rn_road_a and t0 <= RN_STEEL[1] and t1 >= RN_STEEL[2] else set()))
    decks = [("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [4, 4]", "lane_width_m = 3.0", "speed_kmh = 80"],
              [(0.0, line_road(t), t - tm) for t in ts])]
    return bridge_tables(at, solids, deck, RN_HALF, RN_CONCRETE_DEPTH + 1.5 if line_road is rn_road_b or t1 < RN_STEEL[0] or t0 > RN_STEEL[3] else RN_STEEL_DEPTH + 1.5, decks)


def rn_register():
    west = rn_piers(0.0, RN_STEEL[0], RN_WEST_SPANS)
    east = rn_piers(RN_STEEL[3], RN_LINE_A.length, RN_EAST_SPANS)
    chan = rn_piers(0.0, RN_LINE_B.length, RN_B_SPANS)
    cuts = RN_WEST_CUTS
    pieces = []
    for k in range(len(cuts) - 1):
        ps = west[cuts[k]:cuts[k + 1] + 1]
        osm = "way/1064954353" if k == 0 else "way/5082900"
        pieces.append((f"{RN_ID}-rio-{k + 1}", f"Rio-Niterói Bridge, Rio approach {k + 1}", RN_LINE_A, rn_road_a, ps, osm, True,
                       f"a concrete viaduct of {ps[-1] - ps[0]:.0f} m on piers about 80 m apart"))
    pieces.append((RN_ID, "Rio-Niterói Bridge, navigation spans", RN_LINE_A, rn_road_a, list(RN_STEEL), "way/37312440", True,
                   "the three steel spans over the shipping channel, 200, 300 and 200 m, the road 72 m above the sea and 63 m of "
                   "clearance under the main span"))
    pieces.append((f"{RN_ID}-niteroi-1", "Rio-Niterói Bridge, Niterói approach", RN_LINE_A, rn_road_a, east, "way/37312440", True,
                   f"a concrete viaduct of {east[-1] - east[0]:.0f} m descending from the steel spans to the land at Niterói"))
    pieces.append((f"{RN_ID}-niteroi-2", "Rio-Niterói Bridge, Niterói channel 1", RN_LINE_B, rn_road_b, chan[:RN_B_CUT + 1],
                   "way/44688865", False,
                   f"{chan[RN_B_CUT]:.0f} m over the channel at Niterói, with 19 m of clearance under three spans"))
    pieces.append((f"{RN_ID}-niteroi-3", "Rio-Niterói Bridge, Niterói channel 2", RN_LINE_B, rn_road_b, chan[RN_B_CUT:],
                   "way/44688876", False,
                   f"the last {chan[-1] - chan[RN_B_CUT]:.0f} m, curving south-east to the shore at Niterói"))
    for pid, name, line, road, ps, osm, lit, what in pieces:
        t0, t1 = ps[0], ps[-1]
        where = (f"chainage {t0:.0f} to {t1:.0f} m from the Rio end" if line is RN_LINE_A
                 else "after a short stretch on land at Niterói")
        register_piece(
            pid, name,
            f"A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in "
            f"all ({where}): {what}. It carries the BR-101 motorway, four lanes each way, 80 km/h. Joins its neighbours end to end.",
            "Rio-Niterói Bridge", osm, line, t0, t1, rn_build(pid, road, t0, t1, ps, lit),
            lambda at, road=road, t0=t0, t1=t1, ps=ps: rn_tables(road, t0, t1, ps, at),
            dict(road_speed_kmh=80, datum="sea"))


rn_register()


# =============================================================================
# Ponte Hercílio Luz, Florianópolis (1926)
# =============================================================================

HL_ID = "ponte-hercilio-luz"
# The road's line (way 687688904), from the mainland (west) to the island (east).
HL_LINE = Alignment([(-27.5945985, -48.5699129), (-27.5946165, -48.569426), (-27.5946108, -48.5692788), (-27.594584, -48.569082),
                     (-27.5930699, -48.5618313)])
HL_END = HL_LINE.length
HL_TOWERS = (220.8, 560.8)           # estimate: the 340 m main span centred on the water between the coastlines (chainage 177 and 605)
HL_ANCHORS = (120.8, 660.8)          # estimate
HL_TOP = 75.0                        # Wikidata
HL_HALF = 6.3                        # the OSM outline, 12.4 to 13.7 m wide
HL_CHAIN_X = 6.7
HL_ROAD = [(0.0, 12.0), (HL_ANCHORS[0], 26.0), (HL_TOWERS[0], 30.0), ((HL_TOWERS[0] + HL_TOWERS[1]) / 2, 32.0), (HL_TOWERS[1], 30.0),
           (HL_ANCHORS[1], 26.0), (HL_END, 14.0)]
HL_DEPTH = 2.0                       # road to the floor's underside (estimate)
HL_PATH_NORTH, HL_PATH_SOUTH = -4.45, 4.25   # the cycleway and the path, from the road's line (OSM); real axes, +X to the south


def hl_road(t):
    return lerp_table(HL_ROAD, t)


def hl_chain(t):
    """The eyebar chains' height: a parabola from the towers' saddles down to the deck at mid-span; straight over the side spans."""
    p0, p1 = HL_TOWERS
    saddle = HL_TOP - 2.0
    if p0 <= t <= p1:
        u = (t - (p0 + p1) / 2) / ((p1 - p0) / 2)
        low = hl_road((p0 + p1) / 2) + 1.2
        return low + (saddle - low) * u * u
    if HL_ANCHORS[0] <= t < p0:
        u = (p0 - t) / (p0 - HL_ANCHORS[0])
        return saddle + (hl_road(HL_ANCHORS[0]) + 1.2 - saddle) * u
    if p1 < t <= HL_ANCHORS[1]:
        u = (t - p1) / (HL_ANCHORS[1] - p1)
        return saddle + (hl_road(HL_ANCHORS[1]) + 1.2 - saddle) * u
    return hl_road(t) + 1.2


def hl_approach_piers():
    west = [HL_ANCHORS[0] * k / 3 for k in range(4)]
    n = 4
    east = [HL_ANCHORS[1] + (HL_END - HL_ANCHORS[1]) * k / n for k in range(n + 1)]
    return west, east


def hl_real(m):
    tm = HL_END / 2
    # The floor: the steel road between the two concrete paths, in sections along the grade.
    n = 40
    ts = [HL_END * k / n for k in range(n + 1)]
    for a, b in zip(ts, ts[1:]):
        ya, yb = hl_road(a), hl_road(b)
        za, zb = a - tm, b - tm
        deckbox(m, "steel", -2.9, 2.9, za, ya - 0.4, ya, zb, yb - 0.4, yb)
        for x0, x1 in ((-HL_HALF, -2.9), (2.9, HL_HALF)):
            deckbox(m, "concrete_light", x0, x1, za, ya - 0.4, ya + 0.15, zb, yb - 0.4, yb + 0.15)
        deckbox(m, "paint_silver", -HL_HALF, HL_HALF, za, ya - HL_DEPTH, ya - 0.4, zb, yb - HL_DEPTH, yb - 0.4)
        for s in (-1, 1):
            x0, x1 = sorted((s * (HL_HALF - 0.12), s * HL_HALF))
            deckbox(m, "steel", x0, x1, za, ya + 0.15, ya + 1.2, zb, yb + 0.15, yb + 1.2)
    # The eyebar chains in two planes, the hangers, and the stiffening truss where the chain comes down to the deck.
    cts = sorted(set([HL_ANCHORS[0]] + [HL_ANCHORS[0] + (HL_TOWERS[0] - HL_ANCHORS[0]) * k / 5 for k in range(1, 5)]
                     + [HL_TOWERS[0] + (HL_TOWERS[1] - HL_TOWERS[0]) * k / 20 for k in range(21)]
                     + [HL_TOWERS[1] + (HL_ANCHORS[1] - HL_TOWERS[1]) * k / 5 for k in range(1, 6)]))
    for s in (-1, 1):
        x = s * HL_CHAIN_X
        for a, b in zip(cts, cts[1:]):
            m.beam("paint_silver", (x, hl_chain(a), a - tm), (x, hl_chain(b), b - tm), 1.1)
            m.beam("paint_silver", (x, hl_road(a) - HL_DEPTH + 0.3, a - tm), (x, hl_road(b) - HL_DEPTH + 0.3, b - tm), 0.8)
        for k, t in enumerate(cts):
            if abs(t - HL_TOWERS[0]) < 1.0 or abs(t - HL_TOWERS[1]) < 1.0:
                continue
            m.beam("paint_silver", (x, hl_chain(t), t - tm), (x, hl_road(t) - HL_DEPTH + 0.3, t - tm), 0.45)
            if k + 1 < len(cts) and hl_chain(t) - hl_road(t) < 26.0 and hl_chain(cts[k + 1]) - hl_road(cts[k + 1]) < 26.0:
                b = cts[k + 1]
                m.beam("paint_silver", (x, hl_chain(t), t - tm), (x, hl_road(b) - HL_DEPTH + 0.3, b - tm), 0.4)
    # The towers: two legs each, braced, on piers in the water.
    for tp in HL_TOWERS:
        z = tp - tm
        m.box("concrete", -10.0, 10.0, -4.0, 3.0, z - 5.0, z + 5.0)
        for s in (-1, 1):
            x = s * HL_CHAIN_X
            m.taper("paint_silver", 2.6, 1.6, 3.0, HL_TOP, z - 2.2, z + 2.2, z - 1.2, z + 1.2, cx=x)
            beacon(HL_ID, m, x, HL_TOP - 1.0, z)
        for yb in (hl_road(tp) - HL_DEPTH - 2.0, 52.0, HL_TOP - 4.0):
            m.box("paint_silver", -HL_CHAIN_X, HL_CHAIN_X, yb, yb + 1.6, z - 0.9, z + 0.9)
        for ya, yb in ((hl_road(tp) + 2.0, 52.0), (53.6, HL_TOP - 4.0)):
            m.beam("paint_silver", (-HL_CHAIN_X, ya, z), (HL_CHAIN_X, yb, z), 0.5)
            m.beam("paint_silver", (HL_CHAIN_X, ya, z), (-HL_CHAIN_X, yb, z), 0.5)
    # The anchorages, and the approach trusses' piers.
    for ta in HL_ANCHORS:
        z = ta - tm
        m.box("concrete", -9.0, 9.0, -4.0, hl_road(ta) - HL_DEPTH, z - 7.0, z + 7.0)
    west, east = hl_approach_piers()
    for t in west[1:-1] + east[1:-1]:
        z = t - tm
        for s in (-1, 1):
            m.box("paint_silver", s * 5.0 - 0.6, s * 5.0 + 0.6, -2.0, hl_road(t) - HL_DEPTH, z - 0.6, z + 0.6)
        m.box("paint_silver", -5.6, 5.6, hl_road(t) - HL_DEPTH - 1.0, hl_road(t) - HL_DEPTH, z - 0.8, z + 0.8)
        m.box("concrete", -7.0, 7.0, -2.0, 1.0, z - 2.0, z + 2.0)
    for t in (0.0, HL_END):
        z = t - tm
        m.box("concrete", -HL_HALF - 1.0, HL_HALF + 1.0, -2.0, hl_road(t) - HL_DEPTH, z - 3.0, z + 3.0)
    # The approaches' deck trusses under the floor: a Warren truss each side.
    for ps in west, east:
        for a, b in zip(ps, ps[1:]):
            for s in (-1, 1):
                x = s * (HL_HALF - 0.4)
                bot = lambda t: hl_road(t) - HL_DEPTH - 6.0
                top = lambda t: hl_road(t) - HL_DEPTH
                m.beam("paint_silver", (x, bot(a), a - tm), (x, bot(b), b - tm), 0.6)
                c = (a + b) / 2
                m.beam("paint_silver", (x, bot(a), a - tm), (x, top(c), c - tm), 0.45)
                m.beam("paint_silver", (x, top(c), c - tm), (x, bot(b), b - tm), 0.45)


def hl_tables(at):
    tm = HL_END / 2
    solids = []
    for tp in HL_TOWERS:
        for s in (-1, 1):
            solids.append((s * HL_CHAIN_X, tp - tm, 1.3, 2.2, HL_TOP))
    for ta in HL_ANCHORS:
        solids.append((0.0, ta - tm, 9.0, 7.0, hl_road(ta) - HL_DEPTH))
    west, east = hl_approach_piers()
    for t in west[1:-1] + east[1:-1]:
        solids.append((0.0, t - tm, 5.6, 0.8, hl_road(t) - HL_DEPTH - 6.0))
    ts = [HL_END * k / 20 for k in range(21)]
    ts = sorted(set(ts) | set(HL_TOWERS) | set(HL_ANCHORS))
    deck = [(t - tm, hl_road(t) - HL_DEPTH) for t in ts]
    decks = [
        ("road", ['network = "road"', 'preset = "core.rural-road"', "lanes = [1, 1]", "lane_width_m = 3.0", "speed_kmh = 40"],
         [(0.0, hl_road(t), t - tm) for t in ts]),
        ("path-north", ['network = "path"', 'preset = "core.shared-path"'], [(HL_PATH_NORTH, hl_road(t) + 0.15, t - tm) for t in ts]),
        ("path-south", ['network = "path"', 'preset = "core.shared-path"'], [(HL_PATH_SOUTH, hl_road(t) + 0.15, t - tm) for t in ts]),
    ]
    return bridge_tables(at, solids, deck, HL_HALF, HL_DEPTH + 6.0, decks)


register_piece(
    HL_ID, "Hercílio Luz Bridge",
    "The suspension bridge between the mainland and the island of Santa Catarina at Florianópolis, opened in 1926 and the "
    "longest in Brazil: 816 m, a main span of 340 m between two steel towers 75 m high, hung from chains of eyebars that come "
    "down to the deck at mid-span and form the top of its stiffening truss. Closed for decades and reopened in 2019, it carries "
    "a two-lane road at 40 km/h between two paths for walking and cycling.",
    "Hercílio Luz Bridge", "way/376367899", HL_LINE, 0.0, HL_END, hl_real, hl_tables, dict(road_speed_kmh=40, datum="sea"))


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
    ]
    if "heading_deg" in loc:
        lines.append(f"heading_deg = {num(loc['heading_deg'])}")
    if "osm" in loc:
        lines.append(f"osm = {quote(loc['osm'])}")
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
        text = f.read().replace("europe_city.py", "landmarks_br.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
