#!/usr/bin/env python3
"""Generates the base game's landmarks of eastern Europe.

    python3 Tools/assets/landmarks_east_europe.py [--list]

core.landmarks-east-europe: unique landmarks that stand for real structures in Estonia, Latvia, Lithuania, Russia and Ukraine, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a
map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 13, 14, 15, 16, 17, 29 and 90). The models are original
and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Figures and where they come from (English, Russian and Ukrainian Wikipedia, lakhta.center, read on 6 December 2026;
a figure marked "memory" is from memory and approximate; "estimate" is chosen here for the model and is in no source):

- Ostankino Tower, Moscow (1967): 540.1 m to the tip (en.wikipedia; the first build was 533 m, ru.wikipedia), roof of the
  concrete at 385.4 m, ten legs 62 m high standing on a circle 60 m across (65 m between the legs, ru.wikipedia), the
  restaurant halls at 328 to 334 m, the glazed deck at 337 m and an open deck a few metres above, extra platforms at 147
  and 269 m, radio antennas at 421 to 454 m, television antennas hung from about 360 to 513 m. Broadcast: DVB-T2 on three
  federal multiplexes (10, 10 and 1 kW ERP) and one for Moscow (10 kW), 26 FM stations at 5 to 10 kW (en.wikipedia).
  The OSM relation 3440930 outline (60.2 by 61.0 m, the legs' foot circle) places the tower: its bounding box middle is the origin. Stylised (memory, approximate): the shaft's diameters (19 m at 62 m, 9 m at
  325 m), the head's profile, the legs' shape, the mast's sections and bands; the ranges (100 km) are game values.
- Shukhov Radio Tower, Shabolovka, Moscow (Vladimir Shukhov, 1922): six hyperboloid sections of about 25 m (en and ru
  Wikipedia), 148.5 m in the revised design, 160 m with the 7th section and its FM antenna added in 1991 and taken down in
  2015 (not drawn); a gridshell of straight steel rods that cross, 240 t. Broadcasting ended in 2002 and it is closed to
  visitors; its restoration, which dismantles and replaces sections, was approved in April 2026 (en.wikipedia, read
  6 December 2026): drawn as it stands before it. The model draws six sections of 24.75 m (148.5 m) and a 6 m spike on a
  top platform; 24 rods a ring crossing both ways, each turning 45 degrees from foot to head, so the waists come out of
  the geometry. Estimates: the ring radii (20 m at the foot from memory, 40 m across; none given for the others), the rod
  count and thickness, the half-height rings. OSM relation 1453198, whose outline (44.7 by 44.8 m) is the footing: its bounding box middle is the origin.
- Tallinn TV Tower, Pirita (1980): 314 m with the mast (313 in the introduction), concrete 190 m, the shaft 15.2 m
  across at the foot and 8.2 m higher, the viewing deck at 170 m on the 21st floor, 38 m across, the head from 150 to 182
  m with a restaurant, a 124 m steel mast (the steel runs from 190 to 260 m in the article); reopened 5 April 2012;
  carries FM, digital TV and GSM of Telia, Elisa and Tele2 (en.wikipedia). OSM way 26918147. Stylised: the base building
  (50 m across, from the OSM outline), the head's profile, the mast's sections; the number of TV multiplexes (3) and FM stations (12) are
  estimates, the three mobile operators are from the article.
- Vilnius TV Tower (1980): 326.5 m, a hollow reinforced-concrete shaft of about 190 m, the revolving restaurant "Milky
  Way" at 165 m (turns once in 45 minutes), a 136 m steel spike; owned by the Lithuanian Radio and Television Centre
  (en.wikipedia). Stylised: the shaft's radii (7.6 m at the foot, 4.4 m at the head: estimates), the head's profile, the
  base building, the mast's sections; the services counted (3 TV, 12 FM) are estimates.
- Riga Radio and TV Tower, Zakusala island (1989): 368.5 m (the official site says 368), three parts: 0 to 88 m three
  pillars and a central building with offices and machine rooms, 88 to 222 m equipment and a central lift enclosed in
  weathering-steel panels, 222 to 368 m a cylinder holding the antennas with machine rooms at 308 m and a flagpole; the
  restaurant at 93 m and the public platform at 97 m, closed since 2019; carries LTV1, LTV7, TV3, Riga TV 24 and DVB-T and
  17 radio stations (en.wikipedia). Estimates: the pillars' spread (65 m across the feet, inside the 74 m ring of the OSM way 87780397), the width of the triangular
  middle section, the cylinder's radius, the mast's sections.

- Kyiv TV Tower (1968 to 1973; uk.wikipedia, read 8 December 2026): 385 m (OSM height 385; the article gives 380 m for
  the antenna and 385 m in all), the first all-welded steel tower, 2 700 t: four inclined lattice supports carry a
  prismatic lattice section, a central pipe 4 m across holds a lift and runs on into the antenna; technical structures at
  80 and 200 m, lifts to 200 and 329 m. Broadcast: three 50 kW TV transmitters covering 90 to 110 km, 15 FM stations
  (88.4 to 105.5 MHz) and radio links; no mobile antennas. It is not open to the public (en.wikipedia and travel guides,
  read 8 December 2026; the uk article says nothing of visits), so it is no attraction. The geometry is OSM's: the
  tower is way 983918616 (man_made=tower, tower:construction=lattice, its plan with the four legs) in the building relation
  6698437, whose building:parts give the levels: the lift tube (red, 0 to 42 m, 2.5 m radius), the lattice shaft "2 tube"
  (white, 42 to 199 m, 657 m2, a radius of 14.47 m), red rings at 42, 72, 75 to 79, 80, 115, 150 and 185 m and a two-level
  ring at 190 to 200 m (16 m radius), the "3 tube" (200 to 239 m, 6.98 m), a red ring at 238 m (8.3 m) and the upper tube
  to 380 m (3.05 m, pyramidal), and a 1 m plinth (14.5 m). The four legs' feet are the outline's tips, 48.8 to 49.9 m
  from the shaft's centroid (49.3 m drawn) at bearings 2.0 to 3.0 degrees past the diagonals: the heading is their mean,
  2.4; the legs meet a ring 17.9 m out, 12.5 degrees either side of each foot. The location is the shaft's centroid.
  The 4 m central pipe (uk.wikipedia: the lift shaft, running on into the antenna) is drawn up the middle of the lattice
  to 200 m, and the technical structure at 80 m as an enclosed floor inside the lattice from 74 to 80 m. The sources
  give four legs, not three.
  Estimates: the legs' chords and bracing, the shaft's 16 chords and crossed bracing (the outline gives only its size),
  the footings, the mast's banding and taper, the glazing of the 200 m level, the dishes, the antenna height (360 m) and
  the FM range (70 km, a game value; the TV range is the article's 90 to 110 km). The part 100738748 (an 18 m ring with
  no height) is not drawn.
- Lakhta Center, Saint Petersburg (2012 to 2019; en and ru Wikipedia, read 8 December 2026): 462 m, 87 storeys above
  ground and 3 below, a reinforced concrete core, a spire of round steel tubes over 100 m tall clad in steel mesh, the top
  floor at 365 m and the observation deck on floors 83 to 86 (357 m in en.wikipedia, 365 m in ru.wikipedia), open since
  February 2025; the plan comes from the pentagon of the Nyenschanz fortress. The geometry is OSM's: the building is
  relation 18102137 (height 462, 87 levels), its parts a ten-cornered star (five tips and five notches): relation 18102140
  (0 to 115 m, tips 36.0 m and notches 25.5 m from the centroid, a tip at bearing 58.6 degrees), ways 566178962 (115 to 231 m,
  34.4 and 24.3 m, 57.4), 566178964 (231 to 347 m, 29.9 and 21.3 m, 54.5), 566178963 (347 to 404 m, 19.9 and 13.8 m, 42.8),
  566178961 (404 to 433 m, 11.7 and 8.1 m, 34.3) and 566178960 (433 to 462 m, technical, a hexagon of 2.6 m). The model
  draws the star with each part's radii at its middle height and straight lines between, so it narrows as the parts do.
  The turn is the operator's: the tower "twists 90 degrees from base to tip" (lakhta.center/en/about, read 8 December
  2026; CNN and theconstructor.org also give 90 degrees, about 0.8 to 0.9 a floor). The star turns evenly, anticlockwise
  seen from above (the way the mapped parts' tips turn), from the base part's tip bearing at the foot to 90 degrees less
  at 462 m. The mapped parts turn only about 24 degrees: they are mapped as straight prisms, so their bearings are not
  used. The location is the base part's centroid, the origin of the model; heading 0 (north). The star is
  drawn in real axes and mirrored for the game, so it turns the real way. Estimates: the glass and steel faces between the
  parts' levels, the twist's sense (no source read gives it), the aluminium bands every 30 m, the needle above 447.5 m, the jobs (8 000), the deck's hours, ticket and
  capacity. The rest of the complex (the boomerang-shaped multifunctional building, the arch, the podium) is not drawn:
  real maps import it as ordinary buildings.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north.
The round towers have no front: they are round (or three-fold symmetric, Riga), so +Z is north (0 degrees). The Kyiv
tower's legs stand at 45 degrees either side of its heading (2.4); the Lakhta Center is drawn in real axes (+Z north). The real
orientation of the Riga tower's pillars (its OSM outline is a ring 74 m across) is not verified.

X mirror: the game negates glTF's X (docs/ASSETS.md). The Lakhta Center's turning star is not symmetric: it is drawn in
real axes and mirrored (to_game_axes). The others are symmetric: the Kyiv tower's four legs about its heading, the round towers about their
vertical axis, the Shukhov tower's two families of rods cross symmetrically, and the Riga tower's three pillars and
triangular middle section are three-fold symmetric about the axis; none needs the mirror landmarks_spain.py applies to
asymmetric models.

Not verified: the structures' real orientation of small details; each model was looked at from three sides in a WebGL
view with X mirrored back. The transmitters' ranges are game-design values for open ground (the game cuts them to the
radio horizon); the services counted are those the sources list. Opening hours and tickets of the attractions are
estimates, not read from the operators' pages.

Original work, MIT like the rest of the repository. Writes
Assets/StreamingAssets/Packages/core.landmarks-east-europe/ the same way as europe_city.py: true 1:1 metric scale, the
same bytes on every run.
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

PACK_ID = "core.landmarks-east-europe"
PACK = dict(
    name="Eastern European landmarks",
    description="Unique landmarks of Estonia, Latvia, Lithuania, Russia and Ukraine at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of eastern Europe, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Extra asset.toml tables per asset id (after [lights]) and the lights themselves.
LIGHTS = {}
EXTRA = {}

OST_LAT, OST_LON = 55.8197298, 37.6116555   # relation 3440930 outline: bounding box centre (60.2 by 61.0 m)
SHU_LAT, SHU_LON = 55.7173218, 37.6115936   # relation 1453198 outline: bounding box centre (44.7 by 44.8 m)
TAL_LAT, TAL_LON = 59.4712122, 24.8874391   # way 26918147 outline: bounding box centre (50.3 by 50.2 m)
VIL_LAT, VIL_LON, VIL_OSM = 54.6871468, 25.2147210, 'node/4515277514'
RIG_LAT, RIG_LON, RIG_OSM, RIG_HEADING = 56.9239661, 24.1369244, 'way/87780397', 0.0   # outline: bounding box centre (73.9 by 74.5 m)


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


def band(m, cx, cz, y0, y1, r0, r1, bands, seg=12, first="red_paint", second="trim_white"):
    """A cone or cylinder in alternate bands (aviation red and white), the radius changing linearly."""
    for k in range(bands):
        fa, fb = k / bands, (k + 1) / bands
        m.frustum(first if k % 2 == 0 else second, cx, cz, r0 + (r1 - r0) * fa, r0 + (r1 - r0) * fb,
                  y0 + (y1 - y0) * fa, y0 + (y1 - y0) * fb, seg=seg)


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


def attraction(lines):
    return "\n".join(["[attraction]"] + lines + [""])


def lerp(a, b, t):
    return a + (b - a) * t


# =============================================================================
# Ostankino Tower, Moscow
# =============================================================================

OSTANKINO_ID = "ostankino-tower"
OSTANKINO_H = 540.1
OST_ROOF = 385.4          # top of the concrete (Wikipedia: roof 385.4 m)


@landmark(
    OSTANKINO_ID, "Ostankino Tower",
    "Moscow's television tower, 1967: ten concrete legs carrying a prestressed concrete shaft to 385 m, a head with an enclosed "
    "deck at 337 m, the Seventh Heaven restaurant floors at 328 to 334 m and an open deck above, then a steel mast to 540 m. "
    "It broadcasts digital TV (three federal multiplexes and Moscow's own) and 26 FM stations.",
    "Останкинская телебашня",
    dict(latitude=OST_LAT, longitude=OST_LON, heading_deg=0.0, osm="relation/3440930"),
    broadcast=dict(antenna_height_m=513.0, tv_range_km=100.0, tv_erp_kw=10.0, tv_channels=4,
                   radio_range_km=100.0, radio_erp_kw=10.0, radio_stations=26),
    storeys=120, jobs=300, basement_levels=1, depth_m=4.6)
def ostankino(m):
    # Ten legs from a foot circle 55 m across, so that the footprint is the OSM outline's 60 m (ru.wikipedia: base 60 m, 65 m between the legs) to the shaft at 62 m.
    r_foot, r_shaft, leg_top = 27.5, 9.5, 62.0
    for i in range(10):
        a = 2 * math.pi * i / 10 + 0.15
        ca, sa = math.cos(a), math.sin(a)
        m.tube("concrete", (r_foot * ca, 0.0, r_foot * sa), (r_shaft * ca, leg_top, r_shaft * sa), 2.8, 2.4, seg=8)
        m.cbox("concrete_dark", r_foot * ca, r_foot * sa, 5.0, 5.0, 0.0, 1.5)
    # The ring where the legs meet, the shaft (estimated 19 m across at 62 m, 9 m at 325 m: memory, approximate).
    m.frustum("concrete_dark", 0, 0, 11.0, 11.0, leg_top - 2.0, leg_top + 1.0, seg=20)
    m.frustum("concrete", 0, 0, 9.5, 4.6, leg_top + 1.0, 325.0, seg=20)
    for y in (147.0, 269.0):                       # the two extra platforms (ru.wikipedia: 147 and 269 m)
        m.frustum("concrete_dark", 0, 0, lerp(9.5, 4.6, (y - 63) / 262) + 0.8, lerp(9.5, 4.6, (y - 63) / 262) + 0.8, y, y + 0.9, seg=20)
    # The head: structure extension 325 to 360 m, the three restaurant halls 328 to 334 m, the glazed deck at 337 m
    # and the open deck a few metres above it.
    m.frustum("concrete", 0, 0, 4.6, 13.0, 325.0, 328.0, seg=20)
    m.frustum("glass", 0, 0, 13.2, 13.2, 328.0, 334.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 13.6, 13.6, 334.0, 335.0, seg=20)
    m.frustum("concrete_light", 0, 0, 13.4, 13.4, 335.0, 337.0, seg=20)
    m.frustum("glass", 0, 0, 13.4, 13.4, 337.0, 340.5, seg=20)
    m.frustum("concrete_dark", 0, 0, 14.4, 14.4, 340.5, 341.0, seg=20)      # the open deck's rail
    m.frustum("concrete_light", 0, 0, 12.5, 12.5, 341.0, 346.0, seg=20)
    m.frustum("concrete", 0, 0, 12.5, 6.5, 346.0, 360.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 6.8, 6.8, 360.0, 361.0, seg=16)
    m.frustum("concrete", 0, 0, 5.4, 4.0, 361.0, OST_ROOF, seg=16)
    # The mast: broadcasting antennas from 421 m (radio antennas 421 to 454 m), the thin top banded for aircraft.
    m.frustum("concrete_light", 0, 0, 3.4, 2.6, OST_ROOF, 421.0, seg=12)
    for y in (426.0, 440.0):
        m.frustum("paint_grey", 0, 0, 3.0, 3.0, y, y + 8.0, seg=12)
    m.frustum("steel", 0, 0, 2.6, 1.6, 421.0, 460.0, seg=12)
    dishes(m, 392.0, 3.4, 4, 3.0)
    dishes(m, 410.0, 3.0, 4, 2.4, start=0.9)
    band(m, 0, 0, 460.0, 520.0, 1.6, 0.7, 6, seg=10)
    m.frustum("steel", 0, 0, 0.7, 0.0, 520.0, OSTANKINO_H, seg=6)
    beacon(OSTANKINO_ID, m, 0.0, OST_ROOF + 1.0, 0.0)
    beacon(OSTANKINO_ID, m, 0.0, 459.0, 0.0)
    beacon(OSTANKINO_ID, m, 0.0, OSTANKINO_H - 3.0, 0.0)
    for a in (0.5, 0.5 + math.pi):
        beacon(OSTANKINO_ID, m, 13.0 * math.cos(a), 341.0, 13.0 * math.sin(a))


# The glazed deck at 337 m; hours, ticket (EUR) and capacity estimated.
EXTRA[OSTANKINO_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1500", "open = 10", "close = 20", 'days = "daily"',
    "ticket = 20", "stay = 90", "outdoor = false"])


# =============================================================================
# Shukhov Radio Tower, Moscow
# =============================================================================

SHUKHOV_ID = "shukhov-tower"
SHUKHOV_SECTION = 24.75          # six sections of 24.75 m: 148.5 m, the height of the revised design
SHUKHOV_RADII = [20.0, 15.6, 12.0, 9.0, 6.4, 4.2, 2.8]    # ring radii, section feet to top: estimates (memory: 40 m across at the base)
SHUKHOV_ROD_STEP = 15.0          # 24 rods in a ring
SHUKHOV_TWIST = 45.0             # each rod turns 45 degrees from its foot to its head, in both directions


def shukhov_point(s, step, direction, t):
    """The point at fraction t along rod `step` of section s, twisting `direction` (+1 or -1)."""
    a0 = math.radians(step * SHUKHOV_ROD_STEP)
    a1 = a0 + direction * math.radians(SHUKHOV_TWIST)
    r0, r1 = SHUKHOV_RADII[s], SHUKHOV_RADII[s + 1]
    p0 = (r0 * math.cos(a0), r0 * math.sin(a0))
    p1 = (r1 * math.cos(a1), r1 * math.sin(a1))
    return (lerp(p0[0], p1[0], t), s * SHUKHOV_SECTION + t * SHUKHOV_SECTION, lerp(p0[1], p1[1], t))


@landmark(
    SHUKHOV_ID, "Shukhov Tower",
    "Moscow's radio tower on Shabolovka, Vladimir Shukhov's steel hyperboloid lattice of 1922: six stacked sections of straight "
    "rods that cross in a net, 148 m high, built as the first great radio mast of the Soviet Union. It stopped broadcasting in "
    "2002 and is closed to visitors; a restoration that replaces its steel is planned.",
    "Шуховская башня",
    dict(latitude=SHU_LAT, longitude=SHU_LON, heading_deg=0.0, osm="relation/1453198"),
    storeys=1, jobs=0, basement_levels=0, depth_m=3.0)
def shukhov(m):
    for s in range(6):
        for step in range(24):
            for direction in (1, -1):
                a = shukhov_point(s, step, direction, 0.0)
                b = shukhov_point(s, step, direction, 1.0)
                m.beam("paint_grey", a, b, 0.45)
        # A ring where the section ends, and one half way up it, both on the rods' circles.
        for t, thick in ((0.0, 0.8), (0.5, 0.5)):
            r = math.hypot(*[c for c in (shukhov_point(s, 0, 1, t)[0], shukhov_point(s, 0, 1, t)[2])])
            m.frustum("steel", 0, 0, r, r, s * SHUKHOV_SECTION + t * SHUKHOV_SECTION - thick / 2, s * SHUKHOV_SECTION + t * SHUKHOV_SECTION + thick / 2, seg=24)
    top = 6 * SHUKHOV_SECTION
    m.frustum("steel", 0, 0, SHUKHOV_RADII[6] + 0.3, SHUKHOV_RADII[6] + 0.3, top - 0.4, top + 0.4, seg=24)
    m.frustum("iron", 0, 0, SHUKHOV_RADII[6], SHUKHOV_RADII[6], top + 0.4, top + 1.2, seg=24)
    m.frustum("iron", 0, 0, 0.5, 0.2, top + 1.2, top + 6.0, seg=6)
    # The concrete footings under the feet of the rods.
    m.frustum("concrete_dark", 0, 0, 22.3, 22.3, 0.0, 0.5, seg=24)


EXTRA[SHUKHOV_ID] = attraction(["none = true"])


# =============================================================================
# Tallinn TV Tower
# =============================================================================

TALLINN_ID = "tallinn-tv-tower"
TALLINN_H = 314.0


@landmark(
    TALLINN_ID, "Tallinn TV Tower",
    "Tallinn's television tower in Pirita, built for the 1980 Olympic regatta: a concrete shaft 190 m high carrying a head "
    "with a viewing deck at 170 m and a restaurant, then a 124 m steel mast to 314 m. It broadcasts digital TV, FM radio "
    "and the three mobile operators' networks, and its deck has been open to visitors again since 2012.",
    "Tallinna teletorn",
    dict(latitude=TAL_LAT, longitude=TAL_LON, heading_deg=0.0, osm="way/26918147"),
    broadcast=dict(antenna_height_m=300.0, tv_range_km=60.0, tv_channels=3,
                   radio_range_km=70.0, radio_stations=12, mobile_range_km=6.0, mobile_operators=3),
    storeys=21, jobs=40, basement_levels=1, depth_m=8.0)
def tallinn(m):
    # A two-storey building round the foot: 50 m across, the OSM outline (way 26918147: 50.3 by 50.2 m; its height is stylised).
    m.frustum("concrete_light", 0, 0, 25.0, 25.0, 0.0, 8.0, seg=24)
    m.frustum("concrete_dark", 0, 0, 25.2, 25.2, 8.0, 8.8, seg=24)
    m.frustum("glass", 0, 0, 25.05, 25.05, 1.2, 6.0, seg=24)
    # The shaft: 15.2 m across at the foot, 8.2 m higher up (Wikipedia), to 190 m.
    m.frustum("concrete", 0, 0, 7.6, 4.1, 0.0, 140.0, seg=16)
    m.frustum("concrete", 0, 0, 4.1, 4.1, 140.0, 150.0, seg=16)
    # The head, 150 to 182 m, 38 m across at the viewing deck at 170 m.
    m.frustum("concrete", 0, 0, 4.1, 17.0, 150.0, 160.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 19.0, 19.0, 160.0, 161.0, seg=20)
    m.frustum("glass", 0, 0, 18.8, 18.8, 161.0, 169.0, seg=20)
    m.frustum("concrete_light", 0, 0, 19.0, 19.0, 169.0, 171.0, seg=20)
    m.frustum("glass", 0, 0, 17.6, 17.6, 171.0, 177.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 18.0, 18.0, 177.0, 178.0, seg=20)
    m.frustum("concrete", 0, 0, 14.0, 4.1, 178.0, 190.0, seg=20)
    # The steel mast, 190 to 260 m, then the thinner top banded for aircraft.
    m.frustum("steel", 0, 0, 2.4, 1.6, 190.0, 260.0, seg=10)
    band(m, 0, 0, 260.0, 304.0, 1.1, 0.6, 4, seg=8)
    m.frustum("steel", 0, 0, 0.6, 0.0, 304.0, TALLINN_H, seg=6)
    dishes(m, 195.0, 2.4, 4, 2.4)
    dishes(m, 225.0, 1.9, 3, 2.0, start=0.8)
    for a in (0.4, 0.4 + math.pi):
        beacon(TALLINN_ID, m, 18.0 * math.cos(a), 178.0, 18.0 * math.sin(a))
    beacon(TALLINN_ID, m, 0.0, 259.0, 0.0)
    beacon(TALLINN_ID, m, 0.0, TALLINN_H - 3.0, 0.0)


EXTRA[TALLINN_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 1000", "open = 10", "close = 19", 'days = "daily"',
    "ticket = 12", "stay = 60", "outdoor = false"])


# =============================================================================
# Vilnius TV Tower
# =============================================================================

VILNIUS_ID = "vilnius-tv-tower"
VILNIUS_H = 326.5


@landmark(
    VILNIUS_ID, "Vilnius TV Tower",
    "Vilnius's television tower on the Karoliniskes hill, 1980: a hollow reinforced concrete shaft about 190 m high with a "
    "rotating restaurant at 165 m and a 136 m steel spike above it, 326.5 m in all. It carries the broadcasting and radio "
    "link equipment of the Lithuanian Radio and Television Centre.",
    "Vilniaus televizijos bokštas",
    dict(latitude=VIL_LAT, longitude=VIL_LON, heading_deg=0.0, osm=VIL_OSM),
    broadcast=dict(antenna_height_m=310.0, tv_range_km=60.0, tv_channels=3,
                   radio_range_km=70.0, radio_stations=12),
    storeys=20, jobs=30, basement_levels=1, depth_m=8.0)
def vilnius(m):
    # The base building (stylised), the shaft (estimated 7.6 m radius at the foot, 4.4 m under the head: not in the sources).
    m.frustum("concrete_light", 0, 0, 15.0, 15.0, 0.0, 7.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 15.3, 15.3, 7.0, 7.8, seg=20)
    m.frustum("glass", 0, 0, 15.05, 15.05, 1.2, 5.5, seg=20)
    m.frustum("concrete", 0, 0, 7.6, 4.4, 0.0, 148.0, seg=16)
    # The head: a cone out of the shaft, the rotating restaurant drum round 165 m, the decks, a cone back to the shaft.
    m.frustum("concrete", 0, 0, 4.4, 12.5, 148.0, 156.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 14.0, 14.0, 156.0, 157.0, seg=20)
    m.frustum("glass", 0, 0, 13.8, 13.8, 157.0, 163.0, seg=20)
    m.frustum("concrete_light", 0, 0, 14.0, 14.0, 163.0, 165.0, seg=20)
    m.frustum("glass", 0, 0, 13.4, 13.4, 165.0, 170.0, seg=20)
    m.frustum("concrete_dark", 0, 0, 14.0, 14.0, 170.0, 171.0, seg=20)
    m.frustum("concrete", 0, 0, 11.0, 4.4, 171.0, 182.0, seg=20)
    m.frustum("concrete", 0, 0, 4.4, 3.4, 182.0, 190.5, seg=16)
    # The 136 m steel spike: broadcasting equipment on its lower part, bands for aircraft on its upper.
    m.frustum("steel", 0, 0, 2.6, 1.6, 190.5, 250.0, seg=10)
    band(m, 0, 0, 250.0, 305.0, 1.6, 0.7, 5, seg=8)
    m.frustum("steel", 0, 0, 0.7, 0.0, 305.0, VILNIUS_H, seg=6)
    dishes(m, 198.0, 3.0, 4, 2.6)
    dishes(m, 222.0, 2.2, 3, 2.0, start=0.9)
    for a in (0.5, 0.5 + math.pi):
        beacon(VILNIUS_ID, m, 14.0 * math.cos(a), 171.0, 14.0 * math.sin(a))
    beacon(VILNIUS_ID, m, 0.0, 249.0, 0.0)
    beacon(VILNIUS_ID, m, 0.0, VILNIUS_H - 3.0, 0.0)


EXTRA[VILNIUS_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 800", "open = 10", "close = 20", 'days = "daily"',
    "ticket = 10", "stay = 60", "outdoor = false"])


# =============================================================================
# Riga Radio and TV Tower
# =============================================================================

RIGA_ID = "riga-radio-tv-tower"
RIGA_H = 368.5


@landmark(
    RIGA_ID, "Riga Radio and TV Tower",
    "Latvia's broadcasting tower on Zakusala, an island in the Daugava, 1989: three concrete pillars and a central building "
    "up to 88 m, a middle section clad in weathering-steel panels to 222 m, a cylinder with the antennas above it and a "
    "flagpole at 368.5 m. It broadcasts Latvia's television and 17 radio stations. Its platform at 97 m has been closed to "
    "visitors since 2019.",
    "Rīgas radio un televīzijas tornis",
    dict(latitude=RIG_LAT, longitude=RIG_LON, heading_deg=RIG_HEADING, osm=RIG_OSM),
    broadcast=dict(antenna_height_m=350.0, tv_range_km=70.0, tv_channels=4,
                   radio_range_km=80.0, radio_stations=17),
    storeys=30, jobs=30, basement_levels=1, depth_m=8.0)
def riga(m):
    # The OSM outline is a ring 74 m across: drawn as a low terrace. Three pillars from a circle 65 m across (estimate: the
    # pillars' spread is not in the sources) to the shaft at 88 m.
    m.frustum("concrete_dark", 0, 0, 37.0, 37.0, 0.0, 0.6, seg=28)
    for i in range(3):
        a = math.radians(90 + 120 * i)
        ca, sa = math.cos(a), math.sin(a)
        m.tube("concrete", (32.5 * ca, 0.0, 32.5 * sa), (7.5 * ca, 88.0, 7.5 * sa), 3.6, 2.6, seg=10)
        m.cbox("concrete_dark", 32.5 * ca, 32.5 * sa, 9.0, 9.0, 0.0, 1.5)
        # the cross-ties between the pillars
        b = math.radians(90 + 120 * (i + 1))
        for y, rr in ((30.0, 21.0), (60.0, 13.0)):
            m.beam("concrete_dark", (rr * ca, y, rr * sa), (rr * math.cos(b), y, rr * math.sin(b)), 1.6)
    # The central building with the offices and machine rooms, and the core.
    m.frustum("concrete_light", 0, 0, 11.0, 11.0, 0.0, 22.0, seg=18)
    m.frustum("glass", 0, 0, 11.05, 11.05, 3.0, 20.0, seg=18)
    m.frustum("concrete_dark", 0, 0, 11.3, 11.3, 22.0, 23.0, seg=18)
    m.frustum("concrete", 0, 0, 5.2, 5.2, 23.0, 88.0, seg=12)
    m.frustum("concrete_dark", 0, 0, 9.0, 9.0, 86.0, 89.0, seg=18)
    # The 88 to 222 m section: triangular, clad in weathering steel, narrowing upwards.
    m.frustum("brick_brown", 0, 0, 10.0, 7.4, 89.0, 222.0, seg=3)
    for y in (130.0, 170.0):
        m.frustum("concrete_dark", 0, 0, lerp(10.0, 7.4, (y - 89) / 133) + 0.3, lerp(10.0, 7.4, (y - 89) / 133) + 0.3, y, y + 0.8, seg=3)
    # The platform at 97 m with the restaurant (93 m) below it.
    m.frustum("concrete_dark", 0, 0, 14.0, 14.0, 91.0, 92.0, seg=18)
    m.frustum("glass", 0, 0, 13.8, 13.8, 92.0, 96.0, seg=18)
    m.frustum("concrete_light", 0, 0, 14.4, 14.4, 96.0, 97.0, seg=18)
    # Above 222 m a cylinder carries the antennas (machine rooms at 308 m), then the mast and flagpole.
    m.frustum("concrete_light", 0, 0, 7.2, 3.8, 222.0, 232.0, seg=16)
    m.frustum("steel", 0, 0, 3.8, 3.4, 232.0, 308.0, seg=16)
    m.frustum("concrete_dark", 0, 0, 4.4, 4.4, 306.0, 309.0, seg=16)
    m.frustum("steel", 0, 0, 2.4, 1.0, 309.0, 352.0, seg=10)
    band(m, 0, 0, 340.0, 352.0, 1.2, 0.9, 2, seg=8)
    m.frustum("steel", 0, 0, 0.35, 0.0, 352.0, RIGA_H, seg=6)
    dishes(m, 240.0, 3.8, 4, 3.0)
    dishes(m, 270.0, 3.6, 4, 3.0, start=0.8)
    dishes(m, 295.0, 3.5, 3, 2.4, start=0.2)
    for a in (0.0, 2.1, 4.2):
        beacon(RIGA_ID, m, 14.0 * math.cos(a), 97.0, 14.0 * math.sin(a))
    beacon(RIGA_ID, m, 0.0, 351.0, 0.0)
    beacon(RIGA_ID, m, 0.0, RIGA_H - 3.0, 0.0)


EXTRA[RIGA_ID] = attraction(["none = true"])


# =============================================================================
# Kyiv TV Tower
# =============================================================================

KYIV_ID = "kyiv-tv-tower"
KYIV_H = 385.0
KYIV_LAT, KYIV_LON = 50.4711837, 30.4534684   # the centroid of the lattice shaft's OSM part (way 452082299)
KYIV_HEADING = 2.4                             # the four legs' feet stand at 45 degrees either side of it (OSM way 983918616)
KYIV_FOOT_R = 49.3                             # the legs' feet from the axis (the outline's four tips: 48.8 to 49.9 m)
KYIV_RING_R = 17.9                             # where the legs meet the shaft in plan (the outline's ring)
KYIV_LEG_HALF = 12.5                           # each leg's two chords meet the ring 12.5 degrees either side of the foot's bearing
KYIV_LEG_TOP = 42.0                            # the base ring "0 ring", 42 to 44 m (OSM building:part)
KYIV_SHAFT_R = 14.47                           # the prismatic lattice "2 tube", 42 to 199 m (OSM building:part, its area's radius)
KYIV_RINGS = [(42.0, 44.0), (72.0, 74.0), (75.0, 79.0), (80.0, 82.0), (115.0, 117.0), (150.0, 152.0), (185.0, 187.0),
              (190.0, 200.0)]                  # the red rings and the two technical levels at 80 and 200 m (OSM building:parts)


def lattice_drum(m, y0, y1, r, chords, bays, mat="paint_white", t=0.6):
    """A round lattice shaft: vertical chords on a circle, ties and crossed bracing in each bay (stylised)."""
    for i in range(chords):
        a0 = 2 * math.pi * (i + 0.5) / chords
        a1 = 2 * math.pi * (i + 1.5) / chords
        p0 = (r * math.cos(a0), r * math.sin(a0))
        p1 = (r * math.cos(a1), r * math.sin(a1))
        m.beam(mat, (p0[0], y0, p0[1]), (p0[0], y1, p0[1]), t * 1.4)
        for b in range(bays):
            ya = y0 + (y1 - y0) * b / bays
            yb = y0 + (y1 - y0) * (b + 1) / bays
            m.beam(mat, (p0[0], ya, p0[1]), (p1[0], yb, p1[1]), t)
            m.beam(mat, (p1[0], ya, p1[1]), (p0[0], yb, p0[1]), t)
            m.beam(mat, (p0[0], yb, p0[1]), (p1[0], yb, p1[1]), t)


@landmark(
    KYIV_ID, "Kyiv TV Tower",
    "Kyiv's television tower in Syrets, 1973, 385 m: the first all-welded steel tower, four inclined lattice legs carrying a "
    "round lattice shaft with technical levels at 80 and 200 m, then a narrower lattice and a steel antenna mast round a 4 m "
    "central pipe that holds a lift. It broadcasts television and 15 FM stations over about 100 km, and carries radio links.",
    "Київська телевежа",
    dict(latitude=KYIV_LAT, longitude=KYIV_LON, heading_deg=KYIV_HEADING, osm="way/983918616"),
    broadcast=dict(antenna_height_m=360.0, tv_range_km=100.0, tv_channels=3,
                   radio_range_km=70.0, radio_stations=15),
    storeys=10, jobs=40, basement_levels=0, depth_m=4.0)
def kyiv(m):
    # The plinth (OSM part 100738463, 1 m) and the red lift tube up to the shaft (OSM "1 tube lift", 0 to 42 m).
    m.frustum("concrete_dark", 0, 0, 14.5, 14.5, 0.0, 1.0, seg=24)
    m.frustum("red_paint", 0, 0, 2.5, 2.5, 1.0, KYIV_LEG_TOP, seg=12)
    # The four legs: each two steel chords from a footing to the base ring, braced between them (the bracing is stylised).
    for i in range(4):
        b = math.radians(45.0 + 90.0 * i)
        foot = (KYIV_FOOT_R * math.sin(b), 0.0, KYIV_FOOT_R * math.cos(b))
        m.cbox("concrete_dark", foot[0], foot[2], 6.0, 6.0, 0.0, 1.5)
        tops = []
        for s in (-1, 1):
            a = b + s * math.radians(KYIV_LEG_HALF)
            top = (KYIV_RING_R * math.sin(a), KYIV_LEG_TOP, KYIV_RING_R * math.cos(a))
            tops.append(top)
            m.tube("paint_white", foot, top, 1.2, 0.9, seg=8)
        for k in range(1, 4):
            f = k / 4
            pa = tuple(foot[j] + (tops[0][j] - foot[j]) * f for j in range(3))
            pb = tuple(foot[j] + (tops[1][j] - foot[j]) * f for j in range(3))
            m.beam("paint_white", pa, pb, 0.6)
            if k < 3:
                g = (k + 1) / 4
                m.beam("paint_white", pa, tuple(foot[j] + (tops[1][j] - foot[j]) * g for j in range(3)), 0.5)
    # The round lattice shaft, 42 to 199 m, its red rings and the two technical levels.
    lattice_drum(m, KYIV_LEG_TOP, 199.0, KYIV_SHAFT_R, 16, 10)
    for y0, y1 in KYIV_RINGS:
        m.frustum("red_paint", 0, 0, 16.0, 16.0, y0, y1, seg=24)
    m.frustum("glass", 0, 0, 15.6, 15.6, 191.0, 199.0, seg=24)
    # The 4 m central pipe (uk.wikipedia) that holds the lift, up the middle of the lattice to the 200 m level.
    m.frustum("red_paint", 0, 0, 2.0, 2.0, KYIV_LEG_TOP, 200.0, seg=12)
    # The technical structure at 80 m (uk.wikipedia; OSM's rings at 75 to 82 m): an enclosed floor inside the lattice.
    m.frustum("paint_grey", 0, 0, 15.0, 15.0, 74.0, 80.0, seg=24)
    # The narrower lattice "3 tube" (200 to 239 m, OSM), its red ring, then the antenna mast (240 to 380 m) round the central pipe.
    lattice_drum(m, 200.0, 238.0, 6.98, 8, 4, t=0.5)
    m.frustum("steel", 0, 0, 2.0, 2.0, 200.0, 238.0, seg=12)
    m.frustum("red_paint", 0, 0, 8.3, 8.3, 238.0, 240.0, seg=16)
    m.frustum("steel", 0, 0, 3.05, 2.4, 240.0, 300.0, seg=10)
    band(m, 0, 0, 300.0, 376.0, 2.4, 1.2, 6, seg=10, second="paint_white")
    m.frustum("steel", 0, 0, 1.2, 0.3, 376.0, 380.0, seg=8)
    m.frustum("steel", 0, 0, 0.3, 0.0, 380.0, KYIV_H, seg=6)
    dishes(m, 205.0, 7.2, 4, 3.0)
    dishes(m, 250.0, 3.2, 3, 2.4, start=0.9)
    for a in (0.5, 0.5 + math.pi):
        beacon(KYIV_ID, m, 16.0 * math.cos(a), 200.0, 16.0 * math.sin(a))
    beacon(KYIV_ID, m, 0.0, 299.0, 0.0)
    beacon(KYIV_ID, m, 0.0, KYIV_H - 3.0, 0.0)


EXTRA[KYIV_ID] = attraction(["none = true"])


# =============================================================================
# Lakhta Center, Saint Petersburg
# =============================================================================

LAKHTA_ID = "lakhta-center"
LAKHTA_H = 462.0
LAKHTA_LAT, LAKHTA_LON = 59.9870308, 30.1781007   # the centroid of the tower's OSM base part (relation 18102140)
# The star's outline up the tower: (height, tip radius, notch radius, a tip's bearing), each OSM building:part's figures at its
# middle height (relation 18102140 and ways 566178962, 566178964, 566178963, 566178961, 566178960); the line between them is drawn
# straight, the radii and bearings in between interpolated (stylised).
LAKHTA_STAR = [
    (0.0, 36.0, 25.5, 58.6),
    (57.5, 36.0, 25.5, 58.6),
    (173.0, 34.4, 24.3, 57.4),
    (289.0, 29.9, 21.3, 54.5),
    (375.5, 19.9, 13.8, 42.8),
    (418.5, 11.7, 8.1, 34.3),
    (447.5, 2.6, 2.1, 34.3),
]
LAKHTA_GLASS_TOP = 433.0     # the top of the glass (OSM: the 404-433 m part); above it the spire's steel mesh
LAKHTA_TWIST = 90.0          # degrees the star turns from the foot to the tip (lakhta.center/en/about: "twists 90 degrees from base to tip")


def lakhta_at(y):
    """The star's tip radius, notch radius and a tip's bearing at height y: the radii from the OSM parts, the bearing
    turning evenly anticlockwise (seen from above) from the base part's tip, LAKHTA_TWIST degrees from the foot to the tip."""
    t = LAKHTA_STAR
    rot = t[0][3] - LAKHTA_TWIST * min(y, LAKHTA_H) / LAKHTA_H
    for (y0, a0, b0, _), (y1, a1, b1, _) in zip(t, t[1:]):
        if y <= y1:
            f = (y - y0) / (y1 - y0)
            return lerp(a0, a1, f), lerp(b0, b1, f), rot
    return t[-1][1], t[-1][2], rot


