#!/usr/bin/env python3
"""Generates the base game's landmarks of South America beyond Brazil.

    python3 Tools/assets/landmarks_south_america.py [--list]

core.landmarks-south-america: unique landmarks that stand for real structures in the countries of South America with fewer than
three entries in docs/LANDMARKS_WORLD.md (Brazil has its own pack, core.landmarks-br), each placeable once per map ([landmark]
unique) and carrying its real-world position ([location]). See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS_WORLD.md (entries 143 and 149). Built as landmarks_north_europe.py is (its helpers are copied
here, not imported); the models are original and stylised, true to the scale of the figures below, never traced from drawings
or photographs.

Sources: OpenStreetMap (the OSM API, read on 8 December 2026) for positions, headings and outlines, Wikidata (its SPARQL
endpoint, the same day) for heights. Everything marked "estimated" or "stylised" is in neither. Names: the English name is the
asset's name ("Obelisk of Buenos Aires", "Las Lajas Sanctuary"), the local one its real name.

- Obelisco de Buenos Aires (Alberto Prebisch, 1936; rights: Prebisch died in 1970). Wikidata (Q831389) and OSM (way 1332861812,
  obelisk:height 67.5): 67.5 m high, 170 t. The OSM outline is a square 6.9 by 7.3 m (taken as 7.0 m a side), its sides on the
  meridian and the parallel (bearing 359.6 degrees): heading 0, its middle the origin. Square and symmetric, no mirror.
  Estimated: the side at the foot of the pyramidion (3.5 m), the pyramidion's height (4.5 m), the door and the four windows near
  the top. RIGHTS: Prebisch's monument; the model is a plain white tapering square shaft with a pyramid on top from the
  published height and the OSM outline, not a replica; the owner must do the rights check before release.
- Santuario de Las Lajas, Ipiales (Potosí), Colombia (Lucindo Espinosa, built 1916-1949). OSM: the church (way 531600820,
  "Santuario de Las Lajas", official_name "Parroquia de Nuestra Señora de las Lajas") stands on an arch bridge over the
  Guáitara (way 672326348, man_made=bridge, bridge:structure=arch), which carries the square in front of it. The church's
  outline is 34.6 m long on an axis bearing 40.3 degrees, its main entrance (node 9842768580) on the south-west side, so its front
  faces bearing 220.3: the heading. The nave is about 16.5 m wide on the south-east side of the outline, chapels on its
  north-west side widen it to 32.2 m at the back; the bridge runs 37 m south-west of the front and is 15.3 m wide. The origin
  is the middle of the model's box (drawn from the outline's south corner, OSM node at 0.8053833, -77.5860737). Wikidata
  (Q2227269) gives no size and OSM no height. Estimated: every height (the square and the church floor 45 m above the river, the
  nave's walls 18 m and its ridge 24 m above the floor, the tower 55 m to the top of its spire, 100 m above the river, the two
  front turrets 34 m), the arches (two, stylised) and the masonry under the church's back against the cliff, the river's level under them. Heights are above the river at the origin, as
  the Pont du Gard's are. Drawn in real axes and mirrored (the chapels make it asymmetric).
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
SCRIPT = "Tools/assets/landmarks_south_america.py"

PACK_ID = "core.landmarks-south-america"
PACK = dict(
    name="Landmarks of South America",
    description="Unique landmarks of South America beyond Brazil at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South America beyond Brazil, placed once per map, at their real place on real maps.",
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


def landmark(id, name, description, real_name, location, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=None))
        return fn
    return wrap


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


def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# Obelisco de Buenos Aires (rights: stylised from published overall dimensions only)
# =============================================================================

OBELISCO_ID = "obelisco-de-buenos-aires"
OB_H = 67.5                    # Wikidata and OSM
OB_SIDE = 7.0                  # the OSM outline, 6.9 by 7.3 m
OB_TOP_SIDE = 3.5              # estimated
OB_PYRAMID = 4.5               # estimated
OB_LAT, OB_LON = -34.6037093, -58.3816296


@landmark(
    OBELISCO_ID, "Obelisk of Buenos Aires",
    "The white obelisk on the Plaza de la República, where the Avenida 9 de Julio meets Corrientes, raised in 1936 for the "
    "fourth centenary of the city's first founding: 67.5 m high on a square base 7 m a side, with a door at its foot and four "
    "small windows near the top. The model is a stylised mass from the published overall dimensions, not a replica.",
    "Obelisco de Buenos Aires",
    dict(latitude=OB_LAT, longitude=OB_LON, heading_deg=0.0, osm="way/1332861812"),
    storeys=1, jobs=2, basement_levels=0, depth_m=4.0)
def obelisco(m):
    """Square and symmetric (+Z the front, north; no mirror). The height is Wikidata's and OSM's, the base the OSM outline's;
    the taper, the pyramidion and the openings are estimates."""
    shaft = OB_H - OB_PYRAMID
    m.cbox("concrete_light", 0.0, 0.0, OB_SIDE + 0.6, OB_SIDE + 0.6, 0.0, 0.4)
    a, b = OB_SIDE / 2, OB_TOP_SIDE / 2
    p = [(-a, 0.4, -a), (a, 0.4, -a), (a, 0.4, a), (-a, 0.4, a), (-b, shaft, -b), (b, shaft, -b), (b, shaft, b), (-b, shaft, b)]
    m.solid("paint_white", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.solid("paint_white", [(-b, shaft, -b), (b, shaft, -b), (b, shaft, b), (-b, shaft, b), (0.0, OB_H, 0.0)],
            [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])
    # the door on the front, and a small window on each face near the top
    m.box("door", -0.9, 0.9, 0.4, 3.4, a - 0.02, a + 0.05)
    yw = shaft - 3.0
    w = b + (a - b) * (3.0 / (shaft - 0.4))
    for s in (-1, 1):
        m.box("window", -0.5, 0.5, yw - 0.6, yw + 0.6, s * w - 0.08, s * w + 0.08)
        m.box("window", s * w - 0.08, s * w + 0.08, yw - 0.6, yw + 0.6, -0.5, 0.5)


# =============================================================================
# Santuario de Las Lajas, Ipiales
# =============================================================================

LAJAS_ID = "santuario-de-las-lajas"
LJ_HEADING = 220.3                   # the front, the south-west side of the OSM outline
LJ_CORNER = (0.8053833, -77.5860737) # the outline's south corner: the front's south-east end
LJ_FLOOR = 45.0                      # estimated: the square and the church floor above the river
LJ_LEN, LJ_NAVE_W, LJ_BACK_W = 34.6, 16.5, 32.2     # the OSM outline
LJ_BRIDGE = 37.0                     # the bridge's run south-west of the front (OSM), 15.3 m wide
LJ_TOWER_TOP = 100.0                 # estimated


def lajas_real(m):
    """Drawn in real axes from the outline's south corner: z along the axis towards the front (south-west, so the nave runs
    from z = 0 back to z = -34.6), x to the right of the front, i.e. to the north-west across the nave (0 to 16.5)."""
    f = LJ_FLOOR
    # The bridge: the square's deck from the far bank to the church, on two arches and three piers rising from the river.
    x0, x1 = -2.0, 15.3
    zs = (LJ_BRIDGE, 12.0, -14.0)
    for z in zs:
        m.box("render_grey", x0, x1, 0.0, f - 4.0, z - 3.0, z + 3.0)
    for za, zb in zip(zs, zs[1:]):
        # each arch: its crown 6 m under the deck, a half circle to the piers; the spandrel from the curve up to the deck
        n = 8
        span = za - zb
        rise = span / 2
        spring = f - 6.0 - rise
        for k in range(n):
            t0, t1 = k / n, (k + 1) / n
            ya = spring + rise * math.sin(math.pi * t0)
            yb = spring + rise * math.sin(math.pi * t1)
            deckbox(m, "render_grey", x0, x1, za - span * t0, ya, f - 1.0, za - span * t1, yb, f - 1.0)
    # Behind the last pier the church stands on masonry against the cliff, down to the river (stylised).
    m.box("concrete_dark", x0, LJ_BACK_W, 0.0, f - 1.0, -LJ_LEN, -14.0)
    deckbox(m, "paving", x0, x1, LJ_BRIDGE + 3.0, f - 1.0, f, -LJ_LEN, f - 1.0, f)
    for x in (x0, x1):                                   # the parapets of the square
        m.box("render_grey", x - 0.3, x + 0.3, f, f + 1.1, 0.5, LJ_BRIDGE + 3.0)
    # The nave, its walls and its pitched roof.
    wall = f + 18.0
    m.box("render_grey", 0.0, LJ_NAVE_W, f, wall, -LJ_LEN, -6.0)
    m.solid("slate", [(0.0, wall, -LJ_LEN), (LJ_NAVE_W, wall, -LJ_LEN), (LJ_NAVE_W, wall, -6.0), (0.0, wall, -6.0),
                      (LJ_NAVE_W / 2, f + 24.0, -LJ_LEN), (LJ_NAVE_W / 2, f + 24.0, -6.0)],
            [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
    for k in range(6):                                   # the buttresses and pinnacles of the south-east side
        z = -9.0 - 4.6 * k
        m.box("concrete_light", -1.2, 0.0, f, wall + 1.0, z - 0.5, z + 0.5)
        m.frustum("concrete_light", -0.6, z, 0.6, 0.0, wall + 1.0, wall + 4.0, seg=4)
        m.box("window", -0.05, 0.02, f + 6.0, f + 15.0, z - 2.8, z - 1.6)
    # The chapels on the north-west side, lower, widening the church to 32.2 m at the back (the OSM outline).
    m.box("render_grey", LJ_NAVE_W, 22.6, f, f + 12.0, -LJ_LEN, -12.4)
    m.box("render_grey", 22.6, LJ_BACK_W, f, f + 12.0, -LJ_LEN, -26.9)
    m.box("slate", LJ_NAVE_W, 22.6, f + 12.0, f + 12.6, -LJ_LEN, -12.4)
    m.box("slate", 22.6, LJ_BACK_W, f + 12.0, f + 12.6, -LJ_LEN, -26.9)
    # The front: a gabled facade, the central tower with its spire, two turrets at the corners.
    m.box("concrete_light", 0.0, LJ_NAVE_W, f, wall + 2.0, -6.0, 0.0)
    m.box("door", LJ_NAVE_W / 2 - 1.6, LJ_NAVE_W / 2 + 1.6, f, f + 6.0, 0.0, 0.08)
    m.box("window", LJ_NAVE_W / 2 - 2.2, LJ_NAVE_W / 2 + 2.2, f + 7.5, f + 11.9, 0.0, 0.08)            # the rose window
    cx, cz = LJ_NAVE_W / 2, -3.2
    m.cbox("concrete_light", cx, cz, 7.0, 6.4, wall + 2.0, f + 38.0)
    m.cbox("window", cx, cz, 7.1, 6.5, f + 30.0, f + 35.0)
    m.cbox("concrete_light", cx, cz, 7.6, 7.0, f + 38.0, f + 39.0)
    m.frustum("slate", cx, cz, 3.6, 0.15, f + 39.0, LJ_TOWER_TOP - 2.0, seg=8)
    m.box("steel", cx - 0.1, cx + 0.1, LJ_TOWER_TOP - 2.0, LJ_TOWER_TOP, cz - 0.1, cz + 0.1)
    m.box("steel", cx - 0.6, cx + 0.6, LJ_TOWER_TOP - 1.2, LJ_TOWER_TOP - 1.0, cz - 0.1, cz + 0.1)
    for x in (1.4, LJ_NAVE_W - 1.4):
        m.cbox("concrete_light", x, -1.6, 2.8, 2.8, f, f + 28.0)
        m.frustum("slate", x, -1.6, 1.6, 0.1, f + 28.0, f + 34.0, seg=6)


def lajas_build(m):
    lajas_real(m)
    finish(m, LAJAS_ID)


LJ_LAT, LJ_LON = origin_at(lajas_build, LAJAS_ID, LJ_CORNER[0], LJ_CORNER[1], LJ_HEADING)


@landmark(
    LAJAS_ID, "Las Lajas Sanctuary",
    "The Gothic Revival basilica of Our Lady of Las Lajas near Ipiales, built from 1916 to 1949 on a stone arch bridge across "
    "the gorge of the Guáitara, where the image of the Virgin is held to have appeared on the rock in 1754: a grey and white "
    "stone church with a tall central tower and pinnacled walls, its back against the cliff, and a square on the bridge before "
    "its front. A place of pilgrimage and a national monument of Colombia.",
    "Santuario de Las Lajas",
    dict(latitude=LJ_LAT, longitude=LJ_LON, heading_deg=LJ_HEADING, osm="way/531600820"),
    storeys=1, jobs=25, basement_levels=0, depth_m=4.0)
def las_lajas(m):
    lajas_build(m)


EXTRA[LAJAS_ID] = attraction(2500, 6, 18, 0, 60, True)       # hours, capacity and stay estimated; entry to the church is free (estimate)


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
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", "landmarks_south_america.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
