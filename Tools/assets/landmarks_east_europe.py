#!/usr/bin/env python3
"""Generates the base game's landmarks of eastern Europe.

    python3 Tools/assets/landmarks_east_europe.py [--list]

core.landmarks-east-europe: unique landmarks that stand for real structures in Estonia, Latvia, Lithuania, Russia, each placeable once per map ([landmark] unique) and carrying its real-world position ([location]), so a
map made from that place puts it where it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 13, 14, 15, 16 and 29). The models are original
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

Not built: the Lakhta Center (entry 90): its OSM relation 15337766 outlines the whole site (389 by 334 m, its centre
is not the tower) and no outline of the tower itself could be found, so it cannot be placed from verified geometry; the
Kyiv TV Tower (entry 17): the width of its four-legged lattice is in no source found (Wikipedia, English and Ukrainian,
give only the 385 m, the 4 m central pipe, the base about 100 m high and the levels at 80 and 200 m) and its OSM place was
not found while Nominatim was refusing requests.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north.
All the towers have no front: they are round (or three-fold symmetric, Riga), so +Z is north (0 degrees). The real
orientation of the Riga tower's pillars (its OSM outline is a ring 74 m across) is not verified.

X mirror: the game negates glTF's X (docs/ASSETS.md). All of these are symmetric: the round towers about their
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
    description="Unique landmarks of Estonia, Latvia, Lithuania and Russia at true scale, each placed where it stands when a map is made from its real place.",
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