def lakhta_ring(y):
    """The ten corners of the star at height y, in real axes (+X east, +Z north)."""
    tip, notch, rot = lakhta_at(y)
    pts = []
    for i in range(10):
        b = math.radians(rot + 36.0 * i)
        r = tip if i % 2 == 0 else notch
        pts.append((r * math.sin(b), y, r * math.cos(b)))
    return pts


def lakhta_real(m):
    levels = [0.0]
    y = 0.0
    while y < LAKHTA_STAR[-1][0] - 1e-6:
        y = min(round(y + 6.0, 4), LAKHTA_STAR[-1][0])
        levels.append(y)
    rings = [lakhta_ring(y) for y in levels]
    for k in range(len(levels) - 1):
        ya, yb = levels[k], levels[k + 1]
        mat = "glass" if yb <= LAKHTA_GLASS_TOP + 1e-6 else "steel"
        axis = (0.0, (ya + yb) / 2, 0.0)
        ra, rb = rings[k], rings[k + 1]
        for i in range(10):
            j = (i + 1) % 10
            # the twist warps each face, so it is two triangles
            m.face(mat, [ra[i], ra[j], rb[j]], axis)
            m.face(mat, [ra[i], rb[j], rb[i]], axis)
        if k % 5 == 4 and yb <= LAKHTA_GLASS_TOP:
            # a mullion band every 30 m (stylised): the floor edges catch the light
            for i in range(10):
                j = (i + 1) % 10
                m.face("aluminium", [rb[i], rb[j], (rb[j][0] * 1.01, yb + 0.8, rb[j][2] * 1.01), (rb[i][0] * 1.01, yb + 0.8, rb[i][2] * 1.01)], (0.0, yb, 0.0))
    # the foot's floor and the spire's cap: fans from the axis
    for ring_pts, y_c, below in ((rings[0], 0.0, 1.0), (rings[-1], levels[-1], -1.0)):
        for i in range(10):
            j = (i + 1) % 10
            m.face("steel" if below < 0 else "concrete_dark", [(0.0, y_c, 0.0), ring_pts[i], ring_pts[j]], (0.0, y_c + below, 0.0))
    # the spire's needle above the mesh
    m.frustum("steel", 0, 0, 2.1, 0.0, LAKHTA_STAR[-1][0], LAKHTA_H, seg=8)
    # aviation lights at the spire's top and the top of the glass
    beacon(LAKHTA_ID, m, 0.0, LAKHTA_H - 1.0, 0.0)
    tip, _, rot = lakhta_at(LAKHTA_GLASS_TOP)
    b = math.radians(rot)
    beacon(LAKHTA_ID, m, (tip - 0.6) * math.sin(b), LAKHTA_GLASS_TOP - 1.0, (tip - 0.6) * math.cos(b))


def to_game_axes(m, light_id):
    """Models drawn in real-world axes (+X east when +Z is north) are mirrored for the game, which negates glTF's X:
    positions, normals, winding and the model's lights (as landmarks_north_europe.py does)."""
    for pos, nor, idx in m.parts.values():
        pos[:] = [(round(-x, 4) + 0.0, y, z) for x, y, z in pos]
        nor[:] = [(-a + 0.0, b, c) for a, b, c in nor]
        for i in range(0, len(idx), 3):
            idx[i + 1], idx[i + 2] = idx[i + 2], idx[i + 1]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(-x, 2) + 0.0, y, z) for k, x, y, z in pts]


@landmark(
    LAKHTA_ID, "Lakhta Center",
    "Gazprom's headquarters tower on the Gulf of Finland at Lakhta, Saint Petersburg, finished in 2019: an office tower of 87 "
    "storeys, 462 m to the top of its spire. Its plan is a five-pointed star, after the pentagon of the Nyenschanz fortress, that turns "
    "and narrows as it rises into a spire of steel tubes clad in mesh. The observation deck at 357 to 365 m opened in 2025.",
    "Лахта центр",
    dict(latitude=LAKHTA_LAT, longitude=LAKHTA_LON, heading_deg=0.0, osm="relation/18102137"),
    storeys=87, jobs=8000, basement_levels=3, depth_m=12.0)
def lakhta(m):
    lakhta_real(m)
    to_game_axes(m, LAKHTA_ID)


# The deck opened in February 2025 (ru.wikipedia); hours, ticket (EUR) and capacity estimated.
EXTRA[LAKHTA_ID] = attraction([
    'kind = "landmark"', 'points = "auto"', "capacity = 2000", "open = 10", "close = 22", 'days = "daily"',
    "ticket = 20", "stay = 90", "outdoor = false"])


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_east_europe.py")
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
        text = f.read().replace("europe_city.py", "landmarks_east_europe.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
